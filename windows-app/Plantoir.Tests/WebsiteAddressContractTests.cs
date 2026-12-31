using System.Text.Json.Nodes;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1019: the address a section's Netlify website is given, and the words of
/// the dialogs that ask for it (<c>contracts/shared-rules.json</c> →
/// <c>websiteAddress</c>). The scripts run the same cases against
/// <c>deploy.py</c> (<c>scripts/test_website_address.py</c>).
/// </summary>
public sealed class WebsiteAddressContractTests
{
    // MARK: - Stored properties

    private static readonly JsonNode Rules = ContractLoader.LoadJson("shared-rules.json")["websiteAddress"]!;

    // MARK: - Functions

    private static string Word(string key) => Rules["words"]![key]!.ToString();

    private static string Filled(string key, string course = "", string section = "", string address = "") =>
        Word(key).Replace("{course}", course).Replace("{section}", section).Replace("{address}", address);

    private static JsonNode Sheet(string moment)
    {
        foreach (JsonNode? sheet in Rules["sheets"]!.AsArray())
        {
            if (sheet!["moment"]!.ToString() == moment) return sheet;
        }
        throw new InvalidOperationException($"the contract has no sheet {moment}");
    }

    private static List<string> TakenStepsOfTheContract()
    {
        var steps = new List<string>();
        foreach (JsonNode? step in Rules["words"]!["takenSteps"]!.AsArray()) steps.Add(step!.ToString());
        return steps;
    }

    private static string View(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    [Fact]
    public void EveryWordIsTheContracts()
    {
        var here = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["chooseTitle"] = WebsiteAddress.ChooseTitle("2"),
            ["chooseExplanation"] = WebsiteAddress.ChooseExplanation("ICS3U", "2"),
            ["chooseNewTitle"] = WebsiteAddress.ChooseNewTitle("2"),
            ["takenTitle"] = WebsiteAddress.TakenTitle,
            ["takenExplanation"] = WebsiteAddress.TakenExplanation("ics3u-s2"),
            ["lastNameOnlyTitle"] = WebsiteAddress.LastNameOnlyTitle,
            ["lastNameOnlyExplanation"] = WebsiteAddress.LastNameOnlyExplanation,
            ["lastNameLabel"] = WebsiteAddress.LastNameLabel,
            ["lastNameNote"] = WebsiteAddress.LastNameNote,
            ["addressLabel"] = WebsiteAddress.AddressLabel,
            ["addressSuffix"] = WebsiteAddress.AddressSuffix,
            ["addressNote"] = WebsiteAddress.AddressNote("ics3u-s2"),
            ["addressCannotBeUsed"] = WebsiteAddress.AddressCannotBeUsed,
            ["cancelButton"] = WebsiteAddress.CancelButton,
            ["deployButton"] = WebsiteAddress.DeployButton,
            ["stopButton"] = WebsiteAddress.StopButton,
            ["useButton"] = WebsiteAddress.UseButton,
        };
        foreach (KeyValuePair<string, JsonNode?> word in Rules["words"]!.AsObject())
        {
            if (word.Key == "takenSteps") continue;
            Assert.True(here.ContainsKey(word.Key), $"{word.Key} is not said here");
            Assert.Equal(Filled(word.Key, course: "ICS3U", section: "2", address: "ics3u-s2"), here[word.Key]);
        }
        Assert.Equal(TakenStepsOfTheContract(), WebsiteAddress.TakenSteps);
    }

    [Fact]
    public void EverySuggestedCaseIsMet()
    {
        JsonArray cases = Rules["suggestedCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? row in cases)
        {
            string made = WebsiteAddress.Suggested(row!["course"]!.ToString(), row["section"]!.ToString(),
                                                   (int)row["year"]!, row["lastName"]!.ToString());
            Assert.Equal(row["expect"]!.ToString(), made);
        }
    }

    [Fact]
    public void EveryTypedCaseIsMet()
    {
        JsonArray cases = Rules["typedCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? row in cases)
        {
            string typed = row!["typed"]!.ToString();
            string held = WebsiteAddress.Held(typed);
            Assert.Equal(row["holds"]!.ToString(), held);
            string state = WebsiteAddress.StateOf(held) switch
            {
                WebsiteAddress.State.CanBeUsed => "canBeUsed",
                WebsiteAddress.State.Unfinished => "unfinished",
                _ => "cannotBeUsed",
            };
            Assert.True(row["state"]!.ToString() == state, $"\"{typed}\" is {state}");

            string under = row["under"]!.ToString();
            string? expectedNote = under == "addressNote" ? Filled("addressNote", address: held) : null;
            string? expectedProblem = under == "addressCannotBeUsed" ? Word("addressCannotBeUsed") : null;
            Assert.Equal(expectedNote, WebsiteAddress.NoteUnder(held));
            Assert.Equal(expectedProblem, WebsiteAddress.ProblemUnder(held));
        }
    }

    [Theory]
    [InlineData("Quillfeather", true)]
    [InlineData("Côté", true)]
    [InlineData("", false)]
    [InlineData(" - ", false)]
    [InlineData("42", false)]
    public void ALastNameNeedsALetterLeftOfIt(string typed, bool canBeUsed) =>
        Assert.Equal(canBeUsed, WebsiteAddress.LastNameCanBeUsed(typed));

    /// <summary>Ruling 340, 2a: the comma, in both sentences of the dialog.</summary>
    [Fact]
    public void TheSentenceUnderTheBoxIsTheThirdSuggestion()
    {
        Assert.Equal("Use only lowercase letters, numbers, and hyphens.", WebsiteAddress.AddressCannotBeUsed);
        Assert.Equal(WebsiteAddress.AddressCannotBeUsed, Rules["words"]!["takenSteps"]![2]!.ToString());
    }

    [Fact]
    public void TheDeletedWebsitesDialogIsTheContracts()
    {
        JsonNode sheet = Sheet("websiteDeleted");
        ScriptQuestion asked = ScriptQuestion.Parse("PLANTOIR_QUESTION: siteName {\"suggested\": \"ics3u-s2-2026-quillfeather\"}")!;
        WebsiteAddressQuestion dialog = WebsiteAddressQuestion.For(asked, "ICS3U", "2")!;
        Assert.Equal(Filled(sheet["title"]!.ToString(), section: "2"), dialog.Title);
        Assert.Equal(Filled(sheet["explanation"]!.ToString(), course: "ICS3U", section: "2"), dialog.Explanation);
        Assert.Empty(dialog.Steps);
        Assert.Equal("ics3u-s2-2026-quillfeather", dialog.Holds);
        Assert.Equal(WebsiteAddress.StopButton, Word(sheet["cancelButton"]!.ToString()));
        Assert.Equal(WebsiteAddress.UseButton, Word(sheet["defaultButton"]!.ToString()));
    }

    [Fact]
    public void TheTakenDialogIsTheContractsAndOffersItsThreeSuggestions()
    {
        JsonNode sheet = Sheet("addressTaken");
        ScriptQuestion asked = ScriptQuestion.Parse("PLANTOIR_QUESTION: siteNameConflict {\"taken\": \"ics3u-s2\", \"suggested\": \"ics3u-s2-01\"}")!;
        WebsiteAddressQuestion dialog = WebsiteAddressQuestion.For(asked, "ICS3U", "2")!;
        Assert.Equal(Filled(sheet["title"]!.ToString()), dialog.Title);
        Assert.Equal(Filled(sheet["explanation"]!.ToString(), address: "ics3u-s2"), dialog.Explanation);
        Assert.Equal("takenSteps", sheet["steps"]!.ToString());
        Assert.Equal(TakenStepsOfTheContract(), dialog.Steps);
        Assert.Equal("ics3u-s2-01", dialog.Holds);
        Assert.Equal(WebsiteAddress.StopButton, Word(sheet["cancelButton"]!.ToString()));
        Assert.Equal(WebsiteAddress.UseButton, Word(sheet["defaultButton"]!.ToString()));
    }

    /// <summary>The dialog as it is drawn, read from the source: the app cannot be loaded here.</summary>
    [Fact]
    public void TheDialogAndItsFieldFollowTheRules()
    {
        string dialog = View("WebsiteAddressDialog.cs");
        Assert.Contains("if (question.Steps.Count > 0) content.Children.Add(CredentialRequestPanel.Steps(question.Steps));", dialog);
        Assert.Contains("PrimaryButtonText = WebsiteAddress.UseButton,", dialog);
        Assert.Contains("CloseButtonText = WebsiteAddress.StopButton,", dialog);
        Assert.Contains("DialogButtons.EnablePrimary(dialog, field.CanBeUsed);", dialog);
        Assert.Contains("field.AddressChanged += WaitForAnAddress;", dialog);

        string field = View("WebsiteAddressField.cs");
        Assert.Contains("WebsiteAddress.StateOf(Address) == WebsiteAddress.State.CanBeUsed", field);
        Assert.Contains("_box.TextChanging += (_, _) => SettleTheText();", field);
        Assert.Contains("AutomationProperties.SetName(_box, WebsiteAddress.AddressLabel);", field);
        Assert.Contains("_entry.Show(problem);", field);
    }
}
