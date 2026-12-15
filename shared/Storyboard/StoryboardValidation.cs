using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Shared.Storyboard;

public enum StoryboardChartCheckStatus { NotBound, Valid, Invalid }

/// <param name="ScriptPath">Binding path relative to the pack's storyboard directory; null when not bound or the index is invalid.</param>
public sealed record StoryboardChartCheck(string ChartId, string? ScriptPath, StoryboardChartCheckStatus Status,
    StoryboardWorkingSet? WorkingSet)
{
    // Kept separate: a valid silent video or particle outro can outlast the recording.
    public double? RecordingDurationSeconds { get; init; }
    public double? PlaybackEndSeconds { get; init; }
}

/// <summary>Strict preflight of one saved binding. No decoder, process, GPU or author code is started.
/// Sample the returned sampler from one thread. Paths in Document.Assets are relative to ScriptDirectory.</summary>
public sealed record StoryboardBoundPreview(string ChartId, string ScriptDirectory, string AudioRelativePath,
    double RecordingDurationSeconds, double PlaybackEndSeconds, V2BpmTimeline BpmTimeline, StoryboardDocument Document,
    StoryboardSampler Sampler, IReadOnlyList<StoryboardPreparedVideoClip> VideoClips)
{
    public IReadOnlyDictionary<string, byte[]> StageData { get; init; } = new Dictionary<string, byte[]>();
    /// <summary>End of the mounted backdrop/window in gameplay, including a backdrop without timed drawables.</summary>
    public double DisplayEndSeconds => StoryboardPlaybackTiming.DisplayEnd(PlaybackEndSeconds, RecordingDurationSeconds);
}

/// <summary>NotBound (a declared chart with no attachment; chart contents were not checked) is distinct from Invalid. Neither returns a sampler.</summary>
public sealed record StoryboardPreviewResult(StoryboardPackCheckResult Check, StoryboardBoundPreview? Preview);

public sealed class StoryboardPackCheckResult
{
    internal StoryboardPackCheckResult(List<StoryboardChartCheck> charts, List<StoryboardDiagnostic> diagnostics)
    {
        Charts = charts.AsReadOnly();
        Diagnostics = diagnostics.AsReadOnly();
        IsValid = !diagnostics.Any(item => item.Severity == StoryboardDiagnosticSeverity.Error);
    }

    public bool IsValid { get; }
    public IReadOnlyList<StoryboardChartCheck> Charts { get; }
    public IReadOnlyList<StoryboardDiagnostic> Diagnostics { get; }
}

/// <summary>Read-only author checks. GUI clients can call these directly without starting another process.</summary>
public static class StoryboardValidation
{
    // File-buffer caps for this offline author tool; not additions to the v2 format contract.
    internal const int MaxMetaBytes = 4 * 1024 * 1024;
    internal const int MaxChartBytes = 32 * 1024 * 1024;

    /// <summary>Validates an unsaved buffer without resolving any asset, chart, or filesystem path.</summary>
    public static StoryboardResult<StoryboardDocument> CheckSourceText(string text, string sourceName = "untitled.uvsb")
    {
        var parsed = StoryboardDocument.Parse(text, sourceName);
        return parsed.Value is { } document ? CheckDocument(document) : parsed;
    }

    /// <summary>Checks a saved source and its video metadata, without opening PNGs or requiring a chart.</summary>
    public static StoryboardResult<StoryboardDocument> CheckSource(string path)
    {
        try
        {
            var absolutePath = Path.GetFullPath(path);
            var result = CheckDocument(StoryboardAttachment.ReadSource(absolutePath, path, out _, out _, out _));
            if (result.Value is { } document)
                StoryboardVideoPreflight.Prepare(document, Path.GetDirectoryName(absolutePath)!);
            return result;
        }
        catch (StoryboardAttachmentException error) { return new(error.Diagnostic); }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
        {
            return new(new StoryboardDiagnostic("UVSB001", path, 1, 1, null, error.Message));
        }
    }

    private static StoryboardResult<StoryboardDocument> CheckDocument(StoryboardDocument document)
    {
        try
        {
            var placed = StoryboardScenePreflight.CheckExpansion(document);
            StoryboardScenePreflight.CheckAuthoredGeometry(document, placed);
            StoryboardCompiler.CheckMediaParticleBudget(document);
            return new(document);
        }
        catch (StoryboardError error) { return new(error.Diagnostic(document.SourceName)); }
    }

    /// <summary>Checks selected bindings in a strict local v2 pack. A null ID checks all declared charts independently.</summary>
    public static StoryboardPackCheckResult CheckPack(string packDirectory, string? chartId = null) =>
        CheckPackCore(packDirectory, chartId, retainPreview: false, out _);

    /// <summary>Opens a single exact chart binding using the same per-chart metadata, preflight and compilation as
    /// CheckPack, but keeps the compiled sampler for a preview. Does not modify the pack or run its contents.</summary>
    public static StoryboardPreviewResult OpenBoundPreview(string packDirectory, string chartId)
    {
        ArgumentNullException.ThrowIfNull(chartId);
        var report = CheckPackCore(packDirectory, chartId, retainPreview: true, out var preview);
        return new(report, preview);
    }

    private static StoryboardPackCheckResult CheckPackCore(string packDirectory, string? chartId,
        bool retainPreview, out StoryboardBoundPreview? preview)
    {
        preview = null;
        var results = new List<StoryboardChartCheck>();
        var diagnostics = new List<StoryboardDiagnostic>();
        V2Pack pack;
        string root;
        const string meta = "meta.json";
        try
        {
            root = Path.GetFullPath(packDirectory);
            StoryboardLocalFiles.CheckDirectoryChain(root);
            pack = V2JsonDecoder.DecodePack(ReadPackFile(root, meta, MaxMetaBytes), meta);
        }
        catch (V2DiagnosticException error)
        {
            diagnostics.Add(PackError(error.SourceName, error.Reason, pointer: error.JsonPointer));
            return new(results, diagnostics);
        }
        catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
        {
            diagnostics.Add(PackError(meta, error.Message));
            return new(results, diagnostics);
        }

        var selected = pack.Charts.Where(entry => chartId is null || StringComparer.Ordinal.Equals(entry.Id, chartId)).ToArray();
        if (selected.Length == 0)
        {
            diagnostics.Add(PackError(meta, $"No chart with the exact ID '{chartId}'.", chartId, "/charts"));
            return new(results, diagnostics);
        }

        Dictionary<string, string> bindings;
        try { bindings = StoryboardAttachmentIndex.Read(root); }
        catch (StoryboardAttachmentException error)
        {
            diagnostics.Add(error.Diagnostic);
            results.AddRange(selected.Select(entry => new StoryboardChartCheck(entry.Id, null, StoryboardChartCheckStatus.Invalid, null)));
            return new(results, diagnostics);
        }

        var chartIds = pack.Charts.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var orphan in bindings.Keys.Where(id => !chartIds.Contains(id)))
            diagnostics.Add(new("UVSB104", StoryboardAttachmentIndex.SourceName, 1, 1, null,
                $"Binding has no chart with the exact ID '{orphan}'; the game ignores it.")
            { ChartId = orphan, JsonPointer = StoryboardAttachmentIndex.BindingPointer(orphan), Severity = StoryboardDiagnosticSeverity.Warning });

        // Cache failures too: a common bad recording is still diagnosed per chart, not reread per chart.
        var durations = new Dictionary<string, (double Seconds, V2DiagnosticException? Error)>(StringComparer.Ordinal);
        var hooks = new V2PackageValidationHooks
        {
            LoadChart = entry => V2JsonDecoder.DecodeChart(ReadPackFile(root, entry.File, MaxChartBytes), entry.File),
            AudioDurationSeconds = audio => GetDuration(audio)
        };
        // Work a shared script group one at a time: parse and preflight once, recompile with each
        // chart's actual timeline. Keep final status order as authored in meta.json.
        var chartChecks = new Dictionary<string, StoryboardChartCheck>(StringComparer.Ordinal);
        var groups = selected.GroupBy(entry => bindings.GetValueOrDefault(entry.Id), StringComparer.Ordinal);
        foreach (var group in groups)
        {
            if (group.Key is not { } script)
            {
                foreach (var entry in group) chartChecks.Add(entry.Id, new(entry.Id, null, StoryboardChartCheckStatus.NotBound, null));
                continue;
            }
            PreparedStoryboard prepared;
            try { prepared = StoryboardAttachment.Prepare(root, script); }
            catch (StoryboardAttachmentException error)
            {
                foreach (var entry in group) AddInvalid(entry, script, error.Diagnostic);
                continue;
            }
            foreach (var entry in group)
            {
                try
                {
                    var timing = V2PackageValidator.ValidateEntry(pack, entry, hooks);
                    var recordingSeconds = durations[timing.ResolvedAudio].Seconds;
                    var loaded = prepared.Compile(timing.BpmTimeline, recordingSeconds);
                    var workingSet = loaded.TexturePlan.Measure(loaded.Sampler.Gradients.Count);
                    AddBudgetWarnings(loaded, workingSet, entry.Id, diagnostics);
                    chartChecks.Add(entry.Id, new(entry.Id, script, StoryboardChartCheckStatus.Valid, workingSet)
                        { RecordingDurationSeconds = recordingSeconds, PlaybackEndSeconds = loaded.PlaybackEndSeconds });
                    if (retainPreview)
                        preview = new(entry.Id, loaded.ScriptDirectory, timing.ResolvedAudio, recordingSeconds,
                            loaded.PlaybackEndSeconds, timing.BpmTimeline, loaded.Document, loaded.Sampler, loaded.VideoClips) { StageData = loaded.StageData };
                }
                catch (StoryboardAttachmentException error) { AddInvalid(entry, script, error.Diagnostic); }
                catch (V2DiagnosticException error) { AddInvalid(entry, script, PackError(error.SourceName, error.Reason, pointer: error.JsonPointer)); }
                catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
                {
                    AddInvalid(entry, script, PackError(entry.File, error.Message));
                }
            }
        }
        results.AddRange(selected.Select(entry => chartChecks[entry.Id]));
        return new(results, diagnostics);

        void AddInvalid(V2ChartEntry entry, string script, StoryboardDiagnostic error)
        {
            chartChecks.Add(entry.Id, new(entry.Id, script, StoryboardChartCheckStatus.Invalid, null));
            diagnostics.Add(error with { ChartId = entry.Id });
        }

        double GetDuration(string audio)
        {
            if (durations.TryGetValue(audio, out var cached))
            {
                if (cached.Error is { } failed) throw failed;
                return cached.Seconds;
            }
            try
            {
                var path = StoryboardLocalFiles.SafePath(root, audio);
                using var stream = StoryboardLocalFiles.Open(path, int.MaxValue, out _);
                var seconds = V2BuiltInAudioProbe.ProbeStream(stream, audio).DurationSeconds;
                durations.Add(audio, (seconds, null));
                return seconds;
            }
            catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
            {
                var failed = new V2DiagnosticException(audio, "/", error.Message, error);
                durations.Add(audio, (0, failed));
                throw failed;
            }
        }
    }

    private static byte[] ReadPackFile(string root, string path, int limit) =>
        StoryboardLocalFiles.Read(StoryboardLocalFiles.SafePath(root, path), limit);

    private static StoryboardDiagnostic PackError(string path, string message, string? id = null, string? pointer = null) =>
        new("UVSB102", path, 1, 1, null, message) { ChartId = id, JsonPointer = pointer };

    private static void AddBudgetWarnings(LoadedStoryboard loaded, StoryboardWorkingSet peak, string id, List<StoryboardDiagnostic> diagnostics)
    {
        if (peak.PeakSlots > StoryboardTexturePlan.MaxSlots)
            Warn(FormattableString.Invariant($"Conservative active set peaks at {peak.PeakSlots} texture slots at {peak.PeakSlotsAtSeconds:F3} s; both runtime tiers have {StoryboardTexturePlan.MaxSlots} slots."));
        if (loaded.TexturePlan.Requests.Any(item => item.Key.TextureBytes > StoryboardTexturePlan.RealtimeUploadBytes))
            Warn("At least one texture exceeds the 16 MiB realtime upload limit. It can appear only if already resident after initial prewarm; a later first use or reload can fall back to the static backdrop.");
        var reserve = StoryboardTexturePlan.GradientBytes(loaded.Sampler.Gradients.Count);
        var maxJob = loaded.TexturePlan.Requests.Select(item => item.Key.TextureBytes + item.Key.ScratchBytes + reserve).DefaultIfEmpty().Max();
        CheckTier(StoryboardTexturePlan.LowTierMiB);
        CheckTier(StoryboardTexturePlan.StandardTierMiB);
        if (loaded.Sampler.Gradients.Count > StoryboardLimits.MaxTextureDimension)
            Warn($"Gradient page exceeds {StoryboardLimits.MaxTextureDimension} rows; the runtime uses a static fallback.");

        void CheckTier(int mib)
        {
            if (peak.PeakBytes > mib * StoryboardTexturePlan.MiB)
                Warn(FormattableString.Invariant($"Conservative active set at {peak.PeakBytesAtSeconds:F3} s exceeds the {mib} MiB tier before temporary upload and retirement costs."));
            if (maxJob > mib * StoryboardTexturePlan.MiB)
                Warn($"At least one texture's decode and upload reservation does not fit the {mib} MiB tier even without other image textures.");
        }

        void Warn(string message) => diagnostics.Add(new("UVSB103", loaded.Document.SourceName, 1, 1, null, message)
        { ChartId = id, Severity = StoryboardDiagnosticSeverity.Warning });
    }
}
