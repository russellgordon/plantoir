using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// The press itself, in the real window (#1139): what <c>Invoke</c> gets
/// through and a teacher does not. A red here is about the harness, or about
/// where UI Automation and the pointer think things are, before any other
/// window test is believed.
/// </summary>
[Collection("drives the real app")]
public class RealPressUiTests
{
    private const string Button = "openFoldersHelpButton";
    private readonly ITestOutputHelper _output;
    public RealPressUiTests(ITestOutputHelper output) => _output = output;

    [UiFact]
    public void AButtonUnderADialogIsNotPressed_ThoughInvokeWouldPressIt()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.Renamed);
        AutomationElement button = app.ShowInCourseSettings(Button, "the folders-help button");
        EndToEnd.PressMenuBarItem(app, "Help", "helpAbout");
        string title = MenuBar.Dialog(app, "Help > About Plantoir…").Name;

        var refused = Assert.Throws<ClickWouldMissException>(() => app.ClickMiddleOf(button));
        _output.WriteLine(refused.Message);
        Assert.Contains($"{Button} is covered by", refused.Message);
        Assert.Contains(title, refused.Message);
        Assert.Equal(title, app.OpenDialog()?.Name);

        // The old press, on the same button in the same state: no complaint.
        button.AsButton().Invoke();
    }

    [UiFact]
    public void AButtonBelowTheFoldIsScrolledToAndPressed()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.Window.Patterns.Transform.Pattern.Resize(1100, 100);   // given its least height
        app.SelectCourse(CourseFixtures.Renamed);
        AutomationElement form = app.Find("courseSettingsForm", "the Course Settings form");
        AutomationElement button = app.Find(Button, "the folders-help button");
        Assert.True(button.IsOffscreen || button.BoundingRectangle.Bottom > form.BoundingRectangle.Bottom,
                    $"the button is in sight already ({button.BoundingRectangle} in {form.BoundingRectangle}), so this shows nothing");

        app.ClickMiddleOf(button);
        Assert.NotNull(app.Find("specialFoldersHelpDialog", "the folders-help sheet"));
    }

    [UiFact]
    public void AClickIntoABoxIsOverOnlyWhenTheBoxHasTheKeyboard()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        app.SelectCourse(CourseFixtures.Renamed);
        AutomationElement box = app.ShowInCourseSettings("courseNameField", "Course name");
        app.ClickAndWaitForTheKeyboard(box);
        Assert.True(box.Properties.HasKeyboardFocus.ValueOrDefault, "the wait ended and the box has not the keyboard");
    }

    /// <summary>
    /// The question left open in <c>PrintablePagesUiTests</c>: at 150% on
    /// 2026-10-15 a mouse click at the point UI Automation gave for a link in
    /// the page never reached it. Run at 100%, 150% and 200%: a refusal here
    /// says what the pointer is on, and whether the two disagree about places.
    /// </summary>
    [UiFact]
    public void ALinkInThePreviewedPageIsReachedByTheMouse()
    {
        const string code = "UIPRESS";
        string marker = EndToEnd.Marker("Press");
        using var app = new DrivenApp(courses =>
        {
            string folder = EndToEnd.WriteCourse(courses, code, "Pressing Course", new[] { "Concepts" },
                frontPage: $"---\ntitle: {code}\n---\n# Front\n\n{marker}\n\n<a id=\"pdf\" href=\"Media/Key.pdf\" target=\"_blank\">Answer key</a>\n");
            File.WriteAllBytes(Path.Combine(folder, "Media", "Key.pdf"), Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF\n"));
        });
        app.SelectSection(code, 1);
        app.WillServe(code, 1);
        app.ClickMiddleOf(app.Find("previewButton", "the Preview button"));
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(marker) is not null, TimeSpan.FromMinutes(10)),
                    "the preview never served its front page" + app.AnsweredSoFar);

        var link = Retry.WhileNull(() => DrivenApp.Once("the page's link", () => app.Window.FindFirstDescendant(cf =>
            cf.ByControlType(ControlType.Hyperlink).And(cf.ByName("Answer key")))), TimeSpan.FromSeconds(60)).Result;
        Assert.True(link is not null, "the page's link is not in the web view's accessibility tree");
        app.ClickMiddleOf(link!);
        _output.WriteLine($"link {link!.BoundingRectangle}, window {app.Window.BoundingRectangle}, pointer {FlaUI.Core.Input.Mouse.Position}");

        string opened = Path.Combine(app.StateDirectory, "links-opened.txt");
        Assert.True(Retry.WhileFalse(() => File.Exists(opened) && File.ReadAllText(opened).Contains("Key.pdf"), TimeSpan.FromSeconds(15)).Result,
                    "the pointer was on the link and the click did not open it");

        // The pointer finds only the web view over a link that is free, so a dialog over the page must still be seen.
        EndToEnd.PressMenuBarItem(app, "Help", "helpAbout");
        string title = MenuBar.Dialog(app, "Help > About Plantoir…").Name;
        var refused = Assert.Throws<ClickWouldMissException>(() => app.ClickMiddleOf(link!));
        _output.WriteLine(refused.Message);
        Assert.Contains("pdf is covered by", refused.Message);
        Assert.Contains(title, refused.Message);
    }
}
