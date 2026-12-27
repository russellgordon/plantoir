namespace Plantoir.Core.Models.SetUp;

/// <summary>
/// Every sentence a teacher reads about setting up an outside assistant (#903),
/// as templates: <c>{tool}</c>, <c>{maker}</c>, <c>{menuItem}</c> and
/// <c>{other}</c>. Each is the key of the same name in <c>app-rules.json</c> →
/// <c>outsideAgents.setUp.wording</c>, held equal both ways by
/// <c>AssistantSetUpContractTests</c>.
/// </summary>
public static class AssistantSetUpWording
{
    public const string CancelButton =
        "Cancel";
    public const string CheckAgainButton =
        "Check Again";
    public const string Checking =
        "Checking that {maker} made {tool}…";
    public const string ConfirmBody =
        "Plantoir downloads {tool} from {maker} and puts it in your home folder, where it keeps itself up to date. Once it is in place, Plantoir checks that {maker} made it. You need an account with {maker} that includes {tool}, and what {tool} reads from your courses goes to {maker} under that account.";
    public const string ConfirmButton =
        "Download and Set Up";
    public const string ConfirmEducation =
        "Teachers can apply to GitHub for its education benefits, which can include GitHub Copilot. GitHub decides each application, and it can take some time.";
    public const string ConfirmEducationLink =
        "How to apply";
    public const string ConfirmPlansLink =
        "Which accounts include {tool}";
    public const string ConfirmTitle =
        "Set up {tool}?";
    public const string Downloading =
        "Downloading {tool} from {maker}…";
    public const string FailedNoConnection =
        "Plantoir couldn’t reach {maker}. If other websites open, your school’s network may be blocking {maker}.";
    public const string FailedNotFromMaker =
        "Plantoir didn’t set up {tool}: what was downloaded wasn’t made by {maker}, so Plantoir took it away again.";
    /// <summary>A PC's alone: <c>outsideAgents.setUp.onWindows.wording</c>.</summary>
    public const string FailedNotAsPublished =
        "Plantoir didn’t set up {tool}: the download isn’t the same as the one {maker} published, so Plantoir took it away again. Your school’s network may have changed or replaced it. Try again, or try on another network.";
    public const string FailedOther =
        "Plantoir couldn’t finish setting up {tool}, and took away what it had added. If your school looks after this computer, it may not allow new programs: the people who look after it can tell you.";
    public const string FailedTookTooLong =
        "Plantoir stopped setting up {tool} because it was taking far too long, and took away what it had added. Try again later, or on another network.";
    public const string InstalledSignedOut =
        "{tool} is set up. Sign in to your {maker} account to start using it.";
    public const string Interrupted =
        "Plantoir didn’t finish setting up {tool} last time. Try again to finish it.";
    public const string MenuItem =
        "Set Up an Assistant…";
    public const string NotSetUp =
        "Not set up.";
    public const string PaneIntro =
        "Plantoir works without any of these. If you have an account with one of them, Plantoir can set it up for you here, and Revise With then offers it on your courses.";
    public const string PaneTitle =
        "Other Assistants";
    public const string ReadySignInFinished =
        "{tool} is set up and its sign-in finished. Choose Revise With ▸ {menuItem} on a course to start. If {maker} turns you away there, your account may not include {tool} yet.";
    public const string ReadySignedIn =
        "{tool} is set up and you’re signed in. Choose Revise With ▸ {menuItem} on a course to start. If {maker} turns you away there, check which accounts include {tool}.";
    public const string RemoveBody =
        "Plantoir takes away the copy of {tool} it set up, and only that.";
    public const string RemoveButton =
        "Remove…";
    public const string RemoveConfirmButton =
        "Remove";
    public const string RemoveIncomplete =
        "Plantoir couldn’t take away everything it set up for {tool}. Try again, or ask for help.";
    public const string RemoveTitle =
        "Remove {tool}?";
    public const string SetUpButton =
        "Set Up…";
    public const string SetUpElsewhere =
        "Already set up, outside Plantoir. Plantoir uses it as it is and leaves it alone.";
    public const string RecordUnreadable =
        "Already set up. Plantoir uses it as it is and leaves it alone.";
    public const string OneAtATime =
        "Plantoir is setting up {other} now. You can set this one up once that has finished.";
    public const string ShowMeHowButton =
        "Show Me How";
    public const string SignInAgainButton =
        "Sign In Again…";
    public const string SignInButton =
        "Sign In…";
    public const string SignInNotConfirmed =
        "Plantoir couldn’t confirm that you’re signed in to {tool}.";
    public const string SignInWindowDone =
        "You can close this window now and go back to Plantoir.";
    public const string SignInWindowIntro =
        "Signing in to {tool}. Your web browser opens: sign in there, and answer anything asked here.";
    public const string SigningIn =
        "A window opened where {tool} signs you in. Your web browser opens too: sign in there, then come back here and choose Check Again.";
    public const string StopButton =
        "Stop";
    public const string Stopped =
        "Setting up {tool} was stopped. Plantoir took away what it had added.";
    public const string TryAgainButton =
        "Try Again";

    /// <summary>A template with the assistant's names put in.</summary>
    public static string Filled(string template, AssistantSetUpAgent agent) => template
        .Replace("{tool}", agent.DisplayName, StringComparison.Ordinal)
        .Replace("{maker}", agent.Maker, StringComparison.Ordinal)
        .Replace("{menuItem}", agent.MenuItem, StringComparison.Ordinal);

    /// <summary>The sentence a row shows in <paramref name="state"/>, before it is filled: the key of the state's own name.</summary>
    public static string LineFor(AssistantSetUpState state) => state switch
    {
        AssistantSetUpState.NotSetUp => NotSetUp,
        AssistantSetUpState.SetUpElsewhere => SetUpElsewhere,
        AssistantSetUpState.RecordUnreadable => RecordUnreadable,
        AssistantSetUpState.Downloading => Downloading,
        AssistantSetUpState.Checking => Checking,
        AssistantSetUpState.FailedNoConnection => FailedNoConnection,
        AssistantSetUpState.FailedNotFromMaker => FailedNotFromMaker,
        AssistantSetUpState.FailedNotAsPublished => FailedNotAsPublished,
        AssistantSetUpState.FailedOther => FailedOther,
        AssistantSetUpState.FailedTookTooLong => FailedTookTooLong,
        AssistantSetUpState.Stopped => Stopped,
        AssistantSetUpState.Interrupted => Interrupted,
        AssistantSetUpState.InstalledSignedOut => InstalledSignedOut,
        AssistantSetUpState.SigningIn => SigningIn,
        AssistantSetUpState.SignInNotConfirmed => SignInNotConfirmed,
        AssistantSetUpState.ReadySignedIn => ReadySignedIn,
        AssistantSetUpState.ReadySignInFinished => ReadySignInFinished,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };
}
