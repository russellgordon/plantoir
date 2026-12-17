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
