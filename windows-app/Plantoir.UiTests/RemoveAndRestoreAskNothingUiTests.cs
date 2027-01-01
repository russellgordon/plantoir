using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Assist;

namespace Plantoir.UiTests;

/// <summary>
/// #1002 in the real window: Remove Section and Restore from Archive ask
/// nothing, and a section restored into a FOLDED course is unfolded into view
/// and selected (Round 42 numbers 3, 4 and 24).
/// </summary>
[Collection("drives the real app")]
public class RemoveAndRestoreAskNothingUiTests
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;
    private const string Section = "sidebar-ICS3U-section2";

    private static void TwoSections(string coursesDir)
    {
        string dir = Path.Combine(coursesDir, "ICS3U");
        foreach (int section in new[] { 1, 2 })
        {
            Directory.CreateDirectory(Path.Combine(dir, "section" + section));
            File.WriteAllText(Path.Combine(dir, "section" + section, "index.md"), "# Section\n", new UTF8Encoding(false));
        }
        File.WriteAllText(Path.Combine(dir, "course_config.json"),
            """{ "course_code": "ICS3U", "course_name": "Computer Science", "num_sections": 2, "section_numbers": [1, 2], "shared_folders": [], "per_section_folders": [], "shared_files": [], "per_section_files": [] }""",
            new UTF8Encoding(false));
    }

    private static void Press(DrivenApp app, VirtualKeyShort key)
    {
        CopyAPageEscapeUiTests.Front(app);
        Keyboard.Type(key);
    }

    private static bool Gone(DrivenApp app, string id) =>
        Retry.WhileFalse(() => app.FindOrNull(id, TimeSpan.Zero) is null, Patience, TimeSpan.FromMilliseconds(200)).Result;

    /// <summary>A look that times out has not answered: "not yet", as <see cref="DrivenApp.FindOrNull"/> has it.</summary>
    private static T? Look<T>(Func<T?> look) where T : class
    {
        try { return look(); }
        catch (COMException) { return null; }
    }

    private static AutomationElement? ArchivedRow(DrivenApp app) =>
        app.Window.FindAllDescendants(cf => cf.ByControlType(ControlType.TreeItem))
                  .FirstOrDefault(item => (item.Properties.AutomationId.ValueOrDefault ?? "").StartsWith("archived-", StringComparison.Ordinal));

    /// <summary>
    /// Clicks the archived row until its pane shows Restore, which is what
    /// says the row is selected: File ▸ Restore from Archive is grey until
    /// then. A click can miss while the group is still opening, so it is
    /// checked and made again, as <see cref="DrivenApp.SelectCourse"/> does.
    /// </summary>
    private static void SelectTheArchivedRow(DrivenApp app)
    {
        const int Tries = 3;
        for (int attempt = 1; attempt <= Tries; attempt++)
        {
            var row = Retry.WhileNull(() => Look(() => ArchivedRow(app)), Patience, TimeSpan.FromMilliseconds(200)).Result;
            Assert.True(row is not null, "the removed section is not listed under Archived");
            try { app.ClickMiddleOf(row!); }
            catch (Exception missed) when (attempt < Tries && missed is (ClickWouldMissException or COMException)) { }
            var restore = Retry.WhileNull(
                () => Look(() => app.Window.FindFirstDescendant(cf => cf.ByName("Restore").And(cf.ByControlType(ControlType.Button)))),
                TimeSpan.FromSeconds(6), TimeSpan.FromMilliseconds(250)).Result;
            if (restore is not null) return;
        }
        Assert.Fail($"the archived section's pane showed no Restore button after {Tries} clicks on its row");
    }

    [UiFact]
    public void ASectionGoesAtOnce_AndComesBackSelectedInAFoldedCourse()
    {
        using var app = new DrivenApp(TwoSections);
        app.SelectSection("ICS3U", 2);
        Press(app, VirtualKeyShort.DELETE);
        Assert.True(Gone(app, Section), $"Delete left Section 2 there; on screen: {app.OpenDialog()?.Name ?? "no question"}");
        Assert.True(app.OpenDialog() is null, "Remove Section asked a question");

        // Folded with the keyboard, as a teacher does: a fold with no input on the tree is undone by the sidebar.
        app.SelectCourse("ICS3U");
        Press(app, VirtualKeyShort.LEFT);
        Assert.True(Gone(app, "sidebar-ICS3U-section1"), "the course did not fold");

        var archived = app.Find("archivedGroup", "the Archived group");
        if (archived.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
            archived.Patterns.ExpandCollapse.Pattern.Expand();
        SelectTheArchivedRow(app);
        DrivenApp.PressMenuItem(MenuBar.Open(app, "File", "fileRestoreFromArchive")["fileRestoreFromArchive"]);

        var back = Retry.WhileNull(() => Look(() => app.FindOrNull(Section, TimeSpan.Zero) is { } found
                                                    && !found.IsOffscreen && found.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault ? found : null),
                                   Patience, TimeSpan.FromMilliseconds(200)).Result;
        Assert.True(app.OpenDialog() is null, "Restore from Archive asked a question");
        Assert.True(back is not null, "the restored section is not selected in view");
    }

    // ---- Undo takes a removal's band away, Redo shows it again (Round 43 number 67) ----

    private const string Band = "turnedOffDeployNotice";

    private static int Schtasks(params string[] arguments) => AskSchtasks(arguments).ExitCode;

    private static (int ExitCode, string Said) AskSchtasks(params string[] arguments)
    {
        var start = new ProcessStartInfo("schtasks.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var run = Process.Start(start)!;
        string said = run.StandardOutput.ReadToEnd();
        said += run.StandardError.ReadToEnd();
        run.WaitForExit();
        return (run.ExitCode, said);
    }

    /// <summary>
    /// For a failure's words: whether Task Scheduler still holds the deploy. From
    /// the whole list, as the app asks for it: asked for one task, a query that
    /// fails does not say whether the task has gone or could not be read.
    /// </summary>
    private static string HowTheDeployStands(string task)
    {
        var (exitCode, said) = AskSchtasks("/Query", "/FO", "CSV", "/NH");
        if (exitCode != 0) return $"Task Scheduler's list COULD NOT BE READ (exit code {exitCode}: {said.Trim()})";
        return said.Contains(task, StringComparison.Ordinal) ? "Task Scheduler STILL HOLDS the deploy" : "Task Scheduler no longer holds the deploy";
    }

    /// <summary>A deploy of Section 2 set for a year from now, as Task Scheduler and the app's own files hold one; its task's name.</summary>
    private static string SetADeployOfSectionTwo(DrivenApp app)
    {
        DateTimeOffset when = DateTimeOffset.Now.AddYears(1);
        string name = TaskScheduling.NameFor("ICS3U", 2, app.WorkspacePath);
        string job = TaskScheduling.JobPath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(job)!);
        File.WriteAllText(job, ScheduledRun.WriteJob(new ScheduledRun.Job(name, app.WorkspacePath, "ICS3U", 2, when, [])));
        string definition = Path.Combine(app.StateDirectory, "deploy-task.xml");
        File.WriteAllText(definition, $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><TimeTrigger><StartBoundary>{when:yyyy-MM-ddTHH:mm:ss}</StartBoundary><Enabled>true</Enabled></TimeTrigger></Triggers>
              <Actions><Exec><Command>{DrivenApp.ExecutablePath}</Command><Arguments>{TaskScheduling.RunArgument} "{name}"</Arguments></Exec></Actions>
            </Task>
            """, Encoding.Unicode);
        Assert.Equal(0, Schtasks("/Create", "/F", "/TN", name, "/XML", definition));
        return name;
    }

    /// <summary>File ▸ New Window's window, once its sidebar lists the course.</summary>
    private static AutomationElement? SecondWindow(DrivenApp app)
    {
        IntPtr first = app.Window.Properties.NativeWindowHandle.Value;
        return Look(() => app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId))
            .FirstOrDefault(top => top.Properties.NativeWindowHandle.ValueOrDefault != first
                                   && top.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-ICS3U")) is not null));
    }

    private static bool Shows(AutomationElement window, bool band) =>
        Retry.WhileFalse(() =>
        {
            try { return window.FindFirstDescendant(cf => cf.ByAutomationId(Band)) is not null == band; }
            catch (COMException) { return false; }
        }, Patience, TimeSpan.FromMilliseconds(200)).Result;

    /// <summary>
    /// Edit ▸ Undo or Redo, once lit: a step with a deploy in it is judged by
    /// asking Task Scheduler, off the window's thread, and the answer is drawn
    /// when the menu opens.
    /// </summary>
    private static void ChooseOnceItIsLit(DrivenApp app, string item)
    {
        AutomationElement? lit = Retry.WhileNull(() => Look(() =>
        {
            CopyAPageEscapeUiTests.Front(app);
            AutomationElement found = MenuBar.Open(app, "Edit", item)[item];
            if (found.IsEnabled) return found;
            Keyboard.Type(VirtualKeyShort.ESCAPE);
            return null;
        }), DrivenApp.LongEnough, TimeSpan.FromMilliseconds(500)).Result;
        Assert.True(lit is not null, item + " stayed greyed");
        DrivenApp.PressMenuItem(lit!);
    }

    [UiFact]
    public void UndoTakesTheBandAwayAndRedoShowsItInBothWindowsOnTheFolder()
    {
        using var app = new DrivenApp(TwoSections);
        string task = SetADeployOfSectionTwo(app);
        try
        {
            CopyAPageEscapeUiTests.Front(app);
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
            var second = Retry.WhileNull(() => SecondWindow(app), DrivenApp.LongEnough).Result;
            Assert.True(second is not null, "File > New Window opened no second window on the folder");
            // The deploy was set behind Plantoir's back, and a removal goes by the list it
            // read from Task Scheduler up to two seconds before. The new window has it read
            // again; the clock on the row is the app saying that it knows of the deploy.
            DrivenApp.Until(() => app.IsThere("setForLaterMark-ICS3U-section2"),
                            "Section 2's row never showed the deploy set for later");

            app.SelectSection("ICS3U", 2);
            Press(app, VirtualKeyShort.DELETE);
            Assert.True(Gone(app, Section), "Delete left Section 2 there");
            if (!Shows(app.Window, true))
                Assert.Fail($"the removal showed no band. {HowTheDeployStands(task)}.{MenuBar.TrailNewestFirst(app)}");
            Assert.NotEqual(0, Schtasks("/Query", "/TN", task));

            ChooseOnceItIsLit(app, "editUndo");
            Assert.True(Shows(app.Window, false), "Undo left the band up");
            Assert.Equal(0, Schtasks("/Query", "/TN", task));

            ChooseOnceItIsLit(app, "editRedo");
            Assert.True(Shows(app.Window, true), "Redo did not show the band again");
            Assert.True(Shows(second!, true), "Redo did not show the band in the other window");

            // Dismissed here, still up there: an Undo takes it from there, and a Redo shows it in both.
            app.Find("dismissTurnedOffDeploy", "the band's Dismiss").AsButton().Invoke();
            Assert.True(Shows(app.Window, false), "Dismiss left the band up");
            Assert.True(Shows(second!, true), "Dismiss in one window took the band from the other");
            ChooseOnceItIsLit(app, "editUndo");
            Assert.True(Shows(second!, false), "Undo left the band up in the other window");
            ChooseOnceItIsLit(app, "editRedo");
            Assert.True(Shows(app.Window, true), "Redo did not show the band where it was dismissed");
            Assert.True(Shows(second!, true), "the second Redo did not show the band in the other window");
        }
        finally
        {
            Schtasks("/Delete", "/F", "/TN", task);
        }
    }
}
