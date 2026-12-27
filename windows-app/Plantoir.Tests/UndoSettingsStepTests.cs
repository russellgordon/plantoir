using System.Text.Json.Nodes;
using Newtonsoft.Json.Linq;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #899 Win-32 (the mac's U4d-7b, <c>UndoSettingsStepTests</c>, the Account ID
/// cases excepted, which are Win-33's): each change of one of the six choices
/// File ▸ Settings shows is ONE step, action <c>changeSetting</c>, made by the
/// sheet, of one <c>external</c> op <c>preference:&lt;member&gt;</c>, its before
/// and after as stored. The step joins the working folder of the frontmost
/// main window (Round 24); with no folder window open it is a step with no
/// working folder (Win-31). A choice set to what the store holds makes no
/// step. After an Undo or a Redo writes one of these members, the settings
/// object shows it and makes no new step.
///
/// <para>Every test uses a settings file of its own (never the app's) and the
/// scribe's list.</para>
/// </summary>
public sealed class UndoSettingsStepTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private readonly UndoScribe _scribe = new();
    private readonly string _storeFolder = RunOwnedTempFolders.Create("plantoir-undo-settings-");
    private readonly AppSettings _settings = new();

    // ---- Computed properties -------------------------------------------------------

    private string StoreFile => Path.Combine(_storeFolder, "settings.json");

    private UndoAppSettingsPlaces Places => new(StoreFile, () => _settings);

    // ---- Initializer ---------------------------------------------------------------

    public UndoSettingsStepTests()
    {
        _settings.Save(StoreFile);
        _settings.StepList = new UndoForThisProcess(_scribe.JournalFolder, trail: null);
        _settings.StepDoor = () => _scribe.Door(places: Places);
    }

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        _scribe.Dispose();
        try { Directory.Delete(_storeFolder, recursive: true); } catch { }
    }

    /// <summary>Every begin line the list holds, oldest first.</summary>
    private List<JsonObject> Steps()
    {
        var steps = new List<JsonObject>();
        var segments = new List<string>(Directory.EnumerateFiles(_scribe.JournalFolder, "journal-*.jsonl"));
        segments.Sort(StringComparer.Ordinal);
        foreach (string segment in segments)
        {
            foreach (string line in File.ReadAllLines(segment))
            {
                if (JsonNode.Parse(line) is JsonObject read && (string?)read["event"] == "begin") steps.Add(read["step"]!.AsObject());
            }
        }
        return steps;
    }

    /// <summary>The member as the store's file holds it, spelled as JSON.</summary>
    private string? StoredSpelling(string member)
    {
        JToken? token = JObject.Parse(File.ReadAllText(StoreFile))[member];
        return token?.ToString(Newtonsoft.Json.Formatting.None);
    }

    /// <summary>The newest step is one Settings change of <paramref name="member"/>, from <paramref name="before"/> to <paramref name="after"/> as spelled in JSON.</summary>
    private JsonObject AssertTheNewestStep(string member, string before, string after)
    {
        List<JsonObject> steps = Steps();
        Assert.NotEmpty(steps);
        JsonObject step = steps[^1];
        Assert.Equal(AppSettings.ChangeSettingActionKey, (string?)step["action"]?["key"]);
        Assert.Equal("sheet", (string?)step["madeBy"]);
        Assert.False(step.ContainsKey("course"), member + ": a Settings step carries no course");
        Assert.False(step.ContainsKey("section"), member + ": a Settings step carries no section");
        JsonObject op = Assert.Single(step["ops"]!.AsArray())!.AsObject();
        Assert.Equal("external", (string?)op["kind"]);
        Assert.Equal("preference:" + member, (string?)op["target"]);
        Assert.Equal(before, op["before"]?.ToJsonString());
        Assert.Equal(after, op["after"]?.ToJsonString());
        return step;
    }

    /// <summary>
    /// Each of the six toggles and pickers, with no folder window open: one
    /// step each with no working folder, its one op the member's before and
    /// after as stored, and the store holds the new value. MUST FAIL with any
    /// one of them written by <c>Save()</c> again instead of the step.
    /// </summary>
    [Fact]
    public async Task EachChoiceIsOneStepOfItsPreference()
    {
        Assert.True(await _settings.ChangePreviewOpensAtAsync(PreviewStartPage.Setting.LastViewed));
        Assert.False(AssertTheNewestStep(nameof(AppSettings.PreviewOpensAt), "\"frontPage\"", "\"lastViewed\"").ContainsKey("workingFolder"));

        Assert.True(await _settings.ChangeObsidianFigureAddOnsAsync(true));
        AssertTheNewestStep(nameof(AppSettings.ObsidianFigureAddOns), "\"notAsked\"", "\"yes\"");

        Assert.True(await _settings.ChangeAssistantModelChoiceAsync(AssistModelChoice.Smaller));
        AssertTheNewestStep(nameof(AppSettings.AssistantModelChoice), "\"automatic\"", "\"smaller\"");

        Assert.True(await _settings.ChangeAssistantAsksBeforeChangingAsync(false));
        AssertTheNewestStep(nameof(AppSettings.AssistantAsksBeforeChanging), "true", "false");

        Assert.True(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingADeploy), "true", "false");

        Assert.True(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Share, false));
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingAShare), "true", "false");

        // And back: the before is what the step before stored.
        Assert.True(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Share, true));
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingAShare), "false", "true");

        Assert.Equal(7, Steps().Count);
        AppSettings read = AppSettings.Load(StoreFile);
        Assert.Equal("lastViewed", read.PreviewOpensAt);
        Assert.Equal("yes", read.ObsidianFigureAddOns);
        Assert.Equal(AssistModelChoice.Smaller, read.AssistantModelChoice);
        Assert.False(read.AssistantAsksBeforeChanging);
        Assert.False(read.AsksBeforeStoppingADeploy);
        Assert.True(read.AsksBeforeStoppingAShare);
    }

    /// <summary>
    /// With a window on a working folder in front, the step joins that folder:
    /// its begin names the folder, and still no course or section. MUST FAIL
    /// with the frontmost folder not asked.
    /// </summary>
    [Fact]
    public async Task AChoiceJoinsTheFolderOfTheFrontmostWindow()
    {
        string folder = _scribe.FullPath("A", "");
        _settings.FrontmostWorkingFolder = () => folder;

        Assert.True(await _settings.ChangeAssistantAsksBeforeChangingAsync(false));

        JsonObject step = AssertTheNewestStep(nameof(AppSettings.AssistantAsksBeforeChanging), "true", "false");
        Assert.Equal(_scribe.WorkingFolder("A")["id"]!.ToJsonString(), step["workingFolder"]?["id"]?.ToJsonString());
    }

    /// <summary>The folder in front: the newest window with a folder; a window with none is passed over; none at all is null.</summary>
    [Fact]
    public void TheFolderInFrontIsTheNewestWindowWithAFolder()
    {
        Assert.Equal(@"C:\B", AppSettings.FolderInFront([(@"C:\A", 1), (@"C:\B", 3), (null, 4), (@"C:\C", 2)]));
        Assert.Null(AppSettings.FolderInFront([(null, 1)]));
        Assert.Null(AppSettings.FolderInFront([]));
    }

    /// <summary>A choice set to what the store already holds makes no step and returns false. MUST FAIL with the unchanged check dropped.</summary>
    [Fact]
    public async Task AChoiceSetToWhatItIsMakesNoStep()
    {
        Assert.True(await _settings.ChangeObsidianFigureAddOnsAsync(false));
        int afterTheAnswer = Steps().Count;

        Assert.False(await _settings.ChangeObsidianFigureAddOnsAsync(false));
        Assert.False(await _settings.ChangePreviewOpensAtAsync(PreviewStartPage.Setting.FrontPage));
        Assert.False(await _settings.ChangeAssistantModelChoiceAsync(AssistModelChoice.Automatic));
        Assert.False(await _settings.ChangeAssistantAsksBeforeChangingAsync(true));
        Assert.False(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, true));
        Assert.False(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Share, true));

        Assert.Equal(afterTheAnswer, Steps().Count);
    }

    /// <summary>
    /// Undo, then Redo: the store and the settings object show the old value,
    /// then the new, the change notice is given so open displays follow, and
    /// neither makes a new step. MUST FAIL with the notice not given after an
    /// Undo writes the store.
    /// </summary>
    [Fact]
    public async Task UndoAndRedoAreShownAndMakeNoNewStep()
    {
        var noticed = new List<StopQuestion>();
        ListeningFromNoThread.Add(() => _settings.StopQuestionSettingChanged += question => noticed.Add(question));
        Assert.True(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
        Assert.Single(Steps());
        noticed.Clear();

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: Places).Undo().Kind);
        Assert.Equal("true", StoredSpelling(nameof(AppSettings.AsksBeforeStoppingADeploy)));
        Assert.True(_settings.AsksBeforeStoppingADeploy, "the settings show the Undo");
        Assert.Equal(new[] { StopQuestion.Deploy }, noticed);
        Assert.Single(Steps());

        Assert.Equal(UndoOutcomeKind.Redone, _scribe.Door(places: Places).Redo().Kind);
        Assert.Equal("false", StoredSpelling(nameof(AppSettings.AsksBeforeStoppingADeploy)));
        Assert.False(_settings.AsksBeforeStoppingADeploy, "the settings show the Redo");
        Assert.Equal(new[] { StopQuestion.Deploy, StopQuestion.Deploy }, noticed);
        Assert.Single(Steps());

        // Choosing what the Redo already shows changes nothing.
        Assert.False(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
        Assert.Single(Steps());
    }

    /// <summary>
    /// The contract's table of Settings steps names exactly the nine keys
    /// Windows puts through a step, and none of the keys left off the list.
    /// MUST FAIL with an off-the-list key put through the step.
    /// </summary>
    [Fact]
    public void TheContractTableHoldsTheNineKeys()
    {
        JsonNode table = ContractLoader.LoadJson("shared-rules.json")["undo"]!["settingsSteps"]!;
        var contractKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (JsonNode? row in table["steps"]!.AsArray()) contractKeys.Add((string)row!["key"]!);
        var windowsKeys = new SortedSet<string>(AppSettings.SettingsStepMembers.Keys, StringComparer.Ordinal);
        Assert.Equal(contractKeys, windowsKeys);
        foreach (JsonNode? offTheList in table["offTheList"]!.AsArray())
            Assert.DoesNotContain((string)offTheList!, windowsKeys);
        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach (string member in AppSettings.SettingsStepMembers.Values)
        {
            Assert.NotNull(typeof(AppSettings).GetProperty(member));
            Assert.True(members.Add(member), member + " is named twice");
        }
        Assert.DoesNotContain(nameof(AppSettings.PlansAcceptedCount), members);
        Assert.DoesNotContain(nameof(AppSettings.BackupSpaceLimitTold), members);
        Assert.DoesNotContain(nameof(AppSettings.ConfirmationMentioned), members);
        Assert.DoesNotContain(nameof(AppSettings.LastSettingsSection), members);
        Assert.DoesNotContain(nameof(AppSettings.TipsKept), members);
    }

    /// <summary>The off-the-list members are kept as before and make no step.</summary>
    [Fact]
    public void TheOffListMembersMakeNoStep()
    {
        _settings.PlansAcceptedCount = 3;
        _settings.ConfirmationMentioned = true;
        _settings.LastSettingsSection = "preview";
        _settings.Save(StoreFile);

        Assert.Empty(Steps());
        AppSettings read = AppSettings.Load(StoreFile);
        Assert.Equal(3, read.PlansAcceptedCount);
        Assert.True(read.ConfirmationMentioned);
    }

    /// <summary>
    /// Bytes: the stored values are spelled as today's <c>Save()</c> spells
    /// them, a text member as a JSON string and a switch as a JSON boolean.
    /// </summary>
    [Fact]
    public async Task TheStoredValuesAreSpelledAsTodaysSave()
    {
        await _settings.ChangePreviewOpensAtAsync(PreviewStartPage.Setting.LastViewed);
        await _settings.ChangeAssistantAsksBeforeChangingAsync(false);

        JObject asSaved = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(_settings, Newtonsoft.Json.Formatting.Indented));
        Assert.Equal(asSaved[nameof(AppSettings.PreviewOpensAt)]!.ToString(Newtonsoft.Json.Formatting.None), StoredSpelling(nameof(AppSettings.PreviewOpensAt)));
        Assert.Equal("\"lastViewed\"", StoredSpelling(nameof(AppSettings.PreviewOpensAt)));
        Assert.Equal(asSaved[nameof(AppSettings.AssistantAsksBeforeChanging)]!.ToString(Newtonsoft.Json.Formatting.None), StoredSpelling(nameof(AppSettings.AssistantAsksBeforeChanging)));
        Assert.Equal("false", StoredSpelling(nameof(AppSettings.AssistantAsksBeforeChanging)));
    }

    /// <summary>
    /// A step refused (the list held by another change) changes nothing: the
    /// store and the settings object keep the stored value, so the control
    /// shown from it goes back, and the call says nothing changed. MUST FAIL
    /// with the in-memory value set before the step is made.
    /// </summary>
    [Fact]
    public async Task ARefusedStepLeavesTheStoredValueShown()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_scribe.Journal.LockPath)!);
        bool changed;
        using (UndoLock.Take(_scribe.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            changed = await _settings.ChangeAssistantAsksBeforeChangingAsync(false);
        }

        Assert.False(changed);
        Assert.True(_settings.AssistantAsksBeforeChanging, "the settings still show the stored value");
        Assert.Equal("true", StoredSpelling(nameof(AppSettings.AssistantAsksBeforeChanging)));
        Assert.Empty(Steps());
    }

    // ---- The Account ID (#899 Win-33, the mac's U4d-7b second half) ------------------

    private const string AValidId = "0123456789abcdef0123456789abcdef";
    private const string AnotherValidId = "fedcba9876543210fedcba9876543210";

    /// <summary>Types <paramref name="id"/> into the box one letter at a time, as the pane's TextChanged does.</summary>
    private void TypeLetterByLetter(string id)
    {
        for (int length = 1; length <= id.Length; length++) _settings.TypeCloudflareAccountId(id[..length]);
    }

    private static string AppSource(params string[] parts)
    {
        var path = new List<string> { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" };
        foreach (string part in parts) path.Add(part);
        return File.ReadAllText(Path.Combine(path.ToArray())).Replace("\r\n", "\n");
    }

    /// <summary>
    /// Typed letter by letter, the ID is held in memory only: nothing is
    /// stored and no step is made until the commit, which is ONE step from the
    /// ID at the last commit to the typed one, stored as today's bytes.
    /// MUST FAIL with the ID written on every letter.
    /// </summary>
    [Fact]
    public async Task TheAccountIdTypedLetterByLetterIsOneStepAtItsCommit()
    {
        int noticed = 0;
        void Count() => noticed++;
        AppSettings.CloudflareAccountIdChanged += Count;
        try
        {
            TypeLetterByLetter(AValidId);
            Assert.Equal(AValidId, _settings.CloudflareAccountId);
            Assert.True(noticed > 0, "a display waiting on the ID follows the typing");
            Assert.Equal("\"\"", StoredSpelling(nameof(AppSettings.CloudflareAccountId)));
            Assert.Empty(Steps());

            AppSettings.AccountIdChange? change = await _settings.CommitCloudflareAccountIdAsync();

            Assert.Equal(new AppSettings.AccountIdChange("", AValidId), change);
            Assert.Single(Steps());
            AssertTheNewestStep(nameof(AppSettings.CloudflareAccountId), "\"\"", "\"" + AValidId + "\"");
            Assert.Equal("\"" + AValidId + "\"", StoredSpelling(nameof(AppSettings.CloudflareAccountId)));
        }
        finally
        {
            AppSettings.CloudflareAccountIdChanged -= Count;
        }
    }

    /// <summary>
    /// The stored ID's change is told by its commit and by an Undo, never while
    /// it is only typed: what was known of the token and the old account ends
    /// then (ruling 209). The app hands it to the token states.
    /// </summary>
    [Fact]
    public async Task AStoredChangeOfTheAccountIdIsTold()
    {
        int told = 0;
        void Count() => told++;
        ListeningFromNoThread.Add(() => AppSettings.CloudflareAccountIdStored += Count);
        try
        {
            TypeLetterByLetter(AValidId);
            Assert.Equal(0, told);
            Assert.NotNull(await _settings.CommitCloudflareAccountIdAsync());
            Assert.True(told > 0, "the commit");
            told = 0;
            Assert.Null(await _settings.CommitCloudflareAccountIdAsync());
            Assert.Equal(0, told);
            Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: Places).Undo().Kind);
            Assert.True(told > 0, "the Undo");
        }
        finally
        {
            AppSettings.CloudflareAccountIdStored -= Count;
        }
        string app = AppSource("App.xaml.cs");
        Assert.Contains("DeployTokenStates.Shared.RememberIn(new KeptTokenStates(() => Settings,", app);
        Assert.Contains("AppSettings.CloudflareAccountIdStored += DeployTokenStates.Shared.AccountIdChanged;", app);
    }

    /// <summary>
    /// Each commit moment commits once: a second commit with nothing typed
    /// since makes nothing. The pane stores only in memory as the teacher
    /// types and commits on Return, on leaving the box and, through the
    /// Settings window, when it closes (Windows has no "Use This ID": the
    /// instructions are inline beside the box). MUST FAIL with one moment
    /// unwired.
    /// </summary>
    [Fact]
    public async Task ThePaneCommitsTheAccountIdAtEachOfItsMoments()
    {
        TypeLetterByLetter(AValidId);
        Assert.NotNull(await _settings.CommitCloudflareAccountIdAsync());
        Assert.Null(await _settings.CommitCloudflareAccountIdAsync());
        Assert.Single(Steps());

        string pane = AppSource("Views", "DeployingSettingsPane.cs");
        int typing = pane.IndexOf("_field.TextChanged +=", StringComparison.Ordinal);
        int typed = pane.IndexOf("};", typing, StringComparison.Ordinal);
        Assert.True(typing >= 0 && typed > typing, "the box's TextChanged handler");
        string whileTyping = pane[typing..typed];
        Assert.Contains("_settings.TypeCloudflareAccountId(", whileTyping);
        Assert.DoesNotContain("Commit", whileTyping);
        // Return and leaving the box both keep the change, each after its own look at the problem (#1129).
        foreach (string handler in new[] { "_field.KeyDown += (_, args) =>", "_field.LostFocus += (_, _) =>" })
        {
            int begins = pane.IndexOf(handler, StringComparison.Ordinal);
            Assert.True(begins >= 0, handler);
            Assert.Contains("_ = NoteTheChange();", pane[begins..pane.IndexOf("};", begins, StringComparison.Ordinal)]);
        }
        Assert.Contains("if (args.Key != VirtualKey.Enter) return;", pane);
        Assert.Contains("await _settings.CommitCloudflareAccountIdAsync()", pane);
        Assert.DoesNotContain("ChangeCloudflareAccountId(", pane);

        string window = AppSource("Views", "SettingsWindow.cs");
        int closed = window.IndexOf("Closed += (_, _) =>", StringComparison.Ordinal);
        Assert.True(closed >= 0, "the Settings window's Closed handler");
        Assert.Contains("_ = _deploying.NoteTheChange();", window[closed..]);
    }

    /// <summary>
    /// A commit with nothing changed writes no step and reports no change:
    /// the ID typed back to the stored one, and a commit after an Undo the
    /// pane already shows. MUST FAIL with a step made for an unchanged ID.
    /// </summary>
    [Fact]
    public async Task ACommitWithNothingChangedMakesNoStep()
    {
        TypeLetterByLetter(AValidId);
        _settings.TypeCloudflareAccountId("");
        Assert.Null(await _settings.CommitCloudflareAccountIdAsync());
        Assert.Empty(Steps());

        TypeLetterByLetter(AValidId);
        Assert.NotNull(await _settings.CommitCloudflareAccountIdAsync());
        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: Places).Undo().Kind);
        Assert.Equal("", _settings.CloudflareAccountId);
        Assert.Null(await _settings.CommitCloudflareAccountIdAsync());
        Assert.Single(Steps());
    }

    /// <summary>
    /// The trail line comes from what the commit changed: before is the ID at
    /// the last commit, never the ID the pane remembered when it opened.
    /// MUST FAIL with the pane comparing with its opening value.
    /// </summary>
    [Fact]
    public async Task TheTrailLineComesOnlyFromTheCommitsChange()
    {
        TypeLetterByLetter(AValidId);
        Assert.NotNull(await _settings.CommitCloudflareAccountIdAsync());
        TypeLetterByLetter(AnotherValidId);

        AppSettings.AccountIdChange? change = await _settings.CommitCloudflareAccountIdAsync();

        Assert.Equal(new AppSettings.AccountIdChange(AValidId, AnotherValidId), change);
        Assert.Equal("Settings ▸ Deploying — the Cloudflare Account ID was changed", DeployingSettings.TrailLine(change!.Before, change.After));
        string pane = AppSource("Views", "DeployingSettingsPane.cs");
        Assert.DoesNotContain("_idWhenNoted", pane);
        Assert.Contains("DeployingSettings.TrailLine(change.Before, change.After)", pane);
    }

    /// <summary>
    /// The box follows the store only when the stored ID changed: an Undo of
    /// another choice leaves the typing alone; an Undo of the ID shows the
    /// stored ID and tells the box. MUST FAIL with the box told on every Undo.
    /// </summary>
    [Fact]
    public async Task TheBoxFollowsTheStoreOnlyWhenTheStoredIdChanged()
    {
        int followed = 0;
        ListeningFromNoThread.Add(() => _settings.AccountIdFollowedTheStore += () => followed++);
        TypeLetterByLetter(AValidId);
        Assert.NotNull(await _settings.CommitCloudflareAccountIdAsync());
        Assert.True(await _settings.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
        TypeLetterByLetter(AnotherValidId);

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: Places).Undo().Kind);
        Assert.Equal(AnotherValidId, _settings.CloudflareAccountId);
        Assert.Equal(0, followed);

        Assert.Equal(UndoOutcomeKind.Undone, _scribe.Door(places: Places).Undo().Kind);
        Assert.Equal("", _settings.CloudflareAccountId);
        Assert.Equal(1, followed);
        Assert.Null(await _settings.CommitCloudflareAccountIdAsync());
    }

    /// <summary>
    /// Another member's save while an ID is typed and not committed keeps the
    /// stored ID as it was, so the commit is not refused as changed since.
    /// MUST FAIL with <c>Save()</c> writing the typed ID.
    /// </summary>
    [Fact]
    public async Task ASaveWhileTypingKeepsTheStoredId()
    {
        TypeLetterByLetter(AValidId);
        _settings.LastSettingsSection = "deploying";
        _settings.Save(StoreFile);

        Assert.Equal("\"\"", StoredSpelling(nameof(AppSettings.CloudflareAccountId)));
        Assert.Equal(AValidId, _settings.CloudflareAccountId);
        Assert.NotNull(await _settings.CommitCloudflareAccountIdAsync());
        Assert.Equal("\"" + AValidId + "\"", StoredSpelling(nameof(AppSettings.CloudflareAccountId)));
    }

    /// <summary>
    /// A refused commit leaves the box showing what was typed and the store
    /// unchanged; the next commit makes the step.
    /// </summary>
    [Fact]
    public async Task ARefusedCommitKeepsWhatWasTyped()
    {
        TypeLetterByLetter(AValidId);
        Directory.CreateDirectory(Path.GetDirectoryName(_scribe.Journal.LockPath)!);
        AppSettings.AccountIdChange? refused;
        using (UndoLock.Take(_scribe.Journal.LockPath, UndoJournal.LiveWait, new UndoProcessMemory()))
        {
            refused = await _settings.CommitCloudflareAccountIdAsync();
        }

        Assert.Null(refused);
        Assert.Equal(AValidId, _settings.CloudflareAccountId);
        Assert.Equal("\"\"", StoredSpelling(nameof(AppSettings.CloudflareAccountId)));
        Assert.Empty(Steps());
        Assert.Equal(new AppSettings.AccountIdChange("", AValidId), await _settings.CommitCloudflareAccountIdAsync());
    }

    /// <summary>
    /// The same choices made outside Settings go through the one path: a stop
    /// question's "Don't ask again", and the figure add-ons offer's answers
    /// ("Not Now, Don't Ask Again" and "Add Them"), each one step. Windows'
    /// assistant has no stop-asking offer that changes the setting. MUST FAIL
    /// with one outside caller writing the store directly.
    /// </summary>
    [Fact]
    public async Task EachOutsideCallerIsOneStep()
    {
        var asking = new StopQuestionAsking(StopQuestion.Deploy, _settings, note: _ => { });
        asking.PressCancel(taskCanStillBeStopped: true);
        asking.DontAskAgain = true;
        await asking.ChooseStop();
        AssertTheNewestStep(nameof(AppSettings.AsksBeforeStoppingADeploy), "true", "false");

        await _settings.AnswerObsidianFigureAddOnsAsync(ObsidianFigureAddOnsAnswer.No);
        AssertTheNewestStep(nameof(AppSettings.ObsidianFigureAddOns), "\"notAsked\"", "\"no\"");
        Assert.Equal("\"no\"", StoredSpelling(nameof(AppSettings.ObsidianFigureAddOns)));

        await _settings.AnswerObsidianFigureAddOnsAsync(ObsidianFigureAddOnsAnswer.Yes);
        AssertTheNewestStep(nameof(AppSettings.ObsidianFigureAddOns), "\"no\"", "\"yes\"");
        Assert.Equal(3, Steps().Count);
    }
}

/// <summary>
/// Adds a test's listener with no thread of its own, so each notice is heard
/// before the change that gives it returns. A listener added under xUnit's own
/// thread context is POSTED a notice given after an await, and may hear it
/// after the test has gone on (<see cref="ListenersOnTheirThreads{THandler}"/>).
/// </summary>
internal static class ListeningFromNoThread
{
    public static void Add(Action addTheListener)
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try { addTheListener(); }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }
}
