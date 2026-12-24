namespace Plantoir.Core.Models;

/// <summary>
/// Asks for a redraw from any thread, however often, with one waiting at a
/// time (#1152): what is drawn is read as it is drawn, so a second one queued
/// behind the first would only draw the same thing again.
/// </summary>
/// <param name="enqueue">Queues the work on the window's own thread; false when it no longer takes any.</param>
/// <param name="draw">The redraw, on that thread.</param>
public sealed class RedrawOnce(Func<Action, bool> enqueue, Action draw)
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>1 while a redraw is queued and has not begun.</summary>
    private int _queued;

    // ---- Functions -------------------------------------------------------------------

    public void Ask()
    {
        if (Interlocked.Exchange(ref _queued, 1) == 1) return;
        if (!enqueue(Draw)) Interlocked.Exchange(ref _queued, 0);
    }

    private void Draw()
    {
        // Before the drawing, so a change that comes during it is drawn too.
        Interlocked.Exchange(ref _queued, 0);
        draw();
    }
}
