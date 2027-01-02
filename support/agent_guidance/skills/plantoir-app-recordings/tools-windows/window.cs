// window: a still or a short silent video of ONE window, by its handle, on
// Windows 10 version 2004 or later. No other window is put into the picture:
// the only thing it can ask Windows for is a window, and the desktop, the
// taskbar, a minimised window and a part of a window are refused. A window made
// of Windows' Acrylic has a blur of what is behind it painted into it, and a
// picture of the window has it too. So for the take such a window is drawn
// without that material, and, as on a Mac, what is behind is cleared first: the
// other programs' windows round the window are minimised. Both are put back
// after it. If another program's window is still behind, or comes there, the
// take is refused. So is a window of an app that can paint such a blur itself,
// where the name of its kind of window tells: WinUI, Store apps, Windows
// Terminal, Avalonia.
//
// What this tool CANNOT tell, and does not say when it takes the picture: that
// an app paints such a blur itself in a window of a kind it does not know. Then
// the wallpaper, the desktop's icons with the names of their files, and another
// window of that same app can show in the blur. Look at the picture before it
// goes on a page.
//
// A take that is cut off (the program ended by force, Ctrl+C) cannot put
// anything back. So before it changes anything it writes what it will change
// into a small file beside window.exe, and the next command of that window.exe,
// whichever it is, puts that back first. After a take that was cut off, run
// "window windows processID" once, within ten minutes: later than that the
// windows are left as they are, because the person at the computer may have
// minimised them since.
//
// Usage: window windows processID              lists that app's windows
//        window still out.png handle           a picture of one of them
//        window record out.mp4 seconds handle  a video of it, with the pointer
//        window frames take.mp4 frames.png     looks at a finished video
//        window click handle x y               clicks inside it (pointer.cs)
//
// Build it, in a scratch folder that holds window.cs and pointer.cs, with the
// compiler that is part of Windows (one line):
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe -nologo -optimize+
//   -out:window.exe -lib:%WINDIR%\System32\WinMetadata
//   -r:System.Runtime.dll -r:System.Runtime.InteropServices.WindowsRuntime.dll
//   -r:System.Drawing.dll -r:Windows.Foundation.winmd -r:Windows.Graphics.winmd -r:Windows.Media.winmd
//   -r:Windows.Storage.winmd -r:Windows.System.winmd -r:Windows.UI.winmd -r:Windows.ApplicationModel.winmd
//   window.cs pointer.cs
//
// That compiler knows C# 5 only: no "$" strings, no "?.", no "out var". And it
// cannot use .NET's own "await" for what Windows does in the background: that
// part asks for a file only the Windows SDK has. Waiting, below, is used instead.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

/// <summary>A plain sentence to print in place of doing what was asked.</summary>
public sealed class Refused : Exception
{
    public Refused(string sentence) : base(sentence) { }
}

/// <summary>
/// Lets "await" wait for what Windows does in the background. Windows says when
/// it is over; asking for the results then throws whatever went wrong.
/// </summary>
public static class Waiting
{
    public static Task<T> AsTask<T>(this IAsyncOperation<T> operation)
    {
        var over = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        operation.Completed = delegate(IAsyncOperation<T> done, AsyncStatus status)
        {
            try { over.TrySetResult(done.GetResults()); }
            catch (Exception error) { over.TrySetException(error); }
        };
        return over.Task;
    }

    public static Task AsTask(this IAsyncAction action)
    {
        var over = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        action.Completed = delegate(IAsyncAction done, AsyncStatus status)
        {
            try { done.GetResults(); over.TrySetResult(true); }
            catch (Exception error) { over.TrySetException(error); }
        };
        return over.Task;
    }

    public static Task AsTask<TProgress>(this IAsyncActionWithProgress<TProgress> action)
    {
        var over = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        action.Completed = delegate(IAsyncActionWithProgress<TProgress> done, AsyncStatus status)
        {
            try { done.GetResults(); over.TrySetResult(true); }
            catch (Exception error) { over.TrySetException(error); }
        };
        return over.Task;
    }

    public static TaskAwaiter<T> GetAwaiter<T>(this IAsyncOperation<T> operation) { return operation.AsTask().GetAwaiter(); }
    public static TaskAwaiter GetAwaiter(this IAsyncAction action) { return action.AsTask().GetAwaiter(); }
}

/// <summary>What Windows says about one window, and which windows may be pictured or clicked at all.</summary>
public static class OneWindow
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Edges { public int Left, Top, Right, Bottom; }

    public delegate bool EachWindow(IntPtr window, IntPtr unused);

    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int room);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int room);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EachWindow each, IntPtr unused);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, EachWindow each, IntPtr unused);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int which);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Edges edges, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    private const uint Root = 2;              // GA_ROOT
    private const int ExtendedFrame = 9;      // DWMWA_EXTENDED_FRAME_BOUNDS
    private const int Cloaked = 14;           // DWMWA_CLOAKED

    /// <summary>Every place and size in real pixels, whatever the display's scale. Before anything else is asked.</summary>
    public static void UseRealPixels()
    {
        if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
            throw new Refused("Windows would not give places in real pixels, so nothing was done.");
    }

    /// <summary>The one rule: a window of an app, whole and showing. Anything else is refused.</summary>
    public static void MustBe(IntPtr window)
    {
        if (!IsWindow(window)) throw new Refused("There is no window with the handle " + window.ToInt64() + ".");
        if (IsWindowsOwn(window)) throw new Refused("The handle " + window.ToInt64() + " is the desktop, the taskbar or another part of Windows, not an app's window.");
        if (RootOf(window) != window) throw new Refused("The handle " + window.ToInt64() + " is a part of a window, not a window.");
        if (!IsShowing(window)) throw new Refused("The window " + window.ToInt64() + " is not showing.");
        // To Windows a minimised window still counts as showing, and a press lands on what is left of it.
        if (IsIconic(window)) throw new Refused("The window " + window.ToInt64() + " is minimised. Bring it back first. Nothing was done.");
    }

    /// <summary>
    /// The desktop ("#32769"), and every window of the program that draws the
    /// wallpaper: its icons, the taskbars, Task View and Alt+Tab, which show
    /// other apps' windows and file names. That program is File Explorer too,
    /// whose folder windows ("CabinetWClass") are an app's like any other.
    /// </summary>
    public static bool IsWindowsOwn(IntPtr window)
    {
        string kind = KindOf(window);
        return kind == "#32769" || (IsFileExplorers(window) && kind != "CabinetWClass");
    }

    /// <summary>Whether it is a window of the program that draws the wallpaper, which is File Explorer too.</summary>
    public static bool IsFileExplorers(IntPtr window)
    {
        IntPtr wallpaper = GetShellWindow();
        return wallpaper != IntPtr.Zero && ProcessOf(window) == ProcessOf(wallpaper);
    }

    /// <summary>
    /// The parts of Windows that are always on the screen. They are not counted
    /// as being behind a window; File Explorer's own dialogs (copying, a file's
    /// properties) are, like any other program's window.
    /// </summary>
    public static bool IsWallpaperOrTaskbar(IntPtr window)
    {
        string kind = KindOf(window);
        return IsFileExplorers(window) && (kind == "Progman" || kind == "WorkerW" || kind == "Shell_TrayWnd" || kind == "Shell_SecondaryTrayWnd");
    }

    /// <summary>The name its program gave this kind of window.</summary>
    public static string KindOf(IntPtr window)
    {
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    public static bool HasATitleBar(IntPtr window)
    {
        const int style = -16, titleBar = 0xC00000;   // GWL_STYLE, WS_CAPTION
        return (GetWindowLong(window, style) & titleBar) == titleBar;
    }

    /// <summary>
    /// Whether Windows' newer way of drawing apps is used in the window: WinUI, a
    /// Store app, or a part drawn so inside another app, as in Windows Terminal;
    /// or Avalonia, which draws with the same part of Windows. Such an app can
    /// paint a blur of what is behind it itself, its menus too, and Windows has
    /// no question whose answer says that it does (attribute 17, which asks for
    /// it, can be set and not read). So the names of the kinds are all there is.
    /// </summary>
    public static bool IsDrawnTheNewerWay(IntPtr window)
    {
        bool isFound = IsOfTheNewerWay(KindOf(window));
        EachWindow each = delegate(IntPtr part, IntPtr unused) { isFound = isFound || IsOfTheNewerWay(KindOf(part)); return !isFound; };
        if (!isFound) EnumChildWindows(window, each, IntPtr.Zero);
        GC.KeepAlive(each);
        return isFound;
    }

    private static bool IsOfTheNewerWay(string kind)
    {
        foreach (string beginning in new[] { "WinUIDesktop", "Microsoft.UI.", "Windows.UI.", "Xaml", "ApplicationFrame", "Avalonia-" })
            if (kind.StartsWith(beginning, StringComparison.Ordinal)) return true;
        return false;
    }

    public static IntPtr RootOf(IntPtr window) { return GetAncestor(window, Root); }

    /// <summary>The window a dialog belongs to, or none.</summary>
    public static IntPtr OwnerOf(IntPtr window) { return GetWindow(window, 4); }   // GW_OWNER

    /// <summary>Whether a window is another one's dialog, or a dialog of its dialog.</summary>
    public static bool BelongsTo(IntPtr window, IntPtr other)
    {
        for (IntPtr owner = OwnerOf(window); owner != IntPtr.Zero; owner = OwnerOf(owner))
            if (owner == other) return true;
        return false;
    }

    /// <summary>Kept by Windows in front of every window that is not.</summary>
    public static bool IsAlwaysInFront(IntPtr window) { return (GetWindowLong(window, -20) & 0x8) != 0; }   // GWL_EXSTYLE, WS_EX_TOPMOST

    public static bool IsMinimised(IntPtr window) { return IsIconic(window); }

    public static bool IsShowing(IntPtr window)
    {
        int cloaked;
        if (DwmGetWindowAttribute(window, Cloaked, out cloaked, sizeof(int)) != 0) cloaked = 0;
        return IsWindowVisible(window) && cloaked == 0;
    }

    /// <summary>Where the window's picture is on the screen: its edges as drawn, without the unseen border a mouse can drag.</summary>
    public static Edges FrameOf(IntPtr window)
    {
        Edges edges;
        Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(window, ExtendedFrame, out edges, Marshal.SizeOf(typeof(Edges))));
        return edges;
    }

    public static uint ProcessOf(IntPtr window)
    {
        uint process;
        GetWindowThreadProcessId(window, out process);
        return process;
    }

    /// <summary>When a program was started, or 0 if Windows will not say. With its number this tells one run of a program from every other.</summary>
    public static long StartOf(uint process)
    {
        try { using (Process program = Process.GetProcessById((int)process)) return program.StartTime.ToUniversalTime().Ticks; }
        catch (Exception) { return 0; }
    }

    /// <summary>The name of the program a window belongs to. Never its title: a title can hold a person's name.</summary>
    public static string AppOf(IntPtr window)
    {
        try { using (Process process = Process.GetProcessById((int)ProcessOf(window))) return process.ProcessName; }
        // One that has just ended, or is ending, has no name to give.
        catch (Exception) { return "another program"; }
    }

    /// <summary>Every window on the screen, the one in front first.</summary>
    public static List<IntPtr> FrontToBack()
    {
        var windows = new List<IntPtr>();
        EachWindow each = delegate(IntPtr window, IntPtr unused) { windows.Add(window); return true; };
        EnumWindows(each, IntPtr.Zero);
        GC.KeepAlive(each);
        return windows;
    }

    /// <summary>The shadow Windows itself draws under a menu: a window of its own to Windows, with nothing in it.</summary>
    public static bool IsAShadow(IntPtr window)
    {
        return KindOf(window) == "SysShadow";
    }

    /// <summary>Whether any of the window is in a part of the screen. One that has just closed is not; one Windows will not place is taken to be.</summary>
    public static bool ReachesInto(IntPtr window, Edges part)
    {
        Edges edges;
        if (DwmGetWindowAttribute(window, ExtendedFrame, out edges, Marshal.SizeOf(typeof(Edges))) != 0) return IsWindow(window);
        return Math.Max(edges.Left, part.Left) < Math.Min(edges.Right, part.Right) && Math.Max(edges.Top, part.Top) < Math.Min(edges.Bottom, part.Bottom);
    }

    public static int List(uint process)
    {
        int listed = 0;
        foreach (IntPtr window in FrontToBack())
        {
            if (ProcessOf(window) != process || !IsShowing(window) || IsWindowsOwn(window)) continue;
            Edges edges = FrameOf(window);
            if (edges.Right <= edges.Left || edges.Bottom <= edges.Top) continue;
            var title = new StringBuilder(512);
            GetWindowText(window, title, title.Capacity);
            Console.WriteLine("window " + window.ToInt64() + ": at " + edges.Left + ", " + edges.Top +
                              ", size " + (edges.Right - edges.Left) + " by " + (edges.Bottom - edges.Top) + ", title \"" + title + "\"");
            listed++;
        }
        if (listed == 0) throw new Refused("The process " + process + " has no window showing.");
        return 0;
    }
}

/// <summary>One window as it was before a take.</summary>
public sealed class WindowBefore
{
    public IntPtr Window;
    public uint Process;
    public long Started;
    public bool IsAlwaysInFront, WasMaximised;
    public bool IsPutAside;   // it is one of those minimised for the take

    /// <summary>Windows gives a closed window's handle out again: it is this window only while it belongs to the same run of the same program.</summary>
    public bool IsStillThere { get { return OneWindow.ProcessOf(Window) == Process && OneWindow.StartOf(Process) == Started; } }

    public bool IsOnTheScreen { get { return IsStillThere && OneWindow.IsShowing(Window) && !OneWindow.IsMinimised(Window); } }
}

/// <summary>
/// The windows as they were before a take, and the way back to that: which were
/// on the screen, the one in front first, which of them are minimised for the
/// take, and whether the named window is Acrylic. Only the thread that takes
/// the picture uses it. All of it is in a file too, for as long as it is needed:
/// if the take is cut off, the next command of the tool puts things back from
/// there. The take holds the file open, so that no other command touches it
/// while the take goes on; Windows lets go of it when the program ends, however
/// it ends.
/// </summary>
public sealed class BeforeTheTake
{
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private const int Material = 38;              // DWMWA_SYSTEMBACKDROP_TYPE
    private const int Plain = 1, Acrylic = 3;     // DWMSBT_NONE, DWMSBT_TRANSIENTWINDOW

    private readonly List<WindowBefore> order = new List<WindowBefore>();   // the one in front first
    private readonly IntPtr inUse = GetForegroundWindow();
    private const string FileBeginning = "window-take-", FileEnding = ".txt", LastLine = "all";

    /// <summary>Past this the windows of a take that was cut off are left: a take is at most a minute and a half, and one that is minimised so much later may have been minimised by the person at the computer.</summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(10);

    private WindowBefore acrylic;   // the named window, if it is that
    private FileStream file;        // null when there is nothing to put back

    /// <summary>Looks, and writes the file. Changes no window.</summary>
    public BeforeTheTake(IntPtr window, List<IntPtr> toPutAside)
    {
        foreach (IntPtr one in OneWindow.FrontToBack())
        {
            if (!OneWindow.IsShowing(one) || OneWindow.IsMinimised(one)) continue;
            order.Add(AsItIs(one));
            order[order.Count - 1].IsPutAside = toPutAside.Contains(one);
        }
        if (IsAcrylic(window)) acrylic = AsItIs(window);
        if (acrylic != null || toPutAside.Count > 0) WriteItDown();
    }

    /// <summary>The time, then a line for each window: numbers only, never a title, which can hold a person's name.</summary>
    private void WriteItDown()
    {
        var text = new StringBuilder("at ").Append(DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
        foreach (WindowBefore one in order) text.Append("window ").Append(LineFor(one)).Append('\n');
        if (acrylic != null) text.Append("acrylic ").Append(LineFor(acrylic)).Append('\n');
        byte[] bytes = Encoding.ASCII.GetBytes(text.Append(LastLine).ToString());
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileBeginning + Guid.NewGuid().ToString("N") + FileEnding);
        file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        file.Write(bytes, 0, bytes.Length);
        file.Flush(true);
    }

    private static string LineFor(WindowBefore one)
    {
        return string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4} {5}", one.Window.ToInt64(), one.Process, one.Started,
                             one.IsAlwaysInFront ? 1 : 0, one.WasMaximised ? 1 : 0, one.IsPutAside ? 1 : 0);
    }

    /// <summary>What a take that was cut off wrote down.</summary>
    private BeforeTheTake(FileStream left)
    {
        file = left;
        string[] lines = new StreamReader(left, Encoding.ASCII).ReadToEnd().Split('\n');
        // Without its last line it was cut off while this was written, and no window had been changed.
        if (lines[lines.Length - 1] != LastLine) return;
        long written = 0;
        foreach (string line in lines)
        {
            string[] parts = line.Split(' ');
            if (parts.Length == 2 && parts[0] == "at") written = long.Parse(parts[1], CultureInfo.InvariantCulture);
            if (parts.Length != 7) continue;
            var one = new WindowBefore
            {
                Window = new IntPtr(long.Parse(parts[1], CultureInfo.InvariantCulture)), Process = uint.Parse(parts[2], CultureInfo.InvariantCulture),
                Started = long.Parse(parts[3], CultureInfo.InvariantCulture), IsAlwaysInFront = parts[4] == "1", WasMaximised = parts[5] == "1", IsPutAside = parts[6] == "1",
            };
            if (parts[0] == "acrylic") acrylic = one; else order.Add(one);
        }
        // The material is put back however late: nobody but the tool takes it off.
        if (DateTime.UtcNow.Ticks - written > LongestWait.Ticks) order.Clear();
    }

    /// <summary>Puts back what a take that was cut off had changed. Nothing is done for one that is still going: its file cannot be opened.</summary>
    public static void PutBackWhatWasLeft()
    {
        foreach (string path in Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, FileBeginning + "*" + FileEnding))
        {
            FileStream left;
            try { left = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            // Said first, and the command that was asked for is then done, and ends as it ends: a click that was made must not look like one that was not.
            foreach (Refused wrong in new BeforeTheTake(left).PutBack()) Console.WriteLine(wrong.Message);
        }
    }

    /// <summary>Lets go of the file. It is emptied first: a command that opens it between this and its removal finds nothing to do.</summary>
    private void Forget()
    {
        if (file == null) return;
        file.SetLength(0);
        file.Dispose();
        try { File.Delete(file.Name); }
        catch (IOException) { }                   // another command has it, and removes it
        catch (UnauthorizedAccessException) { }
        file = null;
    }

    private static WindowBefore AsItIs(IntPtr window)
    {
        uint process = OneWindow.ProcessOf(window);
        return new WindowBefore { Window = window, Process = process, Started = OneWindow.StartOf(process), IsAlwaysInFront = OneWindow.IsAlwaysInFront(window), WasMaximised = IsZoomed(window) };
    }

    /// <summary>A Windows that does not know the question has no such material.</summary>
    public static bool IsAcrylic(IntPtr window) { return Reads(window, Acrylic); }

    private static bool Reads(IntPtr window, int wanted)
    {
        int material;
        return DwmGetWindowAttribute(window, Material, out material, sizeof(int)) == 0 && material == wanted;
    }

    /// <summary>False if Windows would not.</summary>
    public static bool DrawPlain(IntPtr window)
    {
        int plain = Plain;
        return DwmSetWindowAttribute(window, Material, ref plain, sizeof(int)) == 0;
    }

    /// <summary>Each is asked and waited for. One that does not answer is left alone, and the take is refused if it is behind.</summary>
    public void PutAside()
    {
        const int minimisedAndNotInUse = 7;   // SW_SHOWMINNOACTIVE
        foreach (WindowBefore one in order)
            if (one.IsPutAside && !IsHungAppWindow(one.Window)) ShowWindow(one.Window, minimisedAndNotInUse);
    }

    /// <summary>
    /// Everything as it was: each window's size and place, the windows it was
    /// behind, and the named window's material; and the one in use, if Windows
    /// allows it. What could not be put back is in the answer, a sentence each.
    /// </summary>
    public List<Refused> PutBack()
    {
        // "In its most recent size and position": a maximised window comes back maximised, and is not put in use,
        // as SW_RESTORE (9) would put it, after which Windows does not let the tool put the earlier one in use again.
        const int asItWasAndNotInUse = 4;                                      // SW_SHOWNOACTIVATE
        var wrong = new List<Refused>();
        var back = new List<WindowBefore>();
        foreach (WindowBefore one in order)
        {
            // One that the person at the computer has brought back already, or that has closed, is left.
            if (!one.IsPutAside || !one.IsStillThere || !OneWindow.IsMinimised(one.Window)) continue;
            if (!IsHungAppWindow(one.Window)) ShowWindow(one.Window, asItWasAndNotInUse);
            if (OneWindow.IsMinimised(one.Window)) wrong.Add(NotAsItWas(one));
            else back.Add(one);
        }
        // Needed only if the window in use was itself one of those minimised. Before the order is put right: a window
        // that is put in use comes forward. Asked for, not promised: Windows lets a program do this only in a few cases
        // (it is in use itself, or the one in use started it), and a tool that an assistant runs is seldom in one of
        // them. The windows are in their places all the same.
        if (back.Count > 0 && inUse != IntPtr.Zero && GetForegroundWindow() != inUse) SetForegroundWindow(inUse);
        foreach (WindowBefore one in PutInOrder(back)) wrong.Add(NotAsItWas(one));
        // If its app has chosen another material meanwhile, that one stays.
        int material = Acrylic;
        if (acrylic != null && acrylic.IsStillThere && Reads(acrylic.Window, Plain) && DwmSetWindowAttribute(acrylic.Window, Material, ref material, sizeof(int)) != 0)
            wrong.Add(new Refused("The window " + acrylic.Window.ToInt64() + " did not get its see-through background back. Close its app and open it again."));
        Forget();
        return wrong;
    }

    private static Refused NotAsItWas(WindowBefore one)
    {
        return new Refused("The window " + one.Window.ToInt64() + " of " + OneWindow.AppOf(one.Window) + " is not back where it was. Bring it back by hand.");
    }

    /// <summary>
    /// Puts each of them right behind the window it was behind, the one in front
    /// first, so that the window each goes behind is in its own place by then.
    /// Comes back with those that are not where they were: looked at, not assumed.
    /// </summary>
    private List<WindowBefore> PutInOrder(List<WindowBefore> back)
    {
        var wrong = new List<WindowBefore>();
        var infront = new List<IntPtr>();
        foreach (WindowBefore one in back)
        {
            IntPtr after = InFrontOf(one);
            infront.Add(after);
            if (!PutBehind(one.Window, after)) wrong.Add(one);
        }
        List<IntPtr> now = OneWindow.FrontToBack();
        int last = -1;
        for (int i = 0; i < back.Count; i++)
        {
            int place = now.IndexOf(back[i].Window);
            if (place < 0) continue;   // it has closed
            bool isRight = place > last && place > now.IndexOf(infront[i]) && OneWindow.IsAlwaysInFront(back[i].Window) == back[i].IsAlwaysInFront &&
                           (!back[i].WasMaximised || IsZoomed(back[i].Window));
            if (!isRight && !wrong.Contains(back[i])) wrong.Add(back[i]);
            last = Math.Max(last, place);
        }
        return wrong;
    }

    /// <summary>
    /// What a window goes right behind: the nearest that was in front of it and is
    /// on the screen now. Not one of its own dialogs, which move with it; and not
    /// one that Windows keeps in front of all others, unless this one is too:
    /// Windows makes a window one of those if any of them is then behind it, and
    /// its list of windows leaves some of its own out, so that cannot be looked up.
    /// None: it was the first of all those that are not kept in front.
    /// </summary>
    private IntPtr InFrontOf(WindowBefore one)
    {
        for (int i = order.IndexOf(one) - 1; i >= 0; i--)
        {
            WindowBefore next = order[i];
            if (next.IsAlwaysInFront == one.IsAlwaysInFront && next.IsOnTheScreen && OneWindow.IsAlwaysInFront(next.Window) == one.IsAlwaysInFront &&
                !OneWindow.BelongsTo(next.Window, one.Window)) return next.Window;
        }
        return one.IsAlwaysInFront ? KeptInFront : IntPtr.Zero;   // it was the first of all
    }

    private static readonly IntPtr KeptInFront = new IntPtr(-1), NotKeptInFront = new IntPtr(-2);   // HWND_TOPMOST, HWND_NOTOPMOST

    /// <summary>Right behind another; or, behind none, in front of all that are not kept in front. False if Windows would not.</summary>
    private static bool PutBehind(IntPtr window, IntPtr after)
    {
        const uint sameSize = 0x1, samePlace = 0x2, leaveInUse = 0x10;         // SWP_NOSIZE, SWP_NOMOVE, SWP_NOACTIVATE
        const uint orderOnly = sameSize | samePlace | leaveInUse;
        if (after != IntPtr.Zero) return SetWindowPos(window, after, 0, 0, 0, 0, orderOnly);
        if (IsFirstOfTheOthers(window)) return true;
        // Only a window that was kept in front goes, when it no longer is, to the front of those that are not.
        return SetWindowPos(window, KeptInFront, 0, 0, 0, 0, orderOnly) && SetWindowPos(window, NotKeptInFront, 0, 0, 0, 0, orderOnly);
    }

    /// <summary>Whether it is in front of every window on the screen that is not kept in front, but for its own dialogs.</summary>
    private static bool IsFirstOfTheOthers(IntPtr window)
    {
        if (OneWindow.IsAlwaysInFront(window)) return false;
        foreach (IntPtr next in OneWindow.FrontToBack())
        {
            if (next == window) return true;
            if (!OneWindow.IsAlwaysInFront(next) && OneWindow.IsShowing(next) && !OneWindow.IsMinimised(next) && !OneWindow.BelongsTo(next, window)) return false;
        }
        return false;
    }
}

/// <summary>
/// Keeps what is behind the named window out of its picture. Windows paints a
/// blur of whatever lies behind an Acrylic window into that window itself, and a
/// picture of the window has the blur too. Measured on Windows 11, 2027-01-02: a
/// plain window right behind it did not stop that, nor did turning Transparency
/// effects off; taking the material off the window did. So that is done for the
/// take. No other program's window is left behind either, in case a window is
/// see-through in a way it cannot be asked about; and a window whose app is known
/// to be able to paint the blur itself is refused before anything is done. The
/// wallpaper and the desktop's icons stay where they are.
/// </summary>
public sealed class ClearBehind : IDisposable
{
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint otherwise);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int which, out uint across, out uint down);

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();

    private const int Reach = 100;   // points past each edge, at the display's own scale: a blur draws on what is just past the edge too

    private readonly IntPtr window;
    private readonly OneWindow.Edges frame, around;
    private BeforeTheTake before;   // only the thread that takes the picture uses it

    /// <summary>Comes back when nothing is behind the window; or is refused, and every window is as it was.</summary>
    public ClearBehind(IntPtr window)
    {
        this.window = window;
        MustNotPaintABlurItself();
        frame = OneWindow.FrameOf(window);
        uint across, down;
        Marshal.ThrowExceptionForHR(GetDpiForMonitor(MonitorFromWindow(window, 2), 0, out across, out down));
        int reach = (int)(Reach * across / 96);
        around = new OneWindow.Edges { Left = frame.Left - reach, Top = frame.Top - reach, Right = frame.Right + reach, Bottom = frame.Bottom + reach };
        before = new BeforeTheTake(window, WhatToPutAside());
        try
        {
            DrawPlain();
            before.PutAside();
            MustBeClear();
        }
        catch (Exception) { Dispose(); throw; }
    }

    private void MustNotPaintABlurItself()
    {
        if (OneWindow.IsDrawnTheNewerWay(window))
            throw new Refused("What is behind the window " + window.ToInt64() + " may show through it, and there is no way to be sure. No picture was kept.");
    }

    private Refused ShowsThrough()
    {
        return new Refused("What is behind the window " + window.ToInt64() + " shows through it, and Windows would not stop that. No picture was kept.");
    }

    private void DrawPlain()
    {
        if (!BeforeTheTake.IsAcrylic(window)) return;
        if (!BeforeTheTake.DrawPlain(window)) throw ShowsThrough();
        // Drawn so on the screen before the capture starts: once for the window, and once more for what lies over it.
        Marshal.ThrowExceptionForHR(DwmFlush());
        Marshal.ThrowExceptionForHR(DwmFlush());
    }

    /// <summary>A window of another program that reaches into the place round the named one. The same program's own windows are left.</summary>
    private bool IsAnothersAndNear(IntPtr other)
    {
        return OneWindow.ProcessOf(other) != OneWindow.ProcessOf(window) && OneWindow.IsShowing(other) && !OneWindow.IsMinimised(other) &&
               !OneWindow.IsWallpaperOrTaskbar(other) && !OneWindow.IsAShadow(other) && OneWindow.ReachesInto(other, around);
    }

    /// <summary>
    /// The other programs' windows round this one. Those in front of it too: a
    /// click during a video brings the window forward past them, and they are
    /// then behind it.
    /// </summary>
    private List<IntPtr> WhatToPutAside()
    {
        var found = new List<IntPtr>();
        foreach (IntPtr other in OneWindow.FrontToBack())
        {
            if (!IsAnothersAndNear(other)) continue;
            // File Explorer has parts of Windows among its windows: only what a person could minimise is.
            if (OneWindow.IsFileExplorers(other) && !OneWindow.HasATitleBar(other)) continue;
            // A dialog goes, and comes back, with the window it belongs to.
            IntPtr whole = other;
            for (IntPtr owner = OneWindow.OwnerOf(whole); owner != IntPtr.Zero && owner != window && OneWindow.IsShowing(owner) && !OneWindow.IsMinimised(owner); owner = OneWindow.OwnerOf(owner))
                whole = owner;
            if (!found.Contains(whole)) found.Add(whole);
        }
        return found;
    }

    /// <summary>The window is where it was, nothing of another program is behind it, and it is not Acrylic.</summary>
    public void MustBeClear()
    {
        OneWindow.MustBe(window);
        MustNotPaintABlurItself();
        if (BeforeTheTake.IsAcrylic(window)) throw ShowsThrough();   // its app has put it back
        OneWindow.Edges now = OneWindow.FrameOf(window);
        if (now.Right - now.Left != frame.Right - frame.Left || now.Bottom - now.Top != frame.Bottom - frame.Top) throw WindowFrames.ChangedSize();
        if (now.Left != frame.Left || now.Top != frame.Top) throw new Refused("The window moved while its picture was being taken. Take it again.");
        bool isPastTheWindow = false;
        foreach (IntPtr next in OneWindow.FrontToBack())
        {
            if (next == window) { isPastTheWindow = true; continue; }
            if (isPastTheWindow && IsAnothersAndNear(next))
                throw new Refused("Another window, " + next.ToInt64() + " of " + OneWindow.AppOf(next) + ", is behind the window. Minimise it and take it again.");
        }
    }

    /// <summary>Everything as it was. What could not be put back is said at the end, and then the tool does not end as if all were well.</summary>
    public void Dispose()
    {
        if (before == null) return;
        foreach (Refused wrong in before.PutBack()) Program.SayWhatIsNotBack(wrong);
        before = null;
    }
}

/// <summary>
/// One window's frames, as Windows sends them: the newest is kept, and copied
/// out on request. Frames arrive on a thread of Windows' own, so every field
/// that changes while they do is read and written under the one lock. "clear" is
/// set once, before the capture is started and so before there is such a thread.
/// </summary>
public sealed class WindowFrames : IDisposable
{
    /// <summary>The one way in. Windows' interface has a second method, for a whole display: it is left out here, so it cannot be called.</summary>
    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IItemOfAWindow
    {
        IntPtr CreateForWindow([In] IntPtr window, [In] ref Guid kind);
    }

    /// <summary>ID3D11Multithread: the capture, the copying and the video's encoder share one device.</summary>
    [ComImport, Guid("9B7E4E00-342C-4106-A19F-4F2704F689F0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISharedByThreads
    {
        [PreserveSig] void Enter();
        [PreserveSig] void Leave();
        [PreserveSig] int SetMultithreadProtected(int protect);
    }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels, uint levelCount,
                                                uint version, out IntPtr device, out int level, out IntPtr context);

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr device);

    private readonly object gate = new object();
    private readonly TaskCompletionSource<bool> first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly IDirect3DDevice device;
    private readonly GraphicsCaptureItem item;
    private readonly SizeInt32 size;
    private readonly Direct3D11CaptureFramePool pool;
    private readonly GraphicsCaptureSession session;
    private readonly IntPtr window;
    private ClearBehind clear;
    private string unfit;   // why the take cannot be kept
    private Direct3D11CaptureFrame newest;
    private bool changedSize, ended;

    public int Width { get { return size.Width; } }
    public int Height { get { return size.Height; } }

    public WindowFrames(IntPtr window, bool withThePointer)
    {
        if (!GraphicsCaptureSession.IsSupported()) throw new Refused("This computer cannot take a picture of a window.");
        this.window = window;
        item = ItemFor(window);
        size = item.Size;
        device = MakeDevice();
        pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, size);
        session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = withThePointer;
        LeaveOutTheYellowEdge(session);
        pool.FrameArrived += Arrived;
    }

    private static GraphicsCaptureItem ItemFor(IntPtr window)
    {
        OneWindow.MustBe(window);
        var items = (IItemOfAWindow)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        Guid kind = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");   // IGraphicsCaptureItem
        IntPtr pointer = items.CreateForWindow(window, ref kind);
        try { return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(pointer); }
        finally { Marshal.Release(pointer); }
    }

    /// <summary>
    /// Windows 11 can leave out the yellow edge it draws round a window being
    /// captured. Asked for only where there is such a setting, and never by
    /// putting a question to the person at the computer.
    /// </summary>
    private static void LeaveOutTheYellowEdge(GraphicsCaptureSession session)
    {
        PropertyInfo edge = typeof(GraphicsCaptureSession).GetProperty("IsBorderRequired");
        if (edge == null) return;
        try { edge.SetValue(session, false, null); }
        catch (TargetInvocationException) { Console.WriteLine("Windows keeps its yellow edge round the window."); }
    }

    private static IDirect3DDevice MakeDevice()
    {
        const int graphicsCard = 1, software = 5;
        const uint bgra = 0x20, video = 0x800, version = 7;
        IntPtr made, context, wrapped;
        int level;
        int result = D3D11CreateDevice(IntPtr.Zero, graphicsCard, IntPtr.Zero, bgra | video, IntPtr.Zero, 0, version, out made, out level, out context);
        if (result < 0)
            result = D3D11CreateDevice(IntPtr.Zero, software, IntPtr.Zero, bgra, IntPtr.Zero, 0, version, out made, out level, out context);
        Marshal.ThrowExceptionForHR(result);
        Marshal.Release(context);
        try
        {
            ((ISharedByThreads)Marshal.GetObjectForIUnknown(made)).SetMultithreadProtected(1);
            Guid dxgiKind = new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");   // IDXGIDevice
            IntPtr dxgi;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(made, ref dxgiKind, out dxgi));
            try { Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out wrapped)); }
            finally { Marshal.Release(dxgi); }
        }
        finally { Marshal.Release(made); }
        try { return (IDirect3DDevice)Marshal.GetObjectForIUnknown(wrapped); }
        finally { Marshal.Release(wrapped); }
    }

    private void Arrived(Direct3D11CaptureFramePool sender, object unused)
    {
        lock (gate)
        {
            if (ended) return;
            Direct3D11CaptureFrame frame = sender.TryGetNextFrame();
            if (frame == null) return;
            // Asked as each picture comes, so that one drawn with another window behind it is never used.
            try { clear.MustBeClear(); }
            catch (Exception error) { if (unfit == null) unfit = error.Message; }
            if (frame.ContentSize.Width != size.Width || frame.ContentSize.Height != size.Height)
            {
                // What lies past a smaller window's edge is undefined: such a frame is never used.
                changedSize = true;
                frame.Dispose();
            }
            else
            {
                if (newest != null) newest.Dispose();
                newest = frame;
            }
        }
        first.TrySetResult(true);
    }

    /// <summary>Starts, and comes back when the window's first picture is here.</summary>
    public async Task Start()
    {
        clear = new ClearBehind(window);
        // A place to click is read off a picture: it must be as big as the window the click is measured in.
        OneWindow.Edges edges = OneWindow.FrameOf(window);
        if (edges.Right - edges.Left != Width || edges.Bottom - edges.Top != Height)
            throw new Refused("The picture is " + Width + " by " + Height + " and the window is " + (edges.Right - edges.Left) + " by " +
                              (edges.Bottom - edges.Top) + ". Make the window smaller than the screen and take it again.");
        session.StartCapture();
        if (await Task.WhenAny(first.Task, Task.Delay(TimeSpan.FromSeconds(3))) != first.Task)
            throw new Refused("The window sent no picture in 3 seconds.");
    }

    public static Refused ChangedSize() { return new Refused("The window changed size while its picture was being taken. Take it again."); }

    private Direct3D11CaptureFrame Newest()
    {
        if (unfit != null) throw new Refused(unfit);
        clear.MustBeClear();
        if (changedSize) throw ChangedSize();
        return newest;
    }

    /// <summary>The window as it is now, with its own see-through corners.</summary>
    public SoftwareBitmap Still()
    {
        lock (gate)
            return SoftwareBitmap.CreateCopyFromSurfaceAsync(Newest().Surface, BitmapAlphaMode.Premultiplied).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>The window as it is now, in a surface of its own for the video's encoder.</summary>
    public VideoFrame ForAVideo(int width, int height)
    {
        // The wrapper round the newest frame is not closed here: the frame itself is, when the next one comes.
        VideoFrame copy = VideoFrame.CreateAsDirect3D11SurfaceBacked(DirectXPixelFormat.B8G8R8A8UIntNormalized, width, height, device);
        var whole = new BitmapBounds { X = 0, Y = 0, Width = (uint)width, Height = (uint)height };
        lock (gate)
            VideoFrame.CreateWithDirect3D11Surface(Newest().Surface).CopyToAsync(copy, whole, whole).AsTask().GetAwaiter().GetResult();
        return copy;
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (ended) return;
            ended = true;
            if (newest != null) newest.Dispose();
            newest = null;
        }
        // Outside the lock: Windows may wait here for a frame that is arriving.
        try
        {
            session.Dispose();
            pool.Dispose();
        }
        finally { if (clear != null) clear.Dispose(); }
    }
}

/// <summary>A video of one window, thirty pictures a second, with no sound: there is no sound in it to begin with.</summary>
public static class Recording
{
    private const int PicturesASecond = 30;

    /// <summary>
    /// An assistant's command is ended by force after a time of its own: two
    /// minutes in Claude Code unless it asks for longer (code.claude.com/docs/en/env-vars,
    /// BASH_DEFAULT_TIMEOUT_MS). A take may also wait 3 seconds for its first
    /// picture and 10 for its file, so this leaves a quarter of a minute over.
    /// </summary>
    private const int LongestVideo = 90;

    public static async Task<int> Make(string path, double seconds, IntPtr window)
    {
        if (seconds < 1 || seconds > LongestVideo) throw new Refused("A video is from 1 to 90 seconds long.");
        int count = Math.Max(1, (int)Math.Round(seconds * PicturesASecond));
        string wrong = null, app = null;
        StorageFile file = null;
        try
        {
            using (var frames = new WindowFrames(window, true))
            {
                // Asked now: a window that has closed belongs to no app.
                app = OneWindow.AppOf(window);
                await frames.Start();
                // Made only now: a window that was refused leaves no empty file behind.
                file = await NewFile(path);
                using (IRandomAccessStream stream = await file.OpenAsync(FileAccessMode.ReadWrite))
                    wrong = await Write(frames, count, stream);
            }
        }
        catch (Exception error) { wrong = error.Message; }
        if (wrong == null)
        {
            Console.WriteLine("done, a window of " + app);
            return 0;
        }
        if (file != null)
        {
            try { await file.DeleteAsync(StorageDeleteOption.PermanentDelete); }
            catch (Exception) { wrong += " Part of it is left in " + file.Path + "."; }
        }
        throw new Refused(Program.OneLine(wrong));
    }

    private static async Task<StorageFile> NewFile(string path)
    {
        string whole = Path.GetFullPath(path);
        Program.MustBeNew(whole);
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(whole));
        return await folder.CreateFileAsync(Path.GetFileName(whole), CreationCollisionOption.FailIfExists);
    }

    /// <summary>Null when the file is finished, or what went wrong.</summary>
    private static async Task<string> Write(WindowFrames frames, int count, IRandomAccessStream stream)
    {
        // An encoder wants even sides: an odd window loses its last row or column.
        int width = frames.Width & ~1, height = frames.Height & ~1;
        VideoEncodingProperties picture = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)width, (uint)height);
        picture.FrameRate.Numerator = PicturesASecond;
        picture.FrameRate.Denominator = 1;
        var source = new MediaStreamSource(new VideoStreamDescriptor(picture));
        source.BufferTime = TimeSpan.Zero;

        MediaEncodingProfile profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio = null;
        profile.Video.Width = (uint)width;
        profile.Video.Height = (uint)height;
        profile.Video.FrameRate.Numerator = PicturesASecond;
        profile.Video.FrameRate.Denominator = 1;

        var take = new Take(frames, count, width, height);
        source.Starting += delegate(MediaStreamSource sender, MediaStreamSourceStartingEventArgs arguments)
        {
            arguments.Request.SetActualStartPosition(TimeSpan.Zero);
        };
        source.SampleRequested += async delegate(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs arguments)
        {
            MediaStreamSourceSampleRequestDeferral later = arguments.Request.GetDeferral();
            arguments.Request.Sample = await take.Next();
            later.Complete();
        };

        PrepareTranscodeResult prepared = await new MediaTranscoder().PrepareMediaStreamSourceTranscodeAsync(source, stream, profile);
        if (!prepared.CanTranscode) return "Windows cannot make a video of this window: " + prepared.FailureReason + ".";
        Task finished = prepared.TranscodeAsync().AsTask();
        // Never for ever: ten seconds past the video's own length.
        if (await Task.WhenAny(finished, Task.Delay(TimeSpan.FromSeconds(10 + (double)count / PicturesASecond))) != finished)
            return "The file was not finished 10 seconds after the recording stopped.";
        if (take.Wrong != null) return take.Wrong;
        await finished;
        return null;
    }

    /// <summary>
    /// Gives the encoder the window's picture as it is at each thirtieth of a
    /// second, the same one again when nothing has changed: so the last state
    /// is in the file however long it stood still. The encoder asks for one
    /// picture at a time.
    /// </summary>
    private sealed class Take
    {
        private readonly WindowFrames frames;
        private readonly int count, width, height;
        private readonly Stopwatch clock = new Stopwatch();
        private int next;
        private volatile string wrong;

        public Take(WindowFrames frames, int count, int width, int height)
        {
            this.frames = frames;
            this.count = count;
            this.width = width;
            this.height = height;
        }

        public string Wrong { get { return wrong; } }

        /// <summary>The next picture, or null when the video is over.</summary>
        public async Task<MediaStreamSample> Next()
        {
            try
            {
                if (next >= count) return null;
                if (!clock.IsRunning)
                {
                    clock.Start();
                    Console.WriteLine("recording");
                }
                // Pictures the computer had no time for are left out, and the last one never is.
                int number = Math.Min(count - 1, Math.Max(next, (int)(clock.Elapsed.TotalSeconds * PicturesASecond)));
                TimeSpan at = TimeSpan.FromSeconds((double)number / PicturesASecond);
                // The video's own pace: this is what makes a second of it last a second.
                TimeSpan early = at - clock.Elapsed;
                if (early > TimeSpan.Zero) await Task.Delay(early);
                next = number + 1;
                VideoFrame copy = frames.ForAVideo(width, height);
                MediaStreamSample sample = MediaStreamSample.CreateFromDirect3D11Surface(copy.Direct3DSurface, at);
                sample.Duration = TimeSpan.FromSeconds(1.0 / PicturesASecond);
                sample.Processed += delegate(MediaStreamSample sender, object unused) { copy.Dispose(); };
                return sample;
            }
            catch (Exception error)
            {
                wrong = error.Message;
                return null;
            }
        }
    }
}

/// <summary>A finished video, read back from its file.</summary>
public static class FinishedVideo
{
    /// <summary>Its length and size, six of its frames side by side, and its last frame whole beside them as frames-last.png.</summary>
    public static async Task<int> Look(string video, string picture)
    {
        string whole = Path.GetFullPath(picture);
        string wholeLast = Path.Combine(Path.GetDirectoryName(whole), Path.GetFileNameWithoutExtension(whole) + "-last.png");
        Program.MustBeNew(whole);
        Program.MustBeNew(wholeLast);
        StorageFile file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(video));
        MediaClip clip = await MediaClip.CreateFromFileAsync(file);
        VideoEncodingProperties properties = clip.GetVideoEncodingProperties();
        int width = (int)properties.Width, height = (int)properties.Height;
        double seconds = clip.OriginalDuration.TotalSeconds;
        Console.WriteLine("length " + seconds.ToString("0.00", CultureInfo.InvariantCulture) + " seconds, size " + width + " by " + height);

        var film = new MediaComposition();
        film.Clips.Add(clip);
        double last = Math.Max(0, seconds - 1.0 / 30);
        double[] times = { Math.Min(1, seconds / 10), seconds * 0.25, seconds * 0.45, seconds * 0.65, seconds * 0.85, last };
        using (var row = new System.Drawing.Bitmap(width / 2 * times.Length, height / 2))
        using (var drawing = System.Drawing.Graphics.FromImage(row))
        {
            for (int i = 0; i < times.Length; i++)
            {
                using (ImageStream stream = await film.GetThumbnailAsync(TimeSpan.FromSeconds(times[i]), width, height, VideoFramePrecision.NearestFrame))
                using (var memory = new MemoryStream(await Program.BytesOf(stream)))
                using (var frame = new System.Drawing.Bitmap(memory))
                {
                    drawing.DrawImage(frame, i * (width / 2), 0, width / 2, height / 2);
                    if (i == times.Length - 1)
                        frame.Save(wholeLast, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            row.Save(whole, System.Drawing.Imaging.ImageFormat.Png);
        }
        return 0;
    }
}

public static class Program
{
    private const string Usage = "Usage: window windows processID\n       window still out.png handle\n       window record out.mp4 seconds handle\n" +
                                 "       window frames take.mp4 frames.png\n       window click handle x y";

    private static readonly List<Refused> notBack = new List<Refused>();   // the take adds to it, and it is read when the take is over

    /// <summary>Said last, each on a line of its own: first comes what became of the take.</summary>
    public static void SayWhatIsNotBack(Refused wrong) { notBack.Add(wrong); }

    [MTAThread]
    public static int Main(string[] arguments)
    {
        int answer = 1;
        try
        {
            OneWindow.UseRealPixels();
            BeforeTheTake.PutBackWhatWasLeft();
            answer = Run(arguments).GetAwaiter().GetResult();
        }
        catch (Refused refusal) { Console.WriteLine(refusal.Message); }
        catch (Exception error) { Console.WriteLine("It could not be done: " + OneLine(error.Message)); }
        foreach (Refused wrong in notBack) Console.WriteLine(wrong.Message);
        return notBack.Count > 0 ? 1 : answer;
    }

    private static async Task<int> Run(string[] given)
    {
        string what = given.Length > 0 ? given[0] : "";
        if (what == "windows" && given.Length == 2) return OneWindow.List(uint.Parse(given[1], CultureInfo.InvariantCulture));
        if (what == "still" && given.Length == 3) return await Still(given[1], Handle(given[2]));
        if (what == "record" && given.Length == 4) return await Recording.Make(given[1], double.Parse(given[2], CultureInfo.InvariantCulture), Handle(given[3]));
        if (what == "frames" && given.Length == 3) return await FinishedVideo.Look(given[1], given[2]);
        if (what == "click" && given.Length == 4) return Pointer.Click(Handle(given[1]), Whole(given[2]), Whole(given[3]));
        throw new Refused(Usage);
    }

    public static string OneLine(string text) { return text.Replace("\r", "").Replace("\n", " "); }

    private static IntPtr Handle(string text) { return new IntPtr(long.Parse(text, CultureInfo.InvariantCulture)); }
    private static int Whole(string text) { return int.Parse(text, CultureInfo.InvariantCulture); }

    public static void MustBeNew(string file)
    {
        if (File.Exists(file)) throw new Refused("There is already a file " + file + ". Give each picture and each video a new name.");
    }

    private static async Task<int> Still(string path, IntPtr window)
    {
        string whole = Path.GetFullPath(path);
        MustBeNew(whole);
        using (var frames = new WindowFrames(window, false))
        {
            string app = OneWindow.AppOf(window);
            await frames.Start();
            using (SoftwareBitmap picture = frames.Still())
            using (var stream = new InMemoryRandomAccessStream())
            {
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                encoder.SetSoftwareBitmap(picture);
                await encoder.FlushAsync();
                File.WriteAllBytes(whole, await BytesOf(stream));
                Console.WriteLine("size " + picture.PixelWidth + " by " + picture.PixelHeight + ", a window of " + app);
            }
        }
        return 0;
    }

    public static async Task<byte[]> BytesOf(IRandomAccessStream stream)
    {
        var bytes = new byte[stream.Size];
        using (var reader = new DataReader(stream.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)bytes.Length);
            reader.ReadBytes(bytes);
        }
        return bytes;
    }
}
