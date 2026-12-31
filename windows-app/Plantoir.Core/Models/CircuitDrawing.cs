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

    /// <summary>What is said in bold when a circuit's file cannot be written (<c>drawingPage.notSaved</c>, ruling 313.18).</summary>
    public const string NotSavedTitle = "The circuit could not be saved.";

    /// <summary>The rest of it, in two paragraphs (<c>drawingPage.notSaved</c>, ruling 313.18).</summary>
    public const string NotSavedMessage = "The disk may be full, or you may not be allowed to save in that folder.\n\nTry saving it somewhere else.";

    // ---- The page ----

    /// <summary>Where every preview answers with the simulator (<c>drawingPage.address</c>).</summary>
    public const string Address = "/plantoir/draw-a-circuit/";

    /// <summary>The drawing page of the preview whose front page is <paramref name="root"/>.</summary>
    public static Uri PageOn(Uri root) => new(root, Address);

    /// <summary>Whether <paramref name="shown"/> is the drawing page of the preview at <paramref name="root"/>.</summary>
    public static bool IsTheDrawingPage(string? shown, Uri root) =>
        Uri.TryCreate(shown, UriKind.Absolute, out var page)
        && IsOnThePreview(page, root)
        && IsItsPath(page.AbsolutePath);

    /// <summary>Whether <paramref name="page"/> is served by the preview whose front page is <paramref name="root"/>.</summary>
    private static bool IsOnThePreview(Uri page, Uri root) =>
        page.Scheme is "http" or "https"
        && PreviewStartPage.SameMachine(page.Host, root.Host)
        && page.Port == root.Port;

    /// <summary>Whether a path below the preview's front page is the drawing page's.</summary>
    internal static bool IsItsPath(string path) =>
        string.Equals(path.Trim('/'), Address.Trim('/'), StringComparison.Ordinal);

    // ---- Saving (drawingPage.saving) ----

    /// <summary>
    /// Whether a download is a file made in a page of the preview at
    /// <paramref name="root"/>, as every file of the simulator's is, on the
    /// drawing page or in a circuit on a page. A file the website holds, such
    /// as a handout a page links to, is not one, nor is a file made by another
    /// website shown in a frame: those download as they always have. A
    /// <c>blob:</c> address says which site made it; a <c>data:</c> one says none.
    /// </summary>
    public static bool WasMadeInThePage(string? address, Uri root)
    {
        if (address is null) return false;
        if (address.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return true;
        return address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(address["blob:".Length..], UriKind.Absolute, out var maker)
            && IsOnThePreview(maker, root);
    }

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
