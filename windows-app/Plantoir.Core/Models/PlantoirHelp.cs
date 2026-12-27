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

    // When Help cannot be shown (#886, ruling 274.1): shared-rules.json,
    // plantoirHelp.whenHelpCannotBeShown.words. Windows alone, so "this PC" is
    // written there.
    public const string CannotShowTitle = "Help Can’t Be Shown";
    public const string CannotShowDescription =
        "Plantoir could not get ready to show Help on this PC. Quitting Plantoir and opening it again may be enough.";
    public const string OpenInBrowser = "Open in Browser";

    /// <summary>What a round "?" is called, to Narrator and under the pointer (the owner's ruling of 2026-11-20).</summary>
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

    /// <summary>The trail's line when the window says <see cref="CannotShowTitle"/> instead.</summary>
    public static string CouldNotShowTrailLineFor(string id) => $"could not show Plantoir Help at the page {id}";

    /// <summary>The trail's line after Open in Browser was pressed there.</summary>
    public static string InTheBrowserTrailLineFor(string id, bool opened) =>
        (opened ? "opened" : "could not open") + $" Plantoir Help in the browser at the page {id}";

    /// <summary>What the alert says when the browser did not take the page, in the Planning tab's words; null when it did.</summary>
    public static string? BrowserAlertFor(PlanInTheBrowser.Opening opening) => opening switch
    {
        PlanInTheBrowser.Opening.Opened => null,
        PlanInTheBrowser.Opening.NoBrowser => PlanningTabWording.OpenInBrowserNoBrowser,
        _ => PlanningTabWording.OpenInBrowserCouldNotOpen,
    };
}
