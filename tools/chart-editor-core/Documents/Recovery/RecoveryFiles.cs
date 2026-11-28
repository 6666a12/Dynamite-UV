using System.Globalization;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace DynamiteUniverse.ChartEditor.Core;

/// <summary>Private, local files only. Names in the recovery store are generated, never author paths.</summary>
internal static class RecoveryFiles
{
    internal const int MaxGraphBytes = 64 * 1024 * 1024;
    internal const long MaxMediaBytes = 2L * 1024 * 1024 * 1024;
    internal const int MaxSlots = 2048;
    internal static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static string LocalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal) || path.Any(char.IsControl))
            throw new InvalidDataException("Recovery requires a fully qualified local path.");
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (OperatingSystem.IsWindows())
        {
            var components = full[Path.GetPathRoot(full)!.Length..].Replace('\\', '/');
            if (components.Length != 0 && !RecoveryPathRules.SafeSlot(components))
                throw new InvalidDataException("Device paths, ambiguous aliases and alternate streams are not recovery files.");
        }
        return full;
    }

    // Check ancestors too: a regular leaf below a junction is not an isolated recovery file.
    internal static void NoLinks(string path)
    {
        for (string? item = LocalPath(path); item is not null; item = Path.GetDirectoryName(item))
        {
            var info = new FileInfo(item);
            if (info.LinkTarget is not null) throw new IOException("Recovery does not follow links or reparse points.");
            try
            {
                if ((File.GetAttributes(item) & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                    throw new IOException("Recovery does not follow links or reparse points.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    internal static string DataFile(string directory, string name)
    {
        // All callers supply a fixed name, a parsed generation name or a digest + safe suffix.
        if (Path.GetFileName(name) != name || name is "" or "." or ".." || name.Contains(':') || name.Contains('\\') || name.Contains('/'))
            throw new InvalidDataException("Invalid recovery filename.");
        var path = Path.Combine(directory, name);
        NoLinks(path);
        return path;
    }

    internal static void PrivateRoot(string root, bool create)
    {
        NoLinks(root);
        if (create) Directory.CreateDirectory(Path.GetDirectoryName(root)!);
        if (OperatingSystem.IsWindows()) WindowsRoot(root, create);
        else
        {
            const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            if (create) Directory.CreateDirectory(root, owner);
            if ((File.GetUnixFileMode(root) & ~owner) != 0)
                throw new UnauthorizedAccessException("The draft recovery directory is not private to this user.");
        }
    }

    [SupportedOSPlatform("windows")]
    private static void WindowsRoot(string path, bool create)
    {
        var dir = new DirectoryInfo(path);
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException("Cannot establish a private recovery directory.");
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        if (create && !dir.Exists) dir.Create(security);
        // Never rewrite ACLs on another live window's slot. Refuse a pre-existing shared root instead.
        var actual = dir.GetAccessControl(AccessControlSections.Access);
        if (!actual.AreAccessRulesProtected || actual.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Any(rule => rule.AccessControlType == AccessControlType.Allow && !user.Equals(rule.IdentityReference)))
            throw new UnauthorizedAccessException("The draft recovery directory is not private to this Windows user.");
    }

    internal static byte[] Read(string path, int limit)
    {
        NoLinks(path);
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length > limit) throw new InvalidDataException("Recovery data exceeds its size limit.");
        var bytes = new byte[checked((int)input.Length)];
        input.ReadExactly(bytes);
        if (input.ReadByte() >= 0) throw new IOException("Recovery data changed during reading.");
        return bytes;
    }

    internal static void AtomicWrite(string directory, string name, byte[] body, bool replace)
    {
        var destination = DataFile(directory, name);
        var part = DataFile(directory, "part-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(body);
                output.Flush(flushToDisk: true);
            }
            File.Move(part, destination, overwrite: replace); // Same-directory publication; no delete-then-create gap.
        }
        finally { TryDelete(part); }
    }

    internal static void TryDelete(string path)
    {
        try { NoLinks(path); File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static bool Hash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    internal static string Seal(byte[] key, byte[] bytes) => Convert.ToHexStringLower(HMACSHA256.HashData(key, bytes));
    internal static string BlobName(string hash, string slot)
    {
        if (!Hash(hash)) throw new InvalidDataException("Invalid media digest.");
        var ext = Path.GetExtension(slot).ToLowerInvariant();
        // Preserve decoder dispatch extensions, never materialize an executable/script in the private store.
        if (ext is not (".wav" or ".mp3" or ".flac" or ".ogg" or ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif")) ext = ".bin";
        return "b-" + hash.ToLowerInvariant() + ext;
    }

    internal static string GraphName(Guid epoch, long serial, string hash) =>
        $"g-{epoch:N}-{serial.ToString("D20", CultureInfo.InvariantCulture)}-{hash}.draft";
    internal static bool GraphName(string name, out Guid epoch, out long serial, out string hash)
    {
        epoch = default; serial = 0; hash = "";
        if (!name.EndsWith(".draft", StringComparison.Ordinal)) return false;
        var parts = name[..^6].Split('-');
        if (parts.Length != 4 || parts[0] != "g" || !Guid.TryParseExact(parts[1], "N", out epoch) ||
            parts[2].Length != 20 || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out serial) || serial < 1 || !Hash(parts[3])) return false;
        hash = parts[3];
        return true;
    }

    internal static bool OwnedDataName(string name) => GraphName(name, out _, out _, out _) ||
        (name.StartsWith("part-", StringComparison.Ordinal) && Guid.TryParseExact(name[5..], "N", out _)) ||
        (name.StartsWith("b-", StringComparison.Ordinal) && name.IndexOf('.') == 66 && Hash(name[2..66]) && name == BlobName(name[2..66], name));
}
