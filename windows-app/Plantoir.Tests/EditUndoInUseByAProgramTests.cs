using System.Text.Json.Nodes;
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

    /// <summary>The review's MEDIUM 1: access denied (or any failure not a sharing violation) with no holder says what it said before: nothing.</summary>
    [Fact]
    public void AccessDeniedWithNoHolderSaysWhatItSaidBefore()
    {
        UndoOutcome denied = InUse("courses/TST1O/course_config.json");

        Assert.False(EditUndoWording.ShownInUse(denied, FileHolders.NoneOrCannotTell));
        Assert.Null(EditUndoWording.WhatToSay(denied, true, Judged(true), FileHolders.NoneOrCannotTell));
        Assert.Null(EditUndoWording.WhatToSay(denied, false, Judged(false), null));
        Assert.Null(EditUndoWording.WhatToSay(denied, true, Judged(true, name: null), FileHolders.NoneOrCannotTell));
        Assert.Equal("courses/TST1O/course_config.json is in use by another program", EditUndoWording.Reason(denied));
    }

    /// <summary>The review's LOW 2: only Plantoir held it: what was said before (nothing), and the trail says so.</summary>
    [Fact]
    public void OnlyPlantoirHoldingItSaysWhatItSaidBefore()
    {
        FileHolders onlyPlantoir = FileHolders.NoneOrCannotTell with { OnlyPlantoir = true };

        Assert.Null(EditUndoWording.WhatToSay(Violation("courses/TST1O/course_config.json"), true, Judged(true), onlyPlantoir));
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

    [Fact]
    public void ATeachersOwnPageKeepsItsOwnSentenceAndIsNeverAskedAbout()
    {
        UndoOutcome page = Violation("courses/TST1O/section1/Unit 1, Day 1.md");

        Assert.Null(EditUndoWording.FileToAskAbout(page));
        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(page, true, Judged(true), Named("Obsidian"))));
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
        Assert.Contains("EditUndoWording.WhatToSay(outcome.Outcome, backward, judged, holders)", source);
        Assert.Contains("if (holders is { OnlyPlantoir: true }) reason += EditUndoWording.OnlyPlantoirHeldIt;", source);
        Assert.Contains("programs ?? ProgramUsingAFileByRestartManager.ForTheApp", source);
    }
}
