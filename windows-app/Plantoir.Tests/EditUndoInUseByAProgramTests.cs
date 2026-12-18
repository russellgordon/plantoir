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

    [Fact]
    public void AProgramWindowsNamesIsSaidByName()
    {
        UndoOutcome inUse = InUse("courses/TST1O/course_config.json");

        EditUndoSaid undo = EditUndoWording.WhatToSay(inUse, true, Judged(true), "Obsidian")!;
        Assert.Equal("Plantoir could not undo Publish Pages, because Obsidian is using one of this course's files.", undo.Title);
        Assert.Equal("Close Obsidian, then choose Edit > Undo again.", undo.Message);
        Assert.Equal("Plantoir could not redo Publish Pages, because OneDrive is using one of this course's files. Close OneDrive, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false), "OneDrive")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NoProgramNamedSaysAnotherProgram(string? program)
    {
        UndoOutcome inUse = InUse("courses/TST1O/.obsidian/workspace.json");

        Assert.Equal("Plantoir could not undo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, true, Judged(true), program)));
        Assert.Equal("Plantoir could not redo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false), program)));
    }

    [Fact]
    public void ASettingsChangeSaysThisChange()
    {
        UndoOutcome inUse = InUse("courses/TST1O/course_config.json");

        Assert.Equal("Plantoir could not undo this change, because OneDrive is using one of this course's files. Close OneDrive, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, true, Judged(true, name: null), "OneDrive")));
        Assert.Equal("Plantoir could not redo this change, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false, name: null))));
    }

    [Fact]
    public void ATeachersOwnPageKeepsItsOwnSentenceAndIsNeverAskedAbout()
    {
        UndoOutcome page = InUse("courses/TST1O/section1/Unit 1, Day 1.md");

        Assert.Null(EditUndoWording.FileToAskAbout(page));
        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(page, true, Judged(true), "Obsidian")));
    }

    [Fact]
    public void OnlyAFileInUseIsAskedAbout()
    {
        Assert.Equal("courses/TST1O/course_config.json", EditUndoWording.FileToAskAbout(InUse("courses/TST1O/course_config.json")));
        Assert.Null(EditUndoWording.FileToAskAbout(InUse(null)));
        Assert.Null(EditUndoWording.FileToAskAbout(new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.CannotTellNow, "courses/TST1O/course_config.json"))));
        Assert.Null(EditUndoWording.FileToAskAbout(InUse("courses/TST1O/course_config.json") with { NotTheNamedStep = true }));
        // An in-use refusal naming no file (another change under way inside the door) says nothing, as before.
        Assert.Null(EditUndoWording.WhatToSay(InUse(null), true, Judged(true), "Obsidian"));
    }

    /// <summary>The Restart Manager for real: a file held with no sharing is told by this process's name, and Plantoir itself is never named.</summary>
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
            string? counted = new ProgramUsingAFileByRestartManager(countsThisProcess: true).TheOneProgramUsing(held);
            Assert.False(string.IsNullOrWhiteSpace(counted), "the Restart Manager named no program for a file this process holds");
            Assert.Null(ProgramUsingAFileByRestartManager.ForTheApp.TheOneProgramUsing(held));
        }
        Assert.Null(new ProgramUsingAFileByRestartManager(countsThisProcess: true).TheOneProgramUsing(free));
        Assert.Null(new ProgramUsingAFileByRestartManager(countsThisProcess: true).TheOneProgramUsing(Path.Combine(_root, "not there.json")));
    }

    /// <summary>The menu asks its seam about the refused file, under the working folder, and says the answer.</summary>
    [Fact]
    public void TheMenuAsksItsSeamAndNeverGuesses()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Undo", "EditUndoMenu.cs"));
        Assert.Contains("string? program = await TheProgramUsing(outcome.Outcome, folder);", source);
        Assert.Contains("EditUndoWording.WhatToSay(outcome.Outcome, backward, judged, program)", source);
        Assert.Contains("programs ?? ProgramUsingAFileByRestartManager.ForTheApp", source);
    }
}
