using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E3d: Round 33 number 3, Round 34 number 2 and Round 35 number 2 of
/// 2026-12-12-RULINGS-pm (2026-12-17), Windows' half. The words each ruling
/// adds are said letter for letter, the words it drops are not, and the
/// ledger names what the mac's half will add to the contract.
/// </summary>
public sealed class TheWordsDroppedOn1217Tests
{
    // MARK: - Stored properties

    private static readonly JsonObject UndoWording = ContractLoader.LoadJson("shared-rules.json")!["undo"]!["wording"]!.AsObject();

    // MARK: - Functions

    [Fact]
    public void GetReadysFinishedTextPointsAtEditUndoAndNothingElse()
    {
        string said = StartOfYearWording.FinishedText("Hidden: “Unit 1, Day 2”.", "TST1O_backup_2026-12-17_090000.zip");
        string when = Plantoir.Core.SharedMedia.SharedMediaWording.ShownInBackups("TST1O_backup_2026-12-17_090000.zip").When;

        Assert.Equal($"Hidden: “Unit 1, Day 2”.\n\nTo take this back, choose Edit > Undo. After that, the backup of TST1O made {when} is the way back.", said);
        Assert.DoesNotContain("Quitting ends it.", said);
    }

    [Fact]
    public void TheLaterClassesNoteIsItsFirstSentenceAlone()
    {
        Assert.Equal("A class left ticked is not asked about again unless its date changes.", AssistWording.LaterClassesKeptNote);
        Assert.Equal("A meeting left ticked is not asked about again unless its date changes.", AssistWording.LaterClassesKeptNoteForAMeeting);
    }

    [Fact]
    public void TheReportSaysItHoldsTheComputersRecordOfTheCrash()
    {
        foreach (ProblemReportBuilder.AssistantPrompts prompts in new[] { ProblemReportBuilder.AssistantPrompts.Included, ProblemReportBuilder.AssistantPrompts.Excluded })
        {
            string about = ProblemReportBuilder.About(3, prompts, new DateTime(2026, 12, 17, 9, 0, 0));
            string inThisReport = about.Substring(about.IndexOf("IN THIS REPORT", StringComparison.Ordinal));
            inThisReport = inThisReport.Substring(0, inThisReport.IndexOf("NOT IN THIS REPORT", StringComparison.Ordinal));
            Assert.Contains("  · The computer's own record of the crash, if there was one, with your account name taken out.\n", inThisReport);
        }
    }

    [Theory]
    [InlineData("editUndoCouldNotBeChanged", EditUndoWording.UndoCouldNotBeChanged)]
    [InlineData("editRedoCouldNotBeChanged", EditUndoWording.RedoCouldNotBeChanged)]
    [InlineData("editUndoDiskFull", EditUndoWording.UndoDiskFull)]
    [InlineData("editRedoDiskFull", EditUndoWording.RedoDiskFull)]
    public void WhatWasSaidHereAheadOfTheContractIsTheContracts(string key, string here)
    {
        // The mac's half (#899 Mac A) added the keys: compared letter for letter.
        Assert.Equal(UndoWording[key]!.GetValue<string>(), here);
    }

    [Theory]
    [InlineData("undoNewCourseObsidianDidNotClose", "UndoNewCourse")]
    [InlineData("undoInstallExampleCourseObsidianDidNotClose", "UndoInstallExampleCourse")]
    [InlineData("undoImportForReferenceObsidianDidNotClose", "UndoImportForReference")]
    [InlineData("undoKeepACopyForReferenceObsidianDidNotClose", "UndoKeepACopyForReference")]
    [InlineData("undoRestoreFromArchiveObsidianDidNotClose", "UndoRestoreFromArchive")]
    [InlineData("undoRestoreFromBackupObsidianDidNotClose", "UndoRestoreFromBackup")]
    public void TheObsidianSentencesOfAFolderTakenAwayAreTheContracts(string key, string question)
    {
        Assert.Equal(UndoWording[key]!.GetValue<string>(), UndoObsidianHold.DidNotCloseText(Enum.Parse<UndoObsidianHold.Question>(question)));
    }

    [Fact]
    public void TheDiskIsWindowsOwnWordsInTheContract()
    {
        // Round 33 number 1: "your PC's disk" here, "this Mac's disk" on the mac.
        JsonObject disk = UndoWording["diskFullDisk"]!.AsObject();
        Assert.Equal("{disk}", disk["placeholder"]!.GetValue<string>());
        Assert.Equal(disk["windows"]!.GetValue<string>(), EditUndoWording.DiskFullDisk);
    }

    [Fact]
    public void NothingIsHeldAheadOfTheUndoWordingAnyMore()
    {
        Assert.DoesNotContain(NamedGapLedger.All, entry => entry.Area == NamedGapLedger.UndoWordingAheadOfTheContract);
    }

    [Fact]
    public void WhatIsInTheContractAndNotSaidHereIsStillInIt()
    {
        JsonObject assist = ContractLoader.LoadJson("assist-wording.json")!["wording"]!.AsObject();
        JsonObject startOfYear = ContractLoader.LoadJson("shared-rules.json")!["startOfYear"]!["wording"]!.AsObject();
        int rows = 0;
        foreach (NamedGapLedger.Entry entry in NamedGapLedger.All)
        {
            if (entry.Area == NamedGapLedger.AssistWordingNotSaidHere)
                Assert.True(assist.ContainsKey(entry.Key), $"assist-wording.json no longer carries {entry.Key}: delete its ledger row and its constant.");
            else if (entry.Area == NamedGapLedger.StartOfYearWordingNotSaidHere)
                Assert.True(startOfYear.ContainsKey(entry.Key), $"startOfYear.wording no longer carries {entry.Key}: delete its ledger row.");
            else continue;
            rows++;
        }
        // Make Room's four went with the mac's half of Round 34 number 2 (#899 Mac A).
        Assert.Equal(0, rows);
    }
}
