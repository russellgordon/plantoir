using System.Globalization;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #912 W12, the mac's 785b-4 (<c>BackupTests</c> 406 to 538 and
/// <c>SharedMediaContractTests.testNoCopyBeforeAddingAClassIsSmall</c>):
/// every caller of the backup door says why its copy is made, with no
/// default; only Back Up Now says the teacher pressed Back Up; a copy saved
/// before an action is named, listed, described and kept exactly as a
/// pressed Back Up is.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class BackupOccasionTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-occasion-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private string CoursesDir => Path.Combine(_root, "courses");

    private static string WindowsAppRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "windows-app", "Plantoir.Core");
                if (Directory.Exists(candidate)) return Path.Combine(dir.FullName, "windows-app");
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }

    // MARK: - Initializer

    public BackupOccasionTests()
    {
        Directory.CreateDirectory(CoursesDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // MARK: - Functions

    /// <summary>Every product source file of the app, the core and the MCP server, keyed by its name from windows-app/, with comments taken out.</summary>
    private static Dictionary<string, string> ProductSourcesWithoutComments()
    {
        var sources = new Dictionary<string, string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core", "Plantoir.Mcp" })
        {
            string projectDir = Path.Combine(WindowsAppRoot, project);
            foreach (string path in Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.AllDirectories))
            {
                string separator = Path.DirectorySeparatorChar.ToString();
                if (path.Contains(separator + "bin" + separator) || path.Contains(separator + "obj" + separator)) continue;
                string relative = Path.GetRelativePath(WindowsAppRoot, path).Replace('\\', '/');
                sources[relative] = WithoutComments(File.ReadAllText(path));
            }
        }
        Assert.True(sources.Count > 100, $"Only {sources.Count} product source files were found; the scan would pass vacuously.");
        return sources;
    }

    /// <summary>The text with every <c>/* */</c> block and every <c>//</c> to the line's end taken out.</summary>
    private static string WithoutComments(string text)
    {
        string withoutBlocks = Regex.Replace(text, @"/\*.*?\*/", "", RegexOptions.Singleline);
        var lines = new List<string>();
        foreach (string line in withoutBlocks.Split('\n'))
        {
            int start = line.IndexOf("//", StringComparison.Ordinal);
            if (start >= 0) lines.Add(line[..start]);
            else lines.Add(line);
        }
        return string.Join("\n", lines);
    }

    /// <summary>The files whose names end with <paramref name="fileName"/>.</summary>
    private static List<string> FilesNamed(Dictionary<string, string> sources, string fileName)
    {
        var found = new List<string>();
        foreach (string relative in sources.Keys)
        {
            if (relative.EndsWith("/" + fileName, StringComparison.Ordinal)) found.Add(relative);
        }
        return found;
    }

    /// <summary>Each call of the door (<c>BackUpCourse(</c> or the assistant's injected <c>BackUpACourse(</c>) with its arguments, to the matching close.</summary>
    private static List<string> DoorCalls(string text)
    {
        var calls = new List<string>();
        foreach (Match match in Regex.Matches(text, @"\bBackUpA?Course\("))
        {
            int depth = 0;
            int end = match.Index + match.Length - 1;
            for (int at = end; at < text.Length; at++)
            {
                if (text[at] == '(') depth++;
                if (text[at] == ')') depth--;
                if (depth == 0) { end = at; break; }
            }
            calls.Add(text[match.Index..(end + 1)]);
        }
        return calls;
    }

    private Course MakeCourse(string code)
    {
        string dir = Path.Combine(CoursesDir, code);
        Directory.CreateDirectory(Path.Combine(dir, "section1"));
        File.WriteAllText(Path.Combine(dir, "course_config.json"), $$"""{"course_code":"{{code}}","section_numbers":[1]}""");
        File.WriteAllText(Path.Combine(dir, "section1", "index.md"), "front page");
        return Workspace.DiscoverCourses(_root).First(course => course.Code == code);
    }

    /// <summary>The mac's <c>testOnlyThePressedBackUpIsTheTeachersOwnCopy</c>: only Back Up Now says the teacher pressed Back Up.</summary>
    [Fact]
    public void OnlyThePressedBackUpIsTheTeachersOwnCopy()
    {
        var sources = ProductSourcesWithoutComments();
        var saying = new List<string>();
        foreach (var (relative, text) in sources)
        {
            if (text.Contains("TeacherPressedBackUp", StringComparison.Ordinal)) saying.Add(relative);
        }
        saying.Sort(StringComparer.Ordinal);
        // BackupSpaceKeeper makes no copy: it only reads an older backup,
        // which carries no occasion, as the teacher's own unless it is small
        // (#1063, #1145).
        Assert.Equal(new[] { "Plantoir.Core/Models/BackupItem.cs", "Plantoir.Core/Models/BackupSpaceKeeper.cs", "Plantoir/Views/SidebarPane.xaml.cs" }, saying);
    }

    /// <summary>The mac's <c>testEveryActionsCopyIsPlantoirsOwn</c>, in its fix-1 form that reads code only.</summary>
    [Fact]
    public void EveryActionsCopyIsPlantoirsOwn()
    {
        var sources = ProductSourcesWithoutComments();
        foreach (string fileName in new[] { "StartOfYearDialog.cs", "UnitWordRenamer.cs", "CopyAPageDialog.cs" })
        {
            var files = FilesNamed(sources, fileName);
            Assert.True(files.Count == 1, $"{fileName}: expected one product file, found {files.Count}.");
            Assert.True(sources[files[0]].Contains("BeforeAnAction", StringComparison.Ordinal),
                $"{files[0]} makes its copy before an action but does not say BeforeAnAction.");
        }

        var passingAMaker = new List<string>();
        foreach (var (relative, text) in sources)
        {
            foreach (string call in DoorCalls(text))
            {
                if (call.Contains("new BackupMaker.", StringComparison.Ordinal)
                    || call.Contains("BackupMaker.DefaultTeacher", StringComparison.Ordinal))
                    passingAMaker.Add($"{relative}: {call}");
            }
        }
        Assert.True(passingAMaker.Count == 0, "These calls pass a maker to the backup door:\n" + string.Join("\n", passingAMaker));

        // The door has no default: a caller that forgets the occasion does not compile.
        string archiver = sources["Plantoir.Core/Models/CourseArchiver.cs"];
        Match door = Regex.Match(archiver, @"public static string BackUpCourse\(([^)]*)\)");
        Assert.True(door.Success, "The backup door's declaration was not found in CourseArchiver.cs.");
        Assert.Equal("Course course, string coursesDirectory, BackupOccasion occasion, string? replacing = null", door.Groups[1].Value.Trim());
        var otherDoors = Regex.Matches(archiver, @"public static string BackUpCourse\(");
        Assert.True(otherDoors.Count == 1, $"CourseArchiver.cs declares {otherDoors.Count} backup doors; the one that takes an occasion is the only door.");
    }

    /// <summary>
    /// The mac's <c>testACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp</c>, in its
    /// 785b-5b form: a teacher's name with the small ending. The moments are forced apart by
    /// renaming each copy to an earlier stamp of the same form, never by a sleep.
    /// </summary>
    [Fact]
    public void ACopyBeforeAnActionIsNamedListedAndKeptAsAPressedBackUp()
    {
        var course = MakeCourse("ICS3U");
        string backupsDir = CourseArchiver.BackupsDirectory(CoursesDir, "ICS3U");
        // Small since #912 W13a: the teacher's name form with the small ending, which BackupItem reads as its whole twin.
        var teachersForm = new Regex(@"^ICS3U_backup_\d{4}-\d{2}-\d{2}_\d{6}(-\d+)?_shared-media\.zip$");
        DateTime firstStamp = DateTime.Now.AddHours(-1);
        var kept = new List<string>();

        for (int copy = 0; copy < 7; copy++)
        {
            string made = CourseArchiver.BackUpCourse(course, CoursesDir, new BackupOccasion.BeforeAnAction());
            string name = Path.GetFileName(made);
            Assert.True(teachersForm.IsMatch(name), $"Copy {copy + 1} is named {name}, not a teacher's <CODE>_backup_<stamp>_shared-media.zip.");

            var item = BackupItem.From(made, "ICS3U");
            Assert.NotNull(item);
            Assert.Equal(new BackupMaker.Teacher(), item!.Maker);
            Assert.EndsWith("made by you", item.SubtitleFor(ClassNoun.Class), StringComparison.Ordinal);
            Assert.Equal(new BackupItem("ICS3U", item.BackedUpAt, made).KeptDescription,
                         item.KeptDescription);

            for (int earlier = 0; earlier < kept.Count; earlier++)
                Assert.True(File.Exists(kept[earlier]), $"Copy {earlier + 1} was pruned after copy {copy + 1}.");

            string earlierName = CourseArchiver.TimestampedName("ICS3U_backup", firstStamp.AddMinutes(copy));
            string earlierPath = Path.Combine(backupsDir, earlierName);
            File.Move(made, earlierPath);
            kept.Add(earlierPath);
        }

        for (int copy = 0; copy < kept.Count; copy++)
            Assert.True(File.Exists(kept[copy]), $"Copy {copy + 1} of 7 was pruned.");
        Assert.Equal(7, Directory.GetFiles(backupsDir, "*.zip").Length);
    }

    /// <summary>The mac's <c>testNoCopyBeforeAddingAClassIsSmall</c>, and the whole list read.</summary>
    [Fact]
    public void NoCopyBeforeAddingAClassIsSmall()
    {
        var sharedMedia = ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!;
        var small = sharedMedia["smallWhenMadeBy"]!.AsArray();
        Assert.True(small.Count > 0, "smallWhenMadeBy is empty.");
        foreach (var maker in small)
        {
            string text = maker!.GetValue<string>();
            Assert.False(text.Contains("adding a class", StringComparison.OrdinalIgnoreCase),
                $"A copy before adding a class is listed as small: {text}");
        }

        var whole = new List<string>();
        foreach (var maker in sharedMedia["wholeWhenMadeBy"]!.AsArray()) whole.Add(maker!.GetValue<string>());
        Assert.Equal(new[] { "the teacher pressing Back Up" }, whole);
    }
}
