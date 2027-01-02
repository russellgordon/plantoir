using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>A working folder with the course ICS3U, whose materials are where a test records them (#1257).</summary>
public abstract class MaterialsFixture : IDisposable
{
    protected const string Code = "ICS3U";

    protected readonly string Root = RunOwnedTempFolders.Create("plantoir-materials-zip-");

    protected string Folder => Path.Combine(Root, "wf");
    protected string Courses => Path.Combine(Folder, "courses");
    protected string Place => Path.Combine(Courses, Code);
    protected string Outside => Path.Combine(Root, "outside");
    protected string Backups => Path.Combine(Courses, "_backups", Code);
    protected string HeldPlace => Path.Combine(Courses, "_backups", ".plantoir-undo-held");

    /// <summary>The folder the course has from the start.</summary>
    protected string Materials => Path.Combine(Folder, "ICS3U Materials");

    protected static JsonObject Contract =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["materials"]!.AsObject();

    protected static JsonObject Wording => Contract["wording"]!.AsObject();

    protected MaterialsFixture()
    {
        CourseActivity.Reset();
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(Root, "activity.txt"));
        ObsidianFigureAddOns.CarriedPathForTesting.Value = ObsidianFigureAddOnsTests.VendorCarried;
        Directory.CreateDirectory(Outside);
        Directory.CreateDirectory(Path.Combine(Courses, ".internal"));
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "");
        MakeTheCourse(Code);
    }

    public void Dispose()
    {
        CourseActivity.Reset();
        ObsidianFigureAddOns.CarriedPathForTesting.Value = null;
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(Root, recursive: true); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    protected void MakeTheCourse(string code)
    {
        Write(Path.Combine(Courses, code, "course_config.json"), "{\n  \"course_code\" : \"" + code + "\",\n  \"section_numbers\" : [1]\n}\n");
        Write(Path.Combine(Courses, code, "section1", "index.md"), "# Section 1\n");
    }

    protected static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>What an assistant records for the course, as it would write it.</summary>
    protected void Record(string folder, string code = Code) =>
        Write(MaterialsFolder.FilePath(Path.Combine(Courses, code)), new JsonObject { ["folder"] = folder }.ToJsonString());

    protected Course TheCourse(string code = Code) => ScheduledRun.ReadCourse(Folder, code)!;

    protected List<Course> TheCourses() => ScheduledRun.ReadCourse(Folder, Code) is { } course ? [course] : [];

    private protected UndoForThisProcess List(string name = "undo") => new(Path.Combine(Root, "state", name), _ => { });

    protected List<string> InArchived()
    {
        var names = new List<string>();
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder)) names.Add(Path.GetFileName(item.FilePath));
        return names;
    }

    protected ArchivedItem Archived(string path)
    {
        foreach (ArchivedItem item in Workspace.FindArchivedItems(Folder))
            if (string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) return item;
        throw new Xunit.Sdk.XunitException("not in Archived: " + path);
    }

    /// <summary>A folder on a drive letter this computer does not have.</summary>
    protected static string FolderOnADriveThatIsAway(string name)
    {
        var inUse = new HashSet<char>();
        foreach (string drive in Directory.GetLogicalDrives()) inUse.Add(char.ToUpperInvariant(drive[0]));
        for (char letter = 'Z'; letter > 'C'; letter--)
            if (!inUse.Contains(letter)) return letter + @":\" + name;
        throw new Xunit.Sdk.XunitException("every drive letter is in use");
    }

    protected static string Spelled(JsonNode? text, string folder = "", string file = "") =>
        text!.ToString().Replace("{CODE}", Code).Replace("{CODES}", Code).Replace("{FOLDER}", folder).Replace("{FILE}", file);

    protected static List<string> Paragraphs(JsonNode? list, string folder = "", string file = "")
    {
        var said = new List<string>();
        foreach (JsonNode? one in list!.AsArray()) said.Add(Spelled(one, folder, file));
        return said;
    }
}
