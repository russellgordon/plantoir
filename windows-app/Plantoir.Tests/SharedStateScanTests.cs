using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #1096: a value every thread can reach and change is changed under a lock.
/// C# has no check for it, as Swift 6 has on the Mac, so this reads the
/// product's source: every static that can change, and every static collection,
/// may be written only inside a <c>lock</c> or by <c>Interlocked</c>. What is
/// written otherwise is counted, file by file, with the reason it is safe. The
/// counts only go down: a new one is given a lock, not a higher count.
/// </summary>
/// <remarks>
/// It cannot see a READ outside the lock, nor a field of an object two threads
/// share, nor a private static written through its class's name from a type
/// inside it, or handed on by <c>ref</c> or <c>out</c>: those are a
/// reviewer's. A lock held by the caller counts as none here and is named in
/// the reason.
/// </remarks>
public class SharedStateScanTests
{
    /// <summary>The writes with no lock in sight, by file, and why each is safe.</summary>
    private static readonly Dictionary<string, (int Count, string Why)> Allowed = new(StringComparer.Ordinal)
    {
        ["Plantoir/App.xaml.cs"] = (13, "the interface thread's own: the app's windows, its launch and its quit; the settings and the updater are set as it launches"),
        ["Plantoir/MainWindow.xaml.cs"] = (2, "the interface thread's own"),
        ["Plantoir/Services/BackupSpaceNews.cs"] = (4, "the interface thread's own: the news is taken there"),
        ["Plantoir/Services/CourseNameCatalogs.cs"] = (2, "the interface thread's own; the same list whoever reads it first"),
        ["Plantoir/Services/ScheduledPublishNotifier.cs"] = (1, "once, as the app launches"),
        ["Plantoir/Services/SessionEnding.cs"] = (2, "the interface thread's own: Windows' own message to the window"),
        ["Plantoir/ViewModels/WorkspaceViewModel.cs"] = (4, "the interface thread's own"),
        ["Plantoir/Views/CopyAPageDialog.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir/Views/DeleteAnOldWebsiteDialog.cs"] = (1, "a UI test's hook, null in the app; a Debug build only"),
        ["Plantoir/Views/FolderActions.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir/Views/FolderIcons.cs"] = (1, "the interface thread's own"),
        ["Plantoir/Views/HelpWindow.cs"] = (2, "the interface thread's own"),
        ["Plantoir/Views/LicenceAgreementWindow.cs"] = (2, "the interface thread's own"),
        ["Plantoir/MainWindow.TheFolderIsAway.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir/Views/LinksChecklistDialog.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir/Views/LocalPagesEnvironment.cs"] = (3, "the interface thread's own"),
        ["Plantoir/Views/PlanShareDialog.cs"] = (2, "the interface thread's own"),
        ["Plantoir/Views/PreviewBrowserEnvironment.cs"] = (1, "the interface thread's own"),
        ["Plantoir/Views/SectionDetailView.xaml.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir/Views/SectionScheduleDialog.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir/Views/SectionVerbDialog.cs"] = (1, "a UI test's hook, null in the app; a Debug build only"),
        ["Plantoir/Views/SettingsWindow.cs"] = (2, "the interface thread's own"),
        ["Plantoir/Views/SidebarPane.ReferenceGroups.cs"] = (2, "the interface thread's own"),
        ["Plantoir/Views/StartOfYearDialog.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Assist/ChangesLeftPartWay.cs"] = (1, "a UI test's hook, null in the app; a Debug build only"),
        ["Plantoir.Core/Assist/LocalModel.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Assist/TaskScheduling.cs"] = (4, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/AgentGuidance.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/AppDataRoot.cs"] = (1, "volatile, set once as the process starts"),
        ["Plantoir.Core/Models/AppSettings.cs"] = (1, "a test's own file; null in the app"),
        ["Plantoir.Core/Models/BackupSpaceKeeper.cs"] = (2, "a test run's own mark, and a volatile one set once as plantoir-mcp starts"),
        ["Plantoir.Core/Models/CourseActivity.cs"] = (2, "under _gate, which its caller holds (each name ends Locked)"),
        ["Plantoir.Core/Models/CourseArchiver.cs"] = (1, "under BackupHolds.Gate, which its caller holds"),
        ["Plantoir.Core/Models/CoursePageCopy.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/CourseRenamer.cs"] = (2, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/CourseRestorer.cs"] = (3, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/DeployTokenStates.cs"] = (1, "volatile, set once as the app starts"),
        ["Plantoir.Core/Models/DeployedFolderServer.cs"] = (1, "the system's own list; a test's stand-in"),
        ["Plantoir.Core/Models/DeployedFolderShows.cs"] = (1, "set once as the app starts"),
        ["Plantoir.Core/Models/FolderContainers.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/LastViewedPages.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/ObsidianClosingQuestion.cs"] = (3, "the interface thread's own"),
        ["Plantoir.Core/Models/ObsidianFigureAddOnsOffer.cs"] = (5, "the interface thread's own: what this run remembers of Open in Obsidian"),
        ["Plantoir.Core/Models/PreviewReportStep.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/ReferenceLock.cs"] = (1, "the teacher's own account; a test's stand-in"),
        ["Plantoir.Core/Models/SectionAdder.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/SectionProblems.cs"] = (2, "under ProblemsAcknowledgements.Gate, which its caller holds; and a test's folder for the builds"),
        ["Plantoir.Core/Models/SpecialFolderRenamer.cs"] = (5, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/StartOfYearGoing.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Models/ToolchainReadiness.cs"] = (6, "tests' hooks; the log line's way out, set once as the app starts; and the last guidance pass, set at every refresh and read only by tests"),
        ["Plantoir.Core/Models/UnitWordRenamer.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Scripting/ActivityTrail.cs"] = (2, "under _lock, which its caller holds"),
        ["Plantoir.Core/SharedMedia/SharedMediaSweeping.cs"] = (1, "a test run's own mark"),
        ["Plantoir.Core/Undo/UndoMenuAnswer.cs"] = (1, "a test's hook, null in the app"),
        ["Plantoir.Core/Undo/UndoReach.cs"] = (2, "set once as the app starts, or by a test"),
        ["Plantoir.Core/Undo/UndoStepLease.cs"] = (2, "a test's hook, null in the app"),
    };

    // ---- Reading the source --------------------------------------------------------

    private static readonly Regex TextOrComment = new(
        @"""""""[\s\S]*?""""""|(?:@\$|\$@|@)""(?:[^""]|"""")*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])[^'\n]{0,8}'|//[^\n]*|/\*[\s\S]*?\*/", RegexOptions.CultureInvariant);

    private static readonly Regex AStaticField = new(
        @"(?m)^[ \t]*(?<attr>(?:\[[^\]\n]*\]\s*)*)(?<mod>(?:(?:public|private|protected|internal|new|volatile|unsafe|static|readonly)\s+)+)(?<type>(?!class\b|struct\b|record\b|enum\b|interface\b|event\b|partial\b|async\b|extern\b|implicit\b|explicit\b|const\b|delegate\b|override\b|void\b|using\b)[\w.:]+(?:<[^;=(){}]*>)?(?:\[\])?\??|\([^;={}]*?\)\??(?=\s+\w+\s*[;=]))\s+(?<name>\w+(?:\s*,\s*\w+)*)\s*(?<end>;|=(?![=>])|\{(?=[^{}]*\bset\s*;)|\{(?=\s*get;\s*\}\s*=))", RegexOptions.CultureInvariant);

    private static readonly Regex ACollection = new(@"^(?:System\.Collections\.Generic\.)?(?:Dictionary|List|HashSet|Queue|Stack|SortedDictionary|SortedSet|LinkedList|StringBuilder)\b", RegexOptions.CultureInvariant);

    private static readonly Regex ALock = new(@"\block\s*\(", RegexOptions.CultureInvariant);

    private const string Changes =
        @"\s*(?:=(?![=>])|\+\+|--|[-+*/|&^]=|\?\?=|(?:\[[^\]]*\]\s*=(?![=>]))|\.(?:Add|Remove|Clear|Insert|RemoveAll|RemoveAt|RemoveRange|AddRange|Enqueue|Dequeue|Push|Pop|TryAdd|UnionWith|ExceptWith|Append|AppendLine|TryDequeue|TryPop|Sort)\s*\()";

    /// <summary>
    /// The places a static of this source can be written with no lock: each
    /// write in its own file, and one for a static other files may set.
    /// </summary>
    internal static List<string> WrittenWithNoLock(string source)
    {
        string code = CodeOnly(source);
        var isLocked = new bool[code.Length];
        var statementBegins = new int[code.Length];
        var blocks = new Stack<bool>();
        blocks.Push(false);
        int begins = 0;
        for (int i = 0; i < code.Length; i++)
        {
            char c = code[i];
            if (c == '{')
            {
                blocks.Push(blocks.Peek() || ALock.IsMatch(code[begins..i]));
                begins = i + 1;
            }
            else if (c == '}')
            {
                if (blocks.Count > 1) blocks.Pop();
                begins = i + 1;
            }
            else if (c == ';') begins = i + 1;
            isLocked[i] = blocks.Peek();
            statementBegins[i] = begins;
        }

        var found = new List<string>();
        foreach (Match field in AStaticField.Matches(code))
        {
            string[] words = field.Groups["mod"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (!words.Contains("static") || field.Groups["attr"].Value.Contains("ThreadStatic", StringComparison.Ordinal)) continue;
            bool neverReplaced = words.Contains("readonly");
            bool isAProperty = field.Groups["end"].Value == "{";
            int after = field.Index + field.Length;
            bool readOnlyProperty = isAProperty && !Regex.IsMatch(code[after..code.IndexOf('}', after)], @"\bset\b");
            if ((neverReplaced || readOnlyProperty) && !ACollection.IsMatch(field.Groups["type"].Value)) continue;
            string names = field.Groups["name"].Value;
            bool othersMaySetIt = !neverReplaced && !words.Contains("private") && (words.Contains("public") || words.Contains("internal"));
            if (isAProperty || othersMaySetIt)
            {
                found.Add($"{LineOf(code, field.Groups["name"].Index)}: {names} can be changed from any file");
                continue;
            }
            foreach (string name in Regex.Split(names, @"\s*,\s*"))
            {
                var aWrite = new Regex(@"(?<![\w.])" + name + Changes + @"|(?:\+\+|--)\s*" + name + @"\b", RegexOptions.CultureInvariant);
                foreach (Match write in aWrite.Matches(code))
                {
                    int at = write.Index;
                    if (at >= field.Index && at < field.Index + field.Length) continue;
                    if (isLocked[at] || ALock.IsMatch(code[statementBegins[at]..at])) continue;
                    found.Add($"{LineOf(code, at)}: {name}");
                }
            }
        }
        return found;
    }

    /// <summary>The source with its comments gone and its texts empty, every line where it was.</summary>
    internal static string CodeOnly(string source) => TextOrComment.Replace(source.Replace("\r\n", "\n"), WithItsLinesKept);

    private static string WithItsLinesKept(Match part)
    {
        bool isText = part.Value[0] is '"' or '@' or '$';
        return (isText ? "\"\"" : " ") + new string('\n', part.Value.Count(c => c == '\n'));
    }

    private static int LineOf(string code, int index) => code.AsSpan(0, index).Count('\n') + 1;

    private static string WindowsApp
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            {
                string candidate = Path.Combine(folder.FullName, "windows-app");
                if (Directory.Exists(Path.Combine(candidate, "Plantoir.Core"))) return candidate;
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }

    // ---- The tests -----------------------------------------------------------------

    [Fact]
    public void EveryStaticThatChangesIsUnderALockOrNamedWithAReason()
    {
        string root = WindowsApp;
        int scanned = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var wrong = new List<string>();
        foreach (string project in new[] { "Plantoir", "Plantoir.Core", "Plantoir.Mcp", "PtyDriver" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)) continue;
                scanned++;
                List<string> found = WrittenWithNoLock(File.ReadAllText(file));
                if (found.Count == 0) continue;
                seen.Add(relative);
                int allowed = Allowed.TryGetValue(relative, out var entry) ? entry.Count : 0;
                if (found.Count > allowed) wrong.Add($"{relative}: {found.Count}, {allowed} allowed. Put the new one under a lock:\n    " + string.Join("\n    ", found));
                if (found.Count < allowed) wrong.Add($"{relative}: {found.Count} now, {allowed} allowed. Lower its count, so it cannot go up again.");
            }
        }
        foreach (string file in Allowed.Keys)
        {
            if (!seen.Contains(file)) wrong.Add($"{file} has none any more: remove its entry");
        }
        Assert.True(scanned > 300, $"the scan read {scanned} files, so it checked almost nothing");
        wrong.Sort(StringComparer.Ordinal);
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Theory]
    [InlineData("private static int _count; void A() { _count++; }", 1)]
    [InlineData("private static int _count; void A() { lock (Gate) _count++; }", 0)]
    [InlineData("private static int _count; void A() { lock (Gate) { if (x) { _count = 2; } } _count = 3; }", 1)]
    [InlineData("private static int _count; void A() { Interlocked.Increment(ref _count); if (_count == 2) return; }", 0)]
    [InlineData("private static readonly List<int> Seen = new(); void A() { Seen.Add(1); }", 1)]
    [InlineData("private static readonly Dictionary<string, int> Seen = new(); void A() { lock (Gate) Seen[\"a\"] = 1; Seen[\"b\"] = 2; }", 1)]
    [InlineData("private static readonly HashSet<string> Words = new() { \"a\" }; bool A(string b) => Words.Contains(b);", 0)]
    [InlineData("public static Action? Hook { get; set; }", 1)]
    [InlineData("internal static Action? Hook;", 1)]
    [InlineData("public static HashSet<string> Seen { get; } = new();", 1)]
    [InlineData("public static IReadOnlyList<string> Words { get; } = new[] { \"a\" };", 0)]
    [InlineData("[ThreadStatic] internal static Action? Hook;", 0)]
    [InlineData("private static A? _one; public static A One { get { lock (Gate) return _one ??= new(); } }", 0)]
    [InlineData("private static A? _one; public static A One => _one ??= new();", 1)]
    [InlineData("private int _count; void A() { _count++; } // private static int _other; _other = 1;", 0)]
    [InlineData("public static int Answer => 42; public static string Name(string a = \"b\") { return a; }", 0)]
    public void TheScanSeesAWriteWithNoLockAndNothingElse(string source, int expected)
    {
        // Each member on a line of its own, as in a file.
        Assert.Equal(expected, WrittenWithNoLock(source.Replace("; void", ";\nvoid").Replace("; public", ";\npublic")).Count);
    }
}
