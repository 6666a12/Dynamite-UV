using Godot;
using DynamiteUniverse.Shared.Audio;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;
using SharedV2Integration = DynamiteUniverse.Shared.Chart.V2.V2Integration;

namespace DynamiteUniverse.Game;

/// <summary>
/// Typed client boundary around the strict shared v2 decoder/validator/runtime adapter/digest and
/// the shared clean legacy-to-v2 converter.
/// </summary>
internal static class V2Integration
{
    public static LoadedChart Load(ChartPack pack, ChartDiff diff, ChartLoadMode mode)
    {
        if (mode == ChartLoadMode.LegacyDirect)
        {
            if (pack.HasStrictFormat)
                throw new InvalidOperationException("legacy-direct cannot decode an explicit v2/v3 package");
            return LoadLegacyDirect(pack, diff);
        }
        if (pack.HasStrictFormat)
        {
            if (pack.IsV3)
            {
                if (mode == ChartLoadMode.V2)
                    throw new InvalidDataException("The v2-only loading mode cannot open a v3 package.");
                pack.RequireV3LocalApproval();
            }
            var snapshot = LoadStrictPackage(pack, diff);
            return AdaptShared(snapshot.Chart, PresetFor(diff.Difficulty), snapshot.Audio);
        }

        // Normal legacy playback now converts in memory through the shared canonical semantic model.
        // Empty-timeline legacy charts cannot be represented in v2 and retain their established direct
        // path; explicit v2 packages never use this fallback.
        try
        {
            var snapshot = LoadLegacyAsV2(pack, diff);
            return AdaptShared(snapshot.Chart, PresetFor(diff.Difficulty), snapshot.Audio);
        }
        catch (InvalidDataException) when (mode == ChartLoadMode.Default)
        {
            return LoadLegacyDirect(pack, diff);
        }
    }

    private sealed record LoadedAudioSnapshot(V2LoadedPackageChart Chart, AudioStream? Audio);

    private static LoadedAudioSnapshot LoadStrictPackage(ChartPack pack, ChartDiff diff)
    {
        // res:// is a Godot VFS; exported audio may exist only as a ResourceLoader remap.
        if (pack.DirPath.StartsWith("res://", StringComparison.Ordinal))
            return LoadStrictVirtual(pack, diff);

        AudioStream? audio = null;
        var loaded = SharedV2Integration.LoadStrict(ProjectSettings.GlobalizePath(pack.DirPath),
            diff.ChartId, (path, bytes, sha256) =>
            {
                audio = Res.DecodeAudioSnapshot(path, bytes, sha256);
                var duration = audio.GetLength();
                return duration > 0.0 ? duration : null;
            }, expectedFormatVersion: ExpectedVersion(pack));
        return new LoadedAudioSnapshot(loaded, audio ??
            throw new InvalidDataException("Strict package loading did not prepare an audio stream."));
    }

    private static int ExpectedVersion(ChartPack pack) => pack.IsV3 ? V2Format.MotionVersion : V2Format.FormatVersion;

    /// <summary>
    /// res:// 包的 v2 加载：全程 Godot FileAccess/ResourceLoader，不碰 System.IO。
    /// 与文件系统版的语义差别只有一处——导出包里音频只剩导入重映射（原始字节不可得），
    /// digest 按空音频计算。desktop 的 res:// 也走这条路，两端身份一致；
    /// 正式分发的谱面包永远从 user:// 加载（文件系统版），digest 含完整音频。
    /// </summary>
    private static LoadedAudioSnapshot LoadStrictVirtual(ChartPack pack, ChartDiff diff)
    {
        string Join(string relative) => $"{pack.DirPath}/{relative}";
        string ReadText(string relative)
        {
            var path = Join(relative);
            if (!Res.WithVirtualFileAccess(() => (!pack.IsV3 || ChartPack.IsUnlinkedV3Resource(path)) &&
                Godot.FileAccess.FileExists(path)))
                throw new InvalidDataException($"v2 package file '{path}' does not exist");
            return Res.WithVirtualFileAccess(() => Godot.FileAccess.GetFileAsString(path));
        }

        var metaJson = ReadText("meta.json");
        var semanticPack = V2JsonDecoder.DecodePack(metaJson, Join("meta.json"));
        if (semanticPack.FormatVersion != ExpectedVersion(pack))
            throw new InvalidDataException("The scanned package format changed; rescan the library before playing.");
        var entry = semanticPack.Charts.FirstOrDefault(item =>
            string.Equals(item.Id, diff.ChartId, StringComparison.Ordinal)) ??
            throw new InvalidDataException(
                $"chart ID '{diff.ChartId}' is not declared by the pack");
        if (pack.IsV3)
            foreach (var declaration in semanticPack.Charts)
                if (!ReferenceEquals(entry, declaration))
                    V2PackageValidator.RequireSupportedChartVersion(semanticPack,
                        V2JsonDecoder.DecodeChart(ReadText(declaration.File), Join(declaration.File)), Join(declaration.File));
        var audio = semanticPack.ResolveAudio(entry);
        var audioPath = Join(audio);
        var loaded = SharedV2Integration.LoadStrict(metaJson, ReadText(entry.File), diff.ChartId,
            ReadOnlySpan<byte>.Empty, audioPath);

        // 与文件系统版相同的跨文件校验，hooks 换成 Godot 虚拟文件系统口径：json 是包内原始
        // 文件（FileAccess 可读），音频/曲绘是导入资源（ResourceLoader 的 remap 可见）。
        AudioStream? stream = null;
        var hooks = new V2PackageValidationHooks
        {
            LoadChart = _ => loaded.SemanticChart,
            FileExists = relative => Res.WithVirtualFileAccess(() =>
                (!pack.IsV3 || ChartPack.IsUnlinkedV3Resource(Join(relative))) &&
                (Godot.FileAccess.FileExists(Join(relative)) || ResourceLoader.Exists(Join(relative)))),
            ValidateResolvedAudio = (_, relative) => stream = Res.LoadAudio(Join(relative)) ??
                throw new InvalidDataException($"Unsupported or undecodable v2 audio '{relative}'."),
            AudioDurationSeconds = _ => stream!.GetLength() is > 0.0 and var duration ? duration : null,
        };
        V2PackageValidator.ValidatePackStructure(semanticPack, hooks, Join("meta.json"));
        V2PackageValidator.ValidateEntry(semanticPack, entry, hooks, sourceName: Join("meta.json"));
        return new LoadedAudioSnapshot(loaded, stream);
    }

    private static LoadedAudioSnapshot LoadLegacyAsV2(ChartPack pack, ChartDiff diff)
    {
        var legacy = DynamixChartLoader.Load(
            pack.ChartPathFor(diff).StartsWith("res://", StringComparison.Ordinal)
                ? Res.WithVirtualFileAccess(() => Godot.FileAccess.GetFileAsString(pack.ChartPathFor(diff)))
                : Godot.FileAccess.GetFileAsString(pack.ChartPathFor(diff)));
        var audioPath = pack.AudioPathFor(diff);
        // res:// 音频在导出包里只剩导入重映射（原始字节不可得）：digest 按空音频计算，
        // desktop 与设备走同一口径；user:// 包使用与解码相同的一次性字节快照。
        var audioBytes = audioPath.StartsWith("res://", StringComparison.Ordinal)
            ? null
            : Godot.FileAccess.GetFileAsBytes(audioPath);
        var loaded = SharedV2Integration.ConvertLegacyPackageChart(legacy,
            audioBytes, pack.Id, diff.ChartId,
            PresetFor(diff.Difficulty), audioPath);
        if (audioBytes is null)
            return new LoadedAudioSnapshot(loaded, null);
        try
        {
            return new LoadedAudioSnapshot(loaded,
                Res.DecodeAudioSnapshot(audioPath, audioBytes, loaded.DigestResult.AudioSha256));
        }
        catch (FlacDecodeException ex)
        {
            throw new InvalidDataException($"Could not decode legacy FLAC audio '{audioPath}'.", ex);
        }
    }

    // preset 由调用方按难度 + 游玩模式（Hardcore 等）解析后传入；shared 侧的 entry.JudgePreset
    // 只反映语义难度，不知道运行时模式，不能直接用作判定预设。
    private static LoadedChart AdaptShared(V2LoadedPackageChart shared, JudgePreset preset, AudioStream? audio)
    {
        var metadata = shared.RuntimeChart.V2Metadata ??
            throw new InvalidDataException("shared v2 adapter omitted runtime metadata");
        var exactTimes = shared.RuntimeChart.AllNotes
            .Where(note => note.V2Metadata != null)
            .ToDictionary(note => note.Id, note => note.V2Metadata!.ExactTime);
        return new LoadedChart
        {
            RuntimeChart = shared.RuntimeChart,
            V2Pack = shared.SemanticPack,
            PackId = shared.PackId,
            ChartId = shared.ChartId,
            RulesetId = shared.RulesetId,
            GameplayDigest = shared.GameplayDigest,
            ResolvedAudioPath = shared.ResolvedAudioPath,
            DecodedAudio = audio,
            NoteCount = shared.NoteCount,
            DurationSec = DerivedMainDuration(shared.SemanticChart, metadata.BpmTimeline) + 2.0,
            Preset = preset,
            SyncAccentRuntimeIds = shared.SyncAccentRuntimeIds,
            SourceIdsByRuntimeId = shared.SourceIdsByRuntimeId,
            ExactTimesByRuntimeId = exactTimes,
            V2Timeline = metadata.BpmTimeline,
            V2Scroll = metadata.ScrollMap,
        };
    }

    private static LoadedChart LoadLegacyDirect(ChartPack pack, ChartDiff diff)
    {
        var chart = DynamixChartLoader.Load(
            Godot.FileAccess.GetFileAsString(pack.ChartPathFor(diff)));
        var preset = PresetFor(diff.Difficulty);
        var plan = JudgePlan.Build(chart, JudgeSettings.ForPreset(preset));
        return new LoadedChart
        {
            RuntimeChart = chart,
            PackId = pack.Id,
            ChartId = diff.ChartId,
            RulesetId = null,
            GameplayDigest = null,
            ResolvedAudioPath = pack.AudioPathFor(diff),
            NoteCount = plan.HeadlineUnitCount,
            DurationSec = plan.EndTime + 2.0,
            Preset = preset,
            SyncAccentRuntimeIds = DeriveLegacySyncAccents(chart),
        };
    }

    internal static IReadOnlySet<int> DeriveLegacySyncAccents(Chart chart)
    {
        var result = new HashSet<int>();
        // GroupBy(double) uses exact binary64 equality. Never use epsilon and never trust baked sync.
        foreach (var group in chart.AllNotes
            .Where(note => note.Type is NoteType.Tap or NoteType.ExTap or
                NoteType.HoldHead or NoteType.MixerHead)
            .GroupBy(note => note.BarTime))
        {
            if (group.Select(note => note.Track).Distinct().Take(2).Count() < 2)
                continue;
            foreach (var tap in group.Where(note => note.Type == NoteType.Tap))
                result.Add(tap.Id);
        }
        return result;
    }

    private static double DerivedMainDuration(V2Chart chart, V2BpmTimeline timeline)
    {
        var latest = 0.0;
        foreach (var (_, note) in chart.AllNotes)
        {
            IEnumerable<ExactBarTime> times = note.Type switch
            {
                V2NoteType.BarLine => [],
                V2NoteType.Hold => new[] { note.Time }.Concat(
                    ((V2PathNote)note).Nodes.Where(node => node.Judge == true)
                        .Select(node => node.Time)),
                V2NoteType.Mixer => [V2MixerTicks.LastTick((V2PathNote)note) ?? note.Time],
                _ => [note.Time],
            };
            foreach (var time in times)
                latest = Math.Max(latest, timeline.ToSeconds(time));
        }
        return latest;
    }

    // 难度 -> 原版实例的映射集中在 shared（JudgeSettings.ResolvePreset）：
    // Hardcore 模式对任何难度强制 Hardcore 实例，其余走难度映射。
    internal static JudgePreset PresetFor(string difficulty) =>
        JudgeSettings.ResolvePreset(difficulty, GameSession.Settings.GameplayMode);
}
