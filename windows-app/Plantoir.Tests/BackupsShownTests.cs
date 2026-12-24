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

    /// <summary>
    /// The one alert waits for the dialog that is up, looks again at whether it
    /// is still wanted here, and is then shown; Back Up Now's own dialogs wait
    /// too. MUST FAIL with either shown by the helper that drops a dialog when
    /// another is up.
    /// </summary>
    [Fact]
    public void TheAlertAndBackUpNowsDialogsWaitForTheDialogThatIsUp()
    {
        string alert = MethodIn(Source("SidebarPane.xaml.cs"), "internal async Task<bool> ShowTheBackupSpaceAlert(");
        AssertInOrder(alert, "await TheSlotIsFree();", "await WhatIsQueuedHasRun();", "PopupHoldingADialog(root) is not null);",
                      "App.Settings.BackupSpaceLimitTold", "WorkingFolder.IsTheSame(", "await ShowWhenTheSlotIsFree(dialog)");
        Assert.DoesNotContain("ShowDialogSafelyAsync(", alert);

        string backUpNow = MethodIn(Source("SidebarPane.xaml.cs"), "private async Task BackUpCourse(Course course)");
        AssertInOrder(backUpNow, "await ShowError(alert.Title, alert.Message, waitForTheSlot: true);",
                      "AlertTitles.BackedUp(course.Code)", "await ShowWhenTheSlotIsFree(dialog);");
        Assert.DoesNotContain("ShowDialogSafelyAsync(", backUpNow);

        // Told only once it was answered.
        AssertInOrder(Source("BackupSpaceNews.cs", "Services"), "ShowTheBackupSpaceAlert(", "if (isAnswered)",
                      "App.Settings.BackupSpaceLimitTold = true;", "App.Settings.Save();");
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

    /// <summary>Every section of the Settings window begins under its title, by the one measure.</summary>
    [Fact]
    public void EverySettingsSectionHasTheSameSpaceRoundIt()
    {
        foreach (string pane in new[] { "Assistant", "Preview", "Obsidian", "Deploying", "Backups" })
            Assert.Contains("Padding = SettingsWindow.PanePadding,", Source(pane + "SettingsPane.cs"));
        Assert.Contains("PanePadding = new(56, 0, 20, 0);", Source("SettingsWindow.cs"));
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

    /// <summary>A method, from its signature to its closing brace.</summary>
    private static string MethodIn(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + signature);
        int end = source.IndexOf("\n    }", start, StringComparison.Ordinal);
        Assert.True(end > start, "no end: " + signature);
        return source[start..end];
    }

    /// <summary>A file of the app's Views folder, or of another of its folders, found above the test assembly.</summary>
    private static string Source(string file, string inFolder = "Views")
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "Plantoir", inFolder, file);
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException(file);
    }
}
