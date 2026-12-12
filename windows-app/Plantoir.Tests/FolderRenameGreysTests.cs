using Plantoir.Core.Models;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-19b1 (the mac's <c>CourseActivity.structuralHoldReason</c>,
/// <c>restoreOfABackupWaits</c>, <c>restoreFromArchivedWaits</c> and
/// <c>SidebarView</c>'s situation): while a Rename folder's claim holds a
/// course, every menu item the mac greys for it is greyed before the click,
/// through the existing <c>structuralHold</c> fact; the reason, said first,
/// is <c>undo.wording.renameFolderUnderWayMenuReason</c>; and one change
/// notice is raised when a claim begins, begins its swap, or ends.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameGreysTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-folder-rename-greys-");
    private int _changes;

    // MARK: - Initializer

    public FolderRenameGreysTests()
    {
        CourseActivity.Reset();
        CourseActivity.FolderRenameChanged += Counted;
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.FolderRenameChanged -= Counted;
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private void Counted() => _changes += 1;

    private static string Wording(string key) =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]![key]!.ToString();

    /// <summary>What the menus enable on <paramref name="row"/> of ICS3U, with the facts <c>SituationFor</c> reads for the hold.</summary>
    private IReadOnlySet<Item> EnabledOn(Row row) =>
        SubjectMenuRules.Enabled(new SubjectMenuRules.Situation
        {
            HasFolder = true,
            Row = row,
            StructuralHold = CourseActivity.StructuralHoldOn(row, _folder, "ICS3U"),
            FolderRenameUnderWay = CourseActivity.FolderRenameUnderWayOn(row, _folder, "ICS3U"),
        });

    /// <summary>As <see cref="EnabledOn"/>, with a start-of-the-year undo held and a links checklist waiting, so all four of #1067's items can show.</summary>
    private IReadOnlySet<Item> EnabledWithUndoAndLinksOn(Row row) =>
        SubjectMenuRules.Enabled(new SubjectMenuRules.Situation
        {
            HasFolder = true,
            Row = row,
            StructuralHold = CourseActivity.StructuralHoldOn(row, _folder, "ICS3U"),
            FolderRenameUnderWay = CourseActivity.FolderRenameUnderWayOn(row, _folder, "ICS3U"),
            HasStartOfYearUndo = true,
            HasLinksOffer = true,
        });

    // 1. The reason: the rename first, by key.

    // The menu reason is pinned beside the rename's other sentences
    // (SpecialFolderRenamerTests.TheRenameSentencesAreTheContractsOwnByKey, #899 W8b-19b3).

    [Fact]
    public void BusyReasonSaysTheRenameFirstWhileAClaimHolds()
    {
        using var publish = CourseActivity.BeginPublish(_folder, "ICS3U", 1);
        var lease = PreviewLeases.Take(_folder, "ICS3U", 2);
        try
        {
            var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
            Assert.NotNull(claim);
            Assert.Equal(Wording("renameFolderUnderWayMenuReason"), CourseActivity.BusyReason(_folder, "ICS3U"));
            Assert.Null(CourseActivity.BusyReason(_folder, "MPM2D"));

            claim!.Dispose();
            Assert.Equal("Available once preview and deploy complete", CourseActivity.BusyReason(_folder, "ICS3U"));
        }
        finally
        {
            PreviewLeases.Release(lease);
        }
    }

    [Fact]
    public void BusyReasonIsTheRenameAloneWhenNothingElseHolds()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.Equal(Wording("renameFolderUnderWayMenuReason"), CourseActivity.BusyReason(_folder, "ICS3U"));
        claim!.Dispose();
        Assert.Null(CourseActivity.BusyReason(_folder, "ICS3U"));
    }

    // 1b. The section menu's start-of-the-year group (#1067 W3, the mac's
    // SidebarView.whyTheStartOfYearGroupWaits, M2): the rename first, then a
    // deploy of the course; nothing else greys it.

    [Fact]
    public void TheStartOfYearGroupWaitsWithTheRenameReasonWhileAClaimHolds()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.Equal(Wording("renameFolderUnderWayMenuReason"), CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
        Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "MPM2D"));
        claim!.Dispose();
        Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
    }

    [Fact]
    public void TheStartOfYearGroupSaysTheRenameBeforeADeploy()
    {
        using var publish = CourseActivity.BeginPublish(_folder, "ICS3U", 1);
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.Equal(Wording("renameFolderUnderWayMenuReason"), CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
        claim!.Dispose();
        Assert.Equal(CourseActivity.AvailableOnceDeployCompleted, CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
    }

    [Fact]
    public void TheStartOfYearGroupWaitsForADeployOfTheCourse()
    {
        using (CourseActivity.BeginPublish(_folder, "ICS3U", 2))
        {
            Assert.Equal(CourseActivity.AvailableOnceDeployCompleted, CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
            Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "MPM2D"));
        }
        Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
    }

    [Fact]
    public void TheStartOfYearGroupIsFreeWhenNeitherHolds_APreviewIncluded()
    {
        Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
        var lease = PreviewLeases.Take(_folder, "ICS3U", 1);
        try
        {
            Assert.Null(CourseActivity.StartOfYearGroupWaits(_folder, "ICS3U"));
        }
        finally
        {
            PreviewLeases.Release(lease);
        }
    }

    // #1067 W4: the course menu's Copy a Page waits for a Rename folder of
    // the course only (Russell, 2026-12-11: greyed, its own line under it).

    [Fact]
    public void CopyAPageWaitsWithTheRenameReasonWhileAClaimHolds()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.Equal(Wording("renameFolderUnderWayMenuReason"), CourseActivity.CopyAPageWaits(_folder, "ICS3U"));
        Assert.Null(CourseActivity.CopyAPageWaits(_folder, "MPM2D"));
        claim!.Dispose();
        Assert.Null(CourseActivity.CopyAPageWaits(_folder, "ICS3U"));
    }

    [Fact]
    public void CopyAPageIsFreeDuringAPreviewOrADeploy()
    {
        var lease = PreviewLeases.Take(_folder, "ICS3U", 1);
        try
        {
            using (CourseActivity.BeginPublish(_folder, "ICS3U", 2))
                Assert.Null(CourseActivity.CopyAPageWaits(_folder, "ICS3U"));
        }
        finally
        {
            PreviewLeases.Release(lease);
        }
    }

    [Fact]
    public void TheCourseMenuGreysCopyAPageWithItsOwnLineDirectlyUnderIt()
    {
        string sidebar = Squeezed(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")));
        int menuStart = sidebar.IndexOf("private MenuFlyout CourseMenu(Course course)", StringComparison.Ordinal);
        Assert.True(menuStart >= 0, "the course menu is gone");
        int menuEnd = sidebar.IndexOf("return menu;", menuStart, StringComparison.Ordinal);
        Assert.True(menuEnd > menuStart, "the course menu's end was not found");
        string courseMenu = sidebar.Substring(menuStart, menuEnd - menuStart);

        Assert.Contains("menu.Items.Add(copyPageItem); menu.Items.Add(copyPageNote);", courseMenu);

        int opening = courseMenu.IndexOf("ReadsAgainWhileOpen(menu, () =>", StringComparison.Ordinal);
        Assert.True(opening >= 0, "the course menu no longer reads its state when it opens");
        string whenItOpens = courseMenu.Substring(opening);
        Assert.Contains("CourseActivity.CopyAPageWaits(folder, course.Code)", whenItOpens);
        Assert.Contains("copyPageItem.IsEnabled = copyWaits is null;", whenItOpens);
        Assert.Contains("copyPageNote.Visibility = copyWaits is null ? Visibility.Collapsed : Visibility.Visible;", whenItOpens);
    }

    // 2. The items the mac greys, and only those.

    [Fact]
    public void RenameAndAddSectionAreGreyedOnTheCourseAndSectionRowsWhileAClaimHolds()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        foreach (Row row in new[] { Row.Course, Row.Section })
        {
            var enabled = EnabledOn(row);
            Assert.DoesNotContain(Item.Rename, enabled);
            Assert.DoesNotContain(Item.AddSection, enabled);
            // Back Up Now only reads the course: not held.
            Assert.Contains(Item.BackUpNow, enabled);
        }

        claim!.Dispose();
        foreach (Row row in new[] { Row.Course, Row.Section })
        {
            Assert.Contains(Item.Rename, EnabledOn(row));
            Assert.Contains(Item.AddSection, EnabledOn(row));
        }
    }

    // #1067 (Russell, 2026-12-07: "Yes, grey them too."): the four wait for
    // the rename through folderRenameUnderWay, and are live again when it ends.

    [Fact]
    public void TheRenameFactFollowsTheClaimOnTheCourseAndSectionRowsOnly()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.True(CourseActivity.FolderRenameUnderWayOn(Row.Course, _folder, "ICS3U"));
        Assert.True(CourseActivity.FolderRenameUnderWayOn(Row.Section, _folder, "ICS3U"));
        Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Backup, _folder, "ICS3U"));
        Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Archived, _folder, "ICS3U"));
        Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Course, _folder, "MPM2D"));

        claim!.Dispose();
        Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Course, _folder, "ICS3U"));
        Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Section, _folder, "ICS3U"));
    }

    [Fact]
    public void APreviewAndADeployWithoutARenameSetNoRenameFact()
    {
        using var publish = CourseActivity.BeginPublish(_folder, "ICS3U", 1);
        var lease = PreviewLeases.Take(_folder, "ICS3U", 2);
        try
        {
            Assert.True(CourseActivity.StructuralHoldOn(Row.Course, _folder, "ICS3U"));
            Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Course, _folder, "ICS3U"));
            Assert.False(CourseActivity.FolderRenameUnderWayOn(Row.Section, _folder, "ICS3U"));
        }
        finally
        {
            PreviewLeases.Release(lease);
        }
    }

    [Fact]
    public void GetReadyItsUndoLinksAndCopyAPageAreGreyedWhileAClaimHoldsAndLiveWhenItEnds()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.DoesNotContain(Item.CopyAPage, EnabledWithUndoAndLinksOn(Row.Course));
        var section = EnabledWithUndoAndLinksOn(Row.Section);
        Assert.DoesNotContain(Item.CopyAPage, section);
        Assert.DoesNotContain(Item.GetReadyForTheStartOfTheYear, section);
        Assert.DoesNotContain(Item.UndoGettingReady, section);
        Assert.DoesNotContain(Item.PublishPagesLinksLeadTo, section);

        claim!.Dispose();
        Assert.Contains(Item.CopyAPage, EnabledWithUndoAndLinksOn(Row.Course));
        section = EnabledWithUndoAndLinksOn(Row.Section);
        Assert.Contains(Item.CopyAPage, section);
        Assert.Contains(Item.GetReadyForTheStartOfTheYear, section);
        Assert.Contains(Item.UndoGettingReady, section);
        Assert.Contains(Item.PublishPagesLinksLeadTo, section);
    }

    [Fact]
    public void RestoreFromBackupIsGreyedOnTheCoursesBackupRowWhileAClaimHolds()
    {
        Assert.Contains(Item.RestoreFromBackup, EnabledOn(Row.Backup));
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.DoesNotContain(Item.RestoreFromBackup, EnabledOn(Row.Backup));
        Assert.Contains(Item.DeleteBackup, EnabledOn(Row.Backup));
        claim!.Dispose();
        Assert.Contains(Item.RestoreFromBackup, EnabledOn(Row.Backup));
    }

    [Fact]
    public void RestoreFromArchiveIsGreyedOnTheCoursesArchivedRowWhileAClaimHolds()
    {
        Assert.Contains(Item.RestoreFromArchive, EnabledOn(Row.Archived));
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.DoesNotContain(Item.RestoreFromArchive, EnabledOn(Row.Archived));
        Assert.Contains(Item.DeleteArchive, EnabledOn(Row.Archived));
        claim!.Dispose();
        Assert.Contains(Item.RestoreFromArchive, EnabledOn(Row.Archived));
    }

    [Fact]
    public void ARenameOfAnotherCourseGreysNothingHere()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "MPM2D");
        Assert.Contains(Item.Rename, EnabledOn(Row.Course));
        Assert.Contains(Item.CopyAPage, EnabledWithUndoAndLinksOn(Row.Course));
        Assert.Contains(Item.GetReadyForTheStartOfTheYear, EnabledWithUndoAndLinksOn(Row.Section));
        Assert.Contains(Item.RestoreFromBackup, EnabledOn(Row.Backup));
        Assert.Contains(Item.RestoreFromArchive, EnabledOn(Row.Archived));
        claim!.Dispose();
    }

    // 3. The change notice: once on begin, swap and end; never for a refusal.

    [Fact]
    public void TheChangeNoticeIsRaisedOnceOnBeginOnceOnSwapAndOnceOnEnd()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.Equal(1, _changes);

        Assert.Null(CourseActivity.BeginFolderRename(_folder, "ICS3U"));
        Assert.Equal(1, _changes);

        Assert.True(CourseActivity.RenameSwapBegins(claim!));
        Assert.Equal(2, _changes);
        Assert.True(CourseActivity.FolderRenameSwapBegins(claim!));
        Assert.Equal(2, _changes);

        claim!.Dispose();
        Assert.Equal(3, _changes);
        claim.Dispose();
        Assert.Equal(3, _changes);
        Assert.False(CourseActivity.FolderRenameSwapBegins(claim));
        Assert.Equal(3, _changes);
    }

    [Fact]
    public void TheChangeNoticeIsRaisedWhenAClaimEndsBeforeItsSwap()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        claim!.Dispose();
        Assert.Equal(2, _changes);
        Assert.False(CourseActivity.CourseIsRenamingAFolder(_folder, "ICS3U"));
    }

    /// <summary>
    /// #1067 W1 (review, LOW 2): the window sets the fact from the claim on
    /// the course or section row's own course, and re-applies its menus when
    /// a claim begins or ends. A guard: green at W2's head.
    /// </summary>
    [Fact]
    public void TheWindowSetsTheRenameFactFromTheRowsCourseAndRedrawsOnTheNotice()
    {
        string menus = Squeezed(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.Menus.cs")));
        Assert.Contains("FolderRenameUnderWay = folder is not null && course is not null && CourseActivity.FolderRenameUnderWayOn(row, folder, course.Code),", menus);
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.xaml.cs"));
        Assert.Contains("CourseActivity.FolderRenameChanged += ActivityChanged;", window);
    }

    /// <summary>
    /// #1067 W3 (review, MEDIUM 1): a section's right-click menu puts the
    /// links checklist, Get Ready and its Undo in the one group, and the
    /// group's Opening greys every item in it on the one decision. The UI
    /// test's course has no links offer and no held undo, so it sees only Get
    /// Ready; this pins the other two. A guard: green at W3's head; its
    /// must-fail rows drop each of the two from the group.
    /// </summary>
    [Fact]
    public void TheSectionMenuGreysTheLinksChecklistGetReadyAndItsUndoOnOneDecision()
    {
        string sidebar = Squeezed(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")));
        int groupStart = sidebar.IndexOf("var startOfYearGroup = new List<MenuFlyoutItem>();", StringComparison.Ordinal);
        Assert.True(groupStart >= 0, "the section menu's start-of-year group is gone");
        int groupEnd = sidebar.IndexOf("return menu;", groupStart, StringComparison.Ordinal);
        Assert.True(groupEnd > groupStart, "the section menu's end was not found after its group");
        string sectionMenu = sidebar.Substring(groupStart, groupEnd - groupStart);

        Assert.Contains("startOfYearGroup.Add(linksItem);", sectionMenu);
        Assert.Contains("startOfYearGroup.Add(getReadyItem);", sectionMenu);
        Assert.Contains("startOfYearGroup.Add(undoItem);", sectionMenu);

        int opening = sectionMenu.IndexOf("ReadsAgainWhileOpen(menu, () =>", StringComparison.Ordinal);
        Assert.True(opening >= 0, "the section menu no longer reads the group when it opens");
        string whenItOpens = sectionMenu.Substring(opening);
        Assert.Contains("CourseActivity.StartOfYearGroupWaits(folder, course.Code)", whenItOpens);
        Assert.Contains("foreach (var item in startOfYearGroup) item.IsEnabled = waits is null;", whenItOpens);
    }

    /// <summary>The text with every run of white space made one space.</summary>
    private static string Squeezed(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
}
