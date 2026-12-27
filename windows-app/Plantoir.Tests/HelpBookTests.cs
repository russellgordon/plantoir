using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The Help the installed app carries (#886): where its pages are, the address
/// each is shown at, and where a link on one may go. What the web view does
/// with that is <see cref="HelpInTheGuardedViewTests"/>'.
/// </summary>
public class HelpBookTests
{
    // MARK: - Stored properties

    private static string Root => ContractLoader.RepositoryRoot;

    // MARK: - Functions

    /// <summary>The build and the publish write the folder of this name beside Plantoir.exe (<see cref="HelpShipsWithTheAppTests"/>).</summary>
    [Fact]
    public void TheBookIsTheFolderBesideTheApp()
    {
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "Help"), HelpBook.InstalledFolder);
    }

    [Fact]
    public void EveryPageIsAnAddressInTheBook()
    {
        var book = new HelpBook(@"C:\Program Files\Plantoir\Help");
        Assert.Equal("https://help.plantoir.invalid/C:/Program%20Files/Plantoir/Help/index.html", book.ContentsAddress);
        Assert.Equal("https://help.plantoir.invalid/C:/Program%20Files/Plantoir/Help/quick-start.html", book.PageAddress("quick-start"));
        Assert.Equal(@"C:\Program Files\Plantoir\Help\quick-start.html", book.Guard.PathOf(book.PageAddress("quick-start")!));
    }

    /// <summary>The contents page's own script reads what follows <c>?q=</c>; every character a teacher types arrives whole.</summary>
    [Theory]
    [InlineData("snow day", "snow%20day")]
    [InlineData("a&b=c#d+é", "a%26b%3Dc%23d%2B%C3%A9")]
    public void ASearchIsTheContentsPageWithTheWordsAsked(string words, string written)
    {
        var book = new HelpBook(@"C:\Plantoir\Help");
        Assert.Equal(book.ContentsAddress + "?q=" + written, book.SearchAddress(words));
        Assert.Contains("URLSearchParams(window.location.search).get(\"q\")", File.ReadAllText(Path.Combine(Root, "help", "assets", "search.js")));
    }

    /// <summary>A page of the book is shown, a link the teacher clicks to the web opens in the browser, and nothing else goes anywhere.</summary>
    [Fact]
    public void ALinkLeavesTheBookOnlyByAClickToTheWeb()
    {
        string folder = Directory.CreateTempSubdirectory("plantoir-help-").FullName;
        try
        {
            string help = Path.Combine(folder, "Help");
            Directory.CreateDirectory(help);
            File.WriteAllText(Path.Combine(help, "deploy.html"), "<!DOCTYPE html>");
            var book = new HelpBook(help);
            string page = book.PageAddress("deploy")!;
            Assert.Equal(LocalPageDecision.Load, book.Decide(page + "#later", isNewWindow: false, isUserInitiated: true));
            Assert.Equal(LocalPageDecision.OpenOutside, book.Decide("https://obsidian.md", isNewWindow: false, isUserInitiated: true));
            Assert.Equal(LocalPageDecision.Refuse, book.Decide("https://obsidian.md", isNewWindow: false, isUserInitiated: false));
            Assert.Equal(LocalPageDecision.Refuse, book.Decide(page.Replace("/Help/deploy.html", "/settings.json"), isNewWindow: false, isUserInitiated: true));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>What a page of the book is made of is served; its scripts are the book's own files, and no page may connect anywhere.</summary>
    [Fact]
    public void TheBooksFilesAreServedAndItsPolicyNamesNoOtherPlace()
    {
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Root, "help", "assets")))
            Assert.True(HelpBook.ContentTypes.ContainsKey(Path.GetExtension(file)), Path.GetFileName(file) + " would not be served");
        Assert.Equal("image/webp", HelpBook.ContentTypes[".webp"]);   // Windows' pictures (WINDOWS_PICTURES)
        Assert.StartsWith("default-src 'none'; ", HelpBook.ContentSecurityPolicy);
        Assert.Contains("script-src 'self'; ", HelpBook.ContentSecurityPolicy);
        Assert.DoesNotContain("unsafe", HelpBook.ContentSecurityPolicy);
        Assert.DoesNotContain("http", HelpBook.ContentSecurityPolicy);
    }

    /// <summary>The window's words are Help's own and the contract's.</summary>
    [Fact]
    public void TheWindowsWordsAreHelpsAndTheContracts()
    {
        JsonNode help = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "help", "interface-words.json")))!["words"]!;
        JsonNode shared = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "contracts", "shared-rules.json")))!;
        Assert.Equal(help["searchLabel"]!.ToString(), PlantoirHelp.SearchPrompt);
        Assert.Equal(shared["tips"]!["helpMenu"]!["orderOnWindows"]![0]!.ToString(), PlantoirHelp.Title);
    }

    /// <summary>The trail says which page, by its id; the contents page's is the one its own anchor has.</summary>
    [Fact]
    public void TheTrailNamesThePage()
    {
        Assert.Equal("opened Plantoir Help at the page publish-and-deploy", PlantoirHelp.TrailLineFor(PlantoirHelp.PublishingAndDeployingPageId));
        Assert.Equal("opened Plantoir Help at the page plantoir-help", PlantoirHelp.TrailLineFor(PlantoirHelp.ContentsId));
    }

    /// <summary>Each page the app opens by id is one the book holds.</summary>
    [Fact]
    public void EveryPageTheAppOpensIsInTheBook()
    {
        string outline = File.ReadAllText(Path.Combine(Root, "help", "outline.json"));
        foreach (string id in new[] { PlantoirHelp.QuickStartPageId, PlantoirHelp.PublishingAndDeployingPageId,
                                      Plantoir.Core.Models.SetUp.AssistantSetUp.HelpAnchor })
            Assert.Contains($"\"id\": \"{id}\"", outline);
    }
}
