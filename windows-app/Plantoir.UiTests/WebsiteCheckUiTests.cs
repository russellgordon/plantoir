using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Section ▸ Check Website through the real window (#1233): greyed with no
/// website, live with one, and its band above the tabs from the press to Done.
/// The website is one that does not exist (<c>website.invalid</c>, a name kept
/// for tests), so nothing answers and the ending is the red one. What a check
/// finds on pages is <c>WebsiteCheckPageTests</c>' and <c>WebsiteCheckRunTests</c>'.
/// </summary>
[Collection("drives the real app")]
public class WebsiteCheckUiTests
{
    private const string Code = "MPM2D";
    private static readonly UTF8Encoding Utf8 = new(false);

    private static string Word(string key, params (string, string)[] fills) =>
        EndToEnd.Say(EndToEnd.Contract()["websiteCheck"]!["words"]![key]!, fills);

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Utf8);
    }

    private static bool CanCheck(DrivenApp app)
    {
        bool isLive = MenuBar.Open(app, "Section", "sectionCheckWebsite")["sectionCheckWebsite"].IsEnabled;
        MenuBar.Close(app);
        return isLive;
    }

    [UiFact]
    public void ACheckFromTheMenuShowsItsBandUntilDone()
    {
        using var app = new DrivenApp(courses =>
        {
            string dir = EndToEnd.WriteCourse(courses, Code, "Maths", new[] { "Concepts" }, config =>
            {
                config["num_sections"] = 2;
                config["section_numbers"] = new JsonArray(1, 2);
            });
            Write(Path.Combine(dir, ".netlify_sites", "section1.json"), """{"ssl_url": "https://website.invalid"}""");
            Write(Path.Combine(dir, ".publish_state", "section1.published-pages", "20261228T140000Z-netlify.json"), """{"places": ["Concepts/Rocks"]}""");
        }, beforeLaunch: workspace =>
        {
            string output = BuildOutputLocation.ForSection(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Plantoir", "builds",
                             FolderContainers.FolderIdentifier(workspace)), Code, 1);
            Write(Path.Combine(output, PreviewedPageSource.ListFileName), """{"pages": {"Concepts/Rocks": {"source": "Concepts/Rocks.md", "hidden": false}}}""");
            Write(Path.Combine(output, "public", "Concepts", "Rocks.html"), "<html><body><article><code class=\"mermaid\">pie</code></article></body></html>");
        });
        app.SelectSection(Code, 2);
        Assert.False(CanCheck(app), "Section > Check Website was live for a section with no website");
        app.SelectSection(Code, 1);
        DrivenApp.Until(() => CanCheck(app), "Section > Check Website never came live for a section with a website");
        app.AssertAbsent("websiteCheckTitle", "the check's band before a check");

        EndToEnd.PressMenuBarItem(app, "Section", "sectionCheckWebsite");
        Assert.Equal(Word("title", ("course", Code), ("section", "1")), app.Find("websiteCheckTitle", "the check's title").Name);
        Assert.Equal(Word("websiteNotReached"), app.Find("websiteCheckNotReached", "the sentence that the website was not reached").Name);
        Assert.Equal("https://website.invalid/", app.Find("websiteCheckAddress", "the website's address").Name);
        Assert.True(CanCheck(app), "a check that has ended can be asked for again");

        app.Find("websiteCheckDone", "Done").AsButton().Invoke();
        DrivenApp.Until(() => app.FindOrNull("websiteCheckTitle", TimeSpan.FromMilliseconds(200)) is null, "Done left the check's band on the page");
        Assert.Contains("could not reach the website from the menu", MenuBar.Trail(app));
    }
}
