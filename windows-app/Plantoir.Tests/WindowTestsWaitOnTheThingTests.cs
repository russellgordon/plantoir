using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #1126: a window test waits for the thing itself, never for a guessed time.
/// This reads the window tests' source. A fixed pause is counted, file by file,
/// and the counts only go down: a new wait is <c>DrivenApp.Until</c>, not a
/// higher count. And how long a class waits for a thing it knows is coming is
/// never less than <c>DrivenApp.LongEnough</c>: 20 s was a false red on a busy
/// VM (2026-12-25).
/// </summary>
/// <remarks>
/// What is still counted is of three kinds: a pause that IS the input (a held
/// key, a pointer at rest), a look that something did NOT happen, and the
/// pauses still to be replaced. The notes (notes/1126-waits.md) say which.
/// It does not see a short ceiling written at the wait itself.
/// </remarks>
public class WindowTestsWaitOnTheThingTests
{
    /// <summary>The fixed pauses there are, by file.</summary>
    private static readonly IReadOnlyDictionary<string, int> Pauses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["AboutDialogLinksUiTests.cs"] = 1,
        ["AcceleratorUnderDialogUiTests.cs"] = 2,
        ["AllBackupsUiTests.cs"] = 2,
        ["CopyAPageEndToEndUiTests.cs"] = 1,
        ["CopyAPageEscapeUiTests.cs"] = 1,
        ["CourseSettingsAutosaveUiTests.cs"] = 3,
        ["DrivenApp.cs"] = 7,
        ["FixWithButtonsUiTests.cs"] = 4,
        ["FolderTrailUiTests.cs"] = 2,
        ["GettingReadyUiTests.cs"] = 1,
        ["HeldKeys.cs"] = 3,
        ["LinksChecklistUiTests.cs"] = 1,
        ["MenuBarUiTests.cs"] = 4,
        ["PageTablesUiTests.cs"] = 6,
        ["PanelHeightUnderSqueezeUiTests.cs"] = 1,
        ["PlanTableUiTests.cs"] = 3,
        ["PlanningTabUiTests.cs"] = 3,
        ["PreviewStartPageUiTests.cs"] = 2,
        ["PrintablePagesUiTests.cs"] = 1,
        ["ProblemsTabUiTests.cs"] = 4,
        ["PublishingDestinationsUiTests.cs"] = 2,
        ["QuestionDialogKeysUiTests.cs"] = 5,
        ["ReferenceCourseUiTests.cs"] = 1,
        ["ReturningToASectionMidDeployUiTests.cs"] = 2,
        ["SettingsUiTests.cs"] = 1,
        ["SidebarDeleteKeyUiTests.cs"] = 1,
        ["StopByKeyboardUiTests.cs"] = 4,
        ["WindowMinimumUiTests.cs"] = 1,
    };

    private const double LeastSeconds = 60;

    private static readonly Regex AComment = new(@"//[^\n]*", RegexOptions.CultureInvariant);
    private static readonly Regex APause = new(@"\b(?:Thread\.Sleep|Task\.Delay)\s*\(", RegexOptions.CultureInvariant);
    private static readonly Regex ACeiling = new(
        @"static readonly TimeSpan (?<name>\w*(?:Patience|LongEnough)) = TimeSpan\.From(?<unit>Seconds|Milliseconds)\((?<count>[\d_.]+)\);", RegexOptions.CultureInvariant);

    internal static int PausesIn(string source) => APause.Matches(AComment.Replace(source, "")).Count;

    /// <summary>The ceilings of this source that are shorter than the least.</summary>
    internal static List<string> TooShortIn(string source)
    {
        var found = new List<string>();
        foreach (Match ceiling in ACeiling.Matches(AComment.Replace(source, "")))
        {
            double count = double.Parse(ceiling.Groups["count"].Value.Replace("_", ""), System.Globalization.CultureInfo.InvariantCulture);
            double seconds = ceiling.Groups["unit"].Value == "Seconds" ? count : count / 1000;
            if (seconds < LeastSeconds) found.Add(ceiling.Value);
        }
        return found;
    }

    private static IEnumerable<(string Name, string Source)> WindowTests()
    {
        string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.UiTests");
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs"))
            yield return (Path.GetFileName(file), File.ReadAllText(file));
    }

    [Fact]
    public void AFixedPauseIsNeverAdded()
    {
        var wrong = new List<string>();
        int scanned = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, source) in WindowTests())
        {
            scanned++;
            seen.Add(name);
            int found = PausesIn(source);
            int allowed = Pauses.GetValueOrDefault(name);
            if (found > allowed) wrong.Add($"{name}: {found} fixed pauses, {allowed} allowed. Wait for the thing itself with DrivenApp.Until.");
            if (found < allowed) wrong.Add($"{name}: {found} fixed pauses now, {allowed} allowed. Lower its count, so it cannot go up again.");
        }
        foreach (string name in Pauses.Keys)
            if (!seen.Contains(name)) wrong.Add($"{name} is gone: remove its entry");
        Assert.True(scanned > 80, $"the scan read {scanned} files, so it checked almost nothing");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void NoClassGivesUpOnAThingSoonerThanAMinute()
    {
        var wrong = new List<string>();
        foreach (var (name, source) in WindowTests())
            foreach (string ceiling in TooShortIn(source)) wrong.Add($"{name}: {ceiling} Use DrivenApp.LongEnough.");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void TheScanSeesAPauseAndAShortCeilingAndNothingElse()
    {
        Assert.Equal(2, PausesIn("Thread.Sleep(5); await Task.Delay(5);\n// Thread.Sleep(5);\nKeyboard.Type(key);"));
        Assert.Single(TooShortIn("private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);"));
        Assert.Empty(TooShortIn("private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);"));
        Assert.Empty(TooShortIn("private static readonly TimeSpan Patience = DrivenApp.LongEnough;"));
    }
}
