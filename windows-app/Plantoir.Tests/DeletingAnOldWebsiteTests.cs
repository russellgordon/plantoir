using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// #723, rulings 103 and 244.1: the message that Cloudflare has no room shows
/// for a section's deploy refused for that and for nothing else, and no
/// website is deleted without the question (<c>shared-rules.json</c> →
/// <c>fullCloudflareAccount</c>). What the window draws is read from its
/// source; <c>FullCloudflareAccountUiTests</c> drives it. Nothing here asks
/// Cloudflare: <see cref="Host"/> answers.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class DeletingAnOldWebsiteTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-deleting-an-old-website-");

    // MARK: - Computed properties

    private string WorkingFolder => Path.Combine(_root, "working");
    private static JsonNode Full => ContractLoader.LoadJson("shared-rules.json")["fullCloudflareAccount"]!;
    private static JsonNode Refusal => ContractLoader.LoadJson("app-rules.json")["failureExplanations"]!["cases"]![0]!;
    private static string RefusalsOutput => Refusal["output"]!.ToString();

    // MARK: - Initializer

    public DeletingAnOldWebsiteTests() => ActivityTrail.SetCustomLogPathForTesting(Path.Combine(_root, "activity.txt"));

    public void Dispose()
    {
        ActivityTrail.SetCustomLogPathForTesting(TestTrailRedirect.ScratchTrailPath);
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // MARK: - Types

    /// <summary>Answers in Cloudflare's place, and remembers what it was asked to delete.</summary>
    private sealed class Host : IOldWebsiteHost
    {
        internal List<string> Asked { get; } = [];
        internal Queue<OldWebsiteNotDeleted?> Answers { get; } = new();

        public Task<OldWebsiteNotDeleted?> WhyTheOldWebsiteWasNotDeletedAsync(string name)
        {
            Asked.Add(name);
            return Task.FromResult(Answers.Dequeue());
        }
    }

    /// <summary>A teacher: what is pressed in each dialog, in turn, and what each one showed.</summary>
    private sealed class Teacher : IOldWebsiteDialogs
    {
        /// <summary>The name of the row pressed with Delete Website, "" for the one already chosen, or null for Cancel.</summary>
        internal Queue<string?> InTheList { get; } = new();
        internal Queue<bool> InTheQuestion { get; } = new();
        internal List<string> Saw { get; } = [];
        internal List<IReadOnlyList<OldWebsite>> Lists { get; } = [];
        internal List<FactsQuestion> Questions { get; } = [];

        public Task<OldWebsite?> WhichAsync(IReadOnlyList<OldWebsite> websites, OldWebsite? chosen)
        {
            Lists.Add(websites);
            Saw.Add("list:" + (chosen?.Name ?? "none"));
            string? pressed = InTheList.Dequeue();
            if (pressed is null) return Task.FromResult<OldWebsite?>(null);
            return Task.FromResult(pressed.Length == 0 ? chosen : websites.Single(website => website.Name == pressed));
        }

        public Task<bool> IsToBeDeletedAsync(FactsQuestion question)
        {
            Questions.Add(question);
            Saw.Add("question");
            return Task.FromResult(InTheQuestion.Dequeue());
        }

        public Task WasNotDeletedAsync(OldWebsite website, OldWebsiteNotDeleted notDeleted)
        {
            Saw.Add("not deleted:" + website.Name);
            return Task.CompletedTask;
        }
    }

    // MARK: - Helpers

    private static MultiDestinationDeployRunner.Leg Ended(string output, int exitCode, bool succeeded = false)
    {
        var leg = new MultiDestinationDeployRunner.Leg(new CourseConfiguration.DeployDestination("cloudflare", ""), null)
        {
            IsFinished = true, Succeeded = succeeded,
        };
        int run = leg.Runner.StageARunForTests(null);
        leg.Runner.ReceiveOutput(output + "\n");
        leg.Runner.FinishRunNumber(run, exitCode);
        return leg;
    }

    private static MultiDestinationDeployRunner Deploy(int shown, bool cancelled, params MultiDestinationDeployRunner.Leg[] legs)
    {
        var run = new MultiDestinationDeployRunner();
        run.SetLegsForTests([.. legs], shown, running: false, cancelled: cancelled);
        return run;
    }

    /// <summary>The records of the contract's first case, the page's own drawing.</summary>
    private void LayThePagesWebsites()
    {
        foreach (JsonNode? record in Full["list"]!["cases"]![0]!["records"]!.AsArray())
        {
            string course = Path.Combine(WorkingFolder, "courses", record!["course"]!.ToString());
            Directory.CreateDirectory(Path.Combine(course, ".cloudflare_sites"));
            File.WriteAllText(Path.Combine(course, "course_config.json"), new JsonObject { ["course_code"] = record["course"]!.ToString() }.ToJsonString());
            File.WriteAllText(Path.Combine(course, ".cloudflare_sites", record["record"]!.ToString()),
                              new JsonObject { ["name"] = record["name"]!.ToString(), ["subdomain"] = record["subdomain"]!.ToString() }.ToJsonString());
        }
    }

    private static string AppSource(string file) =>
        File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", file)).Replace("\r\n", "\n");

    private const string Old = "ics4u-s1-2024-quillfeather";

    // MARK: - What the panel shows

    [Fact]
    public void ADeployRefusedForWantOfRoomShowsTheContractsParagraphs()
    {
        var leg = Ended(RefusalsOutput, 1);
        Assert.Equal(Refusal["expect"]!.ToString(), FullCloudflareAccountMessage.Paragraphs(leg.Runner, Deploy(0, false, leg)));
    }

    [Fact]
    public void NothingElseShowsTheMessage()
    {
        var refused = Ended(RefusalsOutput, 1);
        // A preview, and the sharing of unit plans: the panel is given no deploy.
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(refused.Runner, null));
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(null, Deploy(0, false, refused)));
        // Another failure, one with an explanation of its own among them.
        var limited = Ended("Netlify API error 429", 1);
        Assert.NotNull(limited.Runner.FailureExplanation);
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(limited.Runner, Deploy(0, false, limited)));
        var unexplained = Ended("nothing the app knows", 1);
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(unexplained.Runner, Deploy(0, false, unexplained)));
        // One that went well, whatever it printed, and one that was cancelled.
        var well = Ended(RefusalsOutput, 0, succeeded: true);
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(well.Runner, Deploy(0, false, well)));
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(refused.Runner, Deploy(0, true, refused)));
        // One still going.
        var going = new MultiDestinationDeployRunner.Leg(new CourseConfiguration.DeployDestination("cloudflare", ""), null);
        going.Runner.StageARunForTests(null);
        going.Runner.ReceiveOutput(RefusalsOutput + "\n");
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(going.Runner, Deploy(0, false, going)));
    }

    /// <summary>With several destinations, only when none of them was reached: the explanation shows then, and today's words otherwise.</summary>
    [Fact]
    public void WithSeveralDestinationsItShowsOnlyWhenEveryOneFailed()
    {
        var refused = Ended(RefusalsOutput, 1);
        Assert.NotNull(FullCloudflareAccountMessage.Paragraphs(refused.Runner, Deploy(1, false, Ended("nothing the app knows", 1), refused)));
        Assert.Null(FullCloudflareAccountMessage.Paragraphs(refused.Runner, Deploy(1, false, Ended("", 0, succeeded: true), refused)));
    }

    [Fact]
    public void DoneHidesThisEndingAndNotTheNextDeploys()
    {
        var section = new SectionDeployRun(SectionKey.For(_root, "ICS3U", 1), null);
        section.NoteEnded([]);
        Assert.True(section.IsShown(null));
        int hidden = section.Endings;
        Assert.False(section.IsShown(hidden));
        section.NoteEnded([]);
        Assert.True(section.IsShown(hidden));

        Assert.Contains("Progress.OnDoneWithTheFullAccount = () =>\n        {\n            _endingHiddenHere = _deployRun.Endings;\n            RefreshChrome();\n        };",
                        AppSource("Views/SectionDetailView.xaml.cs"));
    }

    /// <summary>The three buttons, left to right in the contract's order, the default one alone in the accent; the title with no mark beside it.</summary>
    [Fact]
    public void TheMessageIsDrawnAsTheContractSays()
    {
        JsonNode message = Full["message"]!;
        var buttonOf = new Dictionary<string, string>
        {
            ["openCloudflareButton"] = "OpenCloudflareButton",
            ["deleteAnOldWebsiteButton"] = "DeleteAnOldWebsiteButton",
            ["doneButton"] = "FullAccountDoneButton",
        };
        string xaml = AppSource("Views/TaskProgressView.xaml");
        int from = xaml.IndexOf("x:Name=\"FullAccountButtons\"", StringComparison.Ordinal);
        string drawn = xaml[from..xaml.IndexOf("</Border>", from, StringComparison.Ordinal)];
        var buttons = Regex.Matches(drawn, "<Button x:Name=\"(\\w+)\"[^>]*>").ToList();
        Assert.Equal(message["buttons"]!.AsArray().Select(key => buttonOf[key!.ToString()]), buttons.Select(button => button.Groups[1].Value));
        Assert.Equal(buttonOf[message["defaultButton"]!.ToString()],
                     Assert.Single(buttons, button => button.Value.Contains("AccentButtonStyle")).Groups[1].Value);

        string code = AppSource("Views/TaskProgressView.xaml.cs");
        Assert.Contains("Titled(OpenCloudflareButton, FullCloudflareAccountWording.OpenCloudflareButton);", code);
        Assert.Contains("Titled(DeleteAnOldWebsiteButton, FullCloudflareAccountWording.DeleteAnOldWebsiteButton);", code);
        Assert.Contains("Titled(FullAccountDoneButton, FullCloudflareAccountWording.DoneButton);", code);
        int shown = code.IndexOf("private void ShowTheFullAccount(", StringComparison.Ordinal);
        string shows = code[shown..code.IndexOf("\n    }\n", shown, StringComparison.Ordinal)];
        Assert.Contains("TitleText.Text = FullCloudflareAccountWording.MessageTitle;", shows);
        Assert.Contains("OutcomeMark.Visibility = Visibility.Collapsed;", shows);
        Assert.Contains("OutcomeIcon.Visibility = Visibility.Collapsed;", shows);
        Assert.Contains("ExternalLinks.Open(new Uri(FullCloudflareAccountWording.OpenCloudflareAddress))", code);
        Assert.Equal(Full["message"]!["openCloudflareAddress"]!.ToString(), new Uri(FullCloudflareAccountWording.OpenCloudflareAddress).AbsoluteUri);
        // Greyed when the list would be empty.
        Assert.Contains("bool any = await Task.Run(() => OldWebsites.In(folder).Count > 0);", code);
        Assert.Contains("DeleteAnOldWebsiteButton.IsEnabled = any && _oldWebsiteDialog is null;", code);
    }

    /// <summary>Delete Website is the list's default once a row is chosen, and greyed until then; the question has none (the helper's own tests).</summary>
    [Fact]
    public void TheListsDeleteWebsiteIsGreyedUntilARowIsChosen()
    {
        Assert.Equal("deleteButton", Full["list"]!["defaultButton"]!.ToString());
        Assert.Null(Full["confirmation"]!["defaultButton"]);
        string dialog = AppSource("Views/DeleteAnOldWebsiteDialog.cs");
        Assert.Contains("DialogButtons.EnablePrimary(dialog, table.List.SelectedIndex >= 0);\n        table.List.SelectionChanged += (_, _) => DialogButtons.EnablePrimary(dialog, table.List.SelectedIndex >= 0);", dialog);
        Assert.Contains("PrimaryButtonText = FullCloudflareAccountWording.DeleteButton,\n            CloseButtonText = FullCloudflareAccountWording.CancelButton,", dialog);
        Assert.Equal(DefaultChoice.None, PrimaryButtonLook.For(false, PrimaryKind.TakesEnterWhenEnabled).Default);
        Assert.Equal(DefaultChoice.Primary, PrimaryButtonLook.For(true, PrimaryKind.TakesEnterWhenEnabled).Default);
        Assert.DoesNotContain("Critical", dialog);   // nothing red
    }

    // MARK: - The list, the question, the deleting

    [Fact]
    public async Task ADeletedWebsiteLeavesTheListAndNothingMoreIsShown()
    {
        LayThePagesWebsites();
        var teacher = new Teacher();
        teacher.InTheList.Enqueue(Old);
        teacher.InTheQuestion.Enqueue(true);
        var host = new Host();
        host.Answers.Enqueue(null);

        await DeletingAnOldWebsite.RunAsync(WorkingFolder, teacher, () => host);

        Assert.Equal(["list:none", "question"], teacher.Saw);
        Assert.Equal(Full["list"]!["cases"]![0]!["rows"]!.AsArray().Select(row => string.Join("|", row!.AsArray().Select(cell => cell!.ToString()))),
                     teacher.Lists[0].Select(website => $"{website.Class}|{website.Address}|{website.RolledOverDay}"));
        FactsQuestion question = Assert.Single(teacher.Questions);
        JsonNode words = Full["confirmation"]!;
        Assert.Equal(words["title"]!.ToString().Replace("{course}", "ICS4U").Replace("{section}", "1"), question.Title);
        Assert.Equal(words["message"]!.ToString(), question.Message);
        FactsQuestionRow address = Assert.Single(question.Rows);
        Assert.Equal((words["addressLabel"]!.ToString(), Old + ".pages.dev"), (address.Label, address.Value));
        Assert.Equal([Old], host.Asked);
        Assert.DoesNotContain(OldWebsites.In(WorkingFolder), website => website.Name == Old);
        Assert.Equal(3, OldWebsites.In(WorkingFolder).Count);
    }

    /// <summary>Cancel in the question goes back to the list, the row still chosen; Cancel in the list ends it. Nothing is deleted.</summary>
    [Fact]
    public async Task CancelDeletesNothing()
    {
        LayThePagesWebsites();
        var teacher = new Teacher();
        teacher.InTheList.Enqueue(Old);
        teacher.InTheQuestion.Enqueue(false);
        teacher.InTheList.Enqueue(null);
        var host = new Host();

        await DeletingAnOldWebsite.RunAsync(WorkingFolder, teacher, () => host);

        Assert.Equal(["list:none", "question", "list:" + Old], teacher.Saw);
        Assert.Empty(host.Asked);
        Assert.Equal(4, OldWebsites.In(WorkingFolder).Count);
    }

    /// <summary>
    /// A website that was not deleted is still in the list, and chosen; the
    /// one place its alert will go is told, between the question and the list,
    /// and shows nothing yet. Trying again asks the question again.
    /// </summary>
    [Fact]
    public async Task AFailedDeleteLeavesTheListAsItWas()
    {
        LayThePagesWebsites();
        var teacher = new Teacher();
        teacher.InTheList.Enqueue(Old);
        teacher.InTheQuestion.Enqueue(true);
        teacher.InTheList.Enqueue("");
        teacher.InTheQuestion.Enqueue(false);
        teacher.InTheList.Enqueue(null);
        var host = new Host();
        host.Answers.Enqueue(new OldWebsiteNotDeleted("did not answer", []));

        await DeletingAnOldWebsite.RunAsync(WorkingFolder, teacher, () => host);

        Assert.Equal(["list:none", "question", "not deleted:" + Old, "list:" + Old, "question", "list:" + Old], teacher.Saw);
        Assert.Equal([Old], host.Asked);
        Assert.Equal(teacher.Lists[0], teacher.Lists[1]);
        Assert.Contains("public Task WasNotDeletedAsync(OldWebsite website, OldWebsiteNotDeleted notDeleted) => Task.CompletedTask;",
                        AppSource("Views/DeleteAnOldWebsiteDialog.cs"));
        Assert.NotNull(Full["whenItFails"]!["wordsOwed"]);   // gone when the owner gives the words: build the alert there then
    }
}
