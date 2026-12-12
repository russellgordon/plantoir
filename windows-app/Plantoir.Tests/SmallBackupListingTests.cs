using System.Globalization;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// #912 W11a (the mac's 785b-5a-1): a small backup is listed, sorted and pruned
/// exactly as its whole twin, and nothing else new is listed. A translation of the
/// mac's <c>SharedMediaContractTests</c> <c>testTheNamesAreReadAsTheContractSays</c>,
/// <c>testTodaysParserListsASmallBackupAsItsWholeTwin</c> and
/// <c>testASmallBackupIsShownInSentencesAsItsWholeTwin</c>, <c>BackupTests</c>
/// <c>testASmallBackupIsListedAndTheStoreIsNot</c> and <c>CourseArchiverTests</c>
/// <c>testSmallAndWholeAssistantCopiesArePrunedTogether</c>. Every name case is read
/// from <c>course-management.json → backups.sharedMedia.nameCases</c>, never retyped.
/// </summary>
public sealed class SmallBackupListingTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "ICS3U";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"plantoir-small-listing-{Guid.NewGuid():N}");

    // MARK: - Computed properties

    private static JsonObject SharedMedia =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!.AsObject();

    private static JsonArray NameCases => SharedMedia["nameCases"]!.AsArray();

    // MARK: - Initializer

    public SmallBackupListingTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // MARK: - Functions

    /// <summary>A guard, green on the base: the store's name rules and the frozen parser read the cases as the contract says.</summary>
    [Fact]
    public void TheNamesAreReadAsTheContractSays()
    {
        Assert.Equal(SharedMedia["nameEnding"]!.ToString(), SharedMediaNames.SmallBackupEnding);
        Assert.Equal(7, NameCases.Count);
        foreach (JsonNode? nameCase in NameCases)
        {
            string name = nameCase!["name"]!.ToString();
            bool small = nameCase["small"]!.GetValue<bool>();
            string? behindPlaceholder = nameCase.AsObject().ContainsKey("behindPlaceholder")
                ? nameCase["behindPlaceholder"]?.ToString()
                : null;
            bool readByOlderVersions = nameCase["readByOlderVersions"]!.GetValue<bool>();

            Assert.True(SharedMediaNames.IsSmallBackupName(name) == small, name);
            Assert.Equal(behindPlaceholder, SharedMediaNames.SmallBackupNameBehindPlaceholder(name));
            Assert.True(FrozenBackupNames.IsListed(name, Code) == readByOlderVersions, name);
        }
    }

    [Fact]
    public void TodaysParserListsASmallBackupAsItsWholeTwin()
    {
        foreach (JsonNode? nameCase in NameCases)
        {
            string name = nameCase!["name"]!.ToString();
            Assert.True(nameCase.AsObject().ContainsKey("listedAs"), name + " has no listedAs");
            string? listedAs = nameCase["listedAs"]?.ToString();
            bool small = nameCase["small"]!.GetValue<bool>();

            BackupItem? listed = BackupItem.From(@"C:\x\" + name, Code);
            Assert.True((listed is not null) == (listedAs is not null), name);
            if (small)
            {
                Assert.False(FrozenBackupNames.IsListed(name, Code), name);
            }
            if (listed is null || listedAs is null)
            {
                continue;
            }

            BackupItem twin = BackupItem.From(@"C:\x\" + listedAs, Code)!;
            Assert.Equal(twin.CourseCode, listed.CourseCode);
            Assert.Equal(twin.BackedUpAt, listed.BackedUpAt);
            Assert.Equal(twin.Maker, listed.Maker);
            Assert.Equal(twin.Title, listed.Title);
            foreach (ClassNoun noun in new[] { ClassNoun.Class, ClassNoun.Meeting })
            {
                Assert.Equal(twin.SubtitleFor(noun), listed.SubtitleFor(noun));
                Assert.Equal(twin.KeptDescriptionFor(noun), listed.KeptDescriptionFor(noun));
            }
            Assert.True(listed.IsSmall == small, name);
            Assert.Equal(@"C:\x\" + name, listed.FilePath);
            Assert.Equal(listedAs, BackupItem.NameAsShown(name));
        }
    }

    /// <summary>A guard, green on the base: the strip moves from ShownInBackups into BackupItem.From.</summary>
    [Fact]
    public void ASmallBackupIsShownInSentencesAsItsWholeTwin()
    {
        const string smallName = "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip";
        const string wholeName = "ICS3U_backup_2026-11-13_183800_assistant-section1.zip";

        (string Code, string When) small = SharedMediaWording.ShownInBackups(smallName);
        (string Code, string When) whole = SharedMediaWording.ShownInBackups(wholeName);

        Assert.Equal(whole, small);
        Assert.NotEqual(SharedMediaWording.WhenNotRead, small.When);
    }

    [Fact]
    public void ASmallBackupIsListedAndTheStoreIsNot()
    {
        string workspace = Path.Combine(_root, "workspace");
        string backups = Path.Combine(Workspace.CoursesDirectory(workspace), SharedMediaNames.BackupsFolder);
        string course = Path.Combine(backups, Code);
        string store = Path.Combine(backups, SharedMediaNames.StoreFolder);
        Directory.CreateDirectory(course);

        const string wholeName = "ICS3U_backup_2026-11-12_090000.zip";
        const string smallName = "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip";
        File.WriteAllText(Path.Combine(course, wholeName), "z");
        File.WriteAllText(Path.Combine(course, smallName), "z");
        File.WriteAllText(Path.Combine(course, ".writing-6F1C2A6E-2B7D-4C1A-9E55-0A1B2C3D4E5F.zip"), "z");

        string checksum = new string('a', 2) + new string('b', 62);
        WriteInto(store, SharedMediaNames.Lock);
        WriteInto(store, "sweep-THIS-PC.json");
        WriteInto(store, Path.Combine(SharedMediaNames.FilesFolder, checksum.Substring(0, 2), checksum));
        WriteInto(store, Path.Combine(SharedMediaNames.ListsFolder, "backup-" + smallName + ".json"));
        WriteInto(store, Path.Combine(SharedMediaNames.PendingFolder, "x.json"));

        List<BackupItem> listed = Workspace.FindBackups(workspace);

        Assert.Equal(2, listed.Count);
        Assert.Equal(smallName, Path.GetFileName(listed[0].FilePath));
        Assert.Equal(wholeName, Path.GetFileName(listed[1].FilePath));
        Assert.True(listed[0].IsSmall);
        Assert.False(listed[1].IsSmall);
        foreach (BackupItem item in listed)
        {
            Assert.NotEqual(SharedMediaNames.StoreFolder, item.CourseCode);
        }
        Assert.Empty(Workspace.FindArchivedItems(workspace));
    }

    [Fact]
    public void SmallAndWholeAssistantCopiesArePrunedTogether()
    {
        string courses = Path.Combine(_root, "prune", "courses");
        string dir = CourseArchiver.BackupsDirectory(courses, Code);
        Directory.CreateDirectory(dir);

        DateTime first = new DateTime(2026, 11, 13, 18, 0, 0);
        var names = new List<string>();
        for (int index = 0; index < 7; index++)
        {
            string stamp = first.AddMinutes(index).ToString(ArchivedItem.StampFormat, CultureInfo.InvariantCulture);
            string ending = index % 2 == 0 ? SharedMediaNames.SmallBackupEnding : "";
            string name = $"{Code}_backup_{stamp}_assistant-section1{ending}.zip";
            File.WriteAllText(Path.Combine(dir, name), "z");
            names.Add(name);
        }
        string teacherStamp = first.AddDays(-30).ToString(ArchivedItem.StampFormat, CultureInfo.InvariantCulture);
        string teachersSmall = $"{Code}_backup_{teacherStamp}{SharedMediaNames.SmallBackupEnding}.zip";
        File.WriteAllText(Path.Combine(dir, teachersSmall), "z");

        CourseArchiver.PruneBackups(Code, courses, new DateTime(2026, 12, 1));

        for (int index = 0; index < 7; index++)
        {
            bool shouldRemain = index >= 2;
            Assert.True(File.Exists(Path.Combine(dir, names[index])) == shouldRemain,
                names[index] + (shouldRemain ? " should remain" : " should have been pruned"));
        }
        Assert.True(File.Exists(Path.Combine(dir, teachersSmall)), "a teacher's small copy is never pruned");
    }

    private static void WriteInto(string folder, string relativePath)
    {
        string path = Path.Combine(folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{}");
    }
}

/// <summary>
/// The backup-name parser of the last Windows release, v1.9.3
/// (<c>git show v1.9.3:windows-app/Plantoir.Core/Models/BackupItem.cs</c>,
/// <c>BackupItem.From</c> and <c>BackupMaker.Reading</c>), copied as it was and
/// answering only whether a name is listed. It stands for every copy of Plantoir
/// already on a teacher's computer, so it must never change: an older version
/// must still leave every small backup's name unlisted (owed items 1 and 8).
/// </summary>
internal static class FrozenBackupNames
{
    public static bool IsListed(string fileName, string courseCode)
    {
        if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return false;
        string name = Path.GetFileNameWithoutExtension(fileName);
        string expectedPrefix = courseCode + "_backup_";
        if (!name.StartsWith(expectedPrefix, StringComparison.Ordinal)) return false;

        string remainder = name[expectedPrefix.Length..];
        string[] pieces = remainder.Split('_');
        if (pieces.Length < 2 || pieces.Length > 3) return false;

        string timePiece = pieces[1];
        int dash = timePiece.IndexOf('-');
        if (dash >= 0)
        {
            if (!int.TryParse(timePiece[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int counter)
                || counter < 2)
                return false;
            timePiece = timePiece[..dash];
        }
        string stamp = pieces[0] + "_" + timePiece;
        if (!DateTime.TryParseExact(stamp, "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture,
                                    DateTimeStyles.None, out DateTime _))
            return false;

        if (pieces.Length == 3)
        {
            return MakerIsRead(pieces[2]);
        }
        return true;
    }

    private static bool MakerIsRead(string piece)
    {
        const string assistantPrefix = "assistant-section";
        if (piece.StartsWith(assistantPrefix, StringComparison.Ordinal))
        {
            if (int.TryParse(piece[assistantPrefix.Length..], out int _))
                return true;
        }
        const string menuPrefix = "menu-section";
        if (piece.StartsWith(menuPrefix, StringComparison.Ordinal))
        {
            if (int.TryParse(piece[menuPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int _))
                return true;
        }
        return false;
    }
}
