using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>What stopped a rename of a course or a club: the contract's <c>cause</c> (<c>locked</c> is the mac's alone).</summary>
public enum CourseRenameCause
{
    /// <summary>Another change is still being made: to the course, or one no course can be named for.</summary>
    AnotherChange,
    /// <summary>The disk is full, at the folder or at the Undo list.</summary>
    DiskFull,
    /// <summary>Another program has the course's folder, or something in it, open.</summary>
    InUse,
    /// <summary>Everything else that stops the step.</summary>
    AnyOther,
}

/// <summary>
/// A course or a club that could not be renamed, with nothing changed,
/// because another change is still being made or because its folder itself
/// could not be renamed (rulings 227.6 and 227.7, #1031; the mac's
/// <c>CourseRenameStopped</c>). In the contract as
/// <c>course-management.json</c> → <c>renameCourseThatStopped</c>: the title is
/// <see cref="CourseRenamer.CouldNotRenameTitle"/>, and Try Again renames with
/// the name already typed. Never the system's own message, and never a word
/// for what the course is.
/// </summary>
public sealed class CourseRenameStopped : Exception
{
    // ---- The contract's words --------------------------------------------------------

    /// <summary><c>wording.inUse.windows</c>.</summary>
    public const string InUse =
        "“{FOLDER}”, or something in it, is open in another program. Close it there, or wait a moment if OneDrive is copying it. Then choose Try Again.";
    public const string TryAgainButton = "Try Again";
    public const string CancelButton = "Cancel";

    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The course's code as the sidebar still shows it.</summary>
    public string Course { get; }

    public CourseRenameCause Cause { get; }

    /// <summary>Each paragraph under the title.</summary>
    public IReadOnlyList<string> Paragraphs { get; }

    // ---- Computed properties ---------------------------------------------------------

    public string Title => CourseRenamer.CouldNotRenameTitle(Course);

    // ---- Initializer -----------------------------------------------------------------

    /// <param name="folder">The course's own folder, by the name it still has.</param>
    /// <param name="listIsBusy">For another change: the course it is to cannot be told.</param>
    /// <param name="error">What the system said, kept for a debugger and never shown.</param>
    public CourseRenameStopped(string course, string folder, CourseRenameCause cause, bool listIsBusy = false, Exception? error = null)
        : this(course, cause, ParagraphsFor(course, folder, cause, listIsBusy), error)
    {
    }

    private CourseRenameStopped(string course, CourseRenameCause cause, IReadOnlyList<string> paragraphs, Exception? error)
        : base(string.Join("\n\n", paragraphs), error)
    {
        Course = course;
        Cause = cause;
        Paragraphs = paragraphs;
    }

    // ---- Functions -------------------------------------------------------------------

    /// <summary>What to say of the step that <paramref name="error"/> stopped, for the course whose folder is still at <paramref name="folder"/>.</summary>
    internal static CourseRenameStopped For(Exception error, string course, string folder) =>
        new(course, Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), CauseOf(error, folder),
            listIsBusy: error is UndoStepAnotherChangeException { ListIsBusy: true }, error);

    /// <summary>Told by the error's type and the system's code in it, and by the folder as it now is; never by the error's words (<c>whichIsSaid</c>).</summary>
    internal static CourseRenameCause CauseOf(Exception error, string folder)
    {
        if (error is UndoStepAnotherChangeException) return CourseRenameCause.AnotherChange;
        // Most often met at the Undo list, which is written before the folder moves.
        if (ReferenceImport.TheDiskIsFull(error)) return CourseRenameCause.DiskFull;
        if (error is UndoStepRefusedException refused && IsHeldByAnotherProgram(refused.Refusal, folder)) return CourseRenameCause.InUse;
        return CourseRenameCause.AnyOther;
    }

    /// <summary>
    /// Windows gives "access denied" both for want of permission and for a
    /// folder with an open file or an open folder in it, and a file held
    /// closed to readers only stops the folder's listing: without its own "in
    /// use", the folder is in use only when something in it is found open now.
    /// </summary>
    private static bool IsHeldByAnotherProgram(UndoRefusal refusal, string folder)
    {
        if (refusal.Kind is not (UndoRefusalKind.FileIsInUse or UndoRefusalKind.CannotTellNow)) return false;
        return refusal.SharingViolation
               || ReferenceReplacer.OpenFilesIn(folder).Count > 0
               || ReferenceReplacer.AFolderIsOpenIn(folder);
    }

    private static IReadOnlyList<string> ParagraphsFor(string course, string folder, CourseRenameCause cause, bool listIsBusy) => cause switch
    {
        CourseRenameCause.AnotherChange => [RefusedForAnotherChange.RenameCourse(course, listIsBusy), RefusedForAnotherChange.WaitAMoment],
        CourseRenameCause.DiskFull => [SaveThatStopped.TheDiskIsFull],
        CourseRenameCause.InUse => [InUse.Replace("{FOLDER}", folder, StringComparison.Ordinal)],
        CourseRenameCause.AnyOther => [BackupStopped.AnyOther],
        _ => throw new UnreachableException(),
    };
}
