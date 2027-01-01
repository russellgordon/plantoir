using System.Diagnostics;
using Plantoir.Tests;

namespace Plantoir.UiTests;

/// <summary>
/// #1138: no tool can take a picture of anything but one window named by its
/// handle, and no click lands on anything but that window. Tried on a small
/// app of the test's own (<c>Subjects/one-window-subject.cs</c>), with a bright
/// magenta window over part of it and a bigger one behind it. Every wait is for
/// a line that app or the tool prints, never a fixed delay.
/// </summary>
[Collection("drives the real app")]
public sealed class OneWindowToolUiTests : IDisposable
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "plantoir-one-window-ui-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly List<Subject> _subjects = new();
    private string _tool = "", _subjectProgram = "";

    /// <summary>One of the small app's processes, and the lines it says.</summary>
    private sealed class Subject : IDisposable
    {
        private readonly Process _process;
        public long Handle { get; }

        public Subject(string program, string arguments)
        {
            _process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            })!;
            Handle = long.Parse(Next("handle "));
        }

        /// <summary>What follows <paramref name="word"/> in the next line, which must begin with it.</summary>
        public string Next(string word)
        {
            string? line = _process.StandardOutput.ReadLineAsync().WaitAsync(Patience).GetAwaiter().GetResult();
            Assert.StartsWith(word, line);
            return line![word.Length..];
        }

        public void Tell(string word)
        {
            _process.StandardInput.WriteLine(word);
            _process.StandardInput.Flush();
        }

        /// <summary>Ends it, and gives every line it had not been asked for.</summary>
        public string End()
        {
            _process.StandardInput.Close();
            string rest = _process.StandardOutput.ReadToEndAsync().WaitAsync(Patience).GetAwaiter().GetResult();
            _process.WaitForExit();
            return rest.Trim();
        }

        public void Dispose()
        {
            try { if (!_process.HasExited) { _process.Kill(); _process.WaitForExit(); } } catch (InvalidOperationException) { }
            _process.Dispose();
        }
    }

    private void Build()
    {
        Directory.CreateDirectory(_folder);
        _tool = OneWindowTool.Build(_folder);
        string source = Path.Combine(OneWindowTool.RepositoryRoot, "windows-app", "Plantoir.UiTests", "Subjects", "one-window-subject.cs");
        string compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe");
        _subjectProgram = Path.Combine(_folder, "subject.exe");
        var (code, said) = OneWindowTool.Run(compiler, $"-nologo -out:\"{_subjectProgram}\" \"{source}\"", _folder);
        Assert.True(code == 0, "the small app did not build: " + said);
    }

    private Subject Open(string arguments)
    {
        var subject = new Subject(_subjectProgram, arguments);
        _subjects.Add(subject);
        return subject;
    }

    private (int Code, string Said) Tool(string arguments) => OneWindowTool.Run(_tool, arguments, _folder);

    public void Dispose()
    {
        foreach (var subject in _subjects) subject.Dispose();
        try { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static bool Magenta(System.Drawing.Color c) => c.A > 0 && c.R > 170 && c.B > 170 && c.G < 100;
    private static bool Red(System.Drawing.Color c) => c.A > 0 && c.R > 150 && c.G < 60 && c.B < 60;
    private static bool Blue(System.Drawing.Color c) => c.A > 0 && c.B > 150 && c.R < 60 && c.G < 60;
    private static bool Green(System.Drawing.Color c) => c.A > 0 && c.G > 110 && c.R < 60 && c.B < 60;

    /// <summary>How many pixels of a picture are of a colour, and the middle of them.</summary>
    private (int Count, int X, int Y) Find(string picture, Func<System.Drawing.Color, bool> isIt)
    {
        using var bitmap = new System.Drawing.Bitmap(Path.Combine(_folder, picture));
        long count = 0, across = 0, down = 0;
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if (isIt(bitmap.GetPixel(x, y))) { count++; across += x; down += y; }
        return count == 0 ? (0, 0, 0) : ((int)count, (int)(across / count), (int)(down / count));
    }

    private const string Behind = "behind 100 80 760 560", App = "app 200 160 480 320";
    /// <summary>Over the app's top left part, clear of its red square.</summary>
    private const string OverACorner = "other 180 140 200 200";
    /// <summary>Over the red square.</summary>
    private const string OverTheSquare = "other 480 240 240 200";

    [UiFact]
    public void AStillHasNothingThatIsOverTheWindowOrBehindIt()
    {
        Build();
        Open(Behind);
        var app = Open(App);
        Open(OverACorner);
        var (code, said) = Tool($"still still.png {app.Handle}");
        Assert.True(code == 0, said);
        Assert.Equal(0, Find("still.png", Magenta).Count);
        // The whole window, the covered part too: its blue begins under the magenta window.
        using var picture = new System.Drawing.Bitmap(Path.Combine(_folder, "still.png"));
        Assert.True(Blue(picture.GetPixel(picture.Width / 10, picture.Height / 3)), "the covered part is not the app's own blue");
        Assert.True(Blue(picture.GetPixel(picture.Width / 2, picture.Height * 9 / 10)), "the app is not in its own picture");
    }

    [UiFact]
    public void AVideoHasOnlyTheWindowAndEndsOnWhatItLastShowed()
    {
        Build();
        Open(Behind);
        var app = Open(App);
        Open(OverACorner);
        Assert.Equal(0, Tool($"still before.png {app.Handle}").Code);
        var square = Find("before.png", Red);

        using var recorder = Process.Start(new ProcessStartInfo(_tool, $"record take.mp4 4 {app.Handle}")
        {
            WorkingDirectory = _folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        })!;
        try
        {
            string? began = recorder.StandardOutput.ReadLineAsync().WaitAsync(Patience).GetAwaiter().GetResult();
            Assert.Equal("recording", began);
            var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
            Assert.True(code == 0, said);
            Assert.Equal("1", app.Next("clicked "));
            // Nothing in the window changes from here to the end: the green must still be in the file.
            Assert.Equal("done", recorder.StandardOutput.ReadToEndAsync().WaitAsync(Patience).GetAwaiter().GetResult().Trim());
            recorder.WaitForExit();
        }
        finally { if (!recorder.HasExited) recorder.Kill(); }

        var (looked, length) = Tool("frames take.mp4 frames.png");
        Assert.True(looked == 0, length);
        Assert.Matches(@"^length (3\.9|4\.0|4\.1)\d seconds, size \d+ by \d+$", length);
        Assert.Equal(0, Find("frames.png", Magenta).Count);
        Assert.Equal(0, Find("frames-last.png", Magenta).Count);
        Assert.True(Find("frames.png", Blue).Count > 1000, "the video does not show the window before the click");
        Assert.True(Find("frames-last.png", Green).Count > 1000, "the video's last frame is not the window's last state");
    }

    [UiFact]
    public void AClickLandsWhereTheStillShowsIt()
    {
        Build();
        var app = Open(App);
        Assert.Equal(0, Tool($"still still.png {app.Handle}").Code);
        var square = Find("still.png", Red);
        Assert.True(square.Count > 1000, "the red square is not in the still");
        var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
        Assert.Equal((0, "clicked"), (code, said));
        Assert.Equal("1", app.Next("clicked "));
    }

    [UiFact]
    public void NothingIsPressedWhereAnotherWindowIsOverThePlace()
    {
        Build();
        var app = Open(App);
        Assert.Equal(0, Tool($"still still.png {app.Handle}").Code);
        var square = Find("still.png", Red);
        var other = Open(OverTheSquare);
        var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
        Assert.Equal((1, $"Another window, {other.Handle} of subject, is at that place. Nothing was pressed."), (code, said));
        Assert.Equal("", other.End());
        Assert.Equal("", app.End());
    }

    [UiFact]
    public void NothingIsPressedInAWindowWaitingForItsDialog()
    {
        Build();
        var app = Open(App);
        Assert.Equal(0, Tool($"still still.png {app.Handle}").Code);
        var square = Find("still.png", Red);
        app.Tell("dialog");
        app.Next("dialog ");
        var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
        Assert.Equal((1, $"The window {app.Handle} is waiting for another window of its app. Nothing was pressed."), (code, said));
        Assert.Equal("", app.End());
    }
}
