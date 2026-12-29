using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>What is known about the saved tokens, as one value (#1129; the mac's <c>SavedDeployTokens</c>).</summary>
public sealed record SavedDeployTokens(DeployAccountNeed.TokenState Cloudflare, DeployAccountNeed.TokenState Netlify,
                                       DeployAccountNeed.TokenState GitHub = DeployAccountNeed.TokenState.Unknown)
{
    /// <summary>Nobody has answered yet, or nobody is asked (a deploy that runs by itself): greys nothing.</summary>
    public static readonly SavedDeployTokens Unknown = new(DeployAccountNeed.TokenState.Unknown, DeployAccountNeed.TokenState.Unknown);

    public DeployAccountNeed.TokenState StateOf(DeployTokenDestination destination) => destination switch
    {
        DeployTokenDestination.Cloudflare => Cloudflare,
        DeployTokenDestination.GitHub => GitHub,
        _ => Netlify,
    };

    public SavedDeployTokens With(DeployTokenDestination destination, DeployAccountNeed.TokenState state) => destination switch
    {
        DeployTokenDestination.Cloudflare => this with { Cloudflare = state },
        DeployTokenDestination.GitHub => this with { GitHub = state },
        _ => this with { Netlify = state },
    };
}

/// <summary>
/// Runs <c>deploy.ps1 --token ...</c> in a working folder and reads its one
/// line of JSON (<c>deployTokens.launcherMode</c>). The app never reads or
/// writes the token store itself. A pasted token goes to the launcher's
/// standard input and nowhere else: never an argument, the environment, the
/// trail or a log.
/// </summary>
public static class DeployTokenLauncher
{
    /// <summary>The launcher's arguments for one action.</summary>
    public static IReadOnlyList<string> Arguments(string action, DeployTokenDestination destination, string? accountId, bool useAnyway = false)
    {
        var arguments = new List<string> { "--token", action, "--target", DeployTokenAnswer.LauncherTarget(destination) };
        string account = (accountId ?? "").Trim();
        if (destination == DeployTokenDestination.Cloudflare && account.Length > 0)
        {
            arguments.Add("--account");
            arguments.Add(account);
        }
        if (useAnyway) arguments.Add("--use-anyway");
        return arguments;
    }

    /// <summary>Whether a working folder has a launcher to ask.</summary>
    public static bool CanBeAskedIn(string folder) => File.Exists(Path.Combine(folder, DeployCommand.ScriptName));

    /// <summary>How the launcher is started; <paramref name="input"/> is not part of it, so no caller can log it.</summary>
    internal static ProcessStartInfo StartInfo(string workingFolder, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            // Never the working folder: Windows lets nobody rename, move or delete a folder a
            // program was started in, and this one can outlast the teacher's stay there. The
            // launcher is named by its whole path and goes to its own folder by itself.
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // No byte-order mark: it would arrive as part of the token.
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        LauncherEnvironment.Apply(start);
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File",
                                            Path.Combine(workingFolder, DeployCommand.ScriptName) })
            start.ArgumentList.Add(argument);
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }

    /// <summary>What the launcher answered, or null when it could not be run or answered in some other shape.</summary>
    public static Task<DeployTokenAnswer?> RunAsync(string workingFolder, IReadOnlyList<string> arguments, string? input) =>
        Task.Run(() => Run(workingFolder, arguments, input));

    /// <summary><see cref="RunAsync"/> for a caller with no thread to keep free: an assistant's own process.</summary>
    public static DeployTokenAnswer? Run(string workingFolder, IReadOnlyList<string> arguments, string? input)
    {
        if (!CanBeAskedIn(workingFolder)) return null;
        try
        {
            using Process? process = Process.Start(StartInfo(workingFolder, arguments));
            if (process is null) return null;
            // Both outputs are read while the token is written, so neither side waits for the other.
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> unread = process.StandardError.ReadToEndAsync();
            try
            {
                if (input is not null) process.StandardInput.Write(input);
                process.StandardInput.Close();
            }
            catch (IOException) { /* It exited without reading; its answer says why. */ }
            string printed = output.GetAwaiter().GetResult();
            unread.GetAwaiter().GetResult();
            process.WaitForExit();
            return DeployTokenAnswer.Parse(printed);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}

/// <summary>
/// Where a token known not to work is remembered across a quit (ruling 209,
/// <c>deployTokens.deployGreyed.remembered</c>): one word for each service in
/// the app's own settings, beside the token's end date. Never the token.
/// </summary>
/// <param name="settings">The settings to read, and to write to.</param>
/// <param name="writing">
/// Runs a write on the thread the app changes its settings on. Null for a
/// process that only reads them, an assistant's own: it would save over what
/// the app has changed since.
/// </param>
public sealed class KeptTokenStates(Func<AppSettings> settings, Action<Action>? writing)
{
    public bool OnlyReads => writing is null;

    /// <summary>What is kept about one token, or null when nothing is.</summary>
    public DeployAccountNeed.TokenState? StateOf(DeployTokenDestination destination)
    {
        AppSettings now = settings();
        string kept = destination switch
        {
            DeployTokenDestination.Cloudflare => now.CloudflareTokenNotWorking,
            DeployTokenDestination.GitHub => now.GitHubTokenNotWorking,
            _ => now.NetlifyTokenNotWorking,
        };
        return kept switch
        {
            "refused" => DeployAccountNeed.TokenState.Refused,
            "cannotUseAccount" => DeployAccountNeed.TokenState.CannotUseAccount,
            _ => null,
        };
    }

    /// <summary>
    /// Keeps what is known of one token. <paramref name="known"/> is asked as
    /// the write is made, so a write that waited its turn never puts back
    /// something older.
    /// </summary>
    public void Keep(DeployTokenDestination destination, Func<DeployAccountNeed.TokenState> known) => writing?.Invoke(() =>
    {
        string word = known() switch
        {
            DeployAccountNeed.TokenState.Refused => "refused",
            DeployAccountNeed.TokenState.CannotUseAccount => "cannotUseAccount",
            _ => "",
        };
        AppSettings now = settings();
        if (destination == DeployTokenDestination.Cloudflare)
        {
            if (now.CloudflareTokenNotWorking == word) return;
            now.CloudflareTokenNotWorking = word;
        }
        else if (destination == DeployTokenDestination.GitHub)
        {
            if (now.GitHubTokenNotWorking == word) return;
            now.GitHubTokenNotWorking = word;
        }
        else
        {
            if (now.NetlifyTokenNotWorking == word) return;
            now.NetlifyTokenNotWorking = word;
        }
        now.Save();
    });
}

/// <summary>
/// The last answer kept about each saved token (#1129), so Deploy can be
/// greyed without asking anyone when a screen is drawn
/// (<c>deployTokens.deployGreyed</c>; the mac's <c>DeployTokenStates</c>).
/// Read with <c>--token saved</c>, which asks the token store alone, when a
/// working folder opens and before and after a deploy; Settings hands over
/// every answer it gets. In memory, except that a token is known not to work:
/// that is remembered across a quit (<see cref="KeptTokenStates"/>).
/// </summary>
/// <param name="launcher">Who is asked: a working folder and arguments. A test gives its own.</param>
public sealed class DeployTokenStates(Func<string, IReadOnlyList<string>, Task<DeployTokenAnswer?>> launcher)
{
    private readonly object _gate = new();
    private SavedDeployTokens _tokens = SavedDeployTokens.Unknown;
    private int _started;
    /// <summary>Which reading each kept answer is from; read and written under <see cref="_gate"/>.</summary>
    private readonly Dictionary<DeployTokenDestination, int> _isFrom = new();
    private KeptTokenStates? _kept;

    /// <summary>
    /// The app's own. Asks nobody until <see cref="AskTheRealLauncher"/>, which
    /// the app calls as it starts, so no unit test reads this PC's token store.
    /// </summary>
    public static DeployTokenStates Shared { get; } = new((folder, arguments) =>
        _asksTheRealLauncher ? DeployTokenLauncher.RunAsync(folder, arguments, null) : Task.FromResult<DeployTokenAnswer?>(null));

    private static volatile bool _asksTheRealLauncher;

    public static void AskTheRealLauncher() => _asksTheRealLauncher = true;

    /// <summary>
    /// Remembers in <paramref name="kept"/> from now on, and begins with what
    /// it holds. The app and an assistant's own process call it as they start;
    /// a unit test's states remember nothing unless it does.
    /// </summary>
    public void RememberIn(KeptTokenStates kept)
    {
        lock (_gate) _kept = kept;
        BringInWhatIsKept(kept);
    }

    /// <summary>What is kept is the truth: a refusal not kept any more has been taken back.</summary>
    private void BringInWhatIsKept(KeptTokenStates kept)
    {
        lock (_gate)
        {
            var before = _tokens;
            foreach (var destination in EveryService)
            {
                if (kept.StateOf(destination) is { } state) _tokens = _tokens.With(destination, state);
                else if (IsKeptAcrossAQuit(_tokens.StateOf(destination))) _tokens = _tokens.With(destination, DeployAccountNeed.TokenState.Unknown);
            }
            if (_tokens == before) return;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// The stored Cloudflare Account ID changed: a token that could not use the
    /// old account is a saved one again. A refused token stays refused.
    /// </summary>
    public void AccountIdChanged()
    {
        lock (_gate)
        {
            if (_tokens.Cloudflare != DeployAccountNeed.TokenState.CannotUseAccount) return;
            _tokens = _tokens with { Cloudflare = DeployAccountNeed.TokenState.Saved };
        }
        Remember(DeployTokenDestination.Cloudflare);
        Changed?.Invoke();
    }

    private void Remember(DeployTokenDestination destination)
    {
        KeptTokenStates? kept;
        lock (_gate) kept = _kept;
        kept?.Keep(destination, () => Tokens.StateOf(destination));
    }

    private static bool IsKeptAcrossAQuit(DeployAccountNeed.TokenState state) =>
        state is DeployAccountNeed.TokenState.Refused or DeployAccountNeed.TokenState.CannotUseAccount;

    /// <summary>What is known now.</summary>
    public SavedDeployTokens Tokens { get { lock (_gate) return _tokens; } }

    /// <summary>What is known changed, or Settings gave an answer. On whichever thread learned it; a window carries it to its own.</summary>
    public event Action? Changed;

    /// <summary>Every service a token is kept for.</summary>
    public static readonly IReadOnlyList<DeployTokenDestination> EveryService =
        [DeployTokenDestination.Cloudflare, DeployTokenDestination.Netlify, DeployTokenDestination.GitHub];

    /// <summary>The services these destinations need a token for: none for a folder.</summary>
    public static IReadOnlyList<DeployTokenDestination> ServicesOf(IEnumerable<CourseConfiguration.DeployDestination> destinations) =>
        destinations.Select(destination => DeployTokenAnswer.ServiceFor(destination.Type))
            .OfType<DeployTokenDestination>()
            .Distinct().ToList();

    /// <summary>
    /// Asks the token store about <paramref name="services"/> (every one when none
    /// are named), all at once: each is a program to start. An answer is kept
    /// only while nothing asked or learned later has been: a reading begun
    /// before a token was changed in Settings never lands on top of the change,
    /// nor a slow reading on a newer one.
    /// </summary>
    public Task ReadAsync(string folder, IReadOnlyList<DeployTokenDestination>? services = null)
    {
        KeptTokenStates? kept;
        lock (_gate) kept = _kept;
        // The app may have learned something since this process last looked.
        if (kept is { OnlyReads: true }) BringInWhatIsKept(kept);
        return Task.WhenAll((services ?? EveryService).Select(service => ReadOneAsync(folder, service)));
    }

    private async Task ReadOneAsync(string folder, DeployTokenDestination destination)
    {
        int from;
        lock (_gate) from = ++_started;
        if (await launcher(folder, DeployTokenLauncher.Arguments("saved", destination, "")).ConfigureAwait(false) is { } answer)
            Keep(answer, destination, from, isFromSettings: false);
    }

    /// <summary>Takes an answer the Settings pane got.</summary>
    public void Learn(DeployTokenAnswer answer, DeployTokenDestination destination)
    {
        int from;
        lock (_gate) from = ++_started;
        Keep(answer, destination, from, isFromSettings: true);
    }

    private void Keep(DeployTokenAnswer answer, DeployTokenDestination destination, int from, bool isFromSettings)
    {
        lock (_gate)
        {
            if (from < _isFrom.GetValueOrDefault(destination)) return;
            _isFrom[destination] = from;
            var now = _tokens.With(destination, StateAfter(answer, _tokens.StateOf(destination)));
            // Settings' answers are always told: an end date may be new.
            if (now == _tokens && !isFromSettings) return;
            _tokens = now;
        }
        Remember(destination);
        Changed?.Invoke();
    }

    /// <summary>
    /// What is known after an answer, given what was known before it. The
    /// store saying a token is there takes back no refusal, and no answer
    /// changes nothing, except that a token now said to be there is no longer
    /// said to be missing.
    /// </summary>
    public static DeployAccountNeed.TokenState StateAfter(DeployTokenAnswer answer, DeployAccountNeed.TokenState before)
    {
        if (answer.Answer == DeployTokenAnswer.NotCheckedWord && IsKeptAcrossAQuit(before)) return before;
        var state = DeployAccountNeed.StateFrom(answer);
        if (state != DeployAccountNeed.TokenState.Unknown) return state;
        return answer.Saved && before == DeployAccountNeed.TokenState.NotSaved ? DeployAccountNeed.TokenState.Unknown : before;
    }
}
