namespace Plantoir.Core.SharedMedia;

/// <summary>
/// The shared Media store's names (#912 W2), each made and recognised by ONE
/// function here: <c>file-formats.json</c> → <c>sharedMediaStore.layout</c> and
/// <c>course-management.json</c> → <c>backups.sharedMedia.nameEnding</c>. The
/// mac's <c>SharedMediaStore</c> 268 to 378 (names, <c>isSmallBackupName</c>,
/// <c>smallBackupNameBehindPlaceholder</c>, <c>fileURL(forChecksum:)</c>) and the
/// list names it writes and reads (511, 522, 982, 1175, 1238 to 1300).
/// Every path here is relative to the store folder, with <c>/</c> between its parts.
/// </summary>
public static class SharedMediaNames
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The store's folder, inside <c>courses/_backups/</c>.</summary>
    public const string StoreFolder = ".shared-media";

    /// <summary>A small backup's list at its zip's root: also the marker every restore door checks.</summary>
    public const string Marker = ".plantoir-backup.json";

    /// <summary>What every small backup's name ends with, before <c>.zip</c>.</summary>
    public const string SmallBackupEnding = "_shared-media";

    /// <summary>The store's lock file.</summary>
    public const string Lock = ".lock";

    /// <summary>The folder inside <c>courses/</c> that holds every course's backups and the store.</summary>
    public const string BackupsFolder = "_backups";

    /// <summary>
    /// The store's folder relative to the working folder (the folder that holds
    /// <c>courses/</c>), exactly as Undo's <c>storeHeld</c> op names it (#899 W9b;
    /// the mac's <c>SharedMediaStore.storeRelativePath</c>).
    /// </summary>
    public const string StoreRelativePath = "courses/" + BackupsFolder + "/" + StoreFolder;

    /// <summary>The store's folder of kept files, by checksum.</summary>
    public const string FilesFolder = "files";

    /// <summary>The store's folder of list copies.</summary>
    public const string ListsFolder = "lists";

    /// <summary>The store's folder of backups being written.</summary>
    public const string PendingFolder = "pending";

    private const string BackupListStart = "backup-";

    private const string UndoListStart = "undo-";

    private const string SweepRecordStart = "sweep-";

    private const string ListEnding = ".json";

    private const string PlaceholderEnding = ".icloud";

    // ---- Functions -----------------------------------------------------------------

    /// <summary>True for a small backup's zip name.</summary>
    public static bool IsSmallBackupName(string name)
    {
        return name.EndsWith(SmallBackupEnding + ".zip", StringComparison.Ordinal)
            && !name.StartsWith('.');
    }

    /// <summary>
    /// The small backup an iCloud Drive placeholder (<c>.X.zip.icloud</c>, before
    /// macOS 14) stands for; null for any other name.
    /// </summary>
    public static string? SmallBackupNameBehindPlaceholder(string name)
    {
        if (!name.StartsWith('.') || !name.EndsWith(PlaceholderEnding, StringComparison.Ordinal))
        {
            return null;
        }
        string inner = name.Substring(1, name.Length - 1 - PlaceholderEnding.Length);
        if (IsSmallBackupName(inner))
        {
            return inner;
        }
        return null;
    }

    /// <summary>Where a checksum's bytes are kept: <c>files/&lt;aa&gt;/&lt;sha256&gt;</c>.</summary>
    public static string StoreFileOf(string checksum)
    {
        return FilesFolder + "/" + checksum.Substring(0, 2) + "/" + checksum;
    }

    /// <summary>The copy of a small backup's list: <c>lists/backup-&lt;zip name&gt;.json</c>.</summary>
    public static string BackupListOf(string zipName)
    {
        return ListsFolder + "/" + BackupListStart + zipName + ListEnding;
    }

    /// <summary>An Undo step's list: <c>lists/undo-&lt;step id&gt;.json</c>.</summary>
    public static string UndoListOf(string stepId)
    {
        return ListsFolder + "/" + UndoListStart + stepId + ListEnding;
    }

    /// <summary>A backup being written: <c>pending/&lt;id&gt;.json</c>.</summary>
    public static string PendingListOf(string id)
    {
        return PendingFolder + "/" + id + ListEnding;
    }

    /// <summary>One computer's own sweep record: <c>sweep-&lt;computer&gt;.json</c>.</summary>
    public static string SweepRecordOf(string computer)
    {
        return SweepRecordStart + computer + ListEnding;
    }

    /// <summary>The zip a file name in <c>lists/</c> is the list copy of; null when it is not one.</summary>
    public static string? ZipNameOfBackupList(string fileName)
    {
        return Between(fileName, BackupListStart);
    }

    /// <summary>The step a file name in <c>lists/</c> is the Undo list of; null when it is not one.</summary>
    public static string? StepIdOfUndoList(string fileName)
    {
        return Between(fileName, UndoListStart);
    }

    /// <summary>True for a sweep record's name at the store's top, this computer's or another's.</summary>
    public static bool IsSweepRecordName(string fileName)
    {
        return fileName.StartsWith(SweepRecordStart, StringComparison.Ordinal)
            && fileName.EndsWith(ListEnding, StringComparison.Ordinal);
    }

    /// <summary>
    /// The part of a list's file name between <paramref name="start"/> and <c>.json</c>,
    /// as the mac's sweep reads <c>lists/</c>: a name starting with a dot is never a list.
    /// </summary>
    private static string? Between(string fileName, string start)
    {
        if (fileName.StartsWith('.') || !fileName.EndsWith(ListEnding, StringComparison.Ordinal))
        {
            return null;
        }
        if (!fileName.StartsWith(start, StringComparison.Ordinal))
        {
            return null;
        }
        if (fileName.Length < start.Length + ListEnding.Length)
        {
            return null;
        }
        return fileName.Substring(start.Length, fileName.Length - start.Length - ListEnding.Length);
    }
}
