using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.SharedMedia;

namespace Plantoir.Tests;

/// <summary>
/// <c>course-management.json</c> → <c>backups.sharedMedia.restoreCases</c> (#912 W6):
/// each case run through a real store as <c>howToRunARestoreCase</c> says. A
/// translation of the mac's <c>SharedMediaContractTests.testEveryRestoreCaseIsWhatTheContractSays</c>
/// (209 to 284), one theory row per case, so a case means the same on both platforms.
/// </summary>
public sealed class SharedMediaRestoreContractTests : IDisposable
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary>Every <c>expect…</c> key this runner reads and judges.</summary>
    private static readonly HashSet<string> ExpectKeysRead = new(StringComparer.Ordinal)
    {
        "expectMissing",
        "expectCanBeRestored",
        "expectFromTheCourse",
    };

    private const string BackupName = "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip";

    private readonly string _root = RunOwnedTempFolders.Create("plantoir-912-restore-contract-");

    // ---- Computed properties -------------------------------------------------------

    private static JsonArray RestoreCases =>
        ContractLoader.LoadJson("course-management.json")["backups"]!["sharedMedia"]!["restoreCases"]!.AsArray();

    public static IEnumerable<object[]> CaseNames()
    {
        foreach (var restoreCase in RestoreCases)
        {
            yield return new object[] { restoreCase!["name"]!.GetValue<string>() };
        }
    }

    // ---- Initializer ---------------------------------------------------------------

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ---- Tests ---------------------------------------------------------------------

    /// <summary>Reads only the contract: it guards the theory's rows (green before W6's product too).</summary>
    [Fact]
    public void TheCaseCountIsAtLeastSix()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var restoreCase in RestoreCases)
        {
            names.Add(restoreCase!["name"]!.GetValue<string>());
        }
        Assert.True(RestoreCases.Count >= 6, "restoreCases holds " + RestoreCases.Count);
        Assert.Equal(RestoreCases.Count, names.Count);
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void EveryRestoreCaseIsWhatTheContractSays(string name)
    {
        JsonNode restoreCase = FindCase(name);
        foreach (var property in restoreCase.AsObject())
        {
            if (property.Key.StartsWith("expect", StringComparison.Ordinal) && !ExpectKeysRead.Contains(property.Key))
            {
                Assert.Fail($"{name}: the runner does not read {property.Key}");
            }
        }

        string top = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        string courses = Path.Combine(top, "courses");
        string current = Path.Combine(courses, "ICS3U");
        WriteBytes(Path.Combine(current, "course_config.json"), "{}"u8.ToArray());
        var store = new SharedMediaStore(courses);

        List<SharedMediaList.MediaFile> media = [];
        List<SharedMediaList.MediaFolder> folders = [new SharedMediaList.MediaFolder("Media")];
        Dictionary<string, byte[]> bytesForPath = new(StringComparer.Ordinal);
        foreach (var file in restoreCase["files"]!.AsArray())
        {
            string path = file!["path"]!.GetValue<string>();
            byte[] bytes = RandomNumberGenerator.GetBytes(2000);
            bytesForPath[path] = bytes;
            string checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            string parent = SharedMediaRestore.FolderPart(path);
            if (parent != "Media")
            {
                folders.Add(new SharedMediaList.MediaFolder(parent));
            }
            media.Add(new SharedMediaList.MediaFile(path, checksum, bytes.Length, DateTimeOffset.FromUnixTimeSeconds(1_700_000_000)));
            string kept = Path.Combine(store.StoreFolder, SharedMediaNames.StoreFileOf(checksum).Replace('/', '\\'));
            switch (file["where"]!.GetValue<string>())
            {
                case "store":
                    WriteBytes(kept, bytes);
                    break;
                case "damagedInStore":
                    WriteBytes(kept, RandomNumberGenerator.GetBytes(2000));
                    break;
                case "course":
                    string lastPart = path.Substring(path.LastIndexOf('/') + 1);
                    WriteBytes(Path.Combine(current, "Media", "elsewhere", lastPart), bytes);
                    break;
                case "nowhere":
                    break;
                default:
                    Assert.Fail($"{name}: the runner does not know where {file["where"]}");
                    break;
            }
        }
        var list = new SharedMediaList
        {
            Course = "ICS3U",
            BackupName = BackupName,
            WrittenAt = DateTimeOffset.UtcNow,
            Host = "TEST",
            Media = media,
            Folders = folders,
        };

        List<string> expectedMissing = [];
        foreach (var path in restoreCase["expectMissing"]!.AsArray())
        {
            expectedMissing.Add(path!.GetValue<string>());
        }
        bool expectedCanBeRestored = restoreCase["expectCanBeRestored"]!.GetValue<bool>();
        int expectedFromTheCourse = restoreCase["expectFromTheCourse"]!.GetValue<int>();

        SharedMediaRestore restore = store.BeginRestore(list, current);
        try
        {
            Assert.Equal(expectedMissing, restore.Missing);
            Assert.Equal(expectedCanBeRestored, restore.CanBeRestored);
            if (restore.CanBeRestored)
            {
                string payload = Path.Combine(top, "staging", "ICS3U");
                SharedMediaRestore.Filled filled = restore.Fill(payload, BackupName);
                Assert.Equal(expectedMissing, filled.Missing);
                Assert.Equal(expectedFromTheCourse, filled.FilesTakenFromTheCourse);
                foreach (SharedMediaList.MediaFile file in media)
                {
                    string restored = Path.Combine(payload, file.Path.Replace('/', '\\'));
                    if (filled.Missing.Contains(file.Path))
                    {
                        Assert.False(File.Exists(restored), $"{name}: {file.Path} is not written");
                        continue;
                    }
                    Assert.Equal(bytesForPath[file.Path], File.ReadAllBytes(restored));
                }
                Assert.True(Directory.Exists(Path.Combine(payload, "Media")), $"{name}: the Media folder is made, empty or not");
            }
        }
        finally
        {
            restore.End();
        }
    }

    // ---- Functions: helpers --------------------------------------------------------

    private static JsonNode FindCase(string name)
    {
        foreach (var restoreCase in RestoreCases)
        {
            if (restoreCase!["name"]!.GetValue<string>() == name)
            {
                return restoreCase;
            }
        }
        throw new InvalidOperationException("no restore case named " + name);
    }

    private static void WriteBytes(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}
