using System.IO.Compression;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>What a teacher is told of one course's materials.</summary>
/// <param name="Course">The course as a teacher reads it.</param>
public sealed record MaterialsTold(string Course, MaterialsNews News);

/// <summary>
/// The materials of the courses an Undo or a Redo brought back (#1257;
/// <c>course-management.json</c> → <c>backups.materials.afterUndo</c>; the mac's
/// <c>MaterialsAfterUndo</c>). A step says nothing of a materials folder it did
/// not make, so one deleted since, on the strength of the copy in the archive,
/// is put back here, by a restore's own rule.
/// </summary>
/// <remarks>It never changes, so any thread may read it. What puts materials back runs off the window's thread.</remarks>
public sealed class MaterialsAfterUndo
{
    private readonly UndoStep _step;
    private readonly bool _backward;

    public string WorkingFolder { get; }

    public IReadOnlyList<MaterialsTold> Told { get; }

    /// <summary>The courses whose materials could not be put back, as a teacher reads them. Plantoir still has the copy, and the same can be tried again.</summary>
    public IReadOnlyList<string> NotPutBack { get; }

    private MaterialsAfterUndo(UndoStep step, bool backward, string workingFolder, IReadOnlyList<MaterialsTold> told, IReadOnlyList<string> notPutBack)
    {
        _step = step;
        _backward = backward;
        WorkingFolder = workingFolder;
        Told = told;
        NotPutBack = notPutBack;
    }

    // ---- Putting them back -------------------------------------------------------------

    /// <summary>
    /// Puts back the materials of every course the move brought back, from the
    /// zip that holds the course. A folder that is there is kept. What cannot be
    /// put back stays in that zip, which is then never deleted
    /// (<see cref="UndoHeldByZip.ReleaseZipsInTheHeldPlace"/>). Null when there is
    /// nothing to say. The caller holds the courses.
    /// </summary>
    internal static MaterialsAfterUndo? PutBack(UndoStep step, bool backward, string workingFolder)
    {
        var told = new List<MaterialsTold>();
        var notPutBack = new List<string>();
        foreach (UndoOp op in step.Ops)
        {
            if (op.Kind != (backward ? UndoOp.RemoveTree : UndoOp.CreateTree) || op.HeldBy is not { } heldBy) continue;
            if (op.Path is not { } path || !IsACoursesPlace(path)) continue;
            string course = UndoDoor.FullPath(workingFolder, path);
            // Where the zip is once the step has moved this way.
            string zip = UndoDoor.FullPath(workingFolder, UndoHeldByZip.ZipReadAt(step, heldBy, backward: !backward));
            // Another change since has put it back in Archived.
            if (!File.Exists(zip)) zip = UndoDoor.FullPath(workingFolder, heldBy.Zip);
            if (!Directory.Exists(course) || !MaterialsInAZip.AreIn(zip)) continue;
            string name = ReferenceCourse.KeptOnDisk(course) ?? Path.GetFileName(course);
            try
            {
                if (PutBackOne(zip, course) is { } news) told.Add(new MaterialsTold(name, news));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                notPutBack.Add(name);
            }
        }
        return told.Count == 0 && notPutBack.Count == 0 ? null : new MaterialsAfterUndo(step, backward, workingFolder, told, notPutBack);
    }

    /// <summary>Whether a path in the working folder is a course's own folder.</summary>
    internal static bool IsACoursesPlace(string path) => path.Split('/') is ["courses", { Length: > 0 }];

    private static MaterialsNews? PutBackOne(string zip, string course)
    {
        MaterialsFolder.Location recorded = MaterialsFolder.LocationOf(course);
        if (Directory.Exists(recorded.Path)) return null;
        string code = Path.GetFileName(course);
        string staging = CourseRestorer.NewArchivedStaging(Path.GetDirectoryName(course)!);
        try
        {
            CourseRestorer.MakeStagingThatIsSwept(staging, code, Path.GetFileName(zip));
            string unpacked = Path.Combine(staging, RestoreSwap.UnpackName);
            Unpack(zip, unpacked);
            // The course's record alone stands for the unpacked course.
            string payload = Path.Combine(unpacked, code);
            if (recorded.IsRecorded) MaterialsComingBack.Record(recorded.Path, payload);
            if (MaterialsComingBack.Plan(payload, course) is not { } materials) return null;
            materials.Put();
            if (materials.IsInstead)
            {
                try { MaterialsComingBack.Record(Path.GetFileName(materials.Place), course); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    materials.TakeAway();
                    throw;
                }
            }
            return materials.News;
        }
        finally { RestoreSwap.RemoveStaging(staging); }
    }

    /// <summary>Only the materials: the course is there already, and the disk may have little room.</summary>
    private static void Unpack(string zipPath, string into)
    {
        string root = Path.Combine(Path.GetFullPath(into), MaterialsInAZip.NameInTheZip);
        Directory.CreateDirectory(root);
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            if (!MaterialsInAZip.IsAmongThem(name)) continue;
            string target = Path.GetFullPath(Path.Combine(into, name));
            if (MaterialsFolder.PartsUnder(root, target) is null) throw new IOException("an entry would land outside the folder it is unpacked into");
            bool isAFolder = name.EndsWith('/') || name == MaterialsInAZip.NameInTheZip;
            Directory.CreateDirectory(isAFolder ? target : Path.GetDirectoryName(target)!);
            if (isAFolder) continue;
            entry.ExtractToFile(target, overwrite: false);
            MaterialsInAZip.CheckItIsWhole(entry, target);
        }
    }

    // ---- Try Again ---------------------------------------------------------------------

    /// <summary>
    /// Try Again under the alert that says the materials could not be put back:
    /// those alone, with the courses held as the move held them, off the
    /// caller's thread. The same is said again when one of them is at work.
    /// Null when there is nothing more to say.
    /// </summary>
    public Task<MaterialsAfterUndo?> TryAgain() => Task.Run(PutBackAgain);

    private MaterialsAfterUndo? PutBackAgain()
    {
        IReadOnlyList<UndoStepLease> leases = UndoStepLease.Of(_step, WorkingFolder);
        using UndoHeldLeases held = UndoHeldLeases.Take(leases);
        if (UndoLeaseCheck.IsAnyHeld(leases, UndoHoldsInThisCopy.Now(excluding: leases)))
            return new MaterialsAfterUndo(_step, _backward, WorkingFolder, [], NotPutBack);
        return PutBack(_step, _backward, WorkingFolder);
    }

    // ---- What is said ------------------------------------------------------------------

    // course-management.json → backups.materials.wording.notPutBack
    private const string TitleTemplate = "The materials of {CODES} could not be put back.";
    private const string OneTemplate = "{CODE} is restored, and Plantoir still has a copy of its materials.";
    private const string SeveralTemplate = "{CODES} are restored, and Plantoir still has a copy of their materials.";
    private const string WhatToDo = "Make room on the disk, then try again.";

    public static string NotPutBackTitle(IReadOnlyList<string> courses) =>
        TitleTemplate.Replace("{CODES}", RestoreWholeCourseWording.ListOf(courses));

    public static IReadOnlyList<string> NotPutBackParagraphs(IReadOnlyList<string> courses) =>
    [
        courses.Count == 1 ? OneTemplate.Replace("{CODE}", courses[0]) : SeveralTemplate.Replace("{CODES}", RestoreWholeCourseWording.ListOf(courses)),
        WhatToDo,
    ];
}
