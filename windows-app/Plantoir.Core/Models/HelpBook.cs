namespace Plantoir.Core.Models;

/// <summary>
/// The Help installed with the app (#886): the <c>Help</c> folder beside
/// Plantoir.exe, which the build writes from the repository's <c>help/</c>
/// (<c>build_help.py --windows</c>). It gives each page its address and says
/// where a link may go; the Help window shows it through a web view that serves
/// these files itself and has no route to the network.
/// </summary>
public sealed class HelpBook
{
    // MARK: - Stored properties

    /// <summary>The folder's name beside Plantoir.exe; <c>Plantoir.csproj</c> writes it.</summary>
    private const string FolderName = "Help";

    /// <summary>The page that lists the others, and shows a search's results (<c>render.py</c> → <c>CONTENTS_FILE</c>).</summary>
    private const string ContentsFile = "index.html";

    /// <summary>The host the pages are served at. <c>.invalid</c> never resolves, so a request the app does not answer goes nowhere.</summary>
    public const string Host = "help.plantoir.invalid";

    /// <summary>What Help is made of, by extension, and the type each is served as. Anything else is refused.</summary>
    public static readonly IReadOnlyDictionary<string, string> ContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".html"] = "text/html", [".css"] = "text/css", [".js"] = "text/javascript", [".webp"] = "image/webp",
        };

    /// <summary>
    /// The pages' own policy, beside the guard: their files alone, and only the
    /// book's script files run (the search), never one written into a page.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; "
        + "script-src 'self'; style-src 'self'; img-src 'self'; font-src 'self'; "
        + "connect-src 'none'; object-src 'none'; frame-src 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>The folder the pages are in.</summary>
    public string Folder { get; }

    /// <summary>What the web view reads the pages through: this folder, and no other.</summary>
    public LocalSiteGuard Guard { get; }

    // MARK: - Computed properties

    /// <summary>Where the installed app's Help is.</summary>
    public static string InstalledFolder => Path.Combine(AppContext.BaseDirectory, FolderName);

    /// <summary>The contents page's address; null when the folder has none the guard can serve (<see cref="LocalSiteGuard.AddressOf"/>).</summary>
    public string? ContentsAddress => Guard.AddressOf(Path.Combine(Folder, ContentsFile));

    // MARK: - Initializer

    public HelpBook(string folder)
    {
        Folder = folder;
        Guard = new LocalSiteGuard(folder, Host, ContentTypes);
    }

    // MARK: - Functions

    /// <summary>The address of the page with this id in <c>help/outline.json</c>.</summary>
    public string? PageAddress(string id) => Guard.AddressOf(Path.Combine(Folder, id + ".html"));

    /// <summary>The contents page, asked to list the pages that match <paramref name="words"/>.</summary>
    public string? SearchAddress(string words) =>
        ContentsAddress is { } contents ? contents + "?q=" + Uri.EscapeDataString(words) : null;

    /// <summary>
    /// Where a link may go: a page of the book is shown, a link the teacher
    /// clicks to the web opens in their browser, anything else is refused. The
    /// rule for every local page the app shows (<see cref="PlanNavigation"/>).
    /// </summary>
    public LocalPageDecision Decide(string address, bool isNewWindow, bool isUserInitiated) =>
        PlanNavigation.Decide(address, isNewWindow, isUserInitiated, Guard);
}
