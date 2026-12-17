using System.Text;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1083 Piece 2 (Round 30): an error caught on launch recovery's paths that
/// used to be dropped writes <c>action met an error</c>, once per step per
/// launch, with the kind of error by type and HResult and never its message.
/// </summary>
public sealed class UndoRecoveryTrailTests : IDisposable
{
    private const int SharingViolation = unchecked((int)0x80070020);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "plantoir-1083-" + Guid.NewGuid().ToString("N"));

    public UndoRecoveryTrailTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>The contract's line with no course, letter for letter. MUST FAIL if the words change.</summary>
    [Fact]
    public void TheWordsFollowTheContractsLine()
    {
        string words = ActivityTrail.ActionMetAnErrorWords("launch recovery", "locking the undo list", null,
                                                          "IOException 0x80070020", "It tries again at the next opening.");
        Assert.Equal("launch recovery met an error locking the undo list: IOException 0x80070020. It tries again at the next opening.", words);
        Assert.Equal("action met an error", ActivityTrail.KeyFor(ActivityTrail.Event.ActionMetAnError));
    }

    /// <summary>The kind is the type and HResult: the message (which can carry a person's name in the home folder) never.</summary>
    [Fact]
    public void TheKindOfErrorNeverCarriesItsMessage()
    {
        var error = new IOException(@"C:\Users\Ada Lovelace\AppData\undo\lock is in use", SharingViolation);
        string kind = ActivityTrail.ErrorKind(error);
        Assert.Equal("IOException 0x80070020", kind);
        Assert.DoesNotContain("Ada", kind);
    }

    /// <summary>One line for a step, however many recoveries meet the same error in one launch. MUST FAIL with the line written each time.</summary>
    [Fact]
    public void AnErrorIsSaidOncePerStepPerLaunch()
    {
        var lines = new List<UndoTrailLine>();
        var memory = new UndoProcessMemory();
        for (int run = 0; run < 2; run++)
        {
            UndoRecovery.SayAnError(lines.Add, memory, "list#7#begun#settling", "ICS3U", 1, UndoRecovery.SettlingAChangeThatStopped,
                                    "publishPages", new IOException("in use", SharingViolation), UndoRecovery.TriesAgain);
        }
        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal(ActivityTrail.Event.ActionMetAnError, line.Event);
        Assert.Equal("ICS3U", line.Course);
        Assert.Equal(1L, line.Section);
        Assert.Equal("launch recovery met an error settling a change that stopped (publishPages): IOException 0x80070020. "
                     + "It tries again at the next opening.", line.Words);
    }

    /// <summary>
    /// A list whose folder cannot be made (a file stands in its place):
    /// launch recovery writes one line, not one per try, and never the
    /// system's sentence. MUST FAIL before Piece 2 (nothing was written).
    /// </summary>
    [Fact]
    public void ALaunchRecoveryThatCannotRunWritesOneLine()
    {
        string blocked = Path.Combine(_root, "undo");
        File.WriteAllText(blocked, "not a folder");
        var lines = new List<UndoTrailLine>();
        var list = new UndoForThisProcess(Path.Combine(blocked, "folders", "abc"), lines.Add);

        list.RecoverAtLaunch();
        list.RecoverAtLaunch();

        UndoTrailLine line = Assert.Single(lines, one => one.Event == ActivityTrail.Event.ActionMetAnError);
        Assert.StartsWith("launch recovery met an error ", line.Words);
        Assert.EndsWith(". " + UndoRecovery.TriesAgain, line.Words);
        Assert.DoesNotContain(_root, line.Words, StringComparison.OrdinalIgnoreCase);
        Assert.Null(line.Course);
    }

    // ---- Two catch sites of Run, driven (the 1083 review's L2) ------------------------

    private const string APage = "courses/TST1O/section1/a.md";
    private const string AnotherPage = "courses/TST1O/section1/b.md";

    /// <summary>A two-page step made by a process that is then gone, stopped with its first page swapped in.</summary>
    private static long StopAStepHalfWay(UndoScribe scribe)
    {
        scribe.WritePage("A", APage, Encoding.UTF8.GetBytes("# a\n"));
        scribe.WritePage("A", AnotherPage, Encoding.UTF8.GetBytes("# b\n"));
        var seams = new UndoSeams { StopsHere = (at, where) => at == "beforeSwap" && where == 1 };
        UndoOutcome stopped = scribe.Door(seams, UndoScribe.AProcessThatIsGone)
            .Perform(scribe.Draft("A", [(APage, Encoding.UTF8.GetBytes("# a, changed\n")), (AnotherPage, Encoding.UTF8.GetBytes("# b, changed\n"))]));
        Assert.Equal(UndoOutcomeKind.StoppedByATest, stopped.Kind);
        return scribe.Fold().Steps.Keys.Max();
    }

    private static List<UndoTrailLine> ErrorLines(UndoScribe scribe)
    {
        var said = new List<UndoTrailLine>();
        lock (scribe.TrailLines)
        {
            foreach (UndoTrailLine line in scribe.TrailLines)
                if (line.Event == ActivityTrail.Event.ActionMetAnError) said.Add(line);
        }
        return said;
    }

    /// <summary>
    /// A stopped step this version cannot read: recovery writes one line,
    /// reading a change that stopped, and leaves it as it was. MUST FAIL with
    /// the line at Run's unreadable step left out.
    /// </summary>
    [Fact]
    public void AStoppedStepThisVersionCannotReadWritesOneLine()
    {
        using var scribe = new UndoScribe();
        long seq = StopAStepHalfWay(scribe);
        var lines = new List<string>();
        foreach (string line in File.ReadAllLines(scribe.SegmentPath))
        {
            var read = System.Text.Json.Nodes.JsonNode.Parse(line)!.AsObject();
            if ((string?)read["event"] == "begin" && (long?)read["seq"] == seq)
                read["step"]!["action"]!["arguments"] = new System.Text.Json.Nodes.JsonObject { ["later"] = 1 };
            lines.Add(read.ToJsonString());
        }
        File.WriteAllLines(scribe.SegmentPath, lines);

        scribe.Prune();

        UndoTrailLine said = Assert.Single(ErrorLines(scribe));
        Assert.Contains(UndoRecovery.ReadingAChangeThatStopped, said.Words);
        Assert.EndsWith(UndoRecovery.ChangeLeftAsItWas, said.Words);
    }

    /// <summary>
    /// A stopped step whose working folder cannot be found: one line, finding
    /// the working folder, naming the step's course. MUST FAIL with the line
    /// at Run's missing folder left out.
    /// </summary>
    [Fact]
    public void AStoppedStepWhoseFolderIsGoneWritesOneLine()
    {
        using var scribe = new UndoScribe();
        StopAStepHalfWay(scribe);
        string folder = scribe.FullPath("A", "");
        Directory.Move(folder.TrimEnd(Path.DirectorySeparatorChar), folder.TrimEnd(Path.DirectorySeparatorChar) + "-gone");

        scribe.Prune();

        UndoTrailLine said = Assert.Single(ErrorLines(scribe));
        Assert.Contains(UndoRecovery.FindingTheWorkingFolder, said.Words);
        Assert.Equal(UndoScribe.ThisCourse, said.Course);
    }
}
