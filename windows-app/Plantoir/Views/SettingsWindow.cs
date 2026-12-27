using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;
using Windows.Graphics;

namespace Plantoir.Views;

/// <summary>The sections of File ▸ Settings…, in the mac's order.</summary>
public enum SettingsSection
{
    /// <summary>Whether tips show (#851).</summary>
    General,
    Assistant,
    /// <summary>Where Preview opens (#514).</summary>
    Preview,
    /// <summary>Obsidian's add-ons for diagrams and graphs (#581).</summary>
    Obsidian,
    Deploying,
    Backups,
    /// <summary>Setting up Claude Code or Codex (#903).</summary>
    OtherAssistants,
}

/// <summary>
/// File ▸ Settings… (#491; Russell's ruling of 2026-10-15): ONE Settings
/// window with a section per subject — General (#851), Assistant, Preview (#514), Obsidian
/// (#581) and Deploying — matching the mac's Plantoir ▸ Settings.
/// </summary>
/// <remarks>
/// <para><b>A window, not a ContentDialog</b> (what it was until #491, as
/// <c>AssistantSettingsDialog</c>). WinUI shows ONE ContentDialog per window
/// at a time — measured, the limit is per XamlRoot: a second window shows its
/// own while the first's is up, and a second in the SAME window throws
/// <c>0x80000019</c>. The new-course wizard IS a ContentDialog, so Open
/// Settings… from inside it could not show Settings as a dialog without
/// closing the wizard and losing what was typed. A modeless window can come
/// forward beside it, and the wizard follows the ID live. Rejected, with
/// Russell, on #491: a Deploying pane inside the assistant's settings dialog,
/// and keeping the field in a course's settings with a "for every course"
/// label.</para>
///
/// <para><b>One at a time.</b> <see cref="Show"/> brings an open window forward
/// on the section asked for rather than opening a second. It never keeps the
/// app running: the app quits when its last MAIN window closes
/// (<c>App.QuitTime</c>), which first calls <see cref="NoteBeforeQuit"/> so a
/// change still in the field reaches the trail.</para>
/// </remarks>
public sealed class SettingsWindow : Window
{
    private static SettingsWindow? _open;

    private readonly NavigationView _navigation;
    private readonly NavigationViewItem _generalItem;
    private readonly NavigationViewItem _assistantItem;
    private readonly NavigationViewItem _previewItem;
    private readonly NavigationViewItem _obsidianItem;
    private readonly NavigationViewItem _deployingItem;
    private readonly NavigationViewItem _backupsItem;
    private readonly NavigationViewItem _otherAssistantsItem;

    /// <summary>
    /// The space round every section's content. Leading: where NavigationView
    /// puts the section's title, so the two line up. Trailing: the
    /// scrollbar's gutter, since WinUI draws it over the content.
    /// </summary>
    internal static readonly Thickness PanePadding = new(56, 0, 20, 0);

    private readonly GeneralSettingsPane _general;
    private readonly AssistantSettingsPane _assistant;
    private readonly PreviewSettingsPane _preview;
    private readonly ObsidianSettingsPane _obsidian;
    private readonly DeployingSettingsPane _deploying;
    private readonly BackupsSettingsPane _backups;
    private readonly OtherAssistantsSettingsPane _otherAssistants;

    /// <summary>The Help button's name to UI Automation, whichever pane shows.</summary>
    internal const string HelpButtonId = "settingsHelpButton";

    /// <summary>
    /// The pane, and under it at the lower right the Help button of that pane
    /// (#886, rulings 274.2 and 271). Outside the pane's own scrolling, so it
    /// is always seen; after the pane, so Tab reaches it last.
    /// </summary>
    private readonly Grid _frame = new();
    private readonly Border _paneSlot = new();
    private readonly Border _helpSlot = new()
    {
        HorizontalAlignment = HorizontalAlignment.Right,
        Margin = new Thickness(PanePadding.Left, 12, PanePadding.Right, 20),
    };

    private SettingsSection _shown;
    private bool _shownOnce;

    /// <summary>
    /// Opens Settings on <paramref name="section"/>, or brings the open window
    /// forward and shows that section.
    /// </summary>
    /// <param name="fromReviseWith">Revise With ▸ Set Up an Assistant… asked, for the trail.</param>
    public static void Show(SettingsSection section, bool fromReviseWith = false)
    {
        if (_open is { } open)
        {
            open.Select(section, fromReviseWith);
            open.Activate();
            return;
        }
        var window = new SettingsWindow();
        _open = window;
        window.Select(section, fromReviseWith);
        window.Activate();
    }

    /// <summary>The section File ▸ Settings… opens on: the one last chosen, or the first in the list.</summary>
    public static SettingsSection LastChosen() => App.Settings.LastSettingsSection switch
    {
        "deploying" => SettingsSection.Deploying,
        "backups" => SettingsSection.Backups,
        "preview" => SettingsSection.Preview,
        "obsidian" => SettingsSection.Obsidian,
        "otherAssistants" => SettingsSection.OtherAssistants,
        "assistant" => SettingsSection.Assistant,
        _ => SettingsSection.General,
    };

    /// <summary>
    /// Called at the top of <c>App.QuitTime</c>: <c>Application.Exit</c> may
    /// end the process without raising this window's Closed, and a changed
    /// Account ID still in the field would never reach the trail.
    /// </summary>
    public static void NoteBeforeQuit()
    {
        CommitWhatIsTyped();
        try { _open?._assistant.DetachFromStores(); }
        catch (Exception ex) { App.LogDiagnostic($"Settings at quit: {ex.Message}"); }
    }

    /// <summary>
    /// Begins the write of an Account ID typed and not yet committed, and
    /// nothing else: the window stays as it is, since an update's installer
    /// may not start. The write is waited for with
    /// <c>AppSettings.WhenTheChangesInHandEnd</c>. On the windows' thread.
    /// </summary>
    public static void CommitWhatIsTyped()
    {
        try { _ = _open?._deploying.NoteTheChange(); }
        catch (Exception ex) { App.LogDiagnostic($"finishing Settings: {ex.Message}"); }
    }

    private SettingsWindow()
    {
        Title = "Settings";
        try { SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop(); } catch { }

        _general = new GeneralSettingsPane(App.Settings, App.Tips);
        _assistant = new AssistantSettingsPane(App.Settings);
        _preview = new PreviewSettingsPane(App.Settings);
        _obsidian = new ObsidianSettingsPane(App.Settings);
        _deploying = new DeployingSettingsPane(App.Settings);
        _backups = new BackupsSettingsPane(App.Settings);
        _otherAssistants = new OtherAssistantsSettingsPane(App.AssistantSetUps);

        _generalItem = new NavigationViewItem
        {
            Content = Plantoir.Core.Models.TipsWording.PaneTitle,
            Icon = new FontIcon { Glyph = Glyphs.Settings },
            Tag = SettingsSection.General,
        };
        AutomationProperties.SetAutomationId(_generalItem, "settingsGeneral");
        _assistantItem = new NavigationViewItem
        {
            Content = "Assistant",
            Icon = new FontIcon { Glyph = "" },   // a speech bubble
            Tag = SettingsSection.Assistant,
        };
        AutomationProperties.SetAutomationId(_assistantItem, "settingsAssistant");
        _previewItem = new NavigationViewItem
        {
            Content = Plantoir.Core.Models.PreviewStartPage.PaneTitle,
            Icon = new FontIcon { Glyph = Glyphs.Play },
            Tag = SettingsSection.Preview,
        };
        AutomationProperties.SetAutomationId(_previewItem, "settingsPreview");
        _obsidianItem = new NavigationViewItem
        {
            Content = Plantoir.Core.Models.ObsidianFigureAddOnsWording.PaneTitle,
            Icon = new FontIcon { Glyph = Glyphs.Edit },   // the sidebar's Open in Obsidian glyph
            Tag = SettingsSection.Obsidian,
        };
        AutomationProperties.SetAutomationId(_obsidianItem, "settingsObsidian");
        _deployingItem = new NavigationViewItem
        {
            Content = "Deploying",
            Icon = new FontIcon { Glyph = Glyphs.Send },
            Tag = SettingsSection.Deploying,
        };
        AutomationProperties.SetAutomationId(_deployingItem, "settingsDeploying");
        _backupsItem = new NavigationViewItem
        {
            Content = Plantoir.Core.Models.BackupSpaceWording.PaneTitle,
            Icon = new FontIcon { Glyph = Glyphs.Restore },   // the sidebar's own for a backup
            Tag = SettingsSection.Backups,
        };
        AutomationProperties.SetAutomationId(_backupsItem, "settingsBackups");
        _otherAssistantsItem = new NavigationViewItem
        {
            Content = Plantoir.Core.Models.SetUp.AssistantSetUpWording.PaneTitle,
            Icon = new FontIcon { Glyph = Glyphs.People },
            Tag = SettingsSection.OtherAssistants,
        };
        AutomationProperties.SetAutomationId(_otherAssistantsItem, "settingsOtherAssistants");

        _navigation = new NavigationView
        {
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
            IsSettingsVisible = false,
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsPaneToggleButtonVisible = false,
            OpenPaneLength = 200,
            IsTitleBarAutoPaddingEnabled = false,
        };
        _navigation.MenuItems.Add(_generalItem);
        _navigation.MenuItems.Add(_assistantItem);
        _navigation.MenuItems.Add(_previewItem);
        _navigation.MenuItems.Add(_obsidianItem);
        _navigation.MenuItems.Add(_deployingItem);
        _navigation.MenuItems.Add(_backupsItem);
        _navigation.MenuItems.Add(_otherAssistantsItem);
        _frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(_helpSlot, 1);
        _frame.Children.Add(_paneSlot);
        _frame.Children.Add(_helpSlot);
        _navigation.Content = _frame;
        _navigation.SelectionChanged += (_, args) =>
        {
            if (args.SelectedItem is NavigationViewItem { Tag: SettingsSection section }) ShowSection(section);
        };
        AutomationProperties.SetAutomationId(_navigation, "settingsWindow");

        // Content BEFORE WindowTheme.Apply: it hooks the root's theme changes
        // only when Content is already a FrameworkElement.
        Content = _navigation;
        WindowTheme.Apply(this);   // the title bar follows dark/light mode

        SizeAndPlace();
        try { AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Plantoir.ico")); }
        catch { /* a missing icon must never stop the window */ }

        // The line File ▸ Settings… has always written, once per opening.
        ActivityTrail.Note(
            ActivityTrail.Event.AppSettingsOpened,
            $"opened Settings — the assistant is set to {AssistModelChoice.Label(App.Settings.AssistantModelChoice).ToLowerInvariant()}");

        // Settings is MODELESS: a teacher who types an ID and clicks back into
        // the main window raises no LostFocus on the field (focus within this
        // window has not moved), so without this no line would be written
        // until Settings closed — perhaps hours later, or never before a crash.
        // Leaving the window is leaving the field.
        Activated += (activated, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) _ = _deploying.NoteTheChange();
            else _backups.FollowTheFrontFolderSoon();
        };

        // Leaving Settings waits for a change in hand, as it waited for the
        // step itself when the step was made on this thread (#949 E1d): the
        // ID typed is committed, then the close goes ahead once every change
        // begun is made or refused, so a refused one can still put its
        // control back. The second close finds nothing in hand.
        AppWindow.Closing += async (closing, args) =>
        {
            _ = _deploying.NoteTheChange();
            if (!App.Settings.AChangeIsInHand) return;
            args.Cancel = true;
            await App.Settings.WhenTheChangesInHandEnd();
            Close();
        };

        Closed += (_, _) =>
        {
            _ = _deploying.NoteTheChange();
            _general.Detach();
            _assistant.DetachFromStores();
            _backups.Detach();
            _otherAssistants.Detach();
            if (ReferenceEquals(_open, this)) _open = null;
        };
    }

    private bool _askedFromReviseWith;

    private void Select(SettingsSection section, bool fromReviseWith)
    {
        bool isShownAlready = _shownOnce && _shown == section;
        _askedFromReviseWith = fromReviseWith;
        var item = section switch
        {
            SettingsSection.Deploying => _deployingItem,
            SettingsSection.Backups => _backupsItem,
            SettingsSection.Preview => _previewItem,
            SettingsSection.Obsidian => _obsidianItem,
            SettingsSection.OtherAssistants => _otherAssistantsItem,
            SettingsSection.Assistant => _assistantItem,
            _ => _generalItem,
        };
        if (!ReferenceEquals(_navigation.SelectedItem, item)) _navigation.SelectedItem = item;
        // Directly as well: SelectionChanged is not promised before the view
        // has loaded, and showing the same section twice changes nothing.
        ShowSection(section);
        _askedFromReviseWith = false;
        if (isShownAlready && fromReviseWith) _otherAssistants.CameOnShow(fromReviseWith);
    }

    private void ShowSection(SettingsSection section)
    {
        if (_shownOnce && section == _shown) return;
        _shownOnce = true;
        // Leaving Deploying is leaving the field: its change is recorded now.
        if (_shown == SettingsSection.Deploying && section != SettingsSection.Deploying) _ = _deploying.NoteTheChange();
        _shown = section;
        (_navigation.Header, _paneSlot.Child) = section switch
        {
            SettingsSection.Deploying => ((object)"Deploying", (UIElement)_deploying.Root),
            SettingsSection.Backups => (Plantoir.Core.Models.BackupSpaceWording.PaneTitle, _backups.Root),
            SettingsSection.Preview => (Plantoir.Core.Models.PreviewStartPage.PaneTitle, _preview.Root),
            SettingsSection.Obsidian => (Plantoir.Core.Models.ObsidianFigureAddOnsWording.PaneTitle, _obsidian.Root),
            SettingsSection.OtherAssistants => (Plantoir.Core.Models.SetUp.AssistantSetUpWording.PaneTitle, _otherAssistants.Root),
            SettingsSection.Assistant => ("Assistant", _assistant.Root),
            _ => (Plantoir.Core.Models.TipsWording.PaneTitle, _general.Root),
        };
        if (section == SettingsSection.OtherAssistants) _otherAssistants.CameOnShow(_askedFromReviseWith);
        string remembered = section switch
        {
            SettingsSection.Deploying => "deploying",
            SettingsSection.Backups => "backups",
            SettingsSection.Preview => "preview",
            SettingsSection.Obsidian => "obsidian",
            SettingsSection.OtherAssistants => "otherAssistants",
            SettingsSection.Assistant => "assistant",
            _ => "general",
        };
        ShowTheHelpButton(SettingsHelpPages.For(remembered));
        if (App.Settings.LastSettingsSection != remembered)
        {
            App.Settings.LastSettingsSection = remembered;
            try { App.Settings.Save(); } catch { }
        }
    }

    /// <summary>
    /// The pane's own button, in place of the last pane's: a new one for each
    /// page, so F1 is always the page of the pane showing. No page, no button.
    /// </summary>
    private void ShowTheHelpButton(DialogHelpPage? page) =>
        _helpSlot.Child = page is null ? null : DialogHelp.ButtonFor(page, HelpButtonId);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    /// <summary>
    /// About 760 × 600 effective pixels, centred on the display's work area, with
    /// a minimum that keeps both sections readable. AppWindow speaks raw pixels,
    /// so the sizes are scaled by this window's DPI.
    /// </summary>
    private void SizeAndPlace()
    {
        double scale = 1.0;
        try { scale = Math.Max(1.0, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0); }
        catch { }
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(760 * scale), workArea.Width);
        int height = Math.Min((int)(600 * scale), workArea.Height);
        AppWindow.Resize(new SizeInt32(width, height));
        AppWindow.Move(new PointInt32(workArea.X + (workArea.Width - width) / 2,
                                      workArea.Y + (workArea.Height - height) / 2));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(560 * scale);
            presenter.PreferredMinimumHeight = (int)(420 * scale);
            presenter.IsMinimizable = false;
        }
    }
}
