using Plantoir.Core.Models;

namespace Plantoir.Tests;

/// <summary>
/// #1067 A and B (Russell, 2026-12-12). A: a section's right-click menu lists
/// Get Ready for the Start of the Year…, its Undo, then Publish Pages That
/// Links Lead To…, the Mac's order (<c>SidebarView.startOfYearItems</c>). B:
/// a deploy beginning or ending is an event, <see cref="CourseActivity.PublishChanged"/>,
/// raised outside the gate as <see cref="CourseActivity.FolderRenameChanged"/>
/// is, and every window's menu bar follows it as it follows a rename.
/// </summary>
[Collection(SharedActivityState.Name)]
public sealed class OpenMenuFollowsTheCourseTests : IDisposable
{
    // MARK: - Stored properties

    private readonly string _folder = RunOwnedTempFolders.Create("plantoir-open-menu-follows-");

    // MARK: - Initializer

    public OpenMenuFollowsTheCourseTests()
    {
        CourseActivity.Reset();
    }

    // MARK: - Functions

    public void Dispose()
    {
        CourseActivity.Reset();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    private static string Source(params string[] parts)
    {
        var path = new List<string> { ContractLoader.RepositoryRoot, "windows-app" };
        path.AddRange(parts);
        return Squeezed(File.ReadAllText(Path.Combine(path.ToArray())));
    }

    /// <summary>The text with every run of white space made one space.</summary>
    private static string Squeezed(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    /// <summary>A: Get Ready, its Undo, the links checklist, then the one reason line beneath the three.</summary>
    [Fact]
    public void TheSectionMenuListsGetReadyItsUndoThenTheLinksChecklist()
    {
        string sidebar = Source("Plantoir", "Views", "SidebarPane.xaml.cs");
        int menuStart = sidebar.IndexOf("private MenuFlyout SectionMenu(Course course, int number)", StringComparison.Ordinal);
        Assert.True(menuStart >= 0, "the section menu is gone");
        int menuEnd = sidebar.IndexOf("return menu;", menuStart, StringComparison.Ordinal);
        Assert.True(menuEnd > menuStart, "the section menu's end was not found");
        string sectionMenu = sidebar.Substring(menuStart, menuEnd - menuStart);

        int getReady = sectionMenu.IndexOf("menu.Items.Add(getReadyItem);", StringComparison.Ordinal);
        int undo = sectionMenu.IndexOf("menu.Items.Add(undoItem);", StringComparison.Ordinal);
        int links = sectionMenu.IndexOf("menu.Items.Add(linksItem);", StringComparison.Ordinal);
        int note = sectionMenu.IndexOf("menu.Items.Add(startOfYearNote);", StringComparison.Ordinal);
        Assert.True(getReady >= 0 && undo >= 0 && links >= 0 && note >= 0, "an item of the start-of-year group is no longer added");
        Assert.True(getReady < undo, "Get Ready is not listed before its Undo");
        Assert.True(undo < links, "the links checklist is not listed after Get Ready's Undo");
        Assert.True(links < note, "the reason line is not beneath the three");
    }

    /// <summary>B: a deploy from this app beginning, then ending, raises the event once each, outside the gate; a second end raises nothing.</summary>
    [Fact]
    public void StartingOrEndingADeployIsAnEvent()
    {
        int raised = 0;
        bool readWhileRaised = false;
        void Counted()
        {
            raised += 1;
            // The gate is free: a subscriber may ask CourseActivity again.
            readWhileRaised = CourseActivity.IsPublishing(_folder, "ICS3U") || readWhileRaised;
        }
        CourseActivity.PublishChanged += Counted;
        try
        {
            var token = CourseActivity.BeginPublish(_folder, "ICS3U", 1);
            Assert.Equal(1, raised);
            Assert.True(readWhileRaised, "the subscriber did not see the deploy it was told about");

            token.Dispose();
            Assert.Equal(2, raised);
            Assert.False(CourseActivity.IsPublishing(_folder, "ICS3U"));

            token.Dispose();
            Assert.Equal(2, raised);
        }
        finally
        {
            CourseActivity.PublishChanged -= Counted;
        }
    }

    /// <summary>B: every window's menu bar follows a deploy beginning or ending, beside the rename's subscription, and lets go on close.</summary>
    [Fact]
    public void EveryWindowsMenuBarFollowsADeploy()
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.FolderRenameChanged += ActivityChanged; CourseActivity.PublishChanged += ActivityChanged;", window);
        Assert.Contains("CourseActivity.FolderRenameChanged -= ActivityChanged; CourseActivity.PublishChanged -= ActivityChanged;", window);
    }
}
