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
/// #801's tab gives it its last row: <c>ShareBarSlot.Child = new
/// PlanShareBarView(course, workingFolder);</c>. It scrolls when a year's
/// notices are taller than <see cref="Tallest"/>, so the plan above is never
/// squeezed out of the window.
/// </remarks>
public sealed class PlanShareBarView : UserControl
{
    // MARK: - Stored properties

    private const double Tallest = 280;

    private readonly Course _course;
    private readonly string _folder;
    private readonly PlanShareRunner _share = new();
    private readonly StackPanel _rows = new() { Spacing = 8 };

    private IReadOnlyList<PlanShareMarker> _markers = Array.Empty<PlanShareMarker>();
    private IReadOnlyDictionary<int, PlanShareBefore> _befores = new Dictionary<int, PlanShareBefore>();

    /// <summary>Before the first share this year: protect it with a password.</summary>
    private bool _protects;

    /// <summary>A share without a password: keep the answer keys in.</summary>
    private bool _includesAnswerKeys;

    private bool _isAsking;

    // MARK: - Computed properties

    private static int ThisYear => SchoolYear.StartingYear(DateOnly.FromDateTime(DateTime.Now));

    private PlanShareMarker? Current => _markers.FirstOrDefault(marker => marker.Year == ThisYear);

    /// <summary>While a run is under way, or a later try puts one back by itself, nothing here can start another.</summary>
    private bool IsBusy =>
        _isAsking || _share.IsUnderWay
        || string.Equals(PlanShareLaterTries.Shared.CourseFolder, _course.DirectoryPath, StringComparison.OrdinalIgnoreCase);

    // MARK: - Initializer

    public PlanShareBarView(Course course, string workingFolder)
    {
        _course = course;
        _folder = workingFolder;
        AutomationProperties.SetAutomationId(this, "planShareBar");
        Content = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = Themed("DividerStrokeColorDefaultBrush"),
            Child = new ScrollViewer
            {
                Content = _rows, MaxHeight = Tallest, Padding = new Thickness(12, 8, 12, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        Loaded += (_, _) =>
        {
            _share.PropertyChanged += RunChanged;
            PlanShareLaterTries.Shared.Changed += FilesChanged;
            PlanShareWatcher.Shared.Changed += FilesChanged;
            ReadTheFiles();
        };
        Unloaded += (_, _) =>
        {
            _share.PropertyChanged -= RunChanged;
            PlanShareLaterTries.Shared.Changed -= FilesChanged;
            PlanShareWatcher.Shared.Changed -= FilesChanged;
        };
    }

    // MARK: - Functions

    private void RunChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(PlanShareRunner.IsUnderWay) or nameof(PlanShareRunner.Ending)) FilesChanged();
    }

    private void FilesChanged() => DispatcherQueue.TryEnqueue(ReadTheFiles);

    private void ReadTheFiles()
    {
        _markers = PlanSharing.Markers(_course.DirectoryPath);
        _befores = PlanShareBefore.All(_course.DirectoryPath);
        Draw();
    }

    // ---- Drawing -----------------------------------------------------------

    private void Draw()
    {
        _rows.Children.Clear();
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
        if (marker is not null) _rows.Children.Add(Row(null, StopButton(marker)));
    }

    /// <summary>Before the first share this school year.</summary>
    private void AddNotShared()
    {
        AddLine(PlanSharingWording.SharedThroughCloudflare, isSecondary: true);
        if (_course.Configuration.DeployTarget == "netlify") AddLine(PlanSharingWording.NetlifyTeacher, isSecondary: true);
        AddPutBackLine(ThisYear);
        var choices = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        CheckBox keys = AnswerKeysBox();
        var protect = new CheckBox { Content = PlanSharingWording.Protect, IsChecked = _protects };
        AutomationProperties.SetAutomationId(protect, "planShareProtect");
        keys.Visibility = _protects ? Visibility.Collapsed : Visibility.Visible;
        protect.Click += (_, _) =>
        {
            _protects = protect.IsChecked == true;
            keys.Visibility = _protects ? Visibility.Collapsed : Visibility.Visible;
        };
        choices.Children.Add(protect);
        choices.Children.Add(keys);
        _rows.Children.Add(Row(choices, ActionButton(PlanSharingWording.Share, "planShareButton",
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
            AddLine(PlanSharingWording.AnswerKeysLeftOut.Replace("{n}", PlanSharing.Written(marker.AnswerKeysLeftOut)), isSecondary: true);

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
        _rows.Children.Add(Row(marker.AskedForProtection ? null : AnswerKeysBox(), actions.ToArray()));
    }

    /// <summary>An earlier school year still shared.</summary>
    private void AddEarlier(PlanShareMarker marker)
    {
        TextBlock line = Line(PlanSharingWording.EarlierYear.Replace("{year}", marker.YearLabel).Replace("{address}", marker.Address), isSecondary: true);
        line.IsTextSelectionEnabled = true;
        _rows.Children.Add(Row(line, StopButton(marker)));
        if (NoticeFor(marker) is not null || marker.Bar == PlanShareBar.Unfinished || marker.NewPasswordWaiting || ShowsAnOldCopy(marker))
            AddStatus(marker);
        AddPutBackLine(marker.Year);
    }

    private void AddAddress(PlanShareMarker marker)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (Uri.TryCreate(marker.Address, UriKind.Absolute, out Uri? address) && address.Scheme == Uri.UriSchemeHttps)
        {
            var link = new HyperlinkButton { Content = marker.Address, Padding = new Thickness(0) };
            AutomationProperties.SetAutomationId(link, "planShareAddress");
            link.Click += (_, _) => ExternalLinks.Open(address);
            line.Children.Add(link);
        }
        else
        {
            line.Children.Add(Line(marker.Address, isSecondary: false));
        }
        var copy = new Button { Content = PlanSharingWording.CopyLink };
        AutomationProperties.SetAutomationId(copy, "planShareCopyLink");
        copy.Click += async (_, _) => await ClipboardCopy.CopyAsync(new PicturesMissingDialog.WindowsClipboard(), marker.Address);
        line.Children.Add(copy);
        _rows.Children.Add(line);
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
        var symbol = new FontIcon { Glyph = Glyphs.Warning, FontSize = 14, Foreground = Themed("SystemFillColorCautionBrush") };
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
        var box = new CheckBox { Content = PlanSharingWording.IncludeAnswerKeys, IsChecked = _includesAnswerKeys };
        AutomationProperties.SetAutomationId(box, "planShareAnswerKeys");
        box.Click += (_, _) => _includesAnswerKeys = box.IsChecked == true;
        return box;
    }

    private Button StopButton(PlanShareMarker marker) =>
        ActionButton(PlanSharingWording.StopSharing, "planShareStop", async () => await AskAboutStopping(marker));

    private Button ActionButton(string words, string identifier, Action press)
    {
        var button = new Button { Content = words, IsEnabled = !IsBusy };
        AutomationProperties.SetAutomationId(button, identifier);
        button.Click += (_, _) => press();
        return button;
    }

    private static Grid Row(FrameworkElement? left, params Button[] actions)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (left is not null) row.Children.Add(left);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (Button action in actions) buttons.Children.Add(action);
        Grid.SetColumn(buttons, 1);
        row.Children.Add(buttons);
        return row;
    }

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
        var dialog = new ContentDialog
        {
            Title = PlanSharingWording.StopTitle.Replace("{year}", marker.YearLabel),
            Content = FormBuilders.DialogExplanation(PlanSharingWording.StopMessage.Replace("{address}", marker.Address)),
            PrimaryButtonText = PlanSharingWording.StopSharing,
            CloseButtonText = StopQuestionWording.CancelButton,
            XamlRoot = XamlRoot,
        };
        AutomationProperties.SetAutomationId(dialog, "planShareStopQuestion");
        DialogButtons.AskWithNoDefault(dialog);
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) Stop(marker);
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
