// The small app the one-window tool is tried on (#1138), and the windows put
// over it and behind it. Built by the test, and by the measuring script, with
// the C# compiler in Windows; not part of the test project.
//
//   subject app x y width height     a blue window with a red square; a click on the square turns it green
//   subject other x y width height   a bright magenta window with no edge, kept in front
//   subject behind x y width height  the same, not kept in front
//
// It says each thing as it happens: "handle N" once it is on the screen,
// "clicked N" for the square, "pressed" for any press on a magenta window.
// It is told "dialog" or "menu", in one word a line; it ends when its input does.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed class Subject : Form
{
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();

    private readonly bool isTheApp;
    private int clicks;

    protected override bool ShowWithoutActivation { get { return !isTheApp; } }

    private Subject(string kind, Rectangle place)
    {
        isTheApp = kind == "app";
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
            square.MouseClick += delegate { clicks++; BackColor = Color.FromArgb(0, 160, 0); Refresh(); Say("clicked " + clicks); };
            Controls.Add(square);
        }
        else
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.Magenta;
            MouseDown += delegate { Say("pressed"); };
        }
        Shown += delegate { Refresh(); Say("handle " + Handle.ToInt64()); };
    }

    /// <summary>Said once Windows has drawn it on the screen.</summary>
    private static void Say(string line)
    {
        DwmFlush();
        Console.WriteLine(line);
        Console.Out.Flush();
    }

    private void Do(string word)
    {
        if (word == "dialog")
        {
            var dialog = new Form { Text = "Dialog", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(Left + 40, Top + 180, 200, 120),
                                    BackColor = Color.Cyan, TopMost = true, ShowInTaskbar = false };
            dialog.Shown += delegate { dialog.Refresh(); Say("dialog " + dialog.Handle.ToInt64()); };
            dialog.ShowDialog(this);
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
