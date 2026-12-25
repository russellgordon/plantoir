using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// The classes a teacher unticked at Deploy could not be hidden, and nothing
/// was changed (ruling 225.10): Hide Pages' message for it, over a deploy that
/// waits. Try Again is first and the default, Cancel last and Escape's: "The
/// "do it" action button(s) should appear as the leftmost buttons. The safe,
/// nondestructive action should appear as the rightmost button." (Microsoft,
/// Dialog controls ▸ General guidelines). The question's own dialog has closed,
/// so this one takes its turn: "There can only be one ContentDialog open per
/// window at a time." (the same, Show the dialog).
/// </summary>
internal static class HideStoppedAtDeployDialog
{
    private const string Identifier = "laterClassesHideStopped";

    /// <summary>The dialog, not yet shown.</summary>
    internal static ContentDialog Make(FactsQuestion stopped)
    {
        StackPanel body = FactsQuestionDialog.Body(stopped, Identifier, reportsAProblem: true);
        body.MinWidth = 420;   // as the others that offer Try Again
        var dialog = new ContentDialog
        {
            Title = stopped.Title,
            Content = body,
            PrimaryButtonText = stopped.Action,
            CloseButtonText = stopped.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        AutomationProperties.SetAutomationId(dialog, Identifier + "Dialog");
        return dialog;
    }

    /// <summary>Asks when the window's one place is free. True for Try Again, once it has left the window; Cancel, Escape and a window that has gone are all Cancel.</summary>
    internal static async Task<bool> AskInTurn(MainWindow window, FactsQuestion stopped)
    {
        bool triesAgain = await DialogGate.ShowInTurnAsync(() => Make(stopped), () => window.IsClosed ? null : window.Content?.XamlRoot, () => !window.IsClosed)
            == ContentDialogResult.Primary;
        if (!triesAgain) return false;
        await DialogGate.WhenFreeAsync(() => window.IsClosed ? null : window.Content?.XamlRoot);
        return !window.IsClosed;
    }
}
