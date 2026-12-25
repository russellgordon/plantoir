using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Plantoir.Core.Assist;

namespace Plantoir.Views;

/// <summary>
/// The section's own change left part way (#1068, drawing 25c; the mac's
/// <c>ChangeLeftPartWayNoticeView</c>): the title, Finish and Put Everything
/// Back above everything the section shows, until one of them has worked or
/// Plantoir has put everything back by itself. Greyed while the course is
/// being deployed, or while either is at work.
/// </summary>
public sealed partial class SectionDetailView
{
    /// <summary>The change the banner says now; null while there is none.</summary>
    private ChangeLeftPartWay? _changeLeftPartWay;

    /// <summary>Raised on any thread.</summary>
    private void OnChangesLeftPartWayChanged() =>
        DispatcherQueue?.TryEnqueue(() => { if (!_isTornDown) ShowTheChangeLeftPartWay(); });

    private void ShowTheChangeLeftPartWay()
    {
        ChangeLeftPartWay? before = _changeLeftPartWay;
        _changeLeftPartWay = _window.Workspace.WorkspacePath is { } folder
            ? ChangesLeftPartWay.Current.ChangeOf(folder, _course.Code, _sectionNumber) : null;
        // The change may be a Publish from Links to Hidden Pages, whose answer is one of its files: put back, that
        // line comes back, and finished, it goes, whoever did it (offeredWhen.whenItIsRead, #1184).
        if (before?.Id != _changeLeftPartWay?.Id) ReadTheHiddenPages();
        if (_changeLeftPartWay is not { } change)
        {
            // The keyboard is never left on a button that has gone.
            bool focusGoes = XamlRoot is { } root && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) is { } focused
                             && (ReferenceEquals(focused, ChangeLeftPartWayFinish) || ReferenceEquals(focused, ChangeLeftPartWayPutBack));
            ChangeLeftPartWayNotice.Visibility = Visibility.Collapsed;
            if (focusGoes) PreviewButton.Focus(FocusState.Programmatic);
            return;
        }
        ChangeLeftPartWayText.Text = change.Title;
        ChangeLeftPartWayFinish.Content = ChangeLeftPartWay.FinishButton;
        ChangeLeftPartWayPutBack.Content = ChangeLeftPartWay.PutEverythingBackButton;
        bool canBe = ChangesLeftPartWay.Current.CanBeSettledNow(change) && !TheFolderIsAway;   // #1068, ruling 225.5
        ChangeLeftPartWayFinish.IsEnabled = canBe;
        ChangeLeftPartWayPutBack.IsEnabled = canBe;
        ChangeLeftPartWayNotice.Visibility = Visibility.Visible;
        if (before?.Id == change.Id) return;
        FrameworkElementAutomationPeer.CreatePeerForElement(ChangeLeftPartWayText)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.All, change.Title, "changeLeftPartWay");
    }

    private async void ChangeLeftPartWayFinish_Click(object sender, RoutedEventArgs e)
    {
        if (_changeLeftPartWay is { } change) await SayWhatAnotherProgramChanged(await ChangesLeftPartWay.Current.Finish(change));
    }

    private async void ChangeLeftPartWayPutBack_Click(object sender, RoutedEventArgs e)
    {
        if (_changeLeftPartWay is { } change) await SayWhatAnotherProgramChanged(await ChangesLeftPartWay.Current.PutEverythingBack(change));
    }

    /// <summary>A button of the banner has worked, and another program's version of a page was kept: said once, in a dialog of its own (ruling 223.9).</summary>
    private async Task SayWhatAnotherProgramChanged(ChangeLeftPartWay? now)
    {
        if (now is { AnotherProgramsVersion: { } kept }) await AnotherProgramChangedAPageDialog.SayInTurn(_window, kept);
    }
}
