using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// #949 E5: what the assistant window says after its "undo that" or "redo
/// that" ran Edit ▸ Undo or Redo on its working folder: the done line with the
/// menu's item title; the nothing line when the item was greyed, or judged
/// again its step was gone; Round 37 number 3's line after Cancel at the
/// Obsidian question; the menu's own ruled words when a reason has them (E3);
/// and nothing otherwise (a file in use, or one that cannot be told now, gets
/// its words in E3d).
/// </summary>
public static class AssistEditUndoReply
{
    public static string? For(EditMenuChoice choice, bool backward)
    {
        if (choice.MovedTheStep && choice.Title is { } title)
            return backward ? AssistWording.EditUndoDone(title) : AssistWording.EditRedoDone(title);
        if (choice.WasGreyed || choice.StepIsGoneNow)
            return backward ? AssistWording.NothingToUndoInThisWorkingFolder : AssistWording.NothingToRedoInThisWorkingFolder;
        if (choice.ChoseCancel && choice.Title is { } cancelledTitle)
            return backward ? AssistWording.EditUndoCancelled(cancelledTitle) : AssistWording.EditRedoCancelled(cancelledTitle);
        // E3d: the whole sentence, title then message, never the message alone.
        if (choice.Said is { } said) return said.Title + " " + said.Message;
        return null;
    }

    /// <summary>The window's reply, and whether the step moved (E5's review, MEDIUM 2: "put it back" is a Redo only then).</summary>
    public static AssistEditUndoAnswer Answer(EditMenuChoice choice, bool backward) =>
        new(For(choice, backward) ?? "", choice.MovedTheStep);
}

/// <summary>#949 E5's review (MEDIUM 2): what the window says after "undo that" or "redo that", and whether a step moved.</summary>
public sealed record AssistEditUndoAnswer(string Reply, bool MovedTheStep);
