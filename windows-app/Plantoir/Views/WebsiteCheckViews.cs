using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The website check in words (#1233, the mac's <c>WebsiteCheckLines</c>): how
/// far it is, with Cancel, and then what it found, in one or two quiet lines.
/// Under the website's address when a deploy ends, and inside
/// <see cref="WebsiteCheckBand"/> when the teacher asked for it.
/// </summary>
/// <remarks>
/// The Human Interface Guidelines, Progress indicators: "When possible, use a
/// determinate progress indicator" and "If people can interrupt a process
/// without causing negative side effects, include a Cancel button."
/// </remarks>
internal sealed class WebsiteCheckLines : UserControl
{
    // ---- Stored properties ------------------------------------------------------------

    private readonly StackPanel _progress;
    private readonly TextBlock _progressWords;
    private readonly ProgressBar _bar;
    private readonly Button _cancel;
    private readonly TextBlock _found = QuietLine("websiteCheckSummary");
    private readonly TextBlock _notChecked = QuietLine("websiteCheckCouldNotBeChecked");
    private readonly TextBlock _notReached;
    private WebsiteCheckRun? _run;
    private bool _wasRunning;

    // ---- Initializer ----------------------------------------------------------------------

    /// <param name="whenTheButtonGoes">Gives the keyboard a place when Cancel goes while it has it.</param>
    public WebsiteCheckLines(Action whenTheButtonGoes)
    {
        _progressWords = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(_progressWords, "websiteCheckProgress");
        _bar = new ProgressBar();
        AutomationProperties.SetAutomationId(_bar, "websiteCheckBar");
        AutomationProperties.SetLabeledBy(_bar, _progressWords);
        _cancel = new Button { Content = WebsiteCheckWording.Cancel, HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(_cancel, "websiteCheckCancel");
        _cancel.Click += (_, _) =>
        {
            whenTheButtonGoes();
            _run?.Cancel();
        };
        _progress = new StackPanel { Spacing = 8, Children = { _progressWords, _bar, _cancel } };

        _notReached = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        AutomationProperties.SetAutomationId(_notReached, "websiteCheckNotReached");
        StatusColour.Wear(_notReached, StatusKind.Blocking);

        Content = new StackPanel { Spacing = 4, Children = { _progress, _found, _notChecked, StatusColour.WithItsMark(_notReached) } };
        Show(null);
    }

    // ---- Functions ---------------------------------------------------------------------------

    private static TextBlock QuietLine(string automationId)
    {
        var line = StatusColour.WearQuietly(new TextBlock { TextWrapping = TextWrapping.Wrap });
        AutomationProperties.SetAutomationId(line, automationId);
        return line;
    }

    /// <summary>Draws where <paramref name="run"/> is now; null, a check not begun and one the teacher cancelled show nothing.</summary>
    public void Show(WebsiteCheckRun? run)
    {
        _run = run;
        var now = run?.Now;
        bool isRunning = run?.IsRunning == true;
        _progress.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
        var checking = now as WebsiteCheckRun.State.Checking;
        Say(_progressWords, checking is null ? null : WebsiteCheckWording.ProgressFor(checking.Page, checking.Count));
        _bar.IsIndeterminate = isRunning && checking is null;   // the pages are not counted yet
        _bar.Maximum = checking?.Count ?? 1;
        _bar.Value = checking is null ? 0 : checking.Page - 1;

        IReadOnlyList<string> summary = (now as WebsiteCheckRun.State.Ended)?.Ending is WebsiteCheckEnding.Finished found
            ? WebsiteCheckWording.Summary(found.Checked, found.Problems, found.NotChecked) : Array.Empty<string>();
        Say(_found, summary.Count > 0 ? summary[0] : null);
        Say(_notChecked, summary.Count > 1 ? summary[1] : null);
        string? notReached = now is WebsiteCheckRun.State.Ended { Ending: WebsiteCheckEnding.NotReached } ? WebsiteCheckWording.WebsiteNotReached : null;
        Say(_notReached, notReached);
        Visibility = isRunning || summary.Count > 0 || notReached is not null ? Visibility.Visible : Visibility.Collapsed;

        // How it ended, told once: to a view that saw it running, never to one made again since.
        if (_wasRunning && (notReached ?? (summary.Count > 0 ? string.Join(" ", summary) : null)) is { } ended)
            FrameworkElementAutomationPeer.CreatePeerForElement(notReached is null ? _found.Text.Length > 0 ? _found : _notChecked : _notReached)?.RaiseNotificationEvent(
                AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.All, ended, "websiteCheck");
        _wasRunning = isRunning;
    }

    private static void Say(TextBlock line, string? words)
    {
        line.Text = words ?? "";
        line.Visibility = words is null ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// <summary>
/// Section ▸ Check Website's place (ruling 304.4; the mac's
/// <c>WebsiteCheckBand</c>): across the section, above its tabs, so it is seen
/// over a preview, the Coverage tab and the Problems tab alike. The title, the
/// website's address, how far the check is, and at the end the result and Done.
/// </summary>
internal sealed class WebsiteCheckBand : UserControl
{
    // ---- Stored properties ------------------------------------------------------------

    private readonly TextBlock _title;
    private readonly HyperlinkButton _address;
    private readonly Button _done;
    private readonly WebsiteCheckLines _lines;
    private WebsiteCheckRun? _run;

    // ---- Initializer ----------------------------------------------------------------------

    /// <param name="whenAButtonGoes">Gives the keyboard a place when a button goes while it has it.</param>
    public WebsiteCheckBand(Action whenAButtonGoes)
    {
        _title = new TextBlock
        {
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 15, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(_title, "websiteCheckTitle");
        _done = new Button { Content = WebsiteCheckWording.Done };
        AutomationProperties.SetAutomationId(_done, "websiteCheckDone");
        _done.Click += (_, _) =>
        {
            whenAButtonGoes();
            _run?.ClearTheEnding();
        };
        var top = new Grid { ColumnSpacing = 8 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_done, 1);
        top.Children.Add(_title);
        top.Children.Add(_done);
        _address = new HyperlinkButton { Padding = new Thickness(0) };
        AutomationProperties.SetAutomationId(_address, "websiteCheckAddress");
        _lines = new WebsiteCheckLines(whenAButtonGoes);
        var band = new Border
        {
            Padding = new Thickness(12),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new StackPanel { Spacing = 8, Children = { top, _address, _lines } },
        };
        StatusColour.FollowTheTheme(band, () => band.BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"]);
        Content = band;
        Visibility = Visibility.Collapsed;
    }

    // ---- Functions ---------------------------------------------------------------------------

    /// <summary>Draws <paramref name="run"/>, a check the teacher asked for; hidden for any other, and once it is cancelled or done with.</summary>
    public void Show(WebsiteCheckRun? run, string title)
    {
        _run = run;
        bool isShown = run is { Why: WebsiteCheckReason.Command }
                       && run.Now is not (WebsiteCheckRun.State.Idle or WebsiteCheckRun.State.Ended { Ending: WebsiteCheckEnding.Cancelled });
        Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;
        _lines.Show(isShown ? run : null);
        if (!isShown) return;
        _title.Text = title;
        _done.Visibility = run!.IsRunning ? Visibility.Collapsed : Visibility.Visible;
        _address.Content = run.Address?.AbsoluteUri;
        _address.NavigateUri = run.Address;
        _address.Visibility = run.Address is null ? Visibility.Collapsed : Visibility.Visible;
    }
}
