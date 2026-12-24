using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>What is known about the two saved tokens, as one value (#1129; the mac's <c>SavedDeployTokens</c>).</summary>
public sealed record SavedDeployTokens(DeployAccountNeed.TokenState Cloudflare, DeployAccountNeed.TokenState Netlify)
{
    /// <summary>Nobody has answered yet, or nobody is asked (a deploy that runs by itself): greys nothing.</summary>
    public static readonly SavedDeployTokens Unknown = new(DeployAccountNeed.TokenState.Unknown, DeployAccountNeed.TokenState.Unknown);

    public DeployAccountNeed.TokenState StateOf(DeployTokenDestination destination) =>
        destination == DeployTokenDestination.Cloudflare ? Cloudflare : Netlify;

    public SavedDeployTokens With(DeployTokenDestination destination, DeployAccountNeed.TokenState state) =>
        destination == DeployTokenDestination.Cloudflare ? this with { Cloudflare = state } : this with { Netlify = state };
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
            WorkingDirectory = workingFolder,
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
/// The last answer kept about each saved token (#1129), so Deploy can be
/// greyed without asking anyone when a screen is drawn
/// (<c>deployTokens.deployGreyed</c>; the mac's <c>DeployTokenStates</c>).
/// Read with <c>--token saved</c>, which asks the token store alone, when a
/// working folder opens and before and after a deploy; Settings hands over
/// every answer it gets. In memory only.
/// </summary>
/// <param name="launcher">Who is asked: a working folder and arguments. A test gives its own.</param>
public sealed class DeployTokenStates(Func<string, IReadOnlyList<string>, Task<DeployTokenAnswer?>> launcher)
{
    private readonly object _gate = new();
    private SavedDeployTokens _tokens = SavedDeployTokens.Unknown;
    private int _started;
    private int _cloudflareIsFrom, _netlifyIsFrom;

    /// <summary>
    /// The app's own. Asks nobody until <see cref="AskTheRealLauncher"/>, which
    /// the app calls as it starts, so no unit test reads this PC's token store.
    /// </summary>
    public static DeployTokenStates Shared { get; } = new((folder, arguments) =>
        _asksTheRealLauncher ? DeployTokenLauncher.RunAsync(folder, arguments, null) : Task.FromResult<DeployTokenAnswer?>(null));

    private static volatile bool _asksTheRealLauncher;

    public static void AskTheRealLauncher() => _asksTheRealLauncher = true;

    /// <summary>What is known now.</summary>
    public SavedDeployTokens Tokens { get { lock (_gate) return _tokens; } }

    /// <summary>What is known changed, or Settings gave an answer. On whichever thread learned it; a window carries it to its own.</summary>
    public event Action? Changed;

    /// <summary>The services these destinations need a token for: none for a folder.</summary>
    public static IReadOnlyList<DeployTokenDestination> ServicesOf(IEnumerable<CourseConfiguration.DeployDestination> destinations) =>
        destinations.Where(destination => destination.Type != "local_folder")
            .Select(destination => destination.Type == "cloudflare_pages" ? DeployTokenDestination.Cloudflare : DeployTokenDestination.Netlify)
            .Distinct().ToList();

    /// <summary>
    /// Asks the token store about <paramref name="services"/> (both when none
    /// are named), all at once: each is a program to start. An answer is kept
    /// only while nothing asked or learned later has been: a reading begun
    /// before a token was changed in Settings never lands on top of the change,
    /// nor a slow reading on a newer one.
    /// </summary>
    public Task ReadAsync(string folder, IReadOnlyList<DeployTokenDestination>? services = null) =>
        Task.WhenAll((services ?? [DeployTokenDestination.Cloudflare, DeployTokenDestination.Netlify]).Select(service => ReadOneAsync(folder, service)));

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
            ref int keptIsFrom = ref (destination == DeployTokenDestination.Cloudflare ? ref _cloudflareIsFrom : ref _netlifyIsFrom);
            if (from < keptIsFrom) return;
            keptIsFrom = from;
            var now = _tokens.With(destination, StateAfter(answer, _tokens.StateOf(destination)));
            // Settings' answers are always told: an end date may be new.
            if (now == _tokens && !isFromSettings) return;
            _tokens = now;
        }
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
        if (answer.Answer == DeployTokenAnswer.NotCheckedWord && before == DeployAccountNeed.TokenState.Refused) return before;
        var state = DeployAccountNeed.StateFrom(answer);
        if (state != DeployAccountNeed.TokenState.Unknown) return state;
        return answer.Saved && before == DeployAccountNeed.TokenState.NotSaved ? DeployAccountNeed.TokenState.Unknown : before;
    }
}
