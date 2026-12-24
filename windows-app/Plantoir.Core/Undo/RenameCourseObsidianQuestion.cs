using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// Rename Course asks before it moves a course open in Obsidian, and only
/// then (#1166, ruling 211.16; <c>contracts/course-management.json</c> →
/// <c>renamingWhileOpenInObsidian</c>; the mac's
/// <c>WorkspaceModel.renameClosingObsidian</c>). Until #1166 it asked whenever
/// Obsidian was running at all. The course counts as open when its folder is
/// an open vault or holds one (<see cref="UndoObsidianHold.WouldBeStranded"/>).
/// On yes Obsidian is quit, the course renamed, and every vault opened again.
/// The open vaults are handed in, never read here, and Obsidian is reached
/// only through the calls given.
/// </summary>
public static class RenameCourseObsidianQuestion
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>How the question and its rename ended.</summary>
    public enum Ended
    {
        /// <summary>The teacher chose Cancel: nothing quit, nothing renamed.</summary>
        Cancelled,

        /// <summary>The window's working folder changed under the question: nothing quit, nothing renamed.</summary>
        FolderChanged,

        /// <summary>Obsidian was still running after the wait: nothing renamed.</summary>
        ObsidianDidNotClose,

        /// <summary>Obsidian closed and the rename was gone on to.</summary>
        WentOn,
    }

    /// <summary>The go-ahead's words (<c>wording.goAhead</c>).</summary>
    public const string ButtonText = "Close Obsidian and Rename";

    /// <summary>The did-not-close title (<c>undo.wording.renameCourseObsidianDidNotCloseTitle</c>).</summary>
    public static string DidNotCloseTitle => UndoObsidianHold.DidNotCloseTitle;

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Whether renaming the course in this folder asks first.</summary>
    public static bool Asks(string courseFolder, IReadOnlyList<string> openVaultPaths) =>
        UndoObsidianHold.WouldBeStranded(courseFolder, openVaultPaths);

    /// <summary>The question's title (<c>wording.title</c>).</summary>
    public static string TitleText(string course) => CourseRenamer.ObsidianHoldTitle(course);

    /// <summary>The question's words (<c>wording.message</c>, or <c>messageForSeveralVaults</c> with more than one vault open).</summary>
    public static string QuestionText(int openVaultCount) => CourseRenamer.ObsidianQuestion(openVaultCount);

    /// <summary>What is said when Obsidian did not close, and nothing was renamed.</summary>
    public static string DidNotCloseText(string course) =>
        $"{course} was not renamed, because Obsidian is still open. Close Obsidian, then rename the course again.";

    /// <summary>
    /// Ask, then on yes quit Obsidian and wait, and only once it has gone
    /// rename the course. A rename that worked tells Obsidian's list the new
    /// place (<paramref name="register"/>) and opens every vault again, the
    /// course's own last and at that place; one that did nothing
    /// (<paramref name="rename"/> answers false) or threw opens them again
    /// where they were, and what it threw reaches the caller.
    /// </summary>
    /// <param name="stillHere">Whether the window still shows the working folder the question was asked in: judged after the yes, before Obsidian is quit.</param>
    public static async Task<Ended> AskThenRenameAsync(string courseFolder, string renamedFolder, IReadOnlyList<string> openVaultPaths,
                                                       Func<Task<bool>> ask, Func<Task> quit, Func<bool> stillRunning,
                                                       Action<string> register, Func<IReadOnlyList<string>, Task> reopen,
                                                       Func<bool> stillHere, Func<Task<bool>> rename)
    {
        if (!await ask()) return Ended.Cancelled;
        // The forward rename's question is Redo Rename Course's own, word for word.
        var request = new UndoObsidianHold.Request(0, UndoObsidianHold.Question.RedoRenameCourse, courseFolder, renamedFolder, openVaultPaths);
        var calls = new UndoObsidianHold.ObsidianCalls(quit, stillRunning, (_, renamedTo) => register(renamedTo), reopen);
        UndoObsidianHold.Held<bool> held = await UndoObsidianHold.ClosingObsidianAsync(
            request, calls, () => Task.FromResult(stillHere()), rename, worked => worked);
        return held.Kind switch
        {
            UndoObsidianHold.HeldKind.NotTheNamedStep => Ended.FolderChanged,
            UndoObsidianHold.HeldKind.ObsidianDidNotClose => Ended.ObsidianDidNotClose,
            _ => Ended.WentOn,
        };
    }
}
