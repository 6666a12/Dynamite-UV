using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class StageView : UserControl
{
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private readonly MenuItem[] _views;
    private readonly Button _cycle;
    private readonly ComboBox _barHeight;
    private static readonly double[] BarScales = [.25, .5, .75, 1, 1.25, 1.5, 2, 3, 4];
    private bool _restoringScale;
    private StageViewMode _mode = StageViewMode.Center;
    private bool _viewPending;
    private double _playerSpeed = 1, _musicRate = 1;

    public event Action? FloatRequested;
    public event Action? DockRequested;
    public event Action? PlayRequested;
    internal event Action<StageViewMode>? ViewRequested;
    internal event Action<double>? BarScaleRequested;
    internal event Action<bool>? ViewMenuVisibilityChanged;
    public NativeStageHost Host { get; }

    public StageView()
    {
        AvaloniaXamlLoader.Load(this);
        Host = this.FindControl<NativeStageHost>("StageHost")!;
        _cycle = this.FindControl<Button>("CycleViewButton")!;
        _barHeight = this.FindControl<ComboBox>("BarHeightChoice")!;
        _barHeight.ItemsSource = BarScales.Select(scale => $"{scale * 100:0}%").ToArray();
        SetBarScale(1);
        _barHeight.SelectionChanged += (_, _) =>
        {
            if (!_restoringScale && _barHeight.SelectedIndex >= 0 && _barHeight.SelectedIndex < BarScales.Length)
                BarScaleRequested?.Invoke(BarScales[_barHeight.SelectedIndex]);
        };
        _barHeight.DropDownOpened += (_, _) => ViewMenuVisibilityChanged?.Invoke(true);
        _barHeight.DropDownClosed += (_, _) => ViewMenuVisibilityChanged?.Invoke(false);
        var flyout = (MenuFlyout)this.FindControl<Button>("PickViewButton")!.Flyout!;
        _views = Enum.GetValues<StageViewMode>().Select(mode =>
        {
            var item = new MenuItem { ToggleType = MenuItemToggleType.Radio, GroupName = "StageView" };
            item.Click += (_, _) => ViewRequested?.Invoke(mode);
            return item;
        }).ToArray();
        flyout.ItemsSource = _views;
        flyout.Opening += (_, _) => ViewMenuVisibilityChanged?.Invoke(true);
        flyout.Closed += (_, _) => ViewMenuVisibilityChanged?.Invoke(false);
        SizeChanged += (_, _) => RenderRates();
        RenderRates();
        RenderView();
    }

    internal void SetView(StageViewMode mode, bool pending)
    {
        (_mode, _viewPending) = (mode, pending);
        RenderView();
    }

    internal void SetRates(double player, double music)
    {
        (_playerSpeed, _musicRate) = (player, music);
        RenderRates();
    }

    internal void SetBarScale(double scale)
    {
        _restoringScale = true;
        try
        {
            var index = Array.FindIndex(BarScales, value => Math.Abs(value - scale) < 1e-9);
            _barHeight.ItemsSource = (index < 0 ? BarScales.Append(scale) : BarScales).Select(value => $"{value * 100:0.##}%").ToArray();
            _barHeight.SelectedIndex = index < 0 ? BarScales.Length : index;
        }
        finally { _restoringScale = false; }
    }

    internal void RenderView()
    {
        _barHeight.IsEnabled = _mode != StageViewMode.Effects;
        var label = _text[$"Stage.Mode.{_mode}"];
        _cycle.Content = $"↻ {label} · {(int)_mode + 1}/5{(_viewPending ? " …" : "")}";
        for (var i = 0; i < _views.Length; i++)
        {
            _views[i].Header = _text[$"Stage.Mode.{(StageViewMode)i}"];
            _views[i].IsChecked = i == (int)_mode;
        }
    }

    private void RenderRates()
    {
        var narrow = Bounds.Width is > 0 and < 640;
        this.FindControl<TextBlock>("PlayerSpeedText")!.Text = _text.Format(narrow ? "Stage.PreviewSpeedShort" : "Transport.PlayerSpeed", _playerSpeed);
        this.FindControl<TextBlock>("PlaybackRateText")!.Text = _text.Format(narrow ? "Stage.MusicRateShort" : "Transport.PlaybackRate", _musicRate);
    }

    public void SetPlaying(bool playing) =>
        this.FindControl<Ursa.Controls.IconButton>("PlayButton")!.Content = _text[playing ? "Transport.Pause" : "Transport.Play"];

    internal void SetStatus(string value) => this.FindControl<TextBlock>("StageStatusText")!.Text = value;

    private void CycleViewClicked(object? sender, RoutedEventArgs e) => ViewRequested?.Invoke(_mode.Next());
    private void PlayClicked(object? sender, RoutedEventArgs e) => PlayRequested?.Invoke();
    private void FloatClicked(object? sender, RoutedEventArgs e) => FloatRequested?.Invoke();
    private void DockClicked(object? sender, RoutedEventArgs e) => DockRequested?.Invoke();
}
