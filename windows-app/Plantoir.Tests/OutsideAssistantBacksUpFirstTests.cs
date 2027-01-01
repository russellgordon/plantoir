using System.Reflection;
using ModelContextProtocol.Server;
using Plantoir.Mcp;

namespace Plantoir.Tests;

/// <summary>
/// #949 W9 (Round 27 number 5; the mac's M9): what Plantoir tells an outside
/// assistant says, once, that it backs up the course before the first change of
/// a conversation, with a tool this server really lists.
/// </summary>
public sealed class OutsideAssistantBacksUpFirstTests
{
    /// <summary>MUST FAIL with the sentence taken out of the instructions, or said twice.</summary>
    [Fact]
    public void TheInstructionsSayToBackUpFirstOnce()
    {
        string text = McpInstructions.Text;
        int at = text.IndexOf(McpInstructions.BackUpBeforeTheFirstChange, StringComparison.Ordinal);
        Assert.True(at >= 0, "the instructions do not say to back up first");
        Assert.Equal(-1, text.IndexOf(McpInstructions.BackUpBeforeTheFirstChange, at + 1, StringComparison.Ordinal));
        Assert.Equal("Before the first change you make to a course in this conversation, back up that course with back_up_course.",
                     McpInstructions.BackUpBeforeTheFirstChange);
    }

    /// <summary>
    /// #1243: the instructions open with the contract's paragraph on editing
    /// pages and backing up (<c>app-rules.json</c> → <c>outsideAgents</c> →
    /// <c>toolInstructionsOnEditingPages</c>), and the mac opens its own with the
    /// same one. MUST FAIL with any word of it changed, or with something put before it.
    /// </summary>
    [Fact]
    public void TheInstructionsOpenWithTheContractsWordsOnEditingPages()
    {
        string wanted = ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["toolInstructionsOnEditingPages"]!.ToString();
        Assert.Contains("edit the page's file yourself", wanted);
        Assert.StartsWith(wanted + "\n\n", McpInstructions.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// #1243: what the instructions say about editing a page's file and backing
    /// up is said in that first paragraph and nowhere else, so the two platforms
    /// cannot say it differently. MUST FAIL with the old sentence put back under
    /// "Taking things back".
    /// </summary>
    [Fact]
    public void NothingAfterTheFirstParagraphSaysHowToEditAFile()
    {
        int end = McpInstructions.Text.IndexOf("\n\n", StringComparison.Ordinal);
        string rest = McpInstructions.Text[end..];
        Assert.DoesNotContain("files directly", rest, StringComparison.Ordinal);
        Assert.DoesNotContain("edit the page's file", rest, StringComparison.Ordinal);
    }

    /// <summary>MUST FAIL with a tool name the server does not list.</summary>
    [Fact]
    public void ItNamesAToolTheServerLists()
    {
        var listed = new HashSet<string>(StringComparer.Ordinal);
        foreach (MethodInfo method in typeof(PlantoirTools).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
        {
            if (method.GetCustomAttribute<McpServerToolAttribute>() is { Name: { } name }) listed.Add(name);
        }
        Assert.Contains(McpInstructions.BackUpToolName, listed);
        Assert.Contains(McpInstructions.BackUpToolName, McpInstructions.BackUpBeforeTheFirstChange);
    }
}
