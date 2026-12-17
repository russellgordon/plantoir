using System.Linq;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 E8 (the mac's u7-18): <c>shared-rules.json</c> → <c>undo.reachCases</c>,
/// replayed. Each row's folders are made: at the step's own path the step's id,
/// another id or nothing; each Open Recent entry a folder carrying the id or
/// another, one in Trash put inside a <c>$Recycle.Bin</c>. Where the folder is
/// reached must be the row's. The bookmark row alone is held by name
/// (<see cref="NamedGapLedger"/>, Reason949E8): Windows keeps paths.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoReachCasesTests : IDisposable
{
    private const string TheStepsId = "0b4e7a52-1c2d-4e3f-8a9b-0c1d2e3f4a5b";
    private const string AnotherId = "9f8e7d6c-5b4a-4392-8170-6f5e4d3c2b1a";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-reach-cases-");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static void Carrying(string folder, string id)
    {
        Directory.CreateDirectory(Path.Combine(folder, "courses", ".internal"));
        File.WriteAllText(Path.Combine(folder, "courses", ".internal", "folder-id"), id + "\n");
    }

    [Fact]
    public void EveryReachCaseIsReplayedOrHeldByName()
    {
        var cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["reachCases"]!.AsArray();
        Assert.True(cases.Count >= 8);
        NamedGapLedger.StillNamed(NamedGapLedger.UndoReachCases, cases.Select(c => c!["name"]!.ToString()));
        IReadOnlySet<string> held = NamedGapLedger.KeysHeldIn(NamedGapLedger.UndoReachCases);
        Assert.Equal(["a folder moved after it was last opened is found through its entry's bookmark"], held.ToArray());

        int replayed = 0;
        for (int number = 0; number < cases.Count; number++)
        {
            var row = cases[number]!;
            string name = row["name"]!.ToString();
            if (held.Contains(name)) continue;
            string place = Path.Combine(_root, "case" + number);
            string own = Path.Combine(place, "own");
            string atThePath = row["atThePath"]!.ToString();
            if (atThePath == "sameId") Carrying(own, TheStepsId);
            if (atThePath == "otherId") Carrying(own, AnotherId);
            var recents = new List<string>();
            var entries = row["recents"]!.AsArray();
            for (int index = 0; index < entries.Count; index++)
            {
                var entry = entries[index]!;
                bool inTrash = entry["inTrash"]?.GetValue<bool>() == true;
                string folder = inTrash
                    ? Path.Combine(place, "$Recycle.Bin", "S-1-5-21", "recent" + index)
                    : Path.Combine(place, "recent" + index);
                Carrying(folder, entry["carries"]!.ToString() == "sameId" ? TheStepsId : AnotherId);
                recents.Add(folder);
            }

            string? reached = UndoReach.Root(new UndoWorkingFolder(TheStepsId, own), recents, TimeProvider.System);

            string expected = row["reached"]!.ToString();
            string? wanted = expected == "none" ? null
                : expected == "atThePath" ? own
                : recents[int.Parse(expected.Substring("recent ".Length))];
            Assert.True(wanted == reached, $"{name}: reached {reached ?? "nothing"}, the contract says {expected}");
            replayed++;
        }
        Assert.Equal(cases.Count - 1, replayed);
    }
}
