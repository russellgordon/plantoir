using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using State = Plantoir.Core.Models.DeployAccountNeed.TokenState;

namespace Plantoir.Tests;

/// <summary>
/// What the app keeps about the saved tokens, and the rows in File ▸ Settings ▸
/// Deploying (#921, #1129), each through a launcher of its own: no process, no
/// token store and no service is ever asked here.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class DeployTokenPanelTests : IDisposable
{
    private const string Paste = "a-made-up-token-for-a-test";
    private readonly string _trail = Path.Combine(Path.GetTempPath(), "plantoir-tests", "token-panel-" + Guid.NewGuid().ToString("N") + ".txt");
    private readonly SettingsOfItsOwn _own = new();
    private readonly List<(IReadOnlyList<string> Arguments, string? Input)> _asked = new();
    private readonly Queue<DeployTokenAnswer?> _answers = new();
    private readonly DeployTokenStates _states = Knowing(State.Unknown, State.Unknown);
    private string? _folder = "a working folder";

    public DeployTokenPanelTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_trail)!);
        ActivityTrail.SetCustomLogPathForTesting(_trail);
    }

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        _own.Dispose();
        try { File.Delete(_trail); } catch { }
    }

    /// <summary>States that already know this, and learn nothing from a read.</summary>
    internal static DeployTokenStates Knowing(State cloudflare, State netlify)
    {
        var states = new DeployTokenStates((_, _) => Task.FromResult<DeployTokenAnswer?>(null));
        foreach (var (destination, state) in new[] { (DeployTokenDestination.Cloudflare, cloudflare), (DeployTokenDestination.Netlify, netlify) })
        {
            if (state == State.NotSaved) states.Learn(Said(false, "notSaved"), destination);
            if (state == State.Saved) states.Learn(Said(true, "accepted"), destination);
            if (state == State.Refused) states.Learn(Said(true, "refused", "tokenRefused"), destination);
        }
        return states;
    }

    private static DeployTokenAnswer Said(bool saved, string answer, string? problem = null, string? endsOn = null, string[]? unreachable = null, string[]? notChecked = null) =>
        new(saved, answer, endsOn, problem, unreachable ?? [], notChecked ?? []);

    private DeployTokenPanel Panel(DeployTokenDestination destination = DeployTokenDestination.Cloudflare) =>
        new(destination, _own.Settings, _states, () => _folder, (_, arguments, input) =>
        {
            _asked.Add((arguments, input));
            return Task.FromResult(_answers.Dequeue());
        });

    private string Trail() => File.Exists(_trail) ? File.ReadAllText(_trail) : "";

    // ---- What is kept -------------------------------------------------------

    [Fact]
    public async Task AFolderOpeningAsksTheStoreAloneAboutBothTokens()
    {
        var asked = new List<string>();
        var states = new DeployTokenStates((folder, arguments) =>
        {
            asked.Add(folder + " " + string.Join(" ", arguments));
            return Task.FromResult<DeployTokenAnswer?>(asked.Count == 1 ? Said(true, DeployTokenAnswer.NotCheckedWord) : Said(false, "notSaved"));
        });
        int told = 0;
        states.Changed += () => told++;
        await states.ReadAsync("F");
        Assert.Equal(new[] { "F --token saved --target cloudflare", "F --token saved --target netlify" }, asked);
        Assert.Equal(new SavedDeployTokens(State.Saved, State.NotSaved), states.Tokens);
        Assert.Equal(2, told);
    }

    /// <summary>A reading begun before Settings gave an answer never lands on top of it.</summary>
    [Fact]
    public async Task AnAnswerFromSettingsWinsOverAnEarlierReading()
    {
        var late = new TaskCompletionSource<DeployTokenAnswer?>();
        var states = new DeployTokenStates((_, _) => late.Task);
        var reading = states.ReadAsync("F");
        states.Learn(Said(true, "accepted"), DeployTokenDestination.Cloudflare);
        late.SetResult(Said(false, "notSaved"));
        await reading;
        Assert.Equal(State.Saved, states.Tokens.Cloudflare);
    }

    [Theory]
    [InlineData(true, "notChecked", State.Refused, State.Refused)]     // the store takes back no refusal
    [InlineData(true, "notChecked", State.NotSaved, State.Saved)]
    [InlineData(true, "accepted", State.Refused, State.Saved)]
    [InlineData(false, "notSaved", State.Refused, State.NotSaved)]
    [InlineData(true, "unheard", State.NotSaved, State.Unknown)]       // there, whatever the service would say
    [InlineData(false, "unheard", State.NotSaved, State.NotSaved)]     // the store did not answer
    [InlineData(true, "unheard", State.Saved, State.Saved)]
    [InlineData(false, "refused", State.Saved, State.Saved)]           // a refused paste
    public void WhatIsKnownAfterAnAnswer(bool saved, string answer, State before, State after) =>
        Assert.Equal(after, DeployTokenStates.StateAfter(Said(saved, answer, answer == "refused" ? "tokenRefused" : null), before));

    /// <summary>No unit test reads this PC's own token store.</summary>
    [Fact]
    public async Task TheSharedOneAsksNobodyUntilTheAppStarts()
    {
        await DeployTokenStates.Shared.ReadAsync(ContractLoader.RepositoryRoot);
        Assert.Equal(SavedDeployTokens.Unknown, DeployTokenStates.Shared.Tokens);
    }

    // ---- The launcher -------------------------------------------------------

    [Fact]
    public void APastedTokenIsNeverAnArgumentNorInTheEnvironment()
    {
        var arguments = DeployTokenLauncher.Arguments("save", DeployTokenDestination.Cloudflare, " 0123456789abcdef0123456789abcdef ", useAnyway: true);
        Assert.Equal(new[] { "--token", "save", "--target", "cloudflare", "--account", "0123456789abcdef0123456789abcdef", "--use-anyway" }, arguments);
        Assert.Equal(new[] { "--token", "status", "--target", "netlify" }, DeployTokenLauncher.Arguments("status", DeployTokenDestination.Netlify, "0123"));
        var start = DeployTokenLauncher.StartInfo(Path.GetTempPath(), arguments);
        Assert.True(start.RedirectStandardInput);
        Assert.True(start.CreateNoWindow);
        Assert.Empty(start.StandardInputEncoding!.GetPreamble());
        Assert.Equal(arguments, start.ArgumentList.Skip(start.ArgumentList.Count - arguments.Count));
    }

    // ---- The rows -------------------------------------------------------------

    [Fact]
    public void WhatTheRowsOfferFollowsWhatIsKnown()
    {
        var panel = Panel();
        Assert.False(panel.CanChange);   // nobody knows yet whether there is one
        Assert.False(panel.CanRemove);
        Assert.False(panel.HasNoToken);

        _states.Learn(Said(false, "notSaved"), DeployTokenDestination.Cloudflare);
        Assert.True(panel.HasNoToken);
        Assert.False(panel.ShowsTheStatusLine);

        _states.Learn(Said(true, DeployTokenAnswer.NotCheckedWord), DeployTokenDestination.Cloudflare);
        Assert.True(panel.CanChange && panel.CanRemove && panel.ShowsTheStatusLine);
    }

    [Fact]
    public async Task WithNoWorkingFolderNothingIsAskedAndNothingCanBePressed()
    {
        _folder = null;
        var panel = Panel();
        await panel.CheckAsync();
        Assert.Equal(DeployTokenWording.StatusNoWorkingFolder, panel.StatusLine(DateTimeOffset.Now, TimeZoneInfo.Utc));
        Assert.False(panel.CanAdd || panel.CanChange || panel.CanRemove);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task ACheckTeachesTheDeployButtonsAndKeepsTheEndDate()
    {
        _answers.Enqueue(Said(true, "accepted", endsOn: "2027-07-01T00:00:00Z"));
        await Panel().CheckAsync();
        Assert.Equal(State.Saved, _states.Tokens.Cloudflare);
        Assert.Equal("2027-07-01T00:00:00Z", _own.Settings.CloudflareTokenEndsOn);
    }

    [Fact]
    public async Task ACheckBegunBeforeASaveIsNotShownAfterIt()
    {
        var late = new TaskCompletionSource<DeployTokenAnswer?>();
        var panel = new DeployTokenPanel(DeployTokenDestination.Netlify, _own.Settings, _states, () => _folder,
            (_, arguments, _) => arguments[1] == "status" ? late.Task : Task.FromResult<DeployTokenAnswer?>(Said(true, "accepted")));
        var check = panel.CheckAsync();
        panel.BeginChange();
        await panel.SaveAsync(Paste);
        late.SetResult(Said(false, "notSaved"));
        await check;
        Assert.True(panel.HasSavedToken);
        Assert.Equal(State.Saved, _states.Tokens.Netlify);
    }

    [Fact]
    public async Task ASavedPasteClosesTheBoxIsForgottenAndIsOnTheTrailByItsServiceOnly()
    {
        _answers.Enqueue(Said(true, "accepted"));
        var panel = Panel();
        panel.BeginChange();
        await panel.SaveAsync(Paste);
        Assert.Equal(Paste, _asked.Single().Input);
        Assert.DoesNotContain(_asked.Single().Arguments, argument => argument.Contains(Paste));
        Assert.False(panel.IsShowingChange);
        Assert.Equal("", panel.PasteForTheBox);
        Assert.Contains("changed the Cloudflare token", Trail());
        Assert.DoesNotContain(Paste, Trail());
    }

    /// <summary>A refused paste stays in the box, marked, and says nothing about the token already saved.</summary>
    [Fact]
    public async Task ARefusedPasteIsMarkedAndTakesNothingAway()
    {
        _states.Learn(Said(true, "accepted"), DeployTokenDestination.Cloudflare);
        _answers.Enqueue(Said(false, "refused", "tokenRefused"));
        var panel = Panel();
        panel.BeginChange();
        await panel.SaveAsync(Paste);
        Assert.Equal(DeployTokenWording.ProblemTokenRefusedCloudflare, panel.SheetProblem);
        Assert.True(panel.SheetProblemIsTheToken && panel.IsShowingChange && panel.HasSavedToken);
        Assert.Equal(Paste, panel.PasteForTheBox);
        Assert.Equal(State.Saved, _states.Tokens.Cloudflare);
        Assert.Contains("a new Cloudflare token was not saved: tokenRefused", Trail());
        Assert.DoesNotContain(Paste, Trail());
    }

    [Fact]
    public async Task UseTheNewTokenSendsTheSamePasteWithoutTheCheck()
    {
        _answers.Enqueue(Said(false, "refused", "tokenCannotReachSites", unreachable: ["ICS3U/1", "ICS3U/2"]));
        _answers.Enqueue(Said(true, "accepted"));
        var panel = Panel();
        panel.BeginChange();
        await panel.SaveAsync(Paste);
        Assert.NotNull(panel.Question);
        await panel.UseAnywayAsync();
        Assert.Contains("--use-anyway", _asked[1].Arguments);
        Assert.Equal(Paste, _asked[1].Input);
        Assert.Contains("though it cannot reach 2 class website(s)", Trail());
    }

    [Theory]
    [InlineData(true, "tokenCannotReachSites", "kept the old Cloudflare token")]
    [InlineData(false, "tokenCannotReachSites", "was not saved: tokenCannotReachSites")]
    [InlineData(true, "sitesNotChecked", "was not saved: sitesNotChecked")]
    public async Task CancelOnTheQuestionChangesNothingAndSaysWhich(bool hadOne, string problem, string line)
    {
        _states.Learn(hadOne ? Said(true, "accepted") : Said(false, "notSaved"), DeployTokenDestination.Cloudflare);
        _answers.Enqueue(Said(false, "refused", problem, unreachable: ["ICS3U/1"], notChecked: ["ICS3U/1"]));
        var panel = Panel();
        panel.BeginChange();
        await panel.SaveAsync(Paste);
        panel.KeepTheOldToken();
        panel.EndChange();
        Assert.Contains(line, Trail());
        Assert.Equal("", panel.PasteForTheBox);
        Assert.Single(_asked);
    }

    [Fact]
    public async Task RemoveTakesTheEndDateWithItAndGreysDeploy()
    {
        _own.Settings.CloudflareTokenEndsOn = "2027-07-01T00:00:00Z";
        _answers.Enqueue(Said(false, "notSaved"));
        var panel = Panel();
        await panel.RemoveAsync();
        Assert.True(panel.HasNoToken);
        Assert.Equal("", _own.Settings.CloudflareTokenEndsOn);
        Assert.Equal(State.NotSaved, _states.Tokens.Cloudflare);
        Assert.Contains("removed the Cloudflare token", Trail());
    }

    // ---- What the views do, read from the source ------------------------------

    private static string View(string file) => File.ReadAllText(Path.Combine(
        ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>The store is asked before the first "is it free?", so nothing waits between that and the claim.</summary>
    [Fact]
    public void TheWindowsDeployReadsTheStoreBeforeItAsksWhetherTheCourseIsFree()
    {
        string source = View("SectionDetailView.xaml.cs");
        int start = source.IndexOf("private async Task<string?> DeployAsync(", StringComparison.Ordinal);
        int read = source.IndexOf("await ReadTheTokenStoreAsync()", start, StringComparison.Ordinal);
        int free = source.IndexOf("if (DeployIsUnderWay) return outcomeMessage;", start, StringComparison.Ordinal);
        int claim = source.IndexOf("run.Runner.ClaimConsole()", start, StringComparison.Ordinal);
        Assert.True(start > 0 && read > start && free > read && claim > free, $"{start} {read} {free} {claim}");
        Assert.DoesNotContain("ReadTheTokenStoreAsync", source[free..claim]);
    }

    /// <summary>A missing account opens nothing: its refusal is returned before the dialog a folder's has.</summary>
    [Fact]
    public void NothingPopsUpForAMissingAccount()
    {
        string source = View("SectionDetailView.xaml.cs");
        int account = source.IndexOf("if (need is not null && problem == need.AsText)", StringComparison.Ordinal);
        int returned = source.IndexOf("return problem;", account, StringComparison.Ordinal);
        Assert.True(account > 0 && returned > account);
        Assert.DoesNotContain("Dialog", source[account..returned]);
    }
}
