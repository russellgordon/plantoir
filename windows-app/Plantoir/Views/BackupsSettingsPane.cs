using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.ViewModels;

namespace Plantoir.Views;

/// <summary>
/// File ▸ Settings ▸ Backups (#1063, the mac's <c>BackupsSettingsView</c>):
/// what the backups of the working folder in front use, how much they may,
/// and the button that opens All Backups there (rulings 182, 192 and 200;
/// <c>backups.spaceLimit.pane</c>). The one place the space backups use is
/// shown, beside the one alert.
/// </summary>
/// <remarks>
/// A row for the limit with its choices at the right, and the button in a row
/// of its own under it, as Windows' own Settings lays out a choice and a way
/// in. With more than one working folder open, the front one's name is above.
/// </remarks>
public sealed class BackupsSettingsPane
{
    /// <summary>What the Settings window shows for this section.</summary>
    public FrameworkElement Root { get; }

    private readonly AppSettings _settings;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly TextBlock _folderName;
    private readonly TextBlock _uses;
    private readonly ComboBox _limits;
    private readonly Grid _overTheLimit;
    private readonly TextBlock _overTheLimitWords;
    private readonly Button _showAllBackups;
    private readonly SettingsControlPutBack<BackupSpaceLimit> _putBack;

    /// <summary>What was measured last, or null with no folder open or the count not in yet.</summary>
    private IReadOnlyList<BackupSpace.Entry>? _entries;

    /// <summary>The folder <see cref="_entries"/> is about.</summary>
    private string? _measuredFolder;

    /// <summary>Counts the measurings asked for: only the last one's answer is shown.</summary>
    private int _asked;

    public BackupsSettingsPane(AppSettings settings)
    {
        _settings = settings;
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 18, 0, 0) };

        _folderName = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetAutomationId(_folderName, "backupsSettingsFolder");
        panel.Children.Add(_folderName);

        // The words give way first in a narrow window, so the choices stay in it.
        var row = new Grid { ColumnSpacing = 24 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 276 });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _uses = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(_uses, "backupsSettingsUses");
        row.Children.Add(_uses);
        _limits = new ComboBox { MinWidth = 140 };
        foreach (BackupSpaceLimit limit in BackupSpaceLimit.All) _limits.Items.Add(limit.Title);
        AutomationProperties.SetAutomationId(_limits, "backupSpaceLimit");
        AutomationProperties.SetLabeledBy(_limits, _uses);
        Grid.SetColumn(_limits, 1);
        row.Children.Add(_limits);
        panel.Children.Add(row);

        var caution = (Brush)Application.Current.Resources["SystemFillColorCautionBrush"];
        _overTheLimitWords = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = caution, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetAutomationId(_overTheLimitWords, "backupsSettingsOverTheLimit");
        // A Grid, not a horizontal StackPanel, so that the words wrap at the window's edge.
        _overTheLimit = new Grid { ColumnSpacing = 8, Visibility = Visibility.Collapsed };
        _overTheLimit.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _overTheLimit.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _overTheLimit.Children.Add(new FontIcon { Glyph = "\uE7BA", FontSize = 16, Foreground = caution, VerticalAlignment = VerticalAlignment.Top });
        Grid.SetColumn(_overTheLimitWords, 1);
        _overTheLimit.Children.Add(_overTheLimitWords);
        panel.Children.Add(_overTheLimit);

        _showAllBackups = new Button { Content = BackupSpaceWording.ShowAllBackupsButton };
        AutomationProperties.SetAutomationId(_showAllBackups, "showAllBackups");
        _showAllBackups.Click += (_, _) => ShowAllBackups();
        panel.Children.Add(_showAllBackups);

        // Shown as stored BEFORE listening, so opening the pane writes nothing.
        _limits.SelectedIndex = IndexOf(Stored);
        _putBack = new SettingsControlPutBack<BackupSpaceLimit>(
            settings, () => Shown ?? Stored, () => Stored, stored => _limits.SelectedIndex = IndexOf(stored));
        _limits.SelectionChanged += (_, _) => Choose();

        Root = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = SettingsWindow.PanePadding,
        };
        AppSettings.BackupSpaceLimitChanged += LimitChanged;
        WorkspaceViewModel.BackupsRead += FollowTheFrontFolderSoon;
        App.AWindowCameToTheFront += FollowTheFrontFolderSoon;
        FollowTheFrontFolder();
    }

    /// <summary>The Settings window is closing: nothing is heard after this.</summary>
    public void Detach()
    {
        AppSettings.BackupSpaceLimitChanged -= LimitChanged;
        WorkspaceViewModel.BackupsRead -= FollowTheFrontFolderSoon;
        App.AWindowCameToTheFront -= FollowTheFrontFolderSoon;
        _asked++;
    }

    // ---- The limit -------------------------------------------------------------------

    private BackupSpaceLimit Stored => BackupSpaceLimit.Reading(_settings.BackupSpaceLimit);

    private BackupSpaceLimit? Shown => _limits.SelectedIndex < 0 ? null : BackupSpaceLimit.All[_limits.SelectedIndex];

    private static int IndexOf(BackupSpaceLimit limit) => BackupSpaceLimit.All.ToList().IndexOf(limit);

    private async void Choose()
    {
        if (Shown is not { } choice) return;
        // As the Preview pane: the choice shows at once, the step is made off
        // this thread, and a refused one goes back to what is stored. The trail
        // line is for a choice made here, so an Undo of it writes none.
        if (!await _putBack.ChooseAsync(choice, _settings.ChangeBackupSpaceLimitAsync)) return;
        ActivityTrail.Note(ActivityTrail.Event.BackupSpaceLimitChosen, BackupSpaceWording.LimitChosenTrail);
    }

    /// <summary>A new limit is stored, chosen here or put back by Undo.</summary>
    private void LimitChanged() => _dispatcher.TryEnqueue(() =>
    {
        _putBack.ShowWhatIsStored();
        ShowWhatWasMeasured();
    });

    // ---- The folder in front ---------------------------------------------------------

    /// <summary>Reads the folder in front again, once what is happening now is over.</summary>
    internal void FollowTheFrontFolderSoon() => _dispatcher.TryEnqueue(FollowTheFrontFolder);

    private async void FollowTheFrontFolder()
    {
        MainWindow? front = App.FrontmostFolderWindow();
        string? folder = front?.Workspace.WorkspacePath;
        int asked = ++_asked;
        _folderName.Text = folder is null ? "" : System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(folder));
        _folderName.Visibility = folder is not null && App.SeveralFoldersAreOpen() ? Visibility.Visible : Visibility.Collapsed;
        _showAllBackups.IsEnabled = front is { Workspace.BackupItems.Count: > 0 };
        if (!WorkingFolder.IsTheSame(folder, _measuredFolder)) _entries = null;
        ShowWhatWasMeasured();
        if (folder is null) return;
        string courses = Workspace.CoursesDirectory(folder);
        IReadOnlyList<BackupSpace.Entry> measured = await Task.Run(() => BackupSpace.Entries(courses));
        if (asked != _asked) return;
        _entries = measured;
        _measuredFolder = folder;
        ShowWhatWasMeasured();
    }

    private void ShowWhatWasMeasured()
    {
        _uses.Text = _entries is { } counted ? BackupSpaceWording.Uses(BackupSpace.InUse(counted)) : BackupSpaceWording.PaneTitle;
        bool isOver = _entries is { } entries && BackupSpace.TheTeachersOwnPassTheLimit(entries, Stored);
        _overTheLimitWords.Text = isOver ? BackupSpaceWording.OverTheLimit(BackupSpace.InUseByTheTeachersOwn(_entries!)) : "";
        _overTheLimit.Visibility = isOver ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Brings the window of the folder counted here to the front and opens All Backups in it. Settings stays open.</summary>
    private static void ShowAllBackups()
    {
        if (App.FrontmostFolderWindow() is not { } window) return;
        if (window.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter
            { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } minimized) minimized.Restore();
        window.Activate();
        _ = window.SidebarPane.ShowAllBackups();
    }
}
