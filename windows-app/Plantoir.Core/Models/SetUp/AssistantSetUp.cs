using System.Runtime.InteropServices;
using Plantoir.Core.Assist;

namespace Plantoir.Core.Models.SetUp;

/// <summary>
/// One outside assistant Plantoir knows how to set up (#903). Its facts are
/// <c>app-rules.json</c> → <c>outsideAgents.setUp.agents[]</c>, those of this PC
/// under <c>onWindows</c>.
/// </summary>
public sealed record AssistantSetUpAgent(string Key, string DisplayName, string Maker, string MenuItem)
{
    /// <summary>How it is set up on a PC; null while there is no way settled, and then no set-up is started.</summary>
    public required SetUpRecipe? Recipe { get; init; }

    /// <summary>What starts the maker's own sign-in, after the program.</summary>
    public required IReadOnlyList<string> SignInArguments { get; init; }

    /// <summary>What asks whether the teacher is signed in, by exit code only; null where the maker has no such question.</summary>
    public required IReadOnlyList<string>? SignedInCheckArguments { get; init; }

    /// <summary>What <see cref="SignedInCheckArguments"/> exits with when signed in.</summary>
    public int SignedInExitCode { get; init; }

    /// <summary>The maker's page that says which accounts include it.</summary>
    public required Uri PlansPage { get; init; }

    /// <summary>Help's page on the maker's education benefits, or null.</summary>
    public string? EducationHelpAnchor { get; init; }
}

/// <summary>The assistants, in the pane's order, and where the doors find them.</summary>
public static class AssistantSetUp
{
    /// <summary>What the record calls an assistant's set-up.</summary>
    public const string RecordKind = "assistant";

    /// <summary><c>outsideAgents.setUp.helpAnchor</c>.</summary>
    public const string HelpAnchor = "set-up-assistant";

    /// <summary>Copilot's <c>onWindows.installerURL</c>, before this PC's kind is put in it.</summary>
    internal const string CopilotArchive = "https://github.com/github/copilot-cli/releases/latest/download/copilot-win32-{architecture}.zip";

    /// <summary>GitHub's checksums of the same release's files (<c>archive.checksums.publishedAt</c>), read at each set-up.</summary>
    internal const string CopilotChecksums = "https://github.com/github/copilot-cli/releases/latest/download/SHA256SUMS.txt";

    private static readonly IReadOnlyDictionary<string, string> NothingMore = new Dictionary<string, string>();

    /// <summary>
    /// GitHub's own program and nothing else (Russell, ruling 245.2, #903): not
    /// WinGet, whose package also puts PowerShell 7 on the PC.
    /// </summary>
    public static readonly AssistantSetUpAgent Copilot = new("copilot", "GitHub Copilot", "GitHub", CopilotLauncher.MenuItemTitle)
    {
        Recipe = new SetUpRecipe("copilot", "GitHub Copilot", "GitHub")
        {
            InstallerAddress = new Uri(CopilotArchive.Replace("{architecture}", RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64")),
            // The last is this one repository's own folder there: the host serves everybody's.
            AllowedAddresses =
            [
                "https://github.com/github/copilot-cli/releases/",
                "https://release-assets.githubusercontent.com/github-production-release-asset/585860664/",
            ],
            ReachabilityHosts = ["github.com", "release-assets.githubusercontent.com"],
            ExtraEnvironment = NothingMore,
            Archive = new SetUpArchive("copilot.exe", ["--version"], "COPILOT_HOME", new Uri(CopilotChecksums)),
            Programs = [new SetUpProgram(".local/bin/copilot.exe", CopilotIdentity.SignedOrganisation, Required: true, UpdatesLeave: "copilot.exe.old-<number>-<number>")],
            // The last is where the program unpacks itself and keeps its updates.
            Removes = [".local/bin/copilot.exe", "AppData/Local/copilot"],
            Keeps = [".copilot", "the GitHub Copilot sign-in, wherever GitHub keeps it"],
            PathEntries = [],
        },
        SignInArguments = ["login"],
        SignedInCheckArguments = null,
        PlansPage = new Uri("https://docs.github.com/en/copilot/get-started/plans"),
        EducationHelpAnchor = "github-education",
    };

    public static readonly AssistantSetUpAgent Claude = new("claude", "Claude Code", "Anthropic", ClaudeCodeLauncher.MenuItemTitle)
    {
        Recipe = new SetUpRecipe("claude", "Claude Code", "Anthropic")
        {
            InstallerAddress = new Uri("https://claude.ai/install.ps1"),
            AllowedAddresses = ["https://claude.ai/install.ps1", "https://downloads.claude.ai/claude-code-releases/"],
            ReachabilityHosts = ["downloads.claude.ai"],
            ExtraEnvironment = NothingMore,
            Programs = [new SetUpProgram(".local/bin/claude.exe", "Anthropic, PBC", Required: true)],
            // The last is where a stopped run would leave a part of the download.
            Removes = [".local/bin/claude.exe", ".local/share/claude", ".claude/downloads"],
            Keeps = [".claude.json", "everything else in .claude"],
            PathEntries = [".local/bin"],
        },
        SignInArguments = ["auth", "login"],
        SignedInCheckArguments = ["auth", "status"],
        PlansPage = new Uri("https://code.claude.com/docs/en/setup"),
    };

    public static readonly AssistantSetUpAgent Codex = new("codex", "Codex", "OpenAI", CodexLauncher.MenuItemTitle)
    {
        Recipe = new SetUpRecipe("codex", "Codex", "OpenAI")
        {
            InstallerAddress = new Uri("https://chatgpt.com/codex/install.ps1"),
            AllowedAddresses = ["https://chatgpt.com/codex/install.ps1", "https://releases.openai.com/codex/"],
            ReachabilityHosts = ["releases.openai.com"],
            ExtraEnvironment = new Dictionary<string, string> { ["CODEX_NON_INTERACTIVE"] = "1" },
            Programs =
            [
                new SetUpProgram(CodexLauncher.InstallersFolder + "/codex.exe", "OpenAI OpCo, LLC", Required: true),
                new SetUpProgram(CodexLauncher.InstallersFolder + "/codex-code-mode-host.exe", "OpenAI OpCo, LLC", Required: false),
            ],
            Removes = [CodexLauncher.InstallersFolder, ".codex/packages/standalone"],
            Keeps = [".codex/auth.json", ".codex/config.toml", "everything else in .codex"],
            PathEntries = [CodexLauncher.InstallersFolder],
        },
        SignInArguments = ["login"],
        SignedInCheckArguments = ["login", "status"],
        PlansPage = new Uri("https://learn.chatgpt.com/docs/pricing"),
    };

    /// <summary>In the pane's order.</summary>
    public static readonly IReadOnlyList<AssistantSetUpAgent> Agents = [Copilot, Claude, Codex];

    /// <summary>Whether the door already finds it: the search Revise With draws on. Reads the disk, and a program's signature.</summary>
    public static bool DoorFindsIt(string key) => key switch
    {
        "claude" => ClaudeCodeLauncher.FindClaude() is not null,
        "codex" => CodexLauncher.FindCodex() is not null,
        "copilot" => CopilotLauncher.FindCopilot() is not null,
        _ => false,
    };
}

/// <summary>What a row of the pane shows; its sentence is the wording of the same name.</summary>
public enum AssistantSetUpState
{
    NotSetUp,
    SetUpElsewhere,
    RecordUnreadable,
    Downloading,
    Checking,
    FailedNoConnection,
    FailedNotFromMaker,
    FailedNotAsPublished,
    FailedOther,
    FailedTookTooLong,
    Stopped,
    Interrupted,
    InstalledSignedOut,
    SigningIn,
    SignInNotConfirmed,
    ReadySignedIn,
    ReadySignInFinished,
}

/// <summary>What the sign-in window has reported.</summary>
public enum SignInProgress
{
    NotAsked,
    WindowOpen,
    Finished,
}

/// <summary>What the maker's signed-in question answered.</summary>
public enum SignedInAnswer
{
    NotAsked,
    SignedIn,
    NotSignedIn,
}

/// <summary>What is true of one assistant now (<c>outsideAgents.setUp.stateCases.how</c>).</summary>
public sealed record AssistantSetUpFacts
{
    /// <summary>The door finds the program, anyone's.</summary>
    public bool Found { get; init; }

    /// <summary>What the record holds for it.</summary>
    public SetUpRecordState? Recorded { get; init; }

    /// <summary>Where a set-up under way has got to, or null.</summary>
    public SetUpPhase? UnderWay { get; init; }

    /// <summary>How this session's last set-up of it ended.</summary>
    public SetUpEnding? LastEnding { get; init; }

    public SignInProgress SignIn { get; init; }

    /// <summary>The sign-in window's exit code, once <see cref="SignInProgress.Finished"/>.</summary>
    public int SignInCode { get; init; }

    public SignedInAnswer Answer { get; init; }
    public bool HasSignedInCheck { get; init; }

    /// <summary>A record that could not be read was set aside, and this was found then.</summary>
    public bool RecordSetAside { get; init; }
}

/// <summary>The one rule every view reads, run by the contract's <c>stateCases</c>.</summary>
public static class AssistantSetUpStates
{
    public static AssistantSetUpState Decide(AssistantSetUpFacts facts)
    {
        if (facts.UnderWay is { } phase)
            return phase == SetUpPhase.Checking ? AssistantSetUpState.Checking : AssistantSetUpState.Downloading;
        if (facts.Recorded == SetUpRecordState.Installing) return AssistantSetUpState.Interrupted;
        if (facts.Found)
        {
            if (facts.Recorded == SetUpRecordState.Installed) return OnceSetUp(facts);
            return facts.RecordSetAside ? AssistantSetUpState.RecordUnreadable : AssistantSetUpState.SetUpElsewhere;
        }
        return facts.LastEnding switch
        {
            null or SetUpEnding.Finished => AssistantSetUpState.NotSetUp,
            SetUpEnding.NoConnection => AssistantSetUpState.FailedNoConnection,
            SetUpEnding.NotFromMaker => AssistantSetUpState.FailedNotFromMaker,
            SetUpEnding.NotAsPublished => AssistantSetUpState.FailedNotAsPublished,
            SetUpEnding.TookTooLong => AssistantSetUpState.FailedTookTooLong,
            SetUpEnding.Stopped => AssistantSetUpState.Stopped,
            _ => AssistantSetUpState.FailedOther,
        };
    }

    private static AssistantSetUpState OnceSetUp(AssistantSetUpFacts facts)
    {
        switch (facts.SignIn)
        {
            case SignInProgress.WindowOpen:
                return AssistantSetUpState.SigningIn;
            case SignInProgress.Finished:
                if (facts.SignInCode != 0) return AssistantSetUpState.SignInNotConfirmed;
                if (!facts.HasSignedInCheck) return AssistantSetUpState.ReadySignInFinished;
                return facts.Answer switch
                {
                    SignedInAnswer.SignedIn => AssistantSetUpState.ReadySignedIn,
                    SignedInAnswer.NotSignedIn => AssistantSetUpState.SignInNotConfirmed,
                    _ => AssistantSetUpState.SigningIn,
                };
            default:
                return facts.Answer == SignedInAnswer.SignedIn ? AssistantSetUpState.ReadySignedIn : AssistantSetUpState.InstalledSignedOut;
        }
    }

    /// <summary>Whether a row in this state draws Set Up or Try Again, the only rows the one-at-a-time line belongs under.</summary>
    public static bool OffersSetUp(AssistantSetUpState state) => state is
        AssistantSetUpState.NotSetUp or AssistantSetUpState.FailedNoConnection or AssistantSetUpState.FailedNotFromMaker
        or AssistantSetUpState.FailedNotAsPublished or AssistantSetUpState.FailedOther or AssistantSetUpState.FailedTookTooLong or AssistantSetUpState.Stopped
        or AssistantSetUpState.Interrupted;
}
