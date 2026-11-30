using System.Buffers.Binary;
using System.Numerics;
using DynamiteUniverse.Shared.Storyboard;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: OmegaProbe <generated-v2-pack-root>");
    return 2;
}

var root = Path.GetFullPath(args[0]);
var preflight = StoryboardValidation.CheckPack(root);
foreach (var d in preflight.Diagnostics) Console.WriteLine(d);
if (!preflight.IsValid) return 1;
var scripts = preflight.Charts.Where(c => c.Status == StoryboardChartCheckStatus.Valid)
    .Select(c => c.ScriptPath!).Distinct(StringComparer.Ordinal).ToArray();
if (scripts.Length != 1) throw new InvalidDataException("Expected one uniquely bound storyboard script.");
var script = Path.Combine(root, "storyboard", scripts[0]);
var document = Checked(StoryboardValidation.CheckSource(script));
var sizes = document.Assets.ToDictionary(a => a.Key, a => ReadPngSize(Path.Combine(Path.GetDirectoryName(script)!, a.Value)), StringComparer.Ordinal);
var sampler = Checked(StoryboardSampler.Compile(document, sizes));
var draws = new List<StoryboardDrawItem>(sampler.MaxDrawItems);
var failures = new List<string>();
var assertions = 0;
var seen = new HashSet<int>();
var peakDraws = 0;
var peakVisible = 0;

Require(document.Backdrop == new StoryboardBackdrop(StoryboardBackdropMode.Replace, new(0, 0, 0)), "#1 commandless declaration suppresses native backdrop; replacement black");
Require(document.Assets.Count == 68, "68 distinct referenced source raster assets, including 30 skull frames");
Require(document.VideoClips.Count == 0 && !document.UsesBarClock, "media-ms storyboard without video events");
Sample(1262.5);
Require(draws.Count == 0, "no objects before 1263ms; commandless #1/#2/#176 do not draw");
Sample(1263);
var grad = Required(3);
var intro = Required(4);
Require(draws.IndexOf(grad) < draws.IndexOf(intro), "source declaration order #3 behind #4");
NearVec2(Coord(grad, .5f, 1), new(960, 1080), "#003 BottomCentre anchored at bottom of wide frame");
NearVec2(Coord(intro, .5f, .5f), new(1590, 540), "#004 MX initializes X=600; OSB-to-1080p centre/scale");
Near(Basis(intro, true), 2.25, "#004 initial S=1 times group scale");
NearVec3(intro.Tint, Color(10, 19, 26), "#004 first late tint initializes from 1263");
Sample(6315.5);
intro = Required(4);
NearVec2(Coord(intro, .5f, .5f), new(1117.5f, 540), "#004 midpoint ease 1 is quad-out, X=390");
Near(Basis(intro, true), (1 + .75 * (.3335938 - 1)) * 2.25, "#004 midpoint quad-out scale");
Sample(11289);
NearVec3(Required(5).Tint, Color(10, 19, 26) / 2, "#005 navy-to-black interpolation retained through visible window");
Sample(11367.75);
NearVec3(Required(5).Tint, Color(10, 19, 26) * (.25f / 158), "#005 discarded exact-end reset does not change left-hand color");
Near(Required(5).Opacity, 1, "#005 opaque immediately before cut");
Sample(11368);
Require(draws.All(d => Source(d.Id) is not (3 or 4 or 5)), "intro items absent at final transparent endpoint 11368");
Sample(12631);
var normal = Required(6);
var add = Required(7);
var flipped = Required(11);
Require(normal.Blend == StoryboardBlend.Normal && add.Blend == StoryboardBlend.Add && flipped.Blend == StoryboardBlend.Add,
    "#006 normal, #007/#011 persistent additive from zero-duration P");
Near(add.Opacity, .2, "#007 fade reaches .2 at 12631");
Require(flipped.Transform.M11 < 0 && flipped.Transform.M22 < 0 && add.Transform.M11 > 0 && add.Transform.M22 > 0,
    "#011 H+V flips both local axes; #007 neither");
Sample(21473);
Require(draws.All(d => Source(d.Id) is < 6 or > 13), "welcome layers gone at 21473");

Sample(29052);
var firstFrame = Required(46).Image;
Sample(29081.75);
Require(Required(46).Image == firstFrame, "#046 skull first frame holds until 29082");
Sample(29082);
var secondFrame = Required(46).Image;
Require(secondFrame is not null && firstFrame is not null && secondFrame != firstFrame, "#046 first 30ms frame boundary advances");
Sample(29526);
Require(draws.All(d => Source(d.Id) != 46) && Required(47).Image == firstFrame && Required(48).Image == firstFrame,
    "at 29526 #046 ends, #047/#048 restart independently at skull frame 0");

Sample(41684);
Near(Coord(Required(66), .5f, .5f).X, StageX(900), "#066 loop starts at 41684, X=900");
Near(Coord(Required(67), .5f, .5f).X, StageX(900), "#067 visible at 41684 using first MX start X=900 before its own loop");
Sample(43183.75);
Near(Coord(Required(67), .5f, .5f).X, StageX(900), "#067 pre-loop position holds through 43184");
Sample(43184);
Near(Coord(Required(66), .5f, .5f).X, StageX(300), "#066 first loop midpoint is X=300 at 43184");
Near(Coord(Required(67), .5f, .5f).X, StageX(900), "#067 first loop starts at 43184");
Sample(44683.75);
Near(Coord(Required(66), .5f, .5f).X, StageX(-299.9), "#066 approaches X=−300 from the left limit");
Sample(44684);
Near(Coord(Required(66), .5f, .5f).X, StageX(900), "#066 hard restarts at 44684 with no missing frame or smear");
Sample(46184);
Near(Coord(Required(67), .5f, .5f).X, StageX(900), "#067 hard restarts at 46184");
Sample(51789);
Require(draws.All(d => Source(d.Id) is not (66 or 67) || d.Opacity <= 1e-6), "loop motions continue nominally but both #066/#067 become transparent at 51789");

var phaseFrames = new List<StoryboardImage?>();
for (var f = 0; f < 30; ++f)
{
    Sample(56841 + 30 * f);
    var skull = Required(74);
    phaseFrames.Add(skull.Image);
    var imagePath = skull.Image is { } image ? document.Assets[image.AssetId] : string.Empty;
    Require(string.Equals(Path.GetFileName(imagePath), $"skull{f}.png", StringComparison.OrdinalIgnoreCase),
        $"#074 frame {f} uses the exact original frame suffix, got {imagePath}");
    NearVec3(skull.Tint, Color(15, 147, 250), "#074 late C initializes through fade");
}
Require(phaseFrames.Distinct().Count() == 30 && phaseFrames[0] == firstFrame && phaseFrames[1] == secondFrame,
    "#074 traverses 30 distinct frames in matching sequence order");
Sample(57740.75);
Require(Required(74).Image == phaseFrames[29], "#074 last frame holds up to 57741 boundary");
Sample(57741);
Require(Required(74).Image == phaseFrames[0], "#074 first loop-wrap at 57741");
Near(Required(74).Opacity, 900d / 2527, "#074 looping frame change does not restart object fade");
Sample(58641);
Require(Required(74).Image == phaseFrames[0], "#074 second loop-wrap at 58641");
Sample(59368);
Require(draws.All(d => Source(d.Id) != 74), "#074 ends at 59368 even though LoopForever");

Sample(67894);
var silk = Required(103);
NearVec3(silk.Tint, (Color(15, 147, 250) + Color(189, 100, 246)) / 2, "#103 midpoint C interpolates in linear RGB");
Near(Basis(silk, true), .6671875 * 2.25, "#103 first S starts later but initializes beforehand");
Sample(79578);
var loop = Required(112);
Near(Basis(loop, true), .4447917 * 2.25, "#112 coincident top-level S equals loop start, no double key");
Near(Coord(loop, .5f, .5f).Y, 540, "#112 loop starts at Y=240");
Sample(80078);
loop = Required(112);
Near(Basis(loop, true), (.4447917 + (.45 - .4447917) / 8) * 2.25, "#112 at quarter-half easing 5 progress=1/8");
Near(Coord(loop, .5f, .5f).Y, 241.25 * 2.25, "#112 scale and MY advance concurrently");
Sample(81578);
loop = Required(112);
Near(Basis(loop, true), .45 * 2.25, "#112 loop first turnaround S=0.45");
Near(Coord(loop, .5f, .5f).Y, 250 * 2.25, "#112 loop first turnaround Y=250");
Sample(83578);
loop = Required(112);
Near(Basis(loop, true), .4447917 * 2.25, "#112 continuous repeat boundary restores start scale");
Near(Coord(loop, .5f, .5f).Y, 540, "#112 continuous repeat boundary restores start Y");
Sample(101999.5);
Near(Required(112).Opacity, .5, "#112 fade samples during later loop; no loop reset of alpha");
Sample(104210);
Require(draws.All(d => Source(d.Id) != 112 || d.Opacity <= 1e-6), "#112 becomes transparent at fade end although its motion loop still has iterations");

Sample(142735.75);
Require(draws.All(d => Source(d.Id) != 135 || d.Opacity <= 1e-6), "#135 zero-alpha prefix remains invisible");
Sample(142736);
var charSprite = Required(135);
var t = (142736d - 137684) / (145263 - 137684);
NearVec2(Coord(charSprite, .5f, .5f), new((float)StageX(430), (float)((390 + 20 * BackInOut(t)) * 2.25)),
    "#135 reveals with MY already in motion, first MX start x=430");
Require(charSprite.Transform.GetDeterminant() < 0, "#135 persistent H flip negates transform orientation");
Near(charSprite.Opacity, 1, "#135 hard fade 0→1 at 142736");
Sample(145263);
Require(draws.All(d => Source(d.Id) != 135 || d.Opacity <= 1e-6), "#135 disappears at 145263");
Sample(157894);
var anchor = Required(178);
NearVec2(Coord(anchor, .5f, 1), new(960, 540), "#178 source TopCentre swaps to bottom-centre source anchor with V flip");
Require(Coord(anchor, .5f, 0).Y > 540 && anchor.Transform.M11 < 0, "#178 H+V geometry at rotation zero");
Sample(159157);
anchor = Required(178);
NearVec2(Coord(anchor, .5f, 1), new(960, 540), "#178 rotated flip still preserves adjusted anchor");
Require(anchor.Transform.M12 > 0, "#178 negative OSB radians rotate clockwise convention with H flip applied locally");
Sample(160420);
Require(draws.All(d => Source(d.Id) != 178), "#178 half-open lifetime ends 160420");

Sample(167999);
Near(Required(184).Opacity, 1, "#184 credit initial alpha");
Sample(171157.5);
Near(Required(184).Opacity, .5, "#184 last fade midpoint");
Sample(171788.75);
Require(Required(184).Opacity > 0, "#184 credit visible before final media boundary");
Sample(171789);
Require(draws.All(d => d.Opacity <= 1e-6), "last visible credit ends at 171789");

for (var ms = 1263; ms < 171789; ++ms)
{
    Sample(ms);
    var n = 0;
    var prior = 0;
    foreach (var draw in draws)
    {
        var id = Source(draw.Id);
        if (id < prior) throw new InvalidDataException($"Draw order regression at {ms}ms: {draw.Id}");
        prior = id;
        if (draw.Opacity <= 1e-6) continue;
        n++;
        seen.Add(id);
    }
    peakDraws = Math.Max(peakDraws, draws.Count);
    peakVisible = Math.Max(peakVisible, n);
}
var expected = Enumerable.Range(1, 184).Except(new[] { 1, 2, 176 }).ToHashSet();
Require(seen.SetEquals(expected), $"1ms sweep shows exactly 181 drawable source IDs; missing={string.Join(',', expected.Except(seen))}; extra={string.Join(',', seen.Except(expected))}");
Console.WriteLine($"Compiled {sampler.MaxDrawItems} drawables, {sizes.Count} image assets; integer-ms sweep found {seen.Count} source IDs; peak {peakDraws} draws / {peakVisible} visible (before viewport culling).");
foreach (var failure in failures) Console.Error.WriteLine(failure);
Console.WriteLine($"{assertions - failures.Count}/{assertions} sampler checkpoint assertions passed.");
return failures.Count == 0 ? 0 : 1;

void Sample(double ms) => sampler.Sample(ms / 1000, draws);
StoryboardDrawItem Required(int id)
{
    var found = draws.Where(d => Source(d.Id) == id).ToArray();
    if (found.Length == 1) return found[0];
    failures.Add($"Expected one draw for source #{id}, got {found.Length}");
    return default;
}
void Require(bool ok, string message)
{
    assertions++;
    if (!ok) failures.Add(message);
}
void Near(double got, double expectedValue, string message, double epsilon = .001)
    => Require(Math.Abs(got - expectedValue) <= epsilon, $"{message}: got {got:G9}, wanted {expectedValue:G9}");
void NearVec2(Vector2 got, Vector2 expectedValue, string message, double epsilon = .001)
    => Require(Vector2.Distance(got, expectedValue) <= epsilon, $"{message}: got {got}, wanted {expectedValue}");
void NearVec3(Vector3 got, Vector3 expectedValue, string message, double epsilon = 2e-5)
    => Require(Vector3.Distance(got, expectedValue) <= epsilon, $"{message}: got {got}, wanted {expectedValue}");

static int Source(string id) => id.StartsWith("omega-", StringComparison.Ordinal) && id.Length >= 9 && int.TryParse(id.AsSpan(6, 3), out var i) ? i : 0;
static double StageX(double x) => 240 + 2.25 * x;
static Vector2 Coord(StoryboardDrawItem d, float u, float v) => Vector2.Transform(new Vector2(d.Width * u, d.Height * v), d.Transform);
static float Basis(StoryboardDrawItem d, bool x) => x ? new Vector2(d.Transform.M11, d.Transform.M12).Length() : new Vector2(d.Transform.M21, d.Transform.M22).Length();
static Vector3 Color(byte r, byte g, byte b)
{
    var c = new StoryboardColor(r, g, b).ToLinearRgba();
    return new(c.X, c.Y, c.Z);
}
static double BackInOut(double t)
{
    const double c = 1.70158 * 1.525;
    var x = t * 2;
    if (x < 1) return .5 * x * x * ((c + 1) * x - c);
    x -= 2;
    return .5 * (x * x * ((c + 1) * x + c) + 2);
}
static T Checked<T>(StoryboardResult<T> r) where T : class => r.Value ?? throw new InvalidDataException(r.Diagnostic?.ToString());
static StoryboardTextureSize ReadPngSize(string path)
{
    using var png = File.OpenRead(path);
    Span<byte> header = stackalloc byte[24];
    png.ReadExactly(header);
    if (BinaryPrimitives.ReadUInt64BigEndian(header) != 0x89504e470d0a1a0aUL ||
        BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != 13 || !header[12..16].SequenceEqual("IHDR"u8))
        throw new InvalidDataException($"Not a PNG IHDR: {path}");
    return new(BinaryPrimitives.ReadInt32BigEndian(header[16..]), BinaryPrimitives.ReadInt32BigEndian(header[20..]));
}
