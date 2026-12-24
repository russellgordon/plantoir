namespace Plantoir.Core.Assist;

/// <summary>
/// A rollover whose step was refused after an older website record was
/// brought in, and whose bring-in could not wholly be put back (#949 S7b3b;
/// the mac's <c>AssistToolRunner.RolloverStoppedAfterARecordMoved</c>). The
/// reply says the section was not rolled over and what stopped it
/// (<c>shared-rules.json</c> → <c>undo.wording.rolloverDidNotHappen</c>). Where each record is
/// now goes to the activity record alone, never to the teacher (ruling
/// 211.26I): <c>rollOverSheet.activityRecord.aRecordStillMoved</c>.
/// </summary>
internal static class RolloverStillMovedWording
{
    // ---- Stored properties ---------------------------------------------------------

    /// <summary><c>undo.wording.rolloverDidNotHappen</c> (ruling 217.6).</summary>
    internal const string DidNotHappenTemplate = "{course} Section {section} was not rolled over, and your pages are as they were. {said}";

    /// <summary>The activity record's line (<c>aRecordStillMoved.line</c>).</summary>
    internal const string LineTemplate = "Roll Over met an error " + RollOverLastStep.TrailWords.PuttingTheRecordBack + ". {moved}";

    /// <summary><c>aRecordStillMoved.record</c>.</summary>
    internal const string RecordStillMovedTemplate = "The website record “{legacy}” is now at “{place}”, where a deploy reads it; it names the same website.";

    /// <summary><c>aRecordStillMoved.leftover</c>.</summary>
    internal const string LeftoverStillMovedTemplate = "The old website record “{legacy}” is now at “{place}”, where no deploy reads it.";

    /// <summary><c>aRecordStillMoved.unreadable</c>.</summary>
    internal const string UnreadableStillMovedTemplate = "The website record “{current}”, which no deploy could read, is now at “{aside}”, where no deploy reads it either.";

    // ---- Functions -------------------------------------------------------------------

    internal static string DidNotHappen(string course, int section, string said) =>
        DidNotHappenTemplate.Replace("{course}", course).Replace("{section}", section.ToString()).Replace("{said}", said);

    internal static string Line(IEnumerable<string> moved) => LineTemplate.Replace("{moved}", string.Join(" ", moved));

    internal static string RecordStillMoved(string legacy, string place) =>
        RecordStillMovedTemplate.Replace("{legacy}", legacy).Replace("{place}", place);

    internal static string LeftoverStillMoved(string legacy, string place) =>
        LeftoverStillMovedTemplate.Replace("{legacy}", legacy).Replace("{place}", place);

    internal static string UnreadableStillMoved(string current, string aside) =>
        UnreadableStillMovedTemplate.Replace("{current}", current).Replace("{aside}", aside);
}
