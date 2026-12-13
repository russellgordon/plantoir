using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;

namespace Plantoir.UiTests;

/// <summary>
/// #1079 (the mac's #912 pm-8): while the links checklist saves its safety copy after Publish,
/// the sheet stays up, a small spinning wheel beside Publish is named
/// <c>linksChecklist.wording.wheel</c> for a screen reader, and Publish and Not Now are greyed.
/// The Debug build's <c>--links-checklist-copy-holds-for-tests</c> holds the press before
/// anything is saved or changed, until the release file exists.
/// </summary>
[Collection("drives the real app")]
public sealed class LinksChecklistSavingACopyUiTests : IDisposable
{
    // MARK: - Stored properties

    private const string HoldArgument = "--links-checklist-copy-holds-for-tests";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly string _releaseFolder = Path.Combine(Path.GetTempPath(), "plantoir-ui-links-copy-" + Guid.NewGuid().ToString("N"));
    private DrivenApp? _app;

    // MARK: - Computed properties

    private string ReleaseFile => Path.Combine(_releaseFolder, "release");

    private static string WheelWords =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
            ["linksChecklist"]!["wording"]!["wheel"]!.ToString();

    // MARK: - Initializer

    public LinksChecklistSavingACopyUiTests()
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

    private static bool EnabledOrFalse(AutomationElement? element)
    {
        if (element is null) return false;
        try { return element.IsEnabled; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    [UiFact]
    public void WhileTheCopyIsSavedTheWheelIsNamedAndPublishAndNotNowAreGreyed()
    {
        _app = new DrivenApp(LinksChecklistUiTests.WriteCourseWithAnOffer, extraArguments: new[] { HoldArgument, ReleaseFile });
        var app = _app;
        string code = LinksChecklistUiTests.Code;
        app.SelectCourse(code);
        var section = app.Find($"sidebar-{code}-section1", "the sidebar entry for Section 1");
        AutomationElement? classRow = null;
        for (int attempt = 0; attempt < 3 && classRow is null; attempt++)
        {
            app.ClickMiddleOf(section);
            classRow = app.FindOrNull(LinksChecklistUiTests.RowId(LinksChecklistUiTests.ClassPlace), TimeSpan.FromSeconds(8));
        }
        Assert.True(classRow is not null, "the links checklist was not offered when the section opened");
        Assert.Null(app.FindOrNull("linksChecklistSavingACopy", TimeSpan.FromSeconds(1)));
        classRow!.AsCheckBox().Toggle();
        app.Find("linksChecklistPublish", "the Publish button").AsButton().Invoke();

        var wheel = app.FindOrNull("linksChecklistSavingACopy", Patience);
        Assert.True(wheel is not null, "no wheel turned beside Publish while the copy was saved");
        // WinUI's own ProgressRing peer puts its status before the given name while the ring
        // turns ("Busy Saving a copy", measured in VM B), as for the Rename wheel (19b3):
        // the contract's words are the name's end.
        string name = wheel!.Name;
        Assert.True(name == WheelWords || name.EndsWith(" " + WheelWords, StringComparison.Ordinal),
                    $"the wheel is named \"{name}\", not the contract's \"{WheelWords}\"");
        Assert.False(EnabledOrFalse(app.FindOrNull("linksChecklistPublish")), "Publish was not greyed while the copy was saved");
        Assert.False(EnabledOrFalse(app.FindOrNull("linksChecklistNotNow")), "Not Now was not greyed while the copy was saved");

        File.WriteAllText(ReleaseFile, "");
        string classPage = Path.Combine(app.WorkspacePath, "courses", code, "section1", "All Classes", "Unit 1, Day 2.md");
        Assert.True(Retry.WhileFalse(() => File.ReadAllText(classPage).Contains("publish: true", StringComparison.Ordinal), Patience).Result,
                    "the class was not published once the copy was saved");
        Assert.True(Retry.WhileFalse(() => app.FindOrNull("linksChecklistSavingACopy", TimeSpan.FromMilliseconds(200)) is null, Patience).Result,
                    "the wheel was still there once the press had answered");
    }
}
