using Godot;

namespace DynamiteUniverse.Ui;

// DisplayServer reports physical pixels. Intersect with the letterboxed canvas before
// fitting any menu; keyboard, rendering and gameplay continue to own their native spaces.
internal static class MenuFrame
{
    private static readonly bool Mobile = OS.HasFeature("mobile");
    // An editor host can supply a simulated safe area in physical pixels.
    internal static Rect2? SimulatedArea { get; set; }
    internal static float TargetSize(CanvasItem page)
    {
        if (!Mobile && !SimulatedArea.HasValue) return 0;
        float pixels = SimulatedArea.HasValue ? 48 : OS.HasFeature("ios")
            ? 44f * Math.Max(1, DisplayServer.ScreenGetScale())
            : 48f * Math.Max(1, DisplayServer.ScreenGetDpi() / 160f);
        var toPixels = page.GetViewport().GetFinalTransform() * page.GetGlobalTransformWithCanvas();
        return Math.Clamp(pixels / Math.Max(.001f, Math.Min(toPixels.X.Length(), toPixels.Y.Length())), 0, 198);
    }
    internal static void Follow(Node2D page, Action? cancelInput = null)
    {
        var viewport = page.GetViewport();
        FrameMask? mask = null;
        void Fit()
        {
            if (!page.IsInsideTree()) return;
            var target = Layout(viewport);
            if (target == page.Transform) return;
            cancelInput?.Invoke();
            page.Transform = target;
            if (mask == null && target != Transform2D.Identity)
            {
                mask = new FrameMask { ZIndex = 3410 };
                page.AddChild(mask);
            }
            if (mask != null) mask.Visible = target != Transform2D.Identity;
            page.QueueRedraw();
        }
        Fit();
        viewport.SizeChanged += Fit;
        page.TreeExiting += () => viewport.SizeChanged -= Fit;
    }

    private static Transform2D Layout(Viewport viewport)
    {
        var bounds = new Rect2(Vector2.Zero, UiLayout.DesignSize);
        var screen = viewport.GetFinalTransform();
        Rect2 clip;
        if (SimulatedArea is { } area) clip = area;
        else if (OS.HasFeature("mobile"))
        {
            Rect2 safe = DisplayServer.GetDisplaySafeArea();
            if (!safe.HasArea()) return Transform2D.Identity;
            clip = new(safe.Position - (Vector2)DisplayServer.WindowGetPosition(), safe.Size);
        }
        else return Transform2D.Identity;
        if (Mathf.IsZeroApprox(screen.Determinant())) return Transform2D.Identity;
        var inside = bounds.Intersection(screen.AffineInverse() * clip);
        if (!inside.HasArea()) return Transform2D.Identity;
        float scale = Math.Min(inside.Size.X / bounds.Size.X, inside.Size.Y / bounds.Size.Y);
        if (scale >= .9999f) return Transform2D.Identity;
        return new(Vector2.Right * scale, Vector2.Down * scale, inside.GetCenter() - bounds.GetCenter() * scale);
    }
}

// Covers the overscan used by slanted strips without affecting the event coordinate space.
internal sealed partial class FrameMask : Node2D
{
    public override void _Draw()
    {
        var c = Ink.Navy;
        DrawRect(new(-2048, -1080, 6016, 1080), c);
        DrawRect(new(-2048, 1080, 6016, 1080), c);
        DrawRect(new(-2048, 0, 2048, 1080), c);
        DrawRect(new(1920, 0, 2048, 1080), c);
    }
}
