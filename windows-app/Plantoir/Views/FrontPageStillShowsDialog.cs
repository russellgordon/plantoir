using System.Threading.Tasks;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The classes unticked at Deploy are hidden and the front page could not
/// follow (#1175, ruling 227.2): said before anything is deployed, over a
/// deploy that waits. Try Again is first and the default, Cancel last and
/// Escape's: "The "do it" action button(s) should appear as the leftmost
/// buttons. The safe, nondestructive action should appear as the rightmost
/// button." (Microsoft, Dialog controls ▸ General guidelines). The Section
/// menu's own dialog says the same of a publish or a hide asked for there,
/// with Done (<see cref="SectionVerbDialog"/>).
/// </summary>
internal static class FrontPageStillShowsDialog
{
    /// <summary>The message, not yet shown.</summary>
    internal static ContentDialog Make(FrontPageStillShows behind)
    {
        FactsQuestion asked = behind.AsQuestionAtDeploy;
        var body = FactsQuestionDialog.Body(asked, "frontPageStillShows", reportsAProblem: true);
        body.MinWidth = 420;
        var dialog = new ContentDialog
        {
            Title = behind.Title,
            Content = body,
            PrimaryButtonText = asked.Action,
            CloseButtonText = asked.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, "frontPageStillShowsDialog");
        return dialog;
    }

    /// <summary>Asks when the window's one place is free. True for Try Again; Cancel, Escape and a window that has gone are all Cancel.</summary>
    internal static Task<bool> AskInTurn(MainWindow window, Action showsTheSection, FrontPageStillShows behind) =>
        window.AsksToTryAgain(showsTheSection, () =>
        {
            behind.NoteThatItIsSaid();
            return Make(behind);
        });
}
