namespace Plantoir.Core.Models;

/// <summary>
/// Section ▸ Draw a Circuit (#487, ruling 305.2): the page a teacher draws a
/// circuit on, and where a circuit drawn there is saved
/// (<c>contracts/shared-rules.json</c> → <c>circuitFences.drawingPage</c>, run
/// by <c>CircuitDrawingContractTests</c>). The page is answered by the
/// section's own preview and is never a file of the website, so nothing here
/// can reach a deploy.
/// </summary>
/// <remarks>The WebView2 wiring is in <c>SectionDetailView.Circuits.cs</c>; everything a test can hold is here.</remarks>
public static class CircuitDrawing
{
    // ---- The words ----

    /// <summary>The item's title (<c>subjectMenus.layout.drawACircuit.title</c>).</summary>
    public const string MenuItem = "Draw a Circuit";

    /// <summary>What the trail says, after the course and the section (<c>activityTrail.mustRecord</c>).</summary>
    public const string TrailWords = "opened the page for drawing a circuit";

    /// <summary>PLACEHOLDER WORDS (<c>drawingPage.notSaved</c>): not shown to Russell.</summary>
    public const string NotSavedTitle = "The circuit could not be saved.";

    /// <summary>PLACEHOLDER WORDS (<c>drawingPage.notSaved</c>): not shown to Russell.</summary>
    public const string NotSavedMessage = "Nothing was written. Try saving it somewhere else.";

    // ---- The page ----

    /// <summary>Where every preview answers with the simulator (<c>drawingPage.address</c>).</summary>
    public const string Address = "/plantoir/draw-a-circuit/";

    /// <summary>The drawing page of the preview whose front page is <paramref name="root"/>.</summary>
    public static Uri PageOn(Uri root) => new(root, Address);

    /// <summary>Whether <paramref name="shown"/> is the drawing page of the preview at <paramref name="root"/>.</summary>
    public static bool IsTheDrawingPage(string? shown, Uri root) =>
        Uri.TryCreate(shown, UriKind.Absolute, out var page)
        && page.Scheme is "http" or "https"
        && PreviewStartPage.SameMachine(page.Host, root.Host)
        && page.Port == root.Port
        && IsItsPath(page.AbsolutePath);

    /// <summary>Whether a path below the preview's front page is the drawing page's.</summary>
    internal static bool IsItsPath(string path) =>
        string.Equals(path.Trim('/'), Address.Trim('/'), StringComparison.Ordinal);

    // ---- Saving (drawingPage.saving) ----

    /// <summary>
    /// Whether a download is a file made in the page itself, as every file of
    /// the simulator's is, on the drawing page or in a circuit on a page of
    /// the preview. A file the website holds, such as a handout a page links
    /// to, is not one, and downloads as it always has.
    /// </summary>
    public static bool WasMadeInThePage(string? address) =>
        address is not null
        && (address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            || address.StartsWith("data:", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The folder the save dialog starts in: the course's Media, the course's
    /// own folder when it has no Media, or null when neither is there.
    /// </summary>
    public static string? StartsIn(string courseFolder)
    {
        string media = Path.Combine(courseFolder, CoursePageCopy.MediaFolder);
        if (Directory.Exists(media)) return media;
        return Directory.Exists(courseFolder) ? courseFolder : null;
    }
}
