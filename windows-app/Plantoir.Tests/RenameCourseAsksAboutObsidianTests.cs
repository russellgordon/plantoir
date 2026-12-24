using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #1166, ruling 211.16 (<c>course-management.json</c> →
/// <c>renamingWhileOpenInObsidian</c>): Rename Course asks to close Obsidian
/// only when the course is open there, in the mac's words, and opens the
/// vaults again. No real Obsidian is looked for, quit or started.
/// </summary>
public sealed class RenameCourseAsksAboutObsidianTests
{
    // ---- Stored properties -----------------------------------------------------------

    private const string Course = @"C:\w\courses\ICS3U";
    private const string Renamed = @"C:\w\courses\ICS4U";
    private const string Other = @"C:\w\courses\SNC2D";

    private readonly List<string> _calls = [];
    private bool _stillRunning;
    private bool _stillHere = true;

    // ---- Computed properties ---------------------------------------------------------

    private static JsonNode Rule => ContractLoader.LoadJson("course-management.json")["renamingWhileOpenInObsidian"]!;

    // ---- Functions -------------------------------------------------------------------

    private static string Word(string key) => Rule["wording"]![key]!.GetValue<string>();

    private Task<RenameCourseObsidianQuestion.Ended> Ask(bool sayYes, Func<Task<bool>> rename) =>
        RenameCourseObsidianQuestion.AskThenRenameAsync(Course, Renamed, [Course, Other],
            ask: () => { _calls.Add("asked"); return Task.FromResult(sayYes); },
            quit: () => { _calls.Add("quit"); return Task.CompletedTask; },
            stillRunning: () => _stillRunning,
            register: to => _calls.Add("register " + to),
            reopen: vaults => { _calls.Add("reopen " + string.Join(" | ", vaults)); return Task.CompletedTask; },
            stillHere: () => _stillHere,
            rename: rename);

    private Task<bool> Renames(bool worked)
    {
        _calls.Add("rename");
        return Task.FromResult(worked);
    }

    [Fact]
    public void EveryCaseAsksWhenTheContractSays()
    {
        JsonArray cases = Rule["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? entry in cases)
        {
            var vaults = new JsonObject();
            foreach (JsonNode? vault in entry!["openVaults"]!.AsArray())
                vaults["vault" + vaults.Count] = new JsonObject { ["path"] = vault!.GetValue<string>(), ["open"] = true };
            string registry = new JsonObject { ["vaults"] = vaults }.ToJsonString();
            List<string> open = ObsidianFigureAddOnsOffer.VaultsOpen(entry["obsidianRunning"]!.GetValue<bool>(), registry);
            Assert.True(entry["asks"]!.GetValue<bool>() == RenameCourseObsidianQuestion.Asks(entry["course"]!.GetValue<string>(), open),
                        entry["name"]!.GetValue<string>());
        }
    }

    [Fact]
    public void TheWordsAreTheContracts()
    {
        Assert.Equal(Word("title").Replace("{course}", "ICS3U"), RenameCourseObsidianQuestion.TitleText("ICS3U"));
        Assert.Equal(Word("message"), RenameCourseObsidianQuestion.QuestionText(1));
        Assert.Equal(Word("messageForSeveralVaults"), RenameCourseObsidianQuestion.QuestionText(2));
        Assert.Equal(Word("goAhead"), RenameCourseObsidianQuestion.ButtonText);
    }

    [Fact]
    public async Task YesClosesObsidianRenamesAndOpensEveryVaultAgain()
    {
        Assert.Equal(RenameCourseObsidianQuestion.Ended.WentOn, await Ask(sayYes: true, () => Renames(true)));
        Assert.Equal(new[] { "asked", "quit", "rename", "register " + Renamed, "reopen " + Other + " | " + Renamed }, _calls);
    }

    [Fact]
    public async Task CancelClosesNothingAndRenamesNothing()
    {
        Assert.Equal(RenameCourseObsidianQuestion.Ended.Cancelled, await Ask(sayYes: false, () => Renames(true)));
        Assert.Equal(new[] { "asked" }, _calls);
    }

    [Fact]
    public async Task AnObsidianThatDidNotCloseIsNeverRenamedUnder()
    {
        _stillRunning = true;
        Assert.Equal(RenameCourseObsidianQuestion.Ended.ObsidianDidNotClose, await Ask(sayYes: true, () => Renames(true)));
        Assert.Equal(new[] { "asked", "quit" }, _calls);
    }

    [Fact]
    public async Task AnotherFolderChosenUnderTheQuestionClosesNothing()
    {
        _stillHere = false;
        Assert.Equal(RenameCourseObsidianQuestion.Ended.FolderChanged, await Ask(sayYes: true, () => Renames(true)));
        Assert.Equal(new[] { "asked" }, _calls);
    }

    [Fact]
    public async Task ARenameThatDidNothingOrFailedOpensTheVaultsWhereTheyWere()
    {
        string whereTheyWere = "reopen " + Course + " | " + Other;
        await Ask(sayYes: true, () => Renames(false));
        Assert.Equal(new[] { "asked", "quit", "rename", whereTheyWere }, _calls);

        _calls.Clear();
        await Assert.ThrowsAsync<IOException>(() => Ask(sayYes: true, () => throw new IOException("in use")));
        Assert.Equal(new[] { "asked", "quit", whereTheyWere }, _calls);
    }

    /// <summary>The sidebar asks by the open vaults, never by Obsidian running alone, and leaves a running Obsidian's list alone.</summary>
    [Fact]
    public void TheSidebarAsksOnlyWhenTheCourseIsOpenThere()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "SidebarPane.xaml.cs"));
        string body = source[source.IndexOf("public async Task OpenRenameCourseDialog(", StringComparison.Ordinal)..];
        Assert.DoesNotContain("if (FolderActions.ObsidianIsRunning)", body);
        int asks = body.IndexOf("RenameCourseObsidianQuestion.Asks(course.DirectoryPath, openVaults)", StringComparison.Ordinal);
        int dialog = body.IndexOf("RenameCourseObsidianQuestion.TitleText(", StringComparison.Ordinal);
        Assert.True(asks > 0 && asks < dialog);
        Assert.Contains("await RenameNow() && FolderActions.ObsidianIsInstalled && !FolderActions.ObsidianIsRunning", body);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary", body[dialog..]);
    }
}
