using FlaUI.Core.AutomationElements;
using Plantoir.Core.Scripting;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// #1125: a rebuild that started nothing is never told as "rebuilding". Asked
/// from Section ▸ Rebuild Preview, which goes through the entry the
/// assistant's rebuild_preview takes (<c>MainWindow.RebuildPreviewFor</c>) and
/// is answered in the same words; what it was told is the end of the trail's
/// line. The start is made to fail the nearest real way: the folder's launcher
/// is moved aside while the preview is up.
/// </summary>
[Collection("drives the real app")]
public class RebuildPreviewThatStartsNothingUiTests
{
    private const string Code = "UIREBUILD";
    private const string Title = "Cannot Preview Yet";
    private const string Asked = Code + "/1 · Section ▸ Rebuild Preview — ";
    private readonly ITestOutputHelper _output;

    public RebuildPreviewThatStartsNothingUiTests(ITestOutputHelper output) => _output = output;

    [UiFact]
    public void ARebuildWhoseRunCannotStartIsNotToldAsRebuilding()
    {
        string front = EndToEnd.Marker("Front");
        using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Rebuild Course", new[] { "Concepts" },
                                                                      frontPage: $"---\ntitle: {Code}\n---\n# Welcome\n\n{front}\n"));
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        EndToEnd.PreviewUntilItServes(app, front);

        string launcher = Path.Combine(app.WorkspacePath, "preview.ps1");
        string aside = launcher + ".aside";
        File.Move(launcher, aside);
        try
        {
            EndToEnd.PressMenuBarItem(app, "Section", "sectionRebuildPreview");
            if (!app.WaitAnsweringDialogs(() => app.OpenDialog() is { } dialog && dialog.Name == Title, TimeSpan.FromSeconds(90), except: Title))
                throw new Xunit.Sdk.XunitException("no \"Cannot Preview Yet\" came up for a rebuild that could not start." + EndToEnd.WhatThePreviewLastSaid(app));
            Assert.Contains(ScriptRunner.FolderIsMissingAPiece, DrivenApp.TextsUnder(app.OpenDialog()!));
            MenuBar.CloseDialog(app);
            Assert.True(app.WaitAnsweringDialogs(() => MenuBar.Trail(app).Contains(Asked), TimeSpan.FromSeconds(30)),
                        "the trail never said how Rebuild Preview ended");
            string trail = MenuBar.Trail(app);
            foreach (string line in trail.Split('\n'))
                if (line.Contains(Asked)) _output.WriteLine(line.Trim());
            Assert.Contains(Asked + "not rebuilt", trail);
            Assert.DoesNotContain(Asked + "rebuilt", trail);
        }
        finally
        {
            File.Move(aside, launcher);
        }
    }
}
