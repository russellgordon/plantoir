using System.ComponentModel;
using System.Net;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// An outside assistant is offered the same tools on Windows as on a Mac
/// (#1244): <c>assist-cases.json</c> → <c>outsideAssistantTools</c>, which the
/// mac's <c>OutsideAssistantToolsTests</c> reads too.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class OutsideAssistantToolsTests : IDisposable
{
    private readonly UndoScribe _scribe = new();

    // ---- Computed properties ---------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("assist-cases.json")["outsideAssistantTools"]!;

    private static JsonArray SyncCases => Rule["bringingPagesIntoDate"]!["cases"]!.AsArray();

    private string Folder => _scribe.FullPath("A", "");

    private string Course => Path.Combine(Folder, "courses", "ICS3U");

    // ---- Initializer -----------------------------------------------------

    public OutsideAssistantToolsTests()
    {
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_scribe.FullPath("A", ".."), "activity.txt"));
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        _scribe.Dispose();
    }

    // ---- Functions -------------------------------------------------------

    private PlantoirTools Tools() => new(new AssistWorkspace(Folder, new FakeLauncher(), undo: new UndoHistory())
    {
        Surface = AssistSurface.Outside,
        UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
        UndoDoorOfATest = _scribe.Door(),
    });

    private static string Plain(string text) => text.Replace("\r\n", "\n");

    private static string Body(CallToolResult result) =>
        Plain(result.Content.OfType<TextContentBlock>().First().Text);

    private static string[] Classes(JsonNode each) =>
        each["classes"]!.AsArray().Select(name => name!.ToString()).ToArray();

    /// <summary>A course holding one case's pages and nothing else.</summary>
    private void Lay(JsonNode each)
    {
        if (Directory.Exists(Course)) Directory.Delete(Course, recursive: true);
        Directory.CreateDirectory(Course);
        File.WriteAllText(Path.Combine(Course, "course_config.json"), """
            { "course_code": "ICS3U", "course_name": "A course", "num_sections": 1,
              "per_section_folders": ["All Classes"], "per_section_files": [], "section_numbers": [1] }
            """);
        foreach (var page in each["pages"]!.AsArray())
        {
            string path = PathOf(page!["path"]!.ToString());
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, page["text"]!.ToString());
        }
        if (each["onFileBefore"] is { } onFileBefore)
        {
            string file = PathOf(".internal/timetable/section1.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, $$"""{"section": 1, "dates": {{onFileBefore.ToJsonString()}}, "source": "typed"}""");
        }
    }

    private string PathOf(string relative) =>
        Path.Combine(Course, relative.Replace('/', Path.DirectorySeparatorChar));

    private Dictionary<string, string> Contents(JsonNode each)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var page in each["pages"]!.AsArray())
        {
            string path = page!["path"]!.ToString();
            found[path] = Plain(File.ReadAllText(PathOf(path)));
        }
        return found;
    }

    private static string WithoutItsDate(string text) =>
        string.Join("\n", text.Split('\n').Where(line => !line.StartsWith("created", StringComparison.Ordinal)));

    // ---- The list --------------------------------------------------------

    /// <summary>The tools this server really declares are the shared list, and nothing else.</summary>
    [Fact]
    public void TheToolsServedAreTheSharedList()
    {
        var served = new List<string>();
        foreach (var method in typeof(PlantoirTools).GetMethods(BindingFlags.Public | BindingFlags.Instance))
            if (method.GetCustomAttribute<McpServerToolAttribute>() is { } attribute)
                served.Add(attribute.Name ?? method.Name);
        served.Sort(StringComparer.Ordinal);

        var names = Rule["names"]!.AsArray().Select(name => name!.ToString()).ToList();
        names.Sort(StringComparer.Ordinal);
        Assert.Equal(names, served);
    }

    // ---- list_recent_changes ---------------------------------------------

    [Fact]
    public void TheListFollowsWhatTheConversationDid()
    {
        Lay(SyncCases[0]!);
        var tools = Tools();
        string none = Rule["recentChanges"]!["none"]!.ToString();
        Assert.Equal(none, tools.ListRecentChanges());

        tools.SyncPageDates("ICS3U", 1);
        Assert.Matches(new Regex("^most recent: [0-2][0-9]:[0-5][0-9] — brought every class’ pages into date " +
                                 "in ICS3U Section 1 \\(1 file\\)\n\nThe most recent one can be taken back — say “undo that”\\.$"),
                       Plain(tools.ListRecentChanges()));

        tools.UndoLastChange();
        Assert.Equal(none, tools.ListRecentChanges());
    }

    [Fact]
    public void TheNewestChangeIsSaidFirst()
    {
        Lay(SyncCases[0]!);
        var tools = Tools();
        string variables = PathOf("Concepts/Variables.md");
        string asItWas = File.ReadAllText(variables);
        tools.SyncPageDates("ICS3U", 1);
        File.WriteAllText(variables, asItWas);
        tools.SyncPageDates("ICS3U", 1, new[] { "Unit 1, Day 1" });

        string[] lines = Plain(tools.ListRecentChanges()).Split('\n');
        Assert.Matches("^most recent: [0-2][0-9]:[0-5][0-9] — brought Unit 1, Day 1’ pages into date ", lines[0]);
        Assert.Matches("^             [0-2][0-9]:[0-5][0-9] — brought every class’ pages into date ", lines[1]);
    }

    // ---- read_timetable --------------------------------------------------

    [Fact]
    public async Task EveryTimetableSheetIsReadAsTheContractSays()
    {
        var tools = Tools();
        string file = Path.Combine(Folder, "timetable.csv");
        var cases = Rule["timetableSheets"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var each in cases)
        {
            await File.WriteAllTextAsync(file, each!["sheet"]!.ToString());
            string said = await tools.ReadTimetable(file, each["block"]!.ToString(), CancellationToken.None,
                each["firstDay"]?.ToString() ?? "", each["startYear"]!.GetValue<int>());
            Assert.True(each["says"]!.ToString() == Plain(said), $"{each["name"]}: {said}");
        }
    }

    /// <summary>
    /// A Google Sheet is fetched as the CSV of the tab its link names, and one
    /// that is not shared says so. Nothing here reaches the network.
    /// </summary>
    [Fact]
    public async Task AGoogleSheetIsReadFromItsLink()
    {
        var problems = ContractLoader.LoadJson("schedule-rules.json")["problems"]!;
        string file = Path.Combine(Folder, "timetable.csv");
        var cases = Rule["timetableLinks"]!["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var each in cases)
        {
            var asked = new List<string>();
            string said;
            try
            {
                string sheet = await TimetableSource.Read(each!["link"]!.ToString(), (address, _) =>
                {
                    asked.Add(address.AbsoluteUri);
                    return Task.FromResult(new TimetableSource.Sent(
                        (HttpStatusCode)each["status"]!.GetValue<int>(), each["answers"]!.ToString()));
                }, CancellationToken.None);
                await File.WriteAllTextAsync(file, sheet);
                said = Plain(await Tools().ReadTimetable(file, "F", CancellationToken.None, "", 2026));
            }
            catch (AssistRefusal refusal) { said = refusal.Message; }

            string expected = each!["saysTheProblem"] is { } problem
                ? problems[problem.ToString()]!.ToString()
                : each["says"]!.ToString();
            Assert.True(expected == said, $"{each["name"]}: {said}");
            var addresses = new List<string>();
            if (each["asksFor"] is { } address) addresses.Add(address.ToString());
            Assert.Equal(addresses, asked);
        }
    }

    // ---- plan_sync_page_dates and sync_page_dates ------------------------

    [Fact]
    public void ThePlanSaysWhatWouldMoveAndChangesNothing()
    {
        foreach (var each in SyncCases)
        {
            Lay(each!);
            var before = Contents(each!);
            string said = Body(Tools().PlanSyncPageDates("ICS3U", 1, Classes(each!)));
            string expected = each!["refuses"]?.ToString()
                ?? each["plan"]!.ToString() + "\n\n" + AssistWording.AskBeforeGoingAhead;
            Assert.True(expected == said, $"{each["name"]}: {said}");
            Assert.Equal(before, Contents(each));
        }
    }

    [Fact]
    public void TheWriteMovesOnlyTheDatesThePlanNamed()
    {
        foreach (var each in SyncCases)
        {
            Lay(each!);
            var before = Contents(each!);
            string said = Body(Tools().SyncPageDates("ICS3U", 1, Classes(each!)));
            Assert.True((each!["says"] ?? each["refuses"])!.ToString() == said, $"{each["name"]}: {said}");

            var after = Contents(each);
            foreach (var (path, day) in each["dates"]!.AsObject())
                Assert.Contains($": {day}T07:00:00.000-0400\n", after[path]);
            foreach (var (path, text) in after)
                Assert.Equal(WithoutItsDate(before[path]), WithoutItsDate(text));
        }
    }

    // ---- roll_over_section, and a timetable given to a re-date -----------

    private static JsonNode RollingOver => Rule["rollingOver"]!;

    private static int[]? Meetings(JsonNode each) =>
        each["meetings"]?.AsArray().Select(number => number!.GetValue<int>()).ToArray();

    private static string[]? Pages(JsonNode each) =>
        each["classes"]?.AsArray().Select(name => name!.ToString()).ToArray();

    private string TheSheet()
    {
        string file = Path.Combine(Folder, "timetable.csv");
        File.WriteAllText(file, RollingOver["sheet"]!.ToString());
        return file;
    }

    /// <summary>The class dates on file, or null when there are none.</summary>
    private List<string>? DatesOnFile() =>
        TimetableMemory.Read(Folder, "ICS3U", 1)?.Dates.Select(DateText.Iso).ToList();

    private void AssertTheDates(JsonNode each)
    {
        var after = Contents(each);
        foreach (var (path, day) in each["dates"]!.AsObject())
            Assert.True(after[path].Contains($": {day}T07:00:00.000-0400\n"), $"{each["name"]}: {path}\n{after[path]}");
    }

    [Fact]
    public async Task ThePlanUsesTheTimetableGivenAndChangesNothing()
    {
        foreach (var each in RollingOver["cases"]!.AsArray())
        {
            Lay(each!);
            var before = Contents(each!);
            string said = Body(await Tools().PlanReDateClasses("ICS3U", 1, TheSheet(), each!["block"]?.ToString() ?? "F",
                CancellationToken.None, Pages(each), Meetings(each), each["firstDay"]?.ToString() ?? "", 2026));
            string expected = each["refuses"]?.ToString()
                ?? each["plan"]!.ToString() + "\n\n" + AssistWording.AskBeforeGoingAhead;
            Assert.True(expected == said, $"{each["name"]}: {said}");
            Assert.Equal(before, Contents(each));
            Assert.Equal(each["onFileBefore"]?.AsArray().Select(day => day!.ToString()).ToList(), DatesOnFile());
        }
    }

    /// <summary>
    /// Onto a new website, "undo that" takes the website back first, so the plan
    /// says it is said twice; keeping the website, once (ruling 350.4).
    /// </summary>
    [Fact]
    public async Task APlanOntoANewWebsiteSaysUndoThatIsSaidTwice()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        string once = "\n\n" + wording["reDatingUndoLeavesTheDatesOnFile"] + "\n\n";
        string twice = "\n\n" + wording["reDatingUndoTwiceLeavesTheDatesOnFile"] + "\n\n";
        foreach (string website in new[] { "new", "same" })
        {
            Lay(RollingOver["cases"]![0]!);
            string marker = PathOf(".netlify_sites/section1.json");
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, """{"id": "deployed-before"}""");
            // The website alone, as an assistant gives it.
            var plan = await Tools().PlanReDateClasses("ICS3U", 1, TheSheet(), "F", CancellationToken.None,
                startYear: 2026, website: website);
            // What the assistant reads, and the card.
            foreach (string said in new[] { Body(plan), Plain(plan.Meta![AssistToolAnswer.TeacherSummaryKey]!.GetValue<string>()) })
            {
                Assert.Contains(website == "new" ? twice : once, said);
                Assert.DoesNotContain(website == "new" ? once : twice, said);
            }
        }
    }

    /// <summary>A section on no website has none to take back, so "undo that" is said once.</summary>
    [Fact]
    public async Task APlanForASectionOnNoWebsiteSaysUndoThatOnce()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        Lay(RollingOver["cases"]![0]!);
        string said = Body(await Tools().PlanReDateClasses("ICS3U", 1, TheSheet(), "F", CancellationToken.None,
            startYear: 2026, website: "new"));
        Assert.Contains("\n\n" + wording["reDatingUndoLeavesTheDatesOnFile"] + "\n\n", said);
        Assert.DoesNotContain(wording["reDatingUndoTwiceLeavesTheDatesOnFile"]!.ToString(), said);
        Assert.Contains(AssistWording.MenuRollOverNotDeployedYet, said);
        Assert.DoesNotContain(AssistWording.RollOverPlanWouldAlsoStartANewWebsite, said);
    }

    /// <summary>
    /// An assistant knows only what the tools' schemas and descriptions say:
    /// whatever roll_over_section takes its plan takes too, and the description
    /// names the website the plan must be given.
    /// </summary>
    [Fact]
    public void AnAssistantIsToldToPlanOntoANewWebsite()
    {
        MethodInfo rolling = typeof(PlantoirTools).GetMethod(nameof(PlantoirTools.RollOverSection))!;
        var offered = typeof(PlantoirTools).GetMethod(nameof(PlantoirTools.PlanReDateClasses))!
            .GetParameters().Select(parameter => parameter.Name).ToHashSet();
        foreach (var parameter in rolling.GetParameters())
            Assert.Contains(parameter.Name, offered);
        Assert.Contains("website", offered);
        Assert.Contains("Call plan_re_date_classes first, with the same timetable and with website \"new\"",
            rolling.GetCustomAttribute<DescriptionAttribute>()!.Description);
    }

    /// <summary>With no timetable in the call the plan goes by the dates on file, and nothing replaces them.</summary>
    [Fact]
    public async Task APlanOnTheDatesOnFileSaysNothingIsReplaced()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        string onFile = wording["reDatingOntoTheDatesOnFile"]!.ToString().Replace("{course}", "ICS3U").Replace("{section}", "1");
        Lay(RollingOver["cases"]![0]!);
        string file = PathOf(".internal/timetable/section1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{"section": 1, "dates": ["2026-12-01", "2026-12-02"], "source": "typed"}""");
        string said = Body(await Tools().PlanReDateClasses("ICS3U", 1));
        Assert.StartsWith(onFile + "\n\n2 classes run from ", said);
        Assert.DoesNotContain(wording["reDatingReplacesTheDatesOnFile"]!.ToString(), said);
        Assert.DoesNotContain("Undo that", said);
    }

    [Fact]
    public async Task RollingOverWritesTheDatesAndSaysWhatIsWorthLookingAt()
    {
        foreach (var each in RollingOver["cases"]!.AsArray())
        {
            Lay(each!);
            var before = Contents(each!);
            string said = Plain(await Tools().RollOverSection("ICS3U", 1, TheSheet(), each!["block"]?.ToString() ?? "F",
                CancellationToken.None, Pages(each), Meetings(each), each["firstDay"]?.ToString() ?? "", 2026));
            if (each["refuses"] is { } refusal)
            {
                Assert.True(refusal.ToString() == said, $"{each["name"]}: {said}");
                Assert.Equal(before, Contents(each));
                Assert.Null(DatesOnFile());
                continue;
            }
            string ending = "\n\n" + RollingOver["nothingHidden"];
            var worthLookingAt = each["worthLookingAt"]!.AsArray();
            if (worthLookingAt.Count > 0) ending += "\n\n" + RollingOver["worthLookingAtLead"];
            foreach (var line in worthLookingAt) ending += "\n  • " + line;
            Assert.True(said.TrimEnd().EndsWith(ending, StringComparison.Ordinal), $"{each["name"]}: {said}");
            AssertTheDates(each);
            Assert.Equal(each["onFile"]!.AsArray().Select(day => day!.ToString()), DatesOnFile()!);
        }
    }

    [Fact]
    public async Task ReDatingWithATimetableUsesTheSameDates()
    {
        foreach (var each in RollingOver["cases"]!.AsArray())
        {
            if (each!["refuses"] is not null) continue;
            Lay(each);
            string said = Body(await Tools().ReDateClasses("ICS3U", 1, TheSheet(), "F",
                CancellationToken.None, Pages(each), Meetings(each), each["firstDay"]?.ToString() ?? "", 2026));
            Assert.DoesNotContain("website", said);
            AssertTheDates(each);
            Assert.Equal(each["onFile"]!.AsArray().Select(day => day!.ToString()), DatesOnFile()!);
        }
    }
}
