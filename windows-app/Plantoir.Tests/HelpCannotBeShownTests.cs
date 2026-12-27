using System.Text.Json.Nodes;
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
        Assert.DoesNotContain("type=\"module\"", File.ReadAllText(Path.Combine(help, "build_help.py")));
    }

    /// <summary>The window never closes itself: the one failure shows the words in the page's place.</summary>
    [Fact]
    public void TheWindowStaysAndSaysSo()
    {
        Assert.DoesNotMatch(@"(?<![\w.])Close\(\)", Window);
        string make = Body("private async Task MakeTheViewAsync()");
        Assert.Contains("SayThatItCannotBeShown();", make[make.IndexOf("catch (Exception error)", StringComparison.Ordinal)..]);
        Assert.Contains("PlanningTabView.Words(PlantoirHelp.CannotShowTitle, PlantoirHelp.CannotShowDescription, \"helpCannotShow\")", Window);
        Assert.Contains("_openInBrowser.Click += async (_, _) => await OpenInTheBrowserAsync();", Window);
    }

    /// <summary>No mark beside the words (ruling 273).</summary>
    [Fact]
    public void TheWordsWearNoMark()
    {
        Assert.DoesNotContain("StatusColour", Window);
        Assert.DoesNotContain("InfoBar", Window);
    }

    /// <summary>The trail and the new teacher's tip wait for what happened: neither is written where Help is asked for.</summary>
    [Fact]
    public void TheTrailWaitsForWhatHappened()
    {
        string asked = Body("private static void Show(Func<HelpBook, string?> address, string id)");
        Assert.DoesNotContain("ActivityTrail", asked);
        Assert.DoesNotContain("Tips", Body("public static void ShowPage(string id)"));

        string make = Body("private async Task MakeTheViewAsync()");
        int navigated = make.IndexOf("core.Navigate(_wanted);", StringComparison.Ordinal);
        Assert.True(navigated > 0 && make.IndexOf("ItIsShown();", StringComparison.Ordinal) > navigated, "the trail speaks before the page is asked for");
        Assert.Contains("PlantoirHelp.TrailLineFor(_wantedId)", Body("private void ItIsShown()"));
        Assert.Contains("PlantoirHelp.CouldNotShowTrailLineFor(_wantedId)", Body("private void SayThatItCannotBeShown()"));
    }
}
