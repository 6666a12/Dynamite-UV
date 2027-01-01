using Godot;
namespace DynamiteUniverse.Ui;

public partial class MenuRuntime : Node
{
    public static MenuRuntime Current { get; private set; } = null!;
    internal MenuPreferences Pref { get; private set; } = new();
    internal readonly LibraryVisit Shelf = new();
    internal readonly OpticalStore Meshes = new();
    internal string LoadFailure = "";
    internal float SettingsScroll;
    internal bool SettingsPreview, ReturnToSettings;
    internal float Phase;
    internal bool FirstVisit = true, OpenModes;
    internal readonly List<string> RecentColors = new();
    internal string SettingsOrigin = UiRoutes.Main;
    public override void _Ready()
    {
        // The capture worker validates its supplied user directory before any disk access.
        if (!Video.VideoCaptureInvocation.IsDedicatedBuild) Pref = MenuPreferences.Load();
        _canvasMsaa = RenderingServer.GetRenderingDevice() != null; // GLES3 has no 2D MSAA in 4.7.1.
        _stageSamples = GetWindow().Msaa2D;
        ProcessPriority = 400; // Resolve visibility after the pause and transition clocks.
        GetWindow().Theme = new Theme { DefaultFont = UiFonts.Tech };
        GetTree().AutoAcceptQuit = false;
        GetWindow().CloseRequested += RequestExit;
        GetTree().QuitOnGoBack = false;
    }
    // The optical renderer resolves its own framebuffer. This setting covers the
    // separate 2D polygons used for buttons, slanted panels, overlays and handles.
    private readonly List<TouchPage> _pages = new();
    private bool _canvasMsaa;
    private Viewport.Msaa _stageSamples;
    private int _surfaceQuality = -1;
    internal bool UseEdgeCoverage { get; set; }
    internal Viewport.Msaa MenuSamples => !_canvasMsaa ? Viewport.Msaa.Disabled : Pref.Quality switch
    {
        0 => Viewport.Msaa.Msaa4X,
        1 => Viewport.Msaa.Msaa2X,
        _ => Viewport.Msaa.Disabled
    };
    internal void Track(TouchPage page)
    {
        if (page.GetViewport() != GetWindow()) return;
        _pages.Add(page);
        page.TreeExiting += () => _pages.Remove(page);
    }
    private void UpdateSampling()
    {
        bool menu = TransitionDirector.IsBusy || GetTree().CurrentScene is OnlineScreen or StoreScreen
            || _pages.Exists(static p => p.WantsMenuSampling);
        int quality = menu ? Pref.Quality : -1;
        if (quality == _surfaceQuality) return;
        _surfaceQuality = quality;
        UseEdgeCoverage = quality is 0 or 1;
        GetWindow().Msaa2D = menu ? MenuSamples : _stageSamples;
    }
    private readonly List<Task> _inFlight = new();
    internal void Watch(Task task) { _inFlight.RemoveAll(t => t.IsCompleted); _inFlight.Add(task); }
    private bool _closing;
    private ulong _closeTime;
    public void RequestExit()
    {
        if (_closing) return;
        _closing = true;
        if (GetTree().CurrentScene is SongSelect library) library.CancelLoads();
        // Release the player and its mixing voice before tearing down the tree.
        // A dry run may process many frames inside a single audio buffer.
        GetTree().Paused = true;
        foreach (var n in GetTree().Root.FindChildren("*", "AudioStreamPlayer", true, false))
            if (n is AudioStreamPlayer p) { p.Stop(); p.Stream = null; }
        _closeTime = Time.GetTicksMsec() + 96;
    }
    public override void _Process(double delta)
    {
        if (!_closing) UpdateSampling();
        if (_closing && Time.GetTicksMsec() >= _closeTime && _inFlight.All(t => t.IsCompleted)) GetTree().Quit();
    }
    public override void _EnterTree()
    {
        Current = this;
        ProcessMode = ProcessModeEnum.Always;
    }
    public override void _ExitTree()
    {
        Current = null!;
        // The GL backend can shut down before the managed font resources release
        // their glyph atlases. Only drop size caches after all pages have exited.
        if (!_closing || RenderingServer.GetCurrentRenderingMethod() != "gl_compatibility") return;
        var text = TextServerManager.GetPrimaryInterface();
        foreach (var face in new[] { Ink.Bold, Ink.Normal, Ink.Display, Ink.Regular, MenuStyle.HeadingFont })
            foreach (var rid in face.GetRids()) text.FontClearSizeCache(rid);
    }
}
