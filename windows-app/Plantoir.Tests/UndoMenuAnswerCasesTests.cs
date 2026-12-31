using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E1 (the mac's u7-13): <c>shared-rules.json</c> →
/// <c>undo.menuAnswerCases</c> (what Edit ▸ Undo and Edit ▸ Redo show for the
/// front window) and <c>undo.menuTitleCases</c> (each step's title, by action
/// key), replayed through the Windows answer; a step whose section something
/// else holds through the hold rule (#949 E2, <see cref="UndoHoldCasesTests"/>).
/// </summary>
public sealed class UndoMenuAnswerCasesTests
{
    private const string Folder = @"C:\Teacher\Working";

    private const string OtherFolder = @"C:\Teacher\Other";

    [Fact]
    public void EveryMenuTitleCaseIsTheWindowsTitle()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["menuTitleCases"]!.AsArray();
        Assert.True(cases.Count >= 50);
        foreach (JsonNode? row in cases)
        {
            string action = row!["action"]!.ToString();
            ClassNoun noun = ClassPageSchemes.NounReading(row["classNoun"]?.ToString());
            Assert.Equal(row["undo"]!.ToString(), UndoMenuTitles.Title(true, action, noun));
            Assert.Equal(row["redo"]!.ToString(), UndoMenuTitles.Title(false, action, noun));
        }
    }

    [Fact]
    public void EveryMenuAnswerCaseIsTheWindowsAnswer()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["menuAnswerCases"]!.AsArray();
        Assert.True(cases.Count >= 14);
        int replayed = 0;
        foreach (JsonNode? row in cases)
        {
            string name = row!["name"]!.ToString();
            if (NamedGapLedger.Holding(NamedGapLedger.UndoMenuAnswerCases, name) is not null) continue;
            bool backward = row["direction"]!.ToString() == "undo";
            UndoMenuJudged judged = Judged(backward, row["situation"]!.ToString(), row["action"]?.ToString() ?? "addSection");
            UndoMenuItem shown = judged.Shown(Front(row["front"]?.ToString() ?? "sameCourse"));
            Assert.True(row["title"]!.ToString() == shown.Title, name + ": " + shown.Title);
            Assert.True((bool)row["enabled"]! == shown.IsEnabled, name);
            replayed++;
        }
        Assert.Equal(cases.Count, replayed);
    }

    /// <summary>#1240: the contract names the Edit menu opening among the refresh points, as the window does it (<see cref="EditUndoLooksAgainTests.OpeningTheEditMenuHasTheListJudgedAgain"/>).</summary>
    [Fact]
    public void TheContractNamesTheEditMenuOpening()
    {
        string how = ContractLoader.LoadJson("shared-rules.json")["undo"]!["menuAnswerCasesHow"]!.ToString();
        Assert.Contains("; when the Edit menu opens)", how);
    }

    /// <summary>The judged answer each situation is, by the rules of <c>menuAnswerCasesHow</c> (the judging itself: <see cref="EditUndoMenuTests"/>).</summary>
    private static UndoMenuJudged Judged(bool backward, string situation, string action)
    {
        var step = new UndoStep
        {
            Seq = 7, Readable = true, ActionKey = action, Course = "TST1O", Section = 1,
            WorkingFolder = new UndoWorkingFolder("id", Folder),
        };
        return situation switch
        {
            "nothing" or "unreachable" or "notReadable" or "redoDropped" => UndoMenuJudged.GreyedPlain(backward),
            "pageChangedSince" or "redoChangedSince" => UndoMenuJudged.Titled(backward, step, isEnabled: false, ClassNoun.Class),
            // Judged ready, then held: this copy deploys the step's section (#949 E2).
            "heldElsewhere" => UndoMenuReading.WithHolds(UndoMenuJudged.Titled(backward, step, isEnabled: true, ClassNoun.Class, Folder),
                                                         new UndoHoldsInThisCopy([UndoStepLease.ForWork(Folder, "TST1O", 1)])),
            "ready" or "setting" or "redoReady" => UndoMenuJudged.Titled(backward, step, isEnabled: true, ClassNoun.Class),
            _ => throw new ArgumentException("a situation this replay does not know: " + situation),
        };
    }

    private static UndoMenuFront Front(string front) => front switch
    {
        "sameCourse" => new UndoMenuFront(Folder, "TST1O"),
        "otherCourse" => new UndoMenuFront(Folder, "ICS3U"),
        "otherWindow" => new UndoMenuFront(OtherFolder, "TST1O"),
        "noWindow" => new UndoMenuFront(null, null),
        _ => throw new ArgumentException("a front this replay does not know: " + front),
    };
}
