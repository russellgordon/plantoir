namespace Plantoir.Core.Models;

/// <summary>
/// Plantoir's own Help (#886, the mac's #839): the pages the app opens by id,
/// the words round them, and the trail's line. The pages are
/// <see cref="HelpBook"/>'s, shown in the app's Help window; until #886 the
/// Help menu opened plantoir.app in the teacher's browser.
/// </summary>
public static class PlantoirHelp
{
    // MARK: - Stored properties

    /// <summary>The window's title, and what its page is to Narrator: the menu item's own words.</summary>
    public const string Title = "Plantoir Help";

    /// <summary>The search box's words (<c>help/interface-words.json</c> → <c>searchLabel</c>).</summary>
    public const string SearchPrompt = "Search Help";

    /// <summary>What a dialog's round "?" is called, to Narrator and under the pointer (the owner's ruling of 2026-11-20).</summary>
    public const string HelpButtonName = "Help";

    /// <summary>What the contents page is called on the trail: its own anchor, on both platforms.</summary>
    public const string ContentsId = "plantoir-help";

    /// <summary>The page Help ▸ Publishing and Deploying opens (#991, HIG D14); every id here is <c>help/outline.json</c>'s.</summary>
    public const string PublishingAndDeployingPageId = "publish-and-deploy";

    /// <summary>The page a new teacher's tip opens: opening it is using that tip's feature.</summary>
    public const string QuickStartPageId = "quick-start";

    // MARK: - Functions

    /// <summary>
    /// The trail's line (<c>activityTrail.mustRecord</c> → "opened Plantoir
    /// Help"), the mac's (<c>PlantoirHelpPage.open</c>).
    /// </summary>
    public static string TrailLineFor(string id) => $"opened Plantoir Help at the page {id}";
}
