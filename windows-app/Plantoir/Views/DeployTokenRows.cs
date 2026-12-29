using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// One destination's token in File ▸ Settings ▸ Deploying (#921, #1129; the
/// mac's <c>DeployTokenRows</c>): the token as dots or "None yet", Add Token…
/// or Remove Token and Change Token…, and the status line with Check Again.
/// What it says and when is <see cref="DeployTokenPanel"/>'s; every word is
/// <see cref="DeployTokenWording"/>'s. The token itself is never read here.
/// </summary>
public sealed class DeployTokenRows
{
    public StackPanel Root { get; }

    private readonly DeployTokenPanel _panel;
    private readonly string _id;
    private readonly TextBlock _value;
    private readonly Button _add, _remove, _change, _checkAgain;
    private readonly StackPanel _statusLine;
    private readonly ProgressRing _ring;
    private readonly FontIcon _tick;
    private readonly Grid _refusedMark;
    private readonly TextBlock _status;
    private string _statusSaid = "";
    private bool _asking;

    public DeployTokenRows(DeployTokenPanel panel)
    {
        _panel = panel;
        _id = DeployTokenAnswer.LauncherTarget(panel.Destination);

        _value = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(_value, _id + "TokenValue");
        _add = NewButton(DeployTokenWording.AddButton, "AddTokenButton", ChangeAsync);
        _remove = NewButton(DeployTokenWording.RemoveButton, "RemoveTokenButton", RemoveAsync);
        _change = NewButton(DeployTokenWording.ChangeButton, "ChangeTokenButton", ChangeAsync);

        _ring = new ProgressRing { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(_ring, AccessibilityView.Raw);
        _tick = new FontIcon
        {
            Glyph = Glyphs.CheckMark, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorSuccessBrush"],
        };
        AutomationProperties.SetAccessibilityView(_tick, AccessibilityView.Raw);
        _refusedMark = RefusedEntry.Mark(14);
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 400, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(_status, _id + "TokenStatus");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _checkAgain = NewButton(DeployTokenWording.CheckAgainButton, "CheckTokenAgainButton", _panel.CheckAsync);
        _statusLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _ring, _tick, _refusedMark, _status, _checkAgain } };

        Root = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                FormBuilders.LabeledRow(DeployTokenWording.TokenLabel, _value),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _add, _change, _remove } },
                _statusLine,
            },
        };
        // Followed only while it is on screen.
        Root.Loaded += (_, _) =>
        {
            _panel.Changed -= Refresh;
            _panel.Changed += Refresh;
            Refresh();
        };
        Root.Unloaded += (_, _) => _panel.Changed -= Refresh;
        Refresh();
    }

    private Button NewButton(string words, string id, Func<Task> press)
    {
        var button = new Button { Content = words };
        AutomationProperties.SetAutomationId(button, _id + id);
        button.Click += async (_, _) => await press();
        return button;
    }

    private void Refresh()
    {
        DateTimeOffset now = DateTimeOffset.Now;
        // Dots, never the token: the app cannot read it.
        _value.Text = _panel.HasNoToken ? DeployTokenWording.StatusNotConnected : _panel.HasSavedToken ? "••••••••••••" : "";
        AutomationProperties.SetAccessibilityView(_value, _panel.HasNoToken ? AccessibilityView.Content : AccessibilityView.Raw);
        _add.Visibility = Shown(_panel.HasNoToken);
        _change.Visibility = _remove.Visibility = Shown(!_panel.HasNoToken);
        _add.IsEnabled = _panel.CanAdd;
        _change.IsEnabled = _panel.CanChange;
        _remove.IsEnabled = _panel.CanRemove;

        bool checking = _panel.Status == DeployTokenPanel.StatusKind.Checking;
        _statusLine.Visibility = Shown(_panel.ShowsTheStatusLine);
        _ring.IsActive = checking;
        _ring.Visibility = Shown(checking);
        _tick.Visibility = Shown(_panel.IsConnected(now, TimeZoneInfo.Local));
        string words = _panel.StatusLine(now, TimeZoneInfo.Local);
        bool changed = _statusSaid != words;
        _statusSaid = words;
        // Red after its circle for a token that does not work; the triangle for one that ends (ruling 278.1).
        _refusedMark.Visibility = Shown(_panel.SavedTokenIsRefused);
        StatusKind? trouble = _panel.SavedTokenIsRefused ? StatusKind.Blocking
                            : _panel.SavedTokenEnds(now, TimeZoneInfo.Local) ? StatusKind.Warning
                            : null;
        StatusColour.Say(_status, words, trouble);
        _checkAgain.IsEnabled = !checking;
        if (changed && _status.IsLoaded)
            FrameworkElementAutomationPeer.CreatePeerForElement(_status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    // ---- The box and its questions -----------------------------------------

    /// <summary>
    /// The box, then a question about the class websites if the answer opens
    /// one, then the box again while the token is checked once more. One
    /// dialog at a time, never one over another: a window may show only one.
    /// </summary>
    private async Task ChangeAsync()
    {
        if (_asking || DialogGate.IsOpen(Root.XamlRoot)) return;
        _asking = true;
        try
        {
            _panel.BeginChange();
            Func<Task>? atOnce = null;
            while (true)
            {
                await ShowTheBoxAsync(atOnce);
                if (_panel.Question is not { } question) return;
                var dialog = FactsQuestionDialog.Make(question, _id + "TokenWebsites");
                DialogHelp.Give(dialog, DialogHelpPages.DeployTokens);
                bool canTryAgain = _panel.TheGoAheadChangesNothing;
                if (canTryAgain) DialogButtons.GoAheadChangesNothing(dialog);
                dialog.XamlRoot = Root.XamlRoot;
                switch (await DialogButtons.ShowAsync(dialog))
                {
                    case ContentDialogResult.Primary: atOnce = canTryAgain ? _panel.TryAgainAsync : _panel.UseAnywayAsync; break;
                    case ContentDialogResult.Secondary: atOnce = _panel.UseAnywayAsync; break;
                    default: return;
                }
            }
        }
        // The type alone: the pasted token is in hand here.
        catch (Exception problem) { App.LogDiagnostic($"the token window could not be shown: {problem.GetType().Name}"); }
        finally
        {
            _asking = false;
            _panel.KeepTheOldToken();   // a question still open was cancelled
            _panel.EndChange();
        }
    }

    private async Task ShowTheBoxAsync(Func<Task>? atOnce)
    {
        string service = DeployTokenAnswer.ServiceName(_panel.Destination);
        CredentialRequest request = _panel.Destination switch
        {
            DeployTokenDestination.Cloudflare => CredentialRequests.CloudflareToken,
            // Made as the window opens: its link carries the end date to fill in (#669).
            DeployTokenDestination.GitHub => CredentialRequests.GitHubTokenOn(DateOnly.FromDateTime(DateTime.Today)),
            _ => CredentialRequests.NetlifyToken,
        };

        var box = new PasswordBox { Header = request.FieldLabel, Password = _panel.PasteForTheBox };
        AutomationProperties.SetAutomationId(box, _id + "TokenField");
        var entry = new RefusedEntry(box, null);
        TextBlock problem = RefusedEntry.NewSentence(_id + "TokenProblem");
        var ring = new ProgressRing { Width = 16, Height = 16 };
        var busy = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { ring, new TextBlock { Text = DeployTokenWording.Filled(DeployTokenWording.CheckingNewToken, ("service", service)), TextWrapping = TextWrapping.Wrap } },
        };
        var content = CredentialRequestPanel.Build(request);
        // Greyed with the box while a token is checked, or the focus would move
        // to a link and Enter would open the browser.
        var links = content.Children.OfType<HyperlinkButton>().ToList();
        foreach (UIElement part in new UIElement[] { entry, StatusColour.WithItsMarkWhenItFailed(problem), busy }) content.Children.Add(part);

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            Title = DeployTokenWording.Filled(_panel.IsAdding ? DeployTokenWording.AddTitle : DeployTokenWording.ChangeTitle, ("service", service)),
            Content = new ScrollViewer { Content = content },
            PrimaryButtonText = DeployTokenWording.ChangeConfirm,
            CloseButtonText = DeployTokenWording.CancelButton,
        };
        AutomationProperties.SetAutomationId(dialog, _id + "TokenWindow");
        DialogHelp.Give(dialog, DialogHelpPages.DeployTokens);

        void Show()
        {
            bool saving = _panel.IsSaving;
            box.IsEnabled = !saving;
            foreach (HyperlinkButton link in links) link.IsEnabled = !saving;
            ring.IsActive = saving;
            busy.Visibility = Shown(saving);
            entry.Show(_panel.SheetProblemIsTheToken ? _panel.SheetProblem : null);
            // A token turned away is marked in its box; what failed has the circle before its line (ruling 282.2).
            if (_panel.SheetProblemIsTheToken) StatusColour.Wear(problem, StatusKind.Blocking);
            else StatusColour.WearThatItFailed(problem);
            RefusedEntry.Say(problem, _panel.SheetProblem);
            DialogButtons.EnablePrimary(dialog, !saving && box.Password.Trim().Length > 0);
            DialogButtons.EnableClose(dialog, !saving);
        }
        async Task Send(Func<Task> save)
        {
            await save();
            // Saved, or a question to ask: this window closes first.
            if (!_panel.IsShowingChange || _panel.Question is not null) dialog.Hide();
            // Turned away: back to the box, to paste again.
            else box.Focus(FocusState.Programmatic);
        }

        box.PasswordChanged += (_, _) => Show();
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            if (!_panel.IsSaving) await Send(() => _panel.SaveAsync(box.Password));
        };
        // Escape too waits for a check under way: the token may already be saved.
        dialog.Closing += (_, args) => args.Cancel = _panel.IsSaving;
        dialog.Opened += async (_, _) =>
        {
            Show();
            if (atOnce is not null) await Send(atOnce);
        };
        _panel.Changed += Show;
        try
        {
            Show();
            await ShowWithTheFirstFocusInAsync(dialog, box);
        }
        finally { _panel.Changed -= Show; }
    }

    /// <summary>
    /// The window opens with the keyboard in the token box, not on the link
    /// above it, where WinUI puts a dialog's first focus. Sent there before it
    /// lands and listened for only while the window is up, as Class Dates does
    /// (<c>SectionScheduleDialog</c>, which says what was measured).
    /// </summary>
    private static async Task ShowWithTheFirstFocusInAsync(ContentDialog dialog, Control box)
    {
        bool hasLanded = false;
        bool IsInside(DependencyObject? element)
        {
            for (var step = element; step is not null; step = VisualTreeHelper.GetParent(step))
                if (ReferenceEquals(step, dialog)) return true;
            return false;
        }
        void SendItToTheBox(object? sender, GettingFocusEventArgs args)
        {
            if (hasLanded || !box.IsEnabled || !IsInside(args.NewFocusedElement)) return;
            // The person's own click or a move within the window is left alone.
            if (args.FocusState == FocusState.Pointer || IsInside(args.OldFocusedElement)) hasLanded = true;
            else if (!ReferenceEquals(args.NewFocusedElement, box)) args.TrySetNewFocusedElement(box);
        }
        void ItHasLanded(object? sender, FocusManagerGotFocusEventArgs args) => hasLanded |= IsInside(args.NewFocusedElement);

        FocusManager.GettingFocus += SendItToTheBox;
        FocusManager.GotFocus += ItHasLanded;
        try { await DialogButtons.ShowAsync(dialog); }
        finally
        {
            FocusManager.GettingFocus -= SendItToTheBox;
            FocusManager.GotFocus -= ItHasLanded;
        }
    }

    private async Task RemoveAsync()
    {
        if (_asking || DialogGate.IsOpen(Root.XamlRoot)) return;
        _asking = true;
        try
        {
            var dialog = FactsQuestionDialog.Make(DeployTokenWording.RemoveQuestion(_panel.Destination), _id + "RemoveToken");
            DialogHelp.Give(dialog, DialogHelpPages.DeployTokens);
            dialog.XamlRoot = Root.XamlRoot;
            if (await DialogButtons.ShowAsync(dialog) == ContentDialogResult.Primary) await _panel.RemoveAsync();
        }
        catch (Exception problem) { App.LogDiagnostic($"the remove question could not be shown: {problem.GetType().Name}"); }
        finally { _asking = false; }
    }
}
