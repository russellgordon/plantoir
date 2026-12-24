using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1129's one rule for a greyed Deploy, as data (3d-4): every case and every
/// banner of <c>contracts/shared-rules.json</c> → <c>deployTokens.deployGreyed</c>.
/// Nothing in the interface asks it yet; 3d-5 greys the buttons with it.
/// </summary>
public class DeployAccountNeedContractTests
{
    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["deployTokens"]!["deployGreyed"]!;
    private static string KeyOf(DeployAccountNeed.Kind kind) => char.ToLowerInvariant(kind.ToString()[0]) + kind.ToString()[1..];
    private static DeployAccountNeed.TokenState State(JsonNode? word) => Enum.Parse<DeployAccountNeed.TokenState>((string)word!, ignoreCase: true);

    [Fact]
    public void EveryCaseIsGreyedAsTheContractSays()
    {
        int seen = 0;
        foreach (JsonNode? row in Rule["cases"]!.AsArray())
        {
            seen++;
            string name = (string)row!["name"]!;
            var need = DeployAccountNeed.First(row["destinations"]!.AsArray().Select(type => (string)type!).ToList(), (string)row["accountID"]!,
                                               State(row["tokens"]!["cloudflare"]), State(row["tokens"]!["netlify"]));
            JsonNode expect = row["expect"]!;
            Assert.True((need is not null) == (bool)expect["greyed"]!, name);
            Assert.True((need is null ? null : KeyOf(need.What)) == (string?)expect["banner"], $"{name}: {need?.What}");
            if (need is not null) Assert.True(DeployTokenAnswer.ServiceName(need.Destination) == (string)expect["service"]!, $"{name}: {need.Destination}");
        }
        Assert.True(seen >= 21, $"only {seen} cases");
    }

    [Fact]
    public void TheBannersAreTheContracts()
    {
        var banners = Rule["banners"]!.AsObject();
        Assert.Equal(banners.Select(pair => pair.Key).OrderBy(k => k, StringComparer.Ordinal),
                     Enum.GetValues<DeployAccountNeed.Kind>().Select(KeyOf).OrderBy(k => k, StringComparer.Ordinal));
        foreach (var kind in Enum.GetValues<DeployAccountNeed.Kind>())
        {
            var words = DeployAccountNeed.Words(kind);
            Assert.Equal((string)banners[KeyOf(kind)]![0]!, words.Title);
            Assert.Equal((string)banners[KeyOf(kind)]![1]!, words.Message);
            var need = new DeployAccountNeed(kind, DeployTokenDestination.Netlify);
            Assert.DoesNotContain("{", need.Title + need.Message);
        }
    }

    [Theory]
    [InlineData(false, "notSaved", null, DeployAccountNeed.TokenState.NotSaved)]
    [InlineData(true, "accepted", null, DeployAccountNeed.TokenState.Saved)]
    [InlineData(true, "refused", "tokenRefused", DeployAccountNeed.TokenState.Refused)]
    [InlineData(true, "refused", "tokenExpired", DeployAccountNeed.TokenState.Refused)]
    [InlineData(true, "refused", "tokenCannotUseAccount", DeployAccountNeed.TokenState.CannotUseAccount)]
    [InlineData(true, "unheard", null, DeployAccountNeed.TokenState.Unknown)]
    [InlineData(false, "notAnswered", null, DeployAccountNeed.TokenState.Unknown)]
    [InlineData(false, "refused", "tokenRefused", DeployAccountNeed.TokenState.Unknown)]   // a refused paste, not the saved token
    public void AnAnswerAboutTheSavedTokenLeavesItsState(bool saved, string answer, string? problem, DeployAccountNeed.TokenState expected)
    {
        var said = new DeployTokenAnswer(saved, answer, null, problem, Array.Empty<string>(), Array.Empty<string>());
        Assert.Equal(expected, DeployAccountNeed.StateFrom(said));
    }
}
