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
        Assert.Null(CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: false));

        var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.NotNull(claim);
        Assert.Equal(Wording("renameFolderUnderWaySidebarRow"), CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: false));
        Assert.Null(CourseActivity.WorkUnderWay(_folder, "MPM2D", zippingHere: false));

        claim!.Dispose();
        Assert.Null(CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: false));
    }

    /// <summary>
    /// 873-9d1 (the mac's <c>SidebarView.workUnderWay</c> 2604 to 2606): a copy
    /// of the course being saved is named before a rename, by the one constant.
    /// </summary>
    [Fact]
    public void TheRowNamesACopyBeforeARename()
    {
        Assert.Equal(CourseActivity.SavingACopySidebarRow, CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: true));

        using var claim = CourseActivity.BeginFolderRename(_folder, "ICS3U");
        Assert.NotNull(claim);
        Assert.Equal(CourseActivity.SavingACopySidebarRow, CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: true));
        Assert.Equal(Wording("renameFolderUnderWaySidebarRow"), CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: false));
    }

    /// <summary>873-9d1: another program's copy lease is a copy too, as the mac shows it for every copy.</summary>
    [Fact]
    public void AnotherProgramsCopyLeaseIsNamedACopy()
    {
        using var other = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c pause")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true })!;
        try
        {
            string activity = Path.Combine(Workspace.CoursesDirectory(_folder), ".internal", "activity");
            Directory.CreateDirectory(activity);
            File.WriteAllText(Path.Combine(activity, $"ICS3U.{Plantoir.Core.Assist.WorkLease.Copying}.{other.Id}.lease"),
                $"{other.Id}\n{other.ProcessName}\n2026-10-01T10:29:00.0000000Z\n");

            Assert.Equal(CourseActivity.SavingACopySidebarRow, CourseActivity.WorkUnderWay(_folder, "ICS3U", zippingHere: false));
            Assert.Null(CourseActivity.WorkUnderWay(_folder, "MPM2D", zippingHere: false));
        }
        finally
        {
            try { other.Kill(); other.WaitForExit(); } catch { }
        }
    }

    /// <summary>873-9d1: the row reads the copy mark this app sets, and every window is told when it changes.</summary>
    [Fact]
    public void TheRowReadsTheCopyMarkAndEveryWindowIsToldWhenItChanges()
    {
        string pane = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        Assert.Contains("CourseActivity.WorkUnderWay(folder, row.Title, IsZipping(folder, row.Title))", pane);
        string window = WindowsSource("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("SidebarPane.CopyMarkChanged += RowWorkChanged;", window);
        Assert.Contains("SidebarPane.CopyMarkChanged -= RowWorkChanged;", window);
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

    /// <summary>
    /// 19b review 1, LOW 4: when the sheet stays up after the rename answers
    /// (a refusal), the keyboard focus goes back to the name field, which
    /// was disabled while it held it; a sheet that closes does not take it.
    /// </summary>
    [Fact]
    public void TheNameFieldTakesTheFocusBackWhenTheSheetStaysUp()
    {
        string settings = WindowsSource("Plantoir", "Views", "CourseSettingsView.xaml.cs");
        Assert.Matches(@"sheetStaysUp = false;\s*dialog\.Hide\(\);", settings);
        Assert.Matches(@"finally\s*\{\s*renaming = false;\s*ShowRenaming\(false\);\s*if \(sheetStaysUp\) field\.Focus\(FocusState\.Programmatic\);", settings);
    }

    /// <summary>
    /// 19b review 1, LOW 5: the course row itself says the work under way, as
    /// its help text, beside a section's warning (#734): Narrator reads the
    /// row, not the ring after its code.
    /// </summary>
    [Fact]
    public void TheRowsHelpTextSaysTheWorkUnderWay()
    {
        string sidebar = WindowsSource("Plantoir", "Views", "SidebarPane.xaml.cs");
        string xaml = WindowsSource("Plantoir", "Views", "SidebarPane.xaml");
        Assert.Contains("AutomationProperties.HelpText=\"{x:Bind RowHelpText, Mode=OneWay}\">", xaml);
        Assert.Contains("public string RowHelpText => string.Join(\" \", new[] { WarningTooltip, WorkUnderWayName }", sidebar);
        Assert.Matches(@"_workUnderWay = value;[\s\S]{0,300}?Raise\(nameof\(RowHelpText\)\);", sidebar);
        Assert.Matches(@"void RaiseTheWarning\(\)\s*\{[\s\S]{0,200}?Raise\(nameof\(RowHelpText\)\);", sidebar);
    }

    /// <summary>
    /// 19b review 1, LOWs 1 and 2: no member the 19b pieces touched carries
    /// two summaries, one of them its neighbour's.
    /// </summary>
    [Theory]
    [InlineData("Plantoir.Core", "Assist", "AssistSectionRestore.cs")]
    [InlineData("Plantoir", "Views", "SectionDetailView.xaml.cs")]
    [InlineData("Plantoir", "MainWindow.xaml.cs")]
    public void NoMemberCarriesItsNeighboursSummary(params string[] parts)
    {
        string source = WindowsSource(parts);
        foreach (string neighbour in new[]
                 {
                     "/// <summary>No ellipsis: it acts at once with no question first, and Edit ▸ Undo takes it back (#949 S5d, Round 27 number 1).</summary>\n    public static string ButtonTitle(",
                     "/// <summary>Alt went down or up in this view's window (#514): only the button's title can change.</summary>\n    internal void RefreshPreviewTitle()",
                 })
        {
            if (source.Contains(neighbour.Split('\n')[1].Trim(), StringComparison.Ordinal))
                Assert.Contains(neighbour, source.Replace("\r\n", "\n"));
        }
        Assert.DoesNotMatch(@"</summary>\r?\n\s*/// <summary>The (ellipsis|backup or archived)|</summary>\r?\n\s*/// <summary>Raised on any thread", source);
    }
}
