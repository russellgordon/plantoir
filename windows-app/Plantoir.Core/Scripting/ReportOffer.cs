using System;
using System.Globalization;

namespace Plantoir.Core.Scripting;

/// <summary>
/// #1084 (Round 31), the Windows copy of the mac's <c>ProblemReportCommands</c>
/// words: the two dialogs of a problem report, one code for Help ▸ Report a
/// Problem… and for the offer at launch after a crash or End task. Every
/// sentence is the contract's <c>problemReport.wording</c>; the one Mac word in
/// <c>usualParagraphs</c> ("what kind of Mac this is") is the shipped Windows
/// Help dialog's own "what kind of Windows this is".
/// </summary>
public static class ReportOffer
{
    public const string HelpTitle = "Send a report about a problem";
    public const string QuitUnexpectedlyTitle = "Plantoir quit unexpectedly.";
    public const string ForcedToQuitTitle = "Plantoir was forced to quit.";
    public const string UsualParagraphs =
        "This gathers what Plantoir did on the last few things you asked it to do, so somebody can see what went wrong.\n\n" +
        "It includes the messages Plantoir showed you while it worked, your course codes and section numbers, the names of your pages, " +
        "and what kind of Windows this is. It leaves out what you have written on your pages, " + ProblemReportBuilder.SignInDetailsLeftOut + ", and your name.\n\n" +
        "Save the report first. Plantoir will then help you send it.";
    public const string SaveReportButton = "Save Report…";
    public const string CancelButton = "Cancel";
    public const string NotNowButton = "Not Now";
    public const string SavedTitle = "Your report is saved.";
    /// <summary>Nothing to put in a report (ruling 220.16; <c>problemMessages</c>, <c>nothingToReportYet</c>).</summary>
    public const string NothingToReportYetTitle = "Nothing to report yet";
    /// <summary>The save itself failed (<c>problemMessages</c>, <c>reportCouldNotBeSaved</c>).</summary>
    public const string CouldNotBeSavedTitle = "The report could not be saved.";
    public const string DoneButton = "Done";
    public const string ShowInFileExplorerButton = "Show in File Explorer";

    /// <summary>The answers the trail records, as the contract's <c>report offered after it ended by itself</c> row names them.</summary>
    public const string NotNow = "Not Now";
    public const string SavePanelClosed = "the save panel closed";
    public const string NothingToReport = "nothing to report";
    public const string CouldNotBeSaved = "could not be saved";
    public static string Saved(string fileName) => "saved " + fileName;

    /// <summary>The first dialog's title: Help's own when <paramref name="ending"/> is null.</summary>
    public static string Title(EndedByItself.Ending? ending) => ending switch
    {
        null => HelpTitle,
        EndedByItself.Ending.QuitUnexpectedly => QuitUnexpectedlyTitle,
        _ => ForcedToQuitTitle,
    };

    /// <summary>
    /// "This happened on December 16 at 9:40 PM. A report about it can help get
    /// the problem fixed." Spelled en-US whatever Windows' language, as every
    /// other English sentence with a date is (the 1084 review's L3).
    /// </summary>
    public static string HappenedParagraph(DateTime endedAt) =>
        "This happened on " + endedAt.ToString("MMMM d", EnglishDates) + " at " + endedAt.ToString("t", EnglishDates)
        + ". A report about it can help get the problem fixed.";

    private static readonly CultureInfo EnglishDates = CultureInfo.GetCultureInfo("en-US");

    /// <summary>The second dialog's text, with the file name the teacher saved.</summary>
    public static string SavedText(string fileName) =>
        "Click the address below to start an email to support. Then attach the report, “" + fileName + "”, and send the email.";

    /// <summary>The offer's line.</summary>
    public static string OfferedLine(EndedByItself.EndedRun run) =>
        "offered a report about the run of pid " + run.ProcessId + " that ended by itself";

    /// <summary>The answer's line.</summary>
    public static string AnsweredLine(string answer) => "the offered report: " + answer;

    public static void NoteOffered(EndedByItself.EndedRun run) =>
        ActivityTrail.Note(ActivityTrail.Event.ReportOfferedAfterItEndedByItself, OfferedLine(run));

    public static void NoteAnswered(string answer) =>
        ActivityTrail.Note(ActivityTrail.Event.ReportOfferedAfterItEndedByItself, AnsweredLine(answer));
}
