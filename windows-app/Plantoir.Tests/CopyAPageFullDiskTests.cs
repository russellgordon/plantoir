using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Copy a Page stopped by a full disk
/// (<c>copyingAPageBetweenCourses.whenTheDiskIsFull</c>, ruling 222.1): nothing
/// is copied, the disk is said once and only of a page it stopped, and the
/// dialog stays to be tried again. The disk is full for real as far as the
/// step can tell: the seams throw the system's own error.
/// </summary>
[Collection(CopyAPageDiskCollection.Name)]
public sealed class CopyAPageFullDiskTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string SystemMessage = "what Windows says";

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-copy-full-disk").FullName;
    private bool _isFull = true;
    private int _backups;

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Copying => ContractLoader.LoadJson("shared-rules.json")["copyingAPageBetweenCourses"]!;
    private static JsonNode Rule => Copying["whenTheDiskIsFull"]!;
    private static string SentenceOf(string page) => Rule["sentences"]!["windows"]!.ToString().Replace("{page}", page);
    private string Destination => Path.Combine(_root, "courses", "ICS4U");
    private static string DialogSource =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "CopyAPageDialog.cs")).Replace("\r\n", "\n");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        CoursePageCopy.BeforeWritingAPage = null;
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static List<CoursePageCopy.Skip> Skips(JsonNode? pairs)
    {
        var skips = new List<CoursePageCopy.Skip>();
        if (pairs is null) return skips;
        foreach (JsonNode? pair in pairs.AsArray()) skips.Add(new CoursePageCopy.Skip(pair![0]!.ToString(), pair[1]!.ToString()));
        return skips;
    }

    private static CoursePageCopy.Outcome OutcomeWith(List<CoursePageCopy.Skip> skips)
    {
        var outcome = new CoursePageCopy.Outcome();
        foreach (CoursePageCopy.Skip skip in skips) outcome.Skipped.Add(skip);
        return outcome;
    }

    private static List<CoursePageCopy.Skip> StoppedPages(int count)
    {
        var skips = new List<CoursePageCopy.Skip>();
        for (int page = 1; page <= count; page++) skips.Add(new CoursePageCopy.Skip($"Page {page}", CoursePageCopy.TheDiskIsFullReason));
        return skips;
    }

    /// <summary>
    /// Every case of the contract: the lines, in order, each on its own; and
    /// what is not a full disk is not said here at all. MUST FAIL with the disk
    /// said of every page, or with a page the checklist says said again.
    /// </summary>
    [Fact]
    public void TheLinesAreTheContracts()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.Equal(5, cases.Count);
        foreach (JsonNode? each in cases)
        {
            string why = each!["why"]!.ToString();
            var expected = new List<string>();
            bool theDiskIsSaid = false;
            foreach (JsonNode? line in each["lines"]!.AsArray())
            {
                string key = line![0]!.ToString();
                string page = line[1]!.ToString();
                if (key == "sentence") { theDiskIsSaid = true; expected.Add(SentenceOf(page)); }
                else expected.Add(Copying["wording"]![key]!.ToString().Replace("{page}", page));
            }
            CoursePageCopy.Outcome outcome = OutcomeWith(Skips(each["skipped"]));

            var stopped = CopyStoppedByAFullDisk.Of(outcome, Skips(each["leftOutOnTheChecklist"]), ClassNoun.Class, "ICS4U");

            List<string> said = stopped is null
                ? CopyPageWording.SkipLines(outcome.Skipped, outcome, ClassNoun.Class, "ICS4U")
                : [.. stopped.Rows, stopped.Sentence];
            Assert.True(theDiskIsSaid == stopped is not null, why);
            Assert.True(expected.SequenceEqual(said), $"{why} {string.Join(" | ", said)}");
        }
    }

    [Fact]
    public void TheSentenceIsTheContractsAndNotOneOfTheWordingBlock()
    {
        Assert.Equal(Rule["sentences"]!["windows"]!.ToString(), CopyPageWording.ThePageCouldNotBeWrittenTheDiskIsFull);
        Assert.DoesNotContain(CopyPageWording.ThePageCouldNotBeWrittenTheDiskIsFull, CopyPageWording.Templates.Values);
    }

    /// <summary>A picture is never listed: no page was copied that would show it.</summary>
    [Fact]
    public void APictureIsNotListed()
    {
        List<CoursePageCopy.Skip> skips = StoppedPages(1);
        skips.Add(new CoursePageCopy.Skip("one.png", "aPictureCouldNotBeCopied"));
        var stopped = CopyStoppedByAFullDisk.Of(OutcomeWith(skips), [], ClassNoun.Class, "ICS4U")!;
        Assert.Empty(stopped.Rows);
        Assert.Equal(SentenceOf("Page 1"), stopped.Sentence);
    }

    /// <summary>
    /// The table is as tall as its rows up to the contract's four, and no
    /// taller however many pages there are. MUST FAIL with no cap.
    /// </summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(5, 4)]
    [InlineData(8, 4)]
    [InlineData(9, 4)]
    [InlineData(81, 4)]
    public void TheTableStopsGrowingAtTheContractsRows(int rows, int rowsShown)
    {
        Assert.Equal(Rule["rowsBeforeItScrolls"]!.GetValue<int>(), CopyStoppedByAFullDisk.RowsBeforeItScrolls);
        var stopped = CopyStoppedByAFullDisk.Of(OutcomeWith(StoppedPages(rows + 1)), [], ClassNoun.Class, "ICS4U")!;
        Assert.Equal(rows, stopped.Rows.Count);
        Assert.Equal(SentenceOf($"Page {rows + 1}"), stopped.Sentence);
        Assert.Equal(rowsShown * PlanTableLayout.RowPitch, CopyStoppedByAFullDisk.RowsHeight(stopped.Rows.Count));
    }

    [Fact]
    public void WithOnePageThereIsNoTable()
    {
        Assert.Empty(CopyStoppedByAFullDisk.Of(OutcomeWith(StoppedPages(1)), [], ClassNoun.Class, "ICS4U")!.Rows);
        Assert.Equal(0, CopyStoppedByAFullDisk.RowsHeight(0));
    }

    // ---- Functions: the real copy ------------------------------------------------------

    /// <summary>Two linked pages and a picture, and a course to copy them into.</summary>
    private CoursePageCopy.Request TwoPagesAndAPicture()
    {
        Course source = CopyAPageTests.Build(_root, new JsonObject
        {
            ["folder"] = "ICS4U-2025",
            ["sharedFolders"] = new JsonArray("Concepts"),
            ["pages"] = new JsonArray(
                new JsonObject { ["path"] = "Concepts/Recursion.md", ["text"] = "# Recursion\n[[Loops]]\n![[one.png]]\n" },
                new JsonObject { ["path"] = "Concepts/Loops.md", ["text"] = "Loops repeat work.\n" }),
            ["media"] = new JsonArray(new JsonObject { ["name"] = "one.png", ["bytes"] = "PICTURE" }),
        });
        Course destination = CopyAPageTests.Build(_root, new JsonObject
        {
            ["folder"] = "ICS4U", ["sharedFolders"] = new JsonArray("Concepts"), ["pages"] = new JsonArray(), ["media"] = new JsonArray(),
        });
        return new CoursePageCopy.Request(source, destination, "Concepts/Recursion.md", "Concepts", true);
    }

    private CoursePageCopy.Session CountingBackups() => new(_ => { _backups++; return $"B{_backups}.zip"; });

    private CoursePageCopy.Outcome Copy(CoursePageCopy.Request request, CoursePageCopy.Session session, UndoSeams seams)
    {
        var list = new UndoForThisProcess(Path.Combine(_root, "list"), null);
        return CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request, session, null, list, new UndoDoor(list.Journal, list.Maintainers, seams));
    }

    /// <summary>
    /// Full at a page, at the picture, or at the Undo list: nothing is copied,
    /// each page says the disk and no picture is listed; with room made, the
    /// same copy goes in with no second backup. MUST FAIL with the cause not told.
    /// </summary>
    [Theory]
    [InlineData("page")]
    [InlineData("picture")]
    [InlineData("theList")]
    public void WhereverItFilledNothingIsCopiedAndTheSameCopyGoesInAfter(string stoppedBy)
    {
        CoursePageCopy.Request request = TwoPagesAndAPicture();
        CoursePageCopy.Session session = CountingBackups();
        UndoSeams seams = stoppedBy switch
        {
            "page" => new UndoSeams { StagingWriteFailsAt = index => _isFull && index == 0 },
            "picture" => new UndoSeams { StagingWriteFailsAt = index => _isFull && index == 2 },
            _ => new UndoSeams { AsTheBeginIsWritten = () => { if (_isFull) throw new IOException(SystemMessage, unchecked((int)0x80070070)); } },
        };
        var before = SectionSwapFixture.Snapshot(Destination);

        CoursePageCopy.Outcome outcome = Copy(request, session, seams);

        Assert.True(outcome.WasStoppedByAFullDisk);
        Assert.Empty(outcome.PagesCreated);
        Assert.Equal(2, outcome.Skipped.Count);
        foreach (CoursePageCopy.Skip skip in outcome.Skipped) Assert.Equal(CoursePageCopy.TheDiskIsFullReason, skip.Reason);
        Assert.Equal(before, SectionSwapFixture.Snapshot(Destination));

        _isFull = false;
        CoursePageCopy.Outcome after = Copy(request, session, seams);
        Assert.False(after.WasStoppedByAFullDisk);
        Assert.Equal(2, after.PagesCreated.Count);
        Assert.True(File.Exists(Path.Combine(Destination, "Concepts", "Recursion.md")));
        Assert.Equal(1, _backups);
    }

    /// <summary>A page whose place was taken meanwhile keeps its own reason; the disk is said of the other alone.</summary>
    [Fact]
    public void APageWhosePlaceWasTakenIsNotTheDisks()
    {
        CoursePageCopy.Request request = TwoPagesAndAPicture();
        string loops = Path.Combine(Destination, "Concepts", "Loops.md");
        var seams = new UndoSeams
        {
            AsTheBeginIsWritten = () =>
            {
                File.WriteAllText(loops, "theirs");
                throw new IOException(SystemMessage, unchecked((int)0x80070070));
            },
        };

        CoursePageCopy.Outcome outcome = Copy(request, CountingBackups(), seams);

        var stopped = CopyStoppedByAFullDisk.Of(outcome, [], ClassNoun.Class, "ICS4U")!;
        Assert.Equal(CopyPageWording.Say("aPageOfThatNameIsAlreadyHere", ("page", "Loops")), Assert.Single(stopped.Rows));
        Assert.Equal(SentenceOf("Recursion"), stopped.Sentence);
        Assert.Equal("theirs", File.ReadAllText(loops));
    }

    /// <summary>Any other error keeps today's line: the disk is never said for it. MUST FAIL with every refusal a full disk.</summary>
    [Fact]
    public void AnyOtherErrorNeverSaysTheDisk()
    {
        CoursePageCopy.Request request = TwoPagesAndAPicture();
        var seams = new UndoSeams { AsTheBeginIsWritten = () => throw new IOException(SystemMessage, unchecked((int)0x80070021)) };

        CoursePageCopy.Outcome outcome = Copy(request, CountingBackups(), seams);

        Assert.False(outcome.WasStoppedByAFullDisk);
        Assert.Contains(new CoursePageCopy.Skip("Recursion", "thePageCouldNotBeWritten"), outcome.Skipped);
        Assert.Contains(new CoursePageCopy.Skip("one.png", "aPictureCouldNotBeCopied"), outcome.Skipped);
        Assert.Null(CopyStoppedByAFullDisk.Of(outcome, [], ClassNoun.Class, "ICS4U"));
    }

    // ---- Functions: the dialog -----------------------------------------------------------

    /// <summary>
    /// The dialog goes back to what was on it when Copy was pressed, never to
    /// a checklist made again (its ticks would be lost), and every press puts
    /// the last stop away. MUST FAIL with the result shown for a full disk.
    /// </summary>
    [Fact]
    public void TheDialogStaysWhereCopyWasPressed()
    {
        string source = DialogSource;
        string copyNow = Between(source, "private async Task CopyNow()", "private void ShowThatTheDiskIsFull(");
        int asked = copyNow.IndexOf("CopyStoppedByAFullDisk.Of(", StringComparison.Ordinal);
        Assert.True(asked > 0 && copyNow.IndexOf("else ShowResult(outcome, request);", StringComparison.Ordinal) > asked);
        Assert.True(copyNow.IndexOf("object pressedAt = _dialog.Content;", StringComparison.Ordinal)
                    < copyNow.IndexOf("savingACopyFirst", StringComparison.Ordinal));
        string stays = Between(source, "private void ShowThatTheDiskIsFull(", "// ---- Stage 3");
        Assert.Contains("_dialog.Content = pressedAt;", stays);
        Assert.DoesNotContain("ShowChecklist", stays);
        string pressed = Between(source, "private async Task PrimaryPressed()", "switch (_stage)");
        Assert.Contains("_askStopped.Show(null);", pressed);
        Assert.Contains("_checklistStopped.Show(null);", pressed);
    }

    private static string Between(string text, string from, string to)
    {
        int start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {from}");
        int end = text.IndexOf(to, start, StringComparison.Ordinal);
        Assert.True(end > start, $"no {to} after {from}");
        return text[start..end];
    }
}
