namespace Plantoir.Core.Assist;

/// <summary>
/// The assistant's tools can answer in the instant their window closes, when
/// the close had none to end yet (#1096). Left alone they would hold the course
/// until Plantoir quits.
/// </summary>
public static class ToolsThatAnswerTooLate
{
    /// <summary>
    /// True when the window has closed: the tools, if any answered, are ended,
    /// and the window goes no further. They are ended off the caller's thread,
    /// since that can wait for them. False, at once, while it is open.
    /// </summary>
    public static async Task<bool> EndedAsync(IAsyncDisposable? tools, CancellationToken closing)
    {
        if (!closing.IsCancellationRequested) return false;
        if (tools is not null) await Task.Run(async () => await tools.DisposeAsync());
        return true;
    }
}
