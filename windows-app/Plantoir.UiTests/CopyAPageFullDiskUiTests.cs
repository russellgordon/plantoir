using System.Text;
using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using System.Runtime.InteropServices;

namespace Plantoir.UiTests;

/// <summary>
/// Copy a Page on a full disk (ruling 222.1) in the real window: the disk is
/// really filled, with one file of the test's own. Windows removes it when it is
/// closed, so the room comes back even when the test is killed. For a virtual
/// machine only: whatever else runs finds the disk full too.
/// </summary>
[Collection("drives the real app")]
public sealed class CopyAPageFullDiskUiTests
{
    private const int Large = 64 * 1024 * 1024;
    private const string Destination = "CPD1";

    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();

    private static bool Becomes(Func<bool> condition) => Retry.WhileFalse(condition, TimeSpan.FromSeconds(120)).Result;

    private static bool HasNoTick(DrivenApp app, string page) =>
        app.FindOrNull("copyPageRow:" + page, TimeSpan.FromSeconds(5)) is { } row && row.AsCheckBox().ToggleState == ToggleState.Off;

    /// <summary>
    /// Eleven pages less one, seventy left out on the checklist, at the
    /// smallest window: the ticks are kept, the table shows four rows, the
    /// sentence and both buttons are in sight; with room made, Copy copies.
    /// </summary>
    [UiFact]
    public void TheDialogStaysWithItsTicksAndCopyTriesAgain()
    {
        using var app = new DrivenApp(courses =>
        {
            CopyAPageDialogUiTests.WriteCourses(courses);
            // More than the room left below, so the backup is saved and the picture cannot be.
            string source = Path.Combine(courses, CopyAPageDialogUiTests.Source);
            var bytes = new byte[Large];
            new Random(1068).NextBytes(bytes);
            Directory.CreateDirectory(Path.Combine(source, "Media"));
            File.WriteAllBytes(Path.Combine(source, "Media", "Plan.png"), bytes);
            File.AppendAllText(Path.Combine(source, "Concepts", "Big.md"), "![[Plan.png]]\n", new UTF8Encoding(false));
        });
        string copied = Path.Combine(app.WorkspacePath, "courses", Destination, "Concepts", "Big.md");
        app.Window.Patterns.Transform.Pattern.Resize(1100, 100);
        // As this process is told, never the window's own: it is not DPI-aware, so the
        // boxes below come to it at 96 on a display at 150% too, and are not divided again.
        double scale = GetDpiForSystem() / 96.0;
        FullDisk? disk = null;
        try
        {
            app.PressRowMenuItem("sidebar-" + CopyAPageDialogUiTests.Source, "Copy a Page from This Course…");
            app.ClickOnceShown("copyPagePicker", "the page picker");
            CopyAPageEscapeUiTests.PickerHasTheKeyboard(app);
            Keyboard.Type("Big");
            Assert.True(Becomes(() => CopyAPageEscapeUiTests.ListIsDrawn(app)), "typing in the page picker drew no list");
            Keyboard.Type(VirtualKeyShort.DOWN);
            Keyboard.Type(VirtualKeyShort.RETURN);
            Assert.True(Becomes(() => app.Find(CopyAPageDialogIds.Primary, "Copy").IsEnabled), "Copy is offered once a page is chosen");
            app.Find(CopyAPageDialogIds.Primary, "Copy").AsButton().Invoke();
            app.Find("copyPageRow:Linked 1", "the checklist").AsCheckBox().Toggle();
            Assert.True(Becomes(() => HasNoTick(app, "Linked 1")), "the row kept its tick");

            disk = new FullDisk(Path.GetDirectoryName(app.WorkspacePath)!, Large / 2);
            app.Find(CopyAPageDialogIds.Primary, "Copy").AsButton().Invoke();
            if (!Becomes(() => app.FindOrNull("copyPageProblem", TimeSpan.Zero) is not null))
                throw new Xunit.Sdk.XunitException($"the sentence of a full disk never came: the page was {(File.Exists(copied) ? "" : "not ")}copied, "
                    + $"the last button reads \"{app.FindOrNull(CopyAPageDialogIds.Close, TimeSpan.Zero)?.Name ?? "nothing"}\".{MenuBar.TrailNewestFirst(app)}{MenuBar.LogNewestFirst(app)}");
            Assert.False(File.Exists(copied), "a page was copied");

            string ends = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "shared-rules.json")))!
                ["copyingAPageBetweenCourses"]!["whenTheDiskIsFull"]!["sentences"]!["windows"]!.ToString().Split("{page}")[1];
            AutomationElement sentence = app.Find("copyPageProblem", "the sentence");
            Assert.EndsWith(ends, sentence.Name);
            // The copy failed, so the red circle is before the sentence (ruling 282.2).
            Assert.True(Becomes(() => LineMark.Before(app, app.Find("copyPageProblem", "the sentence")) is not null), "no red circle before the sentence");
            Assert.True(HasNoTick(app, "Linked 1"), "the ticks were lost");
            AutomationElement copy = app.Find(CopyAPageDialogIds.Primary, "Copy");
            AutomationElement cancel = app.Find(CopyAPageDialogIds.Close, "Cancel");
            Assert.True(Becomes(() => copy.IsEnabled && cancel.IsEnabled), "the buttons stayed greyed");
            Assert.Equal("Copy", copy.Name);
            Assert.Equal("Cancel", cancel.Name);

            var window = app.Window.BoundingRectangle;
            Assert.True(sentence.BoundingRectangle.Bottom <= copy.BoundingRectangle.Top, "the sentence is cut off or under the buttons");
            Assert.True(copy.BoundingRectangle.Bottom <= window.Bottom, "Copy is outside the window");
            double table = app.Find("copyPageStoppedTable", "the table").BoundingRectangle.Height / scale;
            Assert.True(table is >= 90 and <= 132, $"the table is {table:0} epx tall, not four rows");
            double checklist = app.Find(CopyAPageDialogIds.Scroll, "the checklist").BoundingRectangle.Height / scale;
            Assert.True(checklist is >= 46 and <= 202, $"the checklist is {checklist:0} epx tall");

            disk.Dispose();
            copy.AsButton().Invoke();
            Assert.True(Becomes(() => File.Exists(copied)), "Copy did not copy once there was room");
            Assert.True(Becomes(() => app.FindOrNull(CopyAPageDialogIds.Close, TimeSpan.Zero) is { } close && close.Name == "Done"), "the dialog never said what the copy did");
            Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(copied)!, "Linked 1.md")), "an unticked page was copied");
            app.Find(CopyAPageDialogIds.Close, "Done").AsButton().Invoke();
        }
        finally { disk?.Dispose(); }
    }
}
