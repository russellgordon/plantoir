using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Catalogs;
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

    /// <summary>
    /// Which courses have the box in Course Settings, and what it is called (rulings 233.6, 237.6 and 239.9,
    /// #1185): every case of the contract.
    /// </summary>
    [Fact]
    public void WhichCoursesHaveTheBoxIsTheContracts()
    {
        var catalog = CourseNameCatalog.Shared;
        var names = Rule["shownWhen"]!["names"]!;
        var cases = Rule["shownWhen"]!["cases"]!.AsArray();
        Assert.Equal(20, cases.Count);
        foreach (var one in cases)
        {
            var config = Holding(one!["config"]!);
            bool hasTheBox = (bool)one["expect"]!;
            Assert.True(hasTheBox == config.HasAShortLabelBox(catalog), one["name"]!.ToString());
            if (hasTheBox)
                Assert.Equal(names[one["called"]!.ToString()]!.ToString(), ClubShortLabel.BoxName(config.IsAClub(catalog)));
        }
    }

    /// <summary>
    /// What the website shows beside the emoji (ruling 237.4, #1185), which the small preview in Course
    /// Settings says too: every case.
    /// </summary>
    [Fact]
    public void WhatThePreviewShowsBesideTheEmojiIsTheContracts()
    {
        var cases = Rule["onTheWebsite"]!["cases"]!.AsArray();
        Assert.Equal(17, cases.Count);
        foreach (var one in cases)
        {
            string shown = SectionPreviewLook.For(Holding(one!["config"]!), 1, Array.Empty<ColourScheme>()).SiteTitle;
            Assert.True($"📚 {one["expect"]} S1" == shown, $"{one["name"]}: \"{shown}\"");
        }
    }

    private static CourseConfiguration Holding(JsonNode settings) =>
        CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes(settings.ToJsonString()));

    /// <summary>
    /// The New Course window asks the same question of what is chosen there, when the code changes and
    /// when "This is a club" does; Course Settings keeps the box it has drawn while its page is open.
    /// </summary>
    [Fact]
    public void BothWindowsAskTheOneRule()
    {
        var catalog = CourseNameCatalog.Shared;
        Assert.True(ClubShortLabel.HasABox("CHS", isRecordedAsAClub: true, savedLabel: "", catalog));
        Assert.False(ClubShortLabel.HasABox("CHS", isRecordedAsAClub: false, savedLabel: "", catalog));
        Assert.True(ClubShortLabel.HasABox("CODING", isRecordedAsAClub: false, savedLabel: "", catalog));

        string Source(string file) => File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir", "Views", file)).Replace("\r\n", "\n");
        string window = Source("NewCourseDialog.cs");
        Assert.Contains("ClubShortLabel.HasABox(code, IsClub, savedLabel: \"\", _nameCatalog)", window);
        string box = window[window.IndexOf("private void OnClubBoxChanged()", StringComparison.Ordinal)..];
        Assert.Contains("RefreshClubRow();", box[..box.IndexOf("\n    }\n", StringComparison.Ordinal)]);
        string settings = Source("CourseSettingsView.xaml.cs");
        Assert.Contains("_showsTheShortLabel = _showsTheShortLabel || Config.HasAShortLabelBox(CourseNameCatalogs.Shared);\n        if (_showsTheShortLabel)", settings);
        Assert.Contains("LabeledRow(ClubShortLabel.BoxName(Config.IsAClub(CourseNameCatalogs.Shared)), shortBox)", settings);
    }

    /// <summary>
    /// A club's code with a grade in it: made with "This is a club" off, its website shows the code whatever
    /// is typed, so neither window has the box (ruling 239.9).
    /// </summary>
    [Fact]
    public void ACodeWithAGradeInItHasTheBoxOnlyAsAClub()
    {
        var catalog = CourseNameCatalog.Shared;
        Assert.True(ClubShortLabel.HasABox("ROBOT12", isRecordedAsAClub: true, savedLabel: "", catalog));
        Assert.False(ClubShortLabel.HasABox("ROBOT12", isRecordedAsAClub: false, savedLabel: "", catalog));
        Assert.False(ClubShortLabel.HasABox("ROBOT12", isRecordedAsAClub: false, savedLabel: "Robotics", catalog));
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
