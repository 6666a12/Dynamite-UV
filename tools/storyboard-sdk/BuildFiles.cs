using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

internal static class BuildFiles
{
    private const int CopyBufferSize = 128 * 1024;

    internal static string LocalFullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("A fully qualified local path is required.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    internal static void RequireNewPath(string path)
    {
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        throw new InvalidDataException("The destination directory already exists (or another filesystem entry occupies it).");
    }

    internal static void Publish(string staging, string destination)
    {
        // POSIX rename() can replace an empty directory. Use exclusive filesystem operations;
        // a precheck alone would leave a race with another publisher creating the destination.
        if (OperatingSystem.IsWindows())
        {
            Directory.Move(staging, destination);
            return;
        }
        try
        {
            var result = OperatingSystem.IsLinux() ? LinuxRenameAt2(-100, staging, -100, destination, 1) :
                OperatingSystem.IsMacOS() ? DarwinRename(staging, destination, 0x4) :
                throw new PlatformNotSupportedException("This platform does not provide SDK directory publication without replacement.");
            if (result != 0)
                throw new IOException("Cannot publish to a new directory without replacing an existing entry.", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
        catch (EntryPointNotFoundException error)
        { throw new IOException("The host does not support atomic directory publication without replacement.", error); }
    }

    [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)]
    private static extern int LinuxRenameAt2(int sourceDir, [MarshalAs(UnmanagedType.LPUTF8Str)] string source,
        int destinationDir, [MarshalAs(UnmanagedType.LPUTF8Str)] string destination, uint flags);

    [DllImport("libc", EntryPoint = "renamex_np", SetLastError = true)]
    private static extern int DarwinRename([MarshalAs(UnmanagedType.LPUTF8Str)] string source,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string destination, uint flags);

    internal static string NewPrivateDirectory(string parent)
    {
        var path = Path.Combine(parent, $".uvsb-build-{Guid.NewGuid():N}");
        RequireNewPath(path);
        // The random name prevents overlapping builds from sharing the same staging paths.
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    internal static void CopyPack(string root, string staging, CancellationToken cancellation)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new Stack<(string Relative, string Source, string Destination)>();
        directories.Push(("", root, staging));
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            while (directories.TryPop(out var current))
            {
                cancellation.ThrowIfCancellationRequested();
                StoryboardLocalFiles.CheckDirectoryChain(current.Source);
                foreach (var source in Directory.EnumerateFileSystemEntries(current.Source))
                {
                    cancellation.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(source);
                    var relative = current.Relative.Length == 0 ? name : current.Relative + "/" + name;
                    StoryboardLocalFiles.ValidatePath(relative, null);
                    if (relative.Equals("storyboard", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The input package already contains a storyboard entry. The SDK does not merge or overwrite it.");
                    if (!paths.Add(relative)) throw new InvalidDataException($"Case-colliding package path '{relative}'.");
                    var attributes = File.GetAttributes(source);
                    if ((attributes & (FileAttributes.Device | FileAttributes.ReparsePoint)) != 0)
                        throw new InvalidDataException($"Package path '{relative}' cannot be a link or device.");
                    var destination = Path.Combine(current.Destination, name);
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        Directory.CreateDirectory(destination);
                        directories.Push((relative, source, destination));
                    }
                    else CopyRegular(source, destination, buffer, cancellation);
                }
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    internal static void CopyRegular(string source, string destination, long maxBytes, CancellationToken cancellation)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try { CopyRegular(source, destination, buffer, cancellation, maxBytes, allowEmpty: false); }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static void CopyRegular(string source, string destination, byte[] buffer, CancellationToken cancellation,
        long maxBytes = long.MaxValue, bool allowEmpty = true)
    {
        cancellation.ThrowIfCancellationRequested();
        using var input = StoryboardLocalFiles.OpenRegular(source, maxBytes, out var remaining, allowEmpty);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        while (remaining > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            var count = (int)Math.Min(CopyBufferSize, remaining);
            input.ReadExactly(buffer.AsSpan(0, count));
            cancellation.ThrowIfCancellationRequested();
            output.Write(buffer.AsSpan(0, count));
            remaining -= count;
        }
        cancellation.ThrowIfCancellationRequested();
        if (input.ReadByte() != -1) throw new InvalidDataException("A local file changed size during snapshotting.");
    }

    internal static V2ResolvedChart OpenChart(string root, string id)
    {
        const string Meta = "meta.json";
        var pack = V2JsonDecoder.DecodePack(Read(Meta, StoryboardValidation.MaxMetaBytes), Meta);
        var selected = pack.Charts.FirstOrDefault(entry => StringComparer.Ordinal.Equals(entry.Id, id)) ??
            throw new V2DiagnosticException(Meta, "/charts", $"No chart with the exact ID '{id}'.");
        var hooks = new V2PackageValidationHooks
        {
            // CopyPack made a link-free snapshot. A directory here is a missing file,
            // so let the validator report its declaring metadata field.
            FileExists = path => File.Exists(Path.Combine(root, path)),
            LoadChart = entry => V2JsonDecoder.DecodeChart(Read(entry.File, StoryboardValidation.MaxChartBytes), entry.File),
            AudioDurationSeconds = Probe,
        };
        V2PackageValidator.ValidatePackStructure(pack, hooks);
        return V2PackageValidator.ValidateEntry(pack, selected, hooks);

        byte[] Read(string path, int limit)
        {
            try { return StoryboardLocalFiles.Read(StoryboardLocalFiles.SafePath(root, path), limit); }
            catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
            { throw new V2DiagnosticException(path, "/", error.Message, error); }
        }

        double? Probe(string path)
        {
            try
            {
                using var stream = StoryboardLocalFiles.Open(StoryboardLocalFiles.SafePath(root, path), int.MaxValue, out _);
                return V2BuiltInAudioProbe.ProbeStream(stream, path).DurationSeconds;
            }
            catch (Exception error) when (StoryboardAttachmentException.IsReadFailure(error))
            { throw new V2DiagnosticException(path, "/", error.Message, error); }
        }
    }
}
