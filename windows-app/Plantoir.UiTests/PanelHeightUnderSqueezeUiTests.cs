using FlaUI.Core.Tools;
using Plantoir.Core.Assist;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// #214 (the mac's #211), MEASURED: can the scheduled-publish notice claim a
/// height the window cannot give when the window is squeezed narrow?
/// </summary>
/// <remarks>
/// <para><b>Both halves since bundle 11.</b> The notice is put on screen by
/// writing its record into this run's own state folder; the folder publish's
/// Done panel needs a real publish, which tests may run since bundle 11 (the
/// build goes to the real builds root and <c>DrivenApp</c> deletes it), so
/// <see cref="TheFolderPublishsDonePanelStaysInsideASqueezedWindow"/> measures
/// it too.</para>
///
/// <para><b>The body is the longest the notice says</b>: a success naming
/// two destinations, one of them a long folder path. The window is asked for
/// 500 px wide and given its minimum, 900 epx (#542), and the notice's
/// height read back. The mac's fault gave thousands of points; a few hundred
/// pixels is fine. Reported in the test output and in
/// <c>%TEMP%\plantoir-214-measurement.txt</c>, and asserted against the
/// window's own height — a notice taller than its window is the bug.
/// Written 2026-10-01 while no agent could drive the desktop; both methods
/// have run since — 3 of 3 with CopyAPageDialogUiTests on 2026-10-16 (#542,
/// i5-8365U, 1920 × 1080 at 150%), "window 900x737; notice 631x157".</para>
/// </remarks>
[Collection("drives the real app")]
public class PanelHeightUnderSqueezeUiTests
{
    private readonly ITestOutputHelper _output;

    public PanelHeightUnderSqueezeUiTests(ITestOutputHelper output) => _output = output;

    [UiFact]
    public void TheScheduledPublishNoticeStaysInsideASqueezedWindow()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        string longFolder = @"C:\Users\a teacher\Documents\Websites\Introduction to Computer Science, Grade 11\Section 1\Exported site for the school's web host";
        ScheduledPublishOutcome.Record(Path.Combine(app.StateDirectory, "scheduled", "unanswered"),
            "ICS3U", 1, ScheduledPublishOutcome.Kind.Succeeded, longFolder + "|Netlify", app.WorkspacePath);

        app.SelectCourse("ICS3U");
        app.ClickOnceShown("sidebar-ICS3U-section1", "ICS3U Section 1");
        var notice = app.Find("scheduledPublishNotice", "the scheduled-publish notice");

        var window = app.Window;
        // Asked for 500, given the minimum, 900 epx (#542): the window never
        // reaches 500, so wait for its size to settle rather than for a number
        // (the wait used to be "width <= 520", which could never come true and
        // always ran its full five seconds).
        window.Patterns.Transform.Pattern.Resize(500, 800);
        WindowMinimumUiTests.Settle(window);

        var noticeBox = notice.BoundingRectangle;
        var windowBox = window.BoundingRectangle;
        string measured = $"window {windowBox.Width}x{windowBox.Height}; notice {noticeBox.Width}x{noticeBox.Height} " +
                          $"(top {noticeBox.Top - windowBox.Top} below the window's top)";
        _output.WriteLine("#214 measurement, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ": " + measured);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "plantoir-214-measurement.txt"), measured + Environment.NewLine);

        Assert.True(noticeBox.Height > 0, "the notice was not drawn at all: " + measured);
        Assert.True(noticeBox.Height < windowBox.Height, "the notice claims more height than the window has: " + measured);
        Assert.True(noticeBox.Bottom <= windowBox.Bottom + 1, "the notice runs past the window's bottom edge: " + measured);
    }

    /// <summary>
    /// #214's other half (bundle 11, V5/W3): a REAL publish to a folder, then
    /// the window squeezed (it goes no narrower than its minimum, 900 epx:
    /// 1350 px at 150%, #542), then the five parts
    /// of the folder publish's Done panel measured against the window — the
    /// phase, the folder sentence, Show in File Explorer, the render note and
    /// Show Details. Each is an element WITH an automation peer (the panels
    /// around them never reach the tree), and a part that is missing FAILS the
    /// test rather than being skipped. Reported in
    /// <c>%TEMP%\plantoir-214-donepanel.txt</c>.
    /// </summary>
    [UiFact]
    public void TheFolderPublishsDonePanelStaysInsideASqueezedWindow()
    {
        const string code = "UISQZ4";
        using var app = new DrivenApp(courses =>
        {
            string root = Path.GetDirectoryName(Path.GetDirectoryName(courses)!)!;
            string longFolder = Path.Combine(root, "Exported site for the school's web host, Introduction to Computer Science Grade 11");
            Directory.CreateDirectory(longFolder);
            EndToEnd.WriteCourse(courses, code, "Squeezed Done Panel", new[] { "Concepts" }, EndToEnd.PublishesTo(longFolder));
        });
        app.SelectSection(code, 1);
        EndToEnd.DeployAndWait(app, TimeSpan.FromMinutes(15));

        var window = app.Window;
        string[] ids = { "taskPhaseLabel", "publishedFolderSentence", "publishedFolderButton", "publishedFolderRenderNote", "taskDetailsDisclosure" };
        var sizeBefore = window.BoundingRectangle.Size;
        window.Patterns.Transform.Pattern.Resize(500, 800);
        Retry.WhileFalse(() => window.BoundingRectangle.Size != sizeBefore, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(100));   // not one already at its smallest
        DrivenApp.AtRest(() => window.BoundingRectangle.Height, "the window's height");
        // The panel is laid out after the window: every part comes to be inside it, and stays there.
        bool AllAreInside() => ids.All(id => app.Find(id, $"the Done panel's {id}").BoundingRectangle is { IsEmpty: false } box
                                             && box.Bottom <= window.BoundingRectangle.Bottom + 1);
        DrivenApp.Until(AllAreInside, "a part of the Done panel never came inside the squeezed window");
        DrivenApp.StaysSo(AllAreInside, "a part of the Done panel did not stay inside the squeezed window");
        var windowBox = window.BoundingRectangle;
        var parts = new List<string>();
        foreach (string id in ids)
        {
            var part = app.Find(id, $"the Done panel's {id}");   // missing is a failure, not a skip
            var box = part.BoundingRectangle;
            Assert.False(box.IsEmpty, $"{id} is in the tree but has no size");
            parts.Add($"{id} {box.Width}x{box.Height} (bottom {box.Bottom - windowBox.Top})");
            Assert.True(box.Height < windowBox.Height, $"{id} claims more height than the window has: {box} in {windowBox}");
            Assert.True(box.Bottom <= windowBox.Bottom + 1, $"{id} runs past the window's bottom edge: {box} in {windowBox}");
        }
        string measured = $"window {windowBox.Width}x{windowBox.Height}; " + string.Join("; ", parts);
        _output.WriteLine("#214 Done panel measurement, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ": " + measured);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "plantoir-214-donepanel.txt"), measured + Environment.NewLine);
        Assert.Equal(5, parts.Count);
    }
}
