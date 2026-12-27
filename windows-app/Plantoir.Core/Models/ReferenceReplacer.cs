using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// Replacing a course on the Reference Courses shelf with a new one (#826,
/// the Windows half of #572's second piece; the mac's
/// <c>ReferenceReplacer.swift</c>). Every rule is
/// <c>shared-rules.json → referenceCourses.replacing</c>.
///
/// <para>A door makes the NEW course first, under the old one's staging name
/// (<see cref="ReferenceStaging"/>), claimed, marked, neutralised and locked.
/// Only then does it call <see cref="Replace"/>, which owns the staged course
/// from there on: (1) refuse anything that is not a reference course, one in
/// use, and one Obsidian holds; (2) back the old one up, a backup a teacher
/// sees in Backups; (3) check that backup against the disk; (4) ask (1)
/// again; (5) swap the two as ONE Undo step, a replacement pair
/// (<see cref="UndoReplacementPair"/>) whose removal the backup holds. The
/// new course takes the old one's folder name, and so its group on the
/// shelf.</para>
///
/// <para>Runs off the window's thread: it zips, hashes and waits for the
/// list's lock.</para>
/// </summary>
public static class ReferenceReplacer
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>What a door asks to be replaced: the old course's folder, the code a teacher reads for it (<paramref name="Course"/>, said when it is not there to be read), where the new one came from as the trail says it, and the step's <c>madeBy</c> (<c>wizard</c> or <c>sheet</c>). <paramref name="Folder"/> is the very folder the question was about, when it is known.</summary>
    public sealed record Asked(string FolderName, string Course, string Source, string MadeBy = "sheet", VeryFolder? Folder = null);

    /// <summary>What was replaced: the folder, the code a teacher reads, its group and the old course's backup by file name.</summary>
    public sealed record Replaced(string FolderName, string ShownCode, string Group, string BackupFileName);

    /// <summary>The two answers that bring a course in when its name is taken (#1002). The third, Stop, makes nothing, so no act is ever given it.</summary>
    public abstract record Answer
    {
        /// <summary>It arrives beside the one already there, as "ICS3U 2".</summary>
        public sealed record KeepBoth : Answer;

        /// <summary>It takes the place of the course in that folder, and of that very folder when <paramref name="Folder"/> is known.</summary>
        public sealed record Replace(string FolderName, VeryFolder? Folder = null) : Answer;
    }

    /// <summary>
    /// Which folder a folder IS: its volume's serial number and its own file ID
    /// there. A course another window puts in its place has the same name and
    /// another ID.
    /// </summary>
    public sealed record VeryFolder(uint Volume, ulong FileId);

    /// <summary>The question a door asks before anything is made, and the folder of the course it is about.</summary>
    public sealed record NameIsTaken(string FolderName, FactsQuestion Question, VeryFolder? Folder = null);

    /// <summary>A replace that did not happen: its message is the sentence the teacher reads, <see cref="WordingKey"/> its key in the contract.</summary>
    /// <param name="wordingKey">The key of <c>replacing.wording</c>.</param>
    /// <param name="course">The code a teacher reads.</param>
    /// <param name="sentence">What the teacher reads.</param>
    /// <param name="forTheTrail">What the trail's lines say when the sentence names a file, whose name can be its title; null for the sentence itself.</param>
    public sealed class NotReplaced(string wordingKey, string course, string sentence, string? forTheTrail = null) : Exception(sentence)
    {
        public string WordingKey { get; } = wordingKey;
        internal string ForTheTrail { get; } = forTheTrail ?? sentence;
        internal string Course { get; } = course;

        /// <summary>Whether a full disk is why, for <c>couldNotBackUp</c> and <c>couldNotReplace</c>: their sentences do not say, and an import has a message of its own for it (<c>whenTheDiskFills.withReplace</c>, ruling 221.11, #595).</summary>
        internal bool DiskIsFull { get; init; }
    }

    /// <summary>What the check of a backup found.</summary>
    public abstract record BackupCheck
    {
        /// <summary>Every file the course holds is in the backup.</summary>
        public sealed record HoldsTheCourse(int Files, int Pages) : BackupCheck;

        /// <summary>This many files are not in it: a COUNT, never a name, since a page's file name is its title.</summary>
        public sealed record IsMissing(int Count) : BackupCheck;

        /// <summary>The backup, or a folder of the course, could not be read.</summary>
        public sealed record CouldNotBeRead : BackupCheck;
    }

    /// <summary>What the settle did about one leftover folder.</summary>
    public enum SweepKind { PutBack, TidiedAway, CouldNotPutBack }

    /// <summary>One leftover settled, with the backup its old copy was checked against when it was removed.</summary>
    public sealed record SweepOutcome(SweepKind Kind, string FolderName, string? BackupFileName = null);

    /// <summary>Everything the act asks of the world outside it, each replaceable by a test.</summary>
    public sealed class World
    {
        /// <summary>The app's own: what Obsidian has open is read each time it is asked.</summary>
        public static World OfThisPc(Func<bool> obsidianIsRunning, Func<string?> registryText) =>
            new() { ObsidianHoldsIt = path => ReferenceReplacer.ObsidianHoldsIt(path, obsidianIsRunning(), registryText()) };

        /// <summary>Whether the course is in use; copies counted only the first time, since the act holds a copy record of its own.</summary>
        internal Func<string, string, bool, bool> IsBusy { get; init; } = CourseIsBusy;

        /// <summary>Whether Obsidian holds the course folder.</summary>
        public required Func<string, bool> ObsidianHoldsIt { get; init; }

        /// <summary>The old course's backup, which takes the place of none: it is never deleted (<c>referenceCourses.replacing.rule</c>), each try's own.</summary>
        internal Func<Course, string, BackupOccasion, string> BackUp { get; init; } =
            (course, coursesDirectory, occasion) => CourseArchiver.BackUpCourse(course, coursesDirectory, occasion);

        internal Func<string, string, BackupCheck> CheckTheBackUp { get; init; } = ReferenceReplacer.CheckTheBackUp;

        internal Action<UndoActionStep> Swap { get; init; } = step => step.Make();

        internal Func<string, bool> RemoveTree { get; init; } = ReferenceStaging.Remove;

        /// <summary>The Undo list, and a door over it, a test's in a test.</summary>
        internal UndoForThisProcess? Undo { get; init; }

        internal UndoDoor? Door { get; init; }
    }

    // ---- Stored properties ---------------------------------------------------------

    /// <summary>
    /// The hidden folder an OLDER Plantoir on a Mac kept the replaced course
    /// in while it swapped the two. This one never makes it (the swap's staged
    /// names are the Undo list's); it only settles one it finds.
    /// </summary>
    public const string AsidePrefix = ".plantoir-replacing-";

    /// <summary>The step's action key: "Undo Replace Reference Course".</summary>
    internal const string ReplaceAction = "replaceReferenceCourse";

    // ---- Functions: what may be replaced -------------------------------------------

    /// <summary>
    /// The course in that folder when its settings ON DISK say it is kept for
    /// reference and it sits directly inside <c>courses</c>; null otherwise.
    /// Never from a window's list: a LIVE course is never replaced.
    /// </summary>
    public static Course? CourseOnTheShelf(string folderName, string coursesDirectory)
    {
        if (folderName.Length == 0 || folderName[0] is '.' or '_' || folderName.Contains('/') || folderName.Contains('\\')) return null;
        string folder = Path.Combine(coursesDirectory, folderName);
        if (CourseRestorer.ReadsAsKeptForReference(folder) is null) return null;
        try { return new Course(folderName, folder, CourseConfiguration.Load(Path.Combine(folder, "course_config.json"))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException) { return null; }
    }

    /// <summary>
    /// The shelf as the folder holds it NOW, whatever a window last listed:
    /// what the three doors ask about, and act on, when their own button is
    /// pressed (<c>replacing.question.rule</c>). Another window, or File
    /// Explorer, may have added or removed a course since.
    /// </summary>
    public static List<ReferenceCourse.Shelved> ShelvedOnDisk(string coursesDirectory, DateOnly today)
    {
        var there = new List<Course>();
        foreach (string name in FolderNamesOnDisk(coursesDirectory))
        {
            if (CourseOnTheShelf(name, coursesDirectory) is { } course) there.Add(course);
        }
        return ReferenceCourse.Shelf(there, today, ReferenceShelfStore.Read(coursesDirectory).Arrangement);
    }

    /// <summary>The names inside <c>courses</c> that a new course folder cannot take, hidden ones left out.</summary>
    public static List<string> FolderNamesOnDisk(string coursesDirectory)
    {
        var names = new List<string>();
        try
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(coursesDirectory))
            {
                string name = Path.GetFileName(path);
                if (!name.StartsWith('.')) names.Add(name);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>Which folder is at <paramref name="folder"/> now, or null when none is or it cannot be said.</summary>
    internal static VeryFolder? VeryFolderAt(string folder) =>
        UndoFileIdentity.OfPlace(folder) is { } identity ? new VeryFolder(identity.Volume, identity.Index) : null;

    /// <summary>
    /// Whether the course the teacher answered Replace about is still the one
    /// in the way (<c>replacing.twoAtOnce</c>): not gone, renamed, moved to
    /// another group, or replaced by another window since. When it is not,
    /// nothing is made, and the sentence is <c>notTheCourseInTheWay</c>.
    /// </summary>
    internal static bool IsStillInTheWay(Answer.Replace answer, string? inTheWayNow, string coursesDirectory)
    {
        if (inTheWayNow != answer.FolderName) return false;
        return answer.Folder is null || VeryFolderAt(Path.Combine(coursesDirectory, answer.FolderName)) == answer.Folder;
    }

    /// <summary>
    /// Why a window that was answered Replace cannot go ahead, or null: asked
    /// BEFORE anything is made, so the teacher is still in that window.
    /// <paramref name="inTheWayNow"/> is what that window would ask about now,
    /// and <paramref name="course"/> the code it is bringing in, which is the
    /// one the course in the way is shown under.
    /// </summary>
    public static string? RefusalAtThePress(string course, Answer.Replace answer, ReferenceCourse.TakenName? inTheWayNow, string coursesDirectory, World world) =>
        IsStillInTheWay(answer, inTheWayNow?.FolderName, coursesDirectory)
            ? Refusal(answer.FolderName, coursesDirectory, world)?.Message
            : ReferenceReplaceWording.NotTheCourseInTheWay(course);

    /// <summary>
    /// Why that course cannot be replaced right now, or null: for a door to
    /// ask BEFORE the new course is made. The act asks it all again.
    /// </summary>
    /// <param name="obsidianRunning">Whether Obsidian is running now.</param>
    /// <param name="registryText">Obsidian's own list of vaults as it is on disk, or null when there is none.</param>
    public static NotReplaced? Refusal(string folderName, string coursesDirectory, bool obsidianRunning, string? registryText) =>
        Refusal(folderName, coursesDirectory, new World { ObsidianHoldsIt = path => ObsidianHoldsIt(path, obsidianRunning, registryText) }, countingCopies: true);

    /// <summary>The same, asked of <paramref name="world"/>.</summary>
    public static NotReplaced? Refusal(string folderName, string coursesDirectory, World world) =>
        Refusal(folderName, coursesDirectory, world, countingCopies: true);

    private static NotReplaced? Refusal(string folderName, string coursesDirectory, World world, bool countingCopies, string? knownAs = null)
    {
        if (CourseOnTheShelf(folderName, coursesDirectory) is not { } old) return NotOnTheShelf(knownAs ?? folderName);
        string course = ReferenceCourse.ShownCode(old);
        string workingFolder = WorkingFolderOf(coursesDirectory);
        if (CourseActivity.CourseIsRenamingAFolder(workingFolder, folderName))
            return new NotReplaced("replaceWhileAFolderIsRenamed", course, CourseActivity.FolderRenameIsUnderWay(course));
        if (world.IsBusy(workingFolder, folderName, countingCopies))
            return new NotReplaced("replaceWhileBusy", course, ReferenceReplaceWording.ReplaceWhileBusy(course));
        if (world.ObsidianHoldsIt(old.DirectoryPath))
            return new NotReplaced("openInObsidian", course, ReferenceReplaceWording.OpenInObsidian(course));
        return null;
    }

    private static NotReplaced NoLongerInTheWay(string course) =>
        new("notTheCourseInTheWay", course, ReferenceReplaceWording.NotTheCourseInTheWay(course));

    private static NotReplaced NotOnTheShelf(string course) => new("notOnTheShelf", course, ReferenceReplaceWording.NotOnTheShelf(course));

    /// <summary>
    /// Whether the course is in use: being copied or restored (only when
    /// <paramref name="countingCopies"/>), previewing, publishing, read from by
    /// a Copy a Page pass, or held by a session from an outside door.
    /// </summary>
    internal static bool CourseIsBusy(string workingFolder, string folderName, bool countingCopies)
    {
        if (countingCopies && CourseActivity.CoursesBeingCopiedOrRestored(workingFolder).Contains(folderName, StringComparer.OrdinalIgnoreCase)) return true;
        return CourseActivity.IsPreviewingOrPublishing(workingFolder, folderName)
               || PageCopySourceReads.IsReading(Path.Combine(Workspace.CoursesDirectory(workingFolder), folderName))
               || CourseActivity.IsRevisedElsewhere(workingFolder, folderName);
    }

    /// <summary>
    /// Whether Obsidian holds the course (<c>obsidianCases</c>): open there, or
    /// not known (<see cref="ObsidianFigureAddOnsOffer.CourseIsOpen"/>), or an
    /// open vault INSIDE it. A vault that CONTAINS the course does not.
    /// </summary>
    public static bool ObsidianHoldsIt(string coursePath, bool obsidianRunning, string? registryText) =>
        ObsidianFigureAddOnsOffer.CourseIsOpen(coursePath, obsidianRunning, registryText)
        || UndoObsidianHold.WouldBeStranded(coursePath, ObsidianFigureAddOnsOffer.VaultsOpen(obsidianRunning, registryText));

    // ---- Functions: the question ---------------------------------------------------

    /// <summary>
    /// The question about a course whose name one being brought in would take
    /// (<c>replacing.question</c>). Asked whatever that course is doing: only
    /// Replace is refused while it is in use (<see cref="Refusal(string, string, World)"/>),
    /// once it is chosen. Null when that course has gone since the shelf was
    /// read: it is not in the way, and there is nothing to ask. Counts the course's pages, so run it off the
    /// window's thread.
    /// </summary>
    public static NameIsTaken? QuestionAbout(ReferenceCourse.TakenName taken, string coursesDirectory)
    {
        if (CourseOnTheShelf(taken.FolderName, coursesDirectory) is not { } there) return null;
        VeryFolder? folder = VeryFolderAt(there.DirectoryPath);
        int pages = Compare(null, there.DirectoryPath, taken.FolderName, []) is BackupCheck.HoldsTheCourse holds ? holds.Pages : 0;
        ReferenceShelf.Arrangement arrangement = ReferenceShelfStore.Read(coursesDirectory).Arrangement;
        ReferenceShelf.Place place = ReferenceGroupActions.PlaceOf(there, arrangement, DateOnly.FromDateTime(DateTime.Now));
        return new NameIsTaken(taken.FolderName, ReferenceReplaceWording.Question(
            ReferenceCourse.ShownCode(there), ReferenceShelf.TitleOf(place, arrangement), place is ReferenceShelf.Place.NoYear, there.SectionNumbers.Count, pages,
            DayItWasMade(there.DirectoryPath), taken.FolderName, taken.KeepBothAdds), folder);
    }

    /// <summary>The day a folder was made, long style, or null when it cannot be read: Windows then answers 1601.</summary>
    private static string? DayItWasMade(string folder)
    {
        try
        {
            DateTime made = Directory.GetCreationTime(folder);
            // Shown to the teacher and never read back, so in this PC's own language, as a backup's day is.
            return made.Year <= 1601 ? null : made.ToString("d MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---- Functions: the act --------------------------------------------------------

    /// <summary>
    /// Replaces the course <paramref name="asked"/> names with the one made in
    /// <paramref name="staging"/>, in the order the type's comment gives. On
    /// every failure the staged course is removed, the old one is where it was
    /// (or, for <c>couldNotPutBackYet</c>, put back by the next reading), ONE
    /// trail line is written and <see cref="NotReplaced"/> thrown. The caller
    /// still owns the claim and gives it back afterwards.
    /// <paramref name="stopWasAsked"/> is asked once more just before the swap,
    /// the last moment at which nothing of the old course has been touched: a
    /// stop then removes the staged course, keeps the backup, and throws
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    internal static Replaced Replace(Asked asked, string staging, string coursesDirectory, World world, Func<bool>? stopWasAsked = null)
    {
        string? group = null;
        try
        {
            return ReplaceIt(asked, staging, coursesDirectory, world, stopWasAsked, ref group);
        }
        catch (OperationCanceledException)
        {
            world.RemoveTree(staging);
            throw;   // the door says it was stopped
        }
        catch (UndoStepStoppedByATestException)
        {
            // A test stood in for a process that died here, and a dead process tidies nothing.
            throw;
        }
        catch (GivenUp given)
        {
            world.RemoveTree(staging);
            ActivityTrail.Note(ActivityTrail.Event.ReferenceCourseCouldNotBeReplaced,
                FailureTrailLine(asked, given.Why.Course, group, given.Why.ForTheTrail, given.Detail));
            throw given.Why;
        }
    }

    /// <summary>A replace given up on, with what the trail adds in brackets: never a page's name.</summary>
    private sealed class GivenUp(NotReplaced why, string? detail = null) : Exception(why.Message)
    {
        internal NotReplaced Why { get; } = why;
        internal string? Detail { get; } = detail;
    }

    private static Replaced ReplaceIt(Asked asked, string staging, string coursesDirectory, World world, Func<bool>? stopWasAsked, ref string? group)
    {
        string folderName = asked.FolderName;
        string workingFolder = WorkingFolderOf(coursesDirectory);
        string place = Path.Combine(coursesDirectory, folderName);

        // 1. Only a reference course, only one nobody is using.
        // First of all the very one the question was about: the wizard's setup takes minutes, and it may have gone or been swapped since.
        if (asked.Folder is not null && VeryFolderAt(place) != asked.Folder) throw new GivenUp(NoLongerInTheWay(asked.Course));
        if (CourseOnTheShelf(folderName, coursesDirectory) is not { } old) throw new GivenUp(NotOnTheShelf(folderName));
        string course = ReferenceCourse.ShownCode(old);
        group = GroupLabelOf(old, coursesDirectory);
        if (Refusal(folderName, coursesDirectory, world, countingCopies: true) is { } refused) throw new GivenUp(refused);
        // An earlier replace not settled yet: that folder may hold the only copy of a course outside a backup.
        if (Directory.Exists(Path.Combine(coursesDirectory, AsidePrefix + folderName)))
            throw new GivenUp(CouldNotReplace(course), "an earlier replace of it has not been settled yet");

        // The course counts as being copied for the whole act, so a removal, a
        // restore, a backup or an Undo of it waits, and Quit waits for this.
        using IDisposable copying = CourseActivity.BeginCopy(workingFolder, folderName);

        // 2. The backup, held from here so nothing makes room by taking it.
        string backup;
        try { backup = world.BackUp(old, coursesDirectory, new BackupOccasion.BeforeAnAction()); }
        catch (Exception error)
        {
            throw new GivenUp(new NotReplaced("couldNotBackUp", course, ReferenceReplaceWording.CouldNotBackUp(course)) { DiskIsFull = ReferenceImport.TheDiskIsFull(error) },
                              "the backup could not be written: " + ActivityTrail.ErrorKind(error));
        }
        using IDisposable held = BackupHolds.Hold(backup);

        // 3. Checked. One that does not hold the course is KEPT, and said.
        BackupCheck check = world.CheckTheBackUp(backup, place);
        if (check is not BackupCheck.HoldsTheCourse holds)
        {
            throw new GivenUp(new NotReplaced("backupIsIncomplete", course, ReferenceReplaceWording.BackupIsIncomplete(course, folderName)),
                              Describe(check, Path.GetFileName(backup)));
        }

        // 4. Asked again: the backup can take a minute.
        if (asked.Folder is not null && VeryFolderAt(place) != asked.Folder) throw new GivenUp(NoLongerInTheWay(asked.Course));
        if (Refusal(folderName, coursesDirectory, world, countingCopies: false, knownAs: course) is { } since) throw new GivenUp(since);
        if (stopWasAsked?.Invoke() == true) throw new OperationCanceledException();

        // 5. The two swapped as one step.
        SwapAsOneStep(asked, place, staging, backup, workingFolder, course, world);

        bool oldFolderIsGone = !NameIsLeftBeside(place);
        CourseArchiver.DiscardBuiltSites(coursesDirectory, folderName);
        var replaced = new Replaced(folderName, course, group, Path.GetFileName(backup));
        ActivityTrail.Note(ActivityTrail.Event.ReferenceCourseReplaced,
            TrailLine(replaced, asked.Source, old.SectionNumbers.Count, holds.Files, holds.Pages, oldFolderIsGone));
        return replaced;
    }

    /// <summary>
    /// One replacement pair at the course's place: the old course taken out,
    /// held by its backup and by what that backup leaves out, and the staged
    /// one taken in. All or none; a stop part way is recovery's.
    /// </summary>
    private static void SwapAsOneStep(Asked asked, string place, string staging, string backup, string workingFolder, string course, World world)
    {
        var step = new UndoActionStep(new UndoStepMaker(asked.MadeBy, ReplaceAction), workingFolder, asked.FolderName, null,
                                      holds: "course", world.Undo, world.Door);
        string? leftOutZip = null;
        bool letGoOfTheLeftOutZip = true;
        try
        {
            CourseArchiver.HeldBeside beside = CourseArchiver.HoldWhatTheArchiveLeavesOut(place, backup, workingFolder);
            leftOutZip = beside.Zip;
            string inZip = NamesABackupHolds(backup) is { } names && TopFolder(names) is { } top ? top : asked.FolderName;
            JsonObject heldBy = CourseArchiver.HeldBy(workingFolder, backup, inZip, beside);
            step.ReplaceTree(place, heldBy, staging);
            world.Swap(step);
            letGoOfTheLeftOutZip = false;   // the step holds it now
        }
        catch (Exception error)
        {
            // Stopped part way: recovery settles it, and needs the left-out zip.
            bool partWay = error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException;
            letGoOfTheLeftOutZip = !partWay && error is not UndoStepStoppedByATestException;
            if (error is UndoStepStoppedByATestException) throw;
            if (partWay)
            {
                throw new GivenUp(new NotReplaced("couldNotPutBackYet", course, ReferenceReplaceWording.CouldNotPutBackYet(course)),
                                  ActivityTrail.ErrorKind(error));
            }
            if (error is UndoStepAnotherChangeException another)
            {
                throw new GivenUp(new NotReplaced("replaceReferenceCourse", course,
                    RefusedForAnotherChange.Said(RefusedForAnotherChange.ReplaceReferenceCourse(course, another.ListIsBusy))), "the Undo list was held");
            }
            throw new GivenUp(WhyRefused(course, place, error),
                              error is UndoStepRefusedException refused ? refused.Refusal.Kind.ToString() : ActivityTrail.ErrorKind(error));
        }
        finally
        {
            if (leftOutZip is not null && letGoOfTheLeftOutZip)
            {
                try { File.Delete(leftOutZip); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    private static NotReplaced CouldNotReplace(string course, bool diskIsFull = false) =>
        new("couldNotReplace", course, ReferenceReplaceWording.CouldNotReplace(course)) { DiskIsFull = diskIsFull };

    /// <summary>
    /// What is said of a swap that was refused and undone. Only when it was
    /// refused as in use is anything looked for: an open file of the old
    /// course first (<c>openFile</c>), then an open folder (<c>openFolder</c>).
    /// With neither it is <c>couldNotReplace</c>, since Windows gives the same
    /// refusal for want of permission.
    /// </summary>
    internal static NotReplaced WhyRefused(string course, string place, Exception error)
    {
        if (error is not UndoStepRefusedException { Refusal.Kind: UndoRefusalKind.FileIsInUse }) return CouldNotReplace(course, ReferenceImport.TheDiskIsFull(error));
        List<OpenFile> open = OpenFilesIn(place);
        if (open.Count == 0 && AFolderIsOpenIn(place)) return new NotReplaced("folderIsOpen", course, ReferenceReplaceWording.FolderIsOpen(course));
        return WhyWhenInUse(course, open);
    }

    /// <summary>
    /// What is said of the open files found (<c>openFile</c>): a file of the
    /// old course another program has open, by its own name; "a file in it"
    /// when only a hidden one is open; and <c>couldNotReplace</c> when there is none.
    /// </summary>
    /// <param name="course">The code a teacher reads.</param>
    /// <param name="open">The open files of the old course.</param>
    internal static NotReplaced WhyWhenInUse(string course, IReadOnlyCollection<OpenFile> open)
    {
        if (open.Count == 0) return CouldNotReplace(course);
        string without = ReferenceReplaceWording.AFileIsOpen(course);
        foreach (OpenFile file in open.OrderBy(one => one.Inside, StringComparer.Ordinal))
        {
            if (!file.HiddenByWindows && !IsHidden(file.Inside)) return new NotReplaced("fileIsOpen", course, ReferenceReplaceWording.FileIsOpen(course, file.Inside[(file.Inside.LastIndexOf('/') + 1)..]), without);
        }
        return new NotReplaced("aFileIsOpen", course, without);
    }

    /// <summary>An open file: its path inside the course with <c>/</c>, and whether it, or a folder on the way to it, has the Hidden or System attribute (<c>Thumbs.db</c>, <c>desktop.ini</c>).</summary>
    internal sealed record OpenFile(string Inside, bool HiddenByWindows);

    /// <summary>A name, or a folder on the way to it, that begins with a full stop, and the "~$" file Word keeps beside an open document.</summary>
    private static bool IsHidden(string inside)
    {
        foreach (string part in inside.Split('/'))
        {
            if (part.StartsWith('.') || part.StartsWith("~$", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>
    /// The files under <paramref name="folder"/> that are open somewhere. The
    /// built website of an older course (<c>.merged_output</c>) is no part of
    /// it and is not looked in, as in <c>Compare</c>. Each is opened for reading with no
    /// sharing and closed at once: a sharing violation is another program's
    /// open file. Not <see cref="HeldFiles.IsHeld"/>, which asks for delete
    /// access: a reference course's files refuse that by their lock, so it
    /// would find none.
    /// </summary>
    internal static List<OpenFile> OpenFilesIn(string folder)
    {
        var open = new List<OpenFile>();
        var pending = new Stack<(string Folder, string Inside, bool Hidden)>();
        pending.Push((folder, "", false));
        while (pending.Count > 0)
        {
            (string next, string inside, bool inAHiddenFolder) = pending.Pop();
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(next).GetFileSystemInfos("*", ReferenceLock.Unfiltered); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            foreach (FileSystemInfo entry in entries)
            {
                if (inside.Length == 0 && entry.Name == ".merged_output") continue;
                bool hidden = inAHiddenFolder || (entry.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
                if (entry is DirectoryInfo) pending.Push((entry.FullName, inside + entry.Name + "/", hidden));
                else if (IsOpen(entry.FullName)) open.Add(new OpenFile(inside + entry.Name, hidden));
            }
        }
        return open;
    }

    /// <summary>
    /// Whether another window or program has <paramref name="folder"/>, or a
    /// folder in it, open (<c>openFolder</c>): File Explorer showing it, a
    /// terminal standing in it. The built website is not looked in, as in
    /// <see cref="OpenFilesIn"/>.
    /// </summary>
    internal static bool AFolderIsOpenIn(string folder)
    {
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            string next = pending.Pop();
            if (HeldFiles.AFolderIsOpen(next)) return true;
            DirectoryInfo[] inside;
            try { inside = new DirectoryInfo(next).GetDirectories("*", ReferenceLock.Unfiltered); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { continue; }
            foreach (DirectoryInfo one in inside)
            {
                if (next == folder && one.Name == ".merged_output") continue;
                pending.Push(one.FullName);
            }
        }
        return false;
    }

    private static bool IsOpen(string file)
    {
        try
        {
            using var alone = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return HeldFiles.IsSharingViolation(error); }
    }

    /// <summary>Whether a folder the swap took out of this place is still beside it, under one of the list's staged names.</summary>
    private static bool NameIsLeftBeside(string place)
    {
        try { return Directory.EnumerateDirectories(Path.GetDirectoryName(place)!, "." + Path.GetFileName(place) + UndoSwap.StagedMarker + "*").Any(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The group the course sits in, as the shelf names it. The replacement keeps the folder name, and so the group.</summary>
    internal static string GroupLabelOf(Course course, string coursesDirectory)
    {
        ReferenceShelf.Arrangement arrangement = ReferenceShelfStore.Read(coursesDirectory).Arrangement;
        return ReferenceShelf.TitleOf(ReferenceGroupActions.PlaceOf(course, arrangement, DateOnly.FromDateTime(DateTime.Now)), arrangement);
    }

    private static string WorkingFolderOf(string coursesDirectory) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(coursesDirectory)) ?? coursesDirectory;

    // ---- Functions: the trail ------------------------------------------------------

    internal static string TrailLine(Replaced replaced, string source, int sections, int files, int pages, bool oldFolderIsGone) =>
        $"replaced {replaced.FolderName} on the reference shelf ({replaced.ShownCode}, {replaced.Group}) with {source} — the old one held " +
        $"{(sections == 1 ? "1 section" : $"{sections} sections")}, {files} files and {(pages == 1 ? "1 page" : $"{pages} pages")}, " +
        $"and is in the backup {replaced.BackupFileName}" +
        (oldFolderIsGone ? "" : "; its own folder could not be tidied away yet, and is the next time this working folder is opened");

    internal static string FailureTrailLine(Asked asked, string course, string? group, string sentence, string? detail) =>
        $"could not replace {asked.FolderName} on the reference shelf" + (group is null ? "" : $" ({course}, {group})") +
        $" with {asked.Source} — {sentence}" + (string.IsNullOrEmpty(detail) ? "" : $" ({detail})");

    internal static string TrailLine(SweepOutcome outcome) => outcome.Kind switch
    {
        SweepKind.PutBack => $"put {outcome.FolderName} back on the reference shelf — a replace of it did not finish",
        SweepKind.TidiedAway => $"tidied away the old copy of {outcome.FolderName} left by a replace — the backup {outcome.BackupFileName} was opened and holds it",
        _ => $"could not put {outcome.FolderName} back on the reference shelf after a replace that did not finish — it is tried again the next time this working folder is opened",
    };

    private static string Describe(BackupCheck check, string backupFileName) => check switch
    {
        BackupCheck.IsMissing missing => $"the backup {backupFileName} is kept, and does not hold {(missing.Count == 1 ? "1 file" : $"{missing.Count} files")} of the course",
        _ => $"the backup {backupFileName} could not be checked",
    };

    // ---- Functions: checking a backup ----------------------------------------------

    /// <summary>The backup against the course on disk, Plantoir's own add-on folders accepted missing.</summary>
    internal static BackupCheck CheckTheBackUp(string backupPath, string courseDirectory) =>
        NamesABackupHolds(backupPath) is { } names
            ? Compare(names, courseDirectory, Path.GetFileName(Path.TrimEndingDirectorySeparator(courseDirectory)), CourseArchiver.PlantoirAddOnsIn(courseDirectory))
            : new BackupCheck.CouldNotBeRead();

    /// <summary>
    /// The names a backup holds, or null when it could not be read: the zip's
    /// own and, for a small backup, each picture its list names that the store
    /// holds, checked against its checksum, named as the zip would name it.
    /// </summary>
    internal static List<string>? NamesABackupHolds(string zipPath)
    {
        // Held while it is read, so nothing makes room by taking it (#1145).
        using IDisposable inUse = BackupHolds.Hold(zipPath);
        var names = new List<string>();
        try
        {
            // The central directory: a zip cut short has none, and is refused.
            using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Read, Encoding.UTF8);
            foreach (ZipArchiveEntry entry in zip.Entries) names.Add(entry.FullName);
            if (!names.Contains(SharedMediaNames.Marker)) return names;
            if (TopFolder(names) is not { } top) return names;
            SharedMediaList list = SharedMediaStore.ListInsideZip(zipPath);
            var notHeld = new HashSet<string>(StoreOf(zipPath).PathsNotHeld(list), StringComparer.Ordinal);
            foreach (SharedMediaList.MediaFile file in list.Media)
            {
                if (!notHeld.Contains(file.Path)) names.Add(top + "/" + file.Path);
            }
            return names;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException
                                          or ArgumentException or SharedMediaProblem)
        {
            return null;
        }
    }

    /// <summary>The store of the working folder a backup sits in: <c>courses\_backups\CODE\name.zip</c>.</summary>
    private static SharedMediaStore StoreOf(string zipPath) =>
        new(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(zipPath))!)!)!);

    /// <summary>What comes before the first <c>/</c> of the first name that has one, or null.</summary>
    internal static string? TopFolder(IReadOnlyList<string> names)
    {
        foreach (string name in names)
        {
            int slash = name.IndexOf('/');
            if (slash > 0) return name[..slash];
        }
        return null;
    }

    /// <summary>
    /// Whether <paramref name="zipNames"/> holds every file under the course,
    /// each by its path from <c>courses</c>, compared in one Unicode form.
    /// Accepted missing: <c>.DS_Store</c> anywhere, <c>.merged_output</c> at
    /// the TOP only, and <paramref name="mayBeMissing"/>. Nothing else the
    /// archiver leaves out is: <c>build</c> can be a teacher's own folder.
    /// </summary>
    /// <param name="zipNames">Null: nothing to compare with, the course only counted.</param>
    /// <param name="inTheZipAs">The folder name the zip's entries begin with: the settle checks an aside folder against a backup made under the course's own name.</param>
    internal static BackupCheck Compare(IEnumerable<string>? zipNames, string courseDirectory, string inTheZipAs, IReadOnlyCollection<string> mayBeMissing)
    {
        var inTheZip = new HashSet<string>(StringComparer.Ordinal);
        foreach (string name in zipNames ?? []) inTheZip.Add(OneForm(name.TrimEnd('/')));
        int files = 0, pages = 0, missing = 0;
        var pending = new Stack<(string Folder, string Relative)>();
        pending.Push((courseDirectory, ""));
        try
        {
            while (pending.Count > 0)
            {
                (string folder, string inside) = pending.Pop();
                foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", ReferenceLock.Unfiltered))
                {
                    string relative = inside + entry.Name;
                    if (entry.Name == ".DS_Store" || relative == ".merged_output" || mayBeMissing.Contains(relative)) continue;
                    if (entry is DirectoryInfo)
                    {
                        pending.Push((entry.FullName, relative + "/"));
                        continue;
                    }
                    files++;
                    if (entry.Extension.Equals(".md", StringComparison.OrdinalIgnoreCase)) pages++;
                    if (zipNames is not null && !inTheZip.Contains(OneForm(inTheZipAs + "/" + relative))) missing++;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new BackupCheck.CouldNotBeRead();
        }
        return missing > 0 ? new BackupCheck.IsMissing(missing) : new BackupCheck.HoldsTheCourse(files, pages);
    }

    /// <summary>A name in NFC; one that is not whole Unicode text as it is.</summary>
    private static string OneForm(string name)
    {
        try { return name.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return name; }
    }

    // ---- Functions: a replace that did not finish ----------------------------------

    /// <summary>The settle with its trail lines, before a working folder's courses are listed, so a course put back is in the list.</summary>
    public static void SettleLeftovers(string coursesDirectory)
    {
        foreach (SweepOutcome outcome in SweepLeftovers(coursesDirectory))
            ActivityTrail.Note(ActivityTrail.Event.UnfinishedReplaceOfAReferenceCoursePutRight, TrailLine(outcome));
    }

    /// <summary>
    /// Settles each <c>.plantoir-replacing-FOLDER</c> (<c>sweepCases</c>): left
    /// alone while somebody is replacing it; renamed BACK when its name is
    /// free; removed, unlocked first, when the name is taken and a backup,
    /// OPENED, holds every file of it; otherwise left alone. A zip is read
    /// only for a leftover, so an ordinary reading opens none.
    /// </summary>
    internal static List<SweepOutcome> SweepLeftovers(string coursesDirectory)
    {
        var outcomes = new List<SweepOutcome>();
        List<string> children;
        try { children = new DirectoryInfo(coursesDirectory).EnumerateDirectories("*", ReferenceLock.Unfiltered).Select(child => child.Name).ToList(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return outcomes; }
        foreach (string name in children)
        {
            if (!name.StartsWith(AsidePrefix, StringComparison.Ordinal) || name.Length == AsidePrefix.Length) continue;
            string folderName = name[AsidePrefix.Length..];
            if (ReferenceStaging.IsClaimedInThisApp(coursesDirectory, folderName)
                || ReferenceStaging.SomeoneIsWorkingOn(coursesDirectory, folderName, ignoringMyself: false)) continue;
            string aside = Path.Combine(coursesDirectory, name);
            string place = Path.Combine(coursesDirectory, folderName);
            if (!Directory.Exists(place) && !File.Exists(place))
            {
                bool wentBack = true;
                try { Directory.Move(aside, place); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { wentBack = false; }
                outcomes.Add(new SweepOutcome(wentBack ? SweepKind.PutBack : SweepKind.CouldNotPutBack, folderName));
                continue;
            }
            if (BackupThatHolds(aside, folderName, coursesDirectory) is not { } backup) continue;
            if (ReferenceStaging.Remove(aside)) outcomes.Add(new SweepOutcome(SweepKind.TidiedAway, folderName, backup));
        }
        return outcomes;
    }

    /// <summary>
    /// The rest of each delete that was cut short, of a folder taken out by a
    /// step that was made; there is nothing to tell (the mac's own). A whole
    /// course can be left, so it runs off the window's thread, after the
    /// courses are listed: nothing in the list waits for it.
    /// </summary>
    public static void FinishTakeOuts(string coursesDirectory)
    {
        List<string> finished;
        try
        {
            finished = new DirectoryInfo(coursesDirectory).EnumerateDirectories("*", ReferenceLock.Unfiltered)
                .Select(child => child.Name).Where(IsAFinishedTakeOut).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        foreach (string name in finished)
        {
            string gone = Path.Combine(coursesDirectory, name);
            UndoSwap.LiftTheLockInside(gone);
            UndoLinks.RemoveFolder(gone);
        }
    }

    /// <summary>Whether a folder is one the swap had finished with: its delete is all that is left (<see cref="UndoSwap.GonePath"/>).</summary>
    private static bool IsAFinishedTakeOut(string name) =>
        name.StartsWith('.') && name.EndsWith("-gone", StringComparison.Ordinal) && name.Contains(UndoSwap.StagedMarker, StringComparison.Ordinal);

    /// <summary>The newest backup of the course that holds every file of the aside folder, by its file name, or null.</summary>
    private static string? BackupThatHolds(string aside, string folderName, string coursesDirectory)
    {
        var backups = new List<BackupItem>();
        try
        {
            foreach (string file in Directory.EnumerateFiles(CourseArchiver.BackupsDirectory(coursesDirectory, folderName)))
            {
                if (BackupItem.From(file, folderName) is { } backup) backups.Add(backup);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        backups.Sort((first, second) => second.BackedUpAt.CompareTo(first.BackedUpAt));
        List<string> mayBeMissing = CourseArchiver.PlantoirAddOnsIn(aside);
        foreach (BackupItem backup in backups)
        {
            if (NamesABackupHolds(backup.FilePath) is { } names && Compare(names, aside, folderName, mayBeMissing) is BackupCheck.HoldsTheCourse)
                return Path.GetFileName(backup.FilePath);
        }
        return null;
    }
}
