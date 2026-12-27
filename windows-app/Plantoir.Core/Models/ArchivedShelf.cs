namespace Plantoir.Core.Models;

/// <summary>
/// What Archived shows, from the top (#1002, ruling 23;
/// <c>shared-rules.json → referenceCourses.groups.archived</c>, the mac's
/// <c>ArchivedShelf</c>): the groups Remove Group took there, holding their
/// courses, and every other archive on its own.
/// </summary>
public static class ArchivedShelf
{
    // ---- The shapes ----------------------------------------------------------------

    /// <summary>One row of Archived: an archive on its own, or a group.</summary>
    public abstract record Row;

    public sealed record Single(ArchivedItem Item) : Row;

    /// <summary>A removed group with the archives of its courses still in Archived, in Archived's own order; never none.</summary>
    public sealed record Group(ReferenceShelf.MadeGroup Made, IReadOnlyList<ArchivedItem> Items) : Row
    {
        public string Id => Made.Id;
        public string Title => Made.Name;

        /// <summary>By its newest archive: Remove Group archives every course in one go.</summary>
        public string Subtitle => Items[0].Subtitle;
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The rows of <paramref name="items"/> (newest first), grouped by what the
    /// shelf's file says of each archive's file name. A group stands where the
    /// first of its archives does; two groups of one name are told apart by
    /// their ids. A section's archive is never in a group.
    /// </summary>
    public static List<Row> Rows(IEnumerable<ArchivedItem> items, IReadOnlyDictionary<string, ReferenceShelf.MadeGroup> archivedGroups)
    {
        var rows = new List<Row>();
        var courses = new Dictionary<string, List<ArchivedItem>>(StringComparer.Ordinal);
        foreach (ArchivedItem item in items)
        {
            if (item.SectionNumber is not null || !archivedGroups.TryGetValue(Path.GetFileName(item.FilePath), out ReferenceShelf.MadeGroup? made))
            {
                rows.Add(new Single(item));
                continue;
            }
            if (courses.TryGetValue(made.Id, out List<ArchivedItem>? inTheGroup))
            {
                inTheGroup.Add(item);
                continue;
            }
            List<ArchivedItem> begun = [item];
            courses[made.Id] = begun;
            rows.Add(new Group(made, begun));
        }
        return rows;
    }

    /// <summary>The group <paramref name="selection"/> names among <paramref name="rows"/>; null when it names none of them.</summary>
    public static Group? Named(SidebarSelection? selection, IEnumerable<Row> rows) =>
        selection is SidebarSelection.ArchivedGroup(var id) ? rows.OfType<Group>().FirstOrDefault(group => group.Id == id) : null;

    /// <summary>Whether <paramref name="selection"/> is <paramref name="item"/>'s row, or a section's under it: what goes with the archive when it is deleted.</summary>
    public static bool IsAtOrUnder(ArchivedItem item, SidebarSelection? selection) => selection switch
    {
        SidebarSelection.ArchivedEntry(var id) => id == item.Id,
        SidebarSelection.ArchivedSection(var id, _) => id == item.Id,
        _ => false,
    };

    /// <summary>
    /// Whether Restore on a group is grey, at every door: while the groups
    /// cannot be changed, and while any one of its courses' own Restore waits.
    /// </summary>
    public static bool RestoreWaits(Group group, ReferenceShelf.Reading shelf, Func<ArchivedItem, bool> restoreOfACourseWaits) =>
        shelf.Refusal is not null || group.Items.Any(restoreOfACourseWaits);

    // ---- The fold --------------------------------------------------------------------

    private const string FoldKeyStart = "|archived|";

    /// <summary>The key a group's fold is remembered under, with the window's others.</summary>
    public static string FoldKey(string groupId) => FoldKeyStart + "group|" + groupId;

    /// <summary>The key an archived course's fold is remembered under: its archive's file name (#1002 d).</summary>
    public static string FoldKey(ArchivedItem course) => FoldKeyStart + "course|" + Path.GetFileName(course.FilePath);

    /// <summary>
    /// Whether a row that remembers its fold is open in a window with no fold
    /// remembered yet: every row but a group or a course in Archived, which
    /// is folded until the teacher opens it.
    /// </summary>
    public static bool IsOpenUntilFolded(string foldKey) => !foldKey.StartsWith(FoldKeyStart, StringComparison.Ordinal);
}
