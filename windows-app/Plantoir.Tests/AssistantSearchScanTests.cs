using System.Text.RegularExpressions;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1242: reads the tests' own source, and goes red when a test could reach an
/// assistant, or an assistant's set-up, that this PC really has. A unit test
/// that calls a door holds an <see cref="AssistantStandIns"/>. A window test
/// calls no door itself, for it would search the real PC: it drives an app
/// that <c>DrivenApp</c> has told where to look.
/// </summary>
/// <remarks>
/// It reads names: a door reached through a variable, or a program started by
/// its own path, is a reviewer's to see. <see cref="AssistantStandIns"/> stands
/// behind it in the unit tests: there, what the scan misses finds nothing.
/// </remarks>
public class AssistantSearchScanTests
{
    /// <summary>Everything that looks for an assistant, or opens one.</summary>
    private static readonly Regex ADoor = new(
        @"\b(?:(?:ClaudeCode|Codex|Copilot)Launcher\s*\.\s*(?:Open|OpenAsync|Fits|FitsAsync|FindClaude|FindCodex|FindCopilot|CopilotToStart|IsAvailable)\b|OutsideAssistantPresence\s*\.\s*Refresh\b|AssistantSetUp\s*\.\s*DoorFindsIt\b)",
        RegexOptions.CultureInvariant);

    /// <summary>The real account's places for a set-up, its sign-in window, and the places put back to the PC's own.</summary>
    private static readonly Regex NeverInATest = new(
        @"\b(?:SetUpPlaces\s*\.\s*Live|AssistantSetUpCentre\s*\.\s*OpenSignInWindow|AssistantSearch\s*\.\s*(?:UseForTests|LookOnlyInForTests))\b",
        RegexOptions.CultureInvariant);

    /// <summary>The world that downloads and runs; one given answers of its own contacts nobody.</summary>
    private static readonly Regex TheLiveWorld = new(@"\bnew\s+LiveSetUpWorld\s*\(\s*\)", RegexOptions.CultureInvariant);

    private static readonly Regex HoldsStandIns = new(@"\bnew\s+AssistantStandIns\s*\(", RegexOptions.CultureInvariant);

    /// <summary>The one file that sets the places.</summary>
    private const string TheHelper = "Plantoir.Tests/AssistantStandIns.cs";

    private static readonly Dictionary<string, (int Count, string Why)> LiveWorlds = new(StringComparer.Ordinal)
    {
        ["Plantoir.Tests/HiddenSetUpRunTests.cs"] = (2, "runs lines of the test's own, or a program that is not there, in a folder of its own; nothing is fetched"),
        ["Plantoir.Tests/AssistantSetUpPaneTests.cs"] = (1, "only a row is read; nothing is pressed, and its places are a folder of its own"),
    };

    /// <summary>What in this source could reach a really installed assistant or its set-up.</summary>
    internal static List<string> Reaches(string source, bool isAWindowTest)
    {
        string code = SharedStateScanTests.CodeOnly(source);
        var found = new List<string>();
        foreach (Match never in NeverInATest.Matches(code)) found.Add(never.Value);
        bool holdsStandIns = !isAWindowTest && HoldsStandIns.IsMatch(code);
        if (holdsStandIns) return found;
        foreach (Match door in ADoor.Matches(code)) found.Add(door.Value);
        return found;
    }

    [Fact]
    public void NoTestReachesAnAssistantThisPcReallyHas()
    {
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app");
        var wrong = new List<string>();
        int scanned = 0, doors = 0;
        foreach (string project in new[] { "Plantoir.Tests", "Plantoir.UiTests", "Plantoir.UiTests.FirstInstall", "Plantoir.UiTests.FirstInstall.Tests" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) continue;
                scanned++;
                if (relative == TheHelper) continue;
                string source = File.ReadAllText(file);
                string code = SharedStateScanTests.CodeOnly(source);
                doors += ADoor.Matches(code).Count;
                foreach (string reach in Reaches(source, isAWindowTest: project != "Plantoir.Tests")) wrong.Add($"{relative}: {reach}");
                int live = TheLiveWorld.Matches(code).Count;
                int allowed = LiveWorlds.TryGetValue(relative, out var entry) ? entry.Count : 0;
                if (live != allowed) wrong.Add($"{relative}: {live} of new LiveSetUpWorld(), {allowed} allowed");
            }
        }
        Assert.True(scanned > 300, $"the scan read {scanned} files, so it checked almost nothing");
        Assert.True(doors > 5, $"the scan saw {doors} calls of a door, so it no longer knows one");
        wrong.Sort(StringComparer.Ordinal);
        Assert.True(wrong.Count == 0, "These could start an assistant this PC really has (#1242); hold an AssistantStandIns:\n" + string.Join("\n", wrong));
    }

    /// <summary>Every app a window test drives is told to look only in the run's own folder, and sets nothing up for real.</summary>
    [Fact]
    public void EveryDrivenAppIsToldWhereToLook()
    {
        string root = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.UiTests");
        string driven = File.ReadAllText(Path.Combine(root, "DrivenApp.cs")).Replace("\r\n", "\n");
        int told = driven.IndexOf("foreach (string argument in AssistantStandIns.ArgumentsFor(_root, extraArguments)) psi.ArgumentList.Add(argument);", StringComparison.Ordinal);
        Assert.True(told >= 0, "DrivenApp does not say where the assistants are looked for");
        Assert.True(told < driven.IndexOf("Application.Launch(psi)", StringComparison.Ordinal), "the app is started before it is told");
        string standIns = File.ReadAllText(Path.Combine(root, "AssistantStandIns.cs"));
        Assert.Contains("\"--assistants-only-in" + "-for-tests\"", standIns);
        Assert.Contains("\"--assistant-set-ups-pretend-in" + "-for-tests\"", standIns);
    }

    [Theory]
    [InlineData("CodexLauncher.Open(a, b, c);", false, 1)]
    [InlineData("await CopilotLauncher.OpenAsync(a, b, c);", false, 1)]
    [InlineData("string? found = ClaudeCodeLauncher.FindClaude();", false, 1)]
    [InlineData("OutsideAssistantPresence.Refresh();", false, 1)]
    [InlineData("bool there = AssistantSetUp.DoorFindsIt(key);", false, 1)]
    [InlineData("_held = new AssistantStandIns(_stubs); CodexLauncher.Open(a, b, c);", false, 0)]
    [InlineData("using var held = new AssistantStandIns(stubs); CodexLauncher.FindCodex();", true, 1)]
    [InlineData("_held = new AssistantStandIns(_stubs); AssistantSearch.UseForTests(null);", false, 1)]
    [InlineData("var places = SetUpPlaces.Live;", false, 1)]
    [InlineData("ClaudeCodeLauncher.FindServer(a, b, true); CodexLauncher.Arguments(a, b, c, d);", false, 0)]
    [InlineData("Assert.Contains(\"CodexLauncher.Open(\", source); // CodexLauncher.Open(a)", false, 0)]
    public void TheScanSeesADoorWithNoStandInAndNothingElse(string source, bool isAWindowTest, int expected) =>
        Assert.Equal(expected, Reaches(source, isAWindowTest).Count);
}
