using System.Buffers.Binary;
using System.IO.Compression;
using DynamiteUniverse.Shared.IO;

internal static class ZipDirectoryPreflightTests
{
    internal static void Run(string root, Action<bool, string> check)
    {
        var ordinary = WriteZip(3, new string('a', ushort.MaxValue));
        Accept("comment", ordinary, 3);
        Accept("zip64", ToZip64(WriteZip(3, "synthetic ZIP64")), 3);
        Accept("entry-limit", WriteZip(1024), 1024);
        Reject("too-many", WriteZip(1025), "Invalid entry count");
        Reject("empty", WriteZip(0), "Invalid entry count");
        AcceptPackageFolder();
        RejectPackageFolderWithOutsideFiles();
        RejectLocalLayout("nested", "outer/inner/meta.json");
        RejectLocalLayout("multiple", "meta.json", "second/meta.json");
        RejectLocalLayout("siblings", "a/meta.json", "b/meta.json");
        RejectLocalLayout("outside-directory", "a/meta.json", "b/");
        RejectLocalLayout("duplicate", "package/meta.json", "package/META.json");
        RejectLocalLayout("parent", "../meta.json");
        RejectLocalLayout("empty", "package/");

        var two = WriteZip(2);
        var footer = two.Length - 22;
        var mismatched = (byte[])two.Clone();
        Put16(mismatched, footer + 8, 1);
        Put16(mismatched, footer + 10, 1);
        Reject("count-mismatch", mismatched, "Invalid entry count");

        var truncatedDirectory = (byte[])two.Clone();
        var first = (int)BinaryPrimitives.ReadUInt32LittleEndian(two.AsSpan(footer + 16));
        Put16(truncatedDirectory, first + 30, ushort.MaxValue);
        Reject("variable-field-length", truncatedDirectory, "Invalid ZIP central directory");

        var shortFooter = (byte[])two.Clone();
        Put16(shortFooter, footer + 20, 1);
        Reject("truncated-comment", shortFooter, "Invalid ZIP central directory");

        var source = Path.Combine(root, "preflight-cancel.zip");
        var destination = Path.Combine(root, "preflight-cancel");
        File.WriteAllBytes(source, two);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { SafePackageArchive.Extract(source, destination, cancelled.Token); }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
        {
            check(!Directory.Exists(destination), "Cancelled ZIP preflight creates no staging directory");
            return;
        }
        check(false, "ZIP preflight honors cancellation before touching staging");
        return;

        void Accept(string name, byte[] archive, int count)
        {
            var file = Path.Combine(root, name + ".zip");
            var output = Path.Combine(root, name + "-extracted");
            File.WriteAllBytes(file, archive);
            SafePackageArchive.Extract(file, output);
            check(Directory.GetFiles(output).Length == count && File.ReadAllText(Path.Combine(output, "meta.json")) == "{}",
                $"ZIP preflight preserves normal extraction: {name}");
        }

        void Reject(string name, byte[] archive, string expectedError)
        {
            var file = Path.Combine(root, name + ".zip");
            var output = Path.Combine(root, name + "-extracted");
            File.WriteAllBytes(file, archive);
            try { SafePackageArchive.Extract(file, output); }
            catch (InvalidDataException ex)
            {
                check(ex.Message == expectedError && !Directory.Exists(output),
                    $"ZIP preflight rejects {name} before extraction (reported: {ex.Message})");
                return;
            }
            check(false, $"ZIP preflight must reject {name}");
        }

        void AcceptPackageFolder()
        {
            var file = Path.Combine(root, "wrapped-package.zip");
            var output = Path.Combine(root, "wrapped-package");
            File.WriteAllBytes(file, WriteWrappedZip(includeOutsideFile: false));
            SafePackageArchive.Extract(file, output, allowSingleTopLevelFolder: true);
            check(File.ReadAllText(Path.Combine(output, "meta.json")) == "{}" &&
                File.ReadAllText(Path.Combine(output, "charts", "easy.json")) == "{}" &&
                !Directory.Exists(Path.Combine(output, "package")),
                "ZIP import extracts one top-level package without retaining wrapper folder");
            try { SafePackageArchive.Extract(file, output + "-store"); }
            catch (InvalidDataException)
            {
                check(true, "Store extraction still rejects wrapped packages");
                return;
            }
            check(false, "Store extraction must reject wrapped packages");
        }

        void RejectLocalLayout(string label, params string[] entries)
        {
            var path = Path.Combine(root, $"local-{label}.zip");
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
                foreach (var entry in entries) zip.CreateEntry(entry);
            try { SafePackageArchive.Extract(path, path + "-out", allowSingleTopLevelFolder: true); }
            catch (InvalidDataException)
            {
                check(true, $"Local ZIP rejects {label}");
                return;
            }
            check(false, $"Local ZIP must reject {label}");
        }

        void RejectPackageFolderWithOutsideFiles()
        {
            var file = Path.Combine(root, "wrapped-package-outside.zip");
            var output = Path.Combine(root, "wrapped-package-outside");
            File.WriteAllBytes(file, WriteWrappedZip(includeOutsideFile: true));
            try { SafePackageArchive.Extract(file, output, allowSingleTopLevelFolder: true); }
            catch (InvalidDataException ex)
            {
                check(ex.Message == "ZIP must contain one chart package at its root or in one folder" && !Directory.Exists(output),
                    "ZIP import rejects files beside a wrapped package");
                return;
            }
            check(false, "ZIP import must reject files beside a wrapped package");
        }
    }

    private static byte[] WriteZip(int entries, string comment = "")
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.Comment = comment;
            for (var i = 0; i < entries; i++)
            {
                using var file = zip.CreateEntry(i == 0 ? "meta.json" : $"entry-{i}.json").Open();
                file.Write("{}"u8);
            }
        }
        return bytes.ToArray();
    }

    private static byte[] WriteWrappedZip(bool includeOutsideFile)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("package/");
            zip.CreateEntry("package/charts/");
            foreach (var name in new[] { "package/meta.json", "package/charts/easy.json" })
            {
                using var file = zip.CreateEntry(name).Open();
                file.Write("{}"u8);
            }
            if (includeOutsideFile)
            {
                using var file = zip.CreateEntry("notes.txt").Open();
                file.Write("extra"u8);
            }
        }
        return bytes.ToArray();
    }

    // A normal one-disk ZIP64 archive can still be small. Keep standard local/central headers
    // and encode archive-level directory metadata in the ZIP64 footer to cover both read paths.
    private static byte[] ToZip64(byte[] zip)
    {
        const int zip64End = 56, zip64Locator = 20;
        var footer = zip.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4b, 0x05, 0x06 });
        var normal = zip.AsSpan(footer).ToArray();
        var count = BinaryPrimitives.ReadUInt16LittleEndian(normal.AsSpan(10));
        var size = BinaryPrimitives.ReadUInt32LittleEndian(normal.AsSpan(12));
        var offset = BinaryPrimitives.ReadUInt32LittleEndian(normal.AsSpan(16));
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write(zip.AsSpan(0, footer));
        writer.Write(0x06064b50u);
        writer.Write((ulong)(zip64End - 12));
        writer.Write((ushort)45); writer.Write((ushort)45);
        writer.Write(0u); writer.Write(0u);
        writer.Write((ulong)count); writer.Write((ulong)count);
        writer.Write((ulong)size); writer.Write((ulong)offset);
        writer.Write(0x07064b50u);
        writer.Write(0u); writer.Write((ulong)footer); writer.Write(1u);
        if (bytes.Position != footer + zip64End + zip64Locator) throw new InvalidOperationException("Invalid ZIP64 fixture");
        Put16(normal, 8, ushort.MaxValue); Put16(normal, 10, ushort.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(normal.AsSpan(12), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(normal.AsSpan(16), uint.MaxValue);
        writer.Write(normal);
        return bytes.ToArray();
    }

    private static void Put16(byte[] bytes, int at, ushort value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), value);
}
