using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>What a teacher is told of a course's materials when it has come back (the mac's <c>MaterialsNews</c>).</summary>
/// <param name="Folder">The folder to show in File Explorer.</param>
/// <param name="ArchiveIsKept">
/// True: their folder was there and was kept, and the archive holds files that
/// are not in it, or other versions, so it stays in Archived. False: their own
/// place could not be made, and they are in this new folder.
/// </param>
public sealed record MaterialsNews(string Folder, bool ArchiveIsKept)
{
    public string Sentence => ArchiveIsKept
        ? RestoreWholeCourseWording.MaterialsArchiveKept(Path.GetFileName(Folder))
        : RestoreWholeCourseWording.MaterialsPutInstead(Path.GetFileName(Folder));
}

/// <summary>
/// The materials an unpacked zip holds, coming back with their course (#1257;
/// <c>course-management.json</c> → <c>backups.materials.restore</c>; the mac's
/// <c>MaterialsComingBack</c>): to the folder the course records, when none is
/// there; when that place cannot be made, to a new folder in the working
/// folder, which the course then records (<c>restoreInstead</c>).
/// </summary>
/// <remarks>Used by one restore, on one thread at a time.</remarks>
internal sealed class MaterialsComingBack
{
    /// <summary>Where the zip was unpacked.</summary>
    internal string StagedFolder { get; }

    internal string Place { get; }

    /// <summary>A place outside the working folder cannot be named by an Undo step: the folder then stays when the restore is undone.</summary>
    internal bool IsInsideTheWorkingFolder { get; }

    /// <summary>True when the place recorded could not be made. The unpacked course then records this one, and is not as its zip holds it.</summary>
    internal bool IsInstead { get; }

    internal MaterialsNews? News => IsInstead ? new MaterialsNews(Place, ArchiveIsKept: false) : null;

    /// <summary>The listing of what was put there, so that only that is ever taken away again.</summary>
    private string? _putThere;

    /// <summary>The folders made to hold it, the innermost first.</summary>
    private readonly List<string> _foldersMade = [];

    private MaterialsComingBack(string stagedFolder, string place, bool isInsideTheWorkingFolder, bool isInstead)
    {
        StagedFolder = stagedFolder;
        Place = place;
        IsInsideTheWorkingFolder = isInsideTheWorkingFolder;
        IsInstead = isInstead;
    }

    // ---- Where they go -----------------------------------------------------------------

    private static string StagedBeside(string payload) =>
        Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(payload))!, MaterialsInAZip.NameInTheZip);

    /// <summary>
    /// Decides where they go. Null when the zip holds none, or their folder is
    /// there: it is kept as it is, newer work included. One that goes outside
    /// the working folder is there when this returns, because only putting it
    /// there tells whether it can be. One that goes inside waits for the step,
    /// or for <see cref="Put"/>.
    /// </summary>
    /// <param name="payload">The course as it was unpacked.</param>
    /// <param name="courseDirectory">Where the course goes.</param>
    /// <param name="taken">The places other courses' materials go to in the same step.</param>
    internal static MaterialsComingBack? Plan(string payload, string courseDirectory, IReadOnlyList<string>? taken = null)
    {
        taken ??= [];
        string staged = StagedBeside(payload);
        if (!Directory.Exists(staged)) return null;
        string recorded = MaterialsFolder.LocationOf(courseDirectory, recordedIn: payload).Path;
        if (Directory.Exists(recorded)) return null;
        bool holdsATakenPlace = false;
        foreach (string other in taken)
        {
            // Courses that share a folder: it comes back once.
            if (MaterialsFolder.PartsUnder(other, recorded) is not null) return null;
            if (MaterialsFolder.PartsUnder(recorded, other) is not null) holdsATakenPlace = true;
        }
        string workingFolder = MaterialsFolder.WorkingFolderOf(courseDirectory);
        bool isAroundTheCourses = MaterialsFolder.PartsUnder(recorded, workingFolder) is not null
                                  || MaterialsFolder.PartsUnder(Path.Combine(workingFolder, "courses"), recorded) is not null;
        if (!holdsATakenPlace && !isAroundTheCourses && CanBeMade(recorded))
        {
            bool isInside = MaterialsFolder.PartsUnder(workingFolder, recorded) is not null;
            var materials = new MaterialsComingBack(staged, recorded, isInside, isInstead: false);
            if (isInside) return materials;
            try
            {
                materials.Put();
                return materials;
            }
            // Put in the working folder instead, below.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        string instead = FreePlace(Path.GetFileName(Path.TrimEndingDirectorySeparator(courseDirectory)), workingFolder, taken);
        Record(Path.GetFileName(instead), payload);
        return new MaterialsComingBack(staged, instead, isInsideTheWorkingFolder: true, isInstead: true);
    }

    /// <summary>
    /// The folder that was there and is kept, when the zip holds a file that is
    /// not in it, or another version of one; null when nothing would be lost
    /// with the zip. <paramref name="comingBack"/> are the materials of other
    /// courses in the same step: a folder not there yet comes from one of them.
    /// </summary>
    internal static string? FolderKept(string payload, string courseDirectory, IReadOnlyList<MaterialsComingBack>? comingBack = null)
    {
        string staged = StagedBeside(payload);
        if (!Directory.Exists(staged)) return null;
        string recorded = MaterialsFolder.LocationOf(courseDirectory, recordedIn: payload).Path;
        string willHold = recorded;
        if (!Directory.Exists(recorded))
        {
            foreach (MaterialsComingBack other in comingBack ?? [])
                if (MaterialsFolder.PartsUnder(other.Place, recorded) is { } parts) willHold = Path.Combine([other.StagedFolder, .. parts]);
        }
        return HoldsMore(staged, willHold, orDiffers: true) ? recorded : null;
    }

    /// <summary>Whether <paramref name="copy"/> holds a file that <paramref name="folder"/> does not: none at that place in it, or, when <paramref name="orDiffers"/>, another one. True when it cannot be told.</summary>
    internal static bool HoldsMore(string copy, string folder, bool orDiffers)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(copy))
            {
                string there = Path.Combine(folder, Path.GetFileName(file));
                if (!File.Exists(there) || (orDiffers && !IsTheSame(file, there))) return true;
            }
            foreach (string sub in Directory.EnumerateDirectories(copy))
                if (HoldsMore(sub, Path.Combine(folder, Path.GetFileName(sub)), orDiffers)) return true;
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; }
    }

    private static bool IsTheSame(string first, string second)
    {
        using var one = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var two = new FileStream(second, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return one.Length == two.Length && HoldTheSame(one, two);
    }

    internal static bool HoldTheSame(Stream one, Stream two)
    {
        byte[] left = new byte[81_920], right = new byte[81_920];
        while (true)
        {
            int read = one.ReadAtLeast(left, left.Length, throwOnEndOfStream: false);
            int beside = two.ReadAtLeast(right, right.Length, throwOnEndOfStream: false);
            if (!left.AsSpan(0, read).SequenceEqual(right.AsSpan(0, beside))) return false;
            if (read == 0) return true;
        }
    }

    /// <summary>
    /// Whether a folder can be made at <paramref name="path"/>: nothing is
    /// there, and the nearest thing above it is a folder. Whether that takes a
    /// new one is found by <see cref="Put"/>. A full path a Mac wrote names no
    /// place on this computer, and would be made on the drive in use.
    /// </summary>
    private static bool CanBeMade(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Path.Exists(path)) return false;
        string? above = Path.GetDirectoryName(path);
        while (above is not null && !Path.Exists(above)) above = Path.GetDirectoryName(above);
        return above is not null && Directory.Exists(above);
    }

    /// <summary>"ICS3U Materials" in the working folder, or the next name that is free: "ICS3U Materials 2".</summary>
    private static string FreePlace(string courseName, string workingFolder, IReadOnlyList<string> taken)
    {
        string name = courseName + " Materials";
        string place = Path.Combine(workingFolder, name);
        for (int number = 2; Path.Exists(place) || taken.Contains(place, StringComparer.OrdinalIgnoreCase); number++)
            place = Path.Combine(workingFolder, name + " " + number);
        return place;
    }

    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Writes <paramref name="folder"/> as the record of a course that is
    /// coming back, with no step of its own: one unpacked from a zip, not yet
    /// in its place (the mac's <c>record(_:inTheCourseAt:)</c>).
    /// </summary>
    internal static void Record(string folder, string copy)
    {
        string file = MaterialsFolder.FilePath(copy);
        JsonObject values;
        try { values = JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? new JsonObject(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { values = new JsonObject(); }
        values["folder"] = folder;
        values.Remove("teacherSaid");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, values.ToJsonString(Written));
    }

    // ---- The step ----------------------------------------------------------------------

    /// <summary>What holds them in a step whose zip ends at <paramref name="zip"/>, named from the working folder.</summary>
    internal static JsonObject HeldBy(string zip, JsonObject identity) => new()
    {
        ["zip"] = zip, ["identity"] = identity, ["inZip"] = MaterialsInAZip.NameInTheZip,
    };

    /// <summary>Their own op in a step that is written by hand (Restore from Backup); null for a place outside the working folder.</summary>
    internal (JsonObject Op, byte[] Listing)? Op(string workingFolder, string zip, JsonObject identity)
    {
        if (!IsInsideTheWorkingFolder) return null;
        string path = CourseArchiver.RelativeTo(workingFolder, Place);
        if (UndoTreeReading.Read(StagedFolder, UndoListingRules.ForPlace(path)) is not UndoTreeReading.Tree tree)
        {
            var refusal = new UndoRefusal(UndoRefusalKind.CannotTellNow, Path.GetFileName(Place));
            throw new UndoStepRefusedException(refusal, "the materials could not be listed");
        }
        return (new JsonObject
        {
            ["kind"] = UndoOp.CreateTree, ["path"] = path, ["listingSha"] = tree.Listing.Sha,
            ["blobs"] = new JsonArray(tree.Listing.Sha), ["heldBy"] = HeldBy(zip, identity),
        }, tree.Listing.Bytes);
    }

    // ---- Putting them there ------------------------------------------------------------

    private void MakeTheFoldersAbove()
    {
        string holder = Path.GetDirectoryName(Place)!;
        for (string? above = holder; above is not null && !Path.Exists(above); above = Path.GetDirectoryName(above)) _foldersMade.Add(above);
        Directory.CreateDirectory(holder);
    }

    /// <summary>Puts them at their place. When it throws, nothing is there.</summary>
    /// <param name="byCopying">For a test: the way to another disk, on this one.</param>
    internal void Put(bool byCopying = false)
    {
        if (_putThere is not null) return;
        try
        {
            MakeTheFoldersAbove();
            if (!byCopying && string.Equals(Path.GetPathRoot(StagedFolder), Path.GetPathRoot(Place), StringComparison.OrdinalIgnoreCase))
            {
                // Never replaces anything.
                Directory.Move(StagedFolder, Place);
            }
            else
            {
                CopyToItsPlace();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            TakeAwayTheFoldersMade();
            throw;
        }
        _putThere = ListingOf(Place);
    }

    /// <summary>Another disk: copied beside its place first, so that the place never holds half of it.</summary>
    private void CopyToItsPlace()
    {
        string copy = Path.Combine(Path.GetDirectoryName(Place)!, CopyPrefix + Guid.NewGuid().ToString("N"));
        string staging = Path.GetDirectoryName(Path.GetDirectoryName(StagedFolder)!)!;
        try
        {
            File.WriteAllText(Path.Combine(staging, CopyNoteName), copy);
            CopyFolder(StagedFolder, copy);
            Directory.Move(copy, Place);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RemoveACopy(copy);
            throw;
        }
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.EnumerateFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (string sub in Directory.EnumerateDirectories(from)) CopyFolder(sub, Path.Combine(to, Path.GetFileName(sub)));
    }

    private static string? ListingOf(string folder) =>
        UndoTreeReading.Read(folder, UndoListingRule.EveryItem) is UndoTreeReading.Tree tree ? tree.Listing.Sha : null;

    /// <summary>Takes them away again, when the restore did not go ahead and they are still as they were put.</summary>
    internal void TakeAway()
    {
        if (_putThere is { } listing && ListingOf(Place) == listing) RemoveACopy(Place);
        _putThere = null;
        TakeAwayTheFoldersMade();
    }

    /// <summary>The same after a step of the list's own that was not made. One left part way may yet be finished, and then needs them.</summary>
    internal void TakeAway(Exception error)
    {
        if (error is UndoStepLeftPartWayException or UndoStepCouldNotFinishException or UndoStepStoppedByATestException) return;
        TakeAway();
    }

    /// <summary>Only those that are empty: a folder with anything in it is not removed.</summary>
    private void TakeAwayTheFoldersMade()
    {
        foreach (string folder in _foldersMade)
        {
            try { Directory.Delete(folder); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
        _foldersMade.Clear();
    }

    private static void RemoveACopy(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---- A copy left half made ----------------------------------------------------------

    /// <summary>
    /// Names the copy being made on another disk, in the restore's staging
    /// folder: when Plantoir is stopped during it, whoever clears that folder
    /// clears the copy too (<see cref="RestoreSwap.RemoveStaging"/>).
    /// </summary>
    internal const string CopyNoteName = "materials-copy";

    private const string CopyPrefix = ".plantoir-materials-";

    internal static void ClearACopyLeft(string staging)
    {
        string note = Path.Combine(staging, CopyNoteName);
        try
        {
            if (!File.Exists(note)) return;
            string copy = File.ReadAllText(note);
            if (Path.GetFileName(copy).StartsWith(CopyPrefix, StringComparison.Ordinal)) RemoveACopy(copy);
            File.Delete(note);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
