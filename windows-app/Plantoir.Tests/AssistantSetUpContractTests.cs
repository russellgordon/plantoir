using System.Text.Json.Nodes;
using Plantoir.Core.Models.SetUp;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/app-rules.json</c> → <c>outsideAgents.setUp</c> (#903), read
/// straight from the file and run against the code: every sentence, this PC's
/// facts of each assistant, every state case and the limits. The mac's
/// counterpart has the same name. The steps themselves are <see cref="SetUpRunnerTests"/>'.
/// </summary>
public class AssistantSetUpContractTests
{
    private static JsonNode SetUp => ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["setUp"]!;

    /// <summary>What only a PC has: the end of a download that is not the file its maker published.</summary>
    private static JsonNode Here => SetUp["onWindows"]!;

    /// <summary>Every sentence a PC says: both apps', and its own.</summary>
    private static Dictionary<string, string> Wording => SetUp["wording"]!.AsObject().Concat(Here["wording"]!.AsObject())
        .ToDictionary(pair => pair.Key, pair => pair.Value!.ToString());

    private static string[] Texts(JsonNode? list) => list!.AsArray().Select(item => item!.ToString()).ToArray();

    [Fact]
    public void EverySentenceIsTheContractsBothWays()
    {
        var written = Wording;
        var said = typeof(AssistantSetUpWording).GetFields().Where(field => field.IsLiteral)
            .ToDictionary(field => char.ToLowerInvariant(field.Name[0]) + field.Name[1..], field => (string)field.GetRawConstantValue()!);
        Assert.Equal(written.OrderBy(pair => pair.Key, StringComparer.Ordinal), said.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    [Fact]
    public void EachStatesSentenceIsTheWordingOfTheSameName()
    {
        foreach (AssistantSetUpState state in Enum.GetValues<AssistantSetUpState>())
        {
            string key = char.ToLowerInvariant(state.ToString()[0]) + state.ToString()[1..];
            Assert.Equal(Wording[key], AssistantSetUpWording.LineFor(state));
        }
    }

    [Fact]
    public void EachAssistantIsTheContracts()
    {
        JsonArray written = SetUp["agents"]!.AsArray();
        Assert.Equal(written.Select(agent => agent!["key"]!.ToString()), AssistantSetUp.Agents.Select(agent => agent.Key));
        foreach (var (facts, agent) in written.Zip(AssistantSetUp.Agents))
        {
            Assert.Equal(facts!["displayName"]!.ToString(), agent.DisplayName);
            Assert.Equal(facts["maker"]!.ToString(), agent.Maker);
            Assert.Equal(ContractLoader.LoadJson("app-rules.json")["outsideAgents"]!["agents"]!.AsArray()
                .Single(door => door!["key"]!.ToString() == agent.Key)!["menuItem"]!.ToString(), agent.MenuItem);
            Assert.Equal(Texts(facts["signIn"]), agent.SignInArguments);
            Assert.Equal(facts["plansPage"]!.ToString(), agent.PlansPage.AbsoluteUri);
            Assert.Equal(facts["educationHelpAnchor"]?.ToString(), agent.EducationHelpAnchor);
            Assert.Equal(facts["signedInCheck"] is { } check ? Texts(check["arguments"]) : null, agent.SignedInCheckArguments);
            if (facts["signedInCheck"] is { } question) Assert.Equal((int)question["signedInExitCode"]!, agent.SignedInExitCode);

            // Every assistant says what a PC does; one whose way is not settled has no recipe.
            JsonNode here = facts["onWindows"]!;
            Assert.Equal(here["notSettled"] is not null, agent.Recipe is null);
            if (agent.Recipe is null) continue;
            SetUpRecipe recipe = agent.Recipe;
            // A maker's set-up that is run, or its program in an archive: one or the other.
            Assert.Equal(here["archive"] is null ? "Windows PowerShell" : null, here["interpreter"]?.ToString());
            Assert.Equal(here["archive"] is null, recipe.Archive is null);
            string address = here["installerURL"]!.ToString();
            if (here["archive"] is { } archive)
            {
                string kind = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
                Assert.Contains(kind, Texts(archive["architectures"]));
                address = address.Replace("{architecture}", kind);
                Assert.Equal(archive["holds"]!.ToString(), recipe.Archive!.Holds);
                Assert.Equal(Texts(archive["startedOnceWith"]), recipe.Archive.StartedOnceWith);
                Assert.Equal(archive["settingsFolderVariable"]!.ToString(), recipe.Archive.SettingsFolderVariable);
                Assert.Equal(archive["checksums"]!["publishedAt"]!.ToString(), recipe.Archive.Checksums.AbsoluteUri);
                Assert.Equal("SHA-256", archive["checksums"]!["algorithm"]!.ToString());
                Assert.True(LiveSetUpWorld.StaysWithTheMaker(recipe.Archive.Checksums, recipe.AllowedAddresses));
                // Beside the archive, so both are the same release's.
                Assert.Equal(new Uri(recipe.InstallerAddress, "."), new Uri(recipe.Archive.Checksums, "."));
            }
            Assert.Equal((agent.Key, agent.DisplayName, agent.Maker), (recipe.Key, recipe.DisplayName, recipe.Maker));
            Assert.Equal(address, recipe.InstallerAddress.AbsoluteUri);
            Assert.Equal(Texts(here["allowedAddresses"]), recipe.AllowedAddresses);
            Assert.Equal(Texts(here["reachabilityHosts"]), recipe.ReachabilityHosts);
            Assert.Equal(here["extraEnvironment"]!.AsObject().ToDictionary(pair => pair.Key, pair => pair.Value!.ToString()), recipe.ExtraEnvironment);
            Assert.Equal(Texts(here["removes"]), recipe.Removes);
            Assert.Equal(Texts(here["keeps"]), recipe.Keeps);
            Assert.Equal(Texts(here["pathEntries"]), recipe.PathEntries);
            Assert.Equal(here["programs"]!.AsArray().Select(program => new SetUpProgram(
                program!["path"]!.ToString(), program["signedOrganisation"]!.ToString(), (bool)program["required"]!,
                program["updatesLeave"]?.ToString())), recipe.Programs);
            Assert.True(LiveSetUpWorld.StaysWithTheMaker(recipe.InstallerAddress, recipe.AllowedAddresses));
        }
    }

    [Fact]
    public void TheLimitsAndTheEnvironmentAreTheContracts()
    {
        Assert.Equal((int)SetUp["longestRunMinutes"]!, SetUpRunner.LongestRunMinutes);
        Assert.Equal((int)SetUp["quitGraceMilliseconds"]!, SetUpRunner.QuitGraceMilliseconds);
        Assert.Equal(SetUp["helpAnchor"]!.ToString(), AssistantSetUp.HelpAnchor);
        Assert.Equal(SetUp["menuItem"]!.ToString(), AssistantSetUpWording.MenuItem);
        string[] names = Texts(SetUp["childEnvironment"]!["onWindows"]!["names"]);
        Assert.Equal(names, SetUpRunner.ChildEnvironmentNames);
        var places = new SetUpPlaces(@"C:\Users\teacher", @"C:\Users\teacher\AppData\Roaming", "teacher", @"C:\s", @"C:\t");
        var built = SetUpRunner.ChildEnvironment(places, @"C:\t\work", new Dictionary<string, string>());
        Assert.Equal(names.Order(StringComparer.Ordinal), built.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(@"C:\Users\teacher\AppData\Local", built["LOCALAPPDATA"]);
        Assert.Equal((@"C:", @"\Users\teacher"), (built["HOMEDRIVE"], built["HOMEPATH"]));
        Assert.All(built.Values, value => Assert.NotEqual("", value));
    }

    [Fact]
    public void EveryStateCaseIsDecidedAsTheContractSays()
    {
        JsonArray cases = SetUp["stateCases"]!["cases"]!.AsArray();
        Assert.True(cases.Count >= 25);
        var reached = new HashSet<AssistantSetUpState>();
        JsonArray casesHere = Here["stateCases"]!.AsArray();
        Assert.NotEmpty(casesHere);
        foreach (JsonNode? one in cases.Concat(casesHere))
        {
            JsonNode given = one!["given"]!;
            string activity = given["activity"]!.ToString();
            string signIn = given["signIn"]!.ToString();
            bool ended = int.TryParse(signIn, out int code);
            var facts = new AssistantSetUpFacts
            {
                Found = (bool)given["found"]!,
                Recorded = given["recorded"] is { } recorded ? Named<SetUpRecordState>(recorded) : null,
                UnderWay = activity == "idle" ? null : Named<SetUpPhase>(given["activity"]!),
                LastEnding = given["lastOutcome"] is { } last ? Named<SetUpEnding>(last) : null,
                SignIn = ended ? SignInProgress.Finished : Named<SignInProgress>(given["signIn"]!),
                SignInCode = code,
                Answer = Named<SignedInAnswer>(given["status"]!),
                HasSignedInCheck = (bool)given["hasSignedInCheck"]!,
                RecordSetAside = (bool)given["recordSetAside"]!,
            };
            AssistantSetUpState decided = AssistantSetUpStates.Decide(facts);
            Assert.True(Named<AssistantSetUpState>(one["expect"]!) == decided, $"{one["name"]}: {decided}");
            reached.Add(decided);
        }
        Assert.Equal(Enum.GetValues<AssistantSetUpState>().Order(), reached.Order());
    }

    private static T Named<T>(JsonNode name) where T : struct, Enum
    {
        T value = Enum.Parse<T>(name.ToString(), ignoreCase: true);
        Assert.True(Enum.IsDefined(value));
        return value;
    }

    [Fact]
    public void EveryEndTheContractNamesIsOneOfTheEngines()
    {
        string how = SetUp["stateCases"]!["how"]!.ToString() + Here["outcome"];
        foreach (SetUpEnding ending in Enum.GetValues<SetUpEnding>())
            Assert.Contains(char.ToLowerInvariant(ending.ToString()[0]) + ending.ToString()[1..], how);
    }
}
