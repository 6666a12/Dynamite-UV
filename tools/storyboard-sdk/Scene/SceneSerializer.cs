using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;
using static DynamiteUniverse.Storyboard.Sdk.UvsbTokens;

namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>Writes the managed author's UVSB representation and retains author provenance outside the script.</summary>
internal sealed class SceneSerializer(CancellationToken cancellation)
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly StringBuilder _output = new();
    private readonly Dictionary<int, SourceCall> _calls = [];
    private int _line = 1;
    private int _depth;

    internal static BuildSource Serialize(SceneBuilder scene, (Backdrop Value, SourceCall? Call)? backdrop,
        IReadOnlyCollection<SceneFragment> definitions, IReadOnlyCollection<SceneParticle> templates,
        IReadOnlyList<SceneNodeDraft> roots, IReadOnlyList<SceneVideo> videos, IReadOnlyList<SceneHud> hud)
    {
        var cancellation = scene.Assets.State.Cancellation;
        cancellation.ThrowIfCancellationRequested();
        var fragments = definitions.OrderBy(definition => definition.Id, StringComparer.Ordinal).ToArray();
        var particleTemplates = templates.OrderBy(template => template.Id, StringComparer.Ordinal).ToArray();
        var (assets, regions) = CollectImages(scene, fragments, particleTemplates, roots, cancellation);
        var videoAssets = videos.Select(video => video.Asset).DistinctBy(asset => asset.Id, StringComparer.Ordinal)
            .OrderBy(asset => asset.Id, StringComparer.Ordinal).ToArray();
        var writer = new SceneSerializer(cancellation);
        writer.Line("storyboard 0");
        if (backdrop is { } bg)
            writer.Line(bg.Value.ReplacesBackground
                ? $"backdrop mode=\"replace\" color={Color(bg.Value.Color)}"
                : "backdrop mode=\"keep\"", bg.Call);
        foreach (var asset in assets)
            writer.Asset("asset", asset.Id, asset.Snapshot.File, asset.Call);
        foreach (var asset in videoAssets)
            writer.Asset("video-asset", asset.Id, asset.Snapshot.File, asset.Call);
        foreach (var region in regions)
            writer.Line($"region {Quote(region.Id)} asset={Quote(region.Image.Id)} x={Integer(region.X)} y={Integer(region.Y)}" +
                $" width={Integer(region.Width)} height={Integer(region.Height)}", region.Call, region.Id);
        foreach (var fragment in fragments) writer.Fragment(fragment);
        foreach (var template in particleTemplates) writer.Particle($"particle-template {Quote(template.Id)}", template);
        writer.Nodes(roots, topLevel: true);
        foreach (var video in videos.OrderBy(video => video.Clip.AtMilliseconds).ThenBy(video => video.Clip.Id, StringComparer.Ordinal))
            writer.Video(video);
        foreach (var window in hud.OrderBy(window => window.TargetName, StringComparer.Ordinal).ThenBy(window => window.Clock)
                     .ThenBy(window => window.Active.From).ThenBy(window => window.Active.Until))
            writer.Hud(window);
        return new(writer._output.ToString(), new ReadOnlyDictionary<int, SourceCall>(writer._calls));
    }

    private void Asset(string nodeName, string id, AssetFile file, SourceCall? call) =>
        Line($"{nodeName} {Quote(id)} file={Quote(file.ExportRelativePath, call, id)}", call, id);

    private void Video(SceneVideo video)
    {
        var clip = video.Clip;
        var sourceIn = clip.SourceInMilliseconds == 0 ? "" : $" source-in={Integer(clip.SourceInMilliseconds)}";
        Line($"video {Quote(clip.Id)} use={Quote(clip.AssetId)} at={Integer(clip.AtMilliseconds)} until={Integer(clip.UntilMilliseconds)}{sourceIn}",
            video.Call, clip.Id);
    }

    private void Hud(SceneHud hud)
    {
        var id = hud.TargetName;
        var active = hud.Active;
        if (hud.Bases.Count == 0 && hud.Tracks.Count == 0)
            throw SceneChecks.FinishError("HUD window requires at least one opacity or tint property.", active.Call, id: id);
        Open($"hud {Quote(id)} clock={ClockValue(hud.Clock)}", active.Call, id);
        Line($"active from={Time(hud.Clock, active.From)} until={Time(hud.Clock, active.Until)}", active.Call, id);
        foreach (var (name, @base) in hud.Bases.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            Line($"base {Quote(name)} {Value(@base.Value)}", @base.Call ?? active.Call, id);
        if (hud.Tracks.Count > 0) Tracks(hud.Clock, id, active.Call, hud.Tracks, hud.CheckKeyRange);
        Close();
    }

    private static (AssetRef[] Assets, RegionRef[] Regions) CollectImages(SceneBuilder scene,
        IReadOnlyList<SceneFragment> fragments, IReadOnlyList<SceneParticle> particleTemplates,
        IReadOnlyList<SceneNodeDraft> roots, CancellationToken cancellation)
    {
        var assets = new SortedDictionary<string, AssetRef>(StringComparer.Ordinal);
        var regions = new SortedDictionary<string, RegionRef>(StringComparer.Ordinal);
        // Even unreachable definitions are serialized, so their image references must resolve.
        foreach (var template in particleTemplates)
            if (template.Asset is { } image) Require(image, template.Call, template.Id);
        var definitions = new HashSet<SceneFragment>(fragments);
        var pending = new Stack<SceneNodeDraft>(roots);
        foreach (var fragment in fragments)
            foreach (var child in fragment.Children) pending.Push(child);
        while (pending.TryPop(out var node))
        {
            cancellation.ThrowIfCancellationRequested();
            foreach (var child in node.Children) pending.Push(child);
            if (node is ScenePlacement { Fragment: { } fragment } && !definitions.Contains(fragment))
                throw SceneChecks.FinishError("Placement refers to an undefined fragment.", node.Call, fragment.Call, node.Id);
            if (node is SceneEmitter { Particle.Asset: { } particleImage }) Require(particleImage, node.Call, node.Id);
            if (node is not SceneObject owner) continue;
            if (owner.Image is { } image) Require(image, owner.Call, owner.Id);
            if (owner.Sequence is { } sequence)
                foreach (var frame in sequence.Frames) Require(frame.Image, frame.Call ?? owner.Call, owner.Id);
        }
        return (assets.Values.ToArray(), regions.Values.ToArray());

        void Require(ImageRef image, SourceCall? source, string id)
        {
            cancellation.ThrowIfCancellationRequested();
            scene.CheckImage(image, id, source, BuildPhase.Serialize);
            if (image is RegionRef region)
            {
                regions.TryAdd(region.Id, region);
                assets.TryAdd(region.Image.Id, region.Image);
            }
            else if (image is AssetRef asset) assets.TryAdd(asset.Id, asset);
        }
    }

    private void Fragment(SceneFragment fragment)
    {
        if (fragment.Children.Count == 0)
            throw SceneChecks.FinishError("Fragment body must not be empty.", fragment.Call, id: fragment.Id);
        Open($"fragment {Quote(fragment.Id)} clock={ClockValue(fragment.Clock)} duration={Time(fragment.Clock, fragment.Duration)}",
            fragment.Call, fragment.Id);
        Nodes(fragment.Children);
        Close();
    }

    private void Nodes(IReadOnlyList<SceneNodeDraft> nodes, bool topLevel = false)
    {
        foreach (var node in nodes.OrderBy(node => node.Order).ThenBy(node => node.Id, StringComparer.Ordinal))
        {
            if (node is ScenePlacement place) Placement(place, topLevel);
            else if (node is SceneEmitter emitter) Emitter(emitter);
            else Object((SceneObject)node, topLevel);
        }
    }

    private void Emitter(SceneEmitter emitter) =>
        Particle($"emitter {Quote(emitter.Id)} clock={ClockValue(emitter.Clock)}{Order(emitter.Order)}", emitter.Particle, emitter.Clock);

    private void Particle(string header, SceneParticle particle, Clock clock = Clock.Media)
    {
        var id = particle.Id;
        if (particle.Seed is { } seed) header += $" seed={Integer(seed)}";
        if (particle.Blend is { } blend) header += $" blend={Value(blend)}";
        if (particle.Asset is { } asset) header += $" asset={Quote(asset.Id)}";
        if (particle.Look is { } look) header += $" look={Look(look)}";
        Open(header, particle.Call, id);
        foreach (var item in particle.Body)
        {
            var call = item.Call ?? particle.Call;
            var text = item switch
            {
                SceneEmitterItem.Active x => $"active from={Time(clock, x.From)} until={Time(clock, x.Until)}",
                SceneEmitterItem.Origin x => $"origin x={Number(x.X)} y={Number(x.Y)}",
                SceneEmitterItem.PointArea => "area shape=\"point\"",
                SceneEmitterItem.RectArea x => $"area shape=\"rect\" width={Number(x.Width)} height={Number(x.Height)}",
                SceneEmitterItem.CircleArea x => $"area shape=\"circle\" radius={Number(x.Radius)}",
                SceneEmitterItem.Velocity x => $"velocity angle={Number(x.Angle)} spread={Number(x.Spread)} speed-min={Number(x.SpeedMin)} speed-max={Number(x.SpeedMax)}",
                SceneEmitterItem.Lifetime x => $"lifetime min-ms={Integer(x.MinMs)} max-ms={Integer(x.MaxMs)}",
                SceneEmitterItem.Size x => $"size min={Number(x.Min)} max={Number(x.Max)}",
                SceneEmitterItem.Physics x => $"physics gravity-x={Number(x.GravityX)} gravity-y={Number(x.GravityY)}" +
                    $" wind-x={Number(x.WindX)} wind-y={Number(x.WindY)} drag={Number(x.Drag)}",
                SceneEmitterItem.Life x => $"life at={Number(x.At)} size={Number(x.SizeMultiplier)} color={Color(x.Color)} opacity={Number(x.Opacity)}",
                SceneEmitterItem.Spin x => $"spin angle-min={Number(x.AngleMin)} angle-max={Number(x.AngleMax)}" +
                    $" speed-min={Number(x.SpeedMin)} speed-max={Number(x.SpeedMax)}",
                SceneEmitterItem.Stretch x => $"stretch factor={Number(x.Factor)} max={Number(x.Max)}",
                SceneEmitterItem.Glow x => $"glow width={Number(x.Width)} strength={Number(x.Strength)}" +
                    (x.Color is { } color ? $" color={Color(color)}" : ""),
                SceneEmitterItem.Field x => $"field {Quote(x.Id)} x={Number(x.X)} y={Number(x.Y)}" +
                    OptionalNumber("radius", x.Radius) + OptionalNumber("strength", x.Strength) +
                    OptionalInteger("from-ms", x.FromMs) + OptionalInteger("until-ms", x.UntilMs) +
                    $" ax={Quote(x.Ax, call, id)} ay={Quote(x.Ay, call, id)}",
                SceneEmitterItem.OnDeath x => $"on-death use={Quote(x.TemplateId)} count={Integer(x.Count)}" +
                    OptionalInteger("delay-ms", x.DelayMs) + OptionalNumber("inherit-velocity", x.InheritVelocity),
                SceneEmitterItem.Rate x => $"rate per-second={Number(x.PerSecond)}",
                SceneEmitterItem.Burst x => $"burst at={Time(clock, x.At)} count={Integer(x.Count)}",
                _ => throw new InvalidOperationException("Unsupported particle command.")
            };
            Line(text, call, id);
        }
        Close();
    }

    private static string OptionalNumber(string name, double? value) => value is { } n ? $" {name}={Number(n)}" : "";
    private static string OptionalInteger(string name, int? value) => value is { } n ? $" {name}={Integer(n)}" : "";

    private static string Look(ParticleLook look) => Quote(look switch
    {
        ParticleLook.SoftDot => "soft-dot",
        ParticleLook.Dot => "dot",
        ParticleLook.Spark => "spark",
        ParticleLook.Ring => "ring",
        ParticleLook.Shard => "shard",
        _ => throw new InvalidOperationException("Unsupported particle look.")
    });

    private void Placement(ScenePlacement placement, bool topLevel)
    {
        var id = placement.Id;
        var clock = placement.Clock;
        var header = $"clip {Quote(id)}";
        if (placement.Fragment is { } fragment) header += $" use={Quote(fragment.Id)}";
        else if (topLevel) header += $" clock={ClockValue(clock)}";
        header += $" at={Time(clock, placement.At)}";
        if (placement.Fragment is null) header += $" duration={Time(clock, placement.Duration)}";
        header += Order(placement.Order);
        if (placement.Fragment is not null && placement.Repeat is null)
        {
            Line(header, placement.Call, id);
            return;
        }
        Open(header, placement.Call, id);
        if (placement.Repeat is { } repeat)
            Line($"repeat count={Integer(repeat.Count)} period={Time(clock, repeat.Period)}", repeat.Call ?? placement.Call);
        Nodes(placement.Children);
        Close();
    }

    private void Object(SceneObject node, bool topLevel)
    {
        var id = node.Id;
        var header = node.Kind switch
        {
            NodeKind.Group => $"group {Quote(id)}",
            NodeKind.Sprite => $"sprite {Quote(id)}" + (node.Image is { } image ? $" asset={Quote(image.Id)}" : ""),
            _ => $"shape {Quote(id)} kind={Quote(node.Kind == NodeKind.Rect ? "rect" : "ellipse")}" +
                $" width={Number(node.Size.X)} height={Number(node.Size.Y)}"
        };
        header += (topLevel ? $" clock={ClockValue(node.Clock)}" : "") + Order(node.Order);
        if (node.Kind == NodeKind.Group && node.Active is null && node.Bases.Count == 0 && node.Tracks.Count == 0 &&
            node.Path is null && node.ClipRect is null && node.Stage is null && node.Children.Count == 0)
        {
            Line(header, node.Call, id);
            return;
        }
        if (node.Kind != NodeKind.Group && node.Active is null)
            throw SceneChecks.FinishError("Drawable requires an explicit Active interval.", node.Call, id: id);
        Open(header, node.Call, id);
        if (node.Active is { } active)
            Line($"active from={Time(node.Clock, active.From)} until={Time(node.Clock, active.Until)}", active.Call ?? node.Call);
        foreach (var (name, @base) in node.Bases.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            Line($"base {Quote(name)} {Value(@base.Value)}", @base.Call ?? node.Call);
        Tracks(node, node.Tracks);
        if (node.Stage is { } stage)
        {
            if (stage.World) Open("scene3d", node.Call, id);
            foreach (var part in stage.Parts)
            {
                Open(part.Header, part.Call, id);
                foreach (var field in part.Fields) Line(field, part.Call, id);
                foreach (var (name, val) in part.Bases.OrderBy(k => k.Key, StringComparer.Ordinal))
                    Line($"base {Quote(name)} {Number(val)}", part.Call, id);
                foreach (var (name, texturePath) in part.Textures.OrderBy(k => k.Key, StringComparer.Ordinal))
                    Line($"texture {Quote(name)} file={Quote(texturePath)}", part.Call, id);
                foreach (var vertex in part.Vertices)
                    Line("vertex " + string.Join(" ", vertex.Select(Number)), part.Call, id);
                foreach (var (a,b,c) in part.Triangles)
                    Line($"triangle {Integer(a)} {Integer(b)} {Integer(c)}", part.Call, id);
                Tracks(node, part.Tracks);
                Close();
            }
            if (stage.World) Close();
        }
        if (node.Path is { } path) Path(node, path);
        if (node.Sequence is { } sequence) Sequence(node, sequence);
        if (node.Gradient is { } gradient) Gradient(node, gradient.Value, gradient.Call ?? node.Call);
        if (node.ClipRect is { } rect) ClipRect(node, rect);
        Nodes(node.Children);
        Close();
    }

    private void Tracks(SceneObject owner, Dictionary<string, SceneTrack> tracks)
    {
        if (tracks.Count > 0) Tracks(owner.Clock, owner.Id, owner.Call, tracks, owner.CheckKeyRange);
    }

    private void Tracks(Clock clock, string id, SourceCall? ownerCall, Dictionary<string, SceneTrack> tracks,
        Action<ExactBarTime, SourceCall?> checkKeyRange)
    {
        foreach (var (name, track) in tracks.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            Open($"track {Quote(name)}", track.Call ?? ownerCall, id);
            if (track.Intervals.Count != 0)
            {
                foreach (var part in track.FinishSegments(id))
                {
                    var call = part.Call ?? track.Call ?? ownerCall;
                    checkKeyRange(part.Start, call);
                    checkKeyRange(part.End, call);
                    var progress = (part.ProgressFrom == 0 ? "" : $" progress-from={Number(part.ProgressFrom)}") +
                        (part.ProgressUntil == 1 ? "" : $" progress-until={Number(part.ProgressUntil)}");
                    Line($"segment from={Time(clock, part.Start)} until={Time(clock, part.End)}" +
                        $" start-value={Value(part.From)} end-value={Value(part.To)}{progress}{Easing(part.Ease, call, id)}", call, id);
                }
            }
            else
            {
                foreach (var key in track.FinishKeys(id))
                {
                    var call = key.Call ?? track.Call ?? ownerCall;
                    checkKeyRange(key.At, call);
                    Line($"key at={Time(clock, key.At)} value={Value(key.Value)}{Easing(key.Ease, call, id)}", call, id);
                }
            }
            Close();
        }
    }

    private void Path(SceneObject owner, ScenePath path)
    {
        if (path.Keys.Count == 0)
            throw SceneChecks.FinishError("Path requires a Start key.", path.Call ?? owner.Call, id: owner.Id);
        Open("path", path.Call ?? owner.Call, owner.Id);
        foreach (var key in path.Keys)
        {
            var call = key.Call ?? path.Call ?? owner.Call;
            owner.CheckKeyRange(key.At, call);
            var text = $"key at={Time(owner.Clock, key.At)} x={Number(key.Point.X)} y={Number(key.Point.Y)}";
            if (key.Control1 is { } first && key.Control2 is { } second)
                text += $" c1-x={Number(first.X)} c1-y={Number(first.Y)} c2-x={Number(second.X)} c2-y={Number(second.Y)}";
            var outgoing = key.Control1 is not null || key.Ease is not null ? key.OutgoingCall ?? call : call;
            Line(text + Easing(key.Ease, outgoing, owner.Id), outgoing, owner.Id);
        }
        Close();
    }

    private void Sequence(SceneObject owner, Sequence sequence)
    {
        var phase = sequence.Phase.Numerator == 0 ? "" : $" phase-ms={SequenceTime(sequence.Phase)}";
        Open($"sequence mode={Quote(sequence.Loops ? "loop" : "once-hold")}{phase}", owner.Call, owner.Id);
        foreach (var frame in sequence.Frames)
            Line($"frame {Quote(frame.Image.Id)} duration-ms={SequenceTime(frame.Duration)}", frame.Call ?? owner.Call);
        Close();
    }

    private static string SequenceTime(SequenceMs time) => time.Denominator == 1 ? Integer((int)time.Numerator) :
        Quote(FormattableString.Invariant($"{time.Numerator}/{time.Denominator}"));

    private void Gradient(SceneObject owner, Gradient gradient, SourceCall? call)
    {
        Open($"linear-gradient from-x={Number(gradient.From.X)} from-y={Number(gradient.From.Y)}" +
            $" to-x={Number(gradient.To.X)} to-y={Number(gradient.To.Y)}", call, owner.Id);
        foreach (var stop in gradient.Stops) Line($"stop at={Number(stop.At)} color={Color(stop.Color)}", call);
        Close();
    }

    private void ClipRect(SceneObject owner, SceneClipRect rect)
    {
        var text = $"clip-rect x={Number(rect.X)} y={Number(rect.Y)} width={Number(rect.Width)} height={Number(rect.Height)}";
        var call = rect.Call ?? owner.Call;
        if (rect.Tracks.Count == 0) Line(text, call);
        else
        {
            Open(text, call, owner.Id);
            Tracks(owner, rect.Tracks);
            Close();
        }
    }

    private void Open(string text, SourceCall? call, string id)
    {
        // KDL counts the root as depth one and counts even an empty block as the next depth.
        if (_depth + 1 >= StoryboardLimits.MaxDepth)
            throw SceneChecks.FinishError("Storyboard source nesting limit exceeded.", call, id: id);
        Line(text + " {", call, id);
        ++_depth;
    }

    private void Close() { --_depth; Line("}"); }

    private void Line(string text, SourceCall? call = null, string? id = null)
    {
        cancellation.ThrowIfCancellationRequested();
        try { _ = StrictUtf8.GetByteCount(text); }
        catch (EncoderFallbackException)
        { throw SceneChecks.FinishError("Storyboard source contains invalid Unicode.", call, id: id); }
        _output.Append(' ', 4 * _depth).Append(text).Append('\n');
        if (call is not null) _calls.Add(_line, call);
        ++_line;
    }

    private static string Order(int order) => order == 0 ? "" : $" order={Integer(order)}";
    private static string ClockValue(Clock clock) => clock == Clock.Media ? "\"media-ms\"" : "\"bar\"";
    private static string Time(Clock clock, ExactBarTime at) => clock == Clock.Media ? at.ToString() : Quote(at.ToString());
    private static string Easing(Ease? ease, SourceCall? call, string id) => ease is null ? "" : $" ease={Quote(ease.Name)}" +
        (ease.Expression is { } formula ? $" custom-expr={Quote(formula, call, id)}" : "");
    private static string Integer(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Color(Rgb value) => FormattableString.Invariant($"\"#{value.R:X2}{value.G:X2}{value.B:X2}\"");
    private static string Color(Rgba value) => FormattableString.Invariant($"\"#{value.R:X2}{value.G:X2}{value.B:X2}{value.A:X2}\"");

    private static string Value(object value) => value switch
    {
        double number => Number(number),
        bool flag => flag ? "#true" : "#false",
        Rgb color => Color(color),
        Point2 point => $"{Number(point.X)} {Number(point.Y)}",
        BlendMode blend => blend == BlendMode.Add ? "\"add\"" : "\"normal\"",
        SamplingMode sampling => sampling == SamplingMode.Nearest ? "\"nearest\"" : "\"linear\"",
        _ => throw new InvalidOperationException("Unsupported storyboard value.")
    };

    internal static string Number(double value)
    {
        if (value == 0) return "0"; // Includes IEEE negative zero.
        var roundtrip = value.ToString("R", CultureInfo.InvariantCulture);
        var exponentAt = roundtrip.IndexOf('E');
        if (exponentAt < 0) return TrimDecimal(roundtrip);
        var exponent = int.Parse(roundtrip.AsSpan(exponentAt + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var negative = roundtrip[0] == '-';
        var start = negative ? 1 : 0;
        var significand = roundtrip[start..exponentAt];
        var dot = significand.IndexOf('.');
        var digits = dot < 0 ? significand : significand.Remove(dot, 1);
        var point = (dot < 0 ? digits.Length : dot) + exponent;
        var expanded = point <= 0 ? "0." + new string('0', -point) + digits
            : point >= digits.Length ? digits + new string('0', point - digits.Length)
            : digits.Insert(point, ".");
        return (negative ? "-" : "") + TrimDecimal(expanded);

        static string TrimDecimal(string text) => text.Contains('.') ? text.TrimEnd('0').TrimEnd('.') : text;
    }

}
