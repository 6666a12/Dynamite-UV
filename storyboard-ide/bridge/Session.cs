using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using System.Security.Cryptography;
using System.Text;

namespace StoryboardIde.Bridge;

internal sealed class Session
{
    private readonly V2BpmTimeline timeline;
    private readonly GenerationInput input;
    private Preview? pending;
    private string? draftSource;
    private Preview? draft;
    private StoryboardDiagnostic[] draftErrors = [];
    private readonly double duration;
    private sealed record Preview(StoryboardSampler? Sampler, IReadOnlyDictionary<string, string> Paths,
        string Background, double DisplayEnd, SceneIndex? Scene, int SceneId,
        string? Source, IReadOnlyDictionary<string, byte[]> Images,
        IReadOnlyDictionary<string, byte[]>? StageData = null, IReadOnlyList<StoryboardPreparedVideoClip>? Videos = null);
    private readonly string? cache;
    private readonly string scriptDirectory;
    private StoryboardDocument? draftDocument;
    private int serial;
    private readonly Preview saved;
    private Preview current;
    private Preview? reference;
    private readonly Dictionary<string, StoryboardTextureSize> sizes = new(StringComparer.Ordinal);
    private readonly List<StoryboardDrawItem> items = [];
    private double End => Math.Max(duration, Math.Max(current.DisplayEnd, reference?.DisplayEnd ?? 0));
    public object Info { get; }

    private static V2Pack ReadPack(string root)
    {
        StoryboardLocalFiles.CheckDirectoryChain(root);
        return V2JsonDecoder.DecodePack(Read(root, "meta.json", StoryboardValidation.MaxMetaBytes), "meta.json");
    }

    private static byte[] Read(string root, string relative, int limit) =>
        StoryboardLocalFiles.Read(StoryboardLocalFiles.SafePath(root, relative), limit);

    public static object List(string root)
    {
        var pack = ReadPack(root);
        return new { pack.Id, pack.Title, pack.Artist, charts = pack.Charts.Select(c => c.Id) };
    }

    public Session(string root, string id, string? cache)
    {
        this.cache = cache;
        var pack = ReadPack(root);
        var entry = pack.Charts.SingleOrDefault(c => c.Id == id) ?? throw new InvalidDataException(Messages.Get("chartMissing"));
        // Even a chart with no binding must have a valid timeline and recording.
        byte[]? audio = null, chartBytes = null;
        double recording = 0;
        var hooks = new V2PackageValidationHooks
        {
            FileExists = path => File.Exists(StoryboardLocalFiles.SafePath(root, path)),
            LoadChart = c => V2JsonDecoder.DecodeChart(chartBytes = Read(root, c.File, StoryboardValidation.MaxChartBytes), c.File),
            AudioDurationSeconds = path =>
            {
                audio = Read(root, path, 64 * 1024 * 1024);
                return recording = V2BuiltInAudioProbe.ProbeStream(new MemoryStream(audio, false), path).DurationSeconds;
            }
        };
        V2PackageValidator.ValidatePackStructure(pack, hooks);
        var chart = V2PackageValidator.ValidateEntry(pack, entry, hooks);
        input = new(pack, chart, chartBytes!, audio!);
        duration = recording;
        timeline = chart.BpmTimeline;
        var end = duration;
        StoryboardSampler? sampler = null;
        IReadOnlyDictionary<string, string> paths = new Dictionary<string, string>();

        var opened = StoryboardValidation.OpenBoundPreview(root, id);
        scriptDirectory = opened.Preview?.ScriptDirectory ?? Path.Combine(root, "storyboard");
        IReadOnlyList<StoryboardPreparedVideoClip>? videos = null;
        var check = opened.Check.Charts.SingleOrDefault();
        var status = check?.Status ?? StoryboardChartCheckStatus.Invalid;
        var diagnostics = opened.Check.Diagnostics.Select(d => d.ToString()).ToList();
        var source = "";
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var background = "#10151e";
        if (opened.Preview is { } preview && check?.ScriptPath is { } file)
        {
            try
            {
                source = StoryboardLocalFiles.ReadUtf8Source(
                    StoryboardLocalFiles.SafePath(root, "storyboard/" + file, ".uvsb"), out _);
                videos = CacheVideos(preview.VideoClips);
                long bytes = 0, pixels = 0;
                foreach (var path in preview.Document.Assets.Values.Distinct(StringComparer.Ordinal))
                {
                    var png = Read(preview.ScriptDirectory, path, StoryboardAttachment.MaxPngBytes);
                    var size = StoryboardAttachment.ReadPngSize(png, path);
                    bytes += png.Length;
                    pixels += (long)size.Width * size.Height;
                    if (bytes > 32 * 1024 * 1024 || pixels > 32_000_000)
                        throw new InvalidDataException(Messages.Get("imageBudget"));
                    sizes.Add(path, size);
                    images.Add(path, png);
                }
                end = preview.DisplayEndSeconds;
                sampler = preview.Sampler;
                paths = preview.Document.Assets;
                background = FrameDrawing.Background(preview.Document);
                if (sampler.HasHudOverrides) diagnostics.Add(Messages.Get("noHud"));
            }
            catch (Exception e)
            {
                images.Clear();
                sizes.Clear();
                diagnostics.Add(e.Message);
            }
        }
        current = saved = new(sampler, paths, background, end,
            sampler == null ? null : new SceneIndex(opened.Preview!.Document, sampler, end), ++serial, sampler == null ? null : source, images, opened.Preview?.StageData, videos);
        Info = new
        {
            instance = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root))),
            recordingId = Convert.ToHexString(SHA256.HashData(audio!)),
            pack.Id, pack.Title, pack.Artist, chartId = id, charts = pack.Charts.Select(c => c.Id),
            audio, audioName = chart.ResolvedAudio, duration, end = End, beats = Beats(), source, file = check?.ScriptPath,
            chartFile = entry.File, chartSource = Encoding.UTF8.GetString(chartBytes!),
            scene = saved.Scene?.Nodes ?? [], saved.SceneId, keyframes = saved.Scene?.Keyframes ?? [],
            status = status.ToString(), diagnostics, background, images, available = sampler != null,
            notes = chart.Chart.AllNotes.Select(n => timeline.RuntimeSecondsAt(n.Note.Time))
        };
    }

    // Keep the exact authored position beside its media time, including across tempo changes.
    private object[] Beats()
    {
        var first = Math.Max(0, Math.Ceiling(timeline.RuntimeBarAt(0) * 4));
        var last = Math.Floor(timeline.RuntimeBarAt(End) * 4);
        if (last < first || last > int.MaxValue || last - first > 50000) return [];
        return Enumerable.Range((int)first, (int)(last - first + 1)).Select(i =>
        {
            var pos = ExactBarTime.FromFraction(i, 4);
            return (object)new { time = timeline.RuntimeSecondsAt(pos), bar = pos.ToString(), beat = i };
        }).ToArray();
    }

    private object View() => new { background = current.Background, end = End, beats = Beats(),
        scene = current.Scene?.Nodes ?? [], current.SceneId, keyframes = current.Scene?.Keyframes ?? [],
        retained = current.Paths.Values.Concat(reference?.Paths.Values ?? []).Distinct().ToArray() };

    public object Snapshot(string work) => input.Write(work);

    // Publication waits for PNG decoding in Chromium. Current and pinned versions remain usable.
    public object PrepareGenerated(string work)
    {
        pending = null;
        var output = Path.Combine(work, "output");
        var result = StoryboardValidation.OpenBoundPreview(output, input.ChartId);
        var preview = result.Preview ?? throw new InvalidDataException(string.Join(" · ", result.Check.Diagnostics));

        var images = new Dictionary<string, byte[]>();
        var paths = new Dictionary<string, string>();
        long bytes = 0, pixels = 0;
        foreach (var group in preview.Document.Assets.GroupBy(kv => kv.Value, StringComparer.Ordinal))
        {
            var png = Read(preview.ScriptDirectory, group.Key, StoryboardAttachment.MaxPngBytes);
            var size = StoryboardAttachment.ReadPngSize(png, group.Key);
            bytes += png.Length;
            pixels += (long)size.Width * size.Height;
            if (bytes > 32 * 1024 * 1024 || pixels > 32_000_000)
                throw new InvalidDataException(Messages.Get("imageBudget"));
            var id = "generated:" + Convert.ToHexString(SHA256.HashData(png));
            images[id] = png;
            foreach (var item in group) paths[item.Key] = id;
        }
        var source = StoryboardLocalFiles.ReadUtf8Source(
            StoryboardLocalFiles.SafePath(preview.ScriptDirectory, "scene.uvsb", ".uvsb"), out _);
        pending = new(preview.Sampler, paths, FrameDrawing.Background(preview.Document), preview.DisplayEndSeconds,
            new SceneIndex(preview.Document, preview.Sampler, preview.DisplayEndSeconds), ++serial, source, images, preview.StageData, CacheVideos(preview.VideoClips));
        return new { images, source };
    }

    public object PublishGenerated()
    {
        current = pending ?? throw new InvalidOperationException(Messages.Get("expiredCandidate"));
        pending = null;
        return View();
    }

    public object Pin(bool enabled)
    {
        if (enabled && current.Sampler is null) throw new InvalidDataException(Messages.Get("noPreview"));
        reference = enabled ? current : null;
        return View();
    }

    // The generator's working directory is retired before the preview is published.
    private IReadOnlyList<StoryboardPreparedVideoClip> CacheVideos(IReadOnlyList<StoryboardPreparedVideoClip> clips)
    {
        if (clips.Count == 0) return [];
        if (cache == null) throw new IOException("Missing private video cache");
        var files = new Dictionary<string, string>();
        var result = new List<StoryboardPreparedVideoClip>();
        foreach (var clip in clips)
        {
            var source = clip.Asset.AbsolutePath;
            if (!files.TryGetValue(source, out var path))
            {
                using var stream = File.OpenRead(source);
                if (stream.Length > StoryboardVideoLimits.MaxFileBytes) throw new IOException("Video too large");
                path = Path.Combine(cache, Convert.ToHexString(SHA256.HashData(stream)) + ".mp4");
                if (!File.Exists(path))
                {
                    if (new DirectoryInfo(cache).GetFiles().Sum(f => f.Length) + stream.Length > 4L << 30)
                        throw new IOException("Preview cache exceeds 4 GiB");
                    stream.Position = 0;
                    try
                    {
                        using var output = File.Open(path, FileMode.CreateNew, FileAccess.Write);
                        stream.CopyTo(output);
                    }
                    catch { File.Delete(path); throw; }
                }
                files[source] = path;
            }
            result.Add(clip with { Asset = clip.Asset with { AbsolutePath = path } });
        }
        return result;
    }

    // A live check resolves against this chart's fixed timeline and loaded textures.
    // The validated sampler can be published by F5 only for the identical buffer.
    private void ResolveDraft(string source)
    {
        if (source == draftSource && draftErrors.Length == 0) return;
        draft = null;
        draftSource = null;
        draftErrors = [];
        var parsed = StoryboardValidation.CheckSourceText(source);
        if (parsed.Value is not { } doc) draftErrors = [parsed.Diagnostic!];
        else
        {
            draftErrors = doc.AssetDeclarations.Where(a => !sizes.ContainsKey(a.Path))
                .Select(a => new StoryboardDiagnostic("PNG", doc.SourceName, a.Point.Line, a.Point.Column,
                    a.Id, Messages.Get("missingTexture") + a.Path)).ToArray();
            if (draftErrors.Length == 0)
            {
                try
                {
                    var textures = doc.Assets.ToDictionary(pair => pair.Key, pair => sizes[pair.Value]);
                    var compiled = StoryboardSampler.Compile(doc, textures, timeline);
                    if (compiled.Value is not { } next) draftErrors = [compiled.Diagnostic!];
                    else
                    {
                        var end = next.PlaybackEndSeconds(duration);
                        foreach (var clip in doc.VideoClips) end = Math.Max(end, clip.EndSeconds);
                        var until = StoryboardPlaybackTiming.DisplayEnd(end, duration);
                        draftDocument = doc;
                        draft = new(next, doc.Assets, FrameDrawing.Background(doc), until, new SceneIndex(doc, next, until), 0, source, saved.Images);
                    }
                }
                catch (InvalidDataException e)
                {
                    draftErrors = [new("2D", doc.SourceName, 0, 0, null, e.Message)];
                }
            }
        }
        draftSource = source;
    }

    public object CheckDraft(string source)
    {
        ResolveDraft(source);
        return draftErrors.Select(d => new { d.Code, d.Message, d.Line, d.Column, length = 1,
            severity = "error", file = "scene.uvsb" });
    }

    public object Compile(string? source)
    {
        if (source is null) current = saved;
        else
        {
            ResolveDraft(source);
            var candidate = draft ?? throw new InvalidDataException(draftErrors[0].ToString());
            var doc = draftDocument!;
            var data = StageResources.Prepare(doc, scriptDirectory);
            long importBytes = 0;
            foreach (var pose in candidate.Sampler!.InitialStages)
                foreach (var part in pose.Stage.Parts)
                    if (part.Model is { } path && (importBytes += data[path].Length) > 2L * StageResources.MaxBytes)
                        throw new InvalidDataException("Total GLB instance input exceeds 128 MiB.");
            var videos = CacheVideos(StoryboardVideoPreflight.Prepare(doc, scriptDirectory));
            current = candidate with { SceneId = ++serial, StageData = data, Videos = videos };
        }
        return View();
    }

    // Snapshot the exact published input, never reread a pack or a generator's retired output directory.
    public object Native(int sceneId)
    {
        var view = current.SceneId == sceneId ? current :
            reference?.SceneId == sceneId ? reference : throw new InvalidOperationException(Messages.Get("expiredPreview"));
        var images = view.Paths.Values.Distinct(StringComparer.Ordinal)
            .ToDictionary(path => path, path => view.Images[path], StringComparer.Ordinal);
        var videos = view.Videos?.Select(c => c.Asset).DistinctBy(a => a.Asset.Id)
            .ToDictionary(a => a.Asset.Id, a => new { a.AbsolutePath, a.Metadata.Width, a.Metadata.Height,
                a.Metadata.FrameRateNumerator, a.Metadata.FrameRateDenominator, a.Metadata.FrameCount,
                a.Metadata.KeyframeIndices, codec = a.Metadata.Codec.ToString() });
        return new { videos, view.StageData, view.SceneId, view.Source, view.Paths, images, view.DisplayEnd, duration, chart = input.StageChart() };
    }

    public object Frame(double time, bool compare)
    {
        if (!double.IsFinite(time) || time < 0 || time > End + 0.001) throw new InvalidDataException(Messages.Get("invalidTime"));
        var view = compare ? reference ?? throw new InvalidOperationException(Messages.Get("noPin")) : current;
        var visible = time < view.DisplayEnd;
        items.Clear();
        var clip = visible ? view.Videos?.FirstOrDefault(c => c.FrameIndexAt(time) >= 0) : null;
        if (visible) view.Sampler?.Sample(time, items);
        return new
        {
            compare, view.SceneId, video = clip?.Asset.Asset.Id, videoFrame = clip?.FrameIndexAt(time) ?? -1, background = visible ? view.Background : "#10151e",
            time, bar = timeline.RuntimeBarAt(time), bpm = timeline.RuntimeBpmAt(time),
            items = items.Select(x => FrameDrawing.Item(x, view.Sampler!.Clips, view.Paths, view.Scene!.IndexOf(x))).ToArray()
        };
    }
}
