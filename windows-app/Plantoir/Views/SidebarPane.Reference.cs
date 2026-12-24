using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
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
        ReferenceShelf.Arrangement arrangement = ShelfNow().Arrangement;
        var groups = ReferenceGroupActions.GroupsToDraw(kept, arrangement, Workspace.FilterText, Today);
        if (groups.Count == 0)
        {
            if (_referenceGroup is not null) { _roots.Remove(_referenceGroup); _referenceGroup = null; }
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
            // A renamed group's row is made again: a row's title is fixed.
            var groupRow = before is not null && before.Title == group.Title ? before : new SidebarRow
            {
                Title = group.Title,
                Glyph = group.Place is ReferenceShelf.Place.Made ? Glyphs.Folder : YearGlyph,
                IsExpanded = Workspace.IsCourseExpanded(key),
                FoldKey = key,
                AutomationId = ReferenceGroupActions.RowId(group.Place),
            };
            groupRow.Menu = ReferenceGroupMenu(group);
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
        menu.Items.Add(ObsidianItem(course, null, row));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(ReferenceCourse.SetSchoolYearMenuItem, Glyphs.Clock, Selecting(row, () => _ = SetSchoolYear(course))));
        menu.Items.Add(MoveToGroupItem(course, row));
        // Copy a Page only READS this course (#247): offered on every row.
        menu.Items.Add(MenuItem(CopyPageWording.Templates["menuItem"], Glyphs.Copy, Selecting(row, () => _ = OpenCopyAPage(course))));
        menu.Items.Add(MenuItem("Back Up Now", RestoreGlyph, Selecting(row, () => _ = BackUpCourse(course))));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(course.DirectoryPath))));
        menu.Items.Add(MenuItem("Open in Terminal", TerminalGlyph, Selecting(row, () => FolderActions.OpenTerminal(course.DirectoryPath))));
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
        menu.Items.Add(ObsidianItem(course, number, row));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("Show in File Explorer", ExplorerGlyph, Selecting(row, () => FolderActions.ShowInFileExplorer(sectionDir))));
        menu.Items.Add(MenuItem("Open in Terminal", TerminalGlyph, Selecting(row, () => FolderActions.OpenTerminal(sectionDir))));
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
        var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        var dialog = new ContentDialog
        {
            Title = $"File {shown} under a school year",
            Content = new StackPanel { Spacing = 8, Children = { picker, warning } },
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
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
                await ShowError("The school year was not changed", refused.Sentence);
                return;
            case SettingWriteResult.CouldNotFinish couldNotFinish:
                // Stopped part way and not finished (#899 W8c-1b): the one
                // alert, once the year dialog above has closed.
                SettingPutBackAnswer answer = await SettingPutBackAlert.AskAsync(couldNotFinish.Offer, ShowDialogSafelyAsync);
                if (SettingPutBack.AnswerForTheSchoolYear(answer, couldNotFinish.Offer, course) is { } stillNot)
                    await ShowError("The school year was not changed", stillNot);
                break;
        }
        Workspace.Reload();
        _window.ApplyState();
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
        var warning = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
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
                Children = { FormBuilders.DialogExplanation(ReferenceCourse.CopyIsASnapshot(shown)), picker, nameEntry, warning, notes },
            },
            PrimaryButtonText = "Keep a Copy",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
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
            // The school year's, which no other name would put right, marks no box.
            string? trouble = name.Length == 0 || refused is not null ? null
                : ReferenceCourse.ShelfTrouble(shown, ChosenYear(picker), ReferenceCourse.Shelf(Workspace.Courses, Today, ShelfNow().Arrangement));
            warning.Text = trouble ?? "";
            warning.Visibility = trouble is null ? Visibility.Collapsed : Visibility.Visible;
            DialogButtons.EnablePrimary(dialog, refused is null && trouble is null && name.Length > 0);
        }
        picker.SelectionChanged += (_, _) => { Propose(); Validate(); };
        nameBox.TextChanged += (_, _) => { if (!settingName) nameEdited = true; Validate(); };
        Propose();
        Validate();
        if (await ShowDialogSafelyAsync(dialog) != ContentDialogResult.Primary) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;

        string folderName = CourseCodeValidator.Normalize(nameBox.Text);
        int? year = ChosenYear(picker);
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
        try
        {
            await Task.Run(() => ReferenceCopier.KeepACopy(course, folderName, year, coursesDirectory, progress));
        }
        catch (ReferenceCopier.NotMade notMade) { failure = notMade.Message; }
        finally { working.Dialog.Hide(); await showing; }

        Workspace.Reload();
        _window.ApplyState();
        if (failure is not null) await ShowError("No copy was made", failure);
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
        try { opened = await Task.Run(() => ReferenceZipSource.Open(zipPath, coursesDirectory, stop: stop.Token)); }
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
        var list = new StackPanel { Spacing = 10 };
        var importDialog = new ContentDialog
        {
            Title = ReferenceImport.Title,
            PrimaryButtonText = ReferenceImport.ImportButton,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        var tickSomething = new TextBlock { Text = ReferenceImport.TickSomething, TextWrapping = TextWrapping.Wrap };
        void Validate()
        {
            var shelf = ReferenceCourse.Shelf(Workspace.Courses, Today, ShelfNow().Arrangement);
            var ticked = new List<(string Code, int? Year, string Folder)>();
            bool anyCanCome = false;
            foreach (var (tick, year, trouble, course) in rows)
            {
                string? problem = course.Problem;
                if (problem is null && tick.IsChecked == true)
                {
                    string code = CourseCodeValidator.Normalize(course.CourseCode);
                    problem = ReferenceCourse.ShelfTrouble(code, ChosenYear(year), shelf)
                              ?? ticked.Where(t => t.Code == code && t.Year == ChosenYear(year))
                                  .Select(t => ReferenceImport.AlsoTickedForThatYear(t.Folder, code)).FirstOrDefault();
                    if (problem is null) { anyCanCome = true; ticked.Add((code, ChosenYear(year), course.FolderName)); }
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
            var tick = new CheckBox
            {
                Content = course.ListedAs,
                IsChecked = source.TickedWhenOpened.Contains(course.FolderName),
                IsEnabled = course.Problem is null,
            };
            var year = YearPicker(course.SuggestedSchoolYear, ShelfNow().Arrangement.NoYearTitle);
            var summary = new TextBlock { Text = ReferenceImport.CourseSectionsAndPages(course.SectionNumbers.Count, course.PageCount), Opacity = 0.75 };
            var trouble = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            tick.Checked += (_, _) => Validate();
            tick.Unchecked += (_, _) => Validate();
            year.SelectionChanged += (_, _) => Validate();
            rows.Add((tick, year, trouble, course));
            list.Children.Add(new StackPanel { Spacing = 4, Children = { tick, summary, year, trouble } });
        }
        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock { Text = ReferenceImport.Explanation, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 360 });
        body.Children.Add(tickSomething);
        body.Children.Add(new TextBlock { Text = ReferenceImport.BuiltWebsitesAreNotCopied, TextWrapping = TextWrapping.Wrap });
        if (source.Courses.Any(c => !c.AddOns.IsEmpty))
            body.Children.Add(new TextBlock { Text = ReferenceImport.AddOnsAreLeftBehind, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = ReferenceCourse.PagesAreLocked, TextWrapping = TextWrapping.Wrap });
        importDialog.Content = body;
        Validate();
        if (await ShowDialogSafelyAsync(importDialog) != ContentDialogResult.Primary) return;
        if (TheFolderMovedUnderThisConfirmation(askedIn)) return;

        var requests = rows.Where(r => r.Tick.IsChecked == true && r.Course.Problem is null)
            .Select(r => new ReferenceImport.Request(r.Course, ChosenYear(r.Year))).ToList();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(closing);
        var working = WorkingDialog(ReferenceImport.Copying(CourseCodeValidator.Normalize(requests[0].Course.CourseCode)), "Stop", stop.Cancel);
        var showing = ShowDialogSafelyAsync(working.Dialog);
        List<ReferenceImport.Outcome> outcomes;
        // On the interface's thread, for the reason KeepACopy's says: a
        // Progress<T> made inside Task.Run reports on a pool thread.
        var progress = new Progress<ReferenceImport.Progress>(p =>
        {
            working.Dialog.Title = ReferenceImport.Copying(p.Course);
            working.Report(p.Copied, p.Total);
        });
        string coursesDirectory = Workspace.CoursesDirectory();
        var existingCodes = Workspace.Courses.Select(c => c.Code).ToList();
        var shelf = ReferenceCourse.Shelf(Workspace.Courses, Today, ShelfNow().Arrangement);
        try
        {
            _zipIsBeingCopied = openedZip is not null;
            outcomes = await Task.Run(() =>
            {
                try { return ReferenceImport.ImportCourses(requests, coursesDirectory, existingCodes, shelf, sourceName, progress, stop.Token); }
                finally { if (closing.IsCancellationRequested) ReferenceZipSource.Remove(openedZip); }
            });
        }
        finally { _zipIsBeingCopied = false; working.Dialog.Hide(); await showing; }

        Workspace.Reload();
        _window.ApplyState();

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
        var done = new ContentDialog
        {
            Title = ReferenceImport.DoneTitle,
            Content = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new ScrollViewer { Content = lines, MaxHeight = 320 },
                    new TextBlock { Text = ReferenceImport.WhereTheyAre, TextWrapping = TextWrapping.Wrap },
                },
            },
            CloseButtonText = "OK",
        };
        await ShowDialogSafelyAsync(done);
    }
}
