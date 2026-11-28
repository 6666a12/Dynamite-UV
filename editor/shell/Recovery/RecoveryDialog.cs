using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DynamiteUniverse.ChartEditor.Core;

namespace DynamiteUniverse.Editor.Shell;

internal enum RecoveryChoice { Later, Restore, Discard }

// Startup-only: no stage or workbench floats have been attached. Closing the dialog always means Later.
internal static class RecoveryDialog
{
    internal static Task<RecoveryChoice> Show(Window owner, EditorRecoveryCandidate draft, IWorkbenchLocalizer text)
    {
        var zh = text.CurrentLanguage == "zh-CN";
        string T(string english, string chinese) => zh ? chinese : english;
        var dialog = new Window { Title = T("Unsaved document recovery", "未保存文档恢复"), Width = 570,
            CanResize = false, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(24), Spacing = 14 };
        void Message(string message) => body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        Message(draft.Title ?? T("Unavailable recovery draft", "恢复稿不可用"));
        var source = draft.Origin is { } origin ? $"{Path.GetFileName(origin.Directory)} [{origin.Generation[..Math.Min(12, origin.Generation.Length)]}]" :
            draft.CanRestore ? T("New document", "新建文档") : T("Unverified source", "来源未确认");
        Message($"{source}  ·  {draft.SessionId.ToString("N")[..8]}  ·  v{draft.DocumentVersion?.ToString() ?? "—"}  ·  {draft.Captured?.ToLocalTime():g}");
        if (draft.UsedPrevious) Message(T("The newest snapshot was damaged. The previous complete snapshot is available.", "最新快照已损坏，下方可恢复的是上一份完整快照。"));
        if (draft.CanRestore)
        {
            Message(T("Restore opens a separate unsaved document. Its charts and declared recordings/cover are local copies. It cannot overwrite the source package by itself.",
                "恢复会打开一个独立的未保存文档，包含所有差分及其声明的录音、封面原始字节。不会自动覆盖原包。"));
            Message(T("Other files, storyboard/index edits, undo history and unapplied form input are not in this copy. They are not read from the source. Keep the original package for attachments.",
                "这份副本不包含演出附件或绑定改动、未声明文件、撤销历史和未应用的表单输入，也不会从原包重载它们。请保留原包以取用演出和其他附件。"));
        }
        else Message(T("This draft is corrupt, missing verified media, or predates a permanent deletion. It cannot be opened safely. Keep it for later or discard it.",
            "恢复稿已损坏、缺少完整媒体或早于已确认的永久删除，无法安全打开。可保留供以后处理，或丢弃。"));
        Message(T("Drafts are stored locally in your user profile, not encrypted. Only completed periodic snapshots are protected; the last few seconds and a whole-machine power loss are not guaranteed.",
            "草稿位于本机用户私有目录，未加密。只能恢复已完成的定时快照，不保证最后若干秒的编辑，也不承诺整机掉电恢复。"));
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (label, choice) in new[] { (T("Keep for later", "保留供以后"), RecoveryChoice.Later),
                     (T("Restore as unsaved", "恢复为未保存文档"), RecoveryChoice.Restore), (T("Discard this draft", "丢弃此恢复稿"), RecoveryChoice.Discard) })
        {
            var button = new Button { Content = label, IsEnabled = choice != RecoveryChoice.Restore || draft.CanRestore, Margin = new Thickness(4) };
            button.Click += (_, _) => dialog.Close(choice);
            buttons.Children.Add(button);
        }
        body.Children.Add(buttons);
        dialog.Content = body;
        return dialog.ShowDialog<RecoveryChoice>(owner);
    }
}
