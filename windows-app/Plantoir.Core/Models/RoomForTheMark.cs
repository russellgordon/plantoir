namespace Plantoir.Core.Models;

/// <summary>
/// The room a marked box keeps between its text and its trailing end (#1154):
/// its own, and the mark's as well while it is marked. The box's own is taken
/// ONCE, when its inner parts are found: before that a box made in code does
/// not have its standard spacing yet, and afterwards what it has may be the
/// marked one. Used on the window's thread alone.
/// </summary>
public sealed class RoomForTheMark
{
    // ---- Stored properties -------------------------------------------------------------

    private readonly double _mark;
    private double? _own;

    // ---- Initializer -------------------------------------------------------------------

    /// <param name="mark">What the mark takes, with the gap beside it.</param>
    public RoomForTheMark(double mark) => _mark = mark;

    // ---- Functions ---------------------------------------------------------------------

    /// <summary>The box's inner parts exist, and it has this much room at its end; asked again, the first answer stands.</summary>
    public void PartsWereFound(double room) => _own ??= room;

    /// <summary>The room the box should have now; null, before its parts are found, is "leave it alone".</summary>
    public double? Wanted(bool isMarked) => _own is { } own ? own + (isMarked ? _mark : 0) : null;
}
