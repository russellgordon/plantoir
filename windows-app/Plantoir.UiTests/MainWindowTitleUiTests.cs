using System.Runtime.InteropServices;
using System.Text;
using FlaUI.Core.Tools;
using Plantoir.Core.Models;

namespace Plantoir.UiTests;

/// <summary>
/// #996: the real title bar, as Windows itself reads it (GetWindowText), for a
/// section, a course, nothing selected and no working folder open. The rule's
/// cases are <c>MainWindowTitleTests</c>.
/// </summary>
[Collection("drives the real app")]
public class MainWindowTitleUiTests
{
    private const string ReferenceFolder = "ICS3U-2025";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

    internal static string TitleBar(DrivenApp app)
    {
        var text = new StringBuilder(512);
        GetWindowText(app.Window.Properties.NativeWindowHandle.Value, text, text.Capacity);
        return text.ToString();
    }

    /// <summary>The title bar follows the selection and a file walk off the interface thread, so it is waited for.</summary>
    private static void AssertTitleBar(DrivenApp app, string expected)
    {
        Retry.WhileFalse(() => TitleBar(app) == expected, TimeSpan.FromSeconds(15), TimeSpan.FromMilliseconds(200));
        Assert.Equal(expected, TitleBar(app));
    }

    /// <summary>ICS3U and its reference copy; ICS3U's section was deployed once and changed since.</summary>
    private static void WriteCourses(string coursesDir)
    {
        ReferenceCourseUiTests.WriteCourses(coursesDir);
        string stamp = SectionPublishState.StampPath(Path.Combine(coursesDir, "ICS3U"), 1);
        Directory.CreateDirectory(Path.GetDirectoryName(stamp)!);
        File.WriteAllBytes(stamp, SectionPublishState.StampBytes("before the last change", ["netlify"]));
    }

    [UiFact]
    public void TheTitleBarNamesTheFolderThenTheSectionThenTheCourse()
    {
        using var app = new DrivenApp(WriteCourses);
        AssertTitleBar(app, "workspace");   // nothing selected: the working folder's name

        app.SelectSection("ICS3U", 1);
        AssertTitleBar(app, "ICS3U Section 1 — Edited");
        // The page's own heading still names the section as sentences do, and the title bar alone is marked.
        Assert.Equal("ICS3U-S1", app.Find("SectionTitle", "the section page's heading").Name);

        app.ClickMiddleOf(app.Find("sidebar-ICS3U", "the course's row"));
        AssertTitleBar(app, "ICS3U");

        app.SelectSection(ReferenceFolder, 1, shownCode: "ICS3U");
        AssertTitleBar(app, "ICS3U Section 1");

        app.ClickMiddleOf(app.Find("sidebar-" + ReferenceFolder, "the reference course's row"));
        AssertTitleBar(app, "ICS3U");
    }

    [UiFact]
    public void WithNoFolderOpenTheTitleBarSaysPlantoir()
    {
        using var app = new DrivenApp(WriteCourses, opensAFolder: false);
        AssertTitleBar(app, "Plantoir");
    }

    /// <summary>Downloads, picked by mistake: the page still asks for a working folder, so the title names none.</summary>
    [UiFact]
    public void AFolderThatIsNotAWorkingFolderIsNotNamedInTheTitleBar()
    {
        using var app = new DrivenApp(WriteCourses, isAWorkingFolder: false,
            beforeLaunch: folder => File.WriteAllText(Path.Combine(folder, "a letter.txt"), "not a working folder"));
        // The folder IS the window's: its path is along the bottom, over the page that asks for another.
        app.Find("windowPathBar", "the chosen folder's path along the bottom of the window");
        AssertTitleBar(app, "Plantoir");
    }
}
