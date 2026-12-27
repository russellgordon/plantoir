using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// The activity trail's lines for a whole-course restore (#873-7b, the mac's
/// #909 <c>WholeCourseRestore</c> "the trail"): one function writes
/// <c>course restore left as it was</c>, with why as a fixed phrase and when a
/// refusal was asked; a restore that worked and kept files writes
/// <c>course restore kept files</c>. Never a size, a page, a list of names, or
/// an internal folder where nothing is kept (Russell, 2026-12-07).
/// </summary>
public static class WholeCourseRestoreTrail
{
    // MARK: - Stored properties

    /// <summary>Why a whole-course restore did not go ahead (the mac's <c>DidNotGoAhead</c>); <see cref="Phrase(DidNotGoAhead)"/> says it.</summary>
    public enum DidNotGoAhead
    {
        FolderRename, Busy, OutsideSession, AnotherRestore, EarlierRestore, BuildingElsewhere,
        NotEnoughSpace, RanOutOfSpace, Unreadable, MediaNotPutBack, AMoveFailed, LockedAtTheTop, CourseFolderLocked, OtherProblem,
        UnitWordRename, FolderInTheWay, AnotherChange,
    }

    /// <summary>When a refusal was asked (the mac's <c>AskedWhen</c>); <see cref="Phrase(AskedWhen)"/> says it.</summary>
    public enum AskedWhen { BeforeTheArchive, AfterTheArchive, BeforeTheSwap, WhenItBegan }

    /// <summary>The key in an exception's <c>Data</c> that says what the trail already knows of it (873-7b).</summary>
    public const string Kind = "Plantoir.WholeCourseRestoreTrail";

    /// <summary>A refusal: its line was written where it was asked, never again by the engine's catch.</summary>
    public const string Refusal = "refusal";

    /// <summary>The unpack's unreadable archive: <c>the backup could not be read</c>.</summary>
    public const string Unreadable = "unreadable";

    // MARK: - Functions

    /// <summary>The mac's <c>DidNotGoAhead</c> phrases, word for word.</summary>
    public static string Phrase(DidNotGoAhead kind) => kind switch
    {
        DidNotGoAhead.FolderRename => "refused: a folder of the course is being renamed",
        DidNotGoAhead.UnitWordRename => "refused: the course's Unit word is being renamed",
        DidNotGoAhead.Busy => "refused: the course is previewing or deploying here",
        DidNotGoAhead.OutsideSession => "refused: an outside assistant's session holds the course",
        DidNotGoAhead.AnotherRestore => "refused: another restore of the course has not finished",
        DidNotGoAhead.EarlierRestore => "refused: an earlier restore of the course on this computer did not finish",
        DidNotGoAhead.BuildingElsewhere => "refused: another program is building the course",
        DidNotGoAhead.FolderInTheWay => "refused: a folder with the course's name is there, and it is not a listed course",
        DidNotGoAhead.NotEnoughSpace => "not enough free space on its disk",
        DidNotGoAhead.RanOutOfSpace => "the disk filled while the backup was being opened",
        DidNotGoAhead.Unreadable => "the backup could not be read",
        DidNotGoAhead.MediaNotPutBack => "the backup's pictures could not be put back",
        DidNotGoAhead.AMoveFailed => "a file could not be moved, and every file went back",
        DidNotGoAhead.LockedAtTheTop => "an item at the top of the course is locked or cannot be changed",
        DidNotGoAhead.CourseFolderLocked => "the course folder is locked or cannot be changed",
        _ => "it could not finish",
    };

    /// <summary>The mac's <c>AskedWhen</c> phrases, word for word.</summary>
    public static string Phrase(AskedWhen asked) => asked switch
    {
        AskedWhen.BeforeTheArchive => "before the archive",
        AskedWhen.AfterTheArchive => "after the archive",
        AskedWhen.BeforeTheSwap => "once the backup was opened, before anything moved",
        _ => "when the restore began, before the backup was opened",
    };

    /// <summary>The trail's kind for a refusal (the mac's <c>DidNotGoAhead.refused</c>).</summary>
    public static DidNotGoAhead Refused(CourseRestorer.WholeCourseRefusal refusal) => refusal switch
    {
        CourseRestorer.WholeCourseRefusal.FolderRenameUnderWay => DidNotGoAhead.FolderRename,
        CourseRestorer.WholeCourseRefusal.UnitWordRenameUnderWay => DidNotGoAhead.UnitWordRename,
        CourseRestorer.WholeCourseRefusal.AnotherChangeUnderWay => DidNotGoAhead.AnotherChange,
        CourseRestorer.WholeCourseRefusal.Busy => DidNotGoAhead.Busy,
        CourseRestorer.WholeCourseRefusal.ClaudeIsRevisingTheCourseRestore => DidNotGoAhead.OutsideSession,
        CourseRestorer.WholeCourseRefusal.AnotherRestoreUnderWay => DidNotGoAhead.AnotherRestore,
        CourseRestorer.WholeCourseRefusal.AnEarlierRestoreDidNotFinish => DidNotGoAhead.EarlierRestore,
        _ => DidNotGoAhead.BuildingElsewhere,
    };

    /// <summary>
    /// THE one writer of <c>course restore left as it was</c> (the mac's
    /// <c>noteDidNotGoAhead</c>): which course, which backup, why, the item's
    /// name for a lock at the top, when a refusal was asked, and where
    /// newcomers were kept. A stop part way writes its own line instead, and
    /// another change to the course (#1070) is the contract's whole line,
    /// <c>restoreCourseTrailLine</c>, with no phrase.
    /// </summary>
    public static void NoteDidNotGoAhead(DidNotGoAhead kind, string courseCode, string backupFileName,
        string? detail = null, AskedWhen? asked = null, string? newcomersKeptAt = null)
    {
        if (kind == DidNotGoAhead.AnotherChange)
        {
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                Plantoir.Core.Undo.RefusedForAnotherChange.RestoreCourseTrailLine(courseCode, listIsBusy: false), courseCode, 0);
            return;
        }
        ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
            ActivityTrail.CourseRestoreLeftAsItWasLine(backupFileName, Phrase(kind), detail,
                asked is { } when ? Phrase(when) : null, newcomersKeptAt),
            courseCode, 0);
    }

    /// <summary>
    /// The line for what the engine reported (the mac's
    /// <c>noteLeftAsItWas(_ failure:)</c>): left as it was by its kind, or
    /// <c>course restore stopped part way</c> for a stop, never both.
    /// </summary>
    public static void NoteTheEngineFailure(RestoreSwap.Failure failure, string courseCode, string backupFileName)
    {
        switch (failure)
        {
            case RestoreSwap.Failure.AnotherChangeIsUnderWay:
                // Round 15 ruling 3: in place of the untrue "a file could not be moved".
                ActivityTrail.Note(ActivityTrail.Event.CourseRestoreLeftAsItWas,
                    Plantoir.Core.Undo.RefusedForAnotherChange.RestoreCourseTrailLine(courseCode, listIsBusy: true), courseCode, 0);
                return;
            case RestoreSwap.Failure.Unreadable:
                NoteDidNotGoAhead(DidNotGoAhead.Unreadable, courseCode, backupFileName);
                return;
            case RestoreSwap.Failure.NoSpace:
                NoteDidNotGoAhead(DidNotGoAhead.RanOutOfSpace, courseCode, backupFileName);
                return;
            case RestoreSwap.Failure.LeftAsItWas left when left.CourseFolderRefuses:
                NoteDidNotGoAhead(DidNotGoAhead.CourseFolderLocked, courseCode, backupFileName);
                return;
            // A lock or a program holding it open (Windows' InUse): the item's name, as the mac names a locked one.
            case RestoreSwap.Failure.LeftAsItWas left when left.RefusedItem is { } item:
                NoteDidNotGoAhead(DidNotGoAhead.LockedAtTheTop, courseCode, backupFileName, detail: item);
                return;
            // Nothing moved: the mac throws such an error raw and notes otherProblem (review 3a LOW 1).
            case RestoreSwap.Failure.LeftAsItWas { BeforeAnythingMoved: true }:
                NoteDidNotGoAhead(DidNotGoAhead.OtherProblem, courseCode, backupFileName);
                return;
            case RestoreSwap.Failure.LeftAsItWas left:
                NoteDidNotGoAhead(DidNotGoAhead.AMoveFailed, courseCode, backupFileName, newcomersKeptAt: left.NewcomersKeptAt);
                return;
            case RestoreSwap.Failure.StoppedPartWay stopped:
                ActivityTrail.Note(ActivityTrail.Event.CourseRestoreStoppedPartWay,
                    ActivityTrail.CourseRestoreStoppedPartWayLine(stopped.KeptAt), courseCode, 0);
                return;
            case RestoreSwap.Failure.AnotherRestoreUnderWay:
                NoteDidNotGoAhead(DidNotGoAhead.AnotherRestore, courseCode, backupFileName, asked: AskedWhen.WhenItBegan);
                return;
        }
    }

    /// <summary>The lines for what a restore that worked kept (the mac's <c>noteWhatWasKept</c>): one per kept folder, none when nothing was kept.</summary>
    public static void NoteWhatWasKept(RestoreSwap.Restored restored, string courseCode)
    {
        if (restored.KeptWhatWasReplacedAt is { } replacedAt)
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreKeptFiles,
                ActivityTrail.CourseRestoreKeptFilesLine(replacedAt, ActivityTrail.KeptBecause.NoArchive), courseCode, 0);
        if (restored.KeptWhatTheArchiveMayNotHoldAt is { } notInTheArchiveAt)
            ActivityTrail.Note(ActivityTrail.Event.CourseRestoreKeptFiles,
                ActivityTrail.CourseRestoreKeptFilesLine(notInTheArchiveAt, ActivityTrail.KeptBecause.NotInTheArchive), courseCode, 0);
    }
}
