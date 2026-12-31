using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #1019: what a section's first deploy asks before anything starts
/// (<c>contracts/shared-rules.json</c> → <c>websiteAddress.whenItIsAsked</c>,
/// <c>lastName</c>, <c>lastNameOnly</c>), what each place of the deploy is
/// given, and, read from the source since no window can be built here, where
/// the question stands in the deploy's order.
/// </summary>
public sealed class WebsiteAddressAtDeployTests : IDisposable
{
    // MARK: - Stored properties

    private static readonly JsonNode Rules = ContractLoader.LoadJson("shared-rules.json")["websiteAddress"]!;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"plantoir-address-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private string CourseFolder => Path.Combine(_folder, "courses", "ICS3U");

    // MARK: - Initializer

    public WebsiteAddressAtDeployTests() => Directory.CreateDirectory(_folder);

    // MARK: - Functions

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>ICS3U in the working folder, deploying to these places in order.</summary>
    private Course DeployingTo(params string[] places)
    {
        var config = new JsonObject { ["course_code"] = "ICS3U", ["deploy_target"] = places[0] };
        var others = new JsonArray();
        for (int index = 1; index < places.Length; index++) others.Add(new JsonObject { ["type"] = places[index] });
        if (others.Count > 0) config["additional_deploy_targets"] = others;
        Put("course_config.json", config.ToJsonString());
        return new Course("ICS3U", CourseFolder, CourseConfiguration.Load(Path.Combine(CourseFolder, "course_config.json")));
    }

    private void Put(string inTheCourse, string text)
    {
        string path = Path.Combine(CourseFolder, inTheCourse);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private void SaveTheLastName(string lastName) =>
        Put(Path.Combine("..", ".internal", "profile.json"), $"{{\"teacher_last_name\": \"{lastName}\"}}");

    private WebsiteAddressAtDeploy? Asks(params string[] places) => WebsiteAddressAtDeploy.For(_folder, DeployingTo(places), 2);

    private static string View(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");

    /// <summary>The source from <paramref name="start"/> up to the next <paramref name="end"/>.</summary>
    private static string Between(string source, string start, string end)
    {
        int from = source.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from > 0, $"the source no longer has {start}");
        int to = source.IndexOf(end, from, StringComparison.Ordinal);
        Assert.True(to > from, $"the source no longer has {end}");
        return source[from..to];
    }

    // MARK: - Functions: what is asked

    [Theory]
    [InlineData("netlify")]
    [InlineData("local_folder", "netlify")]
    [InlineData("cloudflare_pages", "netlify")]
    public void AFirstDeployToNetlifyAsksForItsAddress(params string[] places)
    {
        WebsiteAddressAtDeploy asks = Asks(places)!;
        Assert.True(asks.Address);
        Assert.True(asks.LastName);
    }

    [Fact]
    public void ALastNameThatIsSavedIsNotAskedForAndIsInTheAddress()
    {
        SaveTheLastName("quillfeather");
        WebsiteAddressAtDeploy asks = Asks("netlify")!;
        Assert.True(asks.Address);
        Assert.False(asks.LastName);
        Assert.Equal("quillfeather", asks.SavedLastName);
    }

    [Fact]
    public void ASavedLastNameWithNoLetterIsNone()
    {
        SaveTheLastName("42");
        Assert.True(Asks("netlify")!.LastName);
    }

    [Fact]
    public void ASectionOnNetlifyIsAskedNothing()
    {
        Put(Path.Combine(".netlify_sites", "section2.json"), "{\"id\": \"a-site\"}");
        Assert.Null(Asks("netlify"));
    }

    [Fact]
    public void ASectionWithOnlyTheOlderNetlifyRecordIsAskedNothing()
    {
        Put(Path.Combine(".merged_output", "section2", ".netlify_site.json"), "{\"id\": \"a-site\"}");
        Assert.Null(Asks("netlify"));
    }

    [Fact]
    public void AnotherSectionsRecordIsNotThisOnes()
    {
        Put(Path.Combine(".netlify_sites", "section1.json"), "{\"id\": \"a-site\"}");
        Assert.True(Asks("netlify")!.Address);
    }

    [Theory]
    [InlineData("cloudflare_pages")]
    [InlineData("github_pages")]
    [InlineData("local_folder", "github_pages")]
    public void WithoutNetlifyOnlyTheLastNameIsAskedFor(params string[] places)
    {
        WebsiteAddressAtDeploy asks = Asks(places)!;
        Assert.False(asks.Address);
        Assert.True(asks.LastName);
    }

    [Fact]
    public void WithoutNetlifyASavedLastNameLeavesNothingToAsk()
    {
        SaveTheLastName("quillfeather");
        Assert.Null(Asks("cloudflare_pages"));
    }

    [Theory]
    [InlineData("cloudflare_pages", ".cloudflare_sites")]
    [InlineData("github_pages", ".github_sites")]
    public void AWebsiteThatHasItsNameNeedsNoLastName(string place, string records)
    {
        Put(Path.Combine(records, "section2.json"), "{\"name\": \"ics3u-s2-2026\"}");
        Assert.Null(Asks(place));
    }

    [Theory]
    [InlineData("cloudflare_pages", ".cloudflare_sites")]
    [InlineData("github_pages", ".github_sites")]
    public void ANameRollOverLeftNeedsNoLastName(string place, string records)
    {
        Put(Path.Combine(records, "section2.address.json"), "{\"name\": \"ics3u-s2-2026-fall\", \"word\": \"fall\"}");
        Assert.Null(Asks(place));
    }

    [Fact]
    public void AFolderAloneIsAskedNothing() => Assert.Null(Asks("local_folder"));

    /// <summary>On Netlify already, with Cloudflare Pages newly added: the last name alone.</summary>
    [Fact]
    public void ANewPlaceBesideAnOldNetlifyWebsiteAsksForTheLastNameAlone()
    {
        Put(Path.Combine(".netlify_sites", "section2.json"), "{\"id\": \"a-site\"}");
        WebsiteAddressAtDeploy asks = Asks("netlify", "cloudflare_pages")!;
        Assert.False(asks.Address);
        Assert.True(asks.LastName);
    }

    // MARK: - Functions: the address offered

    [Fact]
    public void TheAddressFollowsTheLastNameUntilTheTeacherChangesIt()
    {
        var offered = new OfferedAddress("ICS3U", "2", 2026, "");
        Assert.Equal("ics3u-s2-2026", offered.Offered);
        Assert.Equal("ics3u-s2-2026-quill", offered.Following("Quill"));
        offered.TheBoxHolds("ics3u-s2-2026-quill");   // its own change, told back by the box
        Assert.Equal("ics3u-s2-2026-quillfeather", offered.Following("Quillfeather"));
        offered.TheBoxHolds("maple-ics3u");
        Assert.Null(offered.Following("Quillfeathers"));
    }

    // MARK: - Functions: what each place is given

    [Fact]
    public void EveryPlaceHasTheLastNameAndOnlyNetlifyTheAddress()
    {
        var given = new HeldAnswers();
        given.Hold(ScriptQuestion.TeacherSurname, "Quillfeather");
        given.Hold(ScriptQuestion.SiteName, "maple-ics3u");
        List<MultiDestinationDeployRunner.Leg> legs = new MultiDestinationDeployRunner().MakeLegs(
        [
            new CourseConfiguration.DeployDestination("cloudflare_pages", ""),
            new CourseConfiguration.DeployDestination("netlify", ""),
        ], given);

        Assert.Equal("Quillfeather", legs[0].Runner.Answers?.Take(ScriptQuestion.TeacherSurname));
        Assert.Null(legs[0].Runner.Answers?.Take(ScriptQuestion.SiteName));
        Assert.Equal("Quillfeather", legs[1].Runner.Answers?.Take(ScriptQuestion.TeacherSurname));
        Assert.Equal("maple-ics3u", legs[1].Runner.Answers?.Take(ScriptQuestion.SiteName));
    }

    [Fact]
    public void ADeployThatAskedNothingHoldsNothing() =>
        Assert.Null(new MultiDestinationDeployRunner().MakeLegs([new CourseConfiguration.DeployDestination("netlify", "")], null)[0].Runner.Answers);

    [Fact]
    public void WhatWasGivenIsTakenByOneDeploy()
    {
        var run = new SectionDeployRun(SectionKey.For(_folder, "ICS3U", 2), null) { GivenAtDeploy = new HeldAnswers() };
        Assert.NotNull(run.TakeGivenAtDeploy());
        Assert.Null(run.TakeGivenAtDeploy());
    }

    // MARK: - Functions: the order, read from the source

    [Fact]
    public void TheDeployAsksAfterItsRefusalsAndBeforeTheQuestionThatCanHidePages()
    {
        string deploy = Between(View("SectionDetailView.xaml.cs"), "private async Task<string?> DeployAsync(", "run.Runner.ClaimConsole();");
        int refused = deploy.IndexOf("MultiDestinationDeployRunner.RefusalReason(destinations", StringComparison.Ordinal);
        int address = deploy.IndexOf("await AskForTheWebsiteAddressAsync(run, workspacePath, saved)", StringComparison.Ordinal);
        int classes = deploy.IndexOf("AskAboutClassesDatedLaterAsync(\"Deploy\")", StringComparison.Ordinal);
        Assert.True(refused > 0 && address > refused && classes > address, $"refused {refused}, address {address}, classes {classes}");
    }

    [Fact]
    public void TheAssistantsDeployAsksTheAddressFirstToo()
    {
        string asking = Between(View("SectionDetailView.xaml.cs"),
            "Task<LaterClassesAtADeploy> AskAboutClassesDatedLaterForTheAssistantAsync()", "private async Task<LaterClassesAnswer> AskForTheWebsiteAddressAsync(");
        int refused = asking.IndexOf("DeployWillBeRefused()", StringComparison.Ordinal);
        int address = asking.IndexOf("await AskForTheWebsiteAddressAsync(_deployRun, folder, saved)", StringComparison.Ordinal);
        int classes = asking.IndexOf("await AskAboutClassesDatedLaterAsync(TheInAppAssistantsDeploy)", StringComparison.Ordinal);
        Assert.True(refused > 0 && address > refused && classes > address, $"refused {refused}, address {address}, classes {classes}");
        Assert.Contains("if (flagged.Count == 0 && !asksForAnAddress) return LaterClassesAnswer.NothingToAsk;", View("AssistWindow.xaml.cs"));
    }

    [Fact]
    public void TheAssistantsDeployIsNotAskedTwice()
    {
        string deploy = Between(View("SectionDetailView.xaml.cs"), "private async Task<string?> DeployAsync(", "await running;");
        Assert.Contains("HeldAnswers? givenAtDeploy = alreadyAsked ? run.TakeGivenAtDeploy() : null;\n            if (givenAtDeploy is null)\n", deploy);
        Assert.Contains("workspacePath, buildReason, givenAtDeploy);", deploy);
    }

    // MARK: - Functions: the record

    /// <summary>Ruling 340, 1a: one line for the dialog, with the button pressed (<c>websiteAddress.trail</c>).</summary>
    [Fact]
    public void TheRecordSaysWhichButtonAnsweredTheDialog()
    {
        JsonNode trail = Rules["trail"]!;
        JsonArray cases = trail["cases"]!.AsArray();
        Assert.Equal(4, cases.Count);
        foreach (JsonNode? row in cases)
        {
            var asks = new WebsiteAddressAtDeploy(row!["sheet"]!.ToString() == "atDeploy", true, "");
            Assert.Equal(row["line"]!.ToString(), asks.AnsweredLine(row["pressed"]!.ToString() == "deployButton"));
        }
        Assert.Equal(trail["event"]!.ToString(), ActivityTrail.KeyFor(ActivityTrail.Event.WebsiteAddressAskedAtDeploy));
    }

    /// <summary>Written when the dialog is answered, before anything else can end the deploy.</summary>
    [Fact]
    public void TheRecordIsWrittenAsSoonAsTheDialogIsAnswered()
    {
        string view = View("SectionDetailView.xaml.cs");
        int shown = view.IndexOf("ShowDialogSafelyAsync(dialog), ContentDialogResult.None);\n            ActivityTrail.Note(ActivityTrail.Event.WebsiteAddressAskedAtDeploy,", StringComparison.Ordinal);
        Assert.True(shown > 0, "the line is not written straight after the dialog");
        Assert.Contains("asks.AnsweredLine(pressed == ContentDialogResult.Primary), _course.Code, _sectionNumber);", view);
    }

    // MARK: - Functions: the dialog, read from the source

    [Fact]
    public void BothDialogsAreTheContracts()
    {
        foreach (JsonNode? sheet in Rules["sheets"]!.AsArray())
        {
            string moment = sheet!["moment"]!.ToString();
            if (moment is not ("atDeploy" or "lastNameOnly")) continue;
            Assert.Equal("cancelButton", sheet["cancelButton"]!.ToString());
            Assert.Equal("deployButton", sheet["defaultButton"]!.ToString());
        }
        string dialog = View("WebsiteAddressAtDeployDialog.cs");
        Assert.Contains("asks.Address ? WebsiteAddress.ChooseExplanation(course, number) : WebsiteAddress.LastNameOnlyExplanation", dialog);
        Assert.Contains("Title = asks.Address ? WebsiteAddress.ChooseTitle(number) : WebsiteAddress.LastNameOnlyTitle,", dialog);
        Assert.Contains("PrimaryButtonText = WebsiteAddress.DeployButton,", dialog);
        Assert.Contains("CloseButtonText = WebsiteAddress.CancelButton,", dialog);
        Assert.Contains("DefaultButton = ContentDialogButton.Primary,", dialog);
        Assert.Contains("FormBuilders.ExampleCaption(WebsiteAddress.LastNameNote)", dialog);
        Assert.Contains("AutomationProperties.SetName(lastName, WebsiteAddress.LastNameLabel);", dialog);
        Assert.Contains("if (asks.LastName)\n", dialog);
        Assert.Contains("(lastName is null || WebsiteAddress.LastNameCanBeUsed(lastName.Text)) && (address is null || address.CanBeUsed)", dialog);
        Assert.Contains("offered.Following(lastName.Text) is { } follows) address.Address = follows;", dialog);
    }
}
