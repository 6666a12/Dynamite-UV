using System.Diagnostics;
using System.Text;
using System.Text.Json;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public delegate void StoryboardGenerator(BuildContext ctx, SceneBuilder scene);
public sealed record ChartBinding(string PackDirectory, string ChartId);
public sealed record BuildRequest(string ProjectDirectory, string DestinationDirectory, ulong Seed = 0, ChartBinding? Binding = null);

/// <summary>Builds from an explicitly supplied, trusted local generator. Does not compile or sandbox author code.</summary>
public static class StoryboardBuild
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const string ScriptName = "scene.uvsb";

    public static BuildResult Run(BuildRequest request, StoryboardGenerator generator, CancellationToken cancellationToken = default) =>
        RunWithSources(request, generator, null, cancellationToken);

    internal static BuildResult RunWithSources(BuildRequest request, StoryboardGenerator generator,
        Action<IReadOnlyDictionary<int, SourceCall>>? sources, CancellationToken cancellationToken = default) =>
        RunCore(request, generator, context =>
        {
            var scene = new SceneBuilder(context.Assets);
            generator(context, scene);
            return scene.Serialize;
        }, cancellationToken, sources);

    // The C++ entrance hands us finished UVSB, not a scene builder callback.
    internal static BuildResult RunSource(BuildRequest request, Func<BuildContext, string> author, CancellationToken cancellationToken) =>
        RunCore(request, author, context =>
        {
            var text = author(context);
            return () => new(text);
        }, cancellationToken);

    private static BuildResult RunCore(BuildRequest request, Delegate generator, Func<BuildContext, Func<BuildSource>> generate,
        CancellationToken cancellationToken, Action<IReadOnlyDictionary<int, SourceCall>>? sources = null)
    {
        string? staging = null;
        string? snapshots = null;
        BuildState? state = null;
        var outer = AuthorErrors.Current.Value;
        var phase = BuildPhase.Input;
        var diagnostics = new List<BuildDiagnostic>();
        try
        {
            if (outer is not null)
                throw AuthorErrors.Create(BuildPhase.Generate, "Cannot start another build from inside a generator.");
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(generator);
            var project = BuildFiles.LocalFullPath(request.ProjectDirectory);
            var destination = BuildFiles.LocalFullPath(request.DestinationDirectory);
            var parent = Path.GetDirectoryName(destination) ?? throw new InvalidDataException("Destination requires a parent directory.");
            StoryboardLocalFiles.CheckDirectoryChain(project);
            StoryboardLocalFiles.CheckDirectoryChain(parent);
            BuildDirectories.RequireOutside(project, parent, destination, "author project");
            BuildFiles.RequireNewPath(destination);
            string? pack = null;
            if (request.Binding is { } binding)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(binding.ChartId);
                pack = BuildFiles.LocalFullPath(binding.PackDirectory);
                StoryboardLocalFiles.CheckDirectoryChain(pack);
                BuildDirectories.RequireOutside(pack, parent, destination, "input package");
            }
            staging = BuildFiles.NewPrivateDirectory(parent);
            snapshots = BuildFiles.NewPrivateDirectory(parent);
            state = new(project, cancellationToken);
            var assets = new AssetRegistry(state, snapshots);
            ChartView? chart = null;
            if (pack is not null)
            {
                BuildFiles.CopyPack(pack, staging, cancellationToken);
                chart = new(state, BuildFiles.OpenChart(staging, request.Binding!.ChartId));
            }
            cancellationToken.ThrowIfCancellationRequested();
            phase = BuildPhase.Generate;
            Func<BuildSource> finish;
            AuthorErrors.Current.Value = state;
            state.BeginAuthoring();
            try
            {
                AuthorCallbacks.RequireSynchronous(generator, "Generator");
                finish = generate(new BuildContext(state, assets, chart, request.Seed));
            }
            finally { state.EndAuthoring(); AuthorErrors.Current.Value = outer; }
            cancellationToken.ThrowIfCancellationRequested();
            if (state.FirstError is { } failure) return Failure(failure);

            phase = BuildPhase.Serialize;
            var (text, calls) = finish();
            if (calls != null) sources?.Invoke(calls);
            phase = BuildPhase.SourceCheck;
            var scriptRelativePath = chart is null ? ScriptName : "storyboard/" + ScriptName;
            cancellationToken.ThrowIfCancellationRequested();
            var source = StoryboardValidation.CheckSourceText(text, scriptRelativePath);
            cancellationToken.ThrowIfCancellationRequested();
            if (source.Diagnostic is { } sourceError) return Failure(FromValidation(phase, sourceError, calls));
            var document = source.Value!;
            IReadOnlyList<(string Id, AssetFile File)> usedAssets;
            try
            {
                usedAssets = assets.ResolveOutput(document);
                assets.CheckOutputMedia(document);
            }
            catch (StoryboardAttachmentException error)
            {
                return Failure(FromValidation(phase, error.Diagnostic, calls));
            }
            catch (StoryboardError error)
            {
                return Failure(FromValidation(phase, error.Diagnostic(scriptRelativePath), calls));
            }

            phase = BuildPhase.Serialize;
            var scriptRoot = chart is null ? staging : Path.Combine(staging, "storyboard");
            Directory.CreateDirectory(scriptRoot);
            var copies = new HashSet<string>(StringComparer.Ordinal);
            var manifest = new List<OutputAsset>();
            foreach (var (id, asset) in usedAssets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                manifest.Add(new(id, asset.RelativePath, asset.ExportRelativePath));
                if (!copies.Add(asset.ExportRelativePath)) continue;
                var output = Path.Combine(scriptRoot, asset.ExportRelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                BuildFiles.CopyRegular(asset.SnapshotPath, output, asset.MaxBytes, cancellationToken);
            }
            using (var stream = new FileStream(Path.Combine(scriptRoot, ScriptName), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, Utf8)) writer.Write(text);

            StoryboardWorkingSet? peak = null;
            if (chart is not null)
            {
                phase = BuildPhase.PackCheck;
                using (var file = new FileStream(Path.Combine(scriptRoot, "index.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var index = new Utf8JsonWriter(file))
                {
                    index.WriteStartObject();
                    index.WriteNumber("version", 0);
                    index.WriteStartObject("charts");
                    index.WriteString(chart.Id, ScriptName);
                    index.WriteEndObject();
                    index.WriteEndObject();
                }
                cancellationToken.ThrowIfCancellationRequested();
                var result = StoryboardValidation.CheckPack(staging, chart.Id);
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var diagnostic in result.Diagnostics)
                    diagnostics.Add(FromValidation(phase, diagnostic,
                        StringComparer.Ordinal.Equals(diagnostic.SourceName, scriptRelativePath) ? calls : null));
                if (!result.IsValid) return new(BuildStatus.Failed, null, diagnostics.AsReadOnly());
                var selected = result.Charts.SingleOrDefault();
                if (selected is not { Status: StoryboardChartCheckStatus.Valid, WorkingSet: { } workingSet })
                    return Failure(new(phase, new("UVSDK004", scriptRelativePath, 0, 0, null,
                        "No valid bound chart was returned by the shared preflight.") { ChartId = chart.Id }, null, null));
                peak = workingSet;
            }

            phase = BuildPhase.Publish;
            var outputInfo = new BuildOutput(chart is null ? OutputScope.AttachmentPreflight : OutputScope.BoundChartPreflight,
                destination, scriptRelativePath, chart?.Id, manifest.AsReadOnly(), peak);
            cancellationToken.ThrowIfCancellationRequested();
            BuildFiles.RequireNewPath(destination);
            BuildFiles.Publish(staging, destination);
            staging = null;
            return new(BuildStatus.Succeeded, outputInfo, diagnostics.AsReadOnly());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        { return new(BuildStatus.Cancelled, null, diagnostics.AsReadOnly()); }
        catch (StoryboardAuthoringException error) { return Failure(state?.FirstError ?? error.Diagnostic); }
        catch (V2DiagnosticException error) when (phase == BuildPhase.Input)
        {
            return Failure(new(phase, new("UVSDK001", error.SourceName, 0, 0, null, error.Reason)
                { JsonPointer = error.JsonPointer, ChartId = request?.Binding?.ChartId }, null, null));
        }
        catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException or AccessViolationException))
        {
            if (state?.FirstError is { } first) return Failure(first);
            var call = phase == BuildPhase.Generate ? state?.FindSource(new StackTrace(error, fNeedFileInfo: true)) : null;
            var code = phase == BuildPhase.Generate ? "UVSDK003" : AuthorErrors.Code(phase);
            return Failure(new(phase, new(code, call?.File ?? "<sdk>", call?.Line ?? 0, 0, null, error.Message), call, null));
        }
        finally
        {
            AuthorErrors.Current.Value = outer;
            Cleanup(snapshots);
            Cleanup(staging);
        }

        BuildResult Failure(BuildDiagnostic diagnostic)
        {
            diagnostics.Add(diagnostic);
            return new(BuildStatus.Failed, null, diagnostics.AsReadOnly());
        }

        void Cleanup(string? privatePath)
        {
            if (privatePath is null) return;
            try { BuildDirectories.Cleanup(privatePath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The result wraps this list; keep the original status and attach the warning
                // before it reaches the host (including on cancellation or after publication).
                diagnostics.Add(new(BuildPhase.Cleanup,
                    new("UVSDK006", privatePath, 0, 0, null, $"Cannot remove private build directory: {error.Message}")
                    { Severity = StoryboardDiagnosticSeverity.Warning }, null, null));
            }
        }
    }

    private static BuildDiagnostic FromValidation(BuildPhase phase, StoryboardDiagnostic detail, IReadOnlyDictionary<int, SourceCall>? calls) =>
        new(phase, detail, calls?.GetValueOrDefault(detail.Line), null);
}
