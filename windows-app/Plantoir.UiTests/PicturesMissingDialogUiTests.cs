using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.UiTests;

/// <summary>
/// #912 night 3w (the mac's <c>PageTablesSheetTests.testTheMissingPicturesDialogShowsEveryRowWithCopyListLeftOfOK</c>,
/// #785 pm-3): a whole-course restore of a small backup whose picture can be found
/// nowhere shows ONE dialog titled <c>picturesMissingTitle</c>, a row for the picture,
/// Copy List on the left of OK; Copy List puts the row on the clipboard and leaves the
/// dialog open; OK closes it. Every wait is on a condition, never a fixed delay.
/// </summary>
[Collection("drives the real app")]
public class PicturesMissingDialogUiTests
{
    private const string Code = "WPM3U";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private static JsonObject Wording =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "course-management.json")))!
            ["backups"]!["restoreWholeCourse"]!["wording"]!.AsObject();

    /// <summary>The course with two pictures, backed up small, whole; then the graph is taken from the store and the course.</summary>
    private static DrivenApp Launch(out Func<string> backupName)
    {
        string name = "";
        backupName = () => name;
        return new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Missing Pictures", new[] { "Concepts" });
            string course = Path.Combine(courses, Code);
            Directory.CreateDirectory(Path.Combine(course, "Media", "unit 2"));
            File.WriteAllText(Path.Combine(course, "Media", "diagram.png"), "diagram\n");
            File.WriteAllText(Path.Combine(course, "Media", "unit 2", "graph.png"), "graph\n");
            // A small backup of the whole course (no section in its name), as an automatic backup writes one.
            name = Code + "_backup_2026-12-12_201500" + SharedMediaNames.SmallBackupEnding + ".zip";
            var store = new SharedMediaStore(courses);
            SharedMediaStore.Written written = store.WriteSmallBackup(course, Code, name);
            foreach (SharedMediaList.MediaFile file in written.List.Media)
            {
                if (file.Path != "Media/unit 2/graph.png") continue;
                File.Delete(Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(file.Sha256).Replace('/', Path.DirectorySeparatorChar)));
            }
            File.Delete(Path.Combine(course, "Media", "unit 2", "graph.png"));
        });
    }

    /// <summary>All Backups…, the backup's Restore…, and the whole-course question's Restore, pressed (no button is the default, #1002).</summary>
    private static void RestoreTheWholeCourse(DrivenApp app, string backupName)
    {
        app.PressRowMenuItem("backupsGroup", "All Backups…");
        var row = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("allBackups-" + backupName)),
                                  Patience).Result;
        Assert.True(row is not null, "All Backups does not list the backup");
        app.RightClickMiddleOf(row!);
        var restore = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.MenuItem))),
                                      Patience).Result;
        Assert.True(restore is not null, "the backup's menu offers no Restore…");
        DrivenApp.PressMenuItem(restore!);
        var question = Retry.WhileNull(() =>
        {
            var dialog = app.OpenDialog();
            return dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name == "Restore" ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Restore… did not ask the whole-course question");
        DialogHelpUiTests.OpensItsPage(app, question!, "backups");
        question!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
    }

    /// <summary>The clipboard's text, read by another process so this one needs no clipboard of its own; line ends as "\n".</summary>
    internal static string ClipboardText() => TextFromPowerShell("Get-Clipboard -Raw");

    /// <summary>
    /// What a PowerShell command writes, in UTF-8 at both ends: without <c>StandardOutputEncoding</c>
    /// a dash or a curly quotation mark comes back as the console's code page reads it (#1235).
    /// The command has no double quotation marks.
    /// </summary>
    internal static string TextFromPowerShell(string command)
    {
        var start = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; {command}\"")
        {
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(start)!;
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text.Replace("\r\n", "\n").TrimEnd('\n');
    }

    [UiFact]
    public void TheDialogListsTheMissingPictureAndCopyListLeavesItOpen()
    {
        using var app = Launch(out var backupName);

        RestoreTheWholeCourse(app, backupName());

        string title = Wording["picturesMissingTitle"]!.GetValue<string>();
        var dialog = Retry.WhileNull(() => app.OpenDialog() is { } open && open.Name == title ? open : null,
                                     TimeSpan.FromSeconds(60)).Result;
        Assert.True(dialog is not null, "no dialog titled " + title + "; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));

        var table = dialog!.FindFirstDescendant(cf => cf.ByAutomationId("picturesMissingTable"));
        Assert.True(table is not null, "the dialog has no list of pictures");
        Assert.Equal(Wording["picturesMissingColumn"]!.GetValue<string>(),
            dialog.FindFirstDescendant(cf => cf.ByAutomationId("picturesMissingColumn"))?.Name);
        var firstRow = dialog.FindFirstDescendant(cf => cf.ByAutomationId("picturesMissingRow0"));
        Assert.Equal("unit 2/graph.png", firstRow?.Name);
        Assert.Null(dialog.FindFirstDescendant(cf => cf.ByAutomationId("picturesMissingRow1")));
        foreach (string text in DrivenApp.TextsUnder(dialog))
        {
            if (text == "unit 2/graph.png") continue;
            Assert.DoesNotContain("graph", text, StringComparison.Ordinal);
        }

        var copyList = dialog.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        var ok = dialog.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.Equal(Wording["copyListButton"]!.GetValue<string>(), copyList?.Name);
        Assert.Equal("OK", ok?.Name);
        Assert.True(copyList!.BoundingRectangle.Right <= ok!.BoundingRectangle.Left, "Copy List is not on the left of OK");

        copyList.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => ClipboardText() == "unit 2/graph.png", Patience).Result,
            "Copy List did not put the row on the clipboard; it holds: " + ClipboardText());
        Assert.True(app.OpenDialog()?.Name == title, "Copy List closed the dialog");
        DialogHelpUiTests.OpensItsPage(app, dialog, "backups");

        ok.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "OK did not close the dialog");
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseClipboard();

    /// <summary>
    /// #912 n7w2 (Russell, 2026-12-13 round 11 M4): with the clipboard held open by another
    /// program (this test), Copy List greys while it tries again, then SHOWS NOTHING: no second
    /// message, no other OK; the one dialog and its list are still there and Plantoir is still
    /// running. With the clipboard free, Copy List copies. Escape, a real key, closes the dialog.
    /// </summary>
    [UiFact]
    public void CopyListWhileTheClipboardIsHeldShowsNothingAndTheDialogStays()
    {
        using var app = Launch(out var backupName);

        RestoreTheWholeCourse(app, backupName());

        string title = Wording["picturesMissingTitle"]!.GetValue<string>();
        var dialog = Retry.WhileNull(() => app.OpenDialog() is { } open && open.Name == title ? open : null,
                                     TimeSpan.FromSeconds(60)).Result;
        Assert.True(dialog is not null, "no dialog titled " + title);
        var copyList = dialog!.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        var dialogOK = dialog.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.NotNull(copyList);
        Assert.NotNull(dialogOK);
        var dialogOKRectangle = dialogOK!.BoundingRectangle;

        Assert.True(OpenClipboard(IntPtr.Zero), "the test could not hold the clipboard");
        try
        {
            copyList!.AsButton().Invoke();
            // Copy List is greyed while it tries (at least the tries' gaps, about 400 ms, with the
            // clipboard held), then usable again: both are waited on as conditions.
            Assert.True(Retry.WhileFalse(() => !copyList.IsEnabled || app.OpenDialog() is null, Patience).Result,
                "Copy List was never greyed while it tried");
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null || copyList.IsEnabled, Patience).Result,
                "Copy List stayed greyed");
        }
        finally
        {
            CloseClipboard();
        }

        Assert.True(app.OpenDialog()?.Name == title, "the missing-pictures dialog did not stay open (Plantoir closed?)");
        Assert.Equal("unit 2/graph.png", app.OpenDialog()!.FindFirstDescendant(cf => cf.ByAutomationId("picturesMissingRow0"))?.Name);
        foreach (var button in app.Desktop.FindAllDescendants(cf => cf.ByName("OK").And(cf.ByControlType(ControlType.Button))))
        {
            Assert.True(button.BoundingRectangle.Equals(dialogOKRectangle), "an OK other than the dialog's is on screen: something was shown");
        }

        copyList!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => ClipboardText() == "unit 2/graph.png", Patience).Result,
            "Copy List did not copy once the clipboard was free; it holds: " + ClipboardText());

        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Escape did not close the dialog");
    }
}
