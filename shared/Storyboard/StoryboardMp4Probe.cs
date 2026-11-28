using System.Buffers.Binary;
using System.Text;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Small ISO BMFF preflight for local, non-fragmented, silent CFR video. It validates container
/// metadata and sample extents, not compressed pictures or the decoder's ability to display them.</summary>
internal sealed class StoryboardMp4Probe(Stream stream, CancellationToken cancellationToken)
{
    private const int MaxBoxes = 4096;
    private const int MaxMovieBoxBytes = 16 * 1024 * 1024;
    private const int MaxCodecConfigBytes = 256 * 1024;
    private int _boxCount;

    internal static StoryboardVideoMetadata Probe(Stream stream, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!stream.CanRead || !stream.CanSeek || stream.Length is <= 0 or > StoryboardVideoLimits.MaxFileBytes)
            throw Invalid($"Video requires a seekable MP4 of at most {StoryboardVideoLimits.MaxFileBytes} bytes.");
        return new StoryboardMp4Probe(stream, cancellationToken).ReadMovie();
    }

    private StoryboardVideoMetadata ReadMovie()
    {
        var length = stream.Length;
        var headers = Boxes(0, length, root: true);
        var ftyp = Require(headers, "ftyp");
        if (ftyp.Length is < 8 or > 1024 || (ftyp.Length & 3) != 0 || !HasMp4Brand(ftyp))
            throw Invalid("Expected a supported MP4 file type.");
        var movie = Require(headers, "moov");
        if (movie.Length > MaxMovieBoxBytes)
            throw Invalid("MP4 movie metadata is too large.");
        var data = headers.Where(box => box.Type == "mdat" && box.Length > 0).ToArray();
        if (data.Length == 0 || Optional(headers, "moof") is not null)
            throw Invalid("MP4 must contain local, non-fragmented media data.");

        var movieBoxes = Children(movie);
        if (Optional(movieBoxes, "mvex") is not null)
            throw Invalid("Fragmented MP4 is unsupported.");
        var tracks = movieBoxes.Where(box => box.Type == "trak").ToArray();
        if (tracks.Length != 1)
            throw Invalid("MP4 must contain exactly one video track and no audio or other tracks.");
        var track = Children(tracks[0]);
        var media = Children(Require(track, "mdia"));
        var handler = Require(media, "hdlr");
        if (handler.Length < 24 || FullVersion(handler) != 0 || Code(handler.Start + 8) != "vide")
            throw Invalid("MP4 must contain a video track, not audio or another media type.");

        var movieHeader = Require(movieBoxes, "mvhd");
        var (movieScale, movieDuration) = ReadDuration(movieHeader, 100, 112);
        CheckIdentityMatrix(movieHeader.Start + (movieHeader.Length == 112 ? 48 : 36));
        var (mediaScale, mediaDuration) = ReadDuration(Require(media, "mdhd"), 24, 36);
        var (trackDuration, displayWidth, displayHeight) = ReadTrackHeader(Require(track, "tkhd"));
        if (Optional(track, "tapt") is not null)
            throw Invalid("MP4 track aperture overrides are unsupported.");
        var info = Children(Require(media, "minf"));
        var vmhd = Require(info, "vmhd");
        if (vmhd.Length != 12 || FullVersion(vmhd, flags: 1) != 0)
            throw Invalid("Invalid MP4 video media header.");
        CheckDataReference(Children(Require(info, "dinf")));
        var samples = Children(Require(info, "stbl"));
        if (Optional(samples, "stz2") is not null)
            throw Invalid("MP4 requires the standard sample size table, not a compact or competing table.");
        var (codec, width, height) = ReadDescription(Require(samples, "stsd"));
        if (displayWidth != (uint)width << 16 || displayHeight != (uint)height << 16)
            throw Invalid("MP4 track display dimensions must match the coded dimensions.");
        var sizes = ReadSampleSizes(Require(samples, "stsz"));
        var delta = ReadConstantDelta(Require(samples, "stts"), sizes.Length, mediaScale);
        var frameDuration = (ulong)sizes.Length * delta;
        if (!MatchesMovieDuration(movieDuration, frameDuration, movieScale, mediaScale) ||
            !MatchesMovieDuration(trackDuration, frameDuration, movieScale, mediaScale))
            throw Invalid("MP4 duration disagrees with its complete constant-rate frame table.");
        var origin = ReadPresentationOrigin(Optional(track, "edts"), frameDuration, movieScale, mediaScale);
        // Some muxers include all or part of the composition lead in mdhd. Movie/edit duration and
        // the complete presentation grid, not this optional padding, define source bounds.
        if (mediaDuration < frameDuration || mediaDuration - frameDuration > (ulong)origin)
            throw Invalid("MP4 media duration disagrees with its constant-rate frame table.");
        var presentationIndices = ReadPresentationIndices(Optional(samples, "ctts"), sizes.Length, delta, origin);
        var keys = ReadSyncSamples(Optional(samples, "stss"), presentationIndices, sizes.Length);
        CheckChunks(samples, sizes, data);
        cancellationToken.ThrowIfCancellationRequested();
        if (stream.Length != length)
            throw Invalid("MP4 changed while reading.");
        var gcd = Gcd(mediaScale, delta);
        if (mediaScale / gcd > int.MaxValue || delta / gcd > int.MaxValue)
            throw Invalid("MP4 frame-rate fraction is out of range.");
        return new(codec, width, height, (int)(mediaScale / gcd), (int)(delta / gcd), sizes.Length, keys);
    }

    private bool HasMp4Brand(Box ftyp)
    {
        for (var at = ftyp.Start; at < ftyp.End; at += 4)
        {
            if (at == ftyp.Start + 4) continue; // minor version
            if (Code(at) is "isom" or "iso2" or "iso3" or "iso4" or "iso5" or "iso6" or "iso7" or "iso8" or "iso9" or
                "mp41" or "mp42" or "mp71" or "avc1" or "av01" or "hvc1" or "hev1" or "M4V ") return true;
        }
        return false;
    }

    private (uint Scale, ulong Duration) ReadDuration(Box box, int lengthV0, int lengthV1)
    {
        var v1 = FullVersion(box, maxVersion: 1) == 1;
        if (box.Length != (v1 ? lengthV1 : lengthV0)) throw Invalid($"Invalid MP4 {box.Type} length.");
        var at = box.Start + (v1 ? 20 : 12);
        var scale = U32(at);
        var duration = v1 ? U64(at + 4) : U32(at + 4);
        if (scale == 0 || duration == 0) throw Invalid($"Invalid MP4 {box.Type} timescale or duration.");
        return (scale, duration);
    }

    private (ulong Duration, uint Width, uint Height) ReadTrackHeader(Box box)
    {
        var v1 = FullVersion(box, maxVersion: 1, flagsMask: 15) == 1;
        if (box.Length != (v1 ? 96 : 84)) throw Invalid("Invalid MP4 track header.");
        var at = box.Start + (v1 ? 52 : 40);
        CheckIdentityMatrix(at);
        return (v1 ? U64(box.Start + 28) : U32(box.Start + 20), U32(at + 36), U32(at + 40));
    }

    private void CheckIdentityMatrix(long at)
    {
        ReadOnlySpan<uint> identity = [0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000];
        for (var i = 0; i < identity.Length; i++)
            if (U32(at + i * 4) != identity[i]) throw Invalid("MP4 video cannot have a display transform.");
    }

    private void CheckDataReference(List<Box> info)
    {
        var box = Require(info, "dref");
        if (box.Length < 8 || FullVersion(box) != 0 || U32(box.Start + 4) != 1)
            throw Invalid("MP4 must use one self-contained data reference.");
        var entries = Boxes(box.Start + 8, box.End);
        if (entries.Count != 1 || entries[0] is not { Type: "url ", Length: 4 } entry || FullVersion(entry, flags: 1) != 0)
            throw Invalid("External or malformed MP4 data references are unsupported.");
    }

    private (StoryboardVideoCodec Codec, int Width, int Height) ReadDescription(Box box)
    {
        if (box.Length < 8 || FullVersion(box) != 0 || U32(box.Start + 4) != 1)
            throw Invalid("MP4 must have exactly one video sample description.");
        var descriptions = Boxes(box.Start + 8, box.End);
        if (descriptions.Count != 1) throw Invalid("Invalid MP4 video sample description count.");
        var entry = descriptions[0];
        var (codec, configCode, minConfigLength, configVersion) = entry.Type switch
        {
            "avc1" or "avc3" => (StoryboardVideoCodec.H264, "avcC", 7, (byte)1),
            "hvc1" or "hev1" => (StoryboardVideoCodec.H265, "hvcC", 23, (byte)1),
            "av01" => (StoryboardVideoCodec.Av1, "av1C", 4, (byte)0x81),
            _ => throw Invalid("MP4 video codec must be H.264, H.265 or AV1.")
        };
        if (entry.Length < 78 || U16(entry.Start + 6) != 1)
            throw Invalid("Invalid MP4 visual sample entry or data reference index.");
        var width = U16(entry.Start + 24);
        var height = U16(entry.Start + 26);
        if (width is 0 or > StoryboardVideoLimits.MaxWidth || height is 0 or > StoryboardVideoLimits.MaxHeight)
            throw Invalid($"MP4 coded dimensions must fit {StoryboardVideoLimits.MaxWidth}×{StoryboardVideoLimits.MaxHeight}.");
        var extensions = Boxes(entry.Start + 78, entry.End);
        CheckSampleDisplay(extensions, width, height);
        var config = Require(extensions, configCode);
        if (config.Length < minConfigLength || config.Length > MaxCodecConfigBytes || U8(config.Start) != configVersion)
            throw Invalid("Missing or invalid MP4 codec configuration record.");
        switch (codec)
        {
            case StoryboardVideoCodec.H264: CheckAvcConfiguration(config, entry.Type == "avc1"); break;
            case StoryboardVideoCodec.H265: CheckHevcConfiguration(config, entry.Type == "hvc1"); break;
            case StoryboardVideoCodec.Av1:
                var delay = U8(config.Start + 3);
                if (U8(config.Start + 1) >> 5 > 2 || (delay & 0xe0) != 0 || ((delay & 0x10) == 0 && delay != 0))
                    throw Invalid("Invalid AV1 configuration header.");
                break;
        }
        return (codec, width, height);
    }

    private void CheckSampleDisplay(List<Box> extensions, uint width, uint height)
    {
        if (Optional(extensions, "pasp") is { } pasp &&
            (pasp.Length != 8 || U32(pasp.Start) == 0 || U32(pasp.Start) != U32(pasp.Start + 4)))
            throw Invalid("MP4 video requires square pixels (pasp).");

        if (Optional(extensions, "clap") is not { } clap) return;
        var at = clap.Start;
        if (clap.Length != 32 || !IsFullSize(at, width) || !IsFullSize(at + 8, height) ||
            U32(at + 16) != 0 || U32(at + 20) == 0 || U32(at + 24) != 0 || U32(at + 28) == 0)
            throw Invalid("MP4 clean aperture must be the entire coded frame without offsets (clap).");

        bool IsFullSize(long fraction, uint size)
        {
            var denominator = U32(fraction + 4);
            return denominator != 0 && U32(fraction) == (ulong)size * denominator;
        }
    }

    private void CheckAvcConfiguration(Box box, bool requiresParameters)
    {
        var at = box.Start + 4;
        var lengthSize = U8(at++);
        var sps = U8(at++);
        if ((lengthSize & 0xfc) != 0xfc || (lengthSize & 3) == 2 || (sps & 0xe0) != 0xe0)
            throw Invalid("Invalid H.264 configuration header.");
        SkipConfigurationUnits(box, ref at, sps & 31);
        if (at == box.End) throw Invalid("Missing H.264 picture parameter count.");
        var pps = U8(at++);
        SkipConfigurationUnits(box, ref at, pps);
        if (at < box.End) // High profile may include three extension fields and a parameter set list.
        {
            if (box.End - at < 4 || (U8(at) & 0xfc) != 0xfc || (U8(at + 1) & 0xf8) != 0xf8 || (U8(at + 2) & 0xf8) != 0xf8)
                throw Invalid("Invalid H.264 configuration extension.");
            at += 3;
            var extensions = U8(at++);
            SkipConfigurationUnits(box, ref at, extensions);
        }
        if (at != box.End || (requiresParameters && ((sps & 31) == 0 || pps == 0)))
            throw Invalid("Invalid H.264 configuration parameter sets.");
    }

    private void CheckHevcConfiguration(Box box, bool requiresParameters)
    {
        var at = box.Start + 21;
        if ((U8(at++) & 3) == 2) throw Invalid("Invalid H.265 configuration header.");
        var arrays = U8(at++);
        var parameters = 0;
        for (var i = 0; i < arrays; i++)
        {
            if (box.End - at < 3) throw Invalid("Truncated H.265 configuration array.");
            var header = U8(at++);
            var type = header & 63;
            var count = U16(at);
            at += 2;
            if ((header & 64) != 0) throw Invalid("Invalid H.265 configuration array header.");
            if (count > 0 && type is >= 32 and <= 34) parameters |= 1 << (type - 32);
            SkipConfigurationUnits(box, ref at, count);
        }
        if (at != box.End || (requiresParameters && parameters != 7))
            throw Invalid("Invalid H.265 configuration parameter sets.");
    }

    private void SkipConfigurationUnits(Box box, ref long at, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (box.End - at < 2) throw Invalid("Truncated codec configuration unit length.");
            var length = U16(at);
            at += 2;
            if (length == 0 || length > box.End - at) throw Invalid("Invalid codec configuration unit extent.");
            at += length;
        }
    }

    private uint[] ReadSampleSizes(Box box)
    {
        if (box.Length < 12 || FullVersion(box) != 0) throw Invalid("Invalid MP4 sample sizes.");
        var uniform = U32(box.Start + 4);
        var count = U32(box.Start + 8);
        if (count is 0 or > StoryboardVideoLimits.MaxFrameCount || box.Length != 12L + (uniform == 0 ? 4L * count : 0))
            throw Invalid($"Invalid MP4 sample sizes or frame count (maximum {StoryboardVideoLimits.MaxFrameCount}).");
        var sizes = new uint[count];
        if (uniform != 0) Array.Fill(sizes, uniform);
        else
        {
            for (var i = 0; i < sizes.Length; i++)
            {
                if ((sizes[i] = U32(box.Start + 12L + 4L * i)) == 0)
                    throw Invalid("Empty MP4 video samples are unsupported.");
            }
        }
        return sizes;
    }

    private uint ReadConstantDelta(Box box, int frames, uint mediaScale)
    {
        var runs = Entries(box, entryBytes: 8, frames);
        uint delta = 0;
        var remaining = frames;
        for (var i = 0; i < runs; i++)
        {
            var at = box.Start + 8L + 8L * i;
            var count = U32(at);
            var current = U32(at + 4);
            if (count == 0 || count > remaining || current == 0 || (delta != 0 && current != delta))
                throw Invalid("MP4 video must have a constant, positive frame duration.");
            delta = current;
            remaining -= (int)count;
        }
        if (remaining != 0 || mediaScale > (ulong)delta * StoryboardVideoLimits.MaxFramesPerSecond)
            throw Invalid($"MP4 frame table is inconsistent or exceeds {StoryboardVideoLimits.MaxFramesPerSecond} FPS.");
        return delta;
    }

    private long ReadPresentationOrigin(Box? edits, ulong mediaDuration, uint movieScale, uint mediaScale)
    {
        if (edits is not { } editBox) return 0;
        var list = Require(Children(editBox), "elst");
        var v1 = FullVersion(list, maxVersion: 1) == 1;
        if (list.Length != (v1 ? 28 : 20) || U32(list.Start + 4) != 1)
            throw Invalid("MP4 may have only one full-length presentation edit.");
        var at = list.Start + 8;
        var duration = v1 ? U64(at) : U32(at);
        var origin = v1 ? unchecked((long)U64(at + 8)) : unchecked((int)U32(at + 4));
        var rate = U32(at + (v1 ? 16 : 8));
        if (origin < 0 || rate != 0x10000 || !MatchesMovieDuration(duration, mediaDuration, movieScale, mediaScale))
            throw Invalid("MP4 presentation edit cannot trim, delay, or change the frame rate.");
        return origin;
    }

    private static bool MatchesMovieDuration(ulong duration, ulong mediaDuration, uint movieScale, uint mediaScale)
    {
        if (duration == 0) return false;
        var difference = Int128.Abs((Int128)duration * mediaScale - (Int128)mediaDuration * movieScale);
        // Movie and edit timescales may round one tick, but a coarse movie clock must not hide a trim.
        return difference < mediaScale && difference * 1000 <= (Int128)mediaScale * movieScale;
    }

    private int[]? ReadPresentationIndices(Box? composition, int frames, uint delta, long origin)
    {
        if (composition is not { } box)
        {
            if (origin != 0) throw Invalid("MP4 edit moves samples off the zero-based frame grid.");
            return null;
        }
        if (origin > (long)frames * delta + uint.MaxValue)
            throw Invalid("Invalid MP4 presentation origin.");
        var runs = Entries(box, entryBytes: 8, frames, maxVersion: 1);
        var signed = FullVersion(box, maxVersion: 1) == 1;
        var indices = new int[frames];
        var seen = new bool[frames];
        var decodeIndex = 0;
        for (var i = 0; i < runs; i++)
        {
            var at = box.Start + 8L + 8L * i;
            var count = U32(at);
            var raw = U32(at + 4);
            long offset = signed ? unchecked((int)raw) : raw;
            if (count == 0 || count > frames - decodeIndex)
                throw Invalid("Invalid MP4 composition offsets.");
            var displacement = offset - origin;
            if (displacement % delta != 0) throw Invalid("MP4 samples must present on the constant-rate frame grid.");
            var shift = displacement / delta;
            for (var end = decodeIndex + (int)count; decodeIndex < end; decodeIndex++)
            {
                if ((decodeIndex & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                var index = decodeIndex + shift;
                if (index < 0 || index >= frames || seen[(int)index])
                    throw Invalid("MP4 samples must present exactly once at every point of the constant-rate frame grid.");
                seen[(int)index] = true;
                indices[decodeIndex] = (int)index;
            }
        }
        if (decodeIndex != frames) throw Invalid("MP4 composition offsets do not cover every video frame.");
        return indices;
    }

    private int[]? ReadSyncSamples(Box? sync, int[]? presentation, int frames)
    {
        if (sync is not { } box) return null; // ISO BMFF: absent stss means all samples are sync samples.
        var count = Entries(box, entryBytes: 4, frames);
        var keys = new int[count];
        uint previous = 0;
        for (var i = 0; i < count; i++)
        {
            var sample = U32(box.Start + 8L + 4L * i);
            if (sample <= previous || sample > frames) throw Invalid("Invalid MP4 sync sample index.");
            var decodeIndex = (int)sample - 1;
            keys[i] = presentation is null ? decodeIndex : presentation[decodeIndex];
            previous = sample;
        }
        Array.Sort(keys);
        if (keys[0] != 0 || U32(box.Start + 8) != 1)
            throw Invalid("MP4 must start with a sync sample in both decode and presentation order.");
        return count == frames ? null : keys;
    }

    private void CheckChunks(List<Box> samples, uint[] sizes, Box[] data)
    {
        var offsets32 = Optional(samples, "stco");
        var offsets64 = Optional(samples, "co64");
        if (offsets32.HasValue == offsets64.HasValue)
            throw Invalid("MP4 must have exactly one chunk offset table.");
        var offsets = (offsets32 ?? offsets64)!.Value;
        var bytes = offsets32.HasValue ? 4 : 8;
        var chunks = Entries(offsets, bytes, sizes.Length);
        var mapping = Require(samples, "stsc");
        var runs = Entries(mapping, entryBytes: 12, chunks);
        var table = new (uint First, uint Count)[runs];
        for (var i = 0; i < runs; i++)
        {
            var at = mapping.Start + 8L + 12L * i;
            var first = U32(at);
            var count = U32(at + 4);
            if (first > chunks || (i == 0 ? first != 1 : first <= table[i - 1].First) ||
                count == 0 || count > sizes.Length || U32(at + 8) != 1)
                throw Invalid("Invalid MP4 sample-to-chunk table.");
            table[i] = (first, count);
        }
        var sample = 0;
        var run = 0;
        var dataIndex = 0;
        ulong previousEnd = 0;
        for (var chunk = 1; chunk <= chunks; chunk++)
        {
            if (run + 1 < runs && chunk == table[run + 1].First) run++;
            if (table[run].Count > sizes.Length - sample)
                throw Invalid("MP4 chunks exceed the number of video samples.");
            var offsetAt = offsets.Start + 8L + (chunk - 1L) * bytes;
            var from = bytes == 4 ? U32(offsetAt) : U64(offsetAt);
            ulong size = 0;
            for (var end = sample + (int)table[run].Count; sample < end; sample++)
            {
                if ((sample & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                size += sizes[sample];
            }
            while (dataIndex < data.Length && from >= (ulong)data[dataIndex].End) dataIndex++;
            if (dataIndex == data.Length || from < previousEnd || from < (ulong)data[dataIndex].Start || size > (ulong)data[dataIndex].End - from)
                throw Invalid("MP4 chunks overlap, are out of order, or extend outside their local media data.");
            previousEnd = from + size;
        }
        if (sample != sizes.Length) throw Invalid("MP4 chunks do not cover every video sample.");
    }

    private int Entries(Box box, int entryBytes, int max, int maxVersion = 0)
    {
        if (box.Length < 8) throw Invalid($"Truncated MP4 {box.Type} table.");
        FullVersion(box, maxVersion: maxVersion);
        var count = U32(box.Start + 4);
        if (count == 0 || count > max || box.Length != 8L + entryBytes * (long)count)
            throw Invalid($"Invalid MP4 {box.Type} table size.");
        return (int)count;
    }

    private byte FullVersion(Box box, int maxVersion = 0, uint flags = 0, uint flagsMask = 0)
    {
        if (box.Length < 4) throw Invalid($"Truncated MP4 {box.Type} header.");
        var header = U32(box.Start);
        if (header >> 24 > maxVersion || ((header & 0xFFFFFF) & ~flagsMask) != flags)
            throw Invalid($"Unsupported MP4 {box.Type} version or flags.");
        return (byte)(header >> 24);
    }

    private List<Box> Children(Box parent) => Boxes(parent.Start, parent.End);

    private List<Box> Boxes(long from, long until, bool root = false)
    {
        var boxes = new List<Box>();
        var at = from;
        while (at < until)
        {
            if (++_boxCount > MaxBoxes || until - at < 8) throw Invalid("Too many or truncated MP4 boxes.");
            ulong size = U32(at);
            var type = Code(at + 4);
            var header = 8;
            if (size == 1)
            {
                if (until - at < 16) throw Invalid("Truncated extended MP4 box size.");
                size = U64(at + 8);
                header = 16;
            }
            else if (size == 0 && root && type == "mdat") size = (ulong)(until - at);
            if (type == "uuid") header += 16;
            if (size < (ulong)header || size > (ulong)(until - at))
                throw Invalid("MP4 box extends beyond its parent or has invalid length.");
            boxes.Add(new(type, at + header, at + (long)size));
            at += (long)size;
        }
        return boxes;
    }

    private static Box Require(List<Box> boxes, string name) => Optional(boxes, name)
        ?? throw Invalid($"Missing MP4 {name} box.");

    private static Box? Optional(List<Box> boxes, string name)
    {
        Box? match = null;
        foreach (var box in boxes)
        {
            if (box.Type != name) continue;
            if (match.HasValue) throw Invalid($"Duplicate MP4 {name} box.");
            match = box;
        }
        return match;
    }

    private void Read(long at, Span<byte> bytes)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (stream.Position != at) stream.Position = at;
        stream.ReadExactly(bytes);
    }

    private byte U8(long at)
    {
        Span<byte> bytes = stackalloc byte[1];
        Read(at, bytes);
        return bytes[0];
    }

    private ushort U16(long at)
    {
        Span<byte> bytes = stackalloc byte[2];
        Read(at, bytes);
        return BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    private uint U32(long at)
    {
        Span<byte> bytes = stackalloc byte[4];
        Read(at, bytes);
        return BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    private ulong U64(long at)
    {
        Span<byte> bytes = stackalloc byte[8];
        Read(at, bytes);
        return BinaryPrimitives.ReadUInt64BigEndian(bytes);
    }

    private string Code(long at)
    {
        Span<byte> bytes = stackalloc byte[4];
        Read(at, bytes);
        return Encoding.Latin1.GetString(bytes);
    }

    private static uint Gcd(uint a, uint b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    private static InvalidDataException Invalid(string message) => new(message);
    private readonly record struct Box(string Type, long Start, long End)
    {
        internal long Length => End - Start;
    }
}
