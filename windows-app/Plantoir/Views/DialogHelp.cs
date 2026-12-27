using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;
using Windows.System;

namespace Plantoir.Views;

/// <summary>
/// The Help button of a dialog (#886, the owner's ruling of 2026-11-20): a
/// round "?" in the dialog's bottom-left corner, level with its buttons, named
/// "Help". It opens the dialog's own page in Plantoir's Help window, and F1 is
/// its key. Which page is <see cref="DialogHelpPages"/>'.
/// </summary>
/// <remarks>
/// WinUI's dialog has no place for a fourth button. This one is put beside the
/// row its template draws the others in (<c>CommandSpace</c>), in the same row
/// of the same grid, and the others' left padding grows by its width; their own
/// columns, which the template's states change, are left alone. Beside it and
/// not in it: WinUI hides the others' row while a dialog works and has no
/// buttons, and Help is always there.
/// <para>It comes after the others in the tree, though it is drawn first:
/// WinUI gives a dialog's first focus to the first button when nothing before
/// it takes it, and that must not be Help.</para>
/// <para>What it takes from the others' width would cut a long label, so
/// theirs wrap onto a second line (<c>WordsWhole</c>).</para>
/// </remarks>
public static class DialogHelp
{
    // MARK: - Stored properties

    /// <summary>The button's name to UI Automation, the same in every dialog.</summary>
    public const string ButtonId = "dialogHelpButton";

    private const double Size = 32;
    private const double Gap = 12;

    // MARK: - Functions

    /// <summary>
    /// Gives <paramref name="dialog"/> its Help button; called once, before it
    /// is shown. No page, no button: the outline names none for that dialog.
    /// </summary>
    public static void Give(ContentDialog dialog, DialogHelpPage? page)
    {
        if (page is null) return;
        DialogHelpPage its = page;

        // At the layout that brings the template's parts, so the button is in
        // the first picture of the dialog and nothing moves to make room.
        void PutWhenLaidOut(object? sender, object args)
        {
            if (Put(dialog, its)) dialog.LayoutUpdated -= PutWhenLaidOut;
        }
        dialog.Loading += (_, _) =>
        {
            dialog.LayoutUpdated -= PutWhenLaidOut;
            dialog.LayoutUpdated += PutWhenLaidOut;
        };
        dialog.Closed += (_, _) => dialog.LayoutUpdated -= PutWhenLaidOut;
    }

    /// <summary><see cref="Give"/>, for a dialog made where it is shown.</summary>
    public static ContentDialog With(ContentDialog dialog, DialogHelpPage page)
    {
        Give(dialog, page);
        return dialog;
    }

    /// <summary>
    /// Whether the keyboard may come to the button. Not while a dialog works
    /// and its other buttons are grey or gone: the focus would move here from
    /// the one just pressed, and Enter would open Help. A click and F1 always
    /// work, and the button is never greyed.
    /// </summary>
    public static void TakesTheKeyboard(ContentDialog dialog, bool takes)
    {
        if (DialogButtons.TemplatePart(dialog, ButtonId) is Button help) help.IsTabStop = takes;
    }

    /// <summary>The height the button keeps at the dialog's foot when the others are gone; 0 in a dialog that has none.</summary>
    public static double HeightKept(ContentDialog dialog) =>
        DialogButtons.TemplatePart(dialog, ButtonId) is Button help ? help.ActualHeight + help.Margin.Top + help.Margin.Bottom : 0;

    /// <summary>Whether the button is there; false while the template's parts are not.</summary>
    private static bool Put(ContentDialog dialog, DialogHelpPage page)
    {
        if (DialogButtons.TemplatePart(dialog, "CommandSpace") is not Grid row || VisualTreeHelper.GetParent(row) is not Grid space) return false;
        // A dialog shown a second time may still have it.
        foreach (UIElement child in space.Children)
            if (child is Button { Name: ButtonId }) return true;

        Thickness padding = row.Padding;
        row.Padding = new Thickness(padding.Left + Size + Gap, padding.Top, padding.Right, padding.Bottom);
        foreach (UIElement child in row.Children)
            if (child is Button other) other.ContentTemplate = ChangeLeftPartWayDialog.WordsWhole();

        Button help = Make(page);
        help.Margin = new Thickness(padding.Left, padding.Top, 0, padding.Bottom);
        Grid.SetRow(help, Grid.GetRow(row));
        space.Children.Add(help);
        row.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,
            (_, _) => help.IsTabStop = row.Visibility == Visibility.Visible);
        return true;
    }

    private static Button Make(DialogHelpPage page)
    {
        var help = new Button
        {
            Name = ButtonId,
            Content = new SymbolIcon(Symbol.Help),
            Width = Size,
            Height = Size,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(Size / 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(help, PlantoirHelp.HelpButtonName);
        AutomationProperties.SetAutomationId(help, ButtonId);
        ToolTipService.SetToolTip(help, $"{PlantoirHelp.HelpButtonName} (F1)");
        help.Click += (_, _) => HelpWindow.ShowPage(page.Id);

        // On the visible button, so it works in the Settings window too, which
        // has no menu bar. The menu's own F1 does not arrive under a dialog
        // (measured, documentation 12, "Accelerators under a dialog").
        var key = new KeyboardAccelerator { Key = VirtualKey.F1 };
        key.Invoked += (_, pressed) =>
        {
            // Handled, always: left unhandled it would press the button as well.
            pressed.Handled = true;
            HelpWindow.ShowPage(page.Id);
        };
        help.KeyboardAccelerators.Add(key);
        return help;
    }
}
