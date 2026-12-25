using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;

namespace Plantoir.Views;

/// <summary>
/// A front page that could not follow a hide, where no dialog is open to say
/// it in: the classes unticked at Deploy (#1175). The Section menu's own
/// dialog says the same of a publish or a hide asked for there
/// (<see cref="SectionVerbDialog"/>).
/// </summary>
internal static class FrontPageStillShowsDialog
{
    /// <summary>The message, not yet shown: Try Again, the default, is Primary; Done is Close.</summary>
    internal static ContentDialog Make(FrontPageStillShows behind)
    {
        var body = FactsQuestionDialog.Body(behind.AsQuestion, "frontPageStillShows", reportsAProblem: true);
        body.MinWidth = 420;
        var dialog = new ContentDialog
        {
            Title = behind.Title,
            Content = body,
            PrimaryButtonText = FrontPageStillShows.TryAgainButton,
            CloseButtonText = FrontPageStillShows.DoneButton,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "frontPageStillShowsDialog");
        return dialog;
    }
}
