namespace Plantoir.Core.Models;

/// <summary>
/// What the sidebar, its dialogs and the Course menu ask about the groups on
/// the Reference Courses shelf (#827; the mac's <c>ReferenceGroupActions</c>).
/// Every answer here is read, never written: a change is
/// <see cref="ReferenceShelfStore"/>'s, which decides against the file as it is
/// at the click.
/// </summary>
public static class ReferenceGroupActions
{
    // ---- The shapes ----------------------------------------------------------------

    /// <summary>One choice in Move to Group: the group's place and name, and whether the course is in it now (checked; choosing it does nothing).</summary>
    public sealed record MoveTarget(ReferenceShelf.Place Place, string Title, bool IsCurrent);

    // ---- What is drawn -------------------------------------------------------------

    public static ReferenceShelf.Entry EntryOf(Course course, DateOnly today) =>
        new(course.Code, ReferenceCourse.ShownCode(course), SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today));

    public static List<ReferenceShelf.Entry> EntriesOf(IEnumerable<Course> courses, DateOnly today) =>
        courses.Where(ReferenceCourse.IsKeptForReference).Select(course => EntryOf(course, today)).ToList();

    /// <summary>
    /// The shelf as drawn (<c>groups.order</c>): an empty made group is drawn,
    /// except while the filter field narrows the list. No group: no heading.
    /// </summary>
    public static List<ReferenceShelf.Group> GroupsToDraw(IEnumerable<Course> shown, ReferenceShelf.Arrangement arrangement, string? filterText, DateOnly today) =>
        ReferenceShelf.GroupsOf(EntriesOf(shown, today), arrangement, drawsEmptyMadeGroups: string.IsNullOrWhiteSpace(filterText));

    /// <summary>The key a group's fold is remembered under: a year's (and the no-year group's) as before groups, a made group's by its id (<c>groups.foldState</c>).</summary>
    public static string FoldKey(ReferenceShelf.Place place) => "|reference|" + place switch
    {
        ReferenceShelf.Place.Year year => year.StartingYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ReferenceShelf.Place.Made made => "group|" + made.Id,
        _ => "other",
    };

    /// <summary>A group row's automation id.</summary>
    public static string RowId(ReferenceShelf.Place place) => place switch
    {
        ReferenceShelf.Place.Year year => "referenceYear-" + year.StartingYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ReferenceShelf.Place.Made made => "referenceGroup-" + made.Id,
        _ => "referenceYear-other",
    };

    // ---- A group's row, selected (ruling 210) ----------------------------------------

    /// <summary>What a selected group is stored and compared by (<c>groups.theRow</c>): <c>made-&lt;id&gt;</c>, <c>year-&lt;year&gt;</c> or <c>other</c>. A rename keeps it.</summary>
    public static string SelectionId(ReferenceShelf.Place place) => place switch
    {
        ReferenceShelf.Place.Year year => "year-" + year.StartingYear.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ReferenceShelf.Place.Made made => "made-" + made.Id,
        _ => "other",
    };

    /// <summary>The group <paramref name="selection"/> names among those <paramref name="drawn"/>; null when it names none of them.</summary>
    public static ReferenceShelf.Group? Named(SidebarSelection? selection, IEnumerable<ReferenceShelf.Group> drawn) =>
        selection is SidebarSelection.ReferenceGroup(var id) ? drawn.FirstOrDefault(group => SelectionId(group.Place) == id) : null;

    /// <summary>
    /// The group a command acts on: the one named, only while its row is
    /// drawn and the shelf's heading is open. A group nobody can see is never
    /// acted on.
    /// </summary>
    public static ReferenceShelf.Group? OnScreen(SidebarSelection? selection, IEnumerable<ReferenceShelf.Group> drawn, bool headingIsOpen) =>
        headingIsOpen ? Named(selection, drawn) : null;

    /// <summary>The menus' <c>groupKind</c> for a group's place; none for no group.</summary>
    public static SubjectMenuRules.GroupKind KindOf(ReferenceShelf.Place? place) => place switch
    {
        null => SubjectMenuRules.GroupKind.None,
        ReferenceShelf.Place.Year => SubjectMenuRules.GroupKind.Year,
        ReferenceShelf.Place.Made => SubjectMenuRules.GroupKind.Made,
        _ => SubjectMenuRules.GroupKind.NoYear,
    };

    /// <summary>A year group is named by its year and offers no Rename; the no-year group and a made one do (<c>groups.whereItIsOffered</c>).</summary>
    public static bool MayBeRenamed(ReferenceShelf.Place place) => place is not ReferenceShelf.Place.Year;

    /// <summary>The name of the made group a course is in, for its summary's Group line; null when it is in none (<c>groups.theSummary</c>).</summary>
    public static string? MadeGroupNameOf(Course course, ReferenceShelf.Arrangement arrangement, DateOnly today) =>
        PlaceOf(course, arrangement, today) is ReferenceShelf.Place.Made made ? arrangement.GroupWithId(made.Id)?.Name : null;

    // ---- Move to Group -------------------------------------------------------------

    public static ReferenceShelf.Place PlaceOf(Course course, ReferenceShelf.Arrangement arrangement, DateOnly today)
    {
        ReferenceShelf.Entry entry = EntryOf(course, today);
        return ReferenceShelf.PlaceOf(entry.FolderName, entry.SchoolYear, arrangement);
    }

    /// <summary>Where the course's school year puts it first, then every made group A to Z.</summary>
    public static List<MoveTarget> MoveTargets(Course course, ReferenceShelf.Arrangement arrangement, DateOnly today)
    {
        ReferenceShelf.Place current = PlaceOf(course, arrangement, today);
        ReferenceShelf.Place own = ReferenceShelf.Place.ForYear(EntryOf(course, today).SchoolYear);
        var targets = new List<MoveTarget> { new(own, ReferenceShelf.TitleOf(own, arrangement), current == own) };
        foreach (ReferenceShelf.MadeGroup group in ReferenceShelf.MadeGroupsInOrder(arrangement.Groups))
        {
            var place = new ReferenceShelf.Place.Made(group.Id);
            targets.Add(new MoveTarget(place, group.Name, current == place));
        }
        return targets;
    }

    // ---- Set School Year -----------------------------------------------------------

    /// <summary>
    /// The shelf rule's sentence for filing a course under a year; null when it
    /// may be. A course in a made group stays where it is, so no year group is
    /// asked (<c>groups.setSchoolYear</c>).
    /// </summary>
    public static string? YearTrouble(Course course, int? startingYear, IEnumerable<Course> allCourses, ReferenceShelf.Arrangement arrangement, DateOnly today)
    {
        if (ReferenceShelf.PlaceOf(course.Code, startingYear, arrangement) is ReferenceShelf.Place.Made) return null;
        return ReferenceCourse.ShelfTrouble(ReferenceCourse.ShownCode(course), startingYear,
            ReferenceCourse.Shelf(allCourses, today, arrangement), ignoringFolder: course.Code);
    }

    // ---- Remove Group --------------------------------------------------------------

    /// <summary>
    /// Whether a course keeps its group from being removed
    /// (<c>groups.whereItIsOffered</c>): it is being previewed, deployed or
    /// copied, or anything else holds it, in this copy of Plantoir or another
    /// program (the mac's <c>CourseActivity.courseIsBusy</c>). Not Remove
    /// Course's own rule, which on Windows looks at a copy alone.
    /// </summary>
    public static bool IsBusy(string workingFolder, string courseCode) =>
        CourseActivity.BusyReason(workingFolder, courseCode) is not null
        || CourseActivity.IsBeingDeployed(workingFolder, courseCode)
        || Undo.UndoLeaseCheck.IsAnyHeld([Undo.UndoStepLease.ForWork(workingFolder, courseCode, 0)], Undo.UndoHoldsInThisCopy.Now());

    /// <summary>
    /// Whether Remove Group can be chosen (<c>groups.whereItIsOffered</c>):
    /// never while the groups cannot be changed, while it is already being
    /// removed, while any of its courses <paramref name="isBusy"/>, or while
    /// any of them is open in Obsidian.
    /// </summary>
    public static bool MayRemove(ReferenceShelf.Reading reading, bool isBeingRemoved, IReadOnlyList<Course> inTheGroup,
                                 Func<Course, bool> isBusy, IReadOnlyList<string> openVaultPaths) =>
        reading.Refusal is null && !isBeingRemoved && !inTheGroup.Any(isBusy)
        && !AnyIsOpenInObsidian(inTheGroup.Select(course => course.DirectoryPath), openVaultPaths);

    /// <summary>The one rule greying Remove Group and Redo Remove Group (the mac's <c>ReferenceGroupObsidianHold</c>): nothing is asked.</summary>
    internal static bool AnyIsOpenInObsidian(IEnumerable<string> coursePaths, IReadOnlyList<string> openVaultPaths) =>
        openVaultPaths.Count > 0 && coursePaths.Any(path => Undo.UndoObsidianHold.WouldBeStranded(path, openVaultPaths));

    /// <summary>The courses here that a made group holds.</summary>
    public static List<Course> CoursesIn(string groupId, IEnumerable<Course> courses, ReferenceShelf.Arrangement arrangement, DateOnly today)
    {
        var place = new ReferenceShelf.Place.Made(groupId);
        return courses.Where(course => ReferenceCourse.IsKeptForReference(course) && PlaceOf(course, arrangement, today) == place).ToList();
    }
}
