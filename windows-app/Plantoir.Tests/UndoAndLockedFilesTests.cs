using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Rulings 220.4 and 220.5 (2026-12-24, #1160): a read-only file never stops
/// an Undo or a Redo unless it is the teacher's own, and then the message
/// names it and says how to change that. Real read-only files, only inside a
/// folder each test makes.
/// </summary>
public sealed class UndoAndLockedFilesTests : IDisposable
{
    private const string Page = "courses/TST1O/section1/Unit 1, Day 3.md";
    private const string Handout = "courses/TST1O/Media/Course outline.pdf";
    private const string Settings = "courses/TST1O/course_config.json";
    private const string Hidden = "courses/TST1O/.obsidian/app.json";
    private const string Style = "courses/TST1O/.publish_state/site.css";
    private const string Script = "courses/TST1O/Media/sketch.js";

    private static readonly byte[] Before = Encoding.UTF8.GetBytes("before\n");
    private static readonly byte[] After = Encoding.UTF8.GetBytes("after\n");
    private static readonly JsonObject Undo = ContractLoader.LoadJson("shared-rules.json")["undo"]!.AsObject();

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-locked-files-");

    public void Dispose()
    {
        foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
        }
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static void Lock(string file) => File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);

    private static void Unlock(string file) => File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);

    private static bool IsLocked(string file) => File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly);

    private static void Write(string file, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, content);
    }

    /// <summary>A working folder with one step that changes the file from "before" to "after".</summary>
    private EditUndoFolder Step(string name, string path, bool added = false)
    {
        var folder = new EditUndoFolder(_root, name);
        if (!added) Write(folder.Full(path), Before);
        UndoOutcome made = Perform(folder, path, added);
        Assert.Equal(UndoOutcomeKind.Applied, made.Kind);
        return folder;
    }

    private static UndoOutcome Perform(EditUndoFolder folder, string path, bool added = false) =>
        folder.List.Door().Perform(new UndoStepDraft
        {
            ActionKey = "rollOver", MadeBy = "menu", WorkingFolder = folder.Folder, Course = "TST1O", Section = 1, Holds = "section",
            Changes = [new UndoFileChange(path, added ? null : Before, After)],
        });

    private static string Words(string key, string page = "") =>
        Undo["wording"]![key]!.GetValue<string>().Replace("{action}", "Roll Over").Replace("{page}", page);

    private static string? Said(UndoOutcome outcome, bool backward, string folder)
    {
        var judged = new UndoMenuJudged { Backward = backward, IsEnabled = true, Name = "Roll Over", Seq = 1, Course = "TST1O", Section = 1 };
        return EditUndoWording.WhatToSay(outcome, backward, judged, FileHolders.NoneOrCannotTell, folder) is { } said ? said.Title + " " + said.Message : null;
    }

    /// <summary><c>lockedFiles.whoseFileCases</c>. MUST FAIL with a teacher's script counted as Plantoir's.</summary>
    [Fact]
    public void WhoseAFileIsFollowsTheContractsList()
    {
        JsonArray cases = Undo["lockedFiles"]!["whoseFileCases"]!.AsArray();
        Assert.True(cases.Count > 10);
        foreach (JsonNode? testCase in cases)
        {
            string path = testCase!["path"]!.GetValue<string>();
            Assert.True(testCase["whose"]!.GetValue<string>() == (UndoLockedFile.IsTheTeachersOwn(path) ? "teacher" : "plantoir"), path);
        }
        var names = new List<string>();
        foreach (JsonNode? name in Undo["lockedFiles"]!["plantoirsOwnFiles"]!["names"]!.AsArray()) names.Add(name!.GetValue<string>());
        Assert.Equal(names, UndoLockedFile.PlantoirsOwnFileNames);
    }

    /// <summary>Plantoir's own file, read-only, is made writable: the Undo and the Redo go ahead. MUST FAIL with it left to stop them.</summary>
    [Fact]
    public void PlantoirsOwnReadOnlyFileNeverStopsAnUndoOrARedo()
    {
        int number = 0;
        foreach (string path in new[] { Settings, Hidden, Style })
        {
            EditUndoFolder folder = Step("own" + ++number, path);
            Lock(folder.Full(path));
            Assert.Equal(UndoOutcomeKind.Undone, folder.List.Door().Undo().Kind);
            Assert.Equal(Before, File.ReadAllBytes(folder.Full(path)));
            Lock(folder.Full(path));
            Assert.Equal(UndoOutcomeKind.Redone, folder.List.Door().Redo().Kind);
            Assert.Equal(After, File.ReadAllBytes(folder.Full(path)));
        }
    }

    /// <summary>A file of Plantoir's own that the step added, read-only since, is removed by the Undo.</summary>
    [Fact]
    public void PlantoirsOwnReadOnlyFileIsRemoved()
    {
        EditUndoFolder folder = Step("added", Hidden, added: true);
        Lock(folder.Full(Hidden));
        Assert.Equal(UndoOutcomeKind.Undone, folder.List.Door().Undo().Kind);
        Assert.False(File.Exists(folder.Full(Hidden)));
    }

    /// <summary>
    /// The teacher's own page or PDF, read-only, is never made writable: it
    /// stops the Undo and the Redo, and the message names it with the steps.
    /// MUST FAIL with a PDF made writable, or with "Wait a moment" said.
    /// </summary>
    [Fact]
    public void TheTeachersOwnReadOnlyFileIsNamedAndNeverUnlocked()
    {
        int number = 0;
        foreach ((string path, string name) in new[] { (Page, "Unit 1, Day 3"), (Handout, "Course outline.pdf") })
        {
            EditUndoFolder folder = Step("teachers" + ++number, path);
            string file = folder.Full(path);
            Lock(file);
            Assert.Equal(Words("editUndoPageReadOnlyOnWindows", name), Said(folder.List.Door().Undo(), true, folder.Folder));
            Assert.True(IsLocked(file));
            Assert.Equal(After, File.ReadAllBytes(file));
            Unlock(file);
            Assert.Equal(UndoOutcomeKind.Undone, folder.List.Door().Undo().Kind);
            Lock(file);
            Assert.Equal(Words("editRedoPageReadOnlyOnWindows", name), Said(folder.List.Door().Redo(), false, folder.Folder));
            Assert.True(IsLocked(file));
            Unlock(file);
            Assert.Equal(UndoOutcomeKind.Redone, folder.List.Door().Redo().Kind);
            Assert.Equal(After, File.ReadAllBytes(file));
        }
    }

    /// <summary>
    /// A script the teacher can see, brought in by a step and read-only
    /// since, is theirs: the Undo that would take it away stops and names it
    /// (the review of 220-D, MEDIUM 1). MUST FAIL with it made writable and removed.
    /// </summary>
    [Fact]
    public void ATeachersOwnScriptIsNeverUnlockedAndRemoved()
    {
        EditUndoFolder folder = Step("script", Script, added: true);
        Lock(folder.Full(Script));
        Assert.Equal(Words("editUndoPageReadOnlyOnWindows", "sketch.js"), Said(folder.List.Door().Undo(), true, folder.Folder));
        Assert.True(IsLocked(folder.Full(Script)));
        Assert.Equal(After, File.ReadAllBytes(folder.Full(Script)));
    }

    /// <summary>A file that could not be made read-only again is given to the trail (LOW 3). MUST FAIL with nothing said.</summary>
    [Fact]
    public void AFileThatCouldNotBeMadeReadOnlyAgainIsRecorded()
    {
        var lines = new List<string>();
        string file = UndoDoor.FullPath(_root, Hidden);
        Write(file, After);
        UndoLockedFile.LockAgain(new UndoSwapTarget(file, Hidden, After, Before), lines.Add);
        Assert.True(IsLocked(file));
        Assert.Empty(lines);
        UndoLockedFile.LockAgain(new UndoSwapTarget(UndoDoor.FullPath(_root, Settings), Settings, After, Before), lines.Add);
        Assert.Equal("Undo met an error making a file read-only again (" + Settings + "). The file is left writable.", Assert.Single(lines));
    }

    /// <summary>
    /// An Undo that makes Plantoir's own file writable and is then stopped by
    /// the teacher's read-only page is put back, that file read-only again.
    /// MUST FAIL with the attribute not put back.
    /// </summary>
    [Fact]
    public void PlantoirsOwnFileIsReadOnlyAgainWhenTheUndoIsPutBack()
    {
        var targets = new List<UndoSwapTarget>();
        foreach (string path in new[] { Settings, Page })
        {
            string file = UndoDoor.FullPath(_root, path);
            Write(file, After);
            Lock(file);
            targets.Add(new UndoSwapTarget(file, path, After, Before));
        }

        var refused = Assert.IsType<UndoSwapResult.Refused>(UndoSwap.Swap(targets, "4-undo", _root, unlocksPlantoirsOwn: true));

        Assert.Equal(Page, refused.Refusal.Path);
        Assert.Equal(UndoRefusalKind.CouldNotWrite, refused.Refusal.Kind);
        foreach (UndoSwapTarget target in targets)
        {
            Assert.Equal(After, File.ReadAllBytes(target.FullPath));
            Assert.True(IsLocked(target.FullPath), target.RelativePath + " was left writable");
        }
        Assert.Empty(UndoStepContractTests.StagedFilesUnder(_root));
    }

    /// <summary>
    /// Nothing but an Undo or a Redo makes a file writable, and nothing in a
    /// course kept for reference ever is. MUST FAIL with every swap doing it,
    /// or with the course not asked about.
    /// </summary>
    [Fact]
    public void MakingAChangeOrACourseKeptForReferenceUnlocksNothing()
    {
        var making = new EditUndoFolder(_root, "making");
        Write(making.Full(Settings), Before);
        Lock(making.Full(Settings));
        Assert.Equal(UndoOutcomeKind.Refused, Perform(making, Settings).Kind);
        Assert.True(IsLocked(making.Full(Settings)));

        EditUndoFolder kept = Step("reference", Style);
        Write(kept.Full(Settings), Encoding.UTF8.GetBytes("{\"course_code\": \"TST1O\", \"kept_for_reference\": true}\n"));
        Lock(kept.Full(Style));
        Assert.Equal(Words("editUndoCouldNotTellWhy"), Said(kept.List.Door().Undo(), true, kept.Folder));
        Assert.True(IsLocked(kept.Full(Style)));
        Assert.Equal(After, File.ReadAllBytes(kept.Full(Style)));
    }

    /// <summary>
    /// A read-only page in a folder the same Redo moved first is named where
    /// it is once the folder is put back, so the message finds it read-only.
    /// MUST FAIL with the place the folder was moved to.
    /// </summary>
    [Fact]
    public void AReadOnlyPageInAFolderMovedFirstIsNamedWhereItIsNow()
    {
        const string old = "courses/TST1O/Examples";
        const string moved = "courses/TST1O/Samples";
        const string pageThen = old + "/Sample 1.md";
        const string pageMoved = moved + "/Sample 1.md";
        string oldFolder = UndoDoor.FullPath(_root, old);
        Write(UndoDoor.FullPath(_root, pageThen), Before);
        string sha = UndoTreeReading.Read(oldFolder, UndoListingRules.ForMove(old, moved)).ListingSha!;
        Lock(UndoDoor.FullPath(_root, pageThen));
        UndoOp op = UndoLineOps.Read(new JsonObject { ["kind"] = UndoOp.Move, ["from"] = old, ["to"] = moved, ["listingSha"] = sha });
        UndoSwapTarget[] targets =
        [
            new(UndoDoor.FullPath(_root, moved), moved, null, null) { Change = new UndoSwapChange.MoveHere(oldFolder, old, op) },
            new(UndoDoor.FullPath(_root, pageMoved), pageMoved, Before, After) { StagesAtItsTurn = true },
        ];

        var refused = Assert.IsType<UndoSwapResult.Refused>(UndoSwap.Swap(targets, "4-redo", _root, unlocksPlantoirsOwn: true));

        Assert.Equal(new UndoRefusal(UndoRefusalKind.CouldNotWrite, pageThen), refused.Refusal);
        var outcome = new UndoOutcome(UndoOutcomeKind.Refused, 4, refused.Refusal);
        Assert.Equal(Words("editRedoPageReadOnlyOnWindows", "Sample 1"), Said(outcome, false, _root));
    }
}
