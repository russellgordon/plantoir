using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;

namespace Plantoir.UiTests;

/// <summary>
/// #1076 (Russell, pm round 4: "an open right-click menu greys at once when a
/// preview or an assistant conversation starts"), through a real window. The
/// course row's right-click menu is open; Preview of its section is pressed
/// (by its automation pattern, so the menu stays open); the Debug build's
/// <c>--preview-holds-its-lease-for-tests</c> holds the preview's lease, and
/// Add Section… greys in the menu still open; the release file ends the
/// preview, and Add Section… comes back in the same menu, never reopened.
/// Every wait is on an element's state; the release file is created however
/// the test ends.
/// </summary>
[Collection("drives the real app")]
public sealed class OpenMenuGreysForAPreviewUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string Code = "OMP3U";
    private const string HoldArgument = "--preview-holds-its-lease-for-tests";
    private const string AddSection = "Add Section…";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-open-menu-preview-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    // MARK: - Initializer

    public OpenMenuGreysForAPreviewUiTests()
    {
        Directory.CreateDirectory(_releaseFolder);
    }

    // MARK: - Functions

    public void Dispose()
    {
        if (!File.Exists(ReleaseFile)) File.WriteAllText(ReleaseFile, "");
        _app?.Dispose();
        try { Directory.Delete(_releaseFolder, recursive: true); } catch { }
    }

    private static AutomationElement? FirstIn(AutomationElement within, Func<ConditionFactory, ConditionBase> condition)
    {
        try { return within.FindFirstDescendant(condition); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>The open menu's Add Section…, or null once the menu has closed.</summary>
    private AutomationElement? AddSectionItem()
    {
        var app = _app!;
        return FirstIn(app.Window, cf => cf.ByName(AddSection).And(cf.ByControlType(ControlType.MenuItem)))
               ?? FirstIn(app.Desktop, cf => cf.ByName(AddSection).And(cf.ByControlType(ControlType.MenuItem)));
    }

    /// <summary>"live", "grey", or "closed" when the menu is no longer open.</summary>
    private string AddSectionState()
    {
        var item = AddSectionItem();
        if (item is null) return "closed";
        try { return item.IsEnabled ? "live" : "grey"; }
        catch (System.Runtime.InteropServices.COMException) { return "closed"; }
    }

    /// <summary>The app's own diagnostic lines about a preview, for a failing line.</summary>
    private string WhatTheAppSaidOfPreviews()
    {
        string log = Path.Combine(_app!.StateDirectory, "startup.log");
        if (!File.Exists(log)) return "(no startup.log)";
        var lines = new List<string>();
        foreach (string line in File.ReadAllLines(log))
            if (line.Contains("preview", StringComparison.OrdinalIgnoreCase) || line.Contains("Preview", StringComparison.Ordinal)) lines.Add(line);
        return lines.Count == 0 ? "(nothing about a preview)" : string.Join(" | ", lines);
    }

    [UiFact]
    public void AnOpenCourseMenuGreysAddSectionWhenAPreviewStarts_AndItComesBackWhenThePreviewEnds()
    {
        _app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Open Menu Preview Course", new[] { "Concepts" });
        }, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;

        // The section is shown, so its Preview button is there to press.
        app.SelectSection(Code, 1);
        var preview = app.Find("previewButton", "the section's Preview button");

        // The course row's menu, open, with Add Section… live.
        app.BringToFront();
        app.RightClickMiddleOf(app.Find("sidebar-" + Code, "the course row"));
        Assert.True(Retry.WhileFalse(() => AddSectionState() == "live", Patience).Result,
                    $"the course menu never showed Add Section… live before the preview (it is {AddSectionState()})");

        // Preview pressed through its pattern: no click, so the menu stays open.
        preview.AsButton().Invoke();
        string during = "never read";
        bool greyed = Retry.WhileFalse(() => { during = AddSectionState(); return during != "live"; }, Patience).Result;
        Assert.True(greyed, "Add Section… stayed live in the open menu while the preview holds the course");
        Assert.True(during == "grey", $"the menu did not stay open while the preview started: Add Section… is {during}");

        // The preview ends; the same menu, never reopened, offers Add Section… again.
        File.WriteAllText(ReleaseFile, "");
        string after = "never read";
        bool back = Retry.WhileFalse(() => { after = AddSectionState(); return after != "grey"; }, Patience).Result;
        Assert.True(back, "Add Section… stayed greyed in the open menu after the preview ended; the app said: " + WhatTheAppSaidOfPreviews());
        Assert.True(after == "live", $"the menu did not stay open while the preview ended: Add Section… is {after}");

        Keyboard.Type(VirtualKeyShort.ESCAPE);
        Assert.True(Retry.WhileFalse(() => AddSectionState() == "closed", Patience).Result, "the course menu did not close on Escape");
    }
}
