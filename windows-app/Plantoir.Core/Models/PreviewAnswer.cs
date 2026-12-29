namespace Plantoir.Core.Models;

/// <summary>
/// What a preview that was asked for is answered with (#1022, the mac's
/// <c>SectionWindowControllers.PreviewAnswer</c>).
/// </summary>
/// <param name="Sentence">Why nothing was started; null when a build is under way.</param>
/// <param name="IsShownInTheWindow">
/// True only when the section's window has shown the sentence, in its own
/// dialog or in the Coverage tab: a menu command then shows it no second time.
/// </param>
public sealed record PreviewAnswer(string? Sentence, bool IsShownInTheWindow = false)
{
    // MARK: - Stored properties

    /// <summary>A build is under way, so there is nothing to say.</summary>
    public static PreviewAnswer UnderWay { get; } = new(Sentence: null);
}
