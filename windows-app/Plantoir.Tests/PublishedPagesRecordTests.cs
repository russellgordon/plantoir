using System.Diagnostics;
using Plantoir.Core.Assist;
using Plantoir.Core.Undo;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// #392: deploy.ps1's folder branch records the published pages itself, and
/// the record is released on every rollover. The launcher's function is run
/// as written (lifted between its BEGIN/END markers), through powershell.exe.
/// </summary>
public class PublishedPagesRecordTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-published-record").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static string Function()
    {
        string launcher = File.ReadAllText(Path.Combine(ContractLoader.RepositoryRoot, "deploy.ps1"));
        int start = launcher.IndexOf("# BEGIN Record-PublishedPages", StringComparison.Ordinal);
        int end = launcher.IndexOf("# END Record-PublishedPages", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "deploy.ps1 has no Record-PublishedPages between its markers.");
        return launcher[start..end];
    }

    private string Run(string buildId, string listedId)
    {
        string built = Path.Combine(_root, "built");
        Directory.CreateDirectory(built);
        File.WriteAllText(Path.Combine(built, ".build-id"), buildId + "\n");
        File.WriteAllText(Path.Combine(built, ".visible-pages.json"), $"{{\"buildId\": \"{listedId}\", \"pages\": [\"Concepts/Notes\"]}}");
        string script = Path.Combine(_root, "run.ps1");
        File.WriteAllText(script, Function() + $"\nRecord-PublishedPages '{built}' 'ICS3U' '1' 'folder'\n", new System.Text.UTF8Encoding(true));
        var process = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
        {
            WorkingDirectory = _root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        process.WaitForExit(60_000);
        return Path.Combine(_root, "courses", "ICS3U", ".publish_state", "section1.published-pages");
    }

    [Fact]
    public void ACopyToAFolderRecordsTheListOfItsOwnBuild()
    {
        string folder = Run("build-7", "build-7");
        var fragment = Assert.Single(Directory.GetFiles(folder));
        Assert.EndsWith("-folder.json", fragment);
        Assert.Contains("Concepts/Notes", File.ReadAllText(fragment));
    }

    [Fact]
    public void AListFromAnEarlierBuildIsNeverTakenForThisSites()
    {
        string folder = Run("build-8", "build-7");
        Assert.False(Directory.Exists(folder) && Directory.GetFiles(folder).Length > 0);
    }

    /// <summary>
    /// Every rollover releases the record and the answer in a rollOver step
    /// (#949 S7b1): the fragment moved into its kept folder, the answer
    /// removed, and one Undo of the step puts both back.
    /// </summary>
    [Fact]
    public void EveryRolloverReleasesTheRecordAndTheAnswerAndCanPutThemBack()
    {
        string course = Path.Combine(_root, "courses", "ICS3U");
        string record = Path.Combine(course, ".publish_state", "section1.published-pages");
        Directory.CreateDirectory(record);
        File.WriteAllText(Path.Combine(_root, Plantoir.Core.Models.Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(course, "course_config.json"),
            "{\"course_code\":\"ICS3U\",\"course_name\":\"A course\",\"num_sections\":1,\"section_numbers\":[1],\"per_section_folders\":[\"All Classes\"],\"per_section_files\":[]}");
        File.WriteAllText(Path.Combine(record, "20260901T000000Z-folder.json"), "{}");
        File.WriteAllText(LinksChecklist.AnsweredPathFor(course, 1), """{"offered": [], "leftUnticked": []}""");
        var list = new UndoForThisProcess(Path.Combine(_root, "undo"), null);
        var workspace = new AssistWorkspace(_root, new FakeLauncher()) { Surface = AssistSurface.LocalWindow, UndoList = list, MomentOfTheRollover = new DateTime(2026, 9, 30, 8, 0, 0) };

        workspace.ReleasePublishedPagesForARollover(workspace.Course("ICS3U"), 1);

        Assert.Empty(Directory.GetFiles(record));
        Assert.False(File.Exists(LinksChecklist.AnsweredPathFor(course, 1)));
        Assert.Single(Directory.GetFiles(record + ".previous-2026-09-30_080000"));

        Assert.Equal(UndoOutcomeKind.Undone, list.Door().Undo().Kind);
        Assert.Single(Directory.GetFiles(record));
        Assert.True(File.Exists(LinksChecklist.AnsweredPathFor(course, 1)));
    }
}
