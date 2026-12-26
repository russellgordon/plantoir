using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models.SetUp;

/// <summary>
/// What Settings, Other Assistants asks of the engine: <see cref="AssistantSetUpCentre"/>
/// in the app, a stand-in in the pane's tests.
/// </summary>
public interface IAssistantSetUps
{
    /// <summary>Something a row shows is different; on whichever thread made the change.</summary>
    event Action? Changed;

    AssistantSetUpState StateOf(AssistantSetUpAgent agent);
    string LineFor(AssistantSetUpAgent agent);
    string? WaitingLineFor(AssistantSetUpAgent agent);
    bool CanSetUp(AssistantSetUpAgent agent);
    bool CanRemove(AssistantSetUpAgent agent);

    void Refresh();
    Task<bool> SetUpAsync(AssistantSetUpAgent agent);
    void Stop(AssistantSetUpAgent agent);
    void SignIn(AssistantSetUpAgent agent);
    Task CheckAgainAsync(AssistantSetUpAgent agent);
    Task<bool> RemoveAsync(AssistantSetUpAgent agent);
}

/// <summary>What a button of a row does.</summary>
public enum AssistantSetUpButton
{
    /// <summary>Opens the confirmation; nothing is downloaded by the press.</summary>
    SetUp,

    /// <summary>Opens the same confirmation.</summary>
    TryAgain,
    ShowMeHow,
    Stop,
    SignIn,
    SignInAgain,
    CheckAgain,

    /// <summary>Opens the Remove question.</summary>
    Remove,
}

/// <summary>One button of a row, in the order it is drawn.</summary>
public sealed record AssistantSetUpButtonShown(AssistantSetUpButton Button, string Title, bool IsEnabled);

/// <summary>One assistant's row: all that is drawn of it.</summary>
/// <param name="WaitingLine">Under the row's own line while another assistant is being set up, or null.</param>
public sealed record AssistantSetUpRow(string Line, bool IsUnderWay, string? WaitingLine, IReadOnlyList<AssistantSetUpButtonShown> Buttons);

/// <summary>The confirmation before anything is downloaded.</summary>
/// <param name="EducationPage">Help's page on the maker's education benefits, or null: then neither education line is drawn.</param>
public sealed record AssistantSetUpConfirmation(string Title, string Body, string PlansLink, Uri PlansPage, Uri? EducationPage);

/// <summary>
/// Settings, Other Assistants (#903; the mac's <c>OtherAssistantsSettingsView</c>):
/// what each row shows in each state, and its questions. Every sentence is
/// <see cref="AssistantSetUpWording"/>'s or the contract's
/// <c>outsideAgents.setUp.removeQuestionRows</c>.
/// </summary>
public static class AssistantSetUpPane
{
    /// <summary>
    /// The assistants with a row, in the contract's order. One Plantoir has no
    /// way to set up here has none: GitHub Copilot, whose way on a PC is
    /// waiting for a ruling on #903. The contract has no sentence for it.
    /// </summary>
    public static IReadOnlyList<AssistantSetUpAgent> Agents { get; } =
        AssistantSetUp.Agents.Where(agent => agent.Recipe is not null).ToList();

    public static AssistantSetUpRow RowFor(IAssistantSetUps setUps, AssistantSetUpAgent agent)
    {
        AssistantSetUpState state = setUps.StateOf(agent);
        return new AssistantSetUpRow(
            setUps.LineFor(agent),
            state is AssistantSetUpState.Downloading or AssistantSetUpState.Checking,
            setUps.WaitingLineFor(agent),
            ButtonsIn(state).Select(button => new AssistantSetUpButtonShown(button, TitleOf(button), button switch
            {
                AssistantSetUpButton.SetUp or AssistantSetUpButton.TryAgain => setUps.CanSetUp(agent),
                AssistantSetUpButton.Remove => setUps.CanRemove(agent),
                _ => true,
            })).ToList());
    }

    /// <summary>The buttons a state offers, the next step first (the mac's <c>buttons(for:in:)</c>).</summary>
    public static IReadOnlyList<AssistantSetUpButton> ButtonsIn(AssistantSetUpState state) => state switch
    {
        AssistantSetUpState.NotSetUp => [AssistantSetUpButton.SetUp],
        AssistantSetUpState.Downloading or AssistantSetUpState.Checking => [AssistantSetUpButton.Stop],
        AssistantSetUpState.InstalledSignedOut =>
            [AssistantSetUpButton.SignIn, AssistantSetUpButton.CheckAgain, AssistantSetUpButton.Remove],
        AssistantSetUpState.SigningIn =>
            [AssistantSetUpButton.CheckAgain, AssistantSetUpButton.SignInAgain, AssistantSetUpButton.Remove],
        AssistantSetUpState.SignInNotConfirmed =>
            [AssistantSetUpButton.SignInAgain, AssistantSetUpButton.CheckAgain, AssistantSetUpButton.Remove],
        AssistantSetUpState.ReadySignedIn or AssistantSetUpState.ReadySignInFinished => [AssistantSetUpButton.Remove],
        AssistantSetUpState.SetUpElsewhere => [],
        AssistantSetUpState.RecordUnreadable => [AssistantSetUpButton.ShowMeHow],
        _ => [AssistantSetUpButton.TryAgain, AssistantSetUpButton.ShowMeHow],   // failed, stopped or cut short
    };

    public static string TitleOf(AssistantSetUpButton button) => button switch
    {
        AssistantSetUpButton.SetUp => AssistantSetUpWording.SetUpButton,
        AssistantSetUpButton.TryAgain => AssistantSetUpWording.TryAgainButton,
        AssistantSetUpButton.ShowMeHow => AssistantSetUpWording.ShowMeHowButton,
        AssistantSetUpButton.Stop => AssistantSetUpWording.StopButton,
        AssistantSetUpButton.SignIn => AssistantSetUpWording.SignInButton,
        AssistantSetUpButton.SignInAgain => AssistantSetUpWording.SignInAgainButton,
        AssistantSetUpButton.CheckAgain => AssistantSetUpWording.CheckAgainButton,
        AssistantSetUpButton.Remove => AssistantSetUpWording.RemoveButton,
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };

    public static AssistantSetUpConfirmation ConfirmationFor(AssistantSetUpAgent agent) => new(
        AssistantSetUpWording.Filled(AssistantSetUpWording.ConfirmTitle, agent),
        AssistantSetUpWording.Filled(AssistantSetUpWording.ConfirmBody, agent),
        AssistantSetUpWording.Filled(AssistantSetUpWording.ConfirmPlansLink, agent),
        agent.PlansPage,
        agent.EducationHelpAnchor is { } anchor ? PlantoirHelp.PageFor(anchor) : null);

    /// <summary>Its rows are <c>outsideAgents.setUp.removeQuestionRows</c>, pinned by <c>QuestionRowsContractTests</c>.</summary>
    public static FactsQuestion RemoveQuestion(AssistantSetUpAgent agent) => new(
        AssistantSetUpWording.Filled(AssistantSetUpWording.RemoveTitle, agent),
        AssistantSetUpWording.Filled(AssistantSetUpWording.RemoveBody, agent),
        [
            new("Your sign-in", "Kept"),
            new(AssistantSetUpWording.Filled("Your {tool} settings", agent), "Kept"),
            new("To use it again", "Set it up here, and pick up where you left off"),
        ],
        AssistantSetUpWording.RemoveConfirmButton,
        AssistantSetUpWording.CancelButton);

    /// <summary>The line for the pane coming on show.</summary>
    public static SetUpTrailLine OpenedLine(bool fromReviseWith) => new("outside assistant set-up opened",
        $"opened Set Up an Assistant… (from {(fromReviseWith ? "Revise With" : "the Settings pane")})");

    /// <summary>
    /// Whether Revise With belongs in a row's menu (#1014; the mac's
    /// <c>reviseWithIsOffered</c>): not when every assistant this PC has must
    /// wait, since it would then hold only Set Up an Assistant…, as though none
    /// were set up. With none set up, that item is what it is for.
    /// </summary>
    public static bool ReviseWithIsOffered(int assistantsHere, int thatCanBeUsed) => assistantsHere == 0 || thatCanBeUsed > 0;
}

/// <summary>
/// What the pane's buttons do, off the interface's thread: the engine reads the
/// disk and programs' signatures. After a set-up and after a Remove the doors
/// are asked again, so Revise With follows without a restart.
/// </summary>
/// <param name="lookAtTheDoors"><see cref="Plantoir.Core.Assist.OutsideAssistantPresence.Refresh"/> in the app.</param>
/// <param name="problem">Where a fault nobody expected is written, for the developer.</param>
public sealed class AssistantSetUpPresses(IAssistantSetUps setUps, Action lookAtTheDoors, Action<string> problem)
{
    public Task LookAgainAsync() => OffThisThread(() => { setUps.Refresh(); return Task.CompletedTask; });

    /// <summary>Only from the confirmation's Download and Set Up.</summary>
    public Task SetUpAsync(AssistantSetUpAgent agent) => OffThisThread(() => setUps.SetUpAsync(agent), lookAtTheDoors);

    /// <summary>Only from the Remove question's Remove.</summary>
    public Task RemoveAsync(AssistantSetUpAgent agent) => OffThisThread(() => setUps.RemoveAsync(agent), lookAtTheDoors);

    /// <summary>The buttons that ask nothing first.</summary>
    public Task PressAsync(AssistantSetUpButton button, AssistantSetUpAgent agent) => OffThisThread(() =>
    {
        switch (button)
        {
            case AssistantSetUpButton.Stop: setUps.Stop(agent); return Task.CompletedTask;
            case AssistantSetUpButton.SignIn or AssistantSetUpButton.SignInAgain: setUps.SignIn(agent); return Task.CompletedTask;
            case AssistantSetUpButton.CheckAgain: return setUps.CheckAgainAsync(agent);
            default: throw new ArgumentOutOfRangeException(nameof(button), button, "this button asks first");
        }
    });

    private Task OffThisThread(Func<Task> work, Action? afterwards = null) => Task.Run(async () =>
    {
        try
        {
            try { await work().ConfigureAwait(false); }
            finally { afterwards?.Invoke(); }
        }
        catch (Exception error) { problem($"Other Assistants: {error}"); }
    });
}

/// <summary>The engine's lines on the activity trail.</summary>
public static class AssistantSetUpTrail
{
    public static void Note(SetUpTrailLine line) => ActivityTrail.Note(EventFor(line.Event), line.Text);

    /// <summary>The event of the contract's name (<c>shared-rules.json</c>, <c>activityTrail.mustRecord</c>).</summary>
    public static ActivityTrail.Event EventFor(string name) => name switch
    {
        "outside assistant set-up opened" => ActivityTrail.Event.OutsideAssistantSetUpOpened,
        "outside assistant set-up record set aside" => ActivityTrail.Event.OutsideAssistantSetUpRecordSetAside,
        "outside assistant set-up started" => ActivityTrail.Event.OutsideAssistantSetUpStarted,
        "outside assistant set up" => ActivityTrail.Event.OutsideAssistantSetUp,
        "outside assistant could not be set up" => ActivityTrail.Event.OutsideAssistantCouldNotBeSetUp,
        "outside assistant set-up settled" => ActivityTrail.Event.OutsideAssistantSetUpSettled,
        "outside assistant sign-in opened" => ActivityTrail.Event.OutsideAssistantSignInOpened,
        "outside assistant sign-in checked" => ActivityTrail.Event.OutsideAssistantSignInChecked,
        "outside assistant removed" => ActivityTrail.Event.OutsideAssistantRemoved,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "no such event"),
    };
}
