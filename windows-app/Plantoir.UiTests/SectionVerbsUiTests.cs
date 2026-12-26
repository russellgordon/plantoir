using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// #489 through the real window: the assistant's functions run from the
/// Section menu with no assistant anywhere — the tools' own code behind a
/// <c>plantoir-mcp</c> the window starts for itself.
/// </summary>
[Collection("drives the real app")]
public class SectionVerbsUiTests
{
    private const string Code = "UIVERB";
    private static readonly TimeSpan LongEnoughToBuild = TimeSpan.FromMinutes(15);

    private readonly ITestOutputHelper _output;
    public SectionVerbsUiTests(ITestOutputHelper output) => _output = output;

    private static string Page(DrivenApp app, string title) =>
        Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", title + ".md");

    private static AutomationElement WaitFor(DrivenApp app, string automationId, string what, TimeSpan? within = null) =>
        Retry.WhileNull(() => DrivenApp.Once(what, () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(automationId))),
                        within ?? TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(250)).Result
        ?? throw new Xunit.Sdk.XunitException($"{what} never appeared ({automationId}).");

    /// <summary>What stopped is the dialog's own title, with nothing drawn before it (ruling 219.4).</summary>
    private static void TheTitleSaysThatItStopped(DrivenApp app)
    {
        string title = Plantoir.Core.Assist.AssistWording.RollOverStoppedTitle(Code, "1");
        Assert.True(Retry.WhileNull(() => DrivenApp.Once("the title", () => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByName(title))),
                                    TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result is not null, $"the dialog's title is not \"{title}\"");
    }

    private static void Press(DrivenApp app, string buttonId, string what)
    {
        var dialog = MenuBar.Dialog(app, what);
        var button = Retry.WhileNull(() => dialog.FindFirstDescendant(cf => cf.ByAutomationId(buttonId)),
                                     TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
                     ?? throw new Xunit.Sdk.XunitException($"{what} has no {buttonId}");
        Assert.True(Retry.WhileFalse(() => button.IsEnabled, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"{what}: {buttonId} never became available");
        // A press the app takes a while to come back from is a press all the same: UI Automation
        // gives up waiting, not the app. It is never made twice; what the caller waits for next tells.
        try { button.AsButton().Invoke(); }
        catch (TimeoutException slow) { Console.WriteLine($"{what}: the press of {buttonId} was not answered in time: {slow.Message}"); }
    }

    private static string[] MenuCopies(DrivenApp app)
    {
        string backups = Path.Combine(app.WorkspacePath, "courses", "_backups", Code);
        return Directory.Exists(backups) ? Directory.GetFiles(backups, $"{Code}_backup_*_menu-section1_shared-media.zip") : Array.Empty<string>();
    }

    [UiFact]
    public void PublishPagesTicksPlansAndPublishes()
    {
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Section Menu Course", new[] { "Concepts" });
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 1.md"),
                               "title: Unit 1, Day 1\npublish: false\ncreated: 2026-09-08T07:00:00.000-0400", "A class.");
        });
        string before = File.ReadAllText(Page(app, "Unit 1, Day 1"));
        Assert.Contains("publish: false", before);
        app.SelectSection(Code, 1);

        // The Section menu has no Undo of its own (#949 E10).
        var items = MenuBar.Open(app, "Section", "sectionPublishPages");
        Assert.True(items["sectionPublishPages"].IsEnabled, "Section > Publish Pages… was greyed on a live section");
        Assert.False(items.ContainsKey("sectionUndoLastChange"), "the Section menu has an Undo of its own (#949 E10)");
        MenuBar.Close();

        // ---- Publish Pages…: tick, Continue, read the plan, Publish.
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        var box = WaitFor(app, "sectionVerbPage0", "the checklist's first page");
        Assert.Contains("Unit 1, Day 1", box.Name);
        box.AsCheckBox().Toggle();
        Press(app, "PrimaryButton", "Publish Pages… (Continue)");
        var plan = WaitFor(app, "sectionVerbPlan", "the plan");
        _output.WriteLine("plan: " + plan.Name);
        Press(app, "PrimaryButton", "Publish Pages… (Publish)");
        var result = WaitFor(app, "sectionVerbResult", "what Publish did");
        _output.WriteLine("result: " + result.Name);
        MenuBar.CloseDialog(app);

        string after = File.ReadAllText(Page(app, "Unit 1, Day 1"));
        Assert.NotEqual(before, after);
        Assert.DoesNotContain("publish: false", after);
        Assert.Single(MenuCopies(app));
        Assert.Contains($"{Code}/1 · Section ▸ Publish Pages… — carried out, 1 page ticked", MenuBar.Trail(app));
        // The copy's own line ("section menu backed up a course") is written
        // by the window's plantoir-mcp, which the window hands its
        // --state-dir since #641, so it lands in this run's trail too.
        Assert.Contains($"{Code}/1 · the Section menu backed up the course as ", MenuBar.Trail(app));

    }

    /// <summary>With <c>PLANTOIR_UI_CAPTURE_DIR</c> set, a picture of the screen for the hand-back; otherwise nothing.</summary>
    private static void CaptureIfAsked(string fileName)
    {
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_CAPTURE_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        FlaUI.Core.Capturing.Capture.Screen().ToFile(Path.Combine(folder, fileName));
    }

    /// <summary>
    /// A picture of Plantoir's own window, drawn by the window itself
    /// (<c>PrintWindow</c>), never of the screen: whatever else is open is not in it.
    /// </summary>
    private static void CaptureTheWindowIfAsked(DrivenApp app, string fileName)
    {
        if (Environment.GetEnvironmentVariable("PLANTOIR_UI_CAPTURE_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        IntPtr window = app.Window.Properties.NativeWindowHandle.Value;
        // Asked in the screen's own pixels: on a scaled display the window is larger than this process is told.
        SetThreadDpiAwarenessContext(new IntPtr(-4));
        Assert.True(GetWindowRect(window, out Edges edges));
        using var picture = new System.Drawing.Bitmap(edges.Right - edges.Left, edges.Bottom - edges.Top);
        using (var graphics = System.Drawing.Graphics.FromImage(picture))
        {
            IntPtr context = graphics.GetHdc();
            const uint renderFullContent = 2;
            try { PrintWindow(window, context, renderFullContent); }
            finally { graphics.ReleaseHdc(context); }
        }
        picture.Save(Path.Combine(folder, fileName));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr window, IntPtr context, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    private struct Edges { public int Left, Top, Right, Bottom; }

    /// <param name="more">Anything more in the course's own settings.</param>
    /// <param name="secondClassOn">The second class's date; the second date on file by default, so that nothing would move.</param>
    private static DrivenApp ACourseWithTwoClasses(Action<System.Text.Json.Nodes.JsonObject>? more = null,
                                                   string secondClassOn = "2026-09-10")
    {
        var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Section Menu Course", new[] { "Concepts" }, more);
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 1.md"),
                               "title: Unit 1, Day 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400", "The first lesson.");
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 2.md"),
                               $"title: Unit 1, Day 2\npublish: false\ncreated: {secondClassOn}T07:00:00.000-0400", "The second lesson.");
        });
        var dates = new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10), new DateOnly(2026, 9, 14), new DateOnly(2026, 9, 16) };
        Assert.True(Plantoir.Core.Assist.TimetableMemory.Write(app.WorkspacePath, Code, 1, dates, "test", new DateOnly(2026, 9, 1)));
        app.SelectSection(Code, 1);
        return app;
    }

    /// <summary>
    /// #927 (the mac's #897 piece A), end to end through the window and its
    /// own <c>plantoir-mcp</c>: Classes ▸ Add Class… opens the dialog with the
    /// three ways, the first chosen, and Add adds the next class in this unit,
    /// hidden. #990's "name the real menu": the copy saved first is the
    /// Classes menu's (<c>_classes-section1</c>) and the trail says
    /// "Classes ▸ Add Class…" with the way. MUST FAIL with Add Next Class in
    /// the menu (no classesAddClass) or the way left out of the trail's counts.
    /// </summary>
    [UiFact]
    public void AddClassAddsTheNextClassInThisUnit_AndSavesTheClassesMenusCopy()
    {
        using var app = ACourseWithTwoClasses();

        EndToEnd.PressMenuBarItem(app, "Classes", "classesAddClass");
        var next = WaitFor(app, "sectionVerbAddClassWay-nextInThisUnit", "the first way");
        Assert.True(next.AsRadioButton().IsChecked, "the first way was not chosen when the dialog opened");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuAddClassNextInThisUnit, next.Name);
        Assert.True(WaitFor(app, "sectionVerbAddClassWay-inANewUnit", "the second way").IsEnabled);
        Assert.True(WaitFor(app, "sectionVerbAddClassWay-asACopyOfAClass", "the third way").IsEnabled);
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuAddButton,
                     MenuBar.Dialog(app, "Add Class…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        CaptureIfAsked("windows-add-class-dialog.png");
        Press(app, "PrimaryButton", "Add Class… (Add)");
        var result = WaitFor(app, "sectionVerbResult", "what Add Class… did");
        _output.WriteLine("result: " + result.Name);
        MenuBar.CloseDialog(app);

        Assert.Contains("publish: false", File.ReadAllText(Page(app, "Unit 1, Day 3")));
        string backups = Path.Combine(app.WorkspacePath, "courses", "_backups", Code);
        Assert.Single(Directory.GetFiles(backups, $"{Code}_backup_*_classes-section1_shared-media.zip"));
        Assert.Empty(MenuCopies(app));
        Assert.Contains($"{Code}/1 · the Classes menu backed up the course as ", MenuBar.Trail(app));
        Assert.Contains($"{Code}/1 · Classes ▸ Add Class… — carried out, the next class in this unit", MenuBar.Trail(app));
    }

    /// <summary>The open dialog has this title, looked for until it does: a dialog that closes as it is looked in is not this one.</summary>
    private static void TheDialogIsTitled(DrivenApp app, string what, string title) =>
        Assert.True(Retry.WhileNull(() => DrivenApp.Once(what, () => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByName(title))),
                                    TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(200)).Result is not null, $"{what}: no dialog is titled \"{title}\"");

    /// <summary>
    /// #1043, end to end: a file of the course held by another program stops
    /// the copy saved first. The sheet names the file under its own title, and
    /// with the file let go Try Again adds the class. MUST FAIL with the
    /// ordinary result.
    /// </summary>
    [UiFact]
    public void AddClassStoppedByAHeldFileNamesItAndOffersTryAgain()
    {
        using var app = ACourseWithTwoClasses();
        string handout = Path.Combine(app.WorkspacePath, "courses", Code, "Unit 2 Handout.docx");
        File.WriteAllText(handout, "A handout.");
        EndToEnd.PressMenuBarItem(app, "Classes", "classesAddClass");
        WaitFor(app, "sectionVerbAddClassWay-nextInThisUnit", "the first way");
        using (new FileStream(handout, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Press(app, "PrimaryButton", "Add Class… (Add)");
            Assert.Equal(Plantoir.Core.Assist.BackupStopped.CloseThatFile, WaitFor(app, "sectionVerbBackupStoppedMessage", "what to do").Name);
            Assert.StartsWith("In use, Unit 2 Handout.docx", WaitFor(app, "sectionVerbBackupStoppedRow0", "the file").Name);
            TheDialogIsTitled(app, "the backup that stopped", $"{Code} could not be backed up, so no pages were created.");
            Assert.False(File.Exists(Page(app, "Unit 1, Day 3")), "a page was made with no copy saved");
            CaptureTheWindowIfAsked(app, "windows-backup-stopped.png");
        }
        Press(app, "PrimaryButton", "Try Again");
        WaitFor(app, "sectionVerbResult", "what Add Class… did");
        MenuBar.CloseDialog(app);
        Assert.True(File.Exists(Page(app, "Unit 1, Day 3")), "Try Again did not add the class");
    }

    /// <summary>
    /// Ruling 223.10, end to end: another change still being made (the Undo
    /// list's own lock, held here) stops Add Class, which says so under its own
    /// sentence with Try Again. Once it is let go, Try Again adds the class in
    /// the way that was chosen, with a copy of the course saved in place of the
    /// first, which does not hold the other change. MUST FAIL with Done alone,
    /// with the way forgotten, or with the first copy used again or left.
    /// </summary>
    [UiFact]
    public void AddClassStoppedByAnotherChangeOffersTryAgain()
    {
        using var app = ACourseWithTwoClasses();
        string backups = Path.Combine(app.WorkspacePath, "courses", "_backups", Code);
        string[] Copies() => Directory.Exists(backups)
            ? Directory.GetFiles(backups, $"{Code}_backup_*_classes-section1_shared-media.zip") : Array.Empty<string>();
        EndToEnd.PressMenuBarItem(app, "Classes", "classesAddClass");
        WaitFor(app, "sectionVerbAddClassWay-inANewUnit", "the second way").AsRadioButton().IsChecked = true;
        string listsLock = Plantoir.Core.Undo.UndoJournalLocation.LockOfTheListOf(app.WorkspacePath, app.StateDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(listsLock)!);
        string first;
        using (var held = new FileStream(listsLock, FileMode.OpenOrCreate, FileAccess.ReadWrite,
                                         FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.True(Retry.WhileFalse(() => TheListIsHeld(held), TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(200)).Result,
                        "the Undo list's lock was never free to hold");
            Press(app, "PrimaryButton", "Add Class… (Add)");
            Assert.Equal(Plantoir.Core.Undo.RefusedForAnotherChange.WaitAMoment,
                         WaitFor(app, "sectionVerbSaveStoppedMessage", "what to do").Name);
            TheDialogIsTitled(app, "the change that stopped", "The class could not be added because another change is still being made.");
            Assert.False(File.Exists(Page(app, "Unit 2, Day 1")), "a page was made while another change was being made");
            first = Assert.Single(Copies());
        }
        Press(app, "PrimaryButton", "Try Again");
        WaitFor(app, "sectionVerbResult", "what Add Class… did");
        MenuBar.CloseDialog(app);
        Assert.True(File.Exists(Page(app, "Unit 2, Day 1")), "Try Again did not add the class in a new unit");
        // The app deletes it once the call has ended.
        Assert.True(Retry.WhileFalse(() => !File.Exists(first), TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(200)).Result,
                    "the copy the new one took the place of was left");
        Assert.Single(Copies());
    }

    /// <summary>Takes the byte the Undo list's lock is, as another Plantoir would; false while the app holds it for a moment.</summary>
    private static bool TheListIsHeld(FileStream file)
    {
        try { file.Lock(0, 1); }
        catch (IOException) { return false; }
        return true;
    }

    /// <summary>
    /// #927, as a copy: the copy list (Page and Date), a class chosen,
    /// Continue, the plan, Duplicate. The copy is the section's NEXT class,
    /// hidden however the source was, and nothing else moves
    /// (<c>class-planning.json</c> → <c>duplicatingAsTheNextClass</c>). MUST
    /// FAIL with the copy put after its source (the assistant's duplicate).
    /// </summary>
    [UiFact]
    public void AddClassAsACopyMakesTheNextClassHidden_AndMovesNothingElse()
    {
        using var app = ACourseWithTwoClasses();
        string second = File.ReadAllText(Page(app, "Unit 1, Day 2"));

        EndToEnd.PressMenuBarItem(app, "Classes", "classesAddClass");
        WaitFor(app, "sectionVerbAddClassWay-asACopyOfAClass", "the copy's way").AsRadioButton().IsChecked = true;
        var source = WaitFor(app, "sectionVerbSource0", "the first class to copy");
        Assert.StartsWith("Unit 1, Day 1", source.Name);
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuContinueButton,
                     MenuBar.Dialog(app, "Add Class…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        source.AsListBoxItem().Select();
        CaptureIfAsked("windows-add-class-copy.png");
        Press(app, "PrimaryButton", "Add Class… (Continue)");
        var plan = WaitFor(app, "sectionVerbPlan", "the copy's plan");
        Assert.Contains("“Unit 1, Day 1” would be copied to “Unit 1, Day 3”, dated 2026-09-14.", plan.Name);
        CaptureIfAsked("windows-add-class-copy-plan.png");
        Press(app, "PrimaryButton", "Add Class… (Duplicate)");
        var result = WaitFor(app, "sectionVerbResult", "what the copy did");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.DuplicatedFromTheMenu("Unit 1, Day 1", "Unit 1, Day 3", "2026-09-14"), result.Name);
        MenuBar.CloseDialog(app);

        string copy = File.ReadAllText(Page(app, "Unit 1, Day 3"));
        Assert.Contains("The first lesson.", copy);
        Assert.Contains("publish: false", copy);
        Assert.Equal(second, File.ReadAllText(Page(app, "Unit 1, Day 2")));
        Assert.Contains($"{Code}/1 · Classes ▸ Add Class… — carried out, as a copy of a class", MenuBar.Trail(app));
    }

    /// <summary>
    /// #954 (the mac's #897 piece B), end to end: Classes ▸ Roll Over to a New
    /// Year… on a deployed section shows the dates on file, says they have
    /// passed, and asks the website question with NOTHING chosen and Continue
    /// dimmed; Keep, Continue, the plan's own website and record lines, Roll
    /// Over: the second class re-dated, a copy saved first (the Classes
    /// menu's), the marker kept, the trail's counts saying which way the
    /// website went. MUST FAIL with an answer chosen when the dialog
    /// opens, or Continue live before one is.
    /// </summary>
    [UiFact]
    public void RollOverAsksAboutTheWebsiteWithNothingChosen_ThenKeepsIt()
    {
        // A day off its date on file, so there is a page to move and a table to show it in.
        using var app = ACourseWithTwoClasses(secondClassOn: "2026-09-11");
        string marker = Path.Combine(app.WorkspacePath, "courses", Code, ".netlify_sites", "section1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, """{"id": "uiverb-s1-site", "name": "uiverb-s1-2025-gordon"}""");

        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        var startNew = WaitFor(app, "sectionVerbRollOverWebsite-new", "the new-website answer");
        var keep = WaitFor(app, "sectionVerbRollOverWebsite-same", "the keep-the-website answer");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuRollOverNewWebsite, startNew.Name);
        Assert.False(startNew.AsRadioButton().IsChecked, "an answer was chosen when the dialog opened");
        Assert.False(keep.AsRadioButton().IsChecked, "an answer was chosen when the dialog opened");
        WaitFor(app, "sectionVerbRollOverDatesAreOld", "the line saying the dates have passed");
        var dialog = MenuBar.Dialog(app, "Roll Over…");
        var primary = dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuContinueButton, primary?.Name);
        Assert.False(primary!.IsEnabled, "Continue was live before the website question had an answer");
        CaptureIfAsked("windows-roll-over-dialog.png");

        keep.AsRadioButton().IsChecked = true;
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        var plan = WaitFor(app, "sectionVerbPlan", "the rollover's plan");
        Assert.Contains(" run from ", plan.Name);
        Assert.Equal("Unit 1, Day 2, 2026-09-11, 2026-09-10", WaitFor(app, "sectionVerbReDateRow0", "the first page that would move").Name);
        Assert.Equal("Website: " + Plantoir.Core.Assist.AssistWording.MenuRollOverSameAddressValue,
                     WaitFor(app, "sectionVerbPlanChange0", "what happens to the website").Name);
        WaitFor(app, "sectionVerbReDateSortPage", "the Page header").AsButton().Invoke();
        Assert.Equal("Sort by Page, sorted ascending", WaitFor(app, "sectionVerbReDateSortPage", "the Page header").Name);
        Press(app, "SecondaryButton", "Roll Over… (Back from the last step)");
        Assert.True(WaitFor(app, "sectionVerbRollOverWebsite-same", "the first step again").AsRadioButton().IsChecked, "Back lost the answer");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the rollover's plan again");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuRollOverButton,
                     MenuBar.Dialog(app, "Roll Over (plan)").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        CaptureIfAsked("windows-roll-over-plan.png");
        Press(app, "PrimaryButton", "Roll Over… (Roll Over)");
        var result = WaitFor(app, "sectionVerbResult", "what the rollover did");
        _output.WriteLine("result: " + result.Name);
        Assert.Contains(Plantoir.Core.Assist.AssistWording.RolloverKeptTheSameWebsite, result.Name);
        MenuBar.CloseDialog(app);

        Assert.Contains("2026-09-10", File.ReadAllText(Page(app, "Unit 1, Day 2")));
        Assert.True(File.Exists(marker), "keeping the website moved its marker");
        string backups = Path.Combine(app.WorkspacePath, "courses", "_backups", Code);
        Assert.Single(Directory.GetFiles(backups, $"{Code}_backup_*_classes-section1_shared-media.zip"));
        string trail = MenuBar.Trail(app);
        Assert.Contains($"{Code}/1 · Classes ▸ Roll Over… — ", trail);
        Assert.Contains("website: kept", trail);
    }

    /// <summary>
    /// #1151, end to end: Make Room for Classes… shows its plan as rows, each
    /// page under the name it has now, sorted by its headers, and Make Room
    /// does what the rows say. MUST FAIL with the text card shown.
    /// </summary>
    [UiFact]
    public void MakeRoomShowsItsPlanAsATable_ThenDoesIt()
    {
        using var app = ACourseWithTwoClasses();
        EndToEnd.PressMenuBarItem(app, "Classes", "classesMakeRoomForClasses");
        var classes = WaitFor(app, "sectionVerbClass", "the classes").AsComboBox();
        classes.Select("Unit 1, Day 2");
        Press(app, "PrimaryButton", "Make Room… (Continue)");
        Assert.StartsWith("Make room for one new class at Unit 1, Day 2 in ", WaitFor(app, "sectionVerbPlan", "the sentence above the table").Name);
        Assert.Equal("Unit 1, Day 2, 2026-09-10, " + Plantoir.Core.Assist.AssistWording.MenuMakeRoomNewPage,
                     WaitFor(app, "sectionVerbReDateRow0", "the new page").Name);
        Assert.Equal("Unit 1, Day 2, 2026-09-10, 2026-09-14, " + Plantoir.Core.Assist.AssistWording.MenuMakeRoomBecomes("Unit 1, Day 3"),
                     WaitFor(app, "sectionVerbReDateRow1", "the page that is renamed").Name);
        var last = WaitFor(app, "sectionVerbReDateSortWhy", "the last header");
        Assert.Equal("Sort by What changes", last.Name);
        last.AsButton().Invoke();
        Assert.Equal("Sort by What changes, sorted ascending", WaitFor(app, "sectionVerbReDateSortWhy", "the last header").Name);
        var dialog = MenuBar.Dialog(app, "Make Room… (plan)");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuMakeRoomButton,
                     dialog.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name);
        Assert.Null(dialog.FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPlanNote0")));
        CaptureTheWindowIfAsked(app, "windows-make-room-plan.png");
        Press(app, "PrimaryButton", "Make Room… (Make Room)");
        WaitFor(app, "sectionVerbResult", "what Make Room did");
        MenuBar.CloseDialog(app);
        Assert.Contains("2026-09-10", File.ReadAllText(Page(app, "Unit 1, Day 2")));
        Assert.Contains("The second lesson.", File.ReadAllText(Page(app, "Unit 1, Day 3")));
        Assert.Contains("2026-09-14", File.ReadAllText(Page(app, "Unit 1, Day 3")));
    }

    /// <summary>
    /// #957, end to end: a new address on a section with a custom domain asks
    /// about the domain in a step of its own, Remove it chosen; Change it opens
    /// an empty box with the cursor in it and dims Continue; Back keeps the
    /// first answer and the step's own; the plan names the choice, and Roll
    /// Over writes the new domain. MUST FAIL with the domain dropped or kept unasked.
    /// </summary>
    [UiFact]
    public void RollOverOntoANewAddressAsksAboutTheCustomDomainInAStepOfItsOwn()
    {
        const string old = "ics3u.example-school.ca", another = "new.example-school.ca";
        using var app = ACourseWithTwoClasses();
        string course = Path.Combine(app.WorkspacePath, "courses", Code), settings = Path.Combine(course, "course_config.json");
        var configuration = Plantoir.Core.Models.CourseConfiguration.Load(settings);
        configuration.SetCustomDomain(1, old);
        configuration.Write(settings);
        Assert.Equal("netlify", configuration.DeployTarget);
        Directory.CreateDirectory(Path.Combine(course, ".netlify_sites"));
        File.WriteAllText(Path.Combine(course, ".netlify_sites", "section1.json"), """{"id": "uiverb-s1-site", "name": "uiverb-s1-2025-gordon"}""");

        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        WaitFor(app, "sectionVerbRollOverWebsite-new", "the new address").AsRadioButton().IsChecked = true;
        CaptureTheWindowIfAsked(app, "windows-roll-over-step-1.png");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        var remove = WaitFor(app, "rollOverDomainChoice-remove", "the domain's step");
        Assert.True(remove.AsRadioButton().IsChecked, "Remove it was not chosen when the step came");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.RollOverDomainExplanation("Netlify"), WaitFor(app, "rollOverDomainExplanation", "the explanation").Name);
        CaptureTheWindowIfAsked(app, "windows-roll-over-step-2.png");
        WaitFor(app, "rollOverDomainChoice-change", "Change it").AsRadioButton().IsChecked = true;
        var box = WaitFor(app, "rollOverDomainField", "the box");
        Assert.True(Retry.WhileFalse(() => box.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(10), ignoreException: true).Result, "the cursor was not in the box");
        Assert.False(MenuBar.Dialog(app, "Roll Over…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.IsEnabled, "Continue was live over an empty box");
        box.AsTextBox().Text = "ics3u 2.example-school.ca";
        WaitFor(app, "rollOverDomainNotPossible", "the red line");
        CaptureTheWindowIfAsked(app, "windows-roll-over-step-2-marked.png");
        // The one mark (#1154): the sentence is on the box too, what was typed
        // stays, and the mark with it until it can be a domain.
        string notPossible = Plantoir.Core.Assist.AssistWording.RollOverDomainNotPossible;
        Assert.Equal(notPossible, box.Properties.HelpText.ValueOrDefault);
        Assert.Equal("ics3u 2.example-school.ca", box.AsTextBox().Text);
        box.AsTextBox().Text = "ics3u2";
        Press(app, "SecondaryButton", "Roll Over… (Back)");
        WaitFor(app, "sectionVerbRollOverWebsite-new", "the first step, the domain not finished");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        box = WaitFor(app, "rollOverDomainField", "the box, as it was left");
        Assert.Equal("ics3u2", box.AsTextBox().Text);
        Assert.Equal(notPossible, WaitFor(app, "rollOverDomainNotPossible", "the red line, still there").Name);
        Assert.Equal(notPossible, box.Properties.HelpText.ValueOrDefault);
        Assert.False(MenuBar.Dialog(app, "Roll Over…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.IsEnabled, "Continue was live over what cannot be a domain");
        box.AsTextBox().Text = another;
        // Not WaitAnsweringDialogs: the dialog it would answer, with Cancel, is this sheet.
        Assert.True(Retry.WhileFalse(() => string.IsNullOrEmpty(box.Properties.HelpText.ValueOrDefault), TimeSpan.FromSeconds(10), ignoreException: true).Result, "a good domain stayed marked");
        Press(app, "SecondaryButton", "Roll Over… (Back)");
        Assert.True(WaitFor(app, "sectionVerbRollOverWebsite-new", "the first step again").AsRadioButton().IsChecked, "Back lost the first answer");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        Assert.Equal(another, WaitFor(app, "rollOverDomainField", "the box again").AsTextBox().Text);
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        Assert.Equal("Custom domain: " + Plantoir.Core.Assist.AssistWording.MenuRollOverDomainChangedValue(another, "Netlify"),
                     WaitFor(app, "sectionVerbPlanChange1", "the custom domain's row").Name);
        CaptureTheWindowIfAsked(app, "windows-roll-over-last-step.png");
        Assert.Equal(old, Plantoir.Core.Models.CourseConfiguration.Load(settings).CustomDomain(1));
        Press(app, "PrimaryButton", "Roll Over… (Roll Over)");
        WaitFor(app, "sectionVerbResult", "what the rollover did");
        MenuBar.CloseDialog(app);
        Assert.Equal(another, Plantoir.Core.Models.CourseConfiguration.Load(settings).CustomDomain(1));
        Assert.Contains("the Netlify custom domain: change", MenuBar.Trail(app));
    }

    /// <summary>
    /// #915, end to end: a new address that would be a website's of this year
    /// already asks for a short word under its own choice, the cursor in the
    /// box and Continue dimmed; letters and digits only; a used word wears the
    /// one mark at once; the address it makes is the name left for the deploy.
    /// MUST FAIL with Continue live before there is a word that is not used.
    /// </summary>
    [UiFact]
    public void RollOverOntoANewAddressInTheSameYearAsksForAShortWord()
    {
        using var app = ACourseWithTwoClasses(config => config["deploy_target"] = "cloudflare_pages");
        string sites = Path.Combine(app.WorkspacePath, "courses", Code, ".cloudflare_sites");
        Directory.CreateDirectory(sites);
        string name = Plantoir.Core.Assist.RollOverFromTheMenu.CloudflareNameStem(Code, 1, DateTime.Now.Year) + "-lastname";
        File.WriteAllText(Path.Combine(sites, "section1.json"), $$"""{"name": "{{name}}"}""");

        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        WaitFor(app, "sectionVerbRollOverWebsite-new", "the new address").AsRadioButton().IsChecked = true;
        var box = WaitFor(app, "rollOverAddressWord", "the word's box");
        Assert.Equal(Plantoir.Core.Assist.AssistWording.MenuRollOverWordLabel, box.Name);
        // Not WaitAnsweringDialogs, here or below: the dialog it would answer, with Cancel, is this sheet.
        Assert.True(Retry.WhileFalse(() => box.Properties.HasKeyboardFocus.ValueOrDefault, TimeSpan.FromSeconds(10), ignoreException: true).Result, "the cursor was not in the box");
        bool GoesOn() => MenuBar.Dialog(app, "Roll Over…").FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.IsEnabled;
        Assert.False(GoesOn(), "Continue was live before there was a word");
        CaptureTheWindowIfAsked(app, "windows-roll-over-word-empty.png");
        box.AsTextBox().Text = "lastname";
        string used = Plantoir.Core.Assist.AssistWording.MenuRollOverWordUsed;
        Assert.Equal(used, WaitFor(app, "rollOverAddressWordUsed", "that the word is used").Name);
        Assert.Equal(used, box.Properties.HelpText.ValueOrDefault);
        Assert.False(GoesOn(), "Continue was live over a used word");
        CaptureTheWindowIfAsked(app, "windows-roll-over-word-used.png");
        // Full: a letter typed after the third is refused there, the caret stays and the end is not
        // cut, so taking the third out and typing it again puts it between the second and the fourth.
        box.AsTextBox().Text = "abcdefghijkl";
        box.Focus();
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.HOME);
        for (int place = 0; place < 3; place++) FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.RIGHT);
        FlaUI.Core.Input.Keyboard.Type("z");
        FlaUI.Core.Input.Keyboard.Type(FlaUI.Core.WindowsAPI.VirtualKeyShort.BACK);
        FlaUI.Core.Input.Keyboard.Type("z");
        Assert.True(Retry.WhileFalse(() => box.AsTextBox().Text == "abzdefghijkl", TimeSpan.FromSeconds(10), ignoreException: true).Result, "a full box did not refuse the letter in place: " + box.AsTextBox().Text);
        box.AsTextBox().Text = "Fall 2!";
        Assert.True(Retry.WhileFalse(() => box.AsTextBox().Text == "fall2", TimeSpan.FromSeconds(10), ignoreException: true).Result, "the box kept more than letters and digits");
        // The line follows the box a moment later.
        string willOpen = Plantoir.Core.Assist.AssistWording.MenuRollOverStudentsWillOpen($"https://{name}-fall2.pages.dev");
        string Address() => WaitFor(app, "rollOverAddress", "the address it makes").Name;
        Assert.True(Retry.WhileFalse(() => Address() == willOpen, TimeSpan.FromSeconds(10), ignoreException: true).Result, $"the address reads \"{Address()}\", not \"{willOpen}\"");
        CaptureTheWindowIfAsked(app, "windows-roll-over-word.png");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the rollover's plan");
        Press(app, "SecondaryButton", "Roll Over… (Back)");
        Assert.Equal("fall2", WaitFor(app, "rollOverAddressWord", "the word's box again").AsTextBox().Text);
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the rollover's plan again");
        Press(app, "PrimaryButton", "Roll Over… (Roll Over)");
        WaitFor(app, "sectionVerbResult", "what the rollover did");
        MenuBar.CloseDialog(app);

        Assert.False(File.Exists(Path.Combine(sites, "section1.json")), "the old record was not set aside");
        Assert.Contains($"{name}-fall2", File.ReadAllText(Path.Combine(sites, "section1.address.json")));
    }

    /// <summary>
    /// #958, end to end: the website's record held by another program stops
    /// the rollover with nothing changed; the sheet says which record, Try
    /// Again is the default button, and with the record let go it rolls over
    /// at once, the plan being the one read. MUST FAIL with the ordinary result.
    /// </summary>
    [UiFact]
    public void RollOverStoppedByAHeldRecordOffersTryAgain()
    {
        using var app = ACourseWithTwoClasses();
        string marker = Path.Combine(app.WorkspacePath, "courses", Code, ".netlify_sites", "section1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, """{"id": "uiverb-s1-site", "name": "uiverb-s1-2025-gordon"}""");
        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        WaitFor(app, "sectionVerbRollOverWebsite-new", "the new address").AsRadioButton().IsChecked = true;
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the rollover's plan");
        using (new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Press(app, "PrimaryButton", "Roll Over… (Roll Over)");
            WaitFor(app, "sectionVerbStoppedWhy", "why it stopped");
            TheTitleSaysThatItStopped(app);
            Assert.StartsWith(Plantoir.Core.Assist.AssistWording.RollOverStoppedAtTheOldWebsite, WaitFor(app, "sectionVerbStoppedWhy", "why").Name);
            Assert.True(File.Exists(marker));
            CaptureTheWindowIfAsked(app, "windows-roll-over-stopped.png");
        }
        Press(app, "PrimaryButton", "Roll Over… (Try Again)");
        WaitFor(app, "sectionVerbResult", "what the rollover did");
        MenuBar.CloseDialog(app);
        Assert.False(File.Exists(marker), "the old record was not set aside");
    }

    /// <summary>
    /// The same when the file held is a class page (#1160, ruling 209.7): the
    /// sheet names it, and Try Again is there. MUST FAIL with the ordinary
    /// result.
    /// </summary>
    [UiFact]
    public void RollOverStoppedByAPageInUseNamesThePage()
    {
        using var app = ACourseWithTwoClasses();
        string page = Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", "Unit 1, Day 2.md");
        File.WriteAllText(page, File.ReadAllText(page).Replace("2026-09-10", "2025-09-10"));
        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the rollover's plan");
        using (new FileStream(page, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Press(app, "PrimaryButton", "Roll Over… (Roll Over)");
            WaitFor(app, "sectionVerbStoppedWhy", "why it stopped");
            TheTitleSaysThatItStopped(app);
            Assert.StartsWith(Plantoir.Core.Assist.AssistWording.RollOverStoppedAtAPage("Unit 1, Day 2"), WaitFor(app, "sectionVerbStoppedWhy", "why").Name);
            CaptureTheWindowIfAsked(app, "windows-roll-over-stopped-at-a-page.png");
        }
        Press(app, "PrimaryButton", "Roll Over… (Try Again)");
        WaitFor(app, "sectionVerbResult", "what the rollover did");
        MenuBar.CloseDialog(app);
        Assert.DoesNotContain("2025-09-10", File.ReadAllText(page));
    }

    /// <summary>
    /// The same when the page is read-only (#1160, ruling 216): the sheet says
    /// so and how to put it right, and nothing about another program. MUST
    /// FAIL with the words for a page in use.
    /// </summary>
    [UiFact]
    public void RollOverStoppedByAReadOnlyPageSaysHowToPutItRight()
    {
        using var app = ACourseWithTwoClasses();
        string page = Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", "Unit 1, Day 2.md");
        File.WriteAllText(page, File.ReadAllText(page).Replace("2026-09-10", "2025-09-10"));
        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the rollover's plan");
        File.SetAttributes(page, File.GetAttributes(page) | FileAttributes.ReadOnly);
        try
        {
            Press(app, "PrimaryButton", "Roll Over… (Roll Over)");
            WaitFor(app, "sectionVerbStoppedWhy", "why it stopped");
            TheTitleSaysThatItStopped(app);
            Assert.Equal(Plantoir.Core.Assist.AssistWording.RollOverPageReadOnlyOnWindows("Unit 1, Day 2"), WaitFor(app, "sectionVerbStoppedWhy", "why").Name);
            Assert.Null(MenuBar.Dialog(app, "the rollover that stopped").FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbStoppedNext")));
            CaptureTheWindowIfAsked(app, "windows-roll-over-stopped-at-a-read-only-page.png");
        }
        finally { File.SetAttributes(page, File.GetAttributes(page) & ~FileAttributes.ReadOnly); }
        Press(app, "PrimaryButton", "Roll Over… (Try Again)");
        WaitFor(app, "sectionVerbResult", "what the rollover did");
        MenuBar.CloseDialog(app);
        Assert.DoesNotContain("2025-09-10", File.ReadAllText(page));
    }

    /// <summary>
    /// #723, ruling 244.2: the last step has Cloudflare's row under its others
    /// for a new address, and not for the same one. The count is a file of this
    /// run's own folder; Cloudflare is not asked. MUST FAIL with the row never
    /// added, or added whichever address was chosen.
    /// </summary>
    [UiFact]
    public void RollOverSaysWhenCloudflareMayBeFull()
    {
        using var app = ACourseWithTwoClasses(config => config["deploy_target"] = "cloudflare_pages");
        string sites = Path.Combine(app.WorkspacePath, "courses", Code, ".cloudflare_sites");
        Directory.CreateDirectory(sites);
        File.WriteAllText(Path.Combine(sites, "section1.json"), """{"name": "uiverb-s1-last-year"}""");
        File.WriteAllText(Path.Combine(app.StateDirectory, Plantoir.Core.Assist.RollOverCloudflareRow.AnswerOfATestRun),
                          """{"success": true, "result": [], "result_info": {"total_count": 96}}""");
        var expected = Plantoir.Core.Assist.RollOverLastStep.CloudflareRow(96, startsANewWebsite: true, deploysToCloudflare: true)!;

        EndToEnd.PressMenuBarItem(app, "Classes", "classesRollOverToANewYear");
        WaitFor(app, "sectionVerbRollOverWebsite-new", "the new address").AsRadioButton().IsChecked = true;
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        var row = WaitFor(app, "sectionVerbPlanCloudflare", "Cloudflare's row");
        Assert.Equal($"{expected.Label}: {expected.Value}", row.Name);
        Assert.True(row.BoundingRectangle.Top >= WaitFor(app, "sectionVerbPlanChange0", "the website's row").BoundingRectangle.Bottom, "Cloudflare's row is not under the others");
        CaptureTheWindowIfAsked(app, "windows-roll-over-cloudflare-row.png");
        Press(app, "SecondaryButton", "Roll Over… (Back)");
        WaitFor(app, "sectionVerbRollOverWebsite-same", "the same address").AsRadioButton().IsChecked = true;
        Press(app, "PrimaryButton", "Roll Over… (Continue)");
        WaitFor(app, "sectionVerbPlanChange0", "the website's row");
        Assert.Null(MenuBar.Dialog(app, "Roll Over…").FindFirstDescendant(cf => cf.ByAutomationId("sectionVerbPlanCloudflare")));
        MenuBar.CloseDialog(app);
    }

    // ---- A front page that could not follow (#1175) -----------------------------------

    private static string FrontPage(DrivenApp app) => Path.Combine(app.WorkspacePath, "courses", Code, "section1", "index.md");

    /// <summary>One class published and on the front page, a later one hidden, and the front page read-only.</summary>
    private static DrivenApp ACourseWithAReadOnlyFrontPage()
    {
        var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Section Menu Course", new[] { "Concepts" },
                                 frontPage: "---\ntitle: Section 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\n# Most Recent Class\n![[Unit 1, Day 1]]\n");
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 1.md"),
                               "title: Unit 1, Day 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400", "The first lesson.");
            EndToEnd.WritePage(Path.Combine(courses, Code, "section1", "All Classes", "Unit 1, Day 2.md"),
                               "title: Unit 1, Day 2\npublish: false\ncreated: 2026-09-10T07:00:00.000-0400", "The second lesson.");
            string front = Path.Combine(courses, Code, "section1", "index.md");
            File.SetAttributes(front, File.GetAttributes(front) | FileAttributes.ReadOnly);
        });
        app.SelectSection(Code, 1);
        return app;
    }

    private static void ClearReadOnly(string path) => File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);

    /// <summary>Publishes Unit 1, Day 2 from the Section menu, up to the message that the front page did not follow.</summary>
    private static void PublishUpToTheMessage(DrivenApp app)
    {
        EndToEnd.PressMenuBarItem(app, "Section", "sectionPublishPages");
        WaitFor(app, "sectionVerbPage0", "the checklist's first page", TimeSpan.FromMinutes(2));
        var box = Retry.WhileNull(() => DrivenApp.Once("the class's box", () => app.OpenDialog()?.FindAllDescendants(
                                          cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.CheckBox))
                                      .FirstOrDefault(each => each.Name.Contains("Unit 1, Day 2", StringComparison.Ordinal))),
                                  TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(250)).Result
                  ?? throw new Xunit.Sdk.XunitException("Unit 1, Day 2 is not in the checklist");
        box.AsCheckBox().Toggle();
        Press(app, "PrimaryButton", "Publish Pages… (Continue)");
        WaitFor(app, "sectionVerbPlan", "the plan", TimeSpan.FromMinutes(2));
        Press(app, "PrimaryButton", "Publish Pages… (Publish)");
        TheMessageIsUp(app);
        Assert.DoesNotContain("publish: false", File.ReadAllText(Page(app, "Unit 1, Day 2")));
        Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage(app)));
    }

    private static void TheMessageIsUp(DrivenApp app)
    {
        string said = WaitFor(app, "sectionVerbFrontPageMessage", "the message about the front page", TimeSpan.FromMinutes(5)).Name;
        Assert.StartsWith(Plantoir.Core.Assist.FrontPageStillShows.OnePublishedReadOnly.Replace("{page}", "Unit 1, Day 2", StringComparison.Ordinal), said);
        Assert.Contains("clear the Read-only checkbox", said);
        string title = Plantoir.Core.Assist.FrontPageStillShows.TitleFor("Unit 1, Day 1");
        Assert.True(Retry.WhileNull(() => DrivenApp.Once("the title", () => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByName(title))),
                                    TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(200)).Result is not null, $"the dialog's title is not \"{title}\"");
    }

    private static void TheTrailSays(DrivenApp app, string line) =>
        Assert.True(Retry.WhileFalse(() => MenuBar.Trail(app).Contains(line, StringComparison.Ordinal),
                                     TimeSpan.FromMinutes(2), TimeSpan.FromMilliseconds(250)).Result, $"the trail never said \"{line}\"");

    /// <summary>
    /// Try Again on a front page that is still read-only says the same again;
    /// with the checkbox cleared it changes the front page, and the publish's own
    /// answer is there to read. MUST FAIL with the button doing nothing.
    /// </summary>
    [UiFact]
    public void AReadOnlyFrontPageIsSaidAfterAPublish_AndTryAgainPutsItRight()
    {
        using var app = ACourseWithAReadOnlyFrontPage();
        try
        {
            PublishUpToTheMessage(app);
            Press(app, "PrimaryButton", "the front page's message (Try Again, still read-only)");
            TheTrailSays(app, "Section ▸ Publish Pages… — changed nothing, the front page only");
            TheMessageIsUp(app);
        }
        finally { ClearReadOnly(FrontPage(app)); }
        Press(app, "PrimaryButton", "the front page's message (Try Again)");
        WaitFor(app, "sectionVerbResult", "what Publish did", TimeSpan.FromMinutes(2));
        MenuBar.CloseDialog(app);
        Assert.Contains("![[Unit 1, Day 2]]", File.ReadAllText(FrontPage(app)));
        Assert.Contains("Section ▸ Publish Pages… — carried out, the front page only", MenuBar.Trail(app));
    }

    /// <summary>Done leaves the front page as it is and goes on to the publish's own answer. MUST FAIL with Done closing the dialog.</summary>
    [UiFact]
    public void DoneOnAFrontPageLeftBehindGoesOnToThePublishsOwnAnswer()
    {
        using var app = ACourseWithAReadOnlyFrontPage();
        try
        {
            PublishUpToTheMessage(app);
            Press(app, "CloseButton", "the front page's message (Done)");
            string said = WaitFor(app, "sectionVerbResult", "what Publish did", TimeSpan.FromMinutes(2)).Name;
            Assert.DoesNotContain("front page", said);
            MenuBar.CloseDialog(app);
            Assert.Contains("![[Unit 1, Day 1]]", File.ReadAllText(FrontPage(app)));
        }
        finally { ClearReadOnly(FrontPage(app)); }
    }

    [UiFact]
    public void RebuildPreviewRebuildsAServingPreview()
    {
        string first = EndToEnd.Marker("Before");
        using var app = new DrivenApp(courses =>
            EndToEnd.WriteCourse(courses, Code, "Section Menu Course", new[] { "Concepts" },
                                 frontPage: $"---\ntitle: {Code}\n---\n# Front\n\n{first}\n"));
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        string? url = null;
        Assert.True(app.WaitAnsweringDialogs(() => (url = EndToEnd.ServedFrontPage(first)) is not null, LongEnoughToBuild),
                    "the first preview never served its front page" + app.AnsweredSoFar);

        // The served site is a merged COPY: an edit is not seen until it is rebuilt.
        string second = EndToEnd.Marker("After");
        File.AppendAllText(Path.Combine(app.WorkspacePath, "courses", Code, "section1", "index.md"), $"\n\n{second}\n");
        var pressed = DateTime.Now;
        EndToEnd.PressMenuBarItem(app, "Section", "sectionRebuildPreview");
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(second) is not null, LongEnoughToBuild),
                    "Rebuild Preview never served the edit — a serving preview was not rebuilt" + app.AnsweredSoFar);
        _output.WriteLine($"rebuilt and served {(DateTime.Now - pressed).TotalSeconds:0} s after Rebuild Preview");
        Assert.Contains($"{Code}/1 · Section ▸ Rebuild Preview — rebuilt", MenuBar.Trail(app));
    }
}
