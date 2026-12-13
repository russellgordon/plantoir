using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using System.Text;

namespace Plantoir.Core.SharedMedia;

/// <summary>
/// A restore of a small backup's Media under way (#912 W6): the mac's
/// <c>SharedMediaRestore</c>. It holds the store's shared lock from
/// <see cref="SharedMediaStore.BeginRestore"/> until <see cref="End"/> (or
/// <see cref="Dispose"/>), so no sweep can take a file between being found and being
/// copied. Everything that decides what comes back was found before anything in
/// the course changed; <see cref="Fill"/> then does exactly that.
/// <para>Where the mac keeps an open folder for each source, Windows keeps a full
/// path: the store's file by checksum, or the course's current Media file the walk
/// found. Writes no trail line: <c>backup Media not found</c> is W8's, from
/// <see cref="Filled"/>.</para>
/// </summary>
public sealed class SharedMediaRestore : IDisposable
{
    // ---- Types ---------------------------------------------------------------------

    /// <summary>What <see cref="Fill"/> did: the mac's <c>Filled</c>.</summary>
    /// <param name="FilesPutBack">Files put back in the payload.</param>
    /// <param name="FilesTakenFromTheCourse">Of those, how many came from the course's current Media.</param>
    /// <param name="Missing">
    /// Paths inside Media that could not be put back, in list order: shown to the
    /// teacher; the trail carries the count only (a picture's name can carry a student's).
    /// </param>
    public sealed record Filled(int FilesPutBack, int FilesTakenFromTheCourse, IReadOnlyList<string> Missing);

    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The list being put back.</summary>
    public SharedMediaList List { get; }

    /// <summary>Paths inside Media that neither the store nor the course holds, found before anything changed.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>Where each checksum's bytes are read from.</summary>
    private readonly IReadOnlyDictionary<string, string> _sources;

    private readonly IReadOnlySet<string> _takenFromTheCourse;

    private SharedMediaLock? _lock;

    // ---- Computed properties -------------------------------------------------------

    /// <summary>
    /// False when the list names files and NONE of them can be found: the backup was
    /// carried away from the working folder its pictures are kept in, and restoring
    /// its pages over the course would take every picture away. The caller refuses,
    /// and changes nothing.
    /// </summary>
    public bool CanBeRestored
    {
        get
        {
            if (List.Media.Count == 0)
            {
                return true;
            }
            return Missing.Count < List.Media.Count;
        }
    }

    // ---- Initializer ---------------------------------------------------------------

    internal SharedMediaRestore(SharedMediaList list, IReadOnlyDictionary<string, string> sources,
                                IReadOnlySet<string> takenFromTheCourse, IReadOnlyList<string> missing,
                                SharedMediaLock? storeLock)
    {
        List = list;
        _sources = sources;
        _takenFromTheCourse = takenFromTheCourse;
        Missing = missing;
        _lock = storeLock;
    }

    // ---- Functions -----------------------------------------------------------------

    /// <summary>
    /// Puts the Media folder back inside an unpacked course (<paramref name="payload"/>,
    /// the course folder in staging, before it is swapped in): every listed folder,
    /// shortest first, empty ones included; then every file, each copied under a
    /// temporary name in its folder, checked against its checksum, moved to the list's
    /// exact name (a file already there removed first) and given its listed date. A
    /// file whose source is gone or whose copy does not match is counted missing,
    /// never skipped. Then the marker beside the payload goes, which is what
    /// <see cref="SharedMediaStore.RefuseUnlessItsMediaWasPutBack"/> checks. There is
    /// no mode on Windows (W2: written, ignored when read); what comes back is a new
    /// file, so it never carries the read-only attribute or a deny entry of its source.
    /// <paramref name="backupFileName"/> names the backup on the trail's <c>backup Media not found</c> line.
    /// </summary>
    public Filled Fill(string payload, string backupFileName)
    {
        try
        {
            Directory.CreateDirectory(payload);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw SharedMediaProblem.RestoreFolderUnreadable();
        }
        if (!Directory.Exists(payload))
        {
            throw SharedMediaProblem.RestoreFolderUnreadable();
        }
        // A picture or folder whose name Windows does not allow lands under a name it does (#912
        // night-4w); the list's names, and the store's, are never changed.
        PictureNamesWindowsAllows pictureNames = new();
        // Every name the list writes as it spells it is taken first, so a renamed picture never takes the name
        // of a real one still to come and is then removed by it (#912 n4w, the review's LOW 1).
        foreach (SharedMediaList.MediaFolder folder in List.Folders)
        {
            pictureNames.CountAsTaken(folder.Path, payload);
        }
        foreach (SharedMediaList.MediaFile file in List.Media)
        {
            pictureNames.CountAsTaken(file.Path, payload);
        }
        foreach (SharedMediaList.MediaFolder folder in ShortestFirst(List.Folders))
        {
            if (!MakeFolders(payload, pictureNames.Landed(folder.Path, payload, isFolder: true)))
            {
                throw SharedMediaProblem.CouldNotMakeAFolder(folder.Path);
            }
        }
        int putBack = 0;
        int fromTheCourse = 0;
        List<string> missingNow = [];
        foreach (SharedMediaList.MediaFile file in List.Media)
        {
            if (!_sources.TryGetValue(file.Sha256, out string? source))
            {
                missingNow.Add(file.Path);
                continue;
            }
            string landedPath = pictureNames.Landed(file.Path, payload, isFolder: false);
            string parentPath = FolderPart(landedPath);
            if (!MakeFolders(payload, parentPath))
            {
                missingNow.Add(file.Path);
                continue;
            }
            string temporary = InPayload(payload, parentPath + "/" + SharedMediaFiles.IncomingPrefix + Guid.NewGuid().ToString("D"));
            string destination = InPayload(payload, landedPath);
            try
            {
                SharedMediaFiles.CopyBytes(source, temporary);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                SharedMediaFiles.Remove(temporary);
                missingNow.Add(file.Path);
                continue;
            }
            if (!string.Equals(SharedMediaFiles.Checksum(temporary), file.Sha256, StringComparison.Ordinal))
            {
                SharedMediaFiles.Remove(temporary);
                missingNow.Add(file.Path);
                continue;
            }
            SharedMediaFiles.Remove(destination);
            try
            {
                SharedMediaFiles.MoveRefusingAnExistingName(temporary, destination);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SharedMediaProblem)
            {
                SharedMediaFiles.Remove(temporary);
                missingNow.Add(file.Path);
                continue;
            }
            try
            {
                File.SetLastWriteTimeUtc(destination, file.Modified.UtcDateTime);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // the mac's setModified, unchecked
            putBack += 1;
            if (_takenFromTheCourse.Contains(file.Sha256))
            {
                fromTheCourse += 1;
            }
        }
        pictureNames.ChangeThePagesAndNote(payload, List.Course);
        RemoveTheMarkerBeside(payload);
        if (missingNow.Count > 0)
        {
            // The mac's fill 1816 to 1823: a count and the backup's file name, never a picture's name.
            ActivityTrail.Note(ActivityTrail.Event.BackupMediaNotFound,
                ActivityTrail.BackupMediaNotFoundLine(backupFileName, missingNow.Count, List.Media.Count), List.Course, 0);
        }
        return new Filled(putBack, fromTheCourse, missingNow);
    }

    /// <summary>
    /// Everything before a path's last <c>/</c> code unit, untouched (W2's rule: a
    /// <c>/</c> followed by a combining mark is still the slash); empty when there is none.
    /// </summary>
    public static string FolderPart(string path)
    {
        int lastSlash = path.LastIndexOf('/');
        if (lastSlash < 0)
        {
            return "";
        }
        return path.Substring(0, lastSlash);
    }

    /// <summary>Lets go of the store's lock. Called when the restore is over, whatever happened; twice is harmless.</summary>
    public void End()
    {
        Interlocked.Exchange(ref _lock, null)?.Dispose();
    }

    /// <summary>The same as <see cref="End"/>.</summary>
    public void Dispose() => End();

    /// <summary>A list path inside the payload, its parts joined by the system's separator, each name as the list has it.</summary>
    private static string InPayload(string payload, string listPath)
    {
        string result = payload;
        foreach (string part in SharedMediaList.PathParts(listPath))
        {
            result = Path.Combine(result, part);
        }
        return result;
    }

    /// <summary>Makes every folder of <paramref name="listPath"/> inside the payload; false when one cannot be made.</summary>
    private static bool MakeFolders(string payload, string listPath)
    {
        if (listPath.Length == 0)
        {
            return true;
        }
        string folder = InPayload(payload, listPath);
        try
        {
            Directory.CreateDirectory(folder);
            return Directory.Exists(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The folders shortest first by their UTF-8 length, as the mac sorts them; equal lengths keep list order.</summary>
    private static List<SharedMediaList.MediaFolder> ShortestFirst(IReadOnlyList<SharedMediaList.MediaFolder> folders)
    {
        List<SharedMediaList.MediaFolder> sorted = [];
        foreach (SharedMediaList.MediaFolder folder in folders)
        {
            int length = Encoding.UTF8.GetByteCount(folder.Path);
            int place = sorted.Count;
            while (place > 0 && Encoding.UTF8.GetByteCount(sorted[place - 1].Path) > length)
            {
                place -= 1;
            }
            sorted.Insert(place, folder);
        }
        return sorted;
    }

    /// <summary>Removes <c>.plantoir-backup.json</c> from the folder holding the payload, whatever is at that name.</summary>
    private static void RemoveTheMarkerBeside(string payload)
    {
        string? unpacked = Path.GetDirectoryName(Path.GetFullPath(payload).TrimEnd(Path.DirectorySeparatorChar));
        if (unpacked is null)
        {
            return;
        }
        string marker = Path.Combine(unpacked, SharedMediaNames.Marker);
        if (Directory.Exists(marker))
        {
            try
            {
                Directory.Delete(marker, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            return;
        }
        SharedMediaFiles.Remove(marker);
    }
}
