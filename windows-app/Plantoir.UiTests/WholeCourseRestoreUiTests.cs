using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #873-9a, the mac's #909: a whole-course restore that worked and kept what
/// was in the course folder says where, once, in the alert titled
/// <c>restoredTitle</c> with one button, OK (the mac's backup alert,
/// <c>SidebarView.swift</c> 520 to 525); a restore that kept nothing shows no
/// alert and selects the course. The words are read from the contract by key
/// (<c>course-management.json</c> → <c>backups.restoreWholeCourse.wording</c>).
/// The backup is a real one made by <see cref="CourseArchiver.BackUpCourse"/>;
/// every wait is on a condition, never a fixed delay.
/// </summary>
[Collection("drives the real app")]
public class WholeCourseRestoreUiTests
{
    private const string Code = "WCR3U";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private static JsonObject Wording =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "course-management.json")))!
            ["backups"]!["restoreWholeCourse"]!["wording"]!.AsObject();

    private static string Template(string key) => Wording[key]!.GetValue<string>().Replace("{CODE}", Code);

    private static int ArchivedCount(DrivenApp app) => Workspace.FindArchivedItems(app.WorkspacePath).Count;

    /// <summary>Writes the course and backs it up whole; <paramref name="afterTheBackup"/> runs on the course folder after.</summary>
    private static DrivenApp Launch(Action<string> afterTheBackup, out Func<string> backupName)
    {
        string name = "";
        backupName = () => name;
        return new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            name = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()));
            afterTheBackup(Path.Combine(courses, Code));
        });
    }

    /// <summary>All Backups…, the backup's Restore…, and the whole-course question, returned as it is on screen.</summary>
    private static AutomationElement OpenTheWholeCourseQuestion(DrivenApp app, string backupName)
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
        return question!;
    }

    /// <summary>All Backups…, the backup's Restore…, and the whole-course question's Restore, pressed (no button is the default, #1002).</summary>
    private static void RestoreTheWholeCourse(DrivenApp app, string backupName) =>
        OpenTheWholeCourseQuestion(app, backupName)
            .FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();

    /// <summary>The question's facts as Narrator reads them, by <c>FactsQuestionDialog</c>'s own ids, in order.</summary>
    internal static List<string> FactsOf(AutomationElement question, string identifier)
    {
        var facts = new List<string>();
        while (question.FindFirstDescendant(cf => cf.ByAutomationId($"{identifier}Row{facts.Count}")) is { } row)
            facts.Add(row.Name);
        return facts;
    }

    /// <summary>The question's title as the mac's (<c>restoreOneSection.wording.title</c>), read from the contract.</summary>
    private static string QuestionTitle =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "course-management.json")))!
            ["backups"]!["restoreOneSection"]!["wording"]!["title"]!.GetValue<string>().Replace("{CODE}", Code);

    /// <summary>The question's message: its longest text (the title and the buttons' words are short), line ends as "\n".</summary>
    private static string MessageOf(AutomationElement question)
    {
        string longest = "";
        foreach (string text in DrivenApp.TextsUnder(question))
            if (text.Length > longest.Length) longest = text;
        return longest.Replace("\r\n", "\n").Replace("\r", "\n");
    }

    /// <summary>Escape cancels the question: nothing is restored or archived.</summary>
    private static void CancelTheQuestion(DrivenApp app)
    {
        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Escape did not close the question");
        Assert.Equal(0, ArchivedCount(app));
    }

    /// <summary>
    /// (c) #1002 f: the question for a listed course's backup says its one sentence and its facts, the course
    /// moving to Archived among them; the focus starts on Cancel, so Enter restores nothing, and neither does Escape.
    /// </summary>
    [UiFact]
    public void TheQuestionForAListedCourseSaysItIsArchivedFirst_EnterAndEscapeRestoreNothing()
    {
        using var app = Launch(_ => { }, out var backupName);
        RestoreSectionDialogUiTests.OpenTheBackupsPane(app, backupName());

        var question = OpenTheWholeCourseQuestion(app, backupName());
        RestoreSectionDialogUiTests.AssertRestoreWaitsForTheQuestion(app);

        Assert.Equal(QuestionTitle, question.Name);
        Assert.Equal(Template("confirmMessage"), question.FindFirstDescendant(cf => cf.ByAutomationId("restoreBackupMessage"))?.Name);
        var facts = FactsOf(question, "restoreBackup");
        Assert.Equal(5, facts.Count);
        Assert.StartsWith("Backed up, ", facts[0]);
        Assert.Equal("Made by, You", facts[1]);
        Assert.Equal($"{Code} as it is now, Moves to Archived, at the bottom of the sidebar", facts[3]);
        var secondary = question.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        Assert.True(secondary is null || secondary.IsOffscreen || secondary.Name.Length == 0, "the whole-course question has a third button");
        QuestionDialogKeysUiTests.AssertTheFocusStartsOnCancel(question, "the whole-course question");
        WindowPicture.IfAsked(app.Window, "restore-whole-course");
        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Enter left the question up");
        RestoreSectionDialogUiTests.AssertTheQuestionIsOver(app, "Enter");
        Assert.Equal(0, ArchivedCount(app));

        OpenTheWholeCourseQuestion(app, backupName());
        CancelTheQuestion(app);
    }

    /// <summary>(d) A course folder that is there without <c>course_config.json</c>: the fact says it is kept with its backups.</summary>
    [UiFact]
    public void TheQuestionForAFolderThatIsNotAListedCourseSaysItIsKeptWithItsBackups()
    {
        using var app = Launch(course => File.Delete(Path.Combine(course, "course_config.json")), out var backupName);

        var question = OpenTheWholeCourseQuestion(app, backupName());

        Assert.Equal(QuestionTitle, question.Name);
        Assert.Contains($"{Code} as it is now, Kept in a folder of its own with its backups", FactsOf(question, "restoreBackup"));
        CancelTheQuestion(app);
    }

    /// <summary>
    /// (a) A course folder that is there but holds no <c>course_config.json</c>:
    /// nothing is archived and what was in it is kept whole, so the alert
    /// titled <c>restoredTitle</c> says <c>keptWhatWasInTheFolder</c>, with
    /// one button, OK, which closes it.
    /// </summary>
    [UiFact]
    public void ARestoreThatKeptWhatWasInTheFolderSaysWhereInTheRestoredAlert()
    {
        using var app = Launch(course => File.Delete(Path.Combine(course, "course_config.json")), out var backupName);

        RestoreTheWholeCourse(app, backupName());

        string title = Template("restoredTitle");
        string sentenceUpToThePlace = Template("keptWhatWasInTheFolder").Split("{KEPT}")[0];
        var alert = Retry.WhileNull(() => DrivenApp.Once("the restored alert", () => app.OpenDialog() is { } dialog && dialog.Name == title ? dialog : null),
                                    TimeSpan.FromSeconds(60)).Result;
        Assert.True(alert is not null, "no alert titled " + title + "; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));
        var said = DrivenApp.TextsUnder(alert!);
        Assert.Contains(said, text => text.StartsWith(sentenceUpToThePlace, StringComparison.Ordinal));
        Assert.Equal(0, ArchivedCount(app));

        var close = alert!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        var primary = alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        var secondary = alert.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        Assert.True(close is not null, "the alert has no OK");
        Assert.Equal("OK", close!.Name);
        // It names a kept folder, so it offers to show it (#1163, ruling 211 question 21).
        Assert.True(ShowInFileExplorerShown(alert), "the alert has no Show in File Explorer");
        Assert.Equal(Wording["showSetAsideFolderButtonOnWindows"]!.GetValue<string>(), primary!.Name);
        Assert.True(secondary is null || secondary.IsOffscreen, "the alert shows a third button");
        close.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "OK did not close the alert");
    }

    /// <summary>(b) A listed course restored with nothing written meanwhile: no alert, and the course selected.</summary>
    [UiFact]
    public void ARestoreThatKeptNothingShowsNoAlertAndSelectsTheCourse()
    {
        using var app = Launch(_ => { }, out var backupName);

        RestoreTheWholeCourse(app, backupName());

        // The course selected opens its settings (DrivenApp.SelectCourse's marker); the course as it was is archived.
        bool Selected()
        {
            try
            {
                return ArchivedCount(app) == 1
                       && app.Window.FindFirstDescendant(cf => cf.ByAutomationId("openFoldersHelpButton")) is not null;
            }
            catch { return false; }
        }
        Assert.True(Retry.WhileFalse(Selected, TimeSpan.FromSeconds(60)).Result,
            $"the restore did not archive the course ({ArchivedCount(app)} archived) and select it; the dialog on screen: "
            + (app.OpenDialog()?.Name ?? "none"));
        var dialog = app.OpenDialog();
        Assert.True(dialog is null, "a restore that kept nothing showed " + dialog?.Name + ": " + string.Join(" | ", dialog is null ? [] : DrivenApp.TextsUnder(dialog)));
    }

    // 873-9d1 (Russell's ruling 4; the mac's SidebarView.swift CourseRowLabel 2555 to 2612): while a whole-course
    // restore's archive is made the course's row shows the small spinner named "Saving a copy", and the course's
    // Back Up Now and Remove Course are greyed; another course's are not; the backup's pane draws its Restore… greyed
    // and the menu bar's Restore from Backup… is greyed (the mac's restoreOfABackupWaits and isBeingCopied,
    // WorkspaceModel.swift 2446 and 2459). The Debug build's
    // --whole-course-restore-holds-its-archive-for-tests holds the archive, once written, until the release file exists.

    private const string OtherCode = "WCS3U";
    private const string HoldArgument = "--whole-course-restore-holds-its-archive-for-tests";

    /// <summary>Whether the menu bar's Course menu offers this item enabled, for the course selected now; the menu is closed after.</summary>
    private static bool CourseMenuItemEnabled(DrivenApp app, string itemAutomationId)
    {
        var top = app.Window.FindFirstDescendant(cf => cf.ByName("Course").And(cf.ByControlType(ControlType.MenuItem)))
                  ?? throw new Xunit.Sdk.XunitException("the menu bar has no Course menu");
        if (top.Patterns.ExpandCollapse.IsSupported) top.Patterns.ExpandCollapse.Pattern.Expand();
        else app.ClickMiddleOf(top);
        var item = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(itemAutomationId)), Patience).Result
                   ?? throw new Xunit.Sdk.XunitException($"the Course menu never offered {itemAutomationId}");
        bool enabled = item.IsEnabled;
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(itemAutomationId)) is null, Patience).Result,
                    "Escape did not close the Course menu");
        return enabled;
    }

    /// <summary>
    /// Whether a turning spinner's UI Automation name is <paramref name="word"/>. WinUI's own ProgressRing peer
    /// puts its localized indeterminate status before the name it is given while the ring is active
    /// ("Busy Saving a copy", measured in VM A; RenameFolderUnderWayUiTests reads "Busy Renaming" the same way).
    /// </summary>
    private static bool SpinnerIsNamed(AutomationElement spinner, string word)
    {
        string name;
        try { name = spinner.Properties.Name.ValueOrDefault ?? ""; }
        catch (System.Runtime.InteropServices.COMException) { name = ""; }
        return name == word || name.EndsWith(" " + word, StringComparison.Ordinal);
    }

    /// <summary>Selects the backup's sidebar row in the main window; its pane shows a Restore… button.</summary>
    private static void SelectTheBackup(DrivenApp app, string backupName)
    {
        CopyAPageEscapeUiTests.Front(app);
        var group = app.Find("backupsGroup", "the Backups group");
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();
        var row = app.FindOrNull("backup-" + backupName, Patience);
        Assert.True(row is not null, "the sidebar does not list the backup");
        app.ClickMiddleOf(row!);
        Assert.True(Retry.WhileNull(() => PaneRestore(app), Patience).Result is not null, "the backup's pane shows no Restore… button");
    }

    private static AutomationElement? PaneRestore(DrivenApp app) =>
        app.Window.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.Button)));

    /// <summary>Whether the pane's Restore… is drawn now and is enabled as <paramref name="enabled"/> says (read afresh each time).</summary>
    private static bool PaneRestoreIs(DrivenApp app, bool enabled)
    {
        try { return PaneRestore(app) is { } restore && restore.IsEnabled == enabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    [UiFact]
    public void WhileTheArchiveIsMadeTheRowSaysSavingACopyAndTheCoursesCopyActsAreGreyed()
    {
        string releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-archive-held-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(releaseFolder);
        string release = Path.Combine(releaseFolder, "release");
        string name = "";
        try
        {
            using var app = new DrivenApp(courses =>
            {
                EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
                EndToEnd.WriteCourse(courses, OtherCode, "Another Course", new[] { "Concepts" });
                var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
                name = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()));
            }, extraArguments: new[] { HoldArgument, release });

            RestoreTheWholeCourse(app, name);

            // The row's spinner, named by the one constant.
            var spinner = Retry.WhileNull(() => app.FindOrNull("sidebar-" + Code + "-work", TimeSpan.Zero), TimeSpan.FromSeconds(60)).Result;
            Assert.True(spinner is not null, "the course's row shows no spinner while its archive is made");
            Assert.True(Retry.WhileFalse(() => SpinnerIsNamed(spinner!, CourseActivity.SavingACopySidebarRow), Patience).Result,
                        $"the row's spinner is named \"{spinner!.Name}\", not \"{CourseActivity.SavingACopySidebarRow}\"");

            // The course's Back Up Now and Remove Course are greyed; another course's Back Up Now is not.
            app.SelectCourse(Code);
            Assert.False(CourseMenuItemEnabled(app, "courseBackUpNow"), "Back Up Now is enabled while a copy of the course is made");
            Assert.False(CourseMenuItemEnabled(app, "courseRemoveCourse"), "Remove Course is enabled while a copy of the course is made");
            app.SelectCourse(OtherCode);
            Assert.True(CourseMenuItemEnabled(app, "courseBackUpNow"), "another course's Back Up Now is greyed");

            // The backup's pane draws its Restore… greyed, and the menu bar's Restore from Backup… is greyed.
            SelectTheBackup(app, name);
            Assert.True(Retry.WhileFalse(() => PaneRestoreIs(app, enabled: false), Patience).Result,
                        "the backup's pane draws Restore… enabled while a copy of its course is made");
            Assert.False(CourseMenuItemEnabled(app, "courseRestoreFromBackup"), "Restore from Backup… is enabled while a copy of the course is made");

            // Released: the restore finishes, the spinner goes, and the course's acts come back.
            File.WriteAllText(release, "");
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("sidebar-" + Code + "-work", TimeSpan.Zero) is not { IsOffscreen: false } shown
                                               || string.IsNullOrEmpty(shown.Properties.Name.ValueOrDefault), TimeSpan.FromSeconds(60)).Result,
                        "the row's spinner did not go once the archive was made; it reads \""
                        + (app.FindOrNull("sidebar-" + Code + "-work", TimeSpan.Zero)?.Name ?? "(none)") + "\"; archived "
                        + ArchivedCount(app) + "; dialog " + (app.OpenDialog() is { } open ? open.Name + ": " + string.Join(" | ", DrivenApp.TextsUnder(open)) : "none"));
            Assert.True(Retry.WhileFalse(() => ArchivedCount(app) == 1, TimeSpan.FromSeconds(60)).Result, "the course was not archived");
            if (app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is { } ok) ok.AsButton().Invoke();
            app.SelectCourse(Code);
            Assert.True(CourseMenuItemEnabled(app, "courseBackUpNow"), "Back Up Now stayed greyed after the restore");
            Assert.True(CourseMenuItemEnabled(app, "courseRemoveCourse"), "Remove Course stayed greyed after the restore");
            SelectTheBackup(app, name);
            Assert.True(Retry.WhileFalse(() => PaneRestoreIs(app, enabled: true), Patience).Result, "the backup's pane drew Restore… greyed after the restore");
            Assert.True(CourseMenuItemEnabled(app, "courseRestoreFromBackup"), "Restore from Backup… stayed greyed after the restore");
        }
        finally
        {
            if (!File.Exists(release)) File.WriteAllText(release, "");
            try { Directory.Delete(releaseFolder, recursive: true); } catch { }
        }
    }
    // #873-9d3 (Russell's ruling 6): while the archive is held, the course's section has Preview and Deploy greyed,
    // in its toolbar and in Section > Preview and Deploy..., and another course's section has both enabled; once the
    // copy is saved, both are enabled again. The restore's own Building lease greys nothing in its own app
    // (WorkLease.HeldBy drops this process's leases, so IsBuildingElsewhere is false), so the copy fact alone greys
    // both during the archive and this test turns red without it (873-9d3f). The released check selects the section
    // again, so it does not see the menu being set when the copy ends; CopyGreysPreviewAndDeployTests pins that.

    /// <summary>The section's toolbar button, read afresh; false when it is not drawn or cannot be read.</summary>
    private static bool ButtonIs(DrivenApp app, string automationId, bool enabled)
    {
        try { return app.Window.FindFirstDescendant(cf => cf.ByAutomationId(automationId)) is { } button && button.IsEnabled == enabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>Section > Preview and Deploy...: whether each is enabled; the menu is closed after.</summary>
    private static (bool Preview, bool Deploy) SectionMenu(DrivenApp app)
    {
        var items = MenuBar.Open(app, "Section", "sectionDeploy");
        bool preview = items.TryGetValue("sectionPreview", out var p) && p.IsEnabled;
        bool deploy = items.TryGetValue("sectionDeploy", out var d) && d.IsEnabled;
        MenuBar.Close();
        return (preview, deploy);
    }

    private static void AssertSectionLooks(DrivenApp app, bool enabled, string when)
    {
        Assert.True(Retry.WhileFalse(() => ButtonIs(app, "previewButton", enabled), Patience).Result,
                    $"the section's Preview is not {(enabled ? "enabled" : "greyed")} {when}");
        Assert.True(Retry.WhileFalse(() => ButtonIs(app, "deployButton", enabled), Patience).Result,
                    $"the section's Deploy is not {(enabled ? "enabled" : "greyed")} {when}");
        var menu = SectionMenu(app);
        Assert.True(menu.Preview == enabled, $"Section > Preview is not {(enabled ? "enabled" : "greyed")} {when}");
        Assert.True(menu.Deploy == enabled, $"Section > Deploy... is not {(enabled ? "enabled" : "greyed")} {when}");
    }

    [UiFact]
    public void WhileTheArchiveIsMadeTheCoursesPreviewAndDeployAreGreyedAndAnotherCoursesAreNot()
    {
        string releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-archive-held-" + Guid.NewGuid().ToString("N"));
        string publishFolder = Path.Combine(releaseFolder, "published");
        Directory.CreateDirectory(publishFolder);
        string release = Path.Combine(releaseFolder, "release");
        string name = "";
        try
        {
            using var app = new DrivenApp(courses =>
            {
                EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" }, EndToEnd.PublishesTo(publishFolder));
                EndToEnd.WriteCourse(courses, OtherCode, "Another Course", new[] { "Concepts" }, EndToEnd.PublishesTo(publishFolder));
                var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
                name = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, new BackupOccasion.TeacherPressedBackUp()));
            }, extraArguments: new[] { HoldArgument, release });

            // The control: with nothing in the way, the course's section has both enabled.
            app.SelectSection(Code, 1);
            AssertSectionLooks(app, enabled: true, "before the restore");

            RestoreTheWholeCourse(app, name);
            var spinner = Retry.WhileNull(() => app.FindOrNull("sidebar-" + Code + "-work", TimeSpan.Zero), TimeSpan.FromSeconds(60)).Result;
            Assert.True(spinner is not null, "the course's row shows no spinner while its archive is made");

            app.SelectSection(Code, 1);
            AssertSectionLooks(app, enabled: false, "while a copy of the course is made");
            app.SelectSection(OtherCode, 1);
            AssertSectionLooks(app, enabled: true, "for another course while a copy of the first is made");

            // Released: the restore finishes (it selects the course row), and the section's two come back.
            File.WriteAllText(release, "");
            Assert.True(Retry.WhileFalse(() => ArchivedCount(app) == 1, TimeSpan.FromSeconds(60)).Result, "the course was not archived");
            Assert.True(Retry.WhileFalse(() => app.FindOrNull("sidebar-" + Code + "-work", TimeSpan.Zero) is not { IsOffscreen: false } shown
                                               || string.IsNullOrEmpty(shown.Properties.Name.ValueOrDefault), TimeSpan.FromSeconds(60)).Result,
                        "the row's spinner did not go once the archive was made");
            if (app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is { } ok) ok.AsButton().Invoke();
            app.SelectSection(Code, 1);
            AssertSectionLooks(app, enabled: true, "once the copy is saved");
        }
        finally
        {
            if (!File.Exists(release)) File.WriteAllText(release, "");
            try { Directory.Delete(releaseFolder, recursive: true); } catch { }
        }
    }

    /// <summary>
    /// 873-9c, the mac's <c>WorkspaceModel.swift</c> (the settles at the reading, said in the backup alert's slot) and
    /// <c>WholeCourseRestoreDoorTests</c>: this computer's record of a restore in phase swapping whose owner is gone
    /// is settled when Plantoir opens the folder, and the window shows, once, the alert titled <c>didNotFinishTitle</c>
    /// with <c>didNotFinish</c>, a blank line and <c>didNotFinishCause</c>; OK closes it, and File ▸ Reload Courses
    /// reads the folder again and shows nothing more.
    /// </summary>
    [UiFact]
    public void ARestoreThatDidNotFinishIsSaidOnceWhenPlantoirOpensTheFolder()
    {
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
            string course = Path.Combine(courses, Code);
            string staging = Path.Combine(courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
            string unpacked = Path.Combine(staging, RestoreSwap.UnpackName);
            EndToEnd.WriteCourse(unpacked, Code, "Whole Course Restore", new[] { "Concepts" });
            // The swap's plan as the engine makes it (RestoreSwap.PlanCourseSwap, internal to Core): the
            // settings file out first and in last, paths relative to courses with "/". One move made:
            // the course's settings file set aside, so the course is out of the list until the settle.
            string stagingName = Path.GetRelativePath(courses, staging).Replace('\\', '/');
            var moves = new List<RestoreSwap.Move>
            {
                new(Code + "/course_config.json", stagingName + "/" + RestoreSwap.AsideName + "/course_config.json", Out: true),
                new(stagingName + "/" + RestoreSwap.UnpackName + "/" + Code + "/course_config.json", Code + "/course_config.json", Out: false),
            };
            Directory.CreateDirectory(Path.Combine(staging, RestoreSwap.AsideName));
            File.Move(Path.Combine(course, "course_config.json"), Path.Combine(staging, RestoreSwap.AsideName, "course_config.json"));
            RestoreRecord.Write(new RestoreRecord
            {
                Course = Code,
                Backup = Code + " backup.zip",
                From = "backups",
                Phase = RestoreRecord.Swapping,
                Moves = moves,
                Computer = ThisComputer.Id,
                // A lease naming a process that is not running: the restore's owner is gone.
                Owner = "2147483000\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n",
                WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
            }, staging);
        });

        string title = Wording["didNotFinishTitle"]!.GetValue<string>();
        var alert = Retry.WhileNull(() => app.OpenDialog() is { } shown && shown.Name == title ? shown : null, Patience).Result;
        Assert.True(alert is not null, "no alert titled \"" + title + "\" when Plantoir opened the folder");
        Assert.Equal(Template("didNotFinish") + "\n\n" + Wording["didNotFinishCause"]!.GetValue<string>(), MessageOf(alert!));
        var ok = alert!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.True(ok is not null && ok.Name == "OK", "the alert has no OK");
        // The guard (#873 R3w): no set-aside sentence, so OK alone.
        Assert.False(ShowInFileExplorerShown(alert), "Show in File Explorer is on an alert that names no set-aside folder");
        ok!.AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "OK did not close the alert");

        // Read again in the same window: the reading settles nothing, so nothing is said.
        EndToEnd.PressMenuBarItem(app, "File", "fileReloadCourses");
        app.SelectCourse(Code);
        // An alert the reading raised is enqueued, so absence is read only after a later
        // act has run (#873 review R-b, L2): Course > Rename's question is the dialog that
        // opens, not the alert, and once it is closed no dialog is left.
        EndToEnd.PressMenuBarItem(app, "Course", "courseRename");
        var later = MenuBar.Dialog(app, "Course > Rename");
        Assert.NotEqual(title, later.Name);
        MenuBar.CloseDialog(app);
        Assert.Null(app.OpenDialog());
    }

    // ---- #873 R3w: Show in File Explorer on the set-aside alert

    /// <summary>
    /// A staging folder with no record, two days old, whose unpack names the
    /// course: the settle files it under the course in the backups folder and
    /// says setAsideFilesKept (as RestoreSettleTests.SetAsideFilesAreToldInTheApprovedWordsForTheCourse).
    /// The DEBUG seam records each reveal or open to a file in place of File
    /// Explorer, so no Explorer window opens.
    /// </summary>
    private static DrivenApp OpenWithSetAsideFiles(string records, out Func<string> keptFolder) =>
        OpenWithSetAsideFiles(records, 1, out keptFolder, out _);

    /// <summary>As above, with <paramref name="restores"/> unfinished restores of the course, each setting files aside (#873 review R-b).</summary>
    private static DrivenApp OpenWithSetAsideFiles(string records, int restores, out Func<string> keptFolder, out Func<string[]> keptFolders)
    {
        string coursesFolder = "";
        var app = new DrivenApp(courses =>
        {
            coursesFolder = courses;
            EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
            for (int restore = 0; restore < restores; restore++)
            {
                string staging = Path.Combine(courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
                Directory.CreateDirectory(Path.Combine(staging, RestoreSwap.AsideName, "section2"));
                File.WriteAllText(Path.Combine(staging, RestoreSwap.AsideName, "section2", "page.md"), "set aside\n");
                Directory.CreateDirectory(Path.Combine(staging, RestoreSwap.UnpackName, Code));
                File.WriteAllText(Path.Combine(staging, RestoreSwap.UnpackName, Code, RestoreSwap.SettingsFileName), "{}");
                Directory.SetLastWriteTimeUtc(staging, DateTime.UtcNow - TimeSpan.FromDays(2));
            }
        }, extraArguments: new[] { "--file-explorer-records-to-for-tests", records });
        keptFolder = () => Assert.Single(Directory.GetDirectories(Path.Combine(coursesFolder, "_backups", Code), "Files a restore set aside *"));
        keptFolders = () => Directory.GetDirectories(Path.Combine(coursesFolder, "_backups", Code), "Files a restore set aside *");
        return app;
    }

    private static AutomationElement SetAsideAlert(DrivenApp app)
    {
        string title = Wording["didNotFinishTitle"]!.GetValue<string>();
        var alert = Retry.WhileNull(() => app.OpenDialog() is { } shown && shown.Name == title ? shown : null, Patience).Result;
        Assert.True(alert is not null, "no alert titled \"" + title + "\" when Plantoir opened the folder");
        Assert.Contains(Template("setAsideFilesKept"), MessageOf(alert!));
        return alert!;
    }

    private static bool ShowInFileExplorerShown(AutomationElement alert) =>
        alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")) is { } button && !button.IsOffscreen && button.Name.Length > 0;

    private static string Recorded(string records) => File.Exists(records) ? File.ReadAllText(records) : "";

    /// <summary>The alert has OK and Show in File Explorer, the contract's words; Enter closes it as OK does (OK the default) and reveals nothing.</summary>
    [UiFact]
    public void TheSetAsideAlertHasOkTheDefaultAndShowInFileExplorer()
    {
        string records = Path.Combine(Path.GetTempPath(), "plantoir-r3w-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            using var app = OpenWithSetAsideFiles(records, out _);
            var alert = SetAsideAlert(app);
            var ok = alert.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
            Assert.True(ok is not null && ok.Name == "OK", "the alert has no OK");
            Assert.True(ShowInFileExplorerShown(alert), "the set-aside alert has no Show in File Explorer");
            Assert.Equal(Wording["showSetAsideFolderButtonOnWindows"]!.GetValue<string>(),
                alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.Name);

            CopyAPageEscapeUiTests.Front(app);
            FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Enter did not close the alert");
            Assert.Equal("", Recorded(records));
        }
        finally { if (File.Exists(records)) File.Delete(records); }
    }

    /// <summary>Show in File Explorer closes the alert and reveals the kept folder, its full path, selected in its parent.</summary>
    [UiFact]
    public void ShowInFileExplorerRevealsTheSetAsideFolder()
    {
        string records = Path.Combine(Path.GetTempPath(), "plantoir-r3w-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            using var app = OpenWithSetAsideFiles(records, out var keptFolder);
            var alert = SetAsideAlert(app);
            alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Show in File Explorer did not close the alert");
            Assert.True(Retry.WhileFalse(() => Recorded(records).Length > 0, Patience).Result, "nothing was shown in File Explorer");
            Assert.Equal("reveal\t" + keptFolder() + "\n", Recorded(records));
        }
        finally { if (File.Exists(records)) File.Delete(records); }
    }

    /// <summary>
    /// #873 review R-b (Russell's ruling on R3w): two restores set files aside
    /// in one course's backups folder; Show in File Explorer shows both folders
    /// together, selected in one window (one "reveal together" record naming
    /// both), never one window each.
    /// </summary>
    [UiFact]
    public void ShowInFileExplorerShowsTwoSetAsideFoldersTogetherInOneWindow()
    {
        string records = Path.Combine(Path.GetTempPath(), "plantoir-r-b-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            using var app = OpenWithSetAsideFiles(records, 2, out _, out var keptFolders);
            var alert = SetAsideAlert(app);
            alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Show in File Explorer did not close the alert");
            Assert.True(Retry.WhileFalse(() => Recorded(records).Length > 0, Patience).Result, "nothing was shown in File Explorer");
            string[] lines = Recorded(records).TrimEnd('\n').Split('\n');
            string line = Assert.Single(lines);
            string[] parts = line.Split('\t');
            Assert.Equal("reveal together", parts[0]);
            var shown = new List<string>(parts[1..]);
            shown.Sort(StringComparer.OrdinalIgnoreCase);
            var kept = new List<string>(keptFolders());
            kept.Sort(StringComparer.OrdinalIgnoreCase);
            Assert.Equal(2, kept.Count);
            Assert.Equal(kept, shown);
        }
        finally { if (File.Exists(records)) File.Delete(records); }
    }

    // ---- #873 R10w: Check Again on another computer's unfinished restore (the mac's R10m, ruling 10)

    /// <summary>
    /// Another computer's young record for the course, its settings set aside
    /// with it, so the course is not in the sidebar when Plantoir opens the
    /// folder. <paramref name="finish"/> is what the other computer does when
    /// its restore finishes: the settings written back and the record removed.
    /// </summary>
    private static DrivenApp OpenWithAnotherComputersRestore(out Action finish)
    {
        string coursesFolder = "";
        string stagingFolder = "";
        var app = new DrivenApp(courses =>
        {
            coursesFolder = courses;
            EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
            string course = Path.Combine(courses, Code);
            string staging = Path.Combine(courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());
            stagingFolder = staging;
            string unpacked = Path.Combine(staging, RestoreSwap.UnpackName);
            EndToEnd.WriteCourse(unpacked, Code, "Whole Course Restore", new[] { "Concepts" });
            string stagingName = Path.GetRelativePath(courses, staging).Replace('\\', '/');
            var moves = new List<RestoreSwap.Move>
            {
                new(Code + "/course_config.json", stagingName + "/" + RestoreSwap.AsideName + "/course_config.json", Out: true),
                new(stagingName + "/" + RestoreSwap.UnpackName + "/" + Code + "/course_config.json", Code + "/course_config.json", Out: false),
            };
            Directory.CreateDirectory(Path.Combine(staging, RestoreSwap.AsideName));
            File.Move(Path.Combine(course, "course_config.json"), Path.Combine(staging, RestoreSwap.AsideName, "course_config.json"));
            RestoreRecord.Write(new RestoreRecord
            {
                Course = Code,
                Backup = Code + " backup.zip",
                From = "backups",
                Phase = RestoreRecord.Swapping,
                Moves = moves,
                Computer = "ANOTHER-COMPUTER",
                Owner = "4242\nPlantoir\n2026-12-01T10:00:00.0000000Z\n2026-12-01T09:59:00.000Z\n",
                WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
            }, staging);
        });
        finish = () =>
        {
            File.Copy(Path.Combine(stagingFolder, RestoreSwap.AsideName, "course_config.json"), Path.Combine(coursesFolder, Code, "course_config.json"));
            Directory.Delete(stagingFolder, recursive: true);
        };
        return app;
    }

    private static AutomationElement AnotherComputersAlert(DrivenApp app)
    {
        string title = Wording["didNotFinishTitle"]!.GetValue<string>();
        var alert = Retry.WhileNull(() => app.OpenDialog() is { } shown && shown.Name == title ? shown : null, Patience).Result;
        Assert.True(alert is not null, "no alert titled \"" + title + "\" when Plantoir opened the folder");
        Assert.Equal(Template("unfinishedOnAnotherComputer"), MessageOf(alert!));
        return alert!;
    }

    private static AutomationElement? CheckAgainButton(AutomationElement alert) =>
        alert.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton")) is { } button && !button.IsOffscreen && button.Name.Length > 0 ? button : null;

    /// <summary>The alert says Russell's sentence with OK and Check Again, the contract's words; Enter closes it as OK does (OK the default) and the course stays out of the sidebar.</summary>
    [UiFact]
    public void AnotherComputersAlertHasOkTheDefaultAndCheckAgain()
    {
        using var app = OpenWithAnotherComputersRestore(out _);
        var alert = AnotherComputersAlert(app);
        var ok = alert.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        Assert.True(ok is not null && ok.Name == "OK", "the alert has no OK");
        var checkAgain = CheckAgainButton(alert);
        Assert.True(checkAgain is not null, "the alert has no Check Again");
        Assert.Equal(Wording["checkAgainButton"]!.GetValue<string>(), checkAgain!.Name);
        Assert.False(ShowInFileExplorerShown(alert), "Show in File Explorer is on an alert that names no set-aside folder");

        CopyAPageEscapeUiTests.Front(app);
        FlaUI.Core.Input.Keyboard.Type(VirtualKeyShort.RETURN);
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Enter did not close the alert");
        Assert.Null(app.FindOrNull("sidebar-" + Code, TimeSpan.FromSeconds(1)));
    }

    /// <summary>Check Again after the other computer finished: the alert closes and the course is in the sidebar, nothing said.</summary>
    [UiFact]
    public void CheckAgainAfterTheOtherComputerFinishedShowsTheCourse()
    {
        using var app = OpenWithAnotherComputersRestore(out var finish);
        var alert = AnotherComputersAlert(app);
        finish();

        CheckAgainButton(alert)!.AsButton().Invoke();

        // The look begins once the alert has gone. A second alert is the restore still read as unfinished.
        AutomationElement? row = Retry.WhileNull(() => DrivenApp.Once("the course's row", () => app.FindOrNull("sidebar-" + Code, TimeSpan.Zero)), Patience).Result;
        if (row is null)
        {
            var up = DrivenApp.Once("a dialog", () => app.OpenDialog());
            Assert.Fail("Check Again did not put the course in the sidebar; the dialog on screen: "
                        + (up is null ? "none" : up.Name + ": " + string.Join(" | ", DrivenApp.TextsUnder(up))));
        }
        Assert.Null(app.OpenDialog());
    }

    /// <summary>Check Again while the restore is still unfinished: the same alert again, the same words and buttons (Russell's answer).</summary>
    [UiFact]
    public void CheckAgainWhileStillUnfinishedShowsTheSameAlertAgain()
    {
        using var app = OpenWithAnotherComputersRestore(out _);
        var alert = AnotherComputersAlert(app);

        CheckAgainButton(alert)!.AsButton().Invoke();
        // The first alert closes; the one the look raises is another dialog element.
        Assert.True(Retry.WhileFalse(() => app.OpenDialog() is not { } shown || !shown.Equals(alert), Patience).Result, "Check Again did not close the alert");

        var again = AnotherComputersAlert(app);
        Assert.True(CheckAgainButton(again) is not null, "the alert said again has no Check Again");
        Assert.Null(app.FindOrNull("sidebar-" + Code, TimeSpan.FromSeconds(1)));
    }

    // #873 R5w (Russell's rulings 5 and 9): the safety copy refused because "notes.md" is held open by another
    // program (this test's own process, FileShare.None, released in a finally): the alert titled notRestoredTitle
    // says safetyCopyBlockedByAnOpenFile, with Try Again (the default) and Cancel; Cancel changes nothing; Try Again
    // restores from the same backup at once, with no question first. The same for Restore Section 1.

    private const string HeldName = "notes.md";

    /// <summary>The course with a notes.md, backed up for <paramref name="occasion"/> (a pressed Back Up Now when null).</summary>
    private static DrivenApp LaunchWithNotes(BackupOccasion? occasion, out Func<string> backupName, out Func<string> notesPath)
    {
        string name = "";
        string notes = "";
        backupName = () => name;
        notesPath = () => notes;
        return new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Whole Course Restore", new[] { "Concepts" });
            notes = Path.Combine(courses, Code, HeldName);
            File.WriteAllText(notes, "Notes kept open in another program.\n");
            var course = Workspace.DiscoverCourses(Path.GetDirectoryName(courses)!).First(found => found.Code == Code);
            name = Path.GetFileName(CourseArchiver.BackUpCourse(course, courses, occasion ?? new BackupOccasion.TeacherPressedBackUp()));
        });
    }

    private static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    /// <summary>The held-file alert, waited for by its title; its message and buttons are checked here.</summary>
    private static AutomationElement HeldFileAlert(DrivenApp app)
    {
        string title = Template("notRestoredTitle");
        var alert = Retry.WhileNull(() => app.OpenDialog() is { } shown && shown.Name == title ? shown : null,
                                    TimeSpan.FromSeconds(60)).Result;
        Assert.True(alert is not null, "no alert titled " + title + "; the dialog on screen: "
            + (app.OpenDialog() is { } open ? open.Name + ": " + string.Join(" | ", DrivenApp.TextsUnder(open)) : "none"));
        Assert.Contains(Template("safetyCopyBlockedByAnOpenFile").Replace("{NAME}", HeldName), DrivenApp.TextsUnder(alert!));
        var tryAgain = alert!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        var cancel = alert.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"));
        var secondary = alert.FindFirstDescendant(cf => cf.ByAutomationId("SecondaryButton"));
        Assert.Equal(Wording["tryAgainButton"]!.GetValue<string>(), tryAgain?.Name);
        Assert.Equal("Cancel", cancel?.Name);
        Assert.True(secondary is null || secondary.IsOffscreen, "the alert shows a third button");
        return alert;
    }

    /// <summary>Try Again is the default: Enter chooses it, and it has the keyboard focus when the alert opens.</summary>
    private static void AssertTryAgainIsTheDefault(DrivenApp app)
    {
        bool focused = Retry.WhileFalse(() =>
        {
            try { return app.Window.Automation.FocusedElement()?.AutomationId == "PrimaryButton"; }
            catch { return false; }
        }, Patience).Result;
        Assert.True(focused, "Try Again is not the alert's default (it does not have the focus)");
    }

    /// <summary>The backup's pane, its Restore…, and Restore Section 1's question answered with its default.</summary>
    private static void RestoreSectionOne(DrivenApp app, string backupName)
    {
        var group = app.Find("backupsGroup", "the Backups group");
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();
        var row = app.FindOrNull("backup-" + backupName, Patience);
        Assert.True(row is not null, "the sidebar does not list the backup");
        app.ClickMiddleOf(row!);
        var restore = Retry.WhileNull(() => PaneRestore(app), Patience).Result;
        Assert.True(restore is not null, "the backup's pane shows no Restore… button");
        restore!.AsButton().Invoke();
        var question = Retry.WhileNull(() =>
        {
            var dialog = app.OpenDialog();
            var primary = dialog?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
            return primary?.Name == OneSectionRestoreWording.RestoreSectionButton(1) ? dialog : null;
        }, Patience).Result;
        Assert.True(question is not null, "Restore… did not ask the one-section question");
        question!.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
    }

    /// <summary>A question asking to restore is on screen (the whole course's "Restore" or Restore Section 1's).</summary>
    private static bool AQuestionIsAsked(DrivenApp app)
    {
        try
        {
            string? primary = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Name;
            return primary == "Restore" || primary == OneSectionRestoreWording.RestoreSectionButton(1);
        }
        catch { return false; }
    }

    [UiFact]
    public void AFileOpenElsewhereStopsTheWholeCourseRestoreWithTryAgainAndCancelChangesNothing()
    {
        using var app = LaunchWithNotes(null, out var backupName, out var notesPath);
        string before;
        using (var held = Hold(notesPath()))
        {
            before = string.Join("\n", Directory.GetFiles(Path.Combine(app.WorkspacePath, "courses", Code), "*", SearchOption.AllDirectories).Order());
            RestoreTheWholeCourse(app, backupName());
            var alert = HeldFileAlert(app);
            AssertTryAgainIsTheDefault(app);
            alert.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Cancel did not close the alert");
        }
        Assert.Equal(0, ArchivedCount(app));
        Assert.Equal(before, string.Join("\n", Directory.GetFiles(Path.Combine(app.WorkspacePath, "courses", Code), "*", SearchOption.AllDirectories).Order()));
    }

    [UiFact]
    public void TryAgainAfterTheFileIsClosedRestoresTheWholeCourseWithNoQuestion()
    {
        using var app = LaunchWithNotes(null, out var backupName, out var notesPath);
        var held = Hold(notesPath());
        try
        {
            RestoreTheWholeCourse(app, backupName());
            var alert = HeldFileAlert(app);
            held.Dispose();
            alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
            bool asked = false;
            bool restored = Retry.WhileFalse(() =>
            {
                if (AQuestionIsAsked(app)) asked = true;
                return ArchivedCount(app) == 1 && !AQuestionIsAsked(app);
            }, TimeSpan.FromSeconds(60)).Result;
            Assert.False(asked, "Try Again asked the restore's question again");
            Assert.True(restored, "Try Again did not restore the course (" + ArchivedCount(app) + " archived)");
        }
        finally { held.Dispose(); }
    }

    [UiFact]
    public void AFileOpenElsewhereStopsRestoreSectionWithTheSameAlertAndCancelChangesNothing()
    {
        using var app = LaunchWithNotes(new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section), out var backupName, out var notesPath);
        using (var held = Hold(notesPath()))
        {
            RestoreSectionOne(app, backupName());
            var alert = HeldFileAlert(app);
            AssertTryAgainIsTheDefault(app);
            alert.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
            Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, Patience).Result, "Cancel did not close the alert");
        }
        Assert.Equal(0, ArchivedCount(app));
    }

    [UiFact]
    public void TryAgainAfterTheFileIsClosedPutsTheSectionBackWithNoQuestion()
    {
        using var app = LaunchWithNotes(new BackupOccasion.Menu(1, SubjectMenuLayout.Menu.Section), out var backupName, out var notesPath);
        var held = Hold(notesPath());
        try
        {
            RestoreSectionOne(app, backupName());
            var alert = HeldFileAlert(app);
            held.Dispose();
            alert.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))!.AsButton().Invoke();
            string done = OneSectionRestoreWording.DoneTitle(1, Code);
            bool asked = false;
            var back = Retry.WhileNull(() =>
            {
                if (AQuestionIsAsked(app)) asked = true;
                // A look UI Automation did not answer in time is asked again.
                return DrivenApp.Once("the alert after Try Again", () => app.OpenDialog() is { } shown && shown.Name == done ? shown : null);
            }, TimeSpan.FromSeconds(60)).Result;
            Assert.False(asked, "Try Again asked Restore Section 1's question again");
            Assert.True(back is not null, "no alert titled " + done + "; the dialog on screen: " + (app.OpenDialog()?.Name ?? "none"));
            back!.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))?.AsButton().Invoke();
        }
        finally { held.Dispose(); }
    }
}
