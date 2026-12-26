namespace Plantoir.Core.Models;

/// <summary>
/// One window's commands chosen while the disk is still being asked whether the
/// working folder is there (#1068, #770). The answer can take seconds, and a
/// key pressed meanwhile was dropped with nothing to show for it: F2 pressed
/// soon after Reload Courses did not rename. Now each command waits for the
/// one answer, and they run in the order they were chosen. The same command
/// chosen again while it waits runs once.
/// </summary>
/// <remarks>Used on the window's own thread only: nothing here is shared between threads.</remarks>
/// <param name="theFolderIsThere">Asks, and says so when the folder is away (<see cref="WorkingFolderDoor"/>); false when nothing is to be done.</param>
/// <param name="aDialogIsUp">Whether a dialog holds the window: a command that waited behind another does nothing under one, as every command does.</param>
/// <param name="failed">Told of a command, or an asking, that threw.</param>
public sealed class CommandsWaitingForTheFolder(Func<Task<bool>> theFolderIsThere, Func<bool> aDialogIsUp, Action<Exception> failed)
{
    private readonly List<(object Which, Action Command)> _waiting = [];

    /// <summary>Runs <paramref name="command"/> when the folder is there; <paramref name="which"/> says which command it is.</summary>
    public async Task ChooseAsync(object which, Action command)
    {
        foreach (var waiting in _waiting)
            if (waiting.Which.Equals(which)) return;
        _waiting.Add((which, command));
        if (_waiting.Count > 1) return;   // the first one is asking, and its answer is for all

        bool isThere = false;
        try { isThere = await theFolderIsThere(); }
        catch (Exception problem) { failed(problem); }

        // Emptied before any runs: a command chosen from here on asks for itself.
        var chosen = _waiting.ToArray();
        _waiting.Clear();
        if (!isThere) return;
        for (int i = 0; i < chosen.Length; i++)
        {
            if (i > 0 && aDialogIsUp()) return;
            try { chosen[i].Command(); }
            catch (Exception problem) { failed(problem); }
        }
    }
}
