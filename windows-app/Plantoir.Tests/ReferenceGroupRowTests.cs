using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Item = Plantoir.Core.Models.SubjectMenuRules.Item;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;
using Kind = Plantoir.Core.Models.SubjectMenuRules.GroupKind;

namespace Plantoir.Tests;

/// <summary>
/// Rulings 209.17 to 209.19, 210 and 211.1 (#1014, #1152): a group's row on
/// the Reference Courses shelf is selected like any other, every command acts
/// on exactly the row selected or right-clicked, and one that cannot is grey
/// in the menu bar and left out of a right-click's menu. The window's half is
/// read as source: this suite cannot open one.
/// </summary>
public sealed class ReferenceGroupRowTests
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly DateOnly Today = new(2026, 9, 20);

    private static readonly ReferenceShelf.Place[] EveryPlace =
        [new ReferenceShelf.Place.Year(2025), new ReferenceShelf.Place.NoYear(), new ReferenceShelf.Place.Made("g-1")];

    // ---- Helpers -------------------------------------------------------------------

    private static string Source(params string[] parts) =>
        System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])), @"\s+", " ");

    private static string Between(string text, string from, string to)
    {
        int start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, from + " is gone");
        int end = text.IndexOf(to, start + from.Length, StringComparison.Ordinal);
        Assert.True(end > start, "the end of " + from + " was not found");
        return text[start..end];
    }

    /// <summary>The groups drawn for one 2025 course, one with no year, and an empty group the teacher made.</summary>
    private static List<ReferenceShelf.Group> Drawn(string? filter = null, string madeName = "From colleagues")
    {
        static Course Shelved(string folder, int? year) =>
            new(folder, Path.Combine(Path.GetTempPath(), "shelf", "courses", folder), CourseConfiguration.FromDictionary(new JObject
            {
                ["course_code"] = folder, ["kept_for_reference"] = true, ["reference_school_year"] = year, ["section_numbers"] = new JArray(1),
            }));
        var arrangement = ReferenceShelf.Read(System.Text.Encoding.UTF8.GetBytes(
            "{\"version\": 1, \"groups\": [{\"id\": \"g-1\", \"name\": \"" + madeName + "\"}], \"placements\": {}}")).Arrangement;
        return ReferenceGroupActions.GroupsToDraw([Shelved("ICS3U-2025", 2025), Shelved("MPM2D-old", null)], arrangement, filter, Today).ToList();
    }

    private static SidebarSelection.ReferenceGroup RowOf(ReferenceShelf.Place place) => new(ReferenceGroupActions.SelectionId(place));

    // ---- What a selected group is ----------------------------------------------------

    [Fact]
    public void EveryGroupIsStoredByItsIdAndReadBack()
    {
        Assert.Equal(["year-2025", "other", "made-g-1"], EveryPlace.Select(ReferenceGroupActions.SelectionId).ToList());
        foreach (var place in EveryPlace) Assert.Equal(RowOf(place), SidebarSelection.Parse(RowOf(place).Serialized));
        Assert.Equal("referenceGroup|made-g-1", RowOf(EveryPlace[2]).Serialized);
    }

    [Fact]
    public void ASelectionNamesItsOwnGroupAndARenameKeepsIt()
    {
        foreach (var place in EveryPlace) Assert.Equal(place, ReferenceGroupActions.Named(RowOf(place), Drawn())?.Place);
        Assert.Equal("Shared with me", ReferenceGroupActions.Named(RowOf(EveryPlace[2]), Drawn(madeName: "Shared with me"))?.Title);
    }

    /// <summary>A group nobody can see is never acted on: under a folded heading, narrowed away by the filter, or gone. Nor is a course's group the group selected.</summary>
    [Fact]
    public void AGroupNotOnScreenIsNoGroup()
    {
        Assert.NotNull(ReferenceGroupActions.OnScreen(RowOf(EveryPlace[2]), Drawn(), headingIsOpen: true));
        Assert.Null(ReferenceGroupActions.OnScreen(RowOf(EveryPlace[2]), Drawn(), headingIsOpen: false));
        Assert.Null(ReferenceGroupActions.OnScreen(RowOf(EveryPlace[2]), Drawn(filter: "ICS"), headingIsOpen: true));
        Assert.Null(ReferenceGroupActions.OnScreen(new SidebarSelection.ReferenceGroup("made-gone"), Drawn(), headingIsOpen: true));
        Assert.Null(ReferenceGroupActions.OnScreen(new SidebarSelection.CourseItem("ICS3U-2025"), Drawn(), headingIsOpen: true));
        Assert.Null(ReferenceGroupActions.OnScreen(null, Drawn(), headingIsOpen: true));
    }

    [Fact]
    public void TheMenusKnowEachKindOfGroup()
    {
        Assert.Equal([Kind.Year, Kind.NoYear, Kind.Made], EveryPlace.Select(place => ReferenceGroupActions.KindOf(place)).ToList());
        Assert.Equal(Kind.None, ReferenceGroupActions.KindOf(null));
        // Rename Group… where the group's own menu offers it, and nowhere else.
        foreach (var place in EveryPlace)
        {
            var live = SubjectMenuRules.Enabled(new SubjectMenuRules.Situation { HasFolder = true, Row = Row.ReferenceGroup, GroupKind = ReferenceGroupActions.KindOf(place) });
            Assert.Equal(ReferenceGroupActions.MayBeRenamed(place), live.Contains(Item.RenameGroup));
            Assert.Equal(place is ReferenceShelf.Place.Made, live.Contains(Item.RemoveGroup));
        }
    }

    /// <summary>Rebuild Preview is grey while a copy of the course is saved or a folder rename runs, where it used to beep.</summary>
    [Fact]
    public void RebuildPreviewWaitsForACopyARenameAndItsOwnDeploy()
    {
        var previewing = new SubjectMenuRules.Situation { HasFolder = true, Row = Row.Section, PreviewIsRunning = true, PreviewButtonEnabled = true };
        Assert.Contains(Item.RebuildPreview, SubjectMenuRules.Enabled(previewing));
        Assert.Contains(Item.RebuildPreview, SubjectMenuRules.Enabled(previewing with { Deploying = true }));   // a sibling's
        Assert.DoesNotContain(Item.RebuildPreview, SubjectMenuRules.Enabled(previewing with { SectionDeploying = true }));
        Assert.DoesNotContain(Item.RebuildPreview, SubjectMenuRules.Enabled(previewing with { Copying = true }));
        Assert.DoesNotContain(Item.RebuildPreview, SubjectMenuRules.Enabled(previewing with { FolderRenameUnderWay = true }));
    }

    // ---- The window (read as source) ---------------------------------------------------

    /// <summary>The selection follows the tree's own for EVERY kind of row: the arrow keys never raise ItemInvoked, and Remove Group must never act on a row that is not highlighted.</summary>
    [Fact]
    public void EveryRowsSelectionFollowsTheTrees()
    {
        Assert.Contains("Tree.SelectionChanged += Tree_SelectionChanged;", Source("Views", "SidebarPane.xaml.cs"));
        string handler = Between(Source("Views", "SidebarPane.Menus.cs"), "private void Tree_SelectionChanged(", "/// <summary>");
        Assert.Contains("Workspace.Selection = highlighted.Selection;", handler);
        Assert.DoesNotContain("SidebarSelection.", handler);   // no kind of row is told apart
        Assert.Contains("Selection = new SidebarSelection.ReferenceGroup(ReferenceGroupActions.SelectionId(group.Place)),", Source("Views", "SidebarPane.Reference.cs"));
    }

    /// <summary>
    /// A heading ("Backups", "Archived") is not a selection, as on the mac: the
    /// open page and its preview stay when one is clicked or passed with the
    /// arrow keys. Nor is it a row to act on: the commands wait while it is
    /// highlighted, and a click gives the highlight back.
    /// </summary>
    [Fact]
    public void AHeadingIsNotASelectionAndTheOpenPageStays()
    {
        string menus = Source("Views", "SidebarPane.Menus.cs");
        string handler = Between(menus, "private void Tree_SelectionChanged(", "/// <summary>");
        string heading = Between(handler, "if (highlighted.Selection is null ||", "return;");
        Assert.Contains("_window.ApplyMenuEnablement();", heading);
        Assert.DoesNotContain("Workspace.Selection =", handler[..handler.IndexOf("_followingTheTree = true;", StringComparison.Ordinal)]);
        Assert.Contains("internal bool AHeadingIsHighlighted => Tree.SelectedItem is SidebarRow { Selection: null };", menus);
        SidebarSelection open = new SidebarSelection.CourseItem("ICS3U");
        Assert.Null(ChosenCommand.RowToActOn(open, aHeadingIsHighlighted: true));
        Assert.Equal(open, ChosenCommand.RowToActOn(open, aHeadingIsHighlighted: false));
        // The window asks it, for what is greyed and for what is run alike.
        string window = Source("MainWindow.Menus.cs");
        Assert.Contains("RowToActOn => ChosenCommand.RowToActOn(Workspace.Selection, Sidebar.AHeadingIsHighlighted);", window);
        Assert.Contains("CurrentSituation() => SituationFor(RowToActOn);", window);
        Assert.Contains("Invoke(item, run, keyName, RowToActOn);", window);
        string clicked = Between(Source("Views", "SidebarPane.xaml.cs"), "private void Tree_ItemInvoked(", "// ---- Context menus");
        Assert.Contains("is TreeViewItem { FocusState: FocusState.Pointer })", clicked);
        Assert.Contains("HighlightTheSelection(evenFromAHeading: true)", clicked);
    }

    /// <summary>A renamed group's row is made again, and a restored selection was never clicked: the highlight is put back from the selection.</summary>
    [Fact]
    public void TheHighlightIsPutBackWhenARowIsMadeAgainOrTheSelectionChangesElsewhere()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        Assert.Contains("RefreshNoMatches(); // A row made again or moved lost its highlight; tried again once the rows are laid out. HighlightTheSelection();", sidebar);
        Assert.Contains("HighlightTheSelection(evenFromAHeading: true); RefreshMinusButton(_window.CurrentSituation());", sidebar);
        // A row drawn folded is opened, and the highlight tried again, as it is drawn: no timer (#1022).
        string drawn = Between(sidebar, "private void Rows_ContainerContentChanging(", "private void RefreshNoMatches()");
        Assert.Contains("OpenIfItWantsToBe(row); HighlightTheSelection();", drawn);
        Assert.Contains("list.ContainerContentChanging += Rows_ContainerContentChanging;", sidebar);
        Assert.Contains("Tree.SizeChanged += (_, _) => ListenForRowsBeingDrawn();", sidebar);   // a sidebar collapsed at first has no list when it loads
        Assert.DoesNotContain("CreateTimer", sidebar);
        // Never before the row has its node, which would leave it marked selected and never drawn so (#1165).
        string menus = Source("Views", "SidebarPane.Menus.cs");
        Assert.Contains("&& IsInTheTree(selection)", Between(menus, "internal void SelectRow(", "Tree.SelectedItem = row;"));
        Assert.Contains("&& IsInTheTree(selection)", Between(menus, "private void HighlightTheSelection(", "Tree.SelectedItem = target;"));
    }

    /// <summary>Ruling 211.1: a selected group shows exactly what nothing selected shows, with courses in the folder and with none; never "Course Not Found".</summary>
    [Fact]
    public void ASelectedGroupShowsWhatNothingSelectedShows()
    {
        string window = Source("MainWindow.xaml.cs");
        Assert.Contains("switch ((Workspace.Selection is SidebarSelection.ReferenceGroup) ? null : Workspace.Selection)", Between(window, "public void ShowDetailForSelection()", "case SidebarSelection.SectionItem"));
        Assert.Contains("case SidebarSelection.ReferenceGroup group when Sidebar.ReferenceGroupNamed(group) is not null: Workspace.Selection = group; break;", window);
    }

    [Fact]
    public void TheMenuBarActsOnTheSelectedGroupAndAsksObsidianOnlyThen()
    {
        string menus = Source("MainWindow.Menus.cs");
        Assert.Contains("Add(course, ReferenceGroupWording.Wording[\"renameGroupMenuItem\"], \"courseRenameGroup\", Item.RenameGroup); " +
                        "Add(course, ReferenceGroupWording.Wording[\"removeGroupMenuItem\"], \"courseRemoveGroup\", Item.RemoveGroup);", menus);
        Assert.Contains("var group = row == Row.ReferenceGroup ? Sidebar.ReferenceGroupOnScreen(selection) : null;", menus);
        Assert.Contains("GroupHeld = group?.Place is ReferenceShelf.Place.Made made && !Sidebar.MayRemoveGroup(made.Id),", menus);
        Assert.Contains("CourseActivity.SectionIsBeingDeployed(folder, course.Code, deployedIn)", menus);
        string groups = Source("Views", "SidebarPane.ReferenceGroups.cs");
        Assert.Contains("ReferenceGroupActions.OnScreen(selection, GroupsDrawnNow(), headingIsOpen: _referenceGroup is { IsExpanded: true })", groups);
        // Folding or opening any heading rules the menus and − again.
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        Assert.Contains("RefreshSectionsWork(row); if (row.Archived is { IsCourse: true } archivedCourse) _ = ReadTheSectionsOf(archivedCourse); _foldRuling.Ask();", Between(sidebar, "private void Tree_Expanding(", "/// <summary>"));
        Assert.Contains("nor a group what the menus act on. _foldRuling.Ask();", Between(sidebar, "private void Tree_Collapsed(", "public void Attach("));
        Assert.Contains("() => { if (!_window.IsClosed) _window.ApplyMenuEnablement(); });", Between(sidebar, "_foldRuling = new RedrawOnce(", "Tree.AddHandler("));
        string perform = Between(Source("Views", "SidebarPane.Menus.cs"), "internal bool Perform(Item item, SidebarSelection? row)", "if (course is null) return true;");
        Assert.Contains("ReferenceGroupOnScreen(row) is { } renamed", perform);
        Assert.Contains("ReferenceGroupOnScreen(row) is { Place: ReferenceShelf.Place.Made made } removed", perform);
    }

    /// <summary>A right-click acts on the row clicked: it is selected, then the Course menu's own item runs.</summary>
    [Fact]
    public void AGroupsOwnMenuSelectsItsRowAndRunsTheMenuBarsItem()
    {
        string menu = Between(Source("Views", "SidebarPane.ReferenceGroups.cs"), "private MenuFlyout? ReferenceGroupMenu(", "/// <summary>");
        Assert.Contains("if (!ReferenceGroupActions.MayBeRenamed(group.Place) || shelf.Refusal is not null) return null;", menu);
        Assert.Contains("Selecting(row, () => _window.RunFromTheSidebar(SubjectMenuRules.Item.RenameGroup, row))", menu);
        Assert.Contains("AddRemoval(menu, row, SubjectMenuRules.Item.RemoveGroup, Said(\"removeGroupMenuItem\"));", menu);
    }

    /// <summary>#1014: a row's menu holds commands only, and leaves out the ones it cannot run now.</summary>
    [Fact]
    public void NoRowsMenuHoldsAGreyLineOfText()
    {
        foreach (string file in new[] { "SidebarPane.xaml.cs", "SidebarPane.Menus.cs", "SidebarPane.Reference.cs", "SidebarPane.ReferenceGroups.cs", "SidebarPane.ArchivedGroups.cs", "SidebarPane.ArchivedSections.cs" })
        {
            string source = Source("Views", file);
            foreach (string note in new[] { "ReviseNote", "busyNote", "startOfYearNote", "ReviseHoldReason", "CourseActivity.BusyReason(" })
                Assert.False(source.Contains(note, StringComparison.Ordinal), $"{file} draws a reason in a row's menu: {note}");
        }
        string helper = Between(Source("Views", "SidebarPane.Menus.cs"), "private static bool LeaveOutWhatCannotBeUsed(", "/// <summary>");
        // HoldsMoreThanSetUp only leaves out more: Revise With, when every assistant here must wait (#903).
        Assert.Contains("bool shown = item.IsEnabled && (item is not MenuFlyoutSubItem sub || LeaveOutWhatCannotBeUsed(sub.Items) && HoldsMoreThanSetUp(sub));", helper);
        Assert.Contains("item.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;", helper);
    }

    /// <summary>Ruling 209.19: the presses for Rename and Add Section… ask again about any program's deploy of the course.</summary>
    [Fact]
    public void ThePressesAskAgainAboutAnotherProgramsDeploy()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        Assert.Contains("|| CourseActivity.IsBeingDeployedElsewhere(folder, course.Code)", Between(sidebar, "Task OpenAddSectionDialog(", "Adding a section rewrites"));
        Assert.Contains("|| CourseActivity.IsBeingDeployedElsewhere(folder, course.Code)", Between(sidebar, "Task OpenRenameCourseDialog(", "is previewing or deploying right now"));
    }

    /// <summary>Remove Group leaves nothing selected, unless another row was chosen meanwhile.</summary>
    [Fact]
    public void ARemovedGroupIsNoLongerSelected() =>
        Assert.Contains("if (Equals(Workspace.Selection, gone)) Workspace.Selection = null;",
                        Between(Source("Views", "SidebarPane.ReferenceGroups.cs"), "Task RemoveReferenceGroup(", "foreach (Course course in leaving)"));
}
