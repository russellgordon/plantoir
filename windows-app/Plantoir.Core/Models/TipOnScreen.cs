namespace Plantoir.Core.Models;

/// <summary>
/// What one window has drawn of the tip that is showing (#851): never two at
/// once (237.1), and never waiting for one that will not say it has left. The
/// window's own thread only.
/// </summary>
/// <param name="draw">Draws a tip where the window keeps its place.</param>
/// <param name="takeAway">Takes a drawing off the screen. Answers whether it was on it, and so says when it has left (<see cref="HasLeft"/>).</param>
public sealed class TipOnScreen<TDrawing>(Func<Tip, TDrawing> draw, Func<TDrawing, bool> takeAway) where TDrawing : class
{
    // ---- Stored properties -----------------------------------------------------------

    /// <summary>The tip drawn, the control it is at and what draws it; null while none is.</summary>
    private (Tip Tip, object At, TDrawing Drawing)? _drawn;

    /// <summary>Taken away and still leaving the screen; the next waits for them.</summary>
    private readonly HashSet<TDrawing> _leaving = new(ReferenceEqualityComparer.Instance);

    // ---- Functions -------------------------------------------------------------------

    /// <summary>
    /// The screen as <paramref name="tip"/> has it, at the control
    /// <paramref name="at"/>; null for none. Drawn already there, it is left
    /// alone, even if it is closing now. While the one before it is leaving,
    /// nothing is drawn: ask again once <see cref="HasLeft"/> answers true.
    /// </summary>
    public void Show(Tip? tip, object? at)
    {
        if (_drawn is { } now && (now.Tip != tip || !ReferenceEquals(now.At, at)))
        {
            _drawn = null;
            if (takeAway(now.Drawing)) _leaving.Add(now.Drawing);
        }
        if (tip is null || at is null || _drawn is not null || _leaving.Count > 0) return;
        _drawn = (tip, at, draw(tip));
    }

    public bool IsDrawn(TDrawing drawing) => _drawn is { } now && ReferenceEquals(now.Drawing, drawing);

    /// <summary>A drawing left the screen. Answers whether it was waited for.</summary>
    public bool HasLeft(TDrawing drawing) => _leaving.Remove(drawing);

    /// <summary>A drawing closed. Answers whether that was not <see cref="Show"/>'s doing: the teacher closed it, or the control it points at went.</summary>
    public bool WentByItself(TDrawing drawing)
    {
        if (!IsDrawn(drawing)) return false;
        _drawn = null;
        return true;
    }
}
