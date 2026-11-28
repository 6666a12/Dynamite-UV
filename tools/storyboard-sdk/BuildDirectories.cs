using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using DynamiteUniverse.Shared.Storyboard;
using Microsoft.Win32.SafeHandles;

namespace DynamiteUniverse.Storyboard.Sdk;

internal static class BuildDirectories
{
    internal static void RequireOutside(string root, string parent, string destination, string description)
    {
        if (StoryboardLocalFiles.Within(root, destination) || WithinEitherCase(root, destination) || OperatingSystem.IsWindows() &&
            WithinEitherCase(WindowsFinalPath(root, 1), WindowsFinalPath(parent, 1)))
            throw new InvalidDataException($"Destination cannot be inside the {description}.");
    }

    private static bool WithinEitherCase(string root, string path) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    // Only for SDK-owned demo/test paths and best-effort author source locations. Build inputs
    // must be checked as supplied; following a link here must not replace CheckDirectoryChain.
    internal static string PhysicalPath(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            const string prefix = "\\\\?\\";
            var resolved = WindowsFinalPath(path, 0);
            const string uncPrefix = prefix + "UNC\\";
            if (resolved.StartsWith(uncPrefix, StringComparison.OrdinalIgnoreCase)) return "\\\\" + resolved[uncPrefix.Length..];
            return resolved.StartsWith(prefix, StringComparison.Ordinal) ? resolved[prefix.Length..] : resolved;
        }
        var native = UnixRealPath(path, IntPtr.Zero);
        if (native == IntPtr.Zero)
            throw new IOException($"Cannot resolve directory '{path}'.", new Win32Exception(Marshal.GetLastPInvokeError()));
        try { return Marshal.PtrToStringUTF8(native)!; }
        finally { UnixFree(native); }
    }

    private static string WindowsFinalPath(string path, uint volumeName)
    {
        // A normalized handle path expands each existing 8.3 component. For containment use
        // a volume GUID (VOLUME_NAME_GUID), rather than depending on drive-letter spelling.
        const uint shareReadWriteDelete = 7, openExisting = 3, backupSemantics = 0x02000000;
        var nativePath = path.Length < 260 ? path : "\\\\?\\" + path;
        using var handle = WindowsOpen(nativePath, 0, shareReadWriteDelete, IntPtr.Zero, openExisting, backupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
            throw new IOException($"Cannot open directory '{path}'.", new Win32Exception(Marshal.GetLastPInvokeError()));
        var result = new StringBuilder(512);
        while (true)
        {
            var length = WindowsGetFinalPath(handle, result, (uint)result.Capacity, volumeName);
            if (length == 0)
                throw new IOException($"Cannot resolve directory '{path}'.", new Win32Exception(Marshal.GetLastPInvokeError()));
            if (length < result.Capacity) return result.ToString();
            result.EnsureCapacity(checked((int)length + 1));
        }
    }

    internal static void Cleanup(string path)
    {
        for (var attempt = 0; ; ++attempt)
        {
            try { Directory.Delete(path, recursive: true); return; }
            catch (DirectoryNotFoundException) { return; }
            catch (IOException) when (OperatingSystem.IsWindows() && attempt < 2)
            {
                // A just-closed file can briefly stay open in another process on Windows.
                Thread.Sleep(20);
            }
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle WindowsOpen(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint WindowsGetFinalPath(SafeFileHandle handle, StringBuilder path, uint length, uint flags);

    [DllImport("libc", EntryPoint = "realpath", SetLastError = true)]
    private static extern IntPtr UnixRealPath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr output);

    [DllImport("libc", EntryPoint = "free")]
    private static extern void UnixFree(IntPtr address);
}
