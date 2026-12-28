using System.Text.RegularExpressions;

namespace Plantoir.Tests;

/// <summary>
/// #1126, #1022: the app waits for the thing itself, never for a guessed time.
/// This reads the app's source. A timed wait says on its own line why it is a
/// time, after <c>// timed:</c>; one with no reason is a new guess, and fails.
/// </summary>
/// <remarks>
/// <para>A reason is one of these: the time IS what is wanted (a ruled delay, an
/// animation, a count of seconds); it is only the bound of a wait that an event
/// ends; or it is the pace of looks at another program, which announces nothing.
/// "To let it settle" is none of them: find what says that it has settled.</para>
/// <para>Not seen: a bound given to an event's own wait (<c>WaitAsync</c>,
/// <c>WaitOne</c>, <c>CancelAfter</c>), which the event ends, and a pause that
/// is written down elsewhere and handed in under another name. Nor a bare
/// <c>.Wait(150)</c> or <c>WaitForExit(150)</c>, a timer made by <c>new(...)</c>
/// where its field is declared elsewhere, or a <c>new DispatcherTimer</c> whose
/// brace is on the next line: a reviewer looks for those.</para>
/// </remarks>
public class AppWaitsOnTheThingTests
{
    // MARK: - Stored properties

    /// <summary>Stages the pictures of Plantoir's own website, and never runs for a teacher.</summary>
    private const string PicturesOnly = "MarketingShotCapturer.cs";

    // Not after a colon: an address in a string is no comment.
    private static readonly Regex AComment = new(@"(?<!:)//.*$", RegexOptions.CultureInvariant);
    private static readonly Regex ATimedWait = new(
        @"\bTask\.Delay\b|\bThread\.Sleep\b|\bSpinWait\b|\bSpinUntil\b"
        + @"|\bnew\s+(?:[\w.]+\.)?(?:Dispatcher|Periodic)?Timer\s*[({]|\b\w*Timer\??\s+\w+\s*=\s*new\s*\(|\.CreateTimer\s*\(",
        RegexOptions.CultureInvariant);
    private static readonly Regex AReason = new(@"// timed: (?<why>\S.{9,})$", RegexOptions.CultureInvariant);
    // Words for a guess: each says that something is waited for, and not what tells that it has come.
    private static readonly Regex AGuess = new(@"\bsettl|\ba moment\b|\bto be safe\b|\bcatch(?:es|ing)? up\b|\bcaught up\b",
                                               RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // MARK: - Functions

    /// <summary>The lines of this source that wait for a time and do not say why, and how many wait for one at all.</summary>
    private static (List<string> WithNoReason, int All) TimedWaitsIn(string source)
    {
        var withNoReason = new List<string>();
        int all = 0;
        foreach (string line in source.Replace("\r\n", "\n").Split('\n'))
        {
            if (!ATimedWait.IsMatch(AComment.Replace(line, ""))) continue;
            all++;
            if (AReason.Match(line) is not { Success: true } reason || AGuess.IsMatch(reason.Groups["why"].Value)) withNoReason.Add(line.Trim());
        }
        return (withNoReason, all);
    }

    [Fact]
    public void ATimedWaitInTheAppSaysWhyItIsATime()
    {
        var wrong = new List<string>();
        int found = 0;
        foreach (string project in new[] { "Plantoir", "Plantoir.Core", "Plantoir.Mcp" })
        {
            string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project);
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                string[] parts = Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar);
                if (parts[0] is "bin" or "obj" || parts[^1] == PicturesOnly) continue;
                var (withNoReason, all) = TimedWaitsIn(File.ReadAllText(file));
                found += all;
                foreach (string line in withNoReason) wrong.Add($"{parts[^1]}: {line}");
            }
        }
        Assert.True(found > 30, $"the scan saw {found} timed waits, so it read almost nothing");
        Assert.True(wrong.Count == 0,
                    "Wait for the thing itself. If it must be a time, say why at the end of the line, after \"// timed: \".\n" + string.Join("\n", wrong));
    }

    [Theory]
    [InlineData("await Task.Delay(150);", 1)]
    [InlineData("Thread.Sleep(5);   // let it settle", 1)]
    [InlineData("await Task.Delay(150);   // timed: ", 1)]
    [InlineData("await Task.Delay(150);   // timed: let it settle", 1)]
    [InlineData("await Task.Delay(150);   // timed: gives the window a moment", 1)]
    [InlineData("await Task.Delay(150);   // timed: a little longer, to be safe", 1)]
    [InlineData("await Task.Delay(150);   // timed: so that the list can catch up", 1)]
    [InlineData("_tick = new DispatcherTimer { Interval = second };", 1)]
    [InlineData("private readonly DispatcherTimer _tick = new();", 1)]
    [InlineData("_timer = new System.Threading.Timer(Look);", 1)]
    [InlineData("_timer ??= DispatcherQueue.CreateTimer();", 1)]
    [InlineData("public Action<TimeSpan> Sleep { get; init; } = Thread.Sleep;", 1)]
    [InlineData("await Task.Delay(150);   // timed: how often the console is redrawn", 0)]
    [InlineData("/// <c>Task.Delay</c> is never a wait for a dialog.", 0)]
    [InlineData("await closed.Task.WaitAsync(stop);", 0)]
    public void OnlyATimedWaitWithNoReasonIsCaught(string line, int caught) =>
        Assert.Equal(caught, TimedWaitsIn(line).WithNoReason.Count);
}
