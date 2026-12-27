using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

public static partial class CourseArchiver
{
    // ---- Remove Group (#827, #1002) ------------------------------------------------

    /// <summary>How Remove Group ended: the sentence refusing it (null when it went), and the courses that had a deploy set for later turned off.</summary>
    public sealed record GroupRemoval(string? Refusal, IReadOnlyList<Course> CoursesWithDeploysTurnedOff)
    {
        internal static GroupRemoval Refused(string sentence) => new(sentence, []);
    }

    /// <summary>One course of the group once it is zipped: its archive, what the archive leaves out, and where the archive waits for the step.</summary>
    private sealed class TakenFromAGroup(Course course, string archivePath, HeldBeside held, List<(string Target, UndoJson Value, int Section)> deploys)
    {
        internal Course Course { get; } = course;
        internal string ArchivePath { get; } = archivePath;
        internal HeldBeside Held { get; } = held;
        internal List<(string Target, UndoJson Value, int Section)> Deploys { get; } = deploys;
        internal string? HeldArchive { get; set; }
    }

    /// <summary>
    /// Remove Group (<c>referenceCourses.groups.removeCases</c>, the mac's
    /// <c>archiveAndRemoveGroup</c>): every course in the made group goes to
    /// Archived and the group leaves the shelf, as ONE step with no course.
    /// Every course is archived before anything is removed, so a failure on
    /// the way leaves the courses, the group and Archived as they were.
    /// <paramref name="courses"/> are the courses the group holds; other ones
    /// found inside the shelf's lock refuse it. Run it OFF the UI thread.
    /// </summary>
    public static GroupRemoval RemoveReferenceGroup(string groupId, IReadOnlyList<Course> courses, string coursesDirectory) =>
        RemoveReferenceGroup(groupId, courses, coursesDirectory, undo: null);

    internal static GroupRemoval RemoveReferenceGroup(string groupId, IReadOnlyList<Course> courses, string coursesDirectory,
                                                      UndoForThisProcess? undo, UndoDoor? door = null)
    {
        string name = ReferenceShelfStore.Read(coursesDirectory).Arrangement.GroupWithId(groupId)?.Name ?? "";
        var taken = new List<TakenFromAGroup>();
        string? refusal;
        // Every course is held whole until the removal ends, all or none, as
        // its Undo holds them (#1127, the mac's removeGroup): while one is
        // zipped nothing starts on another, so what is archived is what goes.
        // Looked at before the taking and again after, their own left out.
        string workingFolder = WorkingFolderOf(coursesDirectory);
        var leases = new List<UndoStepLease>();
        foreach (Course course in courses) leases.Add(UndoStepLease.ForWork(workingFolder, course.Code, 0));
        bool isBusy = courses.Any(course => ReferenceGroupActions.IsBusy(workingFolder, course.Code));
        using UndoHeldLeases? held = isBusy ? null : UndoHeldLeases.Take(leases);
        if (isBusy || UndoLeaseCheck.IsAnyHeld(leases, UndoHoldsInThisCopy.Now(excluding: leases))
            || courses.Any(course => CourseActivity.IsPreviewingOrPublishing(workingFolder, course.Code)))
        {
            string another = RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveGroup(name, listIsBusy: false));
            ReferenceShelfStore.NoteNotChanged($"remove the group \"{name}\"", another);
            return GroupRemoval.Refused(another);
        }
        try { refusal = TakeTheGroupOut(groupId, name, courses, coursesDirectory, taken, undo, door); }
        catch (Exception error)
        {
            // The archive that could not be written, a deploy that could not be
            // turned off: said in its own words, and still on the trail.
            ReferenceShelfStore.NoteNotChanged($"remove the group \"{name}\"", error.Message);
            throw;
        }
        if (refusal is not null)
        {
            ReferenceShelfStore.NoteNotChanged($"remove the group \"{name}\"", refusal);
            return GroupRemoval.Refused(refusal);
        }
        string howMany = courses.Count == 1 ? "1 course" : $"{courses.Count} courses";
        ActivityTrail.Note(ActivityTrail.Event.ReferenceGroupRemoved, $"removed the group \"{name}\"; {howMany} went to Archived with it");
        var turnedOff = new List<Course>();
        foreach (TakenFromAGroup one in taken)
        {
            NoteTheDeploysTurnedOff(one.Deploys, one.Course.Code, "turned off: the course was removed");
            if (one.Deploys.Count > 0) turnedOff.Add(one.Course);
            DiscardBuilds(coursesDirectory, one.Course.Code);
        }
        ReferenceShelfStore.SayItChanged(coursesDirectory);
        return new GroupRemoval(null, turnedOff);
    }

    /// <summary>The step, planned and made; the sentence refusing it, or null once it is made. Whatever was zipped for a step that was not made is deleted.</summary>
    private static string? TakeTheGroupOut(string groupId, string name, IReadOnlyList<Course> courses, string coursesDirectory,
                                           List<TakenFromAGroup> taken, UndoForThisProcess? undo, UndoDoor? door)
    {
        string workingFolder = WorkingFolderOf(coursesDirectory);
        UndoActionStep step = UndoActionStep.WithNoCourse(new UndoStepMaker("menu", ReferenceShelfStore.RemoveGroupAction), workingFolder, undo, door);
        bool recoverySettlesIt = false;
        bool made = false;
        try
        {
            var deploysByCourse = new List<List<(string Target, UndoJson Value, int Section)>>();
            foreach (Course course in courses) deploysByCourse.Add(DeploysReadFirst(workingFolder, course.Code, section: null));
            for (int index = 0; index < courses.Count; index++)
            {
                Course course = courses[index];
                using (CourseActivity.BeginCopy(workingFolder, course.Code))
                {
                    string archivePath = ArchiveCourseWithoutRemoving(course, coursesDirectory);
                    var one = new TakenFromAGroup(course, archivePath, new HeldBeside(null, []), deploysByCourse[index]);
                    taken.Add(one);
                    taken[index] = new TakenFromAGroup(course, archivePath,
                        HoldWhatTheArchiveLeavesOut(course.DirectoryPath, archivePath, workingFolder), one.Deploys);
                }
            }
            // Asked again after the zips (#1070), of every course in the group.
            if (courses.Any(course => CourseActivity.CourseIsChangingOutsideUndo(workingFolder, course.Code))) throw new UndoStepAnotherChangeException(false);
            var archiveNamesByFolder = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (TakenFromAGroup one in taken)
            {
                string folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(one.Course.DirectoryPath));
                var heldBy = HeldBy(workingFolder, one.ArchivePath, folderName, one.Held);
                one.HeldArchive = HoldTheArchiveForItsMove(step, workingFolder, one.ArchivePath);
                step.TakeOutTree(one.Course.DirectoryPath, heldBy);
                foreach ((string target, UndoJson value, _) in one.Deploys) step.SetExternal(target, value, null);
                archiveNamesByFolder[folderName] = Path.GetFileName(one.ArchivePath);
            }
            // The shelf's lock, then the list's, and the group's courses read
            // again inside it.
            using ReferenceShelfStore.HeldLock shelf = ReferenceShelfStore.HeldLock.Take(coursesDirectory);
            if (!shelf.IsHeld) return ReferenceGroupWording.CouldNotSaveGroups;
            if (ReferenceShelfStore.PlanGroupRemoval(step, groupId, archiveNamesByFolder, coursesDirectory) is { } refusal) return refusal;
            step.Make();
            made = true;
            return null;
        }
        catch (UndoStepAnotherChangeException another)
        {
            return RefusedForAnotherChange.Said(RefusedForAnotherChange.RemoveGroup(name, another.ListIsBusy));
        }
        catch (UndoStepRefusedException refused)
            when (refused.Refusal.Kind == UndoRefusalKind.CouldNotWrite && refused.Refusal.Path is { } target && step.PlansExternal(target))
        {
            foreach (TakenFromAGroup one in taken)
            {
                var sections = new List<int>();
                bool isThisCourses = false;
                foreach ((string deploy, _, int section) in one.Deploys)
                {
                    if (deploy == target) isThisCourses = true;
                    if (!sections.Contains(section)) sections.Add(section);
                }
                if (!isThisCourses) continue;
                sections.Sort();
                return Plantoir.Core.Assist.ScheduledDeployRemoval.CouldNotTurnItOff(one.Course.Code, sections);
            }
            throw;
        }
        catch (Exception error) when (error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException or UndoStepStoppedByATestException)
        {
            // Stopped part way: its archives are the step's, and recovery settles it.
            recoverySettlesIt = true;
            throw;
        }
        finally
        {
            if (!made && !recoverySettlesIt)
            {
                foreach (TakenFromAGroup one in taken) LetGoOfTheArchive(one);
            }
        }
    }

    /// <summary>An archive made for a removal that did not happen is deleted, with what it leaves out: the course is still there.</summary>
    private static void LetGoOfTheArchive(TakenFromAGroup one)
    {
        foreach (string? zip in new[] { one.HeldArchive, one.ArchivePath, one.Held.Zip })
        {
            if (zip is null) continue;
            try { File.Delete(zip); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
