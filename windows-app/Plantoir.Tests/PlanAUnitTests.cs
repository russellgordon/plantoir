using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>app-rules.json</c> → <c>outsideAgents.planAUnit</c> (#801 item 5): the
/// two buttons' titles, the opening message for every <c>messageCases</c>
/// case, the trail line, and that both doors carry the message in place of the
/// greeting with no unit-planning reminder. The buttons are <c>PlanningTabView</c>'s.
/// </summary>
public sealed class PlanAUnitTests
{
    private static JsonNode Block() => ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["planAUnit"]!;

    [Fact]
    public void TheWordsAreTheContracts()
    {
        var block = Block();
        Assert.Equal(block["message"]!.ToString(), PlanAUnit.Message);
        // The Revise greeting's two sentences about editing, word for word (ruling 350.1).
        var outside = ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!;
        Assert.Contains($" {outside["greetingEditingSentence"]} {outside["greetingToolsSentence"]} ", PlanAUnit.Message);
        // {handouts} is greetingHandoutsSentence, verbatim (planAUnit.courseIsNamedAs, the mac's #859).
        Assert.Equal(ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["greetingHandoutsSentence"]!.ToString(),
                     ClaudeCodeLauncher.HandoutsSentence);
        Assert.Equal(block["trailLine"]!.ToString(), "{course}" + UnitPlans.TrailSeparator + PlanAUnit.TrailLine);
        var buttons = block["buttons"]!.AsArray();
        var doorsHere = Enum.GetValues<FixWithAssistant.Assistant>().Select(a => a.ToString().ToLowerInvariant()).ToList();
        var held = NamedGapLedger.GapsIn(NamedGapLedger.PlanAUnitButtons,
                                         buttons.Select(b => b!["assistant"]!.ToString()), doorsHere);
        var built = buttons.Where(b => !held.Contains(b!["assistant"]!.ToString())).ToList();
        Assert.Equal(doorsHere.Count, built.Count);
        foreach (var button in built)
        {
            var assistant = Enum.Parse<FixWithAssistant.Assistant>(button!["assistant"]!.ToString(), ignoreCase: true);
            Assert.Equal(button["title"]!.ToString(), PlanAUnit.ButtonTitle(assistant));
        }
        // The event's own record names the same line.
        var entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(e => e!["event"]!.ToString() == "asked an assistant to plan a unit")!;
        Assert.Equal(entry["line"]!.ToString(), block["trailLine"]!.ToString());
        Assert.Equal(block["trailLine"]!.ToString().Replace("{course}", "SNC2D").Replace("{assistant}", "Codex"),
                     PlanAUnit.TrailText("SNC2D", FixWithAssistant.Assistant.Codex));
    }

    [Fact]
    public void TheMessageIsTheContractsForEveryCase()
    {
        var messageCases = Block()["messageCases"]!.AsArray();
        Assert.True(messageCases.Count >= 6);
        foreach (var testCase in messageCases)
        {
            string name = testCase!["name"]!.ToString();
            string text = PlanAUnit.OpeningMessage(testCase["course"]!.ToString(), testCase["courseName"]!.ToString());
            Assert.True(testCase["text"]!.ToString() == text, $"{name}: {text}");
            Assert.DoesNotContain(";", text);
            Assert.DoesNotContain("\"", text);
            Assert.DoesNotContain("\n", text);
        }
    }

    /// <summary>
    /// Every door carries the message in place of the greeting, so no
    /// unit-planning reminder rides along, and the door's own line is plain
    /// (<c>planAUnit.atTheClick</c>).
    /// </summary>
    [Fact]
    public void EveryDoorCarriesTheMessageAndNoReminder()
    {
        string message = PlanAUnit.OpeningMessage("SNC2D", "Grade 10 Science");
        var reading = new UnitPlans.Reading(Array.Empty<UnitPlans.Plan>(), 0);
        var claude = ClaudeCodeLauncher.Prepare(@"C:\x\mcp-SNC2D.json", "SNC2D", "Grade 10 Science", reading, message);
        var codex = CodexLauncher.Prepare(@"C:\x\plantoir-mcp.exe", @"C:\work", "SNC2D", "Grade 10 Science", reading, message);
        var copilot = CopilotLauncher.Prepare(@"C:\x\mcp-SNC2D-copilot.json", "SNC2D", "Grade 10 Science", reading, message);
        foreach (var session in new[] { claude, codex, copilot })
        {
            Assert.Equal(message, session.Arguments[^1]);
            Assert.DoesNotContain(UnitPlans.NoneSentence, session.Arguments[^1]);
            Assert.DoesNotContain(UnitPlans.TrailSeparator, session.TrailText);
        }
    }
}
