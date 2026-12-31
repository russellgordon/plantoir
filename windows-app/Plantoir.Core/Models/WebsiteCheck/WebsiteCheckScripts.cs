namespace Plantoir.Core.Models;

/// <summary>
/// The three scripts of <c>website-check\</c>, bundled beside the app
/// (<c>contracts/shared-rules.json</c> → <c>websiteCheck.code</c>). The same
/// files the mac bundles: what counts as working on a page is said once.
/// </summary>
public sealed record WebsiteCheckScripts(string Judgements, string DrawingClock, string VideoPlayer)
{
    public const string FolderName = "website-check";

    /// <summary>The scripts in <paramref name="folder"/>, or null when one is missing.</summary>
    public static WebsiteCheckScripts? ReadFrom(string folder)
    {
        try
        {
            return new WebsiteCheckScripts(File.ReadAllText(Path.Combine(folder, "judgements.js")),
                                           File.ReadAllText(Path.Combine(folder, "drawing-clock.js")),
                                           File.ReadAllText(Path.Combine(folder, "video-player.js")));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
