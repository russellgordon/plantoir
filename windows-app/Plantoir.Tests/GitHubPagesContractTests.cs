using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #669: GitHub Pages as the third place to deploy, from
/// <c>contracts/shared-rules.json</c> → <c>githubPages</c>: the words, the
/// token's link, the ten-minute line, the address and every failure. The mac
/// runs the same cases. No test here reaches GitHub.
/// </summary>
public class GitHubPagesContractTests
{
    // ---- Helpers ---------------------------------------------------------------------

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json")["githubPages"]!;

    private static string Word(string key) => (string)Rules["words"]![key]!;

    private static string View(string file) => File.ReadAllText(Path.Combine(
        ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    // ---- The names and the words -----------------------------------------------------

    [Fact]
    public void TheDestinationHasTheContractsNames()
    {
        JsonNode destination = Rules["destination"]!;
        string type = (string)destination["type"]!;
        Assert.Contains(type, CourseConfiguration.KnownDeployTargetTypes);
        Assert.Equal(DeployTokenDestination.GitHub, DeployTokenAnswer.ServiceFor(type));
        Assert.Equal(type, DeployTokenAnswer.DestinationType(DeployTokenDestination.GitHub));
        Assert.Equal((string)destination["target"]!, DeployTokenAnswer.LauncherTarget(DeployTokenDestination.GitHub));
        Assert.Equal((string)destination["service"]!, DeployTokenAnswer.ServiceName(DeployTokenDestination.GitHub));
        Assert.Equal((string)destination["name"]!, DeployTokenWording.SectionHeaderGitHubPages);
    }

    [Fact]
    public void TheCaptionIsThePages()
    {
        Assert.Equal(Word("caption"), PublishingDestinations.GitHubPagesCaption);
    }

    /// <summary>The window's words, a paragraph each, and its steps in order.</summary>
    [Fact]
    public void TheTokenWindowSaysThePagesWords()
    {
        CredentialRequest request = CredentialRequests.GitHubTokenOn(new DateOnly(2026, 12, 28));
        Assert.Equal(Word("sheetTitle"), request.Title);
        Assert.Equal(string.Join("\n\n", Rules["words"]!["sheetExplanation"]!.AsArray().Select(line => (string)line!)), request.Explanation);
        Assert.Equal(Rules["words"]!["sheetSteps"]!.AsArray().Select(step => (string)step!).ToList(), request.Steps);
        Assert.Equal(Word("sheetLinkTitle"), request.LinkTitle);
        Assert.Equal(Word("sheetFieldLabel"), request.FieldLabel);
        Assert.True(request.IsSecret);
    }

    /// <summary>Save is grey until something is pasted: the window's own rule, for every case.</summary>
    [Fact]
    public void SaveIsGreyUntilSomethingIsPasted()
    {
        const string rule = "DialogButtons.EnablePrimary(dialog, !saving && box.Password.Trim().Length > 0);";
        Assert.Contains(rule, View("DeployTokenRows.cs"));
        foreach (JsonNode? c in Rules["saveCases"]!.AsArray())
            Assert.Equal((bool)c!["save"]!, ((string)c["box"]!).Trim().Length > 0);
    }

    /// <summary>Continue is grey too, while a deploy asks for a token and its box is empty: every token's question.</summary>
    [Fact]
    public void ContinueIsGreyUntilATokenIsPastedDuringADeploy()
    {
        string source = View("TaskProgressView.xaml.cs");
        Assert.Contains("void GreyContinue() => DialogButtons.EnablePrimary(dialog, token.Password.Trim().Length > 0);", source);
        Assert.Contains("token.PasswordChanged += (_, _) => GreyContinue();", source);
    }

    // ---- The token's link ------------------------------------------------------------

    [Fact]
    public void TheLinkCarriesTheDaysToTheEndDate()
    {
        JsonNode link = Rules["token"]!["link"]!;
        JsonArray cases = link["cases"]!.AsArray();
        Assert.True(cases.Count >= 6);
        foreach (JsonNode? c in cases)
        {
            string today = (string)c!["today"]!;
            Assert.True((int)c["days"]! == GitHubTokenLink.DaysUntilTheEndDate(DateOnly.ParseExact(today, "yyyy-MM-dd")), today);
        }
    }

    /// <summary>The first step says when the token really ends (ruling 304.6): next June for one that ends in June.</summary>
    [Fact]
    public void TheFirstStepSaysWhenTheTokenEnds()
    {
        string usual = (string)Rules["words"]!["sheetSteps"]![0]!, inJune = (string)Rules["words"]!["sheetFirstStepWhenItEndsInJune"]!;
        JsonArray cases = Rules["token"]!["link"]!["cases"]!.AsArray();
        Assert.Contains(cases, c => (bool)c!["endsInJune"]!);
        foreach (JsonNode? c in cases)
        {
            DateOnly today = DateOnly.ParseExact((string)c!["today"]!, "yyyy-MM-dd");
            Assert.Equal((string)c["ends"]!, today.AddDays(GitHubTokenLink.DaysUntilTheEndDate(today)).ToString("yyyy-MM-dd"));
            Assert.Equal((bool)c["endsInJune"]! ? inJune : usual, CredentialRequests.GitHubTokenOn(today).Steps[0]);
        }
    }

    // ---- A name the teacher's GitHub account already uses ------------------------------

    /// <summary>The question opens the sheet Netlify's does, with GitHub's own first line (ruling 304.7).</summary>
    [Fact]
    public void ANameInUseOnGitHubIsAskedAboutInTheWebsiteAddressSheet()
    {
        JsonNode taken = Rules["nameTaken"]!, sheet = taken["sheet"]!;
        CredentialRequest? asked = CredentialRequests.MatchPrompt((string)taken["question"]! + " [ics3u-s1-2026-quillfeather-2]:");
        Assert.Same(CredentialRequests.RepositoryNameConflict, asked);
        Assert.Equal((string)sheet["title"]!, asked!.Title);
        Assert.Equal((string)sheet["explanation"]!, asked.Explanation);
        Assert.Equal((string)sheet["fieldLabel"]!, asked.FieldLabel);
        Assert.Equal(sheet["steps"]!.AsArray().Select(step => (string)step!).ToList(), asked.Steps);
        Assert.Equal(CredentialRequests.SiteNameConflict.Title, asked.Title);
        Assert.Equal(CredentialRequests.SiteNameConflict.FieldLabel, asked.FieldLabel);
        Assert.Same(DialogHelpPages.SiteAddress, DialogHelpPages.ForCredential(asked.Name));
    }

    /// <summary>Its two buttons are the contract's (ruling 316), and Stop Deploying sends the question's own way out.</summary>
    [Fact]
    public void ANameInUseOnGitHubHasTheContractsTwoButtons()
    {
        JsonNode sheet = Rules["nameTaken"]!["sheet"]!;
        Assert.Equal((string)sheet["button"]!, CredentialRequests.RepositoryNameConflict.GoOnButton);
        Assert.Equal((string)sheet["cancelButton"]!, CredentialRequests.RepositoryNameConflict.StopButton);
        Assert.Equal("q", ScriptQuestion.WayOutOf(CredentialRequests.RepositoryNameConflict.Name));
        // Every other request keeps Continue and Cancel.
        Assert.Null(CredentialRequests.NetlifyToken.GoOnButton);
        Assert.Null(CredentialRequests.TeacherSurname.StopButton);
        string panel = View("TaskProgressView.xaml.cs");
        Assert.Contains("if (req.GoOnButton is { } goOn) dialog.PrimaryButtonText = goOn;", panel);
        Assert.Contains("if (req.StopButton is { } stop) dialog.CloseButtonText = stop;", panel);
        Assert.Contains("case QuestionAskers.Answer.Cancel when req.StopButton is not null: StopDeploying(runner, req.Name); break;", panel);
    }

    /// <summary>The files that are too large are the rows of a table (ruling 190), and the window draws it.</summary>
    [Fact]
    public void FilesTooLargeAreTheRowsOfATable()
    {
        string output = "❌ Some files are too large for GitHub Pages, so nothing was deployed.\n"
                      + "   GitHub refuses any single file bigger than 100 MB. These are bigger:\n"
                      + "      Media/film — take 2.mp4 — 120.0 MB\n"
                      + "      Media/song.wav — 101.0 MB\n"
                      + "      …and 3 more.\n"
                      + "   Make each one smaller, or take it out of the course. Then choose Deploy again.\n";
        GitHubPagesFailure failure = GitHubPagesFailures.Read(output)!;
        Assert.Equal(2, failure.Paragraphs.Count);
        Assert.Equal(new[] { "Media/film — take 2.mp4|120.0 MB", "Media/song.wav|101.0 MB" }, failure.Files.Select(file => string.Join("|", file)).ToArray());
        Assert.Equal("…and 3 more.", failure.FilesNotListed);
        Assert.Equal("Make each one smaller, or take it out of the course. Then choose Deploy again.", Assert.Single(failure.ParagraphsAfterTheFiles));
        Assert.Contains("new PageListTable(\"filesTooLargeForGitHub\", [\"File\", \"Size\"], failure.Files)", View("TaskProgressView.xaml.cs"));
    }

    /// <summary>The four commonest failures in ruling 304.5's words are lifted, three paragraphs each.</summary>
    [Theory]
    [InlineData("GitHub did not accept your token, so nothing was deployed.", "The token has probably reached its end date, or it was deleted on GitHub.",
                "In Settings ▸ Deploying, choose Change Token… and follow the steps. Then choose Deploy again.")]
    [InlineData("Your GitHub token is not allowed to make or change this section’s website, so nothing was deployed.",
                "“All repositories” was probably not chosen when the token was made, or the form was filled in without Plantoir’s link.",
                "In Settings ▸ Deploying, choose Change Token… and open GitHub’s form with the link there. Choose “All repositories”. Then choose Deploy again.")]
    [InlineData("GitHub did not answer, so nothing was deployed.", "This PC may be offline, or GitHub may be having trouble.",
                "Check your internet connection, then choose Deploy again.")]
    [InlineData("GitHub has the new website, but had not put it up after 12 minutes.", "GitHub may be having trouble. The new version may still appear by itself.",
                "Look at the website later. If the new version is not there, choose Deploy again.")]
    public void TheRuledFailuresAreThreeParagraphs(string wentWrong, string cause, string whatToDo)
    {
        string output = "❌ " + wentWrong + "\n   " + cause + "\n   " + whatToDo + "\n Details: 503\n";
        Assert.Equal(wentWrong + "\n\n" + cause + "\n\n" + whatToDo, FailureExplainer.Explanation(output));
        Assert.Contains(Rules["failures"]!.AsObject(), failure => failure.Key != "note" && Filled((string)failure.Value!["lines"]![0]!) == "❌ " + wentWrong);
    }

    [Fact]
    public void TheLinkIsTheContractsWholeAddress()
    {
        JsonNode link = Rules["token"]!["link"]!;
        Assert.Equal((string)link["base"]!, GitHubTokenLink.Base);
        Assert.Equal((string)link["example"]!, GitHubTokenLink.Address(new DateOnly(2026, 12, 28)));
        Assert.Equal((string)link["example"]!, CredentialRequests.GitHubTokenOn(new DateOnly(2026, 12, 28)).LinkAddress);
    }

    // ---- The token, kept as the other two are ------------------------------------------

    /// <summary>A refused GitHub token is remembered across a quit, and no other token's memory changes.</summary>
    [Fact]
    public void ARefusedGitHubTokenIsRememberedAcrossAQuit()
    {
        var settings = new AppSettings();
        var states = new DeployTokenStates((_, _) => Task.FromResult<DeployTokenAnswer?>(null));
        states.RememberIn(new KeptTokenStates(() => settings, write => write()));
        states.Learn(new DeployTokenAnswer(true, "refused", null, "tokenRefused", [], []), DeployTokenDestination.GitHub);
        Assert.Equal(("refused", "", ""), (settings.GitHubTokenNotWorking, settings.NetlifyTokenNotWorking, settings.CloudflareTokenNotWorking));

        var opened = new DeployTokenStates((_, _) => Task.FromResult<DeployTokenAnswer?>(null));
        opened.RememberIn(new KeptTokenStates(() => settings, write => write()));
        Assert.Equal(DeployAccountNeed.TokenState.Refused, opened.Tokens.GitHub);
    }

    /// <summary>Without a GitHub token Deploy is grey, and the banner says the contract's two lines.</summary>
    [Fact]
    public void DeployIsGreyWithoutAGitHubToken()
    {
        const DeployAccountNeed.TokenState saved = DeployAccountNeed.TokenState.Saved;
        DeployAccountNeed? need = DeployAccountNeed.First(["github_pages"], "", saved, saved, DeployAccountNeed.TokenState.NotSaved);
        Assert.NotNull(need);
        Assert.True(need!.IsAbout("github_pages"));
        foreach (JsonNode? line in Rules["greyedWithoutAToken"]!["banner"]!.AsArray())
            Assert.Contains((string)line!, need.AsText, StringComparison.Ordinal);
        Assert.Null(DeployAccountNeed.First(["github_pages"], "", DeployAccountNeed.TokenState.NotSaved, DeployAccountNeed.TokenState.NotSaved, saved));
        Assert.Null(DeployAccountNeed.First(["netlify"], "", saved, saved, DeployAccountNeed.TokenState.NotSaved));
    }

    // ---- The address ------------------------------------------------------------------

    [Fact]
    public void TheAddressIsShownAsTheContractSays()
    {
        JsonArray cases = Rules["repository"]!["addressCases"]!.AsArray();
        Assert.True(cases.Count >= 2);
        foreach (JsonNode? c in cases)
        {
            string address = (string)c!["address"]!;
            Assert.Equal(address, GitHubPagesAddress.Of((string)c["owner"]!, (string)c["repository"]!));
            // As deploy.py prints it, found by its label and shown without its ends.
            Uri? found = OutputParsers.PublishedSiteUrl(((string)Rules["progress"]!["live"]!).Replace("{address}", address) + "\n");
            Assert.NotNull(found);
            Assert.Equal(address, GitHubPagesAddress.Shown(found!.AbsoluteUri));
        }
        Assert.Equal("https://ics3u-s1.pages.dev/", GitHubPagesAddress.Shown("https://ics3u-s1.pages.dev/"));
    }

    // ---- A finished deploy --------------------------------------------------------------

    [Fact]
    public void TheTenMinuteLineIsSaidWhenTheContractSays()
    {
        Assert.Equal(Word("tenMinutes"), GitHubPagesTenMinutes.Line);
        JsonArray cases = Rules["tenMinutesCases"]!.AsArray();
        Assert.True(cases.Count >= 4);
        foreach (JsonNode? c in cases)
            Assert.True((bool)c!["shown"]! == GitHubPagesTenMinutes.IsShown([(string)c["line"]!]), (string)c["name"]!);
        Assert.False(GitHubPagesTenMinutes.IsShown([]));
    }

    /// <summary>The bar's last two waits are lines the contract has deploy.py print.</summary>
    [Fact]
    public void TheProgressBarWaitsForTheContractsLines()
    {
        JsonNode progress = Rules["progress"]!;
        foreach (IReadOnlyList<TaskMilestone> list in new[] { TaskMilestones.DeployToGitHubPages, TaskMilestones.BuildAndDeployToGitHubPages })
        {
            foreach (string key in new[] { "ready", "existing", "uploading", "waiting", "done" })
                Assert.Contains(list, step => ((string)progress[key]!).Contains(step.Marker, StringComparison.Ordinal));
            // The page's words for the wait (ruling 304.5): deploy.py's own line.
            Assert.Contains(list, step => step.Label == ((string)progress["waiting"]!).Trim());
            Assert.Contains(list, step => step.Label == "Connecting to GitHub…");
        }
    }

    // ---- What a failure says -------------------------------------------------------------

    private static string Filled(string line) => line
        .Replace("{owner}", "Quill").Replace("{account}", "someone-else").Replace("{repository}", "ics3u-s1-2026-quillfeather")
        .Replace("{size}", "1.4 GB").Replace("{minutes}", "12");

    private static string WithoutItsStart(string line) =>
        line.StartsWith("❌ ", StringComparison.Ordinal) ? line["❌ ".Length..] : line.Trim();

    /// <summary>Every failure is lifted, a paragraph for each line, and GitHub's own answer is left in the output.</summary>
    [Fact]
    public void EveryFailureIsLiftedInItsOwnWords()
    {
        int compared = 0;
        foreach ((string name, JsonNode? failure) in Rules["failures"]!.AsObject())
        {
            if (name == "note") continue;
            var printed = new List<string> { " Uploading the built site to GitHub…" };
            var expected = new List<string>();
            foreach (JsonNode? line in failure!["lines"]!.AsArray())
            {
                printed.Add(Filled((string)line!));
                expected.Add(WithoutItsStart(Filled((string)line!)).Replace("This computer may", "This PC may"));
            }
            if (failure["after"] is JsonArray after)
            {
                // The files are a paragraph of their own where only text is shown.
                printed.Add("      Media/long-film.mp4 — 312.0 MB");
                expected.Add("Media/long-film.mp4 — 312.0 MB");
                foreach (JsonNode? line in after)
                {
                    printed.Add(Filled((string)line!));
                    expected.Add(WithoutItsStart(Filled((string)line!)));
                }
            }
            printed.Add(" Details: API rate limit exceeded for user ID 583231.");
            string? said = FailureExplainer.Explanation(string.Join("\r\n", printed) + "\r\n");
            Assert.True(string.Join("\n\n", expected) == said, $"{name}: {said ?? "nothing"}");
            compared++;
        }
        // The one line that is no failure of GitHub's: q typed as the name.
        string cancelled = (string)Rules["nameTaken"]!["cancelled"]!;
        Assert.Equal(WithoutItsStart(cancelled), FailureExplainer.Explanation(" Making this section's repository on GitHub…\n" + cancelled + "\n"));
        compared++;
        Assert.Equal(GitHubPagesFailures.FirstLines.Count, compared);
    }

    // ---- What the windows draw, read from the source ---------------------------------------

    /// <summary>The grey line and the Account row are there as the first destination and as one more (ruling 303.2).</summary>
    [Fact]
    public void TheCaptionAndTheAccountAreWhereverGitHubPagesIsChosen()
    {
        string source = View("PublishingChoiceView.cs");
        Assert.Contains("_githubArea.Children.Add(GitHubPagesCaption(\"githubPagesCaption\"));", source);
        Assert.Contains("AddAccountRow(_githubArea, DeployTokenDestination.GitHub, \"githubAccount\")", source);
        Assert.Contains("detailArea.Children.Add(GitHubPagesCaption(\"additionalGithubPagesCaption\"));", source);
        Assert.Contains("AddAccountRow(detailArea, DeployTokenDestination.GitHub, \"additionalGithubAccount\")", source);
    }

    [Fact]
    public void SettingsHasGitHubsTokenUnderItsOwnHeading()
    {
        string source = View("DeployingSettingsPane.cs");
        int heading = source.IndexOf("SectionHeaderWithCaption(DeployTokenWording.SectionHeaderGitHubPages, null)", StringComparison.Ordinal);
        int rows = source.IndexOf("new DeployTokenRows(_github).Root", StringComparison.Ordinal);
        int netlify = source.IndexOf("new DeployTokenRows(_netlify).Root", StringComparison.Ordinal);
        Assert.True(netlify > 0 && heading > netlify && rows > heading, $"{netlify} {heading} {rows}");
    }

    /// <summary>One destination and several both end with the line.</summary>
    [Fact]
    public void AFinishedDeploySaysTheTenMinuteLineForOneDestinationAndForSeveral()
    {
        string source = View("TaskProgressView.xaml.cs");
        Assert.Contains("GitHubPagesTenMinutes.IsShown(_runner.DeployReplacedLines)", source);
        Assert.Contains("GitHubPagesTenMinutes.IsShown(leg.Runner.DeployReplacedLines)", source);
        Assert.Contains("x:Name=\"GitHubPagesTenMinutesNote\"", View("TaskProgressView.xaml"));
    }
}
