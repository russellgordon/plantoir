using System;
using System.Collections.Generic;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Windows.UI;

namespace Plantoir.Views;

/// <summary>
/// "Curriculum connections" in Course Settings (#1070, rulings 92, 93, 94 and
/// 238.5; <c>shared-rules.json</c> →
/// <c>curriculumRules.connectionForms.courseSettings</c>; the mac's
/// <c>CurriculumConnectionsView</c>): two radio buttons, the line that says why
/// while they are greyed, and under each button a picture of what it gives.
/// The page owns the choice and makes the change; this draws them.
/// </summary>
internal sealed class CurriculumConnectionsSettingsView
{
    // ---- Stored properties -------------------------------------------------------------

    public StackPanel Root { get; } = new() { Spacing = 4, Margin = new Thickness(0, 6, 0, 0) };

    private readonly CurriculumConnectionsChoice _choice;
    private readonly RadioButtons _buttons;
    private readonly Button _information = InformationButton();

    /// <summary>The keyboard, while the buttons are greyed.</summary>
    private readonly KeyboardWhileGreyed _keyboard = new();

    /// <summary>The form pressed, until the page is told of it.</summary>
    private CurriculumConnectionForm? _pressed;

    private readonly TextBlock _whyGreyed = FormBuilders.ExampleCaption("");
    private readonly Border _listed = new() { CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _folded = new() { CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Top };

    /// <summary>The expectations in the picture on the left; empty until they have been read.</summary>
    private IReadOnlyList<CurriculumConnectionExample.Expectation> _expectations;

    /// <summary>The buttons, in the order they stand in.</summary>
    private static readonly CurriculumConnectionForm[] Forms = { CurriculumConnectionForm.Listed, CurriculumConnectionForm.Folded };

    // ---- Computed properties -----------------------------------------------------------

    /// <summary>Between the two buttons in WinUI's own <see cref="RadioButtons"/>, and so between the two pictures.</summary>
    private static double SpaceBetween =>
        Application.Current.Resources.TryGetValue("RadioButtonsColumnSpacing", out object? spacing) && spacing is double width ? width : 7;

    /// <summary>The words a page has over its connection, in both forms.</summary>
    private static string Title => CurriculumConnectionForms.Heading["## ".Length..];

    // ---- Initializer -------------------------------------------------------------------

    /// <param name="choice">The page's one choice, kept while the form is drawn again.</param>
    /// <param name="expectations">What the pictures last showed; empty before the first reading.</param>
    /// <param name="press">The teacher pressed the button that is not on.</param>
    public CurriculumConnectionsSettingsView(CurriculumConnectionsChoice choice, IReadOnlyList<CurriculumConnectionExample.Expectation> expectations,
                                             Action<CurriculumConnectionForm> press)
    {
        _choice = choice;
        _expectations = expectations;

        var label = new TextBlock { Text = CourseSettingsWording.ConnectionsLabel, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        Root.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { label, _information } });

        _buttons = new RadioButtons { MaxColumns = Forms.Length };
        AutomationProperties.SetAutomationId(_buttons, "curriculumConnections");
        AutomationProperties.SetName(_buttons, CourseSettingsWording.ConnectionsLabel);
        foreach (CurriculumConnectionForm form in Forms)
        {
            var button = new RadioButton { Content = CourseSettingsWording.ConnectionsButton(form) };
            AutomationProperties.SetAutomationId(button, form == CurriculumConnectionForm.Folded ? "curriculumConnections-folded" : "curriculumConnections-listed");
            _buttons.Items.Add(button);
        }
        _buttons.SelectedIndex = Array.IndexOf(Forms, choice.Form);
        // What this file chooses is always the form the choice has already, so only a press gives the other.
        _buttons.SelectionChanged += (_, _) =>
        {
            if (_buttons.SelectedIndex < 0) return;
            CurriculumConnectionForm chosen = Forms[_buttons.SelectedIndex];
            _pressed = chosen == _choice.Form ? null : chosen;
            if (_pressed is null) return;
            // An arrow key chooses a button while the keyboard is still on its way to
            // it (WinUI's RadioButtons), and it cannot be moved again until it is
            // there. The press greys the buttons, so it waits for that.
            _buttons.DispatcherQueue.TryEnqueue(() =>
            {
                if (_pressed is not { } form) return;
                _pressed = null;
                press(form);
            });
        };
        Root.Children.Add(_buttons);

        // Right under the buttons it is about, as under the Unit word's Rename….
        AutomationProperties.SetAutomationId(_whyGreyed, "curriculumConnectionsWait");
        Root.Children.Add(_whyGreyed);

        // Only to look at: the buttons say the same in words.
        var pictures = new Grid { ColumnSpacing = SpaceBetween, IsHitTestVisible = false, Margin = new Thickness(0, 4, 0, 0) };
        pictures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pictures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_folded, 1);
        pictures.Children.Add(_listed);
        pictures.Children.Add(_folded);
        Root.Children.Add(pictures);

        // Each button is as wide as the picture under it.
        pictures.SizeChanged += (_, size) =>
        {
            double half = Math.Max(0, Math.Floor((size.NewSize.Width - SpaceBetween) / 2));
            foreach (object item in _buttons.Items) ((RadioButton)item).MinWidth = half;
        };
        Root.ActualThemeChanged += (_, _) => DrawThePictures();
        Draw();
    }

    // ---- What the page tells it --------------------------------------------------------

    /// <summary>The course's expectations were read.</summary>
    public void Show(IReadOnlyList<CurriculumConnectionExample.Expectation> expectations)
    {
        _expectations = expectations;
        DrawThePictures();
    }

    /// <summary>The form, or whether another can be chosen, may have changed.</summary>
    public void Draw()
    {
        _buttons.SelectedIndex = Array.IndexOf(Forms, _pressed ?? _choice.Form);
        bool mayChoose = _choice.MayChoose;
        if (!mayChoose)
        {
            foreach (object item in _buttons.Items) _keyboard.MoveOff((RadioButton)item, _information, comesBack: _choice.IsBeingChanged);
        }
        _buttons.IsEnabled = mayChoose;
        if (mayChoose && _buttons.SelectedIndex >= 0) _keyboard.GiveBackTo((RadioButton)_buttons.Items[_buttons.SelectedIndex]);
        string? why = mayChoose ? null : _choice.WhyGreyed;
        _whyGreyed.Text = why ?? "";
        _whyGreyed.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetHelpText(_buttons, why ?? "");
        DrawThePictures();
    }

    // ---- Drawing -----------------------------------------------------------------------

    /// <summary>The ⓘ beside the label, as the tree's others are, with ruling 94's words.</summary>
    private static Button InformationButton()
    {
        // A fixed width: a flyout whose text has only a maximum is measured as one line.
        var text = new TextBlock { Text = CourseSettingsWording.ConnectionsInformation, TextWrapping = TextWrapping.Wrap, Width = FormBuilders.BlockedReasonFlyoutWidth };
        AutomationProperties.SetAutomationId(text, "curriculumConnectionsInformationText");
        var flyout = new Flyout { Content = text };
        flyout.Opened += (_, _) => FormBuilders.HearKeysIn(text, FormBuilders.SpendF2);
        var button = new Button
        {
            Content = new FontIcon { Glyph = Glyphs.Info, FontSize = 14 },
            Padding = new Thickness(6),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Flyout = flyout,
        };
        AutomationProperties.SetAutomationId(button, "curriculumConnectionsInformation");
        AutomationProperties.SetName(button, CourseSettingsWording.ConnectionsLabel);
        ToolTipService.SetToolTip(button, CourseSettingsWording.ConnectionsLabel);
        return button;
    }

    private void DrawThePictures()
    {
        _listed.Child = ListedInFull();
        _folded.Child = FoldedIntoABox();
        ShowTheEdge(_listed, isChosen: _choice.Form == CurriculumConnectionForm.Listed);
        ShowTheEdge(_folded, isChosen: _choice.Form == CurriculumConnectionForm.Folded);
    }

    /// <summary>The expectations under their heading.</summary>
    private StackPanel ListedInFull()
    {
        var page = new StackPanel { Spacing = 6 };
        page.Children.Add(Words(Title, 13, isBold: true));
        foreach (CurriculumConnectionExample.Expectation expectation in _expectations)
        {
            page.Children.Add(new StackPanel { Children = { Words(expectation.Code, 12, isBold: true), Words(expectation.Text, 12) } });
        }
        return page;
    }

    /// <summary>The box as a student first finds it, closed, in the colours drawn.</summary>
    private Border FoldedIntoABox()
    {
        bool isDark = Root.ActualTheme == ElementTheme.Dark;
        var ink = new SolidColorBrush(isDark ? Color.FromArgb(255, 135, 184, 242) : Color.FromArgb(255, 10, 84, 168));
        var row = new Grid { ColumnSpacing = 4 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        TextBlock title = Words(Title, 12, isBold: true);
        title.Foreground = ink;
        FrameworkElement[] parts = { Symbol(Glyphs.Info, ink), title, Symbol(Glyphs.ChevronRight, ink) };
        for (int column = 0; column < parts.Length; column++)
        {
            Grid.SetColumn(parts[column], column);
            row.Children.Add(parts[column]);
        }
        return new Border
        {
            Child = row,
            Padding = new Thickness(7, 6, 7, 6),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(255, 43, 87, 128) : Color.FromArgb(255, 158, 194, 235)),
            Background = new SolidColorBrush(isDark ? Color.FromArgb(255, 28, 41, 56) : Color.FromArgb(255, 237, 245, 252)),
        };
    }

    /// <summary>The chosen picture has the accent colour round it; what is in it does not move.</summary>
    private static void ShowTheEdge(Border picture, bool isChosen)
    {
        double edge = isChosen ? 3 : 1;
        picture.Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"];
        picture.BorderBrush = (Brush)Application.Current.Resources[isChosen ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush"];
        picture.BorderThickness = new Thickness(edge);
        picture.Padding = new Thickness(13 - edge);
    }

    /// <summary>Words in a picture, which a screen reader is not handed.</summary>
    private static TextBlock Words(string text, double size, bool isBold = false)
    {
        var words = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (isBold) words.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetAccessibilityView(words, AccessibilityView.Raw);
        return words;
    }

    private static FontIcon Symbol(string glyph, Brush ink)
    {
        var symbol = new FontIcon { Glyph = glyph, FontSize = 12, Foreground = ink };
        AutomationProperties.SetAccessibilityView(symbol, AccessibilityView.Raw);
        return symbol;
    }
}
