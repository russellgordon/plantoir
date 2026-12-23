namespace Plantoir.Core.Models;

/// <summary>
/// What the − button, the menus and the Delete key are about to remove (#1002;
/// Round 42 number 3): a whole course, or one of its sections. It happens at
/// once, since Edit ▸ Undo takes it back; only a whole course open in Obsidian
/// is asked about first (<c>RemoveCourseObsidianQuestion</c>).
/// </summary>
/// <param name="SectionNumber">Null means the whole course.</param>
public sealed record CourseRemoval(string CourseCode, int? SectionNumber)
{
    // ---- Functions -----------------------------------------------------------

    /// <summary>
    /// The removal a row asks for. Removing the only section would leave
    /// nothing behind, so the whole course goes to Archived.
    /// </summary>
    public static CourseRemoval Of(Course course, int? sectionNumber) =>
        new(course.Code, course.SectionNumbers.Count <= 1 ? null : sectionNumber);

    /// <summary>Archives it and takes it out, one Undo step.</summary>
    /// <returns>The sections whose deploy set for later was turned off with it.</returns>
    public IReadOnlyList<int> Run(Course course, string coursesDirectory)
    {
        var deploysTurnedOff = new List<int>();
        if (SectionNumber is int number) CourseArchiver.ArchiveAndRemoveSection(course, number, coursesDirectory, deploysTurnedOff);
        else CourseArchiver.ArchiveAndRemoveCourse(course, coursesDirectory, deploysTurnedOff);
        return deploysTurnedOff;
    }

    /// <summary>Whether the selected row is what was removed, or inside it. A row chosen elsewhere meanwhile stays chosen.</summary>
    public bool TakesAway(SidebarSelection? selection) => selection switch
    {
        SidebarSelection.CourseItem(var code) => code == CourseCode && SectionNumber is null,
        SidebarSelection.SectionItem(var code, var number) => code == CourseCode && (SectionNumber is null || SectionNumber == number),
        _ => false,
    };
}

/// <summary>
/// The band across the top of the window after a removal turned off a deploy
/// set for later (<c>shared-rules.json → scheduledDeployCancellation.wording.turnedOffBanner</c>).
/// It stays until the teacher dismisses it (Round 42 number 22). Each is its
/// own: two alike are still two bands.
/// </summary>
public sealed class TurnedOffDeployBanner(string course, int? sectionNumber)
{
    // ---- Stored properties ---------------------------------------------------

    public const string DismissButton = "Dismiss";

    // ---- Computed properties -------------------------------------------------

    public string Sentence { get; } =
        (sectionNumber is int number ? $"{course} Section {number}" : course)
        + " was set to deploy on its own. That is now turned off. To take this back, choose Edit > Undo.";
}
