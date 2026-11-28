using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DynamiteUniverse.Shared.Chart.V2;

/// <summary>One same-filesystem rename, or failure. File.Move is allowed to copy+delete across
/// mounts, and a check-then-POSIX-rename is NOT an exclusive create. Neither is an acceptable
/// primitive between the old/new/backup states of an undo journal.</summary>
internal static class WriterAtomicMove
{
    internal static void Move(string from, string to, bool replacePrivateControl = false)
    {
        WriterFiles.CheckChain(from); WriterFiles.CheckChain(to);
        bool ok;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                // WRITE_THROUGH, optional REPLACE_EXISTING only for our own epoch; never COPY_ALLOWED.
                ok = MoveFileExW(Extended(from), Extended(to), 8u | (replacePrivateControl ? 1u : 0u));
            }
            else if (replacePrivateControl) ok = Rename(from, to) == 0;
            else if (OperatingSystem.IsLinux() || OperatingSystem.IsAndroid())
                ok = RenameAt2(-100, from, -100, to, 1) == 0; // AT_FDCWD, RENAME_NOREPLACE
            else if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS())
                ok = RenameExclusive(from, to, 4) == 0; // RENAME_EXCL
            else throw new IOException("This filesystem platform has no supported atomic no-replace rename.");
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        { throw new IOException("The system does not support the atomic rename required for package publication.", e); }
        if (!ok) throw new IOException($"Could not atomically move '{from}' to '{to}'.", new Win32Exception(Marshal.GetLastPInvokeError()));
    }

    private static string Extended(string path) => path.StartsWith(@"\\", StringComparison.Ordinal)
        ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string from, string to, uint flags);

    [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)]
    private static extern int RenameAt2(int oldDir, [MarshalAs(UnmanagedType.LPUTF8Str)] string from,
        int newDir, [MarshalAs(UnmanagedType.LPUTF8Str)] string to, uint flags);

    [DllImport("libc", EntryPoint = "renamex_np", SetLastError = true)]
    private static extern int RenameExclusive([MarshalAs(UnmanagedType.LPUTF8Str)] string from,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string to, uint flags);

    [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
    private static extern int Rename([MarshalAs(UnmanagedType.LPUTF8Str)] string from,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string to);
}
