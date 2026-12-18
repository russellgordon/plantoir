using Plantoir.Core.Models;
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

    /// <summary>The set, made as <paramref name="step"/> (a test's list, or the workspace's).</summary>
    internal static string? ScheduleDeployAsAStep(string workingFolder, string courseCode, int section, DateTime when,
                                            IReadOnlyList<CourseConfiguration.DeployDestination> promised, UndoActionStep step) =>
        Schedule(workingFolder, courseCode, section, when, promised);

    /// <summary>The sidebar's Remove: one step, made by <paramref name="madeBy"/>. Null when done, or nothing to cancel.</summary>
    public static string? CancelScheduledDeployAsAStep(string workingFolder, string courseCode, int section, string madeBy) =>
        CancelScheduledDeployAsAStep(workingFolder, courseCode, section,
                      new UndoActionStep(new UndoStepMaker(madeBy, "cancelScheduledDeploy"), workingFolder, courseCode, section));

    /// <summary>The cancel, made as <paramref name="step"/>.</summary>
    internal static string? CancelScheduledDeployAsAStep(string workingFolder, string courseCode, int section, UndoActionStep step)
    {
        if (For(workingFolder, courseCode, section) is not { } task) return null;
        return Cancel(task);
    }
}
