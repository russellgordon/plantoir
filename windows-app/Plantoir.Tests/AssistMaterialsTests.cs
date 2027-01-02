using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Mcp;
using Xunit;

namespace Plantoir.Tests;

/// <summary>
/// <c>typeset_pdf</c> and <c>picture_of_pdf_page</c> (#1254): the twin of the
/// mac's <c>AssistMaterialsTests</c>. <c>assist-cases.json</c> →
/// <c>outsideAssistantTools.materials</c>. What <c>typeset.py</c> does is
/// <c>scripts\test_typeset.py</c>'s.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class AssistMaterialsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("plantoir-materials-tests-").FullName;
    private readonly RecordingProgram _program = new();

    // ---- Computed properties ---------------------------------------------

    private string WorkingFolder => Path.Combine(_root, "Working Folder");
    private string Materials => Path.Combine(_root, "Materials");
    private string Pictures => Path.Combine(_root, "pictures");

    private static JsonNode Rule => ContractLoader.LoadJson("assist-cases.json")["outsideAssistantTools"]!["materials"]!;

    private static string Says(string key) => Rule["says"]![key]!.ToString();

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // ---- Initializer -----------------------------------------------------

    public AssistMaterialsTests()
    {
        Directory.CreateDirectory(Path.Combine(WorkingFolder, "courses", "ICS3U"));
        Directory.CreateDirectory(Materials);
        File.WriteAllText(Path.Combine(WorkingFolder, Workspace.MarkerLauncher), "# marker");
        File.WriteAllText(Path.Combine(WorkingFolder, "courses", "ICS3U", "course_config.json"), "{}");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // ---- Functions -------------------------------------------------------

    private PlantoirTools Tools() =>
        new(new AssistWorkspace(WorkingFolder, new FakeLauncher()) { Surface = AssistSurface.Outside })
        {
            Materials = new AssistMaterialsMaker(_program, Pictures),
        };

    private static string Said(CallToolResult result) => result.Content.OfType<TextContentBlock>().Single().Text;

    private async Task<string> Pdf(string folder, string file) => Said(await Tools().TypesetPdf(folder, file, default));

    private async Task<string> Picture(string folder, string file, int page) =>
        Said(await Tools().PictureOfPdfPage(folder, file, page, default));

    // ---- What the program is asked ---------------------------------------

    [Fact]
    public async Task EachToolAsksTheProgram()
    {
        await Pdf(Materials, "Set 1.tex");
        await Picture("~/Materials", "Set 1.pdf", 2);
        await Picture("~", "Set 1.pdf", 1);
        Assert.Equal(new[]
        {
            new[] { "pdf", Materials, "Set 1.tex" },
            new[] { "picture", Path.Combine(Home, "Materials"), "Set 1.pdf", "2" },
            new[] { "picture", Home, "Set 1.pdf", "1" },
        }, _program.Asked);
    }

    /// <summary>#1257 records the folder for materials as a name when it is in the working folder.</summary>
    [Fact]
    public async Task AFolderGivenAsANameIsTheOneInTheWorkingFolder()
    {
        string inside = Path.Combine(WorkingFolder, "ICS3U Materials");
        Directory.CreateDirectory(Path.Combine(inside, "Unit 1"));
        await Pdf("ICS3U Materials", "Set 1.tex");
        await Picture("ICS3U Materials/Unit 1", "Set 1.pdf", 1);
        Assert.Equal(new[] { "pdf", inside, "Set 1.tex" }, _program.Asked[0]);
        Assert.Equal(new[] { "picture", Path.Combine(inside, "Unit 1"), "Set 1.pdf", "1" }, _program.Asked[1]);
    }

    /// <summary>A page that is no whole number is page 0, which the program answers with the pages there are.</summary>
    [Theory]
    [InlineData("2", 2)]
    [InlineData("\"2\"", 2)]
    [InlineData("null", 0)]
    [InlineData("\"two\"", 0)]
    [InlineData("1.5", 0)]
    [InlineData(null, 0)]
    public void ThePageAskedForIsAWholeNumber(string? sent, int reads)
    {
        var arguments = new Dictionary<string, JsonElement>
        {
            ["folder"] = JsonSerializer.SerializeToElement("M"),
            ["file"] = JsonSerializer.SerializeToElement("A.pdf"),
        };
        if (sent is not null) arguments["page"] = JsonSerializer.Deserialize<JsonElement>(sent);
        var workspace = new AssistWorkspace(WorkingFolder, new FakeLauncher());
        var front = MissingArguments.InFrontOfTheTool("picture_of_pdf_page", arguments, workspace);
        Assert.Null(front.Refusal);
        Assert.Equal(reads, front.Arguments!["page"].GetInt32());
        Assert.Equal("M", front.Arguments["folder"].GetString());
    }

    // ---- Where a PDF may be made -----------------------------------------

    /// <summary>
    /// It names no course, so no gate on a course holds it back; the place it
    /// would write in is what it is refused for.
    /// </summary>
    [Fact]
    public async Task APDFIsNeverMadeInsideACourse()
    {
        string courses = Path.Combine(WorkingFolder, "courses");
        (string Folder, string File)[] places =
        [
            (Path.Combine(courses, "ICS3U", "Media"), "Set 1.tex"),
            (courses, "Set 1.tex"),
            (WorkingFolder, "courses/ICS3U/Set 1.tex"),
            ("courses/ICS3U", "Set 1.tex"),
            ("Courses\\ics3u", "Set 1.tex"),
            (".", "courses/ICS3U/Set 1.tex"),
            ("ICS3U Materials", "../courses/ICS3U/Set 1.tex"),
            (Path.Combine(WorkingFolder, "ICS3U Materials") + "/../courses/ICS3U", "Set 1.tex"),
        ];
        foreach (var (folder, file) in places)
            Assert.Equal(Says("insideACourse").Replace("{folder}", folder), await Pdf(folder, file));
        Assert.Empty(_program.Asked);

        // A picture changes nothing in the folder, so a handout that is in a
        // course can still be looked at.
        await Picture(Path.Combine(courses, "ICS3U"), "Set 1.pdf", 1);
        Assert.Single(_program.Asked);
    }

    /// <summary>Another working folder's course, kept for reference or not, is a course too.</summary>
    [Fact]
    public async Task APDFIsNeverMadeInsideACourseOfAnotherWorkingFolder()
    {
        string course = Path.Combine(_root, "Last Year", "courses", "ICS3U-2025");
        Directory.CreateDirectory(Path.Combine(course, "Media"));
        File.WriteAllText(Path.Combine(course, "course_config.json"), """{"kept_for_reference":true}""");
        string folder = Path.Combine(course, "Media");
        Assert.Equal(Says("insideACourse").Replace("{folder}", folder), await Pdf(folder, "Set 1.tex"));
        Assert.Empty(_program.Asked);
    }

    /// <summary>A .tex file may run programs, and they can read all of the folder.</summary>
    [Fact]
    public async Task TheWholeHomeFolderIsNotHandedOver()
    {
        foreach (string folder in new[] { "~", Home, Path.GetDirectoryName(Home)!, Path.GetPathRoot(Home)! })
            Assert.Equal(Says("folderHoldsTooMuch").Replace("{folder}", folder), await Pdf(folder, "Set 1.tex"));
        Assert.Empty(_program.Asked);
    }

    // ---- What was made is put in its place -------------------------------

    [Fact]
    public async Task ThePDFIsPutBesideItsFileWithTheLinesForTheAssistant()
    {
        string place = Path.Combine(Materials, "Set 1.pdf");
        File.WriteAllText(place, "the old one");
        _program.Makes = [0x25, 0x0A, 0x0D, 0x1A, 0x00];
        _program.Run = new AssistMaterialsRun(0, ["Made “A.pdf”.", "- A warning"]);
        Assert.Equal("Made “A.pdf”.\n- A warning", await Pdf(Materials, "Set 1.tex"));
        Assert.Equal(_program.Makes, File.ReadAllBytes(place));
        Assert.Equal(new[] { place }, Directory.GetFileSystemEntries(Materials));
        Assert.False(Directory.Exists(Path.GetDirectoryName(_program.MadeAt)), "the temporary folder is still there");
    }

    [Fact]
    public async Task APDFThatCannotBeSavedIsSaidAndTheOldOneStays()
    {
        string place = Path.Combine(Materials, "Set 1.pdf");
        File.WriteAllText(place, "the old one");
        using (File.Open(place, FileMode.Open, FileAccess.Read, FileShare.Read))   // open in another program
            Assert.Equal(Says("couldNotSave").Replace("{folder}", Materials), await Pdf(Materials, "Set 1.tex"));
        Assert.Equal("the old one", File.ReadAllText(place));
        Assert.Equal(new[] { place }, Directory.GetFileSystemEntries(Materials));
    }

    [Fact]
    public async Task AFailureIsSaidAsTheProgramSaidItAndNothingIsPut()
    {
        _program.Run = new AssistMaterialsRun(1, ["Tectonic stopped."]);
        Assert.Equal("Tectonic stopped.", await Pdf(Materials, "Set 1.tex"));
        Assert.Equal("Tectonic stopped.", await Picture(Materials, "Set 1.pdf", 1));
        Assert.Empty(Directory.GetFileSystemEntries(Materials));
        Assert.False(Directory.Exists(Pictures));
    }

    /// <summary>Success with nothing said is not believed.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ARunThatSaidNothingIsSaid(int exitCode)
    {
        _program.Run = new AssistMaterialsRun(exitCode, []);
        Assert.Equal(Says("couldNotFinish").Replace("{file}", "Set 1.tex"), await Pdf(Materials, "Set 1.tex"));
        Assert.Empty(Directory.GetFileSystemEntries(Materials));
    }

    [Fact]
    public async Task ABuilderThatDidNotStartIsSaid()
    {
        _program.Run = null;
        Assert.Equal(Says("builderNotReady"), await Pdf(Materials, "Set 1.tex"));
        Assert.Equal(Says("builderNotReady"), await Picture(Materials, "Set 1.pdf", 1));
    }

    [Fact]
    public async Task APictureIsKeptOutsideTheFolderAndSaysWhereItIs()
    {
        Directory.CreateDirectory(Pictures);
        string old = Path.Combine(Pictures, "Old - page 1.png");
        File.WriteAllText(old, "old");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-4));
        _program.Run = new AssistMaterialsRun(0, ["This is page 2 of 3 of “Unit 1/Set 1.pdf”."]);
        string place = Path.Combine(Pictures, "Set 1 - page 2.png");
        string expected = "This is page 2 of 3 of “Unit 1/Set 1.pdf”.\n" + Says("pictureAt").Replace("{picture}", place);
        Assert.Equal(expected, await Picture(Materials, "Unit 1/Set 1.pdf", 2));
        Assert.Equal(expected, await Picture(Materials, "Unit 1/Set 1.pdf", 2));   // made again in its place
        Assert.Equal(_program.Makes, File.ReadAllBytes(place));
        Assert.Equal(new[] { place }, Directory.GetFileSystemEntries(Pictures));
        Assert.Empty(Directory.GetFileSystemEntries(Materials));
    }

    [Fact]
    public async Task APictureThatCannotBeSavedIsSaid()
    {
        File.WriteAllText(Pictures, "a file where the folder would be");
        Assert.Equal(Says("couldNotSavePicture"), await Picture(Materials, "Set 1.pdf", 1));
    }

    // ---- The words -------------------------------------------------------

    [Fact]
    public void TheSentencesAreTheContracts()
    {
        Assert.Equal(Rule["saidAfter"]!.ToString(), AssistMaterials.SaidAfter);
        Assert.Equal(Says("builderNotReady"), AssistMaterials.BuilderNotReady);
        Assert.Equal(Says("insideACourse"), AssistMaterials.InsideACourse);
        Assert.Equal(Says("folderHoldsTooMuch"), AssistMaterials.FolderHoldsTooMuch);
        Assert.Equal(Says("couldNotSave"), AssistMaterials.CouldNotSave);
        Assert.Equal(Says("couldNotSavePicture"), AssistMaterials.CouldNotSavePicture);
        Assert.Equal(Says("couldNotFinish"), AssistMaterials.CouldNotFinish);
        Assert.Equal(Says("pictureAt"), AssistMaterials.PictureAt);
    }

    // ---- The program itself ----------------------------------------------

    [Fact]
    public async Task ACopyWithNoRuntimeStartsNothing()
    {
        Assert.Null(new AssistMaterialsProgram(null, _root).StartOf(["pdf"]));
        Assert.Null(new AssistMaterialsProgram(_root, _root).StartOf(["pdf"]));
        Assert.Null(await new AssistMaterialsProgram(null, _root).Run(["pdf"], Path.Combine(_root, "made"), default));
    }

    /// <summary>Plantoir's own Python, scripts, contracts and programs, and no window.</summary>
    [Fact]
    public void ItRunsOnPlantoirsOwnPython()
    {
        string runtime = Path.Combine(_root, "runtime");
        string python = Path.Combine(runtime, "python", "python.exe");
        string script = Path.Combine(_root, "Toolchain", "scripts", "typeset.py");
        Directory.CreateDirectory(Path.GetDirectoryName(python)!);
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        File.WriteAllText(python, "");
        File.WriteAllText(script, "");
        ProcessStartInfo start = new AssistMaterialsProgram(runtime, Path.Combine(_root, "Toolchain"))
            .StartOf(["picture", "C:\\M", "-A.pdf", "-1"])!;
        Assert.Equal(python, start.FileName);
        Assert.Equal(new[] { "-X", "utf8", "-B", script, "--", "picture", "C:\\M", "-A.pdf", "-1" }, start.ArgumentList);
        Assert.Equal(Path.Combine(runtime, "vendor"), start.Environment["PLANTOIR_VENDOR_DIR"]);
        Assert.Equal(Path.Combine(_root, "Toolchain", "contracts"), start.Environment["PLANTOIR_CONTRACTS_DIR"]);
        Assert.True(start.CreateNoWindow);
        Assert.False(start.UseShellExecute);
    }

    /// <summary>A stand-in script on the real Python: what is made arrives byte for byte, and only the lines for the assistant are read.</summary>
    [NativeRuntimeFact]
    public async Task WhatTheProgramMakesAndSaysArrivesWhole()
    {
        var program = WithScript("""
            import sys
            print("PLANTOIR_MATERIALS: Made “é.pdf”.", file=sys.stderr)
            print("something else", file=sys.stderr)
            print("PLANTOIR_MATERIALS: - " + "|".join(sys.argv[1:]), file=sys.stderr)
            sys.stdout.buffer.write(bytes(range(256)) * 4000)
            sys.exit(3)
            """);
        string made = Path.Combine(_root, "made");
        var run = await program.Run(["pdf", "C:\\My Materials\\", "Set “1”.tex"], made, default);
        Assert.Equal(3, run!.ExitCode);
        Assert.Equal(new[] { "Made “é.pdf”.", "- --|pdf|C:\\My Materials\\|Set “1”.tex" }, run.Said);
        byte[] bytes = File.ReadAllBytes(made);
        Assert.Equal(256 * 4000, bytes.Length);
        for (int i = 0; i < 512; i++) Assert.Equal((byte)i, bytes[i]);
    }

    /// <summary>A call that is cancelled ends the program, and the one it started.</summary>
    [NativeRuntimeFact]
    public async Task ACancelledCallEndsEveryProgramItStarted()
    {
        string started = Path.Combine(_root, "started.txt");
        var program = WithScript($$"""
            import os, subprocess, sys, time
            child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)"])
            with open(r"{{started}}.part", "w") as said:
                said.write(str(child.pid))
            os.replace(r"{{started}}.part", r"{{started}}")
            time.sleep(120)
            """);
        using var cancel = new CancellationTokenSource();
        Task<AssistMaterialsRun?> run = program.Run(["pdf"], Path.Combine(_root, "made"), cancel.Token);
        var clock = Stopwatch.StartNew();
        while (!File.Exists(started) && clock.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(50);
        int child = int.Parse(File.ReadAllText(started));
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(100), "it was waited for");
        Assert.Throws<ArgumentException>(() => Process.GetProcessById(child));
    }

    private AssistMaterialsProgram WithScript(string script)
    {
        string scripts = Path.Combine(_root, "Toolchain", "scripts");
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, "typeset.py"), script, new UTF8Encoding(false));
        return new AssistMaterialsProgram(NativeRuntime.Folder!, Path.Combine(_root, "Toolchain"));
    }

    private sealed class RecordingProgram : IAssistMaterialsProgram
    {
        public List<string[]> Asked { get; } = [];
        public byte[] Makes { get; set; } = [1, 2, 3];
        public AssistMaterialsRun? Run { get; set; } = new(0, ["Made it."]);
        public string MadeAt { get; private set; } = "";

        Task<AssistMaterialsRun?> IAssistMaterialsProgram.Run(IReadOnlyList<string> arguments, string madeAt, CancellationToken cancellation)
        {
            Asked.Add(arguments.ToArray());
            MadeAt = madeAt;
            File.WriteAllBytes(madeAt, Makes);
            return Task.FromResult(Run);
        }
    }
}
