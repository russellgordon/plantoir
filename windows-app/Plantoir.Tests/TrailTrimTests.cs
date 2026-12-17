using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1083 (the mac's Piece 1, <c>activityTrail.lineShape.trim</c>): the trail
/// keeps the last 30 days counted back from its newest line, trimmed once the
/// oldest line is more than half a day past them, with a cap of 6000 lines
/// down to 4000 as a backstop. Windows never trimmed at all before. The trim
/// never takes the newest "Plantoir opened" line or anything after it: #1084
/// reads those lines at the next launch.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class TrailTrimTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-trim-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTime Newest = new(2026, 12, 16, 21, 0, 0);

    public TrailTrimTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(null);
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static string Line(DateTime when, string words) => DateText.Stamp(when) + " · " + words;

    /// <summary>The contract's numbers. MUST FAIL if one changes.</summary>
    [Fact]
    public void TheNumbersAreTheContracts()
    {
        string rule = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["lineShape"]!["trim"]!.ToString();
        Assert.Contains("last " + ActivityTrail.KeptDays + " days", rule);
        Assert.Contains("past " + ActivityTrail.MostLines + " lines", rule);
        Assert.Contains("down to " + ActivityTrail.KeptLines, rule);
        Assert.Contains("Both apps the same", rule);
    }

    /// <summary>A line older than the 30 days goes, with the untimed lines under it. MUST FAIL if nothing is trimmed.</summary>
    [Fact]
    public void LinesOlderThanThirtyDaysGoWithTheLinesUnderThem()
    {
        string text = string.Join("\n",
            Line(Newest.AddDays(-31), "an old line"),
            "  asked: an old question",
            Line(Newest.AddDays(-29), "a kept line"),
            Line(Newest, "the newest line"));

        string kept = ActivityTrail.Trimmed(text);

        Assert.DoesNotContain("an old line", kept);
        Assert.DoesNotContain("an old question", kept);
        Assert.StartsWith(Line(Newest.AddDays(-29), "a kept line"), kept);
        Assert.EndsWith("the newest line", kept);
    }

    /// <summary>Within the half day of slack nothing is rewritten. MUST FAIL if the slack is lost.</summary>
    [Fact]
    public void WithinHalfADayOfSlackNothingChanges()
    {
        string text = string.Join("\n",
            Line(Newest.AddDays(-30).AddHours(-6), "just past the days"),
            Line(Newest, "the newest line"));

        Assert.Equal(text, ActivityTrail.Trimmed(text));
    }

    /// <summary>Past 6000 lines the oldest go, down to 4000. MUST FAIL if the cap is not applied.</summary>
    [Fact]
    public void PastTheCapTheOldestGoDownToTheKeptCount()
    {
        var lines = new List<string>();
        for (int number = 0; number <= ActivityTrail.MostLines; number++)
        {
            lines.Add(Line(Newest, "line " + number));
        }
        string kept = ActivityTrail.Trimmed(string.Join("\n", lines));

        string[] keptLines = kept.Split('\n');
        Assert.Equal(ActivityTrail.KeptLines, keptLines.Length);
        Assert.EndsWith("line " + ActivityTrail.MostLines, keptLines[keptLines.Length - 1]);
    }

    /// <summary>
    /// A run that opened more than 30 days before its last line keeps its
    /// opened line: the next launch reads it to judge how the run ended.
    /// MUST FAIL if the days take the newest opened line.
    /// </summary>
    [Fact]
    public void TheNewestOpenedLineAndAfterAreNeverTaken()
    {
        string opened = Line(Newest.AddDays(-40), "Plantoir opened — Plantoir 2.0.0 · pid 4711 · C:\\Plantoir.exe");
        string text = string.Join("\n",
            Line(Newest.AddDays(-45), "an older run's line"),
            opened,
            Line(Newest.AddDays(-35), "a line of the long run"),
            Line(Newest, "the newest line"));

        string kept = ActivityTrail.Trimmed(text);

        Assert.DoesNotContain("an older run's line", kept);
        Assert.StartsWith(opened, kept);
        Assert.Contains("a line of the long run", kept);
    }

    /// <summary>
    /// The 1084 review's L1: 2001 lines within the days, then a run of 4500
    /// lines (past the cap of 6000 together, the run alone not past it):
    /// the cap keeps the newest opened line and everything after it. MUST
    /// FAIL with the cap cutting at the kept count past the opened line.
    /// </summary>
    [Fact]
    public void TheCapKeepsTheNewestOpenedLineWhenThatRunAloneIsWithinIt()
    {
        var lines = new List<string>();
        for (int number = 0; number < 2001; number++) lines.Add(Line(Newest, "an earlier line " + number));
        string opened = Line(Newest, "Plantoir opened — Plantoir 2.0.0 · pid 4711 · C:\\Plantoir.exe");
        lines.Add(opened);
        for (int number = 0; number < 4499; number++) lines.Add(Line(Newest, "a line of the run " + number));

        string kept = ActivityTrail.Trimmed(string.Join("\n", lines));

        Assert.StartsWith(opened, kept);
        Assert.Equal(4500, kept.Split('\n').Length);
    }

    /// <summary>Writing a line trims the file when its oldest line is due. MUST FAIL if Append never trims.</summary>
    [Fact]
    public void WritingALineTrimsAFileThatIsDue()
    {
        string path = Path.Combine(_root, "activity.txt");
        File.WriteAllText(path, Line(DateTime.Now.AddDays(-40), "a line from long ago") + Environment.NewLine);
        ActivityTrail.SetCustomLogPathForTesting(path);

        ActivityTrail.Note(ActivityTrail.Event.Machine, "running on a test");

        string kept = File.ReadAllText(path);
        Assert.DoesNotContain("a line from long ago", kept);
        Assert.Contains("running on a test", kept);
    }
}
