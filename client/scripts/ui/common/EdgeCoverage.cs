using Godot;
using static DynamiteUniverse.Ui.Ink;

namespace DynamiteUniverse.Ui;

// A one-pixel alpha ramp centred on each slanted edge smooths steps between
// MSAA coverage levels. It also works on Compatibility, which has no canvas
// MSAA. Axis-aligned joins stay flush and the touch geometry never changes.
internal static class EdgeCoverage
{
    internal static float HalfPixel(CanvasItem target)
    {
        if (MenuRuntime.Current?.UseEdgeCoverage != true) return 0;
        var screen = target.GetViewport().GetFinalTransform() * target.GetGlobalTransformWithCanvas();
        return .5f / Math.Max(.01f, screen.X.Length());
    }

    internal static bool TryDraw(CanvasItem canvas, ReadOnlySpan<Vector2> points, ReadOnlySpan<Color> colors, float radius)
    {
        int n = points.Length;
        if (n is < 3 or > 6) return false;
        Span<Vector2> normals = stackalloc Vector2[n];
        Span<float> widths = stackalloc float[n];
        bool slanted = false;
        for (int i = 0; i < n; i++)
        {
            var edge = points[(i + 1) % n] - points[i];
            if (edge.LengthSquared() < 4 * radius * radius) return false;
            normals[i] = edge.Orthogonal().Normalized();
            widths[i] = edge.X == 0 || edge.Y == 0 ? 0 : radius;
            slanted |= widths[i] > 0;
        }
        if (!slanted) return false;
        Span<Vector2> vertices = stackalloc Vector2[2 * n];
        Span<Color> shades = stackalloc Color[2 * n];
        float winding = Math.Sign(normals[^1].Cross(normals[0]));
        for (int i = 0; i < n; i++)
        {
            int prev = (i + n - 1) % n;
            var a = normals[prev]; var b = normals[i];
            float det = a.Cross(b) * winding;
            if (det < .001f) return false;
            // Intersect the adjacent inset lines. Reject spikes and thin slivers.
            var shift = (b * widths[prev] - a * widths[i]).Orthogonal() / det;
            if (shift.LengthSquared() > 36 * radius * radius) return false;
            vertices[i] = points[i] - shift;
            vertices[i + n] = points[i] + shift;
            shades[i] = colors[i % colors.Length];
            shades[i + n] = shades[i].A(0);
        }
        // Keep the interior and its skirts in a single canvas command.
        Span<int> indices = stackalloc int[3 * (n - 2) + 6 * n];
        int count = 0;
        // Keep the same diagonal as DrawPolygon for a four-colour gradient.
        int first = winding > 0 ? 0 : 1;
        for (int i = first; i < first + n - 2; i++)
        {
            indices[count++] = first == 0 ? n - 1 : 0;
            indices[count++] = i; indices[count++] = i + 1;
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if ((vertices[j] - vertices[i]).Dot(points[j] - points[i]) <= 0) return false;
            if (widths[i] == 0) continue;
            indices[count++] = i; indices[count++] = i + n; indices[count++] = j + n;
            indices[count++] = i; indices[count++] = j + n; indices[count++] = j;
        }
        RenderingServer.CanvasItemAddTriangleArray(canvas.GetCanvasItem(), indices[..count], vertices, shades,
            default, default, default, default, -1);
        return true;
    }
}
