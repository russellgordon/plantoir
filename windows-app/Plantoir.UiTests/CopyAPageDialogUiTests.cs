using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// Copy a Page's checklist fits on the screen (#384, mac #365): eleven rows and
/// seventy per-page sentences, at the smallest window height, scroll as ONE
/// region — the buttons stay on screen, and the region has neither grown past
/// its ceiling nor collapsed to nothing (a size test asserting only a maximum
/// passes when the region has collapsed to zero height).
/// </summary>
/// <remarks>
/// Nothing is copied: the test presses Cancel on the checklist, before the
/// backup or any write. The fixture is two ordinary courses in a
/// <c>--state-dir</c> working folder.
/// </remarks>
[Collection("drives the real app")]
public class CopyAPageDialogUiTests
{
    internal const string Source = "CPS1";
    private const string Destination = "CPD1";

    internal static void WriteCourses(string coursesDir)
    {
        var utf8 = new UTF8Encoding(false);
        foreach (string code in new[] { Source, Destination })
        {
            string dir = Path.Combine(coursesDir, code);
            Directory.CreateDirectory(Path.Combine(dir, "Concepts"));
            Directory.CreateDirectory(Path.Combine(dir, "section1"));
            // The destination's second shared folder is the one the #1067 W2
            // row renames, so "Concepts" is still there to copy into after.
            var shared = code == Destination ? new JsonArray("Concepts", "Extras") : new JsonArray("Concepts");
            if (code == Destination) Directory.CreateDirectory(Path.Combine(dir, "Extras"));
            var config = new JsonObject
            {
                ["course_code"] = code, ["course_name"] = code,
                ["shared_folders"] = shared, ["per_section_folders"] = new JsonArray("All Classes"),
                ["shared_files"] = new JsonArray(), ["per_section_files"] = new JsonArray(),
                ["num_sections"] = 1, ["section_numbers"] = new JsonArray(1),
            };
            File.WriteAllText(Path.Combine(dir, "course_config.json"), config.ToJsonString(), utf8);
            File.WriteAllText(Path.Combine(dir, "section1", "index.md"), $"# {code}\n", utf8);
        }
        string source = Path.Combine(coursesDir, Source);
        var body = new StringBuilder("# Big\n");
        for (int page = 1; page <= 10; page++)
        {
            File.WriteAllText(Path.Combine(source, "Concepts", $"Linked {page}.md"), "Body\n", utf8);
            body.Append($"[[Linked {page}]]\n");
        }
        // Seventy root pages: each one a "sits outside the course's folders" sentence.
        for (int page = 1; page <= 70; page++)
        {
            File.WriteAllText(Path.Combine(source, $"Root {page}.md"), "Body\n", utf8);
            body.Append($"[[Root {page}]]\n");
        }
        File.WriteAllText(Path.Combine(source, "Concepts", "Big.md"), body.ToString(), utf8);
    }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

    [UiFact]
    public void CheckListAndSentencesScrollAsOne()
    {
        using var app = new DrivenApp(WriteCourses);
        var window = app.Window;
        // The smallest height the window allows: asked for 100, given its
        // minimum, 600 epx (900 px at 150%; the width likewise goes to at least
        // 900 epx, #542).
        window.Patterns.Transform.Pattern.Resize(1100, 100);
        double scale = GetDpiForWindow(window.Properties.NativeWindowHandle.Value) / 96.0;

        var row = app.Find("sidebar-" + Source, $"the sidebar entry for {Source}");
        app.RightClickMiddleOf(row);
        var item = Retry.WhileNull(() => app.Window.Automation.GetDesktop()
                .FindFirstDescendant(cf => cf.ByName("Copy a Page from This Course…")),
            DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(item is not null, "the course row's menu offers Copy a Page");
        DrivenApp.PressMenuItem(item!);

        var picker = app.Find("copyPagePicker", "the page picker");
        // The click and the typing below are REAL input, which goes to whatever
        // is under the pointer and in front: see DrivenApp.ClickMiddleOf.
        app.ClickMiddleOf(picker);
        CopyAPageEscapeUiTests.PickerHasTheKeyboard(app);
        Keyboard.Type("Big");
        DrivenApp.Until(() => CopyAPageEscapeUiTests.ListOffersFirst(app, "Big"), "typing in the page picker did not offer the page");
        Keyboard.Type(VirtualKeyShort.DOWN);
        Keyboard.Type(VirtualKeyShort.RETURN);

        var copy = app.Find(CopyAPageDialogIds.Primary, "the Copy button").AsButton();
        Assert.True(Retry.WhileFalse(() => copy.IsEnabled, DrivenApp.LongEnough).Result, "Copy is offered once a page is chosen");
        copy.Invoke();

        Assert.True(app.FindOrNull("copyPageRow:Linked 10", DrivenApp.LongEnough) is not null, "the checklist lists the linked pages");
        var scroll = app.Find(CopyAPageDialogIds.Scroll, "the checklist's scroll region");
        var close = app.Find(CopyAPageDialogIds.Close, "Cancel");
        var windowBox = window.BoundingRectangle;

        foreach (var button in new[] { copy, close.AsButton() })
        {
            var box = button.BoundingRectangle;
            Assert.False(button.IsOffscreen, $"{button.Name} is off screen");
            Assert.True(box.Bottom <= windowBox.Bottom && box.Top >= windowBox.Top, $"{button.Name} at {box} is outside the window {windowBox}");
        }
        double height = scroll.BoundingRectangle.Height / scale;
        Assert.True(height >= 120, $"the scroll region collapsed to {height:0} epx");
        Assert.True(height <= 380 + 2, $"the scroll region grew to {height:0} epx, past its ceiling");
        var texts = DrivenApp.TextsUnder(scroll);
        Assert.True(texts.Count(t => t.Contains("sits outside the course", StringComparison.Ordinal)) >= 70,
            "the seventy sentences are inside the one scroll region");

        close.AsButton().Invoke();   // nothing copied, nothing backed up
        Assert.False(File.Exists(Path.Combine(app.WorkspacePath, "courses", Destination, "Concepts", "Big.md")));
    }

    // MARK: - #1067 W2: a Rename folder of the destination greys Copy, live

    private static AutomationElement? FirstIn(AutomationElement window, Func<FlaUI.Core.Conditions.ConditionFactory, FlaUI.Core.Conditions.ConditionBase> condition)
    {
        try { return window.FindFirstDescendant(condition); }
        catch (COMException) { return null; }
    }

    private static bool EnabledOrFalse(AutomationElement? element)
    {
        if (element is null) return false;
        try { return element.IsEnabled; }
        catch (COMException) { return false; }
    }

    /// <summary>The app's top-level window other than the main one: File ▸ New Window's.</summary>
    private static AutomationElement? SecondWindow(DrivenApp app)
    {
        IntPtr first = app.Window.Properties.NativeWindowHandle.Value;
        try
        {
            foreach (var top in app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)))
                if (top.Properties.NativeWindowHandle.ValueOrDefault != first
                    && top.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-" + Source)) is not null)
                    return top;
        }
        catch (COMException) { }
        return null;
    }

    /// <summary>
    /// Copy a Page is open in window 2 with a page chosen and Copy enabled;
    /// window 1 starts a Rename folder of the destination, held by
    /// <c>--rename-folder-holds-its-plan-for-tests</c> (DEBUG only): the open
    /// dialog greys Copy and shows the rename sentence for the destination,
    /// with no press. The rename ends: Copy is enabled and the sentence gone.
    /// The dialog follows <c>CourseActivity.FolderRenameChanged</c>; nothing
    /// is pressed in it, so nothing is planned or written.
    /// </summary>
    [UiFact]
    public void ARenameOfTheDestinationGreysCopyWhileTheDialogIsOpen_AndCopyComesBackAfter()
    {
        TimeSpan patience = DrivenApp.LongEnough;
        string releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-copy-rename-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(releaseFolder);
        string releaseFile = Path.Combine(releaseFolder, "release");
        try
        {
            using var app = new DrivenApp(WriteCourses,
                extraArguments: new[] { "--rename-folder-holds-its-plan-for-tests", releaseFile });
            string sentence = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
                ["undo"]!["wording"]!["renameFolderUnderWay"]!.ToString().Replace("{course}", Destination);

            // Window 2 first: once a sheet is up, its window's keys wait for it.
            app.BringToFront();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
            var second = Retry.WhileNull(() => SecondWindow(app), DrivenApp.LongEnough).Result;
            Assert.True(second is not null, "File ▸ New Window opened no second window on the folder");

            // Window 2: Copy a Page from the source, a page chosen, Copy enabled.
            var row = Retry.WhileNull(() => FirstIn(second!, cf => cf.ByAutomationId("sidebar-" + Source)), patience).Result;
            Assert.True(row is not null, "window 2 has no sidebar entry for the source");
            app.BringToFront(second);
            Mouse.RightClick(DrivenApp.MiddleOf(row!, second!.BoundingRectangle));
            var item = Retry.WhileNull(() => FirstIn(app.Desktop, cf => cf.ByName("Copy a Page from This Course…")), patience).Result;
            Assert.True(item is not null, "the course row's menu offers Copy a Page");
            DrivenApp.PressMenuItem(item!);
            var picker = Retry.WhileNull(() => FirstIn(second, cf => cf.ByAutomationId("copyPagePicker")), patience).Result;
            Assert.True(picker is not null, "window 2 shows no Copy a Page dialog");
            app.ClickMiddleOf(picker!, second);
            CopyAPageEscapeUiTests.PickerHasTheKeyboard(app);
            Keyboard.Type("Big");
            DrivenApp.Until(() => CopyAPageEscapeUiTests.ListOffersFirst(app, "Big"), "typing in window 2's page picker did not offer the page");
            Keyboard.Type(VirtualKeyShort.DOWN);
            Keyboard.Type(VirtualKeyShort.RETURN);
            AutomationElement? Copy() => FirstIn(second, cf => cf.ByAutomationId(CopyAPageDialogIds.Primary));
            Assert.True(Retry.WhileFalse(() => EnabledOrFalse(Copy()), patience).Result, "Copy is offered once a page is chosen");
            Assert.Null(FirstIn(second, cf => cf.ByName(sentence)));

            // Window 1: Rename… on the destination's second shared folder (not the
            // one the dialog copies into); the rename is now held.
            app.SelectCourse(Destination);
            app.Find("rename:Extras", "Rename Extras…").AsButton().Invoke();
            app.Find("renameFolderDialog", "the Rename folder sheet");
            app.Find("renameField", "the new name").AsTextBox().Text = "Ideas";
            var renameButton = Retry.WhileNull(() =>
            {
                var primary = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
                return primary is not null && primary.IsEnabled ? primary : null;
            }, patience).Result;
            Assert.True(renameButton is not null, "the sheet's Rename never became enabled");
            renameButton!.AsButton().Invoke();
            app.Find("renameSpinner", "the Rename sheet's spinner");

            // Window 2, untouched: Copy greyed, the sentence shown.
            Assert.True(Retry.WhileFalse(() => !EnabledOrFalse(Copy()) && FirstIn(second, cf => cf.ByName(sentence)) is not null, patience).Result,
                "the open dialog did not grey Copy with the rename sentence when the destination's rename began");

            // The rename ends: Copy back, the sentence gone.
            File.WriteAllText(releaseFile, "");
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("renameFolderDialog", TimeSpan.Zero) is null, TimeSpan.FromSeconds(60)).Result,
                "window 1's Rename sheet never closed");
            Assert.True(Retry.WhileFalse(() => EnabledOrFalse(Copy()) && FirstIn(second, cf => cf.ByName(sentence)) is null, patience).Result,
                "Copy did not come back, or the sentence stayed, after the rename ended");
            var cancel = FirstIn(second, cf => cf.ByAutomationId(CopyAPageDialogIds.Close));
            cancel?.AsButton().Invoke();   // nothing copied, nothing backed up
        }
        finally
        {
            if (!File.Exists(releaseFile)) File.WriteAllText(releaseFile, "");
            try { Directory.Delete(releaseFolder, recursive: true); } catch { }
        }
    }

    // MARK: - #1064: the dialog stays while it copies

    /// <summary>
    /// The copy is held by <c>--copy-a-page-holds-for-tests</c> (DEBUG only):
    /// Cancel is greyed and Escape leaves the dialog up. Let go, the copy ends and what happened is shown, with
    /// Done to close it.
    /// </summary>
    [UiFact]
    public void WhileAPageIsCopiedTheDialogStays_AndThenSaysWhatHappened()
    {
        TimeSpan patience = DrivenApp.LongEnough;
        string releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-copy-held-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(releaseFolder);
        string releaseFile = Path.Combine(releaseFolder, "release");
        try
        {
            using var app = new DrivenApp(WriteCourses, extraArguments: new[] { "--copy-a-page-holds-for-tests", releaseFile });
            string copied = Path.Combine(app.WorkspacePath, "courses", Destination, "Concepts", "Linked 3.md");
            app.PressRowMenuItem("sidebar-" + Source, "Copy a Page from This Course…");
            var picker = app.Find("copyPagePicker", "the page picker");
            app.ClickMiddleOf(picker);
            CopyAPageEscapeUiTests.PickerHasTheKeyboard(app);
            Keyboard.Type("Linked 3");
            DrivenApp.Until(() => CopyAPageEscapeUiTests.ListOffersFirst(app, "Linked 3"), "typing in the page picker did not offer the page");
            Keyboard.Type(VirtualKeyShort.DOWN);
            Keyboard.Type(VirtualKeyShort.RETURN);
            AutomationElement? Button(string id) => FirstIn(app.Window, cf => cf.ByAutomationId(id));
            Assert.True(Retry.WhileFalse(() => EnabledOrFalse(Button(CopyAPageDialogIds.Primary)), patience).Result, "Copy is offered once a page is chosen");
            Button(CopyAPageDialogIds.Primary)!.AsButton().Invoke();   // it links to nothing, so there is no checklist

            // Held: both buttons greyed, and neither key closes the dialog.
            Assert.True(Retry.WhileFalse(() => Button(CopyAPageDialogIds.Close) is { } close && !EnabledOrFalse(close), patience).Result,
                        "Cancel stayed live while the page was being copied");
            Assert.False(EnabledOrFalse(Button(CopyAPageDialogIds.Primary)), "Copy stayed live while the page was being copied");
            CopyAPageEscapeUiTests.PressEscape(app);
            DrivenApp.StaysSo(() => app.IsThere(CopyAPageDialogIds.Close), "Escape closed Copy a Page while it was copying");
            Assert.False(File.Exists(copied), "the copy was not held");

            // Let go: the copy ends, and the dialog says so.
            File.WriteAllText(releaseFile, "");
            Assert.True(Retry.WhileFalse(() => Button(CopyAPageDialogIds.Close) is { } close && EnabledOrFalse(close) && close.Properties.Name.ValueOrDefault == "Done",
                                         TimeSpan.FromSeconds(60)).Result,
                        "the dialog never said what the copy did");
            Assert.True(File.Exists(copied), "nothing was copied");

            // Enter presses the answer's own button, Copy Another, and does not open Help (#886).
            Assert.NotEqual("Copy", Button(CopyAPageDialogIds.Primary)?.Properties.Name.ValueOrDefault);
            CopyAPageEscapeUiTests.Front(app);
            Keyboard.Type(VirtualKeyShort.RETURN);
            Assert.True(Retry.WhileFalse(() => Button(CopyAPageDialogIds.Primary)?.Properties.Name.ValueOrDefault == "Copy", patience).Result,
                        "Enter at the answer did not press Copy Another");
            Button(CopyAPageDialogIds.Close)!.AsButton().Invoke();
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, patience).Result, "Done did not close Copy a Page");
        }
        finally
        {
            if (!File.Exists(releaseFile)) File.WriteAllText(releaseFile, "");
            try { Directory.Delete(releaseFolder, recursive: true); } catch { }
        }
    }
}

/// <summary>The dialog's automation ids, spelled once for the tests.</summary>
internal static class CopyAPageDialogIds
{
    public const string Primary = "copyPagePrimary";
    public const string Close = "copyPageClose";
    public const string Scroll = "copyPageScroll";
}
