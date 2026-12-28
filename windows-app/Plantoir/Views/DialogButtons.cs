using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Views;

/// <summary>
/// The ONE place a ContentDialog's main button is enabled or disabled (#491
/// item 2): the rule is <see cref="PrimaryButtonLook.For"/>, and this applies
/// it — enablement, which button is the default, and the accent style —
/// together, so no dialog can grey its main button and leave it looking like
/// the default. <c>DefaultButtonScanTests</c> holds every
/// <c>IsPrimaryButtonEnabled</c> write under <c>Plantoir/</c> to this file.
/// </summary>
public static class DialogButtons
{
    public static void EnablePrimary(ContentDialog dialog, bool enabled, PrimaryKind kind = PrimaryKind.TakesEnterWhenEnabled)
    {
        var look = PrimaryButtonLook.For(enabled, kind);
        dialog.IsPrimaryButtonEnabled = enabled;
        switch (look.Default)
        {
            case DefaultChoice.Primary: dialog.DefaultButton = ContentDialogButton.Primary; break;
            case DefaultChoice.None:
                // Only the main button's own default is taken away: a dialog whose
                // default is Close or Secondary keeps it.
                if (dialog.DefaultButton == ContentDialogButton.Primary) dialog.DefaultButton = ContentDialogButton.None;
                break;
        }
        if (kind == PrimaryKind.NotTheDefault) return;
        // Taken back to the dialog's own, never to null, because ContentDialog's style
        // gives each button DefaultButtonStyle, which has the round corners, and a
        // null there leaves WinUI's bare square button (#992).
        if (look.AccentStyle) dialog.PrimaryButtonStyle = (Style)Application.Current.Resources["AccentButtonStyle"];
        else dialog.ClearValue(ContentDialog.PrimaryButtonStyleProperty);
    }

    /// <summary>
    /// A question where Enter must not go ahead (#979, the mac's #973 and
    /// #987): no button is the default, and the cancelling button (WinUI's
    /// Close button, which Escape already presses) holds the focus when the
    /// dialog opens.
    /// </summary>
    /// <remarks>
    /// The focus is the half that matters. WinUI's ContentDialog puts its
    /// first focus on the first focusable control in its content, then on the
    /// default button, then on the first focusable BUTTON in its row, which
    /// is the Primary one: the go-ahead (ContentDialog_Partial.cpp,
    /// SetInitialFocusElement). A focused button takes Enter and Space. So a
    /// question with no default and nothing focusable in it opened with the
    /// focus on Remove, Delete or Quit Anyway, and Enter pressed it
    /// (measured on the Windows VM, QuestionDialogKeysUiTests). With the
    /// focus on Cancel, Enter and Space press the visible Cancel, as Escape
    /// does; nothing is hidden and no key is caught.
    /// Apple's HIG, Alerts: "Note that you don't want to make a Cancel button
    /// the default button" and "If you want to encourage people to read an
    /// alert and not just automatically press Return to dismiss it, avoid
    /// making any button the default button."
    /// <c>QuestionDialogScanTests</c> holds every question to this helper.
    /// <para>This marks the question; <see cref="ShowAsync"/> shows it and
    /// keeps the first focus off the go-ahead. Show it no other way
    /// (<c>QuestionDialogScanTests</c>).</para>
    /// </remarks>
    public static void AskWithNoDefault(ContentDialog dialog)
    {
        dialog.DefaultButton = ContentDialogButton.None;
        AskedWithNoDefault.AddOrUpdate(dialog, true);
    }

    /// <summary>
    /// A question whose go-ahead changes nothing (Try Again, #925): it takes
    /// Enter and the first focus, as WinUI gives a default button.
    /// </summary>
    public static void GoAheadChangesNothing(ContentDialog dialog)
    {
        AskedWithNoDefault.Remove(dialog);
        dialog.DefaultButton = ContentDialogButton.Primary;
    }

    /// <summary>
    /// Grey the dialog's Close button, or bring it back: WinUI's dialog has no
    /// setting for it. Escape still asks the dialog to close, so a dialog that
    /// must stay also cancels its <c>Closing</c> (#1064).
    /// </summary>
    public static void EnableClose(ContentDialog dialog, bool enabled)
    {
        if (TemplatePart(dialog, "CloseButton") is Control close) close.IsEnabled = enabled;
    }

    /// <summary>
    /// The focus goes to the button that answers a step just shown: the
    /// default one, or the one Escape presses when there is no default or it
    /// is grey. Called where the step's buttons are set, never in a step
    /// whose table or field takes the focus itself.
    /// </summary>
    /// <remarks>
    /// While a dialog works its buttons are grey or gone, so WinUI moves the
    /// focus from the one just pressed to Help (#886). Left there, Enter at
    /// the answer would open Help: a focused button takes Enter before the
    /// default one does.
    /// </remarks>
    public static void FocusTheAnswer(ContentDialog dialog) =>
        FocusTheAnswer(dialog, dialog.DefaultButton == ContentDialogButton.Primary
                               && dialog.IsPrimaryButtonEnabled && dialog.PrimaryButtonText.Length > 0);

    /// <param name="goesAhead">Whether it is the main button; otherwise the one Escape presses.</param>
    public static void FocusTheAnswer(ContentDialog dialog, bool goesAhead)
    {
        dialog.UpdateLayout();   // a button that has just come back takes no focus until it is laid out
        string part = goesAhead ? "PrimaryButton" : "CloseButton";
        string says = Says();
        FocusInItsWindow(dialog, () => Says() == says ? TemplatePart(dialog, part) as Control : null);

        // Another step's buttons say something else.
        string Says() => $"{dialog.PrimaryButtonText}|{dialog.SecondaryButtonText}|{dialog.CloseButtonText}";
    }

    /// <summary><see cref="FocusTheAnswer(ContentDialog)"/>, for a step whose table takes the focus as it appears.</summary>
    public static void FocusTheTable(ContentDialog dialog, Control table) =>
        FocusInItsWindow(dialog, () => table.IsLoaded ? table : null);

    /// <summary>
    /// Called BEFORE the main button greys for something begun elsewhere: when
    /// it has the keyboard, the keyboard goes to <paramref name="standIn"/>, a
    /// control on which a second Enter does nothing. Left alone, WinUI chooses
    /// another button, Help or Cancel, which that Enter would press. Does
    /// nothing when the keyboard is elsewhere (<see cref="KeyboardWhileGreyed"/> is the same for
    /// a control on a page).
    /// </summary>
    /// <remarks>
    /// What greys it is often done in another window, so the focus waits for
    /// this dialog's window to come back, and never brings it over the other.
    /// </remarks>
    public static void MoveTheKeyboardOffPrimary(ContentDialog dialog, Control standIn)
    {
        if (TemplatePart(dialog, "PrimaryButton") is Control primary) MoveTheKeyboardOff(dialog, primary, standIn);
    }

    /// <summary><see cref="MoveTheKeyboardOffPrimary"/>, for a button inside the dialog.</summary>
    public static void MoveTheKeyboardOff(ContentDialog dialog, Control greying, Control standIn)
    {
        if (dialog.XamlRoot is not { } root || !greying.IsEnabled) return;
        if (!ReferenceEquals(FocusManager.GetFocusedElement(root), greying)) return;
        FocusInItsWindow(dialog, () => standIn.IsEnabled ? standIn : null);
    }

    /// <summary>What a dialog waits to focus when its window comes back; an entry goes with its dialog.</summary>
    private static readonly ConditionalWeakTable<ContentDialog, Action> LetsGoOfTheWait = new();

    /// <summary>
    /// The focus moves now when the dialog's window is the active one, and
    /// otherwise once, as that window comes back.
    /// </summary>
    /// <remarks>
    /// WinUI's focus in a window that is not active brings it to the front
    /// (its docs/design-notes/focus.md). A teacher reading Help while a dialog
    /// works would have Plantoir come over it, and an Enter meant for Help's
    /// search box would press the answer's button.
    /// <para>The wait ends when the dialog closes or another focus is asked
    /// for. No timed wait: the window's own Activated event is it.</para>
    /// </remarks>
    /// <param name="itsControl">The control, or null once its step has gone.</param>
    private static void FocusInItsWindow(ContentDialog dialog, Func<Control?> itsControl)
    {
        if (LetsGoOfTheWait.TryGetValue(dialog, out Action? letGo)) letGo();
        if (App.OpenWindows.FirstOrDefault(open => ReferenceEquals(open.Content?.XamlRoot, dialog.XamlRoot)) is not MainWindow window) return;   // it has closed
        if (window.IsInFront)
        {
            itsControl()?.Focus(FocusState.Programmatic);
            return;
        }

        void ComesBack(object sender, WindowActivatedEventArgs args)
        {
            if (args.WindowActivationState == WindowActivationState.Deactivated) return;
            StopWaiting();
            itsControl()?.Focus(FocusState.Programmatic);
        }
        void HasClosed(ContentDialog sender, ContentDialogClosedEventArgs args) => StopWaiting();
        void StopWaiting()
        {
            window.Activated -= ComesBack;
            dialog.Closed -= HasClosed;
            LetsGoOfTheWait.Remove(dialog);
        }
        window.Activated += ComesBack;
        dialog.Closed += HasClosed;
        LetsGoOfTheWait.AddOrUpdate(dialog, StopWaiting);
    }

    /// <summary>The questions <see cref="AskWithNoDefault"/> has marked; an entry goes with its dialog.</summary>
    private static readonly ConditionalWeakTable<ContentDialog, object> AskedWithNoDefault = new();

    /// <summary>
    /// Show a dialog. A question marked by <see cref="AskWithNoDefault"/>
    /// has every focus that comes into it from outside sent to its Close
    /// button BEFORE it lands, so WinUI's own first focus cannot reach a
    /// go-ahead, whether it comes before Opened or after it.
    /// </summary>
    /// <remarks>
    /// What ends it, for good: the focus having LANDED in this dialog, which
    /// it does on Close (<c>FocusManager.GotFocus</c>, or a move that already
    /// starts inside, whichever is seen first), the person's own click in it,
    /// or the dialog's end. A focus only on its way in never ends it, so
    /// there is no first try to use up
    /// (<see cref="DialogFirstFocus.GoesToTheCancellingButton"/>). A move that
    /// cannot be sent to Close is cancelled.
    /// <para>Nothing is focused in Opened: that call could itself be taken for
    /// the first focus, and it can come before WinUI's (measured in the
    /// Windows VM, 2026-12-23, #1002 f). No timed wait, and no key is
    /// caught.</para>
    /// <para>The event is the app's, not the dialog's, so it is joined only
    /// while this dialog is shown and left in a finally: a ShowAsync that
    /// throws, because another dialog is up, leaves nothing behind. Only a
    /// focus inside THIS dialog is moved. Class Dates does the same
    /// (<c>ShowWithTheFirstFocusInTheBoxAsync</c>).</para>
    /// </remarks>
    public static async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (!AskedWithNoDefault.TryGetValue(dialog, out _)) return await dialog.ShowAsync();

        void SendTheFirstFocusToClose(object? sender, GettingFocusEventArgs args)
        {
            if (!IsInside(dialog, args.NewFocusedElement)) return;   // not this dialog's
            if (!DialogFirstFocus.GoesToTheCancellingButton(
                    comesFromInsideTheDialog: IsInside(dialog, args.OldFocusedElement),
                    madeByThePersonsPointer: args.FocusState == FocusState.Pointer))
            {
                StopListening();
                return;
            }
            var close = Named(dialog, "CloseButton");
            if (close is not null && ReferenceEquals(args.NewFocusedElement, close)) return;
            if (close is null || !args.TrySetNewFocusedElement(close)) args.TryCancel();
        }

        void TheFocusHasLanded(object? sender, FocusManagerGotFocusEventArgs args)
        {
            if (IsInside(dialog, args.NewFocusedElement)) StopListening();
        }

        void StopListening()
        {
            FocusManager.GettingFocus -= SendTheFirstFocusToClose;
            FocusManager.GotFocus -= TheFocusHasLanded;
        }

        FocusManager.GettingFocus += SendTheFirstFocusToClose;
        FocusManager.GotFocus += TheFocusHasLanded;
        try
        {
            return await dialog.ShowAsync();
        }
        finally
        {
            StopListening();
        }
    }

    /// <summary>Whether an element is <paramref name="dialog"/> or inside it, by its visual parents.</summary>
    private static bool IsInside(ContentDialog dialog, DependencyObject? element)
    {
        for (var step = element; step is not null; step = VisualTreeHelper.GetParent(step))
            if (ReferenceEquals(step, dialog)) return true;
        return false;
    }

    /// <summary>
    /// A named part of the dialog's template ("CloseButton", "LayoutRoot"),
    /// once it is shown. Looked for under the dialog first, then from the top
    /// of the tree its content is drawn in, since WinUI draws a dialog in a
    /// popup of its own.
    /// </summary>
    public static FrameworkElement? TemplatePart(ContentDialog dialog, string name)
    {
        if (Named(dialog, name) is { } underTheDialog) return underTheDialog;
        DependencyObject? top = dialog.Content as DependencyObject;
        if (top is null) return null;
        while (VisualTreeHelper.GetParent(top) is { } parent) top = parent;
        return Named(top, name);
    }

    private static FrameworkElement? Named(DependencyObject root, string name)
    {
        var waiting = new Queue<DependencyObject>();
        waiting.Enqueue(root);
        while (waiting.Count > 0)
        {
            var next = waiting.Dequeue();
            if (next is FrameworkElement element && element.Name == name) return element;
            int count = VisualTreeHelper.GetChildrenCount(next);
            for (int index = 0; index < count; index++) waiting.Enqueue(VisualTreeHelper.GetChild(next, index));
        }
        return null;
    }
}
