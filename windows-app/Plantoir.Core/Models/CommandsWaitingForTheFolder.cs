namespace Plantoir.Core.Models;

/// <summary>
/// A menu command and what it was chosen for, both taken as it is chosen
/// (#770): the disk may take seconds to answer, and the teacher may have
/// selected another row by then.
/// </summary>
/// <param name="Row">The row it acts on; null for a command that acts on none.</param>
/// <param name="Detail">What else tells two apart: Move to Group's group.</param>
public sealed record ChosenCommand(SubjectMenuRules.Item Item, SidebarSelection? Row, object? Detail = null)
{
    /// <summary><paramref name="item"/> as chosen with <paramref name="selected"/> selected.</summary>
    public static ChosenCommand Of(SubjectMenuRules.Item item, SidebarSelection? selected, object? detail = null) =>
        new(item, ActsOnNoRow(item) ? null : selected, detail);

    /// <summary>The row a command chosen now acts on: the one whose page is <paramref name="open"/>, or none while a heading is highlighted.</summary>
    public static SidebarSelection? RowToActOn(SidebarSelection? open, bool aHeadingIsHighlighted) => aHeadingIsHighlighted ? null : open;

    private static bool ActsOnNoRow(SubjectMenuRules.Item item) => item is SubjectMenuRules.Item.NewCourse
        or SubjectMenuRules.Item.ImportCoursesForReference or SubjectMenuRules.Item.ReloadCourses
        or SubjectMenuRules.Item.OpenWorkingFolder;
}

/// <summary>
/// One window's commands chosen while the disk is still being asked whether the
/// working folder is there (#1068, #770). The answer can take seconds, and a
/// key pressed meanwhile was dropped with nothing to show for it: F2 pressed
/// soon after Reload Courses did not rename. Now each command waits for the
/// one answer, and they run in the order they were chosen, each on what it was
/// chosen for. The same command for the same thing runs once.
/// </summary>
/// <remarks>
/// Used on the window's own thread only: a command is taken there, by a click
/// or a key, and run there, after the await. Nothing here is shared between threads.
/// </remarks>
/// <param name="theFolderIsThere">Asks, and says so when the folder is away (<see cref="WorkingFolderDoor"/>); false when nothing is to be done.</param>
/// <param name="aDialogIsUp">Whether a dialog holds the window: nothing that waited runs under one.</param>
/// <param name="failed">Told of a command, or an asking, that threw.</param>
public sealed class CommandsWaitingForTheFolder(Func<Task<bool>> theFolderIsThere, Func<bool> aDialogIsUp, Action<Exception> failed)
{
    private readonly List<(object Chosen, Action Command)> _waiting = [];

    /// <summary>
    /// Runs <paramref name="command"/> on <paramref name="chosen"/> when the folder is there.
    /// <paramref name="chosen"/> is which command it is AND what it acts on: only one equal to it is the same one again.
    /// </summary>
    public async Task ChooseAsync<T>(T chosen, Action<T> command) where T : notnull
    {
        foreach (var waiting in _waiting)
            if (waiting.Chosen.Equals(chosen)) return;
        _waiting.Add((chosen, () => command(chosen)));
        if (_waiting.Count > 1) return;   // the first one is asking, and its answer is for all

        bool isThere = false;
        try { isThere = await theFolderIsThere(); }
        catch (Exception problem) { failed(problem); }

        // Emptied before any runs: a command chosen from here on asks for itself.
        var inTurn = _waiting.ToArray();
        _waiting.Clear();
        if (!isThere) return;
        foreach (var (_, run) in inTurn)
        {
            if (aDialogIsUp()) return;
            try { run(); }
            catch (Exception problem) { failed(problem); }
        }
    }
}
