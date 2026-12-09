using System.Text.Json;
using Godot;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Shared.Score;

namespace DynamiteUniverse.Game;

public enum ChartPackageFormat
{
    Legacy,
    V2,
    V3,
}

public enum ChartLoadMode
{
    Default,
    LegacyDirect,
    V2,
}

/// <summary>Optional preview interval inherited from either the pack or chart entry.</summary>
public readonly record struct ChartPreview(double StartSec, double DurationSec);

/// <summary>Format-neutral metadata for one playable chart entry.</summary>
public sealed class ChartDiff
{
    public required string ChartId { get; init; }
    public required string Difficulty { get; init; }
    public string? DifficultyKey { get; init; }
    public required string Display { get; init; }
    public int? Level { get; init; }
    public bool Unrated { get; init; }
    public required string File { get; init; }
    public IReadOnlyList<string> Charters { get; init; } = [];
    public string? Audio { get; init; }
    public ChartPreview? Preview { get; init; }

    /// <summary>Compatibility alias used by the current HUD and legacy ScoreStore.</summary>
    public string Diff => Difficulty;

    public string CharterDisplay => Charters.Count == 0 ? "-" : string.Join(", ", Charters);

    /// <summary>
    /// ScoreStore is still owned by the legacy client. Keep its old difficulty key for legacy
    /// packages, while v2 callers can at least avoid custom-difficulty display-key collisions.
    /// </summary>
    public string LegacyScoreKey(ChartPackageFormat format) =>
        format == ChartPackageFormat.Legacy ? Difficulty : ChartId;
}

/// <summary>
/// Runtime chart data grouped by responsibility: the compatibility graph, optional strict-v2 timing
/// capability, and stable score identity. Godot callers should not depend on semantic source records.
/// </summary>
public sealed class LoadedChart
{
    public required Chart RuntimeChart { get; init; }
    public V2Pack? V2Pack { get; init; }
    public required string PackId { get; init; }
    public required string ChartId { get; init; }
    public string? RulesetId { get; init; }
    public string? GameplayDigest { get; init; }
    public required string ResolvedAudioPath { get; init; }
    /// <summary>
    /// The decoded stream captured while this chart was validated. For local v2 packages this is the
    /// same byte snapshot that fed the Gameplay Digest; callers must prefer it over resolving the
    /// path again, otherwise a same-name recording replacement can pair a new identity with old bytes.
    /// </summary>
    internal AudioStream? DecodedAudio { get; init; }
    public required int NoteCount { get; init; }
    public required double DurationSec { get; init; }
    public required JudgePreset Preset { get; init; }
    public required IReadOnlySet<int> SyncAccentRuntimeIds { get; init; }
    public IReadOnlyDictionary<int, string> SourceIdsByRuntimeId { get; init; } =
        new Dictionary<int, string>();
    public IReadOnlyDictionary<int, ExactBarTime> ExactTimesByRuntimeId { get; init; } =
        new Dictionary<int, ExactBarTime>();
    public DynamiteUniverse.Shared.Chart.V2.V2BpmTimeline? V2Timeline { get; init; }
    public DynamiteUniverse.Shared.Chart.V2.V2ScrollMap? V2Scroll { get; init; }

    public bool TryGetScoreIdentity(out ScoreIdentity identity)
    {
        if (RulesetId is { Length: > 0 } rulesetId &&
            GameplayDigest is { Length: > 0 } gameplayDigest)
        {
            identity = new ScoreIdentity(PackId, ChartId, rulesetId, gameplayDigest);
            return true;
        }
        identity = default;
        return false;
    }
}

/// <summary>
/// Chart package directory. Metadata parsing is format-specific, while loading is delegated to
/// ChartLoadService. Unknown explicit package formats or versions fail closed.
/// </summary>
public sealed class ChartPack
{
    public const string V2PackFormat = "dynamite-uv-pack";
    public const int V2FormatVersion = 2;
    public static readonly string[] DiffOrder =
        { "casual", "normal", "hard", "mega", "giga", "tech", "custom" };

    public required ChartPackageFormat PackageFormat { get; init; }
    public string? Format { get; init; }
    public int? FormatVersion { get; init; }
    public long? Revision { get; init; }
    public required string Id { get; init; }
    public DynamiteUniverse.Network.InstalledRelease? Installation { get; internal set; }
    public string LibraryId => Installation is { } entry ? "online:" + entry.InstallationId.ToString("N") : "local:" + Id;
    public string SourceLabel => Installation is { } entry ? $"{entry.ServerName} · {entry.Source.Address}" : "";
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string DirPath { get; init; }
    public string? Audio { get; init; }
    public string Cover { get; init; } = "";
    public ChartPreview? Preview { get; init; }
    public List<ChartDiff> Charts { get; init; } = new();

    public bool IsV2 => PackageFormat == ChartPackageFormat.V2;
    public bool IsV3 => PackageFormat == ChartPackageFormat.V3;
    internal bool HasStrictFormat => IsV2 || IsV3;
    internal string? ApprovedV3ScanRoot { get; init; }

    internal void RequireV3LocalApproval()
    {
        if (ApprovedV3ScanRoot is not { } root || Installation is not null ||
            !CanLoadV3FromScan(root, DirPath))
            throw new InvalidDataException("v3 is enabled only for manually scanned Editor/Internal local packages.");
    }
    public string Charter => Charts.SelectMany(chart => chart.Charters).Distinct()
        .DefaultIfEmpty("-").Aggregate((a, b) => $"{a}, {b}");

    public string ChartPathFor(ChartDiff diff) => ResolveLegacyRegularFile(diff.File, "chart");
    public string AudioPathFor(ChartDiff diff) => ResolveLegacyRegularFile(
        diff.Audio ?? Audio ?? throw new InvalidDataException(
            $"Package '{Id}' chart '{diff.ChartId}' has no resolved audio."), "audio");
    public string? CoverPath => Cover.Length > 0 && (!IsV3 || V3CoverIsSafe()) ? ResolvePath(Cover) : null;

    private bool V3CoverIsSafe() => Installation is null &&
        CanLoadV3FromScan(ApprovedV3ScanRoot ?? "", DirPath) &&
        (!DirPath.StartsWith("res://", StringComparison.Ordinal) || IsUnlinkedV3Resource(DirPath + "/" + Cover)) &&
        IsLegacyRegularFile(DirPath, JoinPath(DirPath, Cover), out _);
    public ChartPreview? PreviewFor(ChartDiff diff) => diff.Preview ?? Preview;

    public ChartDiff? DiffOf(string difficulty) =>
        Charts.FirstOrDefault(chart => chart.Difficulty == difficulty);
    public ChartDiff? ChartOf(string chartId) =>
        Charts.FirstOrDefault(chart => chart.ChartId == chartId);

    public LoadedChart LoadChart(ChartDiff diff, ChartLoadMode mode = ChartLoadMode.Default) =>
        ChartLoadService.Load(this, diff, mode);

    public bool TryLoadChart(ChartDiff diff, out LoadedChart? loaded,
        ChartLoadMode mode = ChartLoadMode.Default)
    {
        try
        {
            loaded = LoadChart(diff, mode);
            return true;
        }
        catch (Exception e)
        {
            loaded = null;
            GD.PushWarning($"ChartPack: loading {Id}/{diff.ChartId} failed: {e.Message}");
            return false;
        }
    }

    /// <summary>Derived gameplay duration; never reads legacy Baked_TotalMainNote.</summary>
    public double LoadDurationSec(ChartDiff diff) => LoadChart(diff).DurationSec;

    /// <summary>Derived main judgement count; never reads legacy Baked_TotalMainNote.</summary>
    public int LoadNoteCount(ChartDiff diff) => LoadChart(diff).NoteCount;

    public static List<ChartPack> ScanAll() => ChartCatalog.ScanAll();

    public static ChartPack? Load(string dirPath) => Load(dirPath, null);

    internal static ChartPack? LoadFromLocalScan(string root, string name)
    {
        if (!IsSingleDirectoryName(name)) return null;
        return Load($"{root}/{name}", root);
    }

    // Explicit verification may use the very same roots as the local catalogue; it cannot
    // opt an arbitrary disk path, installed package or Public build into the v3 runtime.
    internal static ChartPack? LoadForLocalVerification(string path)
    {
        var separator = path.LastIndexOf('/');
        var root = separator < 0 ? null : path[..separator];
        return Load(path, root is "user://charts" or "res://testdata/packs" ? root : null);
    }

    private static bool IsSingleDirectoryName(string name) => name.Length > 0 &&
        name is not ("." or "..") && name.IndexOfAny(['/', '\\', ':', '\0']) < 0;

    private static bool CanLoadV3FromScan(string root, string directory)
    {
        if (!IsEditorOrInternal || OS.HasFeature("public_release") ||
            root is not ("user://charts" or "res://testdata/packs") ||
            !directory.StartsWith(root + "/", StringComparison.Ordinal) ||
            !IsSingleDirectoryName(directory[(root.Length + 1)..]))
            return false;
        if (root == "res://testdata/packs") return IsUnlinkedV3Resource(directory + "/meta.json");

        var globalUserRoot = ProjectSettings.GlobalizePath("user://");
        return ValidateLegacyDirectoryChain(globalUserRoot, ProjectSettings.GlobalizePath(directory + "/meta.json"), out _) &&
            IsLegacyRegularFile(directory, directory + "/meta.json", out _);
    }

    internal static bool IsUnlinkedV3Resource(string path)
    {
        if (!path.StartsWith("res://", StringComparison.Ordinal)) return false;
        var parts = path[6..].Split('/');
        var directory = "res://";
        for (var i = 0; i < parts.Length; i++)
        {
            if (!IsSingleDirectoryName(parts[i])) return false;
            using var parent = DirAccess.Open(directory);
            if (parent is null || parent.IsLink(parts[i])) return false;
            directory += parts[i] + "/";
        }
        return true;
    }

    private static ChartPack? Load(string dirPath, string? localScanRoot)
    {
        var metaPath = JoinPath(dirPath, "meta.json");
        if (!Godot.FileAccess.FileExists(metaPath))
            return null;
        try
        {
            var metaBytes = Godot.FileAccess.GetFileAsBytes(metaPath);
            using var doc = JsonDocument.Parse(metaBytes);

            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("meta.json root must be an object.");

            var hasFormat = root.TryGetProperty("format", out var formatElement);
            var hasVersion = root.TryGetProperty("formatVersion", out var versionElement);
            string? declaredFormat = hasFormat && formatElement.ValueKind == JsonValueKind.String
                ? formatElement.GetString()
                : null;
            int? declaredVersion = hasVersion && versionElement.ValueKind == JsonValueKind.Number &&
                versionElement.TryGetInt32(out var parsedVersion)
                ? parsedVersion
                : null;
            ChartPackageFormat packageFormat;
            if (hasFormat || hasVersion)
            {
                if (declaredFormat != V2PackFormat || declaredVersion is not (V2FormatVersion or V2Format.MotionVersion))
                    throw new InvalidDataException(
                        $"unsupported explicit format/version '{declaredFormat ?? "<invalid>"}'/" +
                        $"'{declaredVersion?.ToString() ?? "<invalid>"}'");
                if (declaredVersion == V2Format.MotionVersion &&
                    (localScanRoot is null || !CanLoadV3FromScan(localScanRoot, dirPath)))
                    throw new InvalidDataException("v3 is enabled only for manually scanned Editor/Internal local packages.");
                packageFormat = declaredVersion == V2Format.MotionVersion ? ChartPackageFormat.V3 : ChartPackageFormat.V2;
            }
            else
            {
                packageFormat = ChartPackageFormat.Legacy;
            }

            if (packageFormat != ChartPackageFormat.Legacy)
            {
                var strictPack = V2JsonDecoder.DecodePack(metaBytes, metaPath);
                return V2ChartMetadataAdapter.ToChartPack(dirPath, strictPack,
                    packageFormat == ChartPackageFormat.V3 ? localScanRoot : null);
            }

            var packAudio = LegacyChartMetadata.OptionalString(root, "audio");
            var charts = LegacyChartMetadata.ParseCharts(root,
                LegacyChartMetadata.OptionalString(root, "charter"), packAudio);
            if (charts.Count == 0)
                throw new InvalidDataException("package has no chart entries");

            // Legacy keeps its established tier order. V2 preserves the recommended charts[] order.
            charts = charts.OrderBy(chart =>
            {
                var index = Array.IndexOf(DiffOrder, chart.Difficulty);
                return index >= 0 ? index : int.MaxValue;
            }).ToList();

            var legacyCover = LegacyChartMetadata.OptionalString(root, "cover") ?? "";
            if (legacyCover.Length > 0 &&
                !IsSafeLegacyPackagePath(dirPath, legacyCover, out var coverReason))
            {
                GD.PushWarning(
                    $"ChartPack: ignoring unsafe optional legacy cover in {metaPath}: {coverReason}");
                legacyCover = "";
            }
            ValidateLegacyResourcePaths(dirPath, packAudio, charts);

            return new ChartPack
            {
                PackageFormat = ChartPackageFormat.Legacy,
                Format = declaredFormat,
                FormatVersion = declaredVersion,
                Revision = LegacyChartMetadata.OptionalInt64(root, "revision"),
                Id = LegacyChartMetadata.RequiredString(root, "id"),
                Title = LegacyChartMetadata.RequiredString(root, "title"),
                Artist = LegacyChartMetadata.OptionalString(root, "artist") ?? "-",
                DirPath = dirPath.TrimEnd('/', '\\'),
                Audio = packAudio,
                Cover = legacyCover,
                Preview = LegacyChartMetadata.OptionalPreview(root, "preview"),
                Charts = charts,
            };
        }
        catch (Exception e)
        {
            GD.PushWarning($"ChartPack: parsing {metaPath} failed: {e.Message}");
            return null;
        }
    }

    public static bool IsEditorOrInternal => ChartCatalog.IsEditorOrInternal;

    private string ResolvePath(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
            throw new InvalidDataException($"Package '{Id}' contains an empty path.");
        if (PackageFormat == ChartPackageFormat.Legacy &&
            !IsSafeLegacyPackagePath(DirPath, relative, out var reason))
        {
            throw new InvalidDataException(
                $"Package '{Id}' contains an unsafe path '{relative}': {reason}");
        }
        return JoinPath(DirPath, relative);
    }

    private string ResolveLegacyRegularFile(string relative, string label)
    {
        var path = ResolvePath(relative);
        if (PackageFormat == ChartPackageFormat.Legacy &&
            !IsLegacyRegularFile(DirPath, path, out var reason))
        {
            throw new InvalidDataException(
                $"Package '{Id}' {label} path '{relative}' is not a regular file: {reason}");
        }
        return path;
    }

    private static void ValidateLegacyResourcePaths(string packageDirectory, string? packAudio,
        IReadOnlyList<ChartDiff> charts)
    {
        if (packAudio is { } audioPath &&
            !IsSafeLegacyPackagePath(packageDirectory, audioPath, out var audioReason))
        {
            throw new InvalidDataException($"package audio path is unsafe: {audioReason}");
        }
        foreach (var chart in charts)
        {
            if (!IsSafeLegacyPackagePath(packageDirectory, chart.File, out var fileReason))
                throw new InvalidDataException(
                    $"chart '{chart.ChartId}' file path is unsafe: {fileReason}");
            if (chart.Audio is { } chartAudio &&
                !IsSafeLegacyPackagePath(packageDirectory, chartAudio, out var chartAudioReason))
            {
                throw new InvalidDataException(
                    $"chart '{chart.ChartId}' audio path is unsafe: {chartAudioReason}");
            }
        }
    }

    private static bool IsLegacyRegularFile(string packageDirectory, string path,
        out string reason)
    {
        // res:// 是只读虚拟文件系统（导出包里是 PCK 内容），不存在目录逃逸/链接伪装，
        // 且音频/图片在导出后只剩导入重映射（原始文件不在包内）——存在性必须同时问
        // FileAccess（原始文件）与 ResourceLoader（导入资源），System.IO 一律不可见。
        if (path.StartsWith("res://", StringComparison.Ordinal))
        {
            var exists = Godot.FileAccess.FileExists(path) || ResourceLoader.Exists(path);
            reason = exists ? string.Empty : "file does not exist";
            return exists;
        }
        var global = ProjectSettings.GlobalizePath(path);
        if (!ValidateLegacyDirectoryChain(ProjectSettings.GlobalizePath(packageDirectory), global, out reason))
            return false;
        if (!Godot.FileAccess.FileExists(path))
        {
            reason = "file does not exist";
            return false;
        }
        if (System.IO.File.Exists(global))
        {
            var info = new System.IO.FileInfo(global);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget is not null)
            {
                reason = "file is a reparse point";
                return false;
            }
        }
        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Rejects a legacy resource when its package root or any existing parent directory is a
    /// junction/symlink. Checking only the leaf file still allows a regular file reached through
    /// an unsafe parent link to escape the package directory.
    /// </summary>
    private static bool ValidateLegacyDirectoryChain(string packageDirectory, string candidate,
        out string reason)
    {
        var root = Path.GetFullPath(packageDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parentPath = Path.GetDirectoryName(Path.GetFullPath(candidate));
        if (parentPath is null)
        {
            reason = "resource has no parent directory";
            return false;
        }

        var current = new DirectoryInfo(parentPath);
        while (current is not null)
        {
            var currentPath = current.FullName.TrimEnd(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            if (!currentPath.StartsWith(root + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(currentPath, root, StringComparison.OrdinalIgnoreCase))
            {
                reason = "resolved path escapes the package root";
                return false;
            }
            if (current.LinkTarget is not null ||
                (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                reason = $"parent directory is a reparse point: {current.Name}";
                return false;
            }
            if (string.Equals(currentPath, root, StringComparison.OrdinalIgnoreCase))
            {
                reason = string.Empty;
                return true;
            }
            current = current.Parent;
        }

        reason = "package root could not be reached";
        return false;
    }

    private static bool IsSafeLegacyPackagePath(string packageDirectory, string path,
        out string reason)
    {
        if (string.IsNullOrEmpty(path))
        {
            reason = "path is empty";
            return false;
        }
        if (path.Length > 512 || path.Contains('\0'))
        {
            reason = "path is too long or contains a NUL character";
            return false;
        }
        if (path.Contains('\\'))
        {
            reason = "backslashes are not allowed";
            return false;
        }
        if (path.StartsWith('/') || path.EndsWith('/'))
        {
            reason = "absolute paths and empty path segments are not allowed";
            return false;
        }
        if (path.Contains(':') || Uri.TryCreate(path, UriKind.Absolute, out _))
        {
            reason = "URI schemes and drive-qualified paths are not allowed";
            return false;
        }
        if (path.Split('/').Any(segment => segment.Length == 0 || segment is "." or ".."))
        {
            reason = "empty, '.' and '..' path segments are not allowed";
            return false;
        }

        var root = Path.GetFullPath(ProjectSettings.GlobalizePath(packageDirectory));
        var candidate = Path.GetFullPath(Path.Combine(root,
            path.Replace('/', Path.DirectorySeparatorChar)));
        var rootedPrefix = root.TrimEnd(Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(rootedPrefix, StringComparison.OrdinalIgnoreCase))
        {
            reason = "resolved path escapes the package root";
            return false;
        }

        if (!ValidateLegacyDirectoryChain(root, candidate, out reason))
            return false;

        reason = string.Empty;
        return true;
    }

    private static string JoinPath(string directory, string relative) =>
        $"{directory.TrimEnd('/', '\\')}/{relative.TrimStart('/', '\\')}";
}
