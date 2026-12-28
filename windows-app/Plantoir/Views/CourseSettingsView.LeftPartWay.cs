using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// A change of the course's Curriculum connections left part way (#1070; page
/// twenty-five's note, and ruling 240.1; the mac's
/// <c>CourseChangeLeftPartWayNotice</c>): the dialog over the window, and after
/// Not Now the line at the top of the course's page, whichever tab is shown,
/// until Finish or Put Everything Back has worked or Plantoir has put
/// everything back by itself. A section's own line is <see cref="SectionDetailView"/>'s.
/// </summary>
public sealed partial class CourseSettingsView
{
    /// <summary>The change the line says now; null while there is none.</summary>
    private ChangeLeftPartWay? _changeLeftPartWay;

    /// <summary>The keyboard, while the line's buttons are greyed.</summary>
    private readonly KeyboardWhileGreyed _lineKeyboard = new();

    /// <summary>The button of the line the keyboard was on as it greyed.</summary>
    private Button? _lineButtonWithTheKeyboard;

    // ---- The line ----------------------------------------------------------------------

    private void ShowTheChangeLeftPartWay()
    {
        ChangeLeftPartWay? before = _changeLeftPartWay;
        _changeLeftPartWay = _connections.LeftPartWay;
        bool canBe = _changeLeftPartWay is { } now && ChangesLeftPartWay.Current.CanBeSettledNow(now) && !TheFolderIsAway;   // #1068, ruling 225.5
        // Never left on a button that greys or goes; it comes back to one that greyed only while a try was made.
        if (!canBe) TakeTheKeyboardOffTheLine();
        ChangeLeftPartWayFinish.IsEnabled = canBe;
        ChangeLeftPartWayPutBack.IsEnabled = canBe;
        if (_changeLeftPartWay is not { } change)
        {
            _lineButtonWithTheKeyboard = null;
            ChangeLeftPartWayNotice.Visibility = Visibility.Collapsed;
            return;
        }
        ChangeLeftPartWayText.Text = change.Title;
        ChangeLeftPartWayFinish.Content = ChangeLeftPartWay.FinishButton;
        ChangeLeftPartWayPutBack.Content = ChangeLeftPartWay.PutEverythingBackButton;
        ChangeLeftPartWayNotice.Visibility = Visibility.Visible;
        if (canBe && _lineButtonWithTheKeyboard is { } held)
        {
            _lineButtonWithTheKeyboard = null;
            _lineKeyboard.GiveBackTo(held);
        }
        if (before?.Id == change.Id) return;
        FrameworkElementAutomationPeer.CreatePeerForElement(ChangeLeftPartWayText)?.RaiseNotificationEvent(
            AutomationNotificationKind.Other, AutomationNotificationProcessing.All, change.Title, "changeLeftPartWay");
    }

    /// <summary>To the tab that is chosen, right under the line; with no tabs, to the course's name, the first box there.</summary>
    private void TakeTheKeyboardOffTheLine()
    {
        Control? nearest = CourseTabs.Visibility == Visibility.Visible ? CourseTabs.SelectedItem
            : _typedFields.TryGetValue("course_name", out TypedField? name) ? name.Box : null;
        if (nearest is null) return;
        foreach (Button button in new[] { ChangeLeftPartWayFinish, ChangeLeftPartWayPutBack })
        {
            if (button.FocusState == FocusState.Unfocused) continue;
            _lineButtonWithTheKeyboard = button;
            _lineKeyboard.MoveOff(button, nearest, comesBack: true);
            return;
        }
    }

    private async void ChangeLeftPartWayFinish_Click(object sender, RoutedEventArgs e)
    {
        if (_changeLeftPartWay is { } change) await SayWhatAnotherProgramChanged(await ChangesLeftPartWay.Current.Finish(change));
    }

    private async void ChangeLeftPartWayPutBack_Click(object sender, RoutedEventArgs e)
    {
        if (_changeLeftPartWay is { } change) await SayWhatAnotherProgramChanged(await ChangesLeftPartWay.Current.PutEverythingBack(change));
    }

    /// <summary>A button has worked, and another program's version of a page was kept: said once, in a dialog of its own (ruling 223.9).</summary>
    private async Task SayWhatAnotherProgramChanged(ChangeLeftPartWay? now)
    {
        if (now is { AnotherProgramsVersion: { } kept }) await AnotherProgramChangedAPageDialog.SayInTurn(_window, kept);
    }

    // ---- The dialog --------------------------------------------------------------------

    /// <summary>
    /// What is done, what is not and the likely cause, with Finish, Put
    /// Everything Back and Not Now, said again while a button has not worked.
    /// Null once there is nothing more to say; otherwise the ordinary stop,
    /// when Finish found that another window had put everything back.
    /// </summary>
    private async Task<SaveThatStopped?> SayTheChangeLeftPartWay(ChangeLeftPartWay left)
    {
        while (true)
        {
            var dialog = new ContentDialog { Content = ChangeLeftPartWayDialog.Body(left, "curriculumConnectionsLeftPartWay") };
            ChangeLeftPartWayDialog.SetTheButtons(dialog, left);
            dialog.Resources["ContentDialogMinWidth"] = FactsQuestionDialog.Width;
            dialog.Resources["ContentDialogMaxWidth"] = FactsQuestionDialog.Width;
            AutomationProperties.SetAutomationId(dialog, "curriculumConnectionsLeftPartWayDialog");
            ContentDialogResult? answer;
            using (ChangeLeftPartWayDialog.Follow(dialog, left))
            {
                // The window's, as the ordinary stop's is.
                answer = await DialogGate.ShowInTurnAsync(() => dialog, () => _window.IsClosed ? null : _window.Content?.XamlRoot, () => !_window.IsClosed);
            }
            if (answer is not (ContentDialogResult.Primary or ContentDialogResult.Secondary))
            {
                // Not Now, Escape, or the window went: the line says it, and Plantoir keeps trying.
                ChangesLeftPartWay.Current.NotNow(left);
                return null;
            }
            ChangeLeftPartWay? now = answer == ContentDialogResult.Primary
                ? await ChangesLeftPartWay.Current.Finish(left) : await ChangesLeftPartWay.Current.PutEverythingBack(left);
            if (now is null) return null;
            // First: it worked, and this is what is said of it.
            if (now.AnotherProgramsVersion is not null)
            {
                await SayWhatAnotherProgramChanged(now);
                return null;
            }
            if (now.WasPutBackElsewhere) return now.NotMade;
            left = now;
        }
    }
}
