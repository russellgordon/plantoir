using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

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
    private volatile Task? _running;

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
        byte[] script = [];
        try
        {
            foreach (string host in _recipe.ReachabilityHosts.Prepend(_recipe.InstallerAddress.Host).Distinct())
                if (!await _world.AnswersAsync(host, _stop.Token).ConfigureAwait(false))
                    return Ended(SetUpEnding.NoConnection, host);
            if (_recipe.Archive is { } archive)
            {
                // Whole, its own work folder's going included: a quit waits for that.
                Task<SetUpOutcome> performing = InAWorkFolderAsync(folder => FromTheArchiveAsync(archive, folder, progress));
                _running = performing;
                return await performing.ConfigureAwait(false);
            }
            SetUpFetched fetched = await _world.FetchAsync(_recipe.InstallerAddress, _recipe.AllowedAddresses, _stop.Token).ConfigureAwait(false);
            if (fetched.Script is null) return Ended(SetUpEnding.CouldNotFetch, fetched.Refusal);
            script = fetched.Script;
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return Ended(SetUpEnding.Stopped);
        }

        return await InAWorkFolderAsync(async folder =>
        {
            // The maker's own, byte for byte.
            await File.WriteAllBytesAsync(Path.Combine(folder, ScriptName), script, _stop.Token).ConfigureAwait(false);
            return await RunAndCheckAsync(() =>
            {
                Task<SetUpExit> running = _world.RunAsync(
                    CommandFor(_recipe, _places, folder), TimeSpan.FromMinutes(LongestRunMinutes), _stop.Token);
                _running = running;
                return running;
            }, progress).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>Does <paramref name="work"/> in a folder of its own, which goes however it ends.</summary>
    private async Task<SetUpOutcome> InAWorkFolderAsync(Func<string, Task<SetUpOutcome>> work)
    {
        string workFolder = Path.Combine(_places.Temporary, $"plantoir-set-up-{_recipe.Key}-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(workFolder);
            return await work(workFolder).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return Ended(SetUpEnding.Stopped);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Ended(SetUpEnding.CouldNotStart);
        }
        finally
        {
            try { if (Directory.Exists(workFolder)) HeldFiles.RemoveAskingAgain(() => Directory.Delete(workFolder, recursive: true)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    // ---- A program published in an archive --------------------------------------

    /// <summary>
    /// The contract's steps for a maker with no set-up for Windows
    /// (<c>agents[].onWindows.archive</c>): the archive comes into the work
    /// folder and is held to the checksum its maker publishes, its one program is
    /// unpacked and checked there, and only then is the record written and the
    /// home folder touched.
    /// </summary>
    private async Task<SetUpOutcome> FromTheArchiveAsync(SetUpArchive archive, string workFolder, Action<SetUpPhase> progress)
    {
        // Its published checksum first: with nothing to hold it to, the archive is not even fetched.
        SetUpFetched checksums = await _world.FetchAsync(archive.Checksums, _recipe.AllowedAddresses, _stop.Token).ConfigureAwait(false);
        if (checksums.Script is null) return Ended(SetUpEnding.CouldNotFetch, "its published checksum: " + checksums.Refusal);
        string archiveName = Path.GetFileName(_recipe.InstallerAddress.AbsolutePath);
        if (PublishedChecksum(Encoding.UTF8.GetString(checksums.Script), archiveName) is not { } published)
            return Ended(SetUpEnding.CouldNotFetch, "no published checksum");
        string file = Path.Combine(workFolder, "download.zip");
        SetUpDownload download = await _world.DownloadAsync(
            _recipe.InstallerAddress, _recipe.AllowedAddresses, file, TimeSpan.FromMinutes(LongestRunMinutes), _stop.Token).ConfigureAwait(false);
        if (download.TookTooLong) return Ended(SetUpEnding.TookTooLong);
        if (download.Refusal.Length > 0) return Ended(SetUpEnding.CouldNotFetch, download.Refusal);
        SetUpProgram program = _recipe.Programs[0];
        string name = Path.GetFileName(_places.InHome(program.Path));
        string unpacked = Path.Combine(workFolder, name);
        try
        {
            // Held open from the check to the last read of it, so what is unpacked is what was checked.
            await using var whole = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            string checksum = Convert.ToHexString(await SHA256.HashDataAsync(whole, _stop.Token).ConfigureAwait(false));
            if (!checksum.Equals(published, StringComparison.OrdinalIgnoreCase)) return Ended(SetUpEnding.NotAsPublished, archiveName);
            whole.Position = 0;
            using var held = new ZipArchive(whole, ZipArchiveMode.Read);
            if (held.GetEntry(archive.Holds) is not { } entry) return Ended(SetUpEnding.LeftNothing, name);
            await using Stream from = entry.Open();
            await using var into = new FileStream(unpacked, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await from.CopyToAsync(into, _stop.Token).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            return Ended(SetUpEnding.CouldNotStart);
        }
        bool isTheMakers = _world.IsSignedBy(unpacked, program.SignedOrganisation);
        _stop.Token.ThrowIfCancellationRequested();
        if (!isTheMakers) return Ended(SetUpEnding.NotFromMaker, name);
        return await RunAndCheckAsync(() => PutInPlaceAsync(archive, unpacked, workFolder), progress).ConfigureAwait(false);
    }

    /// <summary>
    /// The checksum published for <paramref name="name"/>, or null when there is
    /// none (<c>archive.checksums.line</c>): 64 hexadecimal digits, a space, a
    /// space or <c>*</c>, and that exact name.
    /// </summary>
    internal static string? PublishedChecksum(string published, string name)
    {
        const int digits = 64;
        foreach (string ended in published.Split('\n'))
        {
            string line = ended.TrimEnd('\r');
            if (line.Length == digits + 2 + name.Length && line[digits] == ' ' && line[digits + 1] is ' ' or '*'
                && line.EndsWith(name, StringComparison.Ordinal) && line[..digits].All(char.IsAsciiHexDigit))
                return line[..digits];
        }
        return null;
    }

    /// <summary>
    /// Moves its maker's program into its place, never over a file that is
    /// there, and starts it once: so what it unpacks for itself is this
    /// set-up's, recorded and taken away with it, and a PC that does not allow
    /// it to start says so now.
    /// </summary>
    private async Task<SetUpExit> PutInPlaceAsync(SetUpArchive archive, string unpacked, string workFolder)
    {
        string path = _places.InHome(_recipe.Programs[0].Path);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // It is new here, so a virus scanner may have it open.
            HeldFiles.WhileHeld(() => File.Move(unpacked, path, overwrite: false), unpacked);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new SetUpExit(SetUpRunEnding.CouldNotStart);
        }
        var settingsElsewhere = new Dictionary<string, string>(_recipe.ExtraEnvironment) { [archive.SettingsFolderVariable] = workFolder };
        return await _world.RunAsync(
            new SetUpCommand(path, archive.StartedOnceWith, ChildEnvironment(_places, workFolder, settingsElsewhere), workFolder),
            TimeSpan.FromMinutes(LongestRunMinutes), _stop.Token).ConfigureAwait(false);
    }

    // ---- The record, the run and the check --------------------------------------

    private async Task<SetUpOutcome> RunAndCheckAsync(Func<Task<SetUpExit>> run, Action<SetUpPhase> progress)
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
        if (!_stop.IsCancellationRequested) exit = await run().ConfigureAwait(false);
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
