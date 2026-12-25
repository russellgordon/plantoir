using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// Ruling 224.3 in the real window: the disk is really filled
/// (<see cref="FullDisk"/>), so it is for a virtual machine only.
/// </summary>
[Collection("drives the real app")]
public sealed class UnitWordRenameFullDiskUiTests
{
    private const string Code = CourseFixtures.NeverAsked;

    private static bool Becomes(Func<bool> condition) =>
        Retry.WhileFalse(condition, TimeSpan.FromSeconds(120)).Result;

    private static bool Shows(DrivenApp app, string title) =>
        app.OpenDialog() is { } dialog && DrivenApp.TextsUnder(dialog).Append(dialog.Name).Contains(title);

    /// <summary>For a failure only: the dialog on screen, and what Plantoir's own record says.</summary>
    private static string WhatThereIsInstead(DrivenApp app) =>
        "; on screen: " + (app.OpenDialog() is { } dialog ? dialog.Name + " | " + string.Join(" | ", DrivenApp.TextsUnder(dialog)) : "no dialog")
        + "; the activity record: " + MenuBar.Trail(app).ReplaceLineEndings(" / ");

    /// <summary>Try Again renames with the word typed, the Rename dialog not coming back in between.</summary>
    [UiFact]
    public void AfterAFullDiskTryAgainRenamesWithTheWordTyped()
    {
        const int Large = 64 * 1024 * 1024;
        string classes = "";
        using var app = new DrivenApp(courses =>
        {
            CourseFixtures.WriteBoth(courses);
            classes = Path.Combine(courses, Code, "section1", "All Classes");
            File.WriteAllText(Path.Combine(classes, "Unit 1, Day 1.md"), "# Unit 1, Day 1\n", new UTF8Encoding(false));
            // More than the room left below, so the backup cannot be finished.
            var bytes = new byte[Large];
            new Random(1182).NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(courses, Code, "section1", "Handout.bin"), bytes);
        });
        FullDisk? disk = null;
        try
        {
            app.SelectCourse(Code);
            app.Find("renameUnitWordButton", "Rename…").AsButton().Invoke();
            app.Find("renameUnitWordField", "the new word").AsTextBox().Text = "Module";
            Assert.True(Becomes(() => app.OpenDialog()?.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")) is { IsEnabled: true }), "Rename never became enabled");
            disk = new FullDisk(Path.GetDirectoryName(app.WorkspacePath)!, Large / 2);
            app.Find("PrimaryButton", "Rename").AsButton().Invoke();
            if (!Becomes(() => Shows(app, UnitWordRenameWording.DiskIsFullTitle)))
                Assert.Fail("the message of a full disk never came" + WhatThereIsInstead(app));
            Assert.True(File.Exists(Path.Combine(classes, "Unit 1, Day 1.md")), "the page was renamed");

            disk.Dispose();
            app.Find("PrimaryButton", "Try Again").AsButton().Invoke();
            bool theSheetCameBack = false;
            Assert.True(Becomes(() =>
            {
                if (app.FindOrNull("renameUnitWordField", TimeSpan.Zero) is not null) theSheetCameBack = true;
                return File.Exists(Path.Combine(classes, "Module 1, Day 1.md"));
            }), "Try Again did not rename");
            Assert.False(theSheetCameBack, "the Rename dialog came back while Try Again renamed");
            Assert.True(Becomes(() => app.OpenDialog() is null), "a dialog is still open after the rename");
        }
        finally { disk?.Dispose(); }
    }
}
