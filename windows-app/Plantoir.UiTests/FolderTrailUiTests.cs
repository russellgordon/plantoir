using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// The one trail of folders (#986) in the places that had a trail of their own
/// before it, the main window and the view that offers to set up an empty
/// folder: named crumb by crumb for Narrator, reached with Tab and the arrows,
/// a click that does nothing, and the menu of a crumb. And a folder that comes
/// back while the trail shows the same path.
/// </summary>
[Collection("drives the real app")]
public class FolderTrailUiTests
{
    private static bool Soon(Func<bool> done, double? seconds = null) =>
        Retry.WhileFalse(done, seconds is { } given ? TimeSpan.FromSeconds(given) : DrivenApp.LongEnough, TimeSpan.FromMilliseconds(250)).Result;

    [UiFact]
    public void TheMainWindowsTrailIsReadReachedAndNotOpenedByAClick()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        CheckTheTrail(app, "windowPathBar", app.WorkspacePath);
    }

    [UiFact]
    public void ThePickersTrailIsReadReachedAndNotOpenedByAClick()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        string empty = app.Scratch("Empty folder");
        Directory.CreateDirectory(empty);
        EndToEnd.PressMenuBarItem(app, "File", "fileOpenWorkingFolder");
        EndToEnd.ChooseInFolderPicker(app, empty);
        _ = app.Find("initializeFolderButton", "the offer to set up the empty folder");
        CheckTheTrail(app, "pickerPathBar", empty);
    }

    private static void CheckTheTrail(DrivenApp app, string id, string path)
    {
        var expected = FolderCrumb.ForPath(path).ConvertAll(crumb => crumb.DisplayName);
        AutomationElement Trail() => app.Find(id, "the trail");

        // Narrator reads each crumb by its folder's name.
        Assert.True(Soon(() => EndsThePath(CrumbNames(Trail()), expected)),
                    $"the crumbs are read as \"{string.Join("\", \"", CrumbNames(Trail()))}\", not the end of \"{string.Join("\", \"", expected)}\"");
        var names = CrumbNames(Trail());

        // Tab reaches the trail, and the arrows move along it.
        app.BringToFront();
        bool InTheTrail() => app.Window.Automation.FocusedElement() is { } focused
                             && Trail().BoundingRectangle.Contains(Middle(focused.BoundingRectangle));
        for (int press = 0; press < 60 && !InTheTrail(); press++)
        {
            Keyboard.Type(VirtualKeyShort.TAB);
            Thread.Sleep(120);
        }
        Assert.True(InTheTrail(), "Tab never reaches the trail");
        var first = app.Window.Automation.FocusedElement()!.BoundingRectangle;
        Keyboard.Type(VirtualKeyShort.RIGHT);
        bool moved = Soon(() => app.Window.Automation.FocusedElement()!.BoundingRectangle != first, 2);
        if (!moved) Keyboard.Type(VirtualKeyShort.LEFT);
        Assert.True(Soon(() => app.Window.Automation.FocusedElement()!.BoundingRectangle != first) && InTheTrail(),
                    "the arrows do not move along the trail");

        // A click, and Enter, open nothing and go nowhere.
        int explorers = FileExplorerWindows(app);
        Keyboard.Type(VirtualKeyShort.RETURN);
        app.ClickMiddleOf(Crumb(Trail(), names[^2]));
        Assert.False(Soon(() => FileExplorerWindows(app) > explorers, 4), "a click on a crumb opened a folder");
        Assert.Equal(names, CrumbNames(Trail()));

        // A right-click offers both actions, and they can be pressed.
        app.RightClickMiddleOf(Crumb(Trail(), names[^2]));
        foreach (string action in new[] { "Show in File Explorer", "Open Folder" })
            Assert.True(Soon(() => MenuItem(app, action)?.IsEnabled == true), $"the crumb's menu does not offer {action}");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
    }

    /// <summary>The trail still shows the same path, with the same question mark at its end, so nothing makes it draw itself again.</summary>
    [UiFact]
    public void AFolderThatComesBackIsOpenedFromTheSameTrail()
    {
        string root = Directory.CreateTempSubdirectory("plantoir-ui-trail").FullName;
        string away = Path.Combine(root, "Away");
        try
        {
            using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, "UIBACK", "A folder that comes back",
                                          new[] { "Concepts" }, EndToEnd.PublishesTo(Path.Combine(away, "Site"))));
            app.SelectCourse("UIBACK");
            Assert.True(Soon(() => app.FindOrNull("deployFolderProblem", TimeSpan.FromSeconds(1)) is not null), "the folder is not said to be gone");
            Assert.False(CanBeOpened(app, "Away"), "a folder that is gone can be opened");

            Directory.CreateDirectory(away);
            LeaveTheFrontAndComeBack(app);
            Assert.True(Soon(() => CanBeOpened(app, "Away")), "a folder that came back still cannot be opened");
            Assert.NotNull(app.FindOrNull("deployFolderProblem", DrivenApp.LongEnough));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>The teacher was in File Explorer: the window leaves the front and comes back.</summary>
    internal static void LeaveTheFrontAndComeBack(DrivenApp app)
    {
        var window = app.Window.Patterns.Window.Pattern;
        window.SetWindowVisualState(WindowVisualState.Minimized);
        Assert.True(Soon(() => window.WindowVisualState.Value == WindowVisualState.Minimized), "the window would not leave the front");
        window.SetWindowVisualState(WindowVisualState.Normal);
        app.BringToFront();
    }

    /// <summary>Whether Open Folder in the crumb's menu can be pressed.</summary>
    private static bool CanBeOpened(DrivenApp app, string name)
    {
        AutomationElement TheCrumb() => Crumb(app.Find("deployFolderTrail", "the trail"), name);
        if (TheCrumb().IsOffscreen)
        {
            var form = app.Find("deployFolderChooseButton", "Choose…").Parent;
            while (form is not null && !(form.Patterns.Scroll.IsSupported && form.Patterns.Scroll.Pattern.VerticallyScrollable.Value)) form = form.Parent;
            Assert.True(form is not null, "the settings cannot be scrolled to the folder");
            for (int page = 0; page < 20 && TheCrumb().IsOffscreen; page++)
            {
                form!.Patterns.Scroll.Pattern.Scroll(ScrollAmount.NoAmount, ScrollAmount.LargeIncrement);
                Thread.Sleep(300);
            }
        }
        app.RightClickMiddleOf(TheCrumb());
        Assert.True(Soon(() => MenuItem(app, "Open Folder") is not null), "the crumb has no menu");
        bool enabled = MenuItem(app, "Open Folder")!.IsEnabled;
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Soon(() => MenuItem(app, "Open Folder") is null), "the crumb's menu stayed");
        return enabled;
    }

    private static List<string> CrumbNames(AutomationElement trail)
    {
        var names = new List<string>();
        foreach (var crumb in trail.FindAllDescendants(cf => cf.ByControlType(ControlType.Button)))
            if (!crumb.IsOffscreen && crumb.BoundingRectangle.Width > 0) names.Add(crumb.Name);
        return names;
    }

    /// <summary>The crumbs shown are the end of the path, whole and in order; the "…" for the ones that do not fit may stand before them.</summary>
    private static bool EndsThePath(List<string> names, List<string> expected)
    {
        if (names.Count > 0 && names[0] != expected[0]) names = names.GetRange(1, names.Count - 1);
        return names.Count >= 2 && names.Count <= expected.Count
               && names.SequenceEqual(expected.GetRange(expected.Count - names.Count, names.Count));
    }

    private static AutomationElement Crumb(AutomationElement trail, string name) =>
        trail.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName(name)))
        ?? throw new Xunit.Sdk.XunitException($"the trail has no crumb {name}: {string.Join(", ", CrumbNames(trail))}");

    private static AutomationElement? MenuItem(DrivenApp app, string name) =>
        app.Window.FindFirstDescendant(cf => cf.ByName(name).And(cf.ByControlType(ControlType.MenuItem)));

    private static int FileExplorerWindows(DrivenApp app) =>
        app.Desktop.FindAllChildren(cf => cf.ByClassName("CabinetWClass")).Length;

    private static System.Drawing.Point Middle(System.Drawing.Rectangle box) => new(box.X + box.Width / 2, box.Y + box.Height / 2);
}
