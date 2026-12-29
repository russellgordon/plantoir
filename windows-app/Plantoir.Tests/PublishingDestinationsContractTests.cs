using System.Text;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// <c>contracts/app-rules.json</c> → <c>publishingDestinations</c> (#739, the
/// mac's #668): where a NEW course deploys, the picker's order, the sentences a
/// teacher reads while choosing and when each shows, and the Account ID — the
/// new-course dialog lets a missing one wait, the first deploy refuses it, says
/// so on the trail by kind, and offers Open Settings…. Every list is read from
/// the contract, never retyped: the mac's <c>PublishingDestinationsTests</c>
/// runs the same cases.
/// </summary>
public class PublishingDestinationsContractTests
{
    private static JsonNode Block => ContractLoader.LoadJson("app-rules.json")["publishingDestinations"]!;

    private static List<string> Strings(JsonNode? array) =>
        array?.AsArray().Select(item => item!.ToString()).ToList() ?? new List<string>();

    private static CourseConfiguration FromJson(string json) =>
        CourseConfiguration.FromBytes(Encoding.UTF8.GetBytes(json));

    // ---- The default, the fallback, and the order ---------------------------

    [Fact]
    public void ANewCourseStartsOnTheContractsDefault()
    {
        Assert.Equal(Block["newCourseDefault"]!.ToString(), PublishingDestinations.NewCourseDefault);
    }

    /// <summary>
    /// The fallback is READ, not just declared: a file naming no destination
    /// deploys to <c>whenTheKeyIsAbsent</c>, and that is NOT the new-course
    /// default (<c>whyTheyDiffer</c>) — the test fails if either side drifts
    /// onto the other.
    /// </summary>
    [Fact]
    public void AnAbsentKeyStillDeploysWhereTheContractSays()
    {
        string absent = Block["whenTheKeyIsAbsent"]!.ToString();
        Assert.Equal(absent, PublishingDestinations.WhenTheKeyIsAbsent);
        Assert.Equal(absent, FromJson("""{"course_code":"ICS3U"}""").DeployTarget);
        Assert.Equal(absent, FromJson("""{"course_code":"ICS3U","deploy_target":""}""").DeployTarget);
        Assert.NotEqual(PublishingDestinations.NewCourseDefault, absent);
    }

    [Fact]
    public void ThePickerOffersTheDestinationsInTheContractsOrder()
    {
        Assert.Equal(Strings(Block["pickerOrder"]), PublishingDestinations.PickerOrder);
        // The additional list is drawn from the same order, less the primary.
        var order = Strings(Block["pickerOrder"]);
        foreach (string primary in order)
            Assert.Equal(order.Where(type => type != primary).ToList(),
                         CourseConfiguration.AvailableAdditionalDeployTargetTypes(primary));
    }

    [Fact]
    public void TheSentencesAreTheContracts()
    {
        var sentences = Block["sentences"]!;
        Assert.Equal(sentences["cloudflareCaption"]!.ToString(), PublishingDestinations.CloudflareCaption);
        Assert.Equal(sentences["netlifyNote"]!.ToString(), PublishingDestinations.NetlifyNote);
        Assert.Equal(sentences["netlifyScheduleNote"]!.ToString(), PublishingDestinations.NetlifyScheduleNote);
        Assert.Equal(sentences["wizardCaption"]!.ToString(), PublishingDestinations.WizardCaption);
        // The 25 MB sentence under Cloudflare Pages became the contract's on
        // 2026-11-12 (mac #775, Windows #787): the words Windows already showed.
        Assert.Equal(sentences["cloudflareSizeNote"]!.ToString(), PublishingDestinations.CloudflareSizeNote);
        Assert.Equal(sentences["githubPagesCaption"]!.ToString(), PublishingDestinations.GitHubPagesCaption);
        // Six since #669; a seventh added on the mac must be wired here, not ignored.
        Assert.Equal(6, sentences.AsObject().Count);
    }

    // ---- netlifyNoteCases -------------------------------------------------

    [Fact]
    public void TheNotesShowWhereTheContractSays()
    {
        var cases = Block["netlifyNoteCases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            string name = c!["name"]!.ToString();
            string primary = c["primary"]!.ToString();
            var additional = Strings(c["additional"]);
            Assert.True(c["expectNetlifyNote"]!.GetValue<bool>() == PublishingDestinations.ShowsNetlifyNote(primary, additional),
                        $"{name}: the Netlify note");
            Assert.True(c["expectCloudflareCaption"]!.GetValue<bool>() == PublishingDestinations.ShowsCloudflareCaption(primary, additional),
                        $"{name}: the Cloudflare caption");
            // A case that does not say expects none (#669).
            Assert.True((c["expectGitHubPagesCaption"]?.GetValue<bool>() ?? false) == PublishingDestinations.ShowsGitHubPagesCaption(primary, additional),
                        $"{name}: the GitHub Pages caption");
        }
    }

    /// <summary>
    /// Schedule a deploy says <c>netlifyScheduleNote</c> when the SAVED settings
    /// deploy to Netlify, read through the same rule as the note: each
    /// <c>netlifyNoteCases</c> case written as a saved file, an empty primary
    /// as a file with no key at all.
    /// </summary>
    [Fact]
    public void ScheduleADeployCarriesTheNoteWhenTheSavedSettingsDeployToNetlify()
    {
        foreach (var c in Block["netlifyNoteCases"]!.AsArray())
        {
            string name = c!["name"]!.ToString();
            string primary = c["primary"]!.ToString();
            var file = new JsonObject { ["course_code"] = "ICS3U" };
            if (primary.Length > 0) file["deploy_target"] = primary;
            var additional = new JsonArray();
            foreach (string type in Strings(c["additional"]))
                additional.Add(new JsonObject { ["type"] = type });
            if (additional.Count > 0) file["additional_deploy_targets"] = additional;

            string? note = PublishingDestinations.ScheduleNote(FromJson(file.ToJsonString()));
            string? expected = c["expectNetlifyNote"]!.GetValue<bool>()
                ? Block["sentences"]!["netlifyScheduleNote"]!.ToString()
                : null;
            Assert.True(expected == note, $"{name}: expected {expected ?? "no note"}, got {note ?? "no note"}");
        }
    }

    // ---- The Account ID on the trail (#739) ---------------------------------

    private static List<CourseConfiguration.DeployDestination> To(params string[] types) =>
        types.Select(type => new CourseConfiguration.DeployDestination(type, "")).ToList();

    /// <summary>By kind, never the ID; nothing for a course that does not deploy to Cloudflare or whose ID can be one.</summary>
    [Fact]
    public void TheAccountIdsRefusalIsOnTheTrailByKind()
    {
        string? missing = PublishingDestinations.AccountIdRefusalTrailLine(To("cloudflare_pages"), "");
        string? wrong = PublishingDestinations.AccountIdRefusalTrailLine(To("netlify", "cloudflare_pages"), "abc");
        Assert.NotNull(missing);
        Assert.NotNull(wrong);
        Assert.NotEqual(missing, wrong);
        Assert.DoesNotContain("abc", wrong);
        Assert.Null(PublishingDestinations.AccountIdRefusalTrailLine(To("netlify"), ""));
        Assert.Null(PublishingDestinations.AccountIdRefusalTrailLine(To("cloudflare_pages"), "0123456789abcdef0123456789abcdef"));
    }

    /// <summary>The event the line is written under is the contract's, word for word.</summary>
    [Fact]
    public void TheRefusalsLineIsWrittenUnderTheContractsEvent()
    {
        var events = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Select(entry => entry!["event"]!.ToString());
        string key = ActivityTrail.KeyFor(ActivityTrail.Event.DeployRefusedForTheCloudflareAccountId);
        Assert.Contains(key, events);
        var entry = ContractLoader.LoadJson("shared-rules.json")["activityTrail"]!["mustRecord"]!.AsArray()
            .Single(item => item!["event"]!.ToString() == key)!;
        // The example line is "<course>/<section> · " plus a case's line.
        string example = entry["line"]!.ToString();
        var lines = new[] { "", "abc" }.Select(id => PublishingDestinations.AccountIdRefusalTrailLine(To("cloudflare_pages"), id));
        Assert.Contains(lines, l => example.EndsWith(" · " + l, StringComparison.Ordinal));
    }
}
