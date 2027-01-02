using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

public static partial class CourseRestorer
{
    // ---- Restore on a group in Archived (#1002, ruling 79) ---------------------------

    /// <summary>
    /// A group in Archived did not come back, and nothing was changed.
    /// <paramref name="name"/> is whose restore could not be done: the one
    /// course's when it was about that course, else the group's.
    /// </summary>
    public sealed class GroupNotRestoredException(string name, string message, Exception? reason = null) : Exception(message, reason)
    {
        public string Name { get; } = name;
    }

    /// <summary>One course of a group being brought back: its archive, the folder it comes back in, and where its unpacked copy waits for the step.</summary>
    private sealed class ComingBack(ArchivedItem item, string folderName, string staging)
    {
        internal ArchivedItem Item { get; } = item;
        internal string FolderName { get; } = folderName;
        internal string Staging { get; } = staging;
        internal string Payload { get; set; } = "";
    }

    /// <summary>
    /// Brings a group in Archived back to the shelf with every course still in
    /// it (<c>referenceCourses.groups.archived.restore</c>, the mac's
    /// <c>restoreGroup</c>), as ONE step with no course. Every archive is
    /// unpacked and checked before anything moves: all or none. Nothing is
    /// asked; Undo puts all of it back in Archived. Run it OFF the UI thread.
    /// </summary>
    /// <returns>What the teacher is told of the courses' materials (#1257), in the group's order.</returns>
    public static IReadOnlyList<MaterialsNews> RestoreGroup(ArchivedShelf.Group group, string coursesDirectory) => RestoreGroup(group, coursesDirectory, undo: null);

    internal static IReadOnlyList<MaterialsNews> RestoreGroup(ArchivedShelf.Group group, string coursesDirectory, UndoForThisProcess? undo, UndoDoor? door = null)
    {
        string courses = Path.GetFullPath(coursesDirectory);
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(courses))!;
        // Every course is held whole until the restore ends, all or none, as
        // Remove Group holds them. Looked at before the taking and again
        // after, their own left out.
        var leases = new List<UndoStepLease>();
        foreach (ArchivedItem item in group.Items)
        {
            UndoStepLease lease = UndoStepLease.ForWork(workingFolder, item.CourseCode, 0);
            if (!leases.Contains(lease)) leases.Add(lease);
        }
        bool isBusy = group.Items.Any(item => CourseActivity.RestoreFromArchivedWaits(workingFolder, item.CourseCode))
                      || UndoLeaseCheck.IsAnyHeld(leases, UndoHoldsInThisCopy.Now());
        using UndoHeldLeases? held = isBusy ? null : UndoHeldLeases.Take(leases);
        if (isBusy || UndoLeaseCheck.IsAnyHeld(leases, UndoHoldsInThisCopy.Now(excluding: leases))
            || group.Items.Any(item => CourseActivity.IsPreviewingOrPublishing(workingFolder, item.CourseCode)))
            throw AnotherChangeIsUnderWay(group, listIsBusy: false);

        var comingBack = new List<ComingBack>();
        List<MaterialsNews> told;
        try
        {
            ClaimAFolderForEach(group, workingFolder, courses, comingBack);
            foreach (ComingBack one in comingBack) UnpackAndCheck(one);
            told = BringThemBack(group, comingBack, workingFolder, courses, undo, door);
        }
        finally
        {
            foreach (ComingBack one in comingBack)
            {
                RestoreSwap.RemoveStaging(one.Staging);
                ReferenceStaging.Remove(Path.Combine(courses, ReferenceStaging.StagingName(one.FolderName)));
                ReferenceStaging.GiveBack(courses, one.FolderName);
            }
        }
        // Still held, so nothing else opens one before it is locked.
        ReferenceCourseUpkeep.LockCoursesBroughtBack(workingFolder, comingBack.Select(one => one.FolderName).ToList(), UndoTrail.ToTheActivityTrail);
        foreach (ComingBack one in comingBack)
        {
            UnitWordRenamer.ClearRenameRecord(Path.Combine(courses, one.FolderName));
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoredFromABackup, RestoredFromArchivedTrailLine(one.Item, courses, landedAs: one.FolderName));
        }
        ReferenceShelfStore.SayItChanged(coursesDirectory);
        return told;
    }

    /// <summary>
    /// Each name is claimed until the step is made, so no other arrival, nor
    /// another course of the group, is given it. What refuses the restore of
    /// one course into that folder refuses the group's.
    /// </summary>
    private static void ClaimAFolderForEach(ArchivedShelf.Group group, string workingFolder, string courses, List<ComingBack> comingBack)
    {
        foreach (ArchivedItem item in group.Items)
        {
            string archiveName = Path.GetFileName(item.FilePath);
            (ReferenceStaging.Claim claim, string folder) = ReferenceStaging.ClaimTheNextFreeName(courses, item.CourseCode, passingOverAFolderThere: true);
            bool isClaimed = claim.Outcome == ReferenceStaging.Outcome.Claimed;
            if (isClaimed) comingBack.Add(new ComingBack(item, folder, NewArchivedStaging(courses)));
            try
            {
                if (!isClaimed) throw new RestoreException(claim.Reason ?? "");
                // Writes its own line in the trail, which the catch then leaves alone.
                RefuseIfAnyApplies(workingFolder, folder, ownStaging: null, claim: null, WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive, archiveName);
            }
            catch (RestoreException refused)
            {
                NoteArchivedCourseLeftAsItWas(refused, item.CourseCode, archiveName);
                throw new GroupNotRestoredException(item.CourseCode, refused.Message, refused);
            }
        }
    }

    private static void UnpackAndCheck(ComingBack one)
    {
        string courseCode = one.Item.CourseCode;
        try
        {
            one.Payload = UnpackFromArchived(one.Item, courseCode, one.Staging);
            CheckAnArchivedCourse(one.Payload, courseCode);
        }
        catch (Exception error)
        {
            NoteArchivedCourseLeftAsItWas(error, courseCode, Path.GetFileName(one.Item.FilePath));
            throw new GroupNotRestoredException(courseCode, error.Message, error);
        }
    }

    /// <summary>The one step: each archive's move to the held place and its course's folder, then the shelf's file as one change.</summary>
    private static List<MaterialsNews> BringThemBack(ArchivedShelf.Group group, List<ComingBack> comingBack, string workingFolder, string courses,
                                      UndoForThisProcess? undo, UndoDoor? door)
    {
        var told = new List<MaterialsNews>();
        var materialsBack = new List<MaterialsComingBack>();
        var ownZips = new List<string>();
        try
        {
            UndoActionStep step = UndoActionStep.WithNoCourse(new UndoStepMaker("menu", "restoreFromArchive"), workingFolder, undo, door);
            var archiveNamesByFolder = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ComingBack one in comingBack)
            {
                (string heldZip, var heldBy) = HeldByItsArchive(one.Item, workingFolder, one.Payload);
                string place = Path.Combine(courses, one.FolderName);
                string? folderKept = null;
                if (MaterialsComingBack.Plan(one.Payload, place, materialsBack.Select(other => other.Place).ToList()) is { } materials)
                {
                    materialsBack.Add(materials);
                    if (materials.News is { } news)
                    {
                        told.Add(news);
                        string ownZip = HoldItAsItLands(one.Payload, one.FolderName, workingFolder);
                        ownZips.Add(ownZip);
                        heldBy["zip"] = CourseArchiver.RelativeTo(workingFolder, ownZip);
                        heldBy["identity"] = CourseArchiver.IdentityOf(ownZip);
                    }
                    if (materials.IsInsideTheWorkingFolder)
                    {
                        step.TakeInTree(materials.StagedFolder, materials.Place,
                            MaterialsComingBack.HeldBy(CourseArchiver.RelativeTo(workingFolder, heldZip), CourseArchiver.IdentityOf(one.Item.FilePath)));
                    }
                }
                else if (MaterialsComingBack.FolderKept(one.Payload, place, materialsBack) is { } kept)
                {
                    // One that holds more materials than the folder kept stays in Archived, by itself.
                    folderKept = kept;
                    told.Add(new MaterialsNews(kept, ArchiveIsKept: true));
                    heldBy["zip"] = CourseArchiver.RelativeTo(workingFolder, one.Item.FilePath);
                }
                if (folderKept is null) step.MoveAFile(one.Item.FilePath, heldZip);
                step.TakeInTree(one.Payload, place, heldBy);
                archiveNamesByFolder[one.FolderName] = Path.GetFileName(one.Item.FilePath);
                // No built site is left of a course an Undo takes out, nor deployed over the one coming back.
                CourseArchiver.DiscardBuilds(courses, one.FolderName);
            }
            // The shelf's lock, then the list's.
            using ReferenceShelfStore.HeldLock shelf = ReferenceShelfStore.HeldLock.Take(courses);
            string? refusal = shelf.IsHeld
                ? ReferenceShelfStore.PlanGroupArrival(step, group.Made, archiveNamesByFolder, courses)
                : ReferenceGroupWording.CouldNotSaveGroups;
            if (refusal is not null) throw new RestoreException(refusal);
            step.Make();
            return told;
        }
        catch (UndoStepAnotherChangeException another)
        {
            LetGoOfTheMaterials(another);
            throw AnotherChangeIsUnderWay(group, another.ListIsBusy);
        }
        catch (Exception error)
        {
            LetGoOfTheMaterials(error);
            foreach (ComingBack one in comingBack) NoteArchivedCourseLeftAsItWas(error, one.Item.CourseCode, Path.GetFileName(one.Item.FilePath));
            throw new GroupNotRestoredException(group.Title, error.Message, error);
        }

        void LetGoOfTheMaterials(Exception error)
        {
            // One left part way may yet be finished, and then needs them.
            if (error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException or UndoStepStoppedByATestException) return;
            foreach (MaterialsComingBack materials in materialsBack) materials.TakeAway();
            foreach (string ownZip in ownZips)
            {
                try { File.Delete(ownZip); } catch (Exception other) when (other is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    /// <summary>The one course's sentence with the group's name, as Remove Group's has it (ruling 57), and its line in the trail.</summary>
    private static GroupNotRestoredException AnotherChangeIsUnderWay(ArchivedShelf.Group group, bool listIsBusy)
    {
        ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas, RefusedForAnotherChange.RestoreCourseTrailLine(group.Title, listIsBusy));
        return new GroupNotRestoredException(group.Title, RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreCourse(group.Title, listIsBusy)));
    }
}
