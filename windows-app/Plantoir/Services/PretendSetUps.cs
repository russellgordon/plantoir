#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Plantoir.Core.Models.SetUp;

namespace Plantoir.Services;

/// <summary>
/// A window test's stand-in for the network, the makers' programs, their
/// signatures and the account's search path (#903): the real engine, in a home
/// folder of the test's own, with nothing downloaded and no program run. A
/// set-up lasts until the test makes the file <c>release</c> in that folder.
/// Never in a Release build.
/// </summary>
internal sealed class PretendSetUps : ISetUpWorld
{
    private readonly string _folder;
    private readonly SetUpPlaces _places;
    private volatile bool _signedIn;

    private PretendSetUps(string folder)
    {
        _folder = folder;
        _places = new SetUpPlaces(Path.Combine(folder, "home"), Path.Combine(folder, "roaming"), "teacher",
                                  Path.Combine(folder, "state"), Path.Combine(folder, "temporary"));
    }

    public static AssistantSetUpCentre Centre(string folder, Action<SetUpTrailLine> trail)
    {
        var world = new PretendSetUps(folder);
        Directory.CreateDirectory(world._places.Home);
        Directory.CreateDirectory(world._places.Temporary);
        return new AssistantSetUpCentre(world._places, world, world.Finds, world.SignsIn, trail, settleIsPending: true);
    }

    private string ProgramOf(AssistantSetUpAgent agent) => _places.InHome(agent.Recipe!.Programs[0].Path);

    private bool Finds(string key) =>
        AssistantSetUp.Agents.Any(agent => agent.Key == key && agent.Recipe is not null && File.Exists(ProgramOf(agent)));

    /// <summary>In place of the sign-in window: signed in at once, its exit code beside the file as the window leaves it.</summary>
    private bool SignsIn(string file)
    {
        File.WriteAllText(Path.ChangeExtension(file, ".result"), "0");
        _signedIn = true;
        return true;
    }

    public Task<bool> AnswersAsync(string host, CancellationToken stop) => Task.FromResult(true);

    public Task<SetUpFetched> FetchAsync(Uri address, IReadOnlyList<string> allowedAddresses, CancellationToken stop) =>
        Task.FromResult(SetUpFetched.Of("exit 0"u8.ToArray()));

    /// <summary>
    /// Never reached: the window tests set up Claude Code and Codex, and a set-up of
    /// Copilot here ends before its archive, <see cref="FetchAsync"/>'s answer
    /// holding no published checksum.
    /// </summary>
    public Task<SetUpDownload> DownloadAsync(Uri address, IReadOnlyList<string> allowedAddresses, string toFile, TimeSpan longest, CancellationToken stop) =>
        Task.FromResult(new SetUpDownload("answer 404"));

    public async Task<SetUpExit> RunAsync(SetUpCommand command, TimeSpan longest, CancellationToken stop)
    {
        if (AssistantSetUpPane.Agents.FirstOrDefault(agent => ProgramOf(agent) == command.Program) is { } asked)
            return new SetUpExit(SetUpRunEnding.Exited, _signedIn ? asked.SignedInExitCode : asked.SignedInExitCode + 1);

        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FileSystemWatcher(_folder, "release");
        watcher.Created += (_, _) => released.TrySetResult();
        // Watching first, then looking once: a file made in between is seen by one or the other.
        watcher.EnableRaisingEvents = true;
        if (File.Exists(Path.Combine(_folder, "release"))) released.TrySetResult();
        using CancellationTokenRegistration stopped = stop.Register(() => released.TrySetCanceled());
        try { await released.Task; }
        catch (OperationCanceledException) { return new SetUpExit(SetUpRunEnding.Exited, -1); }
        // The window tests set up Claude Code, and then Codex.
        string program = ProgramOf(AssistantSetUp.Claude);
        if (File.Exists(program)) program = ProgramOf(AssistantSetUp.Codex);
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        return new SetUpExit(SetUpRunEnding.Exited);
    }

    public bool IsSignedBy(string program, string organisation) => true;
    public string? ReadUserPath() => null;
    public void WriteUserPath(string? value) { }
}
#endif
