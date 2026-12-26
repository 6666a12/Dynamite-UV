using System.Text;
using DynamiteUniverse.Shared.Storyboard;
using DynamiteUniverse.Storyboard.Sdk;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StoryboardIde.Author;

internal record Problem(string Severity, string Code, string Message, int Line, int Column, int Length, string File);

internal static class LanguageService
{
    private const string Source = "Generator.cs";
    private static readonly MetadataReference[] References = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Where(path => Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal) ||
            Path.GetFileName(path) is "netstandard.dll" or "mscorlib.dll")
        .Append(typeof(StoryboardBuild).Assembly.Location).Append(typeof(StoryboardDocument).Assembly.Location)
        .Distinct().Select(path => MetadataReference.CreateFromFile(path)).ToArray();

    // Check the public entry point without invoking constructors or module initializers.
    private static readonly SyntaxTree Contract = CSharpSyntaxTree.ParseText("""
        internal static class __StoryboardEntry
        {
            public static DynamiteUniverse.Storyboard.Sdk.StoryboardGenerator Create() => Generator.Build;
        }
        """, path: "Entry.cs", encoding: Encoding.UTF8);

    private static CSharpCompilation? cached;
    private static string? lastSource;

    internal static CSharpCompilation Compile(string source, string file)
    {
        var tree = CSharpSyntaxTree.ParseText(source, path: file, encoding: Encoding.UTF8);
        return CSharpCompilation.Create("StudioGenerator", [tree, Contract], References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    internal static Problem[] Problems(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning).Select(d =>
        {
            var location = d.Location.GetLineSpan();
            var point = location.StartLinePosition;
            var entry = location.Path == Contract.FilePath;
            return new Problem(d.Severity == DiagnosticSeverity.Error ? "error" : "warning", d.Id,
                entry ? Messages.Get("entryRequired") + d.GetMessage() : d.GetMessage(),
                entry ? 1 : point.Line+1, entry ? 1 : point.Character+1, entry ? 1 : d.Location.SourceSpan.Length, Source);
        }).ToArray();

    public static object Query(Request request)
    {
        if (lastSource != request.Source)
        {
            cached = Compile(request.Source, Source);
            lastSource = request.Source;
        }
        var compilation = cached!;
        var tree = compilation.SyntaxTrees.First();
        var root = tree.GetRoot();
        var model = compilation.GetSemanticModel(tree);
        var position = Math.Clamp(request.Position, 0, request.Source.Length);
        if (request.Method == "complete")
        {
            var dot = position > 0 ? root.FindToken(position - 1) : default;
            var access = dot.Parent as MemberAccessExpressionSyntax;
            var scope = access == null ? null : model.GetSymbolInfo(access.Expression).Symbol as INamespaceOrTypeSymbol;
            var container = scope ?? (access == null ? null : model.GetTypeInfo(access.Expression).Type);
            var symbols = model.LookupSymbols(position, container, includeReducedExtensionMethods: true);
            return symbols.Where(s => s.CanBeReferencedByName && !s.IsImplicitlyDeclared &&
                    !s.Name.StartsWith("__", StringComparison.Ordinal) &&
                    (container == null || s.IsStatic == (scope != null)))
                .DistinctBy(s => s.Name).Take(500)
                .Select(s => new { label = s.Name, type = s.Kind.ToString().ToLowerInvariant(),
                    detail = s.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) }).ToArray();
        }
        if (request.Method is "symbol" or "references")
        {
            var token = root.FindToken(position);
            var node = token.Parent!;
            var symbol = model.GetSymbolInfo(node).Symbol ?? model.GetDeclaredSymbol(node);
            if (request.Method == "references")
            {
                if (symbol is null) return Array.Empty<object>();
                var text = tree.GetText();
                var target = symbol.OriginalDefinition;
                return root.DescendantNodes().OfType<SimpleNameSyntax>()
                    .Where(name => name.Identifier.ValueText == target.Name &&
                        SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol?.OriginalDefinition, target))
                    .Select(name => {
                        var line = text.Lines.GetLineFromPosition(name.SpanStart);
                        return new { line = line.LineNumber + 1, column = name.SpanStart - line.Start + 1,
                            text = line.ToString().Trim() };
                    }).ToArray();
            }
            var location = symbol?.Locations.FirstOrDefault(l => l.SourceTree == tree);
            return new { signature = symbol?.ToDisplayString(), offset = location?.SourceSpan.Start };
        }
        var outline = root.DescendantNodes().Where(n => n is MemberDeclarationSyntax or LocalFunctionStatementSyntax ||
                n is VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax })
            .Select(n => (Node:n, Symbol:model.GetDeclaredSymbol(n)))
            .Where(v => v.Symbol != null).Select(v => new {
                name = v.Symbol!.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                kind = v.Symbol.Kind.ToString(),
                depth = v.Node.Ancestors().Count(n => n is BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax or BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax),
                line = v.Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                end = v.Node.GetLocation().GetLineSpan().EndLinePosition.Line + 1
            });
        return new { problems = Problems(compilation.GetDiagnostics()), outline };
    }
}
