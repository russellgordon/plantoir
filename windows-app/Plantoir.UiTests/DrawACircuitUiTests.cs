using System.Text.Json.Nodes;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using Xunit.Abstractions;

namespace Plantoir.UiTests;

/// <summary>
/// Section ▸ Draw a Circuit through the real window (#487, ruling 305.2):
/// grey until the preview shows, then the simulator in the Website tab; its
/// own Save As… reaches a dialog that starts in the course's Media; and
/// nothing of it is in the built site. Written on the Mac 2026-12-28:
/// UNPROVEN until its first run in a VM.
/// </summary>
[Collection("drives the real app")]
public class DrawACircuitUiTests
{
    private const string Code = "TEJ3M";
    private const string Item = "sectionDrawACircuit";
    private static readonly TimeSpan LongEnoughToBuild = TimeSpan.FromMinutes(15);
    private readonly ITestOutputHelper _output;

    public DrawACircuitUiTests(ITestOutputHelper output) => _output = output;

    private static JsonNode Page => EndToEnd.Contract()["circuitFences"]!["drawingPage"]!;

    /// <summary>What the pane last loaded, as Open in Browser's status says it.</summary>
    private static string Loaded(DrivenApp app) =>
        app.Find("openInBrowserButton", "Open in Browser").Properties.ItemStatus.ValueOrDefault ?? "";

    private static int LinesOf(DrivenApp app, string line) =>
        MenuBar.Trail(app).Split('\n').Count(one => one.Contains(line, StringComparison.Ordinal));

    [UiFact]
    public void ACircuitIsDrawnInThePreviewAndSavedInMedia()
    {
        string marker = EndToEnd.Marker("Circuit");
        string address = Page["address"]!.ToString();
        string line = $"{Code}/1 · opened the page for drawing a circuit";
        string course = "";
        using var app = new DrivenApp(courses =>
        {
            course = EndToEnd.WriteCourse(courses, Code, "Circuits Course", new[] { "Concepts" },
                frontPage: $"---\ntitle: {Code}\n---\n# Front\n\n{marker}\n");
        });
        app.SelectSection(Code, 1);

        // Grey before the preview shows.
        var before = MenuBar.Open(app, "Section", Item);
        Assert.Equal(EndToEnd.Contract()["subjectMenus"]!["layout"]!["drawACircuit"]!["title"]!.ToString(), before[Item].Name);
        Assert.False(before[Item].IsEnabled, "Draw a Circuit is live with no preview showing");
        MenuBar.Close();

        app.WillServe(Code, 1);
        app.Find("previewButton", "the Preview button").AsButton().Invoke();
        Assert.True(app.WaitAnsweringDialogs(() => EndToEnd.ServedFrontPage(marker) is not null && Loaded(app).StartsWith("loaded", StringComparison.Ordinal),
                                             LongEnoughToBuild), "the preview never served its front page" + app.AnsweredSoFar);

        // The simulator, from the preview's own address.
        EndToEnd.PressMenuBarItem(app, "Section", Item);
        Assert.True(Retry.WhileFalse(() => Loaded(app).StartsWith("loaded 200", StringComparison.Ordinal) && Loaded(app).Contains(address, StringComparison.Ordinal),
                                     DrivenApp.LongEnough).Result, $"the drawing page never opened; the pane says \"{Loaded(app)}\"");
        Assert.Equal(1, LinesOf(app, line));
        Assert.Null(PreviewStartPageUiTests.Remembered(app, Code));

        // Chosen again, the page there is left alone.
        EndToEnd.PressMenuBarItem(app, "Section", Item);
        Assert.True(Retry.WhileFalse(() => app.Find("previewBackButton", "Back").IsEnabled, DrivenApp.LongEnough).Result, "Back is grey on the drawing page");
        Assert.Equal(1, LinesOf(app, line));

        // The simulator's own Save As…, by its own Ctrl+S.
        var sheet = Retry.WhileNull(() => app.Window.FindFirstDescendant(cf => cf.ByControlType(ControlType.Document)), DrivenApp.LongEnough).Result
                    ?? throw new Xunit.Sdk.XunitException("the drawing page is not in the window");
        app.BringToFront();
        app.ClickMiddleOf(sheet);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_S);
        var save = Retry.WhileNull(() => sheet.FindFirstDescendant(cf => cf.ByControlType(ControlType.Button).And(cf.ByName("OK"))), DrivenApp.LongEnough).Result
                   ?? throw new Xunit.Sdk.XunitException("the simulator never asked for a file name");
        save.AsButton().Invoke();

        // Windows' own dialog, which starts in Media: a name alone lands there.
        var dialog = EndToEnd.OpenFolderPicker(app);
        var name = Retry.WhileNull(() => dialog.FindFirstDescendant(cf => cf.ByAutomationId("1001").And(cf.ByControlType(ControlType.Edit))), DrivenApp.LongEnough).Result
                   ?? throw new Xunit.Sdk.XunitException("the save dialog has no box for the name");
        name.Patterns.Value.Pattern.SetValue("RC charging.txt");
        var button = dialog.FindFirstDescendant(cf => cf.ByAutomationId("1").And(cf.ByControlType(ControlType.Button)))
                     ?? throw new Xunit.Sdk.XunitException("the save dialog has no Save button");
        button.AsButton().Invoke();
        string saved = Path.Combine(course, "Media", "RC charging.txt");
        Assert.True(Retry.WhileFalse(() => File.Exists(saved) && new FileInfo(saved).Length > 0, DrivenApp.LongEnough).Result,
                    "the circuit was not saved in the course's Media");
        string text = File.ReadAllText(saved);
        _output.WriteLine(text);
        Assert.StartsWith("<cir", text);   // the simulator's own form of a circuit

        // Nothing of the drawing page is in what a deploy sends.
        string built = Path.Combine(app.RealBuildsRoot, Code, "section1", "public");
        Assert.NotEmpty(EndToEnd.FilesContaining(built, marker));
        Assert.False(Directory.Exists(Path.Combine(built, "plantoir")), "the built site holds the drawing page");
        Assert.False(Directory.Exists(Path.Combine(built, "static", "circuitjs")), "a site with no circuit on a page carries the simulator");
    }
}
