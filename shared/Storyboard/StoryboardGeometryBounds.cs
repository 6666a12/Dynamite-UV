using System.Numerics;

namespace DynamiteUniverse.Shared.Storyboard;

/// <summary>Proves finite scene geometry before float transforms and clipping enter the frame loop.</summary>
internal readonly record struct StoryboardGeometryBounds(double Scale, double Translation)
{
    private const double MaxWorldMagnitude = 1e12;

    internal StoryboardGeometryBounds IncludeTransform(SceneNode source)
    {
        var x = MaxAxis(source, Property.X);
        var y = MaxAxis(source, Property.Y);
        if (source.Path is { } path)
        {
            for (var i = 0; i < path.Length; i++)
            {
                var key = path[i];
                Include(key.Position);
                // Inside [0,1] a cubic stays in the hull of its endpoints and controls.
                if (key.C1 is { } c1) { Include(c1); Include(key.C2); }
                if (i + 1 == path.Length) continue;
                var (min, max) = key.Easing.ProgressRange;
                var next = path[i + 1].Position;
                if (min < 0) Include(StoryboardEasing.Position(key.Position, key.C1, key.C2, next, min));
                if (max > 1) Include(StoryboardEasing.Position(key.Position, key.C1, key.C2, next, max));
            }
        }
        var scale = Math.Max(MaxAxis(source, Property.ScaleX, nonnegative: true), MaxAxis(source, Property.ScaleY, nonnegative: true));
        if (MaxAxis(source, Property.Rotation) > MaxWorldMagnitude)
            throw OutOfBounds(source);
        var world = new StoryboardGeometryBounds(Scale * scale, Translation + Scale * Length(x, y));
        world.Check(source, 1, 0);
        return world;

        void Include(Vector2 point)
        {
            x = Math.Max(x, Math.Abs(point.X));
            y = Math.Max(y, Math.Abs(point.Y));
        }
    }

    internal StoryboardGeometryBounds IncludeStageTransform(string id, SourcePoint point,
        Dictionary<string, float> bases, Dictionary<string, Key[]> tracks)
    {
        double Axis(string name, float fallback = 0) =>
            MaxMagnitude(id, bases.GetValueOrDefault(name, fallback), tracks.GetValueOrDefault(name), name);
        // Rotation preserves length. Bound the largest stretch even when axes change between parents.
        var scale = Math.Max(Axis("sx", 1), Math.Max(Axis("sy", 1), Axis("sz", 1)));
        var x = Axis("x");
        var y = Axis("y");
        var z = Axis("z");
        var world = new StoryboardGeometryBounds(Scale * scale, Translation + Scale * Math.Sqrt(x*x + y*y + z*z));
        if (!(world.Translation + world.Scale <= MaxWorldMagnitude))
            throw new StoryboardError("UVSB054", point, id, "Accumulated 3D transform exceeds the world-space limit.");
        return world;
    }

    internal void CheckClip(SceneNode source, ClipRect clip)
    {
        var rect = clip.Base;
        var x = MaxMagnitude(source.Id, rect.X, clip.Tracks?[(int)ClipProperty.X], "clip-rect x");
        var y = MaxMagnitude(source.Id, rect.Y, clip.Tracks?[(int)ClipProperty.Y], "clip-rect y");
        var width = MaxMagnitude(source.Id, rect.Width, clip.Tracks?[(int)ClipProperty.Width], "clip-rect width", nonnegative: true);
        var height = MaxMagnitude(source.Id, rect.Height, clip.Tracks?[(int)ClipProperty.Height], "clip-rect height", nonnegative: true);
        Check(source, x + width, y + height);
    }

    internal void Check(SceneNode source, double x, double y)
    {
        if (!(Translation + Scale * Length(x, y) <= MaxWorldMagnitude)) throw OutOfBounds(source);
    }

    private static double MaxAxis(SceneNode source, Property property, bool nonnegative = false) =>
        MaxMagnitude(source.Id, source.Base[(int)property].X, source.Tracks[(int)property],
            property == Property.ScaleX ? "scale.x" : "scale.y", nonnegative);

    private static double MaxMagnitude(string id, float baseValue, Key[]? keys, string dimension, bool nonnegative = false)
    {
        double max = Math.Abs(baseValue);
        if (keys is null) return max;
        for (var i = 0; i < keys.Length; i++)
        {
            var key = keys[i];
            max = Math.Max(max, Math.Abs(key.Value.X));
            if (i + 1 == keys.Length) continue;
            // For an authored slice, bounding the whole original curve is
            // conservative and does not accidentally use the next segment's start.
            var (low, high) = key.Curve is { } curve
                ? key.Easing.ValueRange(curve.From.X, curve.Until.X)
                : key.Easing.ValueRange(key.Value.X, keys[i + 1].Value.X);
            if (nonnegative && low < 0)
                throw new StoryboardError("UVSB042", key.Point, id, $"Outgoing easing makes {dimension} negative.");
            // Sampling stores float geometry, so bound both the mathematical and rounded values.
            max = Math.Max(max, Math.Max(Math.Abs(low), Math.Abs(high)));
            max = Math.Max(max, (float)max);
        }
        return max;
    }

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    private static StoryboardError OutOfBounds(SceneNode source) =>
        new("UVSB054", source.Point, source.Id, "Accumulated transform or geometry exceeds the world-space limit.");
}
