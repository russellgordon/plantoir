using System.ComponentModel;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>The course and school year a share of unit plans is for, and where it runs.</summary>
public sealed record PlanShareWork(string WorkingFolder, string CourseCode, string CourseFolder, int Year, string CloudflareAccountID = "")
{
    public PlanShareWork(string workingFolder, Course course, int year, string cloudflareAccountID)
        : this(workingFolder, course.Code, course.DirectoryPath, year, cloudflareAccountID)
    {
    }
}

/// <summary>What stopping a run has come to (the mac's <c>PlanShareRunner.Stopping</c>, #992).</summary>
public enum PlanShareStopping
{
    /// <summary>It is not being stopped.</summary>
    No,
    /// <summary>Cancel was pressed, or the app is quitting: the launcher and all it started are ending.</summary>
    EndingTheRun,
    /// <summary>Everything is being put back as it was.</summary>
    PuttingBack,
    /// <summary>It could not be put back yet.</summary>
    NotPutBack,
}

/// <summary>How a run ended, once nothing more follows it.</summary>
public enum PlanShareEnding
{
    /// <summary>It did what it was started to do, also when a Cancel came too late to meet it.</summary>
    Finished,
    /// <summary>Cancelled before anything was changed: nothing ran after it.</summary>
    NothingChanged,
    /// <summary>Everything is as it was before.</summary>
    PutBack,
    /// <summary>The putting back met a share or a Stop Sharing past its point of no return, and finished it.</summary>
    FinishedInstead,
    /// <summary>The share is still to be put back: a later try does it.</summary>
    NotPutBack,
    /// <summary>Past its point of no return and not finished: a later try, or the next opening, finishes it.</summary>
    LeftToFinish,
    /// <summary>It failed, and nothing of it is left to put back.</summary>
    Failed,
    /// <summary>The launcher never started.</summary>
    CouldNotStart,
}

/// <summary>
/// Runs one share, Stop Sharing or Change Password of a course's unit plans:
/// <c>deploy.ps1 &lt;CODE&gt; --plans …</c> (#824, the mac's
/// <c>PlanShareRunner</c>). The course is held under <c>build</c> and
/// <c>publish</c> leases from the click until nothing more follows, however
/// that comes about.
/// </summary>
/// <remarks>
/// <para><b>What follows a run that did not succeed</b> (#992, #1153,
/// <c>unitPlanning.share.stopPutsBack</c>). Its whole process tree is ended
/// (<see cref="LauncherTree"/>) and only then <c>--put-back</c> starts, a
/// launcher of its own, which relies on nothing the stopped run did on its way
/// out. That is so after Cancel, at Quit Anyway, and when something else ended
/// the launcher. A share that failed by itself has put itself back, so nothing
/// runs a second time after it.</para>
///
/// <para><b>Threading.</b> Started, cancelled and settled on the window's
/// thread, whose context the runner is made with. <see cref="IsPastTakingBack"/>
/// may be asked from any thread.</para>
/// </remarks>
public sealed class PlanShareRunner : INotifyPropertyChanged
{
    // MARK: - Stored properties

    public const string LauncherName = "deploy.ps1";

    private static readonly object s_gate = new();
    private static readonly List<PlanShareRunner> s_sharesUnderWay = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The console's runner, the same for every run started here.</summary>
    public ScriptRunner Runner { get; }

    /// <summary>What the current or last run was for; null before the first.</summary>
    public PlanShareWork? Work { get; private set; }

    /// <summary>What the current or last run was.</summary>
    public PlanShareChoice Choice { get; private set; } = PlanShareChoice.ShareOpen;

    /// <summary>How the last run ended; null while one is under way.</summary>
    public PlanShareEnding? Ending { get; private set; }

    /// <summary>The last start did not begin because the course was in use: <c>unitPlanning.share.words.courseBusy</c>.</summary>
    public bool CourseWasBusy { get; private set; }

    /// <summary>The documents the launcher listed, before its question about them.</summary>
    public PlanShareLists? Lists { get; private set; }

    /// <summary>
    /// What the run ended with still open (<c>stillOpenSheet</c>); null when
    /// nothing is, and again once a look has seen it closed.
    /// </summary>
    public PlanShareNotice? StillOpen { get; private set; }

    /// <summary>What could not be put back asked for a password: what is said may be open depends on it.</summary>
    public bool WhatIsNotPutBackAskedForProtection { get; private set; }

    /// <summary>
    /// Why it could not be put back, for the dialog's words. Cloudflare is not
    /// the cause when the launcher could not start, nor when a program of the
    /// run would not end, or Windows would not say that it had (ruling 209.24I).
    /// Try Again's own programs end as they should, so that run says it itself.
    /// </summary>
    public PlanShareNotPutBackCause WhyItIsNotPutBack =>
        Runner.LaunchProblem is not null ? PlanShareNotPutBackCause.TheLauncherCouldNotStart
        : !Runner.ItsTreeHasGone || _progress.SaysItIsStillInUse ? PlanShareNotPutBackCause.StillInUse
        : PlanShareNotPutBackCause.Cloudflare;

    /// <summary>A Change Password saved a new password for plans that are shared: Share Again is offered.</summary>
    public bool OwesTheNewPasswordQuestion => Ending == PlanShareEnding.Finished && Choice == PlanShareChoice.ChangePassword && _newPasswordWaits;

    /// <summary>
    /// Nothing of the run is left to tell a teacher: whatever shows it closes by
    /// itself. Everything put back as it was is news to a teacher who asked for
    /// neither a Cancel nor a Try Again.
    /// </summary>
    public bool HasNothingToTell =>
        Ending == PlanShareEnding.NothingChanged || Ending == PlanShareEnding.PutBack && !_endedWithoutACancel || _wasDeclined && Ending == PlanShareEnding.Finished || _isTold;

    /// <summary>
    /// What a run that failed did not do (<c>oneSheet.failed.says</c>); null
    /// for a share that did reach the website, whose failure is only in what
    /// came after (<c>refusals.notProtectedYet</c>, or left to finish).
    /// </summary>
    public string? WhatDidNotHappen =>
        IsAShare && IsPastTakingBack ? null : PlanSharing.WhatDidNotHappen(Choice, _wasAlreadyShared);

    /// <summary>
    /// Why the run did not do its work, under <see cref="WhatDidNotHappen"/>;
    /// null when Plantoir does not know, and <see cref="PlanSharingWording.NoKnownCause"/>
    /// is said instead. A share never proved says that its address could not be
    /// checked (<c>words.addressNotChecked</c>); one that something else ended
    /// is as it was before (<c>words.putBackAfterStopping</c>, the bar's sentence too).
    /// </summary>
    public string? WhyItFailed
    {
        get
        {
            if (Runner.LaunchProblem is { } problem) return problem;
            if (_whyItWasRefused is { } refused) return refused;
            string output = Runner.Transcript.RecentText(8000);
            // Before the network: a share that got this far did reach Cloudflare.
            if (output.Contains(PlanSharingWording.NotProtectedYet, StringComparison.Ordinal)) return PlanSharingWording.NotProtectedYet;
            // The plans were sent, so a request that failed on the way is not why (ruling 274.4).
            if (output.Contains(PlanSharingWording.AddressNotCheckedReason, StringComparison.Ordinal)) return PlanSharingWording.AddressNotChecked;
            if (PlanShareReport.SaysCloudflareWasOutOfReach(output)) return PlanSharingWording.CouldNotReachCloudflare;
            if (Ending == PlanShareEnding.PutBack && IsAShare) return PlanSharingWording.PutBackAfterStopping;
            return Runner.FailureExplanation
                ?? (output.Contains(PlanSharingWording.StopFailed, StringComparison.Ordinal) ? PlanSharingWording.StopFailed : null);
        }
    }

    /// <summary>
    /// Whether the details are open from the start under a run that failed: only
    /// when they list what in the plans needs fixing first (ruling 269.5).
    /// </summary>
    public bool TheDetailsSayMore => _theOutputListsWhatToFix;

    /// <summary>Whether this school year's plans were shared when the run was started; not so of a share or a Stop Sharing left unfinished.</summary>
    private bool _wasAlreadyShared;

    /// <summary>The last refusal the run said, in the contract's words; null when it said none that explains a failure.</summary>
    private string? _whyItWasRefused;
    private bool _theOutputListsWhatToFix;

    /// <summary>The files chosen in the tables could not be written down, so the share was told no: a failure, not the teacher's answer.</summary>
    private bool _choicesWereNotKept;

    private bool _saysAnAddressMayBeOpen;
    private bool _newPasswordWaits;
    private bool _wasDeclined;
    private bool _isTold;

    private PlanShareStopping _stopping = PlanShareStopping.No;

    // Read from any thread (IsPastTakingBack), and replaced whole for each run.
    private volatile PlanShareProgress _progress = new(PlanShareChoice.ShareOpen, () => null);

    /// <summary>The course's leases and its place on the app's own record, while a run is under way.</summary>
    private readonly List<IDisposable> _held = new();

    /// <summary>The year's record as it was when the run started: one still like it is an earlier share's.</summary>
    private string? _recordAtTheStart;

    private bool _wasCancelled;
    private bool _saidItFinished;
    private bool _isPuttingBack;
    private bool _putsBackACancel;

    /// <summary>What is put back was ended part way by something else, not by the teacher.</summary>
    private bool _endedWithoutACancel;

    /// <summary>What was pressed, while it waits for the last name; null when nothing does.</summary>
    private (PlanShareWork Work, PlanShareChoice Choice, bool IncludesAnswerKeys)? _pressed;

    /// <summary>The last name given for a share, for Try Again; <c>share_plan.py</c> is what saves it.</summary>
    private string? _lastNameGiven;

    private bool _isForAQuit;
    private bool _beginsAgainForTheQuit;
    private Task _settled = Task.CompletedTask;

    // MARK: - Computed properties

    public PlanShareStopping Stopping
    {
        get => _stopping;
        private set
        {
            if (_stopping == value) return;
            _stopping = value;
            Notify(nameof(Stopping));
            Notify(nameof(CancelIsGrey));
        }
    }

    /// <summary>From the click until nothing more follows, a putting back included.</summary>
    public bool IsUnderWay => _held.Count > 0;

    /// <summary>The last name is owed before anything starts (<c>lastNameStep</c>): nothing runs, and the course is not held.</summary>
    public bool AsksForTheLastName => _pressed is not null;

    /// <summary>The launcher asks for the password by itself, its username taken already.</summary>
    public bool AsksForThePasswordAlone => Runner.IsAwaitingInput
        && ReferenceEquals(CredentialRequests.MatchPrompt(Runner.PendingQuestion), CredentialRequests.UnitPlanPassword);

    /// <summary>How far the run has got (<c>stopPutsBack.steps</c>).</summary>
    public IReadOnlyList<PlanShareStep> Steps => _progress.Steps;

    /// <summary>
    /// Whether it can no longer be taken back, by the printed step or by the
    /// record on disk, which says so first. A quit leaves it to the next opening.
    /// </summary>
    public bool IsPastTakingBack => _progress.IsPastTakingBack;

    /// <summary>Whether Cancel is grey.</summary>
    public bool CancelIsGrey => Stopping is PlanShareStopping.EndingTheRun or PlanShareStopping.PuttingBack || _progress.CancelIsGrey;

    /// <summary>What is being done, under the dialog's title (<c>stopPutsBack.steps</c>).</summary>
    public IReadOnlyList<string> StatusLines => PlanSharing.StatusLines(
        Steps, isPuttingBack: !IsPastTakingBack
            && (Stopping is PlanShareStopping.EndingTheRun or PlanShareStopping.PuttingBack || _progress.ThisRunPutsBack),
        checksFirst: IsAShare && !_isPuttingBack);

    /// <summary>
    /// Whether Plantoir started what runs by itself: a later try, which nobody
    /// asked for (<see cref="PlanShareLaterTries"/>). A quit neither asks about
    /// it nor waits for it: the next opening finishes it (ruling 209.11).
    /// </summary>
    public bool IsALaterTry { get; private set; }

    /// <summary>The question Cancel asks first now; null for a Stop Sharing or a Change Password, which it puts back at once (ruling 209.13).</summary>
    public StopQuestion? QuestionBeforeStopping => StopQuestionWording.ForPlanWork(Choice);

    /// <summary>Whether a later try has this course now, so that Try Again could not start.</summary>
    public bool ALaterTryHasTheCourse =>
        Work is { } work && string.Equals(PlanShareLaterTries.Shared.CourseFolder, work.CourseFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Done once nothing more follows the last start; never fails because a run did.</summary>
    public Task Settled => _settled;

    private bool IsAShare => PlanSharing.WorkOf(Choice) == PlanWork.Sharing;

    private PlanSharePhase? PhaseInTheRecord =>
        Work is { } work ? PlanShareBefore.Read(work.CourseFolder, work.Year)?.Phase : null;

    /// <summary>Whether the year's record is this run's own: not the one that was there when it started.</summary>
    private bool TheRecordIsThisRuns => RecordText() is { } now && now != _recordAtTheStart;

    /// <summary>
    /// Whether the run did its work. After a Cancel an exit code of 0 is not
    /// enough: Windows PowerShell gives it too when Control-C ends it (#962),
    /// so the launcher must have printed its last line as well.
    /// </summary>
    private bool TheRunFinished => Runner.LastExitCode == 0 && (!_wasCancelled || _saidItFinished);

    /// <summary>
    /// A Stop Sharing or a Change Password cancelled before the launcher had
    /// handed it over, or a share cancelled before it wrote its record, which
    /// comes before anything it could change (<c>stopPutsBack.beforeFile</c>):
    /// at the question for a token, a username or a password, say. A share that
    /// met an earlier one's record is still put back.
    /// </summary>
    private bool NothingWasChanged => _wasCancelled && (IsAShare
        ? Runner.ItsTreeHasGone && _recordAtTheStart is null && RecordText() is null && !_progress.Steps.Contains(PlanShareStep.Sending)
        : !_progress.Steps.Contains(PlanShareStep.HandedOver) && !TheRecordIsThisRuns);

    /// <summary>A quit does not wait for a share to be finished, which can take over a minute.</summary>
    private bool IsLeftForTheNextOpening => _isForAQuit && PhaseInTheRecord == PlanSharePhase.Closing;

    // MARK: - Initializer

    public PlanShareRunner(SynchronizationContext? uiContext = null)
    {
        Runner = new ScriptRunner(uiContext) { HoldsItsTree = true };
        Runner.EachLine = NoteALine;
    }

    // MARK: - Functions

    /// <summary>
    /// A button that shares was pressed: starts the run, or, when the last name
    /// is owed first, waits for <see cref="StartWithTheLastName"/>. False when
    /// it did neither.
    /// </summary>
    public bool Press(PlanShareWork work, PlanShareChoice choice, bool includeAnswerKeys)
    {
        _pressed = null;
        if (!PlanLastNameStep.IsOwed(work, choice)) return Start(work, choice, includeAnswerKeys);
        CourseWasBusy = false;
        if (IsUnderWay || Runner.IsRunning || QuitGoingAhead.Shared.HasGoneAhead) return false;
        // A share that would be refused asks nothing. Only a look: nothing is held until it starts.
        if (CourseActivity.HasPlanWork(work.WorkingFolder, work.CourseCode)
            || WorkLease.InTheWay(WorkLease.Asker.ABuild, work.WorkingFolder, work.CourseCode, claim: null) is not null)
        {
            CourseWasBusy = true;
            return false;
        }
        Work = work;
        Choice = choice;
        Ending = null;
        StillOpen = null;
        _isTold = false;
        _pressed = (work, choice, includeAnswerKeys);
        Notify(nameof(AsksForTheLastName));
        return true;
    }

    /// <summary>
    /// Try Again: the same thing with the teacher's choices kept
    /// (<c>oneSheet.failed</c>), so a last name given already is used again and
    /// not asked for.
    /// </summary>
    public bool PressAgain(PlanShareWork work, PlanShareChoice choice, bool includeAnswerKeys) =>
        _lastNameGiven is { } lastName && PlanLastNameStep.IsOwed(work, choice)
            ? Start(work, choice, includeAnswerKeys, lastName)
            : Press(work, choice, includeAnswerKeys);

    /// <summary>Starts what was pressed. The script saves the last name when it asks for it; the app never does.</summary>
    public bool StartWithTheLastName(string lastName)
    {
        if (_pressed is not { } pressed) return false;
        _pressed = null;
        _lastNameGiven = lastName;
        return Start(pressed.Work, pressed.Choice, pressed.IncludesAnswerKeys, lastName);
    }

    /// <summary>Cancel on the last name: nothing had started, and nothing does.</summary>
    public void ForgetThePress() => _pressed = null;

    /// <summary>
    /// Answers the launcher's question for the username, and holds the password
    /// for the one that follows it. When the launcher asks for the password by
    /// itself, that alone is sent.
    /// </summary>
    public void AnswerTheUsernameAndPassword(string username, string password)
    {
        if (!Runner.IsAwaitingInput) return;
        HeldAnswers answers = Runner.Answers ??= new HeldAnswers();
        if (AsksForThePasswordAlone)
        {
            answers.Take(ScriptQuestion.UnitPlanPassword);
            Runner.SendLine(password);
            return;
        }
        answers.Hold(ScriptQuestion.UnitPlanPassword, password);   // before the username goes: the next question can come at once
        Runner.SendLine(username);
    }

    /// <summary>
    /// Starts a share, a Stop Sharing or a Change Password. False when it could
    /// not: <see cref="CourseWasBusy"/>, or the launcher's own
    /// <see cref="ScriptRunner.LaunchProblem"/>.
    /// </summary>
    /// <param name="lastName">Typed when <c>share_plan.py</c> asks for it; null when it is not going to.</param>
    public bool Start(PlanShareWork work, PlanShareChoice choice, bool includeAnswerKeys, string? lastName = null)
    {
        _pressed = null;
        if (!TakeTheCourse(work, choice, isALaterTry: false)) return false;
        var answers = new HeldAnswers();
        if (lastName is not null) answers.Hold(ScriptQuestion.TeacherSurname, lastName);
        Runner.Answers = answers;
        _wasAlreadyShared = PlanSharing.Markers(work.CourseFolder)
            .Any(marker => marker.Year == work.Year && marker.Text("state") is not ("sending" or "stopping"));
        _putsBackACancel = false;
        return RunToTheEnd(() => StartTheLauncher(
            PlanSharing.Arguments(work.CourseCode, choice, includeAnswerKeys, work.Year, work.CloudflareAccountID), isAPuttingBack: false));
    }

    /// <summary>
    /// Puts a share stopped earlier back, or finishes one past its point of no
    /// return: Try Again in the interface, and each later try
    /// (<see cref="PlanShareLaterTries"/>). False when it could not start.
    /// </summary>
    /// <param name="isALaterTry">Whether nobody asked for it: see <see cref="IsALaterTry"/>.</param>
    public bool PutBack(PlanShareWork work, bool isALaterTry = false)
    {
        if (!TakeTheCourse(work, IsAShare ? Choice : PlanShareChoice.ShareAgain, isALaterTry)) return false;
        _putsBackACancel = PlanShareBefore.Read(work.CourseFolder, work.Year)?.WasCancelled ?? false;
        return RunToTheEnd(StartThePuttingBack);
    }

    /// <summary>
    /// A later try or a look has been at the course (#992 M2, #1087): what the
    /// last run left to tell is read from the files again, and once nothing is
    /// left of it whatever shows it closes, never saying what is no longer true.
    /// </summary>
    public void LookAgain()
    {
        if (IsUnderWay || Work is not { } work) return;
        if (Ending == PlanShareEnding.NotPutBack)
        {
            if (PhaseInTheRecord == PlanSharePhase.Sending) return;
        }
        else if (StillOpen is not null)
        {
            StillOpen = PlanSharing.SheetNotice(work.CourseFolder, work.Year);
            if (StillOpen is not null) return;
        }
        else
        {
            return;
        }
        _isTold = true;
        Notify(nameof(HasNothingToTell));
    }

    /// <summary>
    /// Cancel, pressed and confirmed. Nothing happens once Cancel is grey: the
    /// question may have been open while the share was proved.
    /// </summary>
    public void Cancel()
    {
        if (!Runner.IsRunning || CancelIsGrey) return;
        EndTheRun();
    }

    /// <summary>
    /// No to the question about the files, because what was chosen in the
    /// tables could not be written down: the run ends as a failure, since the
    /// teacher had asked to share.
    /// </summary>
    public void DeclineBecauseTheChoicesWereNotKept()
    {
        _choicesWereNotKept = true;
        Runner.SendLine("n");
    }

    /// <summary>
    /// Whether Quit Anyway has a share to put back before the app goes
    /// (<c>whileUnitPlansAreShared.whatEachLeaves</c>). Windows ending the
    /// session is never held up: the next opening does it.
    /// </summary>
    public static bool AQuitPutsSomethingBack(QuitConfirmation.Reason reason)
    {
        if (reason == QuitConfirmation.Reason.TheSystemIsEnding) return false;
        foreach (PlanShareRunner share in SharesAQuitMeets())
        {
            if (!share.IsPastTakingBack) return true;
        }
        return false;
    }

    /// <summary>
    /// Quit Anyway: every share under way is ended and put back, all at once,
    /// before the app goes. One that cannot be, and one Plantoir was putting
    /// back by itself, is left for the next opening.
    /// </summary>
    public static Task PutBackEveryShareForAQuit()
    {
        var puttingBack = new List<Task>();
        foreach (PlanShareRunner share in SharesAQuitMeets()) puttingBack.Add(share.PutBackForAQuit());
        return Task.WhenAll(puttingBack);
    }

    /// <summary>One share's part of a quit. What is being put back already is begun again without its wait for the address.</summary>
    private async Task PutBackForAQuit()
    {
        _isForAQuit = true;
        if (IsPastTakingBack) return;
        if (Runner.IsRunning && Stopping == PlanShareStopping.No)
        {
            EndTheRun();
        }
        else if (Runner.IsRunning && Stopping == PlanShareStopping.PuttingBack)
        {
            _beginsAgainForTheQuit = true;
            EndTheRun();
        }
        await _settled;
    }

    /// <summary>The shares under way that somebody started: a later try is none of a quit's business (ruling 209.11).</summary>
    private static List<PlanShareRunner> SharesAQuitMeets()
    {
        var met = new List<PlanShareRunner>();
        lock (s_gate)
        {
            foreach (PlanShareRunner share in s_sharesUnderWay)
            {
                if (!share.IsALaterTry) met.Add(share);
            }
        }
        return met;
    }

    /// <summary>
    /// Control-C first, so the launcher can delete the file that holds the
    /// plans' password, then the whole tree when it has not gone in two
    /// seconds. Whatever the launcher leaves behind is ended either way before
    /// the run is over (<see cref="ScriptRunner.HoldsItsTree"/>).
    /// </summary>
    private void EndTheRun()
    {
        _wasCancelled = true;
        Runner.Answers = null;   // a password not yet typed is kept no longer
        Stopping = PlanShareStopping.EndingTheRun;
        _ = Runner.CancelByUser();
    }

    // ---- The course ------------------------------------------------------

    /// <summary>Holds the course for this run's work; false, holding nothing, when something else has it.</summary>
    private bool TakeTheCourse(PlanShareWork work, PlanShareChoice choice, bool isALaterTry)
    {
        CourseWasBusy = false;
        if (IsUnderWay || Runner.IsRunning || QuitGoingAhead.Shared.HasGoneAhead) return false;
        PlanWork kind = PlanSharing.WorkOf(choice);
        try
        {
            if (CourseActivity.BeginPlanWork(work.WorkingFolder, work.CourseCode, kind, () => IsPastTakingBack, isALaterTry) is not { } record)
            {
                CourseWasBusy = true;
                return false;
            }
            _held.Add(record);
            // Taken, then looked at, with nothing awaited in between, as a deploy does.
            WorkLease.Held build = WorkLease.Take(work.WorkingFolder, work.CourseCode, WorkLease.Building);
            _held.Add(build);
            _held.Add(WorkLease.Take(work.WorkingFolder, work.CourseCode, WorkLease.Publishing));
            if (WorkLease.InTheWay(WorkLease.Asker.ABuild, work.WorkingFolder, work.CourseCode, build.Claim) is not null)
            {
                GiveTheCourseBack();
                CourseWasBusy = true;
                return false;
            }
        }
        catch
        {
            GiveTheCourseBack();
            throw;
        }
        IsALaterTry = isALaterTry;   // before it joins the list a quit reads
        if (kind == PlanWork.Sharing)
        {
            lock (s_gate) s_sharesUnderWay.Add(this);
        }
        Work = work;
        Choice = choice;
        Ending = null;
        StillOpen = null;
        _isTold = false;
        _wasCancelled = false;
        _endedWithoutACancel = false;
        _isForAQuit = false;
        _beginsAgainForTheQuit = false;
        Stopping = PlanShareStopping.No;
        Notify(nameof(IsUnderWay));
        return true;
    }

    /// <summary>Safe to call twice.</summary>
    private void GiveTheCourseBack()
    {
        lock (s_gate) s_sharesUnderWay.Remove(this);
        List<IDisposable> giving = _held.ToList();
        _held.Clear();
        // The last taken first, so the app's own record goes once the leases have.
        giving.Reverse();
        foreach (IDisposable held in giving) held.Dispose();
    }

    // ---- The runs --------------------------------------------------------

    private bool RunToTheEnd(Func<bool> start)
    {
        bool hasStarted = false;
        try
        {
            hasStarted = start();
        }
        finally
        {
            if (!hasStarted)
            {
                _settled = Task.CompletedTask;
                End(IsAShare && _isPuttingBack && PhaseInTheRecord == PlanSharePhase.Sending
                    ? PlanShareEnding.NotPutBack : PlanShareEnding.CouldNotStart);
            }
        }
        if (hasStarted) _settled = SettleAsync();
        return hasStarted;
    }

    /// <summary>
    /// The one launch both kinds of run go through. Kept between phases until
    /// <see cref="End"/>, so the panel never says "Done", or that something
    /// went wrong, between a run and the putting back that follows it.
    /// </summary>
    private bool StartTheLauncher(IReadOnlyList<string> arguments, bool isAPuttingBack)
    {
        PlanShareWork work = Work!;
        _isPuttingBack = isAPuttingBack;
        _saidItFinished = false;
        _saysAnAddressMayBeOpen = false;
        _newPasswordWaits = false;
        _wasDeclined = false;
        _whyItWasRefused = null;
        _theOutputListsWhatToFix = false;
        _choicesWereNotKept = false;
        Lists = null;
        _recordAtTheStart = RecordText();
        _progress = new PlanShareProgress(Choice, work.CourseFolder, work.Year) { IsPuttingBack = isAPuttingBack };
        // What a run that something else ended had said is kept, for Show Details.
        Runner.Run(LauncherName, arguments, work.WorkingFolder, keepTranscript: isAPuttingBack && _endedWithoutACancel);
        if (Runner.LaunchProblem is not null) return false;
        Runner.IsBetweenPhases = true;
        Notify(nameof(Steps));
        Notify(nameof(CancelIsGrey));
        return true;
    }

    private bool StartThePuttingBack()
    {
        PlanShareWork work = Work!;
        Stopping = PlanShareStopping.PuttingBack;
        return StartTheLauncher(
            PlanSharing.PutBackArguments(work.CourseCode, work.Year, _putsBackACancel, waits: !_isForAQuit, work.CloudflareAccountID),
            isAPuttingBack: true);
    }

    /// <summary>Waits for the run, and for the putting back that follows it when one does; gives the course back however that goes.</summary>
    private async Task SettleAsync()
    {
        PlanShareEnding ending = PlanShareEnding.Failed;
        try
        {
            await Runner.WaitUntilFinished();
            while (APuttingBackFollows())
            {
                if (!StartThePuttingBack()) break;
                await Runner.WaitUntilFinished();
            }
            ending = HowItEnded();
        }
        finally
        {
            End(ending);
        }
    }

    /// <summary>
    /// Whether <c>--put-back</c> runs now that a run is over and its whole tree
    /// has gone. Never after a putting back, but for one a quit begins again.
    /// </summary>
    private bool APuttingBackFollows()
    {
        // Never beside a program of the run that Windows could not end: a later try does it.
        if (IsLeftForTheNextOpening || !Runner.ItsTreeHasGone) return false;
        if (_isPuttingBack)
        {
            bool beginsAgain = _beginsAgainForTheQuit;
            _beginsAgainForTheQuit = false;
            return beginsAgain && PhaseInTheRecord is PlanSharePhase.Asking or PlanSharePhase.Sending;
        }
        if (TheRunFinished || NothingWasChanged) return false;
        if (_wasCancelled)
        {
            _putsBackACancel = true;
            return true;
        }
        // Something else ended the launcher part way. One that failed by itself
        // has put itself back, or has just said that it could not.
        _endedWithoutACancel = TheRecordIsThisRuns && !_progress.ThisRunPutsBack
            && PhaseInTheRecord is PlanSharePhase.Asking or PlanSharePhase.Sending;
        return _endedWithoutACancel;
    }

    /// <summary>The year's record decides, never the exit code alone: a launcher that could not start left everything as it was.</summary>
    private PlanShareEnding HowItEnded()
    {
        if (!_isPuttingBack && TheRunFinished)
            return _choicesWereNotKept && _wasDeclined ? PlanShareEnding.Failed : PlanShareEnding.Finished;
        if (!_isPuttingBack && NothingWasChanged) return PlanShareEnding.NothingChanged;
        if (IsAShare)
        {
            if (PhaseInTheRecord == PlanSharePhase.Sending) return PlanShareEnding.NotPutBack;
            if (PhaseInTheRecord == PlanSharePhase.Closing) return PlanShareEnding.LeftToFinish;
        }
        if (!_isPuttingBack || Runner.LastExitCode != 0) return PlanShareEnding.Failed;
        return _progress.Steps.Contains(PlanShareStep.TooLateToCancel) ? PlanShareEnding.FinishedInstead : PlanShareEnding.PutBack;
    }

    /// <summary>Every way out comes here. The course goes back first, so whatever draws from the notices finds it free.</summary>
    private void End(PlanShareEnding ending)
    {
        try
        {
            GiveTheCourseBack();
        }
        finally
        {
            Runner.Answers = null;
            if (Work is { } work)
            {
                StillOpen = _saysAnAddressMayBeOpen ? PlanSharing.SheetNotice(work.CourseFolder, work.Year) : null;
                WhatIsNotPutBackAskedForProtection = PlanShareBefore.Read(work.CourseFolder, work.Year)?.AskedForProtection ?? false;
                PlanShareWatcher.Shared.Read(work.CourseFolder);
            }
            Ending = ending;
            Runner.IsBetweenPhases = false;
            Stopping = ending == PlanShareEnding.NotPutBack ? PlanShareStopping.NotPutBack : PlanShareStopping.No;
            Notify(nameof(IsUnderWay));
            Notify(nameof(Ending));
        }
    }

    // ---- What the launcher says -----------------------------------------

    private void NoteALine(string line)
    {
        string itsLast = Choice switch
        {
            PlanShareChoice.Stop => PlanShareReport.StoppedPrefix,
            PlanShareChoice.ChangePassword => PlanShareReport.PasswordSavedPrefix,
            _ => PlanShareReport.SharedPrefix,
        };
        if (line.StartsWith(itsLast, StringComparison.Ordinal)) _saidItFinished = true;
        if (PlanShareReport.From(line) is { } found) ActivityTrail.Note(found.Event, found.Line);
        if (PlanShareReport.SaysAnAddressMayBeOpen(line)) _saysAnAddressMayBeOpen = true;
        if (PlanShareReport.Words(PlanShareReport.PasswordSavedPrefix, line) is { Length: 3 } saved) _newPasswordWaits = saved[2] == "waiting";
        if (PlanShareReport.Words(PlanShareReport.RefusedPrefix, line) is { Length: 2 } refused) _wasDeclined = refused[1] == "notConfirmed";
        if (PlanShareReport.IsARefusal(line))
        {
            _whyItWasRefused = PlanShareReport.WhyItWasRefused(line);
            _theOutputListsWhatToFix = PlanShareReport.ListsWhatToFix(line);
        }
        Lists = PlanShareLists.Read(line, Lists);
        if (!_progress.Note(line)) return;
        Notify(nameof(Steps));
        Notify(nameof(CancelIsGrey));
    }

    /// <summary>The year's record, or null for none: compared whole, never shown.</summary>
    private string? RecordText()
    {
        if (Work is not { } work) return null;
        try
        {
            return PlanSharing.ReadSharing(PlanShareBefore.PathFor(work.CourseFolder, work.Year));
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
