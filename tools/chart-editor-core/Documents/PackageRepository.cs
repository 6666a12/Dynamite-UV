using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Safe authoring open for local v2 directories. This is not a playability or publishing check.</summary>
public static class EditorPackageRepository
{
    public static EditorDocument Open(string packageDirectory) => EditorDiskBaseline.Capture(packageDirectory).OpenDocument();

    internal static EditorPackageImage ReadImage(string root)
    {
        V2PackageWriter.ValidateDirectoryTree(root);
        var metaPath = V2PackageWriter.ResolveRegularFile(root, "meta.json");
        var pack = V2JsonDecoder.DecodePackFile(metaPath);
        var resolved = V2PackageValidator.Validate(pack, new V2PackageValidationHooks
        {
            Editable = true,
            LoadChart = entry => V2JsonDecoder.DecodeChartFile(
                V2PackageWriter.ResolveRegularFile(root, entry.File), requireMainJudgement: false),
            FileExists = relative => IsRegularFile(root, relative),
            ValidateResolvedAudio = (_, relative) =>
            {
                V2PackageWriter.ResolveRegularFile(root, relative);
            },
        }, metaPath);
        var charts = resolved.ToDictionary(item => item.Entry.Id, item => item.Chart,
            StringComparer.Ordinal);
        return new EditorPackageImage(pack, charts);
    }

    [Obsolete("Use EditorProjectDraftFactory.Create with EditorProjectDraftRequest.")]
    public static EditorDocument CreateEmpty(string packId, string chartId, string title,
        string artist, string audioPath = "audio.wav")
    {
        var entry = new V2ChartEntry
        {
            Id = chartId,
            Difficulty = V2Difficulty.Hard,
            Unrated = true,
            Charters = ["Unknown"],
            File = $"charts/{chartId}.json",
        };
        var pack = new V2Pack
        {
            Id = packId,
            Revision = 1,
            Title = title,
            Artist = artist,
            Audio = audioPath,
            Charts = [entry],
        };
        var chart = new V2Chart
        {
            ChartId = chartId,
            AudioOffsetSec = 0,
            Bpms = [new V2BpmEvent(ExactBarTime.Zero, 150)],
            NotesLeft = [],
            NotesCenter = [],
            NotesRight = [],
        };
        return EditorDocument.FromPackage(null, pack,
            new Dictionary<string, V2Chart>(StringComparer.Ordinal) { [chartId] = chart });
    }

    private static bool IsRegularFile(string root, string relative)
    {
        try
        {
            _ = V2PackageWriter.ResolveRegularFile(root, relative);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}
