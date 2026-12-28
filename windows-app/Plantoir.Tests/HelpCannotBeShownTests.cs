using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// When Help cannot be shown (#886, ruling 274.1): the Help window stays, says
/// what happened, and has one button that opens the page asked for in the
/// teacher's browser; the trail says what truly happened. The window is read
/// from the source here; <c>HelpCannotBeShownUiTests</c> opens the real one.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class HelpCannotBeShownTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir help ").FullName;

    // MARK: - Computed properties

    private string Trail => Path.Combine(_folder, "activity.txt");

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");

    private static JsonNode Contract => Rules["plantoirHelp"]!["whenHelpCannotBeShown"]!;

    private static JsonNode Lines
    {
        get
        {
            foreach (JsonNode? row in Rules["activityTrail"]!["mustRecord"]!.AsArray())
                if (row!["event"]!.ToString() == ActivityTrail.KeyFor(ActivityTrail.Event.PlantoirHelpOpened)) return row["linesOnWindows"]!;
            throw new Xunit.Sdk.XunitException("the contract has no such event");
        }
    }

    private static string Window =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "HelpWindow.cs")).Replace("\r\n", "\n");

    // MARK: - Initializer

    public HelpCannotBeShownTests() => ActivityTrail.SetCustomLogPathForTesting(Trail);

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    // MARK: - Functions

    private sealed class Recording(PlanInTheBrowser.Opening answer) : PlanInTheBrowser.IBrowser
    {
        public List<string> Handed { get; } = [];

        public PlanInTheBrowser.Opening Open(string fileUri)
        {
            Handed.Add(fileUri);
            return answer;
        }
    }

    private HelpBook Book()
    {
        string help = Path.Combine(_folder, "Help");
        Directory.CreateDirectory(help);
        File.WriteAllText(Path.Combine(help, "index.html"), "<!DOCTYPE html>");
        File.WriteAllText(Path.Combine(help, "preview.html"), "<!DOCTYPE html>");
        return new HelpBook(help);
    }

    private static string Line(string key, string id) => Lines[key]!.ToString().Replace("{anchor}", id);

    /// <summary>The body of a method of the window, by its first line.</summary>
    private static string Body(string signature)
    {
        int begins = Window.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(begins > 0, $"HelpWindow has no {signature}");
        return Window[begins..Window.IndexOf("\n    }\n", begins, StringComparison.Ordinal)];
    }

    [Fact]
    public void TheWordsAreTheContracts()
    {
        Assert.Equal(Contract["words"]!["cannotShowTitle"]!.ToString(), PlantoirHelp.CannotShowTitle);
        Assert.Equal(Contract["words"]!["cannotShowDescription"]!.ToString(), PlantoirHelp.CannotShowDescription);
        Assert.Equal(Contract["words"]!["openInBrowser"]!.ToString(), PlantoirHelp.OpenInBrowser);
    }

    [Fact]
    public void TheTrailsLinesAreTheContracts()
    {
        Assert.Equal(Line("opened", "preview"), PlantoirHelp.TrailLineFor("preview"));
        Assert.Equal(Line("couldNotShow", "preview"), PlantoirHelp.CouldNotShowTrailLineFor("preview"));
        Assert.Equal(Line("openedInTheBrowser", "preview"), PlantoirHelp.InTheBrowserTrailLineFor("preview", opened: true));
        Assert.Equal(Line("couldNotOpenInTheBrowser", "preview"), PlantoirHelp.InTheBrowserTrailLineFor("preview", opened: false));
    }

    /// <summary>The page asked for, as the installed file, once; the contents page by its own id. The trail says the browser opened it.</summary>
    [Theory]
    [InlineData("preview", "preview.html")]
    [InlineData(PlantoirHelp.ContentsId, "index.html")]
    public void TheButtonHandsTheBrowserTheInstalledPageAskedFor(string id, string file)
    {
        HelpBook book = Book();
        var browser = new Recording(PlanInTheBrowser.Opening.Opened);

        Assert.Equal(PlanInTheBrowser.Opening.Opened, book.OpenInTheBrowser(id, browser));

        string handed = Assert.Single(browser.Handed);
        Assert.StartsWith("file:///", handed);
        Assert.DoesNotContain(" ", handed);
        Assert.Equal(Path.Combine(book.Folder, file), new Uri(handed).LocalPath);
        Assert.EndsWith(Line("openedInTheBrowser", id), Assert.Single(File.ReadAllLines(Trail)));
    }

    [Theory]
    [InlineData(PlanInTheBrowser.Opening.NoBrowser)]
    [InlineData(PlanInTheBrowser.Opening.CouldNotOpen)]
    public void ABrowserThatDidNotTakeThePageIsSaid(PlanInTheBrowser.Opening answer)
    {
        Assert.Equal(answer, Book().OpenInTheBrowser("preview", new Recording(answer)));
        Assert.EndsWith(Line("couldNotOpenInTheBrowser", "preview"), Assert.Single(File.ReadAllLines(Trail)));
        Assert.Equal(answer == PlanInTheBrowser.Opening.NoBrowser ? PlanningTabWording.OpenInBrowserNoBrowser : PlanningTabWording.OpenInBrowserCouldNotOpen,
                     PlantoirHelp.BrowserAlertFor(answer));
        Assert.Null(PlantoirHelp.BrowserAlertFor(PlanInTheBrowser.Opening.Opened));
    }

    /// <summary>
    /// The installed pages open from a <c>file:</c> address: each reads its
    /// look and its scripts by a plain name beside it, and no script of theirs
    /// fetches anything, which a browser refuses a file.
    /// </summary>
    [Fact]
    public void TheBooksPagesNeedNoServer()
    {
        string help = Path.Combine(ContractLoader.RepositoryRoot, "help");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(help, "assets")))
        {
            if (!file.EndsWith(".js", StringComparison.Ordinal) && !file.EndsWith(".css", StringComparison.Ordinal)) continue;
            string source = File.ReadAllText(file);
            Assert.DoesNotContain("fetch(", source);
            Assert.DoesNotContain("XMLHttpRequest", source);
            Assert.DoesNotContain("@import", source);
            Assert.DoesNotContain("url(", source);
        }
        // Where the page's script lines are written.
        string render = File.ReadAllText(Path.Combine(help, "helpbook", "render.py"));
        Assert.Contains("<script src=\"assets/search-index.js\"></script>", render);
        Assert.DoesNotContain("type=\"module\"", render);
    }

    /// <summary>The window never closes itself: every failure shows the words in the page's place.</summary>
    [Fact]
    public void TheWindowStaysAndSaysSo()
    {
        Assert.DoesNotMatch(@"(?<![\w.])Close\(\)", Window);
        string make = Body("private async Task MakeTheViewAsync()");
        Assert.Contains("SayThatItCannotBeShown();", make[make.IndexOf("catch (Exception error)", StringComparison.Ordinal)..]);
        Assert.Contains("PlanningTabView.CannotBeShown(PlantoirHelp.CannotShowTitle, PlantoirHelp.CannotShowDescription, \"helpCannotShow\")", Window);
        Assert.Contains("_openInBrowser.Click += async (_, _) => await OpenInTheBrowserAsync();", Window);
    }

    /// <summary>
    /// The red circle is above the title (ruling 288.5, in place of 274.1's
    /// drawing without one), and what a screen reader is told is the sentence:
    /// the third part, after the circle and the title.
    /// </summary>
    [Fact]
    public void TheRedCircleIsAboveTheTitleAndTheSentenceIsWhatIsTold()
    {
        Assert.Contains("ruling 288.5", Contract["rule"]!.ToString());
        string planning = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PlanningTabView.cs")).Replace("\r\n", "\n");
        Assert.Contains("        panel.Children.Add(titleBlock);\n        panel.Children.Add(descriptionBlock);\n", planning);
        Assert.Contains("        StackPanel panel = Words(title, description, automationId);\n        panel.Children.Insert(0, StatusColour.MarkAboveATitle());\n", planning);
        Assert.Contains("private UIElement CannotShowSentence => _cannotShowWords.Children[2];", Window);
        Assert.Contains("AutomationProperties.SetLiveSetting(CannotShowSentence, AutomationLiveSetting.Assertive);", Window);
        Assert.Contains("CreatePeerForElement(CannotShowSentence)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);", Window);
        Assert.DoesNotContain("InfoBar", Window);
    }

    /// <summary>The trail and the new teacher's tip wait for what happened: neither is written where Help is asked for.</summary>
    [Fact]
    public void TheTrailWaitsForWhatHappened()
    {
        string asked = Body("private static void Show(Func<HelpBook, string?> address, string id)");
        Assert.DoesNotContain("ActivityTrail", asked);
        Assert.DoesNotContain("Tips", Body("public static void ShowPage(string id)"));

        Assert.Single(Regex.Matches(Window, @"\bItIsShown\(\);"));
        string ended = Body("private void ALoadEnded(");
        Assert.Matches(@"if \(load\.IsSuccess\)\s*\{[^}]*\bItIsShown\(\);", ended);
        Assert.Contains("load.NavigationId != _navigation) return;", ended);
        Assert.Contains("core.NavigationCompleted += Ended;", Window);
        // WebView2 calls the app's own Navigate user initiated, so that flag cannot tell the app's load from a click.
        Assert.DoesNotContain("IsUserInitiated", Window);
        Assert.Contains("_navigation = isThePageAskedFor ? load.NavigationId : null;", Body("private void ALoadBegins("));
        Assert.Contains("PlantoirHelp.CouldNotShowTrailLineFor(id)", Body("private void SayThatItCannotBeShown()"));
    }

    /// <summary>A page that is missing or did not load ends in the words too; a load dropped for a newer one does not.</summary>
    [Fact]
    public void APageThatDidNotLoadIsSaid()
    {
        string ended = Body("private void ALoadEnded(");
        int dropped = ended.IndexOf("CoreWebView2WebErrorStatus.OperationCanceled) return;", StringComparison.Ordinal);
        Assert.True(dropped > 0 && ended.IndexOf("SayThatItCannotBeShown();", StringComparison.Ordinal) > dropped, "a page that did not load says nothing");
    }

    /// <summary>A search typed while the first page loads does not take over that page's line.</summary>
    [Fact]
    public void TheLineIsAboutThePageTheAppAskedFor()
    {
        Assert.Contains("window._askedForId = id;", Body("private static void Show(Func<HelpBook, string?> address, string id)"));
        Assert.DoesNotContain("_askedForId", Body("private void Search(string words)") + Body("private void GoTo(string address, string id)"));
        string shown = Body("private void ItIsShown()");
        Assert.Contains("if (_askedForId is not { } id) return;", shown);
        Assert.Contains("PlantoirHelp.TrailLineFor(id)", shown);
        Assert.Contains("TheTipIsUsed(id);", shown);
    }

    /// <summary>Whatever fails while the view is made ends in the words, and the next asking may try again.</summary>
    [Fact]
    public void TheViewIsMadeInsideTheTry()
    {
        string make = Body("private async Task MakeTheViewAsync()");
        int begins = make.IndexOf("try\n", StringComparison.Ordinal);
        Assert.True(begins > 0 && make.IndexOf("new WebView2", StringComparison.Ordinal) > begins, "a view that cannot be made is not caught");
    }

    /// <summary>The window's listeners go with the view, and the view with the window.</summary>
    [Fact]
    public void TheListenersAreTakenOff()
    {
        Assert.Contains("core.NavigationStarting -= Begins;", Window);
        Assert.Contains("core.NavigationCompleted -= Ended;", Window);
        Assert.Contains("stopListening?.Invoke();", Body("private void LetGoOfTheView()"));
        Assert.Matches(@"Closed \+= \(_, _\) =>\s*\{[^}]*LetGoOfTheView\(\);", Window);
    }
}
