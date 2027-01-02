// The small app the one-window tool is tried on (#1138), and the windows put
// over it and behind it. Built by the test, and by the measuring script, with
// the C# compiler in Windows; not part of the test project.
//
//   subject app x y width height     a blue window with a red square; a click on the square turns it green
//   subject plain x y width height   the same, not kept in front, as an ordinary app is
//   subject other x y width height   a bright magenta window with no edge, kept in front
//   subject behind x y width height  the same, not kept in front
//   subject stays x y width height   the same as behind, but minimised it shows another just like it in its place: "again N"
//   subject mica x y width height    a window with nothing but Windows' own see-through material in it
//   subject acrylic x y width height the other such material, with a red block that nothing shows through
//   subject accent x y width height  a like blur that Windows is asked for in another way, so it is no "material" to ask about; the block too
//   subject clear x y width height   a white window that is half see-through, with no blur
//
// It says each thing as it happens: "handle N" once it is on the screen,
// "clicked N" for the square, "pressed" for any press on a magenta window,
// "put away" and "put back" when a magenta window is minimised and brought back.
// It is told one word a line, and answers when that is on the screen: "dialog",
// "menu", "minimise", "maximise", "shrink", "grow", "use" (answered once it is the
// window in use), "stir" (it goes on drawing its block again, so that Windows
// goes on sending pictures of it), "own x y width height" (a magenta window of
// this same app, right behind), "palette x y width height" (a small magenta window that
// belongs to it), "under N" (it goes right behind window N), "first" (it goes in
// front of every window that is not kept in front, and is not kept there) or "island KIND"
// (it gets a part of that kind, with nothing in it, as a WinUI app has). It ends
// when its input does.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

/// <summary>Shown without becoming the window in use.</summary>
internal sealed class Quiet : Form
{
    protected override bool ShowWithoutActivation { get { return true; } }
}

internal sealed class Subject : Form
{
    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

    [StructLayout(LayoutKind.Sequential)] private struct Accent { public int State, Flags, Colour, Animation; }
    [StructLayout(LayoutKind.Sequential)] private struct Composition { public int What; public IntPtr Data; public int Size; }

    [DllImport("user32.dll")] private static extern bool SetWindowCompositionAttribute(IntPtr window, ref Composition composition);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr screen);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr drawing, IntPtr thing);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr thing);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr drawing);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, int how);

    private delegate IntPtr Answering(IntPtr window, uint message, IntPtr one, IntPtr other);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Kind { public uint Style; public Answering Answer; public int ExtraOfKind, ExtraOfWindow; public IntPtr Program, Icon, Cursor, Back; public string Menu, Name; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr one, IntPtr other);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClass(ref Kind kind);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint extra, string kind, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr program, IntPtr data);

    private static readonly Answering AnswerAsUsual = DefWindowProc;   // kept: Windows calls it for as long as there is such a window

    private readonly bool isTheApp, isBlurred;
    private Form again;
    private bool isPutAway, isSecondShade;
    private int clicks;

    private readonly int material;

    protected override bool ShowWithoutActivation { get { return !isTheApp && material == 0; } }

    private Subject(string kind, Rectangle place)
    {
        isTheApp = kind == "app" || kind == "plain";
        isBlurred = kind == "acrylic" || kind == "accent";
        material = kind == "mica" ? 2 : kind == "acrylic" ? 3 : kind == "accent" ? -1 : 0;   // DWMSBT_MAINWINDOW, DWMSBT_TRANSIENTWINDOW
        Text = "Subject";
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = place;
        TopMost = kind != "behind" && kind != "stays" && kind != "plain";
        ShowInTaskbar = false;
        if (isTheApp)
        {
            BackColor = Color.FromArgb(0, 0, 200);
            var square = new Panel { BackColor = Color.FromArgb(200, 0, 0), Bounds = new Rectangle(320, 120, 80, 60) };
            square.MouseClick += delegate(object sender, MouseEventArgs press) { if (press.Button != MouseButtons.Left) return; clicks++; BackColor = Color.FromArgb(0, 160, 0); Refresh(); Say("clicked " + clicks); };
            Controls.Add(square);
        }
        else if (kind == "clear") { BackColor = Color.White; Opacity = 0.5; }
        else if (material != 0) BackColor = Color.Black;   // drawn as nothing at all, over the material
        else
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.Magenta;
            MouseDown += delegate { Say("pressed"); };
            Resize += delegate
            {
                bool isMinimised = WindowState == FormWindowState.Minimized;
                if (isMinimised == isPutAway) return;
                isPutAway = isMinimised;
                // At once, inside the asking: whoever minimised this one finds the other there when it comes back from it.
                if (kind == "stays" && isMinimised)
                {
                    again = new Quiet { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None,
                                        ShowInTaskbar = false, BackColor = Color.Magenta, Bounds = place };
                    again.Show();
                    Say("again " + again.Handle.ToInt64());
                    return;
                }
                if (again != null) { again.Close(); again = null; return; }
                Say(isMinimised ? "put away" : "put back");
            };
        }
        Shown += delegate
        {
            string refused = material != 0 && !LayMaterial() ? " refused" : "";
            // Whatever else is kept in front already, as the terminal the tests are run from may be.
            if (TopMost) ToTheFront(Handle);
            Refresh();
            Say("handle " + Handle.ToInt64() + refused);
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (isBlurred) DrawTheBlock(e.Graphics);
    }

    /// <summary>A red that hides what is behind it. Drawn in the ordinary way it would only be added to the blur, so its every pixel carries its own "not see-through".</summary>
    private void DrawTheBlock(Graphics onto)
    {
        using (var block = new Bitmap(80, 60, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (Graphics drawing = Graphics.FromImage(block)) drawing.Clear(Color.FromArgb(255, isSecondShade ? 220 : 200, 0, 0));
            IntPtr picture = block.GetHbitmap(Color.FromArgb(0)), to = onto.GetHdc(), from = CreateCompatibleDC(to);
            IntPtr before = SelectObject(from, picture);
            BitBlt(to, 20, 20, block.Width, block.Height, from, 0, 0, 0x00CC0020);   // SRCCOPY
            SelectObject(from, before);
            DeleteDC(from);
            onto.ReleaseHdc(to);
            DeleteObject(picture);
        }
    }

    /// <summary>The way apps asked for a blur before there were materials: Windows still answers it, and no published page tells of it.</summary>
    private bool AskForTheOlderBlur()
    {
        var accent = new Accent { State = 4, Colour = 0x01000000 };   // ACCENT_ENABLE_ACRYLICBLURBEHIND, with next to no colour of its own
        int size = Marshal.SizeOf(typeof(Accent));
        IntPtr data = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, data, false);
            var composition = new Composition { What = 19, Data = data, Size = size };   // WCA_ACCENT_POLICY
            return SetWindowCompositionAttribute(Handle, ref composition);
        }
        finally { Marshal.FreeHGlobal(data); }
    }

    private bool LayMaterial()
    {
        if (material < 0) return AskForTheOlderBlur();
        var all = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        int wanted = material;
        return DwmExtendFrameIntoClientArea(Handle, ref all) == 0 && DwmSetWindowAttribute(Handle, 38, ref wanted, sizeof(int)) == 0;   // DWMWA_SYSTEMBACKDROP_TYPE
    }

    /// <summary>Said once Windows has drawn it on the screen.</summary>
    private static void Say(string line)
    {
        DwmFlush();
        Console.WriteLine(line);
        Console.Out.Flush();
    }

    /// <summary>
    /// Over every other window, without being the one in use. Windows lets only
    /// the program in use bring a window forward by making it the one in use, so
    /// a dialog opened from here could leave its window under another app's.
    /// </summary>
    private static void ToTheFront(IntPtr window)
    {
        const uint sameSize = 0x1, samePlace = 0x2, notInUse = 0x10;
        SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, sameSize | samePlace | notInUse);   // HWND_TOPMOST
    }

    /// <summary>Right behind another window, with nothing between the two.</summary>
    private static void GoUnder(IntPtr window, IntPtr other)
    {
        const uint sameSize = 0x1, samePlace = 0x2, notInUse = 0x10;
        SetWindowPos(window, other, 0, 0, 0, 0, sameSize | samePlace | notInUse);
    }

    private void Do(string word)
    {
        if (word == "dialog")
        {
            var dialog = new Form { Text = "Dialog", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(Left + 40, Top + 180, 200, 120),
                                    BackColor = Color.Cyan, TopMost = true, ShowInTaskbar = false };
            dialog.Shown += delegate { ToTheFront(Handle); ToTheFront(dialog.Handle); dialog.Refresh(); Say("dialog " + dialog.Handle.ToInt64()); };
            dialog.ShowDialog(this);
        }
        if (word == "minimise") { WindowState = FormWindowState.Minimized; Say("minimised"); }
        if (word == "maximise") { WindowState = FormWindowState.Maximized; Refresh(); Say("maximised"); }
        if (word == "shrink") { Size = new Size(Width * 2 / 3, Height * 2 / 3); Refresh(); Say("sized"); }
        if (word == "grow") { Size = new Size(Width * 4 / 3, Height * 4 / 3); Refresh(); Say("sized"); }
        if (word == "use")
        {
            if (GetForegroundWindow() == Handle) Say("in use");
            else
            {
                EventHandler once = null;
                once = delegate { Activated -= once; Refresh(); Say("in use"); };
                Activated += once;
            }
        }
        if (word.StartsWith("own ") || word.StartsWith("palette "))
        {
            string[] at = word.Split(' ');
            var own = new Quiet { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None, ShowInTaskbar = false,
                                  BackColor = Color.Magenta, Bounds = new Rectangle(int.Parse(at[1]), int.Parse(at[2]), int.Parse(at[3]), int.Parse(at[4])) };
            if (at[0] == "palette") own.Show(this); else { own.Show(); GoUnder(own.Handle, Handle); }
            own.Refresh();
            Say(at[0] + " " + own.Handle.ToInt64());
        }
        if (word.StartsWith("under "))
        {
            GoUnder(Handle, new IntPtr(long.Parse(word.Substring(6))));
            Say("under");
        }
        if (word == "first")
        {
            const uint sameSize = 0x1, samePlace = 0x2, notInUse = 0x10;
            ToTheFront(Handle);
            SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, sameSize | samePlace | notInUse);   // HWND_NOTOPMOST
            Say("first");
        }
        if (word.StartsWith("island "))
        {
            var kind = new Kind { Answer = AnswerAsUsual, Name = word.Substring(7) };
            const uint partShowing = 0x50000000;   // WS_CHILD, WS_VISIBLE
            bool isMade = RegisterClass(ref kind) != 0 && CreateWindowEx(0, kind.Name, "", partShowing, 0, 0, 40, 40, Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) != IntPtr.Zero;
            Say(isMade ? "island" : "no island");
        }
        if (word == "stir")
        {
            var timer = new System.Windows.Forms.Timer { Interval = 50 };
            timer.Tick += delegate { isSecondShade = !isSecondShade; Invalidate(new Rectangle(20, 20, 80, 60)); };
            timer.Start();
            Say("stirring");
        }
        if (word == "menu")
        {
            var menu = new ContextMenuStrip { BackColor = Color.Cyan, ShowImageMargin = false };
            menu.Items.Add("One thing");
            menu.Items.Add("Another thing");
            menu.Opened += delegate { BeginInvoke((Action)delegate { menu.Refresh(); Say("menu " + menu.Handle.ToInt64()); }); };
            menu.Show(this, new Point(60, 60));
        }
    }

    [STAThread]
    private static void Main(string[] given)
    {
        var subject = new Subject(given[0], new Rectangle(int.Parse(given[1]), int.Parse(given[2]), int.Parse(given[3]), int.Parse(given[4])));
        subject.Shown += delegate
        {
            new Thread(delegate()
            {
                string word;
                while ((word = Console.ReadLine()) != null)
                {
                    string told = word;
                    subject.BeginInvoke((Action)delegate { subject.Do(told); });
                }
                Environment.Exit(0);
            }) { IsBackground = true }.Start();
        };
        Application.Run(subject);
    }
}
