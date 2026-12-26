using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The foot of a course's Planning tab (#824, the mac's <c>PlanShareBar</c>):
/// share the unit plans as a small website of their own, one for each school
/// year, with a password or without. What it shows is read from the markers a
/// share leaves (<see cref="PlanSharing.Markers"/>), never remembered here, so
/// a share made from a terminal reads the same.
/// </summary>
/// <remarks>
/// <para>#801's tab holds it in its last row (<see cref="PlanningTabView.ShareBarSlot"/>),
/// which says how tall it may be; what is taller scrolls here, so the plan
/// above is never squeezed out of the window. Nothing in it is cut off at the
/// side: words wrap, and a row's controls go on to more lines
/// (<see cref="WrapRow"/>).</para>
///
/// <para>It is drawn again only when what it says has changed, since a redraw
/// takes the keyboard from the button it is on: when a run or a later try
/// begins or ends, when a look clears a notice, and at each of the tab's own
/// looks (<see cref="LookAgain"/>), which is how a share made from a terminal,
/// another destination chosen on Settings and a new school year reach it.</para>
/// </remarks>
public sealed class PlanShareBarView : UserControl
{
    // MARK: - Stored properties

    private readonly Course _course;
    private readonly string _folder;
    private PlanShareRunner _share = new();
    private readonly ScrollViewer _scroller;

    /// <summary>The rows on screen; while <see cref="Draw"/> is at work, the ones being made.</summary>
    private StackPanel _rows = NoRowsYet();

    private IReadOnlyList<PlanShareMarker> _markers = Array.Empty<PlanShareMarker>();
    private IReadOnlyDictionary<int, PlanShareBefore> _befores = new Dictionary<int, PlanShareBefore>();

    /// <summary>Before the first share this year: protect it with a password.</summary>
    private bool _protects;

    /// <summary>A share without a password: keep the answer keys in.</summary>
    private bool _includesAnswerKeys;

    private bool _isAsking;

    private readonly Border _frame;

    /// <summary>Whether this bar is told of runs, later tries and looks.</summary>
    private bool _follows;

    /// <summary>What the bar was last drawn from.</summary>
    private string? _drawn;

    // MARK: - Computed properties

    private static int ThisYear => SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));

    private PlanShareMarker? Current => _markers.FirstOrDefault(marker => marker.Year == ThisYear);

    /// <summary>While a run is under way, or a later try puts one back by itself, nothing here can start another; nor while the folder's drive is not connected (#1068).</summary>
    private bool IsBusy =>
        WorkingFolderDrive.IsAway(_folder) || _isAsking || _share.IsUnderWay
        || string.Equals(PlanShareLaterTries.Shared.CourseFolder, _course.DirectoryPath, StringComparison.OrdinalIgnoreCase);

    // MARK: - Initializer

    public PlanShareBarView(Course course, string workingFolder)
    {
        _course = course;
        _folder = workingFolder;
        // The scroll bar is laid 16 over the content's edge, so that much is left for it.
        _scroller = new ScrollViewer
        {
            Content = _rows, Padding = new Thickness(16, 8, 16, 8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        // On the scroller: a UserControl has no automation peer, so an id on it never reaches the tree.
        AutomationProperties.SetAutomationId(_scroller, "planShareBar");
        _frame = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Themed("DividerStrokeColorDefaultBrush"), Child = _scroller };
        Content = _frame;
        Loaded += (_, _) =>
        {
            Follow(true);
            ReadTheFiles();
        };
        Unloaded += (_, _) => { if (!IsLoaded) Follow(false); };   // WinUI can raise a late one for a view that is back
        ActualThemeChanged += (_, _) =>
        {
            _frame.BorderBrush = Themed("DividerStrokeColorDefaultBrush");
            _drawn = null;   // its colours were taken from the other theme
            ReadTheFiles();
        };
    }

    // MARK: - Functions

    /// <summary>The tab is looking again (<c>PlanningTabView.LookAgain</c>).</summary>
    internal void LookAgain() => ReadTheFiles();

    /// <summary>
    /// The course's page has left the window, or the window is closing, which
    /// WinUI need not tell a view of. A run under way goes on: its dialog and
    /// Plantoir's quitting look after it. Safe twice.
    /// </summary>
    internal void LetGo() => Follow(false);

    /// <summary>
    /// The page an Undo makes anew goes on with this one's ticks and its run:
    /// a tick for a password must not come off by itself, and a run still under
    /// way has to grey the new bar's buttons and tell it when it ends.
    /// </summary>
    internal void TakeOverFrom(PlanShareBarView earlier)
    {
        bool follows = _follows;
        Follow(false);
        _share = earlier._share;
        _protects = earlier._protects;
        _includesAnswerKeys = earlier._includesAnswerKeys;
        _drawn = null;
        Follow(follows);
        if (follows) ReadTheFiles();
    }

    private void Follow(bool follows)
    {
        if (follows == _follows) return;
        _follows = follows;
        if (follows)
        {
            _share.PropertyChanged += RunChanged;
            PlanShareLaterTries.Shared.Changed += FilesChanged;
            PlanShareWatcher.Shared.Changed += FilesChanged;
        }
        else
        {
            _share.PropertyChanged -= RunChanged;
            PlanShareLaterTries.Shared.Changed -= FilesChanged;
            PlanShareWatcher.Shared.Changed -= FilesChanged;
        }
    }

    private void RunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(PlanShareRunner.IsUnderWay) or nameof(PlanShareRunner.Ending)) FilesChanged();
    }

    private void FilesChanged() => DispatcherQueue.TryEnqueue(ReadTheFiles);

    /// <summary>
    /// Every look comes through here, on the window's thread. One that goes
    /// wrong, as it reads or as it draws, leaves the rows that are there; the
    /// next look tries again.
    /// </summary>
    private void ReadTheFiles()
    {
        try
        {
            ReadThenDraw();
        }
        catch (Exception problem)
        {
            App.LogDiagnostic($"Share bar for {_course.Code}: a look went wrong, and its rows stay as they were: {problem}");
        }
    }

    private void ReadThenDraw()
    {
        // A folder that is not there says nothing about its shares: they stay as last read.
        if (!WorkingFolderDrive.IsAway(_folder))
        {
            IReadOnlyList<PlanShareMarker> markers = PlanSharing.Markers(_course.DirectoryPath);
            _befores = PlanShareBefore.All(_course.DirectoryPath);
            _markers = markers;   // both or neither
        }
        string says = WhatItSays();
        if (says == _drawn) return;
        // Forgotten first, so that after a drawing that throws the next look
        // draws again.
        _drawn = null;
        Draw();
        _drawn = says;
    }

    /// <summary>Everything <see cref="Draw"/> reads but the two ticks, which their own boxes show.</summary>
    private string WhatItSays()
    {
        var says = new System.Text.StringBuilder();
        says.Append(ThisYear).Append('\n').Append(_course.Configuration.DeployTarget).Append('\n').Append(IsBusy);
        foreach (PlanShareMarker marker in _markers)
            says.Append('\n').Append(marker.Year).Append(' ').Append(IsStopping(marker)).Append(' ').Append(marker.Data.ToJsonString());
        foreach (KeyValuePair<int, PlanShareBefore> before in _befores.OrderBy(before => before.Key))
            says.Append('\n').Append(before.Key).Append(' ').Append(before.Value);
        return says.ToString();
    }

    // ---- Drawing -----------------------------------------------------------

    private static StackPanel NoRowsYet() => new() { Spacing = 8 };

    /// <summary>The new rows are all made before they take the old ones' place, so the bar is never without its controls.</summary>
    private void Draw()
    {
        StackPanel onScreen = _rows;
        _rows = NoRowsYet();
        try
        {
            AddTheRows();
        }
        catch
        {
            _rows = onScreen;
            throw;
        }
        _scroller.Content = _rows;
    }

    private void AddTheRows()
    {
        int thisYear = ThisYear;
        if (IsNotPutBack(thisYear)) AddNotPutBack(thisYear, Current);
        else if (Current is { } marker) AddShared(marker);
        else AddNotShared();
        foreach (PlanShareMarker earlier in _markers.Where(marker => marker.Year != thisYear))
        {
            if (IsNotPutBack(earlier.Year)) AddNotPutBack(earlier.Year, earlier);
            else AddEarlier(earlier);
        }
        foreach (int year in _befores.Keys.Where(year => year != thisYear && IsNotPutBack(year)
                                                     && _markers.All(marker => marker.Year != year)).OrderByDescending(year => year))
            AddNotPutBack(year, null);
    }

    private PlanShareBefore? Before(int year) => _befores.TryGetValue(year, out PlanShareBefore? before) ? before : null;

    private bool IsNotPutBack(int year) => Before(year)?.Phase == PlanSharePhase.Sending;

    /// <summary>
    /// A stopped share still to be put back: what may be open, Try Again, and
    /// Stop Sharing when there is an address. Nothing that shares: a share puts
    /// the stopped one back first.
    /// </summary>
    private void AddNotPutBack(int year, PlanShareMarker? marker)
    {
        if (marker is not null) AddAddress(marker);
        AddNotice(PlanSharing.NotPutBackNotice(Before(year)?.AskedForProtection ?? false, inTheSheet: false),
                  () => Run(share => share.PutBack(Work(year)), warns: false));
        if (marker is not null) _rows.Children.Add(Row(Array.Empty<UIElement>(), StopButton(marker)));
    }

    /// <summary>Before the first share this school year.</summary>
    private void AddNotShared()
    {
        AddLine(PlanSharingWording.SharedThroughCloudflare, isSecondary: true);
        if (_course.Configuration.DeployTarget == "netlify") AddLine(PlanSharingWording.NetlifyTeacher, isSecondary: true);
        AddPutBackLine(ThisYear);
        CheckBox keys = AnswerKeysBox();
        CheckBox protect = WrapRow.Saying(new CheckBox { IsChecked = _protects }, PlanSharingWording.Protect, TextAlignment.Left);
        AutomationProperties.SetAutomationId(protect, "planShareProtect");
        keys.Visibility = _protects ? Visibility.Collapsed : Visibility.Visible;
        protect.Click += (_, _) =>
        {
            _protects = protect.IsChecked == true;
            keys.Visibility = _protects ? Visibility.Collapsed : Visibility.Visible;
        };
        _rows.Children.Add(Row(new UIElement[] { protect, keys }, ActionButton(PlanSharingWording.Share, "planShareButton",
            () => Choose(_protects ? PlanShareChoice.ShareProtected : PlanShareChoice.ShareOpen))));
    }

    /// <summary>Once shared this school year.</summary>
    private void AddShared(PlanShareMarker marker)
    {
        AddAddress(marker);
        AddStatus(marker);
        AddPutBackLine(marker.Year);
        if (PlanSharing.FloodSentence(marker) is { } flood) AddLine(flood, isSecondary: true);
        if (marker.LastShared is { } when)
            AddLine(PlanSharingWording.LastShared.Replace("{when}", when.ToString("g", System.Globalization.CultureInfo.CurrentCulture)), isSecondary: true);
        if (!marker.IsProtected && marker.AnswerKeysLeftOut > 0)
            AddLine((marker.AnswerKeysLeftOut == 1 ? PlanSharingWording.AnswerKeysLeftOutOne
                : PlanSharingWording.AnswerKeysLeftOut).Replace("{n}", PlanSharing.Written(marker.AnswerKeysLeftOut)), isSecondary: true);

        var actions = new List<Button> { ActionButton(PlanSharingWording.ShareAgain, "planShareAgain", () => Choose(PlanShareChoice.ShareAgain)) };
        if (marker.AskedForProtection)
        {
            Button change = ActionButton(PlanSharingWording.ChangePassword, "planShareChangePassword", () => Choose(PlanShareChoice.ChangePassword));
            ToolTipService.SetToolTip(change, PlanSharingWording.ChangePasswordNote);
            AutomationProperties.SetHelpText(change, PlanSharingWording.ChangePasswordNote);
            actions.Add(change);
            actions.Add(ActionButton(PlanSharingWording.RemovePassword, "planShareRemovePassword", () => Choose(PlanShareChoice.RemovePassword)));
        }
        else
        {
            actions.Add(ActionButton(PlanSharingWording.AddPassword, "planShareAddPassword", () => Choose(PlanShareChoice.AddPassword)));
        }
        actions.Add(StopButton(marker));
        _rows.Children.Add(Row(marker.AskedForProtection ? Array.Empty<UIElement>() : new UIElement[] { AnswerKeysBox() }, actions.ToArray()));
    }

    /// <summary>An earlier school year still shared.</summary>
    private void AddEarlier(PlanShareMarker marker)
    {
        TextBlock line = Line(PlanSharingWording.EarlierYear.Replace("{year}", marker.YearLabel).Replace("{address}", marker.Address), isSecondary: true);
        line.IsTextSelectionEnabled = true;
        _rows.Children.Add(Row(new UIElement[] { line }, StopButton(marker)));
        if (NoticeFor(marker) is not null || marker.Bar == PlanShareBar.Unfinished || marker.NewPasswordWaiting || ShowsAnOldCopy(marker))
            AddStatus(marker);
        AddPutBackLine(marker.Year);
    }

    private void AddAddress(PlanShareMarker marker)
    {
        FrameworkElement shown;
        if (Uri.TryCreate(marker.Address, UriKind.Absolute, out Uri? address) && address.Scheme == Uri.UriSchemeHttps)
        {
            HyperlinkButton link = WrapRow.Saying(new HyperlinkButton { Padding = new Thickness(0) }, marker.Address, TextAlignment.Left);
            AutomationProperties.SetAutomationId(link, "planShareAddress");
            link.Click += (_, _) => ExternalLinks.Open(address);
            shown = link;
        }
        else
        {
            shown = Line(marker.Address, isSecondary: false);
        }
        Button copy = WrapRow.Saying(new Button(), PlanSharingWording.CopyLink, TextAlignment.Center);
        AutomationProperties.SetAutomationId(copy, "planShareCopyLink");
        copy.Click += async (_, _) => await ClipboardCopy.CopyAsync(new PicturesMissingDialog.WindowsClipboard(), marker.Address);
        _rows.Children.Add(new WrapRow(new UIElement[] { shown, copy }, Array.Empty<UIElement>(), spacing: 8));
    }

    /// <summary>What the share is, never more than the site does (<c>barCases</c>).</summary>
    private void AddStatus(PlanShareMarker marker)
    {
        if (NoticeFor(marker) is { } notice)
            AddNotice(notice, notice.TryAgain is { } choice ? () => TryAgain(choice, marker) : null);
        else if (marker.Bar == PlanShareBar.Unfinished)
            AddWarning(PlanSharingWording.LastShareUnfinished, "planShareUnfinished");
        else
            AddLine(marker.Bar == PlanShareBar.Protected ? PlanSharingWording.WithPassword : PlanSharingWording.OpenToAnyone, isSecondary: false);
        if (IsStopping(marker)) return;
        if (marker.NewPasswordWaiting) AddWarning(PlanSharingWording.NewPasswordNotInUse, "planShareNewPasswordWaiting");
        if (ShowsAnOldCopy(marker)) AddLine(PlanSharingWording.OldCopyStillThere, isSecondary: true, "planShareOldCopy");
    }

    /// <summary>After a share stopped by a power cut was put back: one line, until the next share.</summary>
    private void AddPutBackLine(int year)
    {
        if (PlanSharing.SaysTheLastShareDidNotFinish(Before(year)))
            AddLine(PlanSharingWording.PutBackAfterStopping, isSecondary: false, "planSharePutBackLine");
    }

    private bool IsStopping(PlanShareMarker marker) =>
        _share.IsUnderWay && _share.Choice == PlanShareChoice.Stop && _share.Work?.Year == marker.Year;

    private PlanShareNotice? NoticeFor(PlanShareMarker marker) =>
        PlanSharing.Notice(marker, IsStopping(marker), isEarlierYear: marker.Year != ThisYear);

    private static bool ShowsAnOldCopy(PlanShareMarker marker) => PlanSharing.ShowsOldCopies(marker.Data, null);

    // ---- Pieces --------------------------------------------------------------

    private void AddNotice(PlanShareNotice notice, Action? tryAgain) =>
        _rows.Children.Add(PlanShareNoticeView.Make(notice, "planShareNotice",
            tryAgain is null ? null : ActionButton(PlanSharingWording.TryAgain, "planShareTryAgain", tryAgain)));

    private void AddWarning(string words, string identifier)
    {
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var symbol = new FontIcon { Glyph = Glyphs.Warning, FontSize = 14, IsTextScaleFactorEnabled = false, Foreground = Themed("SystemFillColorCautionBrush") };
        AutomationProperties.SetAccessibilityView(symbol, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        TextBlock sentence = Line(words, isSecondary: false, identifier);
        Grid.SetColumn(sentence, 1);
        line.Children.Add(symbol);
        line.Children.Add(sentence);
        _rows.Children.Add(line);
    }

    private void AddLine(string words, bool isSecondary, string identifier = "") => _rows.Children.Add(Line(words, isSecondary, identifier));

    private static TextBlock Line(string words, bool isSecondary, string identifier = "")
    {
        var line = new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (isSecondary) line.Foreground = Themed("TextFillColorSecondaryBrush");
        if (identifier.Length > 0) AutomationProperties.SetAutomationId(line, identifier);
        return line;
    }

    private CheckBox AnswerKeysBox()
    {
        CheckBox box = WrapRow.Saying(new CheckBox { IsChecked = _includesAnswerKeys }, PlanSharingWording.IncludeAnswerKeys, TextAlignment.Left);
        AutomationProperties.SetAutomationId(box, "planShareAnswerKeys");
        box.Click += (_, _) => _includesAnswerKeys = box.IsChecked == true;
        return box;
    }

    private Button StopButton(PlanShareMarker marker) =>
        ActionButton(PlanSharingWording.StopSharing, "planShareStop", async () => await AskAboutStopping(marker));

    private Button ActionButton(string words, string identifier, Action press)
    {
        Button button = WrapRow.Saying(new Button { IsEnabled = !IsBusy }, words, TextAlignment.Center);
        AutomationProperties.SetAutomationId(button, identifier);
        button.Click += async (_, _) => { if (await MainWindow.TheFolderIsThereAsync(XamlRoot)) press(); };   // #1068, ruling 225.5
        return button;
    }

    /// <summary>The actions at the right, beside what the row says while there is room and under it when there is not.</summary>
    private static WrapRow Row(IReadOnlyCollection<UIElement> left, params Button[] actions) => new(left, actions, spacing: 8);

    private static Brush Themed(string key) => (Brush)Application.Current.Resources[key];

    // ---- Doing it --------------------------------------------------------------

    private PlanShareWork Work(int year) => new(_folder, _course, year, App.Settings.CloudflareAccountId);

    /// <summary>The public-address question, when it is owed, comes after the two tables, so it can say what goes.</summary>
    private void Choose(PlanShareChoice choice) =>
        Run(share => share.Start(Work(ThisYear), choice, _includesAnswerKeys), PlanSharing.Warns(Current?.AskedForProtection, choice));

    /// <summary>A Stop Sharing was agreed to already, so its Try Again asks nothing.</summary>
    private void TryAgain(PlanShareChoice choice, PlanShareMarker marker)
    {
        if (choice == PlanShareChoice.Stop) Stop(marker);
        else Choose(choice);
    }

    private void Stop(PlanShareMarker marker) =>
        Run(share => share.Start(Work(marker.Year), PlanShareChoice.Stop, includeAnswerKeys: false), warns: false);

    /// <summary>An address that is stopped is gone for good, and Undo does not bring it back: this asks first, with no default.</summary>
    private async Task AskAboutStopping(PlanShareMarker marker)
    {
        if (IsBusy || DialogGate.IsOpen(XamlRoot)) return;
        var dialog = FactsQuestionDialog.Make(PlanSharing.StopQuestion(marker.YearLabel, marker.Address), "planShareStopQuestion");
        dialog.XamlRoot = XamlRoot;
        if (await DialogButtons.ShowAsync(dialog) == ContentDialogResult.Primary) Stop(marker);
    }

    private async void Run(Func<PlanShareRunner, bool> start, bool warns)
    {
        if (IsBusy || DialogGate.IsOpen(XamlRoot)) return;
        _isAsking = true;
        try
        {
            start(_share);
            // Neither started nor ended: Plantoir is quitting.
            if (!_share.CourseWasBusy && !_share.IsUnderWay && _share.Ending is null) return;
            if (!_share.CourseWasBusy)
            {
                var dialog = new PlanShareDialog(_share, XamlRoot, warns, _includesAnswerKeys,
                                                 earlierYearShared: _markers.Any(marker => marker.Year != ThisYear));
                await dialog.ShowUntilDone();
            }
            if (_share.CourseWasBusy) await SayTheCourseIsBusy();
        }
        catch (Exception problem)
        {
            App.LogDiagnostic($"sharing unit plans could not be shown: {problem.Message}");
        }
        finally
        {
            _isAsking = false;
            ReadTheFiles();
        }
    }

    private async Task SayTheCourseIsBusy()
    {
        var dialog = new ContentDialog
        {
            Title = PlanSharingWording.Share,
            Content = FormBuilders.DialogExplanation(PlanSharingWording.CourseBusy),
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, "planShareCourseBusy");
        await dialog.ShowAsync();
    }
}
