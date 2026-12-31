using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Models.SetUp;

namespace Plantoir.Tests;

/// <summary>
/// The facts of every question that asks with rows (#1000, #1002 f, R43-86;
/// the mac's <c>QuestionRowsContractTests</c>), read from the contract's
/// <c>questionRows</c> lists: each row's label and value, in order, and when
/// it is drawn.
/// </summary>
public class QuestionRowsContractTests
{
    private const string Code = "ICS3U";
    private const string When = "November 21, 2026 at 3:15 AM";

    private const string WholeCourse = "course-management.json:backups.restoreWholeCourse.questionRows";
    private const string OneSection = "course-management.json:backups.restoreOneSection.questionRows";
    private const string DownloadedAssistant = "shared-rules.json:assistantModelChoice.removal.questionRows";

    private const string SetUpAssistant = "app-rules.json:outsideAgents.setUp.removeQuestionRows";
    private const string StopSharing = "shared-rules.json:unitPlanning.share.stopSharing.questionRows";

    /// <summary>Cases rather than one list; each is asked by <c>DeployTokenWordingContractTests.TheQuestionsSayTheContractsWordsForEachService</c>.</summary>
    private const string OverSettings = "shared-rules.json:deployTokens.questionRows";

    private static JsonArray List(string entry)
    {
        int colon = entry.IndexOf(':');
        JsonNode node = ContractLoader.LoadJson(entry[..colon]);
        foreach (string step in entry[(colon + 1)..].Split('.')) node = node[step]!;
        return node.AsArray();
    }

    /// <summary>The contract's rows, filled; a row with a <c>when</c> only if it is among <paramref name="holding"/>.</summary>
    private static List<FactsQuestionRow> Expected(string entry, Dictionary<string, string> fills, params string[] holding)
    {
        string Filled(JsonNode? words)
        {
            string text = words!.GetValue<string>();
            foreach (var (placeholder, value) in fills) text = text.Replace(placeholder, value);
            Assert.DoesNotContain("{", text);
            return text;
        }
        var rows = new List<FactsQuestionRow>();
        foreach (var row in List(entry))
        {
            if (row!["when"] is { } when && !holding.Contains(when.GetValue<string>())) continue;
            rows.Add(new FactsQuestionRow(Filled(row["label"]), Filled(row["value"])));
        }
        return rows;
    }

    [Fact]
    public void TheOneSectionQuestionsFactsAreTheContracts()
    {
        var maker = new BackupMaker.Assistant(2);
        var question = OneSectionRestoreWording.Question(Code, 2, maker.DescriptionFor(ClassNoun.Class), When);

        Assert.Equal(Expected(OneSection, new()
        {
            ["{WHEN}"] = When, ["{MADE_BY}"] = "Before an assistant chat about Section 2", ["{N}"] = "2", ["{CODE}"] = Code,
        }), question.Rows);
        Assert.Equal(6, question.Rows.Count);
        // R43-83: two ways to go ahead, and Cancel.
        Assert.Equal("Restore Section 2", question.Action);
        Assert.Equal("Restore Whole Course", question.OtherAction);
        Assert.Equal("Cancel", question.Cancel);
    }

    public static IEnumerable<object[]> WholeCourseCases()
    {
        foreach (bool byTheTeacher in new[] { true, false })
            foreach (var whatHappens in Enum.GetValues<CourseRestorer.WhatHappensToTheCourse>())
                yield return [byTheTeacher, whatHappens];
    }

    [Theory]
    [MemberData(nameof(WholeCourseCases))]
    public void TheWholeCourseQuestionsFactsAreTheContracts(bool byTheTeacher, CourseRestorer.WhatHappensToTheCourse whatHappens)
    {
        BackupMaker maker = byTheTeacher ? new BackupMaker.Teacher() : new BackupMaker.Assistant(2);
        var question = RestoreWholeCourseWording.Question(Code, maker, ClassNoun.Class, When, whatHappens);

        string theCourse = whatHappens switch
        {
            CourseRestorer.WhatHappensToTheCourse.ArchivedFirst => "listed",
            CourseRestorer.WhatHappensToTheCourse.KeptWithItsBackups => "folderNotListed",
            _ => "noFolder",
        };
        Assert.Equal(Expected(WholeCourse, new()
        {
            ["{WHEN}"] = When, ["{MADE_BY}"] = "Before an assistant chat about Section 2", ["{CODE}"] = Code,
        }, byTheTeacher ? "madeByTheTeacher" : "notMadeByTheTeacher", theCourse), question.Rows);
        // The sentence is left out in this case only (#1163).
        Assert.Equal(theCourse == "noFolder" ? "" : RestoreWholeCourseWording.ConfirmMessage(Code), question.Message);
        Assert.Equal("Restore", question.Action);
        Assert.Null(question.OtherAction);
        Assert.Equal("Cancel", question.Cancel);
    }

    [Fact]
    public void RemovingADownloadedAssistantsFactsAreTheContracts()
    {
        var question = AssistModelRemovalWording.RemovalQuestion(AssistModelTier.Small, "2.33 GB");
        Assert.Equal(Expected(DownloadedAssistant, new() { ["{size}"] = "2.33 GB" }), question.Rows);
        Assert.Equal(AssistModelRemovalWording.Message, question.Message);
        Assert.Null(question.OtherAction);
    }

    /// <summary>#824: no address known, no Address row; the computer by this app's own word for it.</summary>
    [Fact]
    public void StoppingAShareOfUnitPlansHasTheContractsFacts()
    {
        const string address = "https://snc2d-unit-plans-abcd.pages.dev/";
        var fills = new Dictionary<string, string> { ["{address}"] = address, [MachineWord.Placeholder] = MachineWord.Name };
        var question = PlanSharing.StopQuestion("2026-27", address);
        var expected = Expected(StopSharing, fills);
        Assert.Equal(expected, question.Rows);
        Assert.Equal(expected.Skip(1), PlanSharing.StopQuestion("2026-27", "").Rows);

        JsonNode words = ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!["words"]!;
        Assert.Equal(words["stopTitle"]!.ToString().Replace("{year}", "2026-27"), question.Title);
        Assert.Equal(words["stopMessage"]!.ToString(), question.Message);
        Assert.Equal(words["stopSharing"]!.ToString(), question.Action);
        Assert.Null(question.OtherAction);
        Assert.Equal("Cancel", question.Cancel);
    }

    /// <summary>#903: Remove beside an assistant Plantoir set up.</summary>
    [Fact]
    public void RemovingAnAssistantPlantoirSetUpHasTheContractsFacts()
    {
        JsonNode words = ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["setUp"]!["wording"]!;
        foreach (AssistantSetUpAgent agent in AssistantSetUpPane.Agents)
        {
            var question = AssistantSetUpPane.RemoveQuestion(agent);
            Assert.Equal(Expected(SetUpAssistant, new() { ["{tool}"] = agent.DisplayName }), question.Rows);
            Assert.Equal(words["removeTitle"]!.ToString().Replace("{tool}", agent.DisplayName), question.Title);
            Assert.Equal(words["removeBody"]!.ToString().Replace("{tool}", agent.DisplayName), question.Message);
            Assert.Equal(words["removeConfirmButton"]!.ToString(), question.Action);
            Assert.Equal(words["cancelButton"]!.ToString(), question.Cancel);
            Assert.Null(question.OtherAction);
        }
    }

    /// <summary>A list the contract adds is asked here or held by name.</summary>
    [Fact]
    public void EveryListOfFactsIsAskedHereOrHeldByName()
    {
        var lists = new List<string>();
        foreach (string path in Directory.GetFiles(Path.Combine(ContractLoader.RepositoryRoot, "contracts"), "*.json"))
            Walk(JsonNode.Parse(File.ReadAllText(path)), Path.GetFileName(path) + ":", lists);
        Assert.True(lists.Count >= 5, "the walk found only " + lists.Count);
        string[] here = [WholeCourse, OneSection, DownloadedAssistant, StopSharing, SetUpAssistant, OverSettings];
        var held = NamedGapLedger.GapsIn(NamedGapLedger.QuestionRowLists, lists, here);
        Assert.Equal(lists.Order(StringComparer.Ordinal), here.Concat(held).Order(StringComparer.Ordinal));
    }

    private static void Walk(JsonNode? node, string at, List<string> lists)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array) Walk(child, at + "[]", lists);
            return;
        }
        if (node is not JsonObject fields) return;
        foreach (var (key, child) in fields)
        {
            string here = at.EndsWith(':') ? at + key : at + "." + key;
            if (key.EndsWith("uestionRows", StringComparison.Ordinal)) lists.Add(here);
            else Walk(child, here, lists);
        }
    }

    [Fact]
    public void TheColonIsDrawnAndNotSpoken()
    {
        var row = new FactsQuestionRow("Made by", "You");
        Assert.Equal("Made by:", row.DrawnLabel);
        Assert.Equal("Made by, You", row.Spoken);
    }
}
