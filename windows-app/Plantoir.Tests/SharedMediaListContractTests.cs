using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// <c>file-formats.json</c> → <c>sharedMediaStore</c> (#912 W2): every list the
/// store holds (a backup's list, a pending list, an Undo list) reads and writes
/// exactly as the format says, so a list either app wrote is read the same by the
/// other. A translation of the mac's <c>SharedMediaContractTests</c>
/// (<c>testTheNamesAreReadAsTheContractSays</c>, the <c>small</c> half only;
/// <c>testTheFormatsExampleListReadsAndWritesBack</c>) and
/// <c>SharedMediaStoreTests</c> (<c>testAListThatPointsOutsideMediaIsRefused</c>,
/// <c>testAPathIsSplitOnTheSlashByte</c>,
/// <c>testABackslashBeforeACombiningMarkIsRefusedByTheListsOwnRule</c>).
/// </summary>
public sealed class SharedMediaListContractTests
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Tokens that compare or split text by anything but its UTF-16 code units.</summary>
    private static readonly string[] ForbiddenTokens =
    [
        "Normalize(",
        "StringInfo",
        "TextElement",
        "CompareInfo",
        "CurrentCulture",
        "InvariantCultureIgnoreCase",
        "OrdinalIgnoreCase",
    ];

    private static readonly string SixtyFourA = new('a', 64);

    // ---- Computed properties -------------------------------------------------------

    private static JsonNode Store => ContractLoader.LoadJson("file-formats.json")["sharedMediaStore"]!;

    private static JsonNode SharedMedia => ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!;

    // ---- Functions -----------------------------------------------------------------

    [Fact]
    public void TheFormatsExampleListReadsAndWritesBack()
    {
        JsonNode list = Store["list"]!;
        byte[] example = Encoding.UTF8.GetBytes(list["example"]!.ToJsonString());

        SharedMediaList decoded = SharedMediaList.Decode(example);
        Assert.Equal(2, decoded.Media.Count);
        Assert.Equal(4, decoded.Folders.Count);
        SharedMediaList again = SharedMediaList.Decode(decoded.Encode());
        Assert.Equal(decoded, again);
        Assert.Equal(2, again.Checksums.Count);

        JsonNode layout = Store["layout"]!;
        Assert.NotNull(layout["files/<aa>/<sha256>"]);
        Assert.NotNull(layout["lists/undo-<step id>.json"]);
        Assert.NotNull(layout["lists/backup-<zip name>.json"]);
        Assert.NotNull(layout["pending/<uuid>.json"]);
        Assert.NotNull(layout["sweep-<computer>.json"]);
        Assert.NotNull(layout[".lock"]);
        Assert.Equal("files/aa/" + SixtyFourA, SharedMediaNames.StoreFileOf(SixtyFourA));
        Assert.Equal("lists/undo-PC-7.json", SharedMediaNames.UndoListOf("PC-7"));
        Assert.Equal("lists/backup-X_shared-media.zip.json", SharedMediaNames.BackupListOf("X_shared-media.zip"));
        Assert.Equal("pending/abc.json", SharedMediaNames.PendingListOf("abc"));
        Assert.Equal("sweep-PC.json", SharedMediaNames.SweepRecordOf("PC"));
        Assert.Equal(".lock", SharedMediaNames.Lock);
        Assert.Equal("X_shared-media.zip", SharedMediaNames.ZipNameOfBackupList("backup-X_shared-media.zip.json"));
        Assert.Equal("PC-7", SharedMediaNames.StepIdOfUndoList("undo-PC-7.json"));
        Assert.Null(SharedMediaNames.ZipNameOfBackupList("undo-PC-7.json"));
        Assert.Null(SharedMediaNames.StepIdOfUndoList(".undo-PC-7.json"));
        Assert.True(SharedMediaNames.IsSweepRecordName("sweep-PC.json"));
        Assert.False(SharedMediaNames.IsSweepRecordName("sweep-PC.json.writing"));
        Assert.Equal(".shared-media", SharedMediaNames.StoreFolder);
        Assert.Equal(".plantoir-backup.json", SharedMediaNames.Marker);

        // Only format 1 is read: a list of another number is refused, naming it.
        JsonObject otherFormat = list["example"]!.DeepClone().AsObject();
        otherFormat["format"] = 2;
        SharedMediaListException wrong = Assert.Throws<SharedMediaListException>(
            () => SharedMediaList.Decode(Encoding.UTF8.GetBytes(otherFormat.ToJsonString())));
        Assert.Equal(SharedMediaListProblem.WrongFormat, wrong.Problem);
        Assert.Equal("2", wrong.Detail);

        // A checksum is 64 LOWER-case hexadecimal digits.
        JsonObject upperCase = list["example"]!.DeepClone().AsObject();
        string upper = new('A', 64);
        upperCase["media"]![0]!["sha256"] = upper;
        SharedMediaListException bad = Assert.Throws<SharedMediaListException>(
            () => SharedMediaList.Decode(Encoding.UTF8.GetBytes(upperCase.ToJsonString())));
        Assert.Equal(SharedMediaListProblem.BadChecksum, bad.Problem);
        Assert.Equal(upper, bad.Detail);
        Assert.False(SharedMediaList.IsChecksum(upper));
        Assert.True(SharedMediaList.IsChecksum(SixtyFourA));
        Assert.False(SharedMediaList.IsChecksum(new string('a', 63)));

        // Every field the mac requires is required.
        string[] required = ["format", "course", "backup", "writtenAt", "host", "media", "folders"];
        foreach (string field in required)
        {
            JsonObject without = list["example"]!.DeepClone().AsObject();
            without.Remove(field);
            SharedMediaListException missing = Assert.Throws<SharedMediaListException>(
                () => SharedMediaList.Decode(Encoding.UTF8.GetBytes(without.ToJsonString())));
            Assert.Equal(SharedMediaListProblem.MissingField, missing.Problem);
            Assert.Equal(field, missing.Detail);
        }
        SharedMediaListException notJson = Assert.Throws<SharedMediaListException>(
            () => SharedMediaList.Decode(Encoding.UTF8.GetBytes("not a list")));
        Assert.Equal(SharedMediaListProblem.NotJson, notJson.Problem);
    }

    [Fact]
    public void EveryUnsafeExampleIsRefused()
    {
        JsonArray unsafeExamples = Store["list"]!["unsafeExamples"]!.AsArray();
        Assert.Equal(5, unsafeExamples.Count);
        foreach (JsonNode? node in unsafeExamples)
        {
            string path = node!.GetValue<string>();
            Assert.False(SharedMediaList.IsSafeMediaPath(path), path);
            SharedMediaListException refused = Assert.Throws<SharedMediaListException>(
                () => SharedMediaList.Decode(ListHolding(path)));
            Assert.Equal(SharedMediaListProblem.UnsafePath, refused.Problem);
            Assert.Equal(path, refused.Detail);
        }
    }

    [Fact]
    public void APathIsSplitOnTheSlashOnly()
    {
        // A "/" followed by a combining mark is one text element; the list splits on the code unit.
        string umlautFirst = "Media/̈Bild.png";
        Assert.True(SharedMediaList.IsSafeMediaPath(umlautFirst));
        Assert.Equal(["Media", "̈Bild.png"], SharedMediaList.PathParts(umlautFirst));
        Assert.True(SharedMediaList.IsSafeMediaPath("Media/combo/́lead.png"));
        Assert.Equal(["Media", "sub", "", "x"], SharedMediaList.PathParts("Media/sub//x"));

        // A backslash followed by a combining mark is still a backslash.
        string backslashThenMark = "Media/a\\̈b.png";
        Assert.False(SharedMediaList.IsSafeMediaPath(backslashThenMark));
        SharedMediaListException refused = Assert.Throws<SharedMediaListException>(
            () => SharedMediaList.Decode(ListHolding(backslashThenMark)));
        Assert.Equal(SharedMediaListProblem.UnsafePath, refused.Problem);
        Assert.Equal(["Media", "a\\̈b.png"], SharedMediaList.PathParts(backslashThenMark));

        // A precomposed and a decomposed name are two files, kept exactly as given.
        string precomposed = "Media/café.png";
        string decomposed = "Media/café.png";
        DateTimeOffset moment = new(2026, 11, 13, 18, 38, 0, TimeSpan.Zero);
        SharedMediaList list = new()
        {
            Course = "ICS3U",
            BackupName = "ICS3U_backup_2026-11-13_183800_shared-media.zip",
            WrittenAt = moment,
            Host = "PC",
            Media =
            [
                new SharedMediaList.MediaFile(precomposed, SixtyFourA, 1, moment),
                new SharedMediaList.MediaFile(decomposed, new string('b', 64), 2, moment),
            ],
            Folders = [new SharedMediaList.MediaFolder("Media")],
        };
        SharedMediaList again = SharedMediaList.Decode(list.Encode());
        Assert.Equal(precomposed, again.Media[0].Path);
        Assert.Equal(decomposed, again.Media[1].Path);
        Assert.NotEqual(again.Media[0].Path, again.Media[1].Path);
        Assert.Equal(list, again);
    }

    [Fact]
    public void AListThatPointsOutsideMediaIsRefused()
    {
        string[] unsafePaths =
        [
            "Media/../course_config.json", "/etc/hosts", "Media//x.png", "Media\\x.png", "Pages/x.png", "Media",
            "Media/\\́x.png", "Media/./x.png", "Media/x.png/", "media/x.png", "Media/a\0b.png",
        ];
        foreach (string path in unsafePaths)
        {
            Assert.Throws<SharedMediaListException>(() => SharedMediaList.Decode(ListHolding(path)));
            if (path != "Media")
            {
                Assert.False(SharedMediaList.IsSafeMediaPath(path), path);
            }
        }

        // A folder entry that is exactly Media is the folder itself, and is read.
        Assert.False(SharedMediaList.IsSafeMediaPath("Media"));
        SharedMediaList withMediaFolder = SharedMediaList.Decode(ListHolding("Media/x.png"));
        Assert.Single(withMediaFolder.Folders);
        Assert.Equal("Media", withMediaFolder.Folders[0].Path);

        // A folder entry outside Media is refused as a file's is.
        string folderOutside = Encoding.UTF8.GetString(ListHolding("Media/x.png")).Replace(
            "{\"path\":\"Media\",\"mode\":493}", "{\"path\":\"Media/..\",\"mode\":493}", StringComparison.Ordinal);
        SharedMediaListException refused = Assert.Throws<SharedMediaListException>(
            () => SharedMediaList.Decode(Encoding.UTF8.GetBytes(folderOutside)));
        Assert.Equal(SharedMediaListProblem.UnsafePath, refused.Problem);
        Assert.Equal("Media/..", refused.Detail);
    }

    [Fact]
    public void TheNamesAreReadAsTheContractSays()
    {
        Assert.Equal(SharedMedia["nameEnding"]!.GetValue<string>(), SharedMediaNames.SmallBackupEnding);
        JsonArray cases = SharedMedia["nameCases"]!.AsArray();
        Assert.True(cases.Count >= 7);
        foreach (JsonNode? testCase in cases)
        {
            string name = testCase!["name"]!.GetValue<string>();
            bool small = testCase["small"]!.GetValue<bool>();
            Assert.True(small == SharedMediaNames.IsSmallBackupName(name), name);
            string? behind = testCase["behindPlaceholder"]?.GetValue<string>();
            Assert.Equal(behind, SharedMediaNames.SmallBackupNameBehindPlaceholder(name));
        }
    }

    [Fact]
    public void AHoldReadsAndWritesBack()
    {
        DateTimeOffset written = new(2026, 11, 13, 18, 38, 0, 123, TimeSpan.Zero);
        SharedMediaHold pending = new()
        {
            Kind = SharedMediaHoldKind.Pending,
            Id = "6F1C2A6E-2B7D-4C1A-9E55-0A1B2C3D4E5F",
            WrittenAt = written,
            Host = "PC",
            Pid = 4242,
            Checksums = new HashSet<string>(StringComparer.Ordinal) { SixtyFourA, new string('b', 64) },
            FinishedAt = written.AddMinutes(2),
        };
        Assert.Equal(pending, SharedMediaHold.Decode(pending.Encode()));

        SharedMediaHold undo = new()
        {
            Kind = SharedMediaHoldKind.Undo,
            Id = "PC-7",
            WrittenAt = written,
            Host = "PC",
            Pid = 0,
            Checksums = new HashSet<string>(StringComparer.Ordinal) { SixtyFourA },
        };
        SharedMediaHold undoAgain = SharedMediaHold.Decode(undo.Encode());
        Assert.Equal(undo, undoAgain);
        Assert.Null(undoAgain.FinishedAt);
        JsonObject undoObject = JsonNode.Parse(undo.Encode())!.AsObject();
        Assert.False(undoObject.ContainsKey("pid"));
        Assert.Equal("undo", undoObject["kind"]!.GetValue<string>());

        // A pending list without its pid is refused; an Undo list needs none.
        JsonObject withoutPid = JsonNode.Parse(pending.Encode())!.AsObject();
        withoutPid.Remove("pid");
        SharedMediaListException missing = Assert.Throws<SharedMediaListException>(
            () => SharedMediaHold.Decode(Encoding.UTF8.GetBytes(withoutPid.ToJsonString())));
        Assert.Equal("pid", missing.Detail);

        // A hold of another format number is refused.
        JsonObject otherFormat = JsonNode.Parse(undo.Encode())!.AsObject();
        otherFormat["format"] = 2;
        SharedMediaListException wrong = Assert.Throws<SharedMediaListException>(
            () => SharedMediaHold.Decode(Encoding.UTF8.GetBytes(otherFormat.ToJsonString())));
        Assert.Equal(SharedMediaListProblem.WrongFormat, wrong.Problem);

        // A kind this version does not know is refused.
        JsonObject otherKind = JsonNode.Parse(undo.Encode())!.AsObject();
        otherKind["kind"] = "backup";
        Assert.Throws<SharedMediaListException>(
            () => SharedMediaHold.Decode(Encoding.UTF8.GetBytes(otherKind.ToJsonString())));
    }

    [Fact]
    public void AMomentIsReadWithOrWithoutMilliseconds()
    {
        DateTimeOffset? withMilliseconds = SharedMediaMoments.Read("2026-11-13T18:38:00.000Z");
        DateTimeOffset? without = SharedMediaMoments.Read("2026-11-13T18:38:00Z");
        Assert.NotNull(withMilliseconds);
        Assert.NotNull(without);
        Assert.Equal(withMilliseconds, without);
        Assert.Equal(new DateTimeOffset(2026, 11, 13, 18, 38, 0, TimeSpan.Zero), without);
        Assert.Equal("2026-11-13T18:38:00.000Z", SharedMediaMoments.Text(without!.Value));
        Assert.Equal("2026-11-13T18:38:00.250Z", SharedMediaMoments.Text(
            new DateTimeOffset(2026, 11, 13, 13, 38, 0, 250, TimeSpan.FromHours(-5))));
        Assert.Null(SharedMediaMoments.Read("13 November 2026"));
        Assert.Null(SharedMediaMoments.Read(""));
    }

    [Fact]
    public void TheFolderUsesNoTextElementOrNormalisation()
    {
        string folder = Path.Combine(WindowsApp, "Plantoir.Core", "SharedMedia");
        List<string> hits = [];
        int scanned = 0;
        foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            scanned++;
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                foreach (string token in ForbiddenTokens)
                {
                    if (lines[index].Contains(token, StringComparison.Ordinal))
                    {
                        hits.Add(Path.GetFileName(file) + ":" + (index + 1) + " " + token);
                    }
                }
            }
        }
        Assert.True(scanned >= 4, "scanned " + scanned + " files in " + folder);
        Assert.True(hits.Count == 0, string.Join("\n", hits));
    }

    // ---- Helpers -------------------------------------------------------------------

    /// <summary>A list whose one media file sits at <paramref name="path"/>, with Media as its one folder.</summary>
    private static byte[] ListHolding(string path)
    {
        JsonObject file = new()
        {
            ["path"] = path,
            ["sha256"] = SixtyFourA,
            ["size"] = 1,
            ["modified"] = "2026-11-13T18:38:00.000Z",
            ["mode"] = 420,
        };
        JsonObject folder = new() { ["path"] = "Media", ["mode"] = 493 };
        JsonObject list = new()
        {
            ["format"] = 1,
            ["kind"] = "backup",
            ["course"] = "X",
            ["backup"] = "b",
            ["writtenAt"] = "2026-11-13T18:38:00.000Z",
            ["host"] = "h",
            ["folders"] = new JsonArray(folder),
            ["media"] = new JsonArray(file),
        };
        return Encoding.UTF8.GetBytes(list.ToJsonString());
    }

    private static string WindowsApp
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "windows-app", "Plantoir.Core");
                if (Directory.Exists(candidate)) return Path.Combine(dir.FullName, "windows-app");
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }
}
