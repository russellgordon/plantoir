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

    /// <summary>The sidebar's Schedule Deploy: one step, made by <paramref name="madeBy"/>, on the working folder's own list.</summary>
    public static string? ScheduleDeployAsAStep(string workingFolder, string courseCode, int section, DateTime when,
                                          IReadOnlyList<CourseConfiguration.DeployDestination> promised, string madeBy) =>
        ScheduleDeployAsAStep(workingFolder, courseCode, section, when, promised,
                        new UndoActionStep(new UndoStepMaker(madeBy, "scheduleDeploy"), workingFolder, courseCode, section));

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
        byte[] definition = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(TaskXml(runner, taskName, when, token))];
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
