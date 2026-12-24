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
    public sealed record Outcome(string? CourseFolder, string? OpenedInto, string? Refusal);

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

    /// <summary>Opens a zip for the import. Run it OFF the UI thread.</summary>
    /// <param name="coursesDirectory">Where the course will be copied, for the room it needs there.</param>
    /// <param name="into">The system's temporary folder; a test's own in a test.</param>
    /// <param name="freeSpace">The free room on a folder's disk; a test's own in a test.</param>
    public static Outcome Open(string zipPath, string coursesDirectory, string? into = null, Func<string, long>? freeSpace = null)
    {
        string zipName = Path.GetFileName(zipPath);
        string opened = Path.Combine(into ?? Path.GetTempPath(), OpenedFolderPrefix + Guid.NewGuid().ToString("D"));
        string? refusal;
        string? course = null;
        try { refusal = OpenInto(opened, zipPath, zipName, coursesDirectory, freeSpace ?? FreeBytes, out course); }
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
    private static string? OpenInto(string opened, string zipPath, string zipName, string coursesDirectory, Func<string, long> freeSpace, out string? course)
    {
        course = null;
        using (ZipArchive zip = ZipFile.OpenRead(zipPath))
        {
            var entries = zip.Entries;
            long unpacked = entries.Sum(entry => entry.Length);
            string openedOn = Path.GetDirectoryName(opened)!;
            SizeTrouble? trouble = SizeTroubleOf(entries.Count, unpacked, entries.Sum(entry => entry.CompressedLength),
                freeSpace(openedOn), freeSpace(coursesDirectory), sameDisk: SameDisk(openedOn, coursesDirectory));
            if (trouble is SizeTrouble.NeedsMoreRoom) return ReferenceImport.ZipNeedsMoreRoom(zipName, ReferenceImport.Size(unpacked));
            if (trouble is not null) return ReferenceImport.ZipIsFarLargerThanACourse(zipName);
            if (entries.Count == 0) return ReferenceImport.ZipHoldsNoCourse(zipName);
            if (!NamesStayInside(entries.Select(entry => entry.FullName).ToList()) || entries.Any(entry => IsALink(entry.ExternalAttributes)))
                return ReferenceImport.ZipIsNotSafeToOpen(zipName);
            Directory.CreateDirectory(opened);
            ZipFile.ExtractToDirectory(zipPath, opened);
        }

        var atTheTop = Directory.EnumerateFileSystemEntries(opened)
            .Where(entry => Path.GetFileName(entry) is var name && !name.StartsWith('.') && name != FinderResourceFolder).ToList();
        int courses = atTheTop.Count(HoldsACourse);
        if (courses > 1) return ReferenceImport.ZipHoldsSeveralCourses(zipName);
        if (atTheTop.Count != 1 || courses != 1) return ReferenceImport.ZipHoldsNoCourse(zipName);
        PutPicturesBack(zipPath, zipName, opened, atTheTop[0]);
        course = atTheTop[0];
        return null;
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
    }

    /// <summary>The mac's <c>zipTrailLine</c>: the zip by its file name, and the sentence shown.</summary>
    internal static string TrailLine(string zipName, string sentence) => $"a zip was not read for reference — {zipName} — {sentence}";

    // ---- The disk ------------------------------------------------------------------

    private static string DiskOf(string folder) => Path.GetPathRoot(Path.GetFullPath(folder)) ?? "";

    private static bool SameDisk(string first, string second) => string.Equals(DiskOf(first), DiskOf(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>Free room for this account; a disk that cannot say (a network path) stops nothing here: the copy's own refusal does.</summary>
    private static long FreeBytes(string folder)
    {
        try { return new DriveInfo(DiskOf(folder)).AvailableFreeSpace; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return long.MaxValue; }
    }
}
