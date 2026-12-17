namespace Plantoir.Core.Undo;

/// <summary>
/// Undo's fixed rules for the whole app (#899 W4; the mac's
/// <c>UndoSwitch</c>). There is one mode, and it is live (#949 W0, Round 25
/// number 2): every step is recorded, and an action whose step cannot be
/// recorded is refused before anything changes.
/// </summary>
internal static class UndoSwitch
{
    /// <summary>
    /// Whether an Undo refused because content it needs is missing clears the
    /// list after saying so once, as a page changed by hand does (ruling 22;
    /// built before it as held question M9's recommended answer). Content
    /// that is missing never comes back, so otherwise the newest step would be
    /// offered and refused on every try until it aged out. A Redo refused this
    /// way drops only its redo branch either way (ruling 20).
    /// </summary>
    internal static readonly bool UndoRefusedForMissingContentClearsTheList = true;
}
