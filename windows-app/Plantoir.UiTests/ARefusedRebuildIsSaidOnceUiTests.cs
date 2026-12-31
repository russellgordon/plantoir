using FlaUI.Core.AutomationElements;

namespace Plantoir.UiTests;

/// <summary>
/// #1022: Section ▸ Rebuild Preview whose run cannot start is said once. The
/// window's own dialog says it, so the menu, told that it was shown, does not
/// say it again in a dialog of its own.
/// </summary>
public class ARefusedRebuildIsSaidOnceUiTests
{
    private const string Code = "UISAIDONCE";
    private const string Title = "Cannot Preview Yet";
    private const string Ended = Code + "/1 · Section ▸ Rebuild Preview — not rebuilt";

    [UiFact]
    public void TheMenuDoesNotSayAgainWhatTheWindowShowed()
    {
        string front = EndToEnd.Marker("Front");
        using var app = new DrivenApp(courses => EndToEnd.WriteCourse(courses, Code, "Said Once Course", new[] { "Concepts" },
                                                                      frontPage: $"---\ntitle: {Code}\n---\n# Welcome\n\n{front}\n"));
        app.SelectSection(Code, 1);
        app.WillServe(Code, 1);
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        Assert.True(app.WaitAnsweringDialogs(() => app.Find("previewButton", "the Preview button").Name == "Stop Preview", DrivenApp.LongEnough),
                    "the first preview never started" + app.AnsweredSoFar);
        // Up, not only begun (#1022): the button reads Stop Preview before the
        // launcher has been read, and one taken away by then ends that preview.
        // Rebuild Preview is then greyed, and nothing is asked or said.
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(front) is not null, TimeSpan.FromMinutes(15)),
                    "the first preview never came up" + app.AnsweredSoFar + MenuBar.WhatWasLogged(app));

        string launcher = Path.Combine(app.WorkspacePath, "preview.ps1");
        string aside = launcher + ".aside";
        File.Move(launcher, aside);
        try
        {
            EndToEnd.PressMenuBarItem(app, "Section", "sectionRebuildPreview");
            Assert.True(app.WaitAnsweringDialogs(() => app.OpenDialog() is { } dialog && dialog.Name == Title, DrivenApp.LongEnough, except: Title),
                        "no \"Cannot Preview Yet\" came up for a rebuild that could not start; the button reads " + app.Find("previewButton", "the Preview button").Name + app.AnsweredSoFar + MenuBar.WhatWasLogged(app));
            // The menu has its answer while the dialog is still up: nobody waits on the OK.
            DrivenApp.Until(() => MenuBar.Trail(app).Contains(Ended), "the menu was not answered while the dialog was up");
            MenuBar.CloseDialog(app);
            DrivenApp.StaysSo(() => app.OpenDialog() is null, "the refusal was said a second time");
        }
        finally
        {
            File.Move(aside, launcher);
        }
    }
}
