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
/// this is W11's (held on u7-13 and u7-14); nothing here is offered or said.</para>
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
    internal const string UndoButtonWords = "Close Obsidian and Undo";
    internal const string RedoButtonWords = "Close Obsidian and Redo";

    // ---- Functions -----------------------------------------------------------------

    // Tests first: stubs.
    internal static string QuestionText(Question question, int openVaultCount) => "";
    internal static string TitleText(string course) => "";
    internal static string ButtonText(Direction direction) => "";
    internal static Request? Answer(UndoStep step, Direction direction, string root, IReadOnlyList<string> openVaultPaths) => null;
    internal static Request? AnswerForTheNamedStep(UndoJournal journal, long namedSeq, Direction direction,
                                                   IReadOnlyList<string> openVaultPaths, Func<UndoStep, string?>? rootOf = null) => null;
    internal static bool IsStillTheNamedStep(UndoJournal journal, long namedSeq, Direction direction) => false;
    internal static Task<Held<T>> ClosingObsidianAsync<T>(Request request, ObsidianCalls calls, Func<bool> stillTheNamedStep,
                                                         Func<Task<T>> act, Func<T, bool> worked) =>
        Task.FromResult(new Held<T>(HeldKind.ActRan, default));
}
