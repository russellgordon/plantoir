using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Plantoir.Services;

namespace Plantoir.Views;

/// <summary>
/// "Delete an Old Website" (#723, ruling 244.1): the list of the websites the
/// classes left behind at Roll Over, then the question before one is deleted
/// (<c>shared-rules.json</c> → <c>fullCloudflareAccount</c>). WinUI has room
/// for one dialog in a window, so the list closes before the question opens;
/// <see cref="DeletingAnOldWebsite"/> decides what follows what.
/// </summary>
internal sealed class DeleteAnOldWebsiteDialog : IOldWebsiteDialogs
{
    // MARK: - Stored properties

    private readonly Func<XamlRoot?> _root;
    private readonly Func<bool> _isStillWanted;
    private ContentDialog? _open;

    /// <summary>
    /// A UI test's: the file that answers in Cloudflare's place
    /// (<see cref="OldWebsiteHostOfATest"/>). Set only by the Debug build's
    /// <c>--old-websites-answer-from-for-tests</c>, in <c>App.xaml.cs</c>.
    /// </summary>
    internal static string? AnswersFromForTests { get; set; }

    // MARK: - Initializer

    /// <param name="root">The window's; asked again for each dialog.</param>
    /// <param name="isStillWanted">False once the message the button is in has gone.</param>
    internal DeleteAnOldWebsiteDialog(Func<XamlRoot?> root, Func<bool> isStillWanted)
    {
        _root = root;
        _isStillWanted = isStillWanted;
    }

    // MARK: - Functions

    /// <summary>The whole way, until a website is deleted or the teacher leaves the list.</summary>
    internal Task RunAsync(string workspacePath) => DeletingAnOldWebsite.RunAsync(workspacePath, this, Host);

    /// <summary>The section's page is going: what is up is taken down, which counts as Cancel.</summary>
    internal void Close()
    {
        try { _open?.Hide(); } catch { }
    }

    /// <summary>Which website: one row for each, and Delete Website greyed until one is chosen.</summary>
    public async Task<OldWebsite?> WhichAsync(IReadOnlyList<OldWebsite> websites, OldWebsite? chosen)
    {
        PageListTable? table = null;
        bool byReturn = false;
        ContentDialogResult? answer = await ShowAsync(() =>
        {
            table = TheTable(websites, chosen);
            ContentDialog dialog = TheList(table);
            // Delete Website is the default button (the contract's defaultButton), but a
            // list with the keyboard in it keeps Return for itself: it is pressed from here,
            // and only while it can be pressed.
            table.List.PreviewKeyDown += (_, args) =>
            {
                if (args.Key != Windows.System.VirtualKey.Enter || !dialog.IsPrimaryButtonEnabled) return;
                args.Handled = true;
                byReturn = true;
                dialog.Hide();
            };
            return dialog;
        });
        bool goesAhead = byReturn || answer == ContentDialogResult.Primary;
        if (!goesAhead || table is null || table.List.SelectedIndex < 0) return null;
        return websites[table.List.SelectedIndex];
    }

    /// <summary>The question with the address as its one fact: no default button, and nothing red.</summary>
    public async Task<bool> IsToBeDeletedAsync(FactsQuestion question) =>
        await ShowAsync(() => FactsQuestionDialog.Make(question, "deleteOldWebsiteQuestion")) == ContentDialogResult.Primary;

    /// <summary>
    /// THE HOOK for the message that a website was not deleted: its words are
    /// the owner's to give (<c>whenItFails.wordsOwed</c>), so nothing is shown.
    /// The list opens again after it, with the website still in it.
    /// </summary>
    public Task WasNotDeletedAsync(OldWebsite website, OldWebsiteNotDeleted notDeleted) => Task.CompletedTask;

    private static PageListTable TheTable(IReadOnlyList<OldWebsite> websites, OldWebsite? chosen)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (OldWebsite website in websites) rows.Add([website.Class, website.Address, website.RolledOverDay]);
        var table = new PageListTable(
            "oldWebsites",
            [FullCloudflareAccountWording.ClassColumn, FullCloudflareAccountWording.AddressColumn, FullCloudflareAccountWording.RolledOverColumn],
            rows,
            [new GridLength(PageTableLayout.OldWebsiteClass), new GridLength(1, GridUnitType.Star), new GridLength(PageTableLayout.ListSecondColumn)],
            oneIsChosen: true);
        for (int index = 0; index < websites.Count; index++)
            if (websites[index] == chosen) table.List.SelectedIndex = index;
        return table;
    }

    private ContentDialog TheList(PageListTable table)
    {
        double windowWidth = _root()?.Size.Width ?? PageTableLayout.WindowMinimumWidth;
        var content = new StackPanel
        {
            Spacing = 12,
            Width = PageTableLayout.DialogWidth(PageTableLayout.PageSheetWidth, windowWidth) - 2 * PageTableLayout.DialogPadding,
        };
        var question = new TextBlock { Text = FullCloudflareAccountWording.ListQuestion, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(question, "oldWebsitesQuestion");
        content.Children.Add(question);
        content.Children.Add(table.Table);

        var dialog = new ContentDialog
        {
            Title = FullCloudflareAccountWording.ListTitle,
            Content = content,
            PrimaryButtonText = FullCloudflareAccountWording.DeleteButton,
            CloseButtonText = FullCloudflareAccountWording.CancelButton,
        };
        // The content carries the width, since the template reads this once.
        dialog.Resources["ContentDialogMaxWidth"] = 100000.0;
        AutomationProperties.SetAutomationId(dialog, "deleteAnOldWebsiteDialog");
        DialogButtons.EnablePrimary(dialog, table.List.SelectedIndex >= 0);
        table.List.SelectionChanged += (_, _) => DialogButtons.EnablePrimary(dialog, table.List.SelectedIndex >= 0);
        return dialog;
    }

    /// <summary>Shows a dialog when the window's one place is free; null when it was not shown.</summary>
    private async Task<ContentDialogResult?> ShowAsync(Func<ContentDialog> make)
    {
        try
        {
            DialogTurn<ContentDialogResult> turn = await DialogGate.InTurnAsync(_root, _isStillWanted, () =>
            {
                ContentDialog dialog = make();
                dialog.XamlRoot = _root();
                _open = dialog;
                return DialogButtons.ShowAsync(dialog);
            });
            return turn.WasShown ? turn.Answer : null;
        }
        catch (Exception problem)
        {
            App.LogDiagnostic($"Delete an Old Website could not be shown: {problem.Message}");
            return null;
        }
        finally
        {
            _open = null;
        }
    }

    /// <summary>What deletes a website: Cloudflare, or the file a UI test names.</summary>
    private static IOldWebsiteHost Host() =>
        AnswersFromForTests is { } file ? new OldWebsiteHostOfATest(file) : OldWebsites.HostForTheApp();

    // MARK: - Types

    /// <summary>
    /// Answers in Cloudflare's place, and asks nobody: "deleted" when the file
    /// says so, not deleted otherwise. Each name it was asked to delete is a
    /// line of the file's neighbour, <c>.asked</c>.
    /// </summary>
    private sealed class OldWebsiteHostOfATest(string file) : IOldWebsiteHost
    {
        public Task<OldWebsiteNotDeleted?> WhyTheOldWebsiteWasNotDeletedAsync(string name)
        {
            File.AppendAllText(file + ".asked", name + "\n");
            bool deletes = File.ReadAllText(file).Trim() == "deleted";
            return Task.FromResult(deletes ? null : new OldWebsiteNotDeleted("did not answer", []));
        }
    }
}
