using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// #949 E5: what the assistant window says after its "undo that" or "redo
/// that" ran Edit ▸ Undo or Redo on its working folder: the done line with the
/// menu's item title, the nothing line when the item was greyed, the menu's
/// own ruled words when a reason has them (E3), and nothing otherwise.
/// </summary>
public static class AssistEditUndoReply
{
    public static string? For(EditMenuChoice choice, bool backward)
    {
        if (choice.MovedTheStep && choice.Title is { } title)
            return backward ? AssistWording.EditUndoDone(title) : AssistWording.EditRedoDone(title);
        if (choice.WasGreyed)
            return backward ? AssistWording.NothingToUndoInThisWorkingFolder : AssistWording.NothingToRedoInThisWorkingFolder;
        return choice.Said?.Message;
    }
}
