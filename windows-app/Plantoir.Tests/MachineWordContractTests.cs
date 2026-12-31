using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #438 (the mac's #418/#410, Russell 2026-10-03): a contract sentence that
/// names the teacher's computer is written ONCE, with <c>{machine}</c>, and
/// this app fills it with <c>specialNames.platformWording.machine.windows</c>.
/// Driven off <c>machine.usedIn</c>, both ways: a sentence the contract adds
/// to the list with no Windows rendering here fails by name, and a list that
/// misses a string carrying the placeholder fails too (it would reach a
/// Windows teacher as "{machine}"). The mac pins the same list with
/// <c>SharedRulesContractTests.testEveryMachinePlaceholderIsRecorded</c>.
/// </summary>
public class MachineWordContractTests
{
    private static JsonNode Machine =>
        ContractLoader.LoadJson("shared-rules.json")["specialNames"]!["platformWording"]!["machine"]!;

    private static string PreviewPs1 =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "preview.ps1"));

    /// <summary>
    /// Each <c>usedIn</c> entry, and how this app says the filled sentence.
    /// A check returns null when it holds, or what is wrong.
    /// </summary>
    private static readonly Dictionary<string, Func<string, string?>> Said = new()
    {
        // #824: the username a share of unit plans asks for.
        ["app-rules.json:credentialRequests.requests[4].explanation"] = filled =>
            filled == CredentialRequests.UnitPlanUsername.Explanation ? null : $"CredentialRequests says \"{CredentialRequests.UnitPlanUsername.Explanation}\"",
        // #824: the last fact of Stop Sharing's question.
        ["shared-rules.json:unitPlanning.share.stopSharing.questionRows[2].value"] = filled =>
            filled == PlanSharing.StopQuestion("2026-27", "").Rows[^1].Value ? null : $"PlanSharing.StopQuestion says \"{PlanSharing.StopQuestion("2026-27", "").Rows[^1].Value}\"",
        // #987, D22: the question before a downloaded assistant is removed.
        ["shared-rules.json:assistantModelChoice.removal.words.message"] = filled =>
            filled == AssistModelRemovalWording.Message ? null : $"AssistModelRemovalWording says \"{AssistModelRemovalWording.Message}\"",
        ["shared-rules.json:appUpdates.wording.elsewhereWork"] = filled =>
            filled == UpdateWording.ElsewhereWork("{course}") ? null : $"UpdateWording says \"{UpdateWording.ElsewhereWork("{course}")}\"",
        // #720 (the mac's #698): the assistant's Open in Obsidian where Obsidian is not installed.
        ["assist-wording.json:wording.obsidianIsNotOnThisMachine"] = filled =>
            filled == AssistWording.ObsidianIsNotOnThisMachine() ? null : $"AssistWording says \"{AssistWording.ObsidianIsNotOnThisMachine()}\"",
        // Ruling 283.2 and 211.19: the two about a deploy set for later, which carry {awakeThen} too.
        ["assist-wording.json:wording.scheduledDeployNeedsTheComputerAwake"] = filled =>
            filled.Replace("{awakeThen}", ScheduledDeploy.AwakeThenWithTheLidOpen) == AssistWording.ScheduledDeployNeedsTheComputerAwake()
                ? null : $"AssistWording says \"{AssistWording.ScheduledDeployNeedsTheComputerAwake()}\"",
        ["assist-wording.json:wording.scheduleDeployCard"] = filled =>
            filled.Replace("{awakeThen}", ScheduledDeploy.AwakeThenWithTheLidOpen)
                == AssistWording.ScheduleDeployCard("{course} Section {section}", "{destination}", "{moment}")
                ? null : $"AssistWording says \"{AssistWording.ScheduleDeployCard("{course} Section {section}", "{destination}", "{moment}")}\"",
        ["app-rules.json:previewPorts.whenThePreviewNeverAppears.cases[1].sentence"] = filled =>
            filled == PreviewReachability.Sentence(PreviewReachability.Verdict.TheSiteNeverAnswered)
                ? null : $"PreviewReachability says \"{PreviewReachability.Sentence(PreviewReachability.Verdict.TheSiteNeverAnswered)}\"",
        // #921: the words of the token rows, and the line a deploy prints.
        ["shared-rules.json:deployTokens.words.problemCouldNotSave"] = filled =>
            filled.Replace("{passwordStore}", DeployTokenWording.PasswordStoreOnWindows) == DeployTokenWording.Filled(DeployTokenWording.ProblemCouldNotSave)
                ? null : $"DeployTokenWording says \"{DeployTokenWording.ProblemCouldNotSave}\"",
        ["shared-rules.json:deployTokens.words.problemUnheard"] = filled =>
            filled == DeployTokenWording.Filled(DeployTokenWording.ProblemUnheard) ? null : $"DeployTokenWording says \"{DeployTokenWording.ProblemUnheard}\"",
        ["shared-rules.json:deployTokens.deployTimeRefusals.lines.couldNotSave[1]"] = filled =>
            File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1")).Contains($"'{filled}'", StringComparison.Ordinal)
                ? null : "deploy.ps1 does not print it",
        // The launcher prints it; test_launcher_rules.ps1 checks the same line
        // through LauncherRulesContractTests.
        ["app-rules.json:previewPorts.whenNoBlockIsFree.sentence[1]"] = filled =>
            PreviewPs1.Contains("Write-Host \"" + filled + "\"") ? null : "preview.ps1 does not print it word for word",
        // #801 (Russell, 2026-11-13): the Planning tab's three sentences that
        // name the computer. The tab that shows them is PlanningTabView; the words are
        // Core's, so they are said filled here already.
        ["shared-rules.json:unitPlanning.tab.words.cannotShowDescription"] = filled =>
            filled == PlanningTabWording.CannotShowDescription ? null : $"PlanningTabWording says \"{PlanningTabWording.CannotShowDescription}\"",
        ["shared-rules.json:unitPlanning.tab.words.openInBrowserCouldNotOpen"] = filled =>
            filled == PlanningTabWording.OpenInBrowserCouldNotOpen ? null : $"PlanningTabWording says \"{PlanningTabWording.OpenInBrowserCouldNotOpen}\"",
        ["shared-rules.json:unitPlanning.tab.words.openInBrowserNoBrowser"] = filled =>
            filled == PlanningTabWording.OpenInBrowserNoBrowser ? null : $"PlanningTabWording says \"{PlanningTabWording.OpenInBrowserNoBrowser}\"",
        // #811: the Coverage tab's two; its words are said filled by Sentence alone.
        ["shared-rules.json:coverageTab.tab.words.cannotShowDescription"] = filled =>
            filled == CoverageTabWording.Sentence("cannotShowDescription") ? null : $"CoverageTabWording says \"{CoverageTabWording.Sentence("cannotShowDescription")}\"",
        ["shared-rules.json:coverageTab.tab.words.noObsidian"] = filled =>
            filled == CoverageTabWording.Sentence("noObsidian") ? null : $"CoverageTabWording says \"{CoverageTabWording.Sentence("noObsidian")}\"",
    };

    [Fact]
    public void TheWordIsTheContracts()
    {
        Assert.Equal(Machine["placeholder"]!.ToString(), MachineWord.Placeholder);
        Assert.Equal(Machine["windows"]!.ToString(), MachineWord.Name);
        Assert.Equal("restart this PC", MachineWord.Fill("restart this {machine}"));
    }

    [Fact]
    public void EverySentenceTheContractWritesWithTheMachineIsSaidFilled()
    {
        string placeholder = Machine["placeholder"]!.ToString();
        string word = Machine["windows"]!.ToString();
        var usedIn = Machine["usedIn"]!.AsArray().Select(e => e!.ToString()).ToList();
        Assert.NotEmpty(usedIn);
        // A sentence of a surface this app does not have yet is held open by
        // its usedIn entry; it closes the day Said says it. Every other entry is compared and filled as before.
        var deferred = NamedGapLedger.GapsIn(NamedGapLedger.MachineWordUsedIn, usedIn, Said.Keys);
        usedIn = usedIn.Where(entry => !deferred.Contains(entry)).ToList();
        Assert.Equal(usedIn.OrderBy(e => e, StringComparer.Ordinal), Said.Keys.OrderBy(e => e, StringComparer.Ordinal));

        foreach (string entry in usedIn)
        {
            int colon = entry.IndexOf(':');
            JsonNode? node = ContractLoader.LoadJson(entry[..colon]);
            foreach (string step in entry[(colon + 1)..].Split('.'))
            {
                string name = step.Contains('[') ? step[..step.IndexOf('[')] : step;
                node = node![name];
                if (step.Contains('['))
                    node = node![int.Parse(step[(step.IndexOf('[') + 1)..step.IndexOf(']')])];
            }
            string sentence = node!.ToString();
            Assert.True(sentence.Contains(placeholder), $"{entry} does not carry {placeholder}: {sentence}");
            string filled = sentence.Replace(placeholder, word);
            Assert.DoesNotContain("Mac", filled);
            string? wrong = Said[entry](filled);
            Assert.True(wrong is null, $"{entry}: {wrong}; the contract's, filled: \"{filled}\"");
        }
    }

    /// <summary>The Windows-only copies the fill replaced are gone from the contract (#438).</summary>
    [Fact]
    public void TheSupersededWindowsCopiesAreGone()
    {
        Assert.Null(ContractLoader.LoadJson("shared-rules.json")["appUpdates"]!["windowsWording"]!["elsewhereWorkOnWindows"]);
        var noBlock = ContractLoader.LoadJson("app-rules.json")["previewPorts"]!["whenNoBlockIsFree"]!;
        Assert.Null(noBlock["sentenceOnWindows"]);
        Assert.Null(noBlock["sentenceOnWindowsWhy"]);
    }

    /// <summary>
    /// <c>usedIn</c> names every string in <c>contracts/</c> that carries the
    /// placeholder — the record itself, under <c>specialNames.platformWording</c>,
    /// excepted, as on the mac.
    /// </summary>
    [Fact]
    public void EveryPlaceholderInTheContractsIsRecorded()
    {
        string placeholder = Machine["placeholder"]!.ToString();
        var found = new List<string>();
        string dir = Path.Combine(ContractLoader.RepositoryRoot, "contracts");
        int files = 0;
        foreach (string path in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.Ordinal))
        {
            string file = Path.GetFileName(path);
            Walk(JsonNode.Parse(File.ReadAllText(path)), "", p =>
            {
                if (!p.StartsWith("specialNames.platformWording.", StringComparison.Ordinal)) found.Add(file + ":" + p);
            });
            files++;
        }
        Assert.True(files >= 10, "the walk did not read the contract files");
        Assert.Equal(
            Machine["usedIn"]!.AsArray().Select(e => e!.ToString()).OrderBy(e => e, StringComparer.Ordinal),
            found.OrderBy(e => e, StringComparer.Ordinal));

        void Walk(JsonNode? node, string at, Action<string> carries)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (key, child) in o) Walk(child, at.Length == 0 ? key : at + "." + key, carries);
                    break;
                case JsonArray a:
                    for (int i = 0; i < a.Count; i++) Walk(a[i], $"{at}[{i}]", carries);
                    break;
                case JsonValue v when v.TryGetValue<string>(out var s) && s.Contains(placeholder):
                    carries(at);
                    break;
            }
        }
    }
}
