using System.Text.Json.Nodes;
using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>#1063, what a teacher is shown about backups (<c>backups.howLongItStays</c>, rulings 178, 192 and 200), and where the app takes hold of one.</summary>
public sealed class BackupsShownTests
{
    private static JsonNode Rule => BackupSpaceFixture.Contract["howLongItStays"]!;

    [Fact]
    public void EveryPaneRowsCase()
    {
        foreach (JsonNode? row in Rule["paneRowsCases"]!.AsArray())
        {
            BackupItem item = Item((string)row!["name"]!);
            var expected = row["rows"]!.AsArray()
                .Select(each => ((string)each![0]!, ((string)each[1]!).Replace("{WHEN}", item.WhenDescription))).ToList();
            Assert.Equal(expected, item.PaneRowsFor(ClassPageSchemes.NounReading((string)row["noun"]!)));
        }
    }

    [Theory]
    [InlineData("teacher", "")]
    [InlineData("assistant", "_assistant-section1")]
    [InlineData("menu", "_menu-section1")]
    [InlineData("menu", "_classes-section2")]
    public void HowLongItStaysIsTheContracts(string maker, string suffix)
    {
        BackupItem item = Item($"ICS3U_backup_2026-08-11_221530{suffix}.zip");
        Assert.Equal((string)Rule["label"]!, BackupItem.KeptLabel);
        Assert.Equal((string)Rule["inThePane"]![maker]!, item.KeptDescription);
        Assert.Equal((string)Rule["inAllBackups"]![maker]!, item.KeptInAllBackups);
    }

    /// <summary>
    /// No unit test reaches these windows, so where each takes hold is read:
    /// before the question, and before the restore leaves the window's thread.
    /// </summary>
    [Fact]
    public void ABackupIsHeldFromTheQuestionAndFromThePress()
    {
        AssertInOrder(Source("SidebarPane.xaml.cs"), "public async void ConfirmRestoreBackup(",
                      "using IDisposable inUse = BackupHolds.Hold(item.FilePath);", "await AskWhichRestore(item)");
        AssertInOrder(Source("AssistWindow.xaml.cs"), "private async void RestoreSection_Click(",
                      "BackupHolds.Hold(copy)", "AssistSectionRestore.CheckBeforeRestoring(", "await Task.Run(");
    }

    /// <summary>All Backups has the column and no paragraph; the button is always there and greyed, never hidden.</summary>
    [Fact]
    public void TheScreensUseTheSharedWords()
    {
        Assert.Contains("item.KeptInAllBackups", Source("SidebarPane.xaml.cs"));
        string pane = Source("BackupsSettingsPane.cs");
        Assert.Contains("_showAllBackups.IsEnabled = front is { Workspace.BackupItems.Count: > 0 };", pane);
        Assert.DoesNotContain("_showAllBackups.Visibility", pane);
    }

    private static BackupItem Item(string name) => BackupItem.From(Path.Combine("backups", name), "ICS3U")!;

    private static void AssertInOrder(string source, params string[] pieces)
    {
        int from = 0;
        foreach (string piece in pieces)
        {
            int at = source.IndexOf(piece, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"not there, or not in this order: {piece}");
            from = at + piece.Length;
        }
    }

    /// <summary>A file of the app's Views folder, found above the test assembly.</summary>
    private static string Source(string file)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "Plantoir", "Views", file);
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException(file);
    }
}
