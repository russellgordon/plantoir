using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Keep Both, Stop or Replace, pressed for real at each door onto the
/// Reference Courses shelf (#1002 e, #826): New Course, Import for Reference…
/// (from a backup's row, so no folder picker is driven) and Keep a Copy for
/// Reference…. Each answers Stop, then Keep Both, then Replace, in one run of
/// the app; New Course then goes twice round Undo and Redo.
/// </summary>
[Collection("drives the real app")]
public class ReferenceNameTakenUiTests
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The school year every door proposes today.</summary>
    private static readonly int Year = SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));
    private static readonly string Old = $"ICS3U-{Year}";
    private const string OldPage = "# The old one\n";

    // ---- Functions -------------------------------------------------------------------

    /// <summary>A live ICS3U, and one kept for reference this school year: every door finds its name taken.</summary>
    private static void WriteCourses(string courses) => WriteCourses(courses, "ICS3U");

    private static void WriteCourses(string courses, string code)
    {
        foreach (var (folder, page, extra) in new[]
                 {
                     (code, "# This year\n", ""),
                     ($"{code}-{Year}", OldPage, $", \"kept_for_reference\": true, \"reference_school_year\": {Year}"),
                 })
        {
            string directory = Path.Combine(courses, folder);
            Directory.CreateDirectory(Path.Combine(directory, "section1"));
            File.WriteAllText(Path.Combine(directory, "section1", "index.md"), page);
            File.WriteAllText(Path.Combine(directory, "course_config.json"),
                "{\"course_code\": \"" + code + "\", \"course_name\": \"Computer Science\", \"num_sections\": 1, \"section_numbers\": [1], " +
                "\"shared_folders\": [], \"per_section_folders\": [], \"shared_files\": [], \"per_section_files\": []" + extra + "}");
        }
    }

    private static bool Becomes(Func<bool> question, int? seconds = null) =>
        Retry.WhileFalse(question, seconds is { } given ? TimeSpan.FromSeconds(given) : DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result;

    private static string CoursesOf(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses");

    private static string TheOldOnesPage(DrivenApp app) => File.ReadAllText(Path.Combine(CoursesOf(app), Old, "section1", "index.md"));

    private static int CoursesHere(DrivenApp app) => Directory.GetFiles(CoursesOf(app), "course_config.json", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1 }).Length;

    /// <summary>The folder of the course that arrived with that number, or null.</summary>
    private static string? TheOneNumbered(DrivenApp app, int number) =>
        Directory.GetDirectories(CoursesOf(app)).FirstOrDefault(folder =>
            !Path.GetFileName(folder).StartsWith('.') && File.Exists(Path.Combine(folder, "course_config.json"))
            && (int?)JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "course_config.json")))!["reference_copy_number"] == number);

    /// <summary>
    /// The question is up in the contract's words, its three buttons in
    /// Windows' order with the focus on Stop, then the button named is pressed.
    /// </summary>
    private static void Answer(DrivenApp app, string button, string keepBothAdds)
    {
        Assert.True(Becomes(() => app.FindOrNull("replaceReferenceCourse", TimeSpan.FromMilliseconds(400)) is not null), "Keep Both, Stop or Replace was never asked");
        AutomationElement asked = app.OpenDialog()!;
        List<string> said = DrivenApp.TextsUnder(asked);
        string title = ReferenceReplaceWording.Title("ICS3U", SchoolYear.Label(Year));
        Assert.Contains(title, said.Append(asked.Name));
        TheWholeTitleIsDrawn(app, title);
        Assert.Contains(ReferenceReplaceWording.Message, said);
        Assert.Contains(said, line => line.Contains(keepBothAdds, StringComparison.Ordinal));
        Assert.Contains(said, line => line.Contains(ReferenceReplaceWording.BackedUpValue(Old), StringComparison.Ordinal));
        Assert.Equal(ReferenceReplaceWording.ConfirmButton, app.Find("PrimaryButton", "Replace").Name);
        Assert.Equal(ReferenceReplaceWording.KeepBothButton, app.Find("SecondaryButton", "Keep Both").Name);
        AutomationElement stop = app.Find("CloseButton", "Stop");
        Assert.Equal(ReferenceReplaceWording.StopButton, stop.Name);
        Assert.True(Becomes(() => stop.Properties.HasKeyboardFocus.ValueOrDefault), "the focus is not on Stop");
        app.Find(button, "the answer").AsButton().Invoke();
        Assert.True(Becomes(() => app.FindOrNull("replaceReferenceCourse", TimeSpan.FromMilliseconds(200)) is null), "the question did not close");
    }

    /// <summary>
    /// The title is drawn on more than two lines, above the sentence under it.
    /// Its name proves nothing: a title cut off after two lines still has every
    /// word in its name (#826). Measured against that sentence, which is one
    /// line of 14 to the title's 20: two lines of title are under three times
    /// its height, and three are over four.
    /// </summary>
    private static void TheWholeTitleIsDrawn(DrivenApp app, string title)
    {
        string seen = "the title was not found";
        bool IsDrawn()
        {
            if (app.OpenDialog() is not { } dialog || TextNamed(app, dialog, title) is not { } words) return false;
            var box = words.BoundingRectangle;
            var sentence = app.Find("replaceReferenceCourseMessage", "the sentence under the title").BoundingRectangle;
            seen = $"the title is at {box}, the sentence under it at {sentence}";
            // Every title here needs three lines or more at the dialog's one width.
            return sentence.Height > 0 && box.Height > 3.5 * sentence.Height && box.Bottom <= sentence.Top
                   && box.Top >= app.Window.BoundingRectangle.Top;
        }
        Assert.True(Becomes(IsDrawn), "the title is cut off: " + seen);
    }

    /// <summary>The words drawn with that name. Looked for in the raw view: a part of a dialog's own template may be in no other.</summary>
    private static AutomationElement? TextNamed(DrivenApp app, AutomationElement parent, string name)
    {
        var walker = app.Window.Automation.TreeWalkerFactory.GetRawViewWalker();
        for (var child = walker.GetFirstChild(parent); child is not null; child = walker.GetNextSibling(child))
        {
            if (child.Properties.ControlType.ValueOrDefault == FlaUI.Core.Definitions.ControlType.Text
                && child.Properties.Name.ValueOrDefault == name) return child;
            if (TextNamed(app, child, name) is { } found) return found;
        }
        return null;
    }

    private static bool IsSelected(DrivenApp app, string folder) =>
        app.FindOrNull("sidebar-" + folder, TimeSpan.FromMilliseconds(400))?.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault == true;

    private static bool HasABackup(DrivenApp app) =>
        Directory.Exists(Path.Combine(CoursesOf(app), "_backups", Old)) && Directory.GetFiles(Path.Combine(CoursesOf(app), "_backups", Old), "*.zip").Length == 1;

    // ---- New Course --------------------------------------------------------------------

    private static AutomationElement TheWizardsButton(DrivenApp app)
    {
        AutomationElement create = app.Find("PrimaryButton", "the wizard's Create button");
        Assert.True(Becomes(() => app.FindOrNull("newCourseDialog", TimeSpan.FromMilliseconds(400)) is not null), "the wizard is not there");
        return create;
    }

    private static void PressCreate(DrivenApp app)
    {
        Assert.True(Becomes(() => app.FindOrNull("PrimaryButton", TimeSpan.FromMilliseconds(400)) is { } create
            && create.Name == ReferenceCreation.Wording["createButton"] && create.IsEnabled), "Create Reference Course never became available");
        TheWizardsButton(app).AsButton().Invoke();
    }

    private static void OpenTheWizard(DrivenApp app)
    {
        app.PressRowMenuItem("referenceGroup", ReferenceCreation.Wording["newReferenceCourseMenuItem"]);
        NewCourseWizardUiTests.PutCodeIn(app, "ICS3U");
    }

    /// <summary>Waits for setup to end and closes the wizard.</summary>
    private static void CloseWhenMade(DrivenApp app)
    {
        Assert.True(Becomes(() => app.FindOrNull("PrimaryButton", TimeSpan.FromMilliseconds(400)) is { Name: "Close" } close && close.IsEnabled, seconds: 300),
            "the course was never finished");
        app.Find("PrimaryButton", "Close").AsButton().Invoke();
        Assert.True(Becomes(() => app.OpenDialog() is null), "the wizard did not close");
    }

    [UiFact]
    public void NewCourseAsksAndEachAnswerIsCarriedOut()
    {
        using var app = new DrivenApp(WriteCourses);
        OpenTheWizard(app);
        app.AssertAbsent("newCourseCodeWarning", "a word about the taken name before Create is pressed");
        PressCreate(app);
        Answer(app, "CloseButton", "ICS3U 2");
        // Stop: the wizard as it was, nothing made.
        AutomationElement box = Retry.WhileNull(() => app.FindOrNull("newCourseCodeBox", TimeSpan.FromSeconds(1)), DrivenApp.LongEnough).Result!;
        Assert.Equal("ICS3U", box.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit))!.Patterns.Value.Pattern.Value.Value);
        Assert.Equal(2, CoursesHere(app));

        PressCreate(app);
        Answer(app, "SecondaryButton", "ICS3U 2");
        CloseWhenMade(app);
        string second = TheOneNumbered(app, 2) ?? throw new Xunit.Sdk.XunitException("Keep Both made no ICS3U 2");
        Assert.True(Becomes(() => IsSelected(app, Path.GetFileName(second))), "ICS3U 2 is not selected on the shelf");
        Assert.Equal(OldPage, TheOldOnesPage(app));
        Assert.False(Directory.Exists(Path.Combine(CoursesOf(app), "_backups", Old)), "Keep Both backed the old course up");

        OpenTheWizard(app);
        PressCreate(app);
        Answer(app, "PrimaryButton", "ICS3U 3");
        CloseWhenMade(app);
        Assert.NotEqual(OldPage, TheOldOnesPage(app));
        Assert.True(HasABackup(app), "the old course has no backup");
        Assert.True(Becomes(() => IsSelected(app, Old)), "the new course is not selected on the shelf");
        Assert.Equal(3, CoursesHere(app));

        // Twice round Undo and Redo: one whole course at its place each time.
        // Each item is pressed once it names this step: the files are in place a moment before the step is
        // finished, and until then Redo is greyed and Undo still names the course made before.
        var titles = EndToEnd.Contract("shared-rules.json")["undo"]!["menuTitleCases"]!.AsArray()
            .Single(one => (string?)one!["action"] == "replaceReferenceCourse")!;
        string undo = titles["undo"]!.ToString(), redo = titles["redo"]!.ToString();
        for (int round = 1; round <= 2; round++)
        {
            EndToEnd.PressEditItemOnceLit(app, "editUndo", undo);
            Assert.True(Becomes(() => PageIs(app, old: true), seconds: 60), $"Undo {round} did not bring the old course back");
            Assert.True(app.OpenDialog() is null, "Undo asked or said something: " + app.OpenDialog()?.Name);
            EndToEnd.PressEditItemOnceLit(app, "editRedo", redo);
            Assert.True(Becomes(() => PageIs(app, old: false), seconds: 60), $"Redo {round} did not replace it again");
            Assert.True(HasABackup(app), "the backup has gone");
        }
        Assert.True(Becomes(() => EndToEnd.WritingIsRefused(Path.Combine(CoursesOf(app), Old, "section1", "index.md"))), "the course is not locked after a Redo");
    }

    /// <summary>Between the two renames of a swap there is no page to read: not yet.</summary>
    private static bool PageIs(DrivenApp app, bool old)
    {
        try { return (TheOldOnesPage(app) == OldPage) == old; }
        catch (IOException) { return false; }
    }

    // ---- Keep a Copy for Reference… ----------------------------------------------------

    private static void PressKeepACopy(DrivenApp app)
    {
        Assert.True(Becomes(() => app.FindOrNull("PrimaryButton", TimeSpan.FromMilliseconds(400)) is { Name: "Keep a Copy", IsEnabled: true }), "Keep a Copy is not offered");
        app.Find("PrimaryButton", "Keep a Copy").AsButton().Invoke();
    }

    /// <summary>Once the question is up, the reference course is moved out of the working folder and one like it written at its place; then <paramref name="answer"/>.</summary>
    private static void SwapTheOldOneForAnother(DrivenApp app, Action answer)
    {
        Assert.True(Becomes(() => app.FindOrNull("replaceReferenceCourse", TimeSpan.FromMilliseconds(400)) is not null), "Keep Both, Stop or Replace was never asked");
        string place = Path.Combine(CoursesOf(app), Old);
        ReferenceLock.Clear(place);
        Directory.Move(place, Path.Combine(app.WorkspacePath, "moved-away"));
        WriteCourses(CoursesOf(app));
        answer();
    }

    [UiFact]
    public void KeepACopyAsksAndEachAnswerIsCarriedOut()
    {
        using var app = new DrivenApp(WriteCourses);
        string item = EndToEnd.ReferenceWording["keepACopyMenuItem"]!.ToString();
        app.PressRowMenuItem("sidebar-ICS3U", item);
        PressKeepACopy(app);
        Answer(app, "CloseButton", "ICS3U 2");
        Assert.Equal(2, CoursesHere(app));

        PressKeepACopy(app);   // the dialog came back
        // Another folder of the same name, put there while the question is up: Replace makes nothing, and the dialog says so with its button live.
        SwapTheOldOneForAnother(app, () => Answer(app, "PrimaryButton", "ICS3U 2"));
        Assert.True(Becomes(() => app.FindOrNull("keepACopyProblem", TimeSpan.FromMilliseconds(400))?.Name == ReferenceReplaceWording.NotTheCourseInTheWay("ICS3U")),
            "the dialog does not say the course is no longer in the way");
        // It failed, so the red circle is before it (ruling 282.2).
        Assert.True(Becomes(() => LineMark.Before(app, app.Find("keepACopyProblem", "why it was not replaced")) is not null), "no red circle before what failed");
        Assert.Equal(2, CoursesHere(app));
        Assert.False(HasABackup(app));

        PressKeepACopy(app);
        Answer(app, "SecondaryButton", "ICS3U 2");
        Assert.True(Becomes(() => TheOneNumbered(app, 2) is not null, seconds: 60), "Keep Both made no ICS3U 2");
        Assert.True(Becomes(() => IsSelected(app, Path.GetFileName(TheOneNumbered(app, 2)!))), "ICS3U 2 is not selected on the shelf");
        Assert.Equal(OldPage, TheOldOnesPage(app));

        app.PressRowMenuItem("sidebar-ICS3U", item);
        PressKeepACopy(app);
        Answer(app, "PrimaryButton", "ICS3U 3");
        Assert.True(Becomes(() => PageIs(app, old: false), seconds: 60), "the old course was not replaced");
        Assert.Equal("# This year\n", TheOldOnesPage(app));
        Assert.True(HasABackup(app), "the old course has no backup");
        Assert.True(Becomes(() => IsSelected(app, Old)), "the new copy is not selected on the shelf");
    }

    /// <summary>The window at its smallest and a course with a long name: the whole question is read, and its buttons are in the window.</summary>
    [UiFact]
    public void InTheSmallestWindowTheWholeQuestionIsReadForALongName()
    {
        const string LongCode = "WWWWWWWWWWWW";
        using var app = new DrivenApp(courses => WriteCourses(courses, LongCode));
        app.Window.Patterns.Transform.Pattern.Resize(400, 400);
        WindowMinimumUiTests.Settle(app.Window);
        WindowMinimumUiTests.IsAtItsSmallest(app.Window);
        app.PressRowMenuItem("sidebar-" + LongCode, EndToEnd.ReferenceWording["keepACopyMenuItem"]!.ToString());
        PressKeepACopy(app);
        Assert.True(Becomes(() => app.FindOrNull("replaceReferenceCourse", TimeSpan.FromMilliseconds(400)) is not null), "Keep Both, Stop or Replace was never asked");
        TheWholeTitleIsDrawn(app, ReferenceReplaceWording.Title(LongCode, SchoolYear.Label(Year)));
        AutomationElement stop = app.Find("CloseButton", "Stop");
        var lastFact = app.Find("replaceReferenceCourseRow3", "what Keep Both adds").BoundingRectangle;
        Assert.True(lastFact.Height > 0 && lastFact.Bottom <= stop.BoundingRectangle.Top, $"the last fact ({lastFact}) is cut off");
        Assert.True(!stop.IsOffscreen && stop.BoundingRectangle.Bottom <= app.Window.BoundingRectangle.Bottom, $"Stop ({stop.BoundingRectangle}) is cut off");
        stop.AsButton().Invoke();
        Assert.True(Becomes(() => app.FindOrNull("replaceReferenceCourse", TimeSpan.FromMilliseconds(200)) is null), "the question did not close");
    }

    /// <summary>A real File Explorer window shows a folder of the course being replaced: the dialog comes back and says so, and pressing again once it is closed replaces.</summary>
    [UiFact]
    public void AFolderShownInFileExplorerIsSaidAndReplaceGoesThroughOnceItIsClosed()
    {
        using var explorer = new FileExplorerWindow();
        // Shown before Plantoir opens, so Plantoir is the window in front.
        using var app = new DrivenApp(courses =>
        {
            WriteCourses(courses);
            explorer.Show(Directory.CreateDirectory(Path.Combine(courses, Old, "Shown " + Guid.NewGuid().ToString("N")[..8])).FullName);
        });
        try
        {
            app.PressRowMenuItem("sidebar-ICS3U", EndToEnd.ReferenceWording["keepACopyMenuItem"]!.ToString());
            PressKeepACopy(app);
            Answer(app, "PrimaryButton", "ICS3U 2");
            Assert.True(Becomes(() => app.FindOrNull("keepACopyProblem", TimeSpan.FromMilliseconds(400))?.Name == ReferenceReplaceWording.FolderIsOpen("ICS3U"), seconds: 60),
                "the dialog does not say the folder is open: " + app.FindOrNull("keepACopyProblem", TimeSpan.FromMilliseconds(400))?.Name);
            Assert.Equal(OldPage, TheOldOnesPage(app));

            explorer.Close();
            PressKeepACopy(app);
            Answer(app, "PrimaryButton", "ICS3U 2");
            Assert.True(Becomes(() => PageIs(app, old: false), seconds: 60), "the old course was not replaced once the window was closed");
        }
        finally { explorer.Close(); }   // before the app's folder is deleted
    }

    /// <summary>One File Explorer window of the test's own, found by the folder it shows and closed again; no other window is touched.</summary>
    private sealed class FileExplorerWindow : IDisposable
    {
        private string? _folder;

        public void Show(string folder)
        {
            _folder = folder;
            System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\"")?.Dispose();
            Assert.True(Becomes(() => IsUp(close: false)), "File Explorer never showed the folder");
        }

        public void Close()
        {
            if (_folder is null) return;
            Assert.True(Becomes(() => !IsUp(close: true)), "the File Explorer window did not close");
            _folder = null;
        }

        public void Dispose() => Close();

        /// <summary>Whether a window shows the folder, by its own name, which no other folder has; asked to close when <paramref name="close"/>.</summary>
        private bool IsUp(bool close)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            dynamic windows = shell.Windows();
            bool isUp = false;
            for (int index = windows.Count - 1; index >= 0; index--)
            {
                try
                {
                    dynamic? window = windows.Item(index);
                    string address = window is null ? "" : (string?)window.LocationURL ?? "";
                    if (!Uri.UnescapeDataString(address).EndsWith("/" + Path.GetFileName(_folder), StringComparison.OrdinalIgnoreCase)) continue;
                    isUp = true;
                    if (close) window!.Quit();
                }
                catch (Exception error) when (error is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }   // a window going as it is read
            }
            return isUp;
        }
    }

    // ---- Import for Reference… ---------------------------------------------------------

    /// <summary>The one course's sheet, from the backup's row, and Import pressed.</summary>
    private static void OpenTheImport(DrivenApp app)
    {
        string backup = EndToEnd.BackupRow(app, "ICS3U");
        app.PressRowMenuItem(backup, EndToEnd.ImportWording["importForReferenceMenuItem"]!.ToString());
    }

    private static void PressImport(DrivenApp app)
    {
        string import = EndToEnd.ImportWording["importButton"]!.ToString();
        Assert.True(Becomes(() => app.FindOrNull("PrimaryButton", TimeSpan.FromMilliseconds(400)) is { IsEnabled: true } button && button.Name == import), "Import is not offered");
        Assert.True(app.FindOrNull("importTrouble-ICS3U", TimeSpan.FromMilliseconds(400)) is null, "the row speaks of the taken name before Import is pressed");
        app.Find("PrimaryButton", import).AsButton().Invoke();
    }

    /// <summary>What the summary said, once it is up; then it is closed.</summary>
    private static List<string> TheSummary(DrivenApp app)
    {
        string where = EndToEnd.ImportWording["whereTheyAre"]!.ToString();
        Assert.True(Becomes(() => app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Contains(where), seconds: 120), "the import never finished");
        List<string> said = DrivenApp.TextsUnder(app.OpenDialog()!);
        app.Find("CloseButton", "OK").AsButton().Invoke();
        Assert.True(Becomes(() => app.OpenDialog() is null), "the summary did not close");
        return said;
    }

    [UiFact]
    public void ImportAsksAndEachAnswerIsCarriedOut()
    {
        using var app = new DrivenApp(WriteCourses);
        EndToEnd.BackUpNow(app, "ICS3U");
        OpenTheImport(app);
        PressImport(app);
        Answer(app, "CloseButton", "ICS3U 2");
        Assert.Equal(2, CoursesHere(app));

        PressImport(app);   // the sheet came back
        Answer(app, "SecondaryButton", "ICS3U 2");
        string note = ReferenceReplaceWording.ReplacedNote("ICS3U", SchoolYear.Label(Year), Old);
        Assert.DoesNotContain(note, TheSummary(app));
        Assert.True(TheOneNumbered(app, 2) is not null, "Keep Both made no ICS3U 2");
        Assert.Equal(OldPage, TheOldOnesPage(app));

        OpenTheImport(app);
        PressImport(app);
        Answer(app, "PrimaryButton", "ICS3U 3");
        Assert.Contains(note, TheSummary(app));
        Assert.Equal("# This year\n", TheOldOnesPage(app));
        Assert.True(HasABackup(app), "the old course has no backup");
    }

    /// <summary>
    /// Ruling 223.18: the disk fills during a Replace, and after OK the import,
    /// here from a zip, is there again as it was left; once there is room,
    /// Import replaces the course. The disk is really filled
    /// (<see cref="FullDisk"/>), so it is for a virtual machine only.
    /// </summary>
    [UiFact]
    public void AfterAFullDiskTheImportIsThereAgain()
    {
        const int Large = 64 * 1024 * 1024;
        using var app = new DrivenApp(courses =>
        {
            WriteCourses(courses);
            // More than a full disk has left, so the copy cannot be finished.
            var bytes = new byte[Large];
            new Random(595).NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(courses, "ICS3U", "section1", "Handout.bin"), bytes);
        });
        FullDisk? disk = null;
        try
        {
            EndToEnd.BackUpNow(app, "ICS3U");
            OpenTheImport(app);
            Assert.True(Becomes(() => app.FindOrNull("importYear-ICS3U", TimeSpan.FromMilliseconds(400)) is not null, seconds: 60), "the import never opened");
            string year = TheYear(app);
            PressImport(app);
            // The zip is open by now; the course is copied after the answer.
            // The backup holds the large file, so reading it takes far longer
            // than a small course's does: the limit is long, and the test goes
            // on the moment the question is there.
            Assert.True(Becomes(() => app.FindOrNull("replaceReferenceCourse", TimeSpan.FromMilliseconds(400)) is not null, seconds: 240), "the question was never asked");
            disk = new FullDisk(Path.GetDirectoryName(app.WorkspacePath)!, Large / 2);
            Answer(app, "PrimaryButton", "ICS3U 2");

            string title = ReferenceImport.DiskIsFullTitle("ICS3U");
            Assert.True(Becomes(() => app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Append(dialog.Name).Contains(title), seconds: 120),
                "the message of a full disk never came");
            Assert.Equal(OldPage, TheOldOnesPage(app));
            disk.Dispose();
            app.Find("CloseButton", "OK").AsButton().Invoke();

            Assert.True(Becomes(() => app.FindOrNull("importYear-ICS3U", TimeSpan.FromMilliseconds(400)) is not null), "the import is not there again");
            Assert.Equal(year, TheYear(app));
            PressImport(app);   // live, so the course is still ticked
            Answer(app, "PrimaryButton", "ICS3U 2");
            Assert.Contains(ReferenceReplaceWording.ReplacedNote("ICS3U", SchoolYear.Label(Year), Old), TheSummary(app));
            Assert.Equal("# This year\n", TheOldOnesPage(app));
        }
        finally { disk?.Dispose(); }
    }

    /// <summary>The school year chosen beside the course.</summary>
    private static string TheYear(DrivenApp app) =>
        app.Find("importYear-ICS3U", "the school year").AsComboBox().SelectedItem?.Text ?? "";
}
