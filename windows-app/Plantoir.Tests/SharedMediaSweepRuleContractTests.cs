using System.Text.Json.Nodes;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// <c>course-management.json</c> → <c>backups.sharedMedia</c> (#912 W1): the
/// sweep's decision, run case by case as <c>howToRunASweepCase</c> says. A
/// translation of the mac's <c>SharedMediaContractTests</c>
/// (<c>testEverySweepCaseIsDecidedAsTheContractSays</c>,
/// <c>testAFirstSightInTheFutureDoesNotHoldTheNextSweep</c> and the helper
/// <c>inputs(of:now:)</c>), so a case means the same thing on both platforms.
/// </summary>
public sealed class SharedMediaSweepRuleContractTests
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>The mac's fixed moment for every case.</summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

    /// <summary>Every <c>expect…</c> key this runner reads and judges.</summary>
    private static readonly HashSet<string> ExpectKeysRead = new(StringComparer.Ordinal)
    {
        "expectKeptEverything",
        "expectDeleted",
        "expectStillRecorded",
        "expectListsRemoved",
        "expectFirstSeenRecorded",
        "expectFirstSeenHoursAgo",
        "expectLeftoversRemoved",
    };

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode SharedMedia => ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!;

    private static JsonArray SweepCases => SharedMedia["sweepCases"]!.AsArray();

    public static IEnumerable<object[]> CaseNames()
    {
        foreach (var sweepCase in SweepCases)
        {
            yield return new object[] { sweepCase!["name"]!.GetValue<string>() };
        }
    }

    // ---- Tests ---------------------------------------------------------------------

    [Fact]
    public void TheHonouredPeriodsAreTheContracts()
    {
        var honoured = SharedMedia["honoured"]!;
        Assert.Equal(honoured["pendingListHours"]!.GetValue<double>(), SharedMediaSweepRule.PendingHonouredFor.TotalHours);
        Assert.Equal(honoured["listWithoutItsZipHours"]!.GetValue<double>(), SharedMediaSweepRule.PendingHonouredFor.TotalHours);
        Assert.Equal(honoured["undoListDays"]!.GetValue<double>(), SharedMediaSweepRule.UndoHonouredFor.TotalDays);
        Assert.Equal(honoured["unneededBeforeDeletedHours"]!.GetValue<double>(), SharedMediaSweepRule.UnneededFor.TotalHours);
        Assert.Equal(honoured["unneededBeforeDeletedWhenSharedDays"]!.GetValue<double>(), SharedMediaSweepRule.UnneededForWhenShared.TotalDays);
        Assert.Equal(honoured["futureAllowedHours"]!.GetValue<double>(), SharedMediaSweepRule.FutureAllowed.TotalHours);
        Assert.Equal(honoured["leftoverHours"]!.GetValue<double>(), SharedMediaSweepRule.LeftoverAge.TotalHours);
        Assert.Equal(7, honoured.AsObject().Count);
    }

    [Fact]
    public void TheCaseCountIsThirtyEight()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sweepCase in SweepCases)
        {
            names.Add(sweepCase!["name"]!.GetValue<string>());
        }
        Assert.Equal(38, SweepCases.Count);
        Assert.Equal(38, names.Count);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void EverySweepCaseIsDecidedAsTheContractSays(string name)
    {
        JsonNode sweepCase = FindCase(name);

        // A case that carries an expectation this runner does not read fails,
        // naming it, so the contract cannot grow past the runner unseen.
        foreach (var property in sweepCase.AsObject())
        {
            if (property.Key.StartsWith("expect", StringComparison.Ordinal) && !ExpectKeysRead.Contains(property.Key))
            {
                Assert.Fail($"{name}: the runner does not read {property.Key}");
            }
        }

        var inputs = InputsOf(sweepCase, Now);
        var decision = SharedMediaSweepRule.Decide(inputs);

        bool expectKept = sweepCase["expectKeptEverything"]?.GetValue<bool>() ?? false;
        Assert.True(expectKept == (decision.KeptEverything is not null), $"{name}: keeps everything");

        var expectedDeleted = new List<string>();
        foreach (var token in sweepCase["expectDeleted"]!.AsArray())
        {
            expectedDeleted.Add(EntryPath(token!.GetValue<string>()));
        }
        expectedDeleted.Sort(StringComparer.Ordinal);
        Assert.Equal(expectedDeleted, decision.EntriesToDelete);

        var expectedRecorded = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var token in sweepCase["expectStillRecorded"]!.AsArray())
        {
            expectedRecorded.Add(EntryPath(token!.GetValue<string>()));
        }
        var recorded = new SortedSet<string>(decision.UnneededSince.Keys, StringComparer.Ordinal);
        Assert.Equal(expectedRecorded, recorded);

        if (sweepCase["expectListsRemoved"] is JsonArray removed)
        {
            var expectedRemoved = new List<string>();
            foreach (var fileName in removed)
            {
                expectedRemoved.Add(fileName!.GetValue<string>());
            }
            expectedRemoved.Sort(StringComparer.Ordinal);
            Assert.Equal(expectedRemoved, decision.ListFilesToRemove);
        }

        if (sweepCase["expectFirstSeenRecorded"] is JsonArray firstSeen)
        {
            var expectedSeen = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var fileName in firstSeen)
            {
                expectedSeen.Add(fileName!.GetValue<string>());
            }
            Assert.Equal(expectedSeen, new SortedSet<string>(decision.ListsFirstSeen.Keys, StringComparer.Ordinal));
        }

        if (sweepCase["expectFirstSeenHoursAgo"] is JsonObject firstSeenHours)
        {
            foreach (var property in firstSeenHours)
            {
                DateTimeOffset expectedMoment = Now.AddSeconds(-property.Value!.GetValue<double>() * 3600);
                Assert.True(decision.ListsFirstSeen.TryGetValue(property.Key, out DateTimeOffset moment), $"{name}: {property.Key} first seen");
                Assert.Equal(expectedMoment, moment);
            }
        }

        if (sweepCase["expectLeftoversRemoved"] is JsonArray leftovers)
        {
            var expectedLeftovers = new List<string>();
            foreach (var path in leftovers)
            {
                expectedLeftovers.Add(path!.GetValue<string>());
            }
            expectedLeftovers.Sort(StringComparer.Ordinal);
            Assert.Equal(expectedLeftovers, decision.LeftoversToRemove);
        }
    }

    /// <summary>
    /// The measured F1 scenario in miniature (#785, the mac's 785b-1): a first
    /// sight recorded 400 days in this computer's future is replaced by now,
    /// so the sweep a day and an hour later no longer honours the finished
    /// pending list.
    /// </summary>
    [Fact]
    public void AFirstSightInTheFutureDoesNotHoldTheNextSweep()
    {
        JsonNode? futureCase = null;
        foreach (var sweepCase in SweepCases)
        {
            string caseName = sweepCase!["name"]!.GetValue<string>();
            if (caseName.StartsWith("another computer's finished pending list, first recorded as seen at a moment in this", StringComparison.Ordinal))
            {
                futureCase = sweepCase;
            }
        }
        Assert.NotNull(futureCase);

        var firstInputs = InputsOf(futureCase!, Now);
        var firstDecision = SharedMediaSweepRule.Decide(firstInputs);

        DateTimeOffset later = Now.AddHours(25);
        var secondInputs = firstInputs with
        {
            UnneededSince = firstDecision.UnneededSince,
            Now = later,
            ListsFirstSeen = firstDecision.ListsFirstSeen,
            SharedWithAnotherComputer = firstDecision.SharedWithAnotherComputer,
            AnotherComputersSweepRecordIsThere = false,
            Leftovers = [],
        };
        var secondDecision = SharedMediaSweepRule.Decide(secondInputs);

        Assert.Equal(new[] { "pending0" }, secondDecision.ListFilesToRemove);
        Assert.True(secondDecision.UnneededSince.TryGetValue(EntryPath("a"), out DateTimeOffset since), "a is found unneeded");
        Assert.Equal(later, since);
    }

    // ---- Functions -----------------------------------------------------------------

    private static JsonNode FindCase(string name)
    {
        foreach (var sweepCase in SweepCases)
        {
            if (sweepCase!["name"]!.GetValue<string>() == name)
            {
                return sweepCase;
            }
        }
        throw new InvalidOperationException($"No sweep case named {name}");
    }

    /// <summary>A single letter a to f is a checksum of 64 of that letter.</summary>
    private static string? Checksum(string token) => token.Length == 1 ? new string(token[0], 64) : null;

    private static string EntryPath(string token)
    {
        string? checksum = Checksum(token);
        if (checksum is not null)
        {
            return $"{checksum[..2]}/{checksum}";
        }
        return $"aa/{token}";
    }

    private static HashSet<string> Checksums(JsonNode? tokens)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (tokens is JsonArray array)
        {
            foreach (var token in array)
            {
                string? checksum = Checksum(token!.GetValue<string>());
                if (checksum is not null)
                {
                    result.Add(checksum);
                }
            }
        }
        return result;
    }

    private static double Number(JsonNode node, string key)
    {
        JsonNode value = node[key] ?? throw new InvalidOperationException($"No {key}");
        return value.GetValue<double>();
    }

    /// <summary>The mac's <c>inputs(of:now:)</c>, step for step.</summary>
    private static SharedMediaSweepRule.Inputs InputsOf(JsonNode sweepCase, DateTimeOffset now)
    {
        var entries = new List<SharedMediaSweepRule.StoreEntry>();
        foreach (var token in sweepCase["store"]!.AsArray())
        {
            string text = token!.GetValue<string>();
            entries.Add(new SharedMediaSweepRule.StoreEntry(EntryPath(text), Checksum(text), text.StartsWith(".incoming-", StringComparison.Ordinal)));
        }

        var backups = new List<SharedMediaSweepRule.BackupSeen>();
        int index = 0;
        foreach (var backup in sweepCase["backups"]?.AsArray() ?? [])
        {
            bool listIsUnreadable = backup!["unreadable"]?.GetValue<bool>() ?? false;
            string host = backup["computer"]?.GetValue<string>() == "another" ? "ANOTHER" : "THIS";
            backups.Add(new SharedMediaSweepRule.BackupSeen($"backup{index}", listIsUnreadable ? null : Checksums(backup["lists"]), host));
            index += 1;
        }

        var withoutZips = new List<SharedMediaSweepRule.ListWithoutItsZip>();
        var firstSeen = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        index = 0;
        foreach (var list in sweepCase["listsWithoutTheirZips"]?.AsArray() ?? [])
        {
            double hours = Number(list!, "hoursAgo");
            string? host = null;
            if (list["computer"] is JsonNode computer)
            {
                host = computer.GetValue<string>() == "this" ? "THIS" : "ANOTHER";
            }
            if (list["firstSeenHoursAgo"] is JsonNode seenHours)
            {
                firstSeen[$"withoutZip{index}"] = now.AddSeconds(-seenHours.GetValue<double>() * 3600);
            }
            withoutZips.Add(new SharedMediaSweepRule.ListWithoutItsZip($"withoutZip{index}", now.AddSeconds(-hours * 3600), Checksums(list["lists"]), host));
            index += 1;
        }

        var holds = new List<SharedMediaSweepRule.HoldSeen>();
        index = 0;
        foreach (var list in sweepCase["undoLists"]?.AsArray() ?? [])
        {
            double days = Number(list!, "daysAgo");
            if (list["firstSeenDaysAgo"] is JsonNode seenDays)
            {
                firstSeen[$"undo{index}"] = now.AddSeconds(-seenDays.GetValue<double>() * 86_400);
            }
            string host = list["computer"]?.GetValue<string>() == "this" ? "THIS" : "ANOTHER";
            var hold = new SharedMediaHold
            {
                Kind = SharedMediaHoldKind.Undo,
                Id = $"step{index}",
                WrittenAt = now.AddSeconds(-days * 86_400),
                Host = host,
                Pid = 0,
                Checksums = Checksums(list["lists"]),
            };
            holds.Add(new SharedMediaSweepRule.HoldSeen($"undo{index}", hold, false));
            index += 1;
        }
        index = 0;
        foreach (var list in sweepCase["pendingLists"]?.AsArray() ?? [])
        {
            double hours = Number(list!, "hoursAgo");
            string host = list["computer"]?.GetValue<string>() == "this" ? "THIS" : "ANOTHER";
            DateTimeOffset? finishedAt = null;
            if (list["finishedHoursAgo"] is JsonNode finished)
            {
                finishedAt = now.AddSeconds(-finished.GetValue<double>() * 3600);
            }
            if (list["firstSeenHoursAgo"] is JsonNode seenHours)
            {
                firstSeen[$"pending{index}"] = now.AddSeconds(-seenHours.GetValue<double>() * 3600);
            }
            var hold = new SharedMediaHold
            {
                Kind = SharedMediaHoldKind.Pending,
                Id = $"pending{index}",
                WrittenAt = now.AddSeconds(-hours * 3600),
                Host = host,
                Pid = 4321,
                Checksums = Checksums(list["lists"]),
                FinishedAt = finishedAt,
            };
            bool running = list["running"]?.GetValue<bool>() ?? throw new InvalidOperationException("No running");
            holds.Add(new SharedMediaSweepRule.HoldSeen($"pending{index}", hold, running));
            index += 1;
        }

        var unreadable = new List<string>();
        int unreadableCount = sweepCase["unreadableListFiles"]?.GetValue<int>() ?? 0;
        for (int number = 0; number < unreadableCount; number++)
        {
            unreadable.Add($"lists/unreadable{number}.json");
        }

        var since = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var property in sweepCase["unneededSinceHoursAgo"]!.AsObject())
        {
            since[EntryPath(property.Key)] = now.AddSeconds(-property.Value!.GetValue<double>() * 3600);
        }

        var leftovers = new List<SharedMediaSweepRule.Leftover>();
        foreach (var leftover in sweepCase["leftovers"]?.AsArray() ?? [])
        {
            double hours = Number(leftover!, "hoursAgo");
            leftovers.Add(new SharedMediaSweepRule.Leftover(leftover["path"]!.GetValue<string>(), now.AddSeconds(-hours * 3600)));
        }

        return new SharedMediaSweepRule.Inputs
        {
            StoreEntries = entries,
            Backups = backups,
            ListsWithoutTheirZips = withoutZips,
            Holds = holds,
            UnreadableListFiles = unreadable,
            UnneededSince = since,
            Now = now,
            ThisComputer = "THIS",
            SharedWithAnotherComputer = sweepCase["sharedWithAnotherComputer"]?.GetValue<bool>() ?? false,
            AnotherComputersSweepRecordIsThere = sweepCase["anotherComputersSweepRecord"]?.GetValue<bool>() ?? false,
            ListsFirstSeen = firstSeen,
            Leftovers = leftovers,
        };
    }
}
