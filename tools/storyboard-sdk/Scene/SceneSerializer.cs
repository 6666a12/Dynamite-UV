using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>Writes the one canonical UVSB representation and retains author provenance outside the script.</summary>
internal sealed class SceneSerializer(CancellationToken cancellation)
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly StringBuilder _output = new();
    private readonly Dictionary<int, SourceCall> _calls = [];
    private int _line = 1;
    private int _depth;
    private int _nodes;
    private int _bytes;

    internal static (string Text, IReadOnlyList<AssetRef> Assets, IReadOnlyDictionary<int, SourceCall> Calls) Serialize(
        SceneBuilder scene, (Backdrop Value, SourceCall? Call)? backdrop,
        IReadOnlyCollection<SceneFragment> definitions, IReadOnlyList<SceneNodeDraft> roots)
    {
        var cancellation = scene.Assets.State.Cancellation;
        cancellation.ThrowIfCancellationRequested();
        if ((long)definitions.Count + roots.Count + 1 > StoryboardLimits.MaxNodes)
            throw SceneChecks.NodeLimitError();
        var fragments = definitions.OrderBy(definition => definition.Id, StringComparer.Ordinal).ToArray();
        var (assets, regions) = CollectImages(scene, fragments, roots, cancellation);
        var writer = new SceneSerializer(cancellation);
        writer.Line("storyboard 0");
        if (backdrop is { } bg)
            writer.Line(bg.Value.ReplacesBackground
                ? $"backdrop mode=\"replace\" color={Color(bg.Value.Color)}"
                : "backdrop mode=\"keep\"", bg.Call);
        foreach (var asset in assets)
            writer.Line($"asset {Quote(asset.Id)} file={Quote(asset.ExportRelativePath, asset.Call, asset.Id)}", asset.Call, asset.Id);
        foreach (var region in regions)
            writer.Line($"region {Quote(region.Id)} asset={Quote(region.Image.Id)} x={Integer(region.X)} y={Integer(region.Y)}" +
                $" width={Integer(region.Width)} height={Integer(region.Height)}", region.Call, region.Id);
        foreach (var fragment in fragments) writer.Fragment(fragment);
        writer.Nodes(roots, topLevel: true);
        return (writer._output.ToString(), Array.AsReadOnly(assets), new ReadOnlyDictionary<int, SourceCall>(writer._calls));
    }

    private static (AssetRef[] Assets, RegionRef[] Regions) CollectImages(SceneBuilder scene,
        IReadOnlyList<SceneFragment> fragments, IReadOnlyList<SceneNodeDraft> roots, CancellationToken cancellation)
    {
        var assets = new SortedDictionary<string, AssetRef>(StringComparer.Ordinal);
        var regions = new SortedDictionary<string, RegionRef>(StringComparer.Ordinal);
        var definitions = new HashSet<SceneFragment>(fragments);
        var pending = new Stack<SceneNodeDraft>(roots);
        var minimumNodes = 1 + fragments.Count + roots.Count;
        foreach (var fragment in fragments) Push(fragment.Children, fragment.Call, fragment.Id);
        while (pending.TryPop(out var node))
        {
            cancellation.ThrowIfCancellationRequested();
            Push(node.Children, node.Call, node.Id);
            if (node is ScenePlacement { Fragment: { } fragment } && !definitions.Contains(fragment))
                throw SceneChecks.FinishError("Placement refers to an undefined fragment.", node.Call, fragment.Call, node.Id);
            if (node is not SceneObject owner) continue;
            if (owner.Image is { } image) Require(image, owner.Call, owner.Id);
            if (owner.Sequence is { } sequence)
            {
                Reserve(1L + sequence.Frames.Count, owner.Call, owner.Id);
                foreach (var frame in sequence.Frames) Require(frame.Image, frame.Call ?? owner.Call, owner.Id);
            }
        }
        return (assets.Values.ToArray(), regions.Values.ToArray());

        void Push(IReadOnlyList<SceneNodeDraft> children, SourceCall? call, string id)
        {
            Reserve(children.Count, call, id);
            foreach (var child in children) pending.Push(child);
        }

        void Reserve(long count, SourceCall? call, string id)
        {
            if (count > StoryboardLimits.MaxNodes - minimumNodes) throw SceneChecks.NodeLimitError(call, id);
            minimumNodes += (int)count;
        }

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
            else Object((SceneObject)node, topLevel);
        }
    }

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
            node.Path is null && node.ClipRect is null && node.Children.Count == 0)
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
        if (node.Path is { } path) Path(node, path);
        if (node.Sequence is { } sequence) Sequence(node, sequence);
        if (node.Gradient is { } gradient) Gradient(node, gradient.Value, gradient.Call ?? node.Call);
        if (node.ClipRect is { } rect) ClipRect(node, rect);
        Nodes(node.Children);
        Close();
    }

    private void Tracks(SceneObject owner, Dictionary<string, SceneTrack> tracks)
    {
        foreach (var (name, track) in tracks.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var keys = track.Finish(owner.Id);
            Open($"track {Quote(name)}", track.Call ?? owner.Call, owner.Id);
            foreach (var key in keys)
            {
                var call = key.Call ?? track.Call ?? owner.Call;
                owner.CheckKeyRange(key.At, call);
                Line($"key at={Time(owner.Clock, key.At)} value={Value(key.Value)}{Easing(key.Ease, call, owner.Id)}", call, owner.Id);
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
        Open($"sequence mode={Quote(sequence.Loops ? "loop" : "once-hold")}", owner.Call, owner.Id);
        foreach (var frame in sequence.Frames)
            Line($"frame {Quote(frame.Image.Id)} duration-ms={Integer(frame.Duration.Value)}", frame.Call ?? owner.Call);
        Close();
    }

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

    private void Close() { --_depth; Line("}", isNode: false); }

    private void Line(string text, SourceCall? call = null, string? id = null, bool isNode = true)
    {
        cancellation.ThrowIfCancellationRequested();
        // Like the KDL reader, count declarations, not closing braces. Spaces and LF still
        // consume bytes. Every interpolated string token was bounded before forming this line.
        if (isNode && ++_nodes > StoryboardLimits.MaxNodes) throw SceneChecks.NodeLimitError(call, id);
        var indentation = 4 * _depth;
        int lineBytes;
        try { lineBytes = indentation + StrictUtf8.GetByteCount(text) + 1; }
        catch (EncoderFallbackException)
        { throw SceneChecks.FinishError("Storyboard source contains invalid Unicode.", call, id: id); }
        if (lineBytes > StoryboardLimits.MaxSourceBytes - _bytes)
            throw SceneChecks.FinishError($"Storyboard source exceeds the UTF-8 byte limit of {StoryboardLimits.MaxSourceBytes}.", call, id: id);
        _bytes += lineBytes;
        _output.Append(' ', indentation).Append(text).Append('\n');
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

    private static string Number(double value)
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

    internal static bool FitsQuotedToken(string value, int rawPrefixLength) => QuotedLength(value, rawPrefixLength) >= 0;

    private static int QuotedLength(string value, int rawPrefixLength)
    {
        var length = 2 + rawPrefixLength; // Include both quotes; KDL counts UTF-16 code units, not UTF-8 bytes.
        if (value.Length > StoryboardLimits.MaxTokenLength - length) return -1;
        foreach (var c in value)
        {
            var escape = Escape(c);
            length += escape == '\0' ? 1 : escape == 'u' ? 4 + (c < 0x10 ? 1 : c < 0x100 ? 2 : c < 0x1000 ? 3 : 4) : 2;
            if (length > StoryboardLimits.MaxTokenLength) return -1;
        }
        return length;
    }

    private static string Quote(string value, SourceCall? call = null, string? id = null)
    {
        var length = QuotedLength(value, 0);
        if (length < 0)
            throw SceneChecks.FinishError($"KDL token length exceeds {StoryboardLimits.MaxTokenLength} including quotes and escapes.", call, id: id);
        var text = new StringBuilder(length).Append('"');
        foreach (var c in value)
        {
            var escape = Escape(c);
            if (escape == '\0') text.Append(c);
            else if (escape == 'u') text.Append("\\u{").Append(((int)c).ToString("X", CultureInfo.InvariantCulture)).Append('}');
            else text.Append('\\').Append(escape);
        }
        return text.Append('"').ToString();
    }

    private static char Escape(char c) => c switch
    {
        '"' or '\\' => c,
        '\b' => 'b', '\f' => 'f', '\n' => 'n', '\r' => 'r', '\t' => 't',
        _ when char.IsControl(c) || c is '\u2028' or '\u2029' or '\u200E' or '\u200F' or >= '\u202A' and <= '\u202E'
            or >= '\u2066' and <= '\u2069' or '\uFEFF' => 'u',
        _ => '\0',
    };
}
