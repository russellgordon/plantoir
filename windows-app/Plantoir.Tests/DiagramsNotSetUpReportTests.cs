using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c>, <c>mermaidDiagrams.marker</c> (#566, ruling
/// 232.1). The build's half is shared Python
/// (<c>scripts/test_mermaid_assets.py</c>, run here by
/// <c>PythonToolchainTests</c>); the marker's way onto the trail is
/// <c>BuildMachineLinesTests</c>.
/// </summary>
public class DiagramsNotSetUpReportTests
{
    private static JsonNode MarkerRule => ContractLoader.LoadJson("shared-rules.json")["mermaidDiagrams"]!["marker"]!;

    [Theory]
    [InlineData(0, "notCopied", "No space left on device")]
    [InlineData(1, "notServed", "changed shape")]
    [InlineData(2, "notChecked", "RuntimeError")]
    public void EachExampleIsWordedAsTheContractSays(int example, string what, string reason)
    {
        var trail = MarkerRule["trail"]!;
        var report = DiagramsNotSetUpReport.Parse(MarkerRule["examples"]![example]!.GetValue<string>());
        Assert.Equal(new DiagramsNotSetUpReport("ICS3U", 1, what, reason), report);

        string expected = trail["line"]!.GetValue<string>()
            .Replace("{course}/{section} · ", "", StringComparison.Ordinal)   // ActivityTrail puts the place in front
            .Replace("{whatWords}", trail["whatWords"]![what]!.GetValue<string>(), StringComparison.Ordinal)
            .Replace("{reason}", reason, StringComparison.Ordinal);
        Assert.Equal(expected, report!.TrailSentence);
    }

    [Fact]
    public void TheAppKnowsWhatTheContractNames()
    {
        Assert.Equal(MarkerRule["prefix"]!.GetValue<string>(), DiagramsNotSetUpReport.Marker);
        Assert.Equal(MarkerRule["trail"]!["event"]!.GetValue<string>(), ActivityTrail.KeyFor(ActivityTrail.Event.DiagramsCouldNotBeSetUp));
        foreach (var named in MarkerRule["what"]!.AsObject())
            Assert.Equal(MarkerRule["trail"]!["whatWords"]![named.Key]!.GetValue<string>(), DiagramsNotSetUpReport.WordsFor(named.Key));
    }

    [Theory]
    [InlineData("PLANTOIR_DIAGRAMS: {\"course\": \"ICS3U\", \"sec")]
    [InlineData("PLANTOIR_DIAGRAMS: {\"course\": \"ICS3U\", \"section\": 1, \"what\": \"somethingNewer\", \"reason\": \"x\"}")]
    [InlineData("PLANTOIR_DIAGRAMS: {\"course\": \"ICS3U\", \"section\": 1, \"what\": \"notCopied\"}")]
    [InlineData("the build went on")]
    public void ALineCutShortOrNamingNothingKnownReportsNothing(string line) =>
        Assert.Null(DiagramsNotSetUpReport.Parse(line));
}
