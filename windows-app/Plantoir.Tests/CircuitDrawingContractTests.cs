using System.Text.Json.Nodes;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Tests;

/// <summary>
/// Section ▸ Draw a Circuit and saving what is drawn (#487):
/// <c>shared-rules.json</c> → <c>circuitFences.drawingPage</c> and
/// <c>subjectMenus.layout.drawACircuit</c>. When the item is live is
/// <c>SubjectMenusContractTests</c>'; the pane's half is read from its source,
/// and pressed in <c>DrawACircuitUiTests</c>.
/// </summary>
public sealed class CircuitDrawingContractTests : IDisposable
{
    private static readonly Uri Root = new("http://127.0.0.1:8091/");
    private readonly string _folder = Directory.CreateTempSubdirectory("plantoir-circuit").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static JsonNode Rules => ContractLoader.LoadJson("shared-rules.json");
    private static JsonNode Page => Rules["circuitFences"]!["drawingPage"]!;

    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine([ContractLoader.RepositoryRoot, "windows-app", "Plantoir", .. parts])).Replace("\r\n", "\n");

    [Fact]
    public void TheWordsAreTheContracts()
    {
        Assert.Equal(Rules["subjectMenus"]!["layout"]!["drawACircuit"]!["title"]!.ToString(), CircuitDrawing.MenuItem);
        Assert.Equal(Page["notSaved"]!["title"]!.ToString(), CircuitDrawing.NotSavedTitle);
        Assert.Equal(Page["notSaved"]!["message"]!.ToString(), CircuitDrawing.NotSavedMessage);
        string line = $"{{course}}/{{section}} · {CircuitDrawing.TrailWords}";
        Assert.Contains(Rules["activityTrail"]!["mustRecord"]!.AsArray(), row => row!["line"]?.ToString() == line);
        Assert.Equal(CircuitDrawing.TrailWords, ActivityTrail.KeyFor(ActivityTrail.Event.OpenedThePageForDrawingACircuit));
    }

    [Fact]
    public void ThePageIsTheContractsAddressOnThePreviewsOwn()
    {
        Assert.Equal(Page["address"]!.ToString(), CircuitDrawing.Address);
        Assert.Equal("http://127.0.0.1:8091" + Page["address"], CircuitDrawing.PageOn(Root).AbsoluteUri);
        Assert.Equal("http://127.0.0.1:8091" + Page["address"], CircuitDrawing.PageOn(new Uri("http://127.0.0.1:8091/Unit-1/")).AbsoluteUri);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8091/plantoir/draw-a-circuit/", true)]
    [InlineData("http://localhost:8091/plantoir/draw-a-circuit/?startCircuit=blank.txt&whiteBackground=true", true)]
    [InlineData("http://127.0.0.1:8091/plantoir/draw-a-circuit", true)]
    [InlineData("http://127.0.0.1:8091/plantoir/draw-a-circuits/", false)]
    [InlineData("http://127.0.0.1:8101/plantoir/draw-a-circuit/", false)]
    [InlineData("https://example.com/plantoir/draw-a-circuit/", false)]
    [InlineData("http://127.0.0.1:8091/", false)]
    [InlineData("about:blank", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TheDrawingPageIsKnown(string? shown, bool isIt) =>
        Assert.Equal(isIt, CircuitDrawing.IsTheDrawingPage(shown, Root));

    /// <summary>Never the page last viewed (#504), nor the page Open in Obsidian or the assistant is given.</summary>
    [Fact]
    public void TheDrawingPageIsNeverRemembered()
    {
        Assert.Null(PreviewStartPage.Remember("http://127.0.0.1:8091/plantoir/draw-a-circuit/?startCircuit=blank.txt", Root, appLoadUnderWay: false));
        Assert.Null(PreviewStartPage.Remember("http://127.0.0.1:8091/plantoir/draw-a-circuit", Root, appLoadUnderWay: false));
        Assert.Equal("Unit-2/Capacitors", PreviewStartPage.Remember("http://127.0.0.1:8091/Unit-2/Capacitors", Root, appLoadUnderWay: false));
    }

    [Theory]
    [InlineData("blob:http://127.0.0.1:8091/3f0c", true)]
    [InlineData("blob:http://localhost:8091/3f0c", true)]
    [InlineData("blob:http://127.0.0.1:8101/3f0c", false)]
    [InlineData("blob:https://example.com/3f0c", false)]
    [InlineData("blob:null/3f0c", false)]
    [InlineData("data:image/png;base64,AAAA", true)]
    [InlineData("http://127.0.0.1:8091/Media/Handout.pdf", false)]
    [InlineData("https://example.com/Handout.pdf", false)]
    [InlineData(null, false)]
    public void OnlyAFileMadeInThePageAsksWhereToSave(string? address, bool asks) =>
        Assert.Equal(asks, CircuitDrawing.WasMadeInThePage(address, Root));

    [Fact]
    public void SavingStartsInMediaThenTheCourseThenNowhere()
    {
        string course = Directory.CreateDirectory(Path.Combine(_folder, "TEJ3M")).FullName;
        Assert.Equal(course, CircuitDrawing.StartsIn(course));
        string media = Directory.CreateDirectory(Path.Combine(course, "Media")).FullName;
        Assert.Equal(media, CircuitDrawing.StartsIn(course));
        Assert.Null(CircuitDrawing.StartsIn(Path.Combine(_folder, "Gone")));
    }

    /// <summary>
    /// The pane's half, read from its source: the menu reaches it, the browser
    /// is listened to each time one is made, a drawing under way is left
    /// alone, the download is held before the first wait and always let go.
    /// </summary>
    [Fact]
    public void ThePaneDoesWhatTheRulesSay()
    {
        Assert.Contains("case Item.DrawACircuit: detail?.PressDrawACircuit(); return;", Source("MainWindow.Menus.cs"));
        Assert.Contains("HandPagesToTheBrowser();\n            AskWhereToSaveACircuit();", Source("Views", "SectionDetailView.xaml.cs"));

        string pane = Source("Views", "SectionDetailView.Circuits.cs");
        int same = pane.IndexOf("if (CircuitDrawing.IsTheDrawingPage(Preview.CoreWebView2?.Source, root)) return;", StringComparison.Ordinal);
        int opens = pane.IndexOf("NavigateAsAppAsync(CircuitDrawing.PageOn(root))", StringComparison.Ordinal);
        Assert.True(same >= 0 && opens > same, "a circuit half drawn is not left alone");

        Assert.Contains("if (!CircuitDrawing.WasMadeInThePage(args.DownloadOperation.Uri, root)) return;", pane);
        int held = pane.IndexOf("var held = args.GetDeferral();", StringComparison.Ordinal);
        int asked = pane.IndexOf("await SaveDialog.AskAsync(", StringComparison.Ordinal);
        Assert.True(held >= 0 && asked > held, "the download is not held before the teacher is asked");
        Assert.Contains("finally { held.Complete(); }", pane);
        Assert.Contains("CircuitDrawing.StartsIn(_course.DirectoryPath)", pane);
    }
}
