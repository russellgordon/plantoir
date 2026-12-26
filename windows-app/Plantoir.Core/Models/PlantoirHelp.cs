namespace Plantoir.Core.Models;

/// <summary>
/// Help ▸ Plantoir Help (#491, the mac's #457 item 4): the support page on
/// plantoir.app, opened in the teacher's browser. The mac's Help item said
/// "Help isn't available for Plantoir" until then; Windows had no item at all.
/// </summary>
public static class PlantoirHelp
{
    /// <summary>The page the item opens — the mac's address.</summary>
    public const string SupportPage = "https://plantoir.app/support/";

    /// <summary>
    /// Help ▸ Publishing and Deploying (#991, HIG D14): that page in the web
    /// copy of Help, the PC's own (#1189): <c>/help/windows/&lt;id&gt;.html</c>
    /// (<c>help/README.md</c>); the id is <c>help/outline.json</c>'s.
    /// </summary>
    public const string PublishingAndDeployingPage = "https://plantoir.app/help/windows/publish-and-deploy.html";

    /// <summary>Its trail line, the mac's (<c>PlantoirHelpPage.open</c>).</summary>
    public const string PublishingAndDeployingTrailLine = "opened Plantoir Help at the page publish-and-deploy";

    /// <summary>A page of the web copy of Help, the PC's own, by its id in <c>help/outline.json</c>.</summary>
    public static Uri PageFor(string id) => new($"https://plantoir.app/help/windows/{id}.html");

    /// <summary>Its trail line, the mac's (<c>PlantoirHelpPage.open</c>).</summary>
    public static string TrailLineFor(string id) => $"opened Plantoir Help at the page {id}";

    /// <summary>The page a new teacher's tip opens: opening it is using that tip's feature.</summary>
    public const string QuickStartPageId = "quick-start";

    /// <summary><see cref="PageFor"/>, as text.</summary>
    public static string PageAddress(string pageId) => PageFor(pageId).AbsoluteUri;

    /// <summary><see cref="TrailLineFor"/>.</summary>
    public static string PageTrailLine(string pageId) => TrailLineFor(pageId);

    /// <summary>The trail line (<c>activityTrail.mustRecord</c> → "opened Plantoir Help").</summary>
    public const string TrailLine = "Help ▸ Plantoir Help — opened the support page in the browser";
}
