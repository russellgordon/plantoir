using System;
using System.Threading;
using System.Threading.Tasks;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>
/// The wait between starting a preview and showing it (#233, #1016, #1011),
/// without a window. The rules are <see cref="PreviewReachability.NextStep"/>'s;
/// this loop only carries them out, and the section's view acts on how it ends.
///
/// <para>It is woken by the run's own changes. Nothing is asked and no file is
/// read until the website builder says the site has landed; a run that never
/// says so, from an older launcher, is asked for once its quiet has run out.</para>
///
/// <para>It keeps the caller's context, so in the app every line of it runs on
/// the window's own thread, where the runner's properties are set.</para>
/// </summary>
public static class PreviewWait
{
    public enum Ending
    {
        /// <summary>The caller let go of the wait: another start, a stop, a view torn down.</summary>
        LetGo,
        /// <summary>The run never started.</summary>
        CouldNotStart,
        /// <summary>The run ended, or was stopped, before its site answered.</summary>
        RunIsOver,
        /// <summary>The site cannot be shown; <see cref="Outcome.Why"/> says which way.</summary>
        GaveUp,
        /// <summary>The site answered at <see cref="Outcome.Address"/>.</summary>
        Answers,
    }

    /// <summary>How the wait ended.</summary>
    /// <param name="Why">Only for <see cref="Ending.GaveUp"/>.</param>
    /// <param name="LastAttempt">What the last asking failed with, or null.</param>
    public sealed record Outcome(Ending Ending, Uri? Address = null,
                                 PreviewReachability.Step Why = PreviewReachability.Step.KeepWaiting,
                                 Exception? LastAttempt = null);

    /// <summary>
    /// How long before an address that did not answer is asked again. Only
    /// after the landed line: nothing announces that this PC can reach a site
    /// the builder already reached.
    /// </summary>
    public static readonly TimeSpan BeforeAskingAgain = TimeSpan.FromSeconds(1);

    /// <summary>Waits until this run's site answers, or cannot.</summary>
    /// <param name="ask">Asks the address once: whether it answered with a page. Throws when it could not be reached.</param>
    public static Task<Outcome> UntilTheSiteAnswersAsync(ScriptRunner runner, Func<Uri, CancellationToken, Task<bool>> ask,
                                                         CancellationToken letGo) =>
        UntilTheSiteAnswersAsync(runner, ask, letGo, () => DateTime.UtcNow,
                                 (watch, bound, stop) => watch.UntilItChangesAsync(bound, stop));

    /// <summary>The same with the clock and the waiting handed in, for the tests.</summary>
    internal static async Task<Outcome> UntilTheSiteAnswersAsync(
        ScriptRunner runner, Func<Uri, CancellationToken, Task<bool>> ask, CancellationToken letGo, Func<DateTime> clock,
        Func<ScriptRunner.StandingWatch, TimeSpan?, CancellationToken, Task> untilTheRunChanges)
    {
        Exception? lastAttempt = null;
        DateTime? lastAskedAt = null;
        while (true)
        {
            if (letGo.IsCancellationRequested) return new Outcome(Ending.LetGo);
            // Watched BEFORE the state is read (#1016), so a change that
            // lands between the reading and the wait below is not lost.
            using var watch = runner.WatchTheStanding();
            // A run that never started is an ending (#928 item 5, #1022 item
            // 1, the mac's howTheRunStands).
            if (!runner.WasStoppedByUser &&
                PreviewStarts.HowTheRunStands(runner.IsRunning, runner.LastExitCode, runner.LaunchProblem)
                    == PreviewStarts.RunStanding.CouldNotStart)
                return new Outcome(Ending.CouldNotStart);
            bool runIsOver = runner.WasStoppedByUser || (!runner.IsRunning && runner.LastExitCode is not null);
            // Every line is collected by the runner as it arrives: never
            // searched for in the whole transcript.
            Uri? announced = runner.PreviewAddress;
            DateTime? serverStartedAt = runner.ServerStartedAt;
            DateTime lastOutputAt = runner.LastOutputAt;
            DateTime now = clock();

            var step = PreviewReachability.NextStep(runIsOver, runner.HasAnnouncedQuartzLaunch, runner.HasAnnouncedSiteLanded,
                                                    announced, serverStartedAt, lastOutputAt, lastAskedAt, now);
            switch (step)
            {
                case PreviewReachability.Step.LeaveIt:
                    return new Outcome(Ending.RunIsOver);
                case PreviewReachability.Step.GiveUpNoAddress:
                case PreviewReachability.Step.GiveUpSilence:
                    return new Outcome(Ending.GaveUp, Why: step, LastAttempt: lastAttempt);
                case PreviewReachability.Step.TryTheAddress when announced is not null:
                    lastAskedAt = now;
                    lastAttempt = null;
                    try
                    {
                        bool answered = await ask(announced, letGo);
                        if (letGo.IsCancellationRequested) return new Outcome(Ending.LetGo);
                        if (answered) return new Outcome(Ending.Answers, announced);
                    }
                    catch (Exception attempt) { lastAttempt = attempt; }
                    // Without the line there is one asking, and the next turn
                    // gives up unless the run has said something meanwhile.
                    if (runner.HasAnnouncedSiteLanded) await untilTheRunChanges(watch, BeforeAskingAgain, letGo);
                    continue;
            }
            // Woken by the run's next change of standing (the launch line,
            // the server line, the address, the landed line, the end or a
            // stop), or when the quiet bound runs out, never by a clock of
            // its own.
            await untilTheRunChanges(watch, PreviewReachability.UntilTheQuietRunsOut(serverStartedAt, lastOutputAt, now), letGo);
        }
    }
}
