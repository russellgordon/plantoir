using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// The Account row, the Account ID box, a custom domain that cannot be one, a
/// deploy that stops part-way, and one text for every way to deploy
/// (<c>contracts/shared-rules.json</c> → <c>deployTokens</c>; #1129).
/// </summary>
public class DeployAccountWordingContractTests
{
    private const string AnId = "0123456789abcdef0123456789abcdef";
    private static JsonNode Tokens => ContractLoader.LoadJson("shared-rules.json")["deployTokens"]!;
    private static string Text(string group, string key) => (string)Tokens[group]![key]!;

    private static DeployAccountNeed.TokenState State(JsonNode? word) => Enum.Parse<DeployAccountNeed.TokenState>((string)word!, ignoreCase: true);

    [Fact]
    public void TheWordsAreTheContracts()
    {
        Assert.Equal(Text("accountRow", "label"), DeployAccountWording.RowLabel);
        Assert.Equal(Text("accountRow", "connected"), DeployAccountWording.RowConnected);
        Assert.Equal(Text("accountRow", "notSetUp"), DeployAccountWording.RowNotSetUp);
        Assert.Equal(Text("accountRow", "explanation"), DeployAccountWording.RowExplanation);
        Assert.Equal(Text("accountRow", "explanationBoth"), DeployAccountWording.RowExplanationBoth);
        Assert.Equal(Text("accountRow", "explanationButton"), DeployAccountWording.RowExplanationButton);
        Assert.Equal(Text("customAddressNotValid", "title"), DeployAccountWording.CustomAddressTitle);
        Assert.Equal(Text("customAddressNotValid", "message"), DeployAccountWording.CustomAddressMessage);
        Assert.Equal(Text("customAddressNotValid", "button"), DeployAccountWording.CustomAddressButton);
        Assert.Equal(Text("partWay", "flag"), DeployAccountWording.PartWayFlag);
        Assert.Equal(new[] { DeployAccountWording.PartWayFirstLine, DeployAccountWording.PartWaySecondLine },
                     Tokens["partWay"]!["lines"]!.AsArray().Select(line => (string)line!));
        Assert.Equal(Text("accountIDBox", "sentence"), DeployingSettings.AccountIdShape);
        Assert.Equal("ICS3U Section 1’s custom domain isn’t valid.", DeployAccountWording.CustomAddressTitleFor("ICS3U", 1));
    }

    [Fact]
    public void TheAccountRowsValueIsTheContracts()
    {
        var cases = Tokens["accountRow"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 12);
        foreach (var c in cases)
        {
            var destination = Service(c!["destination"]);
            string? expected = (string?)c["expect"] is { } key
                ? Text("accountRow", key).Replace("{service}", DeployTokenAnswer.ServiceName(destination)) : null;
            // The other service's token is never what the row speaks of.
            var tokens = new SavedDeployTokens(DeployAccountNeed.TokenState.NotSaved, DeployAccountNeed.TokenState.NotSaved)
                .With(destination, State(c["token"]));
            string? said = DeployAccountWording.RowValue(destination, (string)c["accountID"]!, tokens);
            Assert.True(expected == said, $"{c["name"]}: expected {expected ?? "nothing"}, got {said ?? "nothing"}");
        }
    }

    [Fact]
    public void TheAccountRowsExplanationNamesTheCoursesServices()
    {
        var cases = Tokens["accountRow"]!["explanationCases"]!.AsArray();
        Assert.True(cases.Count >= 5);
        foreach (var c in cases)
        {
            var types = c!["destinations"]!.AsArray().Select(type => (string)type!).ToList();
            Assert.Equal((string)c["expect"]!, DeployAccountWording.RowExplanationFor(Service(c["row"]), types));
        }
    }

    /// <summary>Netlify has the row too, as the first destination and as one more (ruling 154).</summary>
    [Fact]
    public void NetlifyHasAnAccountRowWhereverItIsChosen()
    {
        string source = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", "PublishingChoiceView.cs"));
        Assert.Contains("AddAccountRow(_netlifyArea, DeployTokenDestination.Netlify, \"netlifyAccount\")", source);
        Assert.Contains("AddAccountRow(detailArea, DeployTokenDestination.Netlify, \"additionalNetlifyAccount\")", source);
    }

    private static DeployTokenDestination Service(JsonNode? type) => (string?)type switch
    {
        "cloudflare_pages" => DeployTokenDestination.Cloudflare,
        "netlify" => DeployTokenDestination.Netlify,
        "github_pages" => DeployTokenDestination.GitHub,
        _ => throw new InvalidDataException($"a service this test does not know: {type}"),
    };

    [Fact]
    public void TheAccountIdBoxIsMarkedWhenTheContractSays()
    {
        var cases = Tokens["accountIDBox"]!["markedCases"]!.AsArray();
        Assert.True(cases.Count >= 7);
        foreach (var c in cases)
        {
            string typed = (string)c!["typed"]!;
            bool ended = (bool)c["editHasEnded"]!;
            Assert.True((bool)c["marked"]! == DeployingSettings.Problem(typed, ended) is not null, $"\"{typed}\", ended {ended}");
        }
    }

    [Theory]
    [InlineData("netlify", "no dot", true)]
    [InlineData("netlify", "class.example.ca", false)]
    [InlineData("netlify", "", false)]
    [InlineData("local_folder", "no dot", false)]
    public void ACustomAddressThatCannotBeOneIsFoundWhereTheCourseDeploys(string target, string address, bool found)
    {
        // Written by hand, or before addresses were put right as they are typed.
        var configuration = CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(new JsonObject
        {
            ["course_code"] = "ICS3U",
            ["deploy_target"] = target,
            ["custom_domains"] = new JsonObject { ["sections"] = new JsonObject { ["section1"] = new JsonObject { [target] = address } } },
        }.ToJsonString()));
        string folder = Path.Combine(Path.GetTempPath(), "custom-domain-banner-" + Guid.NewGuid().ToString("N"));
        var course = new Course("ICS3U", folder, configuration);
        try
        {
            Directory.CreateDirectory(folder);
            Assert.False(DeployAccountWording.HasACustomAddressThatIsNotValid(configuration, course, 1), "nothing has been deployed");
            // From the first deploy the banner stays until the domain is put right (ruling 154).
            Directory.CreateDirectory(Path.Combine(folder, ".netlify_sites"));
            File.WriteAllText(Path.Combine(folder, ".netlify_sites", "section1.json"), "{}");
            Assert.Equal(found, DeployAccountWording.HasACustomAddressThatIsNotValid(configuration, course, 1));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("Netlify token")]
    [InlineData("Cloudflare token")]
    [InlineData("GitHub token")]
    [InlineData("Cloudflare Account ID")]
    public void AStopPartWayIsLiftedIntoOneSentence(string need)
    {
        string output = "Uploading…\r\n  ❌ " + DeployAccountWording.PartWayFirstLine.Replace("{need}", need) + "\r\n     " + DeployAccountWording.PartWaySecondLine + "\r\n";
        Assert.Equal($"Plantoir needs your {need} to deploy. Add it in Settings.", FailureExplainer.Explanation(output));
    }

    /// <summary>Only a deploy somebody watches is given the flag, and a folder never is.</summary>
    [Fact]
    public void TheFlagGoesInNonInteractivesPlaceAndNeverToAFolder()
    {
        var web = new CourseConfiguration.DeployDestination("netlify", "");
        Assert.Equal(new[] { "ICS3U", "1", DeployAccountWording.PartWayFlag, "--target", "netlify" },
                     DeployCommand.Arguments("ICS3U", 1, web, accountsFromSettings: true));
        Assert.DoesNotContain(DeployAccountWording.PartWayFlag, DeployCommand.Arguments("ICS3U", 1, web, unattended: true));
        Assert.DoesNotContain(DeployAccountWording.PartWayFlag,
            DeployCommand.Arguments("ICS3U", 1, new CourseConfiguration.DeployDestination("local_folder", @"C:\Site"), accountsFromSettings: true));
    }

    /// <summary>
    /// Deploy, a deploy set for later and an assistant's deploy ask one rule and
    /// say one text; the banner and the greyed button say its title.
    /// </summary>
    [Fact]
    public void EveryWayToDeployRefusesWithTheOneText()
    {
        int refused = 0;
        foreach (var c in Tokens["deployGreyed"]!["cases"]!.AsArray())
        {
            var types = c!["destinations"]!.AsArray().Select(type => (string)type!).ToList();
            string id = (string)c["accountID"]!;
            var tokens = new SavedDeployTokens(State(c["tokens"]!["cloudflare"]), State(c["tokens"]!["netlify"]));
            var destinations = types.Select(type => new CourseConfiguration.DeployDestination(type, "")).ToList();
            var need = DeployAccountNeed.First(destinations, id, tokens);
            if (types.Contains("local_folder")) continue;   // an unchosen folder refuses first, on its own words

            Assert.Equal(need?.AsText, MultiDestinationDeployRunner.RefusalReason(destinations, id, tokens));
            Assert.Equal(need is null, SectionButtons.Deploy(false, DeployHold.Nothing, null, false, false, "ICS3U", accountNeed: need).Enabled);
            if (need is null) continue;
            refused++;
            Assert.Equal(need.Title, SectionButtons.Deploy(false, DeployHold.Nothing, null, false, false, "ICS3U", accountNeed: need).Tip);
            Assert.DoesNotContain("\n", need.AsText);

            string folder = Directory.CreateTempSubdirectory("plantoir-one-text").FullName;
            try
            {
                var config = new JsonObject { ["course_code"] = "ICS3U", ["deploy_target"] = types[0] };
                if (types.Count > 1)
                    config["additional_deploy_targets"] = new JsonArray(types.Skip(1).Select(type => (JsonNode)new JsonObject { ["type"] = type }).ToArray());
                var course = new Course("ICS3U", folder, CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(config.ToJsonString())));
                var now = new DateTime(2026, 12, 24, 9, 0, 0);
                Assert.Equal(need.AsText, ScheduledDeploy.Problem(course, 1, now.AddDays(1), now, id, tokens));
            }
            finally { Directory.Delete(folder, recursive: true); }
        }
        Assert.True(refused >= 10, $"only {refused} refusals");
    }

    /// <summary>
    /// Nothing a teacher reads says a deploy asks for a token. Comments are not
    /// read by a teacher, and since #1019 some rightly say what else a deploy
    /// asks for (a website's address). MUST FAIL with such a sentence in a
    /// view's XAML, and with one in Plantoir.Core.
    /// </summary>
    [Fact]
    public void NoViewSaysADeployAsksForAToken()
    {
        var comments = new Dictionary<string, string> { ["*.cs"] = @"(?m)(^|\s)//.*$", ["*.xaml"] = @"(?s)<!--.*?-->" };
        foreach (string project in new[] { "Plantoir", "Plantoir.Core" })
            foreach (var (kind, comment) in comments)
            {
                string folder = Path.Combine(ContractLoader.RepositoryRoot, "windows-app", project);
                var files = Directory.EnumerateFiles(folder, kind, SearchOption.AllDirectories)
                    .Where(file => !Path.GetRelativePath(folder, file).Split('\\', '/').Any(part => part is "bin" or "obj")).ToList();
                // Plantoir.Core has no XAML.
                if (project == "Plantoir" || kind == "*.cs") Assert.NotEmpty(files);
                foreach (string file in files)
                {
                    string read = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(file), comment, "");
                    Assert.False(System.Text.RegularExpressions.Regex.IsMatch(read, @"(?i)\bdeploy asks for\b[^.!?]*\btoken"), file);
                }
            }
    }
}
