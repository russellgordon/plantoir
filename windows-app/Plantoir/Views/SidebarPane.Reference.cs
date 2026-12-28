using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The sidebar's half of courses kept for reference (#241, #244;
/// <c>shared-rules.json → referenceCourses.interface</c>): the "Reference
/// Courses" shelf folded by group (its own menus are in SidebarPane.ReferenceGroups.cs, #827), the menus that WITHHOLD every act
/// that would change such a course (hidden, never greyed), Keep a Copy for
/// Reference…, Set School Year…, the calm note before Obsidian opens, and
/// Import Courses for Reference….
/// </summary>
public sealed partial class SidebarPane
{
    private SidebarRow? _referenceGroup;

    /// <summary>The heading's fold-memory key; each group's is <see cref="ReferenceGroupActions.FoldKey"/>. Stored with the folder, as course folds are.</summary>
    private const string ReferenceGroupFoldKey = "|reference";

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>A school year's group.</summary>
    private const string YearGlyph = "\uE787";

    /// <summary>
    /// The shelf (<see cref="ReferenceGroupActions.GroupsToDraw"/>): the years
    /// newest first, the groups the teacher made A to Z, then the no-year
    /// group. A year with nothing in it is NOT DRAWN, a made group with nothing
    /// in it is (#827), and the heading goes when there is no group at all.
    /// </summary>
    private void ReconcileReference()
    {
        var kept = Workspace.FilteredCourses.Where(ReferenceCourse.IsKeptForReference).ToList();
        ReferenceShelf.Reading shelf = ShelfNow();
        ReferenceShelf.Arrangement arrangement = shelf.Arrangement;
        var groups = ReferenceGroupActions.GroupsToDraw(kept, arrangement, Workspace.FilterText, Today);
        if (groups.Count == 0)
        {
            if (_referenceGroup is not null) { TakeTheHighlightOffWhatLeaves([_referenceGroup]); _roots.Remove(_referenceGroup); _referenceGroup = null; }
            return;
        }
        _referenceGroup ??= new SidebarRow
        {
            Title = ReferenceCourse.GroupTitle,
            Glyph = LibraryGlyph,
            IsExpanded = Workspace.IsCourseExpanded(ReferenceGroupFoldKey),
            FoldKey = ReferenceGroupFoldKey,
            AutomationId = "referenceGroup",
            // The visible way to the menu a right-click opens (#834).
            ActionsName = Said("headingMenuLabel"),
            ActionsId = "referenceShelfHeadingMenu",
        };
        _referenceGroup.Menu ??= ReferenceShelfMenu();
        if (!_roots.Contains(_referenceGroup)) _roots.Add(_referenceGroup);

        var existingGroups = _referenceGroup.Children.ToDictionary(row => row.FoldKey ?? row.Title);
        var desiredGroups = new List<SidebarRow>();
        foreach (var group in groups)
        {
            string key = ReferenceGroupActions.FoldKey(group.Place);
            existingGroups.TryGetValue(key, out var before);
            // A renamed group's row is made again: a row's title is fixed. It
            // is the same selection, highlighted again as Refresh ends.
            var groupRow = before is not null && before.Title == group.Title ? before : new SidebarRow
            {
                Title = group.Title,
                Glyph = group.Place is ReferenceShelf.Place.Made ? Glyphs.Folder : YearGlyph,
                IsExpanded = Workspace.IsCourseExpanded(key),
                FoldKey = key,
                AutomationId = ReferenceGroupActions.RowId(group.Place),
                Selection = new SidebarSelection.ReferenceGroup(ReferenceGroupActions.SelectionId(group.Place)),
            };
            groupRow.Menu = ReferenceGroupMenu(group, shelf);
            var existingCourses = (before?.Children.AsEnumerable() ?? []).ToDictionary(row => row.AutomationId);
            var desiredCourses = new List<SidebarRow>();
            var here = kept.Where(course => group.FolderNames.Contains(course.Code));
            foreach (var course in ReferenceCourse.InOrder(here))
            {
                string id = $"sidebar-{course.Code}";
                if (!existingCourses.TryGetValue(id, out var row))
                    row = new SidebarRow
                    {
                        // The code a teacher reads; the folder is in the tooltip,
                        // the one place it is the fact.
                        Title = ReferenceCourse.ShownCode(course),
                        // A fuller name for a screen reader (#426): the shown
                        // code alone is the live course's name too.
                        SpokenName = ReferenceCourse.SpokenRowName(ReferenceCourse.ShownCode(course),
                            SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, Today)),
                        Glyph = LibraryGlyph,
                        Tooltip = course.Code,
                        IsExpanded = Workspace.IsCourseExpanded(course.Code),
                        Selection = new SidebarSelection.CourseItem(course.Code),
                        AutomationId = id,
                    };
                row.Menu = ReferenceCourseMenu(course);
                ReconcileSections(row, course);
                row.WorkUnderWay = SectionsWork(row);
                desiredCourses.Add(row);
            }
            ApplyDesiredOrder(groupRow.Children, desiredCourses);
            desiredGroups.Add(groupRow);
        }
        ApplyDesiredOrder(_referenceGroup.Children, desiredGroups);
    }

    // ---- What a reference course's menus offer -----------------------------

    /// <summary>
    /// <c>interface.whatIsOffered</c> and nothing else: Obsidian (with the calm
    /// note first), Set School Year…, Move to Group, Back Up Now, the folder items, and Remove
    /// Course… last (#491 item 6; removing the whole course stays — its step lifts
    /// the locks once the folder is out, <c>CourseArchiver.ArchiveAndRemoveCourse</c>). No
    /// Rename, Add Section, Keep a Copy or Revise — not greyed, not drawn.
    /// </summary>
    private MenuFlyout ReferenceCourseMenu(Course course)
    {
        var row = new SidebarSelection.CourseItem(course.Code);
        var menu = new MenuFlyout();
        var obsidian = ObsidianItem(course, null, row);
        menu.Items.Add(obsidian);
        ObsidianNeedsTheFolder(menu, obsidian);
        menu.Items.Add(new MenuFlyoutSeparator());
        var setSchoolYear = MenuItem(ReferenceCourse.SetSchoolYearMenuItem, Glyphs.Clock, Selecting(row, () => _ = SetSchoolYear(course)));
        menu.Items.Add(setSchoolYear);
        var moveTo = MoveToGroupItem(course, row);
        menu.Items.Add(moveTo);
        ReadsAgainWhileOpen(menu, () => moveTo.IsEnabled = TheFoldersDriveIsThere && ShelfNow().Refusal is null);
        // Copy a Page only READS this course (#247): offered on every row.
        var ruled = new List<RuledItem>();
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.CopyAPage,
            MenuItem(CopyPageWording.Templates["menuItem"], Glyphs.Copy, Selecting(row, () => _ = OpenCopyAPage(course)))));
        menu.Items.Add(Ruled(ruled, SubjectMenuRules.Item.BackUpNow,
            MenuItem("Back Up Now", RestoreGlyph, SelectingWithoutAsking(row, () => _ = BackUpCourse(course)))));
        ReadsTheRuleWhileOpen(menu, row, ruled);
        menu.Items.Add(new MenuFlyoutSeparator());
        var show = MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(course.DirectoryPath)));
        var terminal = MenuItem("Open in Terminal", TerminalGlyph, Selecting(row, () => FolderActions.OpenTerminal(course.DirectoryPath)));
        menu.Items.Add(show);
        menu.Items.Add(terminal);
        NeedOnlyTheFolder(menu, setSchoolYear, show, terminal);
        AddRemoval(menu, row, SubjectMenuRules.Item.RemoveCourse, "Remove Course");
        return menu;
    }

    /// <summary>
    /// A reference course's SECTION: no assistant, no Schedule Deploy… and no
    /// Remove Scheduled Deploy — the row and the menu bar agree with
    /// <c>subjectMenus</c>, which leaves cancelScheduledDeploy out for a
    /// course kept for reference (#527).
    /// </summary>
    /// <remarks>
    /// <para>No Cancel is needed because there is nothing left for one to
    /// stop. Every read of the working folder turns off any deploy a reference
    /// course still has (<see cref="ReferenceCourseUpkeep.BringUpToDate"/>,
    /// since #241; <c>scheduledDeployCancellation</c>, "a course kept for
    /// reference is met when the working folder is read"), writing
    /// <c>scheduled deploy turned off</c>. The app refuses to SET one on such a
    /// course (<c>ScheduledDeploy.Problem</c>), and a run that fires anyway
    /// refuses itself (<c>keptForReference</c>). That is the mac's arrangement
    /// (<c>ScheduledDeployCleanup</c>): its row has no Cancel either.</para>
    ///
    /// <para>Until #527 this row kept Remove Scheduled Deploy (then titled Cancel), written when
    /// Windows did not yet turn such a schedule off by itself. Since then the
    /// item could only find a task the last read had not removed: one whose
    /// cancel failed (retried on the next read), or one made outside Plantoir
    /// since that read (which the next read removes, and which refuses itself
    /// if it fires first). documentation/12-windows-app.md → "Menus, the
    /// Section menu's functions and #475 on Windows".</para>
    /// </remarks>
    private MenuFlyout ReferenceSectionMenu(Course course, int number)
    {
        string sectionDir = course.SectionDirectory(number);
        var row = new SidebarSelection.SectionItem(course.Code, number);
        var menu = new MenuFlyout();
        var obsidian = ObsidianItem(course, number, row);
        menu.Items.Add(obsidian);
        ObsidianNeedsTheFolder(menu, obsidian);
        menu.Items.Add(new MenuFlyoutSeparator());
        var show = MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(sectionDir)));
        var terminal = MenuItem("Open in Terminal", TerminalGlyph, Selecting(row, () => FolderActions.OpenTerminal(sectionDir)));
        menu.Items.Add(show);
        menu.Items.Add(terminal);
        NeedOnlyTheFolder(menu, show, terminal);
        // No Remove Section, deliberately: interface.whatIsWithheld lists
        // "Remove Section N (removing the whole course stays)", and the mac's
        // row offering it was a bug #457 fixed. The course's row removes it all.
        return menu;
    }

    // ---- The calm note, before Obsidian opens, once per course ----------------

    private static string NotesShownFile => AppDataRoot.Combine("reference-notes-shown.txt");

    private static bool NoteWasShown(Course course)
    {
        try { return File.Exists(NotesShownFile) && File.ReadAllLines(NotesShownFile).Contains(course.DirectoryPath, StringComparer.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static void RememberNoteShown(Course course)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(NotesShownFile)!);
            File.AppendAllLines(NotesShownFile, new[] { course.DirectoryPath });
        }
        catch { /* shown again next time: harmless */ }
    }

    /// <summary>
    /// In FRONT of the teacher, the first time only: what the pages are, said
    /// calmly. <c>obsidianOpensThemForReading</c> is NOT said on Windows yet:
    /// it is a measurement of Obsidian for Mac (<c>frozen.inObsidian</c>), and
    /// what Obsidian for Windows shows on a page it cannot save has not been
    /// measured here (bundle-6 plan §6.7; a question for Russell).
    /// </summary>
    /// <remarks>#681: a SECTION press carries <paramref name="answer"/>, the page
    /// its preview shows, and opens that file once the note is answered; its
    /// trail line is written first, as the mac's route notes before lockAgain.
    /// <paramref name="report"/> says what the press came to as soon as it is
    /// known (#690): waiting while the note is up, opened once Obsidian is handed
    /// something; a throw before that is reported by the caller's
    /// <c>Finishing</c> as <c>DidNotOpen</c>, never as opened.</remarks>
    private async Task OpenReferenceInObsidian(Course course, string revealFolder, PreviewedPageSource.Answer? answer = null,
                                               int? section = null, TaskCompletionSource<OpenInObsidianPress>? report = null)
    {
        // A second press while this course's note is up (#690) opens nothing
        // - the first press opens Obsidian once the note is answered - so it
        // is told it waits, and writes no trail line: one line per press that
        // opens something, as ObsidianOpenRoute's guard does for a section.
        if (ObsidianFigureAddOnsThisRun.Asking.Contains(course.DirectoryPath))
        {
            report?.TrySetResult(new OpenInObsidianPress.WaitingForAnAnswer());
            return;
        }
        if (answer is not null && section is int number) PreviewedPageSource.NoteThePress(answer, course.Code, number);

        // Lock the pages again FIRST, on every route (#491 item 4; the mac's
        // OpenInObsidianRoute does lockAgain before anything): a page unlocked
        // since the folder was last read — by hand, by a sync client, by a
        // restore — must not open in Obsidian as editable. Off the UI thread:
        // a large course is thousands of access-rule reads.
        try
        {
            var outcome = await Task.Run(() => ReferenceLock.EnsureLocked(course));
            if (!outcome.IsQuiet)
                ActivityTrail.Note(ActivityTrail.Event.ReferenceCoursePagesLockedAgain,
                    ReferenceCourseUpkeep.TrailLine(outcome, ReferenceCourse.ShownCode(course)));
        }
        catch (Exception error)
        {
            // The pages may already be locked; opening is still the teacher's call.
            App.LogDiagnostic($"Open in Obsidian: locking {course.Code} again failed: {error.Message}");
        }

        if (!NoteWasShown(course))
        {
            var note = new ContentDialog
            {
                Title = "About this course’s pages",
                Content = new TextBlock { Text = ReferenceCourse.PagesAreLocked, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = "Open in Obsidian",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
            };
            note.SetValue(Microsoft.UI.Xaml.Automation.AutomationProperties.AutomationIdProperty, "referenceCalmNote");
            report?.TrySetResult(new OpenInObsidianPress.WaitingForAnAnswer());
            // While the note is up the course is "asking" (#690), so the
            // assistant's press waiting for this dialog to close is not run
            // again after it: this press opens Obsidian once it is answered.
            ObsidianFigureAddOnsThisRun.Asking.Add(course.DirectoryPath);
            ContentDialogResult? chosen;
            try { chosen = await ShowDialogSafelyAsync(note); }
            finally { ObsidianFigureAddOnsThisRun.Asking.Remove(course.DirectoryPath); }
            if (chosen != ContentDialogResult.Primary) return;
            RememberNoteShown(course);
        }
        // Through the closing question (#1003, the mac's #995): a course a
        // running Obsidian has never seen is added only once the teacher
        // agrees to close it. The route says what the press came to.
        await ObsidianRoute().OpenWithoutTheScanAsync(course, revealFolder, (answer as PreviewedPageSource.Page)?.File, answer, report);
    }

    // ---- Picking a school year -------------------------------------------------

    /// <summary>The years offered today, newest first, then no school year, by the name of the group such a course lands in: always last.</summary>
    internal static ComboBox YearPicker(int? selected, string noYearTitle)
    {
        var picker = new ComboBox { Header = "School year", MinWidth = 220 };
        foreach (int year in SchoolYear.Offered(Today))
            picker.Items.Add(new ComboBoxItem { Content = SchoolYear.Label(year), Tag = year });
        picker.Items.Add(new ComboBoxItem { Content = noYearTitle, Tag = null });
        picker.SelectedIndex = selected is int wanted && SchoolYear.Offered(Today).Contains(wanted)
            ? SchoolYear.Offered(Today).ToList().IndexOf(wanted)
            : picker.Items.Count - 1;
        return picker;
    }

    private static int? ChosenYear(ComboBox picker) => (picker.SelectedItem as ComboBoxItem)?.Tag as int?;

    public async Task SetSchoolYear(Course course)
    {
        string? askedIn = Workspace.WorkspacePath;
        string shown = ReferenceCourse.ShownCode(course);
        int? before = SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, Today);
        var picker = YearPicker(before, ShelfNow().Arrangement.NoYearTitle);
        var warning = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);
        var dialog = new ContentDialog
        {
            Title = $"Which school year was {shown} taught in?",
            Content = new StackPanel { Spacing = 8, Children = { picker, StatusColour.WithItsMark(warning) } },
            PrimaryButtonText = "Set School Year",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(dialog, DialogHelpPages.SchoolYear);
        void Validate()
        {
            string? trouble = ReferenceGroupActions.YearTrouble(course, ChosenYear(picker), Workspace.Courses, ShelfNow().Arrangement, Today);
            warning.Text = trouble ?? "";
            warning.Visibility = trouble is null ? Visibility.Collapsed : Visibility.Visible;
            DialogButtons.EnablePrimary(dialog, trouble is null);
        }
        picker.SelectionChanged += (_, _) => Validate();
        Validate();
        if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        switch (ReferenceCourseUpkeep.SetSchoolYearJudged(course, ChosenYear(picker), Workspace.Courses, Today))
        {
            case SettingWriteResult.Refused refused:
                await ShowError(AlertTitles.SchoolYearNotChanged, refused.Sentence);
                return;
            case SettingWriteResult.CouldNotFinish couldNotFinish:
                // Stopped part way and not finished (#899 W8c-1b): the one
                // alert, once the year dialog above has closed.
                SettingPutBackAnswer answer = await SettingPutBackAlert.AskAsync(couldNotFinish.Offer, ShowDialogSafelyAsync);
                if (SettingPutBack.AnswerForTheSchoolYear(answer, couldNotFinish.Offer, course) is { } stillNot)
                    await ShowError(AlertTitles.SchoolYearNotChanged, stillNot);
                break;
        }
        Workspace.Reload();
        _window.ApplyState();
    }

    // ---- A name that is taken: Keep Both, Stop or Replace (#1002) ------------------

    /// <summary>What a replace asks of the world outside it. Obsidian's list is read each time it is asked, as Open in Obsidian reads it.</summary>
    internal static ReferenceReplacer.World ReplaceWorld()
    {
        var obsidian = new ObsidianWorld(show: null);
        return ReferenceReplacer.World.OfThisPc(obsidian.IsRunning, obsidian.RegistryText);
    }

    /// <summary>The shelf when a door's button is pressed: the courses on disk then, not the ones this window last listed.</summary>
    internal static Task<List<ReferenceCourse.Shelved>> ShelfAtThePress(string coursesDirectory)
    {
        DateOnly today = Today;
        return Task.Run(() => ReferenceReplacer.ShelvedOnDisk(coursesDirectory, today));
    }

    /// <summary>
    /// The question the three doors onto the shelf ask when their own button
    /// is pressed. The dialog that asked has closed (WinUI shows one at a
    /// time) and comes back when the answer is null: Stop, Escape, or a
    /// question that could not be shown.
    /// </summary>
    private async Task<ReferenceReplacer.Answer?> AskAboutTheTakenName(ReferenceReplacer.NameIsTaken taken)
    {
        await TheSlotIsFree();
        var question = FactsQuestionDialog.Make(taken.Question, "replaceReferenceCourse");
        DialogHelp.Give(question, DialogHelpPages.ReplaceReferenceCourse);
        return await ShowDialogSafelyAsync(question) switch
        {
            ContentDialogResult.Primary => new ReferenceReplacer.Answer.Replace(taken.FolderName, taken.Folder),
            ContentDialogResult.Secondary => new ReferenceReplacer.Answer.KeepBoth(),
            _ => null,
        };
    }

    // ---- Keep a Copy for Reference… -----------------------------------------------

    private async Task KeepACopy(Course course)
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        string shown = ReferenceCourse.ShownCode(course);
        var picker = YearPicker(SchoolYear.StartingYear(Today), ShelfNow().Arrangement.NoYearTitle);
        var nameBox = new TextBox { Header = "Folder name" };
        var nameEntry = new RefusedEntry(nameBox, "keepACopyNameProblem");
        var warning = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);
        var addOns = ObsidianAddOns.FoundIn(course.DirectoryPath);
        var notes = new StackPanel { Spacing = 8 };
        if (!addOns.IsEmpty)
            notes.Children.Add(new TextBlock { Text = ReferenceCourse.KeepACopyLeavesAddOnsBehind(shown), TextWrapping = TextWrapping.Wrap });
        notes.Children.Add(new TextBlock { Text = ReferenceCourse.NeverDeployed(shown) + " " + ReferenceCourse.PagesAreLocked, TextWrapping = TextWrapping.Wrap });

        bool nameEdited = false, settingName = false;
        var dialog = new ContentDialog
        {
            Title = $"Keep a copy of {shown} for reference",
            // What the copy IS goes under the title (#491 item 3); what it
            // leaves behind and why it cannot be deployed stay below the form.
            Content = new StackPanel
            {
                Spacing = 10,
                Children = { FormBuilders.DialogExplanation(ReferenceCourse.CopyIsASnapshot(shown)), picker, nameEntry, StatusColour.WithItsMark(warning), notes },
            },
            PrimaryButtonText = "Keep a Copy",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(dialog, DialogHelpPages.KeepForReference);
        void Propose()
        {
            if (nameEdited) return;
            settingName = true;
            nameBox.Text = ReferenceCourse.ProposedFolderName(shown, ChosenYear(picker), Workspace.Courses.Select(c => c.Code));
            settingName = false;
        }
        void Validate()
        {
            // The sheet's own refusals grey the button with a sentence; a
            // disabled button is not a press, so it writes nothing (#287).
            string name = CourseCodeValidator.Normalize(nameBox.Text);
            string? refused = name.Length == 0 ? null : CourseCodeValidator.Problem(name, Workspace.Courses.Select(c => c.Code));
            nameEntry.Show(refused);
            DialogButtons.EnablePrimary(dialog, refused is null && name.Length > 0);
        }
        // Why the course already there was not replaced. Keep a Copy stays
        // live: pressing it asks again.
        void SayWhyItWasNotReplaced(string? sentence)
        {
            warning.Text = sentence ?? "";
            warning.Visibility = sentence is null ? Visibility.Collapsed : Visibility.Visible;
        }
        AutomationProperties.SetAutomationId(warning, "keepACopyProblem");
        picker.SelectionChanged += (_, _) => { SayWhyItWasNotReplaced(null); Propose(); Validate(); };
        nameBox.TextChanged += (_, _) => { if (!settingName) nameEdited = true; Validate(); };
        Propose();
        Validate();
        string coursesDirectory = Workspace.CoursesDirectory();
        ReferenceReplacer.World world = ReplaceWorld();
        while (true)
        {
            await TheSlotIsFree();   // again when the question has just closed
            if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return;
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            SayWhyItWasNotReplaced(null);

            ReferenceReplacer.Answer? answer = null;
            async Task<ReferenceCourse.TakenName?> InTheWayNow() =>
                ReferenceCourse.NameTaken(shown, ReferenceShelf.Place.ForYear(ChosenYear(picker)), await ShelfAtThePress(coursesDirectory));
            var taken = await InTheWayNow();
            var question = taken is null ? null : await Task.Run(() => ReferenceReplacer.QuestionAbout(taken, coursesDirectory));
            if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
            if (question is not null)
            {
                answer = await AskAboutTheTakenName(question);
                if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
                if (answer is null) continue;   // Stop: the dialog again, every choice kept
                if (answer is ReferenceReplacer.Answer.Replace chosen)
                {
                    // Before the copy is made, so nobody waits for one that would then be refused.
                    var inTheWayNow = await InTheWayNow();
                    string? refused = await Task.Run(() => ReferenceReplacer.RefusalAtThePress(shown, chosen, inTheWayNow, coursesDirectory, world));
                    if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
                    if (refused is not null) { SayWhyItWasNotReplaced(refused); continue; }
                }
            }
            // The name proposed, not one the teacher typed, is proposed again from the folders that are there now.
            string folderName = CourseCodeValidator.Normalize(nameBox.Text);
            if (folderName == ReferenceCourse.ProposedFolderName(shown, ChosenYear(picker), Workspace.Courses.Select(c => c.Code)))
                folderName = ReferenceCourse.ProposedFolderName(shown, ChosenYear(picker), ReferenceReplacer.FolderNamesOnDisk(coursesDirectory));
            string? notReplaced = await MakeTheCopy(course, folderName, ChosenYear(picker), answer, world, askedIn);
            if (notReplaced is null || TheFolderMovedUnderThisConfirmation(askedIn)) return;
            SayWhyItWasNotReplaced(notReplaced);
        }
    }

    /// <summary>
    /// The copy, with its bar, then the new course selected on the shelf.
    /// Returns why the course already there was not replaced, for the dialog
    /// to say; a copy that failed any other way is said here.
    /// </summary>
    private async Task<string?> MakeTheCopy(Course course, string folderName, int? year, ReferenceReplacer.Answer? answer,
        ReferenceReplacer.World world, string askedIn)
    {
        string shown = ReferenceCourse.ShownCode(course);
        var working = WorkingDialog($"Copying {shown}…");
        var showing = ShowDialogSafelyAsync(working.Dialog);
        string? failure = null;
        // Made HERE, on the interface's thread, never inside Task.Run: a
        // Progress<T> reports on the context it was CREATED on, and one made on
        // a pool thread set the bar's Maximum from that thread —
        // RPC_E_WRONG_THREAD, and the whole app closed the moment the first
        // progress arrived (found by ReferenceCourseUiTests, bundle 11).
        var progress = new Progress<ReferenceTreeCopier.Progress>(p => working.Report(p.Copied, p.Total));
        string coursesDirectory = Workspace.CoursesDirectory();
        var shelf = await ShelfAtThePress(coursesDirectory);
        int? copyNumber = answer is ReferenceReplacer.Answer.KeepBoth
            ? ReferenceCourse.CopyNumberForAnArrival(shown, year, shelf) : null;
        ReferenceCopier.Made? made = null;
        try
        {
            made = await Task.Run(() => answer is ReferenceReplacer.Answer.Replace replace
                ? ReferenceCopier.KeepACopyReplacing(course, replace, year, coursesDirectory, shelf, world, progress)
                : ReferenceCopier.KeepACopy(course, folderName, year, coursesDirectory, progress, copyNumber: copyNumber));
        }
        catch (ReferenceCopier.NotMade notMade) { failure = notMade.Message; }
        finally { working.Dialog.Hide(); await showing; }

        if (TheFolderMovedUnderThisConfirmation(askedIn))
        {
            // The window is on another folder now, so the dialog does not come back to say it.
            if (failure is not null) await ShowError(AlertTitles.NoCopyMade, failure);
            return null;
        }
        Workspace.Reload();
        _window.ApplyState();
        if (made is not null) Workspace.Selection = new SidebarSelection.CourseItem(made.FolderName);
        if (failure is null) return null;
        if (answer is ReferenceReplacer.Answer.Replace) return failure;
        await ShowError(AlertTitles.NoCopyMade, failure);
        return null;
    }

    /// <summary>A dialog with a bar measured in BYTES (or moving with nothing measured), closed by its owner. No line names a size (785b-7).</summary>
    private static (ContentDialog Dialog, Action<long, long> Report) WorkingDialog(string title, string? stopText = null, Action? stop = null, bool measured = true, string? reading = null)
    {
        var bar = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, MinWidth = 320, IsIndeterminate = !measured };
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new StackPanel { Spacing = 8, Children = { bar } },
        };
        if (reading is not null) ((StackPanel)dialog.Content).Children.Insert(0, new TextBlock { Text = reading, TextWrapping = TextWrapping.Wrap });
        if (stopText is not null && stop is not null)
        {
            dialog.CloseButtonText = stopText;
            dialog.CloseButtonClick += (_, args) => { args.Cancel = true; stop(); };
        }
        return (dialog, (copied, total) =>
        {
            bar.Maximum = Math.Max(1, total);
            bar.Value = copied;
        });
    }

    // ---- Import Courses for Reference… -------------------------------------------

    public async Task OpenImportForReference()
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        // A Windows picker chooses folders or files, never both, so which is
        // asked first (Russell, 2026-11-13).
        var question = new ContentDialog
        {
            Title = ReferenceImport.Title,
            Content = new TextBlock { Text = ReferenceImport.ChooserMessage, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = ReferenceImport.ChooseAFolder,
            SecondaryButtonText = ReferenceImport.ChooseABackupOrArchive,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(question, DialogHelpPages.ImportForReference);
        ContentDialogResult? which = await ShowDialogSafelyAsync(question);
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
        string? chosen = which switch
        {
            ContentDialogResult.Primary => await PickAFolderToImport(),
            ContentDialogResult.Secondary => await PickAZipToImport(),
            _ => null,
        };
        if (chosen is null || TheFolderMovedUnderThisConfirmation(askedIn)) return;
        if (which == ContentDialogResult.Secondary) await ImportFromAZip(chosen);
        else await ImportFrom(chosen, sourceName: Path.GetFileName(Path.TrimEndingDirectorySeparator(chosen)));
    }

    private async Task<string?> PickAFolderToImport()
    {
        var picker = new Windows.Storage.Pickers.FolderPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(_window));
        picker.FileTypeFilter.Add("*");
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    private async Task<string?> PickAZipToImport()
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(_window));
        picker.FileTypeFilter.Add(".zip");
        return (await picker.PickSingleFileAsync())?.Path;
    }

    /// <summary>
    /// The import from a backup or archive zip (#823): opened into a folder of
    /// its own outside the working folder, read as the one course folder in it,
    /// and that folder removed once the import has ended, however it ended.
    /// Import for Reference… on a backup or archive row comes straight here.
    /// </summary>
    private async Task ImportFromAZip(string zipPath)
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        string coursesDirectory = Workspace.CoursesDirectory();
        // Cancel, Escape and the window's closing all stop it the same way.
        using var stop = new CancellationTokenSource();
        _zipImport = stop;
        var working = WorkingDialog(ReferenceImport.Title, "Cancel", stop.Cancel, measured: false, reading: BackupItem.NameAsShown(Path.GetFileName(zipPath)));
        var showing = ShowDialogSafelyAsync(working.Dialog);
        ReferenceZipSource.Outcome opened;
        try { opened = await ReferenceZipSource.OpenHeld(zipPath, coursesDirectory, stop: stop.Token); }
        catch { _zipImport = null; throw; }
        finally { working.Dialog.Hide(); await showing; }
        try
        {
            _openedZip = opened.OpenedInto;
            if (opened.WasStopped || stop.IsCancellationRequested || TheFolderMovedUnderThisConfirmation(askedIn)) return;
            if (opened.CourseFolder is { } course) await ImportFrom(course, sourceName: Path.GetFileName(zipPath), openedZip: opened.OpenedInto, closing: stop.Token);
            else await ShowError(ReferenceImport.Title, opened.Refusal ?? ReferenceImport.ZipCouldNotBeOpened(Path.GetFileName(zipPath)));
        }
        finally
        {
            _zipImport = null;
            _openedZip = null;
            await Task.Run(() => ReferenceZipSource.Remove(opened.OpenedInto));
        }
    }

    /// <summary>What this window's import from a zip is stopped by, while one is up.</summary>
    private CancellationTokenSource? _zipImport;

    /// <summary>The folder that zip was opened into, while the sheet is up.</summary>
    private string? _openedZip;

    /// <summary>Whether courses are being copied out of that folder now; the copy then removes it as it ends.</summary>
    private bool _zipIsBeingCopied;

    /// <summary>
    /// The window closes with an import from a zip up (#823): it is stopped,
    /// and what was unpacked is removed here, before the process can end, not
    /// after a dialog that will never answer. While the zip is still being
    /// unpacked or copied that work removes it as it stops; whatever a quit
    /// cuts short goes at the next start (<see cref="ReferenceZipSource.SweepLeftovers"/>).
    /// </summary>
    internal void LetGoOfTheZipAsTheWindowCloses()
    {
        _zipImport?.Cancel();
        if (!_zipIsBeingCopied) ReferenceZipSource.Remove(_openedZip);
    }

    /// <summary>A note in the smaller size and the quiet grey: the mac's callout, in Windows' own type ramp.</summary>
    private static TextBlock SmallNote(string words) => StatusColour.WearQuietly(new TextBlock
    {
        Text = words,
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        TextWrapping = TextWrapping.Wrap,
    });

    /// <summary>The sheet for the courses in <paramref name="chosen"/>, then the import. <paramref name="sourceName"/> is what the trail says they came from.</summary>
    private async Task ImportFrom(string chosen, string sourceName, string? openedZip = null, CancellationToken closing = default)
    {
        string? askedIn = Workspace.WorkspacePath;
        if (askedIn is null) return;
        var (source, refusal) = await Task.Run(() => ReferenceImport.Resolve(chosen, askedIn, Today));
        if (source is null)
        {
            await ShowError(ReferenceImport.Title, refusal ?? ReferenceImport.NoCoursesThere(sourceName));
            return;
        }

        var rows = new List<(CheckBox Tick, ComboBox Year, TextBlock Trouble, ReferenceImport.FoundCourse Course)>();
        // Laid out as the mac's sheet is, row by row (ruling 284.2).
        var list = new StackPanel { Spacing = 12, Margin = new Thickness(0, 0, 12, 0) };   // clear of the scroll bar
        var importDialog = new ContentDialog
        {
            Title = ReferenceImport.Title,
            PrimaryButtonText = ReferenceImport.ImportButton,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        DialogHelp.Give(importDialog, DialogHelpPages.ImportForReference);
        // What Import waits for: grey with no mark (ruling 284.1).
        var tickSomething = new TextBlock { TextWrapping = TextWrapping.Wrap };
        StatusColour.SayWhyItWaits(tickSomething, ReferenceImport.TickSomething);
        AutomationProperties.SetAutomationId(tickSomething, "importProblem");
        // A sheet holding ONE course says nothing of a course of its name on
        // the shelf: Import asks about it (#1002). Why that one was not
        // replaced is said beside the row, and Import stays live.
        bool holdsOneCourse = source.Courses.Count == 1;
        string? notReplaced = null;
        void Validate()
        {
            var shelf = ReferenceCourse.Shelf(Workspace.Courses, Today, ShelfNow().Arrangement);
            var ticked = new List<(string Code, int? Year, string Folder)>();
            bool anyCanCome = false;
            foreach (var (tick, year, trouble, course) in rows)
            {
                year.IsEnabled = tick.IsChecked == true;
                string? problem = course.Problem;
                if (problem is null && tick.IsChecked == true)
                {
                    string code = CourseCodeValidator.Normalize(course.CourseCode);
                    problem = (holdsOneCourse ? null : ReferenceCourse.ShelfTrouble(code, ChosenYear(year), shelf))
                              ?? ticked.Where(t => t.Code == code && t.Year == ChosenYear(year))
                                  .Select(t => ReferenceImport.AlsoTickedForThatYear(t.Folder, code)).FirstOrDefault();
                    if (problem is null) { problem = notReplaced; anyCanCome = true; ticked.Add((code, ChosenYear(year), course.FolderName)); }
                }
                // Marked BESIDE ITS OWN ROW; the others can still come across.
                trouble.Text = problem ?? "";
                trouble.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
            }
            tickSomething.Visibility = anyCanCome ? Visibility.Collapsed : Visibility.Visible;
            DialogButtons.EnablePrimary(importDialog, anyCanCome);
        }
        foreach (var course in source.Courses)
        {
            // One tick box for everything said of the course, its year at the right.
            var words = new StackPanel { Spacing = 2 };
            var tick = new CheckBox
            {
                Content = words,
                IsChecked = source.TickedWhenOpened.Contains(course.FolderName),
                IsEnabled = course.Problem is null,
            };
            var year = YearPicker(course.SuggestedSchoolYear, ShelfNow().Arrangement.NoYearTitle);
            year.Header = null;   // the mac's has no label on screen either; a screen reader hears it
            year.MinWidth = 120;
            year.MaxWidth = 180;
            year.VerticalAlignment = VerticalAlignment.Top;
            AutomationProperties.SetName(year, "School year");
            var trouble = StatusColour.Wear(new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }, StatusKind.Blocking);
            words.Children.Add(new TextBlock { Text = course.CodeShown, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (course.NameUnderItsCode is { } name) words.Children.Add(StatusColour.WearQuietly(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap }));
            words.Children.Add(SmallNote(ReferenceImport.CourseSectionsAndPages(course.SectionNumbers.Count, course.PageCount)));
            words.Children.Add(StatusColour.WithItsMark(trouble));
            AutomationProperties.SetName(tick, course.ListedAs);
            AutomationProperties.SetAutomationId(tick, "importTick-" + course.FolderName);
            AutomationProperties.SetAutomationId(year, "importYear-" + course.FolderName);
            trouble.Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"];   // the size of the counts above it
            AutomationProperties.SetAutomationId(trouble, "importTrouble-" + course.FolderName);
            tick.Checked += (_, _) => { notReplaced = null; Validate(); };
            tick.Unchecked += (_, _) => { notReplaced = null; Validate(); };
            year.SelectionChanged += (_, _) => { notReplaced = null; Validate(); };
            rows.Add((tick, year, trouble, course));
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(year, 1);
            row.Children.Add(tick);
            row.Children.Add(year);
            list.Children.Add(row);
        }
        var body = new StackPanel { Spacing = 16 };
        body.Children.Add(StatusColour.WearQuietly(new TextBlock { Text = ReferenceImport.Explanation, TextWrapping = TextWrapping.Wrap }));
        var listScroller = new ScrollViewer { Content = list };
        body.Children.Add(listScroller);
        body.Children.Add(SmallNote(ReferenceImport.BuiltWebsitesAreNotCopied));
        if (source.Courses.Any(c => !c.AddOns.IsEmpty)) body.Children.Add(SmallNote(ReferenceImport.AddOnsAreLeftBehind));
        body.Children.Add(SmallNote(ReferenceCourse.PagesAreLocked));
        body.Children.Add(tickSomething);
        // Last, as on the mac, so the list gives way before it: a ContentDialog
        // cuts off what does not fit. It scrolls whole only when the list has
        // given all it can.
        importDialog.Content = new ScrollViewer { Content = body };
        DialogScroller.KeepTheRestOnScreen(importDialog, body, listScroller, mostTall: () => 260);
        Validate();
        string coursesDirectory = Workspace.CoursesDirectory();
        ReferenceReplacer.World world = ReplaceWorld();
        List<ReferenceImport.Outcome> outcomes;
        while (true)
        {
            ReferenceReplacer.Answer? answer;
            while (true)
            {
                answer = null;
                await TheSlotIsFree();   // again when the question has just closed
                if (await ShowDialogSafelyAsync(importDialog) != ContentDialogResult.Primary) return;
                if (TheFolderMovedUnderThisConfirmation(askedIn)) return;
                notReplaced = null;
                Validate();
                if (!holdsOneCourse) break;   // a row of several keeps the shelf rule's sentence, and is never asked about
                var only = rows[0];
                async Task<ReferenceCourse.TakenName?> InTheWayNow() => ReferenceCourse.NameTaken(only.Course.CourseCode,
                    ReferenceShelf.Place.ForYear(ChosenYear(only.Year)), await ShelfAtThePress(coursesDirectory), rows.Count);
                var taken = await InTheWayNow();
                if (closing.IsCancellationRequested || TheFolderMovedUnderThisConfirmation(askedIn)) return;
                if (taken is null) break;
                var question = await Task.Run(() => ReferenceReplacer.QuestionAbout(taken, coursesDirectory));
                if (closing.IsCancellationRequested || TheFolderMovedUnderThisConfirmation(askedIn)) return;
                if (question is null) break;
                answer = await AskAboutTheTakenName(question);
                if (closing.IsCancellationRequested || TheFolderMovedUnderThisConfirmation(askedIn)) return;
                if (answer is null) continue;   // Stop: the dialog again, every choice kept
                if (answer is not ReferenceReplacer.Answer.Replace replace) break;
                // Before the import starts, so nobody waits for one that would then be refused.
                var inTheWayNow = await InTheWayNow();
                notReplaced = await Task.Run(() => ReferenceReplacer.RefusalAtThePress(CourseCodeValidator.Normalize(only.Course.CourseCode), replace, inTheWayNow, coursesDirectory, world));
                if (closing.IsCancellationRequested || TheFolderMovedUnderThisConfirmation(askedIn)) return;
                if (notReplaced is null) break;
                Validate();
            }

            var requests = rows.Where(r => r.Tick.IsChecked == true && r.Course.Problem is null)
                .Select(r => new ReferenceImport.Request(r.Course, ChosenYear(r.Year), answer)).ToList();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(closing);
            var working = WorkingDialog(ReferenceImport.Copying(CourseCodeValidator.Normalize(requests[0].Course.CourseCode)), "Stop", stop.Cancel);
            var showing = ShowDialogSafelyAsync(working.Dialog);
            // On the interface's thread, for the reason KeepACopy's says: a
            // Progress<T> made inside Task.Run reports on a pool thread.
            var progress = new Progress<ReferenceImport.Progress>(p =>
            {
                working.Dialog.Title = ReferenceImport.Copying(p.Course);
                working.Report(p.Copied, p.Total);
            });
            var existingCodes = ReferenceReplacer.FolderNamesOnDisk(coursesDirectory);
            var shelf = await ShelfAtThePress(coursesDirectory);
            try
            {
                _zipIsBeingCopied = openedZip is not null;
                outcomes = await Task.Run(() =>
                {
                    try { return ReferenceImport.ImportCourses(requests, coursesDirectory, existingCodes, shelf, sourceName, progress, stop.Token, world); }
                    finally { if (closing.IsCancellationRequested) ReferenceZipSource.Remove(openedZip); }
                });
            }
            finally { _zipIsBeingCopied = false; working.Dialog.Hide(); await showing; }

            Workspace.Reload();
            _window.ApplyState();

            // A Replace the disk had no room for has a message of its own, in
            // place of the done screen (whenTheDiskFills.withReplace, ruling
            // 221.11). After OK the import is there again, every choice kept
            // (ruling 223.18), and Import starts as if pressed for the first
            // time. Only a sheet of one course is ever answered Replace, so
            // nothing that did come across can be ticked in it.
            if (outcomes.FirstOrDefault(outcome => outcome.TheDiskFilledForAReplace) is not { } full) break;
            await ShowError(ReferenceImport.DiskIsFullTitle(full.Course), ReferenceImport.DiskIsFullMessage(full.Course));
            if (closing.IsCancellationRequested || TheFolderMovedUnderThisConfirmation(askedIn)) return;
            Validate();
        }

        // The done screen: one line per course, in the same scroll region as
        // the rest, with the sentence that says where they are outside it.
        var lines = new StackPanel { Spacing = 6 };
        foreach (var outcome in outcomes)
        {
            string text = outcome.Made is { } made
                ? ReferenceImport.Imported(made.ShownCode, made.SchoolYear, made.SectionCount)
                : outcome.WasStopped ? ReferenceImport.Stopped
                : ReferenceImport.CouldNotImport(outcome.Course, outcome.NotImportedBecause ?? "");
            lines.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        }
        var said = new StackPanel { Spacing = 10, Children = { new ScrollViewer { Content = lines, MaxHeight = 320 } } };
        foreach (var outcome in outcomes)
        {
            if (outcome.Replaced is not { } replaced) continue;
            var note = new TextBlock { Text = ReferenceReplaceWording.ReplacedNote(replaced.ShownCode, replaced.Group, replaced.FolderName), TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(note, "importReplacedNote");
            said.Children.Add(note);
        }
        said.Children.Add(new TextBlock { Text = ReferenceImport.WhereTheyAre, TextWrapping = TextWrapping.Wrap });
        var done = new ContentDialog
        {
            Title = ReferenceImport.DoneTitle,
            Content = said,
            CloseButtonText = "OK",
        };
        DialogHelp.Give(done, DialogHelpPages.ImportForReference);
        await ShowDialogSafelyAsync(done);
    }
}
