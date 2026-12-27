namespace Plantoir.Core.Models.SetUp;

/// <summary>How a set-up ended, by the contract's name (<c>outsideAgents.setUp.stateCases.how</c>).</summary>
public enum SetUpEnding
{
    Finished,
    NoConnection,
    CouldNotFetch,
    CouldNotStart,
    Exited,
    LeftNothing,
    NotFromMaker,
    /// <summary>A PC's alone (<c>outsideAgents.setUp.onWindows</c>): the download is not the file its maker published.</summary>
    NotAsPublished,
    Stopped,
    TookTooLong,
    CouldNotRecord,
}

/// <summary>How one set-up ended (#903; the mac's <c>SetUpOutcome</c>).</summary>
/// <param name="Ending">Which end it was.</param>
/// <param name="Detail">The host, the reason, the exit status or the program's name; empty where the end has none.</param>
public sealed record SetUpOutcome(SetUpEnding Ending, string Detail = "")
{
    /// <summary>The words after "could not set up {tool}: " on the trail. No path, no output, no account.</summary>
    public string TrailWords => Ending switch
    {
        SetUpEnding.Finished => "it finished",
        SetUpEnding.NoConnection => $"no connection to {Detail}",
        SetUpEnding.CouldNotFetch => $"its set-up could not be fetched ({Detail})",
        SetUpEnding.CouldNotStart => "its set-up could not be started",
        SetUpEnding.Exited => $"its set-up stopped with status {Detail}",
        SetUpEnding.LeftNothing => $"it left no {Detail}",
        SetUpEnding.NotFromMaker => $"{Detail} was not signed by its maker, so it was taken away",
        SetUpEnding.NotAsPublished => $"{Detail} was not the file its maker published, so it was taken away",
        SetUpEnding.Stopped => "it was stopped",
        SetUpEnding.TookTooLong => "it took too long and was stopped",
        SetUpEnding.CouldNotRecord => "Plantoir could not write down what it was about to change, so nothing was run",
        _ => throw new ArgumentOutOfRangeException(nameof(Ending)),
    };
}

/// <summary>Where a set-up has got to, for the progress line.</summary>
public enum SetUpPhase
{
    Downloading,
    Checking,
}
