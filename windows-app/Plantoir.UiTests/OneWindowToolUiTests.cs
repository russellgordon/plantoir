using System.Diagnostics;
using System.Runtime.InteropServices;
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

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-one-window-ui-");
    private readonly List<Subject> _subjects = new();
    private readonly List<Process> _recorders = new();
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string kind, string? title);

    [DllImport("user32.dll")]
    private static extern bool SwapMouseButton(bool swapped);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int which);

    private static bool IsAlwaysInFront(Subject subject) => (GetWindowLong(new IntPtr(subject.Handle), -20) & 0x8) != 0;   // GWL_EXSTYLE, WS_EX_TOPMOST

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint which);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, char[] name, int room);

    private record struct Edges(int Left, int Top, int Right, int Bottom);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    private static Edges PlaceOf(Subject subject)
    {
        Assert.True(GetWindowRect(new IntPtr(subject.Handle), out Edges edges));
        return edges;
    }

    private delegate bool EachWindow(IntPtr window, IntPtr unused);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EachWindow each, IntPtr unused);

    private const int Material = 38, Plain = 1, Acrylic = 3;   // DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_NONE, DWMSBT_TRANSIENTWINDOW
    private const int Cloaked = 14;   // DWMWA_CLOAKED

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private static int MaterialOf(Subject subject)
    {
        Assert.Equal(0, DwmGetWindowAttribute(new IntPtr(subject.Handle), Material, out int material, sizeof(int)));
        return material;
    }

    /// <summary>Whether Windows has one window in front of another. One list, taken at once: a walk from window to window ends early if one of them closes.</summary>
    private static bool IsOver(long upper, long lower)
    {
        var order = FrontToBack();
        Assert.Contains(upper, order);
        Assert.Contains(lower, order);
        return order.IndexOf(upper) < order.IndexOf(lower);
    }

    private static List<long> FrontToBack()
    {
        var order = new List<long>();
        EnumWindows((window, _) => { order.Add(window.ToInt64()); return true; }, IntPtr.Zero);
        return order;
    }

    /// <summary>The first given is in front. A failure tells how every one of the small app's windows lies, its dialogs and unseen ones too.</summary>
    private static void LieInThisOrder(string when, params Subject[] subjects)
    {
        List<long> order = FrontToBack();
        var expected = subjects.Select(subject => subject.Handle).ToList();
        if (order.Where(expected.Contains).SequenceEqual(expected)) return;
        var processes = expected.ToDictionary(handle => handle, ProcessOf);
        var lie = order.Where(window => processes.ContainsValue(ProcessOf(window))).Select(window =>
        {
            var name = new char[256];
            string kind = new(name, 0, GetClassName(new IntPtr(window), name, name.Length));
            return $"{window} {kind} process {ProcessOf(window)} owner {GetWindow(new IntPtr(window), 4)}{((GetWindowLong(new IntPtr(window), -20) & 0x8) != 0 ? " kept in front" : "")}{(window == GetForegroundWindow().ToInt64() ? " in use" : "")}";
        });
        Assert.Fail($"{when} they do not lie as {string.Join(", ", expected)} but: {string.Join("; ", lie)}");
    }

    /// <summary>
    /// That it is in front of every window on the screen that is not kept in
    /// front: without that, what is tried is not the case it is meant to be.
    /// </summary>
    private static void IsFirstOfTheOrdinary(string when, Subject subject)
    {
        foreach (long window in FrontToBack())
        {
            if (window == subject.Handle) return;
            var one = new IntPtr(window);
            if (DwmGetWindowAttribute(one, Cloaked, out int cloaked, sizeof(int)) != 0) cloaked = 0;
            bool isOrdinary = IsWindowVisible(one) && cloaked == 0 && !IsIconic(one) && (GetWindowLong(one, -20) & 0x8) == 0;
            Assert.False(isOrdinary, $"{when} window {window} of process {ProcessOf(window)} is in front of {subject.Handle}");
        }
        Assert.Fail($"{when} {subject.Handle} is not among the windows");
    }

    /// <summary>A click is the one way to put a window in use that Windows always allows.</summary>
    private void PutInUse(Subject app)
    {
        Answers((0, "clicked"), Tool($"click {app.Handle} 200 200"));
        app.Tell("use");
        app.Next("in use");
    }

    private static void IsStillInUse(Subject app)
    {
        long inUse = GetForegroundWindow().ToInt64();
        Assert.True(inUse == app.Handle, $"the app, {app.Handle}, was in use before the take and now {inUse} is");
    }

    private static uint ProcessOf(long window)
    {
        GetWindowThreadProcessId(new IntPtr(window), out uint process);
        return process;
    }

    /// <summary>The tool's answer, the whole of it in the first line of a failure: a proof shows only that.</summary>
    private static void Answers((int Code, string Said) expected, (int Code, string Said) actual) =>
        Assert.True(expected == actual, $"the tool answered {actual.Code}, \"{actual.Said}\"; expected {expected.Code}, \"{expected.Said}\"");

    /// <summary>A recording that has begun.</summary>
    private Process Record(string file, int seconds, long handle)
    {
        var recorder = Process.Start(new ProcessStartInfo(_tool, $"record {file} {seconds} {handle}")
        {
            WorkingDirectory = _folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
        })!;
        _recorders.Add(recorder);
        Assert.Equal("recording", recorder.StandardOutput.ReadLineAsync().WaitAsync(Patience).GetAwaiter().GetResult());
        return recorder;
    }

    private static (int Code, string Said) Finish(Process recorder)
    {
        string said = recorder.StandardOutput.ReadToEndAsync().WaitAsync(Patience).GetAwaiter().GetResult().Trim();
        recorder.WaitForExit();
        return (recorder.ExitCode, said);
    }

    private (int Code, string Said) Tool(string arguments)
    {
        var clock = Stopwatch.StartNew();
        var answer = OneWindowTool.Run(_tool, arguments, _folder);
        // Every way out of the tool prints something first. Seen once all the same (2027-01-02): this tells that from a wrong answer.
        Assert.True(answer != (0, ""), $"window.exe {arguments} ended with 0 and said nothing after {clock.ElapsedMilliseconds} ms: no way out of the tool does that, so it was ended from outside or never began");
        return answer;
    }

    public void Dispose()
    {
        foreach (var subject in _subjects) subject.Dispose();
        foreach (var recorder in _recorders)
        {
            // Waited for: until it is gone, its program cannot be deleted.
            if (!recorder.HasExited) { recorder.Kill(); recorder.WaitForExit(); }
            recorder.Dispose();
        }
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

    private void NothingMagentaIn(string picture)
    {
        int magenta = Find(picture, Magenta).Count;
        Assert.True(magenta == 0, $"{magenta} pixels of {picture} are another window's");
    }

    private const string Behind = "behind 100 80 760 560", App = "app 200 160 480 320";
    /// <summary>Over the app's top left part, clear of its red square.</summary>
    private const string OverACorner = "other 180 140 200 200";
    /// <summary>Too far from the app for the tool to put it away: it is on the screen, and in front of all others, all through a take.</summary>
    private const string Far = "other 1000 700 160 120";
    /// <summary>Over the red square.</summary>
    private const string OverTheSquare = "other 480 240 240 200";

    [UiFact]
    public void AStillHasNothingThatIsOverTheWindowOrBehindIt()
    {
        Build();
        Open(Behind);
        var app = Open(App);
        Open(OverACorner);
        Open(Far);
        var (code, said) = Tool($"still still.png {app.Handle}");
        Assert.True(code == 0, said);
        NothingMagentaIn("still.png");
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
        Assert.Equal(0, Tool($"still before.png {app.Handle}").Code);
        var square = Find("before.png", Red);
        string size;
        using (var before = new System.Drawing.Bitmap(Path.Combine(_folder, "before.png"))) size = $"{before.Width & ~1} by {before.Height & ~1}";
        Open(Far);

        Process recorder = Record("take.mp4", 4, app.Handle);
        var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
        Assert.True(code == 0, said);
        Assert.Equal("1", app.Next("clicked "));
        // Nothing in the window changes from here to the end: the green must still be in the file.
        Answers((0, "done, a window of subject"), Finish(recorder));

        var (looked, length) = Tool("frames take.mp4 frames.png");
        Assert.True(looked == 0, length);
        NothingMagentaIn("frames.png");
        NothingMagentaIn("frames-last.png");
        // The window's own size, each side even: an encoder wants that.
        Assert.Matches($@"^length (3\.9|4\.0|4\.1)\d seconds, size {size}$", length);
        Assert.True(Find("frames.png", Blue).Count > 1000, "the video does not show the window before the click");
        Assert.True(Find("frames-last.png", Green).Count > 1000, "the video's last frame is not the window's last state");

        // And with a window over it.
        Open(OverACorner);
        Answers((0, "done, a window of subject"), Finish(Record("covered.mp4", 1, app.Handle)));
        Assert.Equal(0, Tool("frames covered.mp4 covered.png").Code);
        NothingMagentaIn("covered.png");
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
        Answers((0, "clicked"), (code, said));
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
        Answers((1, $"Another window, {other.Handle} of subject, is at that place. Nothing was pressed."), (code, said));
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
        Answers((1, $"The window {app.Handle} is waiting for another window of its app. Nothing was pressed."), (code, said));
        Assert.Equal("", app.End());
    }

    /// <summary>The wallpaper's window holds the desktop's icons, and the taskbar every open app: both can show a person's name.</summary>
    [UiFact]
    public void TheWallpaperAndTheTaskbarAreNeverPicturedRecordedOrClicked()
    {
        Build();
        var screen = new[] { "Progman", "Shell_TrayWnd" }.ToDictionary(kind => kind, kind => FindWindow(kind, null).ToInt64());
        Assert.DoesNotContain(0L, screen.Values);
        foreach (var (kind, handle) in screen)
        {
            var refused = (1, $"The handle {handle} is the desktop, the taskbar or another part of Windows, not an app's window.");
            // The click first: the one rule is the same for all three, so where it is broken this stops before any picture of them is made.
            Answers(refused, Tool($"click {handle} 5 5"));
            Answers(refused, Tool($"still {kind}.png {handle}"));
            Answers(refused, Tool($"record {kind}.mp4 1 {handle}"));
            Assert.Empty(Directory.GetFiles(_folder, "*.png").Concat(Directory.GetFiles(_folder, "*.mp4")));
        }
    }

    [UiFact]
    public void AMinimisedWindowIsNotClickedPicturedOrRecorded()
    {
        Build();
        var app = Open(App);
        app.Tell("minimise");
        app.Next("minimised");
        var refused = (1, $"The window {app.Handle} is minimised. Bring it back first. Nothing was done.");
        Answers(refused, Tool($"click {app.Handle} 5 5"));
        Answers(refused, Tool($"still still.png {app.Handle}"));
        Answers(refused, Tool($"record take.mp4 1 {app.Handle}"));
        Assert.Empty(Directory.GetFiles(_folder, "*.png").Concat(Directory.GetFiles(_folder, "*.mp4")));
    }

    /// <summary>Past a smaller window's edge Windows leaves whatever was there: such a picture is never kept.</summary>
    [UiFact]
    public void AVideoDuringWhichTheWindowChangesSizeIsNotKept()
    {
        Build();
        foreach (string change in new[] { "shrink", "grow" })
        {
            var app = Open(App);
            Process recorder = Record(change + ".mp4", 4, app.Handle);
            app.Tell(change);
            app.Next("sized");
            Answers((1, "The window changed size while its picture was being taken. Take it again."), Finish(recorder));
            Assert.False(File.Exists(Path.Combine(_folder, change + ".mp4")), "the refused video was kept");
            app.End();
        }
    }

    [UiFact]
    public void NothingIsPressedWhereAnotherAppWaitingForItsDialogIsOverThePlace()
    {
        Build();
        var app = Open(App);
        Assert.Equal(0, Tool($"still still.png {app.Handle}").Code);
        var square = Find("still.png", Red);
        // Over the square, and its dialog clear of it.
        var waiting = Open("app 480 240 480 320");
        waiting.Tell("dialog");
        waiting.Next("dialog ");
        Assert.True(IsOver(waiting.Handle, app.Handle), "the waiting window is not over the app, so there is nothing to try");
        var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
        Answers((1, $"Another window, {waiting.Handle} of subject, is at that place, waiting for its own dialog. Nothing was pressed."), (code, said));
        Assert.Equal("", app.End());
    }

    /// <summary>More red and blue than green: what magenta leaves in a blur, however faint. Greys have none.</summary>
    private static bool Pinkish(System.Drawing.Color c) => c.A > 0 && Math.Min(c.R, c.B) - c.G > 30;

    private static (int Code, string Said) IsBehind(string other) =>
        (1, $"Another window, {other} of subject, is behind the window. Minimise it and take it again.");

    /// <summary>An Acrylic window, in use: Windows draws the material only then, and a click makes it that.</summary>
    private Subject OpenGlass(string? itsOwnBehind = null)
    {
        var glass = Open("acrylic 380 300 480 320");
        if (itsOwnBehind is not null) { glass.Tell("own " + itsOwnBehind); glass.Next("own "); }
        Answers((0, "clicked"), Tool($"click {glass.Handle} 300 300"));
        glass.Tell("use");
        glass.Next("in use");
        return glass;
    }

    private void NothingShowsThrough(Subject glass)
    {
        var (code, said) = Tool($"still glass.png {glass.Handle}");
        Assert.True(code == 0, said);
        NothingPinkIn("glass.png");
        // After each of the two: a second take could put right what the first had left.
        Assert.Equal(Acrylic, MaterialOf(glass));
        Process recorder = Record("glass.mp4", 3, glass.Handle);
        // A click during the video: the window is in use again, and must still be drawn plain.
        Answers((0, "clicked"), Tool($"click {glass.Handle} 300 300"));
        Answers((0, "done, a window of subject"), Finish(recorder));
        Assert.Equal(0, Tool("frames glass.mp4 frames.png").Code);
        foreach (string picture in new[] { "glass.png", "frames.png", "frames-last.png" })
        {
            NothingPinkIn(picture);
            Assert.True(Find(picture, Red).Count > 1000, $"the window's own red block is not in {picture}");
        }
        Assert.Equal(Acrylic, MaterialOf(glass));
    }

    /// <summary>
    /// Windows paints what is behind an Acrylic window, blurred, into that
    /// window's own picture: here another program's window.
    /// </summary>
    [UiFact]
    public void WhatIsBehindASeeThroughWindowIsNotInItsPictureOrItsVideo()
    {
        Build();
        var behind = Open("behind 60 40 1120 840");
        var glass = OpenGlass();
        // Right behind it: with any other window between the two, there is no magenta to keep out.
        behind.Tell($"under {glass.Handle}");
        behind.Next("under");
        NothingShowsThrough(glass);
    }

    /// <summary>Here one of the same program, which is not minimised: only the material taken off keeps it out.</summary>
    [UiFact]
    public void AnAcrylicWindowIsDrawnWithoutItForATakeAndHasItBackAfterwards()
    {
        Build();
        NothingShowsThrough(OpenGlass(itsOwnBehind: "60 40 1120 840"));
    }

    /// <summary>Its app may put the material on again at any moment: asked at every picture.</summary>
    [UiFact]
    public void AVideoDuringWhichTheWindowBecomesAcrylicIsNotKept()
    {
        Build();
        var glass = OpenGlass();
        Process recorder = Record("take.mp4", 20, glass.Handle);
        int acrylic = Acrylic;
        Assert.Equal(0, DwmSetWindowAttribute(new IntPtr(glass.Handle), Material, ref acrylic, sizeof(int)));
        Answers((1, $"What is behind the window {glass.Handle} shows through it, and Windows would not stop that. No picture was kept."), Finish(recorder));
        Assert.False(File.Exists(Path.Combine(_folder, "take.mp4")), "the refused video was kept");
    }

    /// <summary>A WinUI or an Avalonia app can paint such a blur itself, and nothing tells: refused before anything is done to any window.</summary>
    [UiFact]
    public void AWindowWhoseAppMayPaintWhatIsBehindItIsNotTaken()
    {
        Build();
        var behind = Open(Behind);
        foreach (string kind in new[] { "Microsoft.UI.Content.DesktopChildSiteBridge", "Avalonia-0a1b2c3d" })
        {
            var app = Open(App);
            app.Tell("island " + kind);
            Assert.Equal("", app.Next("island"));
            var refused = (1, $"What is behind the window {app.Handle} may show through it, and there is no way to be sure. No picture was kept.");
            Answers(refused, Tool($"still still.png {app.Handle}"));
            Answers(refused, Tool($"record take.mp4 1 {app.Handle}"));
            Assert.Empty(Directory.GetFiles(_folder, "*.png").Concat(Directory.GetFiles(_folder, "*.mp4")));
            // A click takes no picture.
            Answers((0, "clicked"), Tool($"click {app.Handle} 200 200"));
            app.End();
        }
        Assert.Equal("", behind.End());
    }

    /// <summary>In a picture that was made: one that was refused has nothing in it.</summary>
    private void NothingPinkIn(string picture)
    {
        if (!File.Exists(Path.Combine(_folder, picture))) return;
        int pink = Find(picture, Pinkish).Count;
        Assert.True(pink == 0, $"{pink} pixels of {picture} show the magenta window behind");
    }

    [UiFact]
    public void TheOtherWindowsAreMinimisedForATakeAndPutBackAsTheyWere()
    {
        Build();
        var behind = Open(Behind);
        var nearer = Open("behind 140 120 300 200");
        Assert.True(IsOver(nearer.Handle, behind.Handle), "the two behind are not in the order they were opened in, so there is nothing to try");
        var app = Open(App);
        // Before the one over it is there: that one would be at the place.
        PutInUse(app);
        var over = Open(OverACorner);
        var far = Open("other 1000 700 80 60");
        IsStillInUse(app);
        Edges behindWas = PlaceOf(behind), overWas = PlaceOf(over);

        var (code, said) = Tool($"still still.png {app.Handle}");
        Assert.True(code == 0, said);
        foreach (var (other, was) in new[] { (behind, behindWas), (over, overWas) })
        {
            Assert.False(IsIconic(new IntPtr(other.Handle)), "a window was left minimised");
            Assert.Equal(was, PlaceOf(other));
        }
        IsStillInUse(app);
        Assert.True(IsOver(over.Handle, app.Handle), "the window that was over the app is not over it again");
        Assert.True(IsOver(app.Handle, behind.Handle), "the window that was behind the app is not behind it again");
        Assert.True(IsOver(nearer.Handle, behind.Handle), "the two behind have changed places");
        Assert.False(IsAlwaysInFront(behind) || IsAlwaysInFront(nearer), "a window that was behind is now kept in front of all others");
        Assert.True(IsAlwaysInFront(over), "the window that was kept in front of all others is not any more");
        Assert.Empty(WrittenDown());
        // Each says what was done to it; the one that is nowhere near was left alone.
        Assert.Equal("put away|put back", Lines(behind.End()));
        Assert.Equal("put away|put back", Lines(over.End()));
        Assert.Equal("", far.End());
    }

    /// <summary>
    /// An order that is neither the one they were opened in nor its reverse, and
    /// one of the three with a window of its own in front of it: what was just in
    /// front of a window is not always what it was behind.
    /// </summary>
    [UiFact]
    public void TheWindowsBehindComeBackInTheirOwnOrder()
    {
        Build();
        var last = Open(Behind);
        var first = Open("behind 140 120 300 200");
        var middle = Open("behind 160 140 500 300");
        var app = Open(App);
        middle.Tell("palette 560 200 90 60");
        middle.Next("palette ");
        middle.Tell($"under {first.Handle}");
        middle.Next("under");
        LieInThisOrder("before the take, so that there is nothing to try,", app, first, middle, last);
        var (code, said) = Tool($"still still.png {app.Handle}");
        // The order first: it is what this is about, whatever the tool says of it.
        LieInThisOrder($"after the take, which said \"{said}\",", app, first, middle, last);
        Assert.True(code == 0, said);
        foreach (var other in new[] { first, middle, last }) Assert.Equal("put away|put back", Lines(other.End()));
    }

    private string[] WrittenDown() => Directory.GetFiles(_folder, "window-take-*.txt");

    /// <summary>An assistant's command that takes too long is ended by force, and then the take itself can put nothing back.</summary>
    [UiFact]
    public void WhatATakeThatWasCutOffHadChangedIsPutBackByTheNextCommand()
    {
        Build();
        var last = Open(Behind);
        var first = Open("behind 140 120 900 700");
        var middle = Open("behind 160 140 800 600");
        middle.Tell($"under {first.Handle}");
        middle.Next("under");
        var glass = OpenGlass();
        LieInThisOrder("before the take, so that there is nothing to try,", glass, first, middle, last);

        Process recorder = Record("take.mp4", 60, glass.Handle);
        recorder.Kill();
        recorder.WaitForExit();
        foreach (var other in new[] { first, middle, last }) Assert.True(IsIconic(new IntPtr(other.Handle)), "nothing was minimised when the take was cut off, so there is nothing to try");
        Assert.Equal(Plain, MaterialOf(glass));
        Assert.Single(WrittenDown());

        // A command that has nothing to do with it, and is itself refused.
        Answers((1, "There is no window with the handle 0."), Tool("click 0 5 5"));
        foreach (var other in new[] { first, middle, last }) Assert.False(IsIconic(new IntPtr(other.Handle)), "a window was left minimised");
        LieInThisOrder("after the next command", glass, first, middle, last);
        Assert.Equal(Acrylic, MaterialOf(glass));
        Assert.Empty(WrittenDown());
    }

    /// <summary>By then a window that is minimised may have been minimised by the person at the computer. The material nobody else takes off.</summary>
    [UiFact]
    public void TheWindowsOfATakeCutOffLongAgoAreLeftAsTheyAre()
    {
        Build();
        var behind = Open(Behind);
        var glass = OpenGlass();
        Process recorder = Record("take.mp4", 60, glass.Handle);
        recorder.Kill();
        recorder.WaitForExit();
        Assert.True(IsIconic(new IntPtr(behind.Handle)), "nothing was minimised when the take was cut off, so there is nothing to try");

        // The time in the file is made eleven minutes earlier: nothing is waited for.
        string file = Assert.Single(WrittenDown());
        string[] lines = File.ReadAllText(file).Split('\n');
        Assert.StartsWith("at ", lines[0]);
        lines[0] = $"at {long.Parse(lines[0][3..]) - TimeSpan.FromMinutes(11).Ticks}";
        File.WriteAllText(file, string.Join('\n', lines));

        Answers((1, "There is no window with the handle 0."), Tool("click 0 5 5"));
        Assert.True(IsIconic(new IntPtr(behind.Handle)), "a window was brought back eleven minutes after the take");
        Assert.Equal(Acrylic, MaterialOf(glass));
        Assert.Empty(WrittenDown());
    }

    /// <summary>
    /// The ordinary case: an app that nothing keeps in front, with a window that
    /// fills the screen behind it. Windows has one way to bring such a window back
    /// that puts it in use, and it would then lie over the app and get what is typed next.
    /// </summary>
    [UiFact]
    public void AMaximisedWindowComesBackMaximisedAndBehind()
    {
        Build();
        var app = Open("plain 200 160 480 320");
        app.Tell("first");
        app.Next("first");
        var behind = Open(Behind);
        behind.Tell("maximise");
        behind.Next("maximised");
        behind.Tell($"under {app.Handle}");
        behind.Next("under");
        PutInUse(app);
        LieInThisOrder("before the take, so that there is nothing to try,", app, behind);
        Assert.False(IsAlwaysInFront(app) || IsAlwaysInFront(behind), "one of the two is kept in front before the take, so there is nothing to try");
        Assert.True(IsZoomed(new IntPtr(behind.Handle)), "the window behind is not maximised before the take, so there is nothing to try");
        var (code, said) = Tool($"still still.png {app.Handle}");
        Assert.True(IsZoomed(new IntPtr(behind.Handle)), $"the window that was maximised is not maximised again, and the tool said \"{said}\"");
        Assert.True(code == 0, said);
        IsStillInUse(app);
        LieInThisOrder("after the take", app, behind);
        Assert.False(IsAlwaysInFront(behind), "the window that was behind is now kept in front of all others");
        Assert.Equal("put away|put back", Lines(behind.End()));
    }

    /// <summary>
    /// One with no ordinary window in front of it has nothing to be put right
    /// behind. Windows puts it in front of the ordinary ones by keeping it in
    /// front of all for a moment: it must not stay so.
    /// </summary>
    [UiFact]
    public void AWindowThatWasFirstOfTheOrdinaryIsSoAgainAndNotKeptInFront()
    {
        Build();
        var behind = Open(Behind);
        var app = Open(App);
        Assert.True(IsAlwaysInFront(app), "the app is not kept in front, so the window behind it is not the first of the ordinary ones");
        behind.Tell("first");
        behind.Next("first");
        IsFirstOfTheOrdinary("before the take, so that there is nothing to try,", behind);
        LieInThisOrder("before the take, so that there is nothing to try,", app, behind);
        var (code, said) = Tool($"still still.png {app.Handle}");
        Assert.False(IsAlwaysInFront(behind), $"the window that was behind is now kept in front of all others, and the tool said \"{said}\"");
        Assert.True(code == 0, said);
        IsFirstOfTheOrdinary("after the take", behind);
        LieInThisOrder("after the take", app, behind);
        Assert.Equal("put away|put back", Lines(behind.End()));
    }

    private static string Lines(string said) => said.Replace("\r", "").Replace('\n', '|');

    /// <summary>Minimised, this one shows another in its place at once: one is behind whatever the tool does.</summary>
    [UiFact]
    public void NothingIsTakenWhileAnotherWindowStaysBehind()
    {
        Build();
        var stays = Open(Behind.Replace("behind", "stays"));
        var app = Open(App);
        var over = Open(OverACorner);
        foreach (string take in new[] { "still still.png", "record take.mp4 1" })
        {
            var answer = Tool($"{take} {app.Handle}");
            Assert.Empty(Directory.GetFiles(_folder, "*.png").Concat(Directory.GetFiles(_folder, "*.mp4")));
            Answers(IsBehind(stays.Next("again ")), answer);
        }
        // A refused take puts back what it had put away.
        Assert.Equal("put away|put back|put away|put back", Lines(over.End()));
    }

    [UiFact]
    public void AVideoDuringWhichAnotherWindowComesBehindIsNotKept()
    {
        Build();
        var app = Open(App);
        Process recorder = Record("take.mp4", 20, app.Handle);
        var late = Open(Behind);
        late.Tell($"under {app.Handle}");
        late.Next("under");
        Answers(IsBehind(late.Handle.ToString()), Finish(recorder));
        Assert.False(File.Exists(Path.Combine(_folder, "take.mp4")), "the refused video was kept");
    }

    [UiFact]
    public void AVideoDuringWhichTheWindowClosesOrIsMinimisedIsNotKept()
    {
        Build();
        foreach (string change in new[] { "close", "minimise" })
        {
            var app = Open(App);
            Process recorder = Record(change + ".mp4", 4, app.Handle);
            if (change == "close") app.End();
            else { app.Tell(change); app.Next("minimised"); }
            var (code, said) = Finish(recorder);
            Assert.True(code == 1, $"{change}: the tool answered {code}, \"{said}\"");
            Assert.False(File.Exists(Path.Combine(_folder, change + ".mp4")), change + ": the refused video was kept");
        }
    }

    [UiFact]
    public void APlaceOffTheScreenIsNotPressed()
    {
        Build();
        var app = Open("app -300 160 480 320");
        Answers((1, "That place is off the screen. Move the window so that all of it shows. Nothing was pressed."), Tool($"click {app.Handle} 20 200"));
    }

    [UiFact]
    public void AMouseSetForTheLeftHandStillClicks()
    {
        Build();
        var app = Open(App);
        Assert.Equal(0, Tool($"still still.png {app.Handle}").Code);
        var square = Find("still.png", Red);
        bool before = SwapMouseButton(true);
        try
        {
            Answers((0, "clicked"), Tool($"click {app.Handle} {square.X} {square.Y}"));
            Assert.Equal("1", app.Next("clicked "));
        }
        finally { SwapMouseButton(before); }
    }

    /// <summary>
    /// An app run as administrator has more rights than the tool. Here it is the
    /// tool that has fewer: Windows starts a program whose file is marked low
    /// with low rights, and asks nobody.
    /// </summary>
    [UiFact]
    public void AnAppWithMoreRightsIsNotSaidToBeClicked()
    {
        Build();
        var app = Open(App);
        Assert.Equal(0, Tool($"still still.png {app.Handle}").Code);
        var square = Find("still.png", Red);
        var (marked, about) = OneWindowTool.Run(Path.Combine(Environment.SystemDirectory, "icacls.exe"), $"\"{_tool}\" /setintegritylevel low", _folder);
        Assert.True(marked == 0, about);
        Answers((1, $"The app of the window {app.Handle} is running as administrator, or Windows will not say. Nothing was pressed."),
                     Tool($"click {app.Handle} {square.X} {square.Y}"));
        Assert.Equal("", app.End());
    }
}
