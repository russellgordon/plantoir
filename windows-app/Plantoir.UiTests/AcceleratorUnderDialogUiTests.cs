using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// #191 through the real window, and the MEASUREMENT #191 asks for.
/// </summary>
/// <remarks>
/// <para><b>The control first (bundle 11, W2).</b> With NO dialog up, each of
/// the four window-level accelerators (Ctrl+Shift+R, F2, Ctrl+N, Ctrl+O) is
/// pressed and what it opens is closed again (the rename dialog, the second
/// window, the folder picker). <c>DialogGate.Holds</c> records every ARRIVAL in
/// a redirected run (<c>accelerators-arrived.txt</c>: "&lt;key&gt; passed" or
/// "held"), and each key must be recorded as "passed" — so keystrokes from
/// this test demonstrably reach the window's handlers. Without that, a key
/// missing from the held list could mean only that the keystroke went
/// somewhere else.</para>
///
/// <para><b>Then the measurement.</b> With a confirmation up, the same four
/// keys again; a key recorded "held" is one WinUI DID deliver under the dialog
/// (the guard stopped it), and one not recorded never reached its handler.
/// Either answer passes — reported in the test output and in
/// <c>%TEMP%\plantoir-191-measurement.txt</c>. What it ASSERTS whatever the
/// measurement: no rename dialog, no second window, the confirmation still the
/// one dialog on screen. First run on an unlocked desktop: bundle 11, run 1.</para>
/// </remarks>
[Collection("drives the real app")]
public class AcceleratorUnderDialogUiTests
{
    /// <summary><c>Plantoir.Services.DialogGate.ArrivedFileName</c>; this project
    /// references Plantoir.Core only, so the name is repeated.</summary>
    private const string ArrivedRecord = "accelerators-arrived.txt";

    private static readonly string[] Pressed = { "Ctrl+Shift+R", "F2", "Ctrl+N", "Ctrl+O" };

    private readonly ITestOutputHelper _output;

    public AcceleratorUnderDialogUiTests(ITestOutputHelper output) => _output = output;

    private static void Press(string key)
    {
        switch (key)
        {
            case "F2": Keyboard.Type(VirtualKeyShort.F2); break;
            case "Ctrl+Shift+R": Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.SHIFT, VirtualKeyShort.KEY_R); break;
            case "Ctrl+N": Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_N); break;
            case "Ctrl+O": Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_O); break;
        }
    }

    internal static List<string> Arrivals(DrivenApp app)
    {
        string record = Path.Combine(app.StateDirectory, ArrivedRecord);
        if (!File.Exists(record)) return new List<string>();
        // Plantoir may be adding a line at this moment: read so that neither shuts the other out.
        using var open = new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(open);
        return reader.ReadToEnd().Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0).ToList();
    }

    [UiFact]
    public void TheFourAcceleratorsUnderAConfirmationDoNothing_AndSayWhetherTheyArrived()
    {
        using var app = new DrivenApp(CourseFixtures.WriteBoth);
        var desktop = app.Window.Automation.GetDesktop();

        app.ClickMiddleOf(app.Find("sidebar-ICS3U", "the ICS3U row"));       // F2 renames the SELECTED course

        // ---- The positive control: no dialog up, each key arrives, and what it opens is shut.
        foreach (string key in Pressed)
        {
            app.Window.Focus();
            int before = Arrivals(app).Count;
            Press(key);
            Assert.True(Retry.WhileFalse(() => Arrivals(app).Skip(before).Contains($"{key} passed"),
                                         TimeSpan.FromSeconds(8), TimeSpan.FromMilliseconds(200)).Result,
                        $"{key}, pressed with no dialog up, never reached its handler — so its absence under a dialog would prove nothing. Recorded: {string.Join(", ", Arrivals(app))}");
            CloseWhatTheKeyOpened(app, key);
        }

        // ---- The measurement, under a confirmation.
        app.RightClickMiddleOf(app.Find("sidebar-ICS3U", "the ICS3U row"));
        var backUp = Retry.WhileNull(
            () => desktop.FindFirstDescendant(cf => cf.ByName("Back Up Now").And(cf.ByControlType(ControlType.MenuItem))),
            TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(200)).Result;
        Assert.NotNull(backUp);
        DrivenApp.PressMenuItem(backUp!);     // its "saved" note is a ContentDialog

        var ok = Retry.WhileNull(
            () => desktop.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName("OK"))),
            TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(300)).Result;
        Assert.NotNull(ok);

        int heldFrom = Arrivals(app).Count;
        // Ctrl+O LAST: if the guard ever failed it would open the native
        // folder picker, which would sit on top of everything after it.
        foreach (string key in new[] { "F2", "Ctrl+Shift+R", "Ctrl+N", "Ctrl+O" })
        {
            Press(key);
            Thread.Sleep(key == "Ctrl+O" ? 1500 : 800);
        }

        var under = Arrivals(app).Skip(heldFrom).ToList();
        string measured = string.Join(Environment.NewLine, Pressed.Select(key =>
            $"{key}: {(under.Contains($"{key} held") ? "DELIVERED under the dialog (the guard held it)" : "not delivered (the dialog kept it)")}"))
            + Environment.NewLine + "control (no dialog): all four arrived at their handlers";
        _output.WriteLine("#191 measurement, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ":\n" + measured);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "plantoir-191-measurement.txt"), measured + Environment.NewLine);

        // ---- The behaviour, whatever the measurement.
        Assert.DoesNotContain(under, line => line.EndsWith(" passed", StringComparison.Ordinal));   // nothing ACTED under the dialog
        Assert.Null(desktop.FindFirstDescendant(cf => cf.ByName("Rename ICS3U")));   // the rename dialog's title
        // No second window and no picker, asked by what they ARE: the pointer rests on the
        // course's row, and a tooltip is a top-level element of the process too (#770).
        Assert.Single(OwnWindows(app));
        Assert.True(EndToEnd.FolderPickerIsGone(app), "the folder picker opened under the confirmation");
        Assert.NotNull(desktop.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName("OK"))));
        ok!.AsButton().Invoke();
    }

    /// <summary>A top-level element as a failure message names it: class, name, handle, control type.</summary>
    private static string Describe(AutomationElement element)
    {
        string Read(Func<string> read) { try { return read(); } catch { return "?"; } }
        return $"[{Read(() => element.Properties.ClassName.ValueOrDefault ?? "")} \"{Read(() => element.Properties.Name.ValueOrDefault ?? "")}\" " +
               $"0x{Read(() => element.Properties.NativeWindowHandle.ValueOrDefault.ToInt64().ToString("X"))} " +
               $"{Read(() => element.Properties.ControlType.ValueOrDefault.ToString())}]";
    }

    /// <summary>
    /// Plantoir's own windows, by handle: the top-level elements of the main window's class, so
    /// that a tooltip or a menu's popup is never taken for one. Asked again when the tree does
    /// not answer; no answer is never "none".
    /// </summary>
    internal static List<IntPtr> OwnWindows(DrivenApp app)
    {
        var found = Retry.WhileNull(() => DrivenApp.Once("Plantoir's windows", () =>
        {
            if (app.HasExited) return new List<IntPtr>();   // it has none, and the caller says that it ended
            string mainClass = app.Window.Properties.ClassName.Value;
            return app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId).And(cf.ByClassName(mainClass)))
                .Select(top => top.Properties.NativeWindowHandle.Value).ToList();
        }), TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(250)).Result;
        return found ?? throw new Xunit.Sdk.XunitException("UI Automation never said which windows Plantoir has");
    }

    /// <summary>The window Ctrl+N opened, once its sidebar is there, or null.</summary>
    internal static AutomationElement? SecondWindowShowingItsCourses(DrivenApp app)
    {
        IntPtr first = app.Window.Properties.NativeWindowHandle.Value;
        try
        {
            foreach (var top in app.Desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)))
            {
                if (top.Properties.NativeWindowHandle.ValueOrDefault != first
                    && top.FindFirstDescendant(cf => cf.ByAutomationId("sidebar-ICS3U")) is not null)
                    return top;
            }
        }
        catch (System.Runtime.InteropServices.COMException) { }   // a window still being made: looked at again
        return null;
    }

    /// <summary>Shut whatever the key opened in the control, and wait until it has gone.</summary>
    private static void CloseWhatTheKeyOpened(DrivenApp app, string key)
    {
        var desktop = app.Desktop;
        switch (key)
        {
            case "F2":
                var rename = Retry.WhileNull(() => app.OpenDialog(), TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200)).Result
                             ?? throw new Xunit.Sdk.XunitException("F2 arrived but no rename dialog opened");
                rename.FindFirstDescendant(cf => cf.ByAutomationId("CloseButton"))!.AsButton().Invoke();
                Assert.True(Retry.WhileFalse(() => app.OpenDialog() is null, TimeSpan.FromSeconds(10)).Result, "the rename dialog would not close");
                break;
            case "Ctrl+N":
                // The window is there for UI Automation before its contents are.
                // A Close asked in between is the likeliest reason this window
                // stayed open (#770 item 1), so it is closed only once it shows
                // its courses, as RenameFolderWindowCloseUiTests does.
                var second = Retry.WhileNull(() => SecondWindowShowingItsCourses(app),
                                             TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(250)).Result
                             ?? throw new Xunit.Sdk.XunitException("Ctrl+N arrived but no second window came to show its courses. Now: " +
                                 string.Join("; ", desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)).Select(Describe)));
                string chosen = Describe(second);
                IntPtr closed = second.Properties.NativeWindowHandle.Value;
                second.AsWindow().Close();
                // Waited for by its own handle, never by a count, which a tooltip changes (#770).
                bool gone = Retry.WhileFalse(() => app.HasExited || !OwnWindows(app).Contains(closed),
                                             TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(250)).Result;
                // First: a Plantoir that has ended has no windows either, and that is not a close.
                Assert.False(app.HasExited, $"Plantoir ended as its second window was closed: {chosen}");
                if (!gone)
                    // What was there. On 2026-10-23 this showed the right window
                    // chosen and still open, so it was not a tooltip or a popup (#638).
                    throw new Xunit.Sdk.XunitException(
                        $"the second window would not close: {chosen}; the main window is 0x{app.Window.Properties.NativeWindowHandle.ValueOrDefault.ToInt64():X}. " +
                        "Now: " + string.Join("; ", desktop.FindAllChildren(cf => cf.ByProcessId(app.ProcessId)).Select(Describe)));
                break;
            case "Ctrl+O":
                var picker = EndToEnd.OpenFolderPicker(app);
                picker.FindFirstDescendant(cf => cf.ByAutomationId("2").And(cf.ByControlType(ControlType.Button)))!.AsButton().Invoke();
                Assert.True(Retry.WhileFalse(() => EndToEnd.FolderPickerIsGone(app), TimeSpan.FromSeconds(10)).Result, "the folder picker would not close");
                break;
        }
        // The main window's element is not available either once Plantoir has ended: said for what it is.
        Assert.False(app.HasExited, $"Plantoir ended as what {key} opened was closed");
        app.Window.Focus();
        Thread.Sleep(500);
    }
}
