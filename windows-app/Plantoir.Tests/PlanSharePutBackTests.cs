using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #992, #1087 and #1153 on Windows (#824): the rules of a share of unit plans
/// that is stopped, against <c>shared-rules.json</c> →
/// <c>unitPlanning.share</c> and <c>app-rules.json</c> → <c>deployArguments</c>.
/// </summary>
public sealed class PlanSharePutBackTests
{
    private static JsonNode Share => ContractLoader.LoadJson("shared-rules.json")["unitPlanning"]!["share"]!;
    private static JsonNode PutsBack => Share["stopPutsBack"]!;
    private static JsonNode DeployArguments => ContractLoader.LoadJson("app-rules.json")["deployArguments"]!;

    private static T Named<T>(string name) where T : struct, Enum => Enum.Parse<T>(char.ToUpperInvariant(name[0]) + name[1..]);

    private static string[] Words(JsonNode node) => node.AsArray().Select(word => word!.ToString()).ToArray();

    [Fact]
    public void EveryCaseOfACancelledStopSharingOrChangePassword()
    {
        JsonArray cases = PutsBack["otherPlanWork"]!["cases"]!.AsArray();
        Assert.Equal(5, cases.Count);
        foreach (JsonNode? row in cases)
        {
            var progress = new PlanShareProgress(Named<PlanShareChoice>(row!["choice"]!.ToString()), () => null);
            foreach (string step in Words(row["steps"]!)) Assert.True(progress.Note($"PLANTOIR_PLAN_STEP: SNC2D {step}"));
            Assert.True(row["cancelIsGrey"]!.GetValue<bool>() == progress.CancelIsGrey, row.ToJsonString());
            Assert.True(Named<PlanShareAfterCancel>(row["afterCancel"]!.ToString()) == progress.AfterCancel, row.ToJsonString());
        }
    }

    [Fact]
    public void TheRecordGreysCancelBeforeTheLineIsRead()
    {
        var stop = new PlanShareProgress(PlanShareChoice.Stop, () => PlanSharePhase.Stopping);
        Assert.False(stop.CancelIsGrey, "a record before handedOver may be an earlier run's");
        stop.Note("PLANTOIR_PLAN_STEP: SNC2D handedOver");
        Assert.True(stop.CancelIsGrey);

        var share = new PlanShareProgress(PlanShareChoice.ShareOpen, () => PlanSharePhase.Closing);
        Assert.False(share.CancelIsGrey, "a record before sending may be an earlier share's");
        share.Note("PLANTOIR_PLAN_STEP: SNC2D sending");
        Assert.True(share.CancelIsGrey);
    }

    /// <summary>The launcher replaces and deletes the record while Plantoir reads it: a reader never stands in its way.</summary>
    [Fact]
    public void ARecordBeingReadCanStillBeReplacedAndDeleted()
    {
        string course = Directory.CreateTempSubdirectory("plantoir-824-read").FullName;
        try
        {
            string record = PlanShareBefore.PathFor(course, 2026);
            Directory.CreateDirectory(Path.GetDirectoryName(record)!);
            File.WriteAllText(record, "{\"phase\": \"asking\"}");
            // As share_plan.py holds it for an instant: open to write, shared with everyone.
            using (var writer = new FileStream(record, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
            {
                Assert.Equal(PlanSharePhase.Asking, PlanShareBefore.Read(course, 2026)?.Phase);
                Assert.NotNull(PlanSharing.ReadSharingBytes(record));
            }
        }
        finally
        {
            Directory.Delete(course, recursive: true);
        }
    }

    [Fact]
    public void TooLateIsNotForgottenWhenTheRecordCannotBeRead()
    {
        PlanSharePhase? phase = PlanSharePhase.Closing;
        var share = new PlanShareProgress(PlanShareChoice.ShareOpen, () => phase);
        share.Note("PLANTOIR_PLAN_STEP: SNC2D sending");
        Assert.True(share.CancelIsGrey);
        phase = null;
        Assert.True(share.CancelIsGrey);
    }

    [Fact]
    public void APuttingBackGreysCancelAndSaysWhenItFinishesTheWorkInstead()
    {
        PlanSharePhase? phase = PlanSharePhase.Sending;
        var share = new PlanShareProgress(PlanShareChoice.ShareOpen, () => phase);
        Assert.Equal(PlanShareAfterCancel.PutBack, share.AfterCancel);
        share.IsPuttingBack = true;
        Assert.True(share.CancelIsGrey);
        Assert.False(share.IsPastTakingBack);
        phase = PlanSharePhase.Closing;
        Assert.True(share.IsPastTakingBack);
    }

    [Fact]
    public void AShareThatPutsItselfBackGreysCancelUntilItSends()
    {
        var share = new PlanShareProgress(PlanShareChoice.ShareAgain, () => null);
        share.Note("PLANTOIR_PLAN_STEP: AP+CALC puttingBack");
        share.Note("PLANTOIR_PLAN_STEP: AP+CALC newVersionWasLive");
        Assert.True(share.CancelIsGrey);
        share.Note("PLANTOIR_PLAN_STEP: AP+CALC sending");
        Assert.False(share.CancelIsGrey);
        Assert.False(share.Note("Sharing SNC2D's unit plans"));
    }

    [Fact]
    public void TheStepsAreTheContracts()
    {
        var steps = PutsBack["steps"]!.AsObject().Select(entry => entry.Key).Where(key => key != "marker").ToList();
        foreach (string step in steps)
        {
            var progress = new PlanShareProgress(PlanShareChoice.ShareOpen, () => null);
            progress.Note($"PLANTOIR_PLAN_STEP: SNC2D {step}");
            Assert.Equal(new[] { Named<PlanShareStep>(step) }, progress.Steps);
        }
        Assert.Equal(Enum.GetNames<PlanShareStep>().Length, steps.Count);
    }

    [Fact]
    public void ALaterTryRunsOnlyForWhatIsDue()
    {
        foreach (JsonNode? row in PutsBack["laterTries"]!["cases"]!.AsArray())
        {
            string text = new JsonObject { ["phase"] = row!["phase"]!.ToString(), ["lookOnceMore"] = row["lookOnceMore"]!.GetValue<bool>() }.ToJsonString();
            PlanShareBefore before = PlanShareBefore.From(text)!;
            Assert.True(row["atTheOpening"]!.GetValue<bool>() == before.IsDue(atTheOpening: true), row.ToJsonString());
            Assert.True(row["later"]!.GetValue<bool>() == before.IsDue(atTheOpening: false), row.ToJsonString());
        }
        Assert.False(PlanShareBefore.From("{\"phase\": \"stopping\"}")!.IsDue(atTheOpening: true));
    }

    /// <summary>A reference course is never shared, so nothing of one is due, whatever a record in it says (#1181; the mac's testNoYearOfAReferenceCourseIsDue).</summary>
    [Fact]
    public void NoYearOfAReferenceCourseIsDue()
    {
        JsonArray cases = PutsBack["laterTries"]!["referenceCourses"]!["cases"]!.AsArray();
        Assert.Equal(6, cases.Count);
        string folder = Directory.CreateTempSubdirectory("plantoir-1181").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, PlanSharing.MarkerFolderName));
            foreach (JsonNode? row in cases)
            {
                string settings = new JsonObject { ["kept_for_reference"] = row!["keptForReference"]!.GetValue<bool>() }.ToJsonString();
                var course = new Course("SNC2D", folder, CourseConfiguration.FromBytes(System.Text.Encoding.UTF8.GetBytes(settings)));
                File.WriteAllText(PlanShareBefore.PathFor(folder, 2026), new JsonObject
                {
                    ["phase"] = row["phase"]!.ToString(), ["lookOnceMore"] = row["lookOnceMore"]!.GetValue<bool>(),
                }.ToJsonString());
                int[] expected = row["due"]!.GetValue<bool>() ? new[] { 2026 } : Array.Empty<int>();
                IReadOnlyList<int> due = Plantoir.Core.Scripting.PlanShareLaterTries.YearsDue(course, row["isTheOpening"]!.GetValue<bool>());
                Assert.True(expected.SequenceEqual(due), row.ToJsonString());
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The record and one waiting are not in a reference copy, for any year; a name of another shape is left alone (#1181; the mac's testAReferenceCopyHasNoShareWaiting).</summary>
    [Fact]
    public void AReferenceCopyHasNoShareWaiting()
    {
        JsonNode rule = PutsBack["beforeFile"]!["inAReferenceCopy"]!;
        string[] found = Words(rule["found"]!);
        Assert.Equal(5, found.Length);
        string course = Directory.CreateTempSubdirectory("plantoir-1181").FullName;
        try
        {
            string sites = Directory.CreateDirectory(Path.Combine(course, PlanSharing.MarkerFolderName)).FullName;
            foreach (string name in found) File.WriteAllText(Path.Combine(sites, name), "{\"phase\": \"sending\"}");
            PlanSharing.ReleasePlanMarkers(course, "2025-09-01_080000");
            string[] left = Directory.GetFiles(sites).Select(file => Path.GetFileName(file)).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            Assert.Equal(Words(rule["left"]!), left);
        }
        finally
        {
            Directory.Delete(course, recursive: true);
        }
    }

    [Fact]
    public void ARecordIsReadByItsYearAndAKeptOneIsNot()
    {
        string course = Directory.CreateTempSubdirectory("plantoir-824").FullName;
        try
        {
            string sites = Path.Combine(course, PlanSharing.MarkerFolderName);
            Assert.Empty(PlanShareBefore.All(course));
            Directory.CreateDirectory(sites);
            File.WriteAllText(Path.Combine(sites, "plans-2026.before"), "{\"phase\": \"sending\", \"cancelled\": true, \"asked\": \"protected\"}");
            File.WriteAllText(Path.Combine(sites, "plans-2025.before-kept"), "{\"phase\": \"sending\"}");
            File.WriteAllText(Path.Combine(sites, "plans-2024.before"), "not a record");
            File.WriteAllText(Path.Combine(sites, "plans-2023.json"), "{}");
            var all = PlanShareBefore.All(course);
            Assert.Equal(new[] { 2026 }, all.Keys);
            Assert.Equal(new PlanShareBefore(PlanSharePhase.Sending, true, true, false), all[2026]);
        }
        finally
        {
            Directory.Delete(course, recursive: true);
        }
    }

    [Fact]
    public void TheBarSaysWhatTheMarkerAndTheRecordSay()
    {
        foreach (JsonNode? row in Share["barCases"]!["cases"]!.AsArray())
        {
            var marker = row!["marker"] as JsonObject;
            PlanSharePhase? before = row["before"] is { } name ? Named<PlanSharePhase>(name.ToString()) : null;
            Assert.True(Named<PlanShareBar>(row["bar"]!.ToString()) == PlanSharing.Bar(marker, before), row.ToJsonString());
            Assert.True(row["oldCopiesLine"]!.GetValue<bool>() == PlanSharing.ShowsOldCopies(marker, before), row.ToJsonString());
        }
    }

    [Fact]
    public void TheLauncherIsAskedAsTheContractSays()
    {
        foreach (JsonNode? row in DeployArguments["planShareCases"]!["cases"]!.AsArray())
        {
            var asked = PlanSharing.Arguments(row!["course"]!.ToString(), Named<PlanShareChoice>(row["choice"]!.ToString()),
                row["includeAnswerKeys"]!.GetValue<bool>(), row["year"]!.GetValue<int>(), row["account"]!.ToString());
            Assert.Equal(Words(row["expect"]!), asked);
        }
        foreach (JsonNode? row in DeployArguments["planPutBackCases"]!["cases"]!.AsArray())
        {
            var asked = PlanSharing.PutBackArguments(row!["course"]!.ToString(), row["year"]!.GetValue<int>(),
                row["cancelled"]!.GetValue<bool>(), row["waits"]!.GetValue<bool>(), row["account"]!.ToString());
            Assert.Equal(Words(row["expect"]!), asked);
        }
    }
}
