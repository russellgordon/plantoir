using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Models;

/// <summary>
/// The folder where an assistant puts the materials it is asked to make for a
/// course (#1257; <c>app-rules.json</c> → <c>configurationRules.materialsFolderRow</c>;
/// the mac's <c>MaterialsFolder</c>).
/// </summary>
/// <remarks>
/// The value has one home: the file the assistants' handouts skill reads and
/// writes, <c>file-formats.json</c> → <c>handoutsFolder</c>. Nothing here keeps
/// a copy, so any thread may call any member.
/// </remarks>
public static class MaterialsFolder
{
    /// <param name="Path">The folder's full path.</param>
    /// <param name="IsRecorded">False for the default, before the first material is made in it.</param>
    public sealed record Location(string Path, bool IsRecorded);

    private static readonly JsonSerializerOptions Written = new()
    {
        WriteIndented = true,
        // A folder's name is read as it is spelled, accents and quotes included.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ---- Where it is -----------------------------------------------------------------

    public static string FilePath(string courseDirectory) =>
        Path.Combine(courseDirectory, ".internal", "handouts", "handouts.json");

    /// <summary>The working folder of a course: the folder that holds <c>courses</c>.</summary>
    internal static string WorkingFolderOf(string courseDirectory)
    {
        string course = Path.TrimEndingDirectorySeparator(Path.GetFullPath(courseDirectory));
        string courses = Path.GetDirectoryName(course) ?? course;
        return Path.GetDirectoryName(courses) ?? courses;
    }

    /// <summary>
    /// The folder a course has from the start, in the working folder beside
    /// <c>courses</c>. Only an assistant makes it, with the first material.
    /// </summary>
    public static Location DefaultLocation(string courseDirectory)
    {
        string code = Path.GetFileName(Path.TrimEndingDirectorySeparator(courseDirectory));
        return new Location(Path.Combine(WorkingFolderOf(courseDirectory), code + " Materials"), IsRecorded: false);
    }

    /// <summary>The folder this course uses now. It may not be on the disk.</summary>
    /// <param name="recordedIn">A copy of the course whose record is read instead: one unpacked from an archive, before it goes to <paramref name="courseDirectory"/>.</param>
    public static Location LocationOf(string courseDirectory, string? recordedIn = null) =>
        Located(FolderIn(Remembered(recordedIn ?? courseDirectory)), courseDirectory);

    /// <summary>The same for a course whose record is this text, read from a zip of it.</summary>
    internal static Location LocationRecordedAs(string? record, string courseDirectory) => Located(FolderIn(Parsed(record)), courseDirectory);

    private static Location Located(string recorded, string courseDirectory)
    {
        if (recorded.Length == 0) return DefaultLocation(courseDirectory);
        string spelled = recorded.Replace('/', Path.DirectorySeparatorChar);
        // A full path is used as it is, one a Mac wrote included.
        if (Path.IsPathRooted(spelled)) return new Location(spelled, IsRecorded: true);
        return new Location(Path.Combine(WorkingFolderOf(courseDirectory), spelled), IsRecorded: true);
    }

    /// <summary>
    /// What is written for a folder chosen: from the working folder, with /
    /// between names, when it is in there, so that it moves with the courses.
    /// </summary>
    public static string RecordFor(string chosen, string courseDirectory) =>
        PartsUnder(WorkingFolderOf(courseDirectory), chosen) is { Count: > 0 } parts ? string.Join('/', parts) : chosen;

    /// <summary>
    /// The names that lead from <paramref name="folder"/> to
    /// <paramref name="path"/>: none when they are the same place, null when
    /// the path is not in the folder. The disk is not asked.
    /// </summary>
    internal static IReadOnlyList<string>? PartsUnder(string folder, string path)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (string.Equals(root, full, StringComparison.OrdinalIgnoreCase)) return [];
        // The top folder of a drive keeps its separator when it is trimmed.
        string start = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        if (!full.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return null;
        return full[start.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
    }

    // ---- The row -----------------------------------------------------------------------

    /// <summary>
    /// Whether a course's page has the row: with an assistant to make the
    /// materials, or with a folder one has recorded, which is copied with the
    /// course and can keep it from being archived. One rule for every course,
    /// one kept for reference too (ruling 383).
    /// </summary>
    public static bool RowIsShown(Location location, bool anAssistantIsInstalled) =>
        anAssistantIsInstalled || location.IsRecorded;

    /// <summary>
    /// How the row reads. <paramref name="usual"/> is how the deploy folder's
    /// rule draws the same folder; a default that was never made is not
    /// missing. <paramref name="hold"/> is why the course, called
    /// <paramref name="course"/>, cannot be copied with the folder.
    /// </summary>
    public static DeployFolderRow Row(Location location, DeployFolderRow.Trail usual, MaterialsHold hold, string course)
    {
        if (hold != MaterialsHold.None)
        {
            return new DeployFolderRow(location.Path,
                hold == MaterialsHold.DriveIsNotConnected ? DeployFolderRow.Trail.Questioned : DeployFolderRow.Trail.Plain,
                MaterialsHolds.RowLine(hold, course));
        }
        // None: a full path of another computer's, which names no place on this one.
        if (location.IsRecorded && usual != DeployFolderRow.Trail.Plain)
            return new DeployFolderRow(location.Path, DeployFolderRow.Trail.Questioned, CourseSettingsWording.MaterialsFolderGone);
        return new DeployFolderRow(location.Path, DeployFolderRow.Trail.Plain, null);
    }

    // ---- Choosing one ------------------------------------------------------------------

    /// <summary>
    /// Why the chooser refuses a folder, or null. Windows' chooser cannot grey
    /// one, so it says this and stays open (<c>materialsFolderRow.chooser</c>).
    /// </summary>
    public static string? ChoiceProblem(string path, string workingFolder)
    {
        if (PartsUnder(Path.Combine(workingFolder, "courses"), path) is not null) return CourseSettingsWording.MaterialsFolderInsideACourse;
        if (PartsUnder(path, workingFolder) is not null) return CourseSettingsWording.MaterialsFolderHoldsTheCourses;
        return CourseConfiguration.DeployFolderProblem(path);
    }

    /// <summary>Where the chooser opens: at the folder that holds the one in use, or at the working folder when that is gone. Asks the disk.</summary>
    public static string StartingFolder(string courseDirectory)
    {
        string? holder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(LocationOf(courseDirectory).Path));
        return holder is not null && Directory.Exists(holder) ? holder : WorkingFolderOf(courseDirectory);
    }

    /// <summary>
    /// Remembers <paramref name="path"/> as one step on the Undo list, off the
    /// caller's thread, and leaves the trail's line. A failure is tried once
    /// more (<c>savingSettings.whenAChangeIsWritten</c>). Nothing when it is
    /// the course's folder already.
    /// </summary>
    public static Task<SettingWriteResult> ChooseAsync(string path, Course course, DateOnly day) =>
        Task.Run(() => Choose(path, course, day, null, null));

    internal static SettingWriteResult Choose(string path, Course course, DateOnly day, UndoForThisProcess? undo, UndoDoor? door)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (!Record(path, course, day, undo, door)) return new SettingWriteResult.Saved();
                ActivityTrail.Note(ActivityTrail.Event.SettingsSaved, course.Code + " — chose the folder for materials");
                return new SettingWriteResult.Saved();
            }
            catch (UndoStepCouldNotFinishException couldNotFinish)
            {
                NoteNotSaved(course, "stopped part way, offered to put back");
                return new SettingWriteResult.CouldNotFinish(new SettingPutBackOffer(couldNotFinish.Seq, "course settings", null));
            }
            catch (UndoStepAnotherChangeException another)
            {
                NoteNotSaved(course, another.Message);
                return new SettingWriteResult.Refused(RefusedForAnotherChange.Said(
                    RefusedForAnotherChange.SaveCourseSettings(ReferenceCourse.ShownCode(course), another.ListIsBusy)));
            }
            catch (Exception error) when (error is not UndoStepStoppedByATestException)
            {
                // One closed without the change is never tried again: its file was changed by hand.
                if (attempt < 2 && error is not UndoStepNotMadeException) continue;
                NoteNotSaved(course, "tried twice — " + error.Message);
                return new SettingWriteResult.NotWritten();
            }
        }
    }

    /// <summary>One try. False when the folder is the course's already, and nothing is written.</summary>
    private static bool Record(string path, Course course, DateOnly day, UndoForThisProcess? undo, UndoDoor? door)
    {
        // Removed or renamed meanwhile: writing would bring a nearly empty course back.
        if (!File.Exists(course.ConfigFilePath)) throw new FileNotFoundException("the course is not there any more");
        string directory = course.DirectoryPath;
        if (PartsUnder(LocationOf(directory).Path, path) is { Count: 0 }) return false;
        JsonObject values = Remembered(directory);
        values["folder"] = RecordFor(path, directory);
        values["recorded"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // What the teacher told an assistant was about the folder before.
        values.Remove("teacherSaid");
        string file = FilePath(directory);
        // A reference course an earlier version locked has this file locked
        // too; now it never is (ReferenceLock.NeverLockedFiles).
        if (OperatingSystem.IsWindows() && File.Exists(file) && ReferenceLock.IsLocked(file)) ReferenceLock.Unlock(file);
        var step = new UndoActionStep(new UndoStepMaker("sheet", CourseConfiguration.SaveCourseSettingsActionKey),
                                      WorkingFolderOf(directory), course.Code, section: null, holds: "course", undo: undo, door: door);
        step.WriteBytes(file, Encoding.UTF8.GetBytes(values.ToJsonString(Written)));
        step.Make();
        return true;
    }

    private static void NoteNotSaved(Course course, string why) =>
        ActivityTrail.Note(ActivityTrail.Event.SettingsCouldNotBeSaved,
                           "could not save the folder for materials of " + course.Code + " — " + why);

    /// <summary>What the file holds, its other keys included; empty when there is none, or it is not one JSON object.</summary>
    private static JsonObject Remembered(string courseDirectory)
    {
        try { return Parsed(File.ReadAllText(FilePath(courseDirectory))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return new JsonObject(); }
    }

    private static JsonObject Parsed(string? record)
    {
        if (record is null) return new JsonObject();
        try { return JsonNode.Parse(record) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    private static string FolderIn(JsonObject values) =>
        values["folder"] is JsonValue value && value.TryGetValue(out string? folder) ? folder : "";
}
