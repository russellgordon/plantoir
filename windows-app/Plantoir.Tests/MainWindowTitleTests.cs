using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #996: the main window's title, from <c>contracts/app-rules.json</c> →
/// <c>publishedFreshness.windowTitle</c>. The mac runs the same three lists in
/// <c>MainWindowTitleTests</c>; <c>MainWindowTitleUiTests</c> reads the real
/// title bar.
/// </summary>
public class MainWindowTitleTests
{
    private static JsonArray Cases(string list)
    {
        var cases = ContractLoader.LoadJson("app-rules.json")["publishedFreshness"]!["windowTitle"]![list]!.AsArray();
        Assert.NotEmpty(cases);
        return cases;
    }

    /// <summary>The course a case describes: in its own folder, and kept for reference when the case says so.</summary>
    private static Course CourseOf(JsonNode entry)
    {
        string shown = entry["courseShown"]!.ToString();
        string folder = entry["courseFolder"]?.ToString() ?? shown;
        var config = new JObject { ["course_code"] = shown };
        if (entry["keptForReference"]?.GetValue<bool>() == true)
        {
            config["kept_for_reference"] = true;
            config["reference_school_year"] = 2025;
        }
        return new Course(folder, @"C:\x\courses\" + folder, CourseConfiguration.FromDictionary(config));
    }

    [Fact]
    public void EverySectionCaseIsTitledAsTheContractSays()
    {
        foreach (var entry in Cases("sectionCases"))
        {
            var course = CourseOf(entry!);
            var selection = new SidebarSelection.SectionItem(course.Code, entry!["sectionNumber"]!.GetValue<int>());
            Assert.Equal(entry["expectTitle"]!.ToString(),
                         MainWindowTitle.For("Teaching", selection, [course], entry["hasUnpublishedEdits"]!.GetValue<bool>()));
        }
    }

    [Fact]
    public void EveryCourseCaseIsTitledByItsCodeAsShown()
    {
        foreach (var entry in Cases("courseCases"))
        {
            var course = CourseOf(entry!);
            var selection = new SidebarSelection.CourseItem(course.Code);
            string expected = entry!["expectTitle"]!.ToString();
            Assert.Equal(expected, MainWindowTitle.For("Teaching", selection, [course], false));
            // Nothing after it, whatever a section last said.
            Assert.Equal(expected, MainWindowTitle.For("Teaching", selection, [course], true));
        }
    }

    [Fact]
    public void EverySelectionCaseIsTitledAsTheContractSays()
    {
        var there = new Course("EXC2O", @"C:\x\courses\EXC2O",
                               CourseConfiguration.FromDictionary(new JObject { ["course_code"] = "EXC2O" }));
        foreach (var entry in Cases("selectionCases"))
        {
            string selected = entry!["selected"]!.ToString();
            // All Backups is a dialog on Windows, never a selection: over an
            // empty selection it leaves the folder's name.
            SidebarSelection?[] selections = selected switch
            {
                // A group of the shelf has the title nothing selected has (ruling 210).
                "nothing" or "allBackups" => [null, new SidebarSelection.ReferenceGroup("made-g-1")],
                "archive" => [new SidebarSelection.ArchivedEntry("EXC2O-archived")],
                "backup" => [new SidebarSelection.BackupEntry("EXC2O-backup")],
                "courseNoLongerThere" => [new SidebarSelection.CourseItem("GONE1"), new SidebarSelection.SectionItem("GONE1", 1)],
                _ => throw new InvalidOperationException($"a selection this test does not know: {selected}"),
            };
            foreach (var selection in selections)
                Assert.Equal(entry["expectTitle"]!.ToString(),
                             MainWindowTitle.For(entry["workingFolder"]?.ToString(), selection, [there], true));
        }
    }

    [Fact]
    public void AnAnswerForAFolderNoLongerShownIsDropped()
    {
        var name = new TitleFolderName();
        Assert.True(name.Show(@"C:\x\First"));
        Assert.Equal("First", name.Shown);
        Assert.True(name.Answer(@"C:\x\First", "First, as named"));
        Assert.Equal("First, as named", name.Shown);
        Assert.False(name.Show(@"C:\x\First"));   // the same folder: its answer stays
        Assert.Equal("First, as named", name.Shown);

        Assert.True(name.Show(@"C:\x\Second"));
        Assert.False(name.Answer(@"C:\x\First", "First, late"));
        Assert.Equal("Second", name.Shown);

        name.Show(null);
        Assert.False(name.Answer(@"C:\x\Second", "Second, late"));
        Assert.Null(name.Shown);
    }

    [Fact]
    public void AnOrdinaryFolderIsNamedAsFileExplorerNamesIt()
    {
        string parent = Directory.CreateTempSubdirectory("main-window-title-tests").FullName;
        try
        {
            string folder = Path.Combine(parent, "Teaching 2027");
            Directory.CreateDirectory(folder);
            Assert.Equal("Teaching 2027", ExplorerName.Of(folder));
            Assert.Equal("Teaching 2027", ExplorerName.Of(folder + @"\"));
            // A folder the shell cannot read keeps the last part of its path.
            Assert.Equal("Gone", ExplorerName.Of(Path.Combine(parent, "Gone")));
        }
        finally { Directory.Delete(parent, recursive: true); }
    }

    [Fact]
    public void ADriveIsNamedAsFileExplorerNamesItAndNotByItsPath()
    {
        string drive = Path.GetPathRoot(Environment.SystemDirectory)!;
        string named = ExplorerName.Of(drive);
        Assert.Contains($"({drive.TrimEnd('\\')})", named);
        Assert.NotEqual(drive, named);
    }
}
