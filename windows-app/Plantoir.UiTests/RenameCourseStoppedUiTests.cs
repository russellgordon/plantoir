using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1031, ruling 227.7, in the real window: a course with a page open in
/// another program (this test) is not renamed; the message names the folder
/// and the cause, and once the page is closed Try Again renames with the code
/// typed, the Rename dialog not coming back in between.
/// </summary>
[Collection("drives the real app")]
public sealed class RenameCourseStoppedUiTests
{
    private const string Code = "RCS3U";
    private const string NewCode = "RCT3U";

    private static bool Becomes(Func<bool> condition) =>
        Retry.WhileFalse(condition, TimeSpan.FromSeconds(60)).Result;

    private static bool Shows(DrivenApp app, string text) =>
        app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Append(dialog.Name).Contains(text);

    private static string WhatThereIsInstead(DrivenApp app) =>
        "; on screen: " + (app.OpenDialog() is { } dialog ? dialog.Name + " | " + string.Join(" | ", DrivenApp.TextsUnder(dialog)) : "no dialog");

    [UiFact]
    public void AfterAPageIsClosedTryAgainRenamesWithTheCodeTyped()
    {
        string page = "";
        using var app = new DrivenApp(courses =>
        {
            EndToEnd.WriteCourse(courses, Code, "Rename Course Stopped", new[] { "Concepts" });
            page = Path.Combine(courses, Code, "Concepts", "Open Here.md");
            Directory.CreateDirectory(Path.GetDirectoryName(page)!);
            File.WriteAllText(page, "# Open Here\n");
        });
        var said = new CourseRenameStopped(Code, Code, CourseRenameCause.InUse);
        string renamed = Path.Combine(app.WorkspacePath, "courses", NewCode);

        app.PressRowMenuItem("sidebar-" + Code, "Rename");
        app.Find("renameField", "the course code field").AsTextBox().Text = NewCode;
        Assert.True(Becomes(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")) is { IsEnabled: true }), "Rename never became enabled");
        using (new FileStream(page, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            app.Find("PrimaryButton", "Rename").AsButton().Invoke();
            if (!Becomes(() => Shows(app, said.Title) && Shows(app, said.Message))) Assert.Fail("the message never came" + WhatThereIsInstead(app));
            Assert.Equal(CourseRenameStopped.TryAgainButton, app.Find("PrimaryButton", "Try Again").Name);
            Assert.Equal(CourseRenameStopped.CancelButton, app.Find("CloseButton", "Cancel").Name);
            Assert.False(Directory.Exists(renamed), "the course was renamed");
        }

        app.Find("PrimaryButton", "Try Again").AsButton().Invoke();
        bool theDialogCameBack = false;
        Assert.True(Becomes(() =>
        {
            if (app.FindOrNull("renameField", TimeSpan.Zero) is not null) theDialogCameBack = true;
            return Directory.Exists(renamed);
        }), "Try Again did not rename" + WhatThereIsInstead(app));
        Assert.False(theDialogCameBack, "the Rename dialog came back while Try Again renamed");
        Assert.True(Becomes(() => app.FindOrNull("sidebar-" + NewCode, TimeSpan.Zero) is not null && app.OpenDialog() is null), "the course never showed under its new code");
    }
}
