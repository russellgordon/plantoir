namespace Plantoir.Core.Undo;

/// <summary>
/// Remove Course asks before it takes away a course open in Obsidian (#949
/// E3f, #1092; Round 37 number 10, Round 38 number 2; the mac's Mac B,
/// <c>ScheduledDeployCleanup.swift</c> and <c>SidebarView.swift</c>). The
/// question goes IN PLACE of Remove Course's own, only when the course's
/// folder is open as a vault or holds one (the rename's test,
/// <see cref="UndoObsidianHold.WouldBeStranded"/>); a course not open there is
/// asked nothing new. On yes Obsidian is quit and nothing is written, the
/// archive included, until it has gone; still running, nothing is changed and
/// the trail says so. The open vaults are handed in, never read here, and
/// Obsidian is reached only through the calls given (the rename's own).
/// </summary>
public static class RemoveCourseObsidianQuestion
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>How the question and its removal ended.</summary>
    public enum Ended
    {
        /// <summary>The teacher chose Cancel: nothing quit, nothing written.</summary>
        Cancelled,

        /// <summary>The window's working folder changed under the question: nothing quit, nothing written.</summary>
        FolderChanged,

        /// <summary>Obsidian was still running after the wait: nothing written, the trail line left.</summary>
        ObsidianDidNotClose,

        /// <summary>Obsidian closed and the removal ran.</summary>
        Removed,
    }

    /// <summary>The go-ahead's words (<c>undo.wording.removeCourseObsidianHoldButton</c>).</summary>
    public static string ButtonText => UndoObsidianHold.RemoveCourseButtonWords;

    /// <summary>The did-not-close title (<c>undo.wording.renameCourseObsidianDidNotCloseTitle</c>).</summary>
    public static string DidNotCloseTitle => UndoObsidianHold.DidNotCloseTitle;

    /// <summary>The did-not-close sentence (<c>undo.wording.removeCourseObsidianDidNotClose</c>).</summary>
    public static string DidNotCloseText => UndoObsidianHold.DidNotCloseText(UndoObsidianHold.Question.RemoveCourse);

    // ---- Functions -----------------------------------------------------------------

    /// <summary>Whether Remove Course asks the Obsidian question in place of its own.</summary>
    public static bool Asks(string courseFolder, IReadOnlyList<string> openVaultPaths) =>
        Answer(courseFolder, openVaultPaths) is not null;

    /// <summary>The question's title, the rename's (<c>undo.wording.undoObsidianHoldTitle</c>).</summary>
    public static string TitleText(string course) => UndoObsidianHold.TitleText(course);

    /// <summary>The question to ask in place of Remove Course's own, or null when the course is not open in Obsidian.</summary>
    internal static UndoObsidianHold.Request? Answer(string courseFolder, IReadOnlyList<string> openVaultPaths)
    {
        if (!UndoObsidianHold.WouldBeStranded(courseFolder, openVaultPaths)) return null;
        return new UndoObsidianHold.Request(0, UndoObsidianHold.Question.RemoveCourse, courseFolder, null, openVaultPaths);
    }

    /// <summary>
    /// The question's words: with a deploy set for later, the plain question's
    /// own sentence about it (<paramref name="scheduledDeploys"/>, null when
    /// none) fills <c>removeCourseObsidianQuestionWithScheduledDeploys</c>.
    /// </summary>
    public static string QuestionText(string? scheduledDeploys)
    {
        if (scheduledDeploys is null) return UndoObsidianHold.QuestionText(UndoObsidianHold.Question.RemoveCourse, 1);
        return UndoObsidianHold.RemoveCourseWithScheduledDeploysWords.Replace("{scheduledDeploys}", scheduledDeploys);
    }

    /// <summary>The trail line when Obsidian did not close (event <c>removalBlocked</c>), the mac's.</summary>
    public static string DidNotCloseTrailLine(string course) =>
        course + " · did not remove the course, because Obsidian was still open";

    /// <summary>The sequence for the sidebar, with the rename's own Obsidian calls (nothing is repointed: the folder is taken out).</summary>
    public static Task<Ended> AskThenRemoveAsync(string courseFolder, IReadOnlyList<string> openVaultPaths, string course, Func<Task<bool>> ask,
                                                 Func<Task> quit, Func<bool> stillRunning, Func<IReadOnlyList<string>, Task> reopen,
                                                 Func<bool> stillHere, Func<Task> remove, Action<string> trail)
    {
        UndoObsidianHold.Request request = new(0, UndoObsidianHold.Question.RemoveCourse, courseFolder, null, openVaultPaths);
        var calls = new UndoObsidianHold.ObsidianCalls(quit, stillRunning, (_, _) => { }, reopen);
        return AskThenRemoveAsync(request, course, ask, calls, stillHere, remove, trail);
    }

    /// <summary>
    /// Ask, then on yes quit Obsidian and wait, and only once it has gone
    /// remove the course (<paramref name="remove"/> writes the archive and the
    /// step); the other vaults open again afterwards, as after a rename. A
    /// removal that throws reopens every vault where it was, then rethrows.
    /// </summary>
    /// <param name="stillHere">Whether the window still shows the working folder the question was asked in: judged after the yes, before Obsidian is quit.</param>
    internal static async Task<Ended> AskThenRemoveAsync(UndoObsidianHold.Request request, string course, Func<Task<bool>> ask,
                                                         UndoObsidianHold.ObsidianCalls calls, Func<bool> stillHere,
                                                         Func<Task> remove, Action<string> trail)
    {
        if (!await ask()) return Ended.Cancelled;
        UndoObsidianHold.Held<bool> held = await UndoObsidianHold.ClosingObsidianAsync(
            request, calls, () => Task.FromResult(stillHere()),
            async () =>
            {
                await remove();
                return true;
            },
            worked => worked);
        switch (held.Kind)
        {
            case UndoObsidianHold.HeldKind.NotTheNamedStep:
                return Ended.FolderChanged;
            case UndoObsidianHold.HeldKind.ObsidianDidNotClose:
                trail(DidNotCloseTrailLine(course));
                return Ended.ObsidianDidNotClose;
            default:
                return Ended.Removed;
        }
    }
}
