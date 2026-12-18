namespace Plantoir.Core.Models;

/// <summary>
/// What a teacher reads when taking away a scheduled deploy (#987, Russell
/// 2026-11-18: "the verb for taking away a scheduled deploy is Remove, not
/// cancel"; <c>shared-rules.json</c> → <c>scheduledDeployCancellation.removingOne</c>,
/// the mac's <c>ScheduledDeployRemovalWording</c>). It asks nothing first
/// since Round 37 number 9 (2026-12-17): the removal is one Undo step.
/// </summary>
public static class ScheduledDeployRemovalWording
{
    /// <summary>
    /// Section ▸ Remove Scheduled Deploy, and the same item in a section's
    /// right-click menu. No ellipsis since #990 (Russell, 2026-11-20): it asks for
    /// nothing more, and an ellipsis goes on a command only when
    /// more information must be provided.
    /// </summary>
    public const string MenuItem = "Remove Scheduled Deploy";
}
