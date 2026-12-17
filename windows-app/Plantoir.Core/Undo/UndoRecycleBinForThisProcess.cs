using Plantoir.Core.Models;

namespace Plantoir.Core.Undo;

/// <summary>
/// The Recycle Bin this process sends files to (#899 W9d; the mac's
/// <c>UndoTrashLocation.forThisProcess</c>): the shell's own in the app, and a
/// folder of the run's own (<see cref="UndoFolderRecycleBin"/>) when the run
/// keeps its state elsewhere (<c>--state-dir</c>, as every UI test run does),
/// so no UI test ever reaches the real Recycle Bin. Unit tests hand the door
/// a Recycle Bin of their own and never read this.
/// </summary>
internal static class UndoRecycleBinForThisProcess
{
    internal static IUndoRecycleBin Current =>
        AppDataRoot.IsRedirected
            ? new UndoFolderRecycleBin(Path.Combine(AppDataRoot.Current, "Recycle Bin"))
            : new UndoSystemRecycleBin();
}

/// <summary>
/// A Recycle Bin that is a folder (the mac's <c>UndoFolderTrash</c>): a file
/// is renamed into it under a name of its own and that place is given back,
/// as the shell's call does. No limit: it takes any file.
/// </summary>
internal sealed class UndoFolderRecycleBin(string folder) : IUndoRecycleBin
{
    public long? LimitFor(string fullPath) => long.MaxValue;

    public string Recycle(string fullPath)
    {
        Directory.CreateDirectory(folder);
        string resulting = Path.Combine(folder, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(fullPath));
        File.Move(fullPath, resulting);
        return resulting;
    }
}
