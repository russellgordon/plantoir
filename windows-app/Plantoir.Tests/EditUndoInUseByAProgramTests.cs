using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// Round 38 number 1 of 2026-12-12-RULINGS-pm (2026-12-18), WINDOWS ONLY by
/// number 8: an Edit ▸ Undo or Redo stopped by a file of the course that
/// another program holds open names the program when Windows truly knows it,
/// and says "another program" when it does not. A teacher's own page keeps
/// Round 33's sentence; a Settings change says "this change".
/// </summary>
public sealed class EditUndoInUseByAProgramTests : IDisposable
{
    // MARK: - Stored properties

    private static readonly JsonObject UndoWording = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!.AsObject();

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-round-38-");

    // MARK: - Functions

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static UndoMenuJudged Judged(bool backward, string? name = "Publish Pages") =>
        new() { Backward = backward, IsEnabled = true, Name = name, Seq = 7, Course = "TST1O", Section = 1 };

    private static UndoOutcome InUse(string? path) =>
        new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, path));

    private static string Whole(EditUndoSaid? said)
    {
        Assert.NotNull(said);
        return said!.Title + " " + said.Message;
    }

    [Theory]
    [InlineData("editUndoInUseByAProgram", EditUndoWording.UndoInUseByAProgram)]
    [InlineData("editRedoInUseByAProgram", EditUndoWording.RedoInUseByAProgram)]
    [InlineData("editUndoInUseByAnotherProgram", EditUndoWording.UndoInUseByAnotherProgram)]
    [InlineData("editRedoInUseByAnotherProgram", EditUndoWording.RedoInUseByAnotherProgram)]
    [InlineData("editUndoPageInUseByAProgram", EditUndoWording.UndoPageInUseByAProgram)]
    [InlineData("editRedoPageInUseByAProgram", EditUndoWording.RedoPageInUseByAProgram)]
    [InlineData("editUndoPageInUseByAnotherProgram", EditUndoWording.UndoPageInUseByAnotherProgram)]
    [InlineData("editRedoPageInUseByAnotherProgram", EditUndoWording.RedoPageInUseByAnotherProgram)]
    [InlineData("editUndoPageReadOnlyOnWindows", EditUndoWording.UndoPageReadOnly)]
    [InlineData("editRedoPageReadOnlyOnWindows", EditUndoWording.RedoPageReadOnly)]
    [InlineData("editUndoCouldNotTellWhy", EditUndoWording.UndoCouldNotTellWhy)]
    [InlineData("editRedoCouldNotTellWhy", EditUndoWording.RedoCouldNotTellWhy)]
    public void TheSentencesAreTheContracts(string key, string here)
    {
        Assert.Equal(UndoWording[key]!.GetValue<string>(), here);
    }

    [Fact]
    public void TheSettingsChangesWordsAreTheContracts()
    {
        JsonObject words = UndoWording["inUseSettingsChangeAction"]!.AsObject();
        Assert.Equal("{action}", words["placeholder"]!.GetValue<string>());
        Assert.Equal(words["words"]!.GetValue<string>(), EditUndoWording.SettingsChangeAction);
        Assert.Equal("{program}", UndoWording["inUseProgram"]!["placeholder"]!.GetValue<string>());
    }

    private static UndoOutcome Violation(string? path) =>
        new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, path) { SharingViolation = true });

    private static FileHolders Named(string name) => new(FileHoldersKind.OneName, name);

    private const string UndoAnother = "Plantoir could not undo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again.";

    [Fact]
    public void AProgramWindowsNamesIsSaidByName()
    {
        UndoOutcome inUse = Violation("courses/TST1O/course_config.json");

        EditUndoSaid undo = EditUndoWording.WhatToSay(inUse, true, Judged(true), Named("Obsidian"))!;
        Assert.Equal("Plantoir could not undo Publish Pages, because Obsidian is using one of this course's files.", undo.Title);
        Assert.Equal("Close Obsidian, then choose Edit > Undo again.", undo.Message);
        Assert.Equal("Plantoir could not redo Publish Pages, because OneDrive is using one of this course's files. Close OneDrive, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false), Named("OneDrive"))));
        // A holder found with no sharing violation reported (access denied on an open file) is in use too.
        Assert.Equal("Plantoir could not undo Publish Pages, because OneDrive is using one of this course's files. Close OneDrive, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(InUse("courses/TST1O/course_config.json"), true, Judged(true), Named("OneDrive"))));
    }

    [Fact]
    public void ASharingViolationWithNoOneNameSaysAnotherProgram()
    {
        UndoOutcome inUse = Violation("courses/TST1O/.obsidian/workspace.json");

        foreach (FileHolders? holders in new FileHolders?[] { null, FileHolders.NoneOrCannotTell, new(FileHoldersKind.NoOneName) })
        {
            Assert.Equal(UndoAnother, Whole(EditUndoWording.WhatToSay(inUse, true, Judged(true), holders)));
            Assert.Equal("Plantoir could not redo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again.",
                         Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false), holders)));
        }
    }

    [Fact]
    public void HoldersButNoOneNameWithNoViolationSaysAnotherProgram()
    {
        Assert.Equal(UndoAnother, Whole(EditUndoWording.WhatToSay(InUse("courses/TST1O/course_config.json"), true, Judged(true), new FileHolders(FileHoldersKind.NoOneName))));
    }

    private const string UndoFallback = "Plantoir could not undo Publish Pages. Choose Edit ▸ Undo again.";

    /// <summary>The review's MEDIUM 1: access denied with no holder is never "in use"; a file of Plantoir's own then says the plain fallback (ruling 220.5).</summary>
    [Fact]
    public void AccessDeniedWithNoHolderSaysThePlainFallback()
    {
        UndoOutcome denied = new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/TST1O/course_config.json") { AccessDenied = true });

        Assert.False(EditUndoWording.ShownInUse(denied, FileHolders.NoneOrCannotTell));
        Assert.Equal(UndoFallback, Whole(EditUndoWording.WhatToSay(denied, true, Judged(true), FileHolders.NoneOrCannotTell)));
        Assert.Equal("Plantoir could not redo this change. Choose Edit ▸ Redo again.",
                     Whole(EditUndoWording.WhatToSay(denied, false, Judged(false, name: null), null)));
        // Access denied with a holder found is in use.
        Assert.Equal(UndoAnother, Whole(EditUndoWording.WhatToSay(denied, true, Judged(true), new FileHolders(FileHoldersKind.NoOneName))));
        // A write refused for permission (not a full disk) says the same, and so does every kept name taken.
        UndoOutcome notWritten = new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CouldNotWrite, "courses/TST1O/course_config.json"));
        Assert.Equal(UndoFallback, Whole(EditUndoWording.WhatToSay(notWritten, true, Judged(true))));
        UndoOutcome everyName = new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CouldNotWrite, "courses/TST1O/course_config.json") { EveryKeptNameTaken = true });
        Assert.Equal(UndoFallback, Whole(EditUndoWording.WhatToSay(everyName, true, Judged(true))));
        Assert.Equal("courses/TST1O/course_config.json is in use by another program", EditUndoWording.Reason(denied));
    }

    /// <summary>
    /// Rulings 216 and 220.4: the steps are given only when the teacher's file
    /// itself, a real one, has the Read-only attribute and that is what refused
    /// the write. MUST FAIL with the refusal alone deciding, or with the steps never given.
    /// </summary>
    [Fact]
    public void TheStepsAreOnlyForAFileThatIsItselfReadOnly()
    {
        const string path = "courses/TST1O/section1/Unit 1, Day 3.md";
        string file = Path.Combine(_root, "courses", "TST1O", "section1", "Unit 1, Day 3.md");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "Lesson");
        UndoOutcome notWritten = new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CouldNotWrite, path));
        UndoOutcome denied = new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, path) { AccessDenied = true });
        string Said(UndoOutcome outcome, bool backward) =>
            Whole(EditUndoWording.WhatToSay(outcome, backward, Judged(backward), FileHolders.NoneOrCannotTell, _root));
        string Words(string key) => UndoWording[key]!.GetValue<string>().Replace("{action}", "Publish Pages").Replace("{page}", "Unit 1, Day 3");
        Assert.Equal(Words("editUndoCouldNotBeChanged"), Said(notWritten, true));
        try
        {
            File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
            Assert.Equal(Words("editUndoPageReadOnlyOnWindows"), Said(notWritten, true));
            Assert.Equal(Words("editRedoPageReadOnlyOnWindows"), Said(notWritten, false));
            // Refused for another cause, it is not called read-only.
            Assert.Equal(Words("editUndoCouldNotBeChanged"), Said(denied, true));
        }
        finally
        {
            File.SetAttributes(file, File.GetAttributes(file) & ~FileAttributes.ReadOnly);
        }
    }

    /// <summary>Round 39 number 1: a failure not shown in use and not access denied (a path gone, a device not ready) says the plain fallback.</summary>
    [Fact]
    public void ACauseWindowsCannotTellSaysThePlainFallback()
    {
        UndoOutcome unknown = InUse("courses/TST1O/course_config.json");

        Assert.Equal(UndoFallback, Whole(EditUndoWording.WhatToSay(unknown, true, Judged(true), FileHolders.NoneOrCannotTell)));
        Assert.Equal("Plantoir could not redo Publish Pages. Choose Edit ▸ Redo again.", Whole(EditUndoWording.WhatToSay(unknown, false, Judged(false))));
        Assert.Equal("Plantoir could not undo this change. Choose Edit ▸ Undo again.", Whole(EditUndoWording.WhatToSay(unknown, true, Judged(true, name: null))));
    }

    /// <summary>The review's LOW 2: only Plantoir held it: not in use (the plain fallback), and the trail says so.</summary>
    [Fact]
    public void OnlyPlantoirHoldingItSaysWhatItSaidBefore()
    {
        FileHolders onlyPlantoir = FileHolders.NoneOrCannotTell with { OnlyPlantoir = true };

        Assert.Equal(UndoFallback, Whole(EditUndoWording.WhatToSay(Violation("courses/TST1O/course_config.json"), true, Judged(true), onlyPlantoir)));
        Assert.Equal(" (only Plantoir held it when asked)", EditUndoWording.OnlyPlantoirHeldIt);
    }

    [Fact]
    public void ASettingsChangeSaysThisChange()
    {
        UndoOutcome inUse = Violation("courses/TST1O/course_config.json");

        Assert.Equal("Plantoir could not undo this change, because OneDrive is using one of this course's files. Close OneDrive, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, true, Judged(true, name: null), Named("OneDrive"))));
        Assert.Equal("Plantoir could not redo this change, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false, name: null))));
    }

    /// <summary>Round 39 number 2: a teacher's own page in use is named, with the program or "another program".</summary>
    [Fact]
    public void ATeachersOwnPageInUseIsNamed()
    {
        UndoOutcome page = Violation("courses/TST1O/section1/Unit 1, Day 1.md");

        Assert.Equal("courses/TST1O/section1/Unit 1, Day 1.md", EditUndoWording.FileToAskAbout(page));
        EditUndoSaid named = EditUndoWording.WhatToSay(page, true, Judged(true), Named("Obsidian"))!;
        Assert.Equal("Plantoir could not undo Publish Pages, because Obsidian is using “Unit 1, Day 1”.", named.Title);
        Assert.Equal("Close Obsidian, then choose Edit > Undo again.", named.Message);
        Assert.Equal("Plantoir could not redo Publish Pages, because another program is using “Unit 1, Day 1”. Close any program that has it open, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(page, false, Judged(false), new FileHolders(FileHoldersKind.NoOneName))));
        Assert.Equal("Plantoir could not undo this change, because another program is using “Unit 1, Day 1”. Close any program that has it open, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(page, true, Judged(true, name: null))));
    }

    /// <summary>Round 39 number 2 with <c>undo.lockedFiles</c>: any file of the teacher's own in use is named, with its ending. MUST FAIL with "one of this course's files" said.</summary>
    [Theory]
    [InlineData("Course outline.pdf")]
    [InlineData("IMG_0042.JPG")]
    [InlineData("clip.mp4")]
    [InlineData("sketch.js")]
    public void AnyFileOfTheTeachersOwnInUseIsNamed(string name)
    {
        Assert.Equal($"Plantoir could not undo Publish Pages, because another program is using “{name}”. Close any program that has it open, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(Violation("courses/TST1O/Media/" + name), true, Judged(true))));
    }

    /// <summary>Round 39 number 2's rules: a page not shown in use (access denied, no holder; only Plantoir) keeps Round 33's sentence.</summary>
    [Fact]
    public void ATeachersOwnPageNotShownInUseKeepsRound33()
    {
        const string Round33 = "Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.";
        UndoOutcome denied = new(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/TST1O/section1/Unit 1, Day 1.md") { AccessDenied = true });

        Assert.Equal(Round33, Whole(EditUndoWording.WhatToSay(denied, true, Judged(true), FileHolders.NoneOrCannotTell)));
        Assert.Equal(Round33, Whole(EditUndoWording.WhatToSay(Violation("courses/TST1O/section1/Unit 1, Day 1.md"), true, Judged(true), FileHolders.NoneOrCannotTell with { OnlyPlantoir = true })));
    }

    [Fact]
    public void OnlyAFileInUseIsAskedAbout()
    {
        Assert.Equal("courses/TST1O/course_config.json", EditUndoWording.FileToAskAbout(InUse("courses/TST1O/course_config.json")));
        Assert.Null(EditUndoWording.FileToAskAbout(InUse(null)));
        Assert.Null(EditUndoWording.FileToAskAbout(new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CannotTellNow, "courses/TST1O/course_config.json"))));
        Assert.Null(EditUndoWording.FileToAskAbout(InUse("courses/TST1O/course_config.json") with { NotTheNamedStep = true }));
        Assert.Null(EditUndoWording.WhatToSay(Violation(null), true, Judged(true), Named("Obsidian")));
    }

    /// <summary>The review's LOWs 1 and 3: the naming rules, over holders a test makes up.</summary>
    [Fact]
    public void TheNamingRules()
    {
        const int Own = 100;
        FileHolder Window(int pid, string? name) => new(pid, name, 1);

        Assert.Equal(FileHolders.NoneOrCannotTell, ProgramUsingAFileByRestartManager.Judge([], Own));
        Assert.Equal(Named("Obsidian"), ProgramUsingAFileByRestartManager.Judge([Window(1, "Obsidian")], Own));
        Assert.Equal(Named("Obsidian"), ProgramUsingAFileByRestartManager.Judge([Window(1, "Obsidian"), new FileHolder(2, " Obsidian ", 2)], Own));
        Assert.Equal(FileHoldersKind.NoOneName, ProgramUsingAFileByRestartManager.Judge([Window(1, "Obsidian"), Window(2, "OneDrive")], Own).Kind);
        Assert.Equal(FileHoldersKind.NoOneName, ProgramUsingAFileByRestartManager.Judge([Window(1, "  ")], Own).Kind);
        Assert.Equal(FileHoldersKind.NoOneName, ProgramUsingAFileByRestartManager.Judge([new FileHolder(1, "Windows Search", 3)], Own).Kind);   // a service
        Assert.Equal(FileHoldersKind.NoOneName, ProgramUsingAFileByRestartManager.Judge([new FileHolder(1, "Windows Explorer", 4)], Own).Kind);
        Assert.Equal(FileHoldersKind.NoOneName, ProgramUsingAFileByRestartManager.Judge([new FileHolder(1, "csrss", 1000)], Own).Kind);   // critical
        FileHolders own = ProgramUsingAFileByRestartManager.Judge([Window(Own, "testhost"), Window(5, "Plantoir"), Window(6, "plantoir-mcp")], Own);
        Assert.Equal(FileHoldersKind.NoneOrCannotTell, own.Kind);
        Assert.True(own.OnlyPlantoir);
        Assert.Equal(Named("Obsidian"), ProgramUsingAFileByRestartManager.Judge([Window(Own, "testhost"), Window(1, "Obsidian")], Own));
        Assert.False(ProgramUsingAFileByRestartManager.Judge([Window(Own, "testhost"), Window(1, "Obsidian")], Own).OnlyPlantoir);
    }

    /// <summary>The Restart Manager for real: a file held with no sharing is told as held, and Plantoir itself is never counted.</summary>
    [Fact]
    public void TheRestartManagerTellsWhoHoldsAFile()
    {
        if (!OperatingSystem.IsWindows()) return;
        string held = Path.Combine(_root, "course_config.json");
        File.WriteAllText(held, "{}");
        string free = Path.Combine(_root, "free.json");
        File.WriteAllText(free, "{}");

        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(new ProgramUsingAFileByRestartManager(countsThisProcess: true).WhoHolds(held).AnotherHolderFound,
                        "the Restart Manager listed no holder for a file this process holds");
            FileHolders forTheApp = ProgramUsingAFileByRestartManager.ForTheApp.WhoHolds(held);
            Assert.False(forTheApp.AnotherHolderFound);
            Assert.True(forTheApp.OnlyPlantoir, "this process's own hold was not told as Plantoir's");
        }
        Assert.Equal(FileHolders.NoneOrCannotTell, new ProgramUsingAFileByRestartManager(countsThisProcess: true).WhoHolds(free));
        Assert.Equal(FileHolders.NoneOrCannotTell, new ProgramUsingAFileByRestartManager(countsThisProcess: true).WhoHolds(Path.Combine(_root, "not there.json")));
    }

    /// <summary>The menu asks its seam about the refused file, under the working folder, and says the answer.</summary>
    [Fact]
    public void TheMenuAsksItsSeamAndNeverGuesses()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Undo", "EditUndoMenu.cs"));
        Assert.Contains("FileHolders? holders = await WhoHolds(outcome.Outcome, folder);", source);
        Assert.Contains("EditUndoWording.WhatToSay(outcome.Outcome, backward, judged, holders, folder)", source);
        Assert.Contains("if (holders is { OnlyPlantoir: true }) reason += EditUndoWording.OnlyPlantoirHeldIt;", source);
        Assert.Contains("programs ?? ProgramUsingAFileByRestartManager.ForTheApp", source);
    }

    /// <summary>A look-up a test drives: records each file it is asked about and gives one answer.</summary>
    private sealed class FakeLookUp(FileHolders answer) : IProgramUsingAFile
    {
        private readonly object _guard = new();
        private readonly List<string> _asked = [];

        internal IReadOnlyList<string> Asked
        {
            get { lock (_guard) return _asked.ToList(); }
        }

        public FileHolders WhoHolds(string fullPath)
        {
            lock (_guard) _asked.Add(fullPath);
            return answer;
        }
    }

    /// <summary>
    /// The review's LOW 3, through the Edit menu's refusal path: a page held
    /// with no sharing refuses the Undo; the menu asks its look-up about that
    /// file under the working folder and says the program it names.
    /// </summary>
    [Fact]
    public async Task TheEditMenuAsksItsLookUpAndSaysTheProgram()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = new EditUndoFolder(_root, "A");
        string page = folder.Make("addSection", "TST1O", "One");
        var lookUp = new FakeLookUp(Named("OneDrive"));
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List, programs: lookUp);
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;
        var lines = new List<UndoTrailLine>();

        EditUndoChoice choice;
        using (new FileStream(page, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            choice = await menu.Choose(true, shown, lines.Add);
        }

        Assert.False(choice.MovedTheStep);
        Assert.True(File.Exists(page));
        Assert.Equal(Path.GetFullPath(page), Path.GetFullPath(Assert.Single(lookUp.Asked)));
        Assert.NotNull(choice.Said);
        Assert.StartsWith("Plantoir could not undo ", choice.Said!.Title);
        Assert.EndsWith(", because OneDrive is using “One”.", choice.Said.Title);
        Assert.Equal("Close OneDrive, then choose Edit > Undo again.", choice.Said.Message);
        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal(ActivityTrail.Event.UndoOrRedoRefused, line.Event);
        Assert.DoesNotContain(EditUndoWording.OnlyPlantoirHeldIt, line.Words);
    }

    /// <summary>The same path when only Plantoir held it: the trail line says so (LOW 2).</summary>
    [Fact]
    public async Task OnlyPlantoirHoldingItIsSaidInTheTrail()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = new EditUndoFolder(_root, "B");
        string page = folder.Make("addSection", "TST1O", "One");
        var menu = new EditUndoMenu(() => folder.Folder, candidate => folder.List, programs: new FakeLookUp(FileHolders.NoneOrCannotTell with { OnlyPlantoir = true }));
        await menu.Refresh();
        UndoMenuItem shown = menu.Shown(new UndoMenuFront(folder.Folder, "TST1O")).Undo;
        var lines = new List<UndoTrailLine>();

        using (new FileStream(page, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await menu.Choose(true, shown, lines.Add);
        }

        Assert.Contains(EditUndoWording.OnlyPlantoirHeldIt, Assert.Single(lines).Words);
    }

    /// <summary>The check says in use only for a sharing or lock violation, so its refusal carries the flag; the others do not.</summary>
    [Fact]
    public void TheChecksInUseCarriesTheSharingViolation()
    {
        Assert.True(UndoDoor.RefusalOf(new UndoCheck.PlanResult.FileIsInUse("courses/TST1O/course_config.json")).SharingViolation);
        Assert.False(UndoDoor.RefusalOf(new UndoCheck.PlanResult.CannotTellNow("courses/TST1O/course_config.json")).SharingViolation);
    }
}
