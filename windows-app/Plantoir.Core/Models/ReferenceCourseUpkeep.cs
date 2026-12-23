using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// What reading a working folder does for its reference courses (#241/#244):
/// sweeps what an unfinished import left behind, re-asserts every reference
/// course's lock, and turns off any deploy a reference course still has set
/// (<c>scheduledDeployCancellation</c>, "a course kept for reference is met
/// when the working folder is read" — an alarm set before the course was
/// marked). Run OFF the UI thread on every read of the folder; never on a
/// timer. Each part writes a trail line only when it actually did something,
/// so a folder in a steady state leaves no lines at all.
/// </summary>
public static class ReferenceCourseUpkeep
{
    /// <summary>The reason a scheduled deploy is turned off when it belongs to a reference course.</summary>
    public const string TurnedOffBecause = "the course is kept for reference, and is never deployed";

    public static void BringUpToDate(string workingFolder, IReadOnlyList<Course> courses)
    {
        string coursesDirectory = Workspace.CoursesDirectory(workingFolder);
        var swept = ReferenceStaging.SweepLeftoversNamingEach(coursesDirectory);
        foreach (string line in ReferenceStaging.TrailLines(swept))
            ActivityTrail.Note(ActivityTrail.Event.UnfinishedImportForReferenceTidiedAway, line);

        foreach (var course in courses.Where(ReferenceCourse.IsKeptForReference))
        {
            var outcome = ReferenceLock.EnsureLocked(course);
            if (!outcome.IsQuiet)
                ActivityTrail.Note(ActivityTrail.Event.ReferenceCoursePagesLockedAgain, TrailLine(outcome, ReferenceCourse.ShownCode(course)));
            TurnOffItsDeploys(workingFolder, course.Code);
        }
    }

    /// <summary>For a test: nothing has been said yet, as after a launch.</summary>
    internal static void ForgetWhatWasSaid() { }

    /// <summary>
    /// Turns off every deploy a reference course still has set. One that will
    /// not go is said on the trail, a line for each section still set (#890),
    /// and nowhere else: the launcher refuses it on its own when it fires, and
    /// the next read tries again.
    /// </summary>
    private static void TurnOffItsDeploys(string workingFolder, string courseCode)
    {
        IReadOnlyList<int> stillSet = [];
        try
        {
            stillSet = ScheduledDeployRemoval.ScheduledSections(workingFolder, courseCode);
            if (stillSet.Count > 0)
                ScheduledDeployRemoval.TurnOffFirst(workingFolder, courseCode, section: null, TurnedOffBecause);
        }
        catch (Exception)
        {
            // Asked again: a section turned off before the refusal has its own line already.
            try { stillSet = ScheduledDeployRemoval.ScheduledSections(workingFolder, courseCode); }
            catch (Exception) { /* the sections found above are the best there is */ }
            foreach (int section in stillSet)
                ActivityTrail.Note(ActivityTrail.Event.ScheduledDeployCouldNotBeTurnedOff,
                    $"could not turn off: {TurnedOffBecause}", courseCode, section);
        }
    }

    /// <summary>
    /// <c>locked 3 pages of ICS3U again — it is kept for reference</c>, plus the
    /// census when it disagrees and the count that would not stay locked. The
    /// line says only the counts, never a cause: a cloud folder and a volume
    /// with no access rules produce the same numbers.
    /// </summary>
    public static string TrailLine(ReferenceLock.Outcome outcome, string shownCode)
    {
        string line = outcome.Locked > 0
            ? $"locked {(outcome.Locked == 1 ? "1 page" : $"{outcome.Locked} pages")} of {shownCode} again — it is kept for reference"
            : $"checked that {shownCode}’s pages are locked — it is kept for reference";
        if (!outcome.EverythingThatShouldBeLockedIs) line += $"; {outcome.LockedOnDisk} of {outcome.ShouldBeLocked} are locked";
        if (outcome.DidNotTake > 0)
            line += $"; {(outcome.DidNotTake == 1 ? "1 page" : $"{outcome.DidNotTake} pages")} would not stay locked this time";
        return line;
    }

    /// <summary>
    /// Set School Year… — the ONE thing a frozen course still lets a teacher
    /// change, and a label on the shelf rather than a page. Refused, with the
    /// shelf's sentence, when that year already holds the code. Writes
    /// <c>reference course school year changed</c> only when the year really
    /// changed and was saved; a failed write returns
    /// <see cref="ReferenceCourse.CouldNotSetSchoolYear"/> and writes nothing.
    /// </summary>
    /// <returns>Null when done, else the sentence for the teacher.</returns>
    public static string? SetSchoolYear(Course course, int? startingYear, IReadOnlyList<Course> allCourses, DateOnly today) =>
        Said(SetSchoolYearJudged(course, startingYear, allCourses, today));

    /// <summary>
    /// <see cref="SetSchoolYear"/>, with a change that stopped part way and
    /// could not be finished told apart (#899 W8c-1b): the sheet offers Put It
    /// Back for <see cref="SettingWriteResult.CouldNotFinish"/>.
    /// </summary>
    public static SettingWriteResult SetSchoolYearJudged(Course course, int? startingYear, IReadOnlyList<Course> allCourses, DateOnly today)
    {
        string shown = ReferenceCourse.ShownCode(course);
        if (!ReferenceCourse.IsKeptForReference(course)) return new SettingWriteResult.Saved();
        int? before = SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today);
        if (before == startingYear) return new SettingWriteResult.Saved();
        if (ReferenceCourse.ShelfTrouble(shown, startingYear, ReferenceCourse.Shelf(allCourses, today), ignoringFolder: course.Code) is { } trouble)
            return new SettingWriteResult.Refused(trouble);
        return WriteSchoolYearJudged(course, startingYear, today);
    }

    /// <summary>A result as one sentence: null when saved; the alert's title when it could not finish (the mac's <c>write</c>).</summary>
    private static string? Said(SettingWriteResult result) => result switch
    {
        SettingWriteResult.Refused refused => refused.Sentence,
        SettingWriteResult.CouldNotFinish couldNotFinish => couldNotFinish.Offer.Title,
        _ => null,
    };

    /// <summary>
    /// The sheet's write (the mac's <c>SetSchoolYearSheet.write</c>): ONE step
    /// on the list (#899 W8-11, U4a), one <c>editJSON</c> on
    /// <c>reference_school_year</c> in the course's <c>course_config.json</c>,
    /// made by <c>sheet</c>, held by the course, all or none
    /// (<see cref="CourseConfiguration.WriteMemberAsOneStep"/>). A choice that
    /// changes nothing writes nothing, makes no step and leaves no line. A
    /// write that did not go in answers
    /// <see cref="ReferenceCourse.CouldNotSetSchoolYear"/>, this copy then
    /// following the file.
    /// <para>Only the year is written: any other unsaved edit of this copy
    /// (Course Settings open on the same course) stays unsaved. The mac's
    /// sheet calls <c>writeAsOneStep</c>, which writes every change its copy
    /// holds, though its comment says one <c>editJSON</c>; which is right is
    /// parked for a ruling (#899 W8-14 notes, "For the director").</para>
    /// </summary>
    /// <param name="undo">The list, mode and trail: this process's by default, a test's own in a test.</param>
    /// <param name="door">A test's door over <paramref name="undo"/>; the list's own by default.</param>
    internal static string? WriteSchoolYear(Course course, int? startingYear, DateOnly today,
                                            UndoForThisProcess? undo = null, UndoDoor? door = null) =>
        Said(WriteSchoolYearJudged(course, startingYear, today, undo, door));

    /// <summary>
    /// <see cref="WriteSchoolYear"/>, judged (#899 W8c-1b; the mac's
    /// <c>writeJudged</c>): a stop the door finished by content is saved and
    /// says nothing; one put back or holding neither year is refused with
    /// <see cref="ReferenceCourse.CouldNotSetSchoolYear"/>, never offered; one
    /// that could not be finished leaves its offer line and is
    /// <see cref="SettingWriteResult.CouldNotFinish"/>, "school year" and the
    /// old year as the picker labels it.
    /// </summary>
    internal static SettingWriteResult WriteSchoolYearJudged(Course course, int? startingYear, DateOnly today,
                                                            UndoForThisProcess? undo = null, UndoDoor? door = null)
    {
        string shown = ReferenceCourse.ShownCode(course);
        int? before = SchoolYear.Read(course.Configuration.StoredReferenceSchoolYear, today);
        string? workingFolder = HowITeachSettingsRow.WorkingFolderOf(course.DirectoryPath);
        bool changed;
        try
        {
            course.Configuration.SetReferenceSchoolYear(startingYear);
            changed = course.Configuration.WriteMemberAsOneStep(course.ConfigFilePath, "reference_school_year",
                () => new UndoActionStep(new UndoStepMaker("sheet", "setSchoolYear"), workingFolder, course.Code,
                                         section: null, holds: "course", undo: undo, door: door));
        }
        catch (UndoStepCouldNotFinishException couldNotFinish)
        {
            // Left in flight for Put It Back; the year in memory is the file's last saved one.
            try { course.Configuration.DiscardChanges(); } catch { }
            ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved, SettingPutBack.OfferedLine("school year", course.Code));
            return new SettingWriteResult.CouldNotFinish(
                new SettingPutBackOffer(couldNotFinish.Seq, "school year", SchoolYear.PickerLabel(before)));
        }
        catch
        {
            // A held file keeps the window's copy (#874); here the year this
            // call set must not stay on as if it were filed, so it goes too.
            try { if (!course.Configuration.RevertToFile(course.ConfigFilePath)) course.Configuration.DiscardChanges(); } catch { }
            return new SettingWriteResult.Refused(ReferenceCourse.CouldNotSetSchoolYear(shown));
        }
        if (!changed) return new SettingWriteResult.Saved();
        ActivityTrail.Note(ActivityTrail.Event.ReferenceCourseSchoolYearChanged,
            $"filed {shown} ({course.Code}) under {SchoolYear.Name(startingYear)} — it was {SchoolYear.Name(before)}");
        return new SettingWriteResult.Saved();
    }
}
