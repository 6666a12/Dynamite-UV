using System.Buffers.Binary;

namespace DynamiteUniverse.Shared.IO;

/// <summary>Bounds ZIP directory work before ZipArchive allocates entries. Names, ZIP extras,
/// local headers and decompression are still interpreted by the runtime reader.</summary>
internal static class ZipDirectoryPreflight
{
    private const uint EndSignature = 0x06054b50;
    private const uint Zip64LocatorSignature = 0x07064b50;
    private const uint Zip64EndSignature = 0x06064b50;
    private const uint EntrySignature = 0x02014b50;
    private const uint DigitalSignature = 0x05054b50;
    private const int EndSize = 22;
    private const int EntrySize = 46;

    internal static int Validate(Stream archive, int maxEntries, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (archive.Length < EndSize) throw InvalidDirectory();
        // Same terminal record search extent as ZipArchive. Do not accept a different, earlier
        // record when the nearest signature is invalid: the second reader could see other entries.
        var tail = new byte[(int)Math.Min(archive.Length, EndSize + ushort.MaxValue)];
        var tailStart = archive.Length - tail.Length;
        ReadAt(archive, tailStart, tail);
        var index = tail.Length - EndSize;
        while (index >= 0 && U32(tail, index) != EndSignature) index--;
        if (index < 0) throw InvalidDirectory();
        var end = tail.AsSpan(index);
        if (U16(end, 20) > end.Length - EndSize) throw InvalidDirectory();
        var eocd = tailStart + index;
        var disk = U16(end, 4);
        var count = U16(end, 10);
        if (disk != U16(end, 6) || count != U16(end, 8) || disk is not (0 or ushort.MaxValue))
            throw InvalidDirectory();

        ulong entries = count, size = U32(end, 12), offset = U32(end, 16);
        var limit = eocd;
        if (disk == ushort.MaxValue || count == ushort.MaxValue || offset == uint.MaxValue || size == uint.MaxValue)
        {
            var zip64 = ReadZip64(archive, eocd);
            if ((count != ushort.MaxValue && entries != zip64.Entries) ||
                (offset != uint.MaxValue && offset != zip64.Offset) ||
                (size != uint.MaxValue && size != zip64.Size))
                throw InvalidDirectory();
            (entries, size, offset, limit) = zip64;
        }

        if (entries == 0 || entries > (ulong)maxEntries) throw InvalidCount();
        if (offset > (ulong)limit || size > (ulong)limit - offset || size < entries * EntrySize)
            throw InvalidDirectory();

        var cursor = (long)offset;
        var directoryEnd = cursor + (long)size;
        Span<byte> header = stackalloc byte[EntrySize];
        for (var i = 0UL; i < entries; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (directoryEnd - cursor < EntrySize) throw InvalidDirectory();
            ReadAt(archive, cursor, header);
            if (U32(header) != EntrySignature) throw InvalidCount();
            cursor += EntrySize + U16(header, 28) + U16(header, 30) + U16(header, 32);
            if (cursor > directoryEnd) throw InvalidDirectory();
        }

        // The runtime may read until it sees a non-entry signature, not just until the
        // declared count/size. Validate that terminator even when the declared size ends here.
        ReadAt(archive, cursor, header[..4]);
        if (U32(header) == EntrySignature) throw InvalidCount();
        if (cursor != directoryEnd)
        {
            if (directoryEnd - cursor < 6 || U32(header) != DigitalSignature) throw InvalidDirectory();
            ReadAt(archive, cursor + 4, header[..2]);
            if (directoryEnd - cursor != 6 + U16(header, 0)) throw InvalidDirectory();
        }
        return (int)entries;
    }

    private static (ulong Entries, ulong Size, ulong Offset, long Limit) ReadZip64(Stream archive, long eocd)
    {
        const int locatorSize = 20;
        const int recordSize = 56;
        var locator = eocd - locatorSize;
        if (locator < recordSize) throw InvalidDirectory();
        Span<byte> record = stackalloc byte[recordSize];
        ReadAt(archive, locator, record[..locatorSize]);
        var zip64End = U64(record, 8);
        if (U32(record) != Zip64LocatorSignature || U32(record, 4) != 0 || U32(record, 16) != 1 ||
            zip64End > (ulong)(locator - recordSize))
            throw InvalidDirectory();
        ReadAt(archive, (long)zip64End, record);
        var bodyLength = U64(record, 4);
        var entries = U64(record, 32);
        if (U32(record) != Zip64EndSignature || bodyLength < recordSize - 12 ||
            bodyLength != (ulong)locator - zip64End - 12 ||
            U32(record, 16) != 0 || U32(record, 20) != 0 || U64(record, 24) != entries)
            throw InvalidDirectory();
        return (entries, U64(record, 40), U64(record, 48), (long)zip64End);
    }

    private static void ReadAt(Stream stream, long position, Span<byte> bytes)
    {
        stream.Position = position;
        try { stream.ReadExactly(bytes); }
        catch (EndOfStreamException) { throw InvalidDirectory(); }
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
    private static uint U32(ReadOnlySpan<byte> bytes, int offset = 0) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
    private static ulong U64(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(bytes[offset..]);
    private static InvalidDataException InvalidDirectory() => new("Invalid ZIP central directory");
    private static InvalidDataException InvalidCount() => new("Invalid entry count");
}
