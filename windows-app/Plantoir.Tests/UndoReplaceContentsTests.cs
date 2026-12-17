using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Undo;

namespace Plantoir.Tests;

/// <summary>
/// #949 S4a (the mac's u7-5a, <c>UndoReplaceContentsTests.swift</c>): the op
/// kind <c>replaceContents {kind, path, before, after, leftOut?, addOns?, blobs}</c>
/// (<c>file-formats.json → undoJournal.opKinds.replaceContents</c>), a course's
/// contents replaced in place. Read by its own shape, judged by
/// <c>shared-rules.json → undo.replaceContentsCases</c> (every whole-course
/// row replayed here), listed as a restore moves a course, and its zips held
/// from the prunes. Folders under the temporary folder only.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class UndoReplaceContentsTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    private const string Code = "TST1O";
    private const string BeforeZip = "courses/_backups/TST1O/TST1O_backup_2026-12-01_120000_safety.zip";
    private const string AfterZip = "courses/_backups/TST1O/TST1O_backup_2026-11-20_090000.zip";
    private const string LeftOutZip = "courses/_backups/.plantoir-undo-held/TST1O_left-out_2026-12-01_120000.zip";

    private static readonly string ShaA = new('a', 64);
    private static readonly string ShaB = new('b', 64);

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-undo-replace-contents-");

    // ---- Functions -------------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static JsonObject Identity() => new() { ["size"] = 10, ["fileNumber"] = 7, ["modified"] = 100 };

    private static JsonObject Side(string zip, string listingSha) => new()
    {
        ["zip"] = zip, ["identity"] = Identity(), ["inZip"] = Code, ["listingSha"] = listingSha,
    };

    /// <summary>A well-made op, for the shape tests to spoil one part at a time.</summary>
    private static JsonObject AnOp() => new()
    {
        ["kind"] = "replaceContents",
        ["path"] = "courses/" + Code,
        ["before"] = Side(BeforeZip, ShaA),
        ["after"] = Side(AfterZip, ShaB),
        ["blobs"] = new JsonArray(ShaA, ShaB),
    };

    private static UndoOp Read(JsonObject op) => UndoFormat.ReadOp(JsonDocument.Parse(op.ToJsonString()).RootElement);

    /// <summary>(1) The op as the mac writes it is read, its sides, leftOut and addOns kept. RED before: the kind was unknown.</summary>
    [Fact]
    public void AnOpOfItsShapeIsRead()
    {
        JsonObject written = AnOp();
        written["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = Identity() };
        written["addOns"] = new JsonArray("figures");
        UndoOp op = Read(written);
        Assert.True(op.Readable);
        Assert.Equal(UndoOp.ReplaceContents, op.Kind);
        Assert.Equal(BeforeZip, op.ContentsBefore!.Zip);
        Assert.Equal(ShaA, op.ContentsBefore.ListingSha);
        Assert.Equal(AfterZip, op.ContentsAfter!.Zip);
        Assert.Equal(Code, op.ContentsAfter.InZip);
        Assert.Equal(LeftOutZip, op.ContentsLeftOut!.Zip);
        Assert.Equal(new[] { "figures" }, op.ContentsAddOns);
        Assert.True(op.IsWhole);
    }

    /// <summary>(2) Anything off the shape makes the op unreadable (a barrier), never read loosely.</summary>
    [Theory]
    [InlineData("a side with a fifth key")]
    [InlineData("a side missing its listing")]
    [InlineData("a section's folder")]
    [InlineData("a path of three parts")]
    [InlineData("a path outside courses")]
    [InlineData("a listing missing from blobs")]
    [InlineData("a third blob")]
    [InlineData("a leftOut outside the held place")]
    [InlineData("an add-on with a slash")]
    [InlineData("before as a string")]
    public void AnythingOffTheShapeIsUnreadable(string spoiled)
    {
        JsonObject op = AnOp();
        switch (spoiled)
        {
            case "a side with a fifth key": ((JsonObject)op["before"]!)["extra"] = 1; break;
            case "a side missing its listing": ((JsonObject)op["after"]!).Remove("listingSha"); break;
            case "a section's folder": op["path"] = "courses/" + Code + "/section1"; break;
            case "a path of three parts": op["path"] = "courses/" + Code + "/pages"; break;
            case "a path outside courses": op["path"] = "planning/" + Code; break;
            case "a listing missing from blobs": op["blobs"] = new JsonArray(ShaA); break;
            case "a third blob": op["blobs"] = new JsonArray(ShaA, ShaB, new string('c', 64)); break;
            case "a leftOut outside the held place": op["leftOut"] = new JsonObject { ["zip"] = AfterZip, ["identity"] = Identity() }; break;
            case "an add-on with a slash": op["addOns"] = new JsonArray("figures/more"); break;
            case "before as a string": op["before"] = "text"; break;
        }
        Assert.False(Read(op).Readable, spoiled);
    }

    /// <summary>(3) leftOut and addOns on any other kind make that op unreadable.</summary>
    [Fact]
    public void LeftOutOrAddOnsOnAnotherKindIsUnreadable()
    {
        var withLeftOut = new JsonObject
        {
            ["kind"] = "writeFile", ["path"] = "courses/" + Code + "/page.md", ["beforeSha"] = ShaA, ["afterSha"] = ShaB,
            ["blobs"] = new JsonArray(ShaA, ShaB),
            ["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = Identity() },
        };
        Assert.False(Read(withLeftOut).Readable);
        withLeftOut.Remove("leftOut");
        Assert.True(Read(withLeftOut).Readable);
        withLeftOut["addOns"] = new JsonArray("figures");
        Assert.False(Read(withLeftOut).Readable);
    }

    /// <summary>(4) Every whole-course row of undo.replaceContentsCases, replayed by the judgement; the two section rows stay held for S5b.</summary>
    [Fact]
    public void EveryWholeCourseCaseJudgesAsTheContractSays()
    {
        JsonArray cases = ContractLoader.LoadJson("shared-rules.json")["undo"]!["replaceContentsCases"]!.AsArray();
        Assert.True(cases.Count >= 17);
        var names = new List<string>();
        foreach (JsonNode? row in cases) names.Add(row!["name"]!.ToString());
        NamedGapLedger.StillNamed(NamedGapLedger.UndoReplaceContentsCases, names);
        IReadOnlyCollection<string> held = NamedGapLedger.KeysHeldIn(NamedGapLedger.UndoReplaceContentsCases);
        Assert.Equal(2, held.Count);
        int replayed = 0;
        foreach (JsonNode? node in cases)
        {
            JsonNode row = node!;
            string name = row["name"]!.ToString();
            if (held.Contains(name))
            {
                Assert.Equal("cannotTell", row["listing"]!.ToString());
                continue;
            }
            bool backward = row["direction"]!.ToString() == "undo";
            UndoReplaceContents.ListingNow listing = row["listing"]!.ToString() switch
            {
                "after" => UndoReplaceContents.ListingNow.After,
                "before" => UndoReplaceContents.ListingNow.Before,
                "other" => UndoReplaceContents.ListingNow.Other,
                _ => UndoReplaceContents.ListingNow.CannotTell,
            };
            UndoHeldByAnswer? leftOut = row["leftOutZip"]!.ToString() == "none" ? null : ZipNow(row["leftOutZip"]!.ToString());
            bool offered = UndoReplaceContents.Decide(backward, listing, ZipNow(row["beforeZip"]!.ToString()),
                ZipNow(row["afterZip"]!.ToString()), leftOut, row["unsettled"]!.GetValue<bool>());
            string expect = row["expect"]!.ToString();
            Assert.True(offered == (expect != "greyed"), name);
            if (offered) Assert.Equal(backward ? "undo" : "redo", expect);
            replayed++;
        }
        Assert.Equal(15, replayed);
    }

    private static UndoHeldByAnswer ZipNow(string written) => written switch
    {
        "same" => UndoHeldByAnswer.Available,
        "gone" => UndoHeldByAnswer.ZipGone,
        _ => UndoHeldByAnswer.ZipChanged,
    };

    /// <summary>(5) Whatever a restore keeps in place at the top or makes again at any depth is not listed; anything else is.</summary>
    [Fact]
    public void TheListingLeavesOutWhatARestoreNeverMoves()
    {
        string course = Path.Combine(_root, "courses", Code);
        Directory.CreateDirectory(Path.Combine(course, "section1"));
        File.WriteAllText(Path.Combine(course, "section1", "Day 1.md"), "# Day 1\n");
        string? plain = UndoReplaceContents.ListingSha(course);
        Assert.NotNull(plain);

        foreach (string kept in RestoreSwap.KeptInPlace)
        {
            Directory.CreateDirectory(Path.Combine(course, kept));
            File.WriteAllText(Path.Combine(course, kept, "inside.txt"), "kept");
        }
        foreach (string madeAgain in RestoreSwap.LeftOutNamesMadeAgain)
        {
            if (madeAgain == ".DS_Store") File.WriteAllText(Path.Combine(course, "section1", madeAgain), "x");
            else
            {
                Directory.CreateDirectory(Path.Combine(course, "section1", madeAgain));
                File.WriteAllText(Path.Combine(course, "section1", madeAgain, "inside.txt"), "made again");
            }
        }
        Assert.Equal(plain, UndoReplaceContents.ListingSha(course));

        File.WriteAllText(Path.Combine(course, "section1", "Day 2.md"), "# Day 2\n");
        Assert.NotEqual(plain, UndoReplaceContents.ListingSha(course));
    }

    /// <summary>(6) From the disk: offered while the course lists as after and before's zip is that very zip; greyed when that zip goes.</summary>
    [Fact]
    public void TheDiskJudgementReadsTheCourseAndTheZipsIdentity()
    {
        string course = Path.Combine(_root, "courses", Code);
        Directory.CreateDirectory(course);
        File.WriteAllText(Path.Combine(course, "page.md"), "after\n");
        string afterListing = UndoReplaceContents.ListingSha(course)!;
        string before = UndoDoor.FullPath(_root, BeforeZip);
        string after = UndoDoor.FullPath(_root, AfterZip);
        Directory.CreateDirectory(Path.GetDirectoryName(before)!);
        File.WriteAllText(before, "zip before");
        File.WriteAllText(after, "zip after");
        UndoOp op = OpFor(before, after, ShaA, afterListing);

        Assert.True(UndoReplaceContents.IsAvailable(op, _root, backward: true));
        Assert.False(UndoReplaceContents.IsAvailable(op, _root, backward: false));
        File.Delete(before);
        Assert.False(UndoReplaceContents.IsAvailable(op, _root, backward: true));
    }

    private static UndoOp OpFor(string before, string after, string beforeListing, string afterListing)
    {
        JsonObject op = AnOp();
        op["before"] = SideOf(before, BeforeZip, beforeListing);
        op["after"] = SideOf(after, AfterZip, afterListing);
        op["blobs"] = new JsonArray(beforeListing, afterListing);
        return Read(op);
    }

    private static JsonObject SideOf(string full, string zip, string listing)
    {
        UndoTrashIdentity identity = UndoFileIdentity.ReadingAt(full).Identity!;
        return new JsonObject
        {
            ["zip"] = zip,
            ["identity"] = new JsonObject { ["size"] = identity.Size, ["fileNumber"] = identity.FileNumber, ["modified"] = identity.Modified },
            ["inZip"] = Code,
            ["listingSha"] = listing,
        };
    }

    /// <summary>(7) The prune keeps before's, after's and leftOut's zips while the step names them.</summary>
    [Fact]
    public void TheZipsTheOpNamesAreHeld()
    {
        JsonObject written = AnOp();
        written["leftOut"] = new JsonObject { ["zip"] = LeftOutZip, ["identity"] = Identity() };
        UndoOp op = Read(written);
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        UndoReplaceContents.AddZipsNamed(op, _root, named);
        Assert.Contains(Path.GetFullPath(UndoDoor.FullPath(_root, BeforeZip)), named);
        Assert.Contains(Path.GetFullPath(UndoDoor.FullPath(_root, AfterZip)), named);
        Assert.Contains(Path.GetFullPath(UndoDoor.FullPath(_root, LeftOutZip)), named);
    }

    /// <summary>(8) When the step leaves the list, leftOut's zip in the held place is deleted, if still that very zip; a backup outside it never is.</summary>
    [Fact]
    public void LeftOutsZipGoesWhenItsStepLeaves()
    {
        string leftOut = UndoDoor.FullPath(_root, LeftOutZip);
        string after = UndoDoor.FullPath(_root, AfterZip);
        Directory.CreateDirectory(Path.GetDirectoryName(leftOut)!);
        Directory.CreateDirectory(Path.GetDirectoryName(after)!);
        File.WriteAllText(leftOut, "left out");
        File.WriteAllText(after, "backup");
        File.WriteAllText(UndoDoor.FullPath(_root, BeforeZip), "safety");
        JsonObject written = AnOp();
        written["before"] = SideOf(UndoDoor.FullPath(_root, BeforeZip), BeforeZip, ShaA);
        written["after"] = SideOf(after, AfterZip, ShaB);
        written["leftOut"] = new JsonObject
        {
            ["zip"] = LeftOutZip,
            ["identity"] = ((JsonObject)SideOf(leftOut, LeftOutZip, ShaA)["identity"]!).DeepClone(),
        };
        UndoOp op = Read(written);
        Assert.True(op.Readable);

        UndoReplaceContents.ReleaseZipsInTheHeldPlace(op, _root, null);
        Assert.False(File.Exists(leftOut));
        Assert.True(File.Exists(after));
        Assert.True(File.Exists(UndoDoor.FullPath(_root, BeforeZip)));
    }
}
