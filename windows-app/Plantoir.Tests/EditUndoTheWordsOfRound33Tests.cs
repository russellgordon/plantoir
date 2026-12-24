using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E3d: Round 33 numbers 1 and 2 of 2026-12-12-RULINGS-pm (2026-12-17).
/// An Edit ▸ Undo or Redo that does not go ahead never ends in silence where a
/// page can be named: a page in use or one that cannot be written says it
/// "could not be changed"; a full disk says "your PC's disk is full"; the four
/// steps that wait for Obsidian say their own name. A Settings change (plain
/// "Undo") says what it said before: nothing.
/// </summary>
public sealed class EditUndoTheWordsOfRound33Tests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-round-33-");

    // MARK: - Functions

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static UndoMenuJudged Judged(bool backward, string? name = "Publish Pages") =>
        new() { Backward = backward, IsEnabled = true, Name = name, Seq = 7, Course = "TST1O", Section = 1 };

    private static UndoOutcome Refused(UndoRefusal refusal) => new(UndoOutcomeKind.Refused, 7, refusal);

    private static string Whole(EditUndoSaid? said)
    {
        Assert.NotNull(said);
        return said!.Title + " " + said.Message;
    }

    [Fact]
    public void APageInUseSaysItCouldNotBeChanged()
    {
        var inUse = Refused(new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/TST1O/section1/Unit 1, Day 1.md"));

        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, true, Judged(true))));
        Assert.Equal("Plantoir could not redo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false))));
    }

    [Fact]
    public void APageThatCannotBeWrittenSaysItCouldNotBeChanged()
    {
        var notWritten = Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite, "courses/TST1O/section1/Unit 1, Day 1.md"));

        EditUndoSaid? undo = EditUndoWording.WhatToSay(notWritten, true, Judged(true));
        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.", Whole(undo));
        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed.", undo!.Title);
        Assert.Equal("Plantoir could not redo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(notWritten, false, Judged(false))));
    }

    /// <summary>
    /// E3d's review, MEDIUM 2: a file Plantoir keeps for itself is never named;
    /// since Round 38 number 1 (2026-12-18) one in use says "another program is
    /// using one of this course's files" (EditUndoInUseByAProgramTests), and the
    /// trail line names it.
    /// </summary>
    [Fact]
    public void AFileThatIsNotAPageIsNeverNamed()
    {
        foreach (string path in new[] { "courses/TST1O/course_config.json", "courses/TST1O/.obsidian/workspace.json", "courses/TST1O/.publish_state/state" })
        {
            UndoOutcome inUse = Refused(new UndoRefusal(UndoRefusalKind.FileIsInUse, path) { SharingViolation = true });
            // Not shown in use (no sharing violation, nobody asked): Round 39 number 1's plain fallback.
            Assert.Equal("Plantoir could not undo Publish Pages. Choose Edit ▸ Undo again.",
                         Whole(EditUndoWording.WhatToSay(Refused(new UndoRefusal(UndoRefusalKind.FileIsInUse, path)), true, Judged(true))));
            Assert.Equal("Plantoir could not undo Publish Pages, because another program is using one of this course's files. Close any program that has this course open, then choose Edit > Undo again.",
                         Whole(EditUndoWording.WhatToSay(inUse, true, Judged(true))));
            Assert.DoesNotContain(Path.GetFileName(path), Whole(EditUndoWording.WhatToSay(inUse, false, Judged(false))));
            Assert.Equal(path + " is in use by another program", EditUndoWording.Reason(inUse));
        }
    }

    [Fact]
    public void AFullDiskSaysYourPCsDiskIsFull()
    {
        var full = Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite, "courses/TST1O/section1/Unit 1, Day 1.md") { DiskIsFull = true });

        Assert.Equal("Plantoir could not undo Publish Pages, because your PC's disk is full. Make some room, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(full, true, Judged(true))));
        Assert.Equal("Plantoir could not redo Publish Pages, because your PC's disk is full. Make some room, then choose Edit > Redo again.",
                     Whole(EditUndoWording.WhatToSay(full, false, Judged(false))));
        Assert.Equal("nothing could be written to courses/TST1O/section1/Unit 1, Day 1.md, because the disk is full", EditUndoWording.Reason(full));
    }

    [Fact]
    public void AStagingWriteRefusedForAFullDiskIsCarriedOnTheRefusal()
    {
        // The seam throws Win32 112, ERROR_DISK_FULL, as a full disk does.
        string page = Path.Combine(_root, "Unit 1, Day 1.md");
        File.WriteAllText(page, "before\n");
        byte[] now = File.ReadAllBytes(page);
        var target = new UndoSwapTarget(page, "Unit 1, Day 1.md", now, "after\n"u8.ToArray());

        UndoSwapResult result = UndoSwap.Swap([target], "4-undo", _root, new UndoSeams { StagingWriteFailsAt = index => true });

        var refused = Assert.IsType<UndoSwapResult.Refused>(result);
        Assert.Equal(UndoRefusalKind.CouldNotWrite, refused.Refusal.Kind);
        Assert.True(refused.Refusal.DiskIsFull);
        Assert.Equal("before\n", File.ReadAllText(page));
    }

    [Fact]
    public void APageThatCannotBeReadNowSaysSoWhereAPageIsNamed()
    {
        // A step whose kept files are gone says Round 39 number 7's sentence instead (EditUndoKeptFilesDeletedTests).
        var named = Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow, "courses/TST1O/section1/Unit 1, Day 1.md"));
        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.",
                     Whole(EditUndoWording.WhatToSay(named, true, Judged(true))));
        // No page to name: nothing said, as before (set aside, the notes).
        Assert.Null(EditUndoWording.WhatToSay(Refused(new UndoRefusal(UndoRefusalKind.CannotTellNow)), true, Judged(true)));
    }

    [Fact]
    public void ASettingsChangeSaysWhatItSaidBefore()
    {
        var notWritten = Refused(new UndoRefusal(UndoRefusalKind.CouldNotWrite, "preference:DeployTokenExpiry") { DiskIsFull = true });
        Assert.Null(EditUndoWording.WhatToSay(notWritten, true, Judged(true, name: null)));
        // Not shown in use: Round 39 number 1's plain fallback, with "this change".
        Assert.Equal("Plantoir could not redo this change. Choose Edit ▸ Redo again.",
                     Whole(EditUndoWording.WhatToSay(Refused(new UndoRefusal(UndoRefusalKind.FileIsInUse, "preference:DeployTokenExpiry")), false, Judged(false, name: null))));
    }

    [Theory]
    [InlineData("UndoNewCourse", "Plantoir did not undo New Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.")]
    [InlineData("UndoInstallExampleCourse", "Plantoir did not undo Install Example Course, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.")]
    [InlineData("UndoImportForReference", "Plantoir did not undo Import for Reference, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.")]
    [InlineData("UndoKeepACopyForReference", "Plantoir did not undo Keep a Copy for Reference, because Obsidian is still open. Close Obsidian, then choose Edit > Undo again.")]
    public void TheFourStepsThatWaitForObsidianSayTheirOwnName(string question, string sentence)
    {
        Assert.Equal(sentence, UndoObsidianHold.DidNotCloseText(Enum.Parse<UndoObsidianHold.Question>(question)));
    }
}
