using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Plantoir.Core.Assist;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// Ruling 283 (with 211.F3 and 211.19): the assistant's sentences the owner
/// settled for both computers, the exact words he chose as a PC says them, and
/// that the tools say them. The mac's half is
/// <c>AssistWordingBothComputersTests</c>, which types both platforms' forms.
/// </summary>
public class AssistWordingBothComputersTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-both-computers").FullName;

    public AssistWordingBothComputersTests()
    {
        File.WriteAllText(Path.Combine(_folder, "preview.ps1"), "# marker");
        File.WriteAllText(Path.Combine(_folder, "deploy.ps1"), "# marker");
        Directory.CreateDirectory(Path.Combine(_folder, "courses"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
        GC.SuppressFinalize(this);
    }

    private void Course(string code)
    {
        string directory = Path.Combine(_folder, "courses", code);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "course_config.json"),
            $$"""{"course_code": "{{code}}", "course_name": "A course", "num_sections": 1, "section_numbers": [1]}""");
    }

    private Plantoir.Mcp.PlantoirTools Tools() => new(new AssistWorkspace(_folder, new FakeLauncher()));

    [Fact]
    public void ACourseThatIsNotHereListsTheCoursesThatAre()
    {
        Course("ICS3U");
        Course("MPM2D");
        Assert.Contains("There is no course called “ICS4Y” in this working folder. The courses here are ICS3U and MPM2D.",
                        Tools().CheckSection("ICS4Y", 1).Detail());
    }

    [Fact]
    public void ACourseThatIsNotHereNamesTheOnlyCourse()
    {
        Course("ICS3U");
        Assert.Contains("There is no course called “ICS4Y” in this working folder. The only course here is ICS3U.",
                        Tools().CheckSection("ICS4Y", 1).Detail());
    }

    [Fact]
    public void AFolderWithNoCoursesSaysOnlyThat()
    {
        string said = Tools().CheckSection("ICS4Y", 1).Detail();
        Assert.Contains("This working folder has no courses in it yet. Add one in Plantoir, and it will appear here.", said);
        Assert.DoesNotContain("no course called", said);
    }

    [Fact]
    public void ADateThatCannotBeReadShowsWhatToWrite()
    {
        Course("ICS3U");
        Assert.Contains("“someday” isn’t a date date can use. Give it as YYYY-MM-DD, for example 2026-09-15.",
                        Tools().PlanPublishClassOn("ICS3U", 1, "someday").Detail());
    }

    [Fact]
    public void AVisiblePageNothingLinksToIsListedUnderTheHeading()
    {
        Course("ICS3U");
        string concepts = Path.Combine(_folder, "courses", "ICS3U", "Concepts");
        Directory.CreateDirectory(concepts);
        File.WriteAllText(Path.Combine(concepts, "Loops.md"), "---\npublishForSection1: true\n---\nAbout loops.\n");
        Assert.Contains("1 visible page is linked from nowhere. Students can still reach these through the site’s explorer, " +
                        "and no publish or hide rule that follows links will ever touch them:",
                        Tools().CheckSection("ICS3U", 1).Detail());
    }

    /// <summary>At the plan and at the act, which look for the unit's pages separately.</summary>
    [Fact]
    public async Task AUnitWithNoClassPagesIsSaidPlainly()
    {
        Course("ICS3U");
        const string expected = "I can’t find any class pages in Unit 9 of ICS3U Section 1.";
        var workspace = new AssistWorkspace(_folder, new FakeLauncher());
        Assert.Equal(expected, workspace.PlanWholeUnit("ICS3U", 1, 9, publishing: false).ErrorMessage);
        Assert.Equal(expected, (await workspace.ApplyWholeUnit("ICS3U", 1, 9, publishing: false, preview: false)).Message);
    }

    [Fact]
    public void APcSaysItsOwnForms()
    {
        Assert.Equal("This PC has to be on and awake then, with the lid open and you signed in. Plantoir cannot wake it up. " +
                     "To cancel the deploy, ask me.", AssistWording.ScheduledDeployNeedsTheComputerAwake());
        Assert.Equal("Set this PC to deploy ICS3U Section 1 to Netlify at Monday 9 September, 6:30 AM. It has to be on and " +
                     "awake then, with the lid open and you signed in. Plantoir cannot wake it up.",
                     AssistWording.ScheduleDeployCard("ICS3U Section 1", "Netlify", "Monday 9 September, 6:30 AM"));
        Assert.Equal("You have said yes to 15 of my plans now. If you would rather I just did what you ask, there is a " +
                     "switch for it in File ▸ Settings ▸ Assistant — “Ask me before changing anything”. You can turn it " +
                     "back on there whenever you like, and “Undo that” still takes back anything I do. I always ask " +
                     "before deploying.", AssistWording.StopAskingOffer());
    }

    /// <summary>A bare time and one nobody could read, at the plan and at the act.</summary>
    [Theory]
    [InlineData("06:30")]
    [InlineData("half six")]
    public void ATimeThatCannotBeReadShowsWhatToWrite(string when)
    {
        Course("ICS3U");
        string expected = $"“{when}” isn’t a time I can read. Use YYYY-MM-DD HH:MM, for example 2026-09-09 06:30.";
        Assert.Contains(expected, Tools().PlanScheduledDeploy("ICS3U", 1, when).Detail());
        Assert.Contains(expected, Tools().ScheduleDeploy("ICS3U", 1, when).Detail());
    }

    /// <summary>
    /// The two new platform records: the PC's words are the ones this app says,
    /// and each names every sentence that carries its placeholder.
    /// </summary>
    [Fact]
    public void ThePlatformRecordsAreTheWordsThisAppSays()
    {
        var rules = ContractLoader.LoadJson("shared-rules.json");
        var records = rules["specialNames"]!["platformWording"]!;
        Assert.Equal(records["awakeThen"]!["windows"]!.ToString(), ScheduledDeploy.AwakeThenWithTheLidOpen);
        Assert.Contains(records["assistantSettings"]!["windows"]!.ToString(), AssistWording.StopAskingOffer());

        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!.AsObject();
        foreach (string record in new[] { "awakeThen", "assistantSettings" })
        {
            string placeholder = records[record]!["placeholder"]!.ToString();
            var carrying = wording.Where(entry => entry.Value!.ToString().Contains(placeholder, StringComparison.Ordinal))
                .Select(entry => "assist-wording.json:wording." + entry.Key).OrderBy(name => name, StringComparer.Ordinal);
            var named = records[record]!["usedIn"]!.AsArray().Select(entry => entry!.ToString())
                .OrderBy(name => name, StringComparer.Ordinal);
            Assert.Equal(named, carrying);
        }
    }

    /// <summary>
    /// The card after fifteen accepted plans (ruling 286.1): the window reads
    /// its four words and types none of them, its buttons stand in the
    /// contract's order, and the default one wears the accent.
    /// </summary>
    [Fact]
    public void TheWindowShowsTheCardInTheContractsWords()
    {
        string views = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views");
        string code = File.ReadAllText(Path.Combine(views, "AssistWindow.xaml.cs"));
        string xaml = File.ReadAllText(Path.Combine(views, "AssistWindow.xaml"));
        var shownAs = ContractLoader.LoadJson("shared-rules.json")["assistantConfirmation"]!["mentionedAfter"]!["shownAs"]!;
        Assert.Equal("card", shownAs["form"]!.ToString());

        // Where each word goes: the control's name in the XAML, by contract key.
        string ControlOf(string key)
        {
            string member = "AssistWording." + char.ToUpperInvariant(key[0]) + key[1..];
            var set = System.Text.RegularExpressions.Regex.Match(
                code, @"(\w+)\.(?:Text|Content) = " + System.Text.RegularExpressions.Regex.Escape(member) + @"(?:\(\))?;");
            Assert.True(set.Success, $"The window does not show {member}");
            return set.Groups[1].Value;
        }
        Assert.Equal("StopAskingTitle", ControlOf(shownAs["title"]!.ToString()));
        Assert.Equal("StopAskingMessage", ControlOf(shownAs["message"]!.ToString()));

        var buttons = shownAs["buttons"]!.AsArray().Select(key => ControlOf(key!.ToString())).ToList();
        var places = buttons.Select(name => xaml.IndexOf($"x:Name=\"{name}\"", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, places.Count);
        Assert.True(places[0] >= 0 && places[0] < places[1], "The buttons do not stand in the contract's order");
        string defaultButton = ControlOf(shownAs["defaultButton"]!.ToString());
        foreach (string name in buttons)
        {
            int start = xaml.IndexOf($"x:Name=\"{name}\"", StringComparison.Ordinal);
            string button = xaml[start..xaml.IndexOf("/>", start, StringComparison.Ordinal)];
            Assert.Equal(name == defaultButton, button.Contains("AccentButtonStyle", StringComparison.Ordinal));
        }

        Assert.DoesNotContain("about to do before doing it", code);
        foreach (string typed in new[] { "You have said yes", "Just Do It", "Keep Checking" })
        {
            Assert.DoesNotContain(typed, code);
            Assert.DoesNotContain(typed, xaml);
        }
    }
}
