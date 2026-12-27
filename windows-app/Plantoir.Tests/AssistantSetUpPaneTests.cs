using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models.SetUp;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// Settings, Other Assistants (#903) against a stand-in engine: every state the
/// contract names shows the contract's sentence and buttons
/// (<c>app-rules.json</c>, <c>outsideAgents.setUp</c>), and each button asks the
/// engine for the one thing it says. Nothing is set up and no program is run.
/// </summary>
public class AssistantSetUpPaneTests
{
    private static JsonNode SetUp => ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["setUp"]!;
    private static string Word(string key) => (SetUp["wording"]![key] ?? SetUp["onWindows"]!["wording"]![key])!.ToString();

    private static string Source(params string[] place) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", .. place])).Replace("\r\n", "\n");

    /// <summary>An engine that is in whatever state it is told, and writes down what it was asked.</summary>
    private sealed class StandIn : IAssistantSetUps
    {
        public readonly Dictionary<string, AssistantSetUpState> States = [];
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Asked = new();
        public bool SetsUp = true, Removes = true, Throws;

        public event Action? Changed;
        public void TellThePane() => Changed?.Invoke();

        public AssistantSetUpState StateOf(AssistantSetUpAgent agent) => States.GetValueOrDefault(agent.Key);
        public string LineFor(AssistantSetUpAgent agent) => AssistantSetUpWording.Filled(AssistantSetUpWording.LineFor(StateOf(agent)), agent);
        public string? WaitingLineFor(AssistantSetUpAgent agent) => SetsUp ? null : "waits";
        public bool CanSetUp(AssistantSetUpAgent agent) => SetsUp;
        public bool CanRemove(AssistantSetUpAgent agent) => Removes;
        public void Refresh() => Asked.Enqueue("look");
        public Task<bool> SetUpAsync(AssistantSetUpAgent agent)
        {
            Asked.Enqueue("set up " + agent.Key);
            return Throws ? throw new IOException("made up") : Task.FromResult(true);
        }
        public void Stop(AssistantSetUpAgent agent) => Asked.Enqueue("stop " + agent.Key);
        public void SignIn(AssistantSetUpAgent agent) => Asked.Enqueue("sign in " + agent.Key);
        public Task CheckAgainAsync(AssistantSetUpAgent agent) { Asked.Enqueue("check " + agent.Key); return Task.CompletedTask; }
        public Task<bool> RemoveAsync(AssistantSetUpAgent agent) { Asked.Enqueue("remove " + agent.Key); return Task.FromResult(true); }
    }

    /// <summary>The buttons of each state, by the contract's keys: the mac's <c>buttons(for:in:)</c>.</summary>
    private static readonly Dictionary<string, string[]> ButtonKeys = new()
    {
        ["notSetUp"] = ["setUpButton"],
        ["setUpElsewhere"] = [],
        ["recordUnreadable"] = ["showMeHowButton"],
        ["downloading"] = ["stopButton"],
        ["checking"] = ["stopButton"],
        ["failedNoConnection"] = ["tryAgainButton", "showMeHowButton"],
        ["failedNotFromMaker"] = ["tryAgainButton", "showMeHowButton"],
        ["failedNotAsPublished"] = ["tryAgainButton", "showMeHowButton"],
        ["failedOther"] = ["tryAgainButton", "showMeHowButton"],
        ["failedTookTooLong"] = ["tryAgainButton", "showMeHowButton"],
        ["stopped"] = ["tryAgainButton", "showMeHowButton"],
        ["interrupted"] = ["tryAgainButton", "showMeHowButton"],
        ["installedSignedOut"] = ["signInButton", "checkAgainButton", "removeButton"],
        ["signingIn"] = ["checkAgainButton", "signInAgainButton", "removeButton"],
        ["signInNotConfirmed"] = ["signInAgainButton", "checkAgainButton", "removeButton"],
        ["readySignedIn"] = ["removeButton"],
        ["readySignInFinished"] = ["removeButton"],
    };

    [Fact]
    public void EveryStateOfTheContractShowsItsSentenceAndItsButtons()
    {
        var named = SetUp["stateCases"]!["cases"]!.AsArray().Concat(SetUp["onWindows"]!["stateCases"]!.AsArray()).Select(one => one!["expect"]!.ToString()).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(named, ButtonKeys.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, buttons) in ButtonKeys)
            foreach (AssistantSetUpAgent agent in AssistantSetUpPane.Agents)
            {
                var engine = new StandIn { States = { [agent.Key] = Enum.Parse<AssistantSetUpState>(key, ignoreCase: true) } };
                AssistantSetUpRow row = AssistantSetUpPane.RowFor(engine, agent);
                Assert.Equal(Word(key).Replace("{tool}", agent.DisplayName).Replace("{maker}", agent.Maker).Replace("{menuItem}", agent.MenuItem), row.Line);
                Assert.Equal(buttons.Select(Word), row.Buttons.Select(button => button.Title));
                Assert.All(row.Buttons, button => Assert.True(button.IsEnabled));
                Assert.Equal(key is "downloading" or "checking", row.IsUnderWay);   // a set-up already under way as the pane opens
                Assert.Null(row.WaitingLine);
            }
    }

    /// <summary><c>oneAtATime</c>: Set Up, Try Again and Remove are greyed while they cannot work; nothing else is.</summary>
    [Fact]
    public void WhatCannotWorkIsGreyedAndStillDrawn()
    {
        foreach (string key in ButtonKeys.Keys)
        {
            AssistantSetUpAgent agent = AssistantSetUp.Codex;
            var engine = new StandIn { SetsUp = false, Removes = false, States = { [agent.Key] = Enum.Parse<AssistantSetUpState>(key, ignoreCase: true) } };
            AssistantSetUpRow row = AssistantSetUpPane.RowFor(engine, agent);
            Assert.Equal(ButtonKeys[key].Length, row.Buttons.Count);
            foreach (AssistantSetUpButtonShown shown in row.Buttons)
                Assert.Equal(shown.Button is not (AssistantSetUpButton.SetUp or AssistantSetUpButton.TryAgain or AssistantSetUpButton.Remove), shown.IsEnabled);
            Assert.Equal("waits", row.WaitingLine);
        }
    }

    /// <summary>The real engine is what the pane is handed, and a row of it is the contract's too.</summary>
    [Fact]
    public void TheEngineIsWhatThePaneAsks()
    {
        string root = RunOwnedTempFolders.Create("plantoir-set-up-pane-");
        IAssistantSetUps engine = new AssistantSetUpCentre(
            new SetUpPlaces(Path.Combine(root, "home"), Path.Combine(root, "roaming"), "teacher", Path.Combine(root, "state"), root),
            new LiveSetUpWorld(), _ => false, _ => false, _ => { }, settleIsPending: true);
        AssistantSetUpRow row = AssistantSetUpPane.RowFor(engine, AssistantSetUp.Claude);
        Assert.Equal(Word("notSetUp"), row.Line);
        Assert.False(Assert.Single(row.Buttons).IsEnabled);   // the launch's settle has not run
    }

    /// <summary><c>whereItIsOffered</c>: GitHub Copilot first, as on the mac.</summary>
    [Fact]
    public void EveryAssistantHasARowInTheContractsOrder()
    {
        Assert.Equal(SetUp["agents"]!.AsArray().Select(agent => agent!["key"]!.ToString()), AssistantSetUpPane.Agents.Select(agent => agent.Key));
        Assert.Equal(["copilot", "claude", "codex"], AssistantSetUpPane.Agents.Select(agent => agent.Key));
    }

    [Fact]
    public void TheConfirmationIsTheContracts()
    {
        foreach (AssistantSetUpAgent agent in AssistantSetUp.Agents)
        {
            string Said(string key) => Word(key).Replace("{tool}", agent.DisplayName).Replace("{maker}", agent.Maker);
            AssistantSetUpConfirmation words = AssistantSetUpPane.ConfirmationFor(agent);
            Assert.Equal((Said("confirmTitle"), Said("confirmBody"), Said("confirmPlansLink")), (words.Title, words.Body, words.PlansLink));
            Assert.Equal(agent.PlansPage, words.PlansPage);
            Assert.Equal(agent.Key == "copilot" ? "https://plantoir.app/help/windows/github-education.html" : null, words.EducationPage?.AbsoluteUri);
        }
        Assert.Equal(SetUp["helpAnchor"]!.ToString(), AssistantSetUp.HelpAnchor);
    }

    [Fact]
    public async Task EachButtonAsksTheEngineForItsOneThing()
    {
        var engine = new StandIn();
        int looks = 0;
        var presses = new AssistantSetUpPresses(engine, () => looks++, problem => Assert.Fail(problem));
        AssistantSetUpAgent claude = AssistantSetUp.Claude;
        await presses.PressAsync(AssistantSetUpButton.Stop, claude);
        await presses.PressAsync(AssistantSetUpButton.SignIn, claude);
        await presses.PressAsync(AssistantSetUpButton.SignInAgain, claude);
        await presses.PressAsync(AssistantSetUpButton.CheckAgain, claude);
        await presses.LookAgainAsync();
        Assert.Equal(0, looks);
        await presses.SetUpAsync(claude);
        Assert.Equal(1, looks);
        await presses.RemoveAsync(claude);
        Assert.Equal(2, looks);   // Revise With follows a set-up and a Remove
        Assert.Equal(["stop claude", "sign in claude", "sign in claude", "check claude", "look", "set up claude", "remove claude"], engine.Asked);
    }

    /// <summary>Set Up, Try Again and Remove ask first: a press of one alone never reaches the engine.</summary>
    [Fact]
    public async Task AButtonThatAsksFirstNeverReachesTheEngineByItself()
    {
        var engine = new StandIn();
        var problems = new List<string>();
        var presses = new AssistantSetUpPresses(engine, () => { }, problems.Add);
        foreach (var button in new[] { AssistantSetUpButton.SetUp, AssistantSetUpButton.TryAgain, AssistantSetUpButton.Remove })
            await presses.PressAsync(button, AssistantSetUp.Claude);
        Assert.Empty(engine.Asked);
        Assert.Equal(3, problems.Count);
    }

    [Fact]
    public async Task AFaultIsWrittenDownAndTheDoorsAreStillLookedAt()
    {
        int looks = 0;
        var problems = new List<string>();
        await new AssistantSetUpPresses(new StandIn { Throws = true }, () => looks++, problems.Add).SetUpAsync(AssistantSetUp.Claude);
        Assert.Equal(1, looks);
        Assert.Contains("made up", Assert.Single(problems));
    }

    [Fact]
    public void EveryLineOfTheEnginesHasItsEvent()
    {
        var named = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Where(one => (one!["why"]?.ToString() ?? "").StartsWith("#855", StringComparison.Ordinal)).Select(one => one!["event"]!.ToString()).ToList();
        Assert.Equal(9, named.Count);
        foreach (string name in named) Assert.Equal(name, ActivityTrail.KeyFor(AssistantSetUpTrail.EventFor(name)));
        Assert.Equal(new SetUpTrailLine("outside assistant set-up opened", "opened Set Up an Assistant… (from Revise With)"), AssistantSetUpPane.OpenedLine(true));
        Assert.Equal("opened Set Up an Assistant… (from the Settings pane)", AssistantSetUpPane.OpenedLine(false).Text);
    }

    /// <summary><c>whereItIsOffered</c>: last in every Revise With after a divider, whatever this PC has; #1014's rule for a row.</summary>
    [Fact]
    public void ReviseWithAlwaysEndsWithSetUpAnAssistant()
    {
        Assert.Equal(SetUp["menuItem"]!.ToString(), AssistantSetUpWording.MenuItem);
        string bar = Regex.Match(Source("Plantoir", "MainWindow.Menus.cs"), @"private void AddReviseWith\((?<body>.*?)\n    \}", RegexOptions.Singleline).Groups["body"].Value;
        Assert.EndsWith("""
                    sub.Items.Add(new MenuFlyoutSeparator());
                    Add(sub.Items, AssistantSetUpWording.MenuItem, prefix + "ReviseWithSetUpAnAssistant", null, run: SetUpAnAssistant);
                    into.Add(sub);
            """.Replace("\r\n", "\n"), bar);

        string sidebar = Source("Plantoir", "Views", "SidebarPane.xaml.cs");
        string row = Regex.Match(sidebar, @"private static MenuFlyoutSubItem ReviseWith\((?<body>.*?)\n    \}", RegexOptions.Singleline).Groups["body"].Value;
        Assert.EndsWith("sub.Items.Add(setUp);\n        return sub;", row);
        Assert.DoesNotContain("reviseItems.Count", sidebar);   // drawn on every live row

        Assert.True(AssistantSetUpPane.ReviseWithIsOffered(0, 0));
        Assert.True(AssistantSetUpPane.ReviseWithIsOffered(2, 1));
        Assert.False(AssistantSetUpPane.ReviseWithIsOffered(2, 0));
    }

    /// <summary>Quit Anyway ends a set-up before the app goes, and the next opening settles it.</summary>
    [Fact]
    public void AQuitStopsASetUpAndTheNextOpeningSettlesIt()
    {
        string app = Source("Plantoir", "App.xaml.cs");
        string quit = app[app.IndexOf("private static void QuitTime()", StringComparison.Ordinal)..];
        Assert.True(quit.IndexOf("AssistantSetUps.StopEverySetUp();", StringComparison.Ordinal) is > 0 and var stop
                    && stop < quit.IndexOf("Current.Exit();", StringComparison.Ordinal));
        Assert.Contains("await AssistantSetUps.SettleAsync()", app);
    }
}
