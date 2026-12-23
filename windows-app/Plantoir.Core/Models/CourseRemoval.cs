using Plantoir.Core.Undo;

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
/// It stays until the teacher dismisses it (Round 42 number 22) or Edit ▸ Undo
/// takes the removal back; a Redo shows it again (Round 43 number 67). Each is
/// its own: two alike are still two bands.
/// </summary>
/// <param name="course">The course as the teacher reads it.</param>
/// <param name="removal">What was removed, by the course's folder name, as the undo list's step names it.</param>
public sealed class TurnedOffDeployBanner(string course, CourseRemoval removal)
{
    // ---- Stored properties ---------------------------------------------------

    public CourseRemoval Removal { get; } = removal;

    public const string DismissButton = "Dismiss";

    // ---- Computed properties -------------------------------------------------

    public string Sentence { get; } =
        (removal.SectionNumber is int number ? $"{course} Section {number}" : course)
        + " was set to deploy on its own. That is now turned off. To take this back, choose Edit > Undo.";
}

/// <summary>
/// What Edit ▸ Undo or Redo of a removal that turned a deploy off does to its
/// band, in every window on the folder (Round 43 number 67): an Undo takes it
/// away, a Redo shows it again, one dismissed or never shown there included.
/// </summary>
public sealed record RemovalBannerMove(CourseRemoval Removal, bool IsShown)
{
    // ---- Functions -----------------------------------------------------------

    /// <summary>
    /// The move for a step just undone or redone; null when it is no removal,
    /// or left no deploy turned off. The course is the step's own, never read
    /// from the deploy's name, where a space has become a dash.
    /// </summary>
    internal static RemovalBannerMove? After(UndoStep? step, UndoOutcome outcome)
    {
        if (step?.Course is not { Length: > 0 } course) return null;
        if (outcome.Kind is not (UndoOutcomeKind.Undone or UndoOutcomeKind.Redone)) return null;
        bool isASection = step.ActionKey == "removeSection";
        if (!isASection && step.ActionKey != "removeCourse") return null;
        bool isShown = outcome.Kind == UndoOutcomeKind.Redone;
        foreach (UndoOp op in step.Ops)
        {
            if (op.Target is not { } target || !target.StartsWith(UndoScheduledDeployPlaces.Family, StringComparison.Ordinal)) continue;
            if (op.ValueBefore is null or UndoJson.Null || op.ValueAfter is not (null or UndoJson.Null)) continue;
            // A deploy the Redo left as it was is not turned off.
            if (isShown && outcome.LeftApart.Contains(target)) continue;
            return new RemovalBannerMove(new CourseRemoval(course, isASection ? (int?)step.Section : null), isShown);
        }
        return null;
    }
}
