using Godot;
using System.IO.Compression;
using System.Text.Json;
namespace DynamiteUniverse.Ui;

internal sealed record Pivot(int Parent, Vector3 Point, Vector3 Axis, float Radians);
internal sealed record Finish(string Id, string Title, string Description, Color Accent, Color Body,
    Color Paper, Color Shell, Color Lamp, Color Alloy, Color Ink, float Fit, float Distance, Pivot[] Pivots)
{
    public const string Base = "res://assets/ui/core/";
    public static readonly Finish[] All = Parse();
    public string File(string suffix) => Base + Id + suffix;
    public static Finish Named(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    private static Finish[] Parse()
    {
        using var input = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(Base + "themes.json"));
        static Vector3 Vec(JsonElement v) => new(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());
        return input.RootElement.EnumerateObject().Select(pair =>
        {
            var val = pair.Value;
            string Str(string key) => val.GetProperty(key).GetString()!;
            Color Hue(string key) => new(Str(key));
            var hinges = val.GetProperty("joints").EnumerateArray().Select(j =>
            {
                var a = Vec(j.GetProperty("angles"));
                return new Pivot(j.GetProperty("parent").GetInt32(), Vec(j.GetProperty("pivot")), a.Normalized(), Mathf.DegToRad(a.Length()));
            }).ToArray();
            return new Finish(pair.Name, Str("title"), Str("finish"), Hue("tint"), Hue("surface"), Hue("paper"),
                Hue("shell"), Hue("lamp"), Hue("alloy"), Hue("body"), val.GetProperty("fit").GetSingle(), val.GetProperty("modeDistance").GetSingle(), hinges);
        }).ToArray();
    }
}

// The conversion tool reads the Blender GLB. This stream only contains vertex/index buffers,
// the linear palette and the 24 actual optical triangles. No stills or pre-rendered animation.
internal sealed record OpticalMesh(Finish Theme, uint Count, uint Solid, uint Total, byte[] Material, byte[] Vertices, byte[] Indices)
{
    public static OpticalMesh Load(Finish theme)
    {
        using var data = new MemoryStream(Godot.FileAccess.GetFileAsBytes(theme.File(".meshgz")));
        using var file = new GZipStream(data, CompressionMode.Decompress);
        using var r = new BinaryReader(file);
        var nv = r.ReadUInt32(); var settle = r.ReadUInt32(); var all = r.ReadUInt32();
        if (nv > 800000 || nv == 0 || all > 2000000 || settle >= all || settle % 3 != 0 || all % 3 != 0)
            throw new InvalidDataException("Invalid DU core mesh");
        byte[] Take(int size) { var buf = new byte[size]; file.ReadExactly(buf); return buf; }
        var mesh = new OpticalMesh(theme, nv, settle, all, Take(344 * 4), Take((int)nv * 32), Take((int)all * 4));
        if (file.ReadByte() != -1) throw new InvalidDataException("Extra mesh data");
        return mesh;
    }
}

internal readonly record struct CorePose(float Phase, float Open, float Lock, float Zoom = 1);
internal static class CoreDrive
{
    public const int BoneFloats = 21 * 16;
    public const int UniformBytes = (BoneFloats + 8) * 4;
    private static Basis X(float a) => new(Vector3.Right, Mathf.DegToRad(a));
    private static Basis Y(float a) => new(Vector3.Up, Mathf.DegToRad(a));
    private static Basis Z(float a) => new(Vector3.Back, Mathf.DegToRad(a));
    public static float Smooth(float t) { t = Math.Clamp(t, 0, 1); return t * t * t * (10 + t * (6 * t - 15)); }
    public static float Integral(float t) => t * t * t * t * (2.5f + t * (t - 3));
    public static void Fill(Span<float> data, Finish finish, CorePose pose, int pixels, int rays)
    {
        Span<Transform3D> part = stackalloc Transform3D[21];
        var (t, q, l, zoom) = pose;
        float u = q * (1 - l), a = t * Mathf.Pi / 8, cycle = Mathf.Sin(2 * a);
        float tilt = (6 - 3 * q) * (1 - l) * cycle;
        var frame = (Z(9 - 6 * u) * Y(36.8f - 9 * u) * X(-47 + 4 * u + tilt)).Scaled(Vector3.One * (1 - .38f * l));
        part[0] = new(frame, Vector3.Zero);
        var bend = 84.52f - 22.5f * t + 8.75f * (Mathf.Sin(2 * a - 1.31f) + Mathf.Sin(1.31f));
        part[1] = new(frame * X(bend - tilt), Vector3.Zero);
        part[2] = new(part[1].Basis * X(-90) * Z(17.43f + 45 * t), Vector3.Zero);
        var travel = 1.18f * u * u * (2 - u);
        var h = .26f + 1.38f * u;
        float lean = Mathf.RadToDeg(Mathf.Atan2(travel, h)), len = Mathf.Sqrt(h * h + travel * travel);
        for (int side = 0; side < 2; side++)
        {
            var d = 1 - 2 * side;
            part[3 + side] = part[0] * new Transform3D(Z(180 * side), new(0, d * 1.38f * u, 0));
            for (int i = 0; i < 2; i++)
            {
                int sign = 2 * i - 1;
                var b = Z(180 * side + sign * lean); b.Y *= len;
                part[5 + side * 2 + i] = part[0] * new Transform3D(b, new(d * sign * (3.61f + travel), 0, 0));
            }
            part[9 + side] = part[0] * new Transform3D(Basis.Identity, new(d * travel, 0, 0));
            part[11 + side] = part[0] * new Transform3D(Basis.FromScale(new(.335f + travel, 1, 1)), new(d * 3.275f, 0, 0));
        }
        for (int i = 0; i < finish.Pivots.Length; i++)
        {
            var j = finish.Pivots[i];
            part[13 + i] = part[j.Parent] * new Transform3D(new Basis(j.Axis, j.Radians * u), j.Point);
        }
        data.Clear();
        for (int i = 0; i < 13 + finish.Pivots.Length; i++)
        {
            ref var p = ref part[i]; var row = data[(16 * i)..];
            Column(row, p.Basis.X); Column(row[4..], p.Basis.Y); Column(row[8..], p.Basis.Z); Column(row[12..], p.Origin); row[15] = 1;
        }
        data[336] = (17.42f + (finish.Distance - 17.42f) * q) * finish.Fit;
        data[337] = .5f + .5f * cycle + .2f * l;
        data[338] = pixels; data[339] = 52f * zoom / 18f; data[340] = rays;
    }
    private static void Column(Span<float> output, Vector3 value)
    { output[0] = value.X; output[1] = value.Y; output[2] = value.Z; }
}
