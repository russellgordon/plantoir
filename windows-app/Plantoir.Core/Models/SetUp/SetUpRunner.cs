namespace Plantoir.Core.Models.SetUp;

/// <summary>
/// One set-up of one program, from the press of the button to the record
/// (#903; the mac's <c>SetUpRunner</c>, and <c>outsideAgents.setUp.steps</c> in
/// its order). Nothing here knows about assistants, and nothing here is thrown
/// for a set-up that did not work: every end is a <see cref="SetUpOutcome"/>.
/// </summary>
/// <remarks>
/// Stop ends the set-up and everything it started at once, and asks nothing of
/// it first: what a stopped run made is taken away here, so it has nothing of
/// its own to tidy (<c>childEnvironment.onWindows.stop</c>). The contract's
/// <c>stopGraceSeconds</c> is the mac's.
/// </remarks>
public sealed class SetUpRunner
{
    /// <summary>The contract's <c>longestRunMinutes</c>.</summary>
    public const int LongestRunMinutes = 30;

    /// <summary>The contract's <c>quitGraceMilliseconds</c>: how long a quit waits to see the set-up gone.</summary>
    public const int QuitGraceMilliseconds = 500;

    /// <summary>The names a set-up's environment is built from (<c>childEnvironment.onWindows.names</c>). Nothing else is passed.</summary>
    public static readonly IReadOnlyList<string> ChildEnvironmentNames =
    [
        "SystemRoot", "windir", "SystemDrive", "ComSpec", "OS", "PATHEXT", "PROCESSOR_ARCHITECTURE",
        "ProgramData", "ProgramFiles", "USERNAME", "USERPROFILE", "HOMEDRIVE", "HOMEPATH",
        "APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "Path",
    ];

    private readonly SetUpRecipe _recipe;
    private readonly string _kind;
    private readonly SetUpPlaces _places;
    private readonly ISetUpWorld _world;
    private readonly SetUpRecord _record;
    private readonly CancellationTokenSource _stop = new();
    private volatile bool _leaving;
    private volatile Task<SetUpExit>? _running;

    public SetUpRunner(SetUpRecipe recipe, string kind, SetUpPlaces places, ISetUpWorld world)
    {
        _recipe = recipe;
        _kind = kind;
        _places = places;
        _world = world;
        _record = new SetUpRecord(places, world);
    }

    // ---- The child's environment and command ------------------------------------

    /// <summary>
    /// The whole environment, built from the account and from Windows itself,
    /// never from what this Plantoir was started with: a <c>GITHUB_TOKEN</c>, a
    /// <c>CODEX_HOME</c> or a second copy of a tool on the search path never
    /// reaches a set-up.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ChildEnvironment(SetUpPlaces places, string temporary,
                                                                       IReadOnlyDictionary<string, string> extra)
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string system = Environment.SystemDirectory;
        string drive = Path.GetPathRoot(places.Home) ?? "";
        var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = windows,
            ["windir"] = windows,
            ["SystemDrive"] = (Path.GetPathRoot(windows) ?? "").TrimEnd('\\'),
            ["ComSpec"] = Path.Combine(system, "cmd.exe"),
            ["OS"] = "Windows_NT",
            ["PATHEXT"] = ".COM;.EXE;.BAT;.CMD",
            ["PROCESSOR_ARCHITECTURE"] =
                System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64
                    ? "ARM64" : "AMD64",
            ["ProgramData"] = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            ["ProgramFiles"] = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            ["USERNAME"] = places.UserName,
            ["USERPROFILE"] = places.Home,
            ["HOMEDRIVE"] = drive.TrimEnd('\\'),
            ["HOMEPATH"] = "\\" + places.Home[drive.Length..],
            ["APPDATA"] = places.Roaming,
            ["LOCALAPPDATA"] = places.InHome("AppData/Local"),
            ["TEMP"] = temporary,
            ["TMP"] = temporary,
            ["Path"] = string.Join(';', system, windows, Path.Combine(system, "Wbem"), PowerShellFolder),
        };
        foreach (var (name, value) in extra) environment[name] = value;
        return environment;
    }

    private static string PowerShellFolder => Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0");

    private const string ScriptName = "set-up.ps1";

    /// <summary>
    /// Waits for the line that says it is held with everything it starts
    /// (<see cref="LiveSetUpWorld.RunAsync"/>), then runs the maker's set-up as a
    /// file, so that its exit code is its own. No path is in it: the set-up is in
    /// the working folder.
    /// </summary>
    private const string WaitThenRun =
        "[void][Console]::In.ReadLine(); & \"$PSHOME\\powershell.exe\" -NoLogo -NoProfile -NonInteractive "
        + "-ExecutionPolicy Bypass -File .\\" + ScriptName + "; exit $LASTEXITCODE";

    internal static SetUpCommand CommandFor(SetUpRecipe recipe, SetUpPlaces places, string workFolder) => new(
        Path.Combine(PowerShellFolder, "powershell.exe"),
        ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", WaitThenRun],
        ChildEnvironment(places, workFolder, recipe.ExtraEnvironment),
        workFolder);

    // ---- Stopping ---------------------------------------------------------------

    /// <summary>Ends the set-up and everything it started. Safe before it starts and after it has ended.</summary>
    public void Stop() => _stop.Cancel();

    /// <summary>
    /// For a quit: ends it before the app goes, and leaves the record
    /// <see cref="SetUpRecordState.Installing"/> for the next launch to settle.
    /// </summary>
    public void StopNow()
    {
        _leaving = true;
        _stop.Cancel();
        if (_running is { } running) Task.WaitAny([running], QuitGraceMilliseconds);
    }

    // ---- The set-up -------------------------------------------------------------

    /// <summary>The whole set-up. <paramref name="progress"/> is told when checking begins, on whichever thread that is.</summary>
    public async Task<SetUpOutcome> PerformAsync(Action<SetUpPhase> progress)
    {
        byte[] script;
        try
        {
            foreach (string host in _recipe.ReachabilityHosts.Prepend(_recipe.InstallerAddress.Host).Distinct())
                if (!await _world.AnswersAsync(host, _stop.Token).ConfigureAwait(false))
                    return Ended(SetUpEnding.NoConnection, host);
            SetUpFetched fetched = await _world.FetchAsync(_recipe.InstallerAddress, _recipe.AllowedAddresses, _stop.Token).ConfigureAwait(false);
            if (fetched.Script is null) return Ended(SetUpEnding.CouldNotFetch, fetched.Refusal);
            script = fetched.Script;
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return Ended(SetUpEnding.Stopped);
        }

        string workFolder = Path.Combine(_places.Temporary, $"plantoir-set-up-{_recipe.Key}-{Guid.NewGuid():N}");
        try
        {
            try
            {
                Directory.CreateDirectory(workFolder);
                // The maker's own, byte for byte.
                await File.WriteAllBytesAsync(Path.Combine(workFolder, ScriptName), script, _stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return Ended(SetUpEnding.Stopped);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return Ended(SetUpEnding.CouldNotStart);
            }
            return await RunAndCheckAsync(workFolder, progress).ConfigureAwait(false);
        }
        finally
        {
            try { if (Directory.Exists(workFolder)) HeldFiles.RemoveAskingAgain(() => Directory.Delete(workFolder, recursive: true)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private async Task<SetUpOutcome> RunAndCheckAsync(string workFolder, Action<SetUpPhase> progress)
    {
        DateTimeOffset started = DateTimeOffset.UtcNow;
        SetUpRecordEntry? previous;
        SetUpSnapshot before;
        try
        {
            previous = _record.EntryFor(_recipe.Key);
            before = _record.Look(_recipe);
            // The record first, holding what is here now.
            _record.Store(new SetUpRecordEntry
            {
                Key = _recipe.Key,
                Kind = _kind,
                State = SetUpRecordState.Installing,
                Started = started,
                Before = before,
                Created = previous?.Created ?? [],
                CreatedFolders = previous?.CreatedFolders ?? [],
                PathEntries = previous?.PathEntries ?? [],
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Ended(SetUpEnding.CouldNotRecord);
        }

        var exit = new SetUpExit(SetUpRunEnding.CouldNotStart);
        if (!_stop.IsCancellationRequested)
        {
            Task<SetUpExit> running = _world.RunAsync(
                CommandFor(_recipe, _places, workFolder), TimeSpan.FromMinutes(LongestRunMinutes), _stop.Token);
            _running = running;
            exit = await running.ConfigureAwait(false);
        }
        // The app is going: the next launch settles what the record says is still installing.
        if (_leaving) return Ended(SetUpEnding.Stopped);

        progress(SetUpPhase.Checking);
        SetUpRecordEntry thisRun = _record.ChangesSince(before, _recipe, _kind, started);
        SetUpOutcome outcome =
            _stop.IsCancellationRequested ? Ended(SetUpEnding.Stopped)
            : exit.Ending == SetUpRunEnding.TimedOut ? Ended(SetUpEnding.TookTooLong)
            : exit.Ending == SetUpRunEnding.CouldNotStart ? Ended(SetUpEnding.CouldNotStart)
            : exit.Code != 0 ? Ended(SetUpEnding.Exited, exit.Code.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : CheckPrograms(_recipe, _places, _world);
        try
        {
            if (outcome.Ending == SetUpEnding.Finished)
            {
                _record.Store(Merged(thisRun, previous));
                return outcome;
            }
            TakeBack(_record, thisRun, _recipe, previous);
            return outcome;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (outcome.Ending != SetUpEnding.Finished) return outcome;
            _record.TakeAway(thisRun, _recipe);
            return Ended(SetUpEnding.CouldNotRecord);
        }
    }

    private static SetUpOutcome Ended(SetUpEnding ending, string detail = "") => new(ending, detail);

    /// <summary>Takes away what one run added, and puts the record back as it was before it.</summary>
    private static void TakeBack(SetUpRecord record, SetUpRecordEntry run, SetUpRecipe recipe, SetUpRecordEntry? previous)
    {
        record.TakeAway(run, recipe);
        if (previous is null) record.Forget(recipe.Key);
        else record.Store(previous);
    }

    /// <summary>A run's changes added to an earlier set-up's of the same program, so that Remove takes away both.</summary>
    private static SetUpRecordEntry Merged(SetUpRecordEntry run, SetUpRecordEntry? previous) => previous is null ? run : run with
    {
        Started = previous.Started,
        Created = run.Created.Union(previous.Created).ToList(),
        CreatedFolders = run.CreatedFolders.Union(previous.CreatedFolders).ToList(),
        PathEntries = run.PathEntries.Union(previous.PathEntries).ToList(),
    };

    /// <summary>Every program the recipe names: there, and its maker's.</summary>
    private static SetUpOutcome CheckPrograms(SetUpRecipe recipe, SetUpPlaces places, ISetUpWorld world)
    {
        foreach (SetUpProgram program in recipe.Programs)
        {
            string path = places.InHome(program.Path);
            if (!File.Exists(path))
            {
                if (program.Required) return Ended(SetUpEnding.LeftNothing, Path.GetFileName(path));
                continue;
            }
            if (!world.IsSignedBy(path, program.SignedOrganisation)) return Ended(SetUpEnding.NotFromMaker, Path.GetFileName(path));
        }
        return Ended(SetUpEnding.Finished);
    }

    // ---- A set-up cut short -----------------------------------------------------

    /// <summary>
    /// Settles one the record still calls installing (<c>record.atLaunch</c>):
    /// completed when what it needs is there and its maker's, otherwise what it
    /// added is taken away and it is forgotten. True when it is now finished.
    /// Reads whole programs, so never on the interface's thread.
    /// </summary>
    public static bool Settle(SetUpRecordEntry cutShort, SetUpRecipe recipe, SetUpPlaces places, ISetUpWorld world)
    {
        var record = new SetUpRecord(places, world);
        if (cutShort.Before is null)
        {
            record.Forget(cutShort.Key);
            return false;
        }
        SetUpRecordEntry thisRun = record.ChangesSince(cutShort.Before, recipe, cutShort.Kind, cutShort.Started);
        // What an earlier, finished set-up recorded is in the entry's own lists.
        SetUpRecordEntry? previous = cutShort.Created.Count == 0 && cutShort.PathEntries.Count == 0
            ? null
            : cutShort with { State = SetUpRecordState.Installed, Before = null };
        if (CheckPrograms(recipe, places, world).Ending == SetUpEnding.Finished)
        {
            record.Store(Merged(thisRun, previous));
            return true;
        }
        TakeBack(record, thisRun, recipe, previous);
        return false;
    }
}
