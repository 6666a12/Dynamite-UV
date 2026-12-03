using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Mounted local attachments are link-free regular files; metadata and media use their own bounds.</summary>
internal static class StoryboardLocalFiles
{
    internal static bool Within(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative != ".." && !Path.IsPathRooted(relative) &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    internal static void CheckDirectoryChain(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith("\\\\", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal))
            throw new InvalidDataException("Storyboard requires an absolute local directory");
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
            CheckAttributes(directory.FullName, directory: true);
    }

    internal static string SafePath(string directory, string relative, string? extension = null)
    {
        var segments = ValidatePath(relative, extension);
        var path = directory;
        for (var i = 0; i < segments.Length; ++i)
        {
            path = Path.Combine(path, segments[i]);
            CheckAttributes(path, directory: i < segments.Length - 1);
        }
        return path;
    }

    internal static string[] ValidatePath(string relative, string? extension)
    {
        var segments = relative.Split('/');
        if (relative.Length is 0 or > 1024 || extension is not null && !relative.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
            segments.Any(segment => segment.Length is 0 or > 255 || segment is "." or ".." ||
                segment[0] == ' ' || segment[^1] is '.' or ' ' || IsDeviceName(segment) ||
                segment.IndexOfAny(['\\', ':', '<', '>', '"', '|', '?', '*']) >= 0 || InvalidCharacters(segment)))
            throw new InvalidDataException($"Unsafe {(extension is null ? "pack" : $"Storyboard {extension}")} path '{relative}'");
        return segments;
    }

    private static bool InvalidCharacters(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(text, out var rune, out var length) != System.Buffers.OperationStatus.Done ||
                Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return true;
            text = text[length..];
        }
        return false;
    }

    private static bool IsDeviceName(string segment)
    {
        var dot = segment.IndexOf('.');
        var name = (dot < 0 ? segment : segment[..dot]).TrimEnd(' ').ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal)) &&
            name[3] is >= '0' and <= '9' or '\u00b9' or '\u00b2' or '\u00b3';
    }

    private static void CheckAttributes(string path, bool directory)
    {
        var attributes = File.GetAttributes(path);
        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0 ||
            ((attributes & FileAttributes.Directory) != 0) != directory)
            throw new InvalidDataException($"Unexpected path type or link in Storyboard attachment: '{path}'");
    }

    internal static FileStream Open(string path, int maxBytes, out int length)
    {
        var stream = OpenRegular(path, maxBytes, out var size, allowEmpty: false);
        length = (int)size;
        return stream;
    }

    internal static FileStream OpenRegular(string path, long maxBytes, out long length, bool allowEmpty = true)
    {
        CheckAttributes(path, directory: false);
        // Normal Unix FileStream opens FIFOs in blocking mode. An independent write process
        // must never be needed just to see whether a local attachment is a regular file.
        FileStream stream;
        if (OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() || OperatingSystem.IsMacOS() || OperatingSystem.IsIOS())
        {
            var darwin = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS();
            var nonBlockingNoFollowCloseOnExec = darwin ? 0x01000104 : 0x000A0800;
            var fd = UnixOpen(path, nonBlockingNoFollowCloseOnExec);
            if (fd < 0) throw new IOException($"Cannot open Storyboard attachment '{path}'", new Win32Exception(Marshal.GetLastWin32Error()));
            var handle = new SafeFileHandle((IntPtr)fd, ownsHandle: true);
            try { stream = new FileStream(handle, FileAccess.Read); }
            catch { handle.Dispose(); throw; }
        }
        else stream = File.OpenRead(path);

        try
        {
            if (!stream.CanSeek) throw new InvalidDataException($"Storyboard attachment is not a regular file: '{path}'");
            var size = stream.Length;
            if (size < 0 || (!allowEmpty && size == 0) || size > maxBytes)
                throw new StoryboardFileSizeException($"Invalid local file size: '{path}' (maximum {maxBytes} bytes)");
            length = size;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    internal static byte[] Read(string path, int maxBytes)
    {
        using var stream = Open(path, maxBytes, out var length);
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException($"Storyboard attachment changed while reading: '{path}'");
        return bytes;
    }

    internal static string ReadUtf8Source(string path, out long length)
    {
        using var stream = OpenRegular(path, long.MaxValue, out length, allowEmpty: false);
        const int BufferSize = 16 * 1024;
        var encoding = new UTF8Encoding(false, true);
        var decoder = encoding.GetDecoder();
        var bytes = new byte[BufferSize];
        var chars = new char[encoding.GetMaxCharCount(BufferSize)];
        var text = new StringBuilder();
        for (var remaining = length; remaining > 0;)
        {
            var chunk = bytes.AsSpan(0, (int)Math.Min(remaining, BufferSize));
            stream.ReadExactly(chunk);
            remaining -= chunk.Length;
            text.Append(chars.AsSpan(0, decoder.GetChars(chunk, chars, flush: remaining == 0)));
        }
        if (stream.ReadByte() != -1) throw new InvalidDataException($"Storyboard attachment changed while reading: '{path}'");
        return text.ToString();
    }

    internal static bool Exists(string path, bool directory = false)
    {
        try { CheckAttributes(path, directory); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int UnixOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}

internal sealed class StoryboardFileSizeException(string message) : IOException(message);
