using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Plantoir.Mcp;
using Xunit;
using static Plantoir.Core.Assist.RollOverCustomDomain;

namespace Plantoir.Tests;

/// <summary>
/// #957 (the mac's <c>RollOverCustomDomainTests</c>): a rollover never changes
/// or drops a section's custom domain except as the teacher chose in the
/// dialog, and an assistant, which cannot ask, changes nothing at all. The
/// cases are <c>shared-rules.json</c> →
/// <c>subjectMenus.rollOverSheet.customDomain</c>. Temporary folders and a
/// website host that is never on the network.
/// </summary>
public sealed class RollOverCustomDomainTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string OldDomain = "ics3u.example-school.ca";
    private const string OldWebsite = """{"site_id": "old-website", "name": "old-website"}""";
    private const string NewWebsite = """{"site_id": "new-website", "name": "new-website"}""";
    private const string Netlify = "netlify";
    private const string Cloudflare = "cloudflare_pages";

    private readonly UndoScribe _scribe = new();

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Rule => SubjectMenusContractTests.Rule["rollOverSheet"]!["customDomain"]!;

    private string Folder => _scribe.FullPath("A", "");
    private string Course => Path.Combine(Folder, "courses", "ICS3U");
    private string Settings => Path.Combine(Course, "course_config.json");
    private string Day2 => Path.Combine(Course, "section1", "All Classes", "Unit 1, Day 2.md");
    private string NetlifyRecord => Path.Combine(Course, ".netlify_sites", "section1.json");
    private string CloudflareRecord => Path.Combine(Course, ".cloudflare_sites", "section1.json");

    private string DomainNow(string destination = Netlify, int section = 1) => CourseConfiguration.Load(Settings).CustomDomain(section, destination);

    // ---- Initializer ---------------------------------------------------------------

    public RollOverCustomDomainTests()
    {
        File.WriteAllText(Path.Combine(Folder, Plantoir.Core.Models.Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(Folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Course);
        WriteSettings([Netlify], new JsonObject { ["section1"] = new JsonObject { [Netlify] = OldDomain }, ["section2"] = new JsonObject { [Netlify] = "two.example-school.ca" } });
        foreach (string title in new[] { "Unit 1, Day 1", "Unit 1, Day 2" })
        {
            string full = Path.Combine(Course, "section1", "All Classes", title + ".md");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "---\ndraft: false\ncreated: 2026-09-08T07:00:00.000-0400\n---\nBody.\n");
        }
        TimetableMemory.Write(Folder, "ICS3U", 1, new[] { new DateOnly(2026, 9, 8), new DateOnly(2026, 9, 10) },
                              "typed in by hand", new DateOnly(2026, 9, 8));
        Lay(NetlifyRecord, OldWebsite);
    }

    public void Dispose() => _scribe.Dispose();

    // ---- Functions -------------------------------------------------------------------

    private void WriteSettings(string[] destinations, JsonNode sections)
    {
        var settings = new JsonObject
        {
            ["course_code"] = "ICS3U", ["course_name"] = "A course", ["num_sections"] = 2,
            ["per_section_folders"] = new JsonArray("All Classes"), ["per_section_files"] = new JsonArray(),
            ["section_numbers"] = new JsonArray(1, 2), ["deploy_target"] = destinations[0], ["deploy_folder_path"] = "",
            ["custom_domains"] = new JsonObject { ["sections"] = sections },
        };
        var others = new JsonArray();
        foreach (string destination in destinations.Skip(1)) others.Add(new JsonObject { ["type"] = destination });
        if (others.Count > 0) settings["additional_deploy_targets"] = others;
        File.WriteAllText(Settings, settings.ToJsonString());
    }

    private static void Lay(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private PlantoirTools Tools(AssistSurface surface, JsonObject? chosen = null) => new(new AssistWorkspace(Folder, new FakeLauncher(), undo: new UndoHistory())
    {
        Surface = surface,
        UndoList = new UndoForThisProcess(_scribe.JournalFolder, null, _scribe.Clock),
        UndoDoorOfATest = _scribe.Door(),
        MomentOfTheRollover = new DateTime(2026, 9, 8, 7, 0, 0),
        MenuDomainsOfTheCall = chosen,
    });

    private static string Body(CallToolResult result) => result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";

    private string RollOver(AssistSurface surface, string? website, JsonObject? chosen = null, bool planning = false)
    {
        PlantoirTools tools = Tools(surface, chosen);
        return Body((planning
            ? tools.PlanReDateClasses("ICS3U", 1, website: website ?? "", rollover: "yes")
            : tools.ReDateClasses("ICS3U", 1, website: website ?? "", rollover: "yes")).GetAwaiter().GetResult());
    }

    private void PutTheDatesRight() => Tools(AssistSurface.LocalWindow).ReDateClasses("ICS3U", 1).GetAwaiter().GetResult();

    /// <summary>What the dialog sends for one domain.</summary>
    private static JsonObject Chosen(Choice choice, string typed = "", string destination = Netlify, string was = OldDomain) =>
        new() { [destination] = new Question(destination, was) { Choice = choice, Typed = typed }.Sent() };

    private static string Sentence(string key) => ContractLoader.LoadJson("assist-wording.json")["wording"]![key]!.ToString();

    /// <summary>Every file of the working folder with its bytes: a copy of the course saved first would show here too.</summary>
    private SortedDictionary<string, string> EveryFile()
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories)) files[path] = Convert.ToHexString(File.ReadAllBytes(path));
        return files;
    }

    private static Choice ChoiceSpelled(string word)
    {
        foreach (Choice choice in Enum.GetValues<Choice>())
        {
            if (Spelled(choice) == word) return choice;
        }
        throw new ArgumentException(word);
    }

    private static RollOverFromTheMenu.Website WebsiteNamed(string name) => Enum.Parse<RollOverFromTheMenu.Website>(name, ignoreCase: true);

    // ---- 1. The contract's cases -----------------------------------------------------

    [Fact]
    public void WhichDomainsAreAskedAboutIsTheContracts()
    {
        foreach (JsonNode? row in Rule["asksCases"]!.AsArray())
        {
            var destinations = row!["destinations"]!.AsArray().Select(name => name!.ToString()).ToArray();
            WriteSettings(destinations, new JsonObject { ["section1"] = row["domains"]!.DeepClone() });
            var questions = Questions(1, CourseConfiguration.Load(Settings));
            var asked = RollOverCustomDomain.AskedAbout(WebsiteNamed(row["website"]!.ToString()), row["answer"]?.ToString(), questions);
            Assert.Equal(row["asks"]!.AsArray().Select(name => name!.ToString()), asked.Select(question => question.Destination));
        }
    }

    [Fact]
    public void WhenTheStepGoesOnIsTheContracts()
    {
        foreach (JsonNode? row in Rule["goesOnCases"]!.AsArray())
        {
            var question = new Question(Netlify, OldDomain) { Choice = ChoiceSpelled(row!["choice"]!.ToString()), Typed = row["typed"]!.ToString() };
            Assert.True(row["goesOn"]!.GetValue<bool>() == question.GoesOn, row.ToJsonString());
        }
        Assert.Equal(Choice.Remove, new Question(Netlify, OldDomain).Choice);
        Assert.Equal(Rule["wording"]!["preselected"]!.ToString(), Spelled(Choice.Remove));
        Assert.Equal(Rule["wording"]!["choices"]!.AsArray().Select(name => name!.ToString()), Enum.GetValues<Choice>().Select(Spelled));
    }

    [Fact]
    public void WhatEachChoiceDoesToTheSettingsIsTheContracts()
    {
        foreach (JsonNode? row in Rule["settingsCases"]!.AsArray())
        {
            var before = new JObject { ["deploy_target"] = Netlify, ["custom_domains"] = JToken.Parse(row!["before"]!.ToJsonString()) };
            var answers = new List<Question>();
            foreach (var (destination, chosen) in row["choices"]!.AsObject())
                answers.Add(new Question(destination, "was") { Choice = ChoiceSpelled(chosen!["choice"]!.ToString()), Typed = chosen["domain"]?.ToString() ?? "" });
            JObject after = CarryingOut(answers, 1, before);
            Assert.True(JToken.DeepEquals(JToken.Parse(row["after"]!.ToJsonString()), after["custom_domains"]), row["why"] + ": " + after);
        }
    }

    [Fact]
    public void WhenAnAssistantNeedsTheMenuIsTheContracts()
    {
        foreach (JsonNode? row in Rule["assistantsCases"]!.AsArray())
        {
            Assert.True(row!["needsTheMenu"]!.GetValue<bool>() == AnAssistantNeedsTheMenu(
                WebsiteNamed(row["website"]!.ToString()), row["answer"]?.ToString(), row["hasADomain"]!.GetValue<bool>()), row["why"]!.ToString());
        }
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("  ", true, false)]
    [InlineData("ics3u", false, false)]
    [InlineData("ics3u", true, true)]
    [InlineData("ics3u 2.example.ca", false, true)]
    [InlineData("https://", false, false)]
    [InlineData("https://", true, true)]
    [InlineData("new.example.ca", true, false)]
    public void WhenTheBoxIsMarked(string typed, bool boxWasLeft, bool isMarked) =>
        Assert.Equal(isMarked, new Question(Netlify, OldDomain) { Choice = Choice.Change, Typed = typed }.IsMarked(boxWasLeft));

    // ---- 2. From the menu: the choice is the only thing that changes the domain ----------

    [Theory]
    [InlineData("remove", false, "")]
    [InlineData("remove", true, "")]
    [InlineData("keep", false, OldDomain)]
    [InlineData("keep", true, OldDomain)]
    [InlineData("change", false, "new.example-school.ca")]
    [InlineData("change", true, "new.example-school.ca")]
    public void EachChoiceIsCarriedOutAndOneUndoPutsTheDomainBack(string choice, bool datesAlreadyRight, string expected)
    {
        if (datesAlreadyRight) PutTheDatesRight();
        string before = File.ReadAllText(Settings);
        int stepsBefore = _scribe.Fold().Steps.Count;

        RollOver(AssistSurface.Menu, "new", Chosen(ChoiceSpelled(choice), choice == "change" ? "https://new.example-school.ca/" : ""));

        Assert.False(File.Exists(NetlifyRecord));
        Assert.Equal(expected, DomainNow());
        Assert.Equal("two.example-school.ca", DomainNow(section: 2));
        Assert.Equal(stepsBefore + 1, _scribe.Fold().Steps.Count);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, File.ReadAllText(Settings));
        Assert.Equal(OldWebsite, File.ReadAllText(NetlifyRecord));
        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal(expected, DomainNow());
    }

    [Fact]
    public void AnOlderBareDomainRemovedLeavesNoEmptyEntryAndComesBackAsItWas()
    {
        WriteSettings([Netlify], new JsonObject { ["section1"] = OldDomain });
        string before = File.ReadAllText(Settings);
        RollOver(AssistSurface.Menu, "new", Chosen(Choice.Remove));
        Assert.Empty((JObject)CourseConfiguration.Load(Settings).Values["custom_domains"]!["sections"]!);
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(before, File.ReadAllText(Settings));
    }

    /// <summary>No answer, one about another domain, and one the dialog could not have sent: each refused, nothing changed.</summary>
    [Fact]
    public void WithNoAnswerForTheDomainNothingIsChanged()
    {
        var before = EveryFile();
        foreach (JsonObject? chosen in new[]
                 {
                     null, new JsonObject(), Chosen(Choice.Remove, was: "another.example-school.ca"), Chosen(Choice.Change, "half"),
                     Chosen(Choice.Remove, destination: Cloudflare),
                 })
        {
            foreach (bool planning in new[] { true, false })
                Assert.Equal(Sentence("rollOverDomainNeedsTheMenu"), RollOver(AssistSurface.Menu, "new", chosen, planning));
        }
        Assert.Equal(before, EveryFile());
    }

    [Fact]
    public void TheSameAddressAndASectionOnNoWebsiteLeaveTheDomainAlone()
    {
        RollOver(AssistSurface.Menu, "same");
        Assert.Equal(OldDomain, DomainNow());
        File.Delete(NetlifyRecord);
        string said = RollOver(AssistSurface.Menu, "new");
        Assert.DoesNotContain("Nothing was changed", said);
        Assert.Equal(OldDomain, DomainNow());
    }

    [Fact]
    public void ThePlanHasARowForEachDomain()
    {
        WriteSettings([Netlify, Cloudflare], new JsonObject { ["section1"] = new JsonObject { [Netlify] = "a.example-school.ca", [Cloudflare] = "b.example-school.ca" } });
        var before = EveryFile();
        JsonObject chosen = Chosen(Choice.Remove, was: "a.example-school.ca");
        chosen[Cloudflare] = new Question(Cloudflare, "b.example-school.ca") { Choice = Choice.Change, Typed = "https://new.example-school.ca/" }.Sent();
        CallToolResult plan = Tools(AssistSurface.Menu, chosen).PlanReDateClasses("ICS3U", 1, website: "new", rollover: "yes").GetAwaiter().GetResult();
        var domains = AssistToolAnswer.FromResult(Body(plan), plan.Meta).OtherChanges
            .Where(row => row.Label.StartsWith(Sentence("rollOverDomainLabel"), StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "Custom domain on Netlify", "Custom domain on Cloudflare" }, domains.Select(row => row.Label));
        Assert.Equal(new[] { "Removed. Links to the new website use its Netlify address", "new.example-school.ca, which you set up in Cloudflare" },
                     domains.Select(row => row.Value));
        Assert.Equal(before, EveryFile());
        Assert.Equal("; the Netlify custom domain: remove", ForTheTrail([new Question(Netlify, OldDomain)]));
    }

    // ---- 3. The assistants never guess --------------------------------------------------

    /// <summary>
    /// The plan and the change, with no answer yet and with a new address, each
    /// refused before a copy is saved or a date moved; an argument only the
    /// dialog sends does not help an assistant; "same" goes through.
    /// </summary>
    [Theory]
    [InlineData(AssistSurface.LocalWindow, false)]
    [InlineData(AssistSurface.LocalWindow, true)]
    [InlineData(AssistSurface.Outside, false)]
    [InlineData(AssistSurface.Outside, true)]
    public void AnAssistantNeverGuessesAndNothingIsChanged(AssistSurface surface, bool cloudflareStartedThisYear)
    {
        string destination = cloudflareStartedThisYear ? Cloudflare : Netlify;
        if (cloudflareStartedThisYear)
        {
            WriteSettings([Cloudflare], new JsonObject { ["section1"] = new JsonObject { [Cloudflare] = OldDomain } });
            Lay(CloudflareRecord, $$"""{"name": "ics3u-s1-{{DateTime.Now.Year}}-lastname"}""");
        }
        var before = EveryFile();
        foreach (string? website in new[] { null, "new", "a new one" })
        {
            foreach (bool planning in new[] { true, false })
                Assert.Equal(Sentence("rollOverDomainNeedsTheMenu"), RollOver(surface, website, Chosen(Choice.Remove, destination: destination), planning));
        }
        Assert.Equal(before, EveryFile());

        Assert.DoesNotContain("Nothing was changed", RollOver(surface, "same"));
        Assert.Equal(OldDomain, DomainNow(destination));
        Assert.NotEqual(before[Day2], EveryFile()[Day2]);
    }

    [Fact]
    public void RollOverSectionIsRefusedTheSameWay()
    {
        string timetable = Path.Combine(Folder, "timetable.csv");
        File.WriteAllText(timetable, "F,\nSep-8,1,\nSep-10,2,\n");
        var before = EveryFile();
        string said = Tools(AssistSurface.Outside).RollOverSection("ICS3U", 1, timetable, "F", CancellationToken.None, startYear: 2026).GetAwaiter().GetResult();
        Assert.Equal(Sentence("rollOverDomainNeedsTheMenu"), said);
        Assert.Equal(before, EveryFile());
    }

    [Fact]
    public void AnOrdinaryReDateAsksNothingAboutTheDomain()
    {
        PutTheDatesRight();
        Assert.Contains("2026-09-10", File.ReadAllText(Day2));
        Assert.Equal(OldDomain, DomainNow());
    }

    // ---- 4. Undo after a deploy, and Delete Website --------------------------------------

    private UndoOutcome RollOverDeployAndUndo(Choice choice, out UndoStep step)
    {
        RollOver(AssistSurface.Menu, "new", Chosen(choice, choice == Choice.Change ? "new.example-school.ca" : ""));
        Lay(NetlifyRecord, NewWebsite);
        UndoOutcome undone = _scribe.Door().Undo();
        Assert.Equal(UndoOutcomeKind.Undone, undone.Kind);
        step = _scribe.Fold().Steps[undone.Seq!.Value].Step;
        return undone;
    }

    [Theory]
    [InlineData("remove", "")]
    [InlineData("change", "new.example-school.ca")]
    public void AfterADeployAnUndoLeavesTheDomainWithTheNewWebsite(string choice, string stays)
    {
        UndoOutcome undone = RollOverDeployAndUndo(ChoiceSpelled(choice), out _);
        Assert.Equal(stays, DomainNow());
        Assert.Equal(NewWebsite, File.ReadAllText(NetlifyRecord));
        Assert.DoesNotContain(undone.LeftApart, place => place.Contains("course_config", StringComparison.Ordinal));
        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal(stays, DomainNow());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteWebsitePutsTheDomainBackAndKeepWebsiteLeavesIt(bool deletes)
    {
        UndoOutcome undone = RollOverDeployAndUndo(Choice.Change, out UndoStep step);
        var question = UndoNewWebsiteAfterRollOver.QuestionAfter(
            new UndoDeployOffer.Before(step, Folder, new Dictionary<string, string?>()), undone, "ICS3U", 1, () => new DeletingHost());
        Assert.NotNull(question);
        var answer = await UndoNewWebsiteAfterRollOver.AskAsync(question, new Answering(deletes), _ => { });
        Assert.Equal(deletes ? UndoNewWebsiteAfterRollOver.Answer.Deleted : UndoNewWebsiteAfterRollOver.Answer.Kept, answer);
        Assert.Equal(deletes ? OldDomain : "new.example-school.ca", DomainNow());
        Assert.Equal("two.example-school.ca", DomainNow(section: 2));
        Assert.Contains(deletes ? "old-website" : "new-website", File.ReadAllText(NetlifyRecord));
        if (!deletes) return;

        // The record and the domain move together from here on.
        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door().Redo().Kind);
        Assert.Equal("new.example-school.ca", DomainNow());
        Assert.False(File.Exists(NetlifyRecord));
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door().Undo().Kind);
        Assert.Equal(OldDomain, DomainNow());
        Assert.Contains("old-website", File.ReadAllText(NetlifyRecord));
    }

    [Fact]
    public async Task DeleteWebsiteLeavesADomainChangedSince()
    {
        UndoOutcome undone = RollOverDeployAndUndo(Choice.Remove, out UndoStep step);
        CourseConfiguration settings = CourseConfiguration.Load(Settings);
        settings.SetCustomDomain(1, Netlify, "typed-since.example-school.ca");
        settings.Write(Settings);
        var question = UndoNewWebsiteAfterRollOver.QuestionAfter(
            new UndoDeployOffer.Before(step, Folder, new Dictionary<string, string?>()), undone, "ICS3U", 1, () => new DeletingHost());
        await UndoNewWebsiteAfterRollOver.AskAsync(question, new Answering(deletes: true), _ => { });
        Assert.Equal("typed-since.example-school.ca", DomainNow());
    }

    private sealed class Answering(bool deletes) : IWindowAskingAboutTheNewWebsite
    {
        public Task<bool> AskToDelete(string title, string message, string deleteButton, string keepButton) => Task.FromResult(deletes);
        public Task<bool> TellNotDeleted(string title, string message, string tryAgainButton, string keepButton) => Task.FromResult(false);
    }

    /// <summary>A stand-in host that deletes at once; nothing reaches a network.</summary>
    private sealed class DeletingHost : IUndoWebsiteHost
    {
        public UndoWebsiteLive Live(string destination, string site) => new UndoWebsiteLive.NotAnswered();
        public bool MakeLive(string destination, string site, string version) => false;
        public Task<UndoWebsiteLive> LiveAheadAsync(string destination, string site) => Task.FromResult<UndoWebsiteLive>(new UndoWebsiteLive.NotAnswered());
        public Task<string?> WhyTheSiteWasNotDeletedAsync(string destination, string site) => Task.FromResult<string?>(null);
    }

    // ---- 5. The dialog's steps --------------------------------------------------------------

    private static RollOverSteps TwoServices() => new(RollOverFromTheMenu.Website.Asked,
        [new Question(Netlify, "a.example.ca"), new Question(Cloudflare, "b.example.ca")]);

    [Fact]
    public void TheStepsGoForwardAndBackWithEveryChoiceKept()
    {
        RollOverSteps steps = TwoServices();
        Assert.False(steps.GoesOn);
        steps.Answer = RollOverFromTheMenu.StartANewWebsite;
        Assert.True(steps.GoesOn && steps.AnotherDomainFollows);
        steps.ShowTheNextDomain();
        Assert.Equal("a.example.ca", steps.QuestionShowing!.Domain);
        steps.Take(steps.QuestionShowing with { Choice = Choice.Change });
        Assert.False(steps.GoesOn);
        steps.Take(steps.QuestionShowing! with { Typed = "new.example.ca" });
        Assert.True(steps.GoesOn);
        var asDrawn = steps.QuestionShowing!;
        steps.ShowTheNextDomain();
        // The box of the step gone on from says once more what it held, as it leaves.
        steps.Take(asDrawn);
        Assert.False(steps.MustLookAgain(false, [new Question(Netlify, "a.example.ca"), new Question(Cloudflare, "b.example.ca")]));
        Assert.Equal("b.example.ca", steps.QuestionShowing!.Domain);
        Assert.False(steps.AnotherDomainFollows);
        steps.Take(steps.QuestionShowing with { Choice = Choice.Keep });
        steps.GoBack();
        Assert.Equal((Choice.Change, "new.example.ca"), (steps.QuestionShowing!.Choice, steps.QuestionShowing.Typed));
        steps.GoBack();
        Assert.Null(steps.QuestionShowing);
        Assert.Equal(RollOverFromTheMenu.StartANewWebsite, steps.Answer);
        Assert.Equal("""{"netlify":{"choice":"change","was":"a.example.ca","domain":"new.example.ca"},"cloudflare_pages":{"choice":"keep","was":"b.example.ca"}}""",
                     steps.DomainsSent()!.ToJsonString());
        steps.Answer = RollOverFromTheMenu.KeepTheSameWebsite;
        Assert.False(steps.AnotherDomainFollows);
        Assert.Null(steps.DomainsSent());
    }

    [Fact]
    public void AFirstDomainEmptiedWhileItsStepShowsIsFollowedByTheSecondOnesStep()
    {
        RollOverSteps steps = TwoServices();
        steps.Answer = RollOverFromTheMenu.StartANewWebsite;
        steps.ShowTheNextDomain();
        Assert.True(steps.MustLookAgain(false, [new Question(Cloudflare, "b.example.ca")]));
        Assert.Equal("b.example.ca", steps.QuestionShowing!.Domain);
        // A box drawn once more after its domain has gone finds nothing of another's.
        steps.Take(new Question(Netlify, "a.example.ca") { Choice = Choice.Keep });
        Assert.Equal(Choice.Remove, steps.QuestionShowing!.Choice);
        Assert.False(steps.MustLookAgain(false, [new Question(Cloudflare, "b.example.ca")]));
        Assert.False(steps.AnotherDomainFollows);
    }

    [Fact]
    public void ADomainChangedByTheTimeOfThePlanShowsItsStepAgainAndTheOtherAnswersStay()
    {
        RollOverSteps steps = TwoServices();
        steps.Answer = RollOverFromTheMenu.StartANewWebsite;
        steps.ShowTheNextDomain();
        steps.Take(steps.QuestionShowing! with { Choice = Choice.Keep });
        steps.ShowTheNextDomain();
        steps.Take(steps.QuestionShowing! with { Choice = Choice.Keep });
        var asTheyWere = new List<Question> { new(Netlify, "a.example.ca"), new(Cloudflare, "b.example.ca") };
        Assert.False(steps.MustLookAgain(false, asTheyWere));
        Assert.False(steps.MustLookAgain(true, asTheyWere));
        Assert.True(steps.MustLookAgain(true, [new Question(Netlify, "a.example.ca"), new Question(Cloudflare, "other.example.ca")]));
        Assert.Equal(("other.example.ca", Choice.Remove), (steps.QuestionShowing!.Domain, steps.QuestionShowing.Choice));
        Assert.Equal(Choice.Keep, steps.Domains[0].Choice);
        // One fewer, and every other answered: the first step.
        Assert.False(steps.MustLookAgain(false, [new Question(Netlify, "a.example.ca"), new Question(Cloudflare, "other.example.ca")]));
        Assert.True(steps.MustLookAgain(true, [new Question(Netlify, "a.example.ca")]));
        Assert.Null(steps.QuestionShowing);
    }

    // ---- 6. Course Settings open meanwhile ------------------------------------------------------

    /// <summary>
    /// The window reads the course again after a rollover and keeps what was
    /// typed in it: the domain rolled over is the file's, with the cursor in a
    /// box or not, and a half-typed one goes back to the file's, never the old.
    /// </summary>
    [Theory]
    [InlineData(null, 1, "")]
    [InlineData("half", 1, "")]
    [InlineData("half.example.ca", 1, "half.example.ca")]
    [InlineData("half", 2, "")]
    public void SettingsOpenMeanwhileNeverPutTheOldDomainBack(string? typed, int section, string expected)
    {
        CourseConfiguration open = CourseConfiguration.Load(Settings);
        if (typed is not null) open.SetCustomDomain(section, Netlify, typed);
        RollOver(AssistSurface.Menu, "new", Chosen(Choice.Remove));
        open.RebaseOn(CourseConfiguration.Load(Settings));
        open.PutRightAtTheEndOfAnEdit(SettingKey, open.LastReadOrWritten()!);
        open.Write(Settings);
        Assert.Equal(expected, DomainNow());
        Assert.Equal("two.example-school.ca", DomainNow(section: 2));
    }
}
