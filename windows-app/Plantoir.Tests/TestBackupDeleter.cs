using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Delete Backup in a test (#899 W9d): through Undo's real door over a list of
/// the test's own and a stand-in Recycle Bin folder beside the working folder,
/// never the real Recycle Bin. The working folder is the parent of the
/// <c>courses</c> folder the items are in.
/// </summary>
internal static class TestBackupDeleter
{
    internal static BackupDeleter.Outcome Delete(IEnumerable<BackupItem> asked, IReadOnlySet<string> held, string? coursesDirectory,
                                                 IUndoRecycleBin? bin = null, UndoMode mode = UndoMode.Live)
    {
        var items = asked.ToList();
        string workingFolder = coursesDirectory is not null
            ? Path.GetDirectoryName(Path.GetFullPath(coursesDirectory))!
            : WorkingFolderOf(items[0]);
        string beside = Path.Combine(Path.GetDirectoryName(workingFolder)!, Path.GetFileName(workingFolder) + "-undo-" + Guid.NewGuid().ToString("N")[..8]);
        bin ??= new UndoStandInRecycleBin(Path.Combine(beside, "Recycle Bin"));
        var journal = new UndoJournal(Path.Combine(beside, "undo"), TimeProvider.System, UndoJournalChecks.ProcessIsAlive,
                                      step => UndoJournalChecks.FolderIsReachable(step, TimeProvider.System), isLive: mode == UndoMode.Live, memory: new UndoProcessMemory(), readRetry: TimeSpan.Zero);
        return BackupDeleter.Delete(items, held, coursesDirectory, workingFolder, new UndoDoor(journal, mode), bin);
    }

    /// <summary>The folder above <c>courses\_backups\&lt;CODE&gt;\</c>.</summary>
    internal static string WorkingFolderOf(BackupItem item) =>
        Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(item.FilePath))!)!)!)!;
}
