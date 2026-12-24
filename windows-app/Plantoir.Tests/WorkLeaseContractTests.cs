using System.Text.Json.Nodes;
using Plantoir.Core.Assist;

namespace Plantoir.Tests;

/// <summary>
/// #289: the lease rules of mac #156, run from the contract rather than
/// retyped. Three case lists, each through the pure seam in
/// <see cref="WorkLease"/>: who stands in whose way
/// (<c>shared-rules.json</c> → <c>workLeases.declining.cases</c>), who counts as
/// alive (<c>workLeases.liveness.cases</c>), and what a lease's body says
/// (<c>file-formats.json</c> → <c>workLease.bodyCases</c>).
/// </summary>
public class WorkLeaseContractTests
{
    private static bool AppliesHere(JsonNode c) =>
        c["appliesOn"] is not JsonArray platforms || platforms.Any(p => p!.ToString() == "windows");

    [Fact]
    public void EveryDecliningCaseIsDecidedAsTheContractSays()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["workLeases"]!["declining"]!["cases"]!.AsArray();
        // 32 since #413/#438: two copy cases are appliesOn ["windows"] (the mac
        // reads no copy lease and says so in onTheMac), and a third holds on
        // both. A case for another platform only is skipped by appliesOn, never
        // by name.
        Assert.True(cases.Count >= 32, $"only {cases.Count} declining cases were read");
        Assert.True(cases.Count(c => c!["appliesOn"] is JsonArray a && a.Any(p => p!.ToString() == "windows")) >= 2,
            "the windows-only copy cases are gone");

        var wrong = new List<string>();
        int ran = 0;
        foreach (var c in cases.Where(c => AppliesHere(c!)))
        {
            ran++;
            var asker = c!["asker"]!.ToString() switch
            {
                "aBuild" => WorkLease.Asker.ABuild,
                "aScheduledPublish" => WorkLease.Asker.AScheduledPublish,
                var other => throw new InvalidOperationException($"unknown asker {other}"),
            };
            int myPid = c["me"]!["pid"]!.GetValue<int>();
            var claim = c["me"]!["claim"] is JsonObject claimed
                ? new WorkLease.Claim(claimed["moment"]!.ToString(), claimed["pid"]!.GetValue<int>())
                : null;
            var others = c["others"]!.AsArray().Select(o => new WorkLease.Other(
                o!["course"]!.ToString(),
                o["kind"]!.ToString(),
                o["pid"]!.GetValue<int>(),
                o["moment"]?.ToString(),
                o["alive"]!.GetValue<bool>(),
                o["nameLine"]?.GetValue<bool>() ?? true)).ToList();

            string decided = WorkLease.FirstInTheWay(asker, "ICS3U", myPid, claim, others) is null ? "allowed" : "declined";
            if (decided != c["expect"]!.ToString())
                wrong.Add($"\"{c["name"]}\": expected {c["expect"]}, decided {decided}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(ran >= 32, $"only {ran} declining cases ran here");
    }

    /// <summary>
    /// #868 (the mac's #835 part 3): a lease that names sections holds those
    /// and no other, and one that names none, or whose sixth line does not
    /// read, holds the whole course.
    /// </summary>
    [Fact]
    public void EverySectionCaseIsDecidedAsTheContractSays()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["workLeases"]!["declining"]!["sections"]!["cases"]!.AsArray();
        var wrong = new List<string>();
        int ran = 0;
        foreach (var c in cases.Where(c => AppliesHere(c!)))
        {
            ran++;
            var asker = c!["asker"]!.ToString() switch
            {
                "aBuild" => WorkLease.Asker.ABuild,
                "aScheduledPublish" => WorkLease.Asker.AScheduledPublish,
                "anOutsideDeploy" => WorkLease.Asker.AnOutsideDeploy,
                var other => throw new InvalidOperationException($"unknown asker {other}"),
            };
            int myPid = c["me"]!["pid"]!.GetValue<int>();
            var claim = c["me"]!["claim"] is JsonObject claimed
                ? new WorkLease.Claim(claimed["moment"]!.ToString(), claimed["pid"]!.GetValue<int>())
                : null;
            var others = c["others"]!.AsArray().Select(o => new WorkLease.Other(
                o!["course"]!.ToString(),
                o["kind"]!.ToString(),
                o["pid"]!.GetValue<int>(),
                o["moment"]?.ToString(),
                o["alive"]!.GetValue<bool>(),
                o["nameLine"]?.GetValue<bool>() ?? true,
                SectionsOf(o))).ToList();

            string decided = WorkLease.FirstInTheWay(asker, "ICS3U", myPid, claim, others, c["me"]!["section"]?.GetValue<int>()) is null
                ? "allowed" : "declined";
            if (decided != c["expect"]!.ToString())
                wrong.Add($"\"{c["name"]}\": expected {c["expect"]}, decided {decided}");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(ran >= 14, $"only {ran} section cases ran here");
    }

    /// <summary>The sections a case's lease names: listed, or its literal sixth line read by the real reader.</summary>
    private static IReadOnlyList<WorkLease.SectionEntry>? SectionsOf(JsonNode other)
    {
        if (other["sectionsLine"] is { } line) return WorkLease.ReadSections($"1\nPlantoir\n\n\n\n{line}\n");
        if (other["sections"] is not JsonArray listed) return null;
        var sections = new List<WorkLease.SectionEntry>();
        foreach (JsonNode? one in listed)
            sections.Add(new WorkLease.SectionEntry(one!["section"]!.GetValue<int>(), one["moment"]!.ToString()));
        return sections;
    }

    /// <summary>A caller that names no section, and one that names 0, ask for the whole course: held back more, never less.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void AnAskThatNamesNoSectionIsHeldBackByAnySection(int? section)
    {
        var other = new WorkLease.Other("ICS3U", WorkLease.Building, 2, "2026-11-13T12:00:00.1000000Z", Alive: true,
            Sections: new[] { new WorkLease.SectionEntry(1, "2026-11-13T12:00:00.1000000Z") });
        Assert.NotNull(WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, "ICS3U", 1, null, new[] { other }, section));
        Assert.Null(WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, "ICS3U", 1, null, new[] { other }, 2));
    }

    [Fact]
    public void TheScheduledPublishWaitIsTheContractsOwn()
    {
        var wait = ContractLoader.LoadJson("shared-rules.json")["workLeases"]!["declining"]!["scheduledPublishWait"]!;
        Assert.Equal(wait["longestSeconds"]!.GetValue<int>(), (int)ScheduledRun.LongestWait.TotalSeconds);
        Assert.Equal(wait["lookAgainEverySeconds"]!.GetValue<int>(), (int)ScheduledRun.LookAgainEvery.TotalSeconds);
        Assert.Equal("wall", wait["clock"]!.ToString());
    }

    [Fact]
    public void EveryLivenessCaseIsDecidedAsTheContractSays()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["workLeases"]!["liveness"]!["cases"]!.AsArray();
        var wrong = new List<string>();
        int ran = 0, heldMet = 0;
        foreach (var c in cases.Where(c => AppliesHere(c!)))
        {
            ran++;
            var signal = c!["signal"]!.ToString() switch
            {
                "exists" => WorkLease.Signal.Exists,
                "noSuchProcess" => WorkLease.Signal.NoSuchProcess,
                "notPermitted" => WorkLease.Signal.NotPermitted,
                _ => WorkLease.Signal.OtherError,
            };
            var (answer, entry) = c["table"] switch
            {
                null => (WorkLease.TableAnswer.NotAsked, (WorkLease.TableEntry?)null),
                JsonObject table => (WorkLease.TableAnswer.Entry, new WorkLease.TableEntry(
                    table["name"]?.ToString(), table["zombie"]?.GetValue<bool>() ?? false, table["start"]?.ToString())),
                var text when text.ToString() == "noSuchProcess" => (WorkLease.TableAnswer.NoSuchProcess, null),
                _ => (WorkLease.TableAnswer.CouldNotAsk, null),
            };
            bool alive = WorkLease.IsAlive(c["pid"]!.GetValue<int>(), signal, answer, entry,
                c["lease"]?["name"]?.ToString(), c["lease"]?["start"]?.ToString());
            string decided = alive ? "alive" : "gone";
            // A case this app decides the other way until #956 compares a
            // whole-second start on whole seconds is held by name: it must
            // still be decided opposite, and the entry fails the day it is not.
            if (NamedGapLedger.Holding(NamedGapLedger.LeaseLivenessCases, c["name"]!.ToString()) is { } held)
            {
                heldMet++;
                Assert.False(decided == c["expect"]!.ToString(), NamedGapLedger.ClosedMessage(held));
                continue;
            }
            if (decided != c["expect"]!.ToString())
                wrong.Add($"\"{c["name"]}\": expected {c["expect"]}, decided {decided}");
        }
        NamedGapLedger.StillNamed(NamedGapLedger.LeaseLivenessCases, cases.Where(c => AppliesHere(c!)).Select(c => c!["name"]!.ToString()));
        Assert.Equal(NamedGapLedger.All.Count(entry => entry.Area == NamedGapLedger.LeaseLivenessCases), heldMet);
        Assert.True(ran - heldMet >= 17, $"only {ran - heldMet} liveness cases ran unheld");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void EveryBodyCaseIsReadAsTheContractSays()
    {
        var cases = ContractLoader.LoadJson("file-formats.json")["workLease"]!["bodyCases"]!.AsArray();
        Assert.True(cases.Count >= 7, $"only {cases.Count} body cases were read");
        int assistants = 0;
        foreach (var c in cases)
        {
            var (name, start) = WorkLease.ReadBody(c!["body"]!.ToString());
            Assert.True(c["expect"]!["name"]?.ToString() == name, $"\"{c["name"]}\": name {name ?? "null"}");
            Assert.True(c["expect"]!["start"]?.ToString() == start, $"\"{c["name"]}\": start {start ?? "null"}");
            // Only the cases that say something of line 5 name it.
            if (c["expect"]!.AsObject().ContainsKey("assistant"))
            {
                Assert.True(c["expect"]!["assistant"]?.ToString() == WorkLease.ReadAssistant(c["body"]!.ToString()), $"\"{c["name"]}\": assistant");
                assistants++;
            }
        }
        Assert.True(assistants >= 4, $"only {assistants} body cases say which assistant a lease names");
    }

    [Fact]
    public void ALeaseIsWrittenInTheSharedShape()
    {
        string folder = Path.Combine(Path.GetTempPath(), "plantoir-tests", "lease-shape-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "courses"));
        try
        {
            using var lease = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            string file = Path.Combine(folder, "courses", ".internal", "activity",
                $"ICS3U.build.{Environment.ProcessId}.lease");
            string body = File.ReadAllText(file);
            Assert.EndsWith("\n", body);
            Assert.DoesNotContain("\r", body);
            string[] lines = body.TrimEnd('\n').Split('\n');
            Assert.Equal(Environment.ProcessId.ToString(), lines[0]);
            Assert.Equal(System.Diagnostics.Process.GetCurrentProcess().ProcessName, lines[1]);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{7}Z$", lines[2]);
            Assert.Equal(lines[2], lease.Claim.Moment);
            // #828: and the start of the process that holds it, on the fourth line.
            Assert.Equal(4, lines.Length);
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            Assert.Equal(WorkLease.StartMoment(me.StartTime), lines[3]);
            Assert.Equal((me.ProcessName, lines[3]), WorkLease.ReadBody(body));
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    /// <summary>
    /// #828: a program that crashed leaves its lease, and Windows may hand its id
    /// to a later one of the same name. That one holds nothing, so Deploy is not
    /// greyed for as long as it runs. A lease of three lines, an older
    /// Plantoir's, is still judged on the name.
    /// </summary>
    [Fact]
    public void ALeaseLeftByAnEarlierProgramOfTheSameNameAndIdHoldsNothing()
    {
        string folder = NewLeaseFolder();
        using var other = StrangerProcess.Start();
        try
        {
            string activity = Path.Combine(folder, "courses", ".internal", "activity");
            Directory.CreateDirectory(activity);
            string lease = Path.Combine(activity, $"ICS3U.{WorkLease.Publishing}.{other.Id}.lease");
            string three = $"{other.Id}\n{other.ProcessName}\n2026-12-24T00:00:00.0000000Z\n";
            bool Holds(string body)
            {
                File.WriteAllText(lease, body);
                return WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, "ICS3U", claim: null) is not null;
            }
            Assert.True(Holds(three + WorkLease.StartMoment(other.StartTime) + "\n"), "a live program's lease holds nothing");
            Assert.False(Holds(three + WorkLease.StartMoment(other.StartTime.AddHours(-1)) + "\n"), "a lease left by an earlier program still holds the course");
            Assert.True(Holds(three), "an older Plantoir's lease holds nothing");
            Assert.True(Holds(three + "\n"), "a lease with an empty start holds nothing");
        }
        finally
        {
            try { other.Kill(entireProcessTree: true); } catch { }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    // ---- 873-9d2: one lease file per folder, course and kind for this process ----
    // The mac's WorkLeaseRegistry (header, lines 1 to 37): "One file per folder, course and kind ... ending one
    // keeps it, ending both removes it". Written by the first holder, removed by the last, its body as first written.

    private static string NewLeaseFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), "plantoir-tests", "lease-holders-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "courses"));
        return folder;
    }

    private static string BuildLeaseFile(string folder) =>
        Path.Combine(folder, "courses", ".internal", "activity", $"ICS3U.build.{Environment.ProcessId}.lease");

    [Fact]
    public void TwoHoldersInThisProcessShareOneFileThatStaysWithItsFirstBodyUntilTheLastLetsGo()
    {
        string folder = NewLeaseFolder();
        try
        {
            var first = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            string firstBody = File.ReadAllText(BuildLeaseFile(folder));
            var second = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            Assert.Equal(firstBody, File.ReadAllText(BuildLeaseFile(folder)));

            first.Dispose();
            Assert.True(File.Exists(BuildLeaseFile(folder)), "letting go of the first holder removed the file the second still holds");
            Assert.Equal(firstBody, File.ReadAllText(BuildLeaseFile(folder)));

            second.Dispose();
            Assert.False(File.Exists(BuildLeaseFile(folder)), "the file is still there after both holders let go");
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    private static IReadOnlyList<WorkLease.SectionEntry>? SectionsOnDisk(string folder) =>
        WorkLease.ReadSections(File.ReadAllText(BuildLeaseFile(folder)));

    /// <summary>
    /// #868: two sections in one file, each with its own moment, whichever is
    /// let go first, and whatever whole-course work comes and goes beside them.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachSectionKeepsTheMomentItWasTaken(bool theFirstIsLetGoFirst)
    {
        string folder = NewLeaseFolder();
        try
        {
            var first = WorkLease.Take(folder, "ics3u", WorkLease.Building, 2);
            string lineThree = File.ReadAllText(BuildLeaseFile(folder)).Split('\n')[2];
            WaitForALaterMoment(first.Claim.Moment);
            var second = WorkLease.Take(folder, "ics3u", WorkLease.Building, 1);
            Assert.True(string.CompareOrdinal(first.Claim.Moment, second.Claim.Moment) < 0, "the second section was claimed from an earlier moment");
            var both = new[] { new WorkLease.SectionEntry(1, second.Claim.Moment), new WorkLease.SectionEntry(2, first.Claim.Moment) };
            Assert.Equal(both, SectionsOnDisk(folder)!);

            using (WorkLease.Take(folder, "ics3u", WorkLease.Building)) Assert.Null(SectionsOnDisk(folder));
            Assert.Equal(both, SectionsOnDisk(folder)!);

            (theFirstIsLetGoFirst ? first : second).Dispose();
            Assert.Equal(new[] { theFirstIsLetGoFirst ? both[0] : both[1] }, SectionsOnDisk(folder)!);
            Assert.Equal(lineThree, File.ReadAllText(BuildLeaseFile(folder)).Split('\n')[2]);
            (theFirstIsLetGoFirst ? second : first).Dispose();
            Assert.False(File.Exists(BuildLeaseFile(folder)), "the file is still there after both sections were let go");
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    /// <summary>One section held twice here is one entry, taken when the first took it, until both let go.</summary>
    [Fact]
    public void ASectionHeldTwiceKeepsItsFirstMomentUntilBothLetGo()
    {
        string folder = NewLeaseFolder();
        try
        {
            var first = WorkLease.Take(folder, "ics3u", WorkLease.Building, 1);
            WaitForALaterMoment(first.Claim.Moment);
            using var second = WorkLease.Take(folder, "ics3u", WorkLease.Building, 1);
            Assert.Equal(first.Claim, second.Claim);
            first.Dispose();
            Assert.Equal(new[] { new WorkLease.SectionEntry(1, first.Claim.Moment) }, SectionsOnDisk(folder)!);
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    /// <summary>Until the clock gives a later moment than this one, so two takes never share theirs.</summary>
    private static void WaitForALaterMoment(string moment) =>
        Assert.True(SpinWait.SpinUntil(() => string.CompareOrdinal(DateTime.UtcNow.ToString("O"), moment) > 0, TimeSpan.FromSeconds(10)));

    /// <summary>
    /// A section that another program keeps from being written is not claimed,
    /// so this one gives way to every other, a later one too; once the file is
    /// let go, it names the section.
    /// </summary>
    [Fact]
    public void ASectionTheFileDoesNotNameYetIsNotClaimed()
    {
        string folder = NewLeaseFolder();
        try
        {
            using var first = WorkLease.Take(folder, "ics3u", WorkLease.Building, 1);
            string file = BuildLeaseFile(folder);
            using var written = new ManualResetEventSlim(false);
            using var watcher = new FileSystemWatcher(Path.GetDirectoryName(file)!, Path.GetFileName(file));
            watcher.Renamed += (_, _) => written.Set();
            watcher.EnableRaisingEvents = true;

            WorkLease.Held second;
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                second = WorkLease.Take(folder, "ics3u", WorkLease.Building, 2);
            using (second)
            {
                int otherPid = Environment.ProcessId + 1;
                var later = new WorkLease.Other("ICS3U", WorkLease.Building, otherPid,
                    DateTime.UtcNow.AddMinutes(1).ToString("O"), Alive: true);
                Assert.NotNull(WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, "ICS3U", Environment.ProcessId, second.Claim, new[] { later }, 2));
                Assert.Null(WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, "ICS3U", Environment.ProcessId, first.Claim, new[] { later }, 1));

                Assert.True(written.Wait(TimeSpan.FromSeconds(10)), "the section was never written");
                Assert.Equal(new[] { 1, 2 }, SectionsOnDisk(folder)!.Select(entry => entry.Section));
            }
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    /// <summary>
    /// Another program's lease read off disk: it holds the section it names,
    /// and the whole course while it is there and cannot be read.
    /// </summary>
    [Fact]
    public void ALeaseHoldsTheSectionItNamesAndTheWholeCourseWhileItCannotBeRead()
    {
        string folder = NewLeaseFolder();
        using var other = StrangerProcess.Start();
        try
        {
            string activity = Path.Combine(folder, "courses", ".internal", "activity");
            Directory.CreateDirectory(activity);
            string lease = Path.Combine(activity, $"ICS3U.{WorkLease.Building}.{other.Id}.lease");
            const string moment = "2026-12-24T00:00:00.0000000Z";
            File.WriteAllText(lease, $"{other.Id}\n{other.ProcessName}\n{moment}\n{WorkLease.StartMoment(other.StartTime)}\n\nsections 1={moment}\n");
            bool Holds(int? section)
            {
                bool inTheWay = WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, "ICS3U", claim: null, section) is not null;
                Assert.Equal(inTheWay, WorkLease.IsHeld(folder, "ICS3U", WorkLease.Building, section));
                Assert.Equal(inTheWay ? WorkLease.OutsideMeeting.ABuild : WorkLease.OutsideMeeting.Nothing,
                    WorkLease.WhatAnOutsideChangeMeets(folder, "ICS3U", section));
                // The Coverage tab asks for its own section.
                if (section is int one)
                    Assert.Equal(inTheWay, new Plantoir.Core.Models.SectionCoverage().AnotherProgramIsBuilding(folder, "ICS3U", one));
                return inTheWay;
            }
            Assert.True(Holds(1));
            Assert.False(Holds(2), "a build of Section 1 holds Section 2");
            Assert.True(Holds(null), "a build of one section does not hold back work on the whole course");

            using (new FileStream(lease, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.True(Holds(2), "a lease that cannot be read holds nothing");
            Assert.False(Holds(2));
        }
        finally
        {
            try { other.Kill(entireProcessTree: true); } catch { }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    /// <summary>
    /// A lease met shut is read again until it opens, so a build of Section 1
    /// being written at that instant does not turn Section 2 away; one that
    /// stays shut is given up on after a fixed number of reads and holds the
    /// whole course.
    /// </summary>
    [Fact]
    public void ALeaseShutForAnInstantIsReadAgainAndNotTakenForTheWholeCourse()
    {
        string folder = NewLeaseFolder();
        using var other = StrangerProcess.Start();
        FileStream? shut = null;
        try
        {
            string activity = Path.Combine(folder, "courses", ".internal", "activity");
            Directory.CreateDirectory(activity);
            string lease = Path.Combine(activity, $"ICS3U.{WorkLease.Building}.{other.Id}.lease");
            const string moment = "2026-12-24T00:00:00.0000000Z";
            File.WriteAllText(lease, $"{other.Id}\n{other.ProcessName}\n{moment}\n{WorkLease.StartMoment(other.StartTime)}\n\nsections 1={moment}\n");

            int metShut = 0;
            int opensAfter = 3;
            LeaseFiles.OfATest.Value = new LeaseFiles.Seams { LeaseWasShut = _ =>
            {
                metShut++;
                if (metShut == opensAfter) shut?.Dispose();
            } };
            shut = new FileStream(lease, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.Null(WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, "ICS3U", claim: null, section: 2));
            Assert.Equal(3, metShut);

            metShut = 0;
            opensAfter = 0;
            shut = new FileStream(lease, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.NotNull(WorkLease.InTheWay(WorkLease.Asker.ABuild, folder, "ICS3U", claim: null, section: 2));
            Assert.Equal(LeaseFiles.MoreReads, metShut);
        }
        finally
        {
            LeaseFiles.OfATest.Value = null;
            shut?.Dispose();
            try { other.Kill(entireProcessTree: true); } catch { }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    /// <summary>
    /// A new lease can be read, whole and with its section, from the instant it
    /// is there; and the moment it is claimed from is read after that instant,
    /// so of two programs taking one section, one that did not see the other's
    /// lease is seen by it.
    /// </summary>
    [Fact]
    public void ANewLeaseIsWholeAtOnceAndClaimedFromAMomentReadWithItInPlace()
    {
        string folder = NewLeaseFolder();
        try
        {
            string? firstSeen = null;
            string inPlaceAt = "";
            LeaseFiles.OfATest.Value = new LeaseFiles.Seams { LeaseIsInPlace = path =>
            {
                firstSeen = LeaseFiles.Read(path);
                inPlaceAt = DateTime.UtcNow.ToString("O");
                WaitForALaterMoment(inPlaceAt);
            } };
            using var held = WorkLease.Take(folder, "ics3u", WorkLease.Building, 1);

            Assert.NotNull(firstSeen);
            WorkLease.SectionEntry seen = Assert.Single(WorkLease.ReadSections(firstSeen!)!);
            Assert.Equal(1, seen.Section);
            Assert.True(string.CompareOrdinal(seen.Moment, inPlaceAt) <= 0, "the first text carries a moment later than its own writing");
            Assert.True(string.CompareOrdinal(held.Claim.Moment, inPlaceAt) > 0, "claimed from a moment read before the lease was there");
            Assert.Equal(new[] { new WorkLease.SectionEntry(1, held.Claim.Moment) }, SectionsOnDisk(folder)!);
            Assert.Equal(held.Claim.Moment, File.ReadAllText(BuildLeaseFile(folder)).Split('\n')[2]);
        }
        finally
        {
            LeaseFiles.OfATest.Value = null;
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    [Fact]
    public void AHolderDisposedTwiceDoesNotRemoveTheFileAnotherHolderHolds()
    {
        string folder = NewLeaseFolder();
        try
        {
            var first = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            var second = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            first.Dispose();
            first.Dispose();
            Assert.True(File.Exists(BuildLeaseFile(folder)), "a second dispose of one holder removed the file another holder holds");
            second.Dispose();
            Assert.False(File.Exists(BuildLeaseFile(folder)));
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    // 873-9d3f (review 3e LOW 3): the count is kept on the resolved path, as SidebarPane.ZipKey and the mac's
    // WorkLeaseRegistry.Wanted (#189) are, so two spellings of one folder share one count and one file.
    [Fact]
    public void TwoSpellingsOfOneFolderShareOneCount()
    {
        string folder = NewLeaseFolder();
        try
        {
            string otherSpelling = Path.Combine(folder, "courses", "..").Replace('\\', '/');
            var first = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            var second = WorkLease.Take(otherSpelling, "ics3u", WorkLease.Building);
            first.Dispose();
            Assert.True(File.Exists(BuildLeaseFile(folder)), "letting go under one spelling removed the file held under the other");
            second.Dispose();
            Assert.False(File.Exists(BuildLeaseFile(folder)), "the file is still there after both spellings let go");
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }

    [Fact]
    public void AnotherProgramsBuildTakenBetweenTheTwoTakesIsDeclinedByTheFirstClaimsMoment()
    {
        string folder = NewLeaseFolder();
        try
        {
            using var first = WorkLease.Take(folder, "ics3u", WorkLease.Building);
            // Another program claims the course one tick after this process's first claim.
            int otherPid = Environment.ProcessId + 1;
            string otherMoment = DateTime.Parse(first.Claim.Moment, null, System.Globalization.DateTimeStyles.RoundtripKind)
                .AddTicks(1).ToString("O");
            using var second = WorkLease.Take(folder, "ics3u", WorkLease.Building);

            // What the other program reads off this process's file: line 3 is the first claim's moment.
            string lineThree = File.ReadAllText(BuildLeaseFile(folder)).Split('\n')[2];
            Assert.Equal(first.Claim.Moment, lineThree);
            var inTheWay = WorkLease.FirstInTheWay(WorkLease.Asker.ABuild, "ICS3U", otherPid, new WorkLease.Claim(otherMoment, otherPid),
                new[] { new WorkLease.Other("ICS3U", WorkLease.Building, Environment.ProcessId, lineThree, Alive: true) });
            Assert.NotNull(inTheWay);
            // The course is held here since the first claim, so that is the second's too, as the file says it.
            Assert.Equal(first.Claim, second.Claim);
        }
        finally { try { Directory.Delete(folder, true); } catch { } }
    }
}
