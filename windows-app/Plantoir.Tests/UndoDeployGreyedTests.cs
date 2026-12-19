using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #1071 D5a (Windows' copy of the mac's D5, <c>UndoDeployGreyedTests.swift</c>):
/// Undo Deploy and Redo Deploy are greyed, still titled, with one line from
/// <c>undo.deployStep.words</c> when Plantoir knows beforehand that the move
/// cannot be made (<c>undo.deployStep.greyed</c>). Every fact comes from a
/// stand-in: no network, no credential and no host is read here.
/// </summary>
public sealed class UndoDeployGreyedTests : IDisposable
{
    private const string Netlify = "website:TST1O/section1/netlify";
    private const string Cloudflare = "website:TST1O/section1/cloudflare_pages";
    private const string Folder = "website:TST1O/section1/local_folder";
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private readonly UndoScribe _scribe = new();

    public void Dispose() => _scribe.Dispose();

    // ---- The words -----------------------------------------------------------------

    private static string Word(string key, string host = "Netlify") =>
        UndoContract.Undo.GetProperty("deployStep").GetProperty("words").GetProperty(key).GetString()!
            .Replace("{number}", "1").Replace("{host}", host);

    // ---- The stand-in facts ----------------------------------------------------------

    /// <summary>Facts a test answers for; every thread a fact was read on is kept.</summary>
    private sealed class StandInFacts
    {
        private readonly object _guard = new();
        private readonly List<int> _threads = [];
        private readonly List<string> _asked = [];

        internal bool? Connected { get; set; } = true;
        internal Dictionary<string, bool?> Tokens { get; } = new(StringComparer.Ordinal) { ["netlify"] = true, ["cloudflare_pages"] = true };
        internal DateTimeOffset? Time { get; set; } = Now;

        internal List<int> Threads() { lock (_guard) return [.. _threads]; }
        internal List<string> Asked() { lock (_guard) return [.. _asked]; }

        private void Note(string fact)
        {
            lock (_guard)
            {
                _threads.Add(Environment.CurrentManagedThreadId);
                _asked.Add(fact);
            }
        }

        internal UndoDeployFacts Facts => new(
            () => { Note("connected"); return Connected; },
            (destination, root) => { Note("token " + destination); return Tokens.GetValueOrDefault(destination); },
            () => { Note("now"); return Time; });
    }

    // ---- The steps -------------------------------------------------------------------

    private static JsonObject WebsiteOp(string target, double? beforeDaysAgo = null)
    {
        string key = target.EndsWith("cloudflare_pages", StringComparison.Ordinal) ? "project" : "site";
        var op = new JsonObject
        {
            ["kind"] = "external", ["target"] = target,
            ["before"] = new JsonObject { [key] = "s-1", ["version"] = "d-old" },
            ["after"] = new JsonObject { [key] = "s-1", ["version"] = "d-new" },
        };
        if (beforeDaysAgo is { } days) op["beforeCreated"] = (Now - TimeSpan.FromDays(days)).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
        return op;
    }

    /// <summary>A step in folder A, as made: a deploy unless another key is given.</summary>
    private void Made(long seq, string actionKey, params JsonObject[] ops)
    {
        var array = new JsonArray();
        foreach (JsonObject op in ops) array.Add(op);
        JsonObject line = _scribe.BeginLine(seq, array, "A");
        line["step"]!["action"] = new JsonObject { ["key"] = actionKey, ["arguments"] = new JsonObject() };
        // The app's list judges by the system's clock: the step made now, not at the scribe's own time.
        line["step"]!["madeAt"] = UndoMoment.Format(DateTimeOffset.UtcNow);
        _scribe.Append(line);
        _scribe.Event(seq, "applied");
    }

    private void Deployed(params JsonObject[] ops) => Made(1, UndoDeployOffer.DeployActionKey, ops);

    private UndoStep Step(long seq = 1) => _scribe.Fold().Steps[seq].Step;

    private string? Reason(StandInFacts facts, bool backward = true, long seq = 1) =>
        UndoDeployGreying.Reason(Step(seq), backward, facts.Facts, null);

    private string FolderA => (string)_scribe.WorkingFolder("A")["pathAtTheTime"]!;

    private EditUndoMenu Menu(StandInFacts facts) =>
        new(() => FolderA, _ => new UndoForThisProcess(_scribe.JournalFolder, null), deployFacts: facts.Facts);

    private async Task<(UndoMenuItem Undo, UndoMenuItem Redo)> Judged(EditUndoMenu menu)
    {
        await menu.Refresh();
        return menu.Shown(new UndoMenuFront(FolderA, UndoScribe.ThisCourse));
    }

    // ---- 1 to 5: the reasons, in their order ---------------------------------------

    [Fact]
    public async Task OfflineGreysUndoDeployWithTheInternetLine()
    {
        Deployed(WebsiteOp(Netlify));
        var facts = new StandInFacts { Connected = false };
        (UndoMenuItem undo, _) = await Judged(Menu(facts));
        Assert.Equal("Undo Deploy", undo.Title);
        Assert.False(undo.IsEnabled);
        Assert.Null(undo.Seq);
        Assert.Equal(Word("undoGreyedNoInternet"), undo.Reason);
        // Offline says so first: the token is not asked.
        Assert.DoesNotContain("token netlify", facts.Asked());
    }

    [Fact]
    public void NetlifyTokenGoneNamesNetlify()
    {
        Deployed(WebsiteOp(Netlify));
        var facts = new StandInFacts();
        facts.Tokens["netlify"] = false;
        Assert.Equal(Word("undoGreyedNoToken", "Netlify"), Reason(facts));
    }

    [Fact]
    public void CloudflareTokenGoneNamesCloudflare()
    {
        Deployed(WebsiteOp(Cloudflare));
        var facts = new StandInFacts();
        facts.Tokens["cloudflare_pages"] = false;
        Assert.Equal(Word("undoGreyedNoToken", "Cloudflare"), Reason(facts));
    }

    [Fact]
    public void NetlifysThirtyDays()
    {
        Made(1, UndoDeployOffer.DeployActionKey, WebsiteOp(Netlify, beforeDaysAgo: 31));
        Made(2, UndoDeployOffer.DeployActionKey, WebsiteOp(Netlify, beforeDaysAgo: 29));
        Made(3, UndoDeployOffer.DeployActionKey, WebsiteOp(Cloudflare, beforeDaysAgo: 31));
        var facts = new StandInFacts();
        Assert.Equal(Word("undoGreyedTooOld"), Reason(facts, seq: 1));
        Assert.Null(Reason(facts, seq: 2));
        Assert.Null(Reason(facts, seq: 3));
        // With no time known, the age is not judged.
        Assert.Null(Reason(new StandInFacts { Time = null }, seq: 1));
        // Redo has no 30-day line.
        Assert.Null(Reason(facts, backward: false, seq: 1));
        // Both forms deploy.py writes are read.
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero), UndoDeployGreying.MadeAt("2026-12-01T10:00:00Z"));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 0, 0, 500, TimeSpan.Zero), UndoDeployGreying.MadeAt("2026-12-01T10:00:00.500Z"));
        Assert.Null(UndoDeployGreying.MadeAt("not a date"));
    }

    [Fact]
    public void AFolderLegNeedsNoneAndTheFirstLegGivesTheLine()
    {
        Made(1, UndoDeployOffer.DeployActionKey, WebsiteOp(Folder));
        Made(2, UndoDeployOffer.DeployActionKey, WebsiteOp(Folder), WebsiteOp(Cloudflare), WebsiteOp(Netlify));
        var offline = new StandInFacts { Connected = false };
        Assert.Null(Reason(offline, seq: 1));
        var tokensGone = new StandInFacts();
        tokensGone.Tokens["netlify"] = false;
        tokensGone.Tokens["cloudflare_pages"] = false;
        Assert.Equal(Word("undoGreyedNoToken", "Cloudflare"), Reason(tokensGone, seq: 2));
        // The second leg's line when only it has one.
        var netlifyGone = new StandInFacts();
        netlifyGone.Tokens["netlify"] = false;
        Assert.Equal(Word("undoGreyedNoToken", "Netlify"), Reason(netlifyGone, seq: 2));
    }

    // ---- 6, 7: linear, and no line for any other grey -------------------------------

    [Fact]
    public async Task TheStepBelowAGreyedDeployCannotBeReached()
    {
        Made(1, "publishPages", WebsiteOp(Folder));
        Made(2, UndoDeployOffer.DeployActionKey, WebsiteOp(Netlify));
        EditUndoMenu menu = Menu(new StandInFacts { Connected = false });
        (UndoMenuItem undo, _) = await Judged(menu);
        Assert.Equal("Undo Deploy", undo.Title);
        Assert.False(undo.IsEnabled);
        Assert.Null(undo.Seq);
        EditUndoChoice choice = await menu.Choose(true, undo, null);
        Assert.False(choice.MovedTheStep);
        Assert.True(_scribe.Fold().Steps[1].IsOnTheList);
        Assert.True(_scribe.Fold().Steps[2].IsOnTheList);
    }

    [Fact]
    public async Task OtherGreyedCasesHaveNoLine()
    {
        Assert.Null(UndoMenuJudged.GreyedPlain(true).Shown(new UndoMenuFront(null, null)).Reason);
        Made(1, "publishPages", WebsiteOp(Netlify));
        var offline = new StandInFacts { Connected = false };
        Assert.Null(Reason(offline));
        (UndoMenuItem undo, _) = await Judged(Menu(offline));
        Assert.Null(undo.Reason);
        // Nothing to redo: plain, no line.
        (_, UndoMenuItem redo) = await Judged(Menu(offline));
        Assert.False(redo.IsEnabled);
        Assert.Null(redo.Reason);
    }

    // ---- 8, 9: the refresh points, and what cannot be told --------------------------

    [Fact]
    public async Task BackOnlineIsEnabledAtTheNextRefresh()
    {
        Deployed(WebsiteOp(Netlify));
        var facts = new StandInFacts { Connected = false };
        EditUndoMenu menu = Menu(facts);
        Assert.False((await Judged(menu)).Undo.IsEnabled);
        facts.Connected = true;
        // No timer: the answer stays until the next refresh point.
        Assert.False(menu.Shown(new UndoMenuFront(FolderA, UndoScribe.ThisCourse)).Undo.IsEnabled);
        (UndoMenuItem undo, _) = await Judged(menu);
        Assert.True(undo.IsEnabled);
        Assert.Null(undo.Reason);
        facts.Tokens["netlify"] = false;
        Assert.False((await Judged(menu)).Undo.IsEnabled);
        facts.Tokens["netlify"] = true;
        Assert.True((await Judged(menu)).Undo.IsEnabled);
    }

    [Fact]
    public async Task NotYetKnownIsOffered()
    {
        Deployed(WebsiteOp(Netlify, beforeDaysAgo: 40));
        var facts = new StandInFacts { Connected = null, Time = null };
        facts.Tokens["netlify"] = null;
        (UndoMenuItem undo, _) = await Judged(Menu(facts));
        Assert.True(undo.IsEnabled);
        Assert.Null(undo.Reason);
        (UndoMenuItem knowsNothing, _) = await Judged(new EditUndoMenu(() => FolderA, _ => new UndoForThisProcess(_scribe.JournalFolder, null)));
        Assert.True(knowsNothing.IsEnabled);
        Assert.Null(knowsNothing.Reason);
    }

    // ---- 10 to 12: Redo, the thread, the item drawn ---------------------------------

    [Fact]
    public async Task RedoIsGreyedWithItsOwnLine()
    {
        Deployed(WebsiteOp(Netlify));
        _scribe.Event(1, "undoing");
        _scribe.Event(1, "undone");
        (_, UndoMenuItem redo) = await Judged(Menu(new StandInFacts { Connected = false }));
        Assert.Equal("Redo Deploy", redo.Title);
        Assert.False(redo.IsEnabled);
        Assert.Equal(Word("redoGreyedNoInternet"), redo.Reason);
        var tokenGone = new StandInFacts();
        tokenGone.Tokens["netlify"] = false;
        Assert.Equal(Word("redoGreyedNoToken"), Reason(tokenGone, backward: false));
    }

    [Fact]
    public async Task TheFactsAreReadOffTheUiThread()
    {
        Deployed(WebsiteOp(Netlify));
        var facts = new StandInFacts();
        // The refresh starts on a stand-in window thread the test owns: it is
        // no pool thread, so a fact read on it can only mean the judging ran
        // on the window's thread, whichever pool thread xUnit's own body runs on.
        using var window = new OneThreadContext();
        await window.Start(async () =>
        {
            await Judged(Menu(facts));
            return true;
        });
        Assert.NotEmpty(facts.Threads());
        Assert.DoesNotContain(window.ThreadId, facts.Threads());
    }

    [Fact]
    public async Task TheMenuItemCarriesTheLine()
    {
        Deployed(WebsiteOp(Cloudflare));
        var facts = new StandInFacts();
        facts.Tokens["cloudflare_pages"] = false;
        var door = new EditMenuUndo(Menu(facts), null);
        await door.Refresh();
        (EditMenuItemShown undo, _) = door.Shown(FolderA, UndoScribe.ThisCourse, null);
        Assert.Equal("Undo Deploy", undo.Title);
        Assert.False(undo.IsEnabled);
        Assert.Equal(Word("undoGreyedNoToken", "Cloudflare"), undo.Reason);
        // The assistant window's "undo that" is greyed the same.
        EditMenuChoice assistant = await door.ChooseFromTheAssistantWindow(true, FolderA, UndoScribe.ThisCourse);
        Assert.True(assistant.WasGreyed);
        Assert.False(assistant.MovedTheStep);
    }

    // ---- The order, and a folder leg (D5a's must-fail rows 2, 4 and 4b) -------------

    [Fact]
    public void NoInternetComesBeforeNoTokenWhenBothAreSo()
    {
        var both = new UndoDeploySituation(Connected: false, TokenInSettings: false, BeforeCreated: null, ChangedAfterTheUndo: true, Now: Now);
        Assert.Equal(Word("undoGreyedNoInternet"), UndoDeployStep.GreyedReason("netlify", redo: false, 1, both));
        Assert.Equal(Word("redoGreyedNoInternet"), UndoDeployStep.GreyedReason("netlify", redo: true, 1, both));
    }

    [Fact]
    public void AFolderLegIsGreyedByNoneOfTheWebsiteReasons()
    {
        var everything = new UndoDeploySituation(Connected: false, TokenInSettings: false, BeforeCreated: Now - TimeSpan.FromDays(400),
                                                 ChangedAfterTheUndo: true, Now: Now);
        Assert.Null(UndoDeployStep.GreyedReason("local_folder", redo: false, 1, everything));
        Assert.Null(UndoDeployStep.GreyedReason("local_folder", redo: true, 1, everything));
        // The step's own reason asks no fact for a step with only a folder leg.
        Deployed(WebsiteOp(Folder));
        var facts = new StandInFacts { Connected = false };
        Assert.Null(Reason(facts, backward: true));
        Assert.Null(Reason(facts, backward: false));
        Assert.Empty(facts.Asked());
    }

    // ---- 13, 14: the app's own facts -----------------------------------------------

    [Fact]
    public void UnderTheTestHostTheAppsFactsKnowNothing()
    {
        UndoDeployFacts live = UndoDeployFacts.Live;
        Assert.Null(live.IsConnected());
        Assert.Null(live.HasToken("netlify", null));
        Assert.Null(live.HasToken("cloudflare_pages", null));
        Assert.Null(live.Now());
        Assert.Null(EditUndoMenu.ForTheApp(() => null).DeployFacts.IsConnected());
    }

    [Fact]
    public void OnlyNoConnectionReadsAsOffline()
    {
        Assert.False(UndoDeployNetwork.Connected(UndoNetworkReading.NoConnection));
        Assert.True(UndoDeployNetwork.Connected(UndoNetworkReading.Connected));
        Assert.Null(UndoDeployNetwork.Connected(UndoNetworkReading.CannotTell));
    }

    // ---- The contract's rows ---------------------------------------------------------

    /// <summary>
    /// <c>undo.websiteReachCases</c>, every row: through the step's own reason
    /// (one leg, stand-in facts). The website changed after the Undo is known
    /// only by reading the host, which the menu never does (D5b), so its row is
    /// checked through <see cref="UndoDeployStep.GreyedReason"/>, and the step's
    /// reason is checked to say nothing for it yet.
    /// </summary>
    [Fact]
    public void TheWebsiteReachCasesReplay()
    {
        int seq = 0;
        int replayed = 0;
        foreach (JsonElement row in UndoContract.Undo.GetProperty("websiteReachCases").EnumerateArray())
        {
            seq++;
            string name = row.GetProperty("name").GetString()!;
            string destination = row.GetProperty("destination").GetString()!;
            bool redo = row.GetProperty("direction").GetString() == "redo";
            string? expected = row.GetProperty("reason").ValueKind == JsonValueKind.Null ? null : row.GetProperty("reason").GetString();
            double? days = row.TryGetProperty("beforeCreatedDaysAgo", out JsonElement age) ? age.GetDouble() : null;
            bool changed = row.TryGetProperty("changedAfterTheUndo", out JsonElement after) && after.GetBoolean();
            var facts = new StandInFacts
            {
                Connected = !row.TryGetProperty("connected", out JsonElement connected) || connected.GetBoolean(),
            };
            bool token = !row.TryGetProperty("tokenInSettings", out JsonElement saved) || saved.GetBoolean();
            facts.Tokens[destination] = token;
            Made(seq, UndoDeployOffer.DeployActionKey, WebsiteOp("website:TST1O/section1/" + destination, days));
            string? stepReason = UndoDeployGreying.Reason(Step(seq), !redo, facts.Facts, null);
            if (changed)
            {
                Assert.Null(stepReason);
                DateTimeOffset? created = days is { } d ? Now - TimeSpan.FromDays(d) : null;
                var situation = new UndoDeploySituation(facts.Connected ?? true, token, created, true, Now);
                Assert.True(expected == UndoDeployStep.GreyedReason(destination, redo, 1, situation), name);
            }
            else
            {
                Assert.True(expected == stepReason, name + ": " + (stepReason ?? "null"));
            }
            replayed++;
        }
        Assert.Equal(12, replayed);
    }

    // ---- D5a2 (Round 40 number 3): the reason is a line under the greyed item ----------

    private static EditMenuItemShown Drawn(string title, bool enabled, string? reason) =>
        new(new UndoMenuItem(title, enabled, enabled ? 1 : null, reason));

    private static string EditMenuSource() =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "MainWindow.EditMenu.cs"));

    [Fact]
    public void AGreyedItemWithAReasonHasItLetterForLetterAsTheLineUnderIt()
    {
        string reason = Word("undoGreyedNoInternet");
        Assert.Equal(reason, Drawn("Undo Deploy", false, reason).LineUnder);
        Assert.Equal(Word("undoGreyedNoToken", "Cloudflare"), Drawn("Redo Deploy", false, Word("undoGreyedNoToken", "Cloudflare")).LineUnder);
    }

    [Fact]
    public void AFreeItemHasNoLineUnderIt()
    {
        Assert.Null(Drawn("Undo Deploy", true, Word("undoGreyedNoInternet")).LineUnder);
        Assert.Null(Drawn("Undo Deploy", true, null).LineUnder);
    }

    [Fact]
    public void AGreyedItemWithNoReasonHasNoLineUnderIt()
    {
        Assert.Null(Drawn("Undo", false, null).LineUnder);
        Assert.Null(Drawn("Undo Add Section", false, null).LineUnder);
    }

    [Fact]
    public async Task OfflineTheUndoItemsLineIsTheInternetLineAndRedoHasNone()
    {
        Deployed(WebsiteOp(Netlify));
        (UndoMenuItem undo, UndoMenuItem redo) = await Judged(Menu(new StandInFacts { Connected = false }));
        Assert.Equal(Word("undoGreyedNoInternet"), new EditMenuItemShown(undo).LineUnder);
        Assert.Null(new EditMenuItemShown(redo).LineUnder);
    }

    /// <summary>The window: each item's own line, directly under it, greyed, hidden (collapsed) when there is none, drawn where the title is.</summary>
    [Fact]
    public void TheWindowDrawsEachItemsOwnLineDirectlyUnderIt()
    {
        string code = EditMenuSource();
        int undoItem = code.IndexOf("_editUndoItem = Add(edit,", StringComparison.Ordinal);
        int undoLine = code.IndexOf("edit.Add(_editUndoLine);", StringComparison.Ordinal);
        int redoItem = code.IndexOf("_editRedoItem = Add(edit,", StringComparison.Ordinal);
        int redoLine = code.IndexOf("edit.Add(_editRedoLine);", StringComparison.Ordinal);
        int separator = code.IndexOf("edit.Add(new MenuFlyoutSeparator());", StringComparison.Ordinal);
        Assert.True(undoItem >= 0 && undoLine > undoItem && redoItem > undoLine && redoLine > redoItem && separator > redoLine, "Undo, its line, Redo, its line, then Cut");
        Assert.Contains("new MenuFlyoutItem { IsEnabled = false, Visibility = Visibility.Collapsed }", code);
        Assert.Contains("ShowTheLineUnder(_editUndoItem, _editUndoLine, undo.LineUnder);", code);
        Assert.Contains("ShowTheLineUnder(_editRedoItem, _editRedoLine, redo.LineUnder);", code);
        Assert.Contains("line.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;", code);
    }
}
