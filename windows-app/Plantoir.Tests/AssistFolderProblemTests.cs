using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// How a folder problem reaches somebody talking to the ASSISTANT, which has
/// no dialog to raise and no window to raise it in.
///
/// <para>The teacher asked for something, so the answer to what they asked
/// comes first and the finding follows it. The sentence is the payload's own,
/// exactly as in the app's dialog — the whole point of the wording travelling
/// in the line is that the same problem cannot be worded three different
/// ways.</para>
/// </summary>
public class AssistFolderProblemTests
{
    private static SiteHealthFinding Finding(string name = "mediaFolderMissing") =>
        new(name, "The Media folder for ICS3U is not there.",
            "Images and files you have added to pages live in a folder called Media.",
            true, "ICS3U", 1);

    [Fact]
    public void AHealthyCourseAddsNothingToTheAnswer()
    {
        const string message = "Published ICS3U Section 1.";
        Assert.Equal(message, SiteHealthFinding.Appending(message, null));
        Assert.Equal(message, SiteHealthFinding.Appending(message, System.Array.Empty<SiteHealthFinding>()));
    }

    [Fact]
    public void TheAnswerComesFirstAndTheFindingFollowsIt()
    {
        string said = SiteHealthFinding.Appending("Published ICS3U Section 1.", new[] { Finding() });

        Assert.StartsWith("Published ICS3U Section 1.", said);
        Assert.Contains("The Media folder for ICS3U is not there.", said);
        Assert.Contains("Images and files you have added to pages live in a folder called Media.", said);
    }

    [Fact]
    public void NoMachineryReachesTheTeacher()
    {
        // The line the build printed is a JSON payload, and an assistant's
        // answer is read by a teacher (CLAUDE.md rule 1).
        string said = SiteHealthFinding.Appending("Published ICS3U Section 1.",
            new[] { Finding(), Finding("sectionIndexMissing") });

        Assert.DoesNotContain(SiteHealthFinding.Marker, said);
        Assert.DoesNotContain("mediaFolderMissing", said);
        Assert.DoesNotContain("fixable", said);
    }

    /// <summary>
    /// Ruling 340, 4a: a circuit's faults are a line each, under the sentence
    /// (<c>siteHealth.detailUnderItsSentence</c>). Any other check keeps its one paragraph.
    /// Ruling 349.4: what students see is said only when a circuit cannot be shown.
    /// </summary>
    [Fact]
    public void ACircuitsFaultsAreALineEach()
    {
        var health = ContractLoader.LoadJson("shared-rules.json")["siteHealth"]!;
        var named = new List<string>();
        foreach (var check in health["detailUnderItsSentence"]!["checks"]!.AsArray()) named.Add(check!.ToString());
        Assert.Equal(named, SiteHealthFinding.ChecksWithTheDetailUnderTheSentence);
        var circuits = health["checks"]!.AsArray().Single(check => check!["name"]!.ToString() == "circuitsNotReady")!;
        var circuitStillShows = new List<string>();
        foreach (var reason in circuits["circuitStillShows"]!.AsArray()) circuitStillShows.Add(reason!.ToString());
        foreach (var one in circuits["cases"]!.AsArray())
        {
            string sentence = one!["sentence"]!.ToString(), detail = one["detail"]!.ToString();
            bool aCircuitCannotBeShown = false;
            foreach (var circuit in one["circuits"]!.AsArray())
                if (!circuitStillShows.Contains(circuit!["reason"]!.ToString())) aCircuitCannotBeShown = true;
            Assert.Equal(aCircuitCannotBeShown, detail.StartsWith("Until a circuit can be shown, students see its block’s lines as you wrote them.\n\n", StringComparison.Ordinal));
            var found = new SiteHealthFinding("circuitsNotReady", sentence, detail, false, "SNC2D", 2);
            Assert.Equal($"Done.\n\n{sentence}\n\n{detail}", SiteHealthFinding.Appending("Done.", new[] { found }));
        }
        var other = Finding() with { Sentence = "One.", Detail = "Two." };
        Assert.Equal("Done.\n\nOne. Two.", SiteHealthFinding.Appending("Done.", new[] { other }));
    }

    [Fact]
    public void EachFindingGetsItsOwnParagraph()
    {
        var second = Finding("sectionIndexMissing") with
        {
            Sentence = "ICS3U Section 1 has no front page.",
            Detail = "Every section has a page called index.md.",
        };
        string said = SiteHealthFinding.Appending("Published.", new[] { Finding(), second });

        Assert.Equal(3, said.Split("\n\n").Length);
    }
}
