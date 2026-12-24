using System.Globalization;
using Newtonsoft.Json.Linq;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Core.Models;

/// <summary>How much space one working folder's backups may use (#1063): <c>backups.spaceLimit.choices</c>, in its order.</summary>
public sealed record BackupSpaceLimit(string Stored, string Title, long? Bytes)
{
    public static readonly BackupSpaceLimit OneGigabyte = new("1GB", "1 GB", 1_000_000_000);

    public static readonly IReadOnlyList<BackupSpaceLimit> All =
    [
        new("500MB", "500 MB", 500_000_000),
        OneGigabyte,
        new("2GB", "2 GB", 2_000_000_000),
        new("5GB", "5 GB", 5_000_000_000),
        new("noLimit", "No Limit", null),
    ];

    /// <summary>The stored choice; 1 GB for none, or for one this build does not know.</summary>
    public static BackupSpaceLimit Reading(string? stored)
    {
        foreach (BackupSpaceLimit limit in All)
            if (limit.Stored == stored) return limit;
        return OneGigabyte;
    }
}

/// <summary>
/// The limit, and whether the one alert was answered, as the settings file
/// holds them NOW: read before a removal, never from a copy kept in memory
/// (<c>spaceLimit.onePassAtATime</c>).
/// </summary>
public sealed record StoredBackupSpace(BackupSpaceLimit Limit, bool Told)
{
    /// <summary>
    /// Null when the file is there and does not read: then nothing is removed.
    /// <see cref="AppSettings.Load"/> answers every setting's default there,
    /// which would put 1 GB in place of a teacher's No Limit.
    /// </summary>
    public static StoredBackupSpace? Read(string? settingsPath = null)
    {
        string file = settingsPath ?? AppSettings.DefaultPath;
        try
        {
            JObject stored = JObject.Parse(File.ReadAllText(file));
            string? limit = (string?)stored[nameof(AppSettings.BackupSpaceLimit)];
            bool told = (bool?)stored[nameof(AppSettings.BackupSpaceLimitTold)] ?? false;
            return new StoredBackupSpace(BackupSpaceLimit.Reading(limit), told);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new StoredBackupSpace(BackupSpaceLimit.OneGigabyte, false);
        }
        catch (Exception) { return null; }
    }
}

/// <summary>
/// What one working folder's backups use on the disk, and which of them the
/// limit removes (#1063, the mac's <c>BackupSpace</c>). Pure but for
/// <see cref="Entries"/>, which only reads.
/// </summary>
public static class BackupSpace
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>One backup, as the rule sees it.</summary>
    /// <param name="Bytes">The zip's own bytes.</param>
    /// <param name="Pictures">The shared pictures it lists, by checksum, with their sizes.</param>
    /// <param name="ListIsUnreadable">Which pictures it needs is not known, so it is never removed.</param>
    public sealed record Entry(BackupItem Item, long Bytes, IReadOnlyDictionary<string, long> Pictures, bool ListIsUnreadable = false)
    {
        /// <summary>Whether Backups says "You": never removed.</summary>
        public bool IsTheTeachers => Item.Maker is BackupMaker.Teacher;
    }

    /// <summary>What the limit asks for: what goes, oldest first, and whether the rest fit then.</summary>
    public sealed record Decision(IReadOnlyList<Entry> ToRemove, bool Fits);

    // ---- Functions: the rule -------------------------------------------------------

    /// <summary>What these backups use together: each zip, and each picture once.</summary>
    public static long InUse(IEnumerable<Entry> entries)
    {
        long total = 0;
        var counted = new HashSet<string>(StringComparer.Ordinal);
        foreach (Entry entry in entries)
        {
            total += entry.Bytes;
            foreach ((string checksum, long size) in entry.Pictures)
                if (counted.Add(checksum)) total += size;
        }
        return total;
    }

    /// <summary>What the backups kept until the teacher deletes them use together.</summary>
    public static long InUseByTheTeachersOwn(IEnumerable<Entry> entries) => InUse(entries.Where(entry => entry.IsTheTeachers));

    /// <summary>Whether the teacher's own alone pass the limit: the Backups pane's warning.</summary>
    public static bool TheTeachersOwnPassTheLimit(IEnumerable<Entry> entries, BackupSpaceLimit limit) =>
        limit.Bytes is { } most && InUseByTheTeachersOwn(entries) > most;

    /// <summary>Whether the one alert is due: at 80% of the limit or past it, unless the teacher's own alone pass it, which the pane says.</summary>
    public static bool IsAlertDue(IReadOnlyList<Entry> entries, BackupSpaceLimit limit)
    {
        if (limit.Bytes is not { } most || TheTeachersOwnPassTheLimit(entries, limit)) return false;
        return InUse(entries) * 100 >= most * 80;
    }

    /// <summary>
    /// Which backups go. <paramref name="heldPaths"/> are those something still
    /// needs (<see cref="BackupHolds.HeldPaths"/>). The newest always stays,
    /// and nothing goes when the rest could not fit even then.
    /// </summary>
    /// <param name="now">The clock a stamp is judged against; only a test gives it.</param>
    public static Decision Decide(IReadOnlyList<Entry> entries, BackupSpaceLimit limit, IReadOnlySet<string> heldPaths, DateTime? now = null)
    {
        if (limit.Bytes is not { } most) return new Decision([], true);
        long stillInUse = InUse(entries);
        if (stillInUse <= most) return new Decision([], true);

        Entry? newest = null;
        foreach (Entry entry in entries)
        {
            if (!ArchiveStamp.CouldHaveBeenStamped(entry.Item.BackedUpAt, now)) continue;
            if (newest is null || OldestFirst(newest, entry) < 0) newest = entry;
        }
        var staying = new List<Entry>();
        var removable = new List<Entry>();
        foreach (Entry entry in entries)
        {
            bool stays = entry.IsTheTeachers || entry.ListIsUnreadable || ReferenceEquals(entry, newest)
                || heldPaths.Contains(BackupHolds.Comparable(entry.Item.FilePath))
                || !ArchiveStamp.CouldHaveBeenStamped(entry.Item.BackedUpAt, now);
            (stays ? staying : removable).Add(entry);
        }
        if (InUse(staying) > most) return new Decision([], false);

        removable.Sort(OldestFirst);
        // How many backups list each picture: it is freed with the last.
        var timesListed = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (Entry entry in entries)
            foreach (string checksum in entry.Pictures.Keys)
                timesListed[checksum] = timesListed.GetValueOrDefault(checksum) + 1;
        var toRemove = new List<Entry>();
        foreach (Entry entry in removable)
        {
            if (stillInUse <= most) break;
            toRemove.Add(entry);
            stillInUse -= entry.Bytes;
            foreach ((string checksum, long size) in entry.Pictures)
                if (--timesListed[checksum] == 0) stillInUse -= size;
        }
        return new Decision(toRemove, true);
    }

    private static int OldestFirst(Entry first, Entry second)
    {
        int byStamp = first.Item.BackedUpAt.CompareTo(second.Item.BackedUpAt);
        return byStamp != 0 ? byStamp
            : string.CompareOrdinal(Path.GetFileName(first.Item.FilePath), Path.GetFileName(second.Item.FilePath));
    }

    // ---- Functions: measuring ------------------------------------------------------

    /// <summary>
    /// Every backup of the working folder, with what each uses. Never on a
    /// window's thread: it reads every small backup's picture list. A list
    /// that does not read counts its zip alone.
    /// </summary>
    public static IReadOnlyList<Entry> Entries(string coursesDirectory)
    {
        var store = new SharedMediaStore(coursesDirectory);
        var found = new List<Entry>();
        foreach (string courseFolder in CourseFolders(coursesDirectory))
        {
            foreach (string file in FilesIn(courseFolder))
            {
                if (BackupItem.From(file, Path.GetFileName(courseFolder)) is { } backup && EntryFor(backup, store) is { } entry)
                    found.Add(entry);
            }
        }
        return found;
    }

    /// <summary>The folders of <c>courses\_backups</c> that can hold a course's backups.</summary>
    internal static IReadOnlyList<string> CourseFolders(string coursesDirectory)
    {
        try
        {
            return Directory.GetDirectories(Path.Combine(coursesDirectory, "_backups"))
                .Where(folder => !Path.GetFileName(folder).StartsWith('.')).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    private static string[] FilesIn(string folder)
    {
        try { return Directory.GetFiles(folder, "*.zip"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Null when the file has gone since it was listed.</summary>
    private static Entry? EntryFor(BackupItem backup, SharedMediaStore store)
    {
        long bytes;
        try { bytes = new FileInfo(backup.FilePath).Length; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        var pictures = new Dictionary<string, long>(StringComparer.Ordinal);
        if (!backup.IsSmall) return new Entry(backup, bytes, pictures);
        try
        {
            SharedMediaList list = store.ListOfBackupNamed(Path.GetFileName(backup.FilePath), backup.FilePath);
            foreach (SharedMediaList.MediaFile file in list.Media) pictures[file.Sha256] = file.Size;
            return new Entry(backup, bytes, pictures);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                          or SharedMediaProblem or SharedMediaListException)
        {
            pictures.Clear();
            return new Entry(backup, bytes, pictures, ListIsUnreadable: true);
        }
    }
}

/// <summary>Every word about the space backups use (#1063), and the only place their size is put into words.</summary>
public static class BackupSpaceWording
{
    public const string PaneTitle = "Backups";
    public const string AlertTitle = "Your backups are close to their limit.";
    public const string NotNowButton = "Not Now";
    public const string OpenSettingsButton = "Open Settings…";
    public const string ShowAllBackupsButton = "Show All Backups…";

    /// <summary>The trail line when another limit is chosen: never which, never a size.</summary>
    public const string LimitChosenTrail = "Settings ▸ Backups — changed how much space backups may use";

    public static string Uses(long bytes) => $"Backups use {Size(bytes)}";

    public static string AlertMessage(long inUse, BackupSpaceLimit limit) =>
        $"They use {Size(inUse)} of {limit.Title}. At the limit, Plantoir moves the oldest backups it made on its own to the Recycle Bin."
        + "\n\nBackups you made with Back Up Now are never removed.";

    public static string OverTheLimit(long teachersOwn) =>
        $"Backups that are kept until you delete them use {Size(teachersOwn)}, which is over the limit.";

    /// <summary><c>spaceLimit.sizeWords</c>: whole KB and MB, GB to one decimal place and none when it is whole.</summary>
    public static string Size(long bytes)
    {
        if (bytes <= 0) return "0 KB";
        long kilobytes = Math.Max(1, (bytes + 500) / 1_000);
        if (kilobytes < 1_000) return $"{kilobytes} KB";
        long megabytes = (bytes + 500_000) / 1_000_000;
        if (megabytes < 1_000) return $"{Math.Max(1, megabytes)} MB";
        long tenths = (bytes + 50_000_000) / 100_000_000;
        return tenths % 10 == 0 ? $"{tenths / 10} GB" : string.Create(CultureInfo.InvariantCulture, $"{tenths / 10}.{tenths % 10} GB");
    }
}
