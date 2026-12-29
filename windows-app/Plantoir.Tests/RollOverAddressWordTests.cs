using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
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
    private string Settings => Path.Combine(Course, "course_config.json");
    private string Trail => Path.Combine(_scribe.FullPath("A", ".."), "activity.txt");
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
        ActivityTrail.SetCustomLogPathForTesting(Trail);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        _scribe.Dispose();
    }

    // ---- Functions -------------------------------------------------------------------

    private void Configure(string target) => File.WriteAllText(Settings, $$"""
        { "course_code": "ICS3U", "course_name": "A course", "deploy_target": "{{target}}",
          "num_sections": 1, "per_section_folders": ["All Classes"], "per_section_files": [],
          "section_numbers": [1] }
        """);

    private static void Lay(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private AssistWorkspace AWorkspace(AssistSurface surface, UndoHistory? history = null, int hour = 7, JsonObject? domains = null) =>
        new(Folder, new FakeLauncher(), undo: history ?? new UndoHistory())
        {
            Surface = surface,
            UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
            UndoDoorOfATest = _scribe.Door(),
            MomentOfTheRollover = new DateTime(2026, 9, 8, hour, 0, 0),
            MenuDomainsOfTheCall = domains,
        };

    private string RollOver(AssistSurface surface, string website, string word = "", bool planning = false, UndoHistory? history = null, int hour = 7,
                            JsonObject? domains = null)
    {
        var tools = new PlantoirTools(AWorkspace(surface, history, hour, domains));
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

    /// <summary>
    /// The section on no website now, its record set aside earlier this year
    /// and no name waiting: the next deploy would go on with the old website.
    /// </summary>
    private void SetTheRecordAsideEarlierThisYear() =>
        File.Move(Record, Path.Combine(Sites, "section1.previous-2026-01-05_120000.json"));

    private void PutTheDatesRight() =>
        new PlantoirTools(AWorkspace(AssistSurface.LocalWindow)).ReDateClasses("ICS3U", 1).GetAwaiter().GetResult();

    /// <summary>The trail's line for a new website.</summary>
    private string TheTrailsLine()
    {
        string found = "";
        foreach (string line in File.ReadAllLines(Trail))
        {
            if (line.Contains("rolled the section over onto a new website", StringComparison.Ordinal)) found = line;
        }
        return found;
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

    /// <summary>An assistant's three paragraphs with no usable word given, from the contract's sentences (ruling 209.5).</summary>
    private static string NeedsAWord(string example) =>
        Sentence("rolloverNeedsAWord").Replace("{example}", example) + "\n\n"
        + Sentence("rolloverSayTheWord").Replace("{example}", example) + "\n\n"
        + Sentence("rolloverUntilAWordIsChosen");

    /// <summary>An assistant's three paragraphs for a word that is used, from the contract's sentences (ruling 211.6).</summary>
    private static string IsUsed(string example) =>
        Sentence("menuRollOverWordUsed") + "\n\n"
        + Sentence("rolloverSayTheWord").Replace("{example}", example) + "\n\n"
        + Sentence("rolloverUntilAWordIsChosen");

    // ---- 1. The contract's cases -----------------------------------------------------

    /// <summary>MUST FAIL with capitals dropped, thirteen characters kept, or a letter kept without its separate accent.</summary>
    [Fact]
    public void WhatTheBoxKeepsIsTheContracts()
    {
        JsonArray cases = Rule["settledCases"]!.AsArray();
        Assert.True(cases.Count >= 8);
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

    /// <summary>MUST FAIL with the end of a full box cut for a letter typed in the middle.</summary>
    [Fact]
    public void AFullBoxRefusesTheNewLetterWhereItIsTyped()
    {
        JsonArray cases = Rule["fullCases"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (JsonNode? row in cases)
        {
            Assert.Equal((row!["isBefore"]!.ToString(), row["isAfter"]!.ToString()),
                         RollOverAddressWord.Settled(row["before"]!.ToString(), row["after"]!.ToString()));
        }
    }

    /// <summary>MUST FAIL with "please" taken for the word, with a space before it or not.</summary>
    [Fact]
    public void WhatIsSaidAfterTheCommaIsTheContracts()
    {
        JsonArray cases = Rule["saidCases"]!.AsArray();
        Assert.True(cases.Count >= 8);
        foreach (JsonNode? row in cases)
        {
            string said = row!["said"]!.ToString();
            var command = AssistCardCommand.Matching(said);
            Assert.True(command is not null, said);
            Assert.Equal("re_date_classes", command!.ToolName);
            Assert.Equal(("yes", "new"), (command.Arguments["rollover"], command.Arguments["website"]));
            command.Arguments.TryGetValue(RollOverAddressWord.Argument, out string? word);
            Assert.True(row["word"]?.ToString() == word, $"{said}: {word}");
        }
    }

    /// <summary>MUST FAIL with a used word offered as the example.</summary>
    [Fact]
    public void TheExampleIsTheContracts()
    {
        Assert.Equal(Rule["exampleWords"]!.AsArray().Select(word => word!.ToString()), RollOverAddressWord.ExampleWords);
        JsonArray cases = Rule["exampleCases"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (JsonNode? row in cases)
            Assert.Equal(row!["example"]!.ToString(), RollOverAddressWord.Example(KeptIn(row), row["stem"]!.ToString()));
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

    /// <summary>
    /// A section on GitHub Pages is asked for the word too (#669): its address
    /// is shown as GitHub's are, and the name is left beside its own record.
    /// MUST FAIL with the word asked for on Cloudflare Pages alone.
    /// </summary>
    [Fact]
    public void ASectionOnGitHubPagesGetsItsNewNameBesideItsOwnRecord()
    {
        File.Delete(Record);
        Configure("github_pages");
        string record = Path.Combine(Course, ".github_sites", "section1.json");
        string waiting = Path.Combine(Course, ".github_sites", "section1.address.json");
        Lay(record, $$"""{"name": "{{OldName}}", "owner": "Quill", "id": 7}""");
        Assert.Equal("quill.github.io/" + OldName + "-\u2026", RollOverFromTheMenu.WordQuestion(TheCourse(), 1, Year)!.Address);

        RollOver(AssistSurface.Menu, "new", "fall");

        Assert.False(File.Exists(record));
        Assert.False(File.Exists(Waiting));
        Assert.Equal("{\n  \"name\": \"" + OldName + "-fall\",\n  \"word\": \"fall\"\n}\n", File.ReadAllText(waiting));
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.True(File.Exists(record) && !File.Exists(waiting));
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
        if (datesAlreadyRight) PutTheDatesRight();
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

    /// <summary>
    /// Off Cloudflare the name goes when the address is kept too, in the same
    /// step (<c>addressWord.goesAway</c>): its record is set aside then, and a
    /// deploy to Cloudflare added back in a later year would go on with the
    /// old website by this name. MUST FAIL with the name left.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu, false)]
    [InlineData(AssistSurface.Menu, true)]
    [InlineData(AssistSurface.LocalWindow, false)]
    [InlineData(AssistSurface.LocalWindow, true)]
    public void TheNameGoesWithARecordOfAHostNotInUse(AssistSurface surface, bool datesAlreadyRight)
    {
        if (datesAlreadyRight) PutTheDatesRight();
        Lay(Record, $$"""{"name": "{{OldName}}-fall", "word": "fall"}""");
        Lay(Waiting, RollOverAddressWord.WaitingText("fall", OldName + "-fall"));
        Configure("local_folder");
        var before = Contents();

        RollOver(surface, "same");

        Assert.False(File.Exists(Record), "the record of a host not in use stayed");
        Assert.False(File.Exists(Waiting), "its name stayed");
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Contents());
    }

    /// <summary>
    /// Rolled over earlier this year and not deployed since, no name waiting:
    /// asked about, read from the disk, and what was chosen for the custom
    /// domain is carried out in the one step (<c>addressWord.domains</c>).
    /// MUST FAIL with the domain still in the settings.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASetAsideRecordFromThisYearIsAskedAboutAndTheDomainsChoiceIsCarriedOut(bool datesAlreadyRight)
    {
        if (datesAlreadyRight) PutTheDatesRight();
        const string domain = "ics3u.example-school.ca";
        JsonObject settings = JsonNode.Parse(File.ReadAllText(Settings))!.AsObject();
        settings["custom_domains"] = new JsonObject { ["sections"] = new JsonObject { ["section1"] = new JsonObject { ["cloudflare_pages"] = domain } } };
        File.WriteAllText(Settings, settings.ToJsonString());
        SetTheRecordAsideEarlierThisYear();
        Assert.False(RollOverFromTheMenu.SectionIsPinned(Folder, TheCourse(), 1));
        Assert.Equal(RollOverFromTheMenu.Website.Asked, WebsiteNow());
        var before = Contents();

        var remove = new RollOverCustomDomain.Question("cloudflare_pages", domain) { Choice = RollOverCustomDomain.Choice.Remove };
        string said = RollOver(AssistSurface.Menu, "new", "fall", domains: new JsonObject { ["cloudflare_pages"] = remove.Sent() });

        Assert.Contains(AssistWording.MenuRollOverNotDeployedYet, said);
        Assert.Equal(OldName + "-fall", JsonNode.Parse(File.ReadAllText(Waiting))!["name"]!.ToString());
        Assert.Equal("", CourseConfiguration.Load(Settings).CustomDomain(1, "cloudflare_pages"));
        Assert.EndsWith("it was not on a website at the moment; a short word in its address"
                        + RollOverCustomDomain.ForTheTrail([remove]), TheTrailsLine());
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, Contents());
    }

    /// <summary>
    /// The trail says that a word is in the address, and never the word
    /// (<c>addressWord.trail</c>). MUST FAIL with the words missing.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.Menu)]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public void TheTrailSaysAWordIsInTheAddressAndNeverTheWord(AssistSurface surface)
    {
        const string words = "; a short word in its address";
        Assert.Contains("'" + words + "'", Rule["trail"]!.ToString());

        RollOver(surface, "new", "fall");

        Assert.EndsWith(".json" + words, TheTrailsLine());
        Assert.DoesNotContain("fall", TheTrailsLine());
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
        string missing = NeedsAWord("fall"), used = IsUsed("fall");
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

        // Named by the word: nobody is told that Plantoir will ask for a name.
        string said = RollOver(surface, "new", "Fall");
        Assert.EndsWith(AssistWording.RolloverStartedANewWebsiteFromTheMenu(".cloudflare_sites/section1.previous-2026-09-08_070000.json"), said);
        Assert.DoesNotContain("will ask what to call", said);
        Assert.False(File.Exists(Record));
        Assert.Equal(OldName + "-fall", JsonNode.Parse(File.ReadAllText(Waiting))!["name"]!.ToString());

        // The example is never the word that was just refused.
        DeployTheWaitingName();
        Assert.EndsWith(IsUsed("winter"), RollOver(surface, "new", "fall", hour: 8));
        Assert.EndsWith(NeedsAWord("winter"), RollOver(surface, "new", hour: 8));
    }

    /// <summary>
    /// Said to a section on no website now, a word names the next one all the
    /// same: the menu's sentence, and today's undo calls it a new website.
    /// MUST FAIL with "had not been deployed anywhere yet".
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow)]
    [InlineData(AssistSurface.Outside)]
    public void AnAssistantsWordOnASectionOnNoWebsite(AssistSurface surface)
    {
        SetTheRecordAsideEarlierThisYear();
        var history = new UndoHistory();

        string said = RollOver(surface, "new", "fall", history: history);

        Assert.EndsWith(AssistWording.MenuRollOverNotDeployedYet, said);
        Assert.DoesNotContain(AssistWording.RolloverHadNoWebsiteYet, said);
        Assert.Equal(OldName + "-fall", JsonNode.Parse(File.ReadAllText(Waiting))!["name"]!.ToString());
        Assert.Equal("started a new website for Section 1", history.Entries[^1].Description);
    }

    /// <summary>roll_over_section, this platform's own, asks the same way. MUST FAIL with the old record set aside and no name left.</summary>
    [Fact]
    public void RollOverSectionAsksForTheWordToo()
    {
        string timetable = Path.Combine(Folder, "timetable.csv");
        File.WriteAllText(timetable, "F,\nSep-8,1,\nSep-10,2,\n");
        string Said(string word) => new PlantoirTools(AWorkspace(AssistSurface.Outside))
            .RollOverSection("ICS3U", 1, timetable, "F", CancellationToken.None, startYear: 2026, address_word: word).GetAwaiter().GetResult();

        Assert.Contains(NeedsAWord("fall"), Said(""));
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
        // With no space after the comma, "please" is courtesy too, and a comma alone asks for the word.
        foreach (string none in new[] { ",please", "," })
            Assert.False(AssistCardCommand.Matching("roll this section over onto a new website" + none)!.Arguments.ContainsKey(RollOverAddressWord.Argument), none);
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
