using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Explicit strict check of the current applied document, including resolved audio bounds. Read-only; not store admission.</summary>
public sealed record EditorPlayabilityCheck(long Version, IReadOnlyList<V2Diagnostic> Diagnostics)
{
    public bool Passed => Diagnostics.All(d => d.Severity != V2DiagnosticSeverity.Error);
}

public sealed partial class EditorDocumentSession
{
    public Task<EditorPlayabilityCheck> CheckPlayabilityAsync()
    {
        var doc = Document ?? throw new InvalidOperationException("No open document.");
        var version = doc.ChangeVersion; var image = EditorPackageImage.Snapshot(doc);
        var pending = (Draft?.ExternalResources ?? new Dictionary<string,string>()).ToDictionary(k => k.Key, k => k.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var resource in doc.PendingResourceReplacements) pending[resource.PackageRelativePath] = resource.ExternalSourcePath;
        var directory = doc.PackageDirectory;
        return Task.Run(() =>
        {
            var diagnostics = new List<V2Diagnostic>();
            string Source(string slot) => pending.TryGetValue(slot, out var path) ? path :
                V2PackageWriter.ResolveRegularFile(directory ?? throw new IOException("No source for " + slot), slot);
            var chartFiles = image.Pack.Charts.Select(c => c.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var durations = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var hooks = new V2PackageValidationHooks
            {
                LoadChart = e => image.Charts[e.Id],
                FileExists = p => chartFiles.Contains(p) || File.Exists(Source(p)),
                AudioDurationSeconds = p => durations.TryGetValue(p, out var seconds) ? seconds :
                    durations[p] = V2BuiltInAudioProbe.ProbeFile(Source(p), p).DurationSeconds,
            };
            void Check(Action check, string source)
            {
                try { check(); }
                catch (V2DiagnosticException e) { diagnostics.Add(V2Diagnostic.FromException(e)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
                { diagnostics.Add(new(V2DiagnosticSeverity.Error, source, "/", e.Message)); }
            }
            Check(() => V2PackageValidator.ValidatePackStructure(image.Pack, hooks), "meta.json");
            for (var i = 0; i < image.Pack.Charts.Count; ++i)
            {
                var entry = image.Pack.Charts[i];
                Check(() => V2PackageValidator.ValidateEntry(image.Pack, entry, hooks, i), entry.File);
            }
            return new EditorPlayabilityCheck(version, diagnostics);
        });
    }
}
