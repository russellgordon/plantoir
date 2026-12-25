using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// Whether the working folder's drive is connected (#1068, ruling 225.5;
/// <c>contracts/shared-rules.json</c> → <c>subjectMenus.whileTheFolderIsAway</c>):
/// the fact <see cref="SubjectMenusContractTests"/>' rule is handed, and the
/// windows' own wiring, which only a window can run (<c>FolderDriveAwayUiTests</c>).
/// </summary>
public sealed class WorkingFolderDriveTests
{
    // MARK: - Functions

    /// <summary>A drive letter nothing on this computer has.</summary>
    private static string AFreeLetter()
    {
        for (char letter = 'Z'; letter >= 'D'; letter--)
            if (!Directory.Exists(letter + @":\")) return letter.ToString();
        throw new Xunit.Sdk.XunitException("every drive letter is taken");
    }

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])).Replace("\r\n", "\n");

    // MARK: - Tests: the question

    /// <summary>A drive that is not there, and nothing else: a folder moved or deleted keeps its commands, whose press says why.</summary>
    [Fact]
    public async Task OnlyAMissingDriveCountsAsAway()
    {
        string onAMissingDrive = AFreeLetter() + @":\Teaching";
        string gone = Path.Combine(Path.GetTempPath(), "no-such-folder-" + Guid.NewGuid().ToString("N"));
        var looks = new FolderLooks(WorkingFolderDrive.IsConnected);
        Assert.False(WorkingFolderDrive.IsAway(onAMissingDrive, looks), "said before the first look answered");
        await looks.Look(onAMissingDrive);
        await looks.Look(gone);
        Assert.True(WorkingFolderDrive.IsAway(onAMissingDrive, looks));
        Assert.False(WorkingFolderDrive.IsAway(gone, looks), "a folder that has moved is not a drive that is gone");
        Assert.False(WorkingFolderDrive.IsAway(null, looks));
        Assert.Equal(LastWorkingFolder.DriveNotConnected, LastWorkingFolder.WhyItCannotBeReopened(onAMissingDrive));
        Assert.Equal(LastWorkingFolder.Gone, LastWorkingFolder.WhyItCannotBeReopened(gone));
    }

    /// <summary>Away once seen, back by itself at the next look, each told once; an answer about another folder says nothing of this one.</summary>
    [Fact]
    public async Task ItFollowsTheDriveAndKeepsEachFoldersOwnAnswer()
    {
        bool connected = false;
        var looks = new FolderLooks(folder => folder != @"X:\Teaching" || Volatile.Read(ref connected));
        int news = 0;
        looks.Changed += () => Interlocked.Increment(ref news);
        await looks.Look(@"X:\Teaching");
        Assert.True(WorkingFolderDrive.IsAway(@"X:\Teaching", looks));
        Assert.False(WorkingFolderDrive.IsAway(@"C:\Teaching", looks));
        await looks.Look(@"X:\Teaching");
        Assert.Equal(1, news);
        Volatile.Write(ref connected, true);
        await looks.Look(@"X:\Teaching");
        Assert.False(WorkingFolderDrive.IsAway(@"X:\Teaching", looks));
        Assert.Equal(2, news);
    }

    // MARK: - Tests: the windows' wiring, read from the source

    /// <summary>Every window looks at a drive coming or going, at the front and at another folder; hears the answer; and lets go on close.</summary>
    [Fact]
    public void EveryWindowLooksAndHears()
    {
        string window = Source("MainWindow.xaml.cs");
        Assert.Contains("Services.DriveChanges.Changed += LookAtTheFoldersDrive;", window);
        Assert.Contains("Services.DriveChanges.Changed -= LookAtTheFoldersDrive;", window);
        Assert.Contains("WorkingFolderDrive.Looks.Changed += FolderDriveLookedAt;", window);
        Assert.Contains("WorkingFolderDrive.Looks.Changed -= FolderDriveLookedAt;", window);
        Assert.Contains("Workspace.NoteBecameKey();\n                WorkingFolderDrive.LookAt(Workspace.WorkspacePath);", window);
        Assert.Contains("FolderDriveLookedAt();    // what is known of the new folder's drive already\n                LookAtTheFoldersDrive();", window);
        Assert.Contains("FolderIsAway = hasFolder && WorkingFolderDrive.IsAway(folder),", Source("MainWindow.Menus.cs"));
        // The pages of a backup, an archive and a folder with no course.
        Assert.Equal(2, window.Split("secondEnabled: !WorkingFolderDrive.IsAway(Workspace.WorkspacePath),").Length - 1);
        Assert.Contains("actionEnabled: !WorkingFolderDrive.IsAway(Workspace.WorkspacePath));", window);
    }

    /// <summary>The section's page and Course Settings: their buttons, the band's two, and a line that stays.</summary>
    [Fact]
    public void ThePagesGreyTheirOwnButtons()
    {
        string view = Source("Views", "SectionDetailView.xaml.cs");
        Assert.Contains("WorkingFolderDrive.Looks.Changed += OnTheFoldersDriveLookedAt;", view);
        Assert.Equal(2, view.Split("WorkingFolderDrive.Looks.Changed -= OnTheFoldersDriveLookedAt;").Length - 1);
        Assert.Contains("ObsidianButton.IsEnabled = FolderActions.ObsidianIsInstalled && !away;", view);
        Assert.Contains("HiddenPagesReview.IsEnabled = _window.Workspace.WorkspacePath is { } folder && !TheFolderIsAway\n", view);
        Assert.Contains("HiddenPagesDismiss.IsEnabled = !TheFolderIsAway;", view);
        Assert.Contains("if (!TheFolderIsAway) SectionProblems.ReloadTheHiddenPages(folder, _course, _sectionNumber);", view);
        string settings = Source("Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("FollowTheFoldersDrive(true);", settings);
        Assert.Contains("FollowTheFoldersDrive(false);", settings);
    }

    /// <summary>A row's menu leaves out what needs the folder, read as it opens and while it is open.</summary>
    [Fact]
    public void EveryRowsMenuReadsTheDrive()
    {
        string menus = Source("Views", "SidebarPane.Menus.cs");
        Assert.Contains("WorkingFolderDrive.Looks.Changed += Changed;", menus);
        Assert.Contains("WorkingFolderDrive.Looks.Changed -= Changed;", menus);
        string rows = Source("Views", "SidebarPane.xaml.cs") + Source("Views", "SidebarPane.Reference.cs");
        // A course's, a section's, and a reference course's two.
        Assert.Equal(4, rows.Split("ObsidianNeedsTheFolder(menu, obsidian);").Length - 1);
        foreach (string items in new[]
                 {
                     "(menu, import, show, delete);", "(menu, import);", "(menu, show, delete);", "(menu, change, remove);",
                     "(menu, schedule);", "(menu, setSchoolYear, show, terminal);",
                 })
            Assert.Equal(1, rows.Split("NeedOnlyTheFolder" + items).Length - 1);
        Assert.Equal(3, rows.Split("NeedOnlyTheFolder(menu, show, terminal);").Length - 1);
    }

    /// <summary>A running preview keeps its Stop, and a greyed button its ordinary help: no reason is added.</summary>
    [Fact]
    public void StopPreviewStaysAndNoReasonIsAdded()
    {
        var running = SectionButtons.Preview(running: true, busy: false, building: false, notReady: null, renamingAFolder: false, copying: true, courseCode: "ICS3U");
        Assert.True(running.Enabled);
        var idle = SectionButtons.Preview(running: false, busy: false, building: false, notReady: null, renamingAFolder: false, copying: true, courseCode: "ICS3U");
        Assert.False(idle.Enabled);
        Assert.Equal("", idle.HelpText);
        string view = Source("Views", "SectionDetailView.xaml.cs");
        Assert.Contains("SectionButtons.Preview(running, IsBusy, building, notReady, renaming, copying || undoing || away,", view);
        Assert.Contains("heldElsewhere, notReady, renaming, copying || undoing || away,", view);
    }
}
