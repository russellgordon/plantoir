import Foundation

/// What a teacher reads when taking away a scheduled deploy (#987, Russell
/// 2026-11-18: "the verb for taking away a scheduled deploy is Remove, not
/// cancel"). Until then the command, the question and both of its buttons
/// said cancel, so backing out and going ahead shared a verb. Its question
/// went with #1091 (Round 37 number 9). Contract:
/// `shared-rules.json` → `scheduledDeployCancellation.removingOne`.
nonisolated enum ScheduledDeployRemovalWording {

    // MARK: - Stored properties

    /// Section ▸ Remove Scheduled Deploy, and the same item in a section's
    /// right-click menu. No ellipsis since #990 (Russell, 2026-11-20): "an
    /// ellipsis goes on a command only when more information must be
    /// provided". Since #1091 (Round 37 number 9) it asks nothing at all:
    /// it removes the schedule at once, and Edit > Undo brings it back.
    static let menuItem: String = "Remove Scheduled Deploy"

    /// Its icon in a row's menu, beside the clock of Change Deploy Time….
    static let menuSymbol: String = "clock.badge.xmark"
}
