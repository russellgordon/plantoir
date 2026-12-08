using System.Text.Json.Nodes;

namespace Plantoir.Tests;

/// <summary>
/// 785b-7, the Windows twin of the mac's <c>NoBackupShowsASizeTests</c>
/// (Russell, 2026-12-07: "Don't show backup sizes at all. Remember the Time
/// Machine model: don't expose complexity that doesn't help the user."):
/// no screen of the Windows app names what a backup takes, the
/// <c>backups deleted</c> trail line names no size, and the contract carries
/// no backup size for either app to say.
/// </summary>
public class NoBackupShowsASizeTests
{
    // ---- Stored properties

    /// <summary>
    /// What a size on screen was built from. <c>} together"</c> is the end of
    /// the old ", 29.3 MB together" clause; the bare word is not used, because
    /// File Explorer's "reveal together" record is not a size.
    /// </summary>
    private static readonly string[] SizeTokens =
    [
        "BackupSizes",
        "BackupSizeCouldNotBeRead",
        "BackupsSummarySentence",
        "allBackupsSortSize",
        "Column.Size",
        "\"Size\"",
        "take space",
        "} together\"",
    ];

    // ---- Computed properties

    /// <summary><c>windows-app/</c>, found above the test assembly as <c>UndoWriterScanTests</c> finds it.</summary>
    private static string WindowsApp
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 10 && folder is not null; i++, folder = folder.Parent)
            {
                string candidate = Path.Combine(folder.FullName, "windows-app", "Plantoir.Core");
                if (Directory.Exists(candidate)) return Path.Combine(folder.FullName, "windows-app");
            }
            throw new DirectoryNotFoundException("Could not find windows-app/ above the test assembly.");
        }
    }

    /// <summary>Every source the scan reads: the Views, and the trail line's own file.</summary>
    private static List<string> ScannedFiles
    {
        get
        {
            var files = new List<string>();
            char separator = Path.DirectorySeparatorChar;
            foreach (string file in Directory.EnumerateFiles(Path.Combine(WindowsApp, "Plantoir", "Views"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{separator}bin{separator}") || file.Contains($"{separator}obj{separator}")) continue;
                files.Add(file);
            }
            files.Add(Path.Combine(WindowsApp, "Plantoir.Core", "Models", "BackupDeleter.cs"));
            return files;
        }
    }

    // ---- Functions

    [Fact]
    public void NoScreenNamesABackupsSize()
    {
        var found = new List<string>();
        foreach (string file in ScannedFiles)
        {
            string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), file);
            string[] lines = code.Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                foreach (string token in SizeTokens)
                {
                    if (lines[index].Contains(token, StringComparison.Ordinal))
                    {
                        string name = Path.GetRelativePath(WindowsApp, file).Replace('\\', '/');
                        found.Add($"{name}:{index + 1}: {token}");
                    }
                }
            }
        }
        Assert.True(found.Count == 0, "A backup's size is still shown:\n" + string.Join("\n", found));
    }

    [Fact]
    public void TheContractCarriesNoBackupSize()
    {
        var found = new List<string>();
        JsonObject backups = ContractLoader.LoadJson("course-management.json")["backups"]!.AsObject();
        if (backups.ContainsKey("sizeCases")) found.Add("course-management.json: backups.sizeCases");
        JsonNode wordingFile = ContractLoader.LoadJson("assist-wording.json");
        JsonObject wording = (wordingFile["wording"] ?? wordingFile).AsObject();
        foreach (string key in new[] { "backupSizeCouldNotBeRead", "backupSizeCouldNotBeReadShort" })
        {
            if (wording.ContainsKey(key)) found.Add($"assist-wording.json: wording.{key}");
        }
        Assert.True(found.Count == 0, "The contract still carries a backup size:\n" + string.Join("\n", found));
    }
}
