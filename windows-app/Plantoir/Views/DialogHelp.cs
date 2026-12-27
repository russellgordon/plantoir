using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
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
/// WinUI's dialog has no place for a fourth button, so this one goes into the
/// row its template draws the others in (<c>CommandSpace</c>), whose left
/// padding grows by the button's width: the row's own columns, which the
/// template's states change, are left alone. While a dialog is working and has
/// no buttons at all, WinUI hides the row, and this button with it.
/// <para>It is the row's LAST child, though it is drawn first: WinUI gives a
/// dialog's first focus to the first button of the row when nothing before it
/// takes it, and that must not be Help.</para>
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

        // The template's parts can come after Opened (seen in Publish Linked
        // Pages and Copy a Page): then it is the layout that brings them.
        void PutWhenLaidOut(object? sender, object args)
        {
            if (Put(dialog, its)) dialog.LayoutUpdated -= PutWhenLaidOut;
        }
        dialog.Opened += (_, _) =>
        {
            if (!Put(dialog, its)) dialog.LayoutUpdated += PutWhenLaidOut;
        };
        dialog.Closed += (_, _) => dialog.LayoutUpdated -= PutWhenLaidOut;
    }

    /// <summary><see cref="Give"/>, for a dialog made where it is shown.</summary>
    public static ContentDialog With(ContentDialog dialog, DialogHelpPage page)
    {
        Give(dialog, page);
        return dialog;
    }

    /// <summary>Greys the button, or brings it back, with the rest of a dialog that waits for an answer.</summary>
    public static void Enable(ContentDialog dialog, bool enabled)
    {
        if (DialogButtons.TemplatePart(dialog, ButtonId) is Button help) help.IsEnabled = enabled;
    }

    /// <summary>Whether the button is in the row; false while the row is not there yet.</summary>
    private static bool Put(ContentDialog dialog, DialogHelpPage page)
    {
        if (DialogButtons.TemplatePart(dialog, "CommandSpace") is not Grid row) return false;
        // A dialog shown a second time may still have it.
        foreach (UIElement child in row.Children)
            if (child is Button { Name: ButtonId }) return true;

        Thickness padding = row.Padding;
        row.Padding = new Thickness(padding.Left + Size + Gap, padding.Top, padding.Right, padding.Bottom);
        Button help = Make(page);
        Grid.SetColumnSpan(help, Math.Max(1, row.ColumnDefinitions.Count));
        row.Children.Add(help);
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
            // Into the padding made for it, clear of the other buttons.
            Margin = new Thickness(-(Size + Gap), 0, 0, 0),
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
