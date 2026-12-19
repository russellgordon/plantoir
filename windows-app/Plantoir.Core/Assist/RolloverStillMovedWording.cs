namespace Plantoir.Core.Assist;

/// <summary>
/// What a rollover says when its step was refused after an older website
/// record was brought in and the bring-in could not wholly be put back
/// (#949 S7b3b; the mac's <c>AssistToolRunner.RolloverStoppedAfterARecordMoved</c>):
/// <c>shared-rules.json</c> → <c>undo.wording</c>, letter for letter.
/// </summary>
internal static class RolloverStillMovedWording
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>undo.wording.rolloverNothingElseWasChanged</c>.</summary>
    internal const string NothingElseWasChangedTemplate = "Nothing else was changed: {said}";

    /// <summary><c>undo.wording.rolloverRecordStillMoved</c>.</summary>
    internal const string RecordStillMovedTemplate = "The website record “{legacy}” is now at “{place}”, where a deploy reads it; it names the same website.";

    /// <summary><c>undo.wording.rolloverLeftoverStillMoved</c>.</summary>
    internal const string LeftoverStillMovedTemplate = "The old website record “{legacy}” is now at “{place}”, where no deploy reads it.";

    /// <summary><c>undo.wording.rolloverUnreadableStillMoved</c>.</summary>
    internal const string UnreadableStillMovedTemplate = "The website record “{current}”, which no deploy could read, is now at “{aside}”, where no deploy reads it either.";

    // ---- Functions -------------------------------------------------------------------

    internal static string NothingElseWasChanged(string said) => NothingElseWasChangedTemplate.Replace("{said}", said);

    internal static string RecordStillMoved(string legacy, string place) =>
        RecordStillMovedTemplate.Replace("{legacy}", legacy).Replace("{place}", place);

    internal static string LeftoverStillMoved(string legacy, string place) =>
        LeftoverStillMovedTemplate.Replace("{legacy}", legacy).Replace("{place}", place);

    internal static string UnreadableStillMoved(string current, string aside) =>
        UnreadableStillMovedTemplate.Replace("{current}", current).Replace("{aside}", aside);
}
