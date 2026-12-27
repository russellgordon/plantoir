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

    /// <summary>A: Get Ready, then the links checklist (Get Ready's own Undo left in #949 E10, the reason line beneath the two in #1014).</summary>
    [Fact]
    public void TheSectionMenuListsGetReadyThenTheLinksChecklist()
    {
        string sidebar = Source("Plantoir", "Views", "SidebarPane.xaml.cs");
        int menuStart = sidebar.IndexOf("private MenuFlyout SectionMenu(Course course, int number)", StringComparison.Ordinal);
        Assert.True(menuStart >= 0, "the section menu is gone");
        int menuEnd = sidebar.IndexOf("return menu;", menuStart, StringComparison.Ordinal);
        Assert.True(menuEnd > menuStart, "the section menu's end was not found");
        string sectionMenu = sidebar.Substring(menuStart, menuEnd - menuStart);

        int getReady = sectionMenu.IndexOf("Item.GetReadyForTheStartOfTheYear, getReadyItem)", StringComparison.Ordinal);
        int links = sectionMenu.IndexOf("Item.PublishPagesLinksLeadTo, linksItem)", StringComparison.Ordinal);
        Assert.True(getReady >= 0 && links >= 0, "an item of the start-of-year group is no longer added");
        Assert.DoesNotContain("undoItem", sectionMenu);
        Assert.True(getReady < links, "the links checklist is not listed after Get Ready");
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

    /// <summary>#1076: a preview lease taken, then let go, raises the preview event once each, outside the gate; a second release raises nothing.</summary>
    [Fact]
    public void StartingOrEndingAPreviewIsAnEvent()
    {
        int raised = 0;
        bool readWhileRaised = false;
        void Counted()
        {
            raised += 1;
            readWhileRaised = CourseActivity.IsPreviewing(_folder, "ICS3U") || readWhileRaised;
        }
        CourseActivity.PreviewChanged += Counted;
        try
        {
            PreviewLeases.Lease lease = PreviewLeases.Take(_folder, "ICS3U", 1);
            Assert.Equal(1, raised);
            Assert.True(readWhileRaised, "the subscriber did not see the preview it was told about");

            PreviewLeases.Release(lease);
            Assert.Equal(2, raised);
            Assert.False(CourseActivity.IsPreviewing(_folder, "ICS3U"));

            PreviewLeases.Release(lease);
            Assert.Equal(2, raised);
        }
        finally
        {
            CourseActivity.PreviewChanged -= Counted;
        }
    }

    /// <summary>#1076: this app's assistant window server holding the course once it answers, then letting go once it has exited, raises the assistant event once each.</summary>
    [Fact]
    public void TheAssistantStartingOrStoppingHoldingTheCourseIsAnEvent()
    {
        int raised = 0;
        void Counted() => raised += 1;
        CourseActivity.AssistChanged += Counted;
        try
        {
            IDisposable registration = Plantoir.Core.Assist.WindowServers.Register(424242, "ICS3U", 1);
            Plantoir.Core.Assist.WindowServers.Answering(424242);
            Assert.Equal(1, raised);

            registration.Dispose();
            Assert.Equal(2, raised);

            registration.Dispose();
            Plantoir.Core.Assist.WindowServers.Answering(424242);
            Assert.Equal(2, raised);
        }
        finally
        {
            CourseActivity.AssistChanged -= Counted;
            Plantoir.Core.Assist.WindowServers.Reset();
        }
    }

    /// <summary>#1076: the helper listens to a preview and to this app's assistant as well, from Opening until Closed; the assistant window's server says when it answers.</summary>
    [Fact]
    public void TheHelperAlsoListensToAPreviewAndTheAssistant()
    {
        string menus = Source("Plantoir", "Views", "SidebarPane.Menus.cs");
        string helper = Method(menus, "private void ReadsAgainWhileOpen(MenuFlyout menu, Action readState)", "private ");
        string whenOpened = BodyAt(helper, helper.IndexOf("menu.Opening +=", StringComparison.Ordinal));
        Assert.Contains("CourseActivity.PreviewChanged += Changed;", whenOpened);
        Assert.Contains("CourseActivity.AssistChanged += Changed;", whenOpened);

        int stop = helper.IndexOf("void StopListening()", StringComparison.Ordinal);
        string stopListening = helper.Substring(stop, helper.IndexOf('}', stop) - stop);
        Assert.Contains("CourseActivity.PreviewChanged -= Changed;", stopListening);
        Assert.Contains("CourseActivity.AssistChanged -= Changed;", stopListening);

        string client = Source("Plantoir", "Services", "McpClient.cs");
        Assert.Contains("await client.Notify(\"notifications/initialized\"); Plantoir.Core.Assist.WindowServers.Answering(server.Id); return client;", client);
    }

    /// <summary>The handler's body after <c>=&gt;</c> at <paramref name="start"/>: a braced block, or one statement up to its <c>;</c>.</summary>
    private static string BodyAt(string text, int start)
    {
        int arrow = text.IndexOf("=>", start, StringComparison.Ordinal);
        int index = arrow + 2;
        while (char.IsWhiteSpace(text[index])) index += 1;
        if (text[index] != '{') return text.Substring(index, text.IndexOf(';', index) - index + 1);
        int depth = 0;
        for (int end = index; end < text.Length; end += 1)
        {
            if (text[end] == '{') depth += 1;
            if (text[end] == '}') depth -= 1;
            if (depth == 0) return text.Substring(index, end - index + 1);
        }
        return text.Substring(index);
    }

    /// <summary>The text of the method that starts with <paramref name="signature"/>, up to its first <c>return menu;</c> or the next method.</summary>
    private static string Method(string text, string signature, string end)
    {
        int start = text.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " is gone");
        int stop = text.IndexOf(end, start + signature.Length, StringComparison.Ordinal);
        Assert.True(stop > start, signature + ": its end was not found");
        return text.Substring(start, stop - start);
    }

    /// <summary>B: all six menus that grey for a rename or a deploy read their state through the one helper, and no other Opening handler sets an item's enabling.</summary>
    [Fact]
    public void EveryMenuThatGreysForARenameOrADeployReadsAgainWhileOpen()
    {
        string sidebar = Source("Plantoir", "Views", "SidebarPane.xaml.cs");
        string menus = Source("Plantoir", "Views", "SidebarPane.Menus.cs");
        const string Helper = "ReadsAgainWhileOpen(menu, () =>";

        const string RuledHelper = "ReadsTheRuleWhileOpen(menu, row, ruled);";
        Assert.Contains(RuledHelper, Method(sidebar, "private MenuFlyout SectionMenu(Course course, int number)", "return menu;"));
        Assert.Contains(RuledHelper, Method(sidebar, "private MenuFlyout CourseMenu(Course course)", "return menu;"));
        Assert.Contains(Helper + " { try { var live = SubjectMenuRules.Enabled(_window.SituationFor(row)); foreach (var one in ruled) one.Shown.IsEnabled = live.Contains(one.Item); }",
                        Method(menus, "private void ReadsTheRuleWhileOpen(", "private static bool"));
        Assert.Contains(Helper + " restoreItem.IsEnabled = !RestoreWaits(item.CourseCode)", Method(sidebar, "private MenuFlyout BackupMenu(BackupItem item)", "return menu;"));
        Assert.Contains(Helper + " restoreItem.IsEnabled = !RenameHolds(SubjectMenuRules.Row.Archived, item.CourseCode)", Method(sidebar, "private MenuFlyout ArchivedMenu(ArchivedItem item)", "return menu;"));
        Assert.Contains(Helper + " { int count = list.SelectedItems.Count; restoreItem.IsEnabled = Chosen() is [var one]", sidebar);
        Assert.Contains(Helper + " { try { removal.IsEnabled", Method(menus, "private void AddRemoval(", "private "));

        foreach (string text in new[] { sidebar, menus })
        {
            int at = text.IndexOf("menu.Opening +=", StringComparison.Ordinal);
            while (at >= 0)
            {
                string body = BodyAt(text, at);
                Assert.True(!body.Contains("IsEnabled") && !body.Contains("Visibility"),
                    "an Opening handler sets a menu's state outside ReadsAgainWhileOpen: " + body);
                at = text.IndexOf("menu.Opening +=", at + 1, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// B: the helper listens from the moment it reads, on Opening (n9cw review LOW 1: listening only from Opened
    /// missed a change between the two), until Closed, and reads again through the dispatcher only while listening.
    /// </summary>
    [Fact]
    public void TheHelperListensOnlyWhileTheMenuIsOpen()
    {
        string menus = Source("Plantoir", "Views", "SidebarPane.Menus.cs");
        string helper = Method(menus, "private void ReadsAgainWhileOpen(MenuFlyout menu, Action readState)", "private ");
        Assert.Contains("DispatcherQueue.TryEnqueue(() => { if (listening) readState(); });", helper);
        Assert.DoesNotContain("menu.Opened +=", helper);

        int opened = helper.IndexOf("menu.Opening +=", StringComparison.Ordinal);
        int closed = helper.IndexOf("menu.Closed +=", StringComparison.Ordinal);
        Assert.True(opened >= 0 && closed >= 0, "the helper does not handle both Opening and Closed");
        string whenOpened = BodyAt(helper, opened);
        // Subscribed before the state is read, so nothing raised after the read is missed.
        int subscribed = whenOpened.IndexOf("CourseActivity.PreviewChanged += Changed;", StringComparison.Ordinal);
        int read = whenOpened.IndexOf("readState();", StringComparison.Ordinal);
        Assert.True(subscribed >= 0 && read > subscribed, "Opening reads the state before it listens: " + whenOpened);
        // What cannot be used is left out once, after the read; a later read only greys (#1014).
        Assert.True(whenOpened.IndexOf("LeaveOutWhatCannotBeUsed(menu.Items);", StringComparison.Ordinal) > read, "Opening does not leave out what cannot be used: " + whenOpened);
        Assert.Equal(2, helper.Split("LeaveOutWhatCannotBeUsed(").Length);
        Assert.Contains("listening = true;", whenOpened);
        Assert.Contains("CourseActivity.FolderRenameChanged += Changed;", whenOpened);
        Assert.Contains("CourseActivity.PublishChanged += Changed;", whenOpened);
        Assert.Contains("_openMenusStopListening[menu] = _openMenusStopListening.GetValueOrDefault(menu) + StopListening;", whenOpened);
        Assert.DoesNotContain("-=", whenOpened);
        Assert.Contains("menu.Closed += (_, _) => StopListening();", helper);

        int stop = helper.IndexOf("void StopListening()", StringComparison.Ordinal);
        Assert.True(stop >= 0, "the helper has no StopListening");
        string stopListening = helper.Substring(stop, helper.IndexOf('}', stop) - stop);
        Assert.Contains("CourseActivity.FolderRenameChanged -= Changed;", stopListening);
        Assert.Contains("CourseActivity.PublishChanged -= Changed;", stopListening);
        Assert.DoesNotContain("+=", stopListening);

        // A menu still open when its window closes lets go then too.
        Assert.Contains("foreach (Action stopListening in _openMenusStopListening.Values.ToList()) stopListening();", menus);
        Assert.Contains("Sidebar.LetGoOfOpenMenusAsTheWindowCloses();", Source("Plantoir", "MainWindow.xaml.cs"));
    }

    /// <summary>
    /// #1152: a section row's Publish Pages…, Hide Pages…, Publish Class for a
    /// Date… and Add Class… are offered by the menu bar's rule for that row, read
    /// as the menu opens and while it is open, another program's deploy included.
    /// </summary>
    [Fact]
    public void ASectionRowsFunctionsGreyByTheMenuBarsRule()
    {
        string menu = Method(Source("Plantoir", "Views", "SidebarPane.xaml.cs"), "private MenuFlyout SectionMenu(Course course, int number)", "return menu;");
        foreach (string item in new[] { "PublishPages", "HidePages", "PublishClassForADate", "AddClass" })
            Assert.Contains("AddFunction(SubjectMenuRules.Item." + item + ", ", menu);
        Assert.Equal(2, menu.Split("RunSectionVerbFromARow(").Length);
        Assert.Contains("menu.Items.Add(Ruled(ruled, item, MenuItem(title, glyph, Selecting(row, () => _window.RunSectionVerbFromARow(item, row), item))));", menu);
        Assert.Contains("ReadsTheRuleWhileOpen(menu, row, ruled);", menu);

        string helper = Method(Source("Plantoir", "Views", "SidebarPane.Menus.cs"), "private void ReadsAgainWhileOpen(MenuFlyout menu, Action readState)", "private ");
        Assert.Contains("LeaseWatcher.Changed += Changed;", BodyAt(helper, helper.IndexOf("menu.Opening +=", StringComparison.Ordinal)));
        Assert.Contains("LeaseWatcher.Changed -= Changed;", helper);
    }

    /// <summary>B: every window's menu bar follows a deploy beginning or ending, beside the rename's subscription, and lets go on close.</summary>
    [Fact]
    public void EveryWindowsMenuBarFollowsADeploy()
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.FolderRenameChanged += ActivityChanged; CourseActivity.PublishChanged += ActivityChanged;", window);
        Assert.Contains("CourseActivity.FolderRenameChanged -= ActivityChanged; CourseActivity.PublishChanged -= ActivityChanged;", window);
    }

    /// <summary>
    /// #1076 (Russell, pm round 4, and "grey out before refusing"): every
    /// window's menu bar follows a preview and this app's assistant starting
    /// or stopping too, beside the rename's and the deploy's subscriptions,
    /// and lets go of both when the window closes. Only the events.
    /// </summary>
    [Fact]
    public void EveryWindowsMenuBarFollowsAPreviewAndTheAssistant()
    {
        string window = Source("Plantoir", "MainWindow.xaml.cs");
        Assert.Contains("CourseActivity.PublishChanged += ActivityChanged; CourseActivity.PreviewChanged += ActivityChanged; CourseActivity.AssistChanged += ActivityChanged;", window);
        Assert.Contains("CourseActivity.PublishChanged -= ActivityChanged; CourseActivity.PreviewChanged -= ActivityChanged; CourseActivity.AssistChanged -= ActivityChanged;", window);
    }
}
