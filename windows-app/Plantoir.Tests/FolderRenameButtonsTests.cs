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
        var preview = SectionButtons.Preview(running: false, busy: false, building: true, notReady: null, renamingAFolder: true, courseCode: "ICS3U");
        Assert.False(preview.Enabled);
        Assert.Equal(MenuReason, preview.Tip);
        Assert.Equal(MenuReason, preview.HelpText);

        var deploy = SectionButtons.Deploy(deployUnderWay: false, building: true, notReady: null, renamingAFolder: true, courseCode: "ICS3U");
        Assert.False(deploy.Enabled);
        Assert.Equal(MenuReason, deploy.Tip);
        Assert.Equal(MenuReason, deploy.HelpText);

        var notReady = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: "not ready", renamingAFolder: true, courseCode: "ICS3U");
        Assert.Equal("not ready", notReady.Tip);

        var free = SectionButtons.Deploy(deployUnderWay: false, building: false, notReady: null, renamingAFolder: false, courseCode: "ICS3U");
        Assert.True(free.Enabled);
        Assert.Equal(SectionButtons.DeployOrdinaryHelp, free.Tip);
        Assert.Equal("", free.HelpText);
    }

    [Fact]
    public void PreviewStaysEnabledWhileAPreviewRunsDuringARename()
    {
        var running = SectionButtons.Preview(running: true, busy: true, building: false, notReady: null, renamingAFolder: true, courseCode: "ICS3U");
        Assert.True(running.Enabled);
        Assert.Equal(SectionButtons.StopPreviewHelp, running.Tip);
        Assert.Equal("", running.HelpText);

        var idle = SectionButtons.Preview(running: false, busy: false, building: false, notReady: null, renamingAFolder: true, courseCode: "ICS3U");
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
        Assert.Matches(@"""Restore…"", \(\) => Sidebar\.ConfirmRestore\(item\),[\s\S]{0,400}?""Delete Archive…"", \(\) => Sidebar\.ConfirmDeleteArchive\(item\),\s*actionEnabled: archivedEnabled,", window);
    }

    [Fact]
    public void AllBackupsRestoreIsDisabledWhileTheChosenBackupsCourseIsRenamingAFolder()
    {
        string sidebar = ViewSource("Views", "SidebarPane.xaml.cs");
        Assert.Contains("restoreItem.IsEnabled = Chosen() is [var one] && !RenameHolds(SubjectMenuRules.Row.Backup, one.CourseCode);", sidebar);
        Assert.DoesNotContain("restoreItem.IsEnabled = count == 1;", sidebar);
    }

    [Fact]
    public void TheWindowRedrawsABackupOrArchivedPaneOnTheChangeNoticeAndLetsGo()
    {
        string window = ViewSource("MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.FolderRenameChanged += RestorePaneChanged;", window);
        Assert.Contains("CourseActivity.FolderRenameChanged -= RestorePaneChanged;", window);
        Assert.Matches(@"void RestorePaneChanged\(\)\s*\{[\s\S]{0,300}?DispatcherQueue\.TryEnqueue\([\s\S]{0,300}?Workspace\.Selection is SidebarSelection\.BackupEntry or SidebarSelection\.ArchivedEntry\) ShowDetailForSelection\(\);", window);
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
}
