using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// A change only some of which was made, said in the dialog that asked for it
/// (#1068; page four, drawings 25b and 26b): what is done, what is not and the
/// likely cause as rows, or for a publish or a hide the pages as a table
/// (<see cref="PutTheTableIn"/>, ruling 224.1), then Finish, Put Everything Back and Not Now. The
/// order is Microsoft's (Dialog controls ▸ Specify buttons): "The 'do it'
/// action button(s) should appear as the leftmost buttons. The safe,
/// nondestructive action should appear as the rightmost button." Finish is the
/// default (Enter) and Not Now the close button (Escape), as in
/// <see cref="StartOfYearDialog"/>'s and <see cref="SectionVerbDialog"/>'s other steps.
/// </summary>
internal static class ChangeLeftPartWayDialog
{
    /// <summary>The body under the title.</summary>
    internal static StackPanel Body(ChangeLeftPartWay left, string identifier) =>
        FactsQuestionDialog.Body(left.AsQuestion, identifier, reportsAProblem: true);

    /// <summary>
    /// The title and the three buttons. The caller sets the content. Finish and
    /// Put Everything Back are greyed while the course is being deployed.
    /// </summary>
    internal static void SetTheButtons(ContentDialog dialog, ChangeLeftPartWay left)
    {
        dialog.Title = left.Title;
        dialog.PrimaryButtonText = ChangeLeftPartWay.FinishButton;
        dialog.SecondaryButtonText = ChangeLeftPartWay.PutEverythingBackButton;
        dialog.CloseButtonText = ChangeLeftPartWay.NotNowButton;
        dialog.SecondaryButtonStyle = WithItsWordsWhole();
        dialog.DefaultButton = ContentDialogButton.Primary;
        CanBeSettled(dialog, ChangesLeftPartWay.Current.CanBeSettledNow(left));
    }

    /// <summary>
    /// The pages of a publish or a hide as a table between the sentence and the
    /// likely cause (<c>table</c>, ruling 224.1), or null, and nothing put in,
    /// for a change that is counted.
    /// </summary>
    internal static PageListTable? PutTheTableIn(StackPanel body, ChangeLeftPartWay left, string identifier)
    {
        if (!left.IsSaidInATable) return null;
        var rows = new List<IReadOnlyList<string>>();
        foreach (ChangeLeftPartWay.PageRow row in left.PageRows) rows.Add([row.Page, row.Now]);
        var table = new PageListTable(identifier + "Page", [ChangeLeftPartWay.PageColumn, ChangeLeftPartWay.NowColumn], rows);
        body.Children.Insert(1, table.Table);   // the sentence is first, the likely cause after
        return table;
    }

    /// <summary>
    /// The table's keys and its height. A ContentDialog cuts off what does not
    /// fit, its buttons first, so in a short window, or with Windows' text made
    /// large, the rows give way. Counted from the dialog as it is laid out,
    /// each time it is; nothing counted depends on the rows' own height.
    /// </summary>
    /// <param name="pressTheDefault">Return is the dialog's default, and the focus is the table's: a list keeps Return for itself. False when there is nothing to press now.</param>
    internal static void KeepTheButtonsInView(ContentDialog dialog, StackPanel body, PageListTable table, Func<double> windowHeight, Func<bool> pressTheDefault)
    {
        table.List.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Enter && pressTheDefault()) args.Handled = true;
        };
        table.List.Loaded += (_, _) => DialogButtons.FocusTheTable(dialog, table.List);

        void Fit(object? sender, object args)
        {
            double title = DialogButtons.TemplatePart(dialog, "Title")?.DesiredSize.Height ?? 0;
            double buttons = DialogButtons.TemplatePart(dialog, "CommandSpace")?.DesiredSize.Height ?? 0;
            double taken = table.Heading.DesiredSize.Height + 2 * PageTableLayout.TableBorder;
            foreach (UIElement part in body.Children)
            {
                if (!ReferenceEquals(part, table.Table)) taken += part.DesiredSize.Height + body.Spacing;
            }
            double most = PageTableLayout.ListMostTall(windowHeight(), title + buttons + 2 * PageTableLayout.DialogPadding, taken);
            if (table.List.MaxHeight != most) table.List.MaxHeight = most;
        }
        body.Loaded += (_, _) => body.LayoutUpdated += Fit;
        body.Unloaded += (_, _) => body.LayoutUpdated -= Fit;
    }

    /// <summary>
    /// The three buttons are equal thirds of the dialog, and "Put Everything
    /// Back" is wider than one with Windows' text made large: it takes a second
    /// line there rather than being cut off.
    /// </summary>
    private static Style WithItsWordsWhole()
    {
        var style = new Style(typeof(Button)) { BasedOn = (Style)Application.Current.Resources["DefaultButtonStyle"] };
        style.Setters.Add(new Setter(ContentControl.ContentTemplateProperty, WordsWhole()));
        return style;
    }

    /// <summary>A button's label on a second line where one is too short for it. Every dialog with a Help button has it too (<see cref="DialogHelp"/>).</summary>
    internal static DataTemplate WordsWhole() => (DataTemplate)XamlReader.Load(
            """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <TextBlock Text="{Binding}" TextWrapping="Wrap" TextAlignment="Center" />
            </DataTemplate>
            """);

    internal static void CanBeSettled(ContentDialog dialog, bool canBe)
    {
        DialogButtons.EnablePrimary(dialog, canBe);
        dialog.IsSecondaryButtonEnabled = canBe;
    }

    /// <summary>
    /// Keeps the two buttons right while <paramref name="left"/> is said: a
    /// deploy of the course beginning or ending greys or ungreys them. Dispose
    /// when the dialog says something else, or closes.
    /// </summary>
    internal static IDisposable Follow(ContentDialog dialog, ChangeLeftPartWay left) => new Follower(dialog, left);

    /// <summary>
    /// Told once, at launch: a section whose change was settled is shown as its
    /// pages are now. A preview that runs is built again, and one the change
    /// stopped is started (the mac's <c>showTheSectionAsItIsNow</c>). After a
    /// change of the whole course every window reads its settings again (#1070).
    /// </summary>
    internal static void ShowTheSectionsFrom(DispatcherQueue uiThread)
    {
        ChangesLeftPartWay.Current.ShowTheSectionAsItIsNow = change =>
        {
            uiThread.TryEnqueue(() =>
            {
                if (change.IsOfTheWholeCourse)
                {
                    _ = ViewModels.WorkspaceViewModel.OtherCopiesReread(
                        System.IO.Path.Combine(change.Folder, "courses", change.CourseCode, "course_config.json"), written: null);
                    return;
                }
                if (App.WindowFor(change.Folder) is not { } window) return;
                if (IsPreviewing(change)) _ = window.RebuildPreviewFor(change.CourseCode, change.Section);
                else if (change.PreviewWasStopped) window.ShowPreviewFor(change.CourseCode, change.Section);
            });
            return Task.CompletedTask;
        };
        ChangesLeftPartWay.Current.StartThePreviewOwed = change => uiThread.TryEnqueue(() =>
        {
            if (!IsPreviewing(change)) App.WindowFor(change.Folder)?.ShowPreviewFor(change.CourseCode, change.Section);
        });
    }

    private static bool IsPreviewing(ChangeLeftPartWay change) => PreviewLeases.Active.Any(lease =>
        WorkingFolder.IsTheSame(lease.FolderPath, change.Folder)
        && string.Equals(lease.CourseCode, change.CourseCode, StringComparison.OrdinalIgnoreCase)
        && lease.SectionNumber == change.Section);

    private sealed class Follower : IDisposable
    {
        private readonly ContentDialog _dialog;
        private readonly ChangeLeftPartWay _left;
        private bool _hasEnded;

        internal Follower(ContentDialog dialog, ChangeLeftPartWay left)
        {
            _dialog = dialog;
            _left = left;
            CourseActivity.PublishChanged += LookAgain;
            LeaseWatcher.Changed += LookAgain;
        }

        // Both are raised on any thread; the answer is drawn on the dialog's own.
        private void LookAgain() => _dialog.DispatcherQueue?.TryEnqueue(() =>
        {
            if (!_hasEnded) CanBeSettled(_dialog, ChangesLeftPartWay.Current.CanBeSettledNow(_left));
        });

        public void Dispose()
        {
            _hasEnded = true;
            CourseActivity.PublishChanged -= LookAgain;
            LeaseWatcher.Changed -= LookAgain;
        }
    }
}
