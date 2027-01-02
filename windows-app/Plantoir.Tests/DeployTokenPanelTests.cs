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
            if (state == State.CannotUseAccount) states.Learn(Said(true, "refused", "tokenCannotUseAccount"), destination);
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

    /// <summary>Ruling 321.2: the account named is the one in the website's own record.</summary>
    [Fact]
    public async Task TheGitHubQuestionNamesTheAccountTheWebsiteWasMadeWith()
    {
        string root = Path.Combine(Path.GetTempPath(), "plantoir-tests", "token-account-" + Guid.NewGuid().ToString("N"));
        string records = Path.Combine(root, "courses", "ICS3U", ".github_sites");
        Directory.CreateDirectory(records);
        try
        {
            File.WriteAllText(Path.Combine(records, "section2.json"), "{\n  \"name\": \"ics3u-s2-2026\",\n  \"owner\": \"quillfeather\",\n  \"id\": 9\n}\n");
            _folder = root;
            _answers.Enqueue(Said(false, "accepted", "tokenCannotReachSites", unreachable: ["ICS3U/2"]));
            DeployTokenPanel panel = Panel(DeployTokenDestination.GitHub);
            panel.BeginChange();
            await panel.SaveAsync(Paste);
            Assert.NotNull(panel.Question);
            FactsQuestionRow whatToDo = panel.Question.Rows[^1];
            Assert.Equal(DeployTokenWording.WhatToDoLabel, whatToDo.Label);
            Assert.Contains("sign in to GitHub as quillfeather,", whatToDo.Value);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    // ---- What is kept -------------------------------------------------------

    [Fact]
    public async Task AFolderOpeningAsksTheStoreAloneAboutEveryToken()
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
        Assert.Equal(new[] { "F --token saved --target cloudflare", "F --token saved --target netlify", "F --token saved --target github" }, asked);
        Assert.Equal(new SavedDeployTokens(State.Saved, State.NotSaved, State.NotSaved), states.Tokens);
        Assert.Equal(3, told);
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

    /// <summary>One program is started for each service the course uses, all at once, and none for a folder.</summary>
    [Fact]
    public async Task OnlyTheServicesACourseUsesAreAskedAboutAndTogether()
    {
        var asked = new List<string>();
        var late = new TaskCompletionSource<DeployTokenAnswer?>();
        var states = new DeployTokenStates((_, arguments) => { asked.Add(arguments[^1]); return late.Task; });
        static CourseConfiguration.DeployDestination To(string type) => new(type, "");

        var reading = states.ReadAsync("F", DeployTokenStates.ServicesOf([To("cloudflare_pages"), To("local_folder"), To("netlify")]));
        Assert.Equal(new[] { "cloudflare", "netlify" }, asked);   // both begun, neither answered
        late.SetResult(Said(false, "notSaved"));
        await reading;
        Assert.Equal(new SavedDeployTokens(State.NotSaved, State.NotSaved), states.Tokens);

        asked.Clear();
        await states.ReadAsync("F", DeployTokenStates.ServicesOf([To("netlify")]));
        Assert.Equal(new[] { "netlify" }, asked);
        Assert.Empty(DeployTokenStates.ServicesOf([To("local_folder")]));
    }

    /// <summary>Two readings overlap and the older one answers last.</summary>
    [Fact]
    public async Task ASlowReadingNeverLandsOnANewerOne()
    {
        var answers = new Queue<TaskCompletionSource<DeployTokenAnswer?>>([new(), new()]);
        var (older, newer) = (answers.First(), answers.Last());
        var states = new DeployTokenStates((_, _) => answers.Dequeue().Task);
        var first = states.ReadAsync("F", [DeployTokenDestination.Netlify]);
        var second = states.ReadAsync("F", [DeployTokenDestination.Netlify]);
        newer.SetResult(Said(false, "notSaved"));
        await second;
        older.SetResult(Said(true, DeployTokenAnswer.NotCheckedWord));
        await first;
        Assert.Equal(State.NotSaved, states.Tokens.Netlify);
    }

    [Theory]
    [InlineData(true, "notChecked", State.Refused, State.Refused)]     // the store takes back no refusal
    [InlineData(true, "notChecked", State.CannotUseAccount, State.CannotUseAccount)]
    [InlineData(true, "notChecked", State.NotSaved, State.Saved)]
    [InlineData(true, "accepted", State.Refused, State.Saved)]
    [InlineData(false, "notSaved", State.Refused, State.NotSaved)]
    [InlineData(true, "unheard", State.NotSaved, State.Unknown)]       // there, whatever the service would say
    [InlineData(false, "unheard", State.NotSaved, State.NotSaved)]     // the store did not answer
    [InlineData(true, "unheard", State.Saved, State.Saved)]
    [InlineData(false, "refused", State.Saved, State.Saved)]           // a refused paste
    public void WhatIsKnownAfterAnAnswer(bool saved, string answer, State before, State after) =>
        Assert.Equal(after, DeployTokenStates.StateAfter(Said(saved, answer, answer == "refused" ? "tokenRefused" : null), before));

    /// <summary>
    /// Ruling 209: what is remembered across a quit, from the contract's own
    /// cases. Opening the app again is new states on the settings as the file
    /// holds them.
    /// </summary>
    [Fact]
    public void WhatIsRememberedAcrossAQuit()
    {
        var remembered = ContractLoader.LoadJson("shared-rules.json")["deployTokens"]!["deployGreyed"]!["remembered"]!;
        var cases = remembered["cases"]!.AsArray();
        Assert.True(cases.Count >= 17);
        foreach (var c in cases)
        {
            string name = (string)c!["name"]!;
            var destination = Enum.Parse<DeployTokenDestination>((string)c["service"]!, ignoreCase: true);
            var other = destination == DeployTokenDestination.Cloudflare ? DeployTokenDestination.Netlify : DeployTokenDestination.Cloudflare;
            var settings = new AppSettings();
            DeployTokenStates Opened()
            {
                settings = Newtonsoft.Json.JsonConvert.DeserializeObject<AppSettings>(Newtonsoft.Json.JsonConvert.SerializeObject(settings))!;
                var opened = new DeployTokenStates((_, _) => Task.FromResult<DeployTokenAnswer?>(null));
                opened.RememberIn(new KeptTokenStates(() => settings, write => write()));
                return opened;
            }
            string Kept(DeployTokenDestination service) =>
                service == DeployTokenDestination.Cloudflare ? settings.CloudflareTokenNotWorking : settings.NetlifyTokenNotWorking;

            var states = Opened();
            foreach (var step in c["steps"]!.AsArray())
            {
                if (step is System.Text.Json.Nodes.JsonObject said)
                    states.Learn(Said((bool)said["saved"]!, (string)said["answer"]!, (string?)said["problem"]), destination);
                else if ((string)step! == "quit") states = Opened();
                else
                {
                    Assert.Equal("accountIDChanged", (string)step!);
                    states.AccountIdChanged();
                }
            }
            string expected = (string)c["expect"]!;
            Assert.True(Enum.Parse<State>(expected, ignoreCase: true) == states.Tokens.StateOf(destination), $"{name}: {states.Tokens.StateOf(destination)}");
            bool isKept = remembered["words"]!.AsArray().Any(word => (string)word! == expected);
            Assert.True(Kept(destination) == (isKept ? expected : ""), $"{name}: kept \"{Kept(destination)}\"");
            Assert.Equal("", Kept(other));
        }
    }

    /// <summary>An assistant's own process reads what the app has learned since, and writes nothing.</summary>
    [Fact]
    public async Task AProcessThatOnlyReadsBeginsEachReadingFromWhatIsKept()
    {
        var settings = new AppSettings { NetlifyTokenNotWorking = "refused" };
        DeployTokenAnswer answer = Said(true, DeployTokenAnswer.NotCheckedWord);
        var states = new DeployTokenStates((_, _) => Task.FromResult<DeployTokenAnswer?>(answer));
        states.RememberIn(new KeptTokenStates(() => settings, writing: null));
        await states.ReadAsync("F");
        Assert.Equal(new SavedDeployTokens(State.Saved, State.Refused, State.Saved), states.Tokens);

        settings = new AppSettings { CloudflareTokenNotWorking = "cannotUseAccount" };
        await states.ReadAsync("F");
        Assert.Equal(new SavedDeployTokens(State.CannotUseAccount, State.Saved, State.Saved), states.Tokens);

        answer = Said(false, "notSaved");
        await states.ReadAsync("F");
        Assert.Equal(new SavedDeployTokens(State.NotSaved, State.NotSaved, State.NotSaved), states.Tokens);
        Assert.Equal("cannotUseAccount", settings.CloudflareTokenNotWorking);
    }

    /// <summary>A write that waited for the app's thread keeps what is known by then, not what was known when it was asked for.</summary>
    [Fact]
    public void AWriteThatWaitedNeverPutsBackSomethingOlder()
    {
        var settings = new AppSettings();
        var waiting = new Queue<Action>();
        var states = new DeployTokenStates((_, _) => Task.FromResult<DeployTokenAnswer?>(null));
        states.RememberIn(new KeptTokenStates(() => settings, waiting.Enqueue));
        states.Learn(Said(false, "notSaved"), DeployTokenDestination.Netlify);
        states.Learn(Said(true, "refused", "tokenRefused"), DeployTokenDestination.Netlify);
        var (older, newer) = (waiting.Dequeue(), waiting.Dequeue());
        newer();
        older();
        Assert.Equal("refused", settings.NetlifyTokenNotWorking);
    }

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

    /// <summary>A folder a program was started in cannot be renamed or moved in File Explorer until it ends.</summary>
    [Fact]
    public void AskingAboutATokenHoldsNoWorkingFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "RecentB");
        var start = DeployTokenLauncher.StartInfo(folder, DeployTokenLauncher.Arguments("saved", DeployTokenDestination.Netlify, ""));
        Assert.Equal(Environment.SystemDirectory, start.WorkingDirectory);
        Assert.Contains(Path.Combine(folder, DeployCommand.ScriptName), start.ArgumentList);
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
        Assert.Equal("", _own.Settings.GitHubTokenEndsOn);
    }

    /// <summary>#1275: a check of GitHub's token keeps its date, and no token takes it away.</summary>
    [Fact]
    public async Task ACheckOfGitHubsTokenKeepsItsEndDate()
    {
        _own.Settings.CloudflareTokenEndsOn = "2027-07-01T00:00:00Z";
        var panel = new DeployTokenPanel(DeployTokenDestination.GitHub, _own.Settings, _states, () => _folder,
            (_, arguments, _) => Task.FromResult<DeployTokenAnswer?>(arguments[1] == "remove" ? Said(false, "notSaved") : Said(true, "accepted", endsOn: "2027-07-31T04:00:00Z")));
        await panel.CheckAsync();
        Assert.Equal("2027-07-31T04:00:00Z", _own.Settings.GitHubTokenEndsOn);
        await panel.RemoveAsync();
        Assert.Equal("", _own.Settings.GitHubTokenEndsOn);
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

    /// <summary>
    /// While a token is being removed the row says a check is under way and
    /// nothing can be pressed; a check begun before it, or asked for during it
    /// (leaving a changed Account ID box), never says "Connected" after it.
    /// </summary>
    [Fact]
    public async Task ARemovalUnderWayIsShownAndItsAnswerIsTheLastWord()
    {
        _states.Learn(Said(true, "accepted"), DeployTokenDestination.Cloudflare);
        var check = new TaskCompletionSource<DeployTokenAnswer?>();
        var removal = new TaskCompletionSource<DeployTokenAnswer?>();
        var asked = new List<string>();
        var panel = new DeployTokenPanel(DeployTokenDestination.Cloudflare, _own.Settings, _states, () => _folder,
            (_, arguments, _) => { asked.Add(arguments[1]); return arguments[1] == "remove" ? removal.Task : check.Task; });
        var checking = panel.CheckAsync();
        var removing = panel.RemoveAsync();
        Assert.Equal(DeployTokenPanel.StatusKind.Checking, panel.Status);
        Assert.False(panel.CanRemove || panel.CanChange || panel.CanAdd);
        // Not awaited before the look at what was asked: a check that did begin waits for an answer given further down.
        var askedForDuringIt = panel.CheckAsync();
        Assert.Equal(new[] { "status", "remove" }, asked);
        await askedForDuringIt;

        removal.SetResult(Said(false, "notSaved"));
        await removing;
        check.SetResult(Said(true, "accepted", endsOn: "2027-07-01T00:00:00Z"));
        await checking;
        Assert.True(panel.HasNoToken && panel.CanAdd);
        Assert.Equal("", _own.Settings.CloudflareTokenEndsOn);
        Assert.Equal(State.NotSaved, _states.Tokens.Cloudflare);
    }

    /// <summary>A row that says "Connected" stops saying so as soon as the removal begins, not when it ends.</summary>
    [Fact]
    public async Task ARemovalOfAConnectedTokenNoLongerSaysConnected()
    {
        var removal = new TaskCompletionSource<DeployTokenAnswer?>();
        var panel = new DeployTokenPanel(DeployTokenDestination.Cloudflare, _own.Settings, _states, () => _folder,
            (_, arguments, _) => arguments[1] == "remove" ? removal.Task : Task.FromResult<DeployTokenAnswer?>(Said(true, "accepted")));
        await panel.CheckAsync();
        Assert.True(panel.IsConnected(DateTimeOffset.UtcNow, TimeZoneInfo.Utc));

        var removing = panel.RemoveAsync();
        Assert.Equal(DeployTokenPanel.StatusKind.Checking, panel.Status);
        Assert.False(panel.IsConnected(DateTimeOffset.UtcNow, TimeZoneInfo.Utc));

        removal.SetResult(Said(false, "notSaved"));
        await removing;
        Assert.True(panel.HasNoToken);
    }

    /// <summary>A removal the launcher does not confirm is not called one.</summary>
    [Fact]
    public async Task ARemovalThatGotNoAnswerKeepsTheTokenOnShow()
    {
        _states.Learn(Said(true, "accepted"), DeployTokenDestination.Cloudflare);
        _answers.Enqueue(null);
        var panel = Panel();
        await panel.RemoveAsync();
        Assert.True(panel.HasSavedToken && panel.CanRemove);
        Assert.Equal(State.Saved, _states.Tokens.Cloudflare);
        Assert.DoesNotContain("removed", Trail());
    }

    /// <summary>Try Again changes nothing and takes Enter; Use the New Token, which moves links, never does (#925).</summary>
    [Theory]
    [InlineData("sitesNotChecked", true)]
    [InlineData("tokenCannotReachSites", false)]
    public async Task OnlyTryAgainTakesEnter(string problem, bool takesEnter)
    {
        _answers.Enqueue(Said(false, "refused", problem, unreachable: ["ICS3U/1"], notChecked: ["ICS3U/1"]));
        var panel = Panel();
        Assert.False(panel.TheGoAheadChangesNothing);
        panel.BeginChange();
        await panel.SaveAsync(Paste);
        Assert.Equal(takesEnter, panel.TheGoAheadChangesNothing);
        Assert.Equal(takesEnter, panel.Question!.Action == DeployTokenWording.TryAgainButton);

        string rows = View("DeployTokenRows.cs");
        Assert.Contains("bool canTryAgain = _panel.TheGoAheadChangesNothing;", rows);
        Assert.Contains("if (canTryAgain) DialogButtons.GoAheadChangesNothing(dialog);", rows);
        Assert.Matches(@"GoAheadChangesNothing\(ContentDialog dialog\)\s*\{\s*AskedWithNoDefault\.Remove\(dialog\);\s*dialog\.DefaultButton = ContentDialogButton\.Primary;", View("DialogButtons.cs"));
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

    /// <summary>A press is seen at once: the ring takes the icon's place on Deploy before the store is asked.</summary>
    [Fact]
    public void APressOfDeployShowsAtOnceThatItWasHeard()
    {
        string source = View("SectionDetailView.xaml.cs");
        Assert.Matches(@"_isReadingTheTokens = true;\s*RefreshChrome\(\);\s*try \{ await ReadTheTokenStoreAsync\(\); \}", source);
        Assert.Contains("DeployRing.IsActive = _isReadingTheTokens;", source);
        Assert.Contains("DeployRing.Visibility = _isReadingTheTokens ? Visibility.Visible : Visibility.Collapsed;", source);
        Assert.Contains("x:Name=\"DeployRing\"", View("SectionDetailView.xaml"));
    }

    /// <summary>The paste window's keyboard starts in the token box, and no link can take it while a token is checked.</summary>
    [Fact]
    public void ThePasteWindowsKeyboardStartsInTheTokenBox()
    {
        string rows = View("DeployTokenRows.cs");
        Assert.Contains("await ShowWithTheFirstFocusInAsync(dialog, box);", rows);
        Assert.Contains("args.TrySetNewFocusedElement(box)", rows);
        Assert.Contains("foreach (HyperlinkButton link in links) link.IsEnabled = !saving;", rows);
        Assert.Contains("else box.Focus(FocusState.Programmatic);", rows);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(rows, @"FocusManager\.\w+ \+=").Count);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(rows, @"FocusManager\.\w+ -=").Count);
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
