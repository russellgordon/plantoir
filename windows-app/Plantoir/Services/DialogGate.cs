using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Plantoir.Core.Models;

namespace Plantoir.Services;

/// <summary>
/// Whether a <see cref="ContentDialog"/> is up in this window (#191). The four
/// window-level accelerators (Ctrl+O, Ctrl+N, Ctrl+Shift+R, F2) have no
/// <c>ScopeOwner</c>, so WinUI may deliver them while a modal dialog holds the
/// foreground; each handler asks <see cref="Holds"/> first and does nothing
/// while one is up.
///
/// <para>Reads the open popups and keeps only those whose child IS a
/// ContentDialog. <c>GetOpenPopupsForXamlRoot</c> unfiltered also reports menu
/// flyouts and tooltips — the reason it was rejected as-is in #191, since
/// Ctrl+O would then die while a context menu is open. Rejected too: a counter
/// every <c>ShowAsync</c> call site increments, which is right only while
/// every one of ~40 call sites remembers it.</para>
///
/// <para>Measured in bundle 11 (documentation/12, "Accelerators under a
/// dialog"): with the positive control that the same keys DO arrive with no
/// dialog up. <see cref="Holds"/> is also how the measurement is MADE: in a run
/// whose state is redirected (<c>--state-dir</c>, which only the UI tests
/// pass), every key it holds is written, one name per line, to
/// <see cref="HeldUnderADialogFileName"/> in that state folder.
/// <c>AcceleratorUnderDialogUiTests</c> reads it back: a key listed there is
/// one WinUI DID deliver under the dialog, so the guard is what stopped it; a
/// key pressed and not listed never reached the handler. A teacher's run never
/// redirects, so it never writes the file.</para>
/// </summary>
public static class DialogGate
{
    /// <summary>The record of held keys, in a redirected run's state folder only.</summary>
    public const string HeldUnderADialogFileName = "accelerators-held-under-a-dialog.txt";

    public static bool IsOpen(XamlRoot? root) => Holder(root) is not null;

    /// <summary>The popup a dialog is up in, or null while none is.</summary>
    private static Popup? Holder(XamlRoot? root)
    {
        if (root is null) return null;
        try { return VisualTreeHelper.GetOpenPopupsForXamlRoot(root).FirstOrDefault(p => p.Child is ContentDialog); }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// Returns once no dialog holds the window's one slot, waited out on the
    /// holding popup's own <c>Closed</c> event, never on a clock (the
    /// sidebar's <c>TheSlotIsFree</c>, for the section's page: #870).
    /// <paramref name="root"/> is asked again each time: a page taken off
    /// screen has none, and then there is nothing to wait for. Cancelled by
    /// <paramref name="stop"/>, with nothing left listening.
    /// </summary>
    public static async Task WhenFreeAsync(Func<XamlRoot?> root, CancellationToken stop = default)
    {
        while (Holder(root()) is { } holder)
        {
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Closed(object? sender, object args) => closed.TrySetResult();
            holder.Closed += Closed;
            // Closed between the read and the subscription: nothing to wait for.
            try { if (holder.IsOpen) await closed.Task.WaitAsync(stop); }
            finally { holder.Closed -= Closed; }
        }
    }

    /// <summary>Each window's line of dialogs waiting for its one place; an entry goes with its window.</summary>
    private static readonly ConditionalWeakTable<XamlRoot, DialogLine> Lines = new();

    /// <summary>
    /// Runs <paramref name="show"/> when its turn for the window's one place
    /// comes, by the closing of the dialog before it (<see cref="DialogLine"/>:
    /// the order, and what a refusal does). For a dialog that must not be lost
    /// because another is up (#1022, #1126). No two dialogs IN the line are let
    /// in at once. Not every one that waits is in it: the sidebar's
    /// <c>ShowWhenTheSlotIsFree</c> and what the section's page holds for
    /// <see cref="WhenFreeAsync"/> wait on the same closing outside its order,
    /// and may get in first; one in the line then keeps its turn.
    /// </summary>
    /// <returns>Not shown when the window is not there, when it was no longer
    /// wanted at its turn, or when <paramref name="leaves"/> came first.</returns>
    public static async Task<DialogTurn<T>> InTurnAsync<T>(Func<XamlRoot?> root, Func<bool> isStillWanted,
                                                           Func<Task<T>> show, CancellationToken leaves = default)
    {
        if (root() is not { } window) return default;
        DialogTurn<T> turn = await Lines.GetValue(window, _ => new DialogLine()).InTurnAsync(
            new Slot(root), isStillWanted, show, leaves,
            refused: problem => App.LogDiagnostic($"a dialog keeps its turn, another is up: {problem.Message}"));
        GC.KeepAlive(window);   // the line is found by it for as long as anyone waits
        return turn;
    }

    /// <summary>The window has closed: every dialog waiting its turn in it is dropped, and none joins (#1022).</summary>
    public static void EmptyTheLine(XamlRoot? root)
    {
        if (root is not null) Lines.GetValue(root, _ => new DialogLine()).Empty();
    }

    /// <summary>Whether <paramref name="root"/>'s window has closed, so that nothing more is shown in it.</summary>
    public static bool HasClosed(XamlRoot? root) =>
        root is null || (Lines.TryGetValue(root, out DialogLine? line) && line.IsEmptied);

    /// <summary><see cref="InTurnAsync{T}"/> for one dialog, made when its turn comes; null when it was not shown.</summary>
    public static async Task<ContentDialogResult?> ShowInTurnAsync(Func<ContentDialog> make, Func<XamlRoot?> root, Func<bool> isStillWanted)
    {
        try
        {
            DialogTurn<ContentDialogResult> turn = await InTurnAsync(root, isStillWanted, () =>
            {
                ContentDialog dialog = make();
                dialog.XamlRoot = root();
                return Plantoir.Views.DialogButtons.ShowAsync(dialog);
            });
            return turn.WasShown ? turn.Answer : null;
        }
        catch (Exception problem)
        {
            App.LogDiagnostic($"a dialog could not be shown at its turn: {problem.Message}");
            return null;
        }
    }

    /// <summary>The window's one place, for <see cref="DialogLine"/>.</summary>
    private sealed class Slot(Func<XamlRoot?> root) : IDialogSlot
    {
        public bool IsHeld => IsOpen(root());

        public Task UntilItIsFree(CancellationToken leaves) => WhenFreeAsync(root, leaves);

        /// <summary>Behind everything the window's thread already has to do, a dialog's own last step among it.</summary>
        public Task UntilTheWindowHasCaughtUp()
        {
            var caughtUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (DispatcherQueue.GetForCurrentThread() is not { } thread
                || !thread.TryEnqueue(DispatcherQueuePriority.Low, () => caughtUp.TrySetResult()))
                caughtUp.TrySetResult();
            return caughtUp.Task;
        }
    }

    /// <summary>
    /// True when a dialog is up, so the accelerator named must do nothing —
    /// and, in a redirected (test) run, records that WinUI delivered it.
    /// </summary>
    public static bool Holds(XamlRoot? root, string accelerator)
    {
        bool open = IsOpen(root);
        if (AppDataRoot.IsRedirected)
        {
            try
            {
                // Every ARRIVAL, held or passed — the positive control for the
                // measurement (bundle 11, W2): a key absent from the held list
                // means something only if the same key, pressed with no dialog
                // up, is shown to arrive at all.
                File.AppendAllText(AppDataRoot.Combine(ArrivedFileName), $"{accelerator} {(open ? "held" : "passed")}{Environment.NewLine}");
                if (open) File.AppendAllText(AppDataRoot.Combine(HeldUnderADialogFileName), accelerator + Environment.NewLine);
            }
            catch (Exception) { /* a measurement must never change what the key does */ }
        }
        return open;
    }

    /// <summary>Every accelerator that reached its handler, in a redirected run only: "&lt;key&gt; held|passed".</summary>
    public const string ArrivedFileName = "accelerators-arrived.txt";
}
