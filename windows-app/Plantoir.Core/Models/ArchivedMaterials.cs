using System.IO.Compression;
using System.Security.Cryptography;

namespace Plantoir.Core.Models;

/// <summary>
/// What each archive holds of its course's materials, for the line on the
/// archive's page (#1257; <c>course-management.json</c> →
/// <c>backups.materials.restoreFromArchived</c>; the mac's <c>ArchivedMaterials</c>).
/// </summary>
/// <remarks>
/// An archive never changes, so it is read once: the names and sizes its list
/// gives, and what is in the files only when those do not settle it. After that
/// only the folder is looked at, and of its files only those that have changed
/// are read. Nothing is written to the disk. Any thread may ask; one look runs
/// at a time, on a thread of its own, and every dictionary is the look's.
/// </remarks>
internal sealed class ArchivedMaterials
{
    private sealed record FileHeld(string Place, long Size);

    private sealed record FileRead(long Size, DateTime Changed, string Digest);

    internal static ArchivedMaterials Shared { get; } = new();

    private readonly SemaphoreSlim _oneLook = new(1, 1);

    /// <summary>Where an archive's materials belong when it comes back over a course; null for nowhere.</summary>
    private readonly Dictionary<(string Archive, string Course), string?> _belongs = [];

    private readonly Dictionary<string, IReadOnlyList<FileHeld>> _held = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What is in each of an archive's files, by its place.</summary>
    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _digests = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders' files, by full path, as they were last read.</summary>
    private readonly Dictionary<string, FileRead> _filesRead = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The folder an archive's page names: the one that would be kept if the
    /// archive were restored now over the course at
    /// <paramref name="courseDirectory"/>, and in which something of the
    /// archive's is missing or differs. Null when the archive holds no
    /// materials, or none that is not in that folder, or is of a course kept
    /// for reference, which comes back beside it.
    /// </summary>
    internal Task<string?> FolderKept(ArchivedItem item, string courseDirectory, CancellationToken nobodyWaits) => Task.Run(async () =>
    {
        await _oneLook.WaitAsync(nobodyWaits).ConfigureAwait(false);
        try { return Look(item, courseDirectory, nobodyWaits); }
        finally { _oneLook.Release(); }
    }, nobodyWaits);

    private string? Look(ArchivedItem item, string courseDirectory, CancellationToken nobodyWaits)
    {
        if (WhereTheyBelong(item, courseDirectory) is not { } folder || !Directory.Exists(folder)) return null;
        if (FilesHeld(item.FilePath) is not { } files) return null;
        foreach (FileHeld file in files)
        {
            nobodyWaits.ThrowIfCancellationRequested();
            if (SizeAndDate(PlaceIn(folder, file)) is not { } there || there.Size != file.Size) return folder;
        }
        if (Digests(item.FilePath, nobodyWaits) is not { } digests) return null;
        foreach (FileHeld file in files)
        {
            if (DigestNow(PlaceIn(folder, file), nobodyWaits) != digests[file.Place]) return folder;
        }
        return null;
    }

    private static string PlaceIn(string folder, FileHeld file) => Path.Combine(folder, file.Place.Replace('/', Path.DirectorySeparatorChar));

    private string? WhereTheyBelong(ArchivedItem item, string courseDirectory)
    {
        (string, string) asked = (item.FilePath, courseDirectory);
        if (_belongs.TryGetValue(asked, out string? known)) return known;
        try
        {
            string? folder = null;
            using (ZipArchive zip = ZipFile.OpenRead(item.FilePath))
            {
                // None recorded in there: the folder is the course's default.
                if (MaterialsInAZip.FilesOf(zip).Any())
                    folder = MaterialsFolder.LocationRecordedAs(MaterialsInAZip.RecordIn(zip), courseDirectory).Path;
            }
            if (folder is not null && CourseRestorer.IsKeptForReference(item)) folder = null;
            _belongs[asked] = folder;
            return folder;
        }
        // One that cannot be read now is read the next time.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    private IReadOnlyList<FileHeld>? FilesHeld(string archive)
    {
        if (_held.TryGetValue(archive, out IReadOnlyList<FileHeld>? known)) return known;
        try
        {
            var files = new List<FileHeld>();
            using ZipArchive zip = ZipFile.OpenRead(archive);
            foreach ((string place, ZipArchiveEntry entry) in MaterialsInAZip.FilesOf(zip)) files.Add(new FileHeld(place, entry.Length));
            _held[archive] = files;
            return files;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    private IReadOnlyDictionary<string, string>? Digests(string archive, CancellationToken nobodyWaits)
    {
        if (_digests.TryGetValue(archive, out IReadOnlyDictionary<string, string>? known)) return known;
        try
        {
            var digests = new Dictionary<string, string>(StringComparer.Ordinal);
            using ZipArchive zip = ZipFile.OpenRead(archive);
            foreach ((string place, ZipArchiveEntry entry) in MaterialsInAZip.FilesOf(zip))
            {
                using Stream stream = entry.Open();
                digests[place] = DigestOf(stream, nobodyWaits);
            }
            _digests[archive] = digests;
            return digests;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { return null; }
    }

    /// <summary>What is in a file of the folder now; null when it cannot be read.</summary>
    private string? DigestNow(string path, CancellationToken nobodyWaits)
    {
        if (SizeAndDate(path) is not { } now) return null;
        if (_filesRead.TryGetValue(path, out FileRead? read) && read.Size == now.Size && read.Changed == now.Changed) return read.Digest;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            string digest = DigestOf(file, nobodyWaits);
            _filesRead[path] = new FileRead(now.Size, now.Changed, digest);
            return digest;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private static (long Size, DateTime Changed)? SizeAndDate(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? (file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Read a piece at a time: a video can be among the materials.</summary>
    private static string DigestOf(Stream stream, CancellationToken nobodyWaits)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] piece = new byte[1_048_576];
        while (true)
        {
            nobodyWaits.ThrowIfCancellationRequested();
            int read = stream.Read(piece, 0, piece.Length);
            if (read == 0) return Convert.ToHexStringLower(hash.GetHashAndReset());
            hash.AppendData(piece, 0, read);
        }
    }
}

/// <summary>
/// The line under the name on an archive's page (#1257, ruling 384; the mac's
/// <c>ArchivedItemLine</c>). Usually it says that the archive is not part of the
/// courses; when the archive holds materials that a restore of it would not
/// bring back, because the folder for them is there and is kept, it says how to
/// get them.
/// </summary>
/// <remarks>One window's, and only ever used on that window's thread.</remarks>
public sealed class ArchivedItemLine
{
    /// <summary>What a look found, and of which archive: another may be selected since.</summary>
    private sealed record Found(string Archive, string Course, string? FolderKept);

    private sealed record UnderWay(string Archive, string Course, CancellationTokenSource Stop);

    private readonly Func<ArchivedItem, string, CancellationToken, Task<string?>> _look;
    private Found? _found;
    private UnderWay? _underWay;

    public ArchivedItemLine() : this(ArchivedMaterials.Shared.FolderKept) { }

    /// <param name="look">Compares an archive with the folder there. A test hands in its own.</param>
    internal ArchivedItemLine(Func<ArchivedItem, string, CancellationToken, Task<string?>> look) => _look = look;

    /// <summary>The folder of the course a restore of this archive would move to Archived first, unless the archive is of one kept for reference, which the look finds; null for none.</summary>
    public static string? CourseThere(ArchivedItem item, IReadOnlyList<Course> courses) =>
        MaterialsHolds.CourseItMayReplace(item, courses)?.DirectoryPath;

    /// <summary>The usual line until this very archive has been compared, never the line of the one shown before it.</summary>
    public string Text(ArchivedItem item, string? courseThere, string usual) =>
        _found is { FolderKept: { } folder } found && found.Archive == item.FilePath && found.Course == courseThere
            ? RestoreWholeCourseWording.ArchiveHoldsOtherMaterials(Path.GetFileName(folder))
            : usual;

    /// <summary>
    /// Compares the archive on show with the folder, and returns whether an
    /// answer came while it still is. A look under way at another archive stops.
    /// </summary>
    /// <param name="again">A window has come to the front: the teacher may have renamed the folder, so a look under way starts again. False for a page drawn again, which leaves one at the same archive running.</param>
    public async Task<bool> Look(ArchivedItem item, string? courseThere, bool again)
    {
        if (courseThere is null)
        {
            Stop();
            return false;
        }
        if (!again && _underWay is { } same && same.Archive == item.FilePath && same.Course == courseThere) return false;
        Stop();
        var look = new UnderWay(item.FilePath, courseThere, new CancellationTokenSource());
        _underWay = look;
        string? folderKept;
        try { folderKept = await _look(item, courseThere, look.Stop.Token); }
        catch (OperationCanceledException) { return false; }
        finally { if (ReferenceEquals(_underWay, look)) _underWay = null; }
        if (look.Stop.IsCancellationRequested) return false;
        _found = new Found(item.FilePath, courseThere, folderKept);
        return true;
    }

    /// <summary>The page has gone: nobody waits for the answer.</summary>
    public void Stop()
    {
        _underWay?.Stop.Cancel();
        _underWay = null;
    }
}
