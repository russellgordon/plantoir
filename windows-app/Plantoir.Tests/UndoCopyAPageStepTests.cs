using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-15 (the Windows copy of the mac's U4d-1,
/// <c>UndoCopyAPageStepTests.swift</c>): Copy a Page writes nothing until ONE
/// step is made (action <c>copyAPage</c>, made by the sheet, holds the
/// course, the course the destination). Each page that passes both the
/// hidden check and the builder-agreement check of its final bytes is a new
/// file; its pictures new files in the destination's Media, or one
/// <c>createTree</c> of Media when there is none, only when a page passes; a
/// page that fails is never written; a refused step creates nothing.
///
/// <para>Every test runs on its own list, LIVE, in folders under the temporary folder only.</para>
/// </summary>
[Collection(CopyAPageDiskCollection.Name)]
public sealed class UndoCopyAPageStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-undo-copy-a-page").FullName;
    private readonly List<UndoTrailLine> _trail = [];

    // ---- Computed properties -------------------------------------------------------

    private string ListFolder => Path.Combine(_root, "list");
    private string Destination => Path.Combine(_root, "courses", "ICS4U");
    private string RecursionCopy => Path.Combine(Destination, "Concepts", "Recursion.md");
    private string LoopsCopy => Path.Combine(Destination, "Concepts", "Loops.md");
    private string PictureCopy => Path.Combine(Destination, "Media", "one.png");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        CoursePageCopy.BeforeWritingAPage = null;
        ReferenceLock.Clear(_root);
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private UndoForThisProcess List() => new(ListFolder, UndoMode.Live, _trail.Add);

    /// <summary>
    /// The mac's recording: last year's <c>Recursion</c>, which shows
    /// <c>Loops</c> inside it and embeds one picture, copied with its linked
    /// pages into a two-section course, with or without a Media folder.
    /// </summary>
    private (Course Source, Course Destination) MakeCourses(string loopsText = "Loops repeat work.\n", bool destinationHasMedia = true,
                                                           string destinationPagesJson = "[]")
    {
        var sourceSide = new JsonObject
        {
            ["folder"] = "ICS4U-2025",
            ["sharedFolders"] = new JsonArray("Concepts"),
            ["pages"] = new JsonArray(
                new JsonObject { ["path"] = "Concepts/Recursion.md", ["text"] = "# Recursion\n![[Loops]]\n![[one.png]]\n" },
                new JsonObject { ["path"] = "Concepts/Loops.md", ["text"] = loopsText }),
            ["media"] = new JsonArray(new JsonObject { ["name"] = "one.png", ["bytes"] = "PICTURE" }),
        };
        Course source = CopyAPageTests.Build(_root, sourceSide);
        var destinationSide = JsonNode.Parse(
            "{\"folder\":\"ICS4U\",\"sections\":[1,2],\"sharedFolders\":[\"Concepts\"],\"pages\":" + destinationPagesJson + ",\"media\":[]}")!;
        Course destination = CopyAPageTests.Build(_root, destinationSide);
        if (destinationHasMedia) Directory.CreateDirectory(Path.Combine(destination.DirectoryPath, CoursePageCopy.MediaFolder));
        return (source, destination);
    }

    /// <summary>Copies <c>Recursion</c> with its linked pages on <paramref name="list"/>, as the sheet does.</summary>
    private static CoursePageCopy.Outcome CopyRecursion(Course source, Course destination, UndoForThisProcess list)
    {
        var request = new CoursePageCopy.Request(source, destination, "Concepts/Recursion.md", "Concepts", true);
        CoursePageCopy.Plan plan = CoursePageCopy.MakePlan(request);
        return CoursePageCopy.Copy(plan, request, new CoursePageCopy.Session(_ => "B.zip"), null, list, list.Door());
    }

    /// <summary>Every op of the newest step as "kind path".</summary>
    private List<string> NewestStepOps()
    {
        var ops = new List<string>();
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        foreach (JsonNode? op in begin["step"]!["ops"]!.AsArray())
            ops.Add((string)op!["kind"]! + " " + (string)op["path"]!);
        return ops;
    }

    private string? SkipReason(CoursePageCopy.Outcome outcome, string name)
    {
        foreach (CoursePageCopy.Skip skip in outcome.Skipped)
        {
            if (skip.Name == name) return skip.Reason;
        }
        return null;
    }

    /// <summary>
    /// 1. Two pages and their picture are ONE step, <c>copyAPage</c> made by
    /// the sheet: three new files, pages first. MUST FAIL before Win-15 (no step).
    /// </summary>
    /// <summary>
    /// #899 Win-36 (Round 18 number 1, Round 23 number 1): a copy refused
    /// because the list is held by another change names each page as refused
    /// for it, and the dialog says the wait once at the end; nothing written.
    /// </summary>
    [Fact]
    public void ACopyRefusedForAnotherChangeNamesEachPageForIt()
    {
        (Course source, Course destination) = MakeCourses();
        UndoForThisProcess list = List();
        Directory.CreateDirectory(ListFolder);
        CoursePageCopy.Outcome outcome;
        using (UndoLock.Take(list.Journal.LockPath, UndoJournal.LiveWait, false, new UndoProcessMemory()))
        {
            outcome = CopyRecursion(source, destination, list);
        }
        Assert.Empty(outcome.PagesCreated);
        Assert.True(outcome.AnotherChangeListIsBusy == true, "the copy was not said as refused for another change");
        int refusedPages = 0;
        foreach (CoursePageCopy.Skip skip in outcome.Skipped)
        {
            if (skip.Reason == CoursePageCopy.RefusedForAnotherChangeReason) refusedPages++;
        }
        Assert.Equal(2, refusedPages);
        Assert.False(File.Exists(RecursionCopy), "a page was written");
    }

    [Fact]
    public void TwoPagesAndAPictureAreOneStep()
    {
        (Course source, Course destination) = MakeCourses();
        UndoForThisProcess list = List();

        CoursePageCopy.Outcome outcome = CopyRecursion(source, destination, list);

        Assert.Equal(2, outcome.PagesCreated.Count);
        Assert.Single(outcome.MediaCreated);
        Assert.Equal(new[] { "copyAPage" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        JsonObject begin = WindowsActionsOnTheMacFixture.NewestBegin(ListFolder)!;
        Assert.StartsWith("sheet", (string)begin["step"]!["madeBy"]!, StringComparison.Ordinal);
        Assert.Equal(
            new[] { "writeFile courses/ICS4U/Concepts/Recursion.md", "writeFile courses/ICS4U/Concepts/Loops.md", "writeFile courses/ICS4U/Media/one.png" },
            NewestStepOps());
        Assert.Equal("PICTURE", File.ReadAllText(PictureCopy));
    }

    /// <summary>
    /// 2. A destination with no Media folder: Media is made by ONE
    /// <c>createTree</c> in the same step, holding the picture. MUST FAIL before Win-15.
    /// </summary>
    [Fact]
    public void AMissingMediaFolderIsMadeInTheStep()
    {
        (Course source, Course destination) = MakeCourses(destinationHasMedia: false);
        UndoForThisProcess list = List();

        CopyRecursion(source, destination, list);

        Assert.Equal(new[] { "copyAPage" }, WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.Equal(
            new[] { "writeFile courses/ICS4U/Concepts/Recursion.md", "writeFile courses/ICS4U/Concepts/Loops.md", "createTree courses/ICS4U/Media" },
            NewestStepOps());
        Assert.Equal("PICTURE", File.ReadAllText(PictureCopy));
    }

    /// <summary>
    /// 3. A page the builder would read differently (a lone carriage return
    /// in its settings) is skipped with the check it failed and is never on
    /// disk, nor in the step; the other page is copied. MUST FAIL with the
    /// builder check skipped.
    /// </summary>
    [Fact]
    public void APageTheBuilderWouldReadDifferentlyIsNeverWritten()
    {
        (Course source, Course destination) = MakeCourses(loopsText: "---\ntitle: Loops\r---\rpublish: true\n---\nbody\n");
        UndoForThisProcess list = List();
        var loopsSeenAtEachWrite = new List<bool>();
        CoursePageCopy.BeforeWritingAPage = path => loopsSeenAtEachWrite.Add(File.Exists(LoopsCopy));

        CoursePageCopy.Outcome outcome = CopyRecursion(source, destination, list);

        Assert.Equal(new[] { "Concepts/Recursion.md" }, outcome.PagesCreated);
        Assert.Equal("thePageIsWrittenInAWayPlantoirCannotBeSureOf", SkipReason(outcome, "Loops"));
        Assert.DoesNotContain(true, loopsSeenAtEachWrite);
        Assert.False(File.Exists(LoopsCopy), "the page is on disk");
        Assert.DoesNotContain("writeFile courses/ICS4U/Concepts/Loops.md", NewestStepOps());
    }

    /// <summary>
    /// 4. Pictures only when a page passes: the one page fails, so neither
    /// its picture nor a Media folder is made, and there is no step.
    /// </summary>
    [Fact]
    public void NoPictureIsCopiedWhenNoPagePasses()
    {
        (Course source, Course destination) = MakeCourses(destinationHasMedia: false);
        File.WriteAllText(Path.Combine(source.DirectoryPath, "Concepts", "Recursion.md"), "---\ntitle: R\r---\rpublish: true\n---\n![[one.png]]\n");
        UndoForThisProcess list = List();
        var request = new CoursePageCopy.Request(source, destination, "Concepts/Recursion.md", "Concepts", false);

        CoursePageCopy.Outcome outcome = CoursePageCopy.Copy(CoursePageCopy.MakePlan(request), request,
            new CoursePageCopy.Session(_ => "B.zip"), null, list, list.Door());

        Assert.Empty(outcome.PagesCreated);
        Assert.Empty(outcome.MediaCreated);
        Assert.False(Directory.Exists(Path.Combine(Destination, "Media")), "a Media folder was made for no page");
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
    }

    /// <summary>
    /// 5. A file at a planned place by the time of the step refuses the
    /// whole copy: nothing created, that page "already here", the other
    /// "could not be written", the picture "could not be copied", what was
    /// put there as it was. MUST FAIL before Win-15 (the other page and the
    /// picture are written).
    /// </summary>
    [Fact]
    public void AFileThereByTheTimeOfTheStepStopsTheWholeCopy()
    {
        (Course source, Course destination) = MakeCourses();
        UndoForThisProcess list = List();
        CoursePageCopy.BeforeWritingAPage = path =>
        {
            if (!File.Exists(LoopsCopy)) File.WriteAllText(LoopsCopy, "THEIRS\n");
        };

        CoursePageCopy.Outcome outcome = CopyRecursion(source, destination, list);

        Assert.Empty(outcome.PagesCreated);
        Assert.Empty(outcome.MediaCreated);
        Assert.Empty(outcome.MediaRenamed);
        Assert.Equal("aPageOfThatNameIsAlreadyHere", SkipReason(outcome, "Loops"));
        Assert.Equal("thePageCouldNotBeWritten", SkipReason(outcome, "Recursion"));
        Assert.Equal("aPictureCouldNotBeCopied", SkipReason(outcome, "one.png"));
        Assert.False(File.Exists(RecursionCopy), "the other page was written");
        Assert.False(File.Exists(PictureCopy), "the picture was copied");
        Assert.Equal("THEIRS\n", File.ReadAllText(LoopsCopy));
        Assert.Empty(WindowsActionsOnTheMacFixture.AppliedBegins(ListFolder));
    }

    /// <summary>6. A copy that plans no page (both already here) makes no step and changes nothing.</summary>
    [Fact]
    public void ACopyThatCreatesNothingMakesNoStep()
    {
        (Course source, Course destination) = MakeCourses(
            destinationPagesJson: "[{\"path\":\"Concepts/Recursion.md\",\"text\":\"THEIRS\\n\"},{\"path\":\"Concepts/Loops.md\",\"text\":\"THEIRS TOO\\n\"}]");
        UndoForThisProcess list = List();

        CoursePageCopy.Outcome outcome = CopyRecursion(source, destination, list);

        Assert.Empty(outcome.PagesCreated);
        Assert.Empty(WindowsActionsOnTheMacFixture.BeginKeys(ListFolder));
        Assert.False(File.Exists(PictureCopy));
        Assert.Equal("THEIRS\n", File.ReadAllText(RecursionCopy));
    }

    /// <summary>
    /// 7. Undo takes every copy away, the Media folder the step made with
    /// them; Redo puts them back byte for byte. MUST FAIL before Win-15 (nothing to undo).
    /// </summary>
    [Fact]
    public void UndoTakesTheCopiesAwayAndRedoPutsThemBack()
    {
        (Course source, Course destination) = MakeCourses(destinationHasMedia: false);
        UndoForThisProcess list = List();
        CopyRecursion(source, destination, list);
        byte[] recursionBytes = File.ReadAllBytes(RecursionCopy);

        UndoOutcome undone = list.Door().Undo();

        Assert.True(undone.Kind == UndoOutcomeKind.Undone, "undo: " + undone.Kind);
        Assert.False(File.Exists(RecursionCopy));
        Assert.False(File.Exists(LoopsCopy));
        Assert.False(Directory.Exists(Path.Combine(Destination, "Media")), "the Media folder the step made is still there");

        UndoOutcome redone = list.Door().Redo();

        Assert.True(redone.Kind == UndoOutcomeKind.Redone, "redo: " + redone.Kind);
        Assert.Equal(recursionBytes, File.ReadAllBytes(RecursionCopy));
        Assert.Equal("PICTURE", File.ReadAllText(PictureCopy));
    }
}
