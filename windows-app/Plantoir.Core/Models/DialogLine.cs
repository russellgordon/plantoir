namespace Plantoir.Core.Models;

/// <summary>A window's one place for a dialog, as <see cref="DialogLine"/> sees it.</summary>
public interface IDialogSlot
{
    /// <summary>Whether a dialog has the place now, one that is still closing included.</summary>
    bool IsHeld { get; }

    /// <summary>Completes as the place comes free, on the closing of the dialog that has it, or is cancelled by <paramref name="leaves"/>.</summary>
    Task UntilItIsFree(CancellationToken leaves);

    /// <summary>Completes once the window has done what it already had to do.</summary>
    Task UntilTheWindowHasCaughtUp();
}

/// <summary>What came of waiting for a turn: whether the dialog was shown at all, and its answer.</summary>
public readonly record struct DialogTurn<T>(bool WasShown, T? Answer);

/// <summary>
/// The dialogs of one window that wait for its one place (#1022, #1126):
/// WinUI shows one ContentDialog in a window and throws for a second. The
/// first to wait is the first shown; each is let in by the closing of the
/// dialog before it, never by a clock; and one no longer wanted when its turn
/// comes is not shown. The window's side is <c>Services/DialogGate</c>.
/// </summary>
/// <remarks>
/// Not every dialog stands in the line: one shown straight from a press does
/// not. So a turn can still be refused, by such a dialog opening in the same
/// beat. That is not a try used up: the turn is kept, and waits for that
/// dialog's closing.
/// </remarks>
public sealed class DialogLine
{
    // MARK: - Stored properties

    private readonly object _gate = new();

    /// <summary>Completed when the last to join has had its turn, or left. Read and written under <see cref="_gate"/>.</summary>
    private Task _lastInLine = Task.CompletedTask;

    /// <summary>Cancelled when the window has closed. Never disposed: it holds no timer.</summary>
    private readonly CancellationTokenSource _emptied = new();

    // MARK: - Computed properties

    /// <summary>The window has closed: nothing more is shown in it.</summary>
    public bool IsEmptied => _emptied.IsCancellationRequested;

    // MARK: - Functions

    /// <summary>The window has closed: everyone waiting leaves, and nobody joins from now on.</summary>
    public void Empty() => _emptied.Cancel();

    /// <summary>
    /// Waits for the turn, then runs <paramref name="show"/>, which builds the
    /// dialog and completes with its answer. The turn is kept until then.
    /// </summary>
    /// <param name="slot">The window's place.</param>
    /// <param name="isStillWanted">Asked when the turn comes, and again after a refusal.</param>
    /// <param name="show">Shows the dialog. It throws when another has the place.</param>
    /// <param name="leaves">Leaves the line. A dialog already shown is not taken down by it.</param>
    /// <param name="refused">Told of each refusal, for the log.</param>
    /// <exception cref="Exception">
    /// What <paramref name="show"/> threw, when no dialog had the place and a
    /// second try, once the window had caught up, was refused too: it is not
    /// another dialog that keeps this one from showing.
    /// </exception>
    public async Task<DialogTurn<T>> InTurnAsync<T>(IDialogSlot slot, Func<bool> isStillWanted, Func<Task<T>> show,
                                                    CancellationToken leaves = default, Action<Exception>? refused = null)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(leaves, _emptied.Token);
        leaves = either.Token;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task before;
        lock (_gate)
        {
            before = _lastInLine;
            _lastInLine = done.Task;
        }
        try
        {
            if (!await Comes(before, leaves)) return default;
            bool refusedWithNothingUp = false;
            while (true)
            {
                while (slot.IsHeld)
                {
                    refusedWithNothingUp = false;
                    if (!await Comes(slot.UntilItIsFree(leaves), leaves)) return default;
                }
                if (leaves.IsCancellationRequested || !isStillWanted()) return default;
                try
                {
                    return new DialogTurn<T>(true, await show());
                }
                catch (Exception problem) when (slot.IsHeld)
                {
                    refused?.Invoke(problem);
                }
                catch (Exception problem) when (!refusedWithNothingUp)
                {
                    refusedWithNothingUp = true;
                    refused?.Invoke(problem);
                    if (!await Comes(slot.UntilTheWindowHasCaughtUp(), leaves)) return default;
                }
            }
        }
        finally
        {
            // One that leaves early does not let the next past those still before it.
            if (before.IsCompleted) done.TrySetResult();
            else _ = before.ContinueWith(_ => done.TrySetResult(), CancellationToken.None,
                                         TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    /// <summary>Waits for <paramref name="signal"/>; false when <paramref name="leaves"/> came first.</summary>
    private static async Task<bool> Comes(Task signal, CancellationToken leaves)
    {
        try
        {
            await signal.WaitAsync(leaves);
            return true;
        }
        catch (OperationCanceledException) when (leaves.IsCancellationRequested)
        {
            return false;
        }
    }
}
