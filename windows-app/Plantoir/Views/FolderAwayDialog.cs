using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// A command was chosen and the working folder cannot be opened (#1068, ruling
/// 225.5): a dialog of its own, or a step of the command's dialog when that is
/// open already, since "There can only be one ContentDialog open per window at
/// a time" (Microsoft, Dialog controls). Try Again is first and the default,
/// Cancel last and Escape's; for a folder that was moved there is OK alone.
/// </summary>
internal static class FolderAwayDialog
{
    private const string Identifier = "workingFolderAway";

    /// <summary>The dialog of its own, not yet shown.</summary>
    internal static ContentDialog Make(FolderThatIsAway away)
    {
        var dialog = new ContentDialog { Content = Body(away) };
        AutomationProperties.SetAutomationId(dialog, Identifier + "Dialog");
        SetTheButtons(dialog, away);
        return dialog;
    }

    /// <summary>What is wrong, then what to do: a paragraph each.</summary>
    internal static StackPanel Body(FolderThatIsAway away)
    {
        var body = new StackPanel { Spacing = 12, MinWidth = 420 };
        for (int index = 0; index < away.Paragraphs.Count; index++)
        {
            var paragraph = new TextBlock { Text = away.Paragraphs[index], TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(paragraph, Identifier + index);
            body.Children.Add(paragraph);
        }
        return body;
    }

    /// <summary>The title and the buttons; the caller sets the content.</summary>
    internal static void SetTheButtons(ContentDialog dialog, FolderThatIsAway away)
    {
        dialog.Title = away.Title;
        dialog.SecondaryButtonText = "";
        if (away.OffersTryAgain)
        {
            dialog.PrimaryButtonText = FolderThatIsAway.TryAgainButton;
            dialog.CloseButtonText = FolderThatIsAway.CancelButton;
            DialogButtons.EnablePrimary(dialog, true);
            return;
        }
        dialog.PrimaryButtonText = "";
        dialog.CloseButtonText = FolderThatIsAway.OkButton;
        dialog.DefaultButton = ContentDialogButton.Close;
    }
}
