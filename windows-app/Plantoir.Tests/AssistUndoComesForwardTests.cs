using Plantoir.Core.Assist;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 sweep 37 (MUST FIX) and E3d: "undo that" from the assistant window
/// brings a hidden main window forward before the offer to deploy and the
/// Obsidian question, replies without waiting for the offer, and a refusal
/// is answered with its whole sentence, never a blank line.
/// </summary>
public sealed class AssistUndoComesForwardTests
{
    // MARK: - Stored properties

    private static readonly string EditMenu = File.ReadAllText(
        Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs")).Replace("\r\n", "\n", StringComparison.Ordinal);

    // MARK: - Functions

    /// <summary>The text of a member, from its signature to the next member's summary.</summary>
    private static string Body(string signature)
    {
        int start = EditMenu.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " not found");
        int end = EditMenu.IndexOf("/// <summary>", start, StringComparison.Ordinal);
        return end < 0 ? EditMenu.Substring(start) : EditMenu.Substring(start, end - start);
    }

    [Fact]
    public void BothQuestionsBringAHiddenWindowForwardBeforeTheyAreShown()
    {
        foreach (string signature in new[] { "public async Task<DeployOfferAnswer> AskToDeploy(", "private async Task<bool> AskToCloseObsidian(" })
        {
            string body = Body(signature);
            int forward = body.IndexOf("ComeForwardIfHidden()", StringComparison.Ordinal);
            int shown = body.IndexOf("ShowAsync()", StringComparison.Ordinal);
            Assert.True(forward >= 0 && forward < shown, signature + " shows its dialog without bringing the window forward first");
        }
    }

    [Fact]
    public void TheReplyIsGivenWithoutWaitingForTheOffer()
    {
        string body = Body("internal async Task<AssistEditUndoAnswer> UndoFromTheAssistantWindow(");
        Assert.DoesNotContain("await UndoDeployOffer.OfferInTheChosenWindow", body);
        Assert.Contains("_ = OfferWithoutWaiting(", body);
    }

    [Fact]
    public void ARefusalIsAnsweredWithItsWholeSentence()
    {
        var judged = new UndoMenuJudged { Backward = true, IsEnabled = true, Name = "Publish Pages", Seq = 7, Course = "TST1O", Section = 1 };
        var inUse = new UndoOutcome(UndoOutcomeKind.Refused, 7, new UndoRefusal(UndoRefusalKind.FileIsInUse, "courses/TST1O/section1/Unit 1, Day 1.md"));
        var choice = new EditMenuChoice(false, false, "C:/folder", "TST1O", 1) { Said = EditUndoWording.WhatToSay(inUse, true, judged) };

        Assert.Equal("Plantoir could not undo Publish Pages, because “Unit 1, Day 1” could not be changed. Wait a moment, then choose Edit > Undo again.",
                     AssistEditUndoReply.For(choice, true));
    }
}
