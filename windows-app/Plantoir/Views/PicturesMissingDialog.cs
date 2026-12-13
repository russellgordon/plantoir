using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;
using Windows.ApplicationModel.DataTransfer;

namespace Plantoir.Views;

/// <summary>
/// The one dialog a restore from Backups shows when it could not find some of
/// the backup's pictures (#912 night 3w, the Windows twin of the mac's
/// <c>PicturesMissingSheet</c>, #785 pm-3; <c>joins</c> in
/// <c>backups.restoreWholeCourse.wording</c>): <c>picturesMissingTitle</c>,
/// the two paragraphs of <c>picturesMissing</c>, the kept-files paragraph when
/// files were kept, a read-only list with one column headed
/// <c>picturesMissingColumn</c> and one row per picture, Copy List at the
/// bottom left (puts every row on the clipboard, one per line, and leaves the
/// dialog open) and OK, the default, at the bottom right. Escape closes it as
/// OK does. When another program holds the clipboard, Copy List is greyed
/// while it tries again for a moment and then shows nothing (#912 n7w2;
/// Russell, round 11 M4: "Just make this one dialog … SHOW NOTHING"). The list's look is the Section menu's plan table's
/// (<see cref="SectionVerbDialog"/>: its border, corner and row padding).
/// No sentence in it names a picture.
/// </summary>
internal static class PicturesMissingDialog
{
    // MARK: - Functions

    /// <summary>The dialog for <paramref name="report"/>, not yet shown; the caller shows it when the window's slot is free.</summary>
    public static ContentDialog Make(PicturesMissingReport report)
    {
        var panel = new StackPanel { Spacing = 12, MinWidth = 460, MaxWidth = 560 };
        panel.Children.Add(Words(report.Message, "picturesMissingMessage"));
        if (report.KeptFiles is { } kept)
            panel.Children.Add(Words(kept, "picturesMissingKept"));

        var heading = new TextBlock
        {
            Text = report.ColumnHeading,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Padding = new Thickness(PageTableLayout.RowPadding, 6, PageTableLayout.RowPadding, 6),
        };
        Grid.SetRow(heading, 0);
        AutomationProperties.SetAutomationId(heading, "picturesMissingColumn");

        // Only the rows scroll: the heading sits above the list, inside the table's one border, so it
        // stays in view as the Mac's table heading does (the review's LOW 2).
        var list = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            MaxHeight = 280,
        };
        Grid.SetRow(list, 1);
        var table = new Grid();
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        table.Children.Add(heading);
        table.Children.Add(list);
        var border = new Border
        {
            Child = table,
            BorderThickness = new Thickness(PageTableLayout.TableBorder),
            CornerRadius = new CornerRadius(4),
        };
        if (Application.Current.Resources.TryGetValue("CardStrokeColorDefaultBrush", out var stroke) && stroke is Brush brush)
            border.BorderBrush = brush;
        AutomationProperties.SetAutomationId(list, "picturesMissingTable");
        AutomationProperties.SetName(list, report.ColumnHeading);

        int position = 0;
        foreach (string picture in report.Pictures)
        {
            var cell = new TextBlock
            {
                Text = picture,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center,
            };
            // A row's tooltip carries its whole text, as the plan table's cells do.
            ToolTipService.SetToolTip(cell, picture);
            var row = new ListViewItem
            {
                Content = cell,
                MinHeight = PlanTableLayout.RowPitch,
                Padding = new Thickness(PageTableLayout.RowPadding, 0, PageTableLayout.RowPadding, 0),
            };
            AutomationProperties.SetAutomationId(row, $"picturesMissingRow{position}");
            AutomationProperties.SetName(row, picture);
            list.Items.Add(row);
            position += 1;
        }
        panel.Children.Add(border);

        var dialog = new ContentDialog
        {
            Title = report.Title,
            Content = panel,
            // Copy List is the left button of the row, OK the right one and the default (Enter); Escape is OK.
            SecondaryButtonText = RestoreWholeCourseWording.CopyListButton,
            CloseButtonText = AssistWording.MenuDoneButton,
            DefaultButton = ContentDialogButton.Close,
        };
        dialog.SecondaryButtonClick += async (sender, args) =>
        {
            // Copy List copies and never closes the dialog (set before the first await, as
            // ContentDialog reads it when the handler returns). A copy the clipboard refuses is
            // tried again and then shows nothing (round 11 M4); it never throws. Greyed while it
            // tries, so a second press cannot start a second round.
            args.Cancel = true;
            FrameworkElement? copyList = CopyListButtonOf(sender);
            bool copyListHadFocus = copyList is not null && copyList.FocusState != FocusState.Unfocused;
            sender.IsSecondaryButtonEnabled = false;
            await ClipboardCopy.CopyAsync(new WindowsClipboard(), report.ListToCopy);
            sender.IsSecondaryButtonEnabled = true;
            // Greying the button dropped its focus; the keyboard is given it back.
            if (copyListHadFocus) copyList!.Focus(FocusState.Keyboard);
        };
        return dialog;
    }

    /// <summary>The dialog's own Copy List button (its template part <c>SecondaryButton</c>), or null.</summary>
    private static FrameworkElement? CopyListButtonOf(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int index = 0; index < count; index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, index);
            if (child is Button button && button.Name == "SecondaryButton") return button;
            FrameworkElement? found = CopyListButtonOf(child);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>The WinRT clipboard: plain text, flushed so it stays after Plantoir quits; throws while another program holds it.</summary>
    private sealed class WindowsClipboard : IClipboardWriter
    {
        public void Write(string text)
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            package.SetText(text);
            Clipboard.SetContent(package);
            Clipboard.Flush();
        }
    }

    private static TextBlock Words(string text, string automationId)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(words, automationId);
        return words;
    }
}
