using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// Another program saved a page at the moment Plantoir did, said once (#1068;
/// rulings 223.7, 223.9, 224.G1 and 224.G2): a step of the dialog already open,
/// or, from the section's banner and at Deploy, a dialog of its own at its
/// turn, since "There can only be one ContentDialog open per window at a
/// time" (Microsoft, Dialog controls ▸ Show the dialog). Show in File Explorer
/// is first and OK last, the default and Escape's: "The 'do it' action
/// button(s) should appear as the leftmost buttons. The safe, nondestructive
/// action should appear as the rightmost button" (the same, General guidelines).
/// </summary>
internal static class AnotherProgramChangedAPageDialog
{
    private const string Identifier = "anotherProgramChangedAPage";

    /// <summary>The dialog of its own, not yet shown.</summary>
    internal static ContentDialog Make(AnotherProgramChangedAPage said)
    {
        StackPanel body = Body(said, Identifier, out PageListTable? table);
        var dialog = new ContentDialog { Content = body };
        AutomationProperties.SetAutomationId(dialog, Identifier + "Dialog");
        // Several versions are the mac's sheet with Help; one is its alert, which has no page.
        if (said.IsSaidInATable) DialogHelp.Give(dialog, DialogHelpPages.Undo);
        SetTheButtons(dialog, said);
        if (table is not null) ReturnIsOk(table, dialog.Hide);
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;   // the press holds no deferral across the look at the disk (#1064)
            if (await ShowTheFiles(dialog, said, Identifier, words => dialog.Content = words)) dialog.Hide();
        };
        return dialog;
    }

    /// <summary>Shows <see cref="Make"/>'s dialog when the window's one place is free. A window that has gone is told nothing.</summary>
    internal static async Task SayInTurn(MainWindow window, AnotherProgramChangedAPage said) =>
        await Plantoir.Services.DialogGate.ShowInTurnAsync(() => Make(said), () => window.IsClosed ? null : window.Content?.XamlRoot, () => !window.IsClosed);

    /// <summary>The body under the title: the sentence and the facts, or for several pages a table with a row for each (ruling 224.G1).</summary>
    internal static StackPanel Body(AnotherProgramChangedAPage said, string identifier, out PageListTable? table)
    {
        StackPanel body = FactsQuestionDialog.Body(said.AsQuestion, identifier, reportsAProblem: true);
        body.MinWidth = 420;
        table = null;
        if (!said.IsSaidInATable) return body;
        var rows = new List<IReadOnlyList<string>>();
        foreach (string kept in said.TableRows) rows.Add([kept]);
        table = new PageListTable(identifier + "Page", [AnotherProgramChangedAPage.AlsoKeptColumn], rows);
        body.Children.Add(table.Table);
        return body;
    }

    /// <summary>The title and the two buttons; the caller sets the content.</summary>
    internal static void SetTheButtons(ContentDialog dialog, AnotherProgramChangedAPage said)
    {
        dialog.Title = said.Title;
        dialog.PrimaryButtonText = AnotherProgramChangedAPage.ShowButton;
        dialog.SecondaryButtonText = "";
        dialog.CloseButtonText = AnotherProgramChangedAPage.OkButton;
        DialogButtons.EnablePrimary(dialog, true);
        dialog.DefaultButton = ContentDialogButton.Close;
    }

    /// <summary>The list has the focus and keeps Return for itself, and Return is OK.</summary>
    internal static void ReturnIsOk(PageListTable table, Action pressOk) => table.List.PreviewKeyDown += (_, args) =>
    {
        if (args.Key != Windows.System.VirtualKey.Enter) return;
        args.Handled = true;
        pressOk();
    };

    /// <summary>
    /// Show in File Explorer: selects the files, folder by folder, and is true;
    /// or, one being gone, says so in <paramref name="dialog"/>, which then has
    /// OK alone, and is false (<c>whenItIsGone</c>).
    /// </summary>
    internal static async Task<bool> ShowTheFiles(ContentDialog dialog, AnotherProgramChangedAPage said, string identifier, Action<UIElement> setContent)
    {
        (IReadOnlyList<string> files, string? gone) = await Task.Run(said.WhatToShowNow);
        if (gone is null)
        {
            foreach (var folder in files.GroupBy(file => Path.GetDirectoryName(file), StringComparer.OrdinalIgnoreCase))
                FolderActions.ShowTogetherInFileExplorer(folder.ToList());
            return true;
        }
        var words = new TextBlock { Text = gone, TextWrapping = TextWrapping.Wrap, MinWidth = 420 };
        AutomationProperties.SetAutomationId(words, identifier + "Gone");
        setContent(words);
        dialog.PrimaryButtonText = "";
        return false;
    }
}
