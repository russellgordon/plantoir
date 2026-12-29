using System.Text.Json.Nodes;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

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
        "CourseSummary",
        "CopiedSoFar",
        "ReferenceImport.Size(",
    ];

    /// <summary>
    /// What a trail line's size was built from: the old "(15.9 MB, 2.0 s)" of
    /// the two "backed up the course as" lines, the import's
    /// "({Size(bytes)} in …)", and the deleted backups' ", … together".
    /// </summary>
    private static readonly string[] TrailSizeTokens =
    [
        " MB",
        "KB",
        "Size(",
        "bytes",
        "together",
    ];

    /// <summary>Where a trail line that once named a size is built: every such statement in these files is scanned.</summary>
    private static readonly string[] TrailFiles =
    [
        "Plantoir.Core/Assist/AssistWorkspace.cs",
        "Plantoir.Core/Models/ReferenceImport.cs",
    ];

    /// <summary>How each scanned statement begins: a trail note, or a helper that builds a trail line.</summary>
    private static readonly string[] TrailStatementOpeners =
    [
        "ActivityTrail.Note(",
        "static string TrailLine(",
        "static string MenuBackedUpLine(",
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
                // The table of files GitHub refuses as too large (#669) names each file's size:
                // that is the reason for the refusal, and no backup's size.
                if (lines[index].Contains("\"filesTooLargeForGitHub\"", StringComparison.Ordinal)) continue;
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
    public void NoTrailLineNamesASize()
    {
        // The Classes menu's line, exactly: its file name and its time, never a size.
        Assert.Equal("the Classes menu backed up the course as ICS3U_backup_2026-09-01_120000.zip (2.0 s)",
            AssistWorkspace.MenuBackedUpLine(SubjectMenuLayout.Menu.Classes, ClassNoun.Class,
                                             "ICS3U_backup_2026-09-01_120000.zip", 2.0));

        // The lines written in place (the assistant's backup, the import): every
        // statement that builds a trail line in their files, read for a size.
        var found = new List<string>();
        foreach (string relative in TrailFiles)
        {
            string file = Path.Combine(WindowsApp, relative.Replace('/', Path.DirectorySeparatorChar));
            string code = UndoWriterScanTests.WithoutComments(File.ReadAllText(file), file);
            foreach (string opener in TrailStatementOpeners)
            {
                int start = code.IndexOf(opener, StringComparison.Ordinal);
                while (start >= 0)
                {
                    int end = code.IndexOf(';', start);
                    if (end < 0) end = code.Length;
                    string statement = code.Substring(start, end - start);
                    foreach (string token in TrailSizeTokens)
                    {
                        if (statement.Contains(token, StringComparison.Ordinal))
                        {
                            int line = 1;
                            for (int index = 0; index < start; index++)
                            {
                                if (code[index] == '\n') line++;
                            }
                            found.Add($"{relative}:{line}: {token}");
                        }
                    }
                    start = code.IndexOf(opener, end, StringComparison.Ordinal);
                }
            }
        }
        Assert.True(found.Count == 0, "A trail line still names a size:\n" + string.Join("\n", found));
    }

    [Fact]
    public void TheImportSaysNoSize()
    {
        // ReferenceImportTests compares the contract to Windows only, so a
        // Windows-only sentence with a size would pass there: this is its guard.
        var found = new List<string>();
        foreach (KeyValuePair<string, string> sentence in ReferenceImport.Wording)
        {
            if (sentence.Key is "courseSummary" or "copiedSoFar") found.Add($"key {sentence.Key}");
            if (sentence.Value.Contains("{size}", StringComparison.Ordinal)) found.Add($"{sentence.Key}: {{size}}");
            if (sentence.Value.Contains("{copied}", StringComparison.Ordinal)) found.Add($"{sentence.Key}: {{copied}}");
        }
        Assert.True(found.Count == 0, "Import for Reference still says a size:\n" + string.Join("\n", found));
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
