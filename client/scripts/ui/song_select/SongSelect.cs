using Godot;
using DynamiteUniverse.Game;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Judge;
using DynamiteUniverse.Shared.Score;
using static DynamiteUniverse.Ui.Ink;
namespace DynamiteUniverse.Ui;

public partial class SongSelect : TouchPage
{
    private readonly Chassis _chassis = new();
    private readonly Rail _songs = new(), _difficulties = new();
    private readonly DifficultyReadout _readout = new();
    private readonly Drawer _setup = new();
    private readonly LineEdit _search = new();
    private LibraryVisit Visit => Session.Shelf;
    private LibraryList _list = null!;
    private Audition _audio = null!;
    private CoverArt _art = null!;
    private CoverLoader _covers = null!;
    private Texture2D? _cover;
    private Color _tint;
    private ChartPack? Pack => _list.Current?.Pack;
    private ChartDiff? Chart => _list.Chart;
    private int Diffs => _list.Current?.Entries.Length ?? 0;
    private readonly Dictionary<string, float> _switches = new();
    private const int Row = 149, Cell = 185;
    private float _dt, _coverAt, _auditionAt, _run = -1, _ring, _rowTime, _oldRow;
    private bool _starting, _picker, _editing;
    private string _explain = "", _issueTitle = "", _issueItem = "", _issueFile = "";
    protected override Vector2 ToastPosition => V(741, 61);
    protected override float ToastMax => 510;
    private CancellationTokenSource? _cancelImport;
    private SongFilter _draft, _preDrag;
    private float _repeat;
    private int _stepped;
    private string _stepper = "";
    private const float TrackLeft = 719, TrackWidth = 397;
    private bool Blocked => _explain != "" || _editing;
    protected override bool Enabled => base.Enabled && !_starting && !_picker;
    protected override bool Native(Vector2 at) => !Blocked && _search.GetRect().HasPoint(at);
    internal bool ReadyToPlay => _audio.Valid(Pack, Chart) != null;
    internal static bool OpenFromStore(ChartPack pack, ChartDiff chart) =>
        TransitionDirector.Navigate(UiRoutes.SongSelect, beforeSwitch: () =>
        {
            GameSession.CommitSelection(pack, chart);
            MenuRuntime.Current.Shelf.Focus(pack, chart);
        });

    protected override void Setup()
    {
        GameSession.RefreshInstalledPacks();
        if (Video.VideoCaptureInvocation.Active && GameSession.CurrentSelection is { } selection)
            Visit.Focus(selection.Pack, selection.Diff);
        _list = new(Visit, Pref, GameSession.Packs, GameSession.Scores, Session.Watch); _art = new(Style); _audio = new(this, Visit, Session.Watch,
            GameSession.GetPreloadForNewSelection, GameSession.CachePreload);
        _covers = new(Session.Watch, static pack => ReferenceEquals(GameSession.CurrentSelection?.Pack, pack));
        AddChild(_chassis); _chassis.Set(Style, 0, 1, 0, false, Vector2.Zero, 1);
        _setup.Set(Visit.Drawer, true);
        TextFieldTouch.Attach(_search);
        AddChild(_search); _search.Name = "Search"; _search.Position = V(1100, 16); _search.Size = V(280, 108);
        _search.PlaceholderText = "曲名、曲师、谱师"; _search.Text = Visit.Query;
        _search.MaxLength = 128; _search.ClearButtonEnabled = false;
        _search.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        _search.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _search.AddThemeFontOverride("font", Bold); _search.AddThemeFontSizeOverride("font_size", 25);
        _search.AddThemeColorOverride("font_color", White);
        _search.AddThemeColorOverride("font_placeholder_color", Steel);
        _search.TextChanged += v => { Visit.Query = v; Rebuild(false); };
        _search.TextSubmitted += _ => _search.ReleaseFocus();
        Rebuild(!Visit.RevealSelection && Visit.LibraryId != "");
        Visit.RevealSelection = false;
        if (Session.LoadFailure != "")
        {
            _issueTitle = "无法进入演奏"; _issueItem = Session.LoadFailure;
            _issueFile = Chart?.File ?? ""; _explain = "演奏场景未就绪，请重试。"; Session.LoadFailure = "";
        }
    }
    public override void _ExitTree() => CancelLoads();
    private bool _disposed;
    internal void CancelLoads()
    {
        if (_disposed) return;
        _disposed = true; _cancelImport?.Cancel(); _audio?.Dispose(); _list?.Dispose(); _covers?.Dispose();
    }
    private void Remember()
    {
        Visit.Drawer = _setup.Open;
        if (_restoreAfterScan) return;
        Visit.Top = _songs.Offset;
        Visit.Difficulty = _difficulties.Offset;
    }
    private bool _restoreAfterScan;
    private void Rebuild(bool restore, bool refill = true)
    {
        var priorPack = Visit.LibraryId;
        var priorChart = Visit.ChartId;
        _list.Rebuild(refill);
        _restoreAfterScan = restore && _list.Busy;
        if (!_list.Busy && (priorPack != Visit.LibraryId || priorChart != Visit.ChartId))
            restore = false;
        _songs.Reset(restore ? Visit.Top : 0, (_list.Rows.Count - 5) * Row);
        if (!restore || Visit.LibraryId == "") LocateSong(true);
        Refresh(true, restore);
    }
    private void LocateSong(bool instant)
    {
        var y = _list.Selected * Row;
        if (y < _songs.Offset) _songs.To(y, instant);
        if (y > _songs.Offset + 4 * Row) _songs.To(y - 4 * Row, instant);
    }
    private void Refresh(bool replaced, bool restore = false)
    {
        if (replaced)
        {
            _covers.Select(Pack);
            UpdateCover();
            _difficulties.Reset(restore ? Visit.Difficulty : 0, (Diffs - 4) * Cell);
        }
        _readout.Set(Chart, Age, Full, replaced);
        if (!restore) ReachDifficulty(replaced);
        _audio.Choose(Pack, Chart);
        if (Video.VideoCaptureInvocation.Active && _audio.Valid(Pack, Chart) is { } pinned)
            _list.Note(Chart!, pinned);
    }
    private void UpdateCover()
    {
        var current = _covers.Current;
        if (_cover != current?.Texture) _coverAt = Age;
        _cover = current?.Texture;
        _tint = Pref.Reflections ? current?.Tint ?? Style.Lamp : Style.Lamp;
    }
    private void ReachDifficulty(bool instant)
    {
        if (Diffs < 5) return;
        float x = _list.Difficulty * Cell;
        float v = _difficulties.Offset;
        if (x < v) _difficulties.To(x, instant);
        else if (x > v + 3 * Cell) _difficulties.To(x - 3 * Cell, instant);
    }
    protected override void Step(float dt)
    {
        _dt = dt;
        if (_editing && _stepper != "" && Pressed == _stepper)
        {
            _repeat -= dt;
            if (_repeat <= 0)
            {
                Nudge(_stepper);
                _stepped++; _repeat = _stepped < 5 ? .116f : _stepped < 14 ? .066f : .036f;
            }
        }
        _setup.Step(dt, Motion, Pressed == "setup");
        _songs.Tick(dt, Full); _difficulties.Tick(dt, Full);
        if (Ambient && _setup.Value <= 0) _ring = (_ring + dt) % 6;
        if (_list.Poll()) Rebuild(_restoreAfterScan, false);
        _list.QueueVisible((int)(_songs.Offset / Row) - 1, (int)(_songs.Offset / Row) + 7);
        UpdateCover();
        int first = (int)(_songs.Offset / Row);
        _covers.QueueVisible(_list.Rows, first, first + 6);
        if (!_starting)
        {
            bool prev = _audio.Playing;
            _audio.Step(dt, Pref.LoopPreview, _list);
            if (!prev && _audio.Playing) _auditionAt = Age;
        }
        if (_starting && _run < 0 && !TransitionDirector.IsBusy)
        {
            _starting = false; _audio.Choose(Pack, Chart);
            Say("未能进入演奏，请重试", true);
        }
        if (_run >= 0)
        {
            _run += dt;
            if (Off || _run >= (Full ? .16f : .07f)) Launch();
        }
        _search.Visible = !Blocked;
        _search.Modulate = White.A(Enter);
        Remember();
    }
    private void ChangeDrawer(bool open)
    {
        _setup.Set(open, Off);
        if (!open) ReachDifficulty(!Full);
        Visit.Drawer = open;
    }
    protected override void Back()
    {
        if (_search.HasFocus()) { _search.ReleaseFocus(); return; }
        if (_explain != "") { _explain = ""; return; }
        if (_editing) { _editing = false; return; }
        if (_setup.Open) { ChangeDrawer(false); return; }
        _audio.Stop(); Remember(); Session.OpenModes = true;
        if (!TransitionDirector.Navigate(UiRoutes.Main, TransitionKind.Back)) Say("无法返回模式选择", true);
    }
    protected override void TouchStart(string key, Vector2 at)
    {
        if (_search.HasFocus()) _search.ReleaseFocus();
        if (key.StartsWith("row") || key == "shelf") _songs.Halt();
        if (key.StartsWith("diff")) _difficulties.Halt();
        if (_editing)
        {
            _stepper = key is "minimum-" or "minimum+" or "maximum-" or "maximum+" ? key : "";
            _repeat = .36f; _stepped = 0; _preDrag = _draft;
        }
    }
    protected override void TouchEnd(string key, bool accepted)
    {
        if (!accepted && key == _stepper && _stepped > 0) _draft = _preDrag;
    }
    protected override void Pan(string id, Vector2 delta, Vector2 point, bool end, bool canceled)
    {
        if (id == "rows") _songs.Drag(delta.Y, _dt, end, canceled);
        if (id == "diff") _difficulties.Drag(delta.X, _dt, end, canceled, Cell);
        if (_editing && id is "min-range" or "max-range")
        {
            if (canceled) _draft = _preDrag; else Level(id, point.X);
        }
    }
    protected override void Command(string key)
    {
        if (key.StartsWith("row:"))
        {
            int n = int.Parse(key.AsSpan(4));
            if (n < 0 || n >= _list.Rows.Count || n == _list.Selected) return;
            _oldRow = _list.Selected; _rowTime = Age;
            _list.Select(n); LocateSong(!Full); Refresh(true); return;
        }
        if (key.StartsWith("diff:"))
        {
            int n = int.Parse(key.AsSpan(5));
            if (n == _list.Difficulty || n >= Diffs) return;
            _list.Select(_list.Selected, n); Refresh(false); return;
        }
        switch (key)
        {
            case "back": Back(); return;
            case "clear-query": _search.Text = ""; Visit.Query = ""; Rebuild(false); return;
            case "setup": ChangeDrawer(!_setup.Open); return;
            case "settings":
                Remember(); _audio.Stop(); Session.SettingsOrigin = UiRoutes.SongSelect;
                if (!TransitionDirector.Navigate(UiRoutes.Settings)) Say("无法打开设置", true);
                return;
            case "listen":
                if (_audio.SoundReady || _audio.Playing) _audio.Toggle(); else if (_audio.Problem != "") ShowIssue();
                return;
            case "import": ChooseZip(); return;
            case "filter":
                _draft = Visit.Filter; _editing = true; _songs.Halt(); _difficulties.Halt(); return;
            case "minimum-":
            case "minimum+":
            case "maximum-":
            case "maximum+":
                if (_stepped == 0) Nudge(key);
                _stepper = ""; return;
            case "min-range": case "max-range": Level(key, Finger.X); return;
            case "new": _draft = _draft with { Unplayed = !_draft.Unplayed }; return;
            case "cancel-filter": _editing = false; return;
            case "clear-filter": _draft = SongFilter.Any; goto case "apply-filter";
            case "apply-filter":
                _editing = false;
                if (Visit.Filter != _draft) { Visit.Filter = _draft; Rebuild(false); }
                return;
            case "close-error": _explain = ""; return;
            case "start":
                if (!_audio.SoundReady) { if (_audio.Problem != "") ShowIssue(); else if (_audio.IsLoading) Say("正在读取当前谱面"); return; }
                _starting = true; _run = 0; Remember(); return;
            case "speed-": Config.FallSpeedLevel = GameplayFallSpeed.Clamp(Config.FallSpeedLevel - 1); break;
            case "speed+": Config.FallSpeedLevel = GameplayFallSpeed.Clamp(Config.FallSpeedLevel + 1); break;
            case "normal":
            case "hard":
                var mode = key == "hard" ? GameplayMode.Hardcore : GameplayMode.Standard;
                if (Config.GameplayMode == mode) return;
                Config.GameplayMode = mode;
                Rebuild(true); break;
            case "bleed":
                if (Config.GameplayMode == GameplayMode.Hardcore) { Say("Hardcore 模式强制开启 BLEED"); return; }
                Config.BleedEnabled = !Config.BleedEnabled; break;
            case "mirror": Config.MirrorEnabled = !Config.MirrorEnabled; break;
            case "auto": Config.AutoEnabled = !Config.AutoEnabled; break;
            default: return;
        }
        if (!Config.TrySave()) Say("设置未能保存", true);
    }
    private void ShowIssue()
    {
        _issueTitle = _audio.Problem.Contains("音频") ? "无法播放音频" : "无法读取谱面";
        _issueItem = $"{Pack?.Title}   /   {Chart?.Display}";
        _issueFile = Chart?.File ?? "";
        _explain = _audio.Problem.Replace('\\', '/').Trim();
        if (Pack != null)
        {
            string root = ProjectSettings.GlobalizePath(Pack.DirPath).Replace('\\', '/').TrimEnd('/') + "/";
            _explain = _explain.Replace(root, "", StringComparison.OrdinalIgnoreCase);
        }
    }
    internal bool VideoCaptureReadyToStart => ReadyToPlay && !_starting && !_covers.Pending;
    internal ulong? VideoCapturePreviewStartFrame => _audio.CaptureStartFrame;

    private void VerifyCaptureTarget(string chartId)
    {
        if (!Video.VideoCaptureInvocation.Active || GameSession.CurrentSelection is not { } target ||
            Pack != target.Pack || Chart != target.Diff || Chart.ChartId != chartId || !ReadyToPlay)
            throw new InvalidDataException($"Selected chart does not match capture request '{chartId}'.");
    }

    internal void PrepareVideoCapture(string chartId, bool preview)
    {
        VerifyCaptureTarget(chartId);
        if (preview) _audio.BeginCapturePreview();
    }

    internal void StartVideoCapture(string chartId)
    {
        VerifyCaptureTarget(chartId);
        _starting = true;
        Launch();
    }

    private void Launch()
    {
        _run = -1;
        var loaded = _audio.Valid(Pack, Chart);
        if (loaded == null || Pack == null || Chart == null) { _starting = false; return; }
        var pack = Pack; var chart = Chart;
        _audio.Stop();
        var relay = new TrackRelayPresentation(pack.Title, DifficultyReadout.ChartName(chart), _cover);
        if (!TransitionDirector.Navigate(UiRoutes.Gameplay, TransitionKind.Gameplay, beforeSwitch: () =>
        {
            Session.Meshes.Clear();
            GameSession.CommitSelection(pack, chart, loaded);
            _covers.HandOff(pack);
        }, relay: relay))
        {
            _starting = false; Say("无法打开演奏场景", true);
        }
    }
    private void ChooseZip()
    {
        _picker = true;
        var code = DisplayServer.FileDialogShow("选择 ZIP 谱包", "", "", false, DisplayServer.FileDialogMode.OpenFile,
            ["*.zip ; ZIP ; application/zip,application/x-zip-compressed"], Callable.From<bool, string[], int>(Picked));
        if (code != Error.Ok) { _picker = false; Say("无法打开文件选择器", true); }
    }
    private void Picked(bool selected, string[] paths, int filter)
    {
        if (!IsInsideTree()) return;
        if (!selected || paths.Length != 1) { _picker = false; return; }
        Session.Watch(Import(paths[0]));
    }
    internal async Task Import(string path)
    {
        _picker = true;
        using var cancel = _cancelImport = new();
        using var importer = new LocalZipChartImporter();
        try
        {
            var pack = await Task.Run(() => importer.Prepare(path, cancel.Token));
            if (cancel.IsCancellationRequested || !IsInsideTree()) return;
            importer.Install(pack); GameSession.RescanPacks();
            _list.Dispose(); _list = new(Visit, Pref, GameSession.Packs, GameSession.Scores, Session.Watch);
            Visit.Query = ""; _search.Text = ""; Visit.Filter = SongFilter.Any; Visit.LibraryId = pack.LibraryId; Visit.ChartId = "";
            Rebuild(false); Say("谱包已导入");
        }
        catch (Exception e)
        {
            if (!cancel.IsCancellationRequested)
            {
                _issueTitle = "无法导入谱包"; _issueFile = Path.GetFileName(path); _issueItem = ""; _explain = e.Message;
            }
        }
        finally { if (!cancel.IsCancellationRequested) { _picker = false; _cancelImport = null; } }
    }

    protected override void PaintPage()
    {
        // A final redraw can already be queued when the window requests shutdown.
        if (_disposed) return;
        var p = Pen;
        float drawer = _setup.Value;
        float opacity = Full ? 1 - Range(drawer, 0, .62f) : 1 - drawer;
        float depth = Full ? .5f - .5f * Mathf.Cos(_ring * Mathf.Tau / 6) : 0;
        if (Pack != null && opacity > 0)
        {
            _art.Sleeve(this, _cover, depth, opacity, _tint, Off ? 1 : Range(Age - _coverAt, 0, .15f), _covers.Pending);
            Transport(p, opacity);
        }
        p.Vertical(new(0, 645, 1024, 246), Style.Paper.A(0), Style.Paper);
        p.Fill(new(0, 710, 930, 187), Style.Paper);
        if (opacity > 0 && Pack != null) Levels(p, opacity);
        ShelfRows(p);
        Header(p);
        if (drawer > 0) Configuration(p, drawer);
        DrawerHandle(_setup, "setup", "配置", 0, 809, 417, 120, Style.Paper);
        Footer(p);
        if (_editing) FilterPanel(p);
        if (_explain != "")
        {
            ClearZones(); p.Panel(new(411, 214, 1098, 626), Warning);
            p.Type(_issueTitle, 497, 301, 43, Warning);
            p.Type(_issueItem, 499, 382, 31, White, 913);
            p.Type(_issueFile, 499, _issueItem == "" ? 390 : 432, 24, Steel, 918);
            var lines = _explain.Replace('\\', '/').Replace('\r', ' ').Replace('\n', ' ');
            p.Type(lines, 499, _issueItem == "" ? 469 : 522, 28, White, 918);
            if (_issueItem != "") p.Type("请更换差分或检查本地文件。", 499, 590, 25, Steel, 918);
            Button("close-error", new(1077, 647, 310, 110), "返回选曲", true);
        }
    }
    private void Header(Paint p)
    {
        p.Cut(new(-75, 0, 1119, 116), 42, Style.Paper, Style.Paper.Lightened(.15f), 3);
        p.Arrow(V(86, 58), 18, Navy, -1, 4);
        p.Type("选曲", 144, 56, 47, Navy);
        p.Type("TRACK SELECT", 260, 63, 20, Shadow, 197, Display);
        Zone("back", new(0, 0, 305, 126));
        p.Line(492, 60, 956, 60, Grey.A(.6f));
        if (Heat("back") > 0) p.Line(36, 112, 247, 112, Cyan, 4);
        if (!_setup.Open)
        {
            List<string> flags = [];
            if (Config.GameplayMode == GameplayMode.Hardcore) flags.Add("HARDCORE");
            else if (Config.BleedEffective) flags.Add("BLEED");
            if (Config.MirrorEnabled) flags.Add("MIRROR");
            if (Config.FallSpeedLevel != 10) flags.Add("×" + Config.FallSpeedMultiplier.ToString("0.0"));
            if (flags.Count > 0)
            {
                p.Cut(new(502, 22, 470, 75), 24, Shadow, Style.Body);
                float x = 535;
                if (Config.BleedEffective)
                {
                    DrawPolyline([V(x, 59), V(x + 10, 59), V(x + 17, 45), V(x + 24, 72), V(x + 32, 59), V(x + 44, 59)], Warning, 3, true);
                    x += 62;
                }
                p.Type(string.Join("   ", flags), x, 59, 23, White, 941 - x);
            }
            else for (int i = 0; i < 3; i++) p.Line(928 + i * 12, 69, 934 + i * 12, 51, Shadow, 3);
        }
        p.Cut(new(1011, 0, 966, 142), 34, Shadow, Style.Body);
        p.Cut(new(1034, 15, 421, 111), 13, Night, Style.Body);
        p.Arc(V(1073, 65), 12, 0, Mathf.Tau, White, 3); p.Line(1081, 74, 1091, 84, White, 3);
        if (_search.HasFocus()) p.Beam(V(1047, 122), V(1436, 122), Cyan, 2);
        if (Visit.Query != "")
        {
            p.Line(1400, 58, 1425, 83, Steel, 3); p.Line(1400, 83, 1425, 58, Steel, 3); Zone("clear-query", new(1383, 10, 83, 117));
        }
        p.Line(1505, 52, 1505, 79, White, 3);
        DrawPolyline([V(1493, 70), V(1505, 82), V(1517, 70)], White, 3, true);
        DrawPolyline([V(1488, 79), V(1488, 89), V(1522, 89), V(1522, 79)], White, 3, true);
        p.Type(_picker ? "导入中…" : "导入 ZIP", 1536, 70, 26, White.Lerp(Cyan, Heat("import")), 135);
        Zone("import", new(1464, 3, 226, 135));
        Color a = Visit.Filter.Applied ? Cyan : White.Lerp(Cyan, Heat("filter"));
        for (int i = 0; i < 3; i++) p.Line(1724 + i * 5, 59 + i * 12, 1754 - i * 5, 59 + i * 12, a, 3);
        p.Type(Visit.Filter.Label, 1764, 71, 25, a, 144);
        Zone("filter", new(1690, 0, 230, 141));
    }
    private void Transport(Paint p, float alpha)
    {
        p.Cut(new(234, 632, 516, 69), 0, Navy.A(alpha), Night.A(alpha), 6);
        if (_setup.Value == 0) Zone("listen", new(216, 574, 146, 131));
        var col = (_audio.Problem != "" ? Warning : Cyan).A(alpha);
        if (_audio.Playing)
        {
            for (int i = 0; i < 2; i++) p.Fill(new(276 + i * 12, 655, 6, 22), col);
        }
        else if (_audio.Problem != "") { p.Type("!", 284, 666, 32, col, align: .5f); }
        else p.Poly(col, V(277, 655), V(295, 667), V(277, 680));
        float x = 338 + _audio.Progress * 303;
        p.Line(338, 667, 641, 667, Steel.A(alpha * .35f), 4);
        p.Line(338, 667, x, 667, col, 4);
        p.Line(x, 661, x, 674, White.A(alpha), 4);
        if (Full && _audio.Playing && Age - _auditionAt < .76f)
            p.Dot(V(Mix(313, x, Range(Age - _auditionAt, 0, .76f)), 667), 4.2f, White.A(alpha));
        int secs = (int)Math.Ceiling(Math.Max(0, _audio.Length - _audio.Elapsed));
        string label = _audio.Problem != "" ? "不可用" : _audio.IsLoading ? "···" : $"{secs / 60}:{secs % 60:00}";
        p.Type(label, 725, 665, 23, White.A(alpha), 78, align: 1);
    }
    private void Levels(Paint p, float alpha)
    {
        float u = _difficulties.Offset / Math.Max(1, _difficulties.Limit);
        float sx = Diffs <= 4 ? 456 - (Diffs - 1) * Cell * .5f : 110 + 62 * u - _difficulties.Offset;
        if (_setup.Value == 0) Zone("diff-rail", new(16, 710, 865, 178), 0, Axis.Horizontal, "diff");
        for (int i = 0; i < Diffs; i++)
        {
            var d = _list.Current!.Entries[i]; float x = sx + Cell * i;
            if (x < -82 || x > 953) continue;
            bool selected = i == _list.Difficulty;
            var tone = selected ? DarkViolet : Navy;
            float a = opacity(x) * alpha;
            var card = new Rect2(x - 85, 718, 170, 147);
            if (selected)
            {
                p.Cut(card, 35, White.A(.85f * a), Style.Paper.Lightened(.49f).A(.82f * a), 3);
                p.Cut(new(x - 85, 857, 137, 8), 2, DarkViolet.A(a), DarkViolet.Lightened(.25f).A(a));
            }
            else if (Heat("diff:" + i) > 0) p.Cut(card, 35, White.A(Heat("diff:" + i) * .32f));
            p.Type(d.Level?.ToString("00") ?? "—", x + 6, 769, selected ? 64 : 42, tone.A(a), 108, Display, .5f, .24f);
            p.Type(d.Display.ToUpperInvariant(), x - 4, 818, 21, tone.A(a), 128, Bold, .5f, .16f);
            float left = Math.Max(16, x - 91), right = Math.Min(869, x + 91);
            if (_setup.Value == 0 && right - left > 60) Zone("diff:" + i, new(left, 710, right - left, 164), 0, Axis.Horizontal, "diff");
        }
        float opacity(float x) => Math.Min(Range(x, -80, 99), 1 - Range(x, 785, 965));
        if (Diffs > 4)
        {
            p.Cut(new(0, 710, 63, 159), 0, Style.Paper.A(.88f), Style.Paper.A(0));
            p.Cut(new(830, 710, 119, 159), 0, Style.Paper.A(0), Style.Paper);
            if (u > .01f) p.Arrow(V(30, 877), 9, Shadow.A(alpha), -1, 3);
            if (u < .99f) p.Arrow(V(875, 877), 9, Shadow.A(alpha), 1, 3);
        }
        for (int i = 0; i < 57; i++) p.Line(62 + i * 14, 877, 62 + i * 14, 885, Grey.A(.8f * alpha), 1.3f);
        if (Diffs > 4) p.Line(62 + 674 * _difficulties.Offset / Math.Max(1, _difficulties.Limit), 879, 162 + 674 * _difficulties.Offset / Math.Max(1, _difficulties.Limit), 879, Navy.A(alpha), 3);
    }
    private void ShelfRows(Paint p)
    {
        float edge(float y) => 1070 - .219f * (y - 142);
        p.Quad(V(1070, 140), V(1920, 140), V(1920, 900), V(edge(900), 900), Shadow, Shadow, Style.Body, Night);
        p.Quad(V(1695, 140), V(1920, 140), V(1920, 900), V(1420, 900), White.A(.07f), Steel.A(.08f), White.A(.13f), White.A(.05f));
        for (int n = 0; n < 53; n++)
        {
            float y = 143 + n * 14.25f, x = edge(y);
            p.Line(x - 4, y, x + (n % 5 == 0 ? 27 : 16), y, Steel.A(.6f), 1.6f);
        }
        Zone("shelf", new(1036, 146, 875, 742), 0, Axis.Vertical, "rows");
        if (_list.Rows.Count == 0)
        {
            p.Type(Visit.Filter.Unplayed && _list.Busy ? "正在核对本地成绩" : GameSession.Packs.Count == 0 ? "本地曲库为空" : "没有匹配的曲目", 1454, 483, 38, White, 704, align: .5f);
            p.Type(GameSession.Packs.Count == 0 ? "从上方导入 ZIP 谱包" : "可调整搜索或筛选条件", 1454, 545, 25, Steel, 674, align: .5f);
            p.Image(_art.Seed, new(332, 259, 268, 290), White.A(.56f));
        }
        int first = Math.Max(0, (int)(_songs.Offset / Row) - 1);
        for (int i = first; i < Math.Min(_list.Rows.Count, first + 8); i++)
        {
            var row = _list.Rows[i];
            float y = 143 + Row * i - _songs.Offset - _songs.Pull;
            if (y > 890 || y + Row < 143) continue;
            float active = i == _list.Selected ? 1 : 0;
            if (Full && _rowTime > 0) active = Mix(i == _oldRow ? 1 : 0, active, Range(Age - _rowTime, 0, .2f));
            float x = edge(y) + 28 - 58 * active + (Full ? (1 - Enter) * 60 : 0);
            var rect = new Rect2(x - 19, y, 1994 - x, Row);
            if (active > 0)
            {
                p.Cut(rect, 37, Navy.A(active), Night.A(active), 3);
                p.Cut(new(1484, y, 142, Row), 87, DarkViolet.A(.18f * active), Violet.A(.3f * active));
                p.Cut(new(x - 20, y, 45, Row), 37, Violet.A(active));
                p.Dot(V(x - 35, y + 74), 16, Shadow.A(active)); p.Dot(V(x - 35, y + 74), 9, Cyan.A(active));
            }
            string key = "row:" + i;
            if (Heat(key) > 0) p.Cut(rect, 37, Cyan.A(.19f * Heat(key)));
            var icon = new Rect2(x + 38, y + 24, 101, 101);
            var image = _covers.Thumbnail(row.Pack);
            p.Fill(icon, Navy.A(.47f));
            p.Image(image ?? _art.Seed, icon, image == null ? White.A(.63f) : White, true);
            p.Type(row.Pack.Title, x + 167, y + 57, active > .5f ? 40 : 34, White, Math.Max(266, (active > .5f && _audio.Playing ? 1564 : 1629) - x - 167), Bold, 0, .09f * active);
            p.Type(row.Pack.Artist, x + 168, y + 104, 24, Steel, Math.Max(271, 1625 - x - 168));
            var bpm = _list.Tempo(i);
            if (bpm != "")
            {
                p.Type(bpm, 1780, y + 76, 28, White, 134, Bold, 1, .12f);
                p.Type("BPM", 1794, y + 81, 16, Steel, 57, Display);
            }
            if (active > .5f && _audio.Playing) for (int j = 0; j < 4; j++)
            {
                float v = Full ? MathF.Sin(Age * 5 + j * 2.74f) : .4f;
                p.Line(1581 + j * 9, y + 90, 1581 + j * 9, y - 10 * v + 70, Cyan.A(.95f), 3.5f);
            }
            p.Line(x + 17, y + Row, 1880, y + Row, Steel.A(.38f));
            var clipped = rect.Intersection(new Rect2(884, 142, 1036, 747));
            if (clipped.Size.Y > 62) Zone(key, clipped, 37, Axis.Vertical, "rows");
        }
    }

    private void Footer(Paint p)
    {
        p.Fill(new(0, 889, 1920, 200), Navy);
        p.Line(0, 889, 1919, 889, Steel.A(.51f), 2);
        p.Line(891, 911, 891, 1055, Grey, 2);
        if (Pack != null && Chart is { } d)
        {
            p.Type(Pack.Title, 68, 957, 43, White, 457);
            p.Type(Pack.Artist, 69, 1019, 26, Steel, 451);
            _readout.Draw(p, Age);
            var best = ReadyToPlay ? _list.Best(Pack, d) : null;
            p.Type("BEST SCORE", 1019, 952, 19, Steel, 202, Regular);
            if (best != null)
            {
                p.Type(ScoreStoreCore.GradeLabel(best.Grade), 949, 986, 58, UiFonts.GradeColor(best.Grade), 85, Display, .5f, .2f);
                p.Type(best.Score.ToString("N0"), 1016, 1008, 44, White, 211);
            }
            else p.Type(_audio.IsLoading ? "···" : _audio.Problem != "" ? "读取失败" : "未游玩", 1018, 1006, 30, White, 214);
        }
        float trigger = Math.Max(Heat("start"), _run >= 0 ? 1 : 0);
        Color active = ReadyToPlay ? Cyan : Steel;
        p.Cut(new(1264, 890, 766, 190), 87, active, White);
        p.Cut(new(1276, 890, 766, 190), 87, Style.Body.Lerp(Cyan, .34f * trigger), Shadow.Lerp(Style.Alloy, .57f), 3);
        p.Cut(new(1610, 891, 488, 189), 86, Style.Accent.A(.09f), Style.Accent.A(.21f));
        p.Line(1365, 892, 1920, 892, active, 3);
        string label = _audio.Problem != "" ? "查看错误" : "START";
        p.Type(label, 1575, Config.AutoEnabled ? 958 : 984, label == "START" ? 63 : 42, active.Lerp(White, trigger), 302, Display, .5f, .28f, label == "START");
        if (Config.AutoEnabled) p.Type("自动演示 · 不计成绩", 1567, 1034, 26, Gold, 362, align: .5f);
        p.Image(_art.Seed, new(1745, 902, 145, 166), Colors.White.A(ReadyToPlay ? 1 : .51f));
        if (trigger > 0) p.Focus(new(1277, 891, 730, 189), 86, Finger, trigger, Cyan);
        if (Pack != null) Zone("start", new(1264, 889, 725, 190), 87);
    }
    private void Configuration(Paint p, float amount)
    {
        float x = 809 * (_setup.Panel - 1), a = _setup.Opacity;
        p.Cut(new(x, 0, 809, 891), 0, Navy.A(a), Shadow.A(a), 2);
        p.Line(x, 2, x + 810, 2, Cyan.A(a), 4);
        Zone("block", new(x, 0, 809, 890));
        p = p.Fade(_setup.Content);
        p.Type("游玩配置", x + 72, 67, 43, White);
        p.Type("PLAY SETUP", x + 283, 79, 18, Cyan, 280, Regular);
        p.Type("落速", x + 74, 163, 31, White);
        p.Type($"× {Config.FallSpeedMultiplier:0.0}", x + 74, 201, 22, Steel);
        p.Stepper(x + 596, 177, $"{Config.FallSpeedLevel:00}", Heat("speed-"), Heat("speed+"), Config.FallSpeedLevel > 1, Config.FallSpeedLevel < 20, 115);
        p.Type("模式", x + 74, 296, 30, White);
        var hard = Config.GameplayMode == GameplayMode.Hardcore;
        for (int n = 0; n < 2; n++)
        {
            string key = n == 0 ? "normal" : "hard";
            var rect = new Rect2(x + 309 + n * 220, 247, 241, 96);
            bool on = hard == (n == 1);
            var tone = on ? (hard ? Warning : Cyan) : Grey;
            p.Cut(rect, 26, tone.Lerp(White, Heat(key) * .2f), tone, 4);
            p.Type(n == 0 ? "Standard" : "Hardcore", rect.GetCenter().X, 293, 27, on ? Navy : White, 193, align: .5f);
            if (amount == 1) Zone(key, rect, 26);
        }
        if (amount == 1)
        {
            Zone("speed-", new(x + 403, 113, 152, 122));
            Zone("speed+", new(x + 640, 113, 150, 122));
        }
        p.Line(x + 68, 236, x + 760, 236, Grey.A(.6f));
        void Switch(int n, string id, string title, string description, bool value, bool locked = false)
        {
            float y = 406 + n * 115;
            p.Line(x + 68, y - 55, x + 760, y - 55, Grey.A(.6f));
            p.Type(title, x + 74, y - 14, 28, White);
            p.Type(description, x + 74, y + 24, 21, Steel, 425);
            if (locked) p.Lock(V(x + 520, y), Cyan);
            var current = _switches.GetValueOrDefault(id, value ? 1 : 0);
            _switches[id] = Mathf.MoveToward(current, value ? 1 : 0, Off ? 1 : _dt / .155f);
            p.Toggle(V(x + 700, y), value, _switches[id], id == "auto" ? Gold : Cyan);
            if (amount == 1) Zone(id, new(x + 60, y - 55, 736, 110));
        }
        Switch(0, "bleed", "BLEED", hard ? "Hardcore 强制开启" : "血量耗尽后结束游玩", Config.BleedEffective, hard);
        Switch(1, "mirror", "Mirror", "镜像谱面", Config.MirrorEnabled);
        Switch(2, "auto", "AUTO", "自动演示 · 不计成绩", Config.AutoEnabled);
        p.Line(x + 68, 694, x + 760, 694, Grey.A(.6f));
        Button("settings", new(x + 413, 729, 349, 116), "全部设置", true, 33,
            opacity: _setup.Content, interactive: amount == 1);
    }
    private void Nudge(string key)
    {
        int delta = key.EndsWith('+') ? 1 : -1;
        _draft = key.StartsWith("minimum") ? _draft with { Min = Math.Clamp(_draft.Min + delta, 1, _draft.Max) }
            : _draft with { Max = Math.Clamp(_draft.Max + delta, _draft.Min, 99) };
    }
    // Most charts use levels 1–20. Preserve the long tail and exact +/- steps for custom charts.
    private static float LevelFraction(int n) => n <= 20 ? (n - 1) / 19f * .78f : .78f + .22f * (n - 20) / 79f;
    private void Level(string key, float x)
    {
        float u = Math.Clamp((x - TrackLeft) / TrackWidth, 0, 1);
        int value = Mathf.RoundToInt(u <= .78f ? 1 + 19 * u / .78f : 20 + 79 * (u - .78f) / .22f);
        _draft = key == "min-range" ? _draft with { Min = Math.Min(value, _draft.Max) } : _draft with { Max = Math.Max(value, _draft.Min) };
    }
    private void FilterPanel(Paint p)
    {
        ClearZones(); p.Panel(new(350, 170, 1220, 740), Cyan);
        p.Type("筛选曲目", 442, 257, 44, White);
        if (_draft != Visit.Filter) p.Type("未应用", 1458, 257, 25, Cyan, 188, align: 1);
        for (int i = 0; i < 2; i++)
        {
            float y = 392 + 148 * i;
            string key = i == 0 ? "minimum" : "maximum";
            var slider = i == 0 ? "min-range" : "max-range";
            int level = i == 0 ? _draft.Min : _draft.Max;
            p.Type(i == 0 ? "最低等级" : "最高等级", 442, y, 31, White);
            var end = TrackLeft + TrackWidth;
            var thumb = TrackLeft + LevelFraction(level) * TrackWidth;
            p.Line(TrackLeft, y, end, y, Grey, 5);
            p.Line(i == 0 ? thumb : TrackLeft, y, i == 0 ? end : thumb, y, Cyan, 5);
            foreach (int n in new[] { 1, 5, 10, 15, 20, 99 })
            {
                var x = TrackLeft + LevelFraction(n) * TrackWidth;
                p.Line(x, y - 7, x, y + 7, Steel, 2);
                p.Type(n.ToString(), x, y + 36, 17, Steel, 47, Regular, .5f);
            }
            p.Cut(new(thumb - 18, y - 24, 36, 48), 10, Cyan, White, 3);
            Zone(slider, new(TrackLeft - 41, y - 58, TrackWidth + 82, 126), 0, Axis.Slider, slider);
            p.Stepper(1336, y, level.ToString("00"), Heat(key + "-"), Heat(key + "+"),
                level > (i == 0 ? 1 : _draft.Min), level < (i == 0 ? _draft.Max : 99), 113);
            Zone(key + "-", new(1162, y - 61, 124, 122));
            Zone(key + "+", new(1384, y - 61, 124, 122));
        }
        p.Type("仅显示未游玩", 442, 672, 31, White);
        p.Toggle(V(1425, 672), _draft.Unplayed, _draft.Unplayed ? 1 : 0);
        Zone("new", new(409, 619, 1093, 106));
        Button("clear-filter", new(428, 757, 243, 112), "清除");
        Button("cancel-filter", new(878, 757, 270, 112), "取消");
        Button("apply-filter", new(1160, 757, 336, 112), "应用", true);
    }
}
