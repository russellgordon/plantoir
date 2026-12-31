using System.Diagnostics;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #473: the first window after an update appears at once, while the app
/// copies what it needs into the working folder in the background — and
/// Preview and New Course wait for it, disabled with the reason, rather than
/// building from a half-copied folder. <c>documentation/12-windows-app.md</c>
/// → "Getting a folder ready after an update (#473)".
///
/// <para>The fixture makes the copy real rather than simulated: the folder's
/// copy of the subject skeletons (about 2,400 small files) is deleted before
/// launch, so the app has a genuine copy to make — several seconds on the
/// i5-8365U this was written on — and nothing in the app is stubbed.</para>
/// </summary>
[Collection("drives the real app")]
public class GettingReadyUiTests
{
    /// <summary>
    /// How long the copy of the skeletons may take before the test calls it
    /// stuck. Measured on 2026-10-08 (Lenovo 20QES70500, Intel Core i5-8365U,
    /// Windows 11 Pro 26200): 2,389 files in 5.3 s, the window shown 2.2 s
    /// after the copy started. Set at about eleven times that, because a copy
    /// on a loaded machine is slow rather than broken.
    /// </summary>
    private static readonly TimeSpan CopyPatience = TimeSpan.FromSeconds(60);

    [UiFact]
    public void TheWindowAppearsWhileTheFolderIsGotReadyAndPreviewWaitsForIt()
    {
        var launched = Stopwatch.StartNew();
        using var app = new DrivenApp(
            CourseFixtures.WriteBoth,
            beforeLaunch: workspace =>
            {
                string skeletons = Path.Combine(workspace, ".toolchain", "support", "skeletons");
                Assert.True(Directory.Exists(skeletons), "the fixture's folder had no skeletons to take away");
                Directory.Delete(skeletons, recursive: true);
                launched.Restart();
            },
            waitUntilReady: false);
        TimeSpan windowAfter = launched.Elapsed;

        // The window, the sidebar and its rows are here while the copy runs.
        Assert.True(app.Readiness() == "copying",
            $"The window should appear while the folder is still being got ready, but its status was '{app.Readiness()}' " +
            $"{windowAfter.TotalSeconds:0.0} s after launch — either the copy is no longer in the background or it finished first.");

        var add = app.Find("addCourseButton", "the + button");
        Assert.False(add.IsEnabled, "New Course was offered while the folder was still being got ready");
        Assert.Equal(ToolchainReadiness.GettingReadyMessage, add.Properties.HelpText.ValueOrDefault);

        app.SelectSection(CourseFixtures.Renamed, 1);
        var preview = app.Find("previewButton", "the Preview button");
        var deploy = app.Find("deployButton", "the Deploy button");
        if (app.Readiness() != "copying")
            Console.WriteLine("#473 fixture: the copy finished before the section opened, so the disabled Preview, " +
                              "Deploy and banner were NOT checked on this run (the window-while-copying and + checks above were).");
        else
        {
            Assert.False(preview.IsEnabled, "Preview was offered while the folder was still being got ready");
            Assert.False(deploy.IsEnabled, "Deploy was offered while the folder was still being got ready");
            Assert.Equal(ToolchainReadiness.GettingReadyMessage, preview.Properties.HelpText.ValueOrDefault);

            // The banner, once the copy has outlasted its one-second delay.
            bool bannerShown = Retry.WhileFalse(() =>
                    app.Readiness() != "copying" || HasText(app, ToolchainReadiness.GettingReadyTitle),
                DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result;
            Assert.True(bannerShown && (app.Readiness() != "copying" || HasText(app, ToolchainReadiness.GettingReadyMessage)),
                "the banner never said the folder was being got ready");
        }

        app.WaitUntilReady(CopyPatience);
        TimeSpan readyAfter = launched.Elapsed;
        Console.WriteLine($"#473 fixture: window after {windowAfter.TotalSeconds:0.0} s, folder ready after {readyAfter.TotalSeconds:0.0} s.");

        Assert.True(Retry.WhileFalse(() => preview.IsEnabled, DrivenApp.LongEnough).Result,
            "Preview stayed disabled after the folder was ready");
        Assert.True(Retry.WhileFalse(() => deploy.IsEnabled, DrivenApp.LongEnough).Result,
            "Deploy stayed disabled after the folder was ready");
        Assert.True(Retry.WhileFalse(() => add.IsEnabled, DrivenApp.LongEnough).Result,
            "New Course stayed disabled after the folder was ready");
        Assert.True(Retry.WhileFalse(() => !HasText(app, ToolchainReadiness.GettingReadyTitle), DrivenApp.LongEnough).Result,
            "the banner stayed after the folder was ready");
        Assert.True(Directory.Exists(Path.Combine(app.WorkspacePath, ".toolchain", "support", "skeletons")),
            "the folder was said to be ready but the skeletons were never copied back");
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(app.WorkspacePath, "courses", ".internal", "activity"),
                                              ToolchainReadiness.MarkerPrefix + "*"));
    }

    // MainWindow.AskBeforeQuittingThroughWork's own lines in startup.log.
    private const string ClosingWaits = "closing waits for the tools copy to finish";
    private const string TheCopyHasFinished = "closing: the tools copy has finished";

    private static bool HasText(DrivenApp app, string text)
    {
        try
        {
            return app.Window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Text).And(cf.ByName(text))) is not null;
        }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>
    /// #484: closing the last window while the folder's tools are being
    /// copied keeps the window up, with its banner, until the copy has
    /// finished — and then Plantoir quits. Before, the copy was ended
    /// part-way and left <c>.toolchain\</c> half old and half new. The fixture
    /// deletes <c>.toolchain\support</c> (the skeletons and the example
    /// content, about 12,000 files) so the copy outlasts the close.
    /// </summary>
    /// <remarks>
    /// The close is sent once, and Plantoir's own log says that it came and what
    /// was done about it (#1126): a close that never arrived and a close that was
    /// not finished look the same on screen.
    /// </remarks>
    [UiFact]
    public void ClosingDuringTheCopyWaitsForItThenQuits()
    {
        var launched = Stopwatch.StartNew();
        using var app = new DrivenApp(
            CourseFixtures.WriteBoth,
            beforeLaunch: workspace =>
            {
                string support = Path.Combine(workspace, ".toolchain", "support");
                Assert.True(Directory.Exists(support), "the fixture's folder had no support folder to take away");
                Directory.Delete(support, recursive: true);
                launched.Restart();
            },
            waitUntilReady: false);
        TimeSpan windowAfter = launched.Elapsed;
        if (app.Readiness() != "copying")
        {
            Console.WriteLine($"#484 fixture: the copy finished {windowAfter.TotalSeconds:0.0} s after launch, before the close " +
                              "could be tried, so the wait was NOT checked on this run.");
            return;
        }

        TimeSpan closedAt = launched.Elapsed;
        app.AskTheWindowToClose();
        // No line and Plantoir gone: the copy ended before the close was read, or was cut short, which the files below say.
        bool isHeard = Retry.WhileFalse(() => MenuBar.Log(app).Contains(ClosingWaits) || app.HasExited, DrivenApp.LongEnough, TimeSpan.FromMilliseconds(50)).Result;
        if (!isHeard)
            throw new Xunit.Sdk.XunitException($"the close was never heard: {closedAt.TotalSeconds:0} s after the launch it was sent, and startup.log has no \"{ClosingWaits}\"; " +
                             $"it reads \"{app.Readiness()}\".{MenuBar.LogNewestFirst(app)}{MenuBar.TrailNewestFirst(app)}");
        bool waitsForTheCopy = MenuBar.Log(app).Contains(ClosingWaits);
        // Asked after that line: the window answers only once the close has begun its wait.
        bool stillCopying = waitsForTheCopy && !app.HasExited && app.Readiness() == "copying";
        if (stillCopying)
        {
            Assert.True(Retry.WhileFalse(() => app.Readiness() != "copying" || HasText(app, ToolchainReadiness.GettingReadyTitle),
                    DrivenApp.LongEnough, TimeSpan.FromMilliseconds(200)).Result,
                "the window stayed up but its banner did not say why");
        }

        // The copy may still be going, on a computer slow to start: that is waited for by itself, so a red says which it was.
        Assert.True(Retry.WhileFalse(() => app.HasExited || app.Readiness() is not ("copying" or ""), DrivenApp.ReadyPatience, TimeSpan.FromMilliseconds(100)).Result,
            $"the copy had not finished {launched.Elapsed.TotalSeconds:0} s after the launch, and Plantoir was still open.{MenuBar.LogNewestFirst(app)}");
        Assert.True(Retry.WhileFalse(() => app.HasExited, CopyPatience, TimeSpan.FromMilliseconds(100)).Result,
            $"Plantoir never quit after the copy finished; startup.log {(waitsForTheCopy ? "has" : "has no")} \"{ClosingWaits}\".{MenuBar.LogNewestFirst(app)}{MenuBar.TrailNewestFirst(app)}");
        TimeSpan exitedAt = launched.Elapsed;
        Console.WriteLine($"#484 fixture: window after {windowAfter.TotalSeconds:0.0} s, closed at {closedAt.TotalSeconds:0.0} s, " +
                          $"waited for the copy: {waitsForTheCopy}, still copying once it was heard: {stillCopying}, quit at {exitedAt.TotalSeconds:0.0} s.");

        if (waitsForTheCopy) Assert.Contains(TheCopyHasFinished, MenuBar.Log(app));
        // Nothing was cut short: every file of the bundle's support folder is there.
        string bundled = Path.Combine(Path.GetDirectoryName(DrivenApp.ExecutablePath)!, "Toolchain", "support");
        string copied = Path.Combine(app.WorkspacePath, ".toolchain", "support");
        Assert.Equal(Directory.EnumerateFiles(bundled, "*", SearchOption.AllDirectories).Count(),
                     Directory.EnumerateFiles(copied, "*", SearchOption.AllDirectories).Count());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(app.WorkspacePath, "courses", ".internal", "activity"),
                                              ToolchainReadiness.MarkerPrefix + "*"));
        if (stillCopying) Assert.Contains(", and Plantoir waited for it before closing", MenuBar.Trail(app));
    }
}
