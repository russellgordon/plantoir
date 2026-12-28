using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;

namespace Plantoir.Views;

/// <summary>
/// A section's Coverage tab (#811, the mac's <c>CoverageTabView</c>): the
/// curriculum coverage map every build of the section writes beside its site,
/// under the lines that say how old it is and its one button; or, while there
/// is none, the empty tab; or, when the guarded view cannot be made, a sentence
/// saying so and nothing loaded. What is shown is Core's
/// (<see cref="CoverageTabDisplay"/>), every word the contract's
/// (<see cref="CoverageTabWording"/>).
/// </summary>
/// <remarks>
/// <para><b>It never reads the map's record while it draws.</b> The record is
/// <see cref="SectionCoverage"/>'s, read by the section's page at the moments
/// <c>readingTheRecord</c> names; the page then has this view drawn again.
/// Drawing does ask the page whether the folder waits, which looks at the
/// lease files on the disk, as the page's Preview button does.</para>
///
/// <para><b>The map is shown by <see cref="GuardedSite"/></b>, the Planning
/// tab's, with the section's <c>.coverage-tab</c> as the only folder it may
/// read. The web view lasts as long as the section's page does, so a switch
/// back to the tab finds the map where the teacher left it; a new build's map
/// (a new file name) is loaded in its place. It is closed when the page leaves
/// the window (<see cref="LetGo"/>).</para>
/// </remarks>
public sealed class CoverageTabView : UserControl
{
    private readonly string _folder;
    private readonly string _courseCode;
    private readonly int _section;

    /// <summary>What only the section's page knows: builds under way, and where its preview is.</summary>
    private readonly Func<CoverageTabDisplay.Facts> _underWay;

    /// <summary>Whether the folder or the course lets no build start just now, and the reason when it has words.</summary>
    private readonly Func<(bool Waits, string? Why)> _folderWaits;

    private readonly Action<CoverageLink> _openCode;

    /// <summary>Make the Map (Again): the page's own, which never takes the teacher off this tab.</summary>
    private readonly Action _makeAgain;

    /// <summary>Gives the keyboard to Coverage in the section's bar, as it was held: with the ring for a teacher using the keys.</summary>
    private readonly Action<FocusState> _keyboardToTheTab;

    private bool _obsidianIsInstalled;

    private WebView2? _web;
    private GuardedSite? _site;
    private Task? _making;
    private bool _couldNotShow;
    private string? _pageOnScreen;
    private bool _hasLetGo;

    /// <summary>What the lines were last drawn from.</summary>
    private string? _drawn;
    private string? _clickLineSaid;

    private readonly Grid _header = new() { Padding = new Thickness(16, 10, 16, 10), ColumnSpacing = 12, BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly StackPanel _lines = new() { Spacing = 4 };
    private readonly Grid _mapArea = new() { MinHeight = 0 };
    private readonly ScrollViewer _instead = new()
    {
        Padding = new Thickness(16), Visibility = Visibility.Collapsed,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    /// <summary>Above the title while the map cannot be shown, and never over an empty tab (ruling 288.5).</summary>
    private readonly Grid _cannotShowMark = StatusColour.MarkAboveATitle();
    private readonly TextBlock _title = new()
    {
        FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
    };
    private readonly TextBlock _description = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Opacity = 0.7 };
    private readonly StackPanel _emptyLines = new() { Spacing = 8 };

    private readonly Button _makeAgainButton = MakeButton("makeTheMapAgain");
    private readonly Button _makeButton = MakeButton("makeTheMap");

    /// <summary>Round each button: a greyed one opens no tooltip (#1017), and these have to say why they are grey.</summary>
    private readonly Border _makeAgainFrame = Frame();
    private readonly Border _makeFrame = Frame();

    public CoverageTabView(string folder, string courseCode, int section, Func<CoverageTabDisplay.Facts> underWay,
                           Func<(bool Waits, string? Why)> folderWaits, Action<CoverageLink> openCode, Action makeAgain,
                           Action<FocusState> keyboardToTheTab)
    {
        _folder = folder;
        _courseCode = courseCode;
        _section = section;
        _underWay = underWay;
        _folderWaits = folderWaits;
        _openCode = openCode;
        _makeAgain = makeAgain;
        _keyboardToTheTab = keyboardToTheTab;
        LookForObsidian();

        _makeAgainFrame.Child = _makeAgainButton;
        _makeFrame.Child = _makeButton;
        _makeFrame.HorizontalAlignment = HorizontalAlignment.Center;
        _makeAgainFrame.VerticalAlignment = VerticalAlignment.Top;
        _makeAgainButton.Click += (_, _) => _makeAgain();
        _makeButton.Click += (_, _) => _makeAgain();

        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_makeAgainFrame, 1);
        _header.Children.Add(_lines);
        _header.Children.Add(_makeAgainFrame);

        AutomationProperties.SetAutomationId(_title, "coverageInsteadTitle");
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);
        AutomationProperties.SetAutomationId(_description, "coverageInsteadDescription");
        AutomationProperties.SetAutomationId(_instead, "coverageInstead");
        var instead = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Spacing = 8, MaxWidth = 460,
        };
        instead.Children.Add(_cannotShowMark);
        instead.Children.Add(_title);
        instead.Children.Add(_description);
        instead.Children.Add(_emptyLines);
        instead.Children.Add(_makeFrame);
        _instead.Content = instead;

        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 0 });
        Grid.SetRow(_mapArea, 1);
        Grid.SetRow(_instead, 1);
        rows.Children.Add(_header);
        rows.Children.Add(_mapArea);
        rows.Children.Add(_instead);
        Content = rows;

        FollowTheTheme();
        Loaded += (_, _) => { if (Visibility == Visibility.Visible) Draw(); };
        ActualThemeChanged += (_, _) =>
        {
            FollowTheTheme();
            _drawn = null;   // the lines' colours are the theme's
            if (Visibility == Visibility.Visible) Draw();
        };
    }

    private static Button MakeButton(string words)
    {
        Button button = WrapRow.Saying(new Button(), CoverageTabWording.Sentence(words), TextAlignment.Center);
        AutomationProperties.SetAutomationId(button, "coverageMakeAgainButton");
        return button;
    }

    private static Border Frame() => new() { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };

    private static Brush Themed(string name) => (Brush)Application.Current.Resources[name];

    private SectionCoverage.Entry Entry => SectionCoverage.Shared.EntryOf(_folder, _courseCode, _section);

    // ---- What the section's page asks -----------------------------------------

    /// <summary>
    /// The tab appeared, its record just read: drawn, and one trail line
    /// (<c>looked at a section's curriculum coverage</c>).
    /// </summary>
    internal void Appear()
    {
        Draw();
        if (Entry is { Reading: { } reading } entry)
            NoteTheLook(CoverageTabTrail.LookedText(reading, entry.Changed, couldShow: !_couldNotShow));
    }

    private void NoteTheLook(string words) =>
        ActivityTrail.Note(ActivityTrail.Event.SectionCoverageLookedAt, words, _courseCode, _section);

    /// <summary>Whether Obsidian is installed: looked at when the record is, never while drawing.</summary>
    internal void LookForObsidian() => _obsidianIsInstalled = FolderActions.ObsidianIsInstalled;

    /// <summary>Whether the keyboard is in this view.</summary>
    internal bool ContainsFocus()
    {
        if (XamlRoot is not { } root || FocusManager.GetFocusedElement(root) is not DependencyObject focused) return false;
        for (DependencyObject? node = focused; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, this)) return true;
        return false;
    }

    /// <summary>Draws what the tab shows now. The lines are made again only when they changed.</summary>
    internal void Draw()
    {
        if (_hasLetGo) return;
        var entry = Entry;
        var face = CoverageTabDisplay.For(CoverageTabDisplay.FactsFor(entry, _underWay() with
        {
            CanShowThePage = !_couldNotShow,
            ObsidianInstalled = _obsidianIsInstalled,
        }));
        bool showsTheMap = face.Kind == CoverageTabDisplay.FaceKind.Map;
        Button shown = showsTheMap ? _makeAgainButton : _makeButton;
        var (waits, why) = _folderWaits();
        bool canBePressed = face.ButtonEnabled && !waits;
        // Read, and the keyboard moved off a button about to grey or go, BEFORE it does:
        // after, Windows has already sent it to whatever is next.
        FocusState onMakeTheMap = _makeButton.FocusState, onMakeAgain = _makeAgainButton.FocusState;
        FocusState held = onMakeTheMap != FocusState.Unfocused ? onMakeTheMap : onMakeAgain;
        var keyboardGoes = CoverageTabDisplay.KeyboardAfter(
            onMakeTheMap != FocusState.Unfocused, onMakeAgain != FocusState.Unfocused, face.Kind, canBePressed);
        if (keyboardGoes == CoverageTabDisplay.KeyboardGoes.ToTheCoverageTab) _keyboardToTheTab(held);
        _header.Visibility = _mapArea.Visibility = showsTheMap ? Visibility.Visible : Visibility.Collapsed;
        _instead.Visibility = showsTheMap ? Visibility.Collapsed : Visibility.Visible;
        _makeFrame.Visibility = face.Kind == CoverageTabDisplay.FaceKind.Empty ? Visibility.Visible : Visibility.Collapsed;
        DrawTheButton(shown, showsTheMap ? _makeAgainFrame : _makeFrame, canBePressed, why);
        DrawTheWords(face, entry);
        // The first map takes the empty tab, and its button, away.
        if (keyboardGoes == CoverageTabDisplay.KeyboardGoes.ToTheOtherButton) shown.Focus(held);
        if (showsTheMap) ShowTheMap();
    }

    /// <summary>The page has left the window, or the window is closing: the web view is closed with it. Safe twice.</summary>
    internal void LetGo()
    {
        _hasLetGo = true;
        CloseTheView();
    }

    // ---- The words and the button ------------------------------------------------

    private static void DrawTheButton(Button button, Border frame, bool canBePressed, string? why)
    {
        button.IsEnabled = canBePressed;
        string help = why ?? CoverageTabWording.Sentence("makeHelp");
        ToolTipService.SetToolTip(frame, help);
        AutomationProperties.SetHelpText(button, help);
    }

    private void DrawTheWords(CoverageTabDisplay.Face face, SectionCoverage.Entry entry)
    {
        string when = CoverageTabWording.When(entry.Reading?.Record?.StartedAtUtc);
        string reason = entry.Refresh.Reason ?? "";
        string? clickLine = face.Kind == CoverageTabDisplay.FaceKind.Map ? entry.ClickLine : null;
        string drawing = string.Join('\n', face.Kind, face.Description, string.Join(' ', face.Lines), when, reason, clickLine);
        if (drawing == _drawn) return;
        _drawn = drawing;

        _lines.Children.Clear();
        _emptyLines.Children.Clear();
        if (face.Kind != CoverageTabDisplay.FaceKind.Map)
        {
            bool cannotShow = face.Kind == CoverageTabDisplay.FaceKind.CannotShow;
            _cannotShowMark.Visibility = cannotShow ? Visibility.Visible : Visibility.Collapsed;
            _title.Text = CoverageTabWording.Sentence(cannotShow ? "cannotShowTitle" : "emptyTitle");
            _description.Text = CoverageTabWording.Sentence(face.Description ?? "emptyDescription");
            foreach (string key in face.Lines)
            {
                TextBlock line = Line(CoverageTabWording.Sentence(key, when, reason: reason), "coverageLine-" + key, isSecondary: true);
                line.TextAlignment = TextAlignment.Center;
                _emptyLines.Children.Add(line);
            }
            _clickLineSaid = null;
            return;
        }
        foreach (string key in face.Lines)
        {
            string words = CoverageTabWording.Sentence(key, when, reason: reason);
            _lines.Children.Add(CoverageTabWording.CautionLines.Contains(key)
                ? Caution(words)
                : Line(words, "coverageLine-" + key, isSecondary: key is "asOf" or "clickHint"));
        }
        if (clickLine is not null)
        {
            TextBlock said = Line(clickLine, "coverageClickLine", isSecondary: false);
            _lines.Children.Add(said);
            // The click opened nothing, and the keyboard stays in the map: Narrator is told why.
            if (clickLine != _clickLineSaid)
                FrameworkElementAutomationPeer.CreatePeerForElement(said)?.RaiseNotificationEvent(
                    AutomationNotificationKind.Other, AutomationNotificationProcessing.All, clickLine, "coverageClickLine");
        }
        _clickLineSaid = clickLine;
    }

    private static TextBlock Line(string words, string automationId, bool isSecondary)
    {
        var line = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap };
        if (isSecondary) line.Foreground = Themed("TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(line, automationId);
        return line;
    }

    /// <summary>A line saying the map may be out of date: the caution symbol before it, and its label before the words for a screen reader (<c>cautionRule</c>).</summary>
    private static Grid Caution(string words)
    {
        var row = new Grid { ColumnSpacing = 6 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var symbol = new FontIcon
        {
            Glyph = Glyphs.Warning, FontSize = 14, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0),
        };
        StatusColour.Wear(symbol, StatusKind.Warning);
        AutomationProperties.SetAccessibilityView(symbol, AccessibilityView.Raw);
        TextBlock sentence = Line(words, "coverageCaution", isSecondary: false);
        AutomationProperties.SetName(sentence, CoverageTabWording.Sentence("cautionLabel") + ": " + words);
        Grid.SetColumn(sentence, 1);
        row.Children.Add(symbol);
        row.Children.Add(sentence);
        return row;
    }

    // ---- The map -------------------------------------------------------------------

    /// <summary>
    /// Loads the record's page, unless the view is on it already. The record is
    /// asked again after the wait for the view, so the page loaded is the one
    /// the lines above it are about.
    /// </summary>
    /// <param name="cameBack">This follows a view whose browser had stopped, so it is not tried a third time.</param>
    private async void ShowTheMap(bool cameBack = false)
    {
        if (_hasLetGo || !IsLoaded || _couldNotShow || Entry.Reading is not { Page: not null } reading) return;
        await (_making ??= MakeTheViewAsync(reading.Folder));
        if (_hasLetGo) return;
        if (_couldNotShow)
        {
            Draw();
            return;
        }
        if (_site is not { } site || Entry.Reading?.Page is not { } page
            || string.Equals(page, _pageOnScreen, StringComparison.OrdinalIgnoreCase)) return;
        _pageOnScreen = page;
        try { site.Show(page); }
        catch (Exception error)
        {
            App.LogDiagnostic($"Coverage tab for {_courseCode}/{_section}: the web view did not answer: {error.Message}");
            LocalPagesEnvironment.ItsBrowserHasStopped();
            CloseTheView();
            if (!cameBack) ShowTheMap(cameBack: true);
        }
    }

    /// <summary>Makes the guarded view, or sets <see cref="_couldNotShow"/> and says so once on the trail. Never throws.</summary>
    private async Task MakeTheViewAsync(string coverageFolder)
    {
        var web = new WebView2 { MinHeight = 0 };
        AutomationProperties.SetAutomationId(web, "coverageWebView");
        AutomationProperties.SetName(web, CoverageTabWording.Sentence("tabCoverage"));
        _web = web;
        _mapArea.Children.Add(web);
        try
        {
            LocalSiteGuard guard = CoverageNavigation.GuardFor(coverageFolder);
            if (guard.RootAddress is null) throw new InvalidOperationException("the map's folder has no address the guard can serve");
            CoreWebView2Environment environment = await LocalPagesEnvironment.GetAsync();
            await web.EnsureCoreWebView2Async(environment,
                LocalPagesEnvironment.ControllerOptions(environment, LocalPagesEnvironment.CoverageProfile));
            if (!ReferenceEquals(web, _web)) return;   // let go of meanwhile
            CoreWebView2 core = web.CoreWebView2;
            GuardedSite site = GuardedSite.Attach(core, environment, guard, new GuardedSite.Options(
                                   (address, newWindow, clicked) => CoverageNavigation.Decide(address, newWindow, clicked, guard),
                                   OpenOutside: null,
                                   HandToTheApp: ACodeWasClicked,
                                   CoverageNavigation.ContentSecurityPolicy,
                                   AllowPrint: false), App.LogDiagnostic)
                               ?? throw new InvalidOperationException("the guards could not be put in place");
            // For a test run ONLY (--state-dir): the page the view is on, on a
            // neighbour of the web view, whose own peer says nothing (PlanningTabView).
            if (AppDataRoot.IsRedirected)
                core.NavigationCompleted += (_, done) =>
                    AutomationProperties.SetItemStatus(_makeAgainButton, $"{(done.IsSuccess ? "loaded" : "failed")} {core.Source}");
            _site = site;
            FollowTheTheme();
        }
        catch (Exception error)
        {
            if (!ReferenceEquals(web, _web)) return;
            App.LogDiagnostic($"Coverage tab for {_courseCode}/{_section}: the guarded view could not be made: {error.Message}");
            _couldNotShow = true;
            CloseTheView();
            NoteTheLook(CoverageTabTrail.ByKey["couldNotShow"]);
        }
    }

    /// <summary>A click on a code, once the web view has finished telling of it: what follows may ask a question.</summary>
    private void ACodeWasClicked(string address) => DispatcherQueue?.TryEnqueue(() =>
    {
        if (!_hasLetGo && CoverageLink.Parse(address) is { } link) _openCode(link);
    });

    private void CloseTheView()
    {
        WebView2? web = _web;
        _web = null;
        _site = null;
        _making = null;
        _pageOnScreen = null;
        if (web is null) return;
        _mapArea.Children.Remove(web);
        try { web.Close(); }
        catch (Exception error) { App.LogDiagnostic($"Coverage tab for {_courseCode}/{_section}: the web view could not be closed: {error.Message}"); }
    }

    private void FollowTheTheme()
    {
        _header.BorderBrush = Themed("DividerStrokeColorDefaultBrush");
        _site?.FollowTheme(ActualTheme == ElementTheme.Dark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light);
    }
}
