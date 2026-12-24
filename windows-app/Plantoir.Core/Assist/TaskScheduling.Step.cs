using System.Text;
using Plantoir.Core.Models;
using Plantoir.Core.Scripting;
using Plantoir.Core.Undo;

namespace Plantoir.Core.Assist;

/// <summary>
/// Refused because another change to the course is still being made (#949 S6,
/// Round 18 number 3): the sentence as said, <c>waitAMoment</c> included.
/// </summary>
public sealed class DeployLaterRefusedForAnotherChangeException(string message) : InvalidOperationException(message);

public static partial class TaskScheduling
{
    // ---- Setting and cancelling as one step (#949 S6) ---------------------------

    /// <summary>The action Edit ▸ Undo names after Schedule Deploy…, and after an assistant's own set, replacing or not.</summary>
    public const string SetActionKey = "scheduleDeploy";

    /// <summary>The action Edit ▸ Undo names after Change Deploy Time… (#525, ruling 143).</summary>
    public const string ChangeActionKey = "changeDeployTime";

    /// <summary>The sidebar's Schedule Deploy or Change Deploy Time (<paramref name="actionKey"/>): one step, made by <paramref name="madeBy"/>, on the working folder's own list.</summary>
    public static string? ScheduleDeployAsAStep(string workingFolder, string courseCode, int section, DateTime when,
                                          IReadOnlyList<CourseConfiguration.DeployDestination> promised, string madeBy, string actionKey) =>
        ScheduleDeployAsAStep(workingFolder, courseCode, section, when, promised,
                        new UndoActionStep(new UndoStepMaker(madeBy, actionKey), workingFolder, courseCode, section));

    /// <summary>
    /// The set, made as <paramref name="step"/> (a test's list, or the
    /// workspace's): its one op is <c>external</c> <c>scheduledDeploy:&lt;task
    /// name&gt;</c>, from not set (or the earlier task, a replace) to the new
    /// task, and the op's write (<see cref="UndoScheduledDeployPlaces"/>) writes
    /// the job and registers the task. Refused: no step, no job file.
    /// </summary>
    internal static string? ScheduleDeployAsAStep(string workingFolder, string courseCode, int section, DateTime when,
                                                  IReadOnlyList<CourseConfiguration.DeployDestination> promised, UndoActionStep step)
    {
        if (WhyItCannotBeSet(workingFolder, courseCode, section, when) is { } cannot) return cannot;
        string runner = RunnerExecutable()!;

        string taskName = NameFor(courseCode, section, workingFolder);
        var existing = For(workingFolder, courseCode, section);
        // Read BEFORE anything is written (#261), as Schedule does.
        var replacing = WhatSchedulingReplaces(workingFolder, courseCode, section);
        DateTime? replacedMoment = replacing is null ? null : MomentOf(replacing);

        string token = Guid.NewGuid().ToString("N");
        var job = new ScheduledRun.Job(taskName, workingFolder, courseCode, section,
            new DateTimeOffset(when).ToUniversalTime(),
            promised.Select(DeployCommand.DestinationDescription).ToList(),
            token);
        byte[] jobBytes = Encoding.UTF8.GetBytes(ScheduledRun.WriteJob(job));
        var (definition, refusedAtTheReading) = AsTaskSchedulerGivesItBack(taskName, runner, when, token, courseCode, section);
        if (refusedAtTheReading is { } refusedFirst)
        {
            ForgetTheList();
            return CouldNotBeSet(courseCode, section, when, replacing, replacedMoment, $"Windows would not accept the scheduled task: {refusedFirst}");
        }
        string target = UndoScheduledDeployPlaces.Family + taskName;
        UndoExternalReading before = new UndoScheduledDeployPlaces().Read(target);
        var after = new UndoJson.Members(new Dictionary<string, UndoJson>(StringComparer.Ordinal)
        {
            ["xml"] = new UndoJson.Text(Convert.ToBase64String(definition)),
            ["job"] = new UndoJson.Text(Convert.ToBase64String(jobBytes)),
        });
        step.SetExternal(target, before.NotSet ? null : before.Value, after);

        LastRegistrationRefusal = null;
        try
        {
            step.Make();
        }
        catch (UndoStepAnotherChangeException another)
        {
            throw new DeployLaterRefusedForAnotherChangeException(
                RefusedForAnotherChange.Said(RefusedForAnotherChange.DeployLaterSet(section, courseCode, another.ListIsBusy)));
        }
        catch (IOException error)
        {
            ForgetTheList();
            return LastRegistrationRefusal is { } refused
                ? CouldNotBeSet(courseCode, section, when, replacing, replacedMoment, $"Windows would not accept the scheduled task: {refused}")
                : CouldNotBeSet(courseCode, section, when, replacing, replacedMoment, $"The scheduled deploy could not be written down: {error.Message}");
        }

        // Set before #309 under the old name: retired now that the new one stands, as Schedule does.
        if (existing is { } old && old.Name != taskName) Cancel(old);
        if (replacedMoment is { } was && !SameMinute(was, when))
            ActivityTrail.Note(ActivityTrail.Event.ScheduledDeployReplaced,
                $"replaced the deploy set for {Stamp(was)} with one set for {Stamp(when)}", courseCode, section);
        ForgetTheList();
        return null;
    }

    /// <summary>The sidebar's Remove: one step, made by <paramref name="madeBy"/>. Null when done, or nothing to cancel; else Task Scheduler's words.</summary>
    public static string? CancelScheduledDeployAsAStep(string workingFolder, string courseCode, int section, string madeBy) =>
        CancelScheduledDeployAsAStep(workingFolder, courseCode, section,
                                     new UndoActionStep(new UndoStepMaker(madeBy, "cancelScheduledDeploy"), workingFolder, courseCode, section));

    /// <summary>
    /// The sidebar's Remove, telling whose refusal it was (Round 38 number 5 of
    /// 2026-12-12-RULINGS-pm, 2026-12-18): <paramref name="byTaskScheduler"/>
    /// is true only when Task Scheduler itself turned the removal down, false
    /// when Plantoir's own Undo list did (or nothing was refused).
    /// </summary>
    public static string? CancelScheduledDeployAsAStep(string workingFolder, string courseCode, int section, string madeBy, out bool byTaskScheduler) =>
        CancelScheduledDeployAsAStep(workingFolder, courseCode, section,
                                     new UndoActionStep(new UndoStepMaker(madeBy, "cancelScheduledDeploy"), workingFolder, courseCode, section),
                                     out byTaskScheduler);

    /// <summary>The cancel made as <paramref name="step"/>, telling whose refusal it was.</summary>
    internal static string? CancelScheduledDeployAsAStep(string workingFolder, string courseCode, int section, UndoActionStep step, out bool byTaskScheduler)
    {
        string? problem = CancelScheduledDeployAsAStep(workingFolder, courseCode, section, step);
        // LastRemovalRefusal is thread-static, cleared and set on this thread by
        // the cancel just made: still there only when Task Scheduler refused.
        byTaskScheduler = problem is not null && LastRemovalRefusal is not null;
        return problem;
    }

    /// <summary>
    /// Round 38 number 5: a removal Task Scheduler turned down says so
    /// ("Windows would not remove the scheduled task: …"); one Plantoir's own
    /// Undo list turned down opens with the Mac's words (ScheduledDeploy.swift's
    /// cancel), "The scheduled deploy could not be removed: …".
    /// </summary>
    public static string RemovalRefusedSentence(string problem, bool byTaskScheduler) =>
        byTaskScheduler ? $"Windows would not remove the scheduled task: {problem}"
                        : $"The scheduled deploy could not be removed: {problem}";

    /// <summary>
    /// The cancel, made as <paramref name="step"/>: one op per task this
    /// working folder has for the section, from its value to not set; the op's
    /// write removes the task, then its job. Nothing set: no step.
    /// </summary>
    internal static string? CancelScheduledDeployAsAStep(string workingFolder, string courseCode, int section, UndoActionStep step)
    {
        var tasks = InFolder(workingFolder)
            .Where(task => SameCode(task.CourseCode, courseCode) && task.Section == section)
            .ToList();
        if (tasks.Count == 0) return null;
        var places = new UndoScheduledDeployPlaces();
        foreach (var task in tasks)
        {
            string target = UndoScheduledDeployPlaces.Family + task.Name;
            step.SetExternal(target, places.Read(target).Value, null);
        }

        LastRemovalRefusal = null;
        try
        {
            step.Make();
        }
        catch (UndoStepAnotherChangeException another)
        {
            throw new DeployLaterRefusedForAnotherChangeException(
                RefusedForAnotherChange.Said(RefusedForAnotherChange.DeployLaterCancelled(section, courseCode, another.ListIsBusy)));
        }
        catch (IOException error)
        {
            ForgetTheList();
            return LastRemovalRefusal ?? error.Message;
        }
        ForgetTheList();
        return null;
    }

    /// <summary>
    /// The definition as Task Scheduler gives it back once registered (#949
    /// S6b): measured on VM A, 2026-12-18, it is never the text registered
    /// (its own RegistrationInfo naming the task, elements re-laid and
    /// re-indented, defaults dropped, the user as a SID), and what it gives
    /// back, registered again, is given back unchanged. So the step's after is
    /// that form, and Undo's "changed since" compares like with like: the text
    /// is registered once under a reading name of its own (never the task's,
    /// which may hold the earlier task of a replace), read back, and removed;
    /// the name in its URI becomes the task's. The reading carries a throwaway
    /// token of its own (S6 fix round), swapped for the job's in the read-back
    /// as the URI is: a reading task left behind runs no deploy (ruling 8's
    /// token check). Refused: Task Scheduler's words, nothing else written.
    /// Not readable back: the text as written.
    /// </summary>
    private static (byte[] File, string? Refused) AsTaskSchedulerGivesItBack(string taskName, string runner, DateTime when, string token,
                                                                             string courseCode, int section)
    {
        string written = TaskXml(runner, taskName, when, token);
        string reading = $"{NamePrefix}reading {Guid.NewGuid():N}";
        string readingToken = Guid.NewGuid().ToString("N");
        if (RegisterExactly(reading, AsAFile(TaskXml(runner, taskName, when, readingToken))) is { } refused) return (AsAFile(written), refused);
        try
        {
            var (given, text, lossless) = DefinitionOf(reading);
            if (!given || (!lossless && !DefinitionCanBeTrusted(text))) return (AsAFile(written), null);
            string asRead = $"<URI>\\{System.Security.SecurityElement.Escape(reading)}</URI>";
            string asTheTask = $"<URI>\\{System.Security.SecurityElement.Escape(taskName)}</URI>";
            string asTheJob = text.Replace(asRead, asTheTask, StringComparison.Ordinal)
                                  .Replace(readingToken, token, StringComparison.Ordinal);
            return (AsAFile(asTheJob), null);
        }
        finally
        {
            if (RemoveByName(reading) is { } notRemoved)
                ActivityTrail.Note(ActivityTrail.Event.ActionMetAnError,
                    $"setting a deploy for later met an error removing the task it read the definition through, {reading}: {notRemoved}. " +
                    "Its token is not the job's, so it runs no deploy.", courseCode, section);
        }
    }

    /// <summary>A definition as the file that registers it: UTF-16 with its byte-order mark.</summary>
    private static byte[] AsAFile(string text) => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];

    /// <summary>Schedule's two refusals before anything is read: no launcher, or no program of its own.</summary>
    private static string? WhyItCannotBeSet(string workingFolder, string courseCode, int section, DateTime when)
    {
        // The sentence names no file and no folder (#928 item 9).
        if (!File.Exists(Path.Combine(workingFolder, "deploy.ps1")))
            return CouldNotBeSet(courseCode, section, when, null, null, NothingToSchedule);
        if (RunnerExecutable() is null)
            return CouldNotBeSet(courseCode, section, when, null, null,
                "Plantoir could not find its own program on this computer, so it cannot deploy later on its own. " +
                "Deploy this section yourself instead.");
        return null;
    }

    /// <summary>Task Scheduler's words for the last registration this thread had refused (the op's write keeps none the step can read).</summary>
    [ThreadStatic] private static string? LastRegistrationRefusal;

    /// <summary>Task Scheduler's words for the last removal this thread had refused.</summary>
    [ThreadStatic] private static string? LastRemovalRefusal;
}
