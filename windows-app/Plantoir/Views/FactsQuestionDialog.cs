using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The one dialog every question with facts is asked in (#1000, #1002,
/// R43-86; the mac's <c>FactsQuestionSheet</c>): the title in WinUI's own
/// title style, Plantoir's icon beside the one sentence, and the facts in a
/// tinted block, labels right-aligned against left-aligned values. Nothing is
/// red and no button is the default: the focus starts on Cancel
/// (<see cref="DialogButtons.AskWithNoDefault"/>). Windows' own button order
/// stands (Russell, 2026-11-19): the action, the other action, Cancel.
/// <c>QuestionDialogScanTests</c> holds the drawing of rows to this file.
/// </summary>
public static class FactsQuestionDialog
{
    // MARK: - Functions

    /// <summary>
    /// The dialog for <paramref name="question"/>, not yet shown. Primary is
    /// <see cref="FactsQuestion.Action"/>, Secondary
    /// <see cref="FactsQuestion.OtherAction"/>; any other answer is Cancel.
    /// </summary>
    public static ContentDialog Make(FactsQuestion question, string identifier)
    {
        StackPanel body = Body(question, identifier, reportsAProblem: false);
        var dialog = new ContentDialog
        {
            Title = question.Title,
            Content = body,
            PrimaryButtonText = question.Action,
            CloseButtonText = question.Cancel,
        };
        if (question.OtherAction is { } other) dialog.SecondaryButtonText = other;
        // One width for every question, wide enough for three buttons.
        dialog.Resources["ContentDialogMinWidth"] = Width;
        dialog.Resources["ContentDialogMaxWidth"] = Width;
        AutomationProperties.SetAutomationId(dialog, identifier);
        DialogButtons.AskWithNoDefault(dialog);
        body.Loaded += (_, _) => ShowTheWholeTitle(dialog);
        return dialog;
    }

    /// <summary>
    /// WinUI's dialog draws at most two lines of its title and cuts the rest
    /// off with nothing to say so (<c>MaxLines="2"</c> in its own template),
    /// so the question about a reference course's name that is taken ended at
    /// "replace it with the" (#826). A question is read to its end, as the
    /// Mac's is: as many lines as its words need. The title stays a plain
    /// string in WinUI's own style (<c>DialogTitleScanTests</c>).
    /// </summary>
    private static void ShowTheWholeTitle(ContentDialog dialog)
    {
        if (DialogButtons.TemplatePart(dialog, "Title") is not Control title) return;
        title.ApplyTemplate();   // its presenter may not be made yet
        if (VisualTreeHelper.GetChildrenCount(title) > 0 && VisualTreeHelper.GetChild(title, 0) is ContentPresenter words)
            words.MaxLines = 0;   // no limit
    }

    /// <summary>
    /// What is under the title: the one sentence, then the facts. For a dialog
    /// that shows the question as one of its steps. A question has Plantoir's
    /// icon beside its sentence; a message that reports a problem has no
    /// picture at all (ruling 219.4), so every caller says which it is.
    /// </summary>
    internal static StackPanel Body(FactsQuestion question, string identifier, bool reportsAProblem)
    {
        var content = new StackPanel { Spacing = 18 };
        // No sentence: no line for it, and so no gap (#1163, a course that comes back beside the others).
        if (question.Message.Length > 0) content.Children.Add(reportsAProblem ? Words(question.Message, identifier) : BesideThePicture(question.Message, identifier));
        if (question.Rows.Count > 0) content.Children.Add(TheFacts(question.Rows, identifier));
        return content;
    }

    /// <summary>
    /// The three buttons are equal thirds of it, and "Restore Whole Course" is
    /// cut short at 540 (seen 2026-12-23). The Rename dialog for the word for a
    /// unit, whose facts follow what is typed, is as wide.
    /// </summary>
    internal const double Width = 560;
    private const double PictureSide = 40;

    private static Grid BesideThePicture(string message, string identifier)
    {
        var line = new Grid { ColumnSpacing = 14 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var picture = new Image
        {
            Width = PictureSide,
            Height = PictureSide,
            VerticalAlignment = VerticalAlignment.Center,
            Source = new BitmapImage(new Uri("ms-appx:///Assets/PlantoirIcon.png")),
        };
        // It says nothing a teacher needs read out.
        AutomationProperties.SetAccessibilityView(picture, AccessibilityView.Raw);
        line.Children.Add(picture);

        TextBlock sentence = Words(message, identifier);
        sentence.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(sentence, 1);
        line.Children.Add(sentence);
        return line;
    }

    private static TextBlock Words(string message, string identifier)
    {
        var sentence = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(sentence, identifier + "Message");
        return sentence;
    }

    /// <summary>The facts: the label's column is as wide as its longest label, up to <see cref="WidestLabel"/>, and each value wraps in its own. Schedule a deploy shows them under its day and time (ruling 222.11).</summary>
    internal static Border TheFacts(IReadOnlyList<FactsQuestionRow> rows, string identifier)
    {
        var table = new Grid { ColumnSpacing = 12, RowSpacing = 7 };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int index = 0; index < rows.Count; index++)
        {
            FactsQuestionRow row = rows[index];
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock
            {
                Text = row.DrawnLabel,
                FontSize = FactSize,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Right,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = WidestLabel,
            };
            // Narrator reads the label with its value, once, from the value.
            AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
            Grid.SetRow(label, index);
            table.Children.Add(label);

            var value = new TextBlock
            {
                Text = row.Value,
                FontSize = FactSize,
                TextWrapping = TextWrapping.Wrap,
            };
            AutomationProperties.SetName(value, row.Spoken);
            AutomationProperties.SetAutomationId(value, $"{identifier}Row{index}");
            Grid.SetRow(value, index);
            Grid.SetColumn(value, 1);
            table.Children.Add(value);
        }
        var block = (Border)XamlReader.Load(TintedBlock);
        block.Child = table;
        return block;
    }

    /// <summary>
    /// The same facts with new values, where they stand: for a dialog whose
    /// facts follow what is typed. <paramref name="facts"/> is what
    /// <see cref="TheFacts"/> made, and <paramref name="rows"/> are its rows,
    /// as many and in the same order.
    /// </summary>
    internal static void SayAgain(Border facts, IReadOnlyList<FactsQuestionRow> rows)
    {
        foreach (TextBlock value in ((Grid)facts.Child).Children.OfType<TextBlock>().Where(words => Grid.GetColumn(words) == 1))
        {
            FactsQuestionRow said = rows[Grid.GetRow(value)];
            if (value.Text == said.Value) continue;
            value.Text = said.Value;
            AutomationProperties.SetName(value, said.Spoken);
        }
    }

    private const double FactSize = 13;

    /// <summary>About two fifths of the facts: at Windows' larger text sizes a long label wraps, and the values keep the rest.</summary>
    private const double WidestLabel = 200;

    /// <summary>Read as markup so the tint is a ThemeResource, and follows Light, Dark and the contrast themes while the question is up.</summary>
    private const string TintedBlock =
        """
        <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                Background="{ThemeResource ControlAltFillColorTertiaryBrush}"
                BorderBrush="{ThemeResource CardStrokeColorDefaultBrush}"
                BorderThickness="1" CornerRadius="8" Padding="14,12" />
        """;
}
