using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The dialog a deploy or a preview ends with when Plantoir could not open one
/// of the course's folders (#870, rulings 209.23, 211.3, 211.4 and 213.7; the
/// mac's <c>CourseFolderNotOpenedSheet</c>): the title, the reason and the
/// advice, a paragraph each, then Show in File Explorer, and Done, the default
/// (<c>shared-rules.json</c> → <c>folderNotOpened.sheet</c>). Show in File
/// Explorer selects the folder in its parent and leaves the dialog open: its
/// second paragraph is what to do there. Escape is Done.
/// </summary>
internal static class CourseFolderNotOpenedDialog
{
    // MARK: - Functions

    /// <summary>The dialog for <paramref name="found"/>, not yet shown; the caller shows it when the window's slot is free.</summary>
    /// <param name="shownCode">The course as a teacher knows it.</param>
    public static ContentDialog Make(CourseFolderNotOpened found, string shownCode, string courseDirectory)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(Words(found.Reason, "folderNotOpenedReason"));
        panel.Children.Add(Words(found.Advice, "folderNotOpenedAdvice"));

        var dialog = new ContentDialog
        {
            Title = found.Title(shownCode, found.Section.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Content = panel,
            PrimaryButtonText = CourseFolderNotOpened.ShowInFileExplorer,
            CloseButtonText = CourseFolderNotOpened.Done,
            DefaultButton = ContentDialogButton.Close,
        };
        AutomationProperties.SetAutomationId(dialog, "folderNotOpenedDialog");
        DialogHelp.Give(dialog, DialogHelpPages.DeployFailed);
        dialog.PrimaryButtonClick += (_, args) =>
        {
            args.Cancel = true;
            FolderActions.ShowInFileExplorer(found.FolderPath(courseDirectory));
        };
        return dialog;
    }

    private static TextBlock Words(string text, string automationId)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(words, automationId);
        return words;
    }
}
