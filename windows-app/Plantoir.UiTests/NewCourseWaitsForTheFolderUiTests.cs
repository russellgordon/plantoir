using System.Diagnostics;
using System.Runtime.InteropServices;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #1234: New Course is open and filled in when a second window on the same
/// folder begins to copy the tools into it. The copy is held at its turn by a
/// marker of this process's own, as another Plantoir's copy would hold it, so
/// it is under way until this test takes the marker away and no wait is on a
/// time. With no press, Create Course and Add Example Course grey and the line
/// says why; the copy ends, and both come back with the line gone.
/// </summary>
[Collection("drives the real app")]
public sealed class NewCourseWaitsForTheFolderUiTests : IDisposable
{
    // MARK: - Stored properties

    private DrivenApp? _app;
    private string? _marker;

    // MARK: - Functions

    public void Dispose()
    {
        // The copy goes on before the app is closed, however the test ended.
        LetTheCopyGoOn();
        _app?.Dispose();
    }

    private void HoldTheNextCopy(string workspace)
    {
        using var mine = Process.GetCurrentProcess();
        _marker = ToolchainReadiness.MarkerPath(workspace, mine.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(_marker)!);
        File.WriteAllText(_marker, $"{mine.Id}\n{mine.ProcessName}\n{DateTime.UtcNow:O}\n");
        // A folder whose first tool is gone is copied into at the next reload.
        File.Delete(Path.Combine(workspace, ".toolchain", ToolchainMirror.RecipeRootFiles[0]));
    }

    private void LetTheCopyGoOn()
    {
        if (_marker is null) return;
        File.Delete(_marker);
        _marker = null;
    }

    private static AutomationElement? SecondWindow(DrivenApp app)
    {
        IntPtr first = app.Window.Properties.NativeWindowHandle.Value;
        try
        {
            foreach (var top in app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)))
                if (top.Properties.NativeWindowHandle.ValueOrDefault != first
                    && top.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-" + CourseFixtures.Renamed)) is not null)
                    return top;
        }
        catch (COMException) { }   // a window still being made: looked at again
        return null;
    }

    [UiFact]
    public void ACopyBegunInAnotherWindowGreysTheOpenWizardAndSaysWhy()
    {
        _app = new DrivenApp(CourseFixtures.WriteBoth);
        var app = _app;
        app.BringToFront();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N);
        var second = Retry.WhileNull(() => SecondWindow(app), DrivenApp.LongEnough).Result;
        Assert.True(second is not null, "File > New Window opened no second window on the folder");

        // Each look throws when it is not answered, so "not there" is only ever an answer.
        AutomationElement? InTheWizard(string automationId) =>
            (app.OpenDialog() ?? throw new InvalidOperationException("New Course was not found"))
                .FindFirstDescendant(cf => cf.ByAutomationId(automationId));
        bool IsLive(string automationId) =>
            (InTheWizard(automationId) ?? throw new InvalidOperationException(automationId + " was not found")).IsEnabled;

        NewCourseWizardUiTests.OpenWizard(app);
        NewCourseWizardUiTests.PutCodeIn(app, "MPM2D");
        DrivenApp.Until(() => IsLive("PrimaryButton") && IsLive("newCourseAddExample"), "the wizard's buttons never became live");
        Assert.Null(InTheWizard("newCourseWaits"));
        app.BringToFront();
        DrivenApp.FocusOn(InTheWizard("PrimaryButton")!, "Create Course");

        HoldTheNextCopy(app.WorkspacePath);
        app.BringToFront(second);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_R);

        DrivenApp.Until(() => !IsLive("PrimaryButton") && !IsLive("newCourseAddExample")
                              && InTheWizard("newCourseWaits")?.Name == ToolchainReadiness.GettingReadyMessage,
                        "New Course did not grey with the line that says why");
        Assert.Null(InTheWizard("newCourseValidation"));
        app.BringToFront();
        DrivenApp.Until(() => InTheWizard("newCourseCodeBox")?.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit))
                                  is { } box && box.Properties.HasKeyboardFocus.Value,
                        "the keyboard is not in Course code after Create Course greyed");

        LetTheCopyGoOn();
        DrivenApp.Until(() => IsLive("PrimaryButton") && IsLive("newCourseAddExample") && InTheWizard("newCourseWaits") is null,
                        "New Course did not come back once the folder was ready");
        MenuBar.CloseDialog(app);
    }
}
