using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// A folder's location as a trail of its parents, with their icons: the one
/// trail in the app (#986). The working folder's under the main window, the
/// folder the picker view asks about, and a course's deploy folder.
/// </summary>
public sealed partial class FolderTrail : UserControl
{
    /// <summary>
    /// Whether each crumb's folder is there, asked off the window's thread,
    /// one look at a folder at a time: a drive that stopped answering must not
    /// hold a window up, nor gather a thread for every redraw.
    /// </summary>
    private static readonly FolderLooks Presence = new(Directory.Exists);

    private (string Path, bool Questioned)? _shown;

    public FolderTrail() => InitializeComponent();

    /// <summary>The id a test finds this trail by.</summary>
    public string Identifier
    {
        get => AutomationProperties.GetAutomationId(Crumbs);
        set => AutomationProperties.SetAutomationId(Crumbs, value);
    }

    /// <summary>What a screen reader calls this trail, where no label beside it says.</summary>
    public string SpokenName
    {
        get => AutomationProperties.GetName(Crumbs);
        set => AutomationProperties.SetName(Crumbs, value);
    }

    /// <summary>
    /// Draws <paramref name="path"/>. <paramref name="lastIsQuestioned"/>: the
    /// folder itself is gone or cannot be used, so its crumb is a folder with
    /// a question mark.
    /// </summary>
    public void Show(string path, bool lastIsQuestioned = false)
    {
        if (_shown == (path, lastIsQuestioned)) return;
        _shown = (path, lastIsQuestioned);
        var crumbs = FolderCrumb.ForPath(path).ConvertAll(crumb => new PathBarCrumb(crumb));
        if (crumbs.Count > 0) crumbs[^1].IsQuestioned = lastIsQuestioned;
        Crumbs.ItemsSource = crumbs;
        _ = LoadIconsAsync(crumbs);
    }

    /// <summary>Populates each crumb's shell icon after the trail is already
    /// showing names — a slow shell lookup should never delay the trail
    /// itself, only fill in the icon once it arrives.</summary>
    private static async Task LoadIconsAsync(List<PathBarCrumb> crumbs)
    {
        foreach (var crumb in crumbs)
        {
            crumb.IsThere = await Presence.Look(crumb.Path);
            if (crumb.IsThere && !crumb.IsQuestioned) crumb.Icon = await FolderIcons.ForPathAsync(crumb.Path);
        }
    }

    /// <summary>Matches the mac's own path bar: a plain click selects
    /// nothing. Revealing and opening are deliberately gated behind the
    /// gestures a teacher already knows from their file manager — double-
    /// click to open, right-click to reveal — not a bare click
    /// (contracts/shared-rules.json -> workingFolderPathBar).</summary>
    private void Crumbs_ItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
    }

    private void CrumbShowInExplorer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PathBarCrumb crumb }) FolderActions.ShowInFileExplorer(crumb.Path);
    }

    private void CrumbOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PathBarCrumb crumb }) FolderActions.OpenFolder(crumb.Path);
    }

    private void Crumb_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PathBarCrumb { IsThere: true } crumb }) FolderActions.OpenFolder(crumb.Path);
    }
}
