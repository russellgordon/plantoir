using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// The box for a club's short label takes no 13th character (Round 43 ruling
/// 74; <c>shared-rules.json</c> → <c>clubShortLabel</c>).
/// </summary>
public class ClubShortLabelTests
{
    private const string Family = "👨‍👩‍👧";   // one shown character, five code points
    private static readonly JsonNode Rule = ContractLoader.LoadJson("shared-rules.json")["clubShortLabel"]!;

    [Fact]
    public void EveryCaseOfTheContractHolds()
    {
        Assert.Equal((int)Rule["limit"]!, ClubShortLabel.Limit);
        var cases = Rule["cases"]!.AsArray();
        Assert.Equal(6, cases.Count);
        foreach (var one in cases)
        {
            string held = ClubShortLabel.Held(one!["typed"]!.ToString(), one["had"]!.ToString());
            Assert.True(one["holds"]!.ToString() == held, $"{one["name"]}: held \"{held}\"");
        }
    }

    /// <summary>Counted as the contract counts, not in UTF-16 units; one shown character is taken whole or not at all.</summary>
    [Theory]
    [InlineData("Robotics Cl", "Robotics Cl🤖", "Robotics Cl🤖")]
    [InlineData("Robotics Clu", "Robotics Clu🤖", "Robotics Clu")]
    [InlineData("🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖", "🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖", "🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖🤖")]
    [InlineData("Robotics", "Robotics" + Family, "Robotics")]
    [InlineData("Robotic", "Robotic" + Family, "Robotic" + Family)]
    [InlineData("Robotics Clu", "Robotics Clu\u0301", "Robotics Clu")]
    public void CharactersAreCountedAsTheContractCountsThem(string had, string typed, string holds) =>
        Assert.Equal(holds, ClubShortLabel.Held(typed, had));

    /// <summary>With the caret known, what is after it stays, though the paste ends in the same letters.</summary>
    [Fact]
    public void WhatFollowsTheCaretStays()
    {
        Assert.Equal("Robotics Clb", ClubShortLabel.Held("Robotics Club Clb", "b", "b"));
        Assert.Equal("Robotics and", ClubShortLabel.Held("Robotics and Coding", "Robotics Clu", ""));
    }

    /// <summary>A longer label from the file, part of it selected and typed over: nothing goes unless what is typed is taken (the Mac review's L2).</summary>
    [Fact]
    public void TypingOverPartOfALongerLabelLosesNothing()
    {
        Assert.Equal("robotics and Coding", ClubShortLabel.Held("robotics and Coding", "Robotics and Coding", "obotics and Coding"));
        Assert.Equal("Robotics and Coding", ClubShortLabel.Held("Aeobotics and Coding", "Robotics and Coding", "obotics and Coding"));
        Assert.Equal("Robotics and Coding", ClubShortLabel.Held("Aerobotics and Coding", "Robotics and Coding"));
    }

    /// <summary>Both windows' boxes are the one that follows the rule.</summary>
    [Fact]
    public void BothBoxesFollowTheRule()
    {
        string Source(string file) => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file));
        Assert.Contains("FormBuilders.ClubShortLabelBox(Config.CustomShortName, setting: () => Config.CustomShortName)", Source("CourseSettingsView.xaml.cs"));
        Assert.Contains("_shortBox = FormBuilders.ClubShortLabelBox(\"\");", Source("NewCourseDialog.cs"));
        Assert.DoesNotContain("MaxLength = 12", Source("CourseSettingsView.xaml.cs") + Source("NewCourseDialog.cs"));
    }
}
