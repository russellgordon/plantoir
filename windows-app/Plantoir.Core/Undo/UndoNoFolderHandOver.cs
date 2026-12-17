namespace Plantoir.Core.Undo;

/// <summary>
/// The steps made with no working folder open join the first folder opened
/// (#949 W5, the mac's M5; Round 27 number 4). Tests first: not yet built.
/// </summary>
internal static class UndoNoFolderHandOver
{
    // MARK: - Functions

    /// <summary>Moves the no-folder list's applied steps onto the folder's list; answers how many were moved.</summary>
    internal static int HandOver(UndoJournal noFolder, Func<UndoJournal> folderList, string workingFolder,
                                 Action<UndoTrailLine>? trail, Func<bool>? stopsAfterTheAppend = null) => 0;
}
