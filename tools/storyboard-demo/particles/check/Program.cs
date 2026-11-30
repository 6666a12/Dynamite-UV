using System.Buffers.Binary;
using System.Text.Json;
using DynamiteUniverse.Shared.Storyboard;

const int fps = 60, frames = 2160;
if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: ParticlesCheck <generated bundle>");
    return 2;
}
try
{
    var bundle = Path.GetFullPath(args[0]);
    var doc = Checked(StoryboardValidation.CheckSource(Path.Combine(bundle, "afterlight.uvsb")));
    var sizes = new Dictionary<string, StoryboardTextureSize>(StringComparer.Ordinal);
    Span<byte> header = stackalloc byte[24];
    foreach (var (id, file) in doc.Assets)
    {
        using var png = File.OpenRead(Path.Combine(bundle, file));
        png.ReadExactly(header);
        Require(BinaryPrimitives.ReadUInt64BigEndian(header) == 0x89504E470D0A1A0A &&
            header.Slice(12, 4).SequenceEqual("IHDR"u8), "Invalid PNG header: " + file);
        sizes.Add(id, new(BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..])));
    }
    var sampler = Checked(StoryboardSampler.Compile(doc, sizes));
    using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(bundle, "checkpoints.json")));
    var checks = manifest.RootElement.EnumerateArray().ToDictionary(record => record.GetProperty("frame").GetInt32(),
        record => record.GetProperty("name").GetString()!);
    var samples = new Dictionary<string, StoryboardDrawItem[]>(StringComparer.Ordinal);
    var draws = new List<StoryboardDrawItem>(sampler.MaxDrawItems);
    var peak = 0;
    for (var frame = 0; frame < frames; ++frame)
    {
        sampler.Sample(frame / (double)fps, draws);
        peak = Math.Max(peak, draws.Count);
        if (!checks.TryGetValue(frame, out var key)) continue;
        samples.Add(key, draws.ToArray());
        Console.WriteLine($"  frame {frame:0000}  {key,-24} {draws.Count,3} draws");
    }
    foreach (var (frame, key) in checks.Reverse())
    {
        sampler.Sample(frame / (double)fps, draws);
        Require(draws.SequenceEqual(samples[key]), "Reverse sampling changed: " + key);
    }
    var launch = samples["01-launch"];
    var branches = samples["02-branches"];
    Require(launch.Any(i => i.Id == "launch-0") && branches.Count(i => i.ParticleShape is not null) >= 28 &&
        branches.Any(i => i.ParticleShape == StoryboardParticleShape.Shard) &&
        branches.Any(i => i.ParticleShape == StoryboardParticleShape.Ring), "Missing parent/branched firework visuals.");
    var firstField = samples["04-field-single"];
    var overlap = samples["05-fields-overlap"];
    Require(firstField.Count(i => i.Id.StartsWith("zone-", StringComparison.Ordinal)) == 1 &&
        overlap.Count(i => i.Id.StartsWith("zone-", StringComparison.Ordinal)) == 3 &&
        overlap.Count(i => i.Id.StartsWith("field-stream-", StringComparison.Ordinal)) >= 45, "Missing overlapping field chapter visuals.");
    var gallery = samples["06-shape-gallery"].Where(i => i.Id.StartsWith("look-reference-", StringComparison.Ordinal)).ToArray();
    Require(gallery.Length == 5 && gallery.Select(i => i.ParticleShape).Distinct().Count() == 5 &&
        gallery.All(i => i.ParticleShape is not null && i.Image is null), "Missing or textured native shape swatch.");
    var a = CheckAtlas(samples["07-edge-glow-ab"]);
    var b = CheckAtlas(samples["08-edge-glow-rotated"]);
    Require(a.Transform.M12 != b.Transform.M12, "Sprite did not rotate between atlas checkpoints.");
    var usage = sampler.BuildImageUsage(frames / (double)fps);
    Require(usage.Any(i => i.Image is { AssetId: "atlas-source", Crop: { X: 132, Y: 16, Width: 128, Height: 128 } }),
        "Cropped atlas binding not resident in image plan.");
    Console.WriteLine($"UVSB parse + compile + {frames} forward samples + {checks.Count} reverse checkpoints OK: {sizes.Count} PNGs, peak {peak} draws (bound {sampler.MaxDrawItems}). No Godot launched.");
    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException or JsonException or KeyNotFoundException)
{
    Console.Error.WriteLine("AFTERLIGHT preflight: " + error.Message);
    return 1;
}

static StoryboardDrawItem CheckAtlas(StoryboardDrawItem[] sample)
{
    var off = sample.Single(i => i.Id == "crop-off");
    var on = sample.Single(i => i.Id == "crop-on");
    var x = off.Transform;
    var y = on.Transform;
    // Stretch follows world velocity, not necessarily the rotated local X axis. A pure spin has determinant 1.
    var stretch = x.GetDeterminant();
    Require(off.Image == on.Image && off.Image is { Crop: not null } && off.ParticleGlow is null &&
        on.ParticleGlow is { Width: 15, Strength: 1 } && off.Opacity == on.Opacity &&
        Math.Abs(y.M31 - x.M31 - 540) < .01f && Math.Abs(y.M32 - x.M32) < .01f &&
        x.M11 == y.M11 && x.M12 == y.M12 && x.M21 == y.M21 && x.M22 == y.M22 && stretch > 1.05,
        "Atlas controls do not share a spinning, stretched crop.");
    return off;
}

static void Require(bool rule, string message)
{
    if (!rule) throw new InvalidDataException(message);
}

static T Checked<T>(StoryboardResult<T> result) where T : class =>
    result.Value ?? throw new InvalidDataException(result.Diagnostic?.ToString());
