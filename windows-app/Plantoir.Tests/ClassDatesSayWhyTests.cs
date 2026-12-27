using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #1192, ruling 225.4: "When Plantoir asks because another command needs the
/// dates, the line that says so stays", on both computers. Class Dates opened
/// from the assistant's Add Dates… button says why, in the contract's
/// sentences (<c>assist-wording.json</c>, the <c>datesTo…</c> keys), told from
/// the tools' own answers, which the card stands under.
/// </summary>
public sealed class ClassDatesSayWhyTests : IDisposable
{
    // ---- Stored properties -----------------------------------------------------------

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-dates-why").FullName;

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>A section with one class page and no dates on file.</summary>
    private AssistWorkspace Open(string noun)
    {
        string directory = Path.Combine(_folder, "courses", "ICS3U");
        string classes = Path.Combine(directory, "section1", "All Classes");
        Directory.CreateDirectory(classes);
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        File.WriteAllText(Path.Combine(directory, "course_config.json"), $$"""
            { "course_code": "ICS3U", "course_name": "Computer Science", "deploy_target": "netlify", "class_noun": "{{noun}}",
              "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [], "section_numbers": [1] }
            """);
        File.WriteAllText(Path.Combine(classes, "Unit 1, Day 1.md"),
            "---\ntitle: Unit 1, Day 1\npublish: true\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        return new AssistWorkspace(_folder, new FakeLauncher());
    }

    /// <summary>The contract's sentence for the key, in the noun.</summary>
    private static string Sentence(string key, string noun)
    {
        JsonNode wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        return wording[noun == "meeting" ? key + "ForAMeeting" : key]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1");
    }

    [Theory]
    [InlineData("class")]
    [InlineData("meeting")]
    public async Task EachCommandThatNeedsTheDatesSaysItsOwnReason(string noun)
    {
        AssistWorkspace workspace = Open(noun);
        Course course = workspace.Course("ICS3U");
        var tools = new PlantoirTools(workspace);

        string adding = tools.PlanAddNextClass("ICS3U", 1).Summary();
        string addingSeveral = tools.PlanAddClasses("ICS3U", 1, unit: 1, howMany: 2).Summary();
        string reDating = (await tools.ReDateClasses("ICS3U", 1)).Summary();
        string replacing = tools.ReadRememberedTimetable("ICS3U", 1, revise: "yes").Summary();

        Assert.Equal(Sentence("datesForTheNextPage", noun), ClassDatesDialogWords.ReasonFor(adding, course, 1));
        Assert.Equal(Sentence("datesForTheNextPage", noun), ClassDatesDialogWords.ReasonFor(addingSeveral, course, 1));
        Assert.Equal(Sentence("datesToReDate", noun), ClassDatesDialogWords.ReasonFor(reDating, course, 1));
        Assert.Equal(Sentence("datesToReplace", noun), ClassDatesDialogWords.ReasonFor(replacing, course, 1));
    }

    /// <summary>Asked only what is on file, no command needs the dates: no line.</summary>
    [Fact]
    public void AskingWhatIsOnFileGivesNoReason()
    {
        AssistWorkspace workspace = Open("class");
        string asked = new PlantoirTools(workspace).ReadRememberedTimetable("ICS3U", 1).Summary();

        Assert.Contains(AssistWording.MayIAskForYourDates, asked, StringComparison.Ordinal);
        Assert.Equal("", ClassDatesDialogWords.ReasonFor(asked, workspace.Course("ICS3U"), 1));
    }

    /// <summary>The window hands the reason from the line it shows to the dialog it opens (read as text: no unit test can open it).</summary>
    [Fact]
    public void TheAssistantsWindowGivesTheDialogItsReason()
    {
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "AssistWindow.xaml.cs"));

        Assert.Contains("ShowDatesOffer(ClassDatesDialogWords.ReasonFor(line.Text, _course, _section));", window, StringComparison.Ordinal);
        Assert.Contains("private void ShowDatesOffer(string reason)", window, StringComparison.Ordinal);
        Assert.Contains("new SectionScheduleDialog(_folder, _course, _section, hwnd, reason)", window, StringComparison.Ordinal);
    }
}
