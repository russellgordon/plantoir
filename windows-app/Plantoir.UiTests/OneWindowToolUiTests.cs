using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Plantoir.Tests;

namespace Plantoir.UiTests;

/// <summary>
/// #1138: no tool can take a picture of anything but one window named by its
/// handle, and no click lands on anything but that window. Tried on a small
/// app of the test's own (<c>Subjects/one-window-subject.cs</c>), with a bright
/// magenta window over part of it and a bigger one behind it. Every wait is for
/// a line that app or the tool prints, or for Windows to say that a setting has
/// changed, never a fixed delay. Windows' Transparency effects are off in every
/// test that does not say otherwise, and are put back after it.
/// </summary>
[Collection("drives the real app")]
public sealed class OneWindowToolUiTests : IDisposable
{
    private static readonly TimeSpan Patience = DrivenApp.LongEnough;

    /// <summary>Windows' own setting, switched as Settings does it: the value, then word of it to every window. As it was, afterwards.</summary>
    private sealed class TransparencyEffects : IDisposable
    {
        private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", Value = "EnableTransparency";
        private readonly object? _before;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr first, string second, uint flags, uint milliseconds, out IntPtr result);

        public TransparencyEffects()
        {
            using (RegistryKey? settings = Registry.CurrentUser.OpenSubKey(Key)) _before = settings?.GetValue(Value);
            try { Choose(false); }
            catch { Dispose(); throw; }
        }

        /// <summary>Comes back when Windows says it is so, asked as the tool asks it.</summary>
        public void Choose(bool on)
        {
            Write(on ? 1 : 0);
            DrivenApp.Until(() => new Windows.UI.ViewManagement.UISettings().AdvancedEffectsEnabled == on,
                            $"Windows did not turn its Transparency effects {(on ? "on" : "off")}");
        }

        private static void Write(object? value)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (value is null) settings.DeleteValue(Value, throwOnMissingValue: false);
                else settings.SetValue(Value, value, RegistryValueKind.DWord);
            }
            SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "ImmersiveColorSet", 2, 2000, out _);
        }

        public void Dispose() => Write(_before);
    }

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-one-window-ui-");
    private readonly TransparencyEffects _effects = new();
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
    private static extern IntPtr GetWindow(IntPtr window, uint which);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    private record struct Edges(int Left, int Top, int Right, int Bottom);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Edges edges);

    private static Edges PlaceOf(Subject subject)
    {
        Assert.True(GetWindowRect(new IntPtr(subject.Handle), out Edges edges));
        return edges;
    }

    /// <summary>Whether Windows has one window in front of another: it is met on the way down from it.</summary>
    private static bool IsOver(long upper, long lower)
    {
        const uint next = 2;   // GW_HWNDNEXT
        for (IntPtr window = GetWindow(new IntPtr(upper), next); window != IntPtr.Zero; window = GetWindow(window, next))
            if (window.ToInt64() == lower) return true;
        return false;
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

    private (int Code, string Said) Tool(string arguments) => OneWindowTool.Run(_tool, arguments, _folder);

    public void Dispose()
    {
        _effects.Dispose();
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
        Assert.Equal(0, Tool($"still before.png {app.Handle}").Code);
        var square = Find("before.png", Red);

        Process recorder = Record("take.mp4", 4, app.Handle);
        var (code, said) = Tool($"click {app.Handle} {square.X} {square.Y}");
        Assert.True(code == 0, said);
        Assert.Equal("1", app.Next("clicked "));
        // Nothing in the window changes from here to the end: the green must still be in the file.
        Answers((0, "done, a window of subject"), Finish(recorder));

        var (looked, length) = Tool("frames take.mp4 frames.png");
        Assert.True(looked == 0, length);
        Assert.Matches(@"^length (3\.9|4\.0|4\.1)\d seconds, size \d+ by \d+$", length);
        Assert.Equal(0, Find("frames.png", Magenta).Count);
        Assert.Equal(0, Find("frames-last.png", Magenta).Count);
        Assert.True(Find("frames.png", Blue).Count > 1000, "the video does not show the window before the click");
        Assert.True(Find("frames-last.png", Green).Count > 1000, "the video's last frame is not the window's last state");

        // And with a window over it.
        Open(OverACorner);
        Answers((0, "done, a window of subject"), Finish(Record("covered.mp4", 1, app.Handle)));
        Assert.Equal(0, Tool("frames covered.mp4 covered.png").Code);
        Assert.Equal(0, Find("covered.png", Magenta).Count);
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
        var said = screen.ToDictionary(window => window.Key, window => Tool($"still {window.Key}.png {window.Value}"));
        Assert.Equal("", string.Join(" and ", screen.Keys.Where(kind => File.Exists(Path.Combine(_folder, kind + ".png"))).Select(kind => kind + " was pictured")));
        foreach (var (kind, handle) in screen)
        {
            var refused = (1, $"The handle {handle} is the desktop, the taskbar or another part of Windows, not an app's window.");
            Answers(refused, said[kind]);
            Answers(refused, Tool($"record {kind}.mp4 1 {handle}"));
            Assert.False(File.Exists(Path.Combine(_folder, kind + ".mp4")), kind + " was recorded");
            Answers(refused, Tool($"click {handle} 5 5"));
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

    private const string EffectsAreOn =
        "Windows' Transparency effects are on, so what is behind the window could show in its picture. " +
        "Turn them off in Settings, Personalization, Colors, and take it again. They can be turned on again afterwards.";

    private static (int Code, string Said) IsBehind(Subject other) =>
        (1, $"Another window, {other.Handle} of subject, is behind the window. Minimise it and take it again.");

    /// <summary>
    /// Windows paints what is behind an Acrylic window, blurred, into that
    /// window's own picture. While it does, nothing is taken; once it does not,
    /// the picture and the video have nothing of the magenta window.
    /// </summary>
    [UiFact]
    public void WhatIsBehindASeeThroughWindowIsNotInItsPictureOrItsVideo()
    {
        Build();
        Open("behind 60 40 1120 840");
        var glass = Open("acrylic 380 300 480 320");
        // Windows draws the material only in the window in use: a click makes it that.
        Answers((0, "clicked"), Tool($"click {glass.Handle} 300 300"));
        glass.Tell("use");
        glass.Next("in use");

        _effects.Choose(true);
        var still = Tool($"still on.png {glass.Handle}");
        NothingPinkIn("on.png");
        Answers((1, EffectsAreOn), still);
        Answers((1, EffectsAreOn), Tool($"record on.mp4 1 {glass.Handle}"));
        Assert.Empty(Directory.GetFiles(_folder, "on.*"));

        _effects.Choose(false);
        var (code, said) = Tool($"still glass.png {glass.Handle}");
        Assert.True(code == 0, said);
        Answers((0, "done, a window of subject"), Finish(Record("glass.mp4", 2, glass.Handle)));
        Assert.Equal(0, Tool("frames glass.mp4 frames.png").Code);
        foreach (string picture in new[] { "glass.png", "frames.png", "frames-last.png" })
        {
            NothingPinkIn(picture);
            Assert.True(Find(picture, Red).Count > 1000, $"the window's own red block is not in {picture}");
        }
    }

    /// <summary>In a picture that was made: one that was refused has nothing in it.</summary>
    private void NothingPinkIn(string picture)
    {
        if (!File.Exists(Path.Combine(_folder, picture))) return;
        int pink = Find(picture, Pinkish).Count;
        Assert.True(pink == 0, $"{pink} pixels of {picture} show the magenta window behind");
    }

    /// <summary>The setting is asked about again at every picture of a video.</summary>
    [UiFact]
    public void AVideoDuringWhichTransparencyEffectsComeOnIsNotKept()
    {
        Build();
        var app = Open(App);
        Process recorder = Record("take.mp4", 20, app.Handle);
        _effects.Choose(true);
        Answers((1, EffectsAreOn), Finish(recorder));
        Assert.False(File.Exists(Path.Combine(_folder, "take.mp4")), "the refused video was kept");
    }

    [UiFact]
    public void TheOtherWindowsAreMinimisedForATakeAndPutBackAsTheyWere()
    {
        Build();
        var behind = Open(Behind);
        var app = Open(App);
        var over = Open(OverACorner);
        var far = Open("other 1000 700 80 60");
        Edges behindWas = PlaceOf(behind), overWas = PlaceOf(over);

        var (code, said) = Tool($"still still.png {app.Handle}");
        Assert.True(code == 0, said);
        foreach (var (other, was) in new[] { (behind, behindWas), (over, overWas) })
        {
            Assert.False(IsIconic(new IntPtr(other.Handle)), "a window was left minimised");
            Assert.Equal(was, PlaceOf(other));
        }
        Assert.True(IsOver(over.Handle, app.Handle), "the window that was over the app is not over it again");
        Assert.True(IsOver(app.Handle, behind.Handle), "the window that was behind the app is not behind it again");
        // Each says what was done to it; the one that is nowhere near was left alone.
        Assert.Equal("put away|put back", Lines(behind.End()));
        Assert.Equal("put away|put back", Lines(over.End()));
        Assert.Equal("", far.End());
    }

    private static string Lines(string said) => said.Replace("\r", "").Replace('\n', '|');

    [UiFact]
    public void NothingIsTakenWhileAnotherWindowStaysBehind()
    {
        Build();
        var behind = Open(Behind.Replace("behind", "stays"));
        var app = Open(App);
        var over = Open(OverACorner);
        Answers(IsBehind(behind), Tool($"still still.png {app.Handle}"));
        Answers(IsBehind(behind), Tool($"record take.mp4 1 {app.Handle}"));
        Assert.Empty(Directory.GetFiles(_folder, "*.png").Concat(Directory.GetFiles(_folder, "*.mp4")));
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
        Assert.True(IsOver(app.Handle, late.Handle), "the late window is not behind the app, so there is nothing to try");
        Answers(IsBehind(late), Finish(recorder));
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
