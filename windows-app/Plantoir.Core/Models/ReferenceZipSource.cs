using System.IO.Compression;
using Plantoir.Core.Scripting;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Core.Models;

/// <summary>
/// A backup or archive zip as something Import Courses for Reference… can read
/// (#823, the mac's <c>ReferenceZipSource</c>;
/// <c>shared-rules.json → referenceCourses.importing.zips</c>). The zip is
/// never written to. It is opened into a new folder of its own in the system's
/// temporary folder, outside the working folder, and is then the ONE course
/// folder at its root, which <see cref="ReferenceImport"/> reads as it reads
/// any lone course folder. Checked before anything is written: its size, then
/// its names. Every refusal leaves its line on the trail and nothing behind.
/// </summary>
public static class ReferenceZipSource
{
    // ---- The shapes ----------------------------------------------------------------

    /// <summary>A zip opened (its course folder, and the folder it was opened into, to be handed to <see cref="Remove"/> when the import ends), or the sentence refusing it.</summary>
    public sealed record Outcome(string? CourseFolder, string? OpenedInto, string? Refusal, bool WasStopped = false);

    public enum SizeTrouble { TooManyFiles, FarLargerThanACourse, NeedsMoreRoom }

    // ---- Stored properties ---------------------------------------------------------

    public const int MostFiles = 100_000;
    public const long MostBytes = 20L * 1_073_741_824;
    public const long MostGrowth = 100;
    public const long GrowthAskedAbove = 256L * 1_048_576;
    public const long RoomToSpare = 1_073_741_824;

    internal const string OpenedFolderPrefix = "Plantoir-reference-zip-";

    /// <summary>What Finder's Compress adds beside the course: never a course, and not counted.</summary>
    private const string FinderResourceFolder = "__MACOSX";

    // ---- The checks ----------------------------------------------------------------

    /// <summary>Whether every name stays inside the folder the zip is opened into. No names at all: no.</summary>
    public static bool NamesStayInside(IReadOnlyCollection<string> names) =>
        names.Count > 0 && names.All(name =>
            name.Length > 0 && name[0] is not ('/' or '~') && !name.Contains('\\') && !HasADrive(name) && !name.Split('/').Contains(".."));

    /// <summary>"C:/…" is an absolute name on Windows.</summary>
    private static bool HasADrive(string name) => name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':';

    /// <summary>
    /// Whether an entry is a shortcut to another place, by the kind its stored
    /// mode gives (a symbolic link), whichever system the zip says made it.
    /// Nothing here ever makes a link: an entry is only written as a file or a
    /// folder, so what was unpacked is not walked for one.
    /// </summary>
    internal static bool IsALink(int externalAttributes) => ((externalAttributes >> 16) & 0xF000) == 0xA000;

    /// <summary>
    /// The size check (<c>sizeCases</c>): room is asked for the course unpacked
    /// where it is opened and again where it is copied, so twice on one disk.
    /// A disk that will not say (<see cref="RoomNotSaid"/>) stops nothing.
    /// </summary>
    public static SizeTrouble? SizeTroubleOf(long files, long unpacked, long compressed, long freeWhereOpened, long freeWhereCopied, bool sameDisk)
    {
        if (files > MostFiles) return SizeTrouble.TooManyFiles;
        if (unpacked > MostBytes) return SizeTrouble.FarLargerThanACourse;
        if (unpacked > GrowthAskedAbove && unpacked / Math.Max(compressed, 1) > MostGrowth) return SizeTrouble.FarLargerThanACourse;
        bool thereIsRoom = sameDisk
            ? freeWhereOpened >= unpacked * 2 + RoomToSpare
            : freeWhereOpened >= unpacked + RoomToSpare && freeWhereCopied >= unpacked + RoomToSpare;
        return thereIsRoom ? null : SizeTrouble.NeedsMoreRoom;
    }

    // ---- Opening -------------------------------------------------------------------

    /// <summary>
    /// Opens a zip for the import, off the window's thread. It may be a backup
    /// of this folder, so nothing Plantoir removes by itself takes it, or its
    /// pictures, meanwhile (<c>pruneHolds.heldByValues.beingRead</c>): held
    /// before the window's thread is left, and let go of by the work itself,
    /// which ends even when the window has closed.
    /// </summary>
    public static Task<Outcome> OpenHeld(string zipPath, string coursesDirectory, string? into = null, Func<string, long>? freeSpace = null, CancellationToken stop = default)
    {
        IDisposable inUse = BackupHolds.Hold(zipPath);
        // The task is not given the stop: one stopped before it began would never let go.
        return Task.Run(() =>
        {
            using (inUse) return Open(zipPath, coursesDirectory, into, freeSpace, stop);
        });
    }

    /// <summary>The opening itself, holding nothing: the app opens a zip with <see cref="OpenHeld"/>.</summary>
    /// <param name="coursesDirectory">Where the course will be copied, for the room it needs there.</param>
    /// <param name="into">The system's temporary folder; a test's own in a test.</param>
    /// <param name="freeSpace">The free room on a folder's disk; a test's own in a test.</param>
    internal static Outcome Open(string zipPath, string coursesDirectory, string? into = null, Func<string, long>? freeSpace = null, CancellationToken stop = default)
    {
        string zipName = Path.GetFileName(zipPath);
        string opened = Path.Combine(into ?? Path.GetTempPath(), OpenedFolderPrefix + Guid.NewGuid().ToString("D"));
        string? refusal;
        string? course = null;
        try
        {
            SayInUse(opened);
            refusal = OpenInto(opened, zipPath, zipName, coursesDirectory, freeSpace ?? FreeBytes, stop, out course);
            stop.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            // Cancel, or the window closed: nothing is said.
            Remove(opened);   // what was unpacked goes
            return new Outcome(null, null, null, WasStopped: true);
        }
        catch (SharedMediaProblem problem) when (problem.Case is SharedMediaProblemCase.MediaNotPutBack or SharedMediaProblemCase.ListUnreadable)
        {
            refusal = problem.Message;
        }
        catch (Exception error) when (error is SharedMediaProblem or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            refusal = ReferenceImport.ZipCouldNotBeOpened(zipName);
        }
        if (refusal is null) return new Outcome(course, opened, null);
        Remove(opened);
        ActivityTrail.Note(ActivityTrail.Event.ZipCouldNotBeReadForReference, TrailLine(zipName, refusal));
        return new Outcome(null, null, refusal);
    }

    /// <summary>The sentence refusing the zip, or null with <paramref name="course"/> the one course folder in it.</summary>
    private static string? OpenInto(string opened, string zipPath, string zipName, string coursesDirectory, Func<string, long> freeSpace,
                                    CancellationToken stop, out string? course)
    {
        course = null;
        using (ZipArchive zip = ZipFile.OpenRead(zipPath))
        {
            var entries = zip.Entries;
            long unpacked = Total(entries.Select(entry => entry.Length));
            string openedOn = Path.GetDirectoryName(opened)!;
            SizeTrouble? trouble = SizeTroubleOf(entries.Count, unpacked, Total(entries.Select(entry => entry.CompressedLength)),
                freeSpace(openedOn), freeSpace(coursesDirectory), sameDisk: SameDisk(openedOn, coursesDirectory));
            if (trouble is SizeTrouble.NeedsMoreRoom) return ReferenceImport.ZipNeedsMoreRoom(zipName);
            if (trouble is not null) return ReferenceImport.ZipIsFarLargerThanACourse(zipName);
            if (entries.Count == 0) return ReferenceImport.ZipHoldsNoCourse(zipName);
            if (!NamesStayInside(entries.Select(entry => entry.FullName).ToList()) || entries.Any(entry => IsALink(entry.ExternalAttributes)))
                return ReferenceImport.ZipIsNotSafeToOpen(zipName);
            Directory.CreateDirectory(opened);
            // From the archive just checked, never the file opened a second time.
            foreach (ZipArchiveEntry entry in entries) Unpack(entry, opened, stop);
        }

        var atTheTop = Directory.EnumerateFileSystemEntries(opened)
            .Where(entry => Path.GetFileName(entry) is var name && !name.StartsWith('.') && name != FinderResourceFolder && name != MaterialsInAZip.NameInTheZip).ToList();
        int courses = atTheTop.Count(HoldsACourse);
        if (courses > 1) return ReferenceImport.ZipHoldsSeveralCourses(zipName);
        if (atTheTop.Count != 1 || courses != 1) return ReferenceImport.ZipHoldsNoCourse(zipName);
        PutPicturesBack(zipPath, zipName, opened, atTheTop[0]);
        course = atTheTop[0];
        return null;
    }

    /// <summary>The sizes added up; past what a number holds is "too many", never an error.</summary>
    internal static long Total(IEnumerable<long> sizes)
    {
        long total = 0;
        foreach (long size in sizes)
        {
            if (size > long.MaxValue - total) return long.MaxValue;
            total += size;
        }
        return total;
    }

    /// <summary>
    /// One file or folder of the zip, written inside <paramref name="opened"/>
    /// with its own date (a school year is suggested from the pages' dates). A
    /// stop is seen between two blocks, so a large film does not hold Cancel up.
    /// A character Windows allows in no name is written "_", as .NET's own unpacking does.
    /// </summary>
    private static void Unpack(ZipArchiveEntry entry, string opened, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        char[] notAllowed = Path.GetInvalidFileNameChars();
        IEnumerable<string> parts = entry.FullName.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => string.Concat(part.Select(letter => notAllowed.Contains(letter) ? '_' : letter)));
        string destination = Path.GetFullPath(Path.Combine([opened, .. parts]));
        if (entry.FullName.EndsWith('/'))
        {
            Directory.CreateDirectory(destination);
            return;
        }
        if (!destination.StartsWith(Path.GetFullPath(opened) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("a name leads outside the folder");
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using (Stream from = entry.Open())
        using (var to = new FileStream(destination, FileMode.CreateNew))
        {
            byte[] block = new byte[1_048_576];
            int read;
            while ((read = from.Read(block, 0, block.Length)) > 0)
            {
                stop.ThrowIfCancellationRequested();
                to.Write(block, 0, read);
            }
        }
        try { File.SetLastWriteTime(destination, entry.LastWriteTime.DateTime); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
    }

    private static bool HoldsACourse(string folder) => File.Exists(Path.Combine(folder, ReferenceImport.ConfigFileName));

    /// <summary>
    /// A small backup's pictures, from the store beside it, into the unpacked
    /// copy. One whose pictures cannot be put back says so in its own words; a
    /// whole zip carries no list and passes on.
    /// </summary>
    private static void PutPicturesBack(string zipPath, string zipName, string opened, string course)
    {
        SharedMediaRestore? held = null;
        try
        {
            SharedMediaStore.ForBackup(zipPath).PutPicturesBack(opened, course, currentCourseFolder: null, zipName, holding => held = holding);
            SharedMediaStore.RefuseUnlessItsMediaWasPutBack(opened, zipName);
        }
        finally { held?.End(); }
    }

    /// <summary>Removes what a zip was opened into. Never any other folder.</summary>
    public static void Remove(string? openedInto)
    {
        if (openedInto is null || !Path.GetFileName(openedInto).StartsWith(OpenedFolderPrefix, StringComparison.Ordinal)) return;
        ReferenceStaging.Remove(openedInto);
        FileStream? sign;
        lock (Gate) InUse.Remove(openedInto, out sign);
        sign?.Dispose();
    }

    // ---- What a quit or a crash left ------------------------------------------------

    private static readonly object Gate = new();

    /// <summary>The folders this copy has opened, each with a file beside it held open until the folder is removed.</summary>
    private static readonly Dictionary<string, FileStream> InUse = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The file that says a folder is in use, held by this process alone. The
    /// system lets it go and deletes it when the process ends, however it
    /// ends, so no process number is read and none can be mistaken.
    /// </summary>
    private static FileStream TakeTheSign(string opened) =>
        new(opened + ".in-use", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    /// <summary>Said BEFORE the folder is made, so a sweep in another copy never finds one without it.</summary>
    private static void SayInUse(string opened)
    {
        FileStream sign = TakeTheSign(opened);
        lock (Gate) InUse[opened] = sign;
    }

    /// <summary>
    /// Removes the opened folders no live copy of Plantoir is using, left by a
    /// quit, a crash or a power cut while an import was up; how many went.
    /// Windows does not empty its temporary folder. Run once a launch, off the UI thread.
    /// </summary>
    public static int SweepLeftovers(string? into = null)
    {
        int swept = 0;
        List<string> found;
        try { found = Directory.EnumerateDirectories(into ?? Path.GetTempPath(), OpenedFolderPrefix + "*").ToList(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
        foreach (string folder in found)
        {
            try
            {
                using FileStream sign = TakeTheSign(folder);
                if (ReferenceStaging.Remove(folder)) swept++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // in use
        }
        return swept;
    }

    /// <summary>The mac's <c>zipTrailLine</c>: the zip by its file name, and the sentence shown.</summary>
    internal static string TrailLine(string zipName, string sentence) => $"a zip was not read for reference — {zipName} — {sentence}";

    // ---- The disk ------------------------------------------------------------------

    private static string DiskOf(string folder) => Path.GetPathRoot(Path.GetFullPath(folder)) ?? "";

    private static bool SameDisk(string first, string second) => string.Equals(DiskOf(first), DiskOf(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>The room of a disk that will not say how much it has (null in <c>sizeCases</c>; ruling 209.24O).</summary>
    internal const long RoomNotSaid = long.MaxValue;

    /// <summary>Free room for this account; a disk that cannot say (a network path) stops nothing here: the copy's own refusal does.</summary>
    private static long FreeBytes(string folder)
    {
        try { return new DriveInfo(DiskOf(folder)).AvailableFreeSpace; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return RoomNotSaid; }
    }
}
