using System.Globalization;
using System.IO.Compression;
using System.Text;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Brings an archived course or section back. Nothing is ever written over —
/// what is in the way may be newer work, so the restore refuses and explains.
/// </summary>
public static partial class CourseRestorer
{
    public class RestoreException(string message) : Exception(message);

    /// <summary>What an earlier restore of the course left on this computer could not be tidied up at the press (#1163): nothing was changed.</summary>
    public sealed class EarlierRestoreNotTidiedException(string courseCode) : RestoreException(RestoreWholeCourseWording.EarlierRestoreNotTidied(courseCode));

    /// <summary>
    /// Restore in Archived: a folder with the course's name is there and is
    /// not a listed course (#1162, ruling 217 number 3; the mac's
    /// <c>Problem.folderInTheWay</c>). Nothing was changed.
    /// <see cref="Folder"/> is what the alert's Show in File Explorer shows.
    /// </summary>
    public sealed class FolderInTheWayException(string courseCode, string folder) : RestoreException(RestoreWholeCourseWording.FolderInTheWay(courseCode))
    {
        public string Folder { get; } = folder;
    }

    /// <summary>
    /// The backup file itself would not unpack (#912 W9, the mac's
    /// <c>CourseRestorer.Problem.backupWillNotUnpack</c>, #785 MP2): damaged,
    /// or not finished downloading. Its message stays the archive's sentence
    /// with <see cref="RestoreSwap.ReasonWhenTheUnpackerFails"/>, so the
    /// assistant window's section restore and an Archived section say what
    /// they said; the Backups doors tell it apart by its TYPE and say
    /// Russell's <see cref="RestoreWholeCourseWording.BackupCouldNotBeOpenedTitle"/>
    /// over <see cref="RestoreWholeCourseWording.BackupCouldNotBeOpened"/>
    /// (<see cref="RestoreWholeCourseWording.AlertForARefusedRestore"/>).
    /// Made in one place: <see cref="RestoreSwap.WhatAFailedUnpackSays"/>.
    /// </summary>
    public sealed class BackupWillNotUnpack() : RestoreException(ArchiveUnreadable(RestoreSwap.ReasonWhenTheUnpackerFails));

    /// <summary>
    /// The backup holds no folder named <paramref name="expectedName"/> (#912 night 1w, the mac's
    /// <c>Problem.backupHoldsNoCopy</c>). Its message stays the archive's sentence, so Restore from
    /// Archived says what it said (the mac's review M1); the Backups doors tell it apart by its TYPE
    /// (<see cref="RestoreWholeCourseWording.AlertForARefusedRestore"/>).
    /// </summary>
    public sealed class BackupHoldsNoCopy(string expectedName) : RestoreException(ArchiveUnreadable("it does not contain " + expectedName));

    /// <summary>
    /// The course settings inside the backup do not read (#912 night 1w, the mac's
    /// <c>Problem.backupSettingsUnreadable</c>); the archive's sentence kept, told apart by its TYPE.
    /// </summary>
    public sealed class BackupSettingsUnreadable() : RestoreException(ArchiveUnreadable(SettingsCouldNotBeRead));

    /// <summary>The archive sentence's reason when the course settings inside a backup do not read.</summary>
    public const string SettingsCouldNotBeRead = "its course settings could not be read";

    /// <summary>
    /// A one-section restore moved a file and then could not move every file
    /// back (#911, the mac's <c>sectionRestoreStoppedPartWay</c>): the message
    /// is the whole sentence, <c>wording.stoppedPartWay</c> or
    /// <c>stoppedPartWayNothingToOpen</c>, so a caller says it as it is and
    /// never puts "Nothing was put back:" in front.
    /// </summary>
    public sealed class SectionRestoreStoppedPartWay(string message) : RestoreException(message);

    public static void Restore(ArchivedItem item, string coursesDirectory, IReadOnlyList<Course> courses) =>
        Restore(item, coursesDirectory, courses, undo: null);

    /// <summary>Called with the staging folder once its record is written, before the unpack (a test looks); nothing in the product sets it.</summary>
    [ThreadStatic] internal static Action<string>? WhileStaged;

    /// <summary>
    /// Restore from Archive (#949 S3, the mac's u7-4): the archive is unpacked
    /// once into <c>courses/.internal/restoring/&lt;id&gt;/backup/</c>, with a
    /// record at <c>unpacking</c> naming this process (<c>from: archived</c>)
    /// written first, so a restore killed before its step is swept by
    /// <see cref="RestoreSettle"/>; checked as before; then ONE step,
    /// <c>restoreFromArchive</c>: the folder taken in as a <c>createTree</c>
    /// held by the archive, and the archive MOVED into the held place, not
    /// deleted (a section: the settings' section list too), all or none. The
    /// held archive goes for good only when the step leaves the list.
    /// </summary>
    internal static void Restore(ArchivedItem item, string coursesDirectory, IReadOnlyList<Course> courses, UndoForThisProcess? undo, UndoDoor? door = null,
                                 Action<MaterialsNews>? tellOfMaterials = null)
    {
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
        if (item.SectionNumber is int section)
        {
            Course? course = courses.FirstOrDefault(c => c.Code == item.CourseCode);
            if (course is null)
                throw new RestoreException(RestoreWholeCourseWording.SectionNeedsItsCourse(item.CourseCode));
            if (ReferenceCourse.IsKeptForReference(course))
                throw new RestoreException(ReferenceCourse.StaysAsItIs(ReferenceCourse.ShownCode(course)));
            string sectionDir = course.SectionDirectory(section);
            if (Directory.Exists(sectionDir))
            {
                RestoreOverTheSectionThere(item, section, course, coursesDirectory, undo, theArchiveOffThisThread: false).GetAwaiter().GetResult();
                return;
            }
            RestoreAsOneStep(item, coursesDirectory, workingFolder, "section" + section, sectionDir, course, undo, door, beforeTheStep: null);
        }
        else
        {
            string courseDir = Path.Combine(coursesDirectory, item.CourseCode);
            if (CourseToMoveToArchived(item, courses) is { } current)
            {
                // The one row's door, on this thread: the archive of the course is made here too.
                RestoreOverTheCourseThere(item, current, coursesDirectory, undo, theArchiveOffThisThread: false).GetAwaiter().GetResult();
                return;
            }
            if (IsKeptForReference(item))
            {
                RestoreAReferenceCourse(item, coursesDirectory, undo, door, tellOfMaterials);
                return;
            }
            if (Directory.Exists(courseDir))
            {
                // A folder of that name which is not a course in the sidebar (a listed one moves to Archived first,
                // #1162): said by name, with what to do (ruling 217 number 3).
                WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.DidNotGoAhead.FolderInTheWay, item.CourseCode, Path.GetFileName(item.FilePath));
                throw new FolderInTheWayException(item.CourseCode, courseDir);
            }
            // The same lease and refusals as a restore from Backups (873-6a), asked
            // before the unpack and again just before the step.
            // #949 S3 review M1 (the mac's noteArchivedCourseLeftAsItWas, u7-4 fix 2): a whole-course
            // restore that does not go ahead leaves its "left as it was" line, as the old route did.
            string archiveName = Path.GetFileName(item.FilePath);
            try
            {
                using var lease = Assist.WorkLease.Take(workingFolder, item.CourseCode, Assist.WorkLease.Building);
                RefuseIfAnyApplies(workingFolder, item.CourseCode, ownStaging: null, lease.Claim,
                    WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive, archiveName);
                RestoreSwap.CourseHold? hold = RestoreSwap.HoldTheCourse(item.CourseCode, Path.GetFullPath(coursesDirectory));
                if (hold is null)
                {
                    WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.DidNotGoAhead.AnotherRestore, item.CourseCode, archiveName);
                    RestoreException another = RestoreWholeCourseWording.Problem(new RestoreSwap.Failure.AnotherRestoreUnderWay(), item.CourseCode, settingsAreBack: false, archived: false);
                    another.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
                    throw another;
                }
                try
                {
                    RestoreAsOneStep(item, coursesDirectory, workingFolder, item.CourseCode, courseDir, course: null, undo, door,
                        beforeTheStep: staging => RefuseIfAnyApplies(workingFolder, item.CourseCode, staging, lease.Claim,
                            WholeCourseRestoreTrail.AskedWhen.BeforeTheSwap, archiveName), tellOfMaterials);
                }
                finally
                {
                    RestoreSwap.LetGo(hold);
                }
            }
            catch (Exception error)
            {
                NoteArchivedCourseLeftAsItWas(error, item.CourseCode, archiveName);
                throw;
            }
            LockAgainIfKeptForReference(courseDir);
            // #949 S3 review L1: the unit-word rename record outlives a removal; a restore clears it, as the old route's FinishAfterTheCommit did.
            UnitWordRenamer.ClearRenameRecord(courseDir);
        }
    }

    /// <summary>
    /// The course a whole-course Restore in Archived takes the place of
    /// (#1162, <c>restoreWholeCourse.fromArchivedCases</c>): the one in the
    /// sidebar with the archive's folder name. Null when there is none, and
    /// when either is kept for reference: nothing changes places in Reference
    /// Courses (ruling 213 number 2).
    /// </summary>
    internal static Course? CourseToMoveToArchived(ArchivedItem item, IReadOnlyList<Course> courses)
    {
        if (item.SectionNumber is not null) return null;
        Course? current = courses.FirstOrDefault(course => string.Equals(course.Code, item.CourseCode, StringComparison.OrdinalIgnoreCase));
        return current is null || ReferenceCourse.IsKeptForReference(current) || IsKeptForReference(item) ? null : current;
    }

    /// <summary>
    /// Restore in Archived for the door that has the time (#1162): the course
    /// that is there moves to Archived and the copy takes its place, or the
    /// copy is added. The archive of the course is made off this thread.
    /// Returns what the restore kept, to be said as a backup's restore says
    /// it, or null when nothing was replaced. A whole course's trail line is
    /// written here, naming the archive made of the course first.
    /// </summary>
    public static async Task<FromArchived> RestoreFromArchived(ArchivedItem item, string coursesDirectory, IReadOnlyList<Course> courses)
    {
        RestoreSwap.Restored? restored = null;
        LeftOutFoldersKept? leftOutOfTheSection = null;
        string? archivedFirst = null;
        bool isKeptForReference = false;
        string landedAs = item.CourseCode;
        MaterialsNews? materials = null;
        if (CourseToMoveToArchived(item, courses) is { } current)
            (restored, archivedFirst) = await RestoreOverTheCourseThere(item, current, coursesDirectory, undo: null, theArchiveOffThisThread: true);
        else if (SectionToMoveToArchived(item, courses) is { } itsCourse)
            leftOutOfTheSection = await RestoreOverTheSectionThere(item, item.SectionNumber!.Value, itsCourse, coursesDirectory, undo: null, theArchiveOffThisThread: true);
        else if (item.SectionNumber is null && IsKeptForReference(item))
        {
            isKeptForReference = true;
            landedAs = RestoreAReferenceCourse(item, coursesDirectory, undo: null, door: null, news => materials = news);
        }
        else
            Restore(item, coursesDirectory, courses, undo: null, tellOfMaterials: news => materials = news);
        if (item.SectionNumber is null)
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoredFromABackup, RestoredFromArchivedTrailLine(item, coursesDirectory, archivedFirst, landedAs));
        // A course kept for reference is not taught, so no new year starts with it.
        if (item.SectionNumber is null && !isKeptForReference)
        {
            string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
            BuildOutputLocation.MarkRestoredFromArchived(BuildOutputLocation.BuildsRootFor(workingFolder), landedAs, DateTime.UtcNow);
        }
        return new FromArchived(landedAs, restored, leftOutOfTheSection) { Materials = materials };
    }

    /// <summary>
    /// What Restore in Archived did: the folder the course is in now, to be
    /// selected; what a restore over a course kept; and, after a restore over
    /// a section, the folders archives leave out that were in it (ruling 217
    /// number 2), which are to be said when there are any.
    /// </summary>
    public sealed record FromArchived(string CourseCode, RestoreSwap.Restored? Restored, LeftOutFoldersKept? LeftOutOfTheSection)
    {
        /// <summary>What the teacher is told of the materials of a course that took no other's place (#1257); a restore over one says it in <see cref="Restored"/>.</summary>
        public MaterialsNews? Materials { get; init; }
    }

    /// <summary>The course whose section a Restore in Archived takes the place of (<c>fromArchivedSectionCases</c>), or null.</summary>
    internal static Course? SectionToMoveToArchived(ArchivedItem item, IReadOnlyList<Course> courses)
    {
        if (item.SectionNumber is not int section) return null;
        Course? course = courses.FirstOrDefault(one => string.Equals(one.Code, item.CourseCode, StringComparison.OrdinalIgnoreCase));
        return course is not null && !ReferenceCourse.IsKeptForReference(course) && Directory.Exists(course.SectionDirectory(section)) ? course : null;
    }

    /// <summary>Whether the archived copy of a whole course says it is kept for reference, read from the settings inside the zip; false when they cannot be read.</summary>
    internal static bool IsKeptForReference(ArchivedItem item)
    {
        if (item.SectionNumber is not null) return false;
        try
        {
            using var zip = System.IO.Compression.ZipFile.OpenRead(item.FilePath);
            foreach (var entry in zip.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (MaterialsInAZip.IsAmongThem(name)) continue;
                if (!name.EndsWith("/" + RestoreSwap.SettingsFileName, StringComparison.Ordinal) || name.Count(letter => letter == '/') != 1) continue;
                using var reader = new StreamReader(entry.Open());
                return System.Text.Json.Nodes.JsonNode.Parse(reader.ReadToEnd())?["kept_for_reference"] is System.Text.Json.Nodes.JsonValue marker
                    && marker.TryGetValue(out bool kept) && kept;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException) { }
        return false;
    }

    /// <summary>
    /// A course kept for reference comes back beside what is there (#1162,
    /// ruling 213 number 2, <c>fromArchivedReferenceCases</c>): under its own
    /// name while that is free in its school year, else the next number a
    /// teacher reads after it ("ICS3U 2"); and in its own folder, else the
    /// next free folder name. One step, no question. Returns the folder.
    /// </summary>
    internal static string RestoreAReferenceCourse(ArchivedItem item, string coursesDirectory, UndoForThisProcess? undo, UndoDoor? door,
                                                   Action<MaterialsNews>? tellOfMaterials = null)
    {
        string courses = Path.GetFullPath(coursesDirectory);
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(courses))!;
        string archiveName = Path.GetFileName(item.FilePath);
        (ReferenceStaging.Claim claim, string folder) = ReferenceStaging.ClaimTheNextFreeName(courses, item.CourseCode, passingOverAFolderThere: true);
        if (claim.Outcome != ReferenceStaging.Outcome.Claimed) throw new RestoreException(claim.Reason ?? "");
        try
        {
            using var lease = Assist.WorkLease.Take(workingFolder, folder, Assist.WorkLease.Building);
            RefuseIfAnyApplies(workingFolder, folder, ownStaging: null, lease.Claim, WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive, archiveName);
            RestoreAsOneStep(item, coursesDirectory, workingFolder, item.CourseCode, Path.Combine(courses, folder), course: null, undo, door, beforeTheStep: null,
                tellOfMaterials);
        }
        catch (Exception error)
        {
            NoteArchivedCourseLeftAsItWas(error, item.CourseCode, archiveName);
            throw;
        }
        finally
        {
            ReferenceStaging.Remove(Path.Combine(courses, ReferenceStaging.StagingName(folder)));
            ReferenceStaging.GiveBack(courses, folder);
        }
        LockAgainIfKeptForReference(Path.Combine(courses, folder));
        UnitWordRenamer.ClearRenameRecord(Path.Combine(courses, folder));
        return folder;
    }

    /// <summary>Whether the name of a course kept for reference, number and all, is taken in its school year, and the number it comes back under when it is (none when the code by itself is free).</summary>
    internal static (bool NameIsTaken, int? Number) NumberForAReferenceCourseComingBack(CourseConfiguration settings, string folderInTheArchive, IReadOnlyCollection<ReferenceCourse.Shelved> shelf)
    {
        string code = settings.CourseCode.Trim().Length > 0 ? settings.CourseCode : folderInTheArchive;
        var place = ReferenceShelf.Place.ForYear(SchoolYear.Read(settings.StoredReferenceSchoolYear, DateOnly.FromDateTime(DateTime.Now)));
        if (ReferenceCourse.CourseInTheWay(ReferenceCourse.ShownName(code, settings.ReferenceCopyNumber), place, shelf) is null)
            return (false, settings.ReferenceCopyNumber);
        return (true, ReferenceCourse.CopyNumberForAnArrival(code, place, shelf));
    }

    /// <summary>
    /// The archived section in the place of the one that is there (#1162,
    /// ruling 213 number 1): the archive unpacked and checked, the section
    /// that is there archived, then ONE step, <c>restoreFromArchive</c>, swaps
    /// the section's folder by the one staged swap and moves the archive out
    /// of Archived. The settings' section list and the pages outside the
    /// section are left as they are. The refusals of a whole course are asked
    /// before the copy and after it, as there. The trail says which copy was
    /// made and where a folder archives leave out is kept.
    /// </summary>
    /// <returns>The folders archives leave out that were in the section it replaced, and where they are kept.</returns>
    internal static async Task<LeftOutFoldersKept> RestoreOverTheSectionThere(ArchivedItem item, int section, Course course, string coursesDirectory,
        UndoForThisProcess? undo, bool theArchiveOffThisThread, SectionSwapHooks? hooks = null)
    {
        hooks ??= SectionSwapHooks.Real;
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
        string code = course.Code;
        string courseDir = Path.Combine(coursesDirectory, code);
        string archiveName = Path.GetFileName(item.FilePath);
        using var holding = CourseActivity.BeginRestore(workingFolder, code);
        using var lease = Assist.WorkLease.Take(workingFolder, code, Assist.WorkLease.Building);
        RefuseIfAnyApplies(workingFolder, code, ownStaging: null, lease.Claim, WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive, archiveName);
        var staging = new RestoreStaging(coursesDirectory);
        try
        {
            string folderName = "section" + section;
            string unpacked = staging.Unpack(item.FilePath, folderName, hooks);
            // Laid out as the course is: the swap reads the section's folder by its name.
            string payload = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(unpacked))!;
            if (!Directory.Exists(Path.Combine(payload, folderName))) Directory.Move(unpacked, Path.Combine(payload, folderName));
            string copy;
            // A quit asks about this copy while it is zipped, as for a whole course's (#1257).
            using (CourseActivity.BeginCopy(workingFolder, code))
            {
                copy = theArchiveOffThisThread
                    ? await Task.Run(() => CourseArchiver.SafetyCopyOfASection(course, section, coursesDirectory))
                    : CourseArchiver.SafetyCopyOfASection(course, section, coursesDirectory);
            }
            RefuseIfAnyApplies(workingFolder, code, staging.Folder, lease.Claim, WholeCourseRestoreTrail.AskedWhen.AfterTheArchive, archiveName);
            RestoreRecord record = SectionRecord(new BackupItem(code, item.ArchivedAt, item.FilePath), section, RestoreRecord.AssistantRoute);
            record.From = "archived";
            staging.Record = record;
            PutInTheCoursesForm(code, courseDir, Path.Combine(payload, folderName), section);
            UndoRestoreSectionStep step = UndoRestoreSectionStep.FromArchived(workingFolder, code, section, item.FilePath, undo);
            try { record.JournalStep = step.Begin(courseDir, payload, Array.Empty<PlannedPage>(), scratch: staging.Folder); hooks.Reached(SwapPoint.StepBegun); }
            catch (UndoStepAnotherChangeException another)
            {
                ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                    RefusedForAnotherChange.RestoreSectionTrailLine(section, code, another.ListIsBusy), code, section);
                throw new RestoreException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreSection(section, code, another.ListIsBusy)));
            }
            Func<UndoListForARestore> theList = undo is null
                ? UndoListForARestore.OfThisProcess(coursesDirectory)
                : () => new UndoListForARestore(undo.Journal, undo.Trail, UndoDoor.FinishWait);
            LeftOutFoldersKept leftOutKept;
            try
            {
                leftOutKept = SwapSectionHoldingTheList(section, courseDir, payload, Array.Empty<OneSectionRestore.OutsideFile>(), staging, hooks,
                    keepingWhatWasReplaced: null, theList, thenInsideTheLock: () => { }, ownStep: () => step.Seq);
            }
            catch (WayBackDidNotFinish)
            {
                var kept = KeepTheSetAsideFiles(staging.Aside, section, code, coursesDirectory);
                staging.KeepAside = kept.IsStillInStaging;
                var stopped = new SectionRestoreStoppedPartWay(StoppedPartWaySentence(section, kept.PathToSay, archived: true));
                step.Close(stopped);
                throw stopped;
            }
            catch (Exception error)
            {
                step.Close(error);
                throw;
            }
            step.Close(null);
            CourseArchiver.DiscardBuilds(coursesDirectory, code, section);
            ActivityTrail.Note(ActivityTrail.Event.SectionRestored,
                ActivityTrail.RestoredASectionFromArchivedLine(archiveName, Path.GetFileName(copy)), code, section);
            ActivityTrail.NoteSectionRestoreKeptFiles(leftOutKept.KeptAt, leftOutKept.InsideTheSection.Count, code, section);
            return leftOutKept;
        }
        finally
        {
            staging.Finish();
        }
    }

    /// <summary>
    /// The archive's copy in the place of the course that is there (#1162,
    /// ruling 211 question 14 b): <see cref="RestoreWholeCourse"/>'s order,
    /// from Archived. The course is archived first; then ONE step,
    /// <c>restoreFromArchive</c>, puts the copy in by the one staged swap and
    /// moves the archive restored from out of Archived.
    /// </summary>
    /// <returns>What the restore kept, and the archive made of the course first.</returns>
    internal static async Task<(RestoreSwap.Restored Restored, string ArchivedFirst)> RestoreOverTheCourseThere(ArchivedItem item, Course current, string coursesDirectory,
        UndoForThisProcess? undo, bool theArchiveOffThisThread)
    {
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
        // The course's folder as it is spelled on the disk, so the copy goes into that folder.
        string code = current.Code;
        string archiveName = Path.GetFileName(item.FilePath);
        try
        {
            using var holding = CourseActivity.BeginRestore(workingFolder, code);
            using var lease = Assist.WorkLease.Take(workingFolder, code, Assist.WorkLease.Building);
            RefuseIfAnyApplies(workingFolder, code, ownStaging: null, lease.Claim, WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive, archiveName);
            if (SpaceShortfall(Path.Combine(coursesDirectory, code), item.FilePath, coursesDirectory) is { } shortfall)
            {
                WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.DidNotGoAhead.NotEnoughSpace, code, archiveName);
                var noRoom = new RestoreException(RestoreWholeCourseWording.NotEnoughSpace(code, shortfall));
                noRoom.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
                throw noRoom;
            }
            DateTime archiveBegan = DateTime.UtcNow;
            string archivedFirst;
            // While it is zipped, a quit asks about this copy; once it is made, the quit waits for the restore (#1257).
            using (CourseActivity.BeginCopy(workingFolder, code))
            {
                archivedFirst = theArchiveOffThisThread
                    ? await Task.Run(() => CourseArchiver.SafetyCopyBeforeRestoring(current, coursesDirectory))
                    : CourseArchiver.SafetyCopyBeforeRestoring(current, coursesDirectory);
            }
            RefuseIfAnyApplies(workingFolder, code, ownStaging: null, lease.Claim, WholeCourseRestoreTrail.AskedWhen.AfterTheArchive, archiveName);
            var step = new UndoRestoreBackupStep(workingFolder, code, item.FilePath, archivedFirst, isSmall: false, undo, fromArchived: true);
            var hooks = RestoreSwap.Hooks.Real with
            {
                BeforeTheSwap = staging => RefuseIfAnyApplies(workingFolder, code, staging, lease.Claim,
                    WholeCourseRestoreTrail.AskedWhen.BeforeTheSwap, archiveName),
                BeginTheStep = (payload, isAnArrival) => BeginTheRestoresStep(step, payload, isAnArrival, code),
            };
            Func<UndoListForARestore>? theList = undo is null
                ? null
                : () => new UndoListForARestore(undo.Journal, undo.Trail, UndoDoor.FinishWait);
            RestoreSwap.Restored restored;
            // The engine notes its own failures, once.
            try
            {
                restored = RestoreWholeCourseFrom(item.FilePath, code, coursesDirectory, hooks,
                    archivedFirst: archivedFirst, fromArchived: true, archiveBegan: archiveBegan, theList: theList, step: step);
            }
            catch (Exception error)
            {
                error.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
                throw;
            }
            return (restored, archivedFirst);
        }
        catch (Exception error)
        {
            NoteArchivedCourseLeftAsItWas(error, code, archiveName);
            throw;
        }
    }

    /// <summary>
    /// The line for a whole-course Restore from Archive that did not go ahead
    /// (the mac's <c>noteArchivedCourseLeftAsItWas</c>): a refusal was noted
    /// where it was asked; an archive or its settings that could not be read is
    /// the backup that could not be read, with the unpacker's own words; any
    /// other problem "it could not finish".
    /// </summary>
    private static void NoteArchivedCourseLeftAsItWas(Exception error, string courseCode, string archiveName)
    {
        object? kind = error.Data[WholeCourseRestoreTrail.Kind];
        if (kind is WholeCourseRestoreTrail.Refusal) return;
        // The engine's own kinds (a disk that filled, a move that failed, a stop part way) as the mac notes them
        // (#949 S4b, the S4a review's LOW 3), never "it could not finish".
        if (error is RestoreSwap.DiskFilledWhileUnpacking)
        {
            WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.DidNotGoAhead.RanOutOfSpace, courseCode, archiveName);
            return;
        }
        if (error is RestoreSwap.Failure.NoSpace or RestoreSwap.Failure.LeftAsItWas or RestoreSwap.Failure.StoppedPartWay)
        {
            var failure = (RestoreSwap.Failure)error;
            WholeCourseRestoreTrail.NoteTheEngineFailure(failure, courseCode, archiveName);
            return;
        }
        WholeCourseRestoreTrail.DidNotGoAhead why = kind is WholeCourseRestoreTrail.Unreadable || error is BackupSettingsUnreadable
            ? WholeCourseRestoreTrail.DidNotGoAhead.Unreadable
            : WholeCourseRestoreTrail.DidNotGoAhead.OtherProblem;
        string? unpackerSaid = error.Data[RestoreSwap.UnpackerSaid] as string;
        WholeCourseRestoreTrail.NoteDidNotGoAhead(why, courseCode, archiveName, detail: unpackerSaid);
    }

    /// <summary>A staging folder for one archive, not made yet, where a restore that was killed is swept (<see cref="RestoreSettle"/>).</summary>
    internal static string NewArchivedStaging(string courses) =>
        Path.Combine(courses, ".internal", RestoreSwap.RestoringName, Guid.NewGuid().ToString("D").ToUpperInvariant());

    /// <summary>The archive unpacked into <paramref name="staging"/>, whose record is written first; returns the folder it held.</summary>
    private static string UnpackFromArchived(ArchivedItem item, string expectedName, string staging)
    {
        MakeStagingThatIsSwept(staging, item.CourseCode, Path.GetFileName(item.FilePath));
        WhileStaged?.Invoke(staging);
        return RestoreSwap.UnpackBesideTheCourses(
            item.FilePath, expectedName, Path.Combine(staging, RestoreSwap.UnpackName), unpackedAnEntry: null);
    }

    /// <summary>A staging folder with its record, so that one left by a Plantoir that stopped is cleared (the mac's <c>stagingWhereItIsSwept</c>).</summary>
    internal static void MakeStagingThatIsSwept(string staging, string courseCode, string archiveName)
    {
        Directory.CreateDirectory(staging);
        var record = new RestoreRecord
        {
            Course = courseCode,
            Backup = archiveName,
            From = "archived",
            Phase = RestoreRecord.Unpacking,
            Computer = ThisComputer.Id,
            Owner = Assist.WorkLease.LeaseBody(withStart: true),
            WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow),
        };
        RestoreRecord.Write(record, staging); // unpacking, before the unpack
    }

    /// <summary>Throws unless <paramref name="payload"/>, unpacked from Archived, is a copy of the course with settings that can be read.</summary>
    private static void CheckAnArchivedCourse(string payload, string courseCode)
    {
        RefuseADifferentCourse(payload, courseCode);
        try { CourseConfiguration.Load(Path.Combine(payload, RestoreSwap.SettingsFileName)); }
        catch (Exception error) when (error is not RestoreException) { throw new BackupSettingsUnreadable(); }
    }

    /// <summary>
    /// Where <paramref name="item"/>'s archive goes in a restore's step, the
    /// held place made for it, and the <c>heldBy</c> of the folder that comes
    /// out of it. Read before the move: a rename keeps the identity.
    /// </summary>
    private static (string HeldZip, System.Text.Json.Nodes.JsonObject HeldBy) HeldByItsArchive(ArchivedItem item, string workingFolder, string payload)
    {
        string heldPlace = Path.Combine(workingFolder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(heldPlace);
        string heldZip = Path.Combine(heldPlace, Path.GetFileName(item.FilePath));
        return (heldZip, new System.Text.Json.Nodes.JsonObject
        {
            ["zip"] = CourseArchiver.RelativeTo(workingFolder, heldZip),
            ["identity"] = CourseArchiver.IdentityOf(item.FilePath),
            ["inZip"] = Path.GetFileName(Path.TrimEndingDirectorySeparator(payload)),
        });
    }

    /// <summary>The unpack into staging, its checks, and the one step (#949 S3).</summary>
    private static void RestoreAsOneStep(ArchivedItem item, string coursesDirectory, string workingFolder, string expectedName, string place,
                                         Course? course, UndoForThisProcess? undo, UndoDoor? door, Action<string>? beforeTheStep,
                                         Action<MaterialsNews>? tellOfMaterials = null)
    {
        string staging = NewArchivedStaging(Path.GetFullPath(coursesDirectory));
        try
        {
            string payload = UnpackFromArchived(item, expectedName, staging);
            if (course is null) CheckAnArchivedCourse(payload, item.CourseCode);
            bool pagesTookTheCoursesForm = course is not null && item.SectionNumber is int itsNumber
                                           && PutInTheCoursesForm(course.Code, course.DirectoryPath, payload, itsNumber);
            beforeTheStep?.Invoke(staging);
            try
            {
                if (MakeTheRestore(item, workingFolder, payload, place, course, pagesTookTheCoursesForm, undo, door) is { } news) tellOfMaterials?.Invoke(news);
            }
            catch (UndoStepAnotherChangeException another)
            {
                // Nothing moved: said as another change still being made, with Round 18's trail line (Win-36's sentences).
                int sectionNumber = item.SectionNumber ?? 0;
                string trail = item.SectionNumber is int section
                    ? RefusedForAnotherChange.RestoreSectionTrailLine(section, item.CourseCode, another.ListIsBusy)
                    : RefusedForAnotherChange.RestoreCourseTrailLine(item.CourseCode, another.ListIsBusy);
                ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas, trail, item.CourseCode, sectionNumber);
                var refused = new RestoreException(RefusedForAnotherChange.Said(item.SectionNumber is int number
                    ? RefusedForAnotherChange.RestoreSection(number, item.CourseCode, another.ListIsBusy)
                    : RefusedForAnotherChange.RestoreCourse(item.CourseCode, another.ListIsBusy)));
                // Its line is written above: the course route's catch never notes it again.
                refused.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
                throw refused;
            }
        }
        finally
        {
            RestoreSwap.RemoveStaging(staging);
        }
    }

    /// <returns>What the teacher is told of a whole course's materials, or null.</returns>
    private static MaterialsNews? MakeTheRestore(ArchivedItem item, string workingFolder, string payload, string place, Course? course,
                                       bool pagesTookTheCoursesForm, UndoForThisProcess? undo, UndoDoor? door)
    {
        int? section = item.SectionNumber;
        (string heldZip, System.Text.Json.Nodes.JsonObject heldBy) = HeldByItsArchive(item, workingFolder, payload);
        string heldPlace = Path.GetDirectoryName(heldZip)!;
        // A whole course's own folder name, which a course kept for reference may come back under the next of (#1162).
        string landsAs = section is null ? Path.GetFileName(Path.TrimEndingDirectorySeparator(place)) : item.CourseCode;
        MaterialsComingBack? materials = section is null ? MaterialsComingBack.Plan(payload, place) : null;
        // An archive that holds more materials than the folder kept stays in Archived, and the step holds the course by it there (#1257).
        string? folderKept = section is null && materials is null ? MaterialsComingBack.FolderKept(payload, place) : null;
        System.Text.Json.Nodes.JsonObject identity = CourseArchiver.IdentityOf(item.FilePath);
        if (folderKept is not null) heldBy["zip"] = CourseArchiver.RelativeTo(workingFolder, item.FilePath);
        // What comes back is no longer what the archive holds when a course took a new number or a section's
        // pages took the course's form (#1070): Redo then makes it from a zip of its own.
        string itsNameInItsOwnZip = section is int sectionNumber ? "section" + sectionNumber : landsAs;
        string? zipOfItsOwn;
        try
        {
            zipOfItsOwn = section is null ? HoldItUnderItsNewNumber(payload, landsAs, item.CourseCode, workingFolder, heldPlace)
                : pagesTookTheCoursesForm ? HoldItAsItComesBack(payload, itsNameInItsOwnZip, item.CourseCode + "-" + itsNameInItsOwnZip, heldPlace)
                : null;
            // The unpacked course records the new folder for its materials, as the archive's copy does not.
            if (materials is { IsInstead: true } && zipOfItsOwn is null) zipOfItsOwn = HoldItAsItComesBack(payload, landsAs, landsAs, heldPlace);
        }
        catch
        {
            materials?.TakeAway();
            throw;
        }
        if (zipOfItsOwn is not null)
        {
            heldBy = new System.Text.Json.Nodes.JsonObject
            {
                ["zip"] = CourseArchiver.RelativeTo(workingFolder, zipOfItsOwn),
                ["identity"] = CourseArchiver.IdentityOf(zipOfItsOwn),
                ["inZip"] = itsNameInItsOwnZip,
            };
        }
        // Once the step is asked for, only its own refusal says the list does not hold it. After any other error the
        // zip stays: a step finished later is undone and made again from it, and the list deletes it with the step.
        bool theListMayHoldTheStep = false;
        try { MakeTheStep(); }
        catch (Exception error)
        {
            materials?.TakeAway(error);
            if (zipOfItsOwn is not null && !theListMayHoldTheStep)
            {
                try { File.Delete(zipOfItsOwn); } catch (Exception other) when (other is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
        return folderKept is not null ? new MaterialsNews(folderKept, ArchiveIsKept: true) : materials?.News;

        void Make(UndoActionStep step)
        {
            theListMayHoldTheStep = true;
            try { step.Make(); }
            catch (Exception error) when (error is UndoStepRefusedException or UndoStepNotMadeException or UndoStepAnotherChangeException)
            {
                theListMayHoldTheStep = false;
                throw;
            }
        }

        void MakeTheStep()
        {
        var step = new UndoActionStep(new UndoStepMaker("menu", "restoreFromArchive"), workingFolder, landsAs, section, holds: "course", undo, door);
        if (folderKept is null) step.MoveAFile(item.FilePath, heldZip);
        step.TakeInTree(payload, place, heldBy);
        if (materials is { IsInsideTheWorkingFolder: true })
            step.TakeInTree(materials.StagedFolder, materials.Place, MaterialsComingBack.HeldBy(CourseArchiver.RelativeTo(workingFolder, heldZip), identity));
        if (course is null || section is not int number)
        {
            string courses = Path.Combine(workingFolder, "courses");
            CourseArchiver.DiscardBuilds(courses, landsAs);
            if (section is not null)
            {
                Make(step);
                return;
            }
            // A whole course comes back to its school year, and Archived's
            // note of the group it was removed with goes (#827, #1002).
            bool shelfWillChange;
            using (ReferenceShelfStore.HeldLock shelf = ReferenceShelfStore.HeldLock.Take(courses))
            {
                shelfWillChange = ReferenceShelfStore.PlanArrival(step, shelf, landsAs, madeGroupId: null, courses,
                    restoredFromArchive: Path.GetFileName(item.FilePath));
                Make(step);
            }
            if (shelfWillChange) ReferenceShelfStore.SayItChanged(courses);
            return;
        }
        // Archiving took the number out; the step puts it back (the settings' section list as editJSON).
        CourseConfiguration config = course.Configuration;
        var previousValues = config.ValuesForPuttingBack();
        var numbers = new List<int>(config.SectionNumbers);
        if (!numbers.Contains(number)) numbers.Add(number);
        numbers.Sort();
        config.SetSectionNumbers(numbers);
        CourseConfiguration.PlannedSave planned;
        try
        {
            planned = config.PlanWrite(course.ConfigFilePath, step);
            // The restored section's notes can be OLDER than a built site left standing outside the working folder.
            CourseArchiver.DiscardBuilds(Path.Combine(workingFolder, "courses"), item.CourseCode, number);
            Make(step);
        }
        catch
        {
            config.PutValuesBack(previousValues);
            throw;
        }
        config.FinishWrite(course.ConfigFilePath, planned);
        }
    }

    /// <summary>
    /// A course kept for reference whose name is taken in its school year is
    /// given its new number in the staged copy, and that copy is held in a zip
    /// of its own, since the archive holds the settings without the number and
    /// Redo makes the course from what holds it. Null when nothing is changed.
    /// </summary>
    private static string? HoldItUnderItsNewNumber(string payload, string landsAs, string folderInTheArchive, string workingFolder, string heldPlace)
    {
        if (ReadsAsKeptForReference(payload) is null) return null;
        string courses = Path.Combine(workingFolder, "courses");
        string settingsPath = Path.Combine(payload, RestoreSwap.SettingsFileName);
        CourseConfiguration settings = CourseConfiguration.Load(settingsPath);
        List<ReferenceCourse.Shelved> shelf = ReferenceReplacer.ShelvedOnDisk(courses, DateOnly.FromDateTime(DateTime.Now));
        (bool nameIsTaken, int? copyNumber) = NumberForAReferenceCourseComingBack(settings, folderInTheArchive, shelf);
        if (!nameIsTaken) return null;
        settings.SetReferenceCopyNumber(copyNumber);
        settings.Write(settingsPath);
        return HoldItAsItComesBack(payload, landsAs, landsAs, heldPlace);
    }

    /// <summary>The same for a restore over a course, or from a backup, whose materials got a new folder (#1257).</summary>
    internal static string HoldItAsItLands(string payload, string landsAs, string workingFolder)
    {
        string heldPlace = Path.Combine(workingFolder, UndoHeldByZip.HeldPlace.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(heldPlace);
        return HoldItAsItComesBack(payload, Path.GetFileName(Path.TrimEndingDirectorySeparator(payload)), landsAs, heldPlace);
    }

    /// <summary>A zip in the held place of the unpacked copy as it comes back, for Redo to make it from. None is left when it cannot be written.</summary>
    private static string HoldItAsItComesBack(string payload, string nameInTheZip, string name, string heldPlace)
    {
        string held = Path.Combine(heldPlace, name + "-restored-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using var zip = System.IO.Compression.ZipFile.Open(held, System.IO.Compression.ZipArchiveMode.Create);
            CourseArchiver.AddEverything(zip, payload, nameInTheZip);
        }
        catch
        {
            try { File.Delete(held); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
        return held;
    }

    /// <summary>
    /// The pages of a section's unpacked copy put in the form the course has
    /// now (#1070, ruling 234.1), before the restore's step begins: every door
    /// one section comes back by calls this. True when any was changed. A
    /// folder with no settings file is not a course and has no form.
    /// </summary>
    private static bool PutInTheCoursesForm(string courseCode, string courseDir, string sectionFolder, int section)
    {
        if (!File.Exists(Path.Combine(courseDir, RestoreSwap.SettingsFileName))) return false;
        return PagesThatComeIn.PutASectionInTheFormOf(SettingsNow(courseCode, courseDir), sectionFolder, section);
    }

    /// <summary>The course's settings as the disk has them; a restore that cannot read them is refused.</summary>
    private static CourseConfiguration SettingsNow(string courseCode, string courseDir)
    {
        try { return CourseConfiguration.Load(Path.Combine(courseDir, RestoreSwap.SettingsFileName)); }
        catch (Exception error) { throw new RestoreException($"The course settings of {courseCode} could not be read: {error.Message}"); }
    }

    /// <summary>What a whole-course restore does with the course as it is now (the mac's <c>CourseBeforeARestore</c>).</summary>
    public enum WhatHappensToTheCourse
    {
        /// <summary>A course the sidebar lists: archived first, then replaced.</summary>
        ArchivedFirst,
        /// <summary>Its folder is there but is not a listed course: kept in a folder of its own with its backups.</summary>
        KeptWithItsBackups,
        /// <summary>No folder of the course: nothing is replaced.</summary>
        NothingReplaced,
    }

    /// <summary>
    /// What a whole-course restore of <paramref name="courseCode"/> does with the
    /// course as it is now, from <paramref name="current"/> (the course as the
    /// sidebar lists it, or null) and whether its folder is there. Both the
    /// question and <see cref="RestoreWholeCourse"/> read it, so the question
    /// cannot say "archived" when the restore will not archive.
    /// </summary>
    public static WhatHappensToTheCourse WhatHappensToTheCourseNow(Course? current, string coursesDirectory, string courseCode)
    {
        if (current is not null) return WhatHappensToTheCourse.ArchivedFirst;
        if (RestoreSwap.ItemExists(Path.Combine(coursesDirectory, courseCode))) return WhatHappensToTheCourse.KeptWithItsBackups;
        return WhatHappensToTheCourse.NothingReplaced;
    }

    /// <summary>The whole-course restore's refusals, in <c>backups.restoreWholeCourse.refusalWhy</c>'s order (the mac's <c>WholeCourseRestore.Refusal</c>).</summary>
    public enum WholeCourseRefusal
    {
        FolderRenameUnderWay, Busy, ClaudeIsRevisingTheCourseRestore,
        AnotherRestoreUnderWay, AnEarlierRestoreDidNotFinish, CourseIsBeingBuiltElsewhere,
        // #949 E7 review, MEDIUM 2 (the mac's u7-19c): a Rename Unit Word of the course in any window.
        UnitWordRenameUnderWay,
        // A whole-course change outside Undo (#1070): the same sentence, its own words on the activity record.
        AnotherChangeUnderWay,
    }

    /// <summary>
    /// The facts of <c>refusalCases</c> (the mac's <c>RefusalFacts</c>): a
    /// Rename folder under way, a preview or deploy here, an assistant's
    /// hold; a record of the course another restore has not settled; one
    /// this computer wrote that nothing is restoring; another program's
    /// build or publish lease taken before this restore's.
    /// </summary>
    public sealed record WholeCourseRefusalFacts(bool FolderRenameUnderWay, bool BusyHere, bool RevisingAssistant,
        bool UnsettledRestore = false, bool EarlierRestoreLeftOver = false, bool BuildingElsewhere = false,
        bool UnitWordRenameUnderWay = false, bool AnotherChangeUnderWay = false);

    /// <summary>The first refusal of a whole-course restore, or null (the mac's <c>WholeCourseRestore.refusal</c>).</summary>
    public static WholeCourseRefusal? FirstWholeCourseRefusal(WholeCourseRefusalFacts facts)
    {
        // A Rename folder first (refusalWhy): it moves folders inside the
        // course the restore would replace, and its sentence is the one every
        // act it refuses says.
        if (facts.FolderRenameUnderWay) return WholeCourseRefusal.FolderRenameUnderWay;
        // Second, as the mac's WholeCourseRestore.refusal asks it (u7-19c).
        if (facts.UnitWordRenameUnderWay) return WholeCourseRefusal.UnitWordRenameUnderWay;
        if (facts.AnotherChangeUnderWay) return WholeCourseRefusal.AnotherChangeUnderWay;
        if (facts.BusyHere) return WholeCourseRefusal.Busy;
        if (facts.RevisingAssistant) return WholeCourseRefusal.ClaudeIsRevisingTheCourseRestore;
        if (facts.UnsettledRestore) return WholeCourseRefusal.AnotherRestoreUnderWay;
        if (facts.EarlierRestoreLeftOver) return WholeCourseRefusal.AnEarlierRestoreDidNotFinish;
        if (facts.BuildingElsewhere) return WholeCourseRefusal.CourseIsBeingBuiltElsewhere;
        return null;
    }

    /// <summary>
    /// The facts as they stand now, for the course in the working folder (the
    /// mac's <c>wholeCourseRestoreRefusal</c>). The records of the course are
    /// read through the settle's own reading (<see cref="RestoreSettle.UnsettledRecord"/>:
    /// 4a's facts, 5's claim), every record but <paramref name="ownStaging"/>'s,
    /// which the restore has written by its third ask (the implementation
    /// review's W1). Another program's lease is counted against this
    /// restore's own build lease, <paramref name="claim"/>: only one taken
    /// before it declines (<c>workLeases.declining</c>, take then check); with
    /// no claim (the click's ask) every blocking lease counts.
    /// </summary>
    /// <remarks>
    /// What an earlier restore of the course left here is tidied up first
    /// (#1163, <c>tidyCases</c>), so <c>EarlierRestoreLeftOver</c> is only what
    /// could not be. Not with <paramref name="ownStaging"/>: a restore of the
    /// course is then under way, its earlier asks have tidied.
    /// </remarks>
    public static WholeCourseRefusalFacts WholeCourseRefusalFactsNow(string workingFolder, string courseCode,
        string? ownStaging = null, Assist.WorkLease.Claim? claim = null)
    {
        string courses = Workspace.CoursesDirectory(workingFolder);
        var unsettled = RestoreSettle.UnsettledRecord(courses, courseCode, ownStaging);
        if (ownStaging is null && unsettled == RestoreSettle.Unsettled.LeftOver)
        {
            RestoreSettle.TidyAnEarlierRestore(courses, courseCode);
            unsettled = RestoreSettle.UnsettledRecord(courses, courseCode, ownStaging);
        }
        return new(
            FolderRenameUnderWay: CourseActivity.FolderRenameRefusal(workingFolder, courseCode) is not null,
            BusyHere: CourseActivity.IsPreviewingOrPublishing(workingFolder, courseCode),
            RevisingAssistant: CourseActivity.AssistHoldRefusal(workingFolder, courseCode, CourseActivity.StructuralWork.Restore) is not null,
            UnsettledRestore: unsettled == RestoreSettle.Unsettled.UnderWay,
            EarlierRestoreLeftOver: unsettled == RestoreSettle.Unsettled.LeftOver,
            BuildingElsewhere: Assist.WorkLease.InTheWay(Assist.WorkLease.Asker.ABuild, workingFolder, courseCode, claim) is not null,
            UnitWordRenameUnderWay: CourseActivity.CourseIsRenamingItsUnitWord(workingFolder, courseCode),
            AnotherChangeUnderWay: CourseActivity.CourseIsChangingOutsideUndo(workingFolder, courseCode));
    }

    /// <summary>
    /// The one refusal a whole-course restore asks, at each of its three
    /// times: the first that applies, thrown as a <see cref="RestoreException"/>
    /// in its own sentence so the door's alert says it.
    /// </summary>
    internal static void RefuseIfAnyApplies(string workingFolder, string courseCode, string? ownStaging, Assist.WorkLease.Claim? claim,
        WholeCourseRestoreTrail.AskedWhen? asked = null, string? backupFileName = null)
    {
        if (FirstWholeCourseRefusal(WholeCourseRefusalFactsNow(workingFolder, courseCode, ownStaging, claim)) is { } refusal)
        {
            // Noted where it is decided, which knows when it was asked (873-7b, the mac's restoreBackup); the
            // engine's catch never notes it again.
            if (asked is { } when && backupFileName is not null)
                WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.Refused(refusal), courseCode, backupFileName, asked: when);
            RestoreException refused = refusal == WholeCourseRefusal.AnEarlierRestoreDidNotFinish
                ? new EarlierRestoreNotTidiedException(courseCode)
                : new RestoreException(RefusalSentence(refusal, workingFolder, courseCode));
            refused.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
            throw refused;
        }
    }

    /// <summary>A refusal's name in <c>refusalCases</c>, or null for none.</summary>
    public static string? ContractNameOf(WholeCourseRefusal? refusal) => refusal switch
    {
        WholeCourseRefusal.FolderRenameUnderWay => "folderRenameUnderWay",
        WholeCourseRefusal.Busy => "busy",
        WholeCourseRefusal.ClaudeIsRevisingTheCourseRestore => "claudeIsRevisingTheCourseRestore",
        WholeCourseRefusal.AnotherRestoreUnderWay => "anotherRestoreUnderWay",
        WholeCourseRefusal.AnEarlierRestoreDidNotFinish => "anEarlierRestoreDidNotFinish",
        WholeCourseRefusal.CourseIsBeingBuiltElsewhere => "courseIsBeingBuiltElsewhere",
        _ => null,
    };

    /// <summary>A refusal's own sentence, by its key (the mac's <c>WholeCourseRestore.sentence</c>).</summary>
    public static string RefusalSentence(WholeCourseRefusal refusal, string workingFolder, string courseCode) => refusal switch
    {
        // undo.wording.renameFolderUnderWay: one sentence for every act a Rename folder refuses; a Rename Course's
        // own, renameCourseUnderWay, while the course is being renamed (#899 Win-37, the rider).
        WholeCourseRefusal.FolderRenameUnderWay => CourseActivity.FolderRenameRefusal(workingFolder, courseCode)
                                                   ?? CourseActivity.FolderRenameIsUnderWay(courseCode),
        WholeCourseRefusal.Busy => BusyMessage,
        // Round 15's pattern for a restore (refusedForAnotherChange.restoreCourse), then the wait.
        WholeCourseRefusal.UnitWordRenameUnderWay or WholeCourseRefusal.AnotherChangeUnderWay => RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreCourse(courseCode, listIsBusy: false)),
        WholeCourseRefusal.ClaudeIsRevisingTheCourseRestore =>
            CourseActivity.AssistHoldRefusal(workingFolder, courseCode, CourseActivity.StructuralWork.Restore)
            ?? Assist.AssistWording.ClaudeIsRevisingTheCourseRestore(courseCode, Assist.OutsideAssistantNaming.AnyAssistant),
        WholeCourseRefusal.AnotherRestoreUnderWay => RestoreWholeCourseWording.AnotherRestoreUnderWay(courseCode),
        WholeCourseRefusal.AnEarlierRestoreDidNotFinish => RestoreWholeCourseWording.EarlierRestoreNotTidied(courseCode),
        _ => Assist.AssistWording.CourseIsBeingBuiltElsewhere(courseCode),
    };

    // ---- The space check (spaceCases, 873-6b)

#if DEBUG // test seams: none of them is in a Release build (sweep finding 8)
    /// <summary>The free space a test says the volume has, for this test's flow alone; null in the app.</summary>
    internal static readonly AsyncLocal<long?> FreeSpaceForTests = new();
#endif

    /// <summary>
    /// The bytes still needed for the archive and the unpacked backup, or null
    /// when there is room (exactly enough is room): <c>spaceCases</c>, the
    /// mac's <c>WholeCourseRestore.shortfall</c>. An arrival archives nothing,
    /// so it passes no <paramref name="courseBytes"/>.
    /// </summary>
    public static long? Shortfall(long? courseBytes, long unpackedBytes, long free)
    {
        long needed = (courseBytes ?? 0) + unpackedBytes;
        if (free >= needed) return null;
        return needed - free;
    }

    /// <summary>
    /// The shortfall for this restore (the mac's <c>spaceShortfall</c>), or
    /// null when there is room or a number cannot be read: then the unpack's
    /// own full-disk error is the fallback (<c>spaceWhy</c>).
    /// <paramref name="courseFolder"/> is null for an arrival, which archives nothing.
    /// </summary>
    internal static long? SpaceShortfall(string? courseFolder, string zipPath, string coursesDirectory)
    {
        if (RestoreSwap.ArchiveListing.Read(zipPath) is not { } listing) return null;
        long? courseBytes = null;
        if (courseFolder is not null) courseBytes = CourseArchiver.SizeOfWhatAnArchiveHolds(courseFolder) + MaterialsInAZip.Bytes(courseFolder);
        if (FreeSpace(coursesDirectory) is not { } free) return null;
        return Shortfall(courseBytes, listing.UncompressedBytes, free);
    }

    /// <summary>
    /// The free space this account may use on the volume that holds
    /// <c>courses\</c> (<see cref="DriveInfo.AvailableFreeSpace"/>, quotas
    /// included), or null when it cannot be read.
    /// </summary>
    private static long? FreeSpace(string coursesDirectory)
    {
#if DEBUG
        if (FreeSpaceForTests.Value is { } told) return told;
#endif
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(coursesDirectory))!).AvailableFreeSpace; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

#if DEBUG // test seams: none of them is in a Release build (sweep finding 8)
    /// <summary>A test's look inside <see cref="RestoreWholeCourse"/> once it holds the course; null in the app.</summary>
    internal static Action? WhileRestoringTheWholeCourse;

    /// <summary>
    /// A test's hold inside <see cref="RestoreWholeCourse"/>'s archive (873-9d1): awaited where the archive is made,
    /// once it is written, so a test can look at everything while the archive is still under way; null in the app
    /// unless a Debug build's UI-test argument set it (<see cref="HoldTheArchiveForTestsUntil"/>).
    /// </summary>
    internal static Func<Task>? WhileArchiving;

    /// <summary>
    /// A UI test's (873-9d1): every whole-course restore's archive holds, once written, until this release file
    /// exists. Set only by the app's own test argument in <c>App.xaml.cs</c>'s Debug block, compiled out of a Release
    /// build. Waits on the file's creation, never a sleep or a poll.
    /// </summary>
    public static void HoldTheArchiveForTestsUntil(string releaseFile)
    {
        WhileArchiving = () =>
        {
            var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var watcher = new FileSystemWatcher(Path.GetDirectoryName(Path.GetFullPath(releaseFile))!, Path.GetFileName(releaseFile));
            // Held in a static field while it waits: .NET's watcher on Windows reaches itself only weakly from its
            // pending read, and nothing else holds this awaited chain, so a garbage collection during the hold took
            // the watcher and the release was never seen (the held UI test's spinner never went, measured in VM A).
            // One per held archive (873-9d1f, review 3d's LOW 1), so two archives held at once each keep their own.
            lock (HeldReleaseWatchers) HeldReleaseWatchers.Add(watcher);
            watcher.Created += (_, _) => released.TrySetResult();
            watcher.Renamed += (_, _) => released.TrySetResult();
            // Watching first, then looking once: a file made in between is seen by one or the other.
            watcher.EnableRaisingEvents = true;
            if (File.Exists(releaseFile)) released.TrySetResult();
            return released.Task.ContinueWith(_ =>
            {
                lock (HeldReleaseWatchers) HeldReleaseWatchers.Remove(watcher);
                watcher.Dispose();
            }, TaskScheduler.Default);
        };
    }

    /// <summary>Each held archive's release watcher, kept alive while it waits (<see cref="HoldTheArchiveForTestsUntil"/>); each removes its own.</summary>
    private static readonly HashSet<FileSystemWatcher> HeldReleaseWatchers = new();

    /// <summary>A test's look inside <see cref="RestoreWholeCourse"/> just after the archive is made, before the second ask; null in the app.</summary>
    internal static Action? JustAfterTheArchive;
#endif

    /// <summary>The whole-course restore's busy refusal: its title, while a preview or deploy of the course uses its folders.</summary>
    public static string BusyTitle(string courseCode) => AlertTitles.CourseBusyNow(courseCode);

    /// <summary>The whole-course restore's busy refusal: what it says under <see cref="BusyTitle"/>.</summary>
    public const string BusyMessage =
        "Restoring replaces the course's folders and files, and a preview or deploy " +
        "of this course is still using them. Try again when it finishes.";

    /// <summary>
    /// The whole-course restore Restore from Backup… and Get Ready's Restore
    /// Course both run (#899 W8c-2b; never a second restore): the course as it
    /// is now archived first and left in place, then <see cref="RestoreBackup"/>,
    /// then the trail line, once it has happened. Throws as they do.
    /// </summary>
    public static Task<RestoreSwap.Restored> RestoreWholeCourse(BackupItem item, Course? current, string coursesDirectory) =>
        RestoreWholeCourse(item, current, coursesDirectory, undo: null);

    /// <summary>The same, on <paramref name="undo"/>'s list (a test's), or the working folder's own when null (#949 S4b).</summary>
    internal static async Task<RestoreSwap.Restored> RestoreWholeCourse(BackupItem item, Course? current, string coursesDirectory, UndoForThisProcess? undo)
    {
        // The course held for the whole run, given back however it ends
        // (#899 W8b-19a1, the mac's restoreBackup: take first, then work): a
        // Rename folder of it may not begin its swap meanwhile.
        string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
        using var holding = CourseActivity.BeginRestore(workingFolder, item.CourseCode);
        // A course-wide build lease, taken before anything is asked (sequence 1, the mac's restoreBackup 2856 to
        // 2858: take, then check), so this restore and another program's build cannot both go ahead; let go however
        // the restore ends (sequence 22).
        using var lease = Assist.WorkLease.Take(workingFolder, item.CourseCode, Assist.WorkLease.Building);
#if DEBUG
        WhileRestoringTheWholeCourse?.Invoke();
#endif
        // Asked the first time, before the archive (sequence 2): a refused restore leaves nothing archived. A
        // Rename folder under way first; one that begins after this cannot begin its swap.
        string backupFileName = Path.GetFileName(item.FilePath);
        RefuseIfAnyApplies(workingFolder, item.CourseCode, ownStaging: null, lease.Claim, WholeCourseRestoreTrail.AskedWhen.BeforeTheArchive, backupFileName);
        // Room on the course's own disk for the archive and the unpacked backup, asked before the archive (sequence
        // 3), which is written to the same disk and would eat the room the unpack needs; an arrival archives nothing.
        string liveCourse = Path.Combine(coursesDirectory, item.CourseCode);
        string? archivedCourse = current is not null && Directory.Exists(liveCourse) ? liveCourse : null;
        if (SpaceShortfall(archivedCourse, item.FilePath, coursesDirectory) is { } shortfall)
        {
            // The line names no size (Russell, 2026-12-07, ruling 5), unlike the mac's "about … more needed".
            WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.DidNotGoAhead.NotEnoughSpace, item.CourseCode, backupFileName);
            throw new RestoreException(RestoreWholeCourseWording.NotEnoughSpace(item.CourseCode, shortfall));
        }
        string? archivedFirst = null;
        DateTime? archiveBegan = null;
        // Archived first exactly when the question said so (873-9b): one function decides both, and it says
        // ArchivedFirst only for a course the sidebar lists (current is then not null).
        if (WhatHappensToTheCourseNow(current, coursesDirectory, item.CourseCode) == WhatHappensToTheCourse.ArchivedFirst)
        {
            // The moment the archive begins, taken just before it: a file of the course written after it may not
            // be in the archive, so the restore keeps it rather than removing it with the copy it sets aside.
            archiveBegan = DateTime.UtcNow;
            // The archive, and only it, off the caller's thread (873-9d1, Russell's ruling 4; the mac's restoreBackup
            // 2905, its one await): the asks before and after, the unpack and the swap continue on the caller's
            // context (no ConfigureAwait(false)). The sidebar calls all of this from a thread of its own (#1257), so
            // they run off the window's thread there. The lease and the hold on the course above are held across the
            // await.
            try
            {
                archivedFirst = await Task.Run(async () =>
                {
                    // While it is zipped, a quit asks about this copy; once it is made, the quit waits for the restore (#1257).
                    using var copying = CourseActivity.BeginCopy(workingFolder, item.CourseCode);
                    string made = CourseArchiver.SafetyCopyBeforeRestoring(current!, coursesDirectory);
#if DEBUG
                    if (WhileArchiving is { } whileArchiving) await whileArchiving();
#endif
                    return made;
                });
            }
            catch
            {
                WholeCourseRestoreTrail.NoteDidNotGoAhead(WholeCourseRestoreTrail.DidNotGoAhead.OtherProblem, item.CourseCode, backupFileName);
                throw;
            }
        }
#if DEBUG
        JustAfterTheArchive?.Invoke();
#endif
        // The second time, after the archive (sequence 5): it can take a minute, and the archive stays when refused.
        RefuseIfAnyApplies(workingFolder, item.CourseCode, ownStaging: null, lease.Claim, WholeCourseRestoreTrail.AskedWhen.AfterTheArchive, backupFileName);
        // The third, immediately before the swapping record (sequence 13), with this restore's own staging folder,
        // whose record is written by then and is not counted; refused there, the staging goes and nothing moved.
        // #949 S4b: the restore is ONE step, begun after the third ask and before the swapping record.
        var step = new UndoRestoreBackupStep(workingFolder, item.CourseCode, item.FilePath, archivedFirst, item.IsSmall, undo);
        var hooks = RestoreSwap.Hooks.Real with
        {
            BeforeTheSwap = staging => RefuseIfAnyApplies(workingFolder, item.CourseCode, staging, lease.Claim,
                WholeCourseRestoreTrail.AskedWhen.BeforeTheSwap, backupFileName),
            BeginTheStep = (payload, isAnArrival) => BeginTheRestoresStep(step, payload, isAnArrival, item.CourseCode),
        };
        // RestoreBackup's one call, told whether the course was archived first and when, so a stop says where it is.
        // The list the step is on is the list the swap holds and sets aside in (in the app, both are the working
        // folder's own; a test's list is handed in), so the swap can tell its own step from the rest.
        Func<UndoListForARestore>? theList = undo is null
            ? null
            : () => new UndoListForARestore(undo.Journal, undo.Trail, UndoDoor.FinishWait);
        var restored = RestoreWholeCourseFrom(item.FilePath, item.CourseCode, coursesDirectory, hooks,
            archivedFirst: archivedFirst, archiveBegan: archiveBegan, theList: theList, step: step);
        ActivityTrail.Note(ActivityTrail.Event.CourseRestoredFromABackup,
            RestoredTrailLine(item, archivedFirst, coursesDirectory));
        return restored;
    }

    /// <summary>
    /// A whole course from a zip through the staged engine (#873,
    /// <see cref="RestoreSwap.Restore"/>), its failure said as the contract
    /// says it. Restore from Backup…, Restore Whole Course, Get Ready's
    /// Restore Course and the Archived whole course all come through here.
    /// </summary>
    internal static RestoreSwap.Restored RestoreWholeCourseFrom(string zipPath, string courseCode, string coursesDirectory, RestoreSwap.Hooks hooks,
        string? archivedFirst = null, bool fromArchived = false, DateTime? archiveBegan = null, Func<UndoListForARestore>? theList = null,
        UndoRestoreBackupStep? step = null)
    {
        bool archived = archivedFirst is not null;
        string backupFileName = Path.GetFileName(zipPath);
        // Every whole-course door comes through here (from Backups, from Archived, Get Ready's Restore Course), so
        // each sets aside the Undo steps left in flight in the course once its files are replaced, in the list's
        // lock held across the swap and its way back (873-8a, the mac's WholeCourseRestore 382).
        string workingFolderRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
        Func<UndoListForARestore> list = theList ?? UndoListForARestore.OfThisProcess(coursesDirectory);
        hooks = hooks with
        {
            HoldingTheListAcrossTheSwap = swap =>
                UndoRestoreSetAside.SwapHoldingTheList(["courses/" + courseCode], workingFolderRoot, courseCode, list, swap,
                    ownStep: () => step?.Seq),
        };
        RestoreSwap.Restored restored;
        try { restored = RestoreSwap.Restore(zipPath, courseCode, coursesDirectory, hooks, archivedFirst, fromArchived, archiveBegan); }
        catch (RestoreSwap.Failure failure)
        {
            // #949 S4b: the step closed as the restore ended (stopped part way: interrupted; otherwise failed).
            step?.Close(failure);
            // The one place the engine's failure is said, so its line goes here, once (873-7b).
            WholeCourseRestoreTrail.NoteTheEngineFailure(failure, courseCode, backupFileName);
            // Read from the course after the way back: a mix never has its settings (sequence step 17).
            bool settingsAreBack = File.Exists(Path.Combine(coursesDirectory, courseCode, RestoreSwap.SettingsFileName));
            throw RestoreWholeCourseWording.Problem(failure, courseCode, settingsAreBack, archived);
        }
        catch (Exception error)
        {
            // A refusal was noted where it was asked; the unpack's unreadable archive is the backup that could not be
            // read; a small backup none of whose pictures could be found is the pictures' phrase, any other problem of
            // theirs "it could not finish" (the mac's noteLeftAsItWas(_ error:), #912 W8a).
            step?.Close(error);
            object? kind = error.Data[WholeCourseRestoreTrail.Kind];
            if (kind is not WholeCourseRestoreTrail.Refusal)
            {
                WholeCourseRestoreTrail.DidNotGoAhead why = WholeCourseRestoreTrail.DidNotGoAhead.OtherProblem;
                if (kind is WholeCourseRestoreTrail.Unreadable)
                    why = WholeCourseRestoreTrail.DidNotGoAhead.Unreadable;
                else if (error is SharedMediaProblem { Case: SharedMediaProblemCase.MediaNotPutBack })
                    why = WholeCourseRestoreTrail.DidNotGoAhead.MediaNotPutBack;
                // The unpacker's own words, here and nowhere else (#912 W8b, the mac's noteLeftAsItWas 476 to 482).
                string? unpackerSaid = error.Data[RestoreSwap.UnpackerSaid] as string;
                WholeCourseRestoreTrail.NoteDidNotGoAhead(why, courseCode, backupFileName, detail: unpackerSaid);
            }
            throw;
        }
        hooks.BeforeTheStepIsClosed?.Invoke();
        step?.Close(null);
        restored = restored with { Materials = step?.Materials };
        WholeCourseRestoreTrail.NoteWhatWasKept(restored, courseCode);
        return restored;
    }

    /// <summary>
    /// The restore's step begun (#949 S4b); a list held by another change
    /// refuses it with nothing moved, said as Restore Course's own sentence
    /// with Round 18's trail line (Win-36), as Restore from Archive does.
    /// </summary>
    private static string? BeginTheRestoresStep(UndoRestoreBackupStep step, string payload, bool isAnArrival, string courseCode)
    {
        try { return step.Begin(payload, isAnArrival); }
        catch (UndoStepAnotherChangeException another)
        {
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                RefusedForAnotherChange.RestoreCourseTrailLine(courseCode, another.ListIsBusy), courseCode, 0);
            var refused = new RestoreException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreCourse(courseCode, another.ListIsBusy)));
            refused.Data[WholeCourseRestoreTrail.Kind] = WholeCourseRestoreTrail.Refusal;
            throw refused;
        }
    }

    /// <summary>
    /// Puts a backup's contents back (row 106). The current version was
    /// already archived by the caller — even a restore has an undo — and the
    /// backup zip STAYS: only deleting removes it.
    ///
    /// When the course folder still exists, its CONTENTS are replaced rather
    /// than the folder itself: the folder is Obsidian's vault, and Obsidian's
    /// file watcher is anchored to it — swap the folder and Obsidian shows
    /// stale files until the vault is reopened; swap the contents and it
    /// refreshes on its own. Staged (#873, <see cref="RestoreSwap"/>):
    /// unpacked and its settings read BEFORE anything is touched, the
    /// course's items set aside and the backup's renamed in, and a failed
    /// move put back, so a restore never leaves an emptied folder.
    /// </summary>
    public static void RestoreBackup(BackupItem item, string coursesDirectory) =>
        RestoreWholeCourseFrom(item.FilePath, item.CourseCode, coursesDirectory, RestoreSwap.Hooks.Real);


    /// <summary>
    /// Puts ONE section back to how a backup has it, and touches no other:
    /// the built-in assistant window's "Restore Section N…" (the mac's
    /// <c>restoreSection</c>).
    ///
    /// <para>Whole-course restore was rejected for this job for the reason
    /// the mac's <c>AssistSectionRestore</c> gives: a teacher can be marking
    /// Section 2 in Obsidian while they chat about Section 1, and a
    /// whole-course rollback destroys that work. So: the section's own folder
    /// is replaced wholesale, hidden files included; the course's SHARED pages
    /// keep every byte except this section's own per-section frontmatter keys
    /// (<c>publishForSection1:</c> and its relatives), which go back to what
    /// the backup had; and the section's built site is discarded, because
    /// a build left standing would read as newer than the pages just put back.</para>
    ///
    /// <para><b>Staged, then swapped, with a way back (#911, the mac's #897 C,
    /// by Russell's ruling on #897 for this route too).</b> The backup is
    /// unpacked into <c>courses\.internal\restoring\&lt;id&gt;\</c>, on the
    /// courses' own volume, so every move is a rename (<c>%TEMP%</c> can be
    /// another volume, where <c>Directory.Move</c> refuses: #873's first
    /// fault). Nothing in the course moves until the backup is unpacked and
    /// checked; then <see cref="SwapSectionInPlace"/> moves the live children
    /// aside, moves the backup's in, and on a failure moves every moved file
    /// back. Before this the section folder was EMPTIED first and refilled,
    /// and a move that failed part way (a file Obsidian or an editor holds
    /// open) left it half empty.</para>
    /// </summary>
    /// <param name="hooks">The moves and the points a test or the kill harness stops at; <see cref="SectionSwapHooks.Real"/> otherwise.</param>
    /// <returns>How many shared pages kept their current setting because there was nowhere on them to put the backup's back (#308).</returns>
    public static int RestoreSection(int sectionNumber, BackupItem item, string coursesDirectory, SectionSwapHooks? hooks = null) =>
        RestoreSection(sectionNumber, item, coursesDirectory, UndoListForARestore.OfThisProcess(coursesDirectory), hooks);

    /// <summary>
    /// The same, holding <paramref name="theList"/> (this process's list in
    /// the app; a test's own in a test) across the swap and the per-section
    /// keys, through the one function (<see cref="SwapSectionHoldingTheList"/>,
    /// the mac's <c>restoreSection</c> with <c>outsideFiles: []</c> and its
    /// <c>thenInsideTheLock</c>, W8c-3b2). What it replaces is
    /// <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c> alone; a list still busy
    /// refuses before anything moves, with <c>wording.leftAsItWas</c>.
    /// </summary>
    internal static int RestoreSection(int sectionNumber, BackupItem item, string coursesDirectory,
                                       Func<UndoListForARestore> theList, SectionSwapHooks? hooks = null) =>
        RestoreSectionSayingWhatWasKept(sectionNumber, item, coursesDirectory, theList, hooks).PagesNotPutBack;

    /// <summary>What the assistant window's section restore did, for its success sentence and the line after it (the mac's <c>SectionPutBack</c>).</summary>
    /// <param name="PagesNotPutBack">Shared pages that kept their current setting (#308).</param>
    /// <param name="LeftOutFoldersKeptAt">Where, inside the working folder, the folders backups leave out that were inside the section were kept; null when none was.</param>
    /// <param name="LeftOutFoldersKept">Each kept folder's path inside the section, parts joined by <c>/</c>.</param>
    public sealed record SectionPutBack(int PagesNotPutBack, string? LeftOutFoldersKeptAt, IReadOnlyList<string> LeftOutFoldersKept);

    /// <summary><see cref="RestoreSection(int, BackupItem, string, Func{UndoListForARestore}, SectionSwapHooks?)"/>, saying what it kept of what backups leave out (<c>leftOutFolders</c>).</summary>
    /// <para>#949 S5d (the mac's M6): with <paramref name="asOneStep"/> (the
    /// window always), the restore is ONE Undo step, <c>restoreSectionInTheAssistant</c>
    /// (<see cref="UndoRestoreSectionStep.ForTheAssistantWindow"/>), begun after
    /// every refusal, the unpack and <c>.staged</c>; the shared pages planned
    /// before the swap as this route writes them and written in the lock as planned.</para>
    internal static SectionPutBack RestoreSectionSayingWhatWasKept(int sectionNumber, BackupItem item, string coursesDirectory,
                                       Func<UndoListForARestore> theList, SectionSwapHooks? hooks = null,
                                       bool asOneStep = false, UndoForThisProcess? undo = null)
    {
        hooks ??= SectionSwapHooks.Real;
        string courseDir = Path.Combine(coursesDirectory, item.CourseCode);
        if (!Directory.Exists(courseDir))
            throw new RestoreException($"{item.CourseCode} is not in Courses & Clubs, so there is nowhere to put Section {sectionNumber} back.");
        if (ReadsAsKeptForReference(courseDir) is { } shown)
            throw new RestoreException(ReferenceCourse.StaysAsItIs(shown));
        // A Rename Unit Word of the course in any window (#949 E7 review,
        // MEDIUM 2; the mac's restoreSection and AssistSectionRestore): Restore
        // Section N and the assistant's Put Back are greyed meanwhile, and
        // refused here, before the backup is read, when the click beat the
        // grey, with Round 15's sentence and Round 18's trail line.
        string? workingFolder = Path.GetDirectoryName(coursesDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (workingFolder is not null && CourseActivity.AnotherChangeHoldsTheCourse(workingFolder, item.CourseCode))
        {
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                RefusedForAnotherChange.RestoreSectionTrailLine(sectionNumber, item.CourseCode, listIsBusy: false), item.CourseCode, sectionNumber);
            throw new RestoreException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreSection(sectionNumber, item.CourseCode, listIsBusy: false)));
        }

        var staging = new RestoreStaging(coursesDirectory);
        try
        {
            string payload = staging.Unpack(item, hooks);
            // A backup of a different course is refused before anything moves (#912 n1aw).
            RefuseADifferentCourse(payload, item.CourseCode);
            string folderName = "section" + sectionNumber;
            if (!Directory.Exists(Path.Combine(payload, folderName)))
                throw new RestoreException($"The copy of {item.CourseCode} does not hold a Section {sectionNumber}.");
            PutInTheCoursesForm(item.CourseCode, courseDir, Path.Combine(payload, folderName), sectionNumber);
            staging.Record = SectionRecord(item, sectionNumber, RestoreRecord.AssistantRoute);
            hooks.Reached(SwapPoint.Staged);

            // The shared pages planned on the bytes read now, as this route writes them (the mac's planPerSectionKeys(fromTheMenu: false)).
            PerSectionKeysPlan plan = PlanPerSectionKeysForTheAssistant(sectionNumber, courseDir, payload);
            UndoRestoreSectionStep? step = null;
            if (asOneStep && workingFolder is not null)
            {
                step = UndoRestoreSectionStep.ForTheAssistantWindow(workingFolder, item.CourseCode, sectionNumber, item.FilePath, undo);
                try { staging.Record.JournalStep = step.Begin(courseDir, payload, plan.Pages, scratch: staging.Folder); hooks.Reached(SwapPoint.StepBegun); }
                catch (UndoStepAnotherChangeException another)
                {
                    ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                        RefusedForAnotherChange.RestoreSectionTrailLine(sectionNumber, item.CourseCode, another.ListIsBusy), item.CourseCode, sectionNumber);
                    throw new RestoreException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreSection(sectionNumber, item.CourseCode, another.ListIsBusy)));
                }
            }

            int notPutBack = plan.NotPutBack;
            SectionSwapHooks theHooks = hooks;
            LeftOutFoldersKept leftOutKept;
            try
            {
                leftOutKept = SwapSectionHoldingTheList(sectionNumber, courseDir, payload, Array.Empty<OneSectionRestore.OutsideFile>(), staging, hooks,
                    keepingWhatWasReplaced: null, theList,
                    thenInsideTheLock: () =>
                    {
                        // Each written only where it still reads as planned, so the step's lines are the restore's bytes.
                        WritePlannedKeys(plan.Pages, () => theHooks.Reached(SwapPoint.ASharedPageWritten));
                        theHooks.Reached(SwapPoint.PerSectionKeysPutBack);
                    },
                    ownStep: () => step?.Seq);
            }
            catch (WayBackDidNotFinish)
            {
                // The window makes no archive first, so it may not say one is in Archived.
                var kept = KeepTheSetAsideFiles(staging.Aside, sectionNumber, item.CourseCode, coursesDirectory);
                staging.KeepAside = kept.IsStillInStaging;
                var stopped = new SectionRestoreStoppedPartWay(StoppedPartWaySentence(sectionNumber, kept.PathToSay, archived: false));
                step?.Close(stopped);
                throw stopped;
            }
            catch (Exception error)
            {
                step?.Close(error);
                throw;
            }
            step?.Close(null);
            // The course's kept copies of geogebra.org sketches live at course
            // level (builds\<id>\<CODE>\.geogebra-cache), so a section's discard
            // never reaches them (#805; KeptCopiesTests).
            CourseArchiver.DiscardBuilds(coursesDirectory, item.CourseCode, sectionNumber);
            return new SectionPutBack(notPutBack, leftOutKept.KeptAt, leftOutKept.InsideTheSection);
        }
        finally
        {
            staging.Finish();
        }
    }

    /// <summary>
    /// Puts ONE section back from a backup made for it, from Restore from
    /// Backup…'s "Restore Section N" (#911 step 3, the mac's
    /// <c>restoreSectionFromTheMenu</c>, case for case). The caller has
    /// archived the whole course first and asked every refusal again.
    ///
    /// <para>Staged, swapped, with a way back, like <see cref="RestoreSection"/>,
    /// and four things more, each a fault that reported success, each for this
    /// route only (the assistant window's is the mac's frozen one): the
    /// section's files outside its folder (<see cref="OneSectionRestore.FilesOutsideTheSection"/>,
    /// each from the backup, discarded or left as it is); a shared page made
    /// since the backup hidden from this section unless it already is
    /// (<see cref="HidingAPageMadeSinceTheBackup"/>; pages Quartz never
    /// publishes excepted); the course's naming asked again of the UNPACKED
    /// backup; and the legacy website marker in the section's built output
    /// kept across the discarded build.</para>
    ///
    /// <para><paramref name="keepingWhatWasReplaced"/> is the seam for Undo
    /// (W9, the mac's #899 U5): handed the folder holding everything the swap
    /// moved aside, after the swap and before that folder is removed. No
    /// caller passes it yet.</para>
    /// </summary>
    public static OneSectionRestore.Outcome RestoreSectionFromTheMenu(int sectionNumber, BackupItem item, string coursesDirectory,
        SectionSwapHooks? hooks = null, Action<string>? keepingWhatWasReplaced = null) =>
        RestoreSectionFromTheMenu(sectionNumber, item, coursesDirectory, UndoListForARestore.OfThisProcess(coursesDirectory), hooks, keepingWhatWasReplaced);

    /// <summary>The same, holding <paramref name="theList"/> (this process's list in the app; a test's own in a test).</summary>
    /// <para>#949 S5c: with <paramref name="safetyArchive"/> (the archive the
    /// caller made), the restore is ONE Undo step (<see cref="UndoRestoreSectionStep"/>),
    /// begun after every refusal, the unpack and <c>.staged</c>, before the
    /// swap's lock; the shared pages are planned before the swap and written
    /// in the lock where they still read as planned.</para>
    internal static OneSectionRestore.Outcome RestoreSectionFromTheMenu(int sectionNumber, BackupItem item, string coursesDirectory,
        Func<UndoListForARestore> theList, SectionSwapHooks? hooks = null, Action<string>? keepingWhatWasReplaced = null,
        string? safetyArchive = null, UndoForThisProcess? undo = null)
    {
        hooks ??= SectionSwapHooks.Real;
        string courseDir = Path.Combine(coursesDirectory, item.CourseCode);
        if (!Directory.Exists(courseDir))
            throw new RestoreException($"{item.CourseCode} is not in Courses & Clubs. Restore the course first, then restore this section into it.");
        CourseConfiguration liveConfiguration = SettingsNow(item.CourseCode, courseDir);
        var liveCourse = new Course(item.CourseCode, courseDir, liveConfiguration);
        if (ReferenceCourse.IsKeptForReference(liveCourse))
            throw new RestoreException(ReferenceCourse.StaysAsItIs(ReferenceCourse.ShownCode(liveCourse)));
        if (!liveConfiguration.SectionNumbers.Contains(sectionNumber))
            throw new RestoreException(OneSectionRestoreWording.SectionNotInCourse(sectionNumber, item.CourseCode));

        var staging = new RestoreStaging(coursesDirectory);
        try
        {
            // Unpack and check BEFORE anything in the course moves.
            string payload = staging.Unpack(item, hooks);
            // A backup of a different course is refused before anything moves (#912 n1aw).
            RefuseADifferentCourse(payload, item.CourseCode);
            if (!Directory.Exists(Path.Combine(payload, "section" + sectionNumber)))
                throw new RestoreException(SectionMissingFromBackup(item.CourseCode, sectionNumber));
            CourseConfiguration backedUpConfiguration;
            try { backedUpConfiguration = CourseConfiguration.Load(Path.Combine(payload, "course_config.json")); }
            catch (Exception) { throw new BackupSettingsUnreadable(); }
            switch (OneSectionRestore.Naming.Of(liveConfiguration).DifferenceFromBackup(OneSectionRestore.Naming.Of(backedUpConfiguration)))
            {
                case OneSectionRestore.NamingDifference.ClassPages:
                    throw new RestoreException(OneSectionRestoreWording.NamingChanged(sectionNumber, item.CourseCode, liveConfiguration.ClassNoun));
                case OneSectionRestore.NamingDifference.Folders:
                    throw new RestoreException(OneSectionRestoreWording.FoldersChanged(sectionNumber, item.CourseCode));
            }
            bool websiteRecordDiffers = WebsiteRecordDiffers(sectionNumber, courseDir, payload);
            bool pagesTookTheCoursesForm = PutInTheCoursesForm(item.CourseCode, courseDir, Path.Combine(payload, "section" + sectionNumber), sectionNumber);
            staging.Record = SectionRecord(item, sectionNumber, RestoreRecord.MenuRoute);
            hooks.Reached(SwapPoint.Staged);

            // The shared pages planned on the bytes read now, before the swap (#949 S5c, the mac's planPerSectionKeys).
            PerSectionKeysPlan plan = PlanPerSectionKeysFromTheMenu(sectionNumber, item.CourseCode, courseDir, payload);
            UndoRestoreSectionStep? step = null;
            if (safetyArchive is not null)
            {
                string workingFolder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(coursesDirectory)))!;
                step = new UndoRestoreSectionStep(workingFolder, item.CourseCode, sectionNumber, item.FilePath, safetyArchive, undo);
                try { staging.Record.JournalStep = step.Begin(courseDir, payload, plan.Pages, backupHoldsWhatComesBack: !pagesTookTheCoursesForm); hooks.Reached(SwapPoint.StepBegun); }
                catch (UndoStepAnotherChangeException another)
                {
                    ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                        RefusedForAnotherChange.RestoreSectionTrailLine(sectionNumber, item.CourseCode, another.ListIsBusy), item.CourseCode, sectionNumber);
                    throw new RestoreException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreSection(sectionNumber, item.CourseCode, another.ListIsBusy)));
                }
            }

            (int NotSaved, int MadeSinceHidden) written = (0, 0);
            SectionSwapHooks theHooks = hooks;
            LeftOutFoldersKept leftOutKept;
            try
            {
                leftOutKept = SwapSectionHoldingTheList(sectionNumber, courseDir, payload, OneSectionRestore.FilesOutsideTheSection, staging, hooks,
                    keepingWhatWasReplaced, theList,
                    thenInsideTheLock: () =>
                    {
                        // The shared pages' keys for this section, inside the
                        // same lock, so no recovery judges them half written;
                        // each written only where it still reads as planned.
                        written = WritePlannedKeys(plan.Pages, () => theHooks.Reached(SwapPoint.ASharedPageWritten));
                        theHooks.Reached(SwapPoint.PerSectionKeysPutBack);
                    },
                    ownStep: () => step?.Seq);
            }
            catch (WayBackDidNotFinish)
            {
                var kept = KeepTheSetAsideFiles(staging.Aside, sectionNumber, item.CourseCode, coursesDirectory);
                staging.KeepAside = kept.IsStillInStaging;
                var stopped = new SectionRestoreStoppedPartWay(StoppedPartWaySentence(sectionNumber, kept.PathToSay, archived: true));
                step?.Close(stopped);
                throw stopped;
            }
            catch (Exception error)
            {
                step?.Close(error);
                throw;
            }
            step?.Close(null);
            (int NotPutBack, int NotSaved, int MadeSinceHidden) keys = (plan.NotPutBack, plan.NotSaved + written.NotSaved, written.MadeSinceHidden);

            DiscardBuiltSiteKeepingItsWebsiteMarker(sectionNumber, item.CourseCode, coursesDirectory);
            return new OneSectionRestore.Outcome(keys.NotPutBack, keys.NotSaved, keys.MadeSinceHidden, websiteRecordDiffers,
                leftOutKept.KeptAt, leftOutKept.InsideTheSection);
        }
        finally
        {
            staging.Finish();
        }
    }

    /// <summary>The mac's <c>Problem.sectionMissingFromBackup</c>.</summary>
    public static string SectionMissingFromBackup(string courseCode, int sectionNumber) =>
        $"That copy of {courseCode} has no Section {sectionNumber} in it, so there is nothing to put back.";

    /// <summary>The mac's <c>Problem.archiveUnreadable</c>.</summary>
    public static string ArchiveUnreadable(string reason) => $"The archive could not be opened: {reason}";

    /// <summary>
    /// Whether the backup's record of where this section's website is differs
    /// from the live one (the mac's <c>websiteRecordDiffers</c>): the
    /// <c>leftAsItIs</c> markers outside <c>.publish_state</c> (the deploy
    /// stamp says when, not where), compared as parsed JSON. With no live
    /// marker that reads, nothing is said: the section then has no address
    /// until its next deploy makes one.
    /// </summary>
    private static bool WebsiteRecordDiffers(int sectionNumber, string courseDir, string payload)
    {
        foreach (var file in OneSectionRestore.FilesOutsideTheSection)
        {
            if (file.Treatment != OneSectionRestore.Treatment.LeftAsItIs) continue;
            if (file.PathTemplate.StartsWith(".publish_state/", StringComparison.Ordinal)) continue;
            string relative = file.PathFor(sectionNumber);
            if (ParsedMarker(Path.Combine(courseDir, relative)) is not { } live) continue;
            var backedUp = ParsedMarker(Path.Combine(payload, relative));
            if (backedUp is null || !Newtonsoft.Json.Linq.JToken.DeepEquals(live, backedUp)) return true;
        }
        return false;
    }

    private static Newtonsoft.Json.Linq.JToken? ParsedMarker(string path)
    {
        try { return File.Exists(path) ? Newtonsoft.Json.Linq.JToken.Parse(File.ReadAllText(path)) : null; }
        catch { return null; }
    }

    /// <summary>
    /// The section's built site discarded, keeping the one file in it that is
    /// not derived from its pages: the legacy Netlify marker
    /// (<c>.netlify_site.json</c>, which <c>deploy.py</c> still reads), so the
    /// next deploy goes to the site the section already has (the mac's
    /// <c>discardBuiltSiteKeepingItsWebsiteMarker</c>). On Windows it lives in
    /// the section's build root (<see cref="BuildOutputLocation.ForSection"/>),
    /// where the launchers put it.
    /// </summary>
    private static void DiscardBuiltSiteKeepingItsWebsiteMarker(int sectionNumber, string courseCode, string coursesDirectory)
    {
        string? marker = CourseArchiver.BuildsRootOf(coursesDirectory) is { } root
            ? Path.Combine(BuildOutputLocation.ForSection(root, courseCode, sectionNumber), ".netlify_site.json")
            : null;
        byte[]? kept = null;
        // Asked again while it is held (#1037): what is not read here is not put back.
        if (marker is not null) kept = HeldFiles.ReadBytes(marker).Data;
        CourseArchiver.DiscardBuilds(coursesDirectory, courseCode, sectionNumber);
        if (kept is null || marker is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllBytes(marker, kept);
        }
        catch { /* as the mac's try?: the build writes a site of its own next */ }
    }

    /// <summary>
    /// The shared pages' per-section keys for this section put back as the
    /// backup had them (as <see cref="RestorePerSectionKeys"/>), and the two
    /// things the menu's route adds (the mac's <c>restorePerSectionKeys(…,
    /// fromTheMenu: true)</c>): a shared page the backup LACKS is hidden from
    /// this section unless it already is (never a page Quartz does not
    /// publish), and a page whose rewrite fails is counted, not passed over.
    /// Identity is the path, so a page renamed since counts as made since.
    /// </summary>
    internal static (int NotPutBack, int NotSaved, int MadeSinceHidden) RestorePerSectionKeysFromTheMenu(int sectionNumber, string courseDir, string payload)
    {
        int notPutBack = 0, notSaved = 0, madeSinceHidden = 0;
        foreach (string page in SharedMarkdownPages(courseDir))
        {
            string relative = Path.GetRelativePath(courseDir, page);
            string backedUpPage = Path.Combine(payload, relative);
            if (!File.Exists(backedUpPage))
            {
                if (!OneSectionRestore.IsPublishable(relative)) continue;
                string? madeSince;
                try { madeSince = PageToRewrite.TextAt(page); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                if (madeSince is null) continue;
                var hiding = HidingAPageMadeSinceTheBackup(sectionNumber, madeSince);
                if (hiding.NoRoomForAKey) { notPutBack++; continue; }
                if (hiding.Text is not { } hidden) continue;
                try { File.WriteAllText(page, hidden); madeSinceHidden++; }
                catch (IOException) { notSaved++; }
                catch (UnauthorizedAccessException) { notSaved++; }
                continue;
            }
            string? liveText;
            string backupText;
            try
            {
                backupText = File.ReadAllText(backedUpPage);
                liveText = PageToRewrite.TextAt(page);
            }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if (liveText is null) continue; // not UTF-8 (#1187)
            var (rewritten, couldNotBePutBack) = SettingPerSectionKeys(sectionNumber, liveText, backupText);
            if (couldNotBePutBack) notPutBack++;
            if (rewritten == liveText) continue;
            try { File.WriteAllText(page, rewritten); }
            catch (IOException) { notSaved++; }
            catch (UnauthorizedAccessException) { notSaved++; }
        }
        return (notPutBack, notSaved, madeSinceHidden);
    }

    /// <summary>A shared page the menu's restore will write: its path from the course folder, its bytes as read and as it will be written.</summary>
    internal sealed record PlannedPage(string FullPath, string RelativePath, byte[] Before, byte[] After, bool MadeSince);

    /// <summary>The menu's per-section keys planned before the swap: the pages to write, and the counts known at the plan.</summary>
    internal sealed record PerSectionKeysPlan(IReadOnlyList<PlannedPage> Pages, int NotPutBack, int NotSaved);

    /// <summary>
    /// <see cref="RestorePerSectionKeysFromTheMenu"/>'s walk, planned and not
    /// written (#949 S5c, the mac's <c>planPerSectionKeys(fromTheMenu: true)</c>):
    /// each page computed on the bytes read now. The section's files outside
    /// its folder are left out of the plan: the swap replaces them whole.
    /// </summary>
    internal static PerSectionKeysPlan PlanPerSectionKeysFromTheMenu(int sectionNumber, string courseCode, string courseDir, string payload)
    {
        var pages = new List<PlannedPage>();
        int notPutBack = 0, notSaved = 0;
        List<string> outside = ReplacedByASectionRestore(sectionNumber, courseCode, OneSectionRestore.FilesOutsideTheSection);
        foreach (string page in SharedMarkdownPages(courseDir))
        {
            string relative = Path.GetRelativePath(courseDir, page);
            string fromTheWorkingFolder = "courses/" + courseCode + "/" + relative.Replace('\\', '/');
            bool isOutside = false;
            foreach (string path in outside)
            {
                if (fromTheWorkingFolder == path || fromTheWorkingFolder.StartsWith(path + "/", StringComparison.Ordinal)) isOutside = true;
            }
            if (isOutside) continue;
            string backedUpPage = Path.Combine(payload, relative);
            byte[] liveBytes;
            try { liveBytes = File.ReadAllBytes(page); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if (PageToRewrite.TextOf(liveBytes) is not { } liveText) continue; // not UTF-8: left as it is (#1187)
            if (!File.Exists(backedUpPage))
            {
                if (!OneSectionRestore.IsPublishable(relative)) continue;
                var hiding = HidingAPageMadeSinceTheBackup(sectionNumber, liveText);
                if (hiding.NoRoomForAKey) { notPutBack++; continue; }
                if (hiding.Text is not { } hidden) continue;
                pages.Add(new PlannedPage(page, relative, liveBytes, Encoding.UTF8.GetBytes(hidden), MadeSince: true));
                continue;
            }
            string backupText;
            try { backupText = File.ReadAllText(backedUpPage); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            var (rewritten, couldNotBePutBack) = SettingPerSectionKeys(sectionNumber, liveText, backupText);
            if (couldNotBePutBack) notPutBack++;
            if (rewritten == liveText) continue;
            pages.Add(new PlannedPage(page, relative, liveBytes, Encoding.UTF8.GetBytes(rewritten), MadeSince: false));
        }
        return new PerSectionKeysPlan(pages, notPutBack, notSaved);
    }

    /// <summary>
    /// <see cref="RestorePerSectionKeys"/>'s walk, planned and not written
    /// (#949 S5d, the mac's <c>planPerSectionKeys(fromTheMenu: false)</c>): the
    /// same pages and the same text as the window's restore always wrote
    /// (no page hidden, no outside file left out of the walk).
    /// </summary>
    internal static PerSectionKeysPlan PlanPerSectionKeysForTheAssistant(int sectionNumber, string courseDir, string payload)
    {
        var pages = new List<PlannedPage>();
        int notPutBack = 0;
        foreach (string page in SharedMarkdownPages(courseDir))
        {
            string relative = Path.GetRelativePath(courseDir, page);
            string backedUpPage = Path.Combine(payload, relative);
            byte[] liveBytes;
            string backupText;
            try
            {
                if (!File.Exists(backedUpPage)) continue;
                backupText = File.ReadAllText(backedUpPage);
                liveBytes = File.ReadAllBytes(page);
            }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if (PageToRewrite.TextOf(liveBytes) is not { } liveText) continue; // not UTF-8: left as it is (#1187)
            var (rewritten, couldNotBePutBack) = SettingPerSectionKeys(sectionNumber, liveText, backupText);
            if (couldNotBePutBack) notPutBack++;
            if (rewritten == liveText) continue;
            pages.Add(new PlannedPage(page, relative, liveBytes, Encoding.UTF8.GetBytes(rewritten), MadeSince: false));
        }
        return new PerSectionKeysPlan(pages, notPutBack, 0);
    }

    /// <summary>
    /// The planned pages written, inside the lock, each only where it still
    /// reads as planned (the mac's <c>writePlannedKeys</c>); a page changed
    /// since the plan, or whose write fails, is counted as not saved.
    /// </summary>
    internal static (int NotSaved, int MadeSinceHidden) WritePlannedKeys(IReadOnlyList<PlannedPage> pages, Action? afterEachPage = null)
    {
        int notSaved = 0, madeSinceHidden = 0;
        foreach (PlannedPage page in pages)
        {
            try
            {
                if (!File.ReadAllBytes(page.FullPath).AsSpan().SequenceEqual(page.Before)) { notSaved++; continue; }
                File.WriteAllBytes(page.FullPath, page.After);
                if (page.MadeSince) madeSinceHidden++;
            }
            catch (IOException) { notSaved++; }
            catch (UnauthorizedAccessException) { notSaved++; }
            afterEachPage?.Invoke();
        }
        return (notSaved, madeSinceHidden);
    }

    /// <summary>
    /// What hiding a shared page made since the backup comes to (the mac's
    /// <c>hidingAPageMadeSinceTheBackup</c>): null text and no "no room" when
    /// the build already reads it as hidden for this section; otherwise the
    /// page with <c>publishForSection&lt;N&gt;: false</c> written by the
    /// ordinary setter, or "no room" when its settings have no column-0 place
    /// for a key. Rejected (the mac's amendment 18): taking this section's
    /// keys OFF the page, which would PUBLISH a page whose plain
    /// <c>publish:</c> is true and that the teacher hid for this section.
    /// </summary>
    public static (string? Text, bool NoRoomForAKey) HidingAPageMadeSinceTheBackup(int sectionNumber, string liveText)
    {
        if (PageFrontmatter.IsDraft(liveText, sectionNumber)) return (null, false);
        var (after, edit) = PageFrontmatter.SetDraft(liveText, PageFrontmatter.PublishKeyFor(sectionNumber, isSectionLocal: false), true, sectionNumber);
        if (edit.NoRoomForAKey) return (null, true);
        return after == liveText ? (null, false) : (after, false);
    }

    // ---- The staged swap of one section (#911, the mac's #897 C) ----------

    /// <summary>
    /// Points a test, or the kill harness, can stop a one-section restore at
    /// (the mac's <c>SwapPoint</c>).
    /// </summary>
    public enum SwapPoint
    {
        /// <summary>The backup is unpacked and checked; nothing in the course has moved.</summary>
        Staged,
        /// <summary>Every live file the swap replaces is aside and none of the backup's is in: the moment the old code had an EMPTY section folder.</summary>
        SetAside,
        /// <summary>The shared pages' per-section keys are written (the mac's <c>perSectionKeysPutBack</c>), inside the list's lock.</summary>
        PerSectionKeysPutBack,
        /// <summary>Every move is made and the record says <c>done</c>; nothing after the commit has run (the mac's <c>committed</c>).</summary>
        Committed,
        /// <summary>The restore's Undo step is begun on the list; nothing in the course has moved (a test's kill point).</summary>
        StepBegun,
        /// <summary>One planned shared page is written (or left, not saved), inside the list's lock (the mac's <c>aSharedPageWritten</c>, a test's kill point).</summary>
        ASharedPageWritten,
    }

    /// <summary>
    /// How a one-section restore moves an entry, and what it does at each
    /// <see cref="SwapPoint"/> (the mac's <c>SectionSwapHooks</c>).
    /// <see cref="Real"/> everywhere but the tests: the double-failure sweep
    /// throws from <see cref="Move"/>, the real-fault tests only interleave a
    /// real file handle with it, and the kill harness blocks in it.
    /// </summary>
    public sealed class SectionSwapHooks
    {
        public required Action<string, string> Move { get; init; }
        public required Action<SwapPoint> Reached { get; init; }
        /// <summary>Called after each entry of the backup is unpacked, with how many are out so far: where the kill harness stops part way through the unpack.</summary>
        public Action<int> UnpackedAnEntry { get; init; } = _ => { };

        public static SectionSwapHooks Real { get; } = new() { Move = MoveEntry, Reached = _ => { } };
    }

    /// <summary>
    /// Renames one entry, never by copying: a folder (or a junction or folder
    /// link, which moves AS a link) with <c>Directory.Move</c>, which refuses
    /// another volume; anything else with <see cref="UndoSwap.Rename"/>
    /// (<c>MoveFileEx</c> with no <c>MOVEFILE_COPY_ALLOWED</c>), never
    /// <c>File.Move</c>, which copies and deletes when the two ends are on
    /// different volumes (a course or <c>courses\.internal</c> that is a link
    /// or mount onto another; review 1 of #873, LOW 2). A move that cannot be
    /// done in place is refused, and throws an <see cref="IOException"/>
    /// whose HRESULT carries the Win32 error (5, 32, 33, 183 and the rest),
    /// as <c>File.Move</c>'s did, so <see cref="RestoreSwap.WhatRefused"/> reads it.
    /// </summary>
    public static void MoveEntry(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.Directory) != 0)
        {
            Directory.Move(source, destination);
            return;
        }
        int error = UndoSwap.Rename(source, destination, replace: false);
        if (error != 0) throw new IOException(new System.ComponentModel.Win32Exception(error).Message, unchecked((int)(0x80070000u | (uint)error)));
    }

    /// <summary>Thrown by <see cref="SwapSectionInPlace"/> when a move failed AND a move back failed too.</summary>
    private sealed class WayBackDidNotFinish : Exception;

    /// <summary>
    /// A restore's working folder, <c>courses\.internal\restoring\&lt;id&gt;\</c>
    /// (the mac's <c>stagingFolderBesideTheCourses</c>), holding <c>backup\</c>
    /// (the unpacked zip) and <c>as-it-was\</c> (what the swap moves aside).
    /// The mac uses two separate id folders for the assistant's route; one
    /// with two inner folders is the same promise and one place to name.
    /// </summary>
    private sealed class RestoreStaging
    {
        private readonly string _root;
        private readonly string _unpacked;

        public RestoreStaging(string coursesDirectory)
        {
            CoursesDirectory = Path.GetFullPath(coursesDirectory);
            _root = Path.Combine(coursesDirectory, ".internal", "restoring", Guid.NewGuid().ToString("D").ToUpperInvariant());
            _unpacked = Path.Combine(_root, "backup");
            Aside = Path.Combine(_root, "as-it-was");
        }

        public string Aside { get; }

        public string CoursesDirectory { get; }

        /// <summary>This restore's own staging folder (<c>courses\.internal\restoring\&lt;id&gt;</c>).</summary>
        internal string Folder => _root;

        /// <summary>The section restore's record (#949 S5a), written into staging before the first move.</summary>
        public RestoreRecord? Record { get; set; }

        public void WriteRecord(string phase)
        {
            Record!.Phase = phase;
            Record.WrittenAt = RestoreRecord.MomentText(DateTime.UtcNow);
            RestoreRecord.Write(Record, _root);
        }

        /// <summary>True when the aside folder holds the only copy of something and must stay.</summary>
        public bool KeepAside { get; set; }

        /// <summary>
        /// Unpacks the backup into <c>backup\</c>, one entry at a time so the
        /// kill harness can stop part way through (<see cref="SectionSwapHooks.UnpackedAnEntry"/>),
        /// with <c>ZipFile.ExtractToDirectory</c>'s own guard: an entry whose
        /// path would land outside the folder refuses the whole backup. Only the
        /// section is swapped in, so no picture reaches the course.
        /// </summary>
        public string Unpack(BackupItem item, SectionSwapHooks hooks) => Unpack(item.FilePath, item.CourseCode, hooks);

        /// <summary>A zip of the course unpacked into this staging (the door's side, #949 S5b).</summary>
        public string Unpack(string zipPath, string courseCode, SectionSwapHooks hooks) =>
            RestoreSwap.UnpackBesideTheCourses(zipPath, courseCode, _unpacked, hooks.UnpackedAnEntry,
                picturesReachTheCourse: false);

        /// <summary>
        /// The unpacked backup always goes. The aside folder goes unless it
        /// must stay: kept by a way back that did not finish, or still
        /// holding something backups leave out that could not be kept beside
        /// the backups (<c>leftOutFolders</c>, 873-3c). Then
        /// <c>restoring</c> and <c>.internal</c>, each only when empty
        /// (<c>Directory.Delete</c> non-recursive refuses a folder that is not,
        /// so a lease written into <c>.internal\activity</c> meanwhile is safe:
        /// the mac's <c>rmdir</c>).
        /// </summary>
        public void Finish()
        {
            try { if (Directory.Exists(_unpacked)) DeleteTree(_unpacked); } catch { /* litter, never loss */ }
            if (!KeepAside)
            {
                try { if (Directory.Exists(Aside)) DeleteTree(Aside); } catch { return; }
                // Nothing is kept in staging: its record goes with it (a kept copy keeps its record for the next reading).
                try { File.Delete(Path.Combine(_root, RestoreRecord.FileName)); } catch { return; }
            }
            RestoreSwap.RemoveTheStagingFoldersWhenEmpty(_root);
        }
    }

    /// <summary>
    /// Swaps a section's folder contents, and the files of it that live
    /// outside the folder, for the backup's, with a way back (the mac's
    /// <c>swapSectionInPlace</c>, move for move).
    ///
    /// <para>Out first, then in: every live child of <c>section&lt;N&gt;\</c>
    /// and every live outside file the list does not leave alone moves into
    /// <paramref name="aside"/>; then the backup's move into place. The folder
    /// <c>section&lt;N&gt;</c> itself never moves (Obsidian's watcher holds on
    /// to it). If any move fails, every move already made is made backwards,
    /// last first, and <c>wording.leftAsItWas</c> is thrown; if one of THOSE
    /// fails, <see cref="WayBackDidNotFinish"/> is thrown and the aside folder
    /// must be kept, because it then holds the only copy of what the section
    /// had.</para>
    ///
    /// <para>Every child of the section moves aside, the names backups
    /// leave out included; after the swap has worked, and before the set-aside
    /// copy goes, those named in <see cref="RestoreSwap.LeftOutNamesKeptAtAnyDepth"/>,
    /// at any depth, are kept beside the backups under <c>notInTheArchive</c>'s
    /// name (<c>leftOutFolders</c>, Russell's ruling of 2026-11-25 on #909 and
    /// #911; the mac's 888 to 905). The course's top and the other sections
    /// are never in the swap.</para>
    /// </summary>
    private static LeftOutFoldersKept SwapSectionInPlace(int sectionNumber, string courseDir, string payload,
        IReadOnlyList<OneSectionRestore.OutsideFile> outsideFiles, RestoreStaging staging, SectionSwapHooks hooks,
        Action<string>? keepingWhatWasReplaced = null)
    {
        string aside = staging.Aside;
        string folderName = "section" + sectionNumber;
        string liveSection = Path.Combine(courseDir, folderName);
        string asideSection = Path.Combine(aside, folderName);
        Directory.CreateDirectory(liveSection);
        Directory.CreateDirectory(asideSection);
        Directory.CreateDirectory(Path.Combine(aside, "outside"));

        // Every move planned first (#949 S5a, the mac's u7-6a), and written into the record before the first.
        List<RestoreSwap.Move> planned = PlanTheSectionsMoves(sectionNumber, courseDir, payload, outsideFiles, aside);
        int outCount = planned.Count(move => move.Out);
        staging.Record!.Moves = planned;
        staging.WriteRecord(RestoreRecord.Swapping);

        var done = new List<(string From, string To)>();
        try
        {
            for (int index = 0; index < planned.Count; index++)
            {
                if (index == outCount) hooks.Reached(SwapPoint.SetAside);
                string from = Path.Combine(staging.CoursesDirectory, planned[index].From.Replace('/', Path.DirectorySeparatorChar));
                string to = Path.Combine(staging.CoursesDirectory, planned[index].To.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                hooks.Move(from, to);
                done.Add((from, to));
            }
            if (outCount == planned.Count) hooks.Reached(SwapPoint.SetAside);
            // A failed done write is a failed move: everything goes back.
            staging.WriteRecord(RestoreRecord.Done);
        }
        catch (Exception error) when (error is not WayBackDidNotFinish)
        {
            bool everyFileIsBack = true;
            for (int index = done.Count - 1; index >= 0; index--)
            {
                try { hooks.Move(done[index].To, done[index].From); }
                catch { everyFileIsBack = false; }
            }
            if (!everyFileIsBack)
            {
                // Stopped before the set-aside copy is kept, as a whole restore's is.
                try { staging.WriteRecord(RestoreRecord.Stopped); } catch { }
                throw new WayBackDidNotFinish();
            }
            throw new RestoreException(OneSectionRestoreWording.LeftAsItWas(sectionNumber, RestoreSwap.ReasonWithoutStagingPaths(error)));
        }
        hooks.Reached(SwapPoint.Committed);
        LeftOutFoldersKept kept = KeepWhatBackupsLeaveOut(folderName, asideSection, aside, courseDir);
        keepingWhatWasReplaced?.Invoke(aside);
        return kept;
    }

    /// <summary>
    /// What a one-section restore kept of what backups leave out (the mac's
    /// <c>LeftOutFoldersKept</c>): where, inside the working folder (null when
    /// none was kept); whether everything picked moved, so the set-aside copy
    /// may go; and each kept item's path inside the section, parts joined by <c>/</c>.
    /// </summary>
    public sealed record LeftOutFoldersKept(string? KeptAt, bool EverythingMoved, IReadOnlyList<string> InsideTheSection)
    {
        public static LeftOutFoldersKept Nothing { get; } = new(null, true, []);
    }

    /// <summary>
    /// After the swap has worked, before the set-aside copy goes: every item
    /// of the set-aside <c>section&lt;N&gt;\</c> named in
    /// <see cref="RestoreSwap.LeftOutNamesKeptAtAnyDepth"/>, at any depth, is
    /// moved to <c>courses\_backups\&lt;CODE&gt;\&lt;CODE&gt; not in the archive &lt;stamp&gt;\</c>
    /// at its path inside the course, through 3b2's one walk and one mover
    /// (the mac's <c>swapSectionInPlace</c> 888 to 905).
    /// </summary>
    private static LeftOutFoldersKept KeepWhatBackupsLeaveOut(string folderName, string asideSection, string aside, string courseDir)
    {
        string trimmed = courseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string courseCode = Path.GetFileName(trimmed);
        string courses = Path.GetDirectoryName(trimmed)!;
        string stamp = DateTime.Now.ToString(ArchivedItem.StampFormat, System.Globalization.CultureInfo.InvariantCulture);
        var kept = RestoreSwap.KeepInANotInTheArchiveFolderSayingWhich(
            RestoreSwap.LeftOutItemsKeptAtAnyDepth(asideSection, folderName), aside, courseCode, courses, stamp);
        // Each moved path is inside the set-aside copy ("section2/Unit 1/My App/.git"); the teacher is told its path inside the section.
        string sectionPrefix = folderName + "/";
        var insideTheSection = new List<string>();
        foreach (string path in kept.Moved)
            insideTheSection.Add(path.StartsWith(sectionPrefix, StringComparison.Ordinal) ? path.Substring(sectionPrefix.Length) : path);
        return new LeftOutFoldersKept(kept.KeptAt, kept.EverythingMoved, insideTheSection);
    }

    /// <summary>
    /// A section restore's work after its commit, as its settle finds a <c>done</c> record (#949 S5a; the
    /// mac's <c>finishASectionAfterItsCommit</c>): the route's per-section keys from the unpacked backup and
    /// the built site's discard (menu: the website marker kept), both idempotent, then the folders backups
    /// leave out kept as the restore keeps them, then staging removed; staging and its record are left when
    /// a kept folder could not move.
    /// </summary>
    internal static LeftOutFoldersKept FinishASectionAfterItsCommit(string staging, RestoreRecord record, string courses)
    {
        int sectionNumber = record.Section!.Value;
        string courseDir = Path.Combine(courses, record.Course);
        bool isTheMenus = record.Route == RestoreRecord.MenuRoute;
        // The door's swap (route undo, #949 S5b): its step holds the shared
        // pages' lines, so no keys are written and no built site discarded.
        if (record.Route != RestoreRecord.UndoRoute)
        {
            string unpacked = Path.Combine(staging, "backup");
            string? payload = null;
            try { if (Directory.Exists(unpacked)) payload = PayloadIn(unpacked, record.Course); } catch { payload = null; }
            if (payload is not null && Directory.Exists(courseDir))
            {
                if (isTheMenus) RestorePerSectionKeysFromTheMenu(sectionNumber, courseDir, payload);
                else RestorePerSectionKeys(sectionNumber, courseDir, payload);
            }
            if (isTheMenus) DiscardBuiltSiteKeepingItsWebsiteMarker(sectionNumber, record.Course, courses);
            else CourseArchiver.DiscardBuilds(courses, record.Course, sectionNumber);
        }
        string folderName = "section" + sectionNumber;
        string aside = Path.Combine(staging, "as-it-was");
        string asideSection = Path.Combine(aside, folderName);
        LeftOutFoldersKept kept = Directory.Exists(asideSection)
            ? KeepWhatBackupsLeaveOut(folderName, asideSection, aside, courseDir)
            : LeftOutFoldersKept.Nothing;
        if (kept.EverythingMoved) RestoreSwap.RemoveStaging(staging);
        return kept;
    }

    private static RestoreRecord SectionRecord(BackupItem item, int sectionNumber, string route) => new()
    {
        Kind = RestoreRecord.SectionKind,
        Section = sectionNumber,
        Route = route,
        Course = item.CourseCode,
        Backup = Path.GetFileName(item.FilePath),
        From = "backups",
        Phase = RestoreRecord.Swapping,
        Computer = ThisComputer.Id,
        Owner = Assist.WorkLease.LeaseBody(withStart: true),
    };

    /// <summary>
    /// A section restore's moves, in order, relative to <c>courses</c>: the live section's children out
    /// (name order), the outside files the restore treats out, the backup's section children in (name
    /// order), the backup's outside files in (#949 S5a; the mac's <c>swapTheSectionsFiles</c>).
    /// </summary>
    private static List<RestoreSwap.Move> PlanTheSectionsMoves(int sectionNumber, string courseDir, string payload,
        IReadOnlyList<OneSectionRestore.OutsideFile> outsideFiles, string aside)
    {
        string courses = Path.GetDirectoryName(Path.GetFullPath(courseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))!;
        string Relative(string path) => Path.GetRelativePath(courses, Path.GetFullPath(path)).Replace(Path.DirectorySeparatorChar, '/');
        string folderName = "section" + sectionNumber;
        string liveSection = Path.Combine(courseDir, folderName);
        var moves = new List<RestoreSwap.Move>();
        foreach (var child in new DirectoryInfo(liveSection).EnumerateFileSystemInfos("*", ReferenceLock.Unfiltered)
                     .OrderBy(entry => entry.Name, StringComparer.Ordinal))
            moves.Add(new RestoreSwap.Move(Relative(child.FullName), Relative(Path.Combine(aside, folderName, child.Name)), true));
        foreach (var file in outsideFiles)
        {
            if (file.Treatment == OneSectionRestore.Treatment.LeftAsItIs) continue;
            string relative = file.PathFor(sectionNumber);
            string live = Path.Combine(courseDir, relative);
            if (!File.Exists(live) && !Directory.Exists(live)) continue;
            moves.Add(new RestoreSwap.Move(Relative(live), Relative(Path.Combine(aside, "outside", relative)), true));
        }
        foreach (var child in new DirectoryInfo(Path.Combine(payload, folderName)).EnumerateFileSystemInfos("*", ReferenceLock.Unfiltered)
                     .OrderBy(entry => entry.Name, StringComparer.Ordinal))
            moves.Add(new RestoreSwap.Move(Relative(child.FullName), Relative(Path.Combine(liveSection, child.Name)), false));
        foreach (var file in outsideFiles)
        {
            if (file.Treatment != OneSectionRestore.Treatment.FromTheBackup) continue;
            string relative = file.PathFor(sectionNumber);
            string backedUp = Path.Combine(payload, relative);
            if (!File.Exists(backedUp) && !Directory.Exists(backedUp)) continue;
            moves.Add(new RestoreSwap.Move(Relative(backedUp), Relative(Path.Combine(courseDir, relative)), false));
        }
        return moves;
    }

    /// <summary>
    /// The door's one-section swap for Undo and Redo (#949 S5b, the mac's
    /// <c>swapASectionForUndo</c>): <paramref name="zipPath"/> unpacked into
    /// staging, <paramref name="prepareAndCheck"/> run on the payload before
    /// any move (it throws to move nothing), then the same planned moves and
    /// record as Restore Section N, route <c>undo</c>, <c>journalStep</c> the
    /// step's id, and nothing after the commit (no keys, no built site
    /// discarded). Takes no lock of its own: the door holds the list's lock.
    /// A way back that did not finish keeps the set-aside copy and throws
    /// <see cref="RestoreSwap.Failure.StoppedPartWay"/>.
    /// </summary>
    internal static void SwapASectionForUndo(int sectionNumber, string zipPath, string courseCode, string coursesDirectory,
        string journalStep, Action<string> prepareAndCheck, SectionSwapHooks? hooks = null)
    {
        hooks ??= SectionSwapHooks.Real;
        string courseDir = Path.Combine(coursesDirectory, courseCode);
        var staging = new RestoreStaging(coursesDirectory);
        try
        {
            string payload = staging.Unpack(zipPath, courseCode, hooks);
            if (!Directory.Exists(Path.Combine(payload, "section" + sectionNumber)))
                throw new RestoreSwap.Failure.Unreadable(SectionMissingFromBackup(courseCode, sectionNumber));
            prepareAndCheck(payload);
            staging.Record = new RestoreRecord
            {
                Kind = RestoreRecord.SectionKind,
                Section = sectionNumber,
                Route = RestoreRecord.UndoRoute,
                Course = courseCode,
                Backup = Path.GetFileName(zipPath),
                From = "backups",
                Phase = RestoreRecord.Swapping,
                Computer = ThisComputer.Id,
                Owner = Assist.WorkLease.LeaseBody(withStart: true),
                JournalStep = journalStep,
            };
            hooks.Reached(SwapPoint.Staged);
            try
            {
                LeftOutFoldersKept kept = SwapSectionInPlace(sectionNumber, courseDir, payload, OneSectionRestore.FilesOutsideTheSection, staging, hooks);
                staging.KeepAside = !kept.EverythingMoved;
            }
            catch (WayBackDidNotFinish)
            {
                var kept = KeepTheSetAsideFiles(staging.Aside, sectionNumber, courseCode, coursesDirectory);
                staging.KeepAside = kept.IsStillInStaging;
                throw new RestoreSwap.Failure.StoppedPartWay(kept.PathToSay ?? "", kept.PathToSay is not null);
            }
        }
        finally
        {
            staging.Finish();
        }
    }

    /// <summary>The reason a restore refused because the Undo list stayed busy (the mac's <c>RestoreSwap.listBusyReason</c>), in <c>wording.leftAsItWas</c>'s reason slot.</summary>
    internal const string ListBusyReason = "another change in Plantoir was still being made";

    /// <summary>
    /// What a one-section restore replaces, as paths from the working folder:
    /// <c>courses/&lt;CODE&gt;/section&lt;N&gt;</c> and each file outside the
    /// folder it moves (every one not left as it is). The shared pages whose
    /// keys it puts back are not among them: they are judged by content.
    /// </summary>
    internal static List<string> ReplacedByASectionRestore(int sectionNumber, string courseCode, IReadOnlyList<OneSectionRestore.OutsideFile> outsideFiles)
    {
        var replaced = new List<string> { "courses/" + courseCode + "/section" + sectionNumber };
        foreach (var file in outsideFiles)
        {
            if (file.Treatment == OneSectionRestore.Treatment.LeftAsItIs) continue;
            replaced.Add("courses/" + courseCode + "/" + file.PathFor(sectionNumber).Replace('\\', '/'));
        }
        return replaced;
    }

    /// <summary>
    /// <see cref="SwapSectionInPlace"/>, then <paramref name="thenInsideTheLock"/>
    /// (the per-section keys), all inside the Undo list's lock, through the one
    /// function every restore that replaces files calls
    /// (<see cref="UndoRestoreSetAside.SwapHoldingTheList"/>, the mac's
    /// <c>swapSectionInPlace</c> with its <c>thenInsideTheLock</c>): once files
    /// are replaced, every step in flight naming one is set aside in the same
    /// lock. The left-out keep's result marks the staging copy kept the moment
    /// the swap returns, before anything else inside the lock, so a throw after
    /// a part keep never deletes a left-out folder that did not move (873-8b,
    /// review 2a LOW 2): anything left out that could not be kept stays in
    /// staging, and nothing is said. A list still busy after the finish wait refuses before anything
    /// moves, with <c>wording.leftAsItWas</c> and <see cref="ListBusyReason"/>.
    /// The swap's own error (<c>wording.leftAsItWas</c>,
    /// <see cref="WayBackDidNotFinish"/>) is thrown once the lock is let go.
    /// </summary>
    private static LeftOutFoldersKept SwapSectionHoldingTheList(int sectionNumber, string courseDir, string payload,
        IReadOnlyList<OneSectionRestore.OutsideFile> outsideFiles, RestoreStaging staging, SectionSwapHooks hooks,
        Action<string>? keepingWhatWasReplaced, Func<UndoListForARestore> theList, Action thenInsideTheLock, Func<long?>? ownStep = null)
    {
        string trimmed = courseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string courseCode = Path.GetFileName(trimmed);
        string workingFolderRoot = Path.GetDirectoryName(Path.GetDirectoryName(trimmed)!)!;
        List<string> replaced = ReplacedByASectionRestore(sectionNumber, courseCode, outsideFiles);
        Exception? swapError = null;
        LeftOutFoldersKept kept = LeftOutFoldersKept.Nothing;
        try
        {
            UndoRestoreSetAside.SwapHoldingTheList(replaced, workingFolderRoot, courseCode, theList, () =>
            {
                bool moved = false;
                try
                {
                    kept = SwapSectionInPlace(sectionNumber, courseDir, payload, outsideFiles, staging, hooks, keepingWhatWasReplaced);
                    staging.KeepAside = !kept.EverythingMoved;
                    moved = true;
                    thenInsideTheLock();
                    return true;
                }
                catch (WayBackDidNotFinish stoppedPartWay)
                {
                    swapError = stoppedPartWay;
                    return true;
                }
                catch (Exception error)
                {
                    swapError = error;
                    return moved;
                }
            }, ownStep);
        }
        catch (UndoRestoreSetAside.TheListIsBusy)
        {
            // Nothing moved: the section is as it was, said as another change
            // still being made, with Round 18's trail line (#899 Win-36).
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                RefusedForAnotherChange.RestoreSectionTrailLine(sectionNumber, courseCode, listIsBusy: true), courseCode, sectionNumber);
            throw new RestoreException(RefusedForAnotherChange.Said(RefusedForAnotherChange.RestoreSection(sectionNumber, courseCode, listIsBusy: true)));
        }
        if (swapError is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(swapError).Throw();
        return kept;
    }

    /// <summary>Where a stopped restore kept what it set aside, and whether a teacher would find anything there.</summary>
    internal sealed record SetAsideFiles(string Path, bool HoldsSomethingToOpen, bool IsStillInStaging)
    {
        /// <summary>The path the teacher is told, or null when there is nothing there to open.</summary>
        public string? PathToSay => HoldsSomethingToOpen ? Path : null;
    }

    /// <summary>
    /// Moves the files a stopped restore set aside to
    /// <c>courses\_backups\&lt;CODE&gt;\Section N before a restore &lt;stamp&gt;</c>
    /// (the mac's <c>keepTheSetAsideFiles</c>): the one place in a working
    /// folder that already holds copies of the course, on the same volume (a
    /// rename), where nothing reads a FOLDER (<see cref="Workspace"/>'s
    /// backup and archive lists read top-level <c>.zip</c> names only). When
    /// that move fails, the files stay in <c>courses\.internal\restoring\</c>
    /// and that path is what is said. Writes <c>section restore stopped part
    /// way</c>: the course, the section and the path, never a page.
    /// </summary>
    internal static SetAsideFiles KeepTheSetAsideFiles(string aside, int sectionNumber, string courseCode, string coursesDirectory,
        bool notesIt = true)
    {
        string trimmed = coursesDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string workingFolder = Path.GetDirectoryName(trimmed) ?? trimmed;
        string shelf = Path.Combine(trimmed, "_backups", courseCode);
        // No comma: the sentence that names it puts punctuation after it.
        string name = $"Section {sectionNumber} before a restore " + DateTime.Now.ToString(ArchivedItem.StampFormat, CultureInfo.InvariantCulture);
        string kept = aside;
        try
        {
            Directory.CreateDirectory(shelf);
            string destination = Path.Combine(shelf, name);
            Directory.Move(aside, destination);
            kept = destination;
        }
        catch
        {
            kept = aside;
        }
        string keptAt = Path.GetRelativePath(workingFolder, kept);
        // A settle's keep is noted by the settle's own lines (ActivityTrail.NoteSettled), once.
        if (notesIt)
            ActivityTrail.Note(ActivityTrail.Event.SectionRestoreStoppedPartWay,
                ActivityTrail.SectionRestoreStoppedPartWayLine(keptAt), courseCode, sectionNumber);
        return new SetAsideFiles(keptAt, HoldsAFileATeacherWouldOpen(kept), string.Equals(kept, aside, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Whether a folder holds a file whose path inside it has no part starting
    /// with a dot (the mac's <c>holdsAFileFinderShows</c>, the same rule:
    /// what is left otherwise is Plantoir's own records, such as
    /// <c>outside\.internal\timetable\section2.json</c>, and not a page).
    /// Explorer does show dot-named files; the rule is kept as the mac's so
    /// the two apps choose the same sentence for the same folder.
    /// </summary>
    private static bool HoldsAFileATeacherWouldOpen(string folder)
    {
        if (!Directory.Exists(folder)) return false;
        foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true }))
        {
            string relative = Path.GetRelativePath(folder, file);
            bool hidden = false;
            foreach (string part in relative.Split(Path.DirectorySeparatorChar))
                if (part.StartsWith('.')) hidden = true;
            if (!hidden) return true;
        }
        return false;
    }

    /// <summary>The sentence for a restore whose way back did not finish (the mac's <c>Problem.sectionRestoreStoppedPartWay</c>).</summary>
    internal static string StoppedPartWaySentence(int sectionNumber, string? keptAt, bool archived)
    {
        string said = keptAt is null
            ? OneSectionRestoreWording.StoppedPartWayNothingToOpen(sectionNumber)
            : OneSectionRestoreWording.StoppedPartWay(sectionNumber, keptAt);
        return archived ? said + " " + OneSectionRestoreWording.StoppedPartWayArchived : said;
    }

    /// <summary>The code a teacher reads, when the course at <paramref name="courseDir"/> is kept for reference; otherwise null.</summary>
    internal static string? ReadsAsKeptForReference(string courseDir)
    {
        try
        {
            var configuration = CourseConfiguration.Load(Path.Combine(courseDir, "course_config.json"));
            var course = new Course(Path.GetFileName(courseDir), courseDir, configuration);
            return ReferenceCourse.IsKeptForReference(course) ? ReferenceCourse.ShownCode(course) : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// A zip carries no lock, so a restored reference course arrives thawed;
    /// the MARKER, which travels in the settings, is what puts it back.
    /// </summary>
    internal static void LockAgainIfKeptForReference(string courseDir)
    {
        if (ReadsAsKeptForReference(courseDir) is not null) ReferenceLock.Lock(courseDir);
    }

    /// <summary>
    /// Every shared page of the course gets this section's per-section keys
    /// back as the backup had them, and nothing else about it changes.
    /// </summary>
    internal static int RestorePerSectionKeys(int sectionNumber, string courseDir, string payload)
    {
        int notPutBack = 0;
        foreach (string page in SharedMarkdownPages(courseDir))
        {
            string relative = Path.GetRelativePath(courseDir, page);
            string backedUpPage = Path.Combine(payload, relative);
            string? liveText;
            string backupText;
            try
            {
                if (!File.Exists(backedUpPage)) continue;
                backupText = File.ReadAllText(backedUpPage);
                liveText = PageToRewrite.TextAt(page);
            }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            if (liveText is null) continue; // not UTF-8 (#1187)
            var (rewritten, couldNotBePutBack) = SettingPerSectionKeys(sectionNumber, liveText, backupText);
            if (couldNotBePutBack) notPutBack++;
            if (rewritten != liveText)
            {
                try { File.WriteAllText(page, rewritten); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        return notPutBack;
    }

    /// <summary>The course's Markdown pages outside every section folder and every excluded folder.</summary>
    private static IEnumerable<string> SharedMarkdownPages(string directory)
    {
        IEnumerable<string> entries;
        try { entries = Directory.EnumerateFileSystemEntries(directory).ToList(); }
        catch (IOException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }
        foreach (string entry in entries)
        {
            string name = Path.GetFileName(entry);
            if (Directory.Exists(entry))
            {
                if (NamesASectionFolder(name) || CourseArchiver.ExcludedFromArchives.Contains(name)) continue;
                foreach (string inner in SharedMarkdownPages(entry)) yield return inner;
            }
            else if (string.Equals(Path.GetExtension(entry), ".md", StringComparison.OrdinalIgnoreCase))
            {
                yield return entry;
            }
        }
    }

    public static bool NamesASectionFolder(string name)
    {
        const string prefix = "section";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.Length == prefix.Length) return false;
        for (int index = prefix.Length; index < name.Length; index++)
            if (!char.IsAsciiDigit(name[index])) return false;
        return true;
    }

    /// <summary>
    /// The live page's text with this section's per-section keys as the
    /// backup had them — the mac's <c>settingPerSectionKeys</c>, line for
    /// line, pinned by <c>course-management.json →
    /// backups.restoringOneSectionsKeys</c> (compared as bytes).
    /// </summary>
    /// <remarks>
    /// <para>This section's lines are replaced by the backup's (or dropped when
    /// the backup had none), each key WITH the lines it owns
    /// (<see cref="PageVisibilityReader.LinesOwnedByKey"/>, #182): copying key
    /// LINES only brought a backup's <c>publishForSection1: &gt;-</c> back as
    /// <c>&gt;-</c> alone — PUBLISHED. With none of its own left on the page,
    /// the restored lines go after the last line any per-section key OWNS, never
    /// between another section's key and its value.</para>
    /// <para>The block is found with the shared finder (#177, decided
    /// 2026-09-19 and again 2026-09-25: Windows matches the mac), so a restore
    /// reaches the same pages the build reads — a <c>----</c> fence, a blank
    /// line before the fence (which the restored page drops, as the mac's
    /// does — Russell, 2026-10-01). Rejected: both apps going strict (restore would
    /// then disagree with hide and show on the same page), and leaving the
    /// divergence. The old <c>liveText.Contains("\n---")</c> refuse-to-prepend
    /// guard went with the strict finder, which is what it compensated for.</para>
    /// <para>When the page has no line of this section and its block has no
    /// column-0 level for a new key (#186's shape), the page is left byte for
    /// byte and <c>CouldNotBePutBack</c> is true: the caller counts it, says
    /// so, and records <c>page settings left as they were</c>.</para>
    /// </remarks>
    public static (string Text, bool CouldNotBePutBack) SettingPerSectionKeys(
        int sectionNumber, string liveText, string backupText)
    {
        var backupLines = backupText.Split('\n');
        var restoredLines = PerSectionLineIndices(sectionNumber, backupText)
            .Select(index => PageVisibilityReader.TrimCarriageReturn(backupLines[index]))
            .ToList();

        if (PageVisibilityReader.FenceIndices(liveText) is not { } liveBlock)
        {
            if (restoredLines.Count == 0) return (liveText, false);
            return ("---\n" + string.Join("\n", restoredLines) + "\n---\n" + liveText, false);
        }

        var lines = liveText.Split('\n');
        var doomed = PerSectionLineIndices(sectionNumber, liveText).ToHashSet();
        int lastPerSectionIndex = PerSectionLineIndices(null, liveText).DefaultIfEmpty(-1).Max();

        // The rebuilt page starts AT the opening fence: blank lines before it
        // (the only thing that can stand there) are dropped, as the mac's
        // settingPerSectionKeys drops them. Windows kept them from bundle 2
        // until Russell chose to match on 2026-10-01; either is harmless to
        // the build, and one behaviour is one less difference to explain.
        var rebuilt = new List<string> { lines[liveBlock.Open] };
        bool placed = false;
        for (int index = liveBlock.Open + 1; index < liveBlock.Close; index++)
        {
            if (doomed.Contains(index))
            {
                if (!placed) { rebuilt.AddRange(restoredLines); placed = true; }
                continue;
            }
            rebuilt.Add(lines[index]);
            if (index == lastPerSectionIndex && !placed) { rebuilt.AddRange(restoredLines); placed = true; }
        }
        if (!placed && restoredLines.Count > 0)
        {
            // A brand-new key: only where the block has a column-0 level for it.
            if (PageVisibilityReader.PlaceForANewTopLevelKey(lines, liveBlock.Open, liveBlock.Close) is null)
                return (liveText, true);
            rebuilt.AddRange(restoredLines);
        }
        rebuilt.AddRange(lines.Skip(liveBlock.Close));
        return (string.Join("\n", rebuilt), false);
    }

    /// <summary>
    /// The indices of every line of the page's block that is a per-section key
    /// for <paramref name="sectionNumber"/> (or for any section, when null) or
    /// a line such a key OWNS, in file order.
    /// </summary>
    internal static List<int> PerSectionLineIndices(int? sectionNumber, string pageText)
    {
        var found = new List<int>();
        if (PageVisibilityReader.FenceIndices(pageText) is not { } block) return found;
        var lines = pageText.Split('\n');
        for (int index = block.Open + 1; index < block.Close; index++)
        {
            string bare = PageVisibilityReader.TrimCarriageReturn(lines[index]);
            if (SectionAdder.PerSectionKey(bare) is not { } named) continue;
            if (sectionNumber is { } wanted && named.Number != wanted) continue;
            found.Add(index);
            // Asked of the key's own line as it stands: nothing here is rewritten.
            string key = named.Key;
            bool wasEmpty = PageVisibilityReader.ValuePart(key, bare) is { } value
                && PageVisibilityReader.TrimYamlSpaces(value).Length == 0;
            found.AddRange(PageVisibilityReader.LinesOwnedByKey(lines, index, block.Close, wasEmpty));
        }
        return found;
    }

    /// <summary>
    /// A delete that survives what a course folder really holds: the
    /// container leaves links inside .merged_output that
    /// Directory.Delete(recursive) cannot traverse (the restore died on
    /// content\Media before touching anything else), and readonly files stop
    /// it too. Reparse points are deleted AS LINKS, never followed.
    ///
    /// Shared with <see cref="CourseArchiver"/>, which learned the same
    /// lesson separately: the Quartz project copied into .merged_output can
    /// carry a .git whose pack files are readonly, and removing a course
    /// died on the first one — "Access to the path 'pack-….idx' is denied"
    /// — leaving the folder half-deleted behind an archive that had already
    /// succeeded.
    /// </summary>
    internal static void DeleteTree(string path)
    {
        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch { attributes = FileAttributes.Normal; }

        if ((attributes & FileAttributes.Directory) != 0)
        {
            if ((attributes & FileAttributes.ReparsePoint) == 0)
                foreach (string child in Directory.EnumerateFileSystemEntries(path))
                    DeleteTree(child);
            Directory.Delete(path, recursive: false);
        }
        else
        {
            if ((attributes & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            File.Delete(path);
        }
    }

    /// <summary>The app's one true deletion — the confirmation lives with the caller.</summary>
    // ---- The trail line of a whole-course restore ("course restored from a backup")

    /// <summary>
    /// The line a whole course put back from one of its backups leaves, once
    /// it has been put back (the mac's <c>restoredTrailLine</c>, #572): the
    /// code it shows and its folder, the backup's file name, the archive the
    /// caller made of the course as it was first or that there was none to
    /// make, and whether the course that came back is kept for reference, as
    /// its settings say NOW. Never a page.
    /// </summary>
    /// <param name="archivePath">The archive made first, or null when the folder held no course to archive.</param>
    public static string RestoredTrailLine(BackupItem item, string? archivePath, string coursesDirectory)
    {
        string line = Restored(item.CourseCode, coursesDirectory, out bool kept) + " from " + Path.GetFileName(item.FilePath);
        line += archivePath is null
            ? " — there was no course in that folder to archive first"
            : " — the course as it was is in Archived as " + Path.GetFileName(archivePath);
        return line + (kept ? "; kept for reference" : "; a course you teach");
    }

    /// <summary>
    /// The line a whole course put back from Archived leaves (the mac's
    /// <c>restoredFromArchivedTrailLine</c>, #572 review L5): the archive's
    /// file name and what became of it. Since #949 S3 the restore's step moves
    /// the archive into the held place, or the restore throws, so a written
    /// line says "used up"; the other words are kept for ModelTests' pin.
    /// </summary>
    /// <param name="archivedFirst">The archive made of the course that was there (#1162), or null when there was none.</param>
    /// <param name="landedAs">The folder it came back in, when its own was taken (a course kept for reference), or null.</param>
    public static string RestoredFromArchivedTrailLine(ArchivedItem item, string coursesDirectory, string? archivedFirst = null, string? landedAs = null)
    {
        string line = Restored(landedAs ?? item.CourseCode, coursesDirectory, out bool kept) + " from Archived, " + Path.GetFileName(item.FilePath);
        line += File.Exists(item.FilePath)
            ? " — that archive could not be removed and is still listed"
            : " — that archive is used up";
        if (archivedFirst is not null)
            line += "; the course as it was is in Archived as " + Path.GetFileName(archivedFirst);
        return line + (kept ? "; kept for reference" : "; a course you teach");
    }

    /// <summary>"restored ICS3U (ICS3U-2025)": the code a teacher reads, as the restored settings say, and the folder.</summary>
    private static string Restored(string folderName, string coursesDirectory, out bool kept)
    {
        string? shown = ReferenceCourse.KeptOnDisk(Path.Combine(coursesDirectory, folderName));
        kept = shown is not null;
        return $"restored {shown ?? folderName} ({folderName})";
    }

    public static void DeleteBackup(BackupItem item) => File.Delete(item.FilePath);

    /// <summary>Archives are deletable too (row 106 round two) — same rule.</summary>
    public static void DeleteArchive(ArchivedItem item) => File.Delete(item.FilePath);

    /// <summary>
    /// Whether an unpacked backup holds a different course from
    /// <paramref name="courseCode"/>, the code it is restored as (#912 n1aw,
    /// Russell's round 8 Q11; the mac's <c>RestoreSwap.holdsADifferentCourse</c>,
    /// <c>course-management.json → backups.restoreWholeCourse.differentCourseCases</c>).
    /// A folder named the code is the course, as it always was. Otherwise (the
    /// single-folder fallback of <see cref="PayloadIn"/>) its settings'
    /// <c>course_code</c>, trimmed as the mac trims it, decides: a different course when that code is not
    /// empty, is not the code, and the code is not that code and a dash (a
    /// reference course's folder, ICS3U-2025). A backup made before a Rename
    /// Course is filed and restored under its old code, so it is never refused.
    /// </summary>
    public static bool HoldsADifferentCourse(string folderName, string? settingsCode, string courseCode)
    {
        if (string.Equals(folderName, courseCode, StringComparison.Ordinal)) return false;
        string code = (settingsCode ?? "").Trim();
        if (code.Length == 0) return false;
        if (string.Equals(code, courseCode, StringComparison.Ordinal)) return false;
        if (courseCode.StartsWith(code + "-", StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>
    /// Refuses, before anything of the course moves, an unpacked backup that
    /// holds a different course (<see cref="HoldsADifferentCourse"/>), with
    /// <see cref="BackupHoldsNoCopy"/>: the 2a alert at every door. Settings
    /// that do not read say no code here; the restore's own check of them
    /// still decides.
    /// </summary>
    internal static void RefuseADifferentCourse(string payload, string courseCode)
    {
        string folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(payload));
        string? settingsCode = null;
        try { settingsCode = CourseConfiguration.Load(Path.Combine(payload, RestoreSwap.SettingsFileName)).CourseCode; }
        catch (Exception) { settingsCode = null; }
        if (HoldsADifferentCourse(folderName, settingsCode, courseCode)) throw new BackupHoldsNoCopy(courseCode);
    }

    /// <summary>The folder the archive's name promised inside <paramref name="staging"/>, or the single folder it holds.</summary>
    internal static string PayloadIn(string staging, string expectedName)
    {
        string payload = Path.Combine(staging, expectedName);
        if (!Directory.Exists(payload))
        {
            var entries = Directory.EnumerateFileSystemEntries(staging)
                .Where(e => !Path.GetFileName(e).StartsWith('.') && Path.GetFileName(e) != MaterialsInAZip.NameInTheZip)
                .ToList();
            if (entries.Count == 1) payload = entries[0];
            else throw new BackupHoldsNoCopy(expectedName);
        }
        return payload;
    }
}
