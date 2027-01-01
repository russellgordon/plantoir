using System.ComponentModel;
using System.Runtime.CompilerServices;
using Plantoir.Core.Assist;
using Plantoir.Core.Models;

namespace Plantoir.Core.Scripting;

/// <summary>
/// Runs a deploy against every one of a course's configured destinations, in
/// sequence — real redundancy needs a second copy actually live, not a
/// manual switch after something breaks (see
/// <see cref="CourseConfiguration.AdditionalDeployTargets"/>). Every place a
/// deploy can start delegates the actual sequencing HERE, so none of them
/// can drift the way <see cref="DeployCommand.Arguments(string,int,CourseConfiguration,string)"/>
/// itself once warned against: built separately in two places, one silently
/// sending a Cloudflare course to Netlify. Mirrors the mac's
/// `MultiDestinationDeployRunner.swift`.
///
/// For the overwhelming majority of courses — exactly one destination —
/// this behaves exactly like running a single <see cref="ScriptRunner"/>
/// always did: one leg, one console, one progress bar, one outcome.
/// </summary>
public sealed class MultiDestinationDeployRunner : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// One destination's own attempt: its own <see cref="ScriptRunner"/>, so
    /// its own console, progress, and published-site link stay correctly
    /// scoped to IT. Sharing one <see cref="ScriptRunner"/> across
    /// destinations would let the second destination's "Live URL:" line
    /// silently overwrite the first's, since a runner's URL-parsing only
    /// ever looks at that runner's own transcript.
    /// </summary>
    public sealed class Leg
    {
        public CourseConfiguration.DeployDestination Destination { get; }
        public ScriptRunner Runner { get; }
        public bool IsFinished { get; internal set; }
        public bool Succeeded { get; internal set; }

        /// <summary>
        /// A folder leg's own folder in the held place, where deploy.ps1
        /// keeps what it replaces (#1071 D2b), or a GitHub Pages leg's (#669); null for any other. Set on the
        /// window's thread before the leg runs, read there after the last leg.
        /// </summary>
        internal string? KeptPlace { get; set; }

        /// <summary>
        /// True only when this leg's SHARED build step failed (attempted on
        /// the first leg only, and only when the site was stale) — kept
        /// distinct from a DEPLOY failure so the teacher hears "could not be
        /// built" rather than "did not finish", which would wrongly suggest
        /// the build was fine and only the upload failed.
        /// </summary>
        public bool BuildFailed { get; internal set; }

        /// <summary>
        /// Set when this leg's build or deploy was refused because the same
        /// section was still being deployed (#467 / mac #439): read from the
        /// leg's own output, since a refused launcher exits 1 like a broken one.
        /// </summary>
        public FailureExplainer.SectionDeployRefusal? RefusedWhileItsSectionDeploys { get; internal set; }

        /// <summary>A web host's run has said that its website is out, though it may still be tidying up (#1136); a folder is judged by its run's ending.</summary>
        internal bool WebsiteHasGoneOut => Undo.UndoDeployRecord.WebsiteWentOut(Destination.Type, Runner.DeployReplacedLines);

        /// <summary>The leg's deploy has been started, so its runner's ending is the deploy's and not the build's.</summary>
        internal bool DeployHasStarted { get; set; }

        /// <summary>
        /// The place has the new website (#1136). A run that ended well says so
        /// from the moment its ending is announced, a turn of the window's
        /// thread before <see cref="Succeeded"/> is set.
        /// Never by the exit code alone: Windows PowerShell exits 0 when
        /// Control-C ends it, so a cancelled deploy.ps1 reads as done (#962).
        /// </summary>
        internal bool HasTheNewWebsite =>
            Succeeded || WebsiteHasGoneOut
            || (DeployHasStarted && Runner is { IsUnderWay: false, LastExitCode: 0, WasCancelled: false, WasStoppedByUser: false });

        public Leg(CourseConfiguration.DeployDestination destination, SynchronizationContext? uiContext)
        {
            Destination = destination;
            Runner = new ScriptRunner(uiContext) { IsPartOfADeploy = true };
        }
    }

    public List<Leg> Legs { get; private set; } = new();
    public int CurrentLegIndex { get; private set; }
    public bool IsRunning { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public bool WasCancelled { get; private set; }
    public bool WasStoppedByUser { get; private set; }

    public Leg? CurrentLeg => CurrentLegIndex >= 0 && CurrentLegIndex < Legs.Count ? Legs[CurrentLegIndex] : null;

    /// <summary>
    /// The one runner to bind a progress panel to: whichever leg is
    /// current, or the first leg before anything has started. For a course
    /// with exactly one destination this is indistinguishable from binding
    /// to a plain <see cref="ScriptRunner"/>, which is the point.
    /// </summary>
    public ScriptRunner ActiveRunner => CurrentLeg?.Runner ?? Legs.FirstOrDefault()?.Runner ?? new ScriptRunner();

    /// <summary>True once anything at all has been shown for this run, across any leg.</summary>
    public bool HasAnyOutput => Legs.Any(leg => leg.Runner.Transcript.Lines.Count > 0);

    /// <summary>
    /// True from the moment every place has the new website (#1136,
    /// <c>stopQuestions.tooLateToCancel</c>): nothing is left for a Cancel to
    /// stop, though the last launcher may still be tidying up. Cancel is grey
    /// from here, and a run that was cancelled all the same ends as "Done".
    /// </summary>
    public bool EveryPlaceHasTheNewWebsite => Legs.Count > 0 && Legs.All(leg => leg.HasTheNewWebsite);

    /// <param name="Refusal">
    /// Set only when EVERY leg that ran was refused because the section was
    /// still being deployed (#467 / mac #439) - a refusal comes before
    /// anything is changed, so a run with any success, or any other failure,
    /// is told the ordinary way.
    /// </param>
    public readonly record struct Outcome(
        bool AnySucceeded,
        IReadOnlyList<CourseConfiguration.DeployDestination> FailedDestinations,
        FailureExplainer.SectionDeployRefusal? Refusal = null)
    {
        public bool AllSucceeded => AnySucceeded && FailedDestinations.Count == 0;
    }

    /// <summary>
    /// What actually happened, once every leg that ran has finished. A leg
    /// the run never reached because the shared build failed is not counted
    /// as failed: it simply never ran, and the build's own answer is said
    /// instead. A leg a STOP kept the run from reaching is counted as not
    /// deployed (#1009's third review, <c>stopQuestions.aStoppedDeploy</c>):
    /// it did not get the site. So is the leg the stop landed in, unless its
    /// website had already gone out (#1136). A run stopped before every
    /// website has gone out is therefore never every destination deployed,
    /// writes no published stamp, and is told as the destinations that did
    /// not get it.
    /// </summary>
    public Outcome CurrentOutcome
    {
        get
        {
            var failed = new List<CourseConfiguration.DeployDestination>();
            var refusals = new List<FailureExplainer.SectionDeployRefusal>();
            bool anySucceeded = false;
            bool anyFailedOtherwise = false;
            bool stopped = WasCancelled || WasStoppedByUser;
            foreach (var leg in Legs)
            {
                if (!leg.IsFinished)
                {
                    if (stopped)
                    {
                        anyFailedOtherwise = true;
                        failed.Add(leg.Destination);
                    }
                    continue;
                }
                if (!leg.Succeeded)
                {
                    if (leg.RefusedWhileItsSectionDeploys is { } refusal) refusals.Add(refusal);
                    else anyFailedOtherwise = true;
                }
                if (leg.Succeeded) anySucceeded = true;
                else if (!leg.BuildFailed) failed.Add(leg.Destination);
            }
            var every = !anySucceeded && !anyFailedOtherwise && refusals.Count > 0 ? refusals[0] : null;
            return new Outcome(anySucceeded, failed, every);
        }
    }

    private readonly SynchronizationContext? _ui;

    public MultiDestinationDeployRunner(SynchronizationContext? uiContext = null)
    {
        _ui = uiContext ?? SynchronizationContext.Current;
    }

    /// <summary>
    /// Claims the console for the deploy panel before anything else touches
    /// the preview runner. Stopping a running preview sets the preview
    /// runner's own <see cref="ScriptRunner.WasStoppedByUser"/> flag and
    /// flips its <see cref="ScriptRunner.IsRunning"/> false — without this,
    /// the panel-choosing comparison in <c>SectionDetailView.RefreshChrome</c>
    /// (which panel is "current" by comparing each runner's
    /// <see cref="StartedAt"/>) would still favour the just-stopped preview
    /// for the beat before <see cref="RunAsync"/> gives this runner a real
    /// timestamp, flashing "Stopped" before the deploy panel takes over.
    /// Mirrors the mac's `deployRunner.startedAt = Date()` pre-claim in
    /// `deployAndWait()` (row 317).
    /// </summary>
    public void ClaimConsole()
    {
        StartedAt = DateTime.UtcNow;
        Notify(nameof(StartedAt));
    }

    /// <summary>For tests only (#728): a deploy running, or not, since <paramref name="startedAt"/>, with no process behind it.</summary>
    internal void SetStateForTests(bool running, DateTime? startedAt)
    {
        IsRunning = running;
        StartedAt = startedAt;
        Notify(nameof(IsRunning));
    }

    /// <summary>For tests only (#1009's third review): a run with these legs, as they stand, and its own marks.</summary>
    internal void SetLegsForTests(List<Leg> legs, int currentLegIndex, bool running, bool cancelled)
    {
        Legs = legs;
        CurrentLegIndex = currentLegIndex;
        IsRunning = running;
        WasCancelled = cancelled;
        Notify(nameof(IsRunning));
    }

    /// <summary>
    /// Cancels whichever leg is currently running. The remaining,
    /// not-yet-started legs are simply never reached — <see cref="RunAsync"/>'s
    /// own loop checks <see cref="WasCancelled"/> after every wait, and
    /// immediately before every Run, and stops.
    /// A cancel once nothing is left to stop (the last leg has ended, and
    /// RunAsync has not yet seen it) marks nothing (#1009's third review):
    /// everything went out, and the run must not end "Cancelled".
    /// </summary>
    public void Cancel()
    {
        if (!CanStillBeStopped) return;
        WasCancelled = true;
        // Under way, not running (#1009's review): a cancel that lands between
        // a leg's build and its deploy marks that leg's runner cancelled, so
        // RunAsync's check after the build stops before the deploy starts.
        if (CurrentLeg is { Runner.IsUnderWay: true } leg) leg.Runner.CancelByUser();
    }

    /// <summary>
    /// The one rule a task panel decides every stop by (#1009's second
    /// review): the task it shows can still be stopped. The shown runner is
    /// under way (running, or between its build and its deploy,
    /// <see cref="ScriptRunner.IsUnderWay"/>) and not cancelled, OR the whole
    /// deploy run it belongs to is still running and not cancelled. The
    /// second half is the gap between two destinations: the first leg's
    /// runner has stopped, and <see cref="RunAsync"/> has not yet moved to the
    /// next leg (RunAsync's wait on <see cref="ScriptRunner.WaitUntilFinished"/>
    /// resumes on the window's thread after the runner's own ending has been
    /// announced, #1016), so the shown runner alone reads as ended while the
    /// deploy goes on.
    /// <paramref name="deployRun"/> is null for a task that is not a deploy
    /// to two or more destinations.
    /// </summary>
    public static bool ShownTaskIsUnderWay(ScriptRunner? shown, MultiDestinationDeployRunner? deployRun)
    {
        if (deployRun is { CanStillBeStopped: true }) return true;
        return shown is { IsUnderWay: true, WasCancelled: false };
    }

    /// <summary>
    /// Whether a task panel draws the shown task as working rather than its
    /// outcome badge: the shown runner is under way (a cancelled run still
    /// finishing included), or the whole deploy run can still be stopped
    /// (#1009's third review). In the gap between two destinations the shown
    /// runner is the leg that just ended, and its outcome drawn there put a
    /// "Done" or "Something went wrong" badge beside a Cancel that still
    /// stops the deploy. And while a deploy run of any number of destinations
    /// is running at all: after the last leg its Undo step is still being made
    /// (#1148), which takes a minute for a large site, and a "Done" drawn then
    /// stood beside a Deploy and a Preview greyed for no reason given.
    /// </summary>
    public static bool ShownTaskShowsAsWorking(ScriptRunner? shown, MultiDestinationDeployRunner? deployRun) =>
        shown is { IsUnderWay: true } || deployRun is { IsRunning: true } || ShownTaskIsUnderWay(shown, deployRun);

    /// <summary>
    /// The run is going, not cancelled, and has something left to stop: its
    /// current leg is under way or has not started yet (RunAsync announces a
    /// new <see cref="CurrentLegIndex"/>, and the section shows that leg's
    /// runner, a moment before the leg's Run), or a later leg is still to
    /// start (the gap between two destinations). Once the last leg has ended
    /// nothing is left (#1009's third review), though <see cref="IsRunning"/>
    /// stays true until RunAsync's wait resumes, a turn of the window's
    /// thread later (#1016). Nor is anything once every place has the new
    /// website (#1136).
    /// </summary>
    public bool CanStillBeStopped =>
        IsRunning && !WasCancelled && !_isRecordingItsStep && !EveryPlaceHasTheNewWebsite
        && (CurrentLeg is { Runner.IsUnderWay: true }
            || CurrentLeg is { IsFinished: false, Runner.StartedAt: null }
            || CurrentLegIndex < Legs.Count - 1);

    /// <summary>
    /// Refuses up front, against EVERY configured destination, rather than
    /// discovering a missing credential halfway through a redundancy run —
    /// exactly the surprise redundancy exists to prevent.
    /// </summary>
    public static string? RefusalReason(
        IReadOnlyList<CourseConfiguration.DeployDestination> destinations, string cloudflareAccountID, SavedDeployTokens? tokens = null)
    {
        // One rule for the accounts (deployTokens.deployGreyed, #1129), said in
        // its place among the folders: the first thing short in the course's order.
        var need = DeployAccountNeed.First(destinations, cloudflareAccountID, tokens ?? SavedDeployTokens.Unknown);
        foreach (var destination in destinations)
        {
            if (destination.Type == "local_folder")
            {
                if (CourseConfiguration.DeployFolderProblem(destination.Path) is { } folderProblem)
                    return $"{folderProblem} Fix it in this course's settings, under Deploying, then deploy again.";
            }
            if (need is not null && need.IsAbout(destination.Type)) return need.AsText;
        }
        return null;
    }

    /// <summary>The milestones for one leg's OWN deploy — always the deploy-only list, never the build-and-deploy list.</summary>
    public static IReadOnlyList<TaskMilestone> DeployOnlyMilestones(string destinationType) => destinationType switch
    {
        "local_folder" => TaskMilestones.DeployToFolder,
        "cloudflare_pages" => TaskMilestones.DeployToCloudflare,
        "github_pages" => TaskMilestones.DeployToGitHubPages,
        _ => TaskMilestones.Deploy,
    };

    /// <summary>The milestones for the FIRST leg, when the site also has to be rebuilt first.</summary>
    public static IReadOnlyList<TaskMilestone> BuildAndDeployMilestones(string destinationType) => destinationType switch
    {
        "local_folder" => TaskMilestones.BuildAndDeployToFolder,
        "cloudflare_pages" => TaskMilestones.BuildAndDeployToCloudflare,
        "github_pages" => TaskMilestones.BuildAndDeployToGitHubPages,
        _ => TaskMilestones.BuildAndDeploy,
    };

    /// <summary>
    /// The words of the trail line for the shared build, or null when none is
    /// written: no build was asked for (<paramref name="reason"/> null), or it
    /// did not go through. A pure function so the rule is tested without a
    /// console; <c>RunAsync</c> calls it only after the build's own cancel and
    /// failure checks (pinned by source order in
    /// <c>BuiltBeforeDeployingTrailTests</c>).
    /// </summary>
    public static string? TrailLineAfterBuild(string? reason, bool built, bool cancelled, bool stopped) =>
        reason is null || !built || cancelled || stopped ? null : ActivityTrail.BuiltBeforeDeployingWords(reason);

    /// <summary>
    /// One leg for each destination, each with its OWN copy of what the teacher
    /// gave at Deploy (#1019): each is a run of the script of its own, and
    /// whichever asks for the last name first is answered. The address is
    /// Netlify's alone.
    /// </summary>
    internal List<Leg> MakeLegs(IReadOnlyList<CourseConfiguration.DeployDestination> destinations, HeldAnswers? givenAtDeploy)
    {
        var legs = new List<Leg>();
        foreach (CourseConfiguration.DeployDestination destination in destinations)
        {
            var leg = new Leg(destination, _ui);
            HeldAnswers? itsOwn = givenAtDeploy?.Copy();
            if (destination.Type is "local_folder" or "cloudflare_pages" or "github_pages") itsOwn?.Take(ScriptQuestion.SiteName);
            leg.Runner.Answers = itsOwn;
            legs.Add(leg);
        }
        return legs;
    }

    /// <summary>
    /// Runs the whole sequence: an optional shared build, then each
    /// destination's own deploy, one after another.
    ///
    /// A destination FAILING does not stop the others — that is the whole
    /// point of redundancy: if one host is down, the others still go out. A
    /// destination being CANCELLED, or the shared build failing, stops the
    /// whole run — a failed build would just publish the same stale content
    /// to every remaining destination, which is not redundancy, it is the
    /// same mistake published twice.
    /// </summary>
    public async Task RunAsync(
        Course course,
        int sectionNumber,
        IReadOnlyList<CourseConfiguration.DeployDestination> destinations,
        string cloudflareAccountID,
        string workingDirectory,
        string? buildReason,
        HeldAnswers? givenAtDeploy = null)
    {
        // Before the first destination, whatever door started this (#241):
        // a course kept for reference is never deployed. Asked of the file,
        // not of the copy the caller holds.
        if (ReferenceCourse.KeptOnDisk(course.DirectoryPath) is { } kept) throw new ReferenceCourse.Refused(kept);

        Legs = MakeLegs(destinations, givenAtDeploy);
        CurrentLegIndex = 0;
        IsRunning = true;
        StartedAt = DateTime.UtcNow;
        WasCancelled = false;
        WasStoppedByUser = false;
        _isRecordingItsStep = false;
        Notify(nameof(IsRunning));

        // The fingerprint for the " — Edited" marker is taken NOW, before
        // anything runs — before the build, not merely before the first
        // upload. A publish takes minutes; a page edited while it uploads
        // did not go out, and stamping the finishing state would wrongly
        // mark that edit as published. See "When the stamp is written" in
        // documentation/05-build-pipeline.md. Excludes any destination that publishes into
        // the course's own folder, so a course cannot fingerprint its own
        // output and stay "Edited" forever.
        string? publishedFingerprint = null;
        try
        {
            var excluded = SectionPublishState.SelfPublishingSubpaths(course.DirectoryPath, destinations);
            publishedFingerprint = SectionPublishState.Fingerprint(course.DirectoryPath, sectionNumber, excluded);
        }
        catch { /* a fingerprinting failure must never stop the deploy itself */ }
        // The fragments' names before anything runs (#1071 D2a): those the
        // run makes are recorded in its step.
        var fragmentsBefore = Undo.UndoDeployRecord.FragmentNames(course.DirectoryPath, sectionNumber);
        // The builds' reports (#1071 D2c and #1097, the mac's
        // heldPreflightReport): neither the build before the deploy nor a
        // rebuild a leg makes for itself writes in the course; the newest
        // report is held, and planned last into the deploy's one step.
        var reports = new DeployReports(workingDirectory, course);

        try
        {
            for (int index = 0; index < Legs.Count; index++)
            {
                // A cancel that landed between two destinations (#1009's
                // second review): the last leg had already ended, so no
                // runner carries the mark, and the run's own flag is what
                // stops the next leg from starting.
                if (WasCancelled) break;
                CurrentLegIndex = index;
                Notify(nameof(CurrentLegIndex));
                var leg = Legs[index];
                var destination = leg.Destination;
                var runner = leg.Runner;

                // Each destination wears ONLY its own custom domain — a
                // domain meant for Netlify must never leak onto the
                // Cloudflare leg's own link just because they deployed
                // together.
                string domainForThisDestination = CourseConfiguration.NormalizedCustomDomain(
                    course.Configuration.CustomDomain(sectionNumber, destination.Type));
                runner.CustomDomainForLinks = domainForThisDestination.Length == 0 ? null : domainForThisDestination;

                bool buildsFirst = index == 0 && buildReason is not null;
                if (buildsFirst)
                {
                    runner.Milestones = BuildAndDeployMilestones(destination.Type);
                    // Immediately before each Run (#1009's fourth review): a
                    // cancel that lands once the leg is announced and before
                    // it starts (CanStillBeStopped counts that leg) marks only
                    // the run, so this is what keeps the leg from starting.
                    if (WasCancelled) break;
                    // A DEPLOY's build leg: --for-deploy, so another program's
                    // launcher reads it as a deploy (#828, mac #729).
                    PreflightReport buildsReport = reports.ForTheNextRun(index);
                    runner.Run("preview.ps1",
                        PreviewCommand.BuildOnlyArguments(workingDirectory, course.Code, sectionNumber, forADeploy: true, nonInteractive: false,
                                                          reportFile: buildsReport.FilePath),
                        workingDirectory, preflightReport: buildsReport);
                    if (runner.LaunchProblem is not null)
                    {
                        leg.IsFinished = true;
                        leg.BuildFailed = true;
                        break;
                    }
                    // Set BEFORE the build finishes, not after — the deploy
                    // script starts on this SAME runner the moment the build
                    // succeeds, a few lines down. Without this, the gap
                    // between the build's own IsRunning flipping false and
                    // this loop noticing reads to TaskProgressView as the
                    // whole leg being "Done", because that IS what a
                    // finished runner with a clean exit code normally means
                    // (row 318b).
                    runner.IsBetweenPhases = true;
                    bool built = await runner.WaitUntilFinished();
                    if (runner.WasCancelled || runner.WasStoppedByUser)
                    {
                        runner.IsBetweenPhases = false;
                        WasCancelled = WasCancelled || runner.WasCancelled;
                        WasStoppedByUser = WasStoppedByUser || runner.WasStoppedByUser;
                        leg.IsFinished = true;
                        break;
                    }
                    if (!built)
                    {
                        runner.IsBetweenPhases = false;
                        leg.IsFinished = true;
                        leg.BuildFailed = true;
                        leg.RefusedWhileItsSectionDeploys = FailureExplainer.SectionDeployRefusalOf(runner.Transcript.RecentText(8000));
                        break;
                    }
                    // The build went through: one line on the trail, with WHY
                    // (#799, activityTrail.mustRecord -> "site built again
                    // before deploying"). Only here, after the cancel and the
                    // failure checks, so a build that stopped, failed or was
                    // refused writes nothing. deploy.ps1 then asks for itself,
                    // finds the build current, and writes no second line.
                    if (TrailLineAfterBuild(buildReason, built, runner.WasCancelled, runner.WasStoppedByUser) is { } builtWords)
                        ActivityTrail.Note(ActivityTrail.Event.SiteBuiltAgainBeforeDeploying, builtWords, course.Code, sectionNumber);
                    // Still true here on the success path — cleared by the
                    // deploy Run() call below, as part of its normal reset.
                }
                else
                {
                    runner.Milestones = DeployOnlyMilestones(destination.Type);
                }

                // A folder leg keeps what it replaces in a folder of its own in
                // the held place (#1071 D2b, the mac's newKeptPlace); its step
                // names it, or it is removed once the run is over. So does a
                // GitHub Pages leg (#669).
                if (Undo.UndoDeployRecord.KeepsWhatItReplaces(destination.Type)) leg.KeptPlace = Undo.UndoDeployRecord.NewKeptPlace(workingDirectory);
                // The same check before the deploy's Run (#1009's fourth review).
                if (WasCancelled) break;
                PreflightReport legsReport = reports.ForTheNextRun(index);
                var arguments = DeployCommand.Arguments(course.Code, sectionNumber, destination, cloudflareAccountID,
                                                        keepReplacedIn: leg.KeptPlace, reportFile: legsReport.FilePath,
                                                        accountsFromSettings: true);
                leg.DeployHasStarted = true;
                runner.Run(DeployCommand.ScriptName, arguments, workingDirectory, keepTranscript: buildsFirst,
                           preflightReport: legsReport);
                if (runner.LaunchProblem is not null)
                {
                    leg.IsFinished = true;
                    continue;
                }
                bool deployed = await runner.WaitUntilFinished();
                leg.IsFinished = true;
                // A website that has gone out counts, whatever ended the run (#1136).
                leg.Succeeded = leg.HasTheNewWebsite;
                if (!deployed)
                    leg.RefusedWhileItsSectionDeploys = FailureExplainer.SectionDeployRefusalOf(runner.Transcript.RecentText(8000));
                if (runner.WasCancelled || runner.WasStoppedByUser)
                {
                    WasCancelled = WasCancelled || runner.WasCancelled;
                    WasStoppedByUser = WasStoppedByUser || runner.WasStoppedByUser;
                    break;
                }
                // A question with no dialog stops the whole deploy, not one place
                // of it: the panel stays on this place and says so
                // (scriptQuestions.deployWithNoSheet).
                if (runner.QuestionWithNoDialog is not null) break;
            }
        }
        finally
        {
            // The stamp is written BEFORE IsRunning flips to false and
            // notifies — a listener that refreshes the " — Edited" marker on
            // "a run finishing" must see the new stamp already on disk, or
            // it reads the stale one and the marker stays up until the next
            // unrelated refresh.
            // Each step of the ending runs whatever the one before it threw
            // (#1009's third review): a throw from the stamp or from a
            // listener would otherwise skip IsRunning = false for good, and
            // the run would read as going on for as long as the app runs.
            try
            {
                // No leg is left to stop, a failed build's later legs
                // included: a cancel now would rename an ending already come.
                _isRecordingItsStep = true;
                await RecordTheDeploysStep(course, sectionNumber, publishedFingerprint, workingDirectory, fragmentsBefore, reports);
            }
            finally
            {
                try
                {
                    // No leg is left between its build and its deploy once the
                    // run is over, however it ended (#1009's second review): an
                    // exception after the build and before the deploy's Run
                    // started would otherwise leave the mark set for good, and
                    // the panel would ask about a run that has ended.
                    foreach (var finishedLeg in Legs)
                    {
                        if (finishedLeg.Runner.IsBetweenPhases) finishedLeg.Runner.IsBetweenPhases = false;
                    }
                }
                finally
                {
                    IsRunning = false;
                    Notify(nameof(IsRunning));
                }
            }
        }
    }

    /// <summary>
    /// The lists a deploy's step goes to (#1071 D2a): this process's; a
    /// test's own in a test, so no test reaches the teacher's list.
    /// </summary>
    internal Undo.UndoLists? UndoListsOfATest { get; set; }

    /// <summary>The legs are over and the deploy's step is being made (#1148): nothing is left to stop. Read and set on the caller's thread.</summary>
    private bool _isRecordingItsStep;

    /// <summary>
    /// After the last leg (#1071 D2a, the mac's <c>recordTheDeploysStep</c>):
    /// the deploy as ONE <c>deploySection</c> step on the list of the
    /// section's own working folder, through the one function the assistant
    /// window's loop calls too (<see cref="Undo.UndoDeployRecord.RecordTheDeploysStep"/>).
    /// The list's lock is taken only here, after the uploads. When no step is
    /// made, or the door changed nothing, the stamp is written as before.
    ///
    /// <para>Made on a worker (#1148): it lists the folder a deploy replaced,
    /// reads the fragments and waits for the list's lock, and a large folder
    /// kept the window from answering meanwhile. What it needs from the legs is
    /// gathered first, on the caller's thread, and what it says is shown there
    /// afterwards. The run goes on (<see cref="IsRunning"/>, and with it the
    /// publish claim) until it is made, so no second deploy comes between.
    /// <paramref name="course"/> is the run's own copy.</para>
    /// </summary>
    private async Task RecordTheDeploysStep(Course course, int sectionNumber, string? fingerprint, string workingFolder,
                                      IReadOnlySet<string> fragmentsBefore, DeployReports reports)
    {
        (PreviewReportStep.Report? heldReport, IReadOnlyList<string> heldTrailLines, int reportingLeg) = reports.TakeTheNewest();
        var legs = new List<Undo.UndoDeployLeg>();
        foreach (var leg in Legs)
        {
            legs.Add(new Undo.UndoDeployLeg(leg.Destination.Type, DeployCommand.DestinationDescription(leg.Destination),
                                            leg.Succeeded, Undo.UndoDeployRecord.LastLineIn(leg.Runner.DeployReplacedLines),
                                            leg.KeptPlace,
                                            leg.Destination.Type == "local_folder"
                                                ? DeployedFolderOffer.SectionFolder(leg.Destination.Path, workingFolder, sectionNumber)
                                                : null));
        }
        var step = new Undo.UndoActionStep(new Undo.UndoStepMaker("sheet", Undo.UndoDeployOffer.DeployActionKey),
                                           workingFolder, course.Code, sectionNumber, lists: UndoListsOfATest);
        (Undo.UndoDeployStepAnswer answer, bool reportLanded) = await Task.Run(() =>
        {
            Undo.UndoDeployStepAnswer made = Undo.UndoDeployRecord.RecordTheDeploysStep(
                step, course.Code, course.DirectoryPath, sectionNumber, legs, fragmentsBefore, fingerprint,
                heldReport, course, out bool landed);
            return (made, landed);
        });
        if (reportLanded) ShowWhatTheBuildFound(heldReport!, heldTrailLines, reportingLeg);
        switch (answer)
        {
            case Undo.UndoDeployStepAnswer.Made:
                if (fingerprint is not null && CurrentOutcome.AllSucceeded) NoteWhatWentOut(course, sectionNumber, recorded: true);
                break;
            case Undo.UndoDeployStepAnswer.LeftPartWay:
                break;
            default:
                RecordWhatWentOut(course, sectionNumber, fingerprint);
                break;
        }
    }

    /// <summary>
    /// Once the build's report landed in the deploy's step (#1071 D2c): its
    /// held trail lines, whole and in order, and its console sentences on
    /// the console of the leg whose run gave it. Dropped silently otherwise.
    /// </summary>
    private void ShowWhatTheBuildFound(PreviewReportStep.Report report, IReadOnlyList<string> heldTrailLines, int reportingLeg)
    {
        foreach (string line in heldTrailLines) BuildMachineLines.Record(line);
        if (report.Console.Count > 0 && reportingLeg < Legs.Count) Legs[reportingLeg].Runner.Transcript.AppendFinishedLines(report.Console);
    }

    /// <summary>
    /// Stamps <c>.publish_state/section&lt;N&gt;.json</c> and notes it on the
    /// activity trail — but only when EVERY configured destination
    /// succeeded. A course publishing to two hosts, one of which failed, has
    /// not published, and its marker must stay up: that is the whole point
    /// of redundant destinations meaning something. Mirrors the mac's
    /// `recordWhatWentOut`.
    /// </summary>
    private void RecordWhatWentOut(Course course, int sectionNumber, string? fingerprint)
    {
        if (fingerprint is null) return;
        if (!CurrentOutcome.AllSucceeded) return;

        var destinationTypes = new List<string>();
        foreach (var leg in Legs)
        {
            if (leg.Succeeded) destinationTypes.Add(leg.Destination.Type);
        }

        bool recorded = SectionPublishState.RecordPublish(
            course.DirectoryPath, sectionNumber, fingerprint, destinationTypes);
        NoteWhatWentOut(course, sectionNumber, recorded);
    }

    /// <summary>The trail's line for the stamp, for this run's legs that succeeded.</summary>
    private void NoteWhatWentOut(Course course, int sectionNumber, bool recorded)
    {
        var destinationNames = new List<string>();
        foreach (var leg in Legs)
        {
            if (leg.Succeeded) destinationNames.Add(DeployCommand.DestinationDescription(leg.Destination));
        }
        NoteWhatWentOut(course.Code, sectionNumber, destinationNames, recorded);
    }

    /// <summary>
    /// The trail's line for the stamp: recorded, or deployed and not noted
    /// down (the mac's <c>noteWhatWentOut</c>). The one sentence for both
    /// loops, the Deploy button's and the assistant window's (#1071 D2a).
    /// </summary>
    internal static void NoteWhatWentOut(string courseCode, int sectionNumber, IReadOnlyList<string> destinationNames, bool recorded)
    {
        string joined = JoinedWithAnd(destinationNames);
        string sentence = recorded
            ? $"recorded {courseCode}-S{sectionNumber}'s pages as deployed to {joined}"
            : $"deployed {courseCode}-S{sectionNumber} to {joined}, but could not note it down — the window will still say Edited";
        ActivityTrail.Note(ActivityTrail.Event.SectionContentMarkedPublished, sentence, courseCode, sectionNumber);
    }

    // ---- Turning an outcome into words ------------------------------------

    /// <summary>
    /// Joins destination names the way a teacher would say them out loud:
    /// "Cloudflare Pages", or "Cloudflare Pages and your folder".
    /// </summary>
    public static string JoinedWithAnd(IReadOnlyList<string> items)
    {
        if (items.Count == 0) return "";
        if (items.Count == 1) return items[0];
        string result = "";
        for (int index = 0; index < items.Count; index++)
        {
            if (index == 0) result = items[index];
            else if (index == items.Count - 1) result += " and " + items[index];
            else result += ", " + items[index];
        }
        return result;
    }

    /// <summary>
    /// The final <see cref="AssistResult"/> for a
    /// finished run — the single place that decides which sentence a
    /// teacher hears, whether that is the unchanged single-destination
    /// wording (<paramref name="destinationCount"/> &lt;= 1, true for the
    /// overwhelming majority of courses) or one of the multi-destination
    /// sentences.
    /// </summary>
    public static AssistResult Result(string course, string section, int destinationCount, Outcome outcome)
    {
        // Refused because the section was still being deployed (#467 / mac
        // #439): said as itself, for one destination or several, since
        // nothing was changed anywhere.
        if (outcome.Refusal is { } refusal) return RefusalAnswer(course, section, refusal);
        if (destinationCount <= 1)
        {
            return outcome.AnySucceeded
                ? new AssistResult(true, AssistWording.Deployed(course, section), null)
                : new AssistResult(false, AssistWording.DeployDidNotFinish(course, section), null);
        }
        if (outcome.AllSucceeded)
        {
            return new AssistResult(
                true, AssistWording.DeployedToMultipleDestinations(course, section, destinationCount), null);
        }
        if (outcome.AnySucceeded)
        {
            var failedNames = outcome.FailedDestinations.Select(DeployCommand.DestinationDescription).ToList();
            return new AssistResult(
                false, AssistWording.DeployPartiallySucceeded(course, section, JoinedWithAnd(failedNames)), null);
        }
        return new AssistResult(
            false, AssistWording.DeployToMultipleDestinationsDidNotFinish(course, section), null);
    }

    /// <summary>
    /// The window's answer when the run's shared BUILD did not finish, or null
    /// when it did (the mac's <c>answerWhenTheBuildDidNotFinish</c>). Asked
    /// BEFORE <see cref="Result"/>: nothing was sent anywhere, so "did not
    /// finish" would name the upload. A build refused because the section was
    /// still being deployed is said as ITSELF - a refused
    /// <c>preview.ps1 --build-only</c> exits 1 like a broken build, and a stale
    /// site always takes this path (the mac's #439 review, finding 1).
    /// </summary>
    public static AssistResult? AnswerWhenTheBuildDidNotFinish(string course, string section, Leg? firstLeg)
    {
        if (firstLeg is not { BuildFailed: true }) return null;
        if (firstLeg.RefusedWhileItsSectionDeploys is { } refusal) return RefusalAnswer(course, section, refusal);
        // A folder of the course that could not be opened is said as itself,
        // with what to do about it (#870).
        if (Plantoir.Core.Models.CourseFolderNotOpened.Reading(firstLeg.Runner) is { } folder)
            return new AssistResult(false, folder.Answer(course, section), null);
        return new AssistResult(false, AssistWording.CouldNotBuildBeforeDeploying(course, section), null);
    }

    /// <summary>
    /// The sentence for a deploy refused because its section was still being
    /// deployed (#467 / mac #439): which one depends on whether a scheduled
    /// deploy's run is the one working, or (#828, mac #729) another BUILD of
    /// the section rather than a deploy.
    /// </summary>
    public static AssistResult RefusalAnswer(string course, string section, FailureExplainer.SectionDeployRefusal refusal) =>
        new(false,
            refusal.ByALaterDeploy
                ? AssistWording.DeployRefusedWhileALaterDeployWorks(course, section)
                : refusal.ByAnotherBuild
                    ? AssistWording.DeployRefusedWhileItsSectionIsBeingBuilt(course, section)
                    : AssistWording.DeployRefusedWhileItsSectionDeploys(course, section),
            null);

    private void Notify([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
