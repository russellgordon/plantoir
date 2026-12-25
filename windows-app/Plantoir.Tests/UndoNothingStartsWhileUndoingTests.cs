using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;

namespace Plantoir.Tests;

/// <summary>
/// #949 E2b (the mac's u7-12b, <c>UndoNothingStartsWhileUndoingTests</c>):
/// while an Undo or Redo of this copy moves a section, nothing in this copy
/// starts there. Its Preview, Deploy and other items are greyed, a sibling
/// section's are not; while it moves a whole course, the course's Rename,
/// Restore, Back Up Now and Save too. Greyed only, with no sentence, and
/// given back by an event when the move ends. Each greyed case first shows
/// the item offered.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoNothingStartsWhileUndoingTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-nothing-starts-while-undoing-");

    private int _changes;

    // MARK: - Initializer

    public UndoNothingStartsWhileUndoingTests()
    {
        CourseActivity.Reset();
        // A course in a test sits inside the working folder's courses folder.
        Directory.CreateDirectory(Path.Combine(_folder, "courses", Code, "section1"));
        Directory.CreateDirectory(Path.Combine(_folder, "courses", Code, "section2"));
        CourseActivity.UndoHoldsChanged += Counted;
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.UndoHoldsChanged -= Counted;
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private void Counted() => Interlocked.Increment(ref _changes);

    private static string WindowsSource(params string[] parts)
    {
        var all = new List<string> { ContractLoader.RepositoryRoot, "windows-app" };
        foreach (string part in parts) all.Add(part);
        return File.ReadAllText(Path.Combine(all.ToArray()));
    }

    /// <summary>
    /// What the menus enable on <paramref name="row"/> (section <paramref name="section"/>
    /// on a section row), with the section window's buttons
    /// offered, folded as the window folds it.
    /// </summary>
    private IReadOnlySet<Item> EnabledOn(Row row, int? section)
    {
        var situation = new SubjectMenuRules.Situation
        {
            HasFolder = true,
            Row = row,
            PreviewButtonEnabled = true,
            DeployButtonEnabled = true,
            PreviewIsRunning = true,
        };
        bool theSectionIsUndone = row == Row.Section && CourseActivity.SectionIsBeingUndone(_folder, Code, section);
        return SubjectMenuRules.Enabled(SubjectMenuRules.WhileUndoing(situation,
            CourseActivity.CourseIsBeingUndone(_folder, Code), theSectionIsUndone));
    }

    private static readonly Item[] SectionItems =
    {
        Item.Preview, Item.Deploy, Item.RebuildPreview, Item.PublishPages, Item.HidePages, Item.AddClass,
        Item.GetReadyForTheStartOfTheYear, Item.RemoveSection,
        Item.SectionReviseWithClaude, Item.SectionReviseWithCodex, Item.SectionReviseWithCopilot, Item.SectionReviseWithLocalAssistant,
    };

    private static readonly Item[] CourseItems =
    {
        Item.Rename, Item.AddSection, Item.KeepACopyForReference, Item.BackUpNow, Item.RemoveCourse,
    };

    [Fact]
    public void PreviewAndDeployAreGreyedForTheSectionBeingUndone()
    {
        var before = EnabledOn(Row.Section, 1);
        Assert.Contains(Item.Preview, before);
        Assert.Contains(Item.Deploy, before);

        var lease = new UndoStepLease(_folder, Code, 1);
        CourseActivity.BeginUndoMove(lease);
        try
        {
            Assert.True(CourseActivity.SectionIsBeingUndone(_folder, Code, 1));
            var during = EnabledOn(Row.Section, 1);
            Assert.DoesNotContain(Item.Preview, during);
            Assert.DoesNotContain(Item.Deploy, during);
        }
        finally
        {
            CourseActivity.EndUndoMove(lease);
        }
    }

    [Fact]
    public void EveryOtherItemOfTheSectionBeingUndoneIsGreyed()
    {
        var before = EnabledOn(Row.Section, 1);
        foreach (Item item in SectionItems) Assert.Contains(item, before);

        var lease = new UndoStepLease(_folder, Code, 1);
        CourseActivity.BeginUndoMove(lease);
        try
        {
            var during = EnabledOn(Row.Section, 1);
            foreach (Item item in SectionItems) Assert.DoesNotContain(item, during);
        }
        finally
        {
            CourseActivity.EndUndoMove(lease);
        }
    }

    [Fact]
    public void ASiblingSectionStaysFree()
    {
        var lease = new UndoStepLease(_folder, Code, 1);
        CourseActivity.BeginUndoMove(lease);
        try
        {
            Assert.False(CourseActivity.SectionIsBeingUndone(_folder, Code, 2));
            var sibling = EnabledOn(Row.Section, 2);
            foreach (Item item in SectionItems) Assert.Contains(item, sibling);
        }
        finally
        {
            CourseActivity.EndUndoMove(lease);
        }
    }

    [Fact]
    public void AMoveOfTheWholeCourseGreysItsCourseItemsAndEverySection()
    {
        var courseBefore = EnabledOn(Row.Course, null);
        foreach (Item item in CourseItems) Assert.Contains(item, courseBefore);
        Assert.Contains(Item.Preview, EnabledOn(Row.Section, 2));

        var lease = new UndoStepLease(_folder, Code, null);
        CourseActivity.BeginUndoMove(lease);
        try
        {
            Assert.True(CourseActivity.CourseIsBeingUndone(_folder, Code));
            Assert.True(CourseActivity.SectionIsBeingUndone(_folder, Code, 2));
            var courseDuring = EnabledOn(Row.Course, null);
            foreach (Item item in CourseItems) Assert.DoesNotContain(item, courseDuring);
            Assert.DoesNotContain(Item.Preview, EnabledOn(Row.Section, 2));
            Assert.DoesNotContain(Item.RestoreFromBackup, EnabledOn(Row.Backup, null));
        }
        finally
        {
            CourseActivity.EndUndoMove(lease);
        }
    }

    [Fact]
    public void ARestoreFromABackupIsOfferedBeforeTheMove()
    {
        Assert.Contains(Item.RestoreFromBackup, EnabledOn(Row.Backup, null));
    }

    [Fact]
    public void AnotherFoldersCourseOfTheSameCodeIsNotUndone()
    {
        string other = RunOwnedTempFolders.Create("plantoir-nothing-starts-other-");
        var lease = new UndoStepLease(other, Code, null);
        CourseActivity.BeginUndoMove(lease);
        try
        {
            Assert.False(CourseActivity.CourseIsBeingUndone(_folder, Code));
            Assert.Contains(Item.Preview, EnabledOn(Row.Section, 1));
        }
        finally
        {
            CourseActivity.EndUndoMove(lease);
            try { Directory.Delete(other, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TheItemsComeBackByAnEventWhenTheMoveEnds()
    {
        var lease = new UndoStepLease(_folder, Code, 1);
        CourseActivity.BeginUndoMove(lease);
        Assert.DoesNotContain(Item.Preview, EnabledOn(Row.Section, 1));
        int before = Volatile.Read(ref _changes);
        CourseActivity.EndUndoMove(lease);
        Assert.True(Volatile.Read(ref _changes) > before);
        Assert.False(CourseActivity.SectionIsBeingUndone(_folder, Code, 1));
        Assert.Contains(Item.Preview, EnabledOn(Row.Section, 1));
    }

    [Fact]
    public void TheWindowFoldsTheUndoIntoEveryMenuAndRedrawsOnItsEvent()
    {
        string menus = WindowsSource("Plantoir", "MainWindow.Menus.cs");
        Assert.Contains("SubjectMenuRules.WhileUndoing(", menus);
        Assert.Contains("CourseActivity.SectionIsBeingUndone(", menus);
        Assert.Contains("CourseActivity.CourseIsBeingUndone(", menus);
        string window = WindowsSource("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.UndoHoldsChanged += ActivityChanged;", window);
        Assert.Contains("CourseActivity.UndoHoldsChanged -= ActivityChanged;", window);
    }

    [Fact]
    public void TheSectionWindowGreysItsButtonsAndRefusesTheClickSilently()
    {
        string view = WindowsSource("Plantoir", "Views", "SectionDetailView.xaml.cs");
        Assert.Contains("CourseActivity.UndoHoldsChanged += OnUndoHoldsChanged;", view);
        Assert.Contains("CourseActivity.UndoHoldsChanged -= OnUndoHoldsChanged;", view);
        Assert.Contains("bool undoing = ThisSectionIsBeingUndone;", view);
        Assert.Contains("SectionButtons.Deploy(DeployIsUnderWay || _isReadingTheTokens, heldElsewhere, notReady, renaming, copying || undoing || away,", view);
        Assert.Contains("SectionButtons.Preview(running, IsBusy, building, notReady, renaming, copying || undoing || away,", view);
        Assert.Contains("CourseActivity.SectionIsBeingUndone(", view);
    }

    /// <summary>A change made in Course Settings waits for the Undo (#986), and is written once it ends.</summary>
    [Fact]
    public async Task AChangeInCourseSettingsWaitsWhileAnyPartOfTheCourseIsUndone()
    {
        Assert.Null(CourseActivity.UntilNothingElseChangesTheCourse(_folder, Code));
        var lease = new UndoStepLease(_folder, Code, 1);
        CourseActivity.BeginUndoMove(lease);
        Task? waits;
        try
        {
            waits = CourseActivity.UntilNothingElseChangesTheCourse(_folder, Code);
            Assert.NotNull(waits);
            Assert.False(waits!.IsCompleted);
        }
        finally { CourseActivity.EndUndoMove(lease); }
        await waits.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// The sidebar course row's own menu (E2b's leftover, #949 E3): Rename,
    /// Add Section, Back Up Now and Keep a Copy wait while an Undo of this copy
    /// moves any part of the course, by the menu bar's own rule for that row
    /// (which folds an Undo in), read again on the Undo's event.
    /// </summary>
    [Fact]
    public void TheCourseRowsOwnMenuGreysWhileTheCourseIsUndone()
    {
        string pane = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        int start = pane.IndexOf("private MenuFlyout CourseMenu(Course course)", StringComparison.Ordinal);
        int end = pane.IndexOf("private void ReviseWithClaude", start, StringComparison.Ordinal);
        string courseMenu = pane.Substring(start, end - start);
        foreach (string item in new[] { "Rename", "AddSection", "BackUpNow", "KeepACopyForReference" })
            Assert.Contains("Ruled(ruled, SubjectMenuRules.Item." + item + ",", courseMenu);
        Assert.Contains("ReadsTheRuleWhileOpen(menu, row, ruled);", courseMenu);
        var undone = SubjectMenuRules.Enabled(SubjectMenuRules.WhileUndoing(
            new SubjectMenuRules.Situation { HasFolder = true, Row = SubjectMenuRules.Row.Course }, aPartOfTheCourseIsUndone: true, theSectionIsUndone: false));
        foreach (var item in new[] { SubjectMenuRules.Item.Rename, SubjectMenuRules.Item.AddSection, SubjectMenuRules.Item.BackUpNow, SubjectMenuRules.Item.KeepACopyForReference })
            Assert.DoesNotContain(item, undone);
        string menus = WindowsSource("Plantoir", "Views", "SidebarPane.Menus.cs");
        Assert.Contains("CourseActivity.UndoHoldsChanged += Changed;", menus);
        Assert.Contains("CourseActivity.UndoHoldsChanged -= Changed;", menus);
    }
}
