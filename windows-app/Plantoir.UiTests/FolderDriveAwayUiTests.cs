using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Ruling 225.5 (#1068), through a real window: a working folder on a drive
/// letter of its own (<c>subst</c>). Once the drive has gone, what needs the
/// folder is greyed in the menu bar, on the section's page and beside the list,
/// a row's menu leaves it out, Open Recent and Open Working Folder… stay, and
/// the hidden pages' line stays with its two buttons greyed. Once the drive is
/// back, all of it is live again with nothing chosen again. A virtual machine
/// only: it takes a drive letter.
/// </summary>
[Collection("drives the real app")]
public sealed class FolderDriveAwayUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "AWY3U";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly string[] FileNeedsTheFolder = { "fileNewCourse", "fileReloadCourses" };
    private static readonly string[] FileStays = { "fileOpenWorkingFolder", "fileOpenRecent" };
    private static readonly string[] OverAPlan = { "planningUnitPopup", "planningBack", "planningForward", "planningReload", "planningOpenInBrowser" };

    private string? _drive;

    // MARK: - Functions

    public void Dispose()
    {
        // The app has deleted its folder by now, so the letter reads as free while it is
        // still taken: always given back, or every later test's subst fails. Taken away already is fine.
        if (_drive is not null) RanSubst(_drive, "/D");
    }

    private static void Subst(params string[] arguments) =>
        Assert.True(RanSubst(arguments), $"subst {string.Join(" ", arguments)} failed");

    private static bool RanSubst(params string[] arguments)
    {
        using var run = Process.Start(new ProcessStartInfo("subst.exe", arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        run.WaitForExit();
        return run.ExitCode == 0;
    }

    private static string AFreeDrive()
    {
        for (char letter = 'Z'; letter >= 'G'; letter--)
            if (!Directory.Exists(letter + @":\")) return letter + ":";
        throw new Xunit.Sdk.XunitException("every drive letter is taken");
    }

    private static bool Soon(Func<bool> done) => Retry.WhileFalse(done, Patience, TimeSpan.FromMilliseconds(250)).Result;

    private static bool IsLive(DrivenApp app, string id) => app.FindOrNull(id, TimeSpan.FromSeconds(2))?.IsEnabled == true;

    /// <summary>Opens the File menu, reads whether each item is live, and closes it.</summary>
    private static Dictionary<string, bool> FileMenu(DrivenApp app)
    {
        app.BringToFront();
        var top = MenuBar.Menu(app, "File");
        if (top.Patterns.ExpandCollapse.IsSupported) top.Patterns.ExpandCollapse.Pattern.Expand();
        else app.ClickMiddleOf(top);
        var seen = new Dictionary<string, bool>();
        foreach (string id in FileNeedsTheFolder.Concat(FileStays))
        {
            var item = Retry.WhileNull(() => DrivenApp.Once(id, () => app.Desktop.FindFirstDescendant(cf => cf.ByAutomationId(id))), Patience).Result;
            Assert.True(item is not null, $"the File menu never offered {id}");
            seen[id] = item!.IsEnabled;
        }
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        return seen;
    }

    private static void WriteTheOffer(string courses)
    {
        string offer = Plantoir.Core.Assist.LinksChecklistOffer.PathFor(Path.Combine(courses, Code), 1);
        Directory.CreateDirectory(Path.GetDirectoryName(offer)!);
        File.WriteAllText(offer, $$"""{"version": 1, "course": "{{Code}}", "section": 1, "buildId": "b", "pages": [{"place": "Concepts/Loops", "title": "Loops", "group": "fromAClass", "ticked": true, "dependsOn": []}]}""");
    }

    // MARK: - Tests

    [UiFact]
    public void WhatNeedsTheFolderIsGreyWhileItsDriveIsGoneAndLiveOnceItIsBack()
    {
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "A folder on a drive", new[] { "Concepts" });
            WriteTheOffer(courses);
        });
        string parent = Path.GetDirectoryName(app.WorkspacePath)!;
        _drive = AFreeDrive();
        Subst(_drive, parent);
        EndToEnd.PressMenuBarItem(app, "File", "fileOpenWorkingFolder");
        EndToEnd.ChooseInFolderPicker(app, _drive + @"\" + Path.GetFileName(app.WorkspacePath));
        app.WaitUntilReady(DrivenApp.ReadyPatience);
        app.SelectSection(Code, 1);
        Assert.True(Soon(() => IsLive(app, "previewButton") && IsLive(app, "hiddenPagesReview") && IsLive(app, "hiddenPagesDismiss")),
                    "the section's page is not live to begin with");
        foreach (var (id, live) in FileMenu(app)) Assert.True(live, $"{id} is greyed before the drive goes");

        // The drive goes, and the teacher comes back from File Explorer.
        Subst(_drive, "/D");
        FolderTrailUiTests.LeaveTheFrontAndComeBack(app);
        Assert.True(Soon(() => !IsLive(app, "previewButton")), "Preview stayed live after the drive went");
        foreach (string id in new[] { "deployButton", "openInObsidianButton", "addCourseButton", "hiddenPagesReview", "hiddenPagesDismiss" })
            Assert.False(IsLive(app, id), $"{id} stayed live after the drive went");
        Assert.NotNull(app.FindOrNull("hiddenPagesLine", TimeSpan.FromSeconds(2)));   // the line itself stays
        var away = FileMenu(app);
        foreach (string id in FileNeedsTheFolder) Assert.False(away[id], $"{id} stayed live after the drive went");
        foreach (string id in FileStays) Assert.True(away[id], $"{id} is greyed, and it needs no folder");

        // Back, still in front, by the drive's own notice: then gone the same way with New Course… open.
        Subst(_drive, parent);
        Assert.True(Soon(() => IsLive(app, "previewButton")), "the drive's own notice was not heard with the window in front");
        app.Find("addCourseButton", "the sidebar's +").AsButton().Invoke();
        var wizard = Retry.WhileNull(() => app.FindOrNull("CloseButton", TimeSpan.FromSeconds(1)), Patience).Result;
        Assert.True(wizard is not null, "New Course… never opened");
        Subst(_drive, "/D");
        Assert.True(Soon(() => !IsLive(app, "previewButton")), "the drive's going was not heard with New Course… open");
        wizard!.AsButton().Invoke();
        Assert.True(Soon(() => app.OpenDialog() is null), "New Course… would not close");
        Assert.NotNull(app.FindOrNull("sidebar-" + Code, TimeSpan.FromSeconds(5)));   // the course did not go with the drive

        // The drive is back: nothing is chosen again.
        Subst(_drive, parent);
        FolderTrailUiTests.LeaveTheFrontAndComeBack(app);
        Assert.True(Soon(() => IsLive(app, "previewButton") && IsLive(app, "addCourseButton")
                               && IsLive(app, "hiddenPagesReview") && IsLive(app, "hiddenPagesDismiss")),
                    "the drive is back and the page is still greyed");
        foreach (var (id, live) in FileMenu(app)) Assert.True(live, $"{id} is still greyed after the drive came back");
    }

    /// <summary>
    /// Ruling 228.1: the five controls over a plan go grey together with the
    /// drive and come back together, and the plan and the unit the list names
    /// stay meanwhile. Two links on and one Back first, so that Back and
    /// Forward both have a page to go to.
    /// </summary>
    [UiFact]
    public void TheWholeBarOverAPlanIsGreyWhileTheDriveIsGone() => PlanningTabUiTests.WithAnAssistant(() =>
    {
        using var app = new DrivenApp(courses =>
        {
            string course = EndToEnd.WriteCourse(courses, Code, "A folder on a drive", new[] { "Concepts" });
            PlanningTabUiTests.WriteAPlan(course, "unit-1-cells", "Unit 1", "Cells", "2001-02-05", "2001-02-16");
            PlanningTabUiTests.WriteAPlan(course, "unit-2-forces", "Unit 2", "Forces", "2001-03-05", "2001-03-16");
            string plans = UnitPlans.PlanningFolder(course);
            File.WriteAllText(Path.Combine(plans, PlanningTab.PageName), PlanningTabUiTests.LinkTo("unit-1-cells/index.html"));
            File.WriteAllText(Path.Combine(plans, "unit-1-cells", PlanningTab.PageName), PlanningTabUiTests.LinkTo("../unit-2-forces/index.html"));
        });
        string parent = Path.GetDirectoryName(app.WorkspacePath)!;
        _drive = AFreeDrive();
        Subst(_drive, parent);
        EndToEnd.PressMenuBarItem(app, "File", "fileOpenWorkingFolder");
        EndToEnd.ChooseInFolderPicker(app, _drive + @"\" + Path.GetFileName(app.WorkspacePath));
        app.WaitUntilReady(DrivenApp.ReadyPatience);
        app.SelectCourse(Code);
        PlanningTabUiTests.WaitToShow(app, "courseTabPlanning");
        app.ClickMiddleOf(app.Find("courseTabPlanning", "the Planning tab"));
        PlanningTabUiTests.WaitToShow(app, "planningWebView");
        PlanningTabUiTests.WaitForPage(app, "planning/index.html");
        app.ClickMiddleOf(app.Find("planningWebView", "the plan"));
        PlanningTabUiTests.WaitForPage(app, "unit-1-cells/index.html");
        app.ClickMiddleOf(app.Find("planningWebView", "the plan"));
        PlanningTabUiTests.WaitForPage(app, "unit-2-forces/index.html");
        app.ClickMiddleOf(app.Find("planningBack", "Back"));
        PlanningTabUiTests.WaitForPage(app, "unit-1-cells/index.html");
        foreach (string id in OverAPlan) Assert.True(Soon(() => IsLive(app, id)), $"{id} is not live to begin with");
        Assert.True(Soon(() => PlanningTabUiTests.Listed(app) == "Unit 1: Cells"), $"the list says \"{PlanningTabUiTests.Listed(app)}\"");

        Subst(_drive, "/D");
        FolderTrailUiTests.LeaveTheFrontAndComeBack(app);
        foreach (string id in OverAPlan)
            Assert.True(Soon(() => app.FindOrNull(id, TimeSpan.FromSeconds(2)) is { IsEnabled: false }), $"{id} is not greyed after the drive went");
        PlanningTabUiTests.WaitToShow(app, "planningWebView");
        PlanningTabUiTests.WaitForPage(app, "unit-1-cells/index.html");
        Assert.Equal("Unit 1: Cells", PlanningTabUiTests.Listed(app));

        Subst(_drive, parent);
        FolderTrailUiTests.LeaveTheFrontAndComeBack(app);
        foreach (string id in OverAPlan) Assert.True(Soon(() => IsLive(app, id)), $"{id} is still greyed once the drive is back");
        PlanningTabUiTests.WaitForPage(app, "unit-1-cells/index.html");
    });
}
