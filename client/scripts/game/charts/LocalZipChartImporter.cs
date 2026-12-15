using DynamiteUniverse.Shared.IO;
using Godot;

namespace DynamiteUniverse.Game;

internal sealed class LocalZipChartImporter : IDisposable
{
    private readonly string _work = ProjectSettings.GlobalizePath($"user://chart-import-staging/import-{Guid.NewGuid():N}");
    private string Staging => Path.Combine(_work, "pack");

    public ChartPack Prepare(string source, CancellationToken cancellation)
    {
        Directory.CreateDirectory(_work);
        // Android SAF returns a content URI. Only our own temporary copy is disposable.
        if (source.StartsWith("content://", StringComparison.Ordinal))
        {
            var copy = Path.Combine(_work, "selected.zip");
            CopyDocument(source, copy, cancellation);
            source = copy;
        }

        try
        {
            SafePackageArchive.Extract(source, Staging, cancellation, allowSingleTopLevelFolder: true);
        }
        catch (InvalidDataException exception)
        {
            GD.PushWarning($"ZIP import: {exception.Message}");
            throw new InvalidDataException("请检查 ZIP 是否完整，且只包含一个带 meta.json 的谱包。", exception);
        }

        var pack = ChartPack.Load(Staging) ??
            throw new InvalidDataException("谱包信息无效或版本不受支持。请选择 legacy 或 v2 谱包。");
        foreach (var chart in pack.Charts)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                var loaded = ChartLoadService.Load(pack, chart, ChartLoadMode.Default);
                if (loaded.DecodedAudio is null && Res.LoadAudio(pack.AudioPathFor(chart)) is null)
                    throw new InvalidDataException("Invalid chart audio");
            }
            catch (Exception exception)
            {
                GD.PushWarning($"ZIP chart validation: {exception.Message}");
                throw new InvalidDataException($"差分「{chart.ChartId}」无法加载，请检查谱面和音频。", exception);
            }
        }
        return pack;
    }

    private static void CopyDocument(string uri, string destination, CancellationToken cancellation)
    {
        using var input = Godot.FileAccess.Open(uri, Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException("无法读取所选文件。");
        using var output = new FileStream(destination, FileMode.CreateNew, System.IO.FileAccess.Write);
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            var bytes = input.GetBuffer(65536);
            if (input.GetError() is not (Error.Ok or Error.FileEof))
                throw new IOException("读取 ZIP 时出错。");
            if (bytes.Length == 0) break;
            if (output.Length + bytes.Length > SafePackageArchive.MaxArchive)
                throw new InvalidDataException("ZIP 大小不能超过 128 MiB。");
            output.Write(bytes);
        }
    }

    public void Install(ChartPack pack)
    {
        if (ChartPack.ScanAll().Any(existing => string.Equals(existing.Id, pack.Id, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException($"曲包 ID「{pack.Id}」已存在，未覆盖现有曲包。");

        var library = ProjectSettings.GlobalizePath("user://charts");
        Directory.CreateDirectory(library);
        Directory.Move(Staging, Path.Combine(library, Path.GetFileName(_work)));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_work)) Directory.Delete(_work, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"ZIP staging cleanup: {exception.Message}");
        }
    }
}
