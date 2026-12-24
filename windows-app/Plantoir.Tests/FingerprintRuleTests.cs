using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #358 (mac #330) and #1068: the '— Edited' fingerprint's rules 2 and 3,
/// against <c>app-rules.json → publishedFreshness</c>: <c>fingerprintRules</c>,
/// <c>filesCountedUnderRule2.cases</c>, <c>filesCountedUnderRule3.cases</c>
/// and <c>stampRuleCases.cases</c>.
/// </summary>
public class FingerprintRuleTests
{
    private static JsonNode Freshness => ContractLoader.LoadJson("app-rules.json")["publishedFreshness"]!;

    [Fact]
    public void TheRulesAreTheContracts()
    {
        var rules = Freshness["fingerprintRules"]!;
        Assert.Equal(rules["current"]!.GetValue<int>(), SectionPublishState.CurrentRule);
        Assert.Equal(rules["absentMeans"]!.GetValue<int>(), SectionPublishState.RuleWhenAbsent);
        Assert.Equal("edited", rules["unknownMeans"]!.ToString());
        Assert.Equal("fingerprintRule", rules["stampField"]!.ToString());
        Assert.Equal(rules["rules"]!.AsObject().Count, SectionPublishState.KnownRules.Count);
    }

    /// <summary>
    /// Each list of files, asked of the filter and of the walk over a folder on
    /// disk: a file that counts moves the fingerprint when it is rewritten, and
    /// one that does not leaves it.
    /// </summary>
    [Theory]
    [InlineData("filesCountedUnderRule2", 2)]
    [InlineData("filesCountedUnderRule3", 3)]
    public void EveryFileCaseCountsAsTheContractSays(string list, int rule)
    {
        var block = Freshness[list]!;
        int section = block["sectionNumber"]!.GetValue<int>();
        foreach (var c in block["cases"]!.AsArray())
        {
            string path = c!["path"]!.ToString();
            bool counts = c["counts"]!.GetValue<bool>();
            Assert.True(SectionPublishState.CountsTowardFingerprint(path, section, rule) == counts, path);

            string course = Directory.CreateTempSubdirectory("fingerprint-rule-").FullName;
            try
            {
                Write(course, "Unit 1/Lesson.md", "# lesson");
                Write(course, path, "first");
                string before = SectionPublishState.Fingerprint(course, section, rule: rule);
                Write(course, path, "second, and longer");
                Assert.True((SectionPublishState.Fingerprint(course, section, rule: rule) != before) == counts, path);
            }
            finally { try { Directory.Delete(course, recursive: true); } catch { } }
        }
    }

    [Fact]
    public void AnOlderRulesCasesHoldUnderRule3()
    {
        foreach (string list in new[] { "filesCounted", "filesCountedUnderRule2" })
        {
            foreach (var c in Freshness[list]!["cases"]!.AsArray())
                Assert.True(SectionPublishState.CountsTowardFingerprint(c!["path"]!.ToString(), 1, rule: 3) ==
                            c["counts"]!.GetValue<bool>(), c["path"]!.ToString());
        }
    }

    [Fact]
    public void EveryStampRuleCaseIsEditedOrNotAsTheContractSays()
    {
        foreach (var c in Freshness["stampRuleCases"]!["cases"]!.AsArray())
        {
            string name = c!["name"]!.ToString();
            string course = Directory.CreateTempSubdirectory("fingerprint-rule-").FullName;
            try
            {
                Write(course, "Unit 1/Lesson.md", "# lesson");
                if (c["withoutTheHowITeachPage"]?.GetValue<bool>() != true) Write(course, "How I Teach.md", "# how I teach");
                if (c["withoutAnythingKeptByUndo"]?.GetValue<bool>() != true)
                {
                    Write(course, "Unit 1/Lesson (kept by Undo).md", "# kept");
                    Write(course, "Unit 1 (kept by Undo)/Lesson.md", "# in a kept folder");
                }

                if (c["sameUnderRules"] is JsonArray same)
                {
                    Assert.True(SectionPublishState.Fingerprint(course, 1, rule: same[0]!.GetValue<int>()) ==
                                SectionPublishState.Fingerprint(course, 1, rule: same[1]!.GetValue<int>()), name);
                    continue;
                }

                int? stampRule = c["stampRule"] is JsonValue v ? v.GetValue<int>() : null;
                // An unknown rule is given the CURRENT rule's fingerprint, so only the refusal makes it edited.
                int computedUnder = stampRule ?? SectionPublishState.RuleWhenAbsent;
                if (!SectionPublishState.KnownRules.Contains(computedUnder)) computedUnder = SectionPublishState.CurrentRule;
                string fingerprint = SectionPublishState.Fingerprint(course, 1, rule: computedUnder);
                Assert.True(SectionPublishState.RecordPublish(course, 1, fingerprint, new[] { "netlify" }), name);
                // Write the stamp's rule exactly as the case says: absent, known or unknown.
                string stampPath = SectionPublishState.StampPath(course, 1);
                var stamp = JsonNode.Parse(File.ReadAllText(stampPath))!.AsObject();
                stamp.Remove("fingerprintRule");
                if (stampRule is not null) stamp["fingerprintRule"] = stampRule.Value;
                File.WriteAllText(stampPath, stamp.ToJsonString());

                MakeTheChange(course, c["change"]!.ToString());
                Assert.True(SectionPublishState.HasUnpublishedEdits(course, 1) == c["expectEdited"]!.GetValue<bool>(), name);
            }
            finally { try { Directory.Delete(course, recursive: true); } catch { } }
        }
    }

    /// <summary>One <c>change</c> of <c>stampRuleCases</c>.</summary>
    private static void MakeTheChange(string course, string change)
    {
        const string rewritten = "# rewritten with different bytes, and longer";
        switch (change)
        {
            case "nothing": break;
            case "howITeachPage": Write(course, "How I Teach.md", rewritten); break;
            case "lesson": Write(course, "Unit 1/Lesson.md", rewritten); break;
            case "keptPage": Write(course, "Unit 1/Lesson (kept by Undo).md", rewritten); break;
            case "pageInAKeptFolder": Write(course, "Unit 1 (kept by Undo)/Lesson.md", rewritten); break;
            case "keptPageDeleted": File.Delete(Path.Combine(course, "Unit 1", "Lesson (kept by Undo).md")); break;
            case "keptFolderDeleted": Directory.Delete(Path.Combine(course, "Unit 1 (kept by Undo)"), recursive: true); break;
            default: Assert.Fail("a change this test does not know: " + change); break;
        }
    }

    private static void Write(string course, string relativePath, string text)
    {
        string path = Path.Combine(course, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void ANewStampRecordsTheCurrentRule()
    {
        string course = Directory.CreateTempSubdirectory("fingerprint-rule-").FullName;
        try
        {
            SectionPublishState.RecordPublish(course, 1, "abc", new[] { "netlify" });
            Assert.Equal(SectionPublishState.CurrentRule, SectionPublishState.ReadStamp(course, 1)!.FingerprintRule);
        }
        finally { try { Directory.Delete(course, recursive: true); } catch { } }
    }
}

/// <summary>
/// #357 (mac #343): a re-date's reply counts what was WRITTEN, and says one of
/// three sentences (class-planning.json → reDatingASection.reportedCounts).
/// </summary>
public class ReDateReplyTests
{
    [Fact]
    public void TheThreeSentencesAreTheContracts()
    {
        var wording = ContractLoader.LoadJson("assist-wording.json")["wording"]!;
        Assert.Equal(wording["reDated"]!.ToString(), Plantoir.Core.Assist.AssistWording.ReDated(12, 5));
        Assert.Equal(wording["reDatedOnlyPagesTheyUse"]!.ToString(), Plantoir.Core.Assist.AssistWording.ReDatedOnlyPagesTheyUse(3));
        Assert.Equal(wording["everyPageIsAlreadyOnItsDay"]!.ToString(), Plantoir.Core.Assist.AssistWording.EveryPageIsAlreadyOnItsDay("ICS3U", "1"));
    }

    [Fact]
    public void EachCaseSaysTheSentenceItsCountsCallFor()
    {
        var cases = ContractLoader.LoadJson("class-planning.json")["reDatingASection"]!["reportedCounts"]!["cases"]!.AsArray();
        foreach (var c in cases)
        {
            var expect = c!["expect"]!;
            int classes = expect["classesReDated"]!.GetValue<int>(), pages = expect["pagesTheyUseReDated"]!.GetValue<int>();
            string key = expect["sentence"]!.ToString();
            string said = Plantoir.Core.Assist.AssistWording.ReDatedSummary("ICS3U", "1", classes, pages);
            string want = key switch
            {
                "reDated" => Plantoir.Core.Assist.AssistWording.ReDated(classes, pages),
                "reDatedOnlyPagesTheyUse" => Plantoir.Core.Assist.AssistWording.ReDatedOnlyPagesTheyUse(pages),
                _ => Plantoir.Core.Assist.AssistWording.EveryPageIsAlreadyOnItsDay("ICS3U", "1"),
            };
            Assert.True(want == said, c["name"]!.ToString());
            Assert.DoesNotContain("-", said.Replace("Re-dated", "").Replace("re-dated", ""));
        }
    }
}
