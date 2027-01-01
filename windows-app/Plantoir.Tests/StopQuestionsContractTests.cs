using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1009 (the mac's #988): the two stop questions, their Don't ask again
/// boxes and Settings ▸ Deploying ▸ Stopping, against
/// <c>contracts/shared-rules.json</c> → <c>stopQuestions</c>: every word,
/// every case played through <see cref="StopQuestionAsking"/>, the trail line
/// <c>activityTrail.mustRecord</c> shows, and by source scan that the panel's
/// key is a <c>KeyboardAccelerator</c> on the visible Cancel and that the
/// question says the contract's words with Stop Deploy as its default.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class StopQuestionsContractTests : IDisposable
{
    private static JsonNode Contract => ContractLoader.LoadJson("shared-rules.json")["stopQuestions"]!;

    private static string AppSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app", "Plantoir" }.Concat(parts).ToArray()))
            .Replace("\r\n", "\n");

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-1009-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string? _settingsPathBefore = AppSettings.PathOverride;

    public StopQuestionsContractTests()
    {
        Directory.CreateDirectory(_folder);
        AppSettings.PathOverride = Path.Combine(_folder, "settings.json");
    }

    public void Dispose()
    {
        AppSettings.PathOverride = _settingsPathBefore;
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    // ---- the words ---------------------------------------------------------------

    [Fact]
    public void EveryWordIsTheContracts()
    {
        var deploy = Contract["questions"]!["deploy"]!;
        Assert.Equal(deploy["title"]!.ToString(), StopQuestionWording.Title(StopQuestion.Deploy));
        Assert.Equal(deploy["message"]!.ToString(), StopQuestionWording.Message(StopQuestion.Deploy));
        Assert.Equal(deploy["stopButton"]!.ToString(), StopQuestionWording.StopButton(StopQuestion.Deploy));
        Assert.Equal(deploy["cancelButton"]!.ToString(), StopQuestionWording.CancelButton);
        Assert.Equal(deploy["settingLabel"]!.ToString(), StopQuestionWording.SettingLabel(StopQuestion.Deploy));

        var share = Contract["questions"]!["share"]!;
        Assert.Equal(share["title"]!.ToString(), StopQuestionWording.Title(StopQuestion.Share));
        Assert.Equal(share["message"]!.ToString(), StopQuestionWording.Message(StopQuestion.Share));
        Assert.Equal(share["stopButton"]!.ToString(), StopQuestionWording.StopButton(StopQuestion.Share));
        Assert.Equal(share["cancelButton"]!.ToString(), StopQuestionWording.CancelButton);
        Assert.Equal(share["settingLabel"]!.ToString(), StopQuestionWording.SettingLabel(StopQuestion.Share));

        var wording = Contract["wording"]!;
        Assert.Equal(wording["dontAskAgain"]!.ToString(), StopQuestionWording.DontAskAgain);
        Assert.Equal(wording["sectionHeader"]!.ToString(), StopQuestionWording.SectionHeader);
        // Windows has no Command-Period: its footer is windowsWording's.
        Assert.Equal(Contract["windowsWording"]!["footer"]!.ToString(), StopQuestionWording.Footer);
        Assert.DoesNotContain("Command", StopQuestionWording.Footer);
        Assert.Contains("Command-Period", wording["footer"]!.ToString());
    }

    [Fact]
    public void TheTrailLinesAreTheContractsAndTheMustRecordExample()
    {
        var trail = Contract["trail"]!;
        Assert.Equal("stop question setting changed", trail["event"]!.ToString());
        Assert.Equal("stop question setting changed", Plantoir.Core.Scripting.ActivityTrail.KeyFor(Plantoir.Core.Scripting.ActivityTrail.Event.StopQuestionSettingChanged));
        foreach (var question in new[] { StopQuestion.Deploy, StopQuestion.Share })
        {
            foreach (bool asked in new[] { true, false })
            {
                string onOrOff = trail["onOrOff"]![asked ? "true" : "false"]!.ToString();
                string label = StopQuestionWording.SettingLabel(question);
                Assert.Equal(trail["fromSettings"]!.ToString().Replace("{settingLabel}", label).Replace("{onOrOff}", onOrOff),
                             StopQuestionWording.TrailLine(question, asked, StopQuestionChangedFrom.Settings));
                Assert.Equal(trail["fromDontAskAgain"]!.ToString().Replace("{settingLabel}", label).Replace("{onOrOff}", onOrOff)
                                 .Replace("{title}", StopQuestionWording.Title(question)),
                             StopQuestionWording.TrailLine(question, asked, StopQuestionChangedFrom.DontAskAgain));
            }
        }
        var mustRecord = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(entry => entry!["event"]!.ToString() == "stop question setting changed")!;
        Assert.Null(mustRecord["appliesOn"]);
        Assert.Equal(mustRecord["line"]!.ToString(),
                     StopQuestionWording.TrailLine(StopQuestion.Deploy, false, StopQuestionChangedFrom.DontAskAgain));
    }

    // ---- the cases ---------------------------------------------------------------

    [Fact]
    public async Task EveryCaseHolds()
    {
        var cases = Contract["cases"]!.AsArray();
        Assert.True(cases.Count >= 14, $"only {cases.Count} stopQuestions cases");
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            var before = c["settingsBefore"]!;
            // A store and an Undo list of its own: never this machine's (#899 Win-33).
            using var own = new SettingsOfItsOwn(startingWith: start =>
            {
                start.AsksBeforeStoppingADeploy = before["deploy"]!.GetValue<bool>();
                start.AsksBeforeStoppingAShare = before["share"]!.GetValue<bool>();
            });
            var settings = own.Settings;
            StopQuestion? question = c["question"]?.ToString() switch
            {
                null => null,
                "deploy" => StopQuestion.Deploy,
                "share" => StopQuestion.Share,
                var other => throw new Xunit.Sdk.XunitException($"{name}: unknown question {other}"),
            };
            var written = new List<string>();
            var asking = new StopQuestionAsking(question, settings, written.Add);
            bool running = c["taskRunning"]!.GetValue<bool>();
            var steps = c["steps"]!.AsArray();
            for (int index = 0; index < steps.Count; index++)
            {
                string step = steps[index]!.ToString();
                bool stops = false;
                switch (step)
                {
                    case "pressCancel": stops = asking.PressCancel(running); break;
                    case "tickDontAskAgain": asking.DontAskAgain = true; break;
                    case "chooseStop": await asking.ChooseStop(); stops = true; break;
                    case "chooseCancel": asking.ChooseCancel(); break;
                    case "taskEnded": asking.TaskEnded(); break;
                    case "settingsTurnOn": await StopQuestionWording.SetAskedAsync(question!.Value, true, settings, StopQuestionChangedFrom.Settings, written.Add); break;
                    case "settingsTurnOff": await StopQuestionWording.SetAskedAsync(question!.Value, false, settings, StopQuestionChangedFrom.Settings, written.Add); break;
                    default: throw new Xunit.Sdk.XunitException($"{name}: unknown step {step}");
                }
                Assert.True(c["stopsAfterStep"]![index]!.GetValue<bool>() == stops, $"{name}, step {index + 1} ({step}): stops {stops}");
                Assert.True(c["asksAfterStep"]![index]!.GetValue<bool>() == asking.IsAsking, $"{name}, step {index + 1} ({step}): asking {asking.IsAsking}");
            }
            var after = c["settingsAfter"]!;
            Assert.True(after["deploy"]!.GetValue<bool>() == settings.AsksBeforeStoppingADeploy, $"{name}: the deploy's setting");
            Assert.True(after["share"]!.GetValue<bool>() == settings.AsksBeforeStoppingAShare, $"{name}: the share's setting");
            Assert.Equal(c["trail"]!.AsArray().Select(line => line!.ToString()).ToList(), written);
        }
    }

    /// <summary>
    /// <c>stopQuestions.aStoppedDeploy</c> (#1009's third review): what a
    /// stopped deploy ends as, played through the runner's own outcome (the
    /// published stamp's rule) and the one place that words it for the
    /// assistant and the window, <see cref="MultiDestinationDeployRunner.Result"/>.
    /// </summary>
    [Fact]
    public void EveryStoppedDeployCaseHolds()
    {
        var cases = Contract["aStoppedDeploy"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} aStoppedDeploy cases");
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            var legs = new List<MultiDestinationDeployRunner.Leg>();
            foreach (var entry in c["legs"]!.AsArray())
            {
                string type = entry!["type"]!.ToString();
                var destination = new CourseConfiguration.DeployDestination(type, type == "local_folder" ? @"C:\sites" : "");
                var leg = new MultiDestinationDeployRunner.Leg(destination, null);
                switch (entry["state"]!.ToString())
                {
                    case "deployed": leg.IsFinished = true; leg.Succeeded = true; break;
                    case "stoppedDuring": leg.IsFinished = true; leg.Succeeded = false; break;
                    case "notReached": break;
                    case var other: throw new Xunit.Sdk.XunitException($"{name}: unknown leg state {other}");
                }
                legs.Add(leg);
            }
            var run = new MultiDestinationDeployRunner();
            run.SetLegsForTests(legs, currentLegIndex: 0, running: false, cancelled: c["stopped"]!.GetValue<bool>());
            var outcome = run.CurrentOutcome;

            Assert.True(c["everyDestinationDeployed"]!.GetValue<bool>() == outcome.AllSucceeded, $"{name}: every destination deployed {outcome.AllSucceeded}");
            var notDeployed = new List<CourseConfiguration.DeployDestination>();
            foreach (var number in c["notDeployedTo"]!.AsArray()) notDeployed.Add(legs[number!.GetValue<int>() - 1].Destination);
            Assert.True(notDeployed.SequenceEqual(outcome.FailedDestinations),
                        $"{name}: not deployed to {string.Join(", ", outcome.FailedDestinations.Select(DeployCommand.DestinationDescription))}");

            var names = new List<string>();
            foreach (var destination in notDeployed) names.Add(DeployCommand.DestinationDescription(destination));
            string expected = c["told"]!.ToString() switch
            {
                "deployed" => Plantoir.Core.Assist.AssistWording.Deployed("STPKY", "1"),
                "deployDidNotFinish" => Plantoir.Core.Assist.AssistWording.DeployDidNotFinish("STPKY", "1"),
                "deployedToMultipleDestinations" => Plantoir.Core.Assist.AssistWording.DeployedToMultipleDestinations("STPKY", "1", legs.Count),
                "deployPartiallySucceeded" => Plantoir.Core.Assist.AssistWording.DeployPartiallySucceeded("STPKY", "1", MultiDestinationDeployRunner.JoinedWithAnd(names)),
                "deployToMultipleDestinationsDidNotFinish" => Plantoir.Core.Assist.AssistWording.DeployToMultipleDestinationsDidNotFinish("STPKY", "1"),
                var other => throw new Xunit.Sdk.XunitException($"{name}: unknown sentence {other}"),
            };
            Assert.True(expected == MultiDestinationDeployRunner.Result("STPKY", "1", legs.Count, outcome).Message,
                        $"{name}: told \"{MultiDestinationDeployRunner.Result("STPKY", "1", legs.Count, outcome).Message}\"");
        }
    }

    [Fact]
    public async Task BothQuestionsAreAskedUntilTheTeacherSaysOtherwise_AndTheAnswerIsKept()
    {
        // A store and an Undo list of its own: never this machine's (#899 Win-33).
        using var own = new SettingsOfItsOwn();
        var fresh = own.Settings;
        Assert.True(fresh.AsksBeforeStoppingADeploy);
        Assert.True(fresh.AsksBeforeStoppingAShare);
        Assert.True(await fresh.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
        Assert.False(await fresh.ChangeAsksBeforeStoppingAsync(StopQuestion.Deploy, false));
        var loaded = own.Stored();
        Assert.False(loaded.AsksBeforeStoppingADeploy);
        Assert.True(loaded.AsksBeforeStoppingAShare);
    }

    [Fact]
    public void TheEscapeKeyIsDecidedAsItArrives()
    {
        Assert.True(StopKey.GoesToCancel(cancelIsShown: true, taskIsRunning: true, aDialogIsOpen: false, anEditableTextBoxHasTheFocus: false));
        Assert.False(StopKey.GoesToCancel(cancelIsShown: true, taskIsRunning: true, aDialogIsOpen: false, anEditableTextBoxHasTheFocus: true));
        Assert.False(StopKey.GoesToCancel(cancelIsShown: false, taskIsRunning: true, aDialogIsOpen: false, anEditableTextBoxHasTheFocus: false));
        Assert.False(StopKey.GoesToCancel(cancelIsShown: true, taskIsRunning: false, aDialogIsOpen: false, anEditableTextBoxHasTheFocus: false));
        Assert.False(StopKey.GoesToCancel(cancelIsShown: true, taskIsRunning: true, aDialogIsOpen: true, anEditableTextBoxHasTheFocus: false));
    }

    // ---- the panel, by source ------------------------------------------------------

    [Fact]
    public void TheKeyIsAnAcceleratorOnTheVisibleCancel_AndNothingElseCatchesEscape()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        Assert.Contains("TaskCancelButton.KeyboardAccelerators.Add(escape);", panel);
        Assert.Contains("new KeyboardAccelerator { Key = VirtualKey.Escape }", panel);
        // No key handler of its own: no KeyDown on the panel, and one
        // PreviewKeyDown only, on the open stop question, which swallows
        // nothing but a held Escape's repeats (#1009's first review).
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(panel, @"PreviewKeyDown \+="));
        Assert.Contains("dialog.PreviewKeyDown += (_, args) =>\n        {\n            if (args.Key == VirtualKey.Escape && args.KeyStatus.WasKeyDown) args.Handled = true;\n        };", panel);
        Assert.DoesNotContain("this.KeyDown", panel);
        // A click and an accessibility press reach the same path, with no box check.
        Assert.Contains("private void TaskCancel_Click(object sender, RoutedEventArgs e) => _ = PressCancelAsync();", panel);
        string xaml = AppSource("Views", "TaskProgressView.xaml");
        Assert.Contains("x:Name=\"TaskCancelButton\" Content=\"Cancel\"", xaml);
        // Only a section's panel holds the key; the wizard's keeps Escape for its dialog (#979).
        Assert.Contains("Progress.GiveCancelTheEscapeKey();", AppSource("Views", "SectionDetailView.xaml.cs"));
        Assert.DoesNotContain("GiveCancelTheEscapeKey", AppSource("Views", "NewCourseDialog.cs"));
        Assert.Contains("stopQuestion: StopQuestion.Deploy", AppSource("Views", "SectionDetailView.xaml.cs"));
        // The preview's site drawn over the console holds no key (the mac's progressPanelTakesTheCancelKeys).
        Assert.Contains("Progress.IsCovered = Preview.Visibility == Visibility.Visible;", AppSource("Views", "SectionDetailView.xaml.cs"));
        Assert.Contains("cancelIsShown: !IsCovered && IsOnScreen(TaskCancelButton),", panel);
        // Once per run: the accelerator repeats while Escape is held.
        Assert.Contains("_stopSentTo = (runner, runner.StartedAt);", panel);
    }

    [Fact]
    public void TheQuestionSaysTheContractsWords_WithStopAsTheDefault()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        int from = panel.IndexOf("private async System.Threading.Tasks.Task AskBeforeStoppingAsync(", StringComparison.Ordinal);
        Assert.True(from >= 0, "the stop question is not where this test looks");
        string question = panel.Substring(from, panel.IndexOf("ShowAsync()", from, StringComparison.Ordinal) - from);
        Assert.Contains("Title = StopQuestionWording.Title(question),", question);
        Assert.Contains("PrimaryButtonText = StopQuestionWording.StopButton(question),", question);
        Assert.Contains("CloseButtonText = StopQuestionWording.CancelButton,", question);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", question);
        Assert.Contains("new CheckBox { Content = StopQuestionWording.DontAskAgain, IsChecked = false", question);
        Assert.DoesNotContain("Destructive", question);
        // The box is read only with Stop.
        string after = panel.Substring(panel.IndexOf("ShowAsync()", from, StringComparison.Ordinal));
        int stop = after.IndexOf("asking.ChooseStop();", StringComparison.Ordinal);
        int read = after.IndexOf("asking.DontAskAgain = dontAskAgain.IsChecked == true;", StringComparison.Ordinal);
        int cancel = after.IndexOf("asking.ChooseCancel();", StringComparison.Ordinal);
        Assert.True(read >= 0 && read < stop && stop < cancel, "the box is read somewhere other than just before Stop");
    }

    [Fact]
    public void SettingsDeployingOpensWithStopping_InTheContractsWords()
    {
        string pane = AppSource("Views", "DeployingSettingsPane.cs");
        int stopping = pane.IndexOf("AddStoppingSection(panel, settings);", StringComparison.Ordinal);
        int cloudflare = pane.IndexOf("SectionHeaderWithCaption(\"Cloudflare Pages\"", StringComparison.Ordinal);
        Assert.True(stopping >= 0 && stopping < cloudflare, "Stopping is not the first section of Settings ▸ Deploying");
        Assert.Contains("StopQuestionWording.SectionHeader", pane);
        Assert.Contains("StopQuestionWording.SettingLabel(question)", pane);
        Assert.Contains("StopQuestionWording.Footer", pane);
        Assert.Contains("StopQuestionWording.SetAskedAsync(question, asked, settings, StopQuestionChangedFrom.Settings);", pane);
        Assert.Contains("await putBack.ChooseAsync(true, SetAsked);", pane);
        Assert.Contains("await putBack.ChooseAsync(false, SetAsked);", pane);
    }

    // ---- one "under way" rule, and every route asks (#1009's first review) ------

    [Fact]
    public void ARunBetweenItsBuildAndItsDeployIsUnderWay_AndAPressThereAsks()
    {
        var runner = new ScriptRunner();
        Assert.False(runner.IsUnderWay);
        runner.IsBetweenPhases = true;
        Assert.False(runner.IsRunning);
        Assert.True(runner.IsUnderWay, "a run between its build and its deploy is not under way");
        var asking = new StopQuestionAsking(StopQuestion.Deploy, new AppSettings(), note: _ => { });
        Assert.False(asking.PressCancel(runner.IsUnderWay), "a press in the gap stopped at once");
        Assert.True(asking.IsAsking, "a press in the gap asked nothing");
    }

    [Fact]
    public async Task ACancelInTheGapMarksTheRunCancelled_SoTheDeployNeverStarts()
    {
        var runner = new ScriptRunner { IsBetweenPhases = true };
        runner.CancelByUser();
        Assert.True(runner.WasCancelled);
        string multi = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Scripting", "MultiDestinationDeployRunner.cs"))
            .Replace("\r\n", "\n");
        Assert.Contains("if (CurrentLeg is { Runner.IsUnderWay: true } leg) leg.Runner.CancelByUser();", multi);
        // RunAsync's own check after the build then reads the runner's mark.
        Assert.Contains("bool built = await runner.WaitUntilFinished();\n                    if (runner.WasCancelled || runner.WasStoppedByUser)", multi);
        // The run is never out of the way between the two: Run clears
        // IsBetweenPhases only once the deploy is running.
        string script = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Core", "Scripting", "ScriptRunner.cs"))
            .Replace("\r\n", "\n");
        Assert.Contains("IsRunning = true;\n        IsBetweenPhases = false;", script);
    }

    /// <summary><c>stopQuestions.planWork</c>: only a share asks; a Stop Sharing and a Change Password are put back at once (ruling 209.13).</summary>
    [Fact]
    public void OnlyAShareOfUnitPlansAsksBeforeItIsStopped()
    {
        var cases = Contract["planWork"]!["cases"]!.AsArray();
        Assert.Equal(Enum.GetNames<PlanShareChoice>().Length, cases.Count);
        foreach (var c in cases)
        {
            PlanShareChoice choice = Enum.Parse<PlanShareChoice>(c!["choice"]!.ToString(), ignoreCase: true);
            StopQuestion? expected = c["question"] is null ? null : StopQuestion.Share;
            Assert.True(expected == StopQuestionWording.ForPlanWork(choice), choice.ToString());
        }
    }

    [Fact]
    public void ThePanelDecidesEveryStopByOneUnderWayRule_AndTheConsolesStopAsksToo()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        Assert.Contains("private bool TaskIsUnderWay => !CancelIsGrey && MultiDestinationDeployRunner.ShownTaskIsUnderWay(_runner, _multiRunner);", panel);
        Assert.Contains("taskIsRunning: TaskIsUnderWay,", panel);
        Assert.Contains("if (asking.PressCancel(TaskIsUnderWay))", panel);
        Assert.Contains("if (TaskIsUnderWay) StopTheTask();", panel);
        // The question comes down by the same rule, on a runner's change and
        // when the section shows the panel again (the whole run ending).
        Assert.Contains("if (TaskIsUnderWay || _openStopQuestion is not { } stopQuestion) return;", panel);
        Assert.Equal(3, CountOf(panel, "TakeDownTheStopQuestionIfTheTaskEnded()"));
        Assert.DoesNotContain("!runner.IsUnderWay", panel);
        Assert.Contains("RunningActionsRow.Visibility = TaskIsUnderWay || showsAGreyCancel ?", panel);
        // Working or its outcome, by the same rule as Cancel's row (#1009's third review).
        Assert.Contains("if (MultiDestinationDeployRunner.ShownTaskShowsAsWorking(_runner, _deployRun))\n        {\n            OutcomeIcon.Visibility = Visibility.Collapsed;", panel);
        Assert.DoesNotContain("if (_runner.IsUnderWay)", panel);
        int from = panel.IndexOf("// ---- Stopping, by click", StringComparison.Ordinal);
        Assert.True(from >= 0, "the stopping code is not where this test looks");
        Assert.DoesNotContain("IsRunning: true", panel.Substring(from));
        // The console's own Stop goes the way Cancel goes: it asks, it is swept, it reads "Cancelled".
        Assert.Contains("private void ConsoleStop_Click(object sender, RoutedEventArgs e) => _ = PressCancelAsync();", panel);
        Assert.DoesNotContain("Terminate()", panel);
    }

    // ---- too late to cancel (#1136, ruling 350.3) ----------------------------------

    /// <summary>
    /// <c>stopQuestions.tooLateToCancel</c>, as its <c>howToRunACase</c> says:
    /// what the panel's Cancel is greyed by, and its "Done", is the run's own
    /// <see cref="MultiDestinationDeployRunner.EveryPlaceHasTheNewWebsite"/>.
    /// </summary>
    [Fact]
    public void EveryTooLateToCancelCaseHolds()
    {
        var cases = Contract["tooLateToCancel"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 10, $"only {cases.Count} tooLateToCancel cases");
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            var legs = new List<MultiDestinationDeployRunner.Leg>();
            foreach (var entry in c["legs"]!.AsArray())
            {
                string type = entry!["type"]!.ToString();
                var leg = new MultiDestinationDeployRunner.Leg(
                    new CourseConfiguration.DeployDestination(type, type == "local_folder" ? @"C:\sites" : ""), null);
                switch (entry["state"]!.ToString())
                {
                    case "uploading":
                        leg.Runner.StageARunForTests(null);
                        leg.Runner.ReceiveOutput("Uploading the built site\n");
                        break;
                    case "websiteIsOut":
                        leg.Runner.StageARunForTests(null);
                        leg.Runner.ReceiveOutput(WebsiteIsOut(type));
                        break;
                    case "deployed": leg.IsFinished = true; leg.Succeeded = true; break;
                    case "failed": leg.IsFinished = true; break;
                    case "notReached": break;
                    case var other: throw new Xunit.Sdk.XunitException($"{name}: unknown leg state {other}");
                }
                legs.Add(leg);
            }
            int current = c["current"]!.GetValue<int>() - 1;
            bool grey = c["cancelIsGrey"]!.GetValue<bool>();
            var run = new MultiDestinationDeployRunner();
            run.SetLegsForTests(legs, current, running: true, cancelled: false);
            Assert.True(grey == run.EveryPlaceHasTheNewWebsite, $"{name}: Cancel is grey");
            if (grey)
            {
                Assert.False(run.CanStillBeStopped, $"{name}: it could still be stopped");
                run.Cancel();
                Assert.False(run.WasCancelled, $"{name}: there was nothing left to cancel");
            }

            // The press had come just before, and the run has ended by it.
            legs[current].IsFinished = true;
            legs[current].Succeeded = legs[current].Succeeded || legs[current].WebsiteHasGoneOut;
            run.SetLegsForTests(legs, current, running: false, cancelled: true);
            bool done = c["aCancelJustBeforeEndsAs"]!.ToString() == "Done";
            Assert.True(done == run.EveryPlaceHasTheNewWebsite, $"{name}: ends as {c["aCancelJustBeforeEndsAs"]}");
            Assert.True(done == run.CurrentOutcome.AllSucceeded, $"{name}: every place deployed");
        }
    }

    private static string WebsiteIsOut(string type) =>
        "Deploy complete.\nPLANTOIR_DEPLOY_REPLACED: {\"destination\":\"" + type + "\"}\n";

    /// <summary>The runner says so the moment it reads the line: the panel closes an open question by it.</summary>
    [Fact]
    public void TheRunnerSaysThatTheWebsiteIsOutAsItReadsTheLine()
    {
        var leg = new MultiDestinationDeployRunner.Leg(new CourseConfiguration.DeployDestination("cloudflare_pages", ""), null);
        var run = new MultiDestinationDeployRunner();
        run.SetLegsForTests([leg], 0, running: true, cancelled: false);
        leg.Runner.StageARunForTests(null);
        bool? everyPlaceHasIt = null;
        leg.Runner.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(ScriptRunner.DeployReplacedLines)) everyPlaceHasIt = run.EveryPlaceHasTheNewWebsite;
        };
        leg.Runner.ReceiveOutput("Uploading the built site\n");
        Assert.Null(everyPlaceHasIt);
        leg.Runner.ReceiveOutput(WebsiteIsOut("cloudflare_pages"));
        Assert.True(everyPlaceHasIt == true, "nothing said that the website is out");
    }

    /// <summary>The open question comes down at that moment.</summary>
    [Fact]
    public void AnOpenStopQuestionClosesOnceTheWebsiteIsOut()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        Assert.Contains("or nameof(ScriptRunner.DeployReplacedLines)\n            && ReferenceEquals(runner, _runner))\n            TakeDownTheStopQuestionIfTheTaskEnded();", panel);
    }

    /// <summary>Cancel, and the console's Stop, are greyed by that one rule.</summary>
    [Fact]
    public void CancelAndTheConsolesStopAreGreyOnceTheWebsiteIsOut()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        Assert.Contains("private bool CancelIsGrey => _deployRun is { EveryPlaceHasTheNewWebsite: true };", panel);
        Assert.Contains("TaskCancelButton.IsEnabled = ConsoleStopButton.IsEnabled = !CancelIsGrey;", panel);
    }

    /// <summary>A Cancel that landed just before ends as "Done", with the address, for one place and for several.</summary>
    [Fact]
    public void ACancelThatCameTooLateIsDrawnAsDoneWithTheAddress()
    {
        string panel = AppSource("Views", "TaskProgressView.xaml.cs");
        Assert.Contains("bool wasCancelledInTime = _runner.WasCancelled && !CancelIsGrey;", panel);
        Assert.Contains("if (wasCancelledInTime || (multi.WasCancelled && !CancelIsGrey)) Outcome(\"Cancelled\"", panel);
        Assert.Contains("if (wasCancelledInTime) Outcome(\"Cancelled\"", panel);
        Assert.Contains("else if (endedAsDone) Outcome(\"Done\"", panel);
        Assert.Contains("else if (endedAsDone && _runner.PublishedSiteUrl is { } url)", panel);
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        int at = text.IndexOf(part, StringComparison.Ordinal);
        while (at >= 0)
        {
            count += 1;
            at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal);
        }
        return count;
    }

    // ---- between two destinations, and a stuck mark (#1009's second review) ------

    [Fact]
    public void BetweenTwoDestinationsTheDeployIsUnderWay_AndAPressThereAsks()
    {
        // Destination 1's runner has stopped; the run has not yet moved on to destination 2.
        var legs = new List<MultiDestinationDeployRunner.Leg>
        {
            new(new CourseConfiguration.DeployDestination("netlify", ""), null),
            new(new CourseConfiguration.DeployDestination("cloudflare_pages", ""), null),
        };
        var finishedLeg = legs[0].Runner;
        var run = new MultiDestinationDeployRunner();
        run.SetLegsForTests(legs, currentLegIndex: 0, running: true, cancelled: false);
        Assert.False(finishedLeg.IsUnderWay);
        Assert.True(MultiDestinationDeployRunner.ShownTaskIsUnderWay(finishedLeg, run),
                    "the gap between two destinations read as the deploy having ended");
        var asking = new StopQuestionAsking(StopQuestion.Deploy, new AppSettings(), note: _ => { });
        Assert.False(asking.PressCancel(MultiDestinationDeployRunner.ShownTaskIsUnderWay(finishedLeg, run)),
                     "a press between two destinations stopped at once");
        Assert.True(asking.IsAsking, "a press between two destinations asked nothing");

        // Cancelled, or over, it can no longer be stopped; with no run, the runner alone decides.
        run.Cancel();
        Assert.False(MultiDestinationDeployRunner.ShownTaskIsUnderWay(finishedLeg, run), "a cancelled run still reads as under way");
        var over = new MultiDestinationDeployRunner();
        over.SetStateForTests(running: false, startedAt: DateTime.UtcNow);
        Assert.False(MultiDestinationDeployRunner.ShownTaskIsUnderWay(finishedLeg, over));
        Assert.False(MultiDestinationDeployRunner.ShownTaskIsUnderWay(finishedLeg, null));
        Assert.True(MultiDestinationDeployRunner.ShownTaskIsUnderWay(new ScriptRunner { IsBetweenPhases = true }, null));
    }

    /// <summary>A course in a working folder whose launchers are stand-ins: each deploy adds a line to <c>deploys.txt</c>.</summary>
    private Course StandInCourse(string code, out string deploysLog)
    {
        string course = Path.Combine(_folder, "courses", code);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            $$"""{"course_code":"{{code}}","section_numbers":[1],"num_sections":1,"deploy_target":"local_folder","deploy_folder_path":"C:\\sites"}""");
        File.WriteAllText(Path.Combine(course, "section1", "index.md"), "# Section 1\n");
        deploysLog = Path.Combine(_folder, "deploys.txt");
        // preview.ps1 is also what makes the folder a working folder (Workspace.MarkerLauncher).
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "exit 0\r\n");
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName),
            $"Add-Content -LiteralPath '{deploysLog.Replace("'", "''")}' -Value deployed\r\nexit 0\r\n");
        foreach (var found in Workspace.DiscoverCourses(_folder))
        {
            if (found.Code == code) return found;
        }
        throw new InvalidOperationException($"the stand-in course {code} was not found");
    }

    private static int LinesIn(string path) => File.Exists(path) ? File.ReadAllLines(path).Length : 0;

    /// <summary>Runs <see cref="MultiDestinationDeployRunner.RunAsync"/> on a one-thread context, as the window's thread runs it.</summary>
    private static async Task RunOn(SingleThreadContext context, Func<Task> run)
    {
        var finished = new TaskCompletionSource();
        context.Post(async _ =>
        {
            try { await run(); finished.SetResult(); }
            catch (Exception error) { finished.SetException(error); }
        }, null);
        await finished.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public async Task ACancelBetweenTwoDestinationsAsks_AndStartsNoLaterDestination()
    {
        var course = StandInCourse("GAPTWO", out string deploysLog);
        var destinations = new[]
        {
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-one")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-two")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-three")),
        };
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        bool hooked = false;
        bool? underWayInTheGap = null;
        bool? askedInTheGap = null;
        bool? drawnWorkingInTheGap = null;
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            var first = run.Legs[0].Runner;
            first.PropertyChanged += (_, firstChanged) =>
            {
                // Destination 1 has just ended, on the window's thread: RunAsync
                // has not yet seen it (its wait resumes in a post queued behind
                // this, #1016), so this
                // is the gap between two destinations.
                if (firstChanged.PropertyName != nameof(ScriptRunner.IsRunning) || first.IsRunning || first.LastExitCode is null) return;
                if (underWayInTheGap is not null) return;
                underWayInTheGap = MultiDestinationDeployRunner.ShownTaskIsUnderWay(first, run);
                drawnWorkingInTheGap = MultiDestinationDeployRunner.ShownTaskShowsAsWorking(first, run);
                var asking = new StopQuestionAsking(StopQuestion.Deploy, new AppSettings(), note: _ => { });
                askedInTheGap = !asking.PressCancel(underWayInTheGap == true) && asking.IsAsking;
                // Stop Deploy, chosen in the gap: the panel's StopTheTask → the section's CancelDeploy.
                run.Cancel();
            };
        };
        await RunOn(context, () => run.RunAsync(course, 1, destinations, "", _folder, buildReason: null));

        Assert.True(underWayInTheGap == true, "the gap between two destinations was never reached, or read as ended");
        Assert.True(askedInTheGap == true, "a press between two destinations did not ask");
        // No outcome badge beside the Cancel that still stops it (#1009's third review).
        Assert.True(drawnWorkingInTheGap == true, "between two destinations the panel drew destination 1's outcome beside Cancel");
        Assert.True(run.WasCancelled);
        Assert.False(run.IsRunning);
        Assert.Equal(1, LinesIn(deploysLog));
        Assert.Null(run.Legs[1].Runner.StartedAt);
        Assert.Null(run.Legs[2].Runner.StartedAt);

        // The stopped outcome (#1009's third review, stopQuestions.aStoppedDeploy):
        // destinations 2 and 3 never got the site, so the run is not every
        // destination deployed, no published stamp is written, and the
        // assistant hears which destinations did not get it.
        var outcome = run.CurrentOutcome;
        Assert.False(outcome.AllSucceeded, "a deploy stopped between two destinations reads as every destination deployed");
        Assert.Equal(new[] { destinations[1], destinations[2] }, outcome.FailedDestinations);
        Assert.False(File.Exists(SectionPublishState.StampPath(course.DirectoryPath, 1)),
                     "a deploy stopped between two destinations stamped the section as published");
        Assert.Equal(
            Plantoir.Core.Assist.AssistWording.DeployPartiallySucceeded("GAPTWO", "1",
                MultiDestinationDeployRunner.JoinedWithAnd(new[] { destinations[1].Path, destinations[2].Path })),
            MultiDestinationDeployRunner.Result("GAPTWO", "1", destinations.Length, outcome).Message);
    }

    /// <summary>
    /// A cancel that lands once a leg is announced and before its Run
    /// (#1009's fourth review): <c>CanStillBeStopped</c> counts that leg, so
    /// the cancel marks the run, and the leg must then never start. Before
    /// the change the leg started anyway, and a second Stop was refused
    /// because the run already read as cancelled. Played for the first leg
    /// of a run that builds first (its build's Run) and for the second leg
    /// of three (its deploy's Run).
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task ACancelOnceALegIsAnnouncedKeepsThatLegFromStarting(int cancelledAtLeg, bool buildsFirst)
    {
        var course = StandInCourse("ANNOUNCE", out string deploysLog);
        var destinations = new[]
        {
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-one")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-two")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-three")),
        };
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        bool? stoppableAsAnnounced = null;
        run.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName != nameof(MultiDestinationDeployRunner.CurrentLegIndex) || run.CurrentLegIndex != cancelledAtLeg) return;
            if (stoppableAsAnnounced is not null) return;
            // The leg is announced, and the section shows its runner; its Run has not begun.
            stoppableAsAnnounced = run.CanStillBeStopped;
            run.Cancel();
        };
        await RunOn(context, () => run.RunAsync(course, 1, destinations, "", _folder,
                                                buildReason: buildsFirst ? BuildFreshness.ReasonPages : null));

        Assert.True(stoppableAsAnnounced == true, $"the announced leg did not read as a deploy to stop ({stoppableAsAnnounced})");
        Assert.True(run.WasCancelled);
        Assert.False(run.IsRunning);
        Assert.True(run.Legs[cancelledAtLeg].Runner.StartedAt is null, $"leg {cancelledAtLeg + 1} started after the cancel that landed as it was announced");
        Assert.Equal(cancelledAtLeg, LinesIn(deploysLog));
        for (int later = cancelledAtLeg + 1; later < destinations.Length; later++)
            Assert.Null(run.Legs[later].Runner.StartedAt);
        Assert.False(run.CurrentOutcome.AllSucceeded, "a deploy stopped before a leg started reads as every destination deployed");
        Assert.False(File.Exists(SectionPublishState.StampPath(course.DirectoryPath, 1)), "a stopped deploy stamped the section as published");
    }

    /// <summary>
    /// A stop once the last destination has finished (#1009's third review):
    /// nothing is left to stop, so the panel does not ask, a cancel that
    /// arrives anyway marks nothing, and the run ends as every destination
    /// deployed, stamped. Before the change the run read as under way until
    /// RunAsync noticed the last leg had ended, and a cancel there ended it
    /// "Cancelled" though everything had gone out.
    /// </summary>
    [Fact]
    public async Task AStopOnceTheLastDestinationHasFinishedStopsNothing()
    {
        var course = StandInCourse("GAPLAST", out string deploysLog);
        var destinations = new[]
        {
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-one")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-two")),
        };
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        bool hooked = false;
        bool? underWayAfterTheLast = null;
        bool? underWayAsTheLastIsShown = null;
        run.PropertyChanged += (_, changed) =>
        {
            // RunAsync moves to the last leg and the section shows its runner,
            // before that leg's Run: still a deploy to stop (measured in the
            // VM: a question open across the change came down here).
            if (changed.PropertyName == nameof(MultiDestinationDeployRunner.CurrentLegIndex) && run.CurrentLegIndex == 1)
                underWayAsTheLastIsShown = MultiDestinationDeployRunner.ShownTaskIsUnderWay(run.Legs[1].Runner, run);
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            var last = run.Legs[1].Runner;
            last.PropertyChanged += (_, lastChanged) =>
            {
                // The last destination has just ended; RunAsync has not yet seen it.
                if (lastChanged.PropertyName != nameof(ScriptRunner.IsRunning) || last.IsRunning || last.LastExitCode is null) return;
                if (underWayAfterTheLast is not null) return;
                underWayAfterTheLast = MultiDestinationDeployRunner.ShownTaskIsUnderWay(last, run);
                run.Cancel();
            };
        };
        await RunOn(context, () => run.RunAsync(course, 1, destinations, "", _folder, buildReason: null));

        Assert.True(underWayAsTheLastIsShown == true, $"as the last destination was shown, before it started, the deploy read as ended ({underWayAsTheLastIsShown})");
        Assert.True(underWayAfterTheLast == false, $"after the last destination the deploy still read as under way ({underWayAfterTheLast})");
        Assert.False(run.WasCancelled, "a cancel after the last destination marked the run cancelled");
        Assert.Equal(2, LinesIn(deploysLog));
        Assert.True(run.CurrentOutcome.AllSucceeded);
        Assert.True(File.Exists(SectionPublishState.StampPath(course.DirectoryPath, 1)), "a deploy that went out everywhere was not stamped");
    }

    /// <summary>
    /// A throw in the run's own ending (#1009's third review): a listener of
    /// the leg's mark being cleared throws, and the run still ends, so the
    /// panel never asks about a run that is over. Before the change the
    /// ending's throw skipped <c>IsRunning = false</c> for good.
    /// </summary>
    [Fact]
    public async Task AThrowInTheRunsEndingStillEndsTheRun()
    {
        var course = StandInCourse("ENDTHROW", out string deploysLog);
        var destinations = new[] { new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-one")) };
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        bool hooked = false;
        bool thrownBetween = false;
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            var leg = run.Legs[0].Runner;
            leg.PropertyChanged += (_, legChanged) =>
            {
                // Between the build and the deploy: the run goes to its ending with the mark set.
                if (legChanged.PropertyName == nameof(ScriptRunner.IsRunning) && leg.IsBetweenPhases && leg.LastExitCode is null)
                {
                    thrownBetween = true;
                    throw new InvalidOperationException("thrown between the build and the deploy");
                }
                // The ending clearing the mark, after that: a listener that throws there.
                if (thrownBetween && legChanged.PropertyName == nameof(ScriptRunner.IsBetweenPhases) && !leg.IsBetweenPhases)
                    throw new InvalidOperationException("thrown in the run's ending");
            };
        };
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunOn(context, () => run.RunAsync(course, 1, destinations, "", _folder, buildReason: BuildFreshness.ReasonPages)));
        Assert.False(run.IsRunning, "a throw in the run's ending left the run running for good");
        Assert.False(MultiDestinationDeployRunner.ShownTaskIsUnderWay(run.Legs[0].Runner, run), "the panel would still ask about a run that has ended");
        Assert.Equal(0, LinesIn(deploysLog));
    }

    [Fact]
    public async Task AnExceptionBetweenTheBuildAndTheDeployLeavesNoRunBetweenPhases()
    {
        var course = StandInCourse("GAPTHROW", out string deploysLog);
        var destinations = new[] { new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-one")) };
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        bool hooked = false;
        run.PropertyChanged += (_, changed) =>
        {
            if (hooked || changed.PropertyName != nameof(MultiDestinationDeployRunner.IsRunning) || !run.IsRunning) return;
            hooked = true;
            var leg = run.Legs[0].Runner;
            leg.PropertyChanged += (_, legChanged) =>
            {
                // The deploy's Run beginning, after the build: anything that
                // throws here is an exception between the build and the deploy.
                if (legChanged.PropertyName == nameof(ScriptRunner.IsRunning) && leg.IsBetweenPhases && leg.LastExitCode is null)
                    throw new InvalidOperationException("thrown between the build and the deploy");
            };
        };
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RunOn(context, () => run.RunAsync(course, 1, destinations, "", _folder, buildReason: BuildFreshness.ReasonPages)));
        Assert.Equal("thrown between the build and the deploy", thrown.Message);
        Assert.False(run.IsRunning);
        Assert.False(run.Legs[0].Runner.IsBetweenPhases, "the run ended with its leg still marked between the build and the deploy");
        Assert.False(MultiDestinationDeployRunner.ShownTaskIsUnderWay(run.Legs[0].Runner, run), "the panel would still ask about a run that has ended");
        Assert.Equal(0, LinesIn(deploysLog));
    }

    /// <summary>
    /// A question with no dialog stops the whole deploy (#1019,
    /// <c>app-rules.json</c> → <c>scriptQuestions.deployWithNoSheet</c>): the
    /// place after it is not deployed to, and the panel stays on the place that
    /// asked, with that ending's words and not "Some destinations failed".
    /// </summary>
    [Fact]
    public async Task AQuestionWithNoDialogStopsTheWholeDeploy()
    {
        var course = StandInCourse("NODIALOG", out string deploysLog);
        string log = deploysLog.Replace("'", "''");
        File.WriteAllText(Path.Combine(_folder, DeployCommand.ScriptName),
            $"Add-Content -LiteralPath '{log}' -Value reached\r\nif (@(Get-Content -LiteralPath '{log}').Count -ne 2) {{ exit 0 }}\r\n" +
            "Write-Host 'PLANTOIR_QUESTION: favouriteColour {}'\r\n$answer = Read-Host 'Favourite colour'\r\nexit 0\r\n");
        var destinations = new[]
        {
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-one")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-two")),
            new CourseConfiguration.DeployDestination("local_folder", Path.Combine(_folder, "site-three")),
        };
        using var context = new SingleThreadContext();
        var run = new MultiDestinationDeployRunner(context);
        await RunOn(context, () => run.RunAsync(course, 1, destinations, "", _folder, buildReason: null));

        Assert.Equal(2, LinesIn(deploysLog));
        Assert.Null(run.Legs[2].Runner.StartedAt);
        Assert.True(run.Legs[0].Succeeded);
        Assert.False(run.Legs[1].Succeeded);
        Assert.Same(run.Legs[1].Runner, run.ActiveRunner);
        Assert.Equal(ScriptQuestion.DeployWithNoDialog, run.ActiveRunner.FailureExplanation);

        Assert.Contains("else if (outcome.AnySucceeded && _runner.QuestionWithNoDialog is null)", AppSource("Views", "TaskProgressView.xaml.cs"));
    }

    /// <summary>
    /// A stopped task is recorded as stopped whatever the launcher exited with
    /// (#1009's fifth review; <c>activityTrail.mustRecord</c> "task finished":
    /// the outcome tells a stop from a failure and from backing out). Escape
    /// or Cancel on a preview sends Control-C and preview.ps1 exits 0; the
    /// trail said "succeeded". The mac's order (<c>outcomeDescription</c>):
    /// stopped, closed for a deploy, backed out, then the exit code.
    /// </summary>
    [Fact]
    public void AStopIsRecordedAsAStop_WhateverTheLauncherExitedWith()
    {
        foreach (int exitCode in new[] { 0, 1, -1 })
        {
            Assert.Equal("stopped by the teacher", ScriptRunner.FinishedOutcome(exitCode, wasStoppedByUser: true, wasCancelled: false, wasClosedForADeploy: false));
            Assert.Equal("stopped by the teacher", ScriptRunner.FinishedOutcome(exitCode, wasStoppedByUser: true, wasCancelled: true, wasClosedForADeploy: false));
            Assert.Equal("closed for a deploy", ScriptRunner.FinishedOutcome(exitCode, wasStoppedByUser: false, wasCancelled: false, wasClosedForADeploy: true));
            Assert.Equal("backed out at a question", ScriptRunner.FinishedOutcome(exitCode, wasStoppedByUser: false, wasCancelled: true, wasClosedForADeploy: false));
        }
        Assert.Equal("succeeded", ScriptRunner.FinishedOutcome(0, wasStoppedByUser: false, wasCancelled: false, wasClosedForADeploy: false));
        Assert.Equal("failed (exit code 2)", ScriptRunner.FinishedOutcome(2, wasStoppedByUser: false, wasCancelled: false, wasClosedForADeploy: false));
        Assert.Equal("stopped at a question nobody was there to answer (exit 3)", ScriptRunner.FinishedOutcome(3, wasStoppedByUser: false, wasCancelled: false, wasClosedForADeploy: false));
        Assert.Equal("stopped at a question nobody was there to answer (exit -1)", ScriptRunner.FinishedOutcome(-1, wasStoppedByUser: false, wasCancelled: false, wasClosedForADeploy: false, stoppedAtAQuestion: true));

        // The runner's own trail line: a run the teacher cancelled that then ends with exit 0.
        string trail = Path.Combine(_folder, "activity.txt");
        ActivityTrail.SetCustomLogPathForTesting(trail);
        try
        {
            var runner = new ScriptRunner();
            runner.StageAsRunningForCapture(Array.Empty<TaskMilestone>(), "Building your website…\r\n");
            runner.CancelByUser();
            runner.FinishRunNumber(runner.CurrentRunNumber, 0);
            string written = File.ReadAllText(trail);
            Assert.Contains("— stopped by the teacher", written);
            Assert.DoesNotContain("— succeeded", written);
        }
        finally
        {
            ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        }
    }

    /// <summary>One thread, one queue: what the window's thread is to RunAsync and to a runner's posted endings.</summary>
    private sealed class SingleThreadContext : SynchronizationContext, IDisposable
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

        public SingleThreadContext()
        {
            var thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable()) callback(state);
            }) { IsBackground = true };
            thread.Start();
        }

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            using var done = new ManualResetEventSlim();
            _queue.Add((_ => { try { d(state); } finally { done.Set(); } }, null));
            done.Wait();
        }

        public void Dispose() => _queue.CompleteAdding();
    }

    [Fact]
    public async Task AChangedQuestionIsAnnounced_OncePerChange_SoAnOpenSettingsShowsIt()
    {
        // A store and an Undo list of its own: never this machine's (#899 Win-33).
        using var own = new SettingsOfItsOwn();
        var settings = own.Settings;
        var heard = new List<StopQuestion>();
        ListeningFromNoThread.Add(() => settings.StopQuestionSettingChanged += question => heard.Add(question));
        var asking = new StopQuestionAsking(StopQuestion.Deploy, settings, note: _ => { });
        asking.PressCancel(taskCanStillBeStopped: true);
        asking.DontAskAgain = true;
        await asking.ChooseStop();
        Assert.Equal(new[] { StopQuestion.Deploy }, heard);
        await StopQuestionWording.SetAskedAsync(StopQuestion.Deploy, false, settings, StopQuestionChangedFrom.Settings, _ => { });
        Assert.Single(heard);
        string pane = AppSource("Views", "DeployingSettingsPane.cs");
        Assert.Contains("settings.StopQuestionSettingChanged += ShowStored;", pane);
        Assert.Contains("box.Unloaded += (_, _) => settings.StopQuestionSettingChanged -= ShowStored;", pane);
    }
}
