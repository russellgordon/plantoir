using System.Text;
using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Row = Plantoir.Core.Models.SubjectMenuRules.Row;

namespace Plantoir.Tests;

/// <summary>
/// Ruling 213.10 (#1164): the − button and the Delete key act only on a row
/// that is in the sidebar's list, while the menus still act on the selection.
/// The cases are the contract's (<c>sidebarDeleteKey.rowInTheList</c>), run
/// over a tree filled by the functions the pane fills its own from. The
/// window's half is read as source: this suite cannot open one.
/// </summary>
public sealed class SidebarRowInTheListTests
{
    // ---- Stored properties ---------------------------------------------------------

    private static readonly DateOnly Today = new(2026, 9, 20);

    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["sidebarDeleteKey"]!["rowInTheList"]!;

    /// <summary>A row as the pane has it: what selecting it selects, whether it is open, and the rows below it.</summary>
    private sealed record TreeRow(SidebarSelection? Selection, bool IsOpen, List<TreeRow> Below);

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

    private static List<Course> CoursesOf(JsonNode folder)
    {
        var courses = new List<Course>();
        foreach (string list in new[] { "courses", "referenceCourses" })
        {
            foreach (var told in folder[list]!.AsArray().Select(one => one!))
            {
                string name = (told["folder"] ?? told["code"])!.ToString();
                var settings = new JObject
                {
                    ["course_code"] = told["code"]!.ToString(),
                    ["course_name"] = told["name"]!.ToString(),
                    ["section_numbers"] = new JArray(told["sections"]!.AsArray().Select(number => number!.GetValue<int>())),
                };
                if (told["schoolYear"] is { } year)
                {
                    settings["kept_for_reference"] = true;
                    settings["reference_school_year"] = year.GetValue<int>();
                }
                courses.Add(new Course(name, Path.Combine(Path.GetTempPath(), "list", "courses", name), CourseConfiguration.FromDictionary(settings)));
            }
        }
        return courses;
    }

    private static ReferenceShelf.Arrangement ArrangementOf(JsonNode folder)
    {
        var placements = new JsonObject();
        foreach (var told in folder["referenceCourses"]!.AsArray().Select(one => one!))
            if (told["group"] is { } group) placements[told["folder"]!.ToString()] = group.ToString();
        var shelf = new JsonObject { ["version"] = 1, ["groups"] = folder["groups"]!.DeepClone(), ["placements"] = placements };
        return ReferenceShelf.Read(Encoding.UTF8.GetBytes(shelf.ToJsonString())).Arrangement;
    }

    /// <summary>The sidebar's tree for one case, filled as the pane fills it.</summary>
    private static List<TreeRow> TreeOf(JsonNode folder, string filter, HashSet<string> folded)
    {
        TreeRow CourseRow(Course course) => new(new SidebarSelection.CourseItem(course.Code), !folded.Contains(course.Code),
            course.SectionNumbers.Select(number => new TreeRow(new SidebarSelection.SectionItem(course.Code, number), false, [])).ToList());

        List<Course> shown = Workspace.Filter(CoursesOf(folder), filter);
        List<Course> kept = shown.Where(ReferenceCourse.IsKeptForReference).ToList();
        var groups = new List<TreeRow>();
        foreach (var group in ReferenceGroupActions.GroupsToDraw(kept, ArrangementOf(folder), filter, Today))
        {
            string id = ReferenceGroupActions.SelectionId(group.Place);
            groups.Add(new TreeRow(new SidebarSelection.ReferenceGroup(id), !folded.Contains(id),
                kept.Where(course => group.FolderNames.Contains(course.Code)).Select(CourseRow).ToList()));
        }
        return
        [
            new TreeRow(null, true, shown.Where(course => !ReferenceCourse.IsKeptForReference(course)).Select(CourseRow).ToList()),
            new TreeRow(null, !folded.Contains("referenceCourses"), groups),
            new TreeRow(null, !folded.Contains("backups"), [new TreeRow(new SidebarSelection.BackupEntry("backup"), false, [])]),
            new TreeRow(null, !folded.Contains("archived"), [new TreeRow(new SidebarSelection.ArchivedEntry("archive"), false, [])]),
        ];
    }

    private static SidebarSelection? SelectionNamed(string stored) => stored switch
    {
        "" => null,
        "backup" => new SidebarSelection.BackupEntry("backup"),
        "archived" => new SidebarSelection.ArchivedEntry("archive"),
        _ => SidebarSelection.Parse(stored) ?? throw new Xunit.Sdk.XunitException("no selection is stored as " + stored),
    };

    // ---- Tests ---------------------------------------------------------------------

    [Fact]
    public void EveryCaseIsInTheListExactlyWhenTheContractSays()
    {
        int checkedCases = 0;
        foreach (var c in Rule["cases"]!.AsArray().Select(one => one!))
        {
            string why = c["why"]!.ToString();
            SidebarSelection? selection = SelectionNamed(c["selected"]!.ToString());
            var tree = TreeOf(Rule["folder"]!, c["filter"]!.ToString(), c["folded"]!.AsArray().Select(name => name!.ToString()).ToHashSet());
            TreeRow? found = selection is null ? null
                : SidebarTreePath.InTheList(tree, row => row.Below, row => Equals(row.Selection, selection), row => row.IsOpen);
            Assert.True(c["inTheList"]!.GetValue<bool>() == (found is not null), why);

            Row kind = SidebarDeleteKey.RowOf(selection, isTheBackupsGroup: false);
            var situation = new SubjectMenuRules.Situation
            {
                HasFolder = true,
                Row = kind,
                GroupKind = kind == Row.ReferenceGroup ? SubjectMenuRules.GroupKind.Made : SubjectMenuRules.GroupKind.None,
            };
            SubjectMenuRules.Item? delete = found is null ? null : SidebarDeleteKey.ItemFor(kind);
            Assert.True(c["deleteKey"]?.ToString() == (delete is { } deletes ? SubjectMenuRules.ContractName(deletes) : null), "Delete: " + why);
            SubjectMenuRules.Item? minus = SidebarDeleteKey.MinusButtonIsEnabled(situation, rowIsInTheList: found is not null) ? SidebarDeleteKey.MinusButtonItem(kind) : null;
            Assert.True(c["minusButton"]?.ToString() == (minus is { } removes ? SubjectMenuRules.ContractName(removes) : null), "−: " + why);

            // The menu's own item does not wait for the row.
            if (kind is Row.Course or Row.Section)
                Assert.Contains(SidebarDeleteKey.ItemFor(kind)!.Value, SubjectMenuRules.Enabled(situation));
            checkedCases++;
        }
        Assert.True(checkedCases >= 24, $"only {checkedCases} cases");
    }

    /// <summary>The highlight, the − button and the Delete key ask one question of the pane's own rows.</summary>
    [Fact]
    public void ThePaneAsksWhetherTheRowIsInTheList()
    {
        string menus = Source("Views", "SidebarPane.Menus.cs");
        Assert.Contains("SidebarTreePath.InTheList(_roots, row => row.Children, row => Equals(row.Selection, selection), row => row.IsExpanded);", menus);
        Assert.Contains("IsInTheTree(selection) ? RowInTheList(selection) : null;", menus);
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        Assert.Contains("rowIsInTheList: RowInTheList(Workspace.Selection) is not null);", Between(sidebar, "internal void RefreshMinusButton(", "/// <summary>"));
        Assert.Contains("if (RowInTheList(row?.Selection) is null) return;", Between(sidebar, "private void Tree_KeyDown(", "_window.RunFromTheSidebar(item, row?.Selection);"));
        Assert.Contains("if (RowInTheList(Workspace.Selection) is null) return;", Between(sidebar, "private void Remove_Click(", "_window.RunFromTheSidebar(item, _window.RowToActOn);"));
    }

    /// <summary>Each letter in the filter box makes the rows again, which asks − again, and clears no selection: the open page stays.</summary>
    [Fact]
    public void TheFilterAsksAgainAndLeavesTheSelection()
    {
        string sidebar = Source("Views", "SidebarPane.xaml.cs");
        string filter = Between(sidebar, "private void Filter_TextChanged(", "// ----");
        Assert.Contains("Refresh();", filter);
        Assert.DoesNotContain("Selection", filter);
        string refresh = Between(sidebar, "public void Refresh()", "/// <summary>");
        Assert.Contains("_window.ApplyMenuEnablement();", refresh);
        Assert.DoesNotContain("Workspace.Selection =", refresh);
        Assert.Contains("Sidebar.RefreshMinusButton(situation);", Source("MainWindow.Menus.cs"));
        Assert.Contains("if (highlighted is null) return;", Between(Source("Views", "SidebarPane.Menus.cs"), "private void Tree_SelectionChanged(", "/// <summary>"));
    }

    /// <summary>Rename on a course the Filter box hides clears the box, before the dialog, so the course's row is in the list again.</summary>
    [Fact]
    public void RenamingACourseTheFilterHidesBringsItsRowBack() =>
        Assert.Contains("if (!Workspace.FilteredCourses.Any(shown => shown.Code == course.Code)) FilterBox.Text = \"\";",
                        Between(Source("Views", "SidebarPane.xaml.cs"), "public async Task OpenRenameCourseDialog(", "var codeBox = new TextBox"));

    /// <summary>Ruling 213.8: F2 is drawn beside the one item it runs, so the menu shows the key a selected group answers.</summary>
    [Fact]
    public void F2MovesToRenameGroupWhileAGroupIsSelected()
    {
        string menus = Source("MainWindow.Menus.cs");
        Assert.Contains("_groupRenameKey = Key(VirtualKey.F2, VirtualKeyModifiers.None, \"F2\")!.Value.Make(this, Item.RenameGroup);", menus);
        Assert.Contains("bool renamesAGroup = SidebarDeleteKey.RenameKeyItem(situation.Row) == Item.RenameGroup;", menus);
        Assert.Contains("MoveKey(_courseRenameKey, (MenuFlyoutItem)_ruled[Item.Rename], !renamesAGroup);", menus);
        Assert.Contains("MoveKey(_groupRenameKey, (MenuFlyoutItem)_ruled[Item.RenameGroup], renamesAGroup);", menus);
    }
}
