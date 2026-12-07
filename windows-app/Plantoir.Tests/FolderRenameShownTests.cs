using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #899 W8b-19b3: while a Rename folder's claim holds a course, the course's
/// sidebar row says so (its spinner's name and tooltip,
/// <c>undo.wording.renameFolderUnderWaySidebarRow</c>) and the Rename sheet's
/// spinner is named <c>undo.wording.renameFolderUnderWaySpinner</c>; the row's
/// label ends with the claim. The four <c>renameFolderUnderWay…</c> sentences
/// are pinned in ONE place (<c>SpecialFolderRenamerTests</c>). What the window
/// draws is proven by <c>RenameFolderUnderWayUiTests</c>; the source pins here
/// cover what the views must call, as the views are not in this project.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class FolderRenameShownTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-folder-rename-shown-");

    // MARK: - Initializer

    public FolderRenameShownTests()
    {
        CourseActivity.Reset();
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static string Wording(string key) =>
        ContractLoader.LoadJson("shared-rules.json")["undo"]!["wording"]![key]!.ToString();

    private static string WindowsSource(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { ContractLoader.RepositoryRoot, "windows-app" }.Concat(parts).ToArray()));

    [Fact]
    public void TheRowsWorkLabelIsTheContractsWhileAClaimHoldsAndNullAfter()
    {
        Assert.Null(CourseActivity.WorkUnderWay(_folder, "ICS3U"));

        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.NotNull(claim);
        Assert.Equal(Wording("renameFolderUnderWaySidebarRow"), CourseActivity.WorkUnderWay(_folder, "ICS3U"));
        Assert.Null(CourseActivity.WorkUnderWay(_folder, "MPM2D"));

        claim!.Dispose();
        Assert.Null(CourseActivity.WorkUnderWay(_folder, "ICS3U"));
    }

    [Fact]
    public void TheSheetsSpinnerIsNamedByTheContract()
    {
        Assert.Equal(Wording("renameFolderUnderWaySpinner"), CourseActivity.RenamingSpinnerLabel);
    }

    /// <summary>
    /// 19a1 review 1, LOW 3: every <c>Assert.Equal</c> that pins a
    /// <c>SpecialNames.RenameFolderUnderWay…</c> constant is in
    /// <c>SpecialFolderRenamerTests</c>, one per key, four in all.
    /// </summary>
    [Fact]
    public void TheFourUnderWaySentencesArePinnedInOnePlace()
    {
        string pinned = "SpecialNames." + "RenameFolderUnderWay";
        var pins = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(ContractLoader.RepositoryRoot, "windows-app", "Plantoir.Tests"), "*.cs"))
        {
            if (Path.GetFileName(file) == "FolderRenameShownTests.cs") continue;
            foreach (string line in File.ReadAllLines(file))
                if (line.Contains("Assert.Equal(") && line.Contains(pinned))
                    pins.Add(Path.GetFileName(file) + ": " + line.Trim());
        }
        Assert.All(pins, pin => Assert.StartsWith("SpecialFolderRenamerTests.cs: ", pin));
        Assert.Equal(4, pins.Count);
    }

    [Fact]
    public void TheRowsSpinnerIsARealNamedProgressRingAfterTheCode()
    {
        string template = WindowsSource("Plantoir", "Views", "SidebarPane.xaml");
        Assert.Contains("<ProgressRing", template);
        Assert.Contains("AutomationProperties.Name=\"{x:Bind WorkUnderWayName, Mode=OneWay}\"", template);
        Assert.Contains("ToolTipService.ToolTip=\"{x:Bind WorkUnderWay, Mode=OneWay}\"", template);
        Assert.Contains("IsActive=\"{x:Bind WorkUnderWayIsShown, Mode=OneWay}\"", template);
        string pane = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        Assert.Contains("row.WorkUnderWay = CourseActivity.WorkUnderWay(", pane);
    }

    [Fact]
    public void EachWindowRedrawsItsRowsOnTheChangeNoticeAndLetsGo()
    {
        string window = WindowsSource("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.FolderRenameChanged += RowWorkChanged;", window);
        Assert.Contains("CourseActivity.FolderRenameChanged -= RowWorkChanged;", window);
        Assert.Contains("Sidebar.RefreshWorkUnderWay()", window);
    }

    /// <summary>19b2b's parked LOW: the archived pane carries Restore…'s keyboard focus as the backup pane does.</summary>
    [Fact]
    public void TheArchivedPaneCarriesRestoresFocusAsTheBackupPaneDoes()
    {
        string window = WindowsSource("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("ShowRestorePane(\"backup:\" + backup.Id", window);
        Assert.Contains("ShowRestorePane(\"archived:\" + item.Id", window);
    }
}
