using Plantoir.Core.Assist;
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

    // 1b. Copy a Page only reads the course: a preview and a deploy leave it live (#1067 W4).

    [Fact]
    public void CopyAPageIsFreeDuringAPreviewOrADeploy()
    {
        var lease = PreviewLeases.Take(_folder, "ICS3U", 1);
        try
        {
            using (CourseActivity.BeginPublish(_folder, "ICS3U", 2))
                Assert.Contains(Item.CopyAPage, EnabledWithUndoAndLinksOn(Row.Course));
        }
        finally
        {
            PreviewLeases.Release(lease);
        }
    }

    /// <summary>The course row's own menu is the menu bar's rule for that row, Copy a Page among its items (rulings 209.18 and 209.19; no reason line since #1014).</summary>
    [Fact]
    public void TheCourseRowsMenuReadsTheMenuBarsRule()
    {
        string courseMenu = MenuNamed("private MenuFlyout CourseMenu(Course course)");
        foreach (string item in new[] { "Rename", "AddSection", "BackUpNow", "KeepACopyForReference", "CopyAPage" })
            Assert.Contains("Ruled(ruled, SubjectMenuRules.Item." + item + ", ", courseMenu);
        Assert.Contains("ReadsTheRuleWhileOpen(menu, row, ruled);", courseMenu);
        Assert.DoesNotContain("IsEnabled = false", courseMenu);
    }

    private static string MenuNamed(string signature)
    {
        string sidebar = Squeezed(File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs")));
        int start = sidebar.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " is gone");
        int end = sidebar.IndexOf("return menu;", start, StringComparison.Ordinal);
        Assert.True(end > start, signature + ": its end was not found");
        return sidebar.Substring(start, end - start);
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
    public void GetReadyLinksAndCopyAPageAreGreyedWhileAClaimHoldsAndLiveWhenItEnds()
    {
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.DoesNotContain(Item.CopyAPage, EnabledWithUndoAndLinksOn(Row.Course));
        var section = EnabledWithUndoAndLinksOn(Row.Section);
        Assert.DoesNotContain(Item.CopyAPage, section);
        Assert.DoesNotContain(Item.GetReadyForTheStartOfTheYear, section);
        Assert.DoesNotContain(Item.PublishPagesLinksLeadTo, section);

        claim!.Dispose();
        Assert.Contains(Item.CopyAPage, EnabledWithUndoAndLinksOn(Row.Course));
        section = EnabledWithUndoAndLinksOn(Row.Section);
        Assert.Contains(Item.CopyAPage, section);
        Assert.Contains(Item.GetReadyForTheStartOfTheYear, section);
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
    /// #1067 W3 (review, MEDIUM 1), and ruling 209.18: a section's right-click
    /// menu takes the links checklist, Get Ready and the assistant's functions
    /// from the menu bar's one rule. The UI test's course has no links offer,
    /// so it sees only Get Ready; this pins the other.
    /// </summary>
    [Fact]
    public void TheSectionRowsMenuReadsTheMenuBarsRule()
    {
        string sectionMenu = MenuNamed("private MenuFlyout SectionMenu(Course course, int number)");
        Assert.Contains("Ruled(ruled, SubjectMenuRules.Item.PublishPagesLinksLeadTo, linksItem)", sectionMenu);
        Assert.Contains("Ruled(ruled, SubjectMenuRules.Item.GetReadyForTheStartOfTheYear, getReadyItem)", sectionMenu);
        Assert.Contains("ReadsTheRuleWhileOpen(menu, row, ruled);", sectionMenu);
        Assert.DoesNotContain("undoItem", sectionMenu);
        Assert.DoesNotContain("IsEnabled = false", sectionMenu);
    }

    /// <summary>Ruling 209.18: the eight functions wait for a folder rename of the course, and are live again when it ends.</summary>
    [Fact]
    public void TheEightFunctionsWaitForTheRename()
    {
        Item[] eight = [Item.PublishPages, Item.HidePages, Item.PublishClassForADate, Item.AddClass, Item.MakeRoomForClasses, Item.ReDateClasses, Item.ClassDates, Item.RollOverToANewYear];
        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        var during = EnabledOn(Row.Section);
        foreach (Item one in eight) Assert.DoesNotContain(one, during);
        claim!.Dispose();
        var after = EnabledOn(Row.Section);
        foreach (Item one in eight) Assert.Contains(one, after);
    }

    /// <summary>
    /// Ruling 282.1: why the Rename Folder sheet's Rename waits, in the Mac's
    /// words and its order (<c>whyAFolderRenameWaits</c>): a folder of the
    /// course, the course, a restore, its Unit word, a copy.
    /// </summary>
    [Fact]
    public void RenameFolderSaysWhyItWaitsInTheMacsWords()
    {
        string? Why() => CourseActivity.FolderRenameWaits(_folder, "ICS3U");
        const string copy = "A copy of ICS3U is being saved in Plantoir. Wait for that to finish, then try again.";

        Assert.Null(Why());
        // A copy is said last, so one is held under each of the others.
        using (CourseActivity.BeginCopy(_folder, "ICS3U"))
        {
            Assert.Equal(copy, Why());
            using (CourseActivity.BeginFolderRename(_folder, "ICS3U"))
                Assert.Equal("A folder in ICS3U is being renamed right now. Try again once the rename has finished.", Why());
            using (CourseActivity.BeginCourseRename(_folder, "ICS3U", "ICS4U"))
                Assert.Equal("ICS3U is being renamed right now. Try again once the rename has finished.", Why());
            using (CourseActivity.BeginRestore(_folder, "ICS3U"))
                Assert.Equal("Available once the course restore has finished", Why());
            using (CourseActivity.BeginUnitWordRename(_folder, "ICS3U"))
                Assert.Equal("Available once the Unit word has been renamed", Why());
        }
        Assert.Null(Why());

        // Another program's copy, which only its lease tells of. The lease is
        // another process's: one of this process's own is never in its way.
        using var other = StrangerProcess.Start();
        try
        {
            string activity = Path.Combine(Workspace.CoursesDirectory(_folder), ".internal", "activity");
            Directory.CreateDirectory(activity);
            string lease = Path.Combine(activity, $"ICS3U.{WorkLease.Copying}.{other.Id}.lease");
            File.WriteAllText(lease, $"{other.Id}\n{other.ProcessName}\n2026-10-01T10:29:00.0000000Z\n");
            Assert.Equal(copy, Why());
            File.Delete(lease);
            Assert.Null(Why());
        }
        finally
        {
            try { other.Kill(); other.WaitForExit(); } catch { }
        }
        using (CourseActivity.BeginFolderRename(_folder, "MPM2D")) Assert.Null(Why());
    }

    /// <summary>The text with every run of white space made one space.</summary>
    private static string Squeezed(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");
}
