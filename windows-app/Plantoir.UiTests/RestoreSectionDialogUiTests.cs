using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Restore from Backup… for a backup made for ONE section (#911 step 4), read
/// through UI Automation in the real window: the one question has Restore
/// Section 1, Restore Whole Course and Cancel, in that order (the order the
/// app's other three-button questions use: primary, secondary, close), and
/// none is the default (R43-83): the focus starts on Cancel, so Enter and
/// Escape both restore nothing. Each of the two go-ahead buttons is pressed
/// in the app's own question and does its own restore. The backup is a real
/// one made by <see cref="CourseArchiver.BackUpCourse"/> for Section 1 from the
/// Section menu; every wait is on a condition, never a fixed delay.
/// </summary>
[Collection("drives the real app")]
public class RestoreSectionDialogUiTests
{
    private const string Code = "RSD3U";
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private static string Lesson(DrivenApp app) =>
        Path.Combine(app.WorkspacePath, "courses", Code, "section1", "All Classes", "Lesson.md");

    private static int ArchivedCount(DrivenApp app) => Workspace.FindArchivedItems(app.WorkspacePath).Count;

    private static AutomationElement OpenTheRestoreQuestion(DrivenApp app, string backupName)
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
            var primary = dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
            return primary?.Name == OneSectionRestoreWording.RestoreSectionButton(1) ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Restore… did not ask the one-section question");
        return question!;
    }

    /// <summary>The backup's own pane, opened from its sidebar row: its Restore… says whether a restore's question is still being asked.</summary>
    internal static void OpenTheBackupsPane(DrivenApp app, string backupName)
    {
        var group = app.Find("backupsGroup", "the Backups group");
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();
        var row = app.FindOrNull("backup-" + backupName, Patience);
        Assert.True(row is not null, "the sidebar does not list the backup");
        app.ClickMiddleOf(row!);
        Assert.True(Retry.WhileNull(() => RestoreInThePane(app), Patience).Result is not null, "the backup's pane shows no Restore… button");
    }

    private static AutomationElement? RestoreInThePane(DrivenApp app) =>
        app.Window.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.Button)));

    private static bool RestoreInThePaneBecomes(DrivenApp app, bool enabled) =>
        Retry.WhileFalse(() => RestoreInThePane(app) is { } restore && restore.IsEnabled == enabled, Patience, ignoreException: true).Result;

    internal static void AssertRestoreWaitsForTheQuestion(DrivenApp app) =>
        Assert.True(RestoreInThePaneBecomes(app, enabled: false), "the pane's Restore… is not greyed while the question is asked");

    /// <summary>
    /// The question is over, not only on its way out: UI Automation loses it as
    /// it begins to fade, a quarter of a second before it has closed, and until
    /// then every Restore… waits. A menu opened in that time leaves Restore…
    /// out for as long as it is open. The pane's button comes back when the
    /// question has closed. Only after <see cref="OpenTheBackupsPane"/>.
    /// </summary>
    internal static void AssertTheQuestionIsOver(DrivenApp app, string key) =>
        Assert.True(RestoreInThePaneBecomes(app, enabled: true), key + " closed the question, but Restore… did not come back");

    private static string OtherLesson(DrivenApp app) =>
        Path.Combine(app.WorkspacePath, "courses", Code, "section2", "All Classes", "Lesson.md");

    /// <summary>A course of two sections, backed up from Section 1's menu, with a page of each changed since.</summary>
    private static DrivenApp TwoSectionsChangedSince(out Func<string> backupName)
    {
        string name = "";
        backupName = () => name;
        return new DrivenApp(courses =>
        {
            string folder = EndToEnd.WriteCourse(courses, Code, "Restore Section Course", new[] { "Concepts" }, config =>
            {
                config["num_sections"] = 2;
                config["section_numbers"] = new System.Text.Json.Nodes.JsonArray(1, 2);
            });
            Directory.CreateDirectory(Path.Combine(folder, "section2", "All Classes"));
            File.Copy(Path.Combine(folder, "section1", "index.md"), Path.Combine(folder, "section2", "index.md"));
            foreach (string section in new[] { "section1", "section2" })
                File.WriteAllText(Path.Combine(folder, section, "All Classes", "Lesson.md"), "as backed up");
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            name = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section)));
            foreach (string section in new[] { "section1", "section2" })
                File.WriteAllText(Path.Combine(folder, section, "All Classes", "Lesson.md"), "changed since");
        });
    }

    [UiFact]
    public void TheOneSectionQuestionHasThreeButtonsAndSixFacts_EnterAndEscapeRestoreNothing()
    {
        using var app = TwoSectionsChangedSince(out var backupName);
        OpenTheBackupsPane(app, backupName());

        var question = OpenTheRestoreQuestion(app, backupName());
        AssertRestoreWaitsForTheQuestion(app);
        var primary = question.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!;
        var secondary = question.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        var close = question.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.True(secondary is not null && close is not null, "the question does not have three buttons");
        Assert.Equal(OneSectionRestoreWording.RestoreWholeCourseButton, secondary!.Name);
        Assert.Equal("Cancel", close!.Name);
        Assert.Equal(OneSectionRestoreWording.Title(Code), question.Name);
        Assert.True(primary.BoundingRectangle.Left < secondary.BoundingRectangle.Left
                    && secondary.BoundingRectangle.Left < close.BoundingRectangle.Left,
                    "the buttons are not in the order Restore Section 1, Restore Whole Course, Cancel");

        Assert.Equal(OneSectionRestoreWording.Message(1), question.FindFirstDescendant(cf => cf.ByAutomationId("restoreBackupMessage"))?.Name);
        var facts = WholeCourseRestoreUiTests.FactsOf(question, "restoreBackup");
        string when = BackupItem.From(
            Directory.GetFiles(app.WorkspacePath, backupName(), SearchOption.AllDirectories).Single(), Code)!.WhenDescription;
        Assert.Equal(OneSectionRestoreWording.Rows(Code, 1, "before a change from the Section menu to Section 1", when).Select(row => row.Spoken), facts);

        // No button is the default: the focus starts on Cancel, so Enter restores nothing.
        QuestionDialogKeysUiTests.AssertTheFocusStartsOnCancel(question, "the one-section question");
        WindowPicture.IfAsked(app.Window, "restore-one-section");
        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
        AssertNothingWasRestored(app, "Enter");

        // Escape is Cancel.
        OpenTheRestoreQuestion(app, backupName());
        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        AssertNothingWasRestored(app, "Escape");
    }

    private static void AssertNothingWasRestored(DrivenApp app, string key)
    {
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, key + " left the question up");
        AssertTheQuestionIsOver(app, key);
        Assert.Equal(0, ArchivedCount(app));
        Assert.Equal("changed since", File.ReadAllText(Lesson(app)));
        Assert.Equal("changed since", File.ReadAllText(OtherLesson(app)));
    }

    /// <summary>Restore Section 1 puts back Section 1 and leaves Section 2 as it is now.</summary>
    [UiFact]
    public void RestoreSectionPutsBackThatSectionAlone()
    {
        using var app = TwoSectionsChangedSince(out var backupName);
        AutomationElement question = OpenTheRestoreQuestion(app, backupName());
        DialogHelpUiTests.OpensItsPage(app, question, "backups");
        question.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();

        var done = Retry.WhileNull(() => app.OpenDialog() is { } dialog && dialog.Name == OneSectionRestoreWording.DoneTitle(1, Code) ? dialog : null,
                                   TimeSpan.FromSeconds(60)).Result;
        Assert.True(done is not null, "Restore Section 1 did not say the section is back; on screen: " + (app.OpenDialog()?.Name ?? "no dialog"));
        Assert.Equal("as backed up", File.ReadAllText(Lesson(app)));
        Assert.Equal("changed since", File.ReadAllText(OtherLesson(app)));
        Assert.Equal(1, ArchivedCount(app));
        done!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "the finished dialog did not close on OK");
    }

    /// <summary>Restore Whole Course, the button beside it, puts back both sections.</summary>
    [UiFact]
    public void RestoreWholeCoursePutsBackEverySection()
    {
        using var app = TwoSectionsChangedSince(out var backupName);
        OpenTheRestoreQuestion(app, backupName()).FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"))!.AsButton().Invoke();

        string Read(string page) { try { return File.ReadAllText(page); } catch (IOException) { return ""; } }
        Assert.True(Retry.WhileFalse(() => Read(OtherLesson(app)) == "as backed up" && Read(Lesson(app)) == "as backed up",
                                     TimeSpan.FromSeconds(60)).Result,
                    $"after Restore Whole Course, Section 1's page is \"{Read(Lesson(app))}\" and Section 2's \"{Read(OtherLesson(app))}\"; on screen: "
                    + (app.OpenDialog()?.Name ?? "no dialog"));
        Assert.Equal(1, ArchivedCount(app));
    }

    /// <summary>
    /// The backup pane's Restore… is drawn again, greyed, while its question
    /// is asked and drawn again when it is answered (review 3's LOW): a
    /// teacher who pressed it from the keyboard and cancelled comes back to
    /// the new Restore… focused, not to nothing. Waits on the focused element.
    /// </summary>
    [UiFact]
    public void KeyboardFocusComesBackToRestoreWhenTheQuestionIsCancelled()
    {
        string backupName = "";
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Restore Section Course", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            backupName = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section)));
        });

        var group = app.Find("backupsGroup", "the Backups group");
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();
        var row = app.FindOrNull("backup-" + backupName, Patience);
        Assert.True(row is not null, "the sidebar does not list the backup");
        app.ClickMiddleOf(row!);
        AutomationElement? PaneRestore() =>
            app.Window.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.Button)));
        var restore = Retry.WhileNull(PaneRestore, Patience).Result;
        Assert.True(restore is not null, "the backup's pane shows no Restore… button");

        CopyAPageEscapeUiTests.Front(app);
        restore!.Focus();
        bool RestoreHasFocus()
        {
            try
            {
                var focused = app.Window.Automation.FocusedElement();
                return focused is not null && focused.Name == "Restore…"
                       && focused.Properties.ControlType.ValueOrDefault == ControlType.Button;
            }
            catch { return false; }
        }
        Assert.True(Retry.WhileFalse(RestoreHasFocus, Patience).Result, "Restore… could not be given the keyboard focus");

        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.SPACE);
        var question = Retry.WhileNull(() =>
        {
            var dialog = app.OpenDialog();
            var primary = dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
            return primary?.Name == OneSectionRestoreWording.RestoreSectionButton(1) ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Space on Restore… did not ask the one-section question");
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Escape left the question up");

        string where = "";
        bool back = Retry.WhileFalse(() =>
        {
            if (RestoreHasFocus()) return true;
            try { var focused = app.Window.Automation.FocusedElement(); where = $"{focused?.Name} ({focused?.Properties.ControlType.ValueOrDefault})"; } catch { }
            return false;
        }, Patience).Result;
        Assert.True(back, "after the question was cancelled the keyboard focus is on " + where + ", not on Restore…");
        Assert.Equal(0, ArchivedCount(app));
    }

    /// <summary>
    /// 873-9b's focus fix, proven (review 3c LOW 1): Restore Section 1 chosen
    /// from the keyboard and refused after its question leaves the backup's
    /// pane on screen, and the keyboard focus comes back to its Restore…, as
    /// after a cancel. The refusal is one the test can lay from its own
    /// process: an assistant's hold on the course (an <c>assist</c> lease of
    /// this live process, which is no window's server), written while the
    /// question is up and removed in tear-down. Waits on the focused element.
    /// </summary>
    [UiFact]
    public void KeyboardFocusComesBackToRestoreWhenRestoreSectionIsRefusedAfterItsQuestion()
    {
        string backupName = "";
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Restore Section Course", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            backupName = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section)));
        });
        string activity = Path.Combine(app.WorkspacePath, "courses", ".internal", "activity");
        string assistLease = Path.Combine(activity, $"{Code}.{Plantoir.Core.Assist.WorkLease.Assisting}.{Environment.ProcessId}.lease");
        try
        {
            var group = app.Find("backupsGroup", "the Backups group");
            if (group.Patterns.ExpandCollapse.IsSupported
                && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
                group.Patterns.ExpandCollapse.Pattern.Expand();
            var row = app.FindOrNull("backup-" + backupName, Patience);
            Assert.True(row is not null, "the sidebar does not list the backup");
            app.ClickMiddleOf(row!);
            AutomationElement? PaneRestore() =>
                app.Window.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.Button)));
            var restore = Retry.WhileNull(PaneRestore, Patience).Result;
            Assert.True(restore is not null, "the backup's pane shows no Restore… button");

            CopyAPageEscapeUiTests.Front(app);
            restore!.Focus();
            bool RestoreHasFocus()
            {
                try
                {
                    var focused = app.Window.Automation.FocusedElement();
                    return focused is not null && focused.Name == "Restore…"
                           && focused.Properties.ControlType.ValueOrDefault == ControlType.Button;
                }
                catch { return false; }
            }
            Assert.True(Retry.WhileFalse(RestoreHasFocus, Patience).Result, "Restore… could not be given the keyboard focus");

            FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.SPACE);
            var question = Retry.WhileNull(() =>
            {
                var dialog = app.OpenDialog();
                var primary = dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
                return primary?.Name == OneSectionRestoreWording.RestoreSectionButton(1) ? dialog : null;
            }, Patience).Result;
            Assert.True(question is not null, "Space on Restore… did not ask the one-section question");

            // An assistant now holds the course: Restore Section 1 is refused after its question.
            Directory.CreateDirectory(activity);
            File.WriteAllText(assistLease,
                $"{Environment.ProcessId}\n{System.Diagnostics.Process.GetCurrentProcess().ProcessName}\n{DateTime.UtcNow:O}\n");
            string refusal = Plantoir.Core.Assist.AssistWording.ClaudeIsRevisingTheCourseRestore(Code, Plantoir.Core.Assist.OutsideAssistantNaming.AnyAssistant);
            // From the keyboard: the focus starts on Cancel, and Tab goes round to Restore Section 1.
            QuestionDialogKeysUiTests.AssertTheFocusStartsOnCancel(question!, "the one-section question");
            QuestionDialogKeysUiTests.AssertTabReachesTheGoAhead(question!, "the one-section question");
            FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
            var refused = Retry.WhileNull(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByName(refusal)), Patience).Result;
            Assert.True(refused is not null, "Restore Section 1 was not refused with the assistant's sentence: " + string.Join("; ", app.Answered));
            FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Escape left the refusal up");

            string where = "";
            bool back = Retry.WhileFalse(() =>
            {
                if (RestoreHasFocus()) return true;
                try { var focused = app.Window.Automation.FocusedElement(); where = $"{focused?.Name} ({focused?.Properties.ControlType.ValueOrDefault})"; } catch { }
                return false;
            }, Patience).Result;
            Assert.True(back, "after Restore Section 1 was refused the keyboard focus is on " + where + ", not on Restore…");
            Assert.Equal(0, ArchivedCount(app));
        }
        finally { try { File.Delete(assistLease); } catch { } }
    }
}
