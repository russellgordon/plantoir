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
/// <para>What is still counted is of three kinds: a pause that IS the input (a
/// held key, a pointer at rest), a look that something did NOT happen, and the
/// pauses still to be replaced. The notes (notes/1126-waits.md) say which.
/// FlaUI's <c>Wait.UntilInputIsProcessed</c> is counted with them: it waits for
/// no input, it only sleeps for a tenth of a second.</para>
/// <para>A short ceiling is seen where it is declared, field or local, and where
/// it is the second argument of a <c>Retry</c>. Not seen: one handed to a
/// helper of the tests' own (<c>FindOrNull</c>'s <c>within</c>), one reckoned
/// from other numbers, and code that follows a <c>//</c> inside a string.</para>
/// </remarks>
public class WindowTestsWaitOnTheThingTests
{
    /// <summary>The fixed pauses there are, by file.</summary>
    private static readonly IReadOnlyDictionary<string, int> Pauses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["AcceleratorUnderDialogUiTests.cs"] = 2,
        ["AllBackupsUiTests.cs"] = 2,
        ["ClubSettingsUiTests.cs"] = 1,
        ["CourseSettingsAutosaveUiTests.cs"] = 9,
        ["CoverageTabUiTests.cs"] = 1,
        ["DrivenApp.cs"] = 7,
        ["FixWithButtonsUiTests.cs"] = 3,
        ["HeldKeys.cs"] = 3,
        ["LinksChecklistUiTests.cs"] = 1,
        ["MenuAccessKeyUiTests.cs"] = 7,
        ["MenuBarUiTests.cs"] = 3,
        ["MyProgressSettingsUiTests.cs"] = 1,
        ["NewCourseClubBoxUiTests.cs"] = 2,
        ["PageTablesUiTests.cs"] = 3,
        ["PlanningTabUiTests.cs"] = 3,
        ["PreviewStartPageUiTests.cs"] = 2,
        ["PrintablePagesUiTests.cs"] = 1,
        ["QuestionDialogKeysUiTests.cs"] = 4,
        ["ReturningToASectionMidDeployUiTests.cs"] = 2,
        ["SectionSettingsUiTests.cs"] = 1,
        ["SidebarDeleteKeyUiTests.cs"] = 1,
        ["Steps.cs"] = 1,
        ["StopByKeyboardUiTests.cs"] = 2,
        ["WindowMinimumUiTests.cs"] = 1,
        ["WindowWatch.cs"] = 3,
    };

    /// <summary>
    /// The <c>Retry</c> calls that give up in less than a minute, by file: a
    /// look that something does not happen, a press made again when the first did
    /// nothing, a reading that is only reported, and a few still to be raised.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, int> ShortRetries = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["CourseSettingsAutosaveUiTests.cs"] = 2,
        ["CourseSettingsCaptionUiTests.cs"] = 1,
        ["DialogHelpUiTests.cs"] = 1,
        ["DrivenApp.cs"] = 5,
        ["EndToEnd.cs"] = 2,
        ["FixWithButtonsUiTests.cs"] = 1,
        ["LinksChecklistUiTests.cs"] = 1,
        ["PageTablesUiTests.cs"] = 1,
        ["PlaceholderFieldNamesUiTests.cs"] = 1,
        ["PreviewStartPageUiTests.cs"] = 3,
        ["PrintablePagesUiTests.cs"] = 1,
        ["ProblemsTabUiTests.cs"] = 4,
        ["QuestionDialogKeysUiTests.cs"] = 1,
        ["RemoveAndRestoreAskNothingUiTests.cs"] = 1,
        ["SidebarNamesUiTests.cs"] = 1,
        ["SpecialFoldersHelpUiTests.cs"] = 1,
        ["WizardToPreviewUiTests.cs"] = 1,
    };

    /// <summary>The short times that are declared because they are what is tested, or are how long before asking again.</summary>
    private static readonly IReadOnlySet<string> ShortOnPurpose = new HashSet<string>(StringComparer.Ordinal)
    {
        "AskAgainAfter",      // a request to minimise is made again
        "AQuickTrip",         // how long the teacher is away in the test
        "StaysUpFor",         // a look that the app does not end
        "EndsWithin", "ExitWithin",   // the app must be gone this soon
        "SettlingLimit", "EmptyLimit", "UnreadableLimit", "LicenceNextLimit", "MaxLookAge", "MaxLookGap",   // the first install's own rules
    };

    private const double LeastSeconds = 60;

    // Not after a colon: an address in a string is no comment.
    private static readonly Regex AComment = new(@"(?<!:)//[^\n]*", RegexOptions.CultureInvariant);
    private static readonly Regex APause = new(@"\b(?:Thread\.Sleep|Task\.Delay|UntilInputIsProcessed)\s*\(", RegexOptions.CultureInvariant);
    private static readonly Regex ADeclaredTime = new(
        @"\b(?:TimeSpan|var) (?<name>\w+) = TimeSpan\.From(?<unit>Seconds|Milliseconds|Minutes)\((?<count>[\d_.]+)\);", RegexOptions.CultureInvariant);
    private static readonly Regex ARetry = new(@"\bRetry\.While\w+\s*(?:<[^>\n]*>)?\s*\(", RegexOptions.CultureInvariant);
    private static readonly Regex ATime = new(@"^\s*TimeSpan\.From(?<unit>Seconds|Milliseconds|Minutes)\((?<count>[\d_.]+)\)\s*$", RegexOptions.CultureInvariant);

    internal static int PausesIn(string source) => APause.Matches(AComment.Replace(source, "")).Count;

    private static bool IsShort(Match time)
    {
        double count = double.Parse(time.Groups["count"].Value.Replace("_", ""), System.Globalization.CultureInfo.InvariantCulture);
        double seconds = time.Groups["unit"].Value switch { "Minutes" => count * 60, "Milliseconds" => count / 1000, _ => count };
        return seconds < LeastSeconds;
    }

    /// <summary>The declared times of this source that are shorter than the least, and not so on purpose.</summary>
    internal static List<string> TooShortIn(string source)
    {
        var found = new List<string>();
        foreach (Match time in ADeclaredTime.Matches(AComment.Replace(source, "")))
            if (IsShort(time) && !ShortOnPurpose.Contains(time.Groups["name"].Value)) found.Add(time.Value);
        return found;
    }

    /// <summary>How many <c>Retry</c> calls of this source give up in less than the least.</summary>
    internal static int ShortRetriesIn(string source)
    {
        string code = AComment.Replace(source, "");
        int found = 0;
        foreach (Match retry in ARetry.Matches(code))
            if (SecondArgument(code, retry.Index + retry.Length) is { } ceiling && ATime.Match(ceiling) is { Success: true } time && IsShort(time))
                found++;
        return found;
    }

    /// <summary>The second argument of the call whose arguments begin at <paramref name="start"/>, or null when it has only one.</summary>
    private static string? SecondArgument(string code, int start)
    {
        int depth = 1;
        int argument = 1;
        for (int at = start; at < code.Length; at++)
        {
            char letter = code[at];
            if (letter is '(' or '[' or '{') depth++;
            else if (letter is ')' or ']' or '}')
            {
                depth--;
                if (depth == 0) return argument == 2 ? code[start..at] : null;
            }
            else if (letter == ',' && depth == 1)
            {
                if (argument == 2) return code[start..at];
                argument++;
                start = at + 1;
            }
        }
        return null;
    }

    // A class at the left edge, with the attributes on the lines above it.
    private static readonly Regex AClass = new(@"(?<attributes>(?:^\[[^\n]*\n)*)^(?:(?:public|internal|sealed|static|abstract|partial) )*class (?<name>\w+)",
                                               RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>The classes of this source that start Plantoir and do not stand in the one collection that keeps them apart.</summary>
    internal static List<string> NotOneAtATimeIn(string source)
    {
        string code = AComment.Replace(source.Replace("\r\n", "\n"), "");
        MatchCollection classes = AClass.Matches(code);
        var found = new List<string>();
        for (int at = 0; at < classes.Count; at++)
        {
            int end = at + 1 < classes.Count ? classes[at + 1].Index : code.Length;
            bool startsPlantoir = code[classes[at].Index..end].Contains("new DrivenApp(", StringComparison.Ordinal);
            bool isKeptApart = classes[at].Groups["attributes"].Value.Contains("[Collection(\"drives the real app\")]", StringComparison.Ordinal);
            if (startsPlantoir && !isKeptApart) found.Add(classes[at].Groups["name"].Value);
        }
        return found;
    }

    private static IEnumerable<(string Name, string Source)> WindowTests()
    {
        foreach (string project in new[] { "Plantoir.UiTests", "Plantoir.UiTests.FirstInstall" })
        {
            string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project);
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                string[] parts = Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar);
                if (parts[0] is "bin" or "obj") continue;
                yield return (parts[^1], File.ReadAllText(file));
            }
        }
    }

    /// <summary>What differs between the counts allowed and those found, either way: a count only goes down.</summary>
    private static List<string> Differences(IReadOnlyDictionary<string, int> allowedByFile, Func<string, int> count, string what)
    {
        var wrong = new List<string>();
        int scanned = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, source) in WindowTests())
        {
            scanned++;
            seen.Add(name);
            int found = count(source);
            int allowed = allowedByFile.GetValueOrDefault(name);
            if (found > allowed) wrong.Add($"{name}: {found} {what}, {allowed} allowed. Wait for the thing itself with DrivenApp.Until.");
            if (found < allowed) wrong.Add($"{name}: {found} {what} now, {allowed} allowed. Lower its count, so it cannot go up again.");
        }
        foreach (string name in allowedByFile.Keys)
            if (!seen.Contains(name)) wrong.Add($"{name} is gone: remove its entry");
        Assert.True(scanned > 80, $"the scan read {scanned} files, so it checked almost nothing");
        return wrong;
    }

    [Fact]
    public void AFixedPauseIsNeverAdded()
    {
        List<string> wrong = Differences(Pauses, PausesIn, "fixed pauses");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void AShortRetryIsNeverAdded()
    {
        List<string> wrong = Differences(ShortRetries, ShortRetriesIn, "waits that give up in less than a minute");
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

    /// <summary>
    /// #1022: xUnit runs classes side by side unless they share a collection. Two
    /// that were in none each started a Plantoir at once: both previews were given
    /// port 8081, and the second ended with "address already in use" (2026-12-31).
    /// </summary>
    [Fact]
    public void EveryClassThatStartsPlantoirRunsAlone()
    {
        var wrong = new List<string>();
        int starting = 0;
        foreach (var (name, source) in WindowTests())
        {
            if (source.Contains("new DrivenApp(", StringComparison.Ordinal)) starting++;
            foreach (string one in NotOneAtATimeIn(source)) wrong.Add($"{name}: {one} needs [Collection(\"drives the real app\")].");
        }
        Assert.True(starting > 50, $"only {starting} files start Plantoir, so the scan checked almost nothing");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void TheScanSeesAClassThatIsNotKeptApart()
    {
        const string Body = "public class One\n{\n    using var app = new DrivenApp(Write);\n}\n";
        Assert.Equal(new[] { "One" }, NotOneAtATimeIn(Body));
        Assert.Empty(NotOneAtATimeIn("[Collection(\"drives the real app\")]\n" + Body));
        Assert.Equal(new[] { "One" }, NotOneAtATimeIn("[Collection(\"drives the real app\")]\npublic class Two\n{\n}\n\n" + Body));
        Assert.Empty(NotOneAtATimeIn("public class Three\n{\n    // new DrivenApp(Write)\n}\n"));
    }

    [Fact]
    public void TheScanSeesAPauseAndAShortCeilingAndNothingElse()
    {
        Assert.Equal(3, PausesIn("Thread.Sleep(5); await Task.Delay(5);\n// Thread.Sleep(5);\nKeyboard.Type(key); Wait.UntilInputIsProcessed();"));
        Assert.Equal(1, PausesIn("Open(\"http://localhost\"); Thread.Sleep(5);"));
        Assert.Single(TooShortIn("private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);"));
        Assert.Empty(TooShortIn("private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);"));
        Assert.Empty(TooShortIn("private static readonly TimeSpan Patience = DrivenApp.LongEnough;"));
        Assert.Single(TooShortIn("TimeSpan patience = TimeSpan.FromSeconds(15);"));
        Assert.Single(TooShortIn("var wait = TimeSpan.FromMinutes(0.5);"));
        Assert.Empty(TooShortIn("private static readonly TimeSpan StaysUpFor = TimeSpan.FromSeconds(5);"));
        Assert.Equal(1, ShortRetriesIn("Retry.WhileNull(() => Find(one, two), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result"));
        Assert.Equal(0, ShortRetriesIn("Retry.WhileNull(() => Find(one, TimeSpan.FromSeconds(1)), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result"));
        Assert.Equal(0, ShortRetriesIn("Retry.WhileTrue(() => IsUp(), TimeSpan.FromMinutes(3)).Result"));
    }
}
