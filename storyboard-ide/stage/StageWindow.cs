using Godot;
using System.Runtime.InteropServices;

namespace StoryboardIde.Stage;

internal sealed record Placement(int X, int Y, int Width, int Height);

// The Chromium page owns keyboard focus and measures the target in physical client pixels.
// Keep the Godot HWND passive, including while it is resized and restored after a modal.
internal sealed class StageWindow
{
    private readonly nint _child;
    private readonly nint _parent;
    private Placement? _bounds;

    public StageWindow(long parent)
    {
        _parent = (nint)parent;
        _child = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        ShowWindow(_child, 0);
        const uint popup = 0x80000000, caption = 0x00c00000, resize = 0x40000, visible = 0x10000000;
        const uint child = 0x40000000, clipSiblings = 0x04000000, disabled = 0x08000000;
        uint style = (uint)GetWindowLongPtr(_child, -16);
        if ((style & child) == 0) SetWindowLongPtr(_child, -8, 0);
        style = (style & ~(popup | caption | resize | visible)) | child | clipSiblings | disabled;
        SetWindowLongPtr(_child, -16, (nint)style);
        SetParent(_child, _parent);
        if (GetParent(_child) != _parent) throw new InvalidOperationException("Cannot attach stage window");
    }

    public void Place(Placement? box)
    {
        if (_bounds == box) return;
        if (box == null) ShowWindow(_child, 0);
        else
        {
            const uint noActivate = 0x10, frameChanged = 0x20, show = 0x40;
            if (GetParent(_child) != _parent || !SetWindowPos(_child, 0, box.X, box.Y, box.Width, box.Height,
                noActivate | show | (_bounds == null ? frameChanged : 0)))
                throw new InvalidOperationException("Cannot position stage window");
        }
        _bounds = box;
    }

    public bool Attached => GetParent(_child) == _parent;
    // Keep rendering at a fixed resolution while Chromium scales the latest native
    // frame. A hidden/minimized Vulkan window can stop presenting altogether.
    public bool Parked => _bounds is { X: < 0 };
    public void Park(Placement size)
    {
        ParkAtSize(_bounds ?? size);
        if (!GetWindowRect(_child, out var child) || !GetWindowRect(_parent, out var parent)
            || child.Right > parent.Left)
            throw new InvalidOperationException("Stage overlaps the host during resize");
    }
    public void ParkAtSize(Placement size) => Place(size with { X = -size.Width - 32, Y = 0 });
    public bool Visible => IsWindowVisible(_child);
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out WindowRect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint child);
    [DllImport("user32.dll")] private static extern nint GetParent(nint child);
    [DllImport("user32.dll")] private static extern nint SetParent(nint child, nint parent);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint child, int cmd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint child, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint child, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint child, int index, nint value);
}
