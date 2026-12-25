using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// A backup or a page could not be saved, so nothing was changed, said where no
/// dialog of the command's own is open: the hide of the unticked classes at
/// Deploy (#1068; the mac's <c>StoppedChangeAlert</c>). The words and the two
/// buttons are the message's own (<c>AsQuestion</c>); Try Again is the default.
/// </summary>
internal static class ChangeStoppedDialog
{
    // MARK: - Stored properties

    private const string Identifier = "changeStopped";

    // MARK: - Functions

    /// <summary>The dialog, not yet shown.</summary>
    internal static ContentDialog Make(FactsQuestion stopped)
    {
        StackPanel body = FactsQuestionDialog.Body(stopped, Identifier, reportsAProblem: true);
        body.MinWidth = 420;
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

    /// <summary>Says it when the window's one place is free; true for Try Again, once it has left the window.</summary>
    internal static async Task<bool> SayInTurn(MainWindow window, FactsQuestion stopped)
    {
        XamlRoot? Root() => window.IsClosed ? null : window.Content?.XamlRoot;
        if (await DialogGate.ShowInTurnAsync(() => Make(stopped), Root, () => !window.IsClosed) is not ContentDialogResult.Primary) return false;
        await DialogGate.WhenFreeAsync(Root);
        return !window.IsClosed;
    }
}
