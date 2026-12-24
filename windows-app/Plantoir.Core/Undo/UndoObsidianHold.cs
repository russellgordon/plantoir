using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// Whether an Undo or a Redo needs Obsidian closed first (#899 Win-35, the
/// Windows copy of the mac's U4d-6b, <c>UndoObsidianHold.swift</c>). Russell's
/// rulings of 2026-12-12: an Undo that moves a course's folder, or takes it
/// away, while Obsidian has the course open asks first, and Plantoir never
/// closes Obsidian without asking (#1003, the mac's #995).
///
/// <para>The rule: an op of the step moves a course's own folder (a
/// <c>move</c> whose <c>from</c> or <c>to</c> is <c>courses/&lt;name&gt;</c>,
/// <see cref="UndoListingRules.ForPlace"/>) or, for an Undo only, takes one
/// out (a <c>createTree</c> at <c>courses/&lt;name&gt;</c>), AND an open vault
/// is that folder or sits under it. The first op that asks gives the answer.
/// The open vaults are handed in, never read here, and nothing is written.</para>
///
/// <para>The menu names one step ("Undo Rename Course"); the question is only
/// ever about THAT step (the u7-14c review's MEDIUM 1 on the mac):
/// <see cref="AnswerForTheNamedStep"/> asks nothing when the newest step is no
/// longer the one named, and <see cref="ClosingObsidianAsync{T}"/> judges once
/// more after the yes, before Obsidian is quit. The Edit menu wiring that calls
/// this is E1e's (<c>EditUndoMenu.Choose</c>); what it says when it moves nothing is
/// E3's (<c>EditUndoWording</c>, <see cref="DidNotCloseText"/>).</para>
/// </summary>
internal static class UndoObsidianHold
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Which way the step is about to be taken.</summary>
    internal enum Direction { Undo, Redo }

    /// <summary>Which question is asked: one per action that moves or lands a whole course, by direction.</summary>
    internal enum Question
    {
        UndoRenameCourse,
        RedoRenameCourse,
        UndoNewCourse,
        UndoInstallExampleCourse,
        UndoImportForReference,
        UndoKeepACopyForReference,

        /// <summary>Undo Restore from Archive: the restored course's folder is taken away (Round 41 number 2).</summary>
        UndoRestoreFromArchive,

        /// <summary>Undo Restore from Backup of a course that was no longer there: its folder is taken away (Round 42 number 14).</summary>
        UndoRestoreFromBackup,

        /// <summary>Remove Course itself, from the sidebar or the menu bar (#1092): asked in place of its own question.</summary>
        RemoveCourse,

        /// <summary>Edit ▸ Redo Remove Course (#1092): the course's folder taken out again.</summary>
        RedoRemoveCourse,
    }

    /// <summary>
    /// What the question and the sequence need: the step it is about, the
    /// question, the course folder's place now and where it ends up (null when
    /// the folder is taken out), and every vault open when the check was asked.
    /// </summary>
    internal sealed record Request(long Seq, Question Question, string From, string? MovedTo, IReadOnlyList<string> OpenVaultPaths)
    {
        /// <summary>The course's folder name now, for the question's title.</summary>
        internal string CourseFolderName => Path.GetFileName(From.TrimEnd('\\', '/'));

        /// <summary>The folder is taken out: no vault opens on it again.</summary>
        internal bool TakenOut => MovedTo is null;
    }

    /// <summary>The Obsidian calls the sequence makes: the rename's own on Windows (quit and wait, still running, register the new place, reopen).</summary>
    internal sealed record ObsidianCalls(
        Func<Task> Quit,
        Func<bool> StillRunning,
        Action<string, string> Repoint,
        Func<IReadOnlyList<string>, Task> Reopen);

    /// <summary>How the sequence ended.</summary>
    internal enum HeldKind
    {
        /// <summary>The newest step is no longer the one named: Obsidian was not quit and nothing was done.</summary>
        NotTheNamedStep,

        /// <summary>Obsidian was still running after the wait: the step was not taken and nothing was written under it.</summary>
        ObsidianDidNotClose,

        /// <summary>Obsidian closed and the act ran; its own outcome is carried as it was.</summary>
        ActRan,
    }

    /// <summary>The sequence's end, with the act's own outcome when it ran.</summary>
    internal sealed record Held<T>(HeldKind Kind, T? ActOutcome);

    // ---- Words (contracts/shared-rules.json -> undo.wording, Russell's round 13, letter for letter) ----

    internal const string UndoRenameCourseWords =
        "Undo Rename Course moves this course’s folder back to its old name, and the course is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that are no longer there, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string UndoNewCourseWords =
        "Undo New Course removes this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string UndoInstallExampleCourseWords =
        "Undo Install Example Course removes the example course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string UndoImportForReferenceWords =
        "Undo Import for Reference removes the imported course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string UndoKeepACopyForReferenceWords =
        "Undo Keep a Copy for Reference removes the copy’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string UndoRestoreFromArchiveWords =
        "Undo Restore from Archive removes this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string UndoRestoreFromBackupWords =
        "Undo Restore from Backup removes this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string RemoveCourseWords =
        "Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string RemoveCourseWithScheduledDeploysWords =
        "Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed.\n\n{scheduledDeploys}\n\nProceed, closing Obsidian for you?";
    internal const string RedoRemoveCourseWords =
        "Redo Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed. Proceed, closing Obsidian for you?";
    internal const string RedoRemoveCourseWithScheduledDeploysWords =
        "Redo Remove Course takes away this course’s folder, which is currently open in Obsidian.\n\nTo ensure that Obsidian does not show you files that have been removed by Plantoir, Obsidian should be closed.\n\n{scheduledDeploys}\n\nProceed, closing Obsidian for you?";
    internal const string RemoveCourseButtonWords = "Close Obsidian and Remove";
    internal const string UndoButtonWords = "Close Obsidian and Undo";
    internal const string RedoButtonWords = "Close Obsidian and Redo";

    // ---- Functions -----------------------------------------------------------------

    /// <summary>The question's words; Redo Rename Course asks the forward rename's own question.</summary>
    internal static string QuestionText(Question question, int openVaultCount)
    {
        switch (question)
        {
            case Question.UndoRenameCourse: return UndoRenameCourseWords;
            case Question.RedoRenameCourse: return CourseRenamer.ObsidianQuestion(openVaultCount);
            case Question.UndoNewCourse: return UndoNewCourseWords;
            case Question.UndoInstallExampleCourse: return UndoInstallExampleCourseWords;
            case Question.UndoImportForReference: return UndoImportForReferenceWords;
            case Question.UndoRestoreFromArchive: return UndoRestoreFromArchiveWords;
            case Question.UndoRestoreFromBackup: return UndoRestoreFromBackupWords;
            case Question.RemoveCourse: return RemoveCourseWords;
            // Redo Remove Course's plain words; with a deploy set for later, QuestionText(Request) says it (batch 5).
            case Question.RedoRemoveCourse: return RedoRemoveCourseWords;
            default: return UndoKeepACopyForReferenceWords;
        }
    }

    /// <summary>
    /// The question as it is asked now. Redo Remove Course says the course's
    /// deploys set for later in this working folder (#1092 eve batch 5, Round
    /// 39 number 3), read at the Redo, never from the step: Undo set a deploy
    /// again only while its moment was ahead. The condition and the sentence
    /// are Remove Course's own (<see cref="Plantoir.Core.Assist.ScheduledDeployRemoval"/>);
    /// the course is its folder's name, the working folder the folder's grandparent.
    /// </summary>
    internal static string QuestionText(Request request)
    {
        if (request.Question == Question.RedoRemoveCourse)
        {
            string course = request.CourseFolderName;
            string? workingFolder = Path.GetDirectoryName(Path.GetDirectoryName(request.From.TrimEnd('\\', '/')));
            if (!string.IsNullOrEmpty(workingFolder))
            {
                IReadOnlyList<int> scheduled = Plantoir.Core.Assist.ScheduledDeployRemoval.ScheduledSections(workingFolder, course);
                if (scheduled.Count > 0)
                    return RedoRemoveCourseWithScheduledDeploysWords.Replace("{scheduledDeploys}",
                        Plantoir.Core.Assist.ScheduledDeployRemoval.ConfirmationCourseRemoved(course, scheduled));
            }
        }
        return QuestionText(request.Question, request.OpenVaultPaths.Count);
    }

    /// <summary>The question's title: the rename's own (<c>undoObsidianHoldTitle</c>).</summary>
    internal static string TitleText(string course) => CourseRenamer.ObsidianHoldTitle(course);

    /// <summary>The title when Obsidian was still running after the wait (Round 28 number 4; <c>undo.wording.renameCourseObsidianDidNotCloseTitle</c>).</summary>
    internal static string DidNotCloseTitle => "Obsidian didn’t close.";

    /// <summary>
    /// What is said when Obsidian was still running after the wait
    /// (<see cref="HeldKind.ObsidianDidNotClose"/>): for Undo or Redo of Rename
    /// Course the ruled sentence (Round 28 number 4); for the steps that take a
    /// course's folder away, the same sentence with the action's own name, each
    /// a row of <c>undo.wording</c> (<c>undo…ObsidianDidNotClose</c>,
    /// <c>redoRemoveCourseObsidianDidNotClose</c>).
    /// </summary>
    internal static string DidNotCloseText(Question question)
    {
        switch (question)
        {
            case Question.UndoRenameCourse:
                return "Plantoir did not undo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.";
            case Question.RedoRenameCourse:
                return "Plantoir did not redo Rename Course, because Obsidian is still open. Close Obsidian, then choose Edit > Redo again.";
            case Question.RemoveCourse:
                return "Plantoir did not remove this course, because Obsidian is still open. Close Obsidian, then choose Remove Course again.";
            case Question.RedoRemoveCourse:
                return "Plantoir did not redo Remove Course, because Obsidian is still open. Close Obsidian, then choose Edit > Redo again.";
            default:
                return "Plantoir did not undo " + ActionName(question) + ", because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.";
        }
    }

    /// <summary>The action a question is about, as its item names it (the mac's <c>actionName(of:)</c>).</summary>
    internal static string ActionName(Question question)
    {
        switch (question)
        {
            case Question.UndoRenameCourse:
            case Question.RedoRenameCourse:
                return "Rename Course";
            case Question.RemoveCourse:
            case Question.RedoRemoveCourse:
                return "Remove Course";
            case Question.UndoNewCourse:
                return "New Course";
            case Question.UndoInstallExampleCourse:
                return "Install Example Course";
            case Question.UndoImportForReference:
                return "Import for Reference";
            case Question.UndoRestoreFromArchive:
                return "Restore from Archive";
            case Question.UndoRestoreFromBackup:
                return "Restore from Backup";
            default:
                return "Keep a Copy for Reference";
        }
    }

    /// <summary>The go-ahead's words, by direction.</summary>
    internal static string ButtonText(Direction direction) => direction == Direction.Undo ? UndoButtonWords : RedoButtonWords;

    /// <summary>
    /// The answer for one step taken in one direction, given the working
    /// folder it was made in and the vaults open now; null asks nothing.
    /// </summary>
    internal static Request? Answer(UndoStep step, Direction direction, string root, IReadOnlyList<string> openVaultPaths)
    {
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind == UndoOp.Move && op.From is { } opFrom && op.To is { } opTo)
            {
                if (!IsACourseFolder(opFrom) && !IsACourseFolder(opTo)) continue;
                // An Undo moves the folder from the op's `to` back to its
                // `from`; a Redo moves it again, as the step did.
                string placeNow = direction == Direction.Undo ? opTo : opFrom;
                string placeAfter = direction == Direction.Undo ? opFrom : opTo;
                string pathNow = UndoDoor.FullPath(root, placeNow);
                if (!WouldBeStranded(pathNow, openVaultPaths)) continue;
                Question question = direction == Direction.Undo ? Question.UndoRenameCourse : Question.RedoRenameCourse;
                return new Request(step.Seq, question, pathNow, UndoDoor.FullPath(root, placeAfter), openVaultPaths);
            }
            // A made course folder is taken out only by an Undo; a Redo puts
            // it back, and nothing can be open on a folder that is not there.
            if (op.Kind == UndoOp.CreateTree && direction == Direction.Undo && op.Path is { } path)
            {
                if (!IsACourseFolder(path)) continue;
                string pathNow = UndoDoor.FullPath(root, path);
                if (!WouldBeStranded(pathNow, openVaultPaths)) continue;
                return new Request(step.Seq, QuestionForTakingOut(step), pathNow, null, openVaultPaths);
            }
            // Remove Course's folder is taken out again only by a Redo (#1092);
            // its Undo puts the folder back, and asks nothing.
            if (op.Kind == UndoOp.RemoveTree && direction == Direction.Redo && step.ActionKey == "removeCourse" && op.Path is { } removed)
            {
                if (!IsACourseFolder(removed)) continue;
                string pathNow = UndoDoor.FullPath(root, removed);
                if (!WouldBeStranded(pathNow, openVaultPaths)) continue;
                return new Request(step.Seq, Question.RedoRemoveCourse, pathNow, null, openVaultPaths);
            }
        }
        return null;
    }

    /// <summary>
    /// The answer for the step the menu named (<paramref name="namedSeq"/>),
    /// given from the start: nothing is asked when Undo (or Redo) would now
    /// take another step, none, or its working folder cannot be reached.
    /// </summary>
    /// <param name="rootOf">The working folder a step's paths are under, or null when it cannot be reached; by default the door's own (<see cref="UndoRecovery.RootOf"/>).</param>
    internal static Request? AnswerForTheNamedStep(UndoJournal journal, long namedSeq, Direction direction,
                                                   IReadOnlyList<string> openVaultPaths, Func<UndoStep, string?>? rootOf = null)
    {
        UndoStep? step = NewestStep(journal, direction);
        if (step is null || step.Seq != namedSeq) return null;
        string? root = rootOf is null ? UndoRecovery.RootOf(step, journal) : rootOf(step);
        if (string.IsNullOrEmpty(root)) return null;
        return Answer(step, direction, root, openVaultPaths);
    }

    /// <summary>Whether Undo (or Redo) would still take the step the question was about: judged again after the yes.</summary>
    internal static bool IsStillTheNamedStep(UndoJournal journal, long namedSeq, Direction direction) =>
        NewestStep(journal, direction) is { } step && step.Seq == namedSeq;

    /// <summary>The step Undo (or Redo) would take next, or null; the list read without its lock.</summary>
    internal static UndoStep? NewestStep(UndoJournal journal, Direction direction)
    {
        try
        {
            UndoOffered offered = journal.Offer(journal.Read());
            UndoAnswer side = direction == Direction.Undo ? offered.Undo : offered.Redo;
            if (side.Kind != UndoAnswerKind.Step) return null;
            return side.Step!.Step;
        }
        catch (Exception error) when (error is UndoJournalException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether moving <paramref name="folderPath"/> leaves an open vault
    /// showing files that are no longer there: a vault that is the folder or
    /// sits under it. Compared as Windows compares Obsidian's paths
    /// (<see cref="ObsidianFigureAddOnsOffer.SamePath"/>: either separator, any
    /// case, whole folder names). A vault holding the whole <c>courses</c>
    /// folder is not stranded.
    /// </summary>
    internal static bool WouldBeStranded(string folderPath, IReadOnlyList<string> openVaultPaths)
    {
        foreach (string vault in openVaultPaths)
        {
            if (IsTheFolderOrUnderIt(vault, folderPath)) return true;
        }
        return false;
    }

    /// <summary>
    /// The sequence, the rename's: judge once more that the step is still the
    /// one named (nothing quit if not), quit Obsidian and wait, stop if it is
    /// still running, run the act, repoint the registry only when the act
    /// worked and the folder moved, then reopen every vault
    /// (<see cref="VaultsToReopen"/>). The act's outcome reaches the caller as
    /// it was, never silenced; an act that throws reopens every vault where it
    /// was, then rethrows.
    /// </summary>
    internal static async Task<Held<T>> ClosingObsidianAsync<T>(Request request, ObsidianCalls calls, Func<Task<bool>> stillTheNamedStep,
                                                               Func<Task<T>> act, Func<T, bool> worked)
    {
        if (!await stillTheNamedStep()) return new Held<T>(HeldKind.NotTheNamedStep, default);
        await calls.Quit();
        // Obsidian did not close (a question of its own on screen): nothing is
        // moved or written under it, as the rename refuses today.
        if (calls.StillRunning()) return new Held<T>(HeldKind.ObsidianDidNotClose, default);
        T outcome;
        try
        {
            outcome = await act();
        }
        catch
        {
            // The act threw (a wrapper let an error out): Obsidian is not left
            // closed with the teacher's vaults gone; every vault reopens where it
            // was, then the error reaches the caller (Win-35 review LOW 1).
            IReadOnlyList<string> everyVault = VaultsToReopen(request, false);
            if (everyVault.Count > 0) await calls.Reopen(everyVault);
            throw;
        }
        bool actWorked = worked(outcome);
        if (actWorked && request.MovedTo is { } movedTo) calls.Repoint(request.From, movedTo);
        IReadOnlyList<string> reopen = VaultsToReopen(request, actWorked);
        if (reopen.Count > 0) await calls.Reopen(reopen);
        return new Held<T>(HeldKind.ActRan, outcome);
    }

    /// <summary>
    /// The vaults opened again: those outside the folder first, in the order
    /// given, then the folder's own at their new paths. An act that failed
    /// reopens every vault where it was; a folder taken out leaves its own out.
    /// </summary>
    internal static IReadOnlyList<string> VaultsToReopen(Request request, bool actWorked)
    {
        var reopen = new List<string>();
        if (!actWorked)
        {
            foreach (string vault in request.OpenVaultPaths) reopen.Add(vault);
            return reopen;
        }
        var theFolders = new List<string>();
        foreach (string vault in request.OpenVaultPaths)
        {
            if (IsTheFolderOrUnderIt(vault, request.From)) theFolders.Add(vault);
            else reopen.Add(vault);
        }
        if (request.MovedTo is not { } movedTo) return reopen;
        foreach (string vault in theFolders)
        {
            string inside = Normal(vault).Substring(Normal(request.From).Length);
            reopen.Add(Normal(movedTo) + inside);
        }
        return reopen;
    }

    /// <summary>Whether a place inside the working folder is a course's own folder (<c>courses/&lt;name&gt;</c>), by the listing rule's own test.</summary>
    private static bool IsACourseFolder(string relativePath) =>
        UndoListingRules.ForPlace(relativePath) == UndoListingRule.CourseFolder;

    /// <summary>The question for an Undo that takes a course's folder out, by the action that made it.</summary>
    private static Question QuestionForTakingOut(UndoStep step)
    {
        switch (step.ActionKey)
        {
            case "installExampleCourse": return Question.UndoInstallExampleCourse;
            case "importForReference": return Question.UndoImportForReference;
            case "keepACopyForReference": return Question.UndoKeepACopyForReference;
            case "restoreFromArchive": return Question.UndoRestoreFromArchive;
            case "restoreFromBackup": return Question.UndoRestoreFromBackup;
            default: return Question.UndoNewCourse;
        }
    }

    private static bool IsTheFolderOrUnderIt(string path, string folder)
    {
        string place = Normal(path);
        string whole = Normal(folder);
        if (string.Equals(place, whole, StringComparison.OrdinalIgnoreCase)) return true;
        return place.StartsWith(whole + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static string Normal(string path) => path.Replace('/', '\\').TrimEnd('\\');
}
