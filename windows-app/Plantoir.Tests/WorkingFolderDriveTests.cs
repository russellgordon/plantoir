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

    /// <summary>
    /// The top folder of a network share may be one the teacher is not let look
    /// at: the folder inside it opens, so its commands are not greyed for good.
    /// </summary>
    [Fact]
    public void AFolderThatOpensIsNeverAway()
    {
        const string folder = @"\\school\staff\Teaching";
        Assert.False(LastWorkingFolder.DriveIsNotConnected(folder, path => path == folder));
        Assert.True(LastWorkingFolder.DriveIsNotConnected(folder, _ => false));
        Assert.False(LastWorkingFolder.DriveIsNotConnected(folder, path => path != folder));   // only moved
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
        // The pages of a backup, an archive, a group in Archived and a folder with no course. An archive's Delete waits
        // for its course's restore too (#1257), asked with the drive in the one place.
        Assert.Equal(1, window.Split("secondEnabled: !WorkingFolderDrive.IsAway(Workspace.WorkspacePath),").Length - 1);
        Assert.Equal(2, window.Split("secondEnabled: !_deleteArchiveWaitsAsDrawn,").Length - 1);
        Assert.Contains("internal bool DeleteArchiveWaits(ArchivedItem item) =>\n        !TheFoldersDriveIsThere\n", Source("Views", "SidebarPane.xaml.cs"));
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
        Assert.Contains("HiddenPagesDismiss.IsEnabled = !TheFolderIsAway && !_reviewIsUp;", view);
        Assert.Contains("if (!TheFolderIsAway) SectionProblems.ReloadTheHiddenPages(folder, _course, _sectionNumber);", view);
        string settings = Source("Views", "CourseSettingsView.xaml.cs");
        Assert.Contains("FollowTheFoldersDrive(true);", settings);
        Assert.Contains("FollowTheFoldersDrive(false);", settings);
    }

    /// <summary>
    /// New Course… cancelled while the drive is gone reads the folder again: the
    /// list stays, and is read once the drive is back. A list lost before the
    /// look comes back too, and Undo and Redo are judged again both ways.
    /// </summary>
    [Fact]
    public void TheListStaysAndIsReadOnceTheDriveIsBack()
    {
        string model = Source("ViewModels", "WorkspaceViewModel.cs");
        string reload = model[model.IndexOf("    public void Reload()\n", StringComparison.Ordinal)..];
        int keeps = reload.IndexOf("if (WorkingFolderDrive.IsAway(_state.FolderPath) && WorkingFolder.IsTheSame(_folderTheListIsOf, _state.FolderPath))\n        {\n            _readingIsOwed = true;\n            return;", StringComparison.Ordinal);
        Assert.InRange(keeps, 0, reload.IndexOf("Courses = new List<Course>();", StringComparison.Ordinal));
        Assert.Contains("if (State != WorkspaceState.Ready) WorkingFolderDrive.LookAt(_state.FolderPath);\n        else _folderTheListIsOf = _state.FolderPath;", reload);
        Assert.Contains("(State == WorkspaceState.Ready && !_readingIsOwed)) return;\n        ReloadKeepingUnsavedEdits(Courses);", model);
        Assert.Contains("folderWasAway = isAway;\n                if (!isAway) Workspace.ReadTheFolderIfOwed();\n                JudgeTheEditMenuAgain();", Source("MainWindow.xaml.cs"));
    }

    /// <summary>Each command button in the window beside the toolbar's, and what makes each follow the drive.</summary>
    [Theory]
    [InlineData("ReferenceSummaryView.cs", "_setYear.IsEnabled = !WorkingFolderDrive.IsAway(_window.Workspace.WorkspacePath);", 1)]          // Set School Year…
    [InlineData("SectionDetailView.Coverage.cs", "|| ThisSectionIsBeingUndone || TheFolderIsAway, why);", 1)]                                // Make the Map (Again)
    [InlineData("SectionDetailView.LeftPartWay.cs", "CanBeSettledNow(change) && !TheFolderIsAway;", 1)]                                      // Finish, Put Everything Back
    [InlineData("CourseSettingsView.LeftPartWay.cs", "CanBeSettledNow(now) && !TheFolderIsAway;", 1)]                                        // the same two, on the course's page
    [InlineData("SectionProblemsView.cs", "button.IsEnabled = state.CanPress(assistant) && !TheFolderIsAway;", 1)]                           // Fix with…
    [InlineData("SectionProblemsView.cs", "repair.IsEnabled = !TheFolderIsAway;", 2)]                                                        // a row's repair, made and followed
    [InlineData("CourseSettingsView.xaml.cs", "_renameUnitWordButton.IsEnabled = waits is null && !_renamingUnitWord && !TheFolderIsAway;", 1)]
    [InlineData("CourseSettingsView.xaml.cs", "owITeachButton.IsEnabled = !TheFolderIsAway;", 2)]                                            // How I Teach, made and followed
    [InlineData("CourseSettingsView.xaml.cs", "PreviewAgainButton.IsEnabled = !TheFolderIsAway;", 2)]                                       // Preview, after a change is saved: offered and followed
    [InlineData("CourseSettingsView.xaml.cs", "_planning?.ShowWhetherTheFolderIsThere();", 1)]
    [InlineData("PlanningTabView.cs", "ShowTheDoors();\n        ShowWhatTheButtonsCanDo();\n        _shareBar.LookAgain();", 1)]
    [InlineData("PlanningTabView.cs", "_reload.IsEnabled = core is not null && isThere;", 1)]
    [InlineData("PlanningTabView.cs", "_browser.IsEnabled = answer.Refusal is null && isThere;", 1)]
    [InlineData("WorkspacePickerView.xaml.cs", "InitializeButton.IsEnabled = !_isSettingUp && !WorkingFolderDrive.IsAway(_window.Workspace.WorkspacePath);", 1)]
    [InlineData("PlanningTabView.cs", ".IsEnabled = isThere;", 4)]                                                                           // Plan a Unit with…, and the list of units
    [InlineData("PlanShareBarView.cs", "WorkingFolderDrive.IsAway(_folder) || _isAsking || _share.IsUnderWay", 1)]                           // what shares a plan
    [InlineData("SidebarPane.xaml.cs", "WorkingFolderDrive.Looks.Changed += TheDriveWasLookedAt;", 1)]                                       // All Backups
    [InlineData("SidebarPane.xaml.cs", "WorkingFolderDrive.Looks.Changed -= TheDriveWasLookedAt;", 1)]
    [InlineData("SectionDetailView.xaml.cs", "ShowTheChangeLeftPartWay();\n        _problemsView.ShowWhetherTheFolderIsThere();\n        if (_coverageView is { Visibility: Visibility.Visible } coverage) coverage.Draw();", 1)]
    public void EachCommandButtonFollowsTheDrive(string file, string text, int times) =>
        Assert.Equal(times, Source("Views", file).Split(text).Length - 1);

    /// <summary>
    /// Rename… on a folder in Course Settings' two lists: the button on the row,
    /// the menu's item, a double-click and F2. Greyed, left out, and nothing;
    /// all back with the drive, without the rows being drawn again.
    /// </summary>
    [Fact]
    public void RenameInTheListsOfFoldersFollowsTheDrive()
    {
        string lists = Source("Views", "FormBuilders.cs");
        // Every way goes through the one question, a double-click and F2 with them.
        Assert.Contains("bool CanRename() => renameCanBeUsed?.Invoke() ?? true;", lists);
        Assert.Contains("onRenameRequested = folder => { if (CanRename()) begin(folder); };", lists);
        Assert.Contains("rename.IsEnabled = CanRename();\n                    pencils.Add(rename);", lists);
        Assert.Contains("bool canRename = onRenameRequested is not null && CanRename();", lists);
        Assert.Contains("            if (canRename)\n            {\n", lists);
        Assert.Contains("if (onRenameRequested is null || !CanRename() || args.KeyStatus.WasKeyDown) return;", lists);
        Assert.Contains("foreach (Button pencil in pencils) pencil.IsEnabled = CanRename();", lists);
        Assert.Contains("entry.ContextFlyout = RowMenu(item, Display(item));", lists);
        Assert.Contains("givesRenameLook?.Invoke(ShowWhetherRenameCanBeUsed);", lists);
        string settings = Source("Views", "CourseSettingsView.xaml.cs");
        foreach (string list in new[] { "SharedFolders", "PerSectionFolders" })
            Assert.Contains($"renameCanBeUsed: () => !TheFolderIsAway,\n            givesRenameLook: look => _look{list} = look));", settings);
        Assert.Contains("_lookSharedFolders?.Invoke();\n        _lookPerSectionFolders?.Invoke();\n", settings);
    }

    /// <summary>The page of a reference course, and the page of an empty folder, hear it from the window.</summary>
    [Fact]
    public void TheReferenceCoursesPageIsToldByTheWindow()
    {
        string window = Source("MainWindow.xaml.cs");
        Assert.Contains("if (DetailHost.Content is ReferenceSummaryView reference) reference.ShowWhetherTheFolderIsThere();", window);
        Assert.Contains("Picker.ShowWhetherTheFolderIsThere();", window);
    }

    /// <summary>The Preview in Course Settings asks before it stops the preview that is up, which could not be started again.</summary>
    [Fact]
    public void ThePreviewInCourseSettingsStopsNothingWhileTheDriveIsGone()
    {
        string settings = Source("Views", "CourseSettingsView.xaml.cs");
        string press = settings[settings.IndexOf("private async void PreviewAgain_Click(", StringComparison.Ordinal)..];
        int asked = press.IndexOf("if (TheFolderIsAway) return;", StringComparison.Ordinal);
        Assert.InRange(asked, 0, press.IndexOf("StopPreviewForAsync(", StringComparison.Ordinal));
    }

    /// <summary>A click on a code in the map says nothing, least of all that its page is gone; and the plans are not read from a folder that is not there.</summary>
    [Fact]
    public void NothingUntrueIsSaidOfAFolderThatIsNotThere()
    {
        string coverage = Source("Views", "SectionDetailView.Coverage.cs");
        string click = coverage[coverage.IndexOf("private void OpenTheCode(", StringComparison.Ordinal)..];
        Assert.InRange(click.IndexOf("if (_isTornDown || TheFolderIsAway ||", StringComparison.Ordinal), 0, click.IndexOf("CoverageItem.Resolve(", StringComparison.Ordinal));
        string planning = Source("Views", "PlanningTabView.cs");
        string look = planning[planning.IndexOf("internal async void LookAgain(", StringComparison.Ordinal)..];
        Assert.InRange(look.IndexOf("if (WorkingFolderDrive.IsAway(_workingFolder)) return;", StringComparison.Ordinal), 0, look.IndexOf("PlanningTab.LookIn(", StringComparison.Ordinal));
    }

    /// <summary>
    /// Ruling 228.1: the five controls over the plan are the contract's
    /// <c>planningBar</c>, all set in the one place that reads the drive, so they
    /// go and come back together; and nothing is chosen from a list left open.
    /// </summary>
    [Fact]
    public void TheWholeBarOverAPlanFollowsTheDrive()
    {
        var setBy = new Dictionary<string, string>
        {
            ["unitList"] = "_unitButton.IsEnabled = isThere;",
            ["back"] = "_back.IsEnabled = core?.CanGoBack == true && isThere;",
            ["forward"] = "_forward.IsEnabled = core?.CanGoForward == true && isThere;",
            ["reloadPage"] = "_reload.IsEnabled = core is not null && isThere;",
            ["openInBrowser"] = "_browser.IsEnabled = answer.Refusal is null && isThere;",
        };
        var greyed = SubjectMenusContractTests.Rule["whileTheFolderIsAway"]!["planningBar"]!["greyed"]!.AsArray().Select(name => name!.ToString()).ToList();
        Assert.Equal(setBy.Keys.Order(), greyed.Order());
        string planning = Source("Views", "PlanningTabView.cs");
        string buttons = Method(planning, "    private void ShowWhatTheButtonsCanDo()\n");
        Assert.Contains("bool isThere = !WorkingFolderDrive.IsAway(_workingFolder);", buttons);
        foreach (string name in greyed) Assert.Contains(setBy[name], buttons);
        string choose = Method(planning, "    private void Choose(PlanningTab.Choice choice)\n");
        Assert.InRange(choose.IndexOf("if (WorkingFolderDrive.IsAway(_workingFolder))", StringComparison.Ordinal), 0, choose.IndexOf("_chosen = choice;", StringComparison.Ordinal));
    }

    /// <summary>One method of a source file, from its first line to its closing brace.</summary>
    private static string Method(string source, string firstLine)
    {
        string from = source[source.IndexOf(firstLine, StringComparison.Ordinal)..];
        return from[..from.IndexOf("\n    }\n", StringComparison.Ordinal)];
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
                     "(menu, import, show, delete);", "(menu, import);", "(menu, show);", "(menu, change, remove);",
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
