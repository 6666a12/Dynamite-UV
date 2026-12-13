using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart.V2;

namespace DynamiteUniverse.Editor.Shell;

internal static class V3MotionEditorVerification
{
    internal static void Run(string root, Action<string, bool> check)
    {
        Verification.CreatePackage(Path.Combine(root, "fixture"));
        var audio = Path.Combine(root, "fixture.wav");
        var form = new EditorCreateForm("v3-verification", "v3 verification", "Community", audio,
            "main", 2, "", 12, false, "Verification", 120, 0, null, V2Format.MotionVersion);
        var create = new CreateChartDialog(null, 16);
        create.Show(); create.SetFormForVerification(form);
        check("v3 New Project format choice builds a versioned request", create.ConfirmForVerification()?.DraftRequest?.FormatVersion == 3);
        var editor = new EditorDocumentSession();
        var document = editor.CreateDraft(EditorCreateRequest.Build(EditorCreateMode.NewPackage, form, 16).DraftRequest!);
        var timing = new TimingView();
        timing.SetDocument(document);
        timing.CommandRequested = command =>
        {
            try { document.Execute(command); timing.SetDocument(document); return null; }
            catch (Exception ex) { return ex.Message; }
        };
        timing.FindControl<TextBox>("ScrollTimeValue")!.Text = "0";
        timing.FindControl<TextBox>("ScrollValueInput")!.Text = "-1";
        Click(timing.FindControl<Button>("AddScrollButton")!);
        check("TIMING accepts a signed v3 Scroll event", document.SelectedChart.ScrollSpeeds.SingleOrDefault()?.Value == -1);
        var note = new EditableNote { Id = "tap", Time = ExactBarTime.One, Type = V2NoteType.Tap, Track = EditorTrack.Center, Center = 2, Width = 1 };
        document.Execute(new AddNoteCommand(note));
        VerifyInlineInspector(document, note, check);
        VerifyTimelineForm(document, note, check);
        var path = new EditableNote { Id = "animated-hold", Time = ExactBarTime.One,
            Type = V2NoteType.Hold, Track = EditorTrack.Center, Center = 2, Width = 1 };
        path.Nodes.Add(new() { Id = "animated-tail", Time = ExactBarTime.FromFraction(2, 1), Center = 2, Width = 1, Judge = true });
        document.Execute(new AddNoteCommand(path));
        document.Execute(new SetV3MotionTrackCommand(path.Key, V3EditorMotionTrack.HeadPosition, V3MotionTrackText.Parse("0 1")));
        var before = document.ChangeVersion;
        var notifications = new List<string>(); var refreshes = 0;
        var localizer = new WorkbenchLocalizer();
        var editing = new ShellChartEditor(localizer, () => refreshes++, notifications.Add);
        editing.AddPathNode(document, System.Text.Json.JsonSerializer.SerializeToElement(new
        {
            noteId = path.Id, time = ExactBarTime.FromFraction(3, 2),
        }));
        check("v3 PATH rejects a split that would reshape adjacent node motion and reports why",
            document.ChangeVersion == before && document.SelectedChart.Notes.Single(n => n.Id == path.Id).Nodes.Count == 1 &&
            refreshes == 0 && notifications.SequenceEqual([localizer["Placement.V3PathInsert"]]));
        using var seek = System.Text.Json.JsonDocument.Parse(GodotStageService.EncodeSeek(1d / 3, 1, ExactBarTime.FromFraction(1, 3)));
        check("timeline seek IPC includes the original exact rail anchor", seek.RootElement.GetProperty("anchor").GetString() == "1/3");
    }

    private static void VerifyInlineInspector(EditorDocument document, EditableNote note, Action<string, bool> check)
    {
        var other = new EditableNote { Id = "hold", Time = ExactBarTime.One, Type = V2NoteType.Hold,
            Track = EditorTrack.Center, Center = 2, Width = 1 };
        other.Nodes.Add(new() { Id = "tail", Time = ExactBarTime.FromFraction(2, 1), Center = 3, Width = 1, Judge = true });
        document.Execute(new AddNoteCommand(other));
        var motion = new V3MotionInspectorView();
        var host = new Window { Content = motion, Width = 340, Height = 760 };
        host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
        var tabs = motion.FindControl<TabStrip>("ModeTabs")!;
        var target = motion.FindControl<ComboBox>("TargetChoice")!;
        var rows = motion.FindControl<ListBox>("KeyList")!;
        var add = motion.FindControl<Button>("AddKeyButton")!;
        var delete = motion.FindControl<Button>("DeleteKeyButton")!;
        check("inline V3 draft has no separate Apply button", motion.FindControl<Button>("ApplyButton") is null);
        var reset = motion.FindControl<Button>("ResetButton")!;
        var offsetInput = motion.FindControl<TextBox>("OffsetInput")!;
        var valueInput = motion.FindControl<TextBox>("ValueInput")!;
        var curve = motion.FindControl<ComboBox>("CurveChoice")!;
        var expression = motion.FindControl<TextBox>("ExpressionInput")!;
        var error = motion.FindControl<TextBlock>("DraftError")!;
        var applyCount = 0;
        EditorEntityKey? active = null;
        string? activeNodeId = null;
        void Refresh()
        {
            var selected = document.SelectedChart.Notes.Find(item => item.Key == active);
            motion.Show(document, selected, selected?.Nodes.Find(item => item.Id == activeNodeId));
        }
        motion.ApplyRequested = (doc, owner, node, track, keys) =>
        {
            applyCount++;
            try { doc.Execute(new SetV3MotionTrackCommand(owner.Key, track, keys, node?.Key)); }
            catch (Exception ex) { return ex.Message; }
            Refresh(); // The host refreshes synchronously after a successful command.
            return null;
        };
        void Select(EditableNote owner, string? node = null)
        {
            active = owner.Key;
            activeNodeId = node;
            document.Select(new(node is null ? EditorSelectionKind.Note : EditorSelectionKind.PathNode, node ?? owner.Id));
            Refresh();
        }
        void SelectRow(int index)
        {
            rows.SelectedItem = rows.Items[index];
            Dispatcher.UIThread.RunJobs();
        }
        EditableNote Live(EditableNote owner) => document.SelectedChart.Notes.Single(item => item.Key == owner.Key);
        void Enter()
        {
            host.UpdateLayout();
            offsetInput.Focus();
            host.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            host.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
        }
        Select(note);
        check("single v3 selection exposes two inline motion tabs", motion.IsVisible && tabs.Items.Count == 2 && !target.IsVisible);
        Click(add);
        offsetInput.Text = "invalid";
        tabs.SelectedIndex = 1;
        Select(other);
        check("unrelated note and track cannot see the previous draft", rows.Items.Count == 0 && target.ItemCount == 2);
        Select(note);
        tabs.SelectedIndex = 0;
        check("inline draft survives tabs and selection without applying invalid input",
            offsetInput.Text == "invalid" && rows.SelectedItem is not null && !motion.CanSubmitDraft && error.IsVisible && applyCount == 0);
        offsetInput.Text = "-1/4";
        valueInput.Text = "65";
        check("out of range speed is flagged before submit", !motion.CanSubmitDraft && error.IsVisible);
        valueInput.Text = "-1";
        Click(add);
        SelectRow(0);
        curve.SelectedIndex = (int)V2ScrollCurve.Custom + 1;
        expression.Text = "bogus(t)";
        Enter();
        check("strict document rejection keeps Custom draft and undo history untouched", error.IsVisible &&
            expression.Text == "bogus(t)" && Live(note).SpeedKeys.Count == 0);
        expression.Text = "t*t";
        Enter();
        check("corrected signed speed and Custom easing commit in place", !reset.IsEnabled && !error.IsVisible &&
            Live(note).SpeedKeys is [{ CurveToNext: V2ScrollCurve.Custom, Value: -1 }, { Offset: var offset }] && offset == ExactBarTime.Zero);
        document.Undo();
        Refresh();
        check("one document undo restores both keyframes and updates the event list", Live(note).SpeedKeys.Count == 0 && rows.Items.Count == 0);

        Select(other, "tail");
        tabs.SelectedIndex = 1;
        check("path node selection exposes whole path, head and node position", target.ItemCount == 3);
        for (var i = 0; i <= 2; i++)
        {
            target.SelectedIndex = i;
            Click(add);
            valueInput.Text = (i + 1).ToString();
            Enter();
        }
        var path = Live(other);
        check("three position scopes commit to their own tracks", path.PositionKeys.SingleOrDefault()?.Value == 1 &&
            path.HeadPositionKeys.SingleOrDefault()?.Value == 2 && path.Nodes[0].PositionKeys.SingleOrDefault()?.Value == 3);
        valueInput.Text = "4";
        document.Execute(new SetV3MotionTrackCommand(path.Key, V3EditorMotionTrack.NodePosition, V3MotionTrackText.Parse("0 5"), path.Nodes[0].Key));
        Refresh();
        var before = applyCount;
        Enter();
        check("a changed node track blocks stale draft without overwriting it", !motion.CanSubmitDraft && error.IsVisible &&
            valueInput.Text == "4" && Live(other).Nodes[0].PositionKeys.Single().Value == 5 && applyCount == before);
        Click(reset);
        check("Reset discards only the current draft and reloads the updated track", valueInput.Text == "5" && !error.IsVisible);
        Click(delete);
        check("deleting the selected keyframe remains a draft until Enter", rows.Items.Count == 0 && motion.CanSubmitDraft &&
            Live(other).Nodes[0].PositionKeys.Single().Value == 5);
        Enter();
        check("Enter commits the deleted keyframe only to its owning track", Live(other).Nodes[0].PositionKeys.Count == 0 &&
            Live(other).PositionKeys.Single().Value == 1 && Live(other).HeadPositionKeys.Single().Value == 2);
        var draftSignals = 0;
        motion.SubmissionDraftsChanged += () => draftSignals++;
        var version = document.ChangeVersion;
        Click(add);
        offsetInput.Text = "invalid";
        tabs.SelectedIndex = 0;
        var guardedWhileHidden = motion.HasSubmissionDraft;
        motion.DiscardSubmissionDrafts();
        tabs.SelectedIndex = 1;
        check("Standalone V3 reports hidden drafts to save and allows explicit discard without editing chart history",
            guardedWhileHidden && !motion.HasSubmissionDraft && draftSignals == 2 && rows.Items.Count == 0 && document.ChangeVersion == version);
        host.Close();
    }

    private static void VerifyTimelineForm(EditorDocument document, EditableNote note, Action<string, bool> check)
    {
        var view = new TimelineView { ActiveNote = note.Key, StageMode = StageViewMode.Effects, GridDivisor = 3 };
        var editor = new TimelineEventEditor(); editor.Attach(view);
        var host = new Window { Content = editor, Width = 328, Height = 360 };
        host.Show(); host.UpdateLayout(); Dispatcher.UIThread.RunJobs();
        var requests = new List<TimelineEditRequest>();
        void Refresh() => view.Rhythm = new TimelineRhythmData(document.SelectedChart);
        view.TimelineEditRequested += (_, request) =>
        {
            requests.Add(request);
            try { document.Execute(request.CreateCommand(document.SelectedChart)); Refresh(); }
            catch (Exception ex) { request.Error = ex.Message; }
        };
        Refresh();
        try
        {
            var version = document.ChangeVersion;
            var scope = view.Rhythm!.Motion(note.Key, V3EditorMotionTrack.Speed)!;
            var third = ExactBarTime.FromFraction(1, 3);
            view.BeginAdd(scope, note.Time - third);
            var time = editor.FindControl<TextBox>("EventTime")!;
            var value = editor.FindControl<TextBox>("EventValue")!;
            var error = editor.FindControl<TextBlock>("EventError")!;
            void Enter()
            {
                host.UpdateLayout(); time.Focus();
                host.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                host.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Dispatcher.UIThread.RunJobs();
            }
            check("Timeline event form shows a precise signed fraction relative to the target rather than an absolute bar",
                editor.IsVisible && time.Text == "-1/3" && editor.FindControl<Button>("ApplyButton") is null && view.HasDraft);
            value.Text = "-0.0001";
            Enter();
            check("Invalid local speed remains editable and emits no command", error.IsVisible && value.Text == "-0.0001" &&
                requests.Count == 0 && document.ChangeVersion == version && view.HasDraft);
            value.Text = "0";
            Enter();
            var live = document.SelectedChart.Notes.Single(n => n.Key == note.Key);
            check("One Enter commits exactly one local zero-speed key even in Effects view", requests.Count == 1 &&
                requests[0].TargetTime == note.Time - third && live.SpeedKeys.SingleOrDefault() is { Value: 0 } key && key.Offset == -third &&
                !view.HasDraft && document.ChangeVersion == version + 1);
            view.SelectedTarget = view.Rhythm!.Motion(note.Key, V3EditorMotionTrack.Speed)!.Points.Single().Target;
            Click(editor.FindControl<Button>("DeleteEvent")!);
            check("Timeline delete is one direct command, not a second Apply step", requests.Count == 2 && live.SpeedKeys.Count == 0 &&
                document.ChangeVersion == version + 2 && !view.IsEventEditorOpen);
            document.Undo(); Refresh();
            check("Undo restores the single key deleted from the owning track", document.SelectedChart.Notes.Single(n => n.Key == note.Key).SpeedKeys.Count == 1);
            view.BeginAdd(view.Rhythm!.Scroll, third);
            value.Text = "0";
            Enter();
            check("Scroll event form commits signed v3 values on the absolute beat axis", requests.Count == 3 &&
                document.SelectedChart.ScrollSpeeds.Any(item => item.Value == 0 && item.Time == third));
            document.Undo(); Refresh();
            check("One undo restores the global Scroll table", document.SelectedChart.ScrollSpeeds.Count == 1);
        }
        finally { host.Close(); }
    }

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
}
