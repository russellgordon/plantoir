namespace Plantoir.Core.Undo;

/// <summary>
/// A daily action's step the door refused because the Undo list is held by
/// another change (#899 Win-36): told apart by type, never by text. Its
/// message is the door's clause, kept for the trail and logs only; a dialog
/// says the action's <see cref="RefusedForAnotherChange"/> sentence.
/// </summary>
internal sealed class UndoStepAnotherChangeException(bool listIsBusy)
    : UndoStepRefusedException(new UndoRefusal(UndoRefusalKind.FileIsInUse), "another change to this folder is under way")
{
    /// <summary>True when the list's lock was held (no course can be named); false for a step of the same course left part way.</summary>
    internal bool ListIsBusy { get; } = listIsBusy;
}
