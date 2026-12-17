using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Scripting;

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
        string said = StartOfYearWording.FinishedText("Put into draft: “Unit 1, Day 2”.", "TST1O 2026-12-17 09.00.zip");

        Assert.Equal("Put into draft: “Unit 1, Day 2”.\n\nTo take this back, choose Edit > Undo. After that, the backup “TST1O 2026-12-17 09.00.zip” is the way back.", said);
        Assert.DoesNotContain(StartOfYearWording.UndoEndsWhenYouQuit, said);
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

    [Fact]
    public void WhatIsSaidHereAheadOfTheContractIsNotInItYet()
    {
        // Red the day the mac's half adds the key: turn the row into a contract check then.
        foreach (NamedGapLedger.Entry entry in NamedGapLedger.All)
        {
            if (entry.Area != NamedGapLedger.UndoWordingAheadOfTheContract) continue;
            Assert.False(UndoWording.ContainsKey(entry.Key),
                $"undo.wording now carries {entry.Key}: compare it with the contract and delete its ledger row.");
        }
        Assert.Contains(NamedGapLedger.All, entry => entry.Area == NamedGapLedger.UndoWordingAheadOfTheContract && entry.Key == "editUndoDiskFull");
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
        Assert.Equal(6, rows);
    }
}
