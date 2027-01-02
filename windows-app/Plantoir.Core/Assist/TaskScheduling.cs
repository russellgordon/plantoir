using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Plantoir.Core.Models;

using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// Handing a deploy to Windows Task Scheduler, via schtasks.
///
/// schtasks rather than the TaskScheduler COM library on purpose: it needs no
/// extra dependency, it is present on every Windows this app runs on, and its
/// failures arrive as text a teacher can be shown. The equivalent on macOS is
/// launchd, which is why the decision of WHETHER to schedule — and every word
/// the teacher reads — lives in Plantoir.Core, and only this last step is
/// Windows-specific.
///
/// <para><b>What the task runs, since bundle 3 (#347, #289, #239).</b> The
/// task no longer runs a PowerShell wrapper written when the teacher pressed
/// Schedule. It runs PLANTOIR — <c>Plantoir.exe --run-scheduled-deploy
/// &lt;job&gt;</c> — with no window, and <see cref="ScheduledRun"/> decides at
/// the moment itself: whether it is too late to be worth doing, whether
/// another program is building the course (it waits up to ten minutes),
/// whether the task still stands, and where the course deploys NOW. Only
/// then does it write the wrapper, from the course's settings as they are at
/// that moment, and run it. The mac's launchd job has launched the app since
/// v1.2.0; this is the same shape, recommended as option (a) on #347.</para>
///
/// <para><b>One task per section per WORKING FOLDER</b> (#309, mac #237):
/// <c>Plantoir deploy {CODE} section {N} {folder id}</c>, the id being
/// <see cref="FolderContainers.FolderIdentifier"/> — the one this folder's
/// builds folder already uses. A task is FOUND by the working folder its own
/// job (or, for a task set before the update, its own wrapper) names, never
/// by rebuilding the name, so a task set under the old name keeps being
/// shown, cancelled and run until it drains.</para>
///
/// It deliberately does not ask for a wake timer. See ScheduledDeploy for why.
/// </summary>
public static partial class TaskScheduling
{
    /// <summary>
    /// The date formats schtasks might want, most likely first. Which one is
    /// correct depends on the machine's locale, and it accepts exactly one.
    /// </summary>
    private static void PutBack(string jobPath, string kept)
    {
        try
        {
            if (File.Exists(kept)) HeldFiles.Replace(kept, jobPath, () => File.Move(kept, jobPath, overwrite: true));
            else File.Delete(jobPath);
        }
        catch { }
    }

    /// <summary>
    /// The task's definition: a start at <paramref name="when"/>, tried again
    /// every <see cref="TryAgainEvery"/> while the task stands, run as the
    /// teacher, on battery too and not stopped by unplugging, and run as soon
    /// as possible after a start that was missed (the lateness window then
    /// decides whether it is still worth doing).
    /// </summary>
    /// <remarks>
    /// <c>MultipleInstancesPolicy</c> is <c>Queue</c> (#470, Russell's ruling
    /// 2026-10-15): a deploy set again for a moment that comes while the earlier
    /// run is still working starts when that run ends, and the run's own checks
    /// — the token, the lateness window (#239), the lease wait — decide whether
    /// it still deploys. Under <c>IgnoreNew</c> Task Scheduler refused that start
    /// (Last Result 0x800710E0) and the deploy just set never ran, with no record.
    /// Measured on an i5-8365U (Windows 11 Pro 26200, 2026-10-15): the queued
    /// start came 2.1 s after the first instance ended and ran the NEWEST
    /// definition; setting it again while a start was queued replaced the
    /// queued start (so a queued start never carries a newer token), and
    /// deleting the task threw the queued start away. Rejected: <c>Parallel</c>
    /// (two runs of one task at once, the second waiting ten minutes on the
    /// first's leases) and refusing the re-set with a sentence.
    /// documentation/07-deployment.md → "Set again while the run works (#409)".
    ///
    /// <para><c>EndBoundary</c> is what makes <c>StartWhenAvailable</c> hold
    /// (#1179): Microsoft documents that a task set to run once is NOT started
    /// after the PC was switched off across its moment unless its trigger has
    /// an end. The end is <see cref="EndOfTheTrigger"/>.</para>
    ///
    /// <para><c>Repetition</c> is what makes a deploy missed because nobody was
    /// signed in go out after the next sign-in (#1179, ruling 257.3). Tried in a
    /// VM, 2026-12-26: Windows makes ONE try at a run-once start, whether at its
    /// moment or some minutes after the PC is on; with nobody signed in then
    /// (event 332) the deploy waited until the PC was next restarted. No
    /// <c>Duration</c>: Microsoft documents that the pattern then repeats
    /// indefinitely, here until <c>EndBoundary</c>. The job still runs once: the
    /// run removes the task it was started by. Rejected: a second trigger at
    /// sign-in (<c>LogonTrigger</c>), which some PCs may not let a teacher
    /// register; one refused trigger refuses the whole task.</para>
    ///
    /// <para>The order inside the trigger: Microsoft's own pages do not agree on
    /// one. That Task Scheduler takes this one is what
    /// <c>TaskDefinitionTests.TheRegisteredTaskKeepsTheFourSettingsAndCarriesItsToken</c>
    /// checks, against the real one.</para>
    /// </remarks>
    internal static string TaskXml(string runner, string taskName, DateTime when, string token = "")
    {
        static string X(string v) => System.Security.SecurityElement.Escape(v);
        string user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        static string Moment(DateTime moment) => moment.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        string start = Moment(when);
        string end = Moment(EndOfTheTrigger(when));
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><TimeTrigger><Repetition><Interval>{TryAgainEvery}</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><StartBoundary>{start}</StartBoundary><EndBoundary>{end}</EndBoundary><Enabled>true</Enabled></TimeTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{X(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>Queue</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <StartWhenAvailable>true</StartWhenAvailable>
                <ExecutionTimeLimit>PT72H</ExecutionTimeLimit>
                <Enabled>true</Enabled>
              </Settings>
              <Actions Context="Author"><Exec><Command>{X(runner)}</Command><Arguments>{X($"{RunArgument} \"{taskName}\"" + (token.Length > 0 ? $" {TokenArgument} {token}" : ""))}</Arguments></Exec></Actions>
            </Task>
            """;
    }

    /// <summary>
    /// When the task's trigger ends: a year after the deploy's moment. It is
    /// NOT the course's lateness window, nor near the longest one offered. A
    /// deploy that is too late must still START, because the run is what
    /// cancels it and tells the teacher; Windows never starts a trigger that
    /// has ended. The course's window can also change after the task is set.
    /// </summary>
    internal static DateTime EndOfTheTrigger(DateTime when) => when.AddYears(1);

    /// <summary>
    /// How often the start is tried again from the deploy's moment on, while the
    /// task stands (<c>scheduledDeployCancellation.missedOnWindows.tryAgainEvery</c>):
    /// the longest a missed deploy waits after the teacher signs in.
    /// </summary>
    internal const string TryAgainEvery = "PT5M";

    /// <summary>What the task passes Plantoir to say "run this scheduled deploy now".</summary>
    public const string RunArgument = "--run-scheduled-deploy";

    /// <summary>
    /// The setting's token, carried by the task beside its name (ruling 8): a
    /// run whose task token is not the job's does nothing and leaves the task,
    /// so a crash between writing a new job and replacing the task cannot run
    /// the OLD task on the NEW job.
    /// </summary>
    public const string TokenArgument = "--token";

    /// <summary>
    /// What a scheduled run's command line asks for: the job to run (a task
    /// name, or a job path taken as is) and the task's token, or null when the
    /// line is not a scheduled run. Program.Main's parsing, here so it is
    /// tested (bundle 4 fix review M1).
    /// </summary>
    public static (string JobPath, string? Token)? ScheduledRunFrom(IReadOnlyList<string> args)
    {
        int run = args.ToList().IndexOf(RunArgument);
        if (run < 0 || run + 1 >= args.Count) return null;
        string named = args[run + 1];
        string job = named.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase) ? named : JobPath(named);
        int at = args.ToList().IndexOf(TokenArgument);
        string? token = at >= 0 && at + 1 < args.Count ? args[at + 1] : null;
        return (job, token);
    }

    // ---- Names --------------------------------------------------------------

    /// <summary>
    /// The name a section's scheduled deploy carries in THIS working folder
    /// (#309): one per code, section and folder, machine-wide.
    /// </summary>
    public static string NameFor(string courseCode, int sectionNumber, string workingFolder) =>
        $"{OldNameFor(courseCode, sectionNumber)} {FolderContainers.FolderIdentifier(workingFolder)}";

    /// <summary>
    /// The name every task carried before #309 — the code and the section and
    /// nothing else, so two working folders holding ICS3U section 1 shared
    /// ONE task. Kept only to recognise such a task; never to make one.
    /// </summary>
    internal static string OldNameFor(string courseCode, int sectionNumber) =>
        $"Plantoir deploy {courseCode.ToUpperInvariant()} section {sectionNumber}";

    internal const string NamePrefix = "Plantoir deploy ";

    // ---- Scheduling -----------------------------------------------------------

    /// <summary>
    /// Set (or replace) this working folder's scheduled deploy of one section.
    /// Returns null on success, or the reason it could not be scheduled.
    /// </summary>
    /// <remarks>
    /// <para>Writes a small JOB file — which folder, course, section, when it
    /// was meant for and where it was promised to go — and registers a task
    /// that hands that file to Plantoir. The destinations are NOT baked in:
    /// the run reads the course's settings when it fires (#347).
    /// <paramref name="promised"/> is only what the teacher was TOLD, so the run
    /// can say on the trail when the two differ.</para>
    ///
    /// <para>A task this folder set before #309, under the old name, is
    /// removed only AFTER the new one is accepted, so a refusal hands the old
    /// one back rather than losing it (the mac's review M1).</para>
    /// </remarks>
    internal static string? Schedule(string workingFolder, string courseCode, int section, DateTime when,
                                   IReadOnlyList<CourseConfiguration.DeployDestination> promised)
    {
        // The launcher does the deploy, exactly as the app does it.
        // The sentence names no file and no folder (#928 item 9, the mac's
        // scheduled-deploy refusal): the teacher can do nothing with either.
        if (WhyItCannotBeSet(workingFolder, courseCode, section, when) is { } cannot) return cannot;
        string runner = RunnerExecutable()!;

        string taskName = NameFor(courseCode, section, workingFolder);
        var existing = For(workingFolder, courseCode, section);
        // Read BEFORE anything is written (#261): once the new task is in,
        // the old one has left nothing behind to ask about.
        var replacing = WhatSchedulingReplaces(workingFolder, courseCode, section);
        DateTime? replacedMoment = replacing is null ? null : MomentOf(replacing);

        // The job goes into place BEFORE the task is replaced (bundle 3 fix
        // round, ruling 3): a run finishing in between reads the NEW job, sees
        // a token that is not its own, and leaves the new task alone. The old
        // job is kept aside so a refusal can put it back exactly.
        string jobPath = JobPath(taskName);
        string kept = jobPath + ".kept";
        string token = Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(ScheduledScriptsDirectory());
            if (File.Exists(jobPath)) File.Copy(jobPath, kept, overwrite: true);
            var job = new ScheduledRun.Job(taskName, workingFolder, courseCode, section,
                new DateTimeOffset(when).ToUniversalTime(),
                promised.Select(DeployCommand.DestinationDescription).ToList(),
                token);
            File.WriteAllText(jobPath, ScheduledRun.WriteJob(job));
        }
        catch (Exception error)
        {
            PutBack(jobPath, kept);
            return CouldNotBeSet(courseCode, section, when, replacing, replacedMoment,
                $"The scheduled deploy could not be written down: {error.Message}");
        }

        // Registered from XML (ruling 1): schtasks /Create /SC ONCE leaves
        // DisallowStartIfOnBatteries and StopIfGoingOnBatteries TRUE and no
        // StartWhenAvailable, so a laptop on battery never published and one
        // unplugged mid-run was killed mid-upload. The XML also carries the
        // moment in one invariant form, so no locale date format is guessed,
        // and keeps the command short (the task's NAME, not the job's path).
        string xmlPath = Path.Combine(Path.GetTempPath(), $"plantoir-task-{Guid.NewGuid():N}.xml");
        var (exitCode, output) = (1, "");
        try
        {
            File.WriteAllText(xmlPath, TaskXml(runner, taskName, when, token), System.Text.Encoding.Unicode);
            (exitCode, output) = Run(["/Create", "/F", "/TN", taskName, "/XML", xmlPath]);
        }
        catch (Exception error) { output = error.Message; }
        finally { try { File.Delete(xmlPath); } catch { } }

        if (exitCode != 0)
        {
            PutBack(jobPath, kept);
            return CouldNotBeSet(courseCode, section, when, replacing, replacedMoment,
                $"Windows would not accept the scheduled task: {output.Trim()}");
        }
        try { File.Delete(kept); } catch { }

        // Set before #309 under the old name: retired now that the new one
        // stands, or the section would deploy twice.
        if (existing is { } old && old.Name != taskName) Cancel(old);

        // Recorded only once the new one is accepted, from the reading taken
        // before the old one went — and not for the same minute, which
        // replaces nothing a teacher could tell apart.
        if (replacedMoment is { } was && !SameMinute(was, when))
            ActivityTrail.Note(ActivityTrail.Event.ScheduledDeployReplaced,
                $"replaced the deploy set for {Stamp(was)} with one set for {Stamp(when)}", courseCode, section);

        ForgetTheList();
        return null;
    }

    // ---- A deploy that was missed (#1179) -------------------------------------

    /// <summary>
    /// Asks Windows to start every scheduled deploy, in any working folder,
    /// whose time has passed and whose run has not begun to deploy
    /// (<c>scheduledDeployCancellation.missedOnWindows.whenPlantoirOpens</c>):
    /// what sends a missed deploy out on a PC where the task's own later tries
    /// do not start, and one that came due while a new version was being
    /// installed (#781). For Plantoir's opening, off the window's thread.
    /// </summary>
    /// <remarks>
    /// The TASK is started, never the job here: the run is then the same one,
    /// with the task's token, and <c>MultipleInstancesPolicy</c> <c>Queue</c>
    /// keeps it behind a start Windows made in the same moment, which removes
    /// the task and the queued start with it. A task whose job names no moment,
    /// or that has no job, is left alone.
    /// </remarks>
    public static void StartWhatWasMissed(DateTimeOffset now)
    {
        foreach (var task in All())
        {
            if (ScheduledRun.ReadJob(JobPath(task.Name)) is not { ScheduledFor: { } moment } job) continue;
            if (moment > now || HasBegun(job)) continue;
            if (Run(["/Run", "/TN", task.Name]).ExitCode != 0) continue;
            ActivityTrail.Note(ActivityTrail.Event.MissedScheduledDeployStarted,
                $"asked Windows to start the deploy set for {Stamp(moment.LocalDateTime)}, because its time had passed when Plantoir opened",
                job.CourseCode, job.Section);
        }
    }

    /// <summary>Where a run says that it has begun to deploy its job: beside the job, never in it, so a job set again meanwhile is not written over.</summary>
    internal static string BegunPath(string taskName) =>
        Path.Combine(ScheduledScriptsDirectory(), SafeName(taskName) + ".begun");

    /// <summary>What tells one setting of a task from another: its token, or, for a job written before there were tokens, its moment.</summary>
    private static string SettingOf(ScheduledRun.Job job) =>
        job.Token.Length > 0 ? job.Token : job.ScheduledFor?.UtcDateTime.ToString("O") ?? "";

    /// <summary>
    /// Says that this job's deploy has begun, so that no later start of the
    /// task deploys it again (<c>missedOnWindows.once</c>). One that cannot be
    /// written does not stop the deploy: removing the task still ends it.
    /// </summary>
    internal static void SayItHasBegun(ScheduledRun.Job job)
    {
        try { File.WriteAllText(BegunPath(job.TaskName), SettingOf(job)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Whether a run has begun to deploy this job, as it is set now.</summary>
    internal static bool HasBegun(ScheduledRun.Job job)
    {
        try { return File.Exists(BegunPath(job.TaskName)) && File.ReadAllText(BegunPath(job.TaskName)) == SettingOf(job); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Takes the job away from a task Windows would not remove, so that the
    /// task's later starts find nothing to do.
    /// </summary>
    internal static void TakeTheJobAway(string taskName)
    {
        try { File.Delete(JobPath(taskName)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // ---- What a schedule replaces (#261) ------------------------------------

    /// <summary>
    /// The scheduled deploy that setting this section in this folder would
    /// replace, or null.
    /// </summary>
    /// <remarks>
    /// <para><b>Read by NAME, across every task on the computer</b>, because
    /// that is what <see cref="Schedule"/> overwrites: <c>/Create /F</c> on
    /// <see cref="NameFor"/>, plus this folder's task from before #309 under
    /// the old name, which it retires. The trap #261 names is copying the
    /// cancel path's folder filter: <see cref="For"/> finds a task only through
    /// the folder its JOB names, and a task whose job file cannot be read
    /// belongs to no folder there — yet <c>/Create /F</c> still replaces it,
    /// silently. Asking by name cannot miss it.</para>
    ///
    /// <para>Since #309 names carry the folder, a task another working folder
    /// set for the same code is a DIFFERENT task and is not replaced — so it is
    /// not named here either. That is the mac's #237, closed on this side by
    /// construction.</para>
    /// </remarks>
    public static ScheduledTask? WhatSchedulingReplaces(string workingFolder, string courseCode, int section)
    {
        string name = NameFor(courseCode, section, workingFolder);
        return All().FirstOrDefault(task => task.Name == name) ?? For(workingFolder, courseCode, section);
    }

    /// <summary>
    /// The moment the deploy a schedule would replace is set for — or null
    /// when there is none, it is set for the same minute, or it has passed,
    /// which are the three cases in which nothing is said.
    /// </summary>
    public static DateTime? MomentItWouldReplace(string workingFolder, string courseCode, int section,
                                                 DateTime when, DateTime now)
    {
        if (WhatSchedulingReplaces(workingFolder, courseCode, section) is not { } task) return null;
        if (MomentOf(task) is not { } at) return null;
        if (at <= now || SameMinute(at, when)) return null;
        return at;
    }

    /// <summary>What Windows says the task will run at, or what its job was set for.</summary>
    private static DateTime? MomentOf(ScheduledTask task) =>
        task.NextRun ?? ScheduledRun.ReadJob(JobPath(task.Name))?.ScheduledFor?.LocalDateTime;

    private static bool SameMinute(DateTime a, DateTime b) =>
        a.Date == b.Date && a.Hour == b.Hour && a.Minute == b.Minute;

    /// <summary>The refusal when the working folder has no deploy launcher, in the words the mac uses.</summary>
    public const string NothingToSchedule =
        "This working folder is missing a piece it needs, so there is nothing to schedule.";

    private static string Stamp(DateTime moment) =>
        moment.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Record a schedule that could not be set, and tell apart what the
    /// failure LEFT (#261). A failed write here happens before the old task is
    /// touched — <c>/Create /F</c> is refused whole, and the old job is put
    /// back — so the old one normally still stands, and the sentence says so.
    /// If it has gone anyway, that is recorded as "turned off", never claimed
    /// to stand.
    /// </summary>
    private static string CouldNotBeSet(string courseCode, int section, DateTime when,
                                        ScheduledTask? replacing, DateTime? replacedMoment, string problem)
    {
        ForgetTheList();
        string line = $"could not set a deploy for {Stamp(when)}";
        string said = problem;
        if (replacing is not null)
        {
            if (Exists(replacing.Name))
            {
                string was = replacedMoment is { } at ? $" set for {Stamp(at)}" : "";
                line += $"; the deploy already{was} still stands";
                if (replacedMoment is { } moment)
                    said += $" The deploy already set for {moment:dddd d MMMM, h:mm tt} still stands.";
            }
            else
            {
                ActivityTrail.Note(ActivityTrail.Event.ScheduledDeployTurnedOff,
                    "turned off: a new deploy was set in its place and could not be accepted" +
                    (replacedMoment is { } gone ? $"; it had been set for {Stamp(gone)}" : ""),
                    courseCode, section);
            }
        }
        ActivityTrail.Note(ActivityTrail.Event.ScheduledDeployCouldNotBeSet, line, courseCode, section);
        return said;
    }

    /// <summary>
    /// How Task Scheduler starts the run: Plantoir itself, told which task it
    /// is — by its own NAME, from which <see cref="JobPath"/> finds the job, so
    /// the run never recomputes a name (#309's trap). Quoted: names and install
    /// paths hold spaces.
    /// </summary>
    internal static string TaskRunCommand(string runner, string taskName) =>
        $"\"{runner}\" {RunArgument} \"{taskName}\"";

    /// <summary>
    /// Which Plantoir.exe a task should start. The app scheduling from its own
    /// window is that program; plantoir-mcp (a separate executable) is told by
    /// the app that started it (<c>PLANTOIR_APP_PATH</c>), or finds the app
    /// beside itself or where it is installed. Null when none can be found —
    /// then nothing is scheduled rather than a task that can never run.
    /// </summary>
    public static string? RunnerExecutable()
    {
        if (RunnerExecutableForTests is { } forTests) return forTests;

        string? fromTheApp = Environment.GetEnvironmentVariable("PLANTOIR_APP_PATH");
        if (!string.IsNullOrWhiteSpace(fromTheApp) && File.Exists(fromTheApp)) return fromTheApp;

        string? self = Environment.ProcessPath;
        if (self is not null && string.Equals(Path.GetFileName(self), "Plantoir.exe", StringComparison.OrdinalIgnoreCase))
            return self;

        string beside = Path.Combine(AppContext.BaseDirectory, "Plantoir.exe");
        if (File.Exists(beside)) return beside;

        string installed = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Plantoir", "Plantoir.exe");
        return File.Exists(installed) ? installed : null;
    }

    /// <summary>Stands in for <see cref="RunnerExecutable"/> in tests.</summary>
    internal static string? RunnerExecutableForTests;

    // ---- Finding a folder's tasks ------------------------------------------

    /// <summary>One scheduled deploy, as Windows and its own files describe it.</summary>
    /// <param name="Name">The task's real name — the one it is cancelled by.</param>
    /// <param name="WorkingFolder">The working folder its job or wrapper names; null when neither can be read.</param>
    /// <param name="NextRun">What Windows says while the deploy's own moment is to come, or null.</param>
    public sealed record ScheduledTask(string Name, string? WorkingFolder, string CourseCode, int Section, DateTime? NextRun)
    {
        /// <summary>Set before #309, under the folder-less name.</summary>
        public bool HasTheOldName => !Regex.IsMatch(Name, @" [0-9a-f]{8}$");
    }

    /// <summary>
    /// Every Plantoir scheduled deploy on this computer, any working folder,
    /// ASKED of Windows: one <c>schtasks /Query</c> for the lot, which can take
    /// seconds, remembered for two so that one act asks once. For a click and
    /// for work off the window's thread; what is drawn on the window's thread
    /// reads <see cref="NextRunAsLastRead"/> (#1164).
    /// </summary>
    public static IReadOnlyList<ScheduledTask> All()
    {
        lock (ListGate)
        {
            if (_list is { } fresh && DateTime.UtcNow - _listTakenAt < TimeSpan.FromSeconds(2)) return fresh;
        }
        return AskWindows();
    }

    private static IReadOnlyList<ScheduledTask> AskWindows()
    {
        int changesBefore;
        lock (ListGate) changesBefore = _listChanges;

        var found = new List<ScheduledTask>();
        var (exitCode, output) = Run(["/Query", "/FO", "CSV", "/NH"]);
        // Windows gave no list: nothing was learned, so what was known stays.
        if (exitCode != 0) return found;
        foreach (string line in output.Split('\n'))
        {
            var fields = CsvFields(line.Trim());
            if (fields.Count < 2) continue;
            string name = fields[0].TrimStart('\\');
            if (!name.StartsWith(NamePrefix, StringComparison.Ordinal)) continue;
            if (found.Any(task => task.Name == name)) continue;
            DateTime? nextRun = DateTime.TryParse(fields[1], out var when) ? when : null;
            if (Describe(name, nextRun) is { } task) found.Add(task);
        }

        bool isDifferent = false;
        lock (ListGate)
        {
            // A deploy set or cancelled on another thread while Windows was
            // answering (#1096): this answer may be from before it, so it is
            // not remembered.
            if (_listChanges == changesBefore)
            {
                isDifferent = !_listLastRead.SequenceEqual(found);
                _list = found;
                _listLastRead = found;
                _listTakenAt = DateTime.UtcNow;
            }
        }
        if (isDifferent) ListChanged?.Invoke();
        return found;
    }

    /// <summary>Guards every field below: they are read on the window's thread and written on any. A list, once stored, is never altered.</summary>
    private static readonly object ListGate = new();
    private static List<ScheduledTask>? _list;
    private static DateTime _listTakenAt;

    /// <summary>The list Windows gave last, however old; unlike <see cref="_list"/>, never forgotten.</summary>
    private static List<ScheduledTask> _listLastRead = [];

    /// <summary>How many times the list has been forgotten.</summary>
    private static int _listChanges;

    private static bool _isReadingInTheBackground;
    private static bool _readOnceMore;

    /// <summary>
    /// Windows gave a list that differs from the one before. Raised on the
    /// thread that asked; every listener hops to its own.
    /// </summary>
    public static event Action? ListChanged;

    /// <summary>
    /// Asks Windows for the list off the calling thread, at the events that can
    /// have changed it: a deploy set, removed or run, the app coming to the
    /// front, a folder read. One reading at a time; asked for during one, it is
    /// made once more after it. <see cref="ListChanged"/> says when the
    /// list is different.
    /// </summary>
    public static void ReadInTheBackground()
    {
        lock (ListGate)
        {
            if (_isReadingInTheBackground)
            {
                _readOnceMore = true;
                return;
            }
            _isReadingInTheBackground = true;
        }
        _ = Task.Run(ReadUntilNothingMoreIsAsked);
    }

    private static void ReadUntilNothingMoreIsAsked()
    {
        while (true)
        {
            // A listener's fault must not stop the readings after it.
            try { AskWindows(); }
            catch (Exception) { }
            lock (ListGate)
            {
                if (!_readOnceMore)
                {
                    _isReadingInTheBackground = false;
                    return;
                }
                _readOnceMore = false;
            }
        }
    }

    /// <summary>
    /// Forget the remembered list, after anything that changes it; where
    /// something draws from the list, it is read again in the background.
    /// </summary>
    public static void ForgetTheList()
    {
        lock (ListGate)
        {
            _list = null;
            _listChanges++;
        }
        if (ListChanged is not null) ReadInTheBackground();
    }

    /// <summary>
    /// This working folder's scheduled deploys, and only this folder's: the
    /// same course code in last year's working folder is a different alarm
    /// (<c>scheduledDeployCancellation.scopedToOneWorkingFolder</c>).
    /// </summary>
    public static IReadOnlyList<ScheduledTask> InFolder(string workingFolder) => InFolder(workingFolder, All());

    private static IReadOnlyList<ScheduledTask> InFolder(string workingFolder, IReadOnlyList<ScheduledTask> list)
    {
        string mine = FolderContainers.FolderIdentifier(workingFolder);
        return list.Where(task => task.WorkingFolder is { } folder
                                   && FolderContainers.FolderIdentifier(folder) == mine).ToList();
    }

    /// <summary>
    /// This folder's scheduled deploy of one section, or null. A course code is
    /// compared upper-cased — the form a task set before #309 keeps it in.
    /// When a new and an old one both stand, the new one answers.
    /// </summary>
    public static ScheduledTask? For(string workingFolder, string courseCode, int section) =>
        For(workingFolder, courseCode, section, All());

    private static ScheduledTask? For(string workingFolder, string courseCode, int section, IReadOnlyList<ScheduledTask> list) =>
        InFolder(workingFolder, list)
            .Where(task => SameCode(task.CourseCode, courseCode) && task.Section == section)
            .OrderBy(task => task.HasTheOldName)
            .FirstOrDefault();

    /// <summary>When this folder's deploy of a section will run, or null if none is set.</summary>
    public static DateTime? NextRun(string workingFolder, string courseCode, int section) =>
        For(workingFolder, courseCode, section)?.NextRun;

    /// <summary>
    /// <see cref="NextRun"/> from the list Windows gave last, however old, and
    /// null while it has given none. NEVER asks Windows, so rows and menus may
    /// be drawn from it on the window's thread (#1164).
    /// </summary>
    public static DateTime? NextRunAsLastRead(string workingFolder, string courseCode, int section)
    {
        List<ScheduledTask> list;
        lock (ListGate) list = _listLastRead;
        return list.Count == 0 ? null : For(workingFolder, courseCode, section, list)?.NextRun;
    }

    internal static bool SameCode(string a, string b) =>
        string.Equals(a.ToUpperInvariant(), b.ToUpperInvariant(), StringComparison.Ordinal);

    /// <summary>
    /// Which folder, course and section a task is about — read off its own job,
    /// or for a task set before the update, off the wrapper it runs, or last
    /// of all off its name (which names no folder, so such a task belongs to
    /// none and is left alone).
    /// </summary>
    private static ScheduledTask? Describe(string name, DateTime? nextRun)
    {
        if (ScheduledRun.ReadJob(JobPath(name)) is { } job)
        {
            // Past its moment Windows' "next run" is the next TRY (TryAgainEvery),
            // never a time the teacher chose (missedOnWindows.shownAsSetFor).
            if (job.ScheduledFor is { } moment && moment <= DateTimeOffset.Now) nextRun = null;
            return new ScheduledTask(name, job.WorkingFolder, job.CourseCode, job.Section, nextRun);
        }

        var named = Regex.Match(name, @"^Plantoir deploy (.+) section (\d+)( [0-9a-f]{8})?$");
        if (!named.Success) return null;
        string code = named.Groups[1].Value;
        int section = int.Parse(named.Groups[2].Value);

        var (folder, said) = WhatTheWrapperNames(name);
        return new ScheduledTask(name, folder, said ?? code, section, nextRun);
    }

    /// <summary>
    /// The working folder and course code a wrapper written before bundle 3
    /// names — how a task set under the old scheme is tied to its folder.
    /// </summary>
    private static (string? Folder, string? Course) WhatTheWrapperNames(string taskName)
    {
        try
        {
            string wrapper = WrapperScriptPath(taskName);
            if (!File.Exists(wrapper)) return (null, null);
            string text = File.ReadAllText(wrapper);
            var where = Regex.Match(text, @"\$toolchainScripts = Join-Path '((?:[^']|'')*)' '\.toolchain\\scripts'");
            var said = Regex.Match(text, @"@\(\$kind, \$where, '((?:[^']|'')*)', '(\d+)'\)");
            return (where.Success ? where.Groups[1].Value.Replace("''", "'") : null,
                    said.Success ? said.Groups[1].Value.Replace("''", "'") : null);
        }
        catch { return (null, null); }
    }

    /// <summary>
    /// The working folder a task set before #309 for this course and section
    /// runs in, read off its wrapper, or null when that cannot be known.
    /// </summary>
    public static string? WorkingFolderOfTheOldTask(string courseCode, int section) =>
        WhatTheWrapperNames(OldNameFor(courseCode, section)).Folder;

    /// <summary>The fields of one line of schtasks' CSV.</summary>
    private static List<string> CsvFields(string line)
    {
        var fields = new List<string>();
        foreach (Match field in Regex.Matches(line, "\"((?:[^\"]|\"\")*)\""))
            fields.Add(field.Groups[1].Value.Replace("\"\"", "\""));
        return fields;
    }

    // ---- Where the files live -------------------------------------------------

    /// <summary>
    /// Where the job files and wrapper scripts are written —
    /// %LOCALAPPDATA%\Plantoir\scheduled, not a temp folder, because the
    /// task may fire hours or days later and a temp-folder sweep must never
    /// be the reason an overnight deploy silently does nothing.
    /// </summary>
    public static string ScheduledScriptsDirectory() =>
        ScheduledDirectoryForTests ?? Plantoir.Core.Models.AppDataRoot.Combine("scheduled");

    /// <summary>
    /// Moves the job files and wrappers into a test's own folder. Process-wide,
    /// so a class that sets it belongs in the SharedActivityState collection
    /// and must put it back.
    /// </summary>
    internal static string? ScheduledDirectoryForTests;

    internal static string WrapperScriptPath(string taskName) =>
        Path.Combine(ScheduledScriptsDirectory(), SafeName(taskName) + ".ps1");

    /// <summary>The job a task hands to Plantoir: which folder, course and section, and for when.</summary>
    public static string JobPath(string taskName) =>
        Path.Combine(ScheduledScriptsDirectory(), SafeName(taskName) + ".job.json");

    /// <summary>Single-quotes a value for PowerShell, every mark it reads as a quote doubled (#1112).</summary>
    internal static string PsQuote(string value) => PowerShellText.SingleQuoted(value);

    /// <summary>The encoding the wrapper script is written in: UTF-8 with a byte order mark, so a name keeps its ’ and its accents (#1112).</summary>
    internal static readonly System.Text.Encoding WrapperEncoding = PowerShellText.ScriptEncoding;

    /// <summary>
    /// Writes the wrapper: fingerprint the section first (via the bundled
    /// Python — see <c>scripts/section_fingerprint.py</c>), then one
    /// un-chained invocation of deploy.ps1 per destination (one destination
    /// failing must not stop the others from being tried), each leg's exit
    /// code and its replaced line handed to the run in
    /// <paramref name="legsPath"/> (#1071 D6a2): the run, not the wrapper,
    /// records the deploy as one step with the stamp in it, so the wrapper
    /// writes nothing into the course. Returns the script's path, or null if
    /// it could not be written.
    /// </summary>
    /// <summary>
    /// Internal rather than private so the suite can read the script this
    /// writes. There is no runner behind a generated wrapper — it is executed
    /// by Task Scheduler at 6 a.m. with nobody watching — so the only gate
    /// available is asserting the TEXT, and the ordering inside it is
    /// load-bearing (see the health-capture block).
    /// </summary>
    internal static string? WriteWrapperScript(
        string taskName, string workingFolder, string launcherPath, string courseCode, int section,
        string courseDirectory, IReadOnlyList<string> excludedSelfPublishingSubpaths,
        IReadOnlyList<CourseConfiguration.DeployDestination> destinations, string cloudflareAccountID,
        string legsPath, IReadOnlyList<string?> keptPlaces, string? buildReportPath)
    {
        try
        {
            Directory.CreateDirectory(ScheduledScriptsDirectory());
            string legs = PsQuote(legsPath);
            // #1071 D6b: the build hands its report to the run's one step, in
            // the file the run named (beside the wrapper, never the course);
            // the build then writes nothing of its own in the course.
            string reportArguments = buildReportPath is null ? ""
                : " " + ScriptRunner.QuotedArgument(PreflightReport.Flag) + " " + ScriptRunner.QuotedArgument(buildReportPath);
            string reportArgumentsPlainly = buildReportPath is null ? ""
                : " " + PreflightReport.Flag + " " + PsQuote(buildReportPath);

            string excludedArray = string.Join(", ", excludedSelfPublishingSubpaths.Select(PsQuote));
            string destinationNamesArray = string.Join(", ", destinations.Select(d => PsQuote(DeployCommand.DestinationDescription(d))));

            // Where this run says how it turned out, and where a run that got
            // through clears an earlier failure. Computed once, outside every
            // branch that writes it.
            //
            // BAKED from AppDataRoot at write time, where $healthDir (and an
            // old wrapper's $pendingDir) in this same script resolve $env:LOCALAPPDATA at RUN
            // time. Identical in production, and baking is the correct one of
            // the two here: the app READS this folder through AppDataRoot, so a
            // run started with --state-dir writes and reads the same place. The
            // other two are the ones that would disagree with the app under
            // that flag — a third shape of the leak AppDataRoot's own doc
            // comment warns about, named here rather than quietly added to.
            string outcomeDir = ScheduledPublishOutcome.Directory();

            var lines = new List<string>
            {
                "# Generated by Plantoir for a scheduled deploy.",
                "# See TaskScheduling.WriteWrapperScript and documentation/05-build-pipeline.md,",
                "# \"A scheduled deploy needs its own path to the same record\".",
                "",
                "# ---- How this run turned out --------------------------------------------",
                "# The app is CLOSED while this runs, so a run that leaves nothing behind is",
                "# indistinguishable from one that never happened — in both directions. The",
                "# app reads this the next time it opens and tells the teacher.",
                "#",
                "# Four lines: what happened, where, the course, the section. Destinations",
                "# are joined with '|', the one character Windows forbids in a path, and the",
                "# APP turns the list into a sentence — MultiDestinationDeployRunner's",
                "# JoinedWithAnd already knows how to say one out loud, and a second copy of",
                "# that in generated shell is a copy nothing tests.",
                "#",
                "# The course and section are IN the record rather than read back off its",
                "# filename, which HealthRecordName has already flattened: a code containing",
                "# anything but letters and digits would come back as a course that does not",
                "# exist, and it is the trail line that would say so.",
                "#",
                "# A fifth line only when the build stopped at a folder of the course it",
                "# could not open (#870): the build's own line, copied whole and read in C#.",
                "#",
                "# NEVER the question's own text or the launcher's error: those come from a",
                "# console nobody is watching, and a line naming a credential prompt would",
                "# put a teacher's own words where the app can repeat them.",
                $"$destinationNames = @({destinationNamesArray})",
                $"$outcomeDir = {PsQuote(outcomeDir)}",
                $"$outcomeFile = (Join-Path $outcomeDir {PsQuote(HealthRecordName(courseCode, section, workingFolder))})",
                "function Write-Outcome([string]$kind, [string]$where, [string]$also = '') {",
                "  try {",
                "    New-Item -ItemType Directory -Force -Path $outcomeDir | Out-Null",
                // Assembled OUTSIDE the watched folder and moved in (#218): the
                // app's watcher fires on the create, and a record written in
                // place can be read empty at that instant (the mac: 0 of 40).
                "    $assembling = Join-Path (Split-Path -Parent $outcomeDir) ('outcome-' + [Guid]::NewGuid().ToString('N') + '.partial')",
                $"    $record = @($kind, $where, {PsQuote(courseCode)}, {PsQuote(section.ToString())})",
                "    if ($also) { $record += $also }",
                "    Set-Content -LiteralPath $assembling -Value $record -Encoding utf8",
                "    Move-Item -LiteralPath $assembling -Destination $outcomeFile -Force",
                // The mark saying this record's trail line has been written
                // belongs to the PREVIOUS run. Left behind, a record written
                // within the same second as that mark would be read as already
                // said, and the teacher would get no line for tonight.
                $"    Remove-Item -LiteralPath ($outcomeFile + {PsQuote(ScheduledPublishOutcome.NotedSuffix)}) -Force -ErrorAction SilentlyContinue",
                "  } catch { }",
                "}",
                "",
                "# One line on the teacher's activity trail, for this run's own build",
                "# (#799). deploy.ps1's Write-TrailLine, copied byte for byte and pinned",
                "# so (BuildBeforeDeployingQuestion.TrailWriterLines).",
            };
            lines.AddRange(BuildBeforeDeployingQuestion.TrailWriterLines);
            lines.AddRange(RunLogLines(taskName));
            lines.AddRange(new[]
            {
                "",
                "# ---- Fingerprint the section BEFORE anything runs -----------------------",
                "# Matches the mac's launchd path: the fingerprint is taken right before the",
                "# deploy actually happens, not when the teacher scheduled it, so an edit made",
                "# in between still shows up correctly either way.",
                "$fingerprint = $null",
                "try {",
                $"  $nativeRuntime = $env:PLANTOIR_RUNTIME",
                "  if (-not $nativeRuntime) {",
                "    $appRuntime = Join-Path $env:LOCALAPPDATA 'Programs\\Plantoir\\runtime'",
                "    if (Test-Path (Join-Path $appRuntime 'manifest.json')) { $nativeRuntime = $appRuntime }",
                "  }",
                "  if ($nativeRuntime) {",
                "    $pythonExe = Join-Path $nativeRuntime 'python\\python.exe'",
                $"    $toolchainScripts = Join-Path {PsQuote(workingFolder)} '.toolchain\\scripts'",
                $"    $scriptsDir = if (Test-Path $toolchainScripts) {{ $toolchainScripts }} else {{ Join-Path {PsQuote(workingFolder)} 'scripts' }}",
                "    $fpScript = Join-Path $scriptsDir 'section_fingerprint.py'",
                "    if ((Test-Path $pythonExe) -and (Test-Path $fpScript)) {",
                // --rule BEFORE the positional arguments (the only place the
                // script reads it); the run records the stamp under the same
                // rule, SectionPublishState.CurrentRule (#358 / mac #330).
                $"      $fpArgs = @('--rule', '{SectionPublishState.CurrentRule}', {PsQuote(courseDirectory)}, {section}{(excludedArray.Length > 0 ? ", " + excludedArray : "")})",
                "      $fpOutput = & $pythonExe $fpScript @fpArgs 2>$null",
                "      if ($LASTEXITCODE -eq 0 -and $fpOutput) { $fingerprint = ([string]$fpOutput).Trim() }",
                "    }",
                "  }",
                "} catch { $fingerprint = $null }",
                "",
                "# ---- Hand the run its legs (#1071 D6a2) ----------------------------------",
                "# The run that started this wrapper named this file and reads it once the",
                "# wrapper returns: the fingerprint, then each leg's exit code and the line it",
                "# printed about what it replaced. The run records the deploy as one step,",
                "# the stamp in it; nothing here writes into the course.",
                "if ($fingerprint) {",
                $"  try {{ Add-Content -LiteralPath {legs} -Value (\"{ScheduledRunLegs.FingerprintKey}`t\" + $fingerprint) -Encoding utf8 }} catch {{ }}",
                "}",
                "# ---- Build first, when something asks for it (#799) ----------------------",
                "# A scheduled deploy had NO build step at all once: it published whatever",
                "# happened to be in the builds folder, however old. Then it built",
                "# unconditionally, every night. Since Russell's ruling of 2026-11-13 it",
                "# follows #768 like every other way of deploying: it asks the shared",
                "# Python (the reader deploy.ps1 and deploy.py ask, not a third copy in",
                "# shell) whether anything changed since the build that made the site,",
                "# in the same order of reasons - a preview's site first, then the",
                "# toolchain, then the pages and the clock - and builds only when the",
                "# answer is not a plain 'reuse'. ANY failure of the question builds: a",
                "# needless build costs a minute overnight, a reused stale one publishes",
                "# last week's site and says it succeeded. A section with no front page",
                "# is built without asking. The build writes the trail line 'site built",
                "# again before deploying' with its reason, once; deploy.ps1 then asks",
                "# for itself, finds the build current and writes nothing.",
                "#",
                "# A night that reuses the last build runs no build, so it captures no",
                "# folder findings: the record an earlier build left still describes",
                "# the site being deployed, and stays. --build-only, when it runs, also",
                "# stops any preview still serving this section; a preview's site always",
                "# answers 'preview', so it is never reused.",
                // Where the launchers build, as Enter-NativeRuntime computes it: the REAL
                // LOCALAPPDATA at run time, never AppDataRoot (#664: the launchers are not
                // told about --state-dir), so the question reads the site deploy.ps1 sends.
                $"$buildsRoot = Join-Path $env:LOCALAPPDATA {PsQuote(Path.Combine("Plantoir", "builds", FolderContainers.FolderIdentifier(workingFolder)))}",
                $"$sectionDir = Join-Path $buildsRoot {PsQuote(Path.Combine(courseCode, "section" + section))}",
                "$buildReason = 'toolchain'",
                "if (-not (Test-Path -LiteralPath (Join-Path $sectionDir 'public\\index.html'))) {",
                $"  $buildReason = {PsQuote(BuildFreshness.ReasonNeverBuilt)}",
                "} elseif ($pythonExe -and $scriptsDir -and (Test-Path -LiteralPath $pythonExe)) {",
                "  $whyCheck = @'",
            });
            lines.AddRange(BuildBeforeDeployingQuestion.PythonLines);
            lines.AddRange(new[]
            {
                "'@",
                // The variables the reader needs to name THIS toolchain exactly
                // as the launchers do (Enter-NativeRuntime: .toolchain when it
                // has scripts, else the working folder; the id remembered under
                // the builds root), set for the question and put back after it.
                "  $askBase = Split-Path -Parent $scriptsDir",
                "  $askNames = @('PLANTOIR_SCRIPTS_DIR', 'PLANTOIR_SUPPORT_DIR', 'PLANTOIR_CONTRACTS_DIR', 'PLANTOIR_QUARTZ_DIR', 'PLANTOIR_BUILD_ROOT', 'PYTHONUTF8')",
                "  $askSaved = @{}",
                "  foreach ($askName in $askNames) { $askSaved[$askName] = [Environment]::GetEnvironmentVariable($askName) }",
                "  try {",
                "    $env:PLANTOIR_SCRIPTS_DIR = $scriptsDir",
                "    $env:PLANTOIR_SUPPORT_DIR = Join-Path $askBase 'support'",
                "    $env:PLANTOIR_CONTRACTS_DIR = Join-Path $askBase 'contracts'",
                "    $env:PLANTOIR_QUARTZ_DIR = Join-Path $nativeRuntime 'quartz'",
                "    $env:PLANTOIR_BUILD_ROOT = $buildsRoot",
                "    $env:PYTHONUTF8 = '1'",
                "    $global:LASTEXITCODE = 1",
                $"    $whyAnswer = (& $pythonExe -c $whyCheck $scriptsDir {PsQuote(courseDirectory)} $sectionDir) -join ''",
                "    if ($LASTEXITCODE -eq 0) {",
                "      $whyAnswer = $whyAnswer.Trim()",
                "      if ($whyAnswer -ceq 'reuse') { $buildReason = $null }",
                $"      elseif (@({string.Join(", ", BuildBeforeDeployingQuestion.Reasons.Select(PsQuote))}) -ccontains $whyAnswer) {{ $buildReason = $whyAnswer }}",
                "    }",
                "  } catch { $buildReason = 'toolchain' } finally {",
                "    foreach ($askName in $askNames) { [Environment]::SetEnvironmentVariable($askName, $askSaved[$askName]) }",
                "  }",
                "}",
                "",
                "#",
                "# The build's output is CAPTURED, because the folder checks run inside it",
                "# and print PLANTOIR_HEALTH: lines that nothing would otherwise read: this",
                "# runs with the app closed, so the console they go to is gone by morning.",
                "# Per run, into a file deleted immediately afterwards — the mac reads its",
                "# findings out of a launchd log opened with O_APPEND and had to record the",
                "# log's SIZE beforehand to avoid re-finding last week's markers every",
                "# night. A per-run capture cannot have that bug at all.",
                "#",
                "# If the capture cannot be set up, the build runs plainly. Losing the",
                "# findings is a pity; losing the publish is not acceptable.",
                "$healthDir = $null",
                "$buildLog = $null",
                "$buildErrLog = $null",
                "try {",
                $"  $healthDir = {StateDirExpression(Path.Combine("scheduled", "folder-problems"))}",
                "  New-Item -ItemType Directory -Force -Path $healthDir | Out-Null",
                $"  $buildLog = Join-Path $healthDir ({PsQuote(SafeName(taskName))} + '-' + [Guid]::NewGuid().ToString('N') + '.log')",
                "} catch { $healthDir = $null; $buildLog = $null }",
                "",
                "# Redirected by the OPERATING SYSTEM, into a child process — never",
                "# through a PowerShell pipeline. `preview.ps1` sets",
                "# $ErrorActionPreference = 'Stop', and in Windows PowerShell 5.1 merging a",
                "# native command's stderr into the pipeline (`2>&1`, `*>&1`, even",
                "# `2>$null`) turns the first stderr LINE into a TERMINATING",
                "# NativeCommandError that propagates out of the callee and kills this",
                "# wrapper with it: no exit code, no scan, no deploy, and nothing said.",
                "# The build inherits stderr to node and npm, and any Python traceback",
                "# lands there too — which is exactly the failing run whose findings",
                "# matter most. Measured on 5.1.26100: a piped callee died at its first",
                "# stderr line and took its caller with it, where the same callee run",
                "# plainly finished and returned 5.",
                "#",
                "# Start-Process also gives an exit code that does not depend on",
                "# $LASTEXITCODE surviving a pipeline. stdout and stderr must go to",
                "# DIFFERENT files (Start-Process refuses one file for both); the markers",
                "# are on stdout, and the error file is scanned too rather than assumed",
                "# empty.",
                "#",
                "# No build when the question said 'reuse': $buildExit is then 0 and no",
                "# capture file is made, so the scan below has nothing to read.",
                "$buildExitFromChild = $null",
                "if (-not $buildReason) {",
                "  $buildExitFromChild = 0",
                "} elseif ($buildLog) {",
                "  $buildErrLog = $buildLog + '.err'",
                // Built as a variable rather than continued across lines: a
                // backtick continuation in generated shell is one stray trailing
                // space away from silently splitting the command.
                // ONE STRING, with the quoting done here — not an ARRAY.
                // Start-Process joins an array with spaces and quotes nothing,
                // so a working folder whose name contains a space (every
                // Desktop folder, most OneDrive paths, and the machine this was
                // written on has one called "scheduled deploy test") is split
                // at the space and powershell.exe reports "Processing -File
                // 'C:\...\scheduled' failed because the file does not have a
                // '.ps1' extension". Measured: exit -196608, no build, no
                // findings, no deploy — every night, silently.
                "  $buildArgs = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"' + " +
                    $"{PsQuote(Path.Combine(workingFolder, "preview.ps1"))} + '\" \"' + {PsQuote(courseCode)} + '\" \"' + {PsQuote(section.ToString())} + '\" --build-only --non-interactive' + {PsQuote(reportArguments)}",
                "  $proc = Start-Process -FilePath 'powershell.exe' -ArgumentList $buildArgs -Wait -PassThru -NoNewWindow -RedirectStandardOutput $buildLog -RedirectStandardError $buildErrLog",
                "  $buildExitFromChild = $proc.ExitCode",
                "} else {",
                $"  & {PsQuote(Path.Combine(workingFolder, "preview.ps1"))} {PsQuote(courseCode)} {PsQuote(section.ToString())} --build-only --non-interactive{reportArgumentsPlainly}",
                "  $buildExitFromChild = $null",
                "}",
                "# Saved AT ONCE. Everything below runs commands of its own, and the guard",
                "# that decides whether anything is published must test THIS build's code.",
                "# The captured path takes it from the child process rather than from",
                "# $LASTEXITCODE, which is one fewer thing that has to survive.",
                "if ($null -ne $buildExitFromChild) { $buildExit = $buildExitFromChild } else { $buildExit = $LASTEXITCODE }",
                "",
                "# ---- What the build said about the folders --------------------------------",
                "# BEFORE the failure guard, deliberately. Since 2026-09-01 a section with no",
                "# index.md exits NON-ZERO from --build-only, and that is exactly the run",
                "# whose findings the teacher most needs in the morning: scanning after the",
                "# guard would say nothing about the one failure that explains itself.",
                "#",
                "# The lines are copied VERBATIM and parsed in C# with the same parser a live",
                "# build uses. No JSON is interpreted in shell.",
                "$folderNotOpened = ''",
                "if ($buildLog -and (Test-Path -LiteralPath $buildLog)) {",
                "  try {",
                $"    $healthFile = Join-Path $healthDir {PsQuote(HealthRecordName(courseCode, section, workingFolder))}",
                "    $scanned = @($buildLog)",
                "    if ($buildErrLog -and (Test-Path -LiteralPath $buildErrLog)) { $scanned += $buildErrLog }",
                "    # -Encoding UTF8 because OS-level redirection writes the child's own",
                "    # bytes with no BOM, and Select-String would otherwise read them as",
                "    # ANSI and mangle any non-ASCII inside a sentence.",
                "    # Every machine line the app writes on the trail when it reads this",
                "    # record (BuildMachineLines.ScheduledRecordMarkers, #660): the folder",
                "    # problems first, then the maps, My Progress, Swift, the pages dated,",
                "    # a How I Teach page kept off and a front page's title put right.",
                $"    $markers = @(Select-String -LiteralPath $scanned -SimpleMatch {string.Join(",", BuildMachineLines.ScheduledRecordMarkers.Select(PsQuote))} -Encoding UTF8 | ForEach-Object {{ $_.Line }})",
                "    if ($markers.Count -gt 0) {",
                "      Set-Content -LiteralPath $healthFile -Value $markers -Encoding utf8",
                "    } else {",
                "      # Nothing wrong this time: clear anything an earlier run left, so a",
                "      # problem the teacher has since put right stops being reported.",
                "      Remove-Item -LiteralPath $healthFile -Force -ErrorAction SilentlyContinue",
                "    }",
                "  } catch { }",
                // #870: the folder the build could not open, for the record's fifth line.
                "  try {",
                "    $folderScanned = @($buildLog)",
                "    if ($buildErrLog -and (Test-Path -LiteralPath $buildErrLog)) { $folderScanned += $buildErrLog }",
                $"    $folderLines = @(Select-String -LiteralPath $folderScanned -SimpleMatch {PsQuote(CourseFolderNotOpened.Marker)} -Encoding UTF8 | ForEach-Object {{ $_.Line }})",
                "    if ($folderLines.Count -gt 0) { $folderNotOpened = [string]$folderLines[-1] }",
                "  } catch { }",
                // #1071 D6b: the build's report line, handed to the run with
                // the legs; the run checks the file against it and plans the
                // report last into the deploy's one step.
                "  try {",
                "    $reportScanned = @($buildLog)",
                "    if ($buildErrLog -and (Test-Path -LiteralPath $buildErrLog)) { $reportScanned += $buildErrLog }",
                $"    $reportLines = @(Select-String -LiteralPath $reportScanned -SimpleMatch {PsQuote(PreviewReportStep.MarkerPrefix)} -Encoding UTF8 | ForEach-Object {{ $_.Line }})",
                $"    if ($reportLines.Count -gt 0) {{ Add-Content -LiteralPath {legs} -Value (\"{ScheduledRunLegs.ReportKey}`t\" + $reportLines[-1]) -Encoding utf8 }}",
                "  } catch { }",
                $"  Add-RunLog ({PsQuote($"{courseCode}/{section}, build, exit ")} + $buildExit) @($buildLog, $buildErrLog)",
                "  Remove-Item -LiteralPath $buildLog -Force -ErrorAction SilentlyContinue",
                "  if ($buildErrLog) { Remove-Item -LiteralPath $buildErrLog -Force -ErrorAction SilentlyContinue }",
                "}",
                "",
                "# A build that stopped is a publish that never started, and the teacher",
                "# hears about it for the same reason they hear about a publish that",
                "# stopped: nothing else will tell them. Exit 3 is preview.ps1's refusal —",
                "# it asked something and nobody was here — and is told apart from an",
                "# ordinary build failure because the two need different sentences: one",
                "# has a question to answer, the other has something to look at.",
                "#",
                "# Neither names a destination, because none was reached (#137, #297).",
                "# ANY code but 3 is a build that did not finish - never only 1: a",
                "# launcher that could not be run at all exits with another code.",
                "if ($buildExit -eq 3) {",
                $"  Write-Outcome {PsQuote(ScheduledPublishOutcome.Word(ScheduledPublishOutcome.Kind.BuildNeededAnAnswer))} ''",
                "  Write-Host 'Building this section needed an answer, so nothing was deployed.'",
                "  exit 1",
                "} elseif ($buildExit -ne 0) {",
                $"  Write-Outcome {PsQuote(ScheduledPublishOutcome.Word(ScheduledPublishOutcome.Kind.BuildDidNotFinish))} '' $folderNotOpened",
                "  Write-Host 'Could not build this section, so nothing was deployed.'",
                "  exit 1",
                "}",
                "",
                "# The build went through: one line on the trail, with WHY (#799,",
                "# activityTrail.mustRecord -> 'site built again before deploying'),",
                "# written by the code that ran the build. Never for a build that failed",
                "# or needed an answer (both exited above), and never for a reuse.",
                "if ($buildReason) {",
                "  $builtWords = @{",
                $"    {PsQuote(BuildFreshness.ReasonNeverBuilt)} = {BuildBeforeDeployingQuestion.TrailLineExpression(courseCode, section, BuildFreshness.ReasonNeverBuilt)}",
            });
            foreach (string reason in BuildBeforeDeployingQuestion.Reasons)
                lines.Add($"    {PsQuote(reason)} = {BuildBeforeDeployingQuestion.TrailLineExpression(courseCode, section, reason)}");
            lines.AddRange(new[]
            {
                "  }",
                "  Write-TrailLine $builtWords[$buildReason]",
                "}",
                "",
                "# ---- Deploy to every destination — un-chained, on purpose ---------------",
                "$allSucceeded = $true",
                // Whether anything has already been recorded about this run.
                // Kept across the whole loop so the record survives a later
                // destination succeeding, and so the FIRST destination that
                // stopped is the one reported — across both kinds of stopping,
                // not one flag each. A course can publish to several places and
                // only one may have gone wrong; overwriting would tell the
                // teacher about the last thing that went wrong rather than the
                // first.
                "$alreadyRecorded = $false",
            });

            for (int legIndex = 0; legIndex < destinations.Count; legIndex++)
            {
                var destination = destinations[legIndex];
                // `unattended: true` is what puts --non-interactive on this
                // line, and asking DeployCommand for it is the point: the flag
                // used to be appended here as text, which made this a SECOND
                // place that had to agree with app-rules.json ->
                // deployArguments about where in the argument list it goes. The
                // contract now carries the scheduled shape as its own cases,
                // and one function answers them.
                //
                // Without the flag this line is the whole defect: deploy.py's
                // site-name prompt either blocks for ever (measured at 45
                // minutes) or takes its default silently and publishes the
                // teacher's site to an address nobody chose.
                // A folder leg or a GitHub Pages leg keeps what it replaces in the
                // place the run made for it (#1071 D6b, D2b's keepReplacedIn; #669).
                string? keptPlace = UndoDeployRecord.KeepsWhatItReplaces(destination.Type) && legIndex < keptPlaces.Count ? keptPlaces[legIndex] : null;
                var arguments = DeployCommand.Arguments(
                    courseCode, section, destination, cloudflareAccountID, unattended: true, keepReplacedIn: keptPlace,
                    // The run's ONE report file (#1097): a rebuild the leg makes
                    // for itself writes it again, whole, in the build's place.
                    reportFile: buildReportPath);
                string quotedArgs = string.Join(" ", arguments.Select(PsQuote));

                // EVERY leg CAPTURED, the build leg's way (#395; #1071 D6a2):
                // Start-Process with OS-level redirection, never a pipeline
                // (see the build leg's comment: a 5.1 pipeline turns a stderr
                // line into a terminating error). Each leg's
                // PLANTOIR_DEPLOY_REPLACED: line goes to the run's file after
                // its leg line. deploy.py also prints PLANTOIR_CLOUDFLARE_REMADE:
                // when it had to make the section's Cloudflare project again,
                // and with the app closed nothing else would read it: those
                // lines are APPENDED to the section's record, which
                // ScheduledHealthFindings reads into the trail's 'cloudflare
                // project made again', with the Cloudflare token's end date
                // (PLANTOIR_TOKEN_ENDS:, #921). If the capture cannot be set up, the
                // leg runs plainly and hands over only its exit code.
                //
                // Each argument quoted the way powershell.exe -File reads it
                // back (ScriptRunner.QuotedArgument, #749), never only wrapped
                // in quotes: a folder saved as E:\ or C:\Sites\pub one\ would
                // escape its own closing quote and the leg would fail every
                // night (the review of D6a2, M1).
                string commandLineArgs = string.Join(" ", arguments.Select(ScriptRunner.QuotedArgument));
                lines.Add("$replaced = @()");
                lines.Add("$legReport = @()");
                lines.Add("if ($healthDir) {");
                lines.Add($"  $deployLog = Join-Path $healthDir ({PsQuote(SafeName(taskName))} + '-deploy-' + [Guid]::NewGuid().ToString('N') + '.log')");
                lines.Add($"  $deployArgs = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"' + {PsQuote(launcherPath)} + '\" ' + {PsQuote(commandLineArgs)}");
                lines.Add("  $legProc = Start-Process -FilePath 'powershell.exe' -ArgumentList $deployArgs -Wait -PassThru -NoNewWindow -RedirectStandardOutput $deployLog -RedirectStandardError ($deployLog + '.err')");
                lines.Add("  $legExit = $legProc.ExitCode");
                if (destination.Type is "cloudflare_pages" or "github_pages")
                {
                    lines.Add("  try {");
                    lines.Add($"    $remadeRecord = Join-Path $healthDir {PsQuote(HealthRecordName(courseCode, section, workingFolder))}");
                    lines.Add($"    $remade = @(Select-String -LiteralPath @($deployLog, ($deployLog + '.err')) -SimpleMatch {PsQuote(CloudflareProjectRemade.Marker)},{PsQuote(DeployTokenEndReport.MarkerPrefix)} -Encoding UTF8 -ErrorAction SilentlyContinue | ForEach-Object {{ $_.Line }})");
                    lines.Add("    if ($remade.Count -gt 0) { Add-Content -LiteralPath $remadeRecord -Value $remade -Encoding utf8 }");
                    lines.Add("  } catch { }");
                }
                lines.Add($"  try {{ $replaced = @(Select-String -LiteralPath @($deployLog, ($deployLog + '.err')) -SimpleMatch {PsQuote(UndoDeployRecord.MarkerPrefix)} -Encoding UTF8 -ErrorAction SilentlyContinue | ForEach-Object {{ $_.Line }}) }} catch {{ }}");
                if (buildReportPath is not null)
                {
                    // What a rebuild the leg made for itself reported (#1097):
                    // its newest report line goes to the run after the build's,
                    // and the newest stands. Its dated, repaired, downloaded, site files,
                    // kept by Undo and diagrams lines join the section's record, each only once: the course is as the
                    // build found it, so the same line would be said twice.
                    lines.Add($"  try {{ $legReport = @(Select-String -LiteralPath $deployLog -SimpleMatch {PsQuote(PreviewReportStep.MarkerPrefix)} -Encoding UTF8 -ErrorAction SilentlyContinue | ForEach-Object {{ $_.Line }}) }} catch {{ }}");
                    lines.Add("  try {");
                    lines.Add($"    $legRecord = Join-Path $healthDir {PsQuote(HealthRecordName(courseCode, section, workingFolder))}");
                    lines.Add("    $alreadySaid = @()");
                    lines.Add("    if (Test-Path -LiteralPath $legRecord) { $alreadySaid = @(Get-Content -LiteralPath $legRecord -Encoding UTF8) }");
                    lines.Add($"    $legSaid = @(Select-String -LiteralPath $deployLog -SimpleMatch {PsQuote(PagesDatedByTheBuild.Marker)},{PsQuote(BuildRepairReport.Marker)},{PsQuote(KeptDownloadsReport.Marker)},{PsQuote(SiteFilesReport.Marker)},{PsQuote(KeptByUndoLeftOffReport.Marker)},{PsQuote(DiagramsNotSetUpReport.Marker)} -Encoding UTF8 -ErrorAction SilentlyContinue | ForEach-Object {{ $_.Line }} | Where-Object {{ $alreadySaid -cnotcontains $_ }} | Select-Object -Unique)");
                    lines.Add("    if ($legSaid.Count -gt 0) { Add-Content -LiteralPath $legRecord -Value $legSaid -Encoding utf8 }");
                    lines.Add("  } catch { }");
                }
                lines.Add($"  Add-RunLog ({PsQuote($"{courseCode}/{section}, deploy to {DeployCommand.DestinationDescription(destination)}, exit ")} + $legExit) @($deployLog, ($deployLog + '.err'))");
                lines.Add("  Remove-Item -LiteralPath $deployLog, ($deployLog + '.err') -Force -ErrorAction SilentlyContinue");
                lines.Add("} else {");
                lines.Add($"  & {PsQuote(launcherPath)} {quotedArgs}");
                lines.Add("  $legExit = $LASTEXITCODE");
                lines.Add("}");
                lines.Add($"try {{ Add-Content -LiteralPath {legs} -Value (@(\"{ScheduledRunLegs.LegKey}`t{legIndex}`t$legExit\") + $replaced) -Encoding utf8 }} catch {{ }}");
                // After the leg's own lines: a report line ends the leg being read (ScheduledRunLegs.Read).
                lines.Add($"if ($legReport.Count -gt 0) {{ try {{ Add-Content -LiteralPath {legs} -Value (\"{ScheduledRunLegs.ReportKey}`t\" + $legReport[-1]) -Encoding utf8 }} catch {{ }} }}");

                // Exit 3 is deploy.py's NEEDS_AN_ANSWER and means that alone.
                // Tested BEFORE the general non-zero branch, because it is also
                // non-zero: a run that needed an answer did not succeed either.
                //
                // Both branches record, and both are behind ONE
                // $alreadyRecorded flag rather than one flag each. That is what
                // makes "the first destination that stopped wins" true across
                // the two KINDS as well as within each: Netlify stopping for a
                // question and the folder leg then failing ordinarily must
                // leave the question, which is the thing the teacher can act
                // on, rather than the later and vaguer complaint.
                //
                // An ordinary failure was recorded NOWHERE until 2026-09-09, so
                // a revoked token overnight was exactly as silent as the bug
                // this whole feature was built to end. Russell's reasoning: the
                // SILENCE is the complaint, not the cause.
                string name = PsQuote(DeployCommand.DestinationDescription(destination));
                string question = PsQuote(
                    ScheduledPublishOutcome.Word(ScheduledPublishOutcome.Kind.NeededAnAnswer));
                string failure = PsQuote(
                    ScheduledPublishOutcome.Word(ScheduledPublishOutcome.Kind.DidNotFinish));

                lines.Add("if ($legExit -eq 3) {");
                lines.Add("  $allSucceeded = $false");
                lines.Add("  if (-not $alreadyRecorded) {");
                lines.Add("    $alreadyRecorded = $true");
                lines.Add($"    Write-Outcome {question} {name}");
                lines.Add("  }");
                lines.Add("} elseif ($legExit -ne 0) {");
                lines.Add("  $allSucceeded = $false");
                lines.Add("  if (-not $alreadyRecorded) {");
                lines.Add("    $alreadyRecorded = $true");
                lines.Add($"    Write-Outcome {failure} {name}");
                lines.Add("  }");
                lines.Add("}");
            }

            // A run that GOT THROUGH — every destination, exit zero — and only
            // AFTER every destination has run, replaces whatever an earlier
            // night left with the good news. One write rather than a delete
            // followed by a write: it is the same file, and there is no moment
            // in between where a section that published perfectly well has no
            // record at all.
            //
            // Two things were wrong here in turn before this, and both were the
            // same mistake made smaller. Clearing inside the LOOP meant a course
            // publishing to two places whose Netlify leg stopped for a question
            // and whose folder leg then succeeded had the note deleted by the
            // second leg, and the teacher was never told why the first did not
            // go out. Then clearing on "nothing needed an answer" meant an
            // ORDINARY failure cleared it too: Monday stops for a question and
            // leaves a note, Tuesday the token is revoked and every leg exits 1,
            // Monday's note is deleted, and the teacher was told about neither
            // night. $allSucceeded is the condition every sentence describing
            // this already used; the code has agreed with them since 2026-09-09.
            lines.Add("");
            lines.Add("if ($allSucceeded) {");
            lines.Add($"  Write-Outcome {PsQuote(ScheduledPublishOutcome.Word(ScheduledPublishOutcome.Kind.Succeeded))} ($destinationNames -join '|')");
            lines.Add("}");

            string scriptPath = WrapperScriptPath(taskName);
            File.WriteAllLines(scriptPath, lines, WrapperEncoding);
            return scriptPath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The wrapper's own <c>Add-RunLog</c> (#860, the #786 ruling: "The point
    /// of a log is to be able to see what happened after something occurred"):
    /// what each run's build and deploys printed, both streams, added to one
    /// log for the schedule, <c>Logs\&lt;task name&gt;.log</c>, which nothing
    /// removes. Until #860 the capture files were read for their marker lines
    /// and deleted, so nothing a run printed outlived it. The launchers' bytes
    /// are copied as they are (they write UTF-8), never read as text here, and
    /// a log that cannot be written never stops the deploy.
    /// </summary>
    private static IReadOnlyList<string> RunLogLines(string taskName) => new[]
    {
        "",
        "# ---- What each run printed is kept, one log per schedule (#860) ----------",
        "function Add-RunLog([string]$heading, [string[]]$captured) {",
        "  try {",
        $"    $runLog = {StateDirExpression(Path.Combine("Logs", SafeName(taskName) + ".log"))}",
        "    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($runLog)) | Out-Null",
        "    $at = [DateTime]::Now.ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)",
        "    $kept = [IO.FileStream]::new($runLog, [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite)",
        "    try {",
        "      $bytes = [Text.Encoding]::UTF8.GetBytes(\"`r`n==== $at $heading ====`r`n\")",
        "      $kept.Write($bytes, 0, $bytes.Length)",
        "      foreach ($file in $captured) {",
        "        if ($file -and (Test-Path -LiteralPath $file)) {",
        "          $bytes = [IO.File]::ReadAllBytes($file)",
        "          $kept.Write($bytes, 0, $bytes.Length)",
        "        }",
        "      }",
        "    } finally { $kept.Dispose() }",
        "  } catch { }",
        "}",
    };

    /// <summary>
    /// The arguments <see cref="ScheduledRun"/> hands <c>powershell.exe</c> to
    /// run the wrapper it has just written.
    ///
    /// <para><b>-NonInteractive is load-bearing, not tidiness.</b> Nobody is
    /// there to answer a question at 6 a.m. Without it, a `Read-Host` in
    /// anything the wrapper calls simply BLOCKS: the run sits at an invisible
    /// prompt until Task Scheduler's own limit (three days, by default), and
    /// the teacher's site is never updated and nothing says why. With it,
    /// `Read-Host` throws instead, the wrapper exits non-zero, and the run
    /// fails visibly.</para>
    ///
    /// <para>The question that made this real: <c>preview.ps1</c> asks
    /// "Continue anyway?" when the section is not listed in
    /// <c>course_config.json</c> — which is exactly the state a course is left
    /// in when one of its sections is archived while a scheduled deploy for
    /// that section still exists.</para>
    /// </summary>
    internal static IReadOnlyList<string> WrapperRunArguments(string scriptPath) =>
        ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath];

    /// <summary>
    /// What the wrapper calls the file it leaves this section's folder problems
    /// in, and what <see cref="ScheduledHealthFindings"/> looks for — and the
    /// name of the run's outcome record (<see cref="ScheduledPublishOutcome"/>),
    /// in its own directory.
    ///
    /// <para>One function rather than two matching string literals, because a
    /// mismatch between the writer and the reader fails in the quietest way
    /// available: the record would be written faithfully every night and read
    /// never, and everything else would look healthy.</para>
    ///
    /// <para><b>Keyed by the working folder too (#309).</b> Once two folders can
    /// each hold a deploy of ICS3U section 1, both runs would clear and write one
    /// record the same morning and erase each other's news:
    /// <c>ICS3U-section1.&lt;folder id&gt;.txt</c>, as the mac files its own.</para>
    /// </summary>
    /// <summary>
    /// The name of the environment variable that moves the wrapper's two
    /// run-time folders (#179). TEST-ONLY, and deliberately not called
    /// anything like <c>--state-dir</c>: the unit suite sets it on the CHILD
    /// powershell.exe it runs the wrapper in, so a test's folder-problem
    /// records and pending sentinels land in its own scratch folder instead of
    /// the teacher's real <c>%LOCALAPPDATA%\Plantoir\scheduled</c>.
    /// </summary>
    public const string TestStateDirVariable = "PLANTOIR_TEST_WRAPPER_STATE_DIR";

    /// <summary>
    /// The PowerShell expression for a folder under the wrapper's state root.
    /// The override is honoured ONLY when it points inside the temp folder, so
    /// a variable left set system-wide by accident cannot send a teacher's real
    /// 6 a.m. publish's records somewhere the app never looks; absent (or
    /// anywhere else), it is exactly the old <c>Join-Path $env:LOCALAPPDATA
    /// 'Plantoir\scheduled\…'</c>. Rejected: baking the paths at write time —
    /// cheaper, but then a teacher's wrapper is only right while the baked path
    /// stays right.
    /// </summary>
    internal static string StateDirExpression(string relative) =>
        $"$(if ($env:{TestStateDirVariable} -and $env:TEMP -and ([IO.Path]::GetFullPath($env:{TestStateDirVariable})).StartsWith([IO.Path]::GetFullPath($env:TEMP), [StringComparison]::OrdinalIgnoreCase)) " +
        $"{{ Join-Path $env:{TestStateDirVariable} {PsQuote(relative)} }} " +
        $"else {{ Join-Path $env:LOCALAPPDATA {PsQuote(Path.Combine("Plantoir", relative))} }})";

    public static string HealthRecordName(string courseCode, int sectionNumber, string workingFolder) =>
        RecordNameWithId(courseCode, sectionNumber, FolderContainers.FolderIdentifier(workingFolder));

    internal static string RecordNameWithId(string courseCode, int sectionNumber, string folderId) =>
        $"{SafeName(courseCode)}-section{sectionNumber}.{folderId}.txt";

    /// <summary>
    /// The folder-less name every record had before #309. A task set before the
    /// update still writes it; <see cref="ScheduledPublishOutcome"/> files such
    /// a record under its folder's name when it next sweeps.
    /// </summary>
    public static string OldHealthRecordName(string courseCode, int sectionNumber) =>
        $"{SafeName(courseCode)}-section{sectionNumber}.txt";

    internal static string SafeName(string taskName) =>
        new string(taskName.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());

    // ---- Cancelling -------------------------------------------------------------

    /// <summary>
    /// Remove one scheduled deploy, by the name it really has. Returns null on
    /// success. Also removes its job and wrapper — schtasks deleting the task
    /// does not delete a file it merely pointed at, and a leftover one is not
    /// runnable on its own so it is simply litter.
    /// </summary>
    internal static string? Cancel(ScheduledTask task) => CancelByName(task.Name);

    private static string? CancelByName(string taskName)
    {
        // The stand-in stands in for the WHOLE operation, not only for
        // schtasks, unless the test has moved the files somewhere of its own:
        // these paths resolve through AppDataRoot, which nothing redirects in a
        // test process, so without the guard a test driving Cancel would delete
        // a real teacher's job — and that damage is quieter than the one the
        // seam already prevents: the task survives with nothing to run. Found
        // by review, on a machine that had a real ICD2O wrapper sitting in that
        // folder while the suite ran.
        var (exitCode, output) = Run(["/Delete", "/F", "/TN", taskName]);
        ForgetTheList();
        if (exitCode != 0) return LastRemovalRefusal = output.Trim();
        if (SchtasksForTests is null || ScheduledDirectoryForTests is not null)
        {
            try { File.Delete(WrapperScriptPath(taskName)); } catch { }
            try { File.Delete(JobPath(taskName)); } catch { }
            try { File.Delete(BegunPath(taskName)); } catch { }
        }
        return null;
    }

    /// <summary>
    /// Turn off every scheduled deploy THIS working folder holds for a course
    /// — or for one section of it — asking the SCHEDULER what exists rather
    /// than the course's section list, because a section removed on an earlier
    /// build took its number out of the settings and left its task behind
    /// (<c>scheduledDeployCancellation.cases</c>, "remove a whole course").
    /// Another folder's deploy of the same code is never touched.
    /// </summary>
    /// <returns>The sections turned off, and the first refusal (null when every one went).</returns>
    public static (IReadOnlyList<int> TurnedOff, string? Problem) CancelFor(string workingFolder, string courseCode, int? section = null)
    {
        var turnedOff = new List<int>();
        foreach (var task in InFolder(workingFolder)
                     .Where(task => SameCode(task.CourseCode, courseCode))
                     .Where(task => section is null || task.Section == section)
                     .ToList())
        {
            if (Cancel(task) is { } problem) return (turnedOff, problem);
            if (!turnedOff.Contains(task.Section)) turnedOff.Add(task.Section);
        }
        turnedOff.Sort();
        return (turnedOff, null);
    }

    /// <summary>Whether a task by this exact name is registered.</summary>
    public static bool Exists(string taskName) => Run(["/Query", "/TN", taskName]).ExitCode == 0;

    // ---- For Undo (#899 Win-25): one task, read and written as it stands -------------

    /// <summary>
    /// The task's definition as Task Scheduler gives it now, or its words when
    /// it would not. Never the remembered list. One of Plantoir's own tasks
    /// (<see cref="NamePrefix"/>) is read first through Task Scheduler's COM
    /// interface, which hands back the UTF-16 text with no console between, so
    /// every letter is kept (#899 Win-30; <c>Lossless</c> true). When COM is
    /// not available the read is <c>/Query /TN /XML</c> through schtasks'
    /// pipe, which can change a letter (<c>Lossless</c> false: the caller
    /// checks it with <see cref="DefinitionCanBeTrusted"/>).
    /// </summary>
    internal static (bool Given, string Text, bool Lossless) DefinitionOf(string taskName)
    {
        if (taskName.StartsWith(NamePrefix, StringComparison.Ordinal) && DefinitionThroughCom(taskName) is { } lossless)
            return (true, lossless, true);
        var (exitCode, output, _) = RunApart(["/Query", "/TN", taskName, "/XML"], ConsoleCodePage());
        // The pipe ends each line CR CR LF where COM gives CR LF (step 0 item
        // 3): folded here, so a task read by either route compares the same.
        return (exitCode == 0, output.Replace("\r\r\n", "\r\n", StringComparison.Ordinal), false);
    }

    /// <summary>
    /// Task Scheduler's COM interface, late bound (<c>Schedule.Service</c>:
    /// <c>Connect()</c>, <c>GetFolder("\")</c>, <c>GetTask(name).Xml</c>), or
    /// null when it cannot give the task: not Windows, no such interface, the
    /// service not answering, no such task. Every COM object taken is released.
    /// </summary>
    private static string? DefinitionThroughCom(string taskName)
    {
        if (ComDefinitionForTests is { } stand_in) return stand_in(taskName);
        if (SchtasksApartForTests is not null || SchtasksForTests is not null) return null;
        if (!OperatingSystem.IsWindows()) return null;
        object? service = null;
        object? folder = null;
        object? task = null;
        try
        {
            if (Type.GetTypeFromProgID("Schedule.Service") is not { } type) return null;
            service = Activator.CreateInstance(type);
            if (service is null) return null;
            type.InvokeMember("Connect", System.Reflection.BindingFlags.InvokeMethod, null, service, []);
            folder = type.InvokeMember("GetFolder", System.Reflection.BindingFlags.InvokeMethod, null, service, ["\\"]);
            if (folder is null) return null;
            task = folder.GetType().InvokeMember("GetTask", System.Reflection.BindingFlags.InvokeMethod, null, folder, [taskName]);
            if (task is null) return null;
            return task.GetType().InvokeMember("Xml", System.Reflection.BindingFlags.GetProperty, null, task, null) as string;
        }
        catch (Exception) { return null; }   // any failure falls to the schtasks route
        finally
        {
            foreach (object? held in new[] { task, folder, service })
            {
                if (held is not null && System.Runtime.InteropServices.Marshal.IsComObject(held))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(held);
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    /// <summary>The code page of the console schtasks is given when it is started with no window: Windows' OEM code page.</summary>
    private static int ConsoleCodePage() => OperatingSystem.IsWindows() ? (int)GetOEMCP() : 65001;

    /// <summary>
    /// The encoding schtasks writes a definition in when its output goes to a
    /// pipe: the code page of the console it is given (measured, VM A,
    /// 2026-12-13: Windows' OEM code page, 437 there). A code page .NET cannot
    /// give is read as UTF-8, so any letter it holds is a replacement character.
    /// </summary>
    internal static System.Text.Encoding DefinitionEncoding(int codePage)
    {
        if (codePage == 65001) return new System.Text.UTF8Encoding(false);
        try
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            return System.Text.Encoding.GetEncoding(codePage);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return new System.Text.UTF8Encoding(false);
        }
    }

    /// <summary>
    /// Whether a definition read through schtasks' pipe can be held as the
    /// task's value (#899 Win-25): schtasks writes a letter outside its code
    /// page as a near letter (measured: an L for a barred L), which can leave
    /// a path all in ASCII letters, so text is trusted only when its program
    /// names a file that is there, and text holding a replacement character
    /// never is.
    /// </summary>
    internal static bool DefinitionCanBeTrusted(string definition)
    {
        foreach (char letter in definition)
        {
            if (letter == '\uFFFD') return false;
        }
        Match command = Regex.Match(definition, "<Command>([^<]*)</Command>");
        if (!command.Success) return false;
        string program = System.Net.WebUtility.HtmlDecode(command.Groups[1].Value).Trim().Trim('"');
        return program.Length > 0 && File.Exists(program);
    }

    /// <summary>
    /// Whether a task by this exact name is in Task Scheduler's list as it is
    /// now (asked afresh, never the two-second list), or null when the list
    /// could not be read.
    /// </summary>
    internal static bool? IsListedNow(string taskName)
    {
        var (exitCode, output) = Run(["/Query", "/FO", "CSV", "/NH"]);
        if (exitCode != 0) return null;
        foreach (string line in output.Split('\n'))
        {
            var fields = CsvFields(line.Trim());
            if (fields.Count < 1) continue;
            if (string.Equals(fields[0].TrimStart('\\'), taskName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Registers a task from these exact bytes, as <see cref="Schedule"/> does
    /// (a temporary XML file, <c>/Create /F /TN /XML</c>, the file deleted).
    /// Null on success, or Task Scheduler's own words.
    /// </summary>
    internal static string? RegisterExactly(string taskName, byte[] definitionFile)
    {
        string xmlPath = Path.Combine(Path.GetTempPath(), $"plantoir-task-{Guid.NewGuid():N}.xml");
        var (exitCode, output) = (1, "");
        try
        {
            File.WriteAllBytes(xmlPath, definitionFile);
            (exitCode, output) = Run(["/Create", "/F", "/TN", taskName, "/XML", xmlPath]);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { output = error.Message; }
        finally { try { File.Delete(xmlPath); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { } }
        ForgetTheList();
        LastRegistrationRefusal = exitCode == 0 ? null : output.Trim();
        return LastRegistrationRefusal;
    }

    /// <summary>
    /// <see cref="Cancel"/>'s removal, by name: the task first (null on
    /// success, or Task Scheduler's own words, nothing else touched), then its
    /// wrapper and its job, under the same guard. Writes no trail line.
    /// </summary>
    internal static string? RemoveByName(string taskName) => CancelByName(taskName);

    /// <summary>
    /// Writes a job file's exact bytes for <see cref="RegisterExactly"/>,
    /// keeping any job already there aside (the <c>.kept</c> copy <see cref="Schedule"/> keeps).
    /// </summary>
    internal static void WriteJobExactly(string taskName, byte[] job)
    {
        string jobPath = JobPath(taskName);
        Directory.CreateDirectory(ScheduledScriptsDirectory());
        if (File.Exists(jobPath)) File.Copy(jobPath, jobPath + ".kept", overwrite: true);
        File.WriteAllBytes(jobPath, job);
    }

    /// <summary>After a refused registration: the job written for it goes, and any job kept aside comes back.</summary>
    internal static void TakeTheJobBack(string taskName)
    {
        string jobPath = JobPath(taskName);
        PutBack(jobPath, jobPath + ".kept");
    }

    /// <summary>After an accepted registration: the job kept aside is no longer needed.</summary>
    internal static void ForgetTheKeptJob(string taskName)
    {
        try { File.Delete(JobPath(taskName) + ".kept"); } catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Stands in for <c>schtasks.exe</c>, so a test can drive scheduling
    /// without a real scheduled task.
    /// </summary>
    /// <remarks>
    /// <para><b>Not convenience — the alternative deletes a teacher's real
    /// publish.</b> <see cref="Cancel"/> runs <c>schtasks /Delete /F</c>
    /// against the real Task Scheduler, and the fixture course in this suite
    /// is ICS3U, which is a course a teacher plausibly has. A test that
    /// exercised the rollover's "turn off the scheduled publish" branch with
    /// no seam would silently remove whoever is running the suite's own
    /// overnight publish. The mac reached the same conclusion about
    /// <c>launchctl</c> and injects a runner for it.</para>
    ///
    /// <para>Process-wide, so anything setting it belongs in the
    /// <c>SharedActivityState</c> serialized collection and must put it back.</para>
    /// </remarks>
    internal static Func<IReadOnlyList<string>, (int ExitCode, string Output)>? SchtasksForTests
    {
        get => _schtasksForTests;
        set
        {
            _schtasksForTests = value;
            lock (ListGate) _listLastRead = [];   // another scheduler's list
            ForgetTheList();
        }
    }

    private static Func<IReadOnlyList<string>, (int ExitCode, string Output)>? _schtasksForTests;

    /// <summary>
    /// Called just before the REAL schtasks.exe runs. The unit suite sets it
    /// once (#285) to throw on anything that would register, change, run or
    /// delete a real task, so a test that forgot its <c>FakeScheduler</c>
    /// fails loudly instead of putting a task into the teacher's Task
    /// Scheduler. The source-scan tripwire cannot see a registration; this can.
    /// </summary>
    internal static Action<IReadOnlyList<string>>? RealSchtasksGuardForTests;

    /// <summary>
    /// For tests (#899 Win-30): stands in for Task Scheduler's COM read of one
    /// task's definition; null text is COM not available. While a schtasks
    /// stand-in is set and this is not, COM is not asked.
    /// </summary>
    internal static Func<string, string?>? ComDefinitionForTests;

    /// <summary>
    /// Stands in for <c>schtasks.exe</c> with its standard error apart (#899
    /// Win-25), so a test can give a warning on standard error with exit code 0.
    /// Wins over <see cref="SchtasksForTests"/> while set; the test puts it back.
    /// </summary>
    internal static Func<IReadOnlyList<string>, (int ExitCode, string Output, string Errors)>? SchtasksApartForTests;

    private static (int ExitCode, string Output) Run(IEnumerable<string> arguments)
    {
        var (exitCode, output, errors) = RunApart(arguments);
        return (exitCode, output + errors);
    }

    /// <summary>
    /// schtasks with its standard output and standard error kept apart. When
    /// <paramref name="outputCodePage"/> is given, standard output is decoded
    /// as that code page (<see cref="DefinitionEncoding"/>) rather than .NET's
    /// own choice.
    /// </summary>
    private static (int ExitCode, string Output, string Errors) RunApart(IEnumerable<string> arguments, int? outputCodePage = null)
    {
        if (SchtasksApartForTests is { } apart) return apart(arguments.ToList());
        if (SchtasksForTests is { } stand_in)
        {
            var (code, text) = stand_in(arguments.ToList());
            return (code, text, "");
        }
        RealSchtasksGuardForTests?.Invoke(arguments.ToList());

        var info = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (outputCodePage is { } codePage) info.StandardOutputEncoding = DefinitionEncoding(codePage);
        foreach (string argument in arguments) info.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(info);
            if (process is null) return (1, "schtasks could not be started.", "");
            var error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            string errors = error.Result;
            process.WaitForExit(30_000);
            return (process.ExitCode, output, errors);
        }
        catch (Exception error) { return (1, error.Message, ""); }
    }
}
