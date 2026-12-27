using System.Text.Json.Nodes;
using ModelContextProtocol;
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

    /// <summary>#1198: Duplicate with no dates on file, planned or asked for outright, offers the dates and says what they are for.</summary>
    [Theory]
    [InlineData("class")]
    [InlineData("meeting")]
    public void DuplicateWithNoDatesOffersThem(string noun)
    {
        AssistWorkspace workspace = Open(noun);
        Course course = workspace.Course("ICS3U");
        var tools = new PlantoirTools(workspace);

        string planned = tools.PlanAddNextClass("ICS3U", 1, duplicate: "Unit 1, Day 1").Summary();
        string asked = tools.AddNextClass("ICS3U", 1, duplicate: "Unit 1, Day 1").Summary();

        Assert.True(ClassDatesDialogWords.OffersTheDates(planned, _folder, course, 1), planned);
        Assert.True(ClassDatesDialogWords.OffersTheDates(asked, _folder, course, 1), asked);
        Assert.Equal(Sentence("datesToDuplicate", noun), ClassDatesDialogWords.ReasonFor(planned, course, 1));
        Assert.Equal(Sentence("datesToDuplicate", noun), ClassDatesDialogWords.ReasonFor(asked, course, 1));
    }

    /// <summary>
    /// #1214: the answer for a day with no class is the contract's
    /// <c>noClassOnThatDay</c>, planned or asked for outright: the teacher's in
    /// the course's noun, the model's in the class form in every course (#267).
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("meeting")]
    public async Task ADayWithNoClassIsAnsweredInTheContractsWords(string noun)
    {
        var tools = new PlantoirTools(Open(noun));
        var planned = tools.PlanPublishClassOn("ICS3U", 1, "2026-09-12");
        var asked = await tools.PublishClassOn("ICS3U", 1, "2026-09-12", new Progress<ProgressNotificationValue>(), default, preview: false);

        foreach (var answer in new[] { planned, asked })
        {
            Assert.Equal(NoClassOnTheTwelfth(noun), answer.Summary());
            Assert.Equal(NoClassOnTheTwelfth("class"), answer.Detail());
        }
    }

    /// <summary>#1031: a range that ends before it begins is refused in the course's noun; the model reads the class form.</summary>
    [Theory]
    [InlineData("class")]
    [InlineData("meeting")]
    public void ARangeThatEndsBeforeItBeginsIsRefusedInTheCoursesNoun(string noun)
    {
        var answer = new PlantoirTools(Open(noun)).PlanUnpublishPages("ICS3U", 1, onOrAfter: "2026-10-01", before: "2026-09-01");

        Assert.Equal(NoClassBetween(noun), answer.Summary());
        Assert.Equal(NoClassBetween("class"), answer.Detail());
    }

    private static string NoClassBetween(string noun) =>
        ContractLoader.LoadJson("shared-rules.json")["clubWords"]!["onWindows"]!
            [noun == "meeting" ? "noClassBetweenTheseDaysForAMeeting" : "noClassBetweenTheseDays"]!.ToString()
            .Replace("{from}", "2026-10-01").Replace("{until}", "2026-09-01");

    /// <summary>The contract's own example of the answer, with this section and this day in it.</summary>
    private static string NoClassOnTheTwelfth(string noun)
    {
        string example = Sentence("noClassOnThatDay", noun);
        Assert.Contains("Tuesday, 2026-12-08", example, StringComparison.Ordinal);
        Assert.Contains("COMP Section 2", example, StringComparison.Ordinal);
        return example.Replace("Tuesday, 2026-12-08", "Saturday, 2026-09-12").Replace("COMP Section 2", "ICS3U Section 1");
    }

    /// <summary>
    /// #1198: no class on the day asked for. With no dates on file the answer
    /// offers them and says what they are for; with dates on file it has
    /// another cause, and offers nothing (the mac's
    /// <c>testItDoesNotAskForTheScheduleWhenOneIsAlreadyOnFile</c>).
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("meeting")]
    public async Task NoClassOnADayOffersTheDatesOnlyWhenNoneAreOnFile(string noun)
    {
        AssistWorkspace workspace = Open(noun);
        Course course = workspace.Course("ICS3U");
        var tools = new PlantoirTools(workspace);

        string planned = tools.PlanPublishClassOn("ICS3U", 1, "2026-09-12").Summary();
        string asked = (await tools.PublishClassOn("ICS3U", 1, "2026-09-12", new Progress<ProgressNotificationValue>(), default, preview: false)).Summary();

        foreach (string said in new[] { planned, asked })
        {
            Assert.True(ClassDatesDialogWords.OffersTheDates(said, _folder, course, 1), said);
            Assert.Equal(Sentence("datesToFindADaysPage", noun), ClassDatesDialogWords.ReasonFor(said, course, 1));
        }

        TimetableMemory.Write(_folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) }, "block H", new DateOnly(2026, 8, 14));
        string withDatesOnFile = tools.PlanPublishClassOn("ICS3U", 1, "2026-09-12").Summary();

        Assert.Equal(planned, withDatesOnFile);
        Assert.False(ClassDatesDialogWords.OffersTheDates(withDatesOnFile, _folder, course, 1), withDatesOnFile);
    }

    /// <summary>The window hands the reason from the line it shows to the dialog it opens (read as text: no unit test can open it).</summary>
    [Fact]
    public void TheAssistantsWindowGivesTheDialogItsReason()
    {
        string window = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "AssistWindow.xaml.cs"));

        Assert.Contains("if (ClassDatesDialogWords.OffersTheDates(line.Text, _folder, _course, _section))", window, StringComparison.Ordinal);
        Assert.Contains("ShowDatesOffer(ClassDatesDialogWords.ReasonFor(line.Text, _course, _section));", window, StringComparison.Ordinal);
        Assert.Contains("private void ShowDatesOffer(string reason)", window, StringComparison.Ordinal);
        Assert.Contains("new SectionScheduleDialog(_folder, _course, _section, hwnd, reason)", window, StringComparison.Ordinal);
    }
}
