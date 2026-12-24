using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #915: a section rolled over to a new address never deploys onto a website
/// that already exists. The short word Roll Over asks for, the name it makes
/// (<c>shared-rules.json</c> → <c>subjectMenus.rollOverSheet.addressWord</c>),
/// the file <c>deploy.py</c> reads it from, written in the rollover's one step,
/// and both assistants, which start nothing without a word. The mac's
/// <c>RollOverAddressWordTests</c>.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class RollOverAddressWordTests : IDisposable
{
    private readonly UndoScribe _scribe = new();

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => SubjectMenusContractTests.Rule["rollOverSheet"]!["addressWord"]!;

    private static int Year => DateTime.Now.Year;
    private static string OldName => $"ics3u-s1-{Year}-lastname";

    private string Folder => _scribe.FullPath("A", "");
    private string Course => Path.Combine(Folder, "courses", "ICS3U");
    private string Sites => Path.Combine(Course, ".cloudflare_sites");
    private string Record => Path.Combine(Sites, "section1.json");
    private string Waiting => Path.Combine(Sites, "section1.address.json");
    private string Day2 => Path.Combine(Course, "section1", "All Classes", "Unit 1, Day 2.md");

    // ---- Initializer ---------------------------------------------------------------

    public RollOverAddressWordTests()
    {
        File.WriteAllText(Path.Combine(Folder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Course);
        Configure("cloudflare_pages");
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2" })
            Lay(Path.Combine(Course, "section1", "All Classes", title + ".md"), "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        // Two classes on one day: the first rollover re-dates the second.
        TimetableMemory.Write(Folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                              "typed in by hand", new DateOnly(2026, 9, 8));
        Lay(Record, $$"""{"name": "{{OldName}}"}""");
    }

    public void Dispose() => _scribe.Dispose();

    // ---- Functions -------------------------------------------------------------------

    private void Configure(string target) => File.WriteAllText(Path.Combine(Course, "course_config.json"), $$"""
        { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "{{target}}",
          "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
          "section_numbers": [1] }
        """);

    private static void Lay(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private AssistWorkspace AWorkspace(AssistSurface surface, UndoHistory? history = null, int hour = 7) =>
        new(Folder, new FakeLauncher(), undo: history ?? new UndoHistory())
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(),
            MomentOfTheRollover = new DateTime(2026, 9, 8, hour, 0, 0),
        };

    private string RollOver(AssistSurface surface, string website, string word = "", bool planning = false, UndoHistory? history = null, int hour = 7)
    {
        var tools = new PlantoirTools(AWorkspace(surface, history, hour));
        CallToolResult answered = (planning
            ? tools.PlanReDateClasses("ICS3U", 1, website: website, rollover: "yes", address_word: word)
            : tools.ReDateClasses("ICS3U", 1, website: website, rollover: "yes", address_word: word)).GetAwaiter().GetResult();
        return answered.Content.OfType<TextContentBlock>().First().Text;
    }

    private Course TheCourse() => AWorkspace(AssistSurface.Menu).Course("ICS3U");

    private RollOverFromTheMenu.Website WebsiteNow() => RollOverFromTheMenu.WebsiteFor(Folder, TheCourse(), 1, Year);

    /// <summary>Every file of the course but the front page, which is recomputed and never recorded.</summary>
    private SortedDictionary<string, string> Contents()
    {
        var contents = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(Course, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(Course, path);
            if (relative != Path.Combine("section1", "index.md")) contents[relative] = Convert.ToHexString(File.ReadAllBytes(path));
        }
        return contents;
    }

    /// <summary>What <c>deploy.py</c> does with the file: a record of its own, holding the word.</summary>
    private void DeployTheWaitingName()
    {
        JsonNode waiting = JsonNode.Parse(File.ReadAllText(Waiting))!;
        File.WriteAllText(Record, new JsonObject { ["name"] = waiting["name"]!.ToString(), ["word"] = waiting["word"]!.ToString() }.ToJsonString());
    }

    private static List<RollOverAddressWord.Kept> KeptIn(JsonNode row)
    {
        var kept = new List<RollOverAddressWord.Kept>();
        foreach (JsonNode? record in row["kept"]!.AsArray())
            kept.Add(new RollOverAddressWord.Kept(record!["name"]!.ToString(), record["word"]?.ToString() ?? ""));
        return kept;
    }

    private static string Sentence(string key) => ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString();

    /// <summary>An assistant's three paragraphs, from the contract's sentences.</summary>
    private static string Asking(string first) =>
        first + "\n\nSay \u201c" + AssistWording.RolloverSayToStartANewWebsite + ", fall\u201d.\n\n" + Sentence("rolloverWebsiteNotDecided");

    // ---- 1. The contract's cases -----------------------------------------------------

    /// <summary>MUST FAIL with capitals dropped, or thirteen characters kept.</summary>
    [Fact]
    public void WhatTheBoxKeepsIsTheContracts()
    {
        JsonArray cases = Rule["settledCases"]!.AsArray();
        Assert.True(cases.Count >= 7);
        foreach (JsonNode? row in cases)
            Assert.Equal(row!["word"]!.ToString(), RollOverAddressWord.Settled(row["typed"]!.ToString()));
        Assert.Equal(Rule["longest"]!.GetValue<int>(), RollOverAddressWord.LongestWord);
    }

    /// <summary>MUST FAIL with the last word left in the name, the word cut, or a used word taken.</summary>
    [Fact]
    public void TheNameTheAddressAndAUsedWordAreTheContracts()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.True(cases.Count >= 9);
        foreach (JsonNode? row in cases)
        {
            string why = row!["why"]!.ToString();
            string stem = RollOverFromTheMenu.CloudflareNameStem(row["courseCode"]!.ToString(), row["section"]!.GetValue<int>(), row["year"]!.GetValue<int>());
            var question = new RollOverAddressWord.Question(KeptIn(row), stem) { Word = row["word"]!.ToString() };
            Assert.True(row["used"]!.GetValue<bool>() == question.IsUsed, why);
            Assert.True((question.Word.Length > 0 && !question.IsUsed) == question.GoesOn, why);
            if (row["name"] is { } name) Assert.Equal(name.ToString(), question.Name);
            if (row["address"] is { } address) Assert.Equal(address.ToString(), question.Address);
        }
    }

    // ---- 2. The dialog's steps ---------------------------------------------------------

    /// <summary>MUST FAIL with Continue live over an empty or a used word.</summary>
    [Fact]
    public void TheDialogWaitsForAWordThatIsNotUsed()
    {
        var steps = new RollOverSteps(WebsiteNow(), [], RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year));
        Assert.Equal(RollOverFromTheMenu.Website.Asked, steps.Website);
        Assert.False(steps.AsksForAWord);
        steps.Answer = RollOverFromTheMenu.StartANewWebsite;
        Assert.True(steps.AsksForAWord);
        Assert.False(steps.GoesOn);
        steps.TakeTheWord("lastname");
        Assert.True(steps.Word!.IsUsed);
        Assert.False(steps.GoesOn);
        steps.TakeTheWord("Fall!");
        Assert.True(steps.GoesOn);
        Assert.Equal("fall", steps.WordSent);
        steps.Answer = RollOverFromTheMenu.KeepTheSameWebsite;
        Assert.True(steps.GoesOn);
        Assert.Null(steps.WordSent);
        // What was typed is there again when the choice is.
        steps.Answer = RollOverFromTheMenu.StartANewWebsite;
        Assert.Equal("fall", steps.WordSent);
    }

    /// <summary>A deploy under the dialog that used the word shows the first step again, what was typed kept. MUST FAIL with the plan gone on to.</summary>
    [Fact]
    public void ADeployUnderTheDialogShowsTheFirstStepAgain()
    {
        var steps = new RollOverSteps(WebsiteNow(), [], RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year)) { Answer = RollOverFromTheMenu.StartANewWebsite };
        steps.TakeTheWord("fall");
        Assert.False(steps.TheAddressChanged(WebsiteNow(), RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year)));

        File.WriteAllText(Record, $$"""{"name": "{{OldName}}-fall", "word": "fall"}""");
        Assert.True(steps.TheAddressChanged(WebsiteNow(), RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year)));
        Assert.Equal("fall", steps.Word!.Word);
        Assert.False(steps.GoesOn);

        steps.TakeTheWord("late");
        Assert.True(steps.TheAddressChanged(RollOverFromTheMenu.Website.NotDeployedYet, null));
        Assert.Null(steps.WordSent);
    }

    /// <summary>No word on Netlify, and none when the kept website is another year's.</summary>
    [Fact]
    public void NoWordIsAskedForWhenTheAddressIsNew()
    {
        Assert.NotNull(RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year));
        File.WriteAllText(Record, $$"""{"name": "ics3u-s1-{{Year - 1}}-lastname"}""");
        Assert.Null(RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year));
        File.WriteAllText(Record, $$"""{"name": "{{OldName}}"}""");
        Configure("netlify");
        Assert.Null(RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year));
    }

    /// <summary>The current record first, then those set aside, the newest first, each with its word; the waiting name is none of them.</summary>
    [Fact]
    public void TheRecordsAreReadNewestFirstWithTheirWords()
    {
        Lay(Path.Combine(Sites, "section1.previous-2026-02-01_070000.json"), """{"name": "a"}""");
        Lay(Path.Combine(Sites, "section1.previous-2026-06-01_070000.json"), """{"name": "b", "word": "late"}""");
        Lay(Path.Combine(Sites, "section1.previous-2026-07-01_070000.json"), "not json");
        Lay(Path.Combine(Sites, "section10.previous-2026-06-01_070000.json"), """{"name": "another section"}""");
        Lay(Waiting, """{"name": "waiting", "word": "x"}""");
        var expected = new List<RollOverAddressWord.Kept> { new(OldName), new("b", "late"), new("a") };
        Assert.Equal(expected, RollOverFromTheMenu.CloudflareRecordsKept(TheCourse(), 1));
    }

    // ---- 3. The rollover's one step -------------------------------------------------------

    /// <summary>
    /// The old record set aside and the whole name left for the deploy, in ONE
    /// step: Undo takes both back byte for byte, and Redo makes them again.
    /// MUST FAIL with the file written outside the step, or not at all.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNameIsLeftForTheDeployAndOneUndoTakesItBack(bool datesAlreadyRight)
    {
        if (datesAlreadyRight) new PlantoirTools(AWorkspace(AssistSurface.LocalWindow)).ReDateClasses("ICS3U", 1).GetAwaiter().GetResult();
        var before = Contents();

        RollOver(AssistSurface.Menu, "new", "fall");

        Assert.False(File.Exists(Record));
        Assert.Equal("{\n  \"name\": \"" + OldName + "-fall\",\n  \"word\": \"fall\"\n}\n", File.ReadAllText(Waiting));
        Assert.Equal(RollOverFromTheMenu.Website.NotDeployedYet, WebsiteNow());
        var after = Contents();
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Contents());
        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal(after, Contents());
    }

    /// <summary>From the assistant's window, "undo that" of the website takes the name back with the record. MUST FAIL with the file left in the re-date's entry.</summary>
    [Fact]
    public void TheWindowsUndoKeepsTheNameWithTheWebsitesEntry()
    {
        var history = new UndoHistory();
        RollOver(AssistSurface.LocalWindow, "new", "fall", history: history);

        Assert.Equal(2, history.Entries.Count);
        Assert.DoesNotContain(Waiting, history.Entries[0].Files.Keys);
        Assert.Contains(Waiting, history.Entries[1].Files.Keys);
    }

    /// <summary>Rolled over, deployed, and rolled over again in one year: three names, none twice.</summary>
    [Fact]
    public void RolledOverTwiceInOneYearNoNameIsUsedTwice()
    {
        RollOver(AssistSurface.Menu, "new", "fall");
        DeployTheWaitingName();
        Assert.Equal(RollOverFromTheMenu.Website.Asked, WebsiteNow());
        var before = Contents();

        Assert.Equal(AssistWording.MenuRollOverWordUsed, RollOver(AssistSurface.Menu, "new", "fall", hour: 8));
        Assert.Equal(before, Contents());

        RollOver(AssistSurface.Menu, "new", "late", hour: 9);
        Assert.Equal(OldName + "-late", JsonNode.Parse(File.ReadAllText(Waiting))!["name"]!.ToString());
        Assert.False(File.Exists(Record));
    }

    /// <summary>The menu's call without a usable word is refused whole, plan and change alike. MUST FAIL with the dates moved.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("lastname")]
    [InlineData("two words")]
    public void TheMenuNeverStartsAWebsiteWithoutAWord(string word)
    {
        var before = Contents();
        foreach (bool planning in new[] { true, false })
            Assert.Equal(Sentence("menuRollOverWordUsed"), RollOver(AssistSurface.Menu, "new", word, planning));
        Assert.Equal(before, Contents());
    }

    /// <summary>
    /// A name left by an earlier rollover goes when none is needed, stays while
    /// it still waits to be used, and stays when the address is kept.
    /// </summary>
    [Fact]
    public void AnOldNameGoesOnlyWhenNoneIsNeeded()
    {
        RollOver(AssistSurface.Menu, "new", "fall");
        RollOver(AssistSurface.Menu, "new", hour: 8);   // not deployed since: nothing is asked
        Assert.True(File.Exists(Waiting), "a name still waiting was removed");

        File.WriteAllText(Record, $$"""{"name": "ics3u-s1-{{Year - 1}}-lastname"}""");
        foreach (string setAside in Directory.GetFiles(Sites, "section1.previous-*.json")) File.Delete(setAside);
        RollOver(AssistSurface.Menu, "same", hour: 9);
        Assert.True(File.Exists(Waiting), "keeping the address removed the name");
        RollOver(AssistSurface.Menu, "new", hour: 10);
        Assert.False(File.Exists(Waiting), "a name no longer needed stayed");
    }

    // ---- 4. The assistants --------------------------------------------------------------------

    /// <summary>
    /// Without a usable word an assistant asks, moves the dates, and leaves the
    /// website as it was; with one it starts it. MUST FAIL with a word made up,
    /// or the record set aside before one is given.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public void AnAssistantAsksForTheWordAndStartsNothingWithoutIt(AssistSurface surface)
    {
        string missing = Asking(Sentence("menuRollOverWordLabel") + "."), used = Asking(Sentence("menuRollOverWordUsed"));
        string page = File.ReadAllText(Day2);
        Assert.Contains(missing, RollOver(surface, "new", planning: true));
        Assert.EndsWith(missing, RollOver(surface, "new"));
        Assert.NotEqual(page, File.ReadAllText(Day2));
        Assert.True(File.Exists(Record) && !File.Exists(Waiting));

        // The dates are right now: the question stands alone, asked at the plan.
        Assert.EndsWith(missing, RollOver(surface, "new", "two words", planning: true));
        Assert.EndsWith(used, RollOver(surface, "new", "lastname", planning: true));
        Assert.EndsWith(used, RollOver(surface, "new", "lastname"));
        Assert.True(File.Exists(Record) && !File.Exists(Waiting));

        RollOver(surface, "new", "Fall");
        Assert.False(File.Exists(Record));
        Assert.Equal(OldName + "-fall", JsonNode.Parse(File.ReadAllText(Waiting))!["name"]!.ToString());
    }

    /// <summary>roll_over_section, this platform's own, asks the same way. MUST FAIL with the old record set aside and no name left.</summary>
    [Fact]
    public void RollOverSectionAsksForTheWordToo()
    {
        string timetable = Path.Combine(Folder, "timetable.csv");
        File.WriteAllText(timetable, "F,\nSep-8,1,\nSep-10,2,\n");
        string Said(string word) => new PlantoirTools(AWorkspace(AssistSurface.Outside))
            .RollOverSection("ICS3U", 1, timetable, "F", CancellationToken.None, startYear: 2026, address_word: word).GetAwaiter().GetResult();

        Assert.Contains(Asking(Sentence("menuRollOverWordLabel") + "."), Said(""));
        Assert.True(File.Exists(Record) && !File.Exists(Waiting));
        Said("fall");
        Assert.True(!File.Exists(Record) && File.Exists(Waiting));
    }

    /// <summary>The built-in window's sentence: everything after the comma is the word, and reaches the wire.</summary>
    [Fact]
    public void TheSentenceWithACommaCarriesTheWord()
    {
        var command = AssistCardCommand.Matching("Roll this section over onto a new website, Fall.");
        Assert.Equal("re_date_classes", command!.ToolName);
        JsonNode sent = command.ToJsonObject("ICS3U", 1);
        Assert.Equal(("yes", "new", "fall"), (sent["rollover"]!.ToString(), sent["website"]!.ToString(), sent[RollOverAddressWord.Argument]!.ToString()));
        Assert.Equal("two words", AssistCardCommand.Matching("roll this section over onto a new website, two words")!.Arguments[RollOverAddressWord.Argument]);
        Assert.Null(AssistCardCommand.Matching("roll this section over onto a new website,"));
    }

    /// <summary>The menu's call carries the word on the plan and on the change.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMenusCallCarriesTheWord(bool plan)
    {
        JsonObject call = SectionVerbs.RollOver("ICS3U", 1, "new", plan, word: "fall");
        Assert.Contains("fall", call.ToJsonString());
        Assert.Contains(RollOverAddressWord.Argument, call.ToJsonString());
        Assert.DoesNotContain(RollOverAddressWord.Argument, SectionVerbs.RollOver("ICS3U", 1, "same", plan).ToJsonString());
    }
}
