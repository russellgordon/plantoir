using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-19b2 (the mac's <c>CourseDetailView</c> <c>maySave</c>,
/// <c>CourseSettingsView</c>'s reason beside Save, <c>SectionDetailView</c>'s
/// <c>greyedReason</c>, <c>previewButtonIsEnabled</c> and
/// <c>deployButtonIsEnabled</c>, and <c>AssistSectionRestore.waitsForARename</c>):
/// while a Rename folder's claim holds a course, Save, Preview, Deploy and the
/// assistant's Restore Section N… are disabled before the click, each with the
/// reason where that button already says why, and each comes back when the
/// claim ends, following <c>CourseActivity.FolderRenameChanged</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameButtonsTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-folder-rename-buttons-");

    // MARK: - Computed properties

    private static string MenuReason =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]!["renameFolderUnderWayMenuReason"]!.ToString();

    private string CoursesDirectory => Path.Combine(_folder, "courses");

    // MARK: - Initializer

    public FolderRenameButtonsTests()
    {
        CourseActivity.Reset();
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>A course's settings as a window holds them, saved, publishing to Netlify.</summary>
    private static CourseConfiguration Saved() =>
        CourseConfiguration.FromDictionary(new JObject
        {
            ["course_code"] = "ICS3U",
            ["course_name"] = "Intro to Comp Sci",
            ["deploy_target"] = "netlify",
        });

    // 1. Save (CourseDetailView maySave; CourseSettingsView's reason beside Save).

    [Fact]
    public void SaveIsDisabledWithTheMenuReasonWhileAClaimHoldsAndComesBackAfter()
    {
        var config = Saved();
        config.CourseName = "Intro to Computer Science";
        bool renaming = true;

        var held = SettingsSaveState.Decide(config, "", renaming);
        Assert.False(held.SaveEnabled);
        Assert.True(held.RevertEnabled);
        Assert.Equal(MenuReason, held.Sentence);
        Assert.Null(held.Check);

        var after = SettingsSaveState.Decide(config, "", renamingAFolder: false);
        Assert.True(after.SaveEnabled);
        Assert.Null(after.Sentence);
    }

    [Fact]
    public void WithNoUnsavedChangeSaveSaysNoReasonDuringARename()
    {
        var held = SettingsSaveState.Decide(Saved(), "", renamingAFolder: true);
        Assert.False(held.SaveEnabled);
        Assert.Null(held.Sentence);
    }

    /// <summary>
    /// #899 W8b-19b2b (19b2's parked question; Windows copies the mac): the
    /// mac's <c>CourseSettingsView</c> says the rename BEFORE a destination
    /// problem's "held back" sentence, so a teacher reads the rename first.
    /// The held-back check is still found, for the trail.
    /// </summary>
    [Fact]
    public void TheRenameReasonComesBeforeADestinationProblemsSentence()
    {
        var config = Saved();
        config.DeployTarget = "local_folder";
        config.DeployFolderPath = Path.Combine(_folder, "missing-folder");
        var alone = SettingsSaveState.Decide(config, "", renamingAFolder: false);
        Assert.NotNull(alone.Sentence);

        var held = SettingsSaveState.Decide(config, "", renamingAFolder: true);
        Assert.False(held.SaveEnabled);
        Assert.Equal(MenuReason, held.Sentence);
        Assert.Equal(alone.Check, held.Check);

        var after = SettingsSaveState.Decide(config, "", renamingAFolder: false);
        Assert.Equal(alone.Sentence, after.Sentence);
    }

    // 2. Preview and Deploy (SectionDetailView greyedReason, previewButtonIsEnabled, deployButtonIsEnabled).

    [Fact]
    public void TheGreyedReasonIsTheFoldersReadinessFirstThenTheRename()
    {
        Assert.Equal("not ready", SectionButtons.GreyedReason("not ready", renamingAFolder: true));
        Assert.Equal(MenuReason, SectionButtons.GreyedReason(null, renamingAFolder: true));
        Assert.Null(SectionButtons.GreyedReason(null, renamingAFolder: false));
    }

    [Fact]
    public void PreviewAndDeploySayTheRenameAfterNotReadyAndBeforeTheBuildElsewhere()
    {
        var preview = SectionButtons.Preview(running: false, busy: false, building: true, notReady: null, renamingAFolder: true, copying: false, courseCode: "ICS3U");
        Assert.False(preview.Enabled);
        Assert.Equal(MenuReason, preview.Tip);
        Assert.Equal(MenuReason, preview.HelpText);

        var deploy = SectionButtons.Deploy(deployUnderWay: false, building: true, notReady: null, renamingAFolder: true, copying: false, courseCode: "ICS3U");
        Assert.False(deploy.Enabled);
        Assert.Equal(MenuReason, deploy.Tip);
        Assert.Equal(MenuReason, deploy.HelpText);

        var notReady = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: "not ready", renamingAFolder: true, copying: false, courseCode: "ICS3U");
        Assert.Equal("not ready", notReady.Tip);

        var free = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: null, renamingAFolder: false, copying: false, courseCode: "ICS3U");
        Assert.True(free.Enabled);
        Assert.Equal(SectionButtons.DeployOrdinaryHelp, free.Tip);
        Assert.Equal("", free.HelpText);
    }

    [Fact]
    public void PreviewStaysEnabledWhileAPreviewRunsDuringARename()
    {
        var running = SectionButtons.Preview(running: true, busy: true, building: false, notReady: null, renamingAFolder: true, copying: false, courseCode: "ICS3U");
        Assert.True(running.Enabled);
        Assert.Equal(SectionButtons.StopPreviewHelp, running.Tip);
        Assert.Equal("", running.HelpText);

        var idle = SectionButtons.Preview(running: false, busy: false, building: false, notReady: null, renamingAFolder: true, copying: false, courseCode: "ICS3U");
        Assert.False(idle.Enabled);
    }

    // 3. The assistant window's Restore Section N… (AssistSectionRestore.waitsForARename).

    [Fact]
    public void TheAssistantsRestoreWaitsForARenameOfItsCourseOnly()
    {
        Directory.CreateDirectory(CoursesDirectory);
        Assert.False(AssistSectionRestore.WaitsForARename("ICS3U", CoursesDirectory));

        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.NotNull(claim);
        Assert.True(AssistSectionRestore.WaitsForARename("ICS3U", CoursesDirectory));
        Assert.False(AssistSectionRestore.WaitsForARename("MPM2D", CoursesDirectory));

        claim!.Dispose();
        Assert.False(AssistSectionRestore.WaitsForARename("ICS3U", CoursesDirectory));
    }

    // 4. The three Restore controls of a backup or archive (#899 W8b-19b2b):
    // the mac's MainWindowView 214 (restoreOfABackupWaits) and 193
    // (restoreFromArchivedWaits), AllBackupsView 229. Each reads the row's
    // hold, CourseActivity.StructuralHoldOn, through SidebarPane.RenameHolds.

    private static string ViewSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray()));

    [Fact]
    public void TheBackupPanesRestoreIsDisabledWhileTheCourseIsRenamingAFolder()
    {
        string window = ViewSource("MainWindow.xaml.cs");
        Assert.Contains("bool enabled = !Sidebar.RestoreWaits(backup.CourseCode) && !Sidebar.RenameHolds(SubjectMenuRules.Row.Backup, backup.CourseCode);", window);
    }

    [Fact]
    public void TheArchivedPanesRestoreIsDisabledWhileTheCourseIsRenamingAFolder()
    {
        string window = ViewSource("MainWindow.xaml.cs");
        // Drawn through ShowRestorePane since 19b3, so its focus is carried as the backup pane's.
        Assert.Contains("bool archivedEnabled = !Sidebar.RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode);", window);
        Assert.Matches(@"""Restore"", \(\) => Sidebar\.RestoreArchived\(item\),[\s\S]{0,400}?BackupDeleteWording\.DeleteArchiveTitle, \(\) => Sidebar\.DeleteArchive\(item\),\s*actionEnabled: archivedEnabled,", window);
    }

    [Fact]
    public void AllBackupsRestoreIsDisabledWhileTheChosenBackupsCourseIsRenamingAFolder()
    {
        string sidebar = ViewSource("Views", "SidebarPane.xaml.cs");
        // And while a copy of the course is made or a question asked (RestoreWaits, 873-9b; 873-9d1 scope 3).
        Assert.Contains("restoreItem.IsEnabled = Chosen() is [var one] && !RestoreWaits(one.CourseCode) && !RenameHolds(SubjectMenuRules.Row.Backup, one.CourseCode);", sidebar);
        Assert.DoesNotContain("restoreItem.IsEnabled = count == 1;", sidebar);
    }

    [Fact]
    public void TheWindowRedrawsABackupOrArchivedPaneOnTheChangeNoticeAndLetsGo()
    {
        string window = ViewSource("MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.FolderRenameChanged += RestorePaneChanged;", window);
        Assert.Contains("CourseActivity.FolderRenameChanged -= RestorePaneChanged;", window);
        Assert.Matches(@"void RestorePaneChanged\(\)\s*\{[\s\S]{0,300}?DispatcherQueue\.TryEnqueue\([\s\S]{0,300}?RestorePaneIsStale\(\)\) ShowDetailForSelection\(\);", window);
    }

    /// <summary>
    /// 19b review 1, LOW 3: the pane is drawn again only when its Restore…
    /// would now be drawn otherwise, so a rename of ANOTHER course leaves it,
    /// and the keyboard focus on its Delete…, alone. The drawn state and the
    /// redraw's question are read from the same two functions.
    /// </summary>
    [Fact]
    public void TheRestorePaneIsDrawnAgainOnlyWhenItsRestoreWouldChange()
    {
        string window = ViewSource("MainWindow.xaml.cs");
        int start = window.IndexOf("private bool RestorePaneIsStale()", StringComparison.Ordinal);
        Assert.True(start >= 0, "MainWindow has no RestorePaneIsStale");
        string stale = window.Substring(start, Math.Min(1200, window.Length - start));
        Assert.Contains("BackupRestoreEnabled(backup)", stale);
        Assert.Contains("ArchivedRestoreEnabled(item)", stale);
        Assert.Contains("_restorePaneButton?.IsEnabled != enabled", stale);
        Assert.Contains("bool enabled = BackupRestoreEnabled(backup);", window);
        Assert.Contains("bool archivedEnabled = ArchivedRestoreEnabled(item);", window);
    }

    [Fact]
    public void ARenameHoldsTheRestoreControlsOfItsCourseOnlyAndOnlyWhileItRuns()
    {
        Directory.CreateDirectory(CoursesDirectory);
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.NotNull(claim);
        foreach (var row in new[] { SubjectMenuRules.Row.Backup, SubjectMenuRules.Row.Archived })
        {
            Assert.True(CourseActivity.StructuralHoldOn(row, _folder, "ICS3U"));
            Assert.False(CourseActivity.StructuralHoldOn(row, _folder, "MPM2D"), "another course's Restore is untouched");
        }

        claim!.Dispose();
        foreach (var row in new[] { SubjectMenuRules.Row.Backup, SubjectMenuRules.Row.Archived })
            Assert.False(CourseActivity.StructuralHoldOn(row, _folder, "ICS3U"), "back the moment the rename ends");
    }

    // 5. Each view follows the change notice and lets go of it.

    [Theory]
    [InlineData("CourseSettingsView.xaml.cs")]
    [InlineData("SectionDetailView.xaml.cs")]
    [InlineData("AssistWindow.xaml.cs")]
    public void EachViewSubscribesToTheChangeNoticeAndLetsGo(string file)
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file));
        Assert.Contains("CourseActivity.FolderRenameChanged +=", source);
        Assert.Contains("CourseActivity.FolderRenameChanged -=", source);
    }

    /// <summary>
    /// 19b review 1, MEDIUM 1: every subscriber to the change notice is one
    /// whose window's <c>Closed</c> lets go of it, never Unloaded alone. A
    /// new subscriber fails here until it is added to this list and to the
    /// close.
    /// </summary>
    [Fact]
    public void EverySubscriberToTheChangeNoticeIsOneTheClosingWindowLetsGoOf()
    {
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir");
        var subscribers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal)) continue;
            if (File.ReadAllText(file).Contains("CourseActivity.FolderRenameChanged +=", StringComparison.Ordinal))
                subscribers.Add(Path.GetFileName(file));
        }
        Assert.Equal(new[] { "AddSectionDialog.cs", "AssistWindow.xaml.cs", "CopyAPageDialog.cs", "CourseSettingsView.xaml.cs", "MainWindow.xaml.cs", "SectionDetailView.xaml.cs", "SidebarPane.Menus.cs" },
                     subscribers.ToArray());

        // #1067 W2: Copy a Page's first stage follows the notice (W2 review,
        // LOW 3). Its one let-go is called by the dialog's own close, by the
        // end of ShowAsync, and by the closing of the window that shows it,
        // which a window closed with the dialog up and the marketing capture's
        // dialog (never closed by itself) both reach.
        string copy = ViewSource("Views", "CopyAPageDialog.cs");
        Assert.Equal(1, Count(copy, "CourseActivity.FolderRenameChanged -="));
        Assert.Contains("_owner.Closed += OwnerClosed;", copy);
        Assert.Contains("private void OwnerClosed(object sender, WindowEventArgs args) => LetGo();", copy);
        Assert.Contains("_dialog.Closed += (_, _) => LetGo();", copy);
        Assert.Contains("finally { ui.LetGo(); }", copy);
        int letGo = copy.IndexOf("private void LetGo()", StringComparison.Ordinal);
        Assert.True(letGo >= 0, "Copy a Page has no LetGo");
        string letGoBody = copy[letGo..copy.IndexOf("\n    }", letGo, StringComparison.Ordinal)];
        Assert.Contains("CourseActivity.FolderRenameChanged -= FolderRenameChanged;", letGoBody);
        Assert.Contains("_owner.Closed -= OwnerClosed;", letGoBody);

        // #949 E7: Add Section follows the notice; it lets go as the dialog
        // closes, once ShowAsync ends, and as the window that shows it closes.
        string addSection = ViewSource("Views", "AddSectionDialog.cs");
        Assert.Equal(1, Count(addSection, "CourseActivity.FolderRenameChanged -="));
        Assert.Contains("Closed += (_, _) => LetGo();", addSection);
        Assert.Contains("public void LetGo() => CourseActivity.FolderRenameChanged -= LongChangeChanged;", addSection);
        string sidebar = ViewSource("Views", "SidebarPane.xaml.cs");
        Assert.Contains("void OwnerClosed(object sender, WindowEventArgs args) => dialog.LetGo();", sidebar);
        Assert.Contains("            dialog.LetGo();\n            _window.Closed -= OwnerClosed;", sidebar.Replace("\r\n", "\n"));

        string closed = ClosedBody(ViewSource("MainWindow.xaml.cs"));
        Assert.Contains("CourseActivity.FolderRenameChanged -= ActivityChanged;", closed);
        Assert.Contains("CourseActivity.FolderRenameChanged -= RestorePaneChanged;", closed);
        Assert.Contains("CourseActivity.FolderRenameChanged -= RowWorkChanged;", closed);
        Assert.Contains("(DetailHost.Content as SectionDetailView)?.LetGoAsTheWindowCloses();", closed);
        Assert.Contains("(DetailHost.Content as CourseSettingsView)?.LetGo();", closed);
        Assert.Contains("Closed += (_, _) => CourseActivity.FolderRenameChanged -= OnFolderRenameChanged;",
                        ViewSource("Views", "AssistWindow.xaml.cs"));

        // 20b review 1, LOW 1: the quit's notice too. Its one subscriber is
        // the Rename sheet, let go of by the same LetGo the close calls, so a
        // window closed with the sheet up does not wait on ShowAsync returning.
        var quitSubscribers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal)) continue;
            if (File.ReadAllText(file).Contains("HasGoneAheadChanged +=", StringComparison.Ordinal))
                quitSubscribers.Add(Path.GetFileName(file));
        }
        Assert.Equal(new[] { "CourseSettingsView.xaml.cs" }, quitSubscribers.ToArray());
        string settings = ViewSource("Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("QuitGoingAhead.Shared.HasGoneAheadChanged += _followTheQuit;", settings);
        Assert.Contains("StopFollowingTheQuit();", LetGoBody(settings));
    }

    /// <summary>
    /// 19b review 1, MEDIUM 1: Course Settings lets go of the change notice
    /// (and the Account ID's, which shares its lifetime) through ONE function,
    /// safe to call twice, from its Unloaded and from the window's close.
    /// </summary>
    [Fact]
    public void CourseSettingsLetsGoThroughOneFunctionFromUnloadedAndFromTheClose()
    {
        string settings = ViewSource("Views", "CourseSettingsView.xaml.cs");
        string letGo = LetGoBody(settings);
        Assert.Contains("ListenForTheAccount(false);", letGo);
        Assert.Contains("StopFollowingTheQuit();", letGo);
        Assert.Contains("if (!IsLoaded) LetGo();", settings);
        // Safe twice: a second let-go finds nothing to undo.
        Assert.Contains("if (listen == _listeningForTheAccount) return;", settings);
        Assert.Contains("if (_followTheQuit is null) return;", settings);
        Assert.Equal(1, Count(settings, "CourseActivity.FolderRenameChanged -="));
        Assert.Equal(1, Count(settings, "ListenForTheAccount(false)"));
        // 20b review 1, LOW 1: the quit's notice is dropped in ONE place, the
        // function LetGo and the sheet's closing both call.
        Assert.Equal(1, Count(settings, "HasGoneAheadChanged -="));
        Assert.Equal(2, Count(settings, "StopFollowingTheQuit();"));
        string closed = ClosedBody(ViewSource("MainWindow.xaml.cs"));
        Assert.Contains("(DetailHost.Content as CourseSettingsView)?.LetGo();", closed);
    }

    private static string LetGoBody(string settings)
    {
        int start = settings.IndexOf("internal void LetGo()", StringComparison.Ordinal);
        Assert.True(start >= 0, "Course Settings has no LetGo");
        int end = settings.IndexOf("\n    }", start, StringComparison.Ordinal);
        Assert.True(end > start, "Course Settings' LetGo is not a block body");
        return settings[start..end];
    }

    private static string ClosedBody(string window)
    {
        int start = window.IndexOf("Closed += (_, _) =>", StringComparison.Ordinal);
        Assert.True(start >= 0, "MainWindow has no Closed handler");
        int end = window.IndexOf("Workspace.UnregisterWindow();", start, StringComparison.Ordinal);
        Assert.True(end > start, "MainWindow's Closed handler does not end where expected");
        return window[start..end];
    }

    private static int Count(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
