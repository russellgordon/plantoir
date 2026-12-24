using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>shared-rules.json</c>, <c>keptByUndoOffTheWebsite</c> (#1068, rulings
/// 211.11 and 218.1). The build's half is shared Python (<c>scripts/test_how_i_teach.py</c>,
/// run here by <c>PythonToolchainTests</c>); the marker's way onto the trail is
/// <c>BuildMachineLinesTests</c>.
/// </summary>
public class KeptByUndoLeftOffReportTests
{
    private static JsonNode Rule => ContractLoader.LoadJson("shared-rules.json")["keptByUndoOffTheWebsite"]!;

    [Theory]
    [InlineData(1, "page", "folder")]
    [InlineData(3, "pages", "folders")]
    public void TheTrailLineIsTheContracts(int count, string pages, string folders)
    {
        string expected = Rule["trailLine"]!.GetValue<string>()
            .Replace("{count}", count.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("page(s)", pages, StringComparison.Ordinal)
            .Replace("folder(s)", folders, StringComparison.Ordinal);
        Assert.Equal(expected, new KeptByUndoLeftOffReport("ICS3U", 1, count).TrailSentence);
        Assert.Equal(Rule["marker"]!["prefix"]!.GetValue<string>(), KeptByUndoLeftOffReport.Marker);
    }

    [Theory]
    [InlineData("PLANTOIR_KEPT_BY_UNDO: {\"course\": \"ICS3U\", \"sec")]
    [InlineData("PLANTOIR_KEPT_BY_UNDO: {\"course\": \"ICS3U\", \"section\": 1, \"count\": 0}")]
    [InlineData("the build went on")]
    public void ALineCutShortOrCountingNothingReportsNothing(string line) =>
        Assert.Null(KeptByUndoLeftOffReport.Parse(line));

    /// <summary>The names Undo really gives a kept file are ones the build leaves out.</summary>
    [Theory]
    [InlineData("index.md", 1)]
    [InlineData("Unit 1, Day 3.md", 2)]
    [InlineData("Unit 1, Day 3.md", 12)]
    [InlineData("course_config.json", 1)]
    public void TheNamesUndoGivesAreOnesTheBuildLeavesOut(string place, int number)
    {
        string kept = UndoSwap.VisibleName(place, number, isAPage: true);
        bool leftOut = false;
        foreach (JsonNode? row in Rule["nameCases"]!.AsArray())
        {
            if (IsAFolder(row!) || row!["name"]!.GetValue<string>() != kept) continue;
            leftOut = row["keptOffTheWebsite"]!.GetValue<bool>();
        }
        Assert.True(leftOut, kept);
    }

    /// <summary>The names Undo really gives a kept folder are ones the build leaves out (ruling 218.1).</summary>
    [Theory]
    [InlineData("Unit 1", 1)]
    [InlineData("Unit 1", 2)]
    [InlineData("Unit 1", 12)]
    [InlineData("Version 1.5", 1)]
    public void TheNamesUndoGivesAFolderAreOnesTheBuildLeavesOut(string place, int number)
    {
        string kept = UndoSwap.VisibleName(place, number);
        bool leftOut = false;
        foreach (JsonNode? row in Rule["nameCases"]!.AsArray())
        {
            if (!IsAFolder(row!) || row!["name"]!.GetValue<string>() != kept) continue;
            leftOut = row["keptOffTheWebsite"]!.GetValue<bool>();
        }
        Assert.True(leftOut, kept);
    }

    /// <summary>The app's own two name questions, over every name in the contract.</summary>
    [Fact]
    public void TheAppsNameQuestionsAnswerAsTheContractSays()
    {
        JsonArray rows = Rule["nameCases"]!.AsArray();
        Assert.True(rows.Count > 20);
        foreach (JsonNode? row in rows)
        {
            string name = row!["name"]!.GetValue<string>();
            bool answer = IsAFolder(row) ? KeptByUndoName.IsAFolderKeptByUndo(name) : KeptByUndoName.IsAFileKeptByUndo(name);
            Assert.True(answer == row["keptOffTheWebsite"]!.GetValue<bool>(), name);
        }
    }

    private static bool IsAFolder(JsonNode row) => row["isAFolder"]?.GetValue<bool>() ?? false;
}
