using Godot;
using GFile = Godot.FileAccess;

namespace DynamiteUniverse.Ui;

/// <summary>Storage for an already rendered PNG. Cancellation never changes the score or upload.</summary>
internal static class ScoreImageStorage
{
    internal static string? DesktopDirectory { get; set; }

    // A null destination means the user dismissed the system picker.
    internal static async Task<string?> Save(byte[] png)
    {
        string name = $"DU-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Time.GetTicksUsec()}.png";
#if GODOT_IOS
        await IosScorePhotos.Append(png);
        return "系统相册";
#else
        if (OS.HasFeature("android"))
        {
            // ACTION_CREATE_DOCUMENT grants access to this destination only. A content URI
            // cannot be passed to System.IO and need not correspond to a filesystem path.
            string? uri = await PickAndroidDestination(name);
            if (uri == null) return null;
            WriteDocument(uri, png);
            return "所选位置";
        }
        var home = DesktopDirectory ?? OS.GetSystemDir(OS.SystemDir.Pictures);
        if (string.IsNullOrWhiteSpace(home)) throw new IOException("无法访问图片目录");
        var folder = Path.Combine(home, "Dynamite Universe");
        Directory.CreateDirectory(folder);
        using var file = new FileStream(Path.Combine(folder, name), FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None);
        await file.WriteAsync(png);
        return "图片 / Dynamite Universe";
#endif
    }

    private static Task<string?> PickAndroidDestination(string name)
    {
        var target = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = DisplayServer.FileDialogShow("保存成绩图", OS.GetSystemDir(OS.SystemDir.Pictures, true), name,
            false, DisplayServer.FileDialogMode.SaveFile, ["*.png ; PNG ; image/png"],
            Callable.From<bool, string[], int>((ok, paths, _) =>
            {
                if (!ok) target.TrySetResult(null);
                else if (paths.Length == 1 && paths[0].StartsWith("content://", StringComparison.Ordinal))
                    target.TrySetResult(paths[0]);
                else target.TrySetException(new IOException("未取得系统文件授权"));
            }));
        if (error != Error.Ok) target.TrySetException(new IOException($"无法打开图片保存位置 ({error})"));
        return target.Task;
    }

    internal static void WriteDocument(string destination, byte[] png)
    {
        using var file = GFile.Open(destination, GFile.ModeFlags.Write);
        if (file == null)
        {
            var error = GFile.GetOpenError();
            if (error == Error.FileNoPermission) throw new UnauthorizedAccessException();
            throw new IOException($"无法创建成绩图 ({error})");
        }
        if (!file.StoreBuffer(png)) throw new IOException("图片写入不完整");
        file.Flush();
        if (file.GetError() != Error.Ok) throw new IOException($"图片写入失败 ({file.GetError()})");
    }
}
