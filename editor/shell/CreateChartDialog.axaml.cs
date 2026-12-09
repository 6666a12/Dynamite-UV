using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

public sealed partial class CreateChartDialog : Window
{
    private static readonly FilePickerFileType AudioFiles = new("Audio")
    {
        Patterns = new[] { "*.wav", "*.mp3", "*.flac", "*.ogg" },
    };
    private static readonly FilePickerFileType ImageFiles = new("Images")
    {
        Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp" },
    };
    private readonly int _gridDivisor;
    private readonly IWorkbenchLocalizer _text = WorkbenchLocalizer.Shared;
    private bool _loaded;

    public CreateChartDialog() : this(null, EditorDocument.DefaultGridDivisor) { }

    public CreateChartDialog(EditorDocument? reference, int gridDivisor)
    {
        _gridDivisor = gridDivisor;
        AvaloniaXamlLoader.Load(this);
        _loaded = true;
        if (reference is not null)
            this.FindControl<TextBox>("CharterValue")!.Text = reference.SelectedChart.Charters.FirstOrDefault() ?? "Community";
    }

    public EditorCreateResult? Result { get; private set; }

    internal void SetFormForVerification(EditorCreateForm form)
    {
        this.FindControl<ComboBox>("FormatChoice")!.SelectedIndex = form.FormatVersion == V2Format.MotionVersion ? 1 : 0;
        this.FindControl<TextBox>("PackIdValue")!.Text = form.PackId;
        this.FindControl<TextBox>("TitleValue")!.Text = form.Title;
        this.FindControl<TextBox>("ArtistValue")!.Text = form.Artist;
        this.FindControl<TextBox>("AudioPathValue")!.Text = form.AudioPath;
        this.FindControl<TextBox>("CoverPathValue")!.Text = form.CoverPath ?? "";
        this.FindControl<TextBox>("ChartIdValue")!.Text = form.ChartId;
        this.FindControl<ComboBox>("DifficultyChoice")!.SelectedIndex = form.DifficultyIndex;
        this.FindControl<TextBox>("CustomKeyValue")!.Text = form.CustomKey;
        this.FindControl<NumericUpDown>("LevelValue")!.Value = form.Level;
        this.FindControl<CheckBox>("UnratedValue")!.IsChecked = form.Unrated;
        this.FindControl<TextBox>("CharterValue")!.Text = form.Charter;
        this.FindControl<NumericUpDown>("BpmValue")!.Value = (decimal)form.Bpm;
        this.FindControl<NumericUpDown>("OffsetValue")!.Value = (decimal)form.OffsetSec;
    }

    internal EditorCreateResult? ConfirmForVerification() => BuildResult();

    private EditorCreateForm BuildForm()
    {
        return new EditorCreateForm(
            this.FindControl<TextBox>("PackIdValue")!.Text?.Trim() ?? "",
            this.FindControl<TextBox>("TitleValue")!.Text?.Trim() ?? "",
            this.FindControl<TextBox>("ArtistValue")!.Text?.Trim() ?? "",
            this.FindControl<TextBox>("AudioPathValue")!.Text?.Trim() ?? "",
            this.FindControl<TextBox>("ChartIdValue")!.Text?.Trim() ?? "",
            this.FindControl<ComboBox>("DifficultyChoice")!.SelectedIndex,
            this.FindControl<TextBox>("CustomKeyValue")!.Text?.Trim() ?? "",
            (int?)(this.FindControl<NumericUpDown>("LevelValue")!.Value ?? 12),
            this.FindControl<CheckBox>("UnratedValue")!.IsChecked == true,
            this.FindControl<TextBox>("CharterValue")!.Text?.Trim() ?? "",
            (double)(this.FindControl<NumericUpDown>("BpmValue")!.Value ?? 150),
            (double)(this.FindControl<NumericUpDown>("OffsetValue")!.Value ?? 0),
            this.FindControl<TextBox>("CoverPathValue")!.Text?.Trim() is { Length: > 0 } cover ? cover : null,
            this.FindControl<ComboBox>("FormatChoice")!.SelectedIndex == 1 ? V2Format.MotionVersion : V2Format.FormatVersion);
    }

    private EditorCreateResult? BuildResult()
    {
        var form = BuildForm();
        var error = EditorCreatePreflight.Validate(EditorCreateMode.NewPackage, form, null,
            File.Exists(form.AudioPath), form.CoverPath is null || File.Exists(form.CoverPath));
        try
        {
            if (error is not null) throw new InvalidOperationException(error);
            Result = EditorCreateRequest.Build(EditorCreateMode.NewPackage, form, _gridDivisor);
            Close(Result);
            return Result;
        }
        catch (Exception ex)
        {
            this.FindControl<TextBlock>("ErrorText")!.Text = ex.Message;
            this.FindControl<TextBlock>("ErrorText")!.IsVisible = true;
            return null;
        }
    }

    private async Task PickFile(TextBox target, FilePickerFileType filter)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = new[] { filter },
            Title = _text["Create.Browse"],
        });
        if (files.Count > 0) target.Text = files[0].Path.LocalPath;
    }

    private void DifficultyChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loaded)
            this.FindControl<StackPanel>("CustomKeyField")!.IsVisible =
                this.FindControl<ComboBox>("DifficultyChoice")!.SelectedIndex == 6;
    }

    private async void BrowseAudio(object? sender, RoutedEventArgs e) => await PickFile(this.FindControl<TextBox>("AudioPathValue")!, AudioFiles);
    private async void BrowseCover(object? sender, RoutedEventArgs e) => await PickFile(this.FindControl<TextBox>("CoverPathValue")!, ImageFiles);
    private void Confirm(object? sender, RoutedEventArgs e) => BuildResult();
    private void Cancel(object? sender, RoutedEventArgs e) => Close(null);

}
