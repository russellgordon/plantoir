using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// A window as the offer to deploy sees it (#949 E6): its folder, whether a
/// section's Deploy is greyed now, the question, and the press.
/// </summary>
internal sealed class OfferingWindow(string? folder) : IWindowOfferingToDeploy
{
    internal List<string> Asked { get; } = [];
    internal List<int> Pressed { get; } = [];
    internal DeployOfferAnswer Answer { get; set; } = DeployOfferAnswer.Deploy;
    internal bool DialogOpen { get; set; }
    internal bool PressGreyedByThen { get; set; }
    internal HashSet<int> Greyed { get; } = [];
    internal int GreyedAsked { get; private set; }

    public string? Folder => folder;

    public bool DeployIsGreyed(string courseCode, int section)
    {
        GreyedAsked++;
        return Greyed.Contains(section);
    }

    public bool ADialogIsOpen => DialogOpen;

    public Task<DeployOfferAnswer> AskToDeploy(string title, string message, string deployButton, string cancelButton)
    {
        Asked.Add(title + " | " + message + " | " + deployButton + " | " + cancelButton);
        return Task.FromResult(Answer);
    }

    public bool SelectAndPressDeploy(string courseCode, int section)
    {
        if (PressGreyedByThen) return false;
        Pressed.Add(section);
        return true;
    }
}

/// <summary>
/// #949 E6 (the mac's U6a): the nine undo.deployOfferCases replayed, the
/// decision per section and the one alert, and the words letter for letter.
/// </summary>
public sealed class UndoDeployOfferTests
{
    internal const string Folder = @"C:\Teaching";
    private const string Visible = "---\ntitle: Day 1\n---\n# Day 1\n";
    private const string Hidden = "---\ntitle: Day 1\npublish: false\n---\n# Day 1\n";

    private static JsonObject Words() =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["deployOffer"]!.AsObject();

    private static JsonArray Cases() =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["deployOfferCases"]!.AsArray();

    private static List<int> Ints(JsonNode? node) =>
        node is JsonArray array ? array.Select(item => item!.GetValue<int>()).ToList() : new List<int>();

    [Fact]
    public void TheWordsAreTheContractsLetterForLetter()
    {
        JsonObject words = Words();
        Assert.Equal(words["title"]!.GetValue<string>().Replace("{number}", "3"), UndoDeployOffer.Title(3));
        Assert.Equal(words["message"]!.GetValue<string>().Replace("{number}", "3"), UndoDeployOffer.Message(3));
        Assert.Equal(words["deployButton"]!.GetValue<string>(), UndoDeployOffer.DeployButton);
        Assert.Equal(words["cancelButton"]!.GetValue<string>(), UndoDeployOffer.CancelButton);
    }

    [Fact]
    public async Task EveryDeployOfferCaseIsReplayed()
    {
        JsonArray cases = Cases();
        Assert.True(cases.Count >= 9);
        foreach (JsonNode? node in cases)
        {
            JsonNode c = node!;
            string name = c["name"]!.GetValue<string>();
            bool changesMore = c["changesMoreThanVisibility"]?.GetValue<bool>() == true;
            var pages = new List<UndoDeployOffer.PageText>();
            foreach (JsonNode? page in c["pages"]!.AsArray())
            {
                string after = page!["visibleAfter"]!.GetValue<bool>() ? Visible : Hidden;
                if (changesMore) after += "More.\n";
                pages.Add(new UndoDeployOffer.PageText(page["path"]!.GetValue<string>(),
                    page["visibleBefore"]!.GetValue<bool>() ? Visible : Hidden, after));
            }
            var sections = new List<UndoDeployOffer.SectionRecord>();
            foreach (JsonNode? section in c["sections"]!.AsArray())
            {
                List<UndoWebsiteFragment>? record = section!["record"]!.AsArray().Select(file => new UndoWebsiteFragment(
                    file!["name"]!.GetValue<string>(),
                    file["places"] is JsonArray places ? places.Select(p => p!.GetValue<string>()).ToList() : null)).ToList();
                if (section["recordListed"]?.GetValue<bool>() == false) record = null;
                sections.Add(new UndoDeployOffer.SectionRecord(section["section"]!.GetValue<int>(), record,
                    section["destinations"]!.AsArray().Select(d => d!.GetValue<string>()).ToList(), Array.Empty<string>()));
            }
            var op = changesMore
                ? new UndoOp { Kind = "replaceText", Readable = true, Path = pages[0].Path }
                : new UndoOp { Kind = "editLine", Readable = true, Path = pages[0].Path, Key = "publish" };
            string actionKey = c["actionKey"]?.GetValue<string>() ?? "publishPage";

            IReadOnlyList<int> offers = UndoDeployOffer.Decide(actionKey, [op], pages, sections);
            List<int> expected = Ints(c["offers"]);
            Assert.True(expected.SequenceEqual(offers), name + ": offers " + string.Join(",", offers));

            bool backward = c["direction"]!.GetValue<string>() == "undo";
            var window = new OfferingWindow(Folder) { Answer = c["chooses"]?.GetValue<string>() == "cancel" ? DeployOfferAnswer.Cancel : DeployOfferAnswer.Deploy };
            var lines = new List<UndoTrailLine>();
            await UndoDeployOffer.OfferInTheChosenWindow(new UndoDeployDecision("ICS3U", offers, backward), Folder, window, lines.Add);
            bool alert = c["alert"]?.GetValue<bool>() ?? expected.Count == 1;
            Assert.True(alert == (window.Asked.Count == 1), name + ": alert");
            Assert.True(window.Asked.Count <= 1, name);
            if (c["deploys"] is JsonArray deploys)
            {
                Assert.True(Ints(deploys).SequenceEqual(window.Pressed), name + ": deploys");
            }
            if (expected.Count == 0) Assert.Empty(lines);
            else Assert.Single(lines);
        }
    }

    /// <summary>
    /// E6's review, MEDIUM 2: another dialog up in the chosen window: no
    /// dialog, nothing pressed, one line saying why. MUST FAIL with the
    /// ADialogIsOpen check taken out.
    /// </summary>
    [Fact]
    public async Task AnotherDialogOpenOffersNothingAndSaysSo()
    {
        var window = new OfferingWindow(Folder) { DialogOpen = true };
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(new UndoDeployDecision("ICS3U", [1], true), Folder, window, lines.Add);
        Assert.Empty(window.Asked);
        Assert.Empty(window.Pressed);
        UndoTrailLine line = Assert.Single(lines);
        Assert.EndsWith("another dialog was open, so nothing was offered", line.Words);
    }

    /// <summary>
    /// E6's review, MEDIUM 2: a dialog that could not be shown is never
    /// written as "the teacher chose Cancel". MUST FAIL with NotShown read as Cancel.
    /// </summary>
    [Fact]
    public async Task ADialogNotShownIsNeverACancel()
    {
        var window = new OfferingWindow(Folder) { Answer = DeployOfferAnswer.NotShown };
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(new UndoDeployDecision("ICS3U", [1], true), Folder, window, lines.Add);
        Assert.Empty(window.Pressed);
        UndoTrailLine line = Assert.Single(lines);
        Assert.DoesNotContain("the teacher chose", line.Words);
        Assert.EndsWith("the dialog could not be shown, so nothing was chosen", line.Words);
    }

    /// <summary>E6's review, LOW 1: Deploy chosen but greyed by the press: the line says nothing was pressed.</summary>
    [Fact]
    public async Task DeployChosenButGreyedByThenSaysNothingWasPressed()
    {
        var window = new OfferingWindow(Folder) { PressGreyedByThen = true };
        var lines = new List<UndoTrailLine>();
        await UndoDeployOffer.OfferInTheChosenWindow(new UndoDeployDecision("ICS3U", [1], true), Folder, window, lines.Add);
        UndoTrailLine line = Assert.Single(lines);
        Assert.EndsWith("the teacher chose Deploy, but its Deploy was greyed by then, so nothing was pressed", line.Words);
    }

    [Fact]
    public void APageOfTheCourseOutsideASectionFolderIsOnEverySectionsWebsite()
    {
        Assert.True(UndoDeployOffer.IsOnTheWebsite(2, "shared/Day 1"));
        Assert.True(UndoDeployOffer.IsOnTheWebsite(2, "Day 1"));
        Assert.True(UndoDeployOffer.IsOnTheWebsite(1, "section1/Day 1"));
        Assert.False(UndoDeployOffer.IsOnTheWebsite(2, "section1/Day 1"));
        Assert.False(UndoDeployOffer.IsOnTheWebsite(1, "Section2/Day 1"));
        Assert.True(UndoDeployOffer.IsOnTheWebsite(1, "section01/Day 1"));
    }

    [Fact]
    public void OnlyAVisibilityKeyOrARecomputeLeavesWhatAPageSaysAlone()
    {
        Assert.False(UndoDeployOffer.ChangesMoreThanVisibility([
            new UndoOp { Kind = "editLine", Readable = true, Key = "publish" },
            new UndoOp { Kind = "editLine", Readable = true, Key = "publishForSection2" },
            new UndoOp { Kind = "editLine", Readable = true, Key = "draftSection1" },
            new UndoOp { Kind = "recompute", Readable = true },
        ]));
        Assert.True(UndoDeployOffer.ChangesMoreThanVisibility([new UndoOp { Kind = "editLine", Readable = true, Key = "title" }]));
        Assert.True(UndoDeployOffer.ChangesMoreThanVisibility([new UndoOp { Kind = "editLine", Readable = true, Key = "publishedOn" }]));
        Assert.True(UndoDeployOffer.ChangesMoreThanVisibility([new UndoOp { Kind = "writeFile", Readable = true, Path = "courses/ICS3U/section1/Day 1.md" }]));
    }
}
