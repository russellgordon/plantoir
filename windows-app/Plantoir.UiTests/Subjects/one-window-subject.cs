// The small app the one-window tool is tried on (#1138), and the windows put
// over it and behind it. Built by the test, and by the measuring script, with
// the C# compiler in Windows; not part of the test project.
//
//   subject app x y width height     a blue window with a red square; a click on the square turns it green
//   subject other x y width height   a bright magenta window with no edge, kept in front
//   subject behind x y width height  the same, not kept in front
//   subject mica x y width height    a window with nothing but Windows' own see-through material in it
//   subject acrylic x y width height the other such material
//   subject clear x y width height   a white window that is half see-through, with no blur
//
// It says each thing as it happens: "handle N" once it is on the screen,
// "clicked N" for the square, "pressed" for any press on a magenta window.
// It is told "dialog", "menu", "minimise", "maximise", "shrink", "grow", "use" (it
// answers once it is the window in use) or "under N" (it goes right behind
// window N), one a line, and answers when that is on the screen; it ends when
// its input does.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed class Subject : Form
{
    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

    private readonly bool isTheApp;
    private int clicks;

    private readonly int material;

    protected override bool ShowWithoutActivation { get { return !isTheApp && material == 0; } }

    private Subject(string kind, Rectangle place)
    {
        isTheApp = kind == "app";
        material = kind == "mica" ? 2 : kind == "acrylic" ? 3 : 0;   // DWMSBT_MAINWINDOW, DWMSBT_TRANSIENTWINDOW
        Text = "Subject";
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = place;
        TopMost = kind != "behind";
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
        }
        Shown += delegate
        {
            string refused = material != 0 && !LayMaterial() ? " refused" : "";
            Refresh();
            Say("handle " + Handle.ToInt64() + refused);
        };
    }

    private bool LayMaterial()
    {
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
        if (word.StartsWith("under "))
        {
            const uint sameSize = 0x1, samePlace = 0x2, notInUse = 0x10;
            SetWindowPos(Handle, new IntPtr(long.Parse(word.Substring(6))), 0, 0, 0, 0, sameSize | samePlace | notInUse);
            Say("under");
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
