using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// All Backups through the real window (#283): select two backups, the one
/// button reads "Delete 2 Backups…", confirm, and both are gone from the
/// sidebar's Backups group. The backups are written by the fixture as tiny
/// zips with names the readers parse; nothing of the teacher's is touched.
///
/// <para>Written while the desktop was locked (bundle 8); first run on
/// bundle 11's unlocked runs, and fixed again on the v1.4.3 cut.</para>
/// </summary>
[Collection("drives the real app")]
public class AllBackupsUiTests
{
    private static readonly string[] Names =
    {
        "ICS3U_backup_2026-09-01_120000.zip",
        "ICS3U_backup_2026-09-02_120000.zip",
        "ICS3U_backup_2026-09-03_120000.zip",
    };

    private static void WriteCoursesAndBackups(string coursesDir)
    {
        CourseFixtures.WriteBoth(coursesDir);
        string backups = Path.Combine(coursesDir, "_backups", "ICS3U");
        Directory.CreateDirectory(backups);
        foreach (string name in Names)
            File.WriteAllBytes(Path.Combine(backups, name), new byte[2048]);
    }

    [UiFact]
    public void TwoBackupsAreDeletedTogetherAndLeaveTheList()
    {
        using var app = new DrivenApp(WriteCoursesAndBackups);

        // The harness's own row-menu helper, not a whole-desktop query of
        // its own: that query is the one that times out (bundle 11 run 5),
        // and it failed this test at "All Backups…" on the v1.4.3 cut.
        app.PressRowMenuItem("backupsGroup", "All Backups…");

        // Nothing chosen yet: the button is greyed and offers no count — never
        // "Delete 0 Backups" (bundle 11, ruling U9); no ellipsis (#899 W9d).
        var none = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"));
        Assert.True(Retry.WhileNull(() => none = app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")),
                                    TimeSpan.FromSeconds(10)).Result is not null, "All Backups opened no dialog");
        Assert.Equal("Delete Backups", none!.Name);
        Assert.False(none.IsEnabled, "Delete was offered with nothing chosen");

        var first = app.Find("allBackups-" + Names[0], "the first backup's line");
        var second = app.Find("allBackups-" + Names[1], "the second backup's line");
        app.ClickMiddleOf(first);
        // Ctrl is given time to land before the click and after it. Pressed
        // and clicked back to back, the click arrived as a PLAIN one and
        // replaced the first choice (v1.4.3 cut, 2026-10-07: only the second
        // row selected, the button "Delete 1 Backup…", in both runs that got
        // that far); with the pauses it was a Ctrl-click in every run since. WinUI 3 takes the pointer in
        // through its own input-site window, so the key and the click are not
        // guaranteed to be read in the order they were sent.
        using (Keyboard.Pressing(VirtualKeyShort.CONTROL))
        {
            Thread.Sleep(150);
            app.ClickMiddleOf(second);
            Thread.Sleep(150);
        }

        // Read in the dialog itself, not a whole-desktop query by name.
        var button = Retry.WhileNull(
            () => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")) is { Name: "Delete 2 Backups" } b ? b : null,
            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(button is not null, "two backups were not chosen together; the dialog's button reads \"" +
            (app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton"))?.Properties.Name.ValueOrDefault ?? "(no dialog)") + "\"");
        button!.AsButton().Invoke();

        // Asked nothing (#899 W9d): the two go to the Recycle Bin (the run's
        // own folder under --state-dir) as one Undo step.

        // The sidebar's Backups group starts FOLDED, and a folded TreeView
        // item's children are not in the tree at all — so before bundle 11
        // the "gone" check below passed vacuously and the "still there" one
        // could never pass (measured on the first unlocked run). Unfold it.
        // The files first, so a failure below is about the SIDEBAR, not the delete.
        string dir = Path.Combine(app.WorkspacePath, "courses", "_backups", "ICS3U");
        Assert.True(Retry.WhileFalse(() => !File.Exists(Path.Combine(dir, Names[0])) && !File.Exists(Path.Combine(dir, Names[1])),
                                     TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result,
                    "the two backups were not deleted from disk");
        Assert.True(File.Exists(Path.Combine(dir, Names[2])));
        // All Backups closed with its Delete button; Done only if it is still up.
        if (app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is { Name: "Done" } done) done.AsButton().Invoke();
        DrivenApp.Until(() => app.OpenDialog() is null, "All Backups stayed up");
        var group = app.Find("backupsGroup", "the Backups group");
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();
        Assert.NotNull(app.FindOrNull("backup-" + Names[2], TimeSpan.FromSeconds(8)));
        app.AssertAbsent("backup-" + Names[0], "the first deleted backup's sidebar row", TimeSpan.FromSeconds(15));
        app.AssertAbsent("backup-" + Names[1], "the second deleted backup's sidebar row", TimeSpan.FromSeconds(15));
        Assert.NotNull(app.FindOrNull("backup-" + Names[2], TimeSpan.FromSeconds(3)));
    }

    /// <summary>The rows' file names, in the order the list shows them.</summary>
    private static string[] RowsInOrder(DrivenApp app)
    {
        var list = app.Find("allBackupsList", "the All Backups list");
        return list.FindAllChildren()
            .Select(child => child.Properties.AutomationId.ValueOrDefault ?? "")
            .Where(id => id.StartsWith("allBackups-", StringComparison.Ordinal))
            .Select(id => id["allBackups-".Length..])
            .ToArray();
    }

    /// <summary>
    /// #491 item 7: newest first until a header is pressed; pressing Made flips
    /// it; the header's buttons take no row's id; and a right-click offers
    /// Restore…, Show in File Explorer and Delete — Delete last. (Show in
    /// File Explorer is not pressed: it would open a window on the desk.)
    /// </summary>
    [UiFact]
    public void TheListSortsAndOffersAMenu()
    {
        using var app = new DrivenApp(WriteCoursesAndBackups);
        app.PressRowMenuItem("backupsGroup", "All Backups…");
        Assert.True(Retry.WhileFalse(() => RowsInOrder(app).Length == 3, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                    $"All Backups shows {RowsInOrder(app).Length} rows, not 3 (a header button carrying a row's id would add one)");
        Assert.Equal(new[] { Names[2], Names[1], Names[0] }, RowsInOrder(app));   // newest first
        Assert.Equal("Sort by Made", app.Find("allBackupsSortMade", "the Made header").Name);

        app.Find("allBackupsSortMade", "the Made header").AsButton().Invoke();
        Assert.True(Retry.WhileFalse(() => RowsInOrder(app).SequenceEqual(new[] { Names[0], Names[1], Names[2] }),
                                     TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result,
                    $"pressing Made did not flip the order: {string.Join(", ", RowsInOrder(app))}");

        app.RightClickMiddleOf(app.Find("allBackups-" + Names[1], "the middle backup's line"));
        var menuItems = Retry.WhileNull(() =>
        {
            var restore = app.Desktop.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.MenuItem)));
            return restore?.Parent?.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem));
        }, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;
        Assert.NotNull(menuItems);
        Assert.Equal(new[] { "Restore…", "Show in File Explorer", "Delete Backup" }, menuItems!.Select(item => item.Name).ToArray());
        Assert.True(menuItems[0].IsEnabled, "Restore… was greyed with one backup chosen by the right-click");
        Assert.True(app.Find("allBackups-" + Names[1], "the middle backup's line").AsListBoxItem().IsSelected,
                    "the right-click did not select the row it was on");
        Keyboard.Type(VirtualKeyShort.ESCAPE);   // the menu
        DrivenApp.Until(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.MenuItem))) is null,
                        "Escape left the line's menu open");
        if (app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is { Name: "Done" } done) done.AsButton().Invoke();
    }

    /// <summary>
    /// The sidebar's own menu on a backup: Restore… is there, and while a copy of the course is being made
    /// it is left out of the menu as it opens, not shown greyed.
    /// </summary>
    [UiFact]
    public void ABackupsRowInTheSidebarLeavesRestoreOutWhileACopyIsMade()
    {
        using var app = new DrivenApp(WriteCoursesAndBackups);
        var group = app.Find("backupsGroup", "the Backups group");
        if (group.Patterns.ExpandCollapse.IsSupported
            && group.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            group.Patterns.ExpandCollapse.Pattern.Expand();

        string[] MenuOfTheRow()
        {
            app.RightClickMiddleOf(app.Find("backup-" + Names[1], "the backup's sidebar row"));
            var shown = Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Show in File Explorer").And(cf.ByControlType(ControlType.MenuItem))),
                                        TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result;
            Assert.True(shown is not null, "the backup's row opened no menu");
            string[] names = shown!.Parent.FindAllChildren(cf => cf.ByControlType(ControlType.MenuItem)).Select(item => item.Name).ToArray();
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            Assert.True(Retry.WhileFalse(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Show in File Explorer").And(cf.ByControlType(ControlType.MenuItem))) is null,
                                         TimeSpan.FromSeconds(5)).Result, "Escape did not close the menu");
            return names;
        }

        Assert.Contains("Restore…", MenuOfTheRow());
        using (WorkLease.Take(app.WorkspacePath, "ICS3U", WorkLease.Copying))
            Assert.DoesNotContain("Restore…", MenuOfTheRow());
    }

    /// <summary>
    /// #873-9b (lane H's fourth review, LOW 1): while a copy of the course is being made (its copying lease held,
    /// what <c>RestoreWaits</c> reads), Restore… on its backup in All Backups is left out, as the backup row's own
    /// menu leaves it out (#1014). The lease is a real one, held by THIS process.
    /// </summary>
    [UiFact]
    public void RestoreIsLeftOutWhileACopyOfTheCourseIsBeingMade()
    {
        using var app = new DrivenApp(WriteCoursesAndBackups);
        using (WorkLease.Take(app.WorkspacePath, "ICS3U", WorkLease.Copying))
        {
            app.PressRowMenuItem("backupsGroup", "All Backups…");
            Assert.True(Retry.WhileFalse(() => RowsInOrder(app).Length == 3, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result,
                        $"All Backups shows {RowsInOrder(app).Length} rows, not 3");
            app.RightClickMiddleOf(app.Find("allBackups-" + Names[1], "the middle backup's line"));
            Assert.NotNull(Retry.WhileNull(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Show in File Explorer").And(cf.ByControlType(ControlType.MenuItem))),
                                           TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result);
            Assert.True(app.Desktop.FindFirstDescendant(cf => cf.ByName("Restore…").And(cf.ByControlType(ControlType.MenuItem))) is null,
                        "Restore… was offered while a copy of the course was being made");
            Keyboard.Type(VirtualKeyShort.ESCAPE);   // the menu
            Assert.True(Retry.WhileFalse(() => app.Desktop.FindFirstDescendant(cf => cf.ByName("Show in File Explorer").And(cf.ByControlType(ControlType.MenuItem))) is null,
                                         TimeSpan.FromSeconds(5)).Result, "Escape did not close the menu");
        }
        if (app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton")) is { Name: "Done" } done) done.AsButton().Invoke();
    }
}
