using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// Where this computer's list lives (#899 W2a, <c>undoJournal.directory</c>):
/// <c>undo\</c> in the app's state folder, <c>%LOCALAPPDATA%\Plantoir\undo</c>,
/// following <c>--state-dir</c> as everything the app keeps does. Never in a
/// working folder and never in OneDrive: the list must outlive a folder that
/// is moved, and a synced copy of it would be a second list.
///
/// <para>The ONLY place that reads <see cref="AppDataRoot"/> for Undo, so a
/// journal is otherwise handed its folder (the plan review's H1). Read only
/// by the composition root, <see cref="UndoForThisProcess"/> (W4), in the
/// window and in every <c>plantoir-mcp.exe</c>, after each has applied
/// <c>--state-dir</c>.</para>
/// </summary>
public static class UndoJournalLocation
{
    /// <summary>The root <c>undo\</c>: every list is a folder under it (#949 W1).</summary>
    internal static string Folder => RootIn(AppDataRoot.Current);

    private static string RootIn(string stateFolder) => Path.Combine(stateFolder, "undo");

    /// <summary>A working folder's own list: <c>undo\folders\&lt;folder id, lower case&gt;\</c>, named by the id, never the folder's name.</summary>
    internal static string FolderFor(string root, string folderId) =>
        Path.Combine(root, "folders", folderId.ToLowerInvariant());

    /// <summary>The list of steps made with no working folder: <c>undo\no-folder\</c>.</summary>
    internal static string NoFolder(string root) => Path.Combine(root, "no-folder");

    /// <summary>The file one change at a time holds a list by.</summary>
    internal static string LockIn(string listFolder) => Path.Combine(listFolder, ".lock");

    /// <summary>
    /// The lock of a working folder's own list, as a Plantoir whose state folder
    /// is <paramref name="stateFolder"/> takes it: for a window test, which holds
    /// it as another Plantoir would. Makes the folder's id when it has none.
    /// </summary>
    public static string LockOfTheListOf(string workingFolder, string stateFolder) =>
        new UndoLists(RootIn(stateFolder), trail: null).ForWorkingFolder(workingFolder).Journal.LockPath;

    /// <summary>
    /// Every whole-course change being made outside Undo (#1070): one folder
    /// for each change, at <c>undo\outside-undo\&lt;folder id&gt;\&lt;change id&gt;\</c>.
    /// Beside <c>folders\</c>, never in it, so no Undo ever meets one
    /// (<see cref="OutsideUndoLists"/>).
    /// </summary>
    internal static string OutsideUndo(string root) => Path.Combine(root, "outside-undo");

    /// <summary>The changes outside Undo of one working folder, by its id in lower case.</summary>
    internal static string OutsideUndoFor(string root, string folderId) =>
        Path.Combine(OutsideUndo(root), folderId.ToLowerInvariant());
}
