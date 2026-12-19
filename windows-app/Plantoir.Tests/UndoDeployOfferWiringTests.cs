using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #949 E6 (the mac's u7-15 wiring): after Edit ▸ Undo the offer is shown in
/// the window Undo was chosen in, once; Deploy selects and presses there,
/// asking again whether its Deploy is greyed; Cancel changes nothing; a Redo,
/// two sections, a greyed Deploy and a window moved to another folder show
/// nothing; every case with a section out of step leaves one trail line; the
/// step's pages are read before the move.
/// </summary>
public sealed class UndoDeployOfferWiringTests : IDisposable
{
    private const string Folder = UndoDeployOfferTests.Folder;
    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-deploy-offer-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static UndoDeployDecision One(bool backward = true) => new("ICS3U", [1], backward);

    [Fact]
    public async Task OneAlertOnTheChosenWindowInTheContractsWords()
    {
        var chosen = new OfferingWindow(Folder) { Answer = DeployOfferAnswer.Cancel };
        var other = new OfferingWindow(Folder);
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(One(), Folder, chosen, lines.Add);
        Assert.Equal([UndoDeployOffer.Title(1) + " | " + UndoDeployOffer.Message(1) + " | Deploy | Cancel"], chosen.Asked);
        Assert.Empty(other.Asked);
        Assert.Empty(other.Pressed);
        Assert.Equal(0, other.GreyedAsked);
    }

    [Fact]
    public async Task DeploySelectsAndPressesThatSectionAndWritesTheAnswer()
    {
        var chosen = new OfferingWindow(Folder);
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(One(), Folder, chosen, lines.Add);
        Assert.Equal([1], chosen.Pressed);
        UndoTrailLine line = Assert.Single(lines);
        Assert.Equal(ActivityTrail.Event.UndoOfferedToDeploy, line.Event);
        Assert.Equal("ICS3U", line.Course);
        Assert.Equal(1, line.Section);
        Assert.EndsWith("the teacher chose Deploy", line.Words);
    }

    [Fact]
    public async Task CancelChangesNothingAndWritesTheAnswer()
    {
        var chosen = new OfferingWindow(Folder) { Answer = DeployOfferAnswer.Cancel };
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(One(), Folder, chosen, lines.Add);
        Assert.Empty(chosen.Pressed);
        Assert.EndsWith("the teacher chose Cancel", Assert.Single(lines).Words);
    }

    [Fact]
    public async Task ARedoWritesTheTrailLineOnly()
    {
        var chosen = new OfferingWindow(Folder);
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(One(backward: false), Folder, chosen, lines.Add);
        Assert.Empty(chosen.Asked);
        Assert.Empty(chosen.Pressed);
        Assert.Contains("after a redo; nothing was offered", Assert.Single(lines).Words);
    }

    [Fact]
    public async Task TwoSectionsWriteTheTrailLineOnly()
    {
        var chosen = new OfferingWindow(Folder);
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(new UndoDeployDecision("ICS3U", [1, 2], true), Folder, chosen, lines.Add);
        Assert.Empty(chosen.Asked);
        Assert.Equal("Sections 1 and 2 of ICS3U no longer match their websites after an undo; nothing was offered",
                     Assert.Single(lines).Words);
    }

    [Fact]
    public async Task AGreyedDeployWritesTheTrailLineOnly()
    {
        var chosen = new OfferingWindow(Folder);
        chosen.Greyed.Add(1);
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(One(), Folder, chosen, lines.Add);
        Assert.Empty(chosen.Asked);
        Assert.Empty(chosen.Pressed);
        Assert.Contains("its Deploy is greyed, so nothing was offered", Assert.Single(lines).Words);
    }

    [Fact]
    public async Task DeployIsAskedAgainWhenPressed()
    {
        var chosen = new OfferingWindow(Folder);
        await UndoDeployOffer.OfferInTheChosenWindow(One(), Folder, chosen, _ => { });
        Assert.Equal(2, chosen.GreyedAsked);
    }

    [Fact]
    public async Task AChosenWindowNowOnAnotherFolderIsLeftAlone()
    {
        var chosen = new OfferingWindow(@"C:\Elsewhere");
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(One(), Folder, chosen, lines.Add);
        Assert.Empty(chosen.Asked);
        Assert.Empty(chosen.Pressed);
        Assert.Empty(lines);
    }

    [Fact]
    public async Task NoSectionOutOfStepWritesNothing()
    {
        var chosen = new OfferingWindow(Folder);
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(new UndoDeployDecision("ICS3U", [], true), Folder, chosen, lines.Add);
        await UndoDeployOffer.OfferInTheChosenWindow(null, Folder, chosen, lines.Add);
        Assert.Empty(chosen.Asked);
        Assert.Empty(lines);
    }

    [Fact]
    public async Task TheStepsPagesAreReadBeforeTheMove()
    {
        var folder = new EditUndoFolder(_root, "Teaching");
        string page = folder.Make("addSection", "ICS3U", "Day 1");
        var menu = new EditUndoMenu(() => folder.Folder, _ => folder.List);
        await menu.Refresh();
        (UndoMenuItem undo, _) = menu.Shown(new UndoMenuFront(folder.Folder, "ICS3U"));
        EditUndoChoice choice = await menu.Choose(true, undo, null);
        Assert.True(choice.MovedTheStep);
        Assert.False(File.Exists(page));
        UndoDeployOffer.Before before = Assert.IsType<UndoDeployOffer.Before>(choice.ReadBeforeTheMove);
        Assert.Equal("# Day 1\n", before.PageTexts["courses/ICS3U/section1/Day 1.md"]);
    }

    [Fact]
    public void TheMainWindowOffersAfterShowingTheResult()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"));
        // #949 S7c1: the question about the new website and the offer are one
        // ordered call, so the result is shown before that call, and inside it
        // the question is asked before the offer is made.
        int shown = source.IndexOf("ShowTheResult(choice);", StringComparison.Ordinal);
        int askedThenOffered = source.IndexOf("UndoNewWebsiteAfterRollOver.AskThenOfferToDeploy(", StringComparison.Ordinal);
        Assert.True(shown > 0 && askedThenOffered > shown, "the offer comes after the result is shown");
        Assert.Contains("detail.PressDeploy()", source);
        string ordered = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Undo", "UndoNewWebsiteAfterRollOver.cs"));
        int start = ordered.IndexOf("internal static async Task AskThenOfferToDeploy(", StringComparison.Ordinal);
        Assert.True(start >= 0, "the ordered call is there");
        int asked = ordered.IndexOf("await AskAsync(question, asking, trail);", start, StringComparison.Ordinal);
        int offered = ordered.IndexOf("UndoDeployOffer.OfferInTheChosenWindow(", start, StringComparison.Ordinal);
        Assert.True(asked > start && offered > asked, "the question about the new website comes before the offer");
    }

    /// <summary>
    /// E6's review, MEDIUM 1: Deploy is the default button of the offer's own
    /// dialog, read inside AskToDeploy only (Obsidian's dialog has the same
    /// line). MUST FAIL with DefaultButton = ContentDialogButton.Close there.
    /// </summary>
    [Fact]
    public void TheOffersDefaultButtonIsDeploy()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = source.IndexOf("public async Task<DeployOfferAnswer> AskToDeploy(", StringComparison.Ordinal);
        Assert.True(start >= 0, "AskToDeploy is there");
        int end = source.IndexOf("SetAutomationId(dialog, \"undoDeployOffer\")", start, StringComparison.Ordinal);
        Assert.True(end > start, "the offer's dialog is made in AskToDeploy");
        string dialog = source.Substring(start, end - start);
        Assert.Contains("PrimaryButtonText = deployButton,", dialog);
        Assert.Contains("CloseButtonText = cancelButton,", dialog);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", dialog);
    }

    /// <summary>E6's review, MEDIUM 2: the window answers whether a dialog is up from DialogGate. MUST FAIL with ADialogIsOpen answering false.</summary>
    [Fact]
    public void TheWindowSaysWhetherADialogIsOpen()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"));
        Assert.Contains("public bool ADialogIsOpen => !window.IsClosed && DialogGate.IsOpen(window.Content?.XamlRoot);", source);
    }
}
