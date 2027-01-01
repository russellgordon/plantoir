using Page = Plantoir.Core.Assist.AssistWorkspace.MenuPage;

namespace Plantoir.Core.Models;

/// <summary>
/// The tree of boxes in Publish Pages… and Hide Pages… (#900): the pages a
/// dialog offers, grouped under their unit or their folder, so one box ticks a
/// whole unit. The mac's <c>PageTickTree</c>, run over the same cases:
/// <c>contracts/class-planning.json</c> → <c>pagesToTick</c>. No interface, no
/// files and no state; the drawing is <c>SectionVerbDialog</c>'s.
/// </summary>
/// <remarks>
/// What a group's box shows and changes is decided HERE and nowhere else. A box
/// is read over EVERY page under it, shown or hidden by the search, so it is
/// never drawn ticked while a page under it is not. A press changes only the
/// SHOWN pages under it. A unit's box covers its class pages only (ruled on
/// #900): the pages those classes link to are the plan's and the links
/// checklist's, as before.
/// </remarks>
public static class PageTickTree
{
    /// <summary>A group's box.</summary>
    public enum BoxState { Off, On, Mixed }

    /// <summary>
    /// A row's id. A group and a page are told apart by <paramref name="IsGroup"/>,
    /// so the folder "section1/Notes" is never the page of that name.
    /// </summary>
    /// <param name="IsGroup">Whether this is a group rather than a page.</param>
    /// <param name="Key">A group's key, or the name the call carries for a page.</param>
    public readonly record struct RowId(bool IsGroup, string Key)
    {
        public static RowId Group(string key) => new(true, key);
        public static RowId Page(string name) => new(false, name);
    }

    /// <summary>What the two groups of classes are called: the caller's wording, so the tree holds no words.</summary>
    public sealed record GroupNames(string OtherClasses, string AllClasses);

    /// <summary>A unit, the classes outside any unit, every class of a numbered course, or a folder.</summary>
    /// <param name="Key">"unit 4", "other classes", "all classes" or "folder Concepts/Loops". Never shown.</param>
    /// <param name="Name">What the teacher sees it called.</param>
    /// <param name="Groups">The folder groups inside it, drawn before its pages.</param>
    /// <param name="Pages">The pages directly in it, in the tree's order.</param>
    public sealed record Group(string Key, string Name, IReadOnlyList<Group> Groups, IReadOnlyList<Page> Pages);

    /// <summary>A row for the search as it stands: a group with the rows under it, or a page.</summary>
    /// <param name="Id">Which row.</param>
    /// <param name="Title">The group's name, or the page's title.</param>
    /// <param name="Page">The page; null for a group.</param>
    /// <param name="Children">The rows under a group, groups first; null for a page.</param>
    /// <param name="ShownPageNames">Every shown page under a group, at every depth: what a press on its box changes.</param>
    /// <param name="EveryPageName">Every page under a group, shown or not: what its box and its count are read over.</param>
    public sealed record Row(RowId Id, string Title, Page? Page, IReadOnlyList<Row>? Children,
                             IReadOnlyList<string> ShownPageNames, IReadOnlyList<string> EveryPageName)
    {
        public bool IsGroup => Children is not null;
    }

    /// <summary>The key of a numbered course's one group of classes.</summary>
    public const string AllClassesKey = "all classes";

    /// <summary>The key of the group for classes outside any unit.</summary>
    public const string OtherClassesKey = "other classes";

    /// <summary>A unit's key: "unit 4", whatever the course's word for a unit.</summary>
    public static string UnitKey(int unit) => $"unit {unit}";

    // ---- Which group is open when the dialog opens -------------------------

    /// <summary>
    /// The groups open when the dialog opens: the current unit and no other
    /// (ruled 2026-11-14). A numbered course has no units, and its one group of
    /// classes starts open, dated or not (ruling 220.8).
    /// </summary>
    /// <param name="sectionClasses">Every class page of the section, offered or not, so both dialogs agree on the current unit.</param>
    public static HashSet<RowId> OpenAtFirst(IReadOnlyList<Group> groups, IReadOnlyList<Page> sectionClasses,
                                             ClassPageNaming naming, DateOnly today)
    {
        var open = new HashSet<RowId>();
        string? key = null;
        if (naming.IsNumbered) key = AllClassesKey;
        else if (CurrentUnit(sectionClasses, naming, today) is { } unit) key = UnitKey(unit);
        // A current unit with no page to offer has no group: then nothing is open.
        if (key is not null && GroupWithKey(key, groups) is not null) open.Add(RowId.Group(key));
        return open;
    }

    /// <summary>
    /// The unit of the first class dated today or later; after the last class,
    /// the last class's unit. Null when no class of a unit has a date, and in a
    /// numbered course.
    /// </summary>
    public static int? CurrentUnit(IReadOnlyList<Page> sectionClasses, ClassPageNaming naming, DateOnly today)
    {
        if (naming.IsNumbered) return null;
        int? latest = null;
        foreach (var page in InClassOrder(sectionClasses))
        {
            if (!page.IsClass || page.Date is not { } date) continue;
            if (naming.Parse(FileTitle(page)) is not { } numbers) continue;
            if (date >= today) return numbers.Unit;
            latest = numbers.Unit;
        }
        return latest;
    }

    // ---- The groups --------------------------------------------------------

    /// <summary>
    /// The groups, built once from every page offered: units by number, then the
    /// classes outside any unit, then folders by name. A numbered course's
    /// classes are one group.
    /// </summary>
    public static IReadOnlyList<Group> Groups(IReadOnlyList<Page> pages, ClassPageNaming naming, string courseCode, GroupNames names)
    {
        var units = new SortedDictionary<int, List<Page>>();
        var otherClasses = new List<Page>();
        var everyClass = new List<Page>();
        var inFolders = new List<Page>();
        foreach (var page in pages)
        {
            if (!page.IsClass) inFolders.Add(page);
            else if (naming.IsNumbered) everyClass.Add(page);
            else if (naming.Parse(FileTitle(page)) is { } numbers)
            {
                if (!units.TryGetValue(numbers.Unit, out var inThisUnit)) units[numbers.Unit] = inThisUnit = new List<Page>();
                inThisUnit.Add(page);
            }
            else otherClasses.Add(page);
        }

        var made = new List<Group>();
        foreach (var (unit, classes) in units)
            made.Add(new Group(UnitKey(unit), naming.UnitName(unit) ?? names.OtherClasses, Array.Empty<Group>(), InClassOrder(classes)));
        if (otherClasses.Count > 0)
            made.Add(new Group(OtherClassesKey, names.OtherClasses, Array.Empty<Group>(), InClassOrder(otherClasses)));
        if (everyClass.Count > 0)
            made.Add(new Group(AllClassesKey, names.AllClasses, Array.Empty<Group>(), InClassOrder(everyClass)));
        made.AddRange(FolderGroups(inFolders, Array.Empty<string>(), courseCode));
        return made;
    }

    /// <summary>The group with this key, at any depth. By key, never by name: a folder can be called "Unit 1" too.</summary>
    public static Group? GroupWithKey(string key, IReadOnlyList<Group> groups)
    {
        foreach (var group in groups)
        {
            if (group.Key == key) return group;
            if (GroupWithKey(key, group.Groups) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// What a class page's unit is read from: its FILE's name, the last part of
    /// the name the call carries, never the title shown, which a page's own
    /// settings can change.
    /// </summary>
    private static string FileTitle(Page page) => page.Name[(page.Name.LastIndexOf('/') + 1)..];

    /// <summary>One group per next folder name below <paramref name="parent"/>, each with its subfolders and then its pages.</summary>
    private static List<Group> FolderGroups(IReadOnlyList<Page> pages, IReadOnlyList<string> parent, string courseCode)
    {
        var byNext = new Dictionary<string, List<Page>>(StringComparer.Ordinal);
        foreach (var page in pages)
        {
            var parts = FolderParts(page, courseCode);
            if (parts.Length <= parent.Count) continue;
            string next = parts[parent.Count];
            if (!byNext.TryGetValue(next, out var inIt)) byNext[next] = inIt = new List<Page>();
            inIt.Add(page);
        }
        var folders = byNext.Keys.ToList();
        folders.Sort(IgnoringCaseThenExactly);

        var made = new List<Group>();
        foreach (string folder in folders)
        {
            var path = parent.Append(folder).ToList();
            var here = new List<Page>();
            var deeper = new List<Page>();
            foreach (var page in byNext[folder])
                (FolderParts(page, courseCode).Length == path.Count ? here : deeper).Add(page);
            here.Sort(InTitleOrder);
            made.Add(new Group("folder " + string.Join("/", path), folder, FolderGroups(deeper, path, courseCode), here));
        }
        return made;
    }

    /// <summary>The Folder column's words, split on "/"; a page at the course's root is under the course code.</summary>
    private static string[] FolderParts(Page page, string courseCode)
    {
        var parts = page.Folder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts : new[] { courseCode };
    }

    // ---- The orders --------------------------------------------------------

    /// <summary>Classes by date, undated last, then title, ignoring case.</summary>
    private static List<Page> InClassOrder(IReadOnlyList<Page> pages)
    {
        var sorted = pages.ToList();
        sorted.Sort((first, second) =>
        {
            if (first.Date is { } left && second.Date is { } right)
            {
                if (left != right) return left.CompareTo(right);
            }
            else if (first.Date is not null) return -1;
            else if (second.Date is not null) return 1;
            return InTitleOrder(first, second);
        });
        return sorted;
    }

    /// <summary>By title ignoring case, then by name, so two pages of one title keep one order.</summary>
    private static int InTitleOrder(Page first, Page second)
    {
        int byTitle = string.CompareOrdinal(first.Title.ToLowerInvariant(), second.Title.ToLowerInvariant());
        return byTitle != 0 ? byTitle : string.CompareOrdinal(first.Name, second.Name);
    }

    private static int IgnoringCaseThenExactly(string first, string second)
    {
        int ignoringCase = string.CompareOrdinal(first.ToLowerInvariant(), second.ToLowerInvariant());
        return ignoringCase != 0 ? ignoringCase : string.CompareOrdinal(first, second);
    }

    // ---- The rows for a search ---------------------------------------------

    /// <summary>
    /// The rows for <paramref name="search"/>: every group with a shown page
    /// under it, and those pages. A group's name never matches by itself.
    /// </summary>
    public static IReadOnlyList<Row> Rows(IReadOnlyList<Group> groups, string search)
    {
        string wanted = search.Trim();
        var rows = new List<Row>();
        foreach (var group in groups)
            if (RowOf(group, wanted) is { } row) rows.Add(row);
        return rows;
    }

    /// <summary>Whether the search leaves a page showing: its title or its folder holds it, ignoring case.</summary>
    public static bool IsShown(Page page, string search)
    {
        string wanted = search.Trim();
        return wanted.Length == 0
               || page.Title.Contains(wanted, StringComparison.OrdinalIgnoreCase)
               || page.Folder.Contains(wanted, StringComparison.OrdinalIgnoreCase);
    }

    private static Row? RowOf(Group group, string wanted)
    {
        var children = new List<Row>();
        var shown = new List<string>();
        var every = new List<string>();
        foreach (var inner in group.Groups)
        {
            every.AddRange(EveryPageName(inner));
            if (RowOf(inner, wanted) is not { } row) continue;
            children.Add(row);
            shown.AddRange(row.ShownPageNames);
        }
        foreach (var page in group.Pages)
        {
            every.Add(page.Name);
            if (!IsShown(page, wanted)) continue;
            children.Add(new Row(RowId.Page(page.Name), page.Title, page, null, Array.Empty<string>(), Array.Empty<string>()));
            shown.Add(page.Name);
        }
        return shown.Count == 0 ? null : new Row(RowId.Group(group.Key), group.Name, null, children, shown, every);
    }

    /// <summary>Every page under a group, at every depth, shown or not, in the tree's order.</summary>
    private static List<string> EveryPageName(Group group)
    {
        var names = new List<string>();
        foreach (var inner in group.Groups) names.AddRange(EveryPageName(inner));
        foreach (var page in group.Pages) names.Add(page.Name);
        return names;
    }

    /// <summary>The row with this id, at any depth; null when the search does not draw it.</summary>
    public static Row? RowWithId(RowId id, IReadOnlyList<Row> rows)
    {
        foreach (var row in rows)
        {
            if (row.Id == id) return row;
            if (row.Children is { } children && RowWithId(id, children) is { } found) return found;
        }
        return null;
    }

    /// <summary>Every row in the order it is drawn, each with how deep it is; the ones inside a group whether it is open or not.</summary>
    public static IEnumerable<(Row Row, int Depth)> InOrder(IReadOnlyList<Row> rows, int depth = 0)
    {
        foreach (var row in rows)
        {
            yield return (row, depth);
            if (row.Children is null) continue;
            foreach (var inner in InOrder(row.Children, depth + 1)) yield return inner;
        }
    }

    /// <summary>The rows drawn with <paramref name="open"/> groups open: a group's row, and the rows under it only while it is open.</summary>
    public static IReadOnlyList<RowId> Drawn(IReadOnlyList<Row> rows, IReadOnlySet<RowId> open)
    {
        var drawn = new List<RowId>();
        foreach (var row in rows)
        {
            drawn.Add(row.Id);
            if (row.Children is { } children && open.Contains(row.Id)) drawn.AddRange(Drawn(children, open));
        }
        return drawn;
    }

    // ---- The ticks ---------------------------------------------------------

    /// <summary>Whether these pages are all ticked, none, or some.</summary>
    public static BoxState StateOf(IReadOnlyList<string> pageNames, IReadOnlySet<string> ticked)
    {
        int count = Count(pageNames, ticked);
        if (count == 0) return BoxState.Off;
        return count == pageNames.Count ? BoxState.On : BoxState.Mixed;
    }

    /// <summary>A group's box as it is drawn: over EVERY page under it, shown or hidden.</summary>
    public static BoxState StateOf(Row row, IReadOnlySet<string> ticked) => StateOf(row.EveryPageName, ticked);

    /// <summary>How many of these pages are ticked: the first number of a group's "2 of 3 ticked".</summary>
    public static int Count(IReadOnlyList<string> pageNames, IReadOnlySet<string> ticked)
    {
        int count = 0;
        foreach (string name in pageNames)
            if (ticked.Contains(name)) count++;
        return count;
    }

    /// <summary>What a group's row is called aloud: its name, then the count drawn in it, "Unit 1, 2 of 3 ticked" (ruling 350.6).</summary>
    public static string SaidOfAGroup(string title, string count) => $"{title}, {count}";

    /// <summary>
    /// The ticks after a press on a group's box, which changes the SHOWN pages
    /// under it only: it ticks every one unless every one is already ticked, and
    /// then it clears them.
    /// </summary>
    public static HashSet<string> Pressing(IReadOnlyList<string> shownPageNames, IReadOnlySet<string> ticked)
    {
        var after = new HashSet<string>(ticked, StringComparer.Ordinal);
        if (StateOf(shownPageNames, ticked) == BoxState.On) after.ExceptWith(shownPageNames);
        else after.UnionWith(shownPageNames);
        return after;
    }

    /// <summary>How many ticked pages the search hides: they stay ticked and go into the plan.</summary>
    public static int TickedButNotShown(IReadOnlyList<Page> pages, IReadOnlySet<string> ticked, string search)
    {
        int count = 0;
        foreach (var page in pages)
            if (ticked.Contains(page.Name) && !IsShown(page, search)) count++;
        return count;
    }

    /// <summary>
    /// The names the call carries: every ticked page, shown or not, in the order
    /// the dialog OFFERS them, so a unit's box sends exactly what ticking its
    /// pages one by one sends.
    /// </summary>
    public static List<string> NamesToSend(IReadOnlyList<Page> pages, IReadOnlySet<string> ticked)
    {
        var names = new List<string>();
        foreach (var page in pages)
            if (ticked.Contains(page.Name)) names.Add(page.Name);
        return names;
    }
}
