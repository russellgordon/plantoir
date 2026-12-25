namespace Plantoir.Core.Undo;

/// <summary>
/// An action refused because the Undo list is held by another change (#899
/// Win-36, the mac's u7-22; Round 15 rulings 2 and 3, Round 18, Round 23
/// number 3 and Round 27 item 2): its own first paragraph, names filled in,
/// then <see cref="WaitAMoment"/> as a second short paragraph. Every sentence
/// is <c>contracts/shared-rules.json</c> → <c>undo.wording.refusedForAnotherChange</c>,
/// key by key (<c>RefusedForAnotherChangeTests</c>). The ending names the
/// course only when Plantoir can tell the other change is to it (a step of
/// that course left part way); when the list's lock is held it covers every
/// course, so none is named (<c>whenTheListIsBusy</c>).
/// </summary>
public static class RefusedForAnotherChange
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>waitAMoment</c>: the second paragraph of every refusal.</summary>
    public const string WaitAMoment = "Wait a moment for it to finish, then try again.";

    // ---- Functions -----------------------------------------------------------------

    /// <summary><c>endingForTheCourse</c>, or <c>endingWhenTheListIsBusy</c> when the list's lock is held.</summary>
    public static string Ending(string course, bool listIsBusy) =>
        listIsBusy ? "because another change is still being made." : $"because another change to {course} is still being made.";

    /// <summary>The two short paragraphs a dialog shows: the first, a blank line, then <see cref="WaitAMoment"/>.</summary>
    public static string Said(string firstParagraph) => firstParagraph + "\n\n" + WaitAMoment;

    /// <summary><c>addSection</c>.</summary>
    public static string AddSection(int section, string course, bool listIsBusy) =>
        $"Section {section} could not be added {Ending(course, listIsBusy)}";

    /// <summary><c>addClass</c>: <paramref name="noun"/> is the course's own class word (Round 27 number 2).</summary>
    public static string AddClass(string noun, string course, bool listIsBusy) =>
        $"The {noun} could not be added {Ending(course, listIsBusy)}";

    /// <summary><c>addClass</c> for a course's class word: "class", or "meeting" in a club; plural for a <paramref name="count"/> of several (ruling 220.3).</summary>
    public static string AddClass(Plantoir.Core.Models.ClassNoun noun, int count, string course, bool listIsBusy) =>
        AddClass((noun == Plantoir.Core.Models.ClassNoun.Meeting, count == 1) switch
        {
            (true, true) => "meeting",
            (true, false) => "meetings",
            (false, true) => "class",
            (false, false) => "classes",
        }, course, listIsBusy);

    /// <summary><c>unitWord</c>.</summary>
    public static string UnitWord(string course, bool listIsBusy) =>
        $"The unit word could not be changed {Ending(course, listIsBusy)}";

    /// <summary><c>restoreSection</c>.</summary>
    public static string RestoreSection(int section, string course, bool listIsBusy) =>
        $"Section {section} could not be restored {Ending(course, listIsBusy)}";

    /// <summary><c>restoreCourse</c>.</summary>
    public static string RestoreCourse(string course, bool listIsBusy) =>
        $"{course} could not be restored {Ending(course, listIsBusy)}";

    /// <summary>
    /// <c>renameCourse</c>, or <c>renameCourseWhenTheListIsBusy</c>: only the
    /// reason, since the title above it has said what could not be done (ruling 227.6).
    /// </summary>
    public static string RenameCourse(string course, bool listIsBusy) =>
        listIsBusy ? "Another change is still being made." : $"Another change to {course} is still being made.";

    /// <summary><c>removeCourse</c>.</summary>
    public static string RemoveCourse(string course, bool listIsBusy) =>
        $"{course} could not be removed {Ending(course, listIsBusy)}";

    /// <summary><c>replaceReferenceCourse</c> (#826): <paramref name="course"/> as the sidebar shows it.</summary>
    public static string ReplaceReferenceCourse(string course, bool listIsBusy) =>
        $"{course} could not be replaced {Ending(course, listIsBusy)}";

    /// <summary><c>removeGroup</c> (#827): <paramref name="group"/> is the made group's name.</summary>
    public static string RemoveGroup(string group, bool listIsBusy) =>
        $"{group} could not be removed {Ending(group, listIsBusy)}";

    /// <summary><c>removeSection</c>.</summary>
    public static string RemoveSection(int section, string course, bool listIsBusy) =>
        $"Section {section} could not be removed {Ending(course, listIsBusy)}";

    /// <summary><c>copyPage</c>: <paramref name="page"/> as the copy list shows it.</summary>
    public static string CopyPage(string page, string course, bool listIsBusy) =>
        $"\u201c{page}\u201d could not be copied {Ending(course, listIsBusy)}";

    /// <summary><c>newCourse</c>: never names another course.</summary>
    public static string NewCourse(string course) =>
        $"{course} could not be created because another change is still being made.";

    /// <summary><c>deployLaterSet</c>.</summary>
    public static string DeployLaterSet(int section, string course, bool listIsBusy) =>
        $"Deploy Later could not be set for Section {section} {Ending(course, listIsBusy)}";

    /// <summary><c>deployLaterCancelled</c>.</summary>
    public static string DeployLaterCancelled(int section, string course, bool listIsBusy) =>
        $"Deploy Later could not be cancelled for Section {section} {Ending(course, listIsBusy)}";

    /// <summary><c>timetable</c>.</summary>
    public static string Timetable(int section, string course, bool listIsBusy) =>
        $"The timetable for Section {section} could not be saved {Ending(course, listIsBusy)}";

    /// <summary><c>renameFolder</c>: a special folder's name as the sidebar shows it before the rename (Round 27 item 2).</summary>
    public static string RenameFolder(string folder, string course, bool listIsBusy) =>
        $"\u201c{folder}\u201d could not be renamed {Ending(course, listIsBusy)}";

    /// <summary><c>saveCourseSettings</c> (Round 27 item 2).</summary>
    public static string SaveCourseSettings(string course, bool listIsBusy) =>
        $"The settings for {course} could not be saved {Ending(course, listIsBusy)}";

    /// <summary><c>redateClasses</c>: <paramref name="nouns"/> the course's own class word, plural, lower case (Round 27 item 2).</summary>
    public static string RedateClasses(string nouns, int section, string course, bool listIsBusy) =>
        $"The {nouns} in Section {section} could not be re-dated {Ending(course, listIsBusy)}";

    /// <summary><c>makeRoomForClasses</c>: <paramref name="nouns"/> as for <see cref="RedateClasses"/> (Round 27 item 2).</summary>
    public static string MakeRoomForClasses(string nouns, int section, string course, bool listIsBusy) =>
        $"Room for new {nouns} could not be made in Section {section} {Ending(course, listIsBusy)}";

    /// <summary><c>publishPages</c> (ruling 220.2): <paramref name="what"/> is the pages asked for, as the title of <c>SaveThatStopped</c> names them.</summary>
    public static string PublishPages(string what, string course, bool listIsBusy) =>
        $"{what} could not be published {Ending(course, listIsBusy)}";

    /// <summary><c>hidePages</c>: <paramref name="what"/> as for <see cref="PublishPages"/> (ruling 220.2).</summary>
    public static string HidePages(string what, string course, bool listIsBusy) =>
        $"{what} could not be hidden {Ending(course, listIsBusy)}";

    /// <summary><c>duplicatePage</c> (ruling 220.2).</summary>
    public static string DuplicatePage(string course, bool listIsBusy) =>
        $"The page could not be duplicated {Ending(course, listIsBusy)}";

    /// <summary><c>getReadyForTheStartOfTheYear</c> (ruling 220.2).</summary>
    public static string GetReadyForTheStartOfTheYear(int section, string course, bool listIsBusy) =>
        $"{course} Section {section} could not be made ready for the start of the year {Ending(course, listIsBusy)}";

    /// <summary><c>restoreCourseTrailLine</c> or its <c>WhenTheListIsBusy</c> form: the support log's, never on screen.</summary>
    public static string RestoreCourseTrailLine(string course, bool listIsBusy) =>
        listIsBusy
            ? $"Restore of {course} not started: another change was still being made."
            : $"Restore of {course} not started: another change to this course was still being made.";

    /// <summary><c>restoreSectionTrailLine</c> or its <c>WhenTheListIsBusy</c> form: the support log's, never on screen.</summary>
    public static string RestoreSectionTrailLine(int section, string course, bool listIsBusy) =>
        listIsBusy
            ? $"Restore of {course} Section {section} not started: another change was still being made."
            : $"Restore of {course} Section {section} not started: another change to this course was still being made.";
}
