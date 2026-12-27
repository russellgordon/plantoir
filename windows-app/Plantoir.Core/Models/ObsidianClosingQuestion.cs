using Plantoir.Core.Scripting;

namespace Plantoir.Core.Models;

/// <summary>
/// "Close Obsidian to open {course}?" (#1003, the mac's #995, finding D21 of
/// #975): asked before Plantoir closes a running Obsidian to add a course it
/// has never seen to Obsidian's list. Obsidian keeps that list in memory and
/// writes it back whole when it quits, so a course can be added only while it
/// is closed. Until #1003 Windows simply quit it (<c>FolderActions.OpenInObsidian</c>),
/// with every course open in it, and nobody was asked. The words and the rule
/// are <c>contracts/shared-rules.json</c> → <c>obsidianNeverClosedUnasked</c>.
/// </summary>
/// <remarks><paramref name="Page"/> is the file to open when one is named (a section's previewed page, How I Teach); null opens <paramref name="Folder"/>.</remarks>
public sealed record ObsidianClosingRequest(Course Course, string Folder, string? Page = null);

/// <summary>The question's words (<c>obsidianNeverClosedUnasked.wording</c>).</summary>
public static class ObsidianClosingWording
{
    public const string Title = "Close Obsidian to open {course}?";
    public const string Message = "Obsidian has not opened {course} before. It can add a course to its list only while it is closed, so Plantoir closes Obsidian, adds {course}, and opens it again.";
    public const string ClosesLabel = "Closes";
    public const string ClosesValue = "Obsidian, with every course open in it";
    public const string OpensAgainLabel = "Opens again";
    public const string OpensAgainValue = "{course}, and everything else Obsidian had open";
    public const string KeptLabel = "Kept";
    public const string KeptValue = "Everything you have written";

    /// <summary>The question's two buttons: the go-ahead says Obsidian closes (ruling Q13), and Cancel backs out.</summary>
    public const string CloseAndOpen = "Close Obsidian and Open";
    public const string Cancel = "Cancel";

    /// <summary>The add-ons offer's yes, in place of Add Them, whenever that yes closes Obsidian.</summary>
    public const string OfferAddClosingObsidian = "Close Obsidian and Add Them";

    public static string Filling(string sentence, string course) => sentence.Replace("{course}", course);

    public static string TitleText(string course) => Filling(Title, course);

    /// <summary>The sentence, a blank line, then the three facts a line each (#834's shape, as the add-ons offer gives them).</summary>
    public static string MessageText(string course) => string.Join("\n",
        Filling(Message, course),
        "",
        ClosesLabel + ": " + Filling(ClosesValue, course),
        OpensAgainLabel + ": " + Filling(OpensAgainValue, course),
        KeptLabel + ": " + Filling(KeptValue, course));

}

/// <summary>What each answer leaves on the trail (<c>obsidianNeverClosedUnasked.trail</c>), under "asked to close Obsidian to open a course".</summary>
public static class ObsidianClosingTrail
{
    public enum Outcome { Opened, Cancelled, NotNeeded, DidNotClose, OpenedAgainAfterCancel, NotAdded }

    public static string Line(Outcome outcome, string course) => outcome switch
    {
        Outcome.Opened => course + " · closed Obsidian to add the course to its list, and opened it",
        Outcome.Cancelled => course + " · chose Cancel: Obsidian was not closed and the course did not open",
        Outcome.NotNeeded => course + " · opened in Obsidian without closing it: by the answer, Obsidian had quit or knew the course",
        Outcome.DidNotClose => course + " · Obsidian did not close, so the course was not added to its list and did not open",
        Outcome.OpenedAgainAfterCancel => course + " · Obsidian closed after Cancel, so Plantoir opened it again",
        Outcome.NotAdded => course + " · Obsidian closed, but the course could not be added to its list, so it did not open",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    public static void Note(Outcome outcome, string course) =>
        ActivityTrail.Note(ActivityTrail.Event.ObsidianClosingAsked, Line(outcome, course));
}

/// <summary>When handing Obsidian a file means closing it first (<c>obsidianNeverClosedUnasked.closeCases</c>).</summary>
public static class ObsidianClosingRule
{
    /// <summary>
    /// Whether handing Obsidian this file means asking first: Obsidian is
    /// running and no vault in its list is the file's folder or holds it.
    /// Closed, Obsidian reads its list fresh when the link starts it, so
    /// nothing is asked. A list that cannot be read holds nothing, so it asks:
    /// the safe direction, since the other way closes Obsidian unasked.
    /// Matched as Windows matches paths (<see cref="ObsidianFigureAddOnsOffer.VaultThatOpens"/>:
    /// either separator, any case, a whole folder name).
    /// </summary>
    public static bool MustAsk(string targetPath, bool obsidianRunning, string? registryText)
    {
        if (!obsidianRunning) return false;
        return ObsidianFigureAddOnsOffer.VaultThatOpens(targetPath, registryText) is null;
    }
}

/// <summary>What came of handing Obsidian something to open (the mac's <c>ObsidianHandOver</c>).</summary>
public enum ObsidianHandOver
{
    /// <summary>The link was handed over.</summary>
    HandedOver,

    /// <summary>Nothing was: Obsidian is running and has never seen the course, so it would have to close first (#1003). The route asks.</summary>
    MustCloseFirst,

    /// <summary>Nothing was: Obsidian is not running and the course could not be added to its list, so a link would only show Obsidian's own error (#1008). The route tries again, then tells the teacher.</summary>
    NotAdded,
}

/// <summary>How "Waiting for Obsidian to close" ended (#1008).</summary>
public enum ObsidianWaitingAnswer
{
    /// <summary>Cancel, or Escape.</summary>
    Cancelled,

    /// <summary>The wait ended first, and the dialog with it.</summary>
    WentByItself,

    /// <summary>It never came up: another dialog was up, or there is no window to show it in.</summary>
    NotShown,
}

/// <summary>
/// The words of "Waiting for Obsidian to close" and of "Could not open
/// {course} in Obsidian" (#1008, <c>obsidianNeverClosedUnasked.waiting</c> and
/// <c>.couldNotOpen</c>), and the numbers of <c>.afterClosing</c>.
/// </summary>
public static class ObsidianWaitingWording
{
    public const string WaitingTitle = "Waiting for Obsidian to close";
    public const string WaitingMessage = "{course} will open as soon as it does.";
    public const string CouldNotOpenTitle = "Could not open {course} in Obsidian";
    public const string CouldNotOpenMessage = "{course} could not be added to Obsidian’s list.";
    public const string LikelyCauseLabel = "Likely cause";
    public const string LikelyCauseValue = "Another program, such as antivirus software, was using the list; or the disk is full";
    public const string Cancel = "Cancel";
    public const string TryAgain = "Try Again";

    /// <summary>How long Obsidian has to close before the waiting dialog comes up: one that came and went at once would be a flash (ruling 144).</summary>
    public const double SecondsBeforeTheSheet = 5;

    /// <summary>How long after Cancel an Obsidian that closes still opens again (ruling 157).</summary>
    public const double SecondsReopenedAfterCancel = 60;

    /// <summary>How many times adding the course is tried before the alert, and how far apart.</summary>
    public const int Tries = 5;
    public const double SecondsBetweenTries = 0.5;

    /// <summary>The sentence, then the likely cause as a labelled fact on a line of its own, as the closing question gives its facts.</summary>
    public static string CouldNotOpenText(string course) =>
        ObsidianClosingWording.Filling(CouldNotOpenMessage, course) + "\n\n" + LikelyCauseLabel + ": " + LikelyCauseValue;
}

/// <summary>
/// One wait for Obsidian to close, from Close Obsidian and Open until it has
/// gone, or until a minute after Cancel (#1008, the mac's <c>ObsidianWait</c>).
/// A window has one at a time, and only a wait still <see cref="State.Waiting"/>
/// may show the waiting dialog, so nothing that ends it (Cancel, a later
/// press, Obsidian closing) can be followed by its dialog.
/// </summary>
public sealed class ObsidianWait
{
    public enum State
    {
        /// <summary>Waiting, to open the course.</summary>
        Waiting,

        /// <summary>Cancel was pressed on the waiting dialog, less than a minute ago.</summary>
        Cancelled,

        /// <summary>Nothing more comes of this wait: Obsidian has closed, the window has begun another, or the minute has passed.</summary>
        Over,
    }

    private readonly CancellationTokenSource _over = new();
    private readonly TaskCompletionSource _noLongerWaiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The wait cancelled while Obsidian was still open, if any: should
    /// Obsidian close within the minute, what it had open opens again. One for
    /// the whole app, since there is one Obsidian; the next close anyone
    /// agrees to takes its place.
    /// </summary>
    private static ObsidianWait? _cancelledOne;

    public ObsidianWait(IReadOnlyList<string> vaultsToOpenAgain) => VaultsToOpenAgain = vaultsToOpenAgain;

    /// <summary>Everything Obsidian had open when it was asked to quit.</summary>
    public IReadOnlyList<string> VaultsToOpenAgain { get; }

    public State Now { get; private set; } = State.Waiting;

    /// <summary>Cancelled when the wait is over: the listening, its dialog and its clocks all stop on it.</summary>
    public CancellationToken Over => _over.Token;

    /// <summary>Completes at Cancel, and when the wait is over.</summary>
    public Task NoLongerWaiting => _noLongerWaiting.Task;

    /// <summary>Whether this cancelled wait still opens Obsidian again.</summary>
    public bool OpensAgain => Now == State.Cancelled && ReferenceEquals(_cancelledOne, this);

    /// <summary>Cancel on the waiting dialog. Obsidian has been asked to quit and still may.</summary>
    public void Cancel()
    {
        Now = State.Cancelled;
        _cancelledOne = this;
        _noLongerWaiting.TrySetResult();
    }

    /// <summary>Nothing more comes of this wait.</summary>
    public void End()
    {
        Now = State.Over;
        if (ReferenceEquals(_cancelledOne, this)) _cancelledOne = null;
        _noLongerWaiting.TrySetResult();
        _over.Cancel();
    }

    /// <summary>Another close has been agreed to, and opens again what is open for itself: the cancelled wait has nothing left to do.</summary>
    public static void ForgetTheCancelledOne() => _cancelledOne = null;
}

/// <summary>Waiting for programs to end, on Windows' own signal that each has, never by looking again on a timer (#1008).</summary>
public static class ProgramsGone
{
    /// <summary>
    /// Returns once <paramref name="look"/> finds none, however long that
    /// takes. Every one found is waited on by its own handle, all of them taken
    /// at once, before any is awaited: until its handle is held a program is
    /// only a number, which Windows gives to another program once it has
    /// ended. A handle stays signalled, so no end is missed. Then it looks
    /// again, for one started meanwhile. One that
    /// Windows does not let Plantoir wait on (run as an administrator) is
    /// waited for until <paramref name="stop"/>, never asked about in a loop.
    /// </summary>
    public static async Task WaitAsync(Func<IReadOnlyList<System.Diagnostics.Process>> look, CancellationToken stop)
    {
        while (true)
        {
            stop.ThrowIfCancellationRequested();
            var found = look();
            if (found.Count == 0) return;
            try
            {
                var ends = new List<Task>();
                foreach (var program in found) ends.Add(EndOfAsync(program, stop));
                await Task.WhenAll(ends);
            }
            finally
            {
                foreach (var program in found) program.Dispose();
            }
        }
    }

    /// <summary>Its handle is taken before this returns.</summary>
    private static async Task EndOfAsync(System.Diagnostics.Process program, CancellationToken stop)
    {
        try { await program.WaitForExitAsync(stop); }
        catch (System.ComponentModel.Win32Exception) { await Task.Delay(Timeout.Infinite, stop); }   // timed: no time at all: it ends only when it is told to stop
    }
}
