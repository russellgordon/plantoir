import AppKit
import SwiftUI

/// Every message Plantoir says in a system alert, and whether it shows the
/// caution triangle (rulings 219 and 221): `contracts/shared-rules.json` →
/// `problemMessages`, one case for each row. Every one shows Plantoir's icon.
///
/// Apple, Alerts: "Use a caution symbol sparingly… Use the symbol only when
/// extra attention is really needed, as when confirming an action that might
/// result in unexpected loss of data."
///
/// This file is the one place that gives an alert its look. An `NSAlert`
/// takes `wearLook(of:)`; a SwiftUI alert is followed by `alertLook(_:)`.
/// `AlertLookTests` finds an alert in the source that has neither.
nonisolated enum ProblemMessage: String, CaseIterable, Sendable {

    case quitWhileWorkIsUnderWay
    case quitWhileAPasswordIsChanging
    case deleteTheNewWebsiteToo
    case newWebsiteWasNotDeleted
    case closeObsidianBeforeUndoOrRedo
    case undoOrRedoCouldNotGoAhead
    case updateWaitsForWork
    case updateNeedsAnAdministrator
    case sendAReport
    case reportIsSaved
    case nothingToReportYet
    case reportCouldNotBeSaved
    case keptPageIsGone
    case backupsCloseToTheirLimit
    case closeObsidianAndRemoveCourse
    case deployAfterAnUndo
    case deleteABackupForGood
    case deleteAnArchiveForGood
    case backUpFailed
    case courseWasRestored
    case sectionWasRestored
    case sectionCameBackFromArchived
    case courseOrSectionNotRestored
    case restoreDidNotFinish
    case folderInTheWayOfARestore
    case backupCouldNotBeOpened
    case backupsNotDeleted
    case archiveNotDeleted
    case couldNotRestore
    case couldNotRemove
    case scheduledDeployNotChanged
    case claudeDidNotOpen
    case codexDidNotOpen
    case copilotDidNotOpen
    case reviseWithCannotStart
    case sectionNotAdded
    case closeObsidianAndRename
    case couldNotRename
    case renameChangedAScheduledDeploy
    case folderCouldNotBeOpened
    case commandNeedsTheFolder
    case coursePagesAreLocked
    case obsidianAddOnsOffer
    case reopenObsidian
    case closeObsidianToOpen
    case couldNotOpenInObsidian
    case settingNotChanged
    case earlierRestoreNotTidied
    case todaysClassQuestion
    case frontPageNotChanged
    case anotherChangeReachedTheFrontPage
    case previewDidNotAppear
    case cannotPreviewYet
    case cannotDeployYet
    case whatARepairDid
    case deployedFolderNotOpened
    case circuitNotSaved
    case anotherChangeReachedAPage
    case anotherProgramsVersionWasKept
    case changeNotSaved
    case frontPageStillShows
    case changeOnlyPartlyMade
    case materialsCouldNotBeCopied
    case materialsCouldNotBePutBack
    case backupStoppedAChange
    case anotherChangeIsStillBeingMade
    case sectionNotRolledOver
    case unitWordNotRenamed
    case classDatesSavedAndAnEarlierFileKept
    case fixWithDidNotOpen
    case fixWithCannotStart
    case referenceGroupsNotChanged
    case planAssistantDidNotOpen
    case planAssistantCannotStart
    case planPageNotOpenedInBrowser
    case shareCouldNotStart
    case courseSettingsNotSaved
    case stopADeployOrShare
    case replaceStoppedByAFullDisk

    // MARK: - Computed properties

    /// Whether the alert shows the caution triangle: something of the
    /// teacher's could be lost, and no ruling says it shows none.
    var isCritical: Bool {
        switch self {
        case .deleteTheNewWebsiteToo:
            return true
        default:
            return false
        }
    }

    /// The style for an `NSAlert`. `warning` is the system's own default and
    /// looks the same as `informational`.
    var alertStyle: NSAlert.Style {
        if isCritical {
            return NSAlert.Style.critical
        }
        return NSAlert.Style.warning
    }
}

extension NSAlert {

    // MARK: - Functions

    /// Gives this alert the look its message has in the contract. The system
    /// draws the icon by itself only on an alert that stands alone, so it is
    /// set for one that is put on a window.
    func wearLook(of message: ProblemMessage) {
        alertStyle = message.alertStyle
        icon = NSApp.applicationIconImage
    }
}

extension View {

    // MARK: - Functions

    /// Names the message, or messages, of the SwiftUI alert just before this
    /// line, and gives it their look. Messages that share an alert are all
    /// critical or none is.
    ///
    /// Both modifiers reach EVERY dialog presented within the view they are
    /// on. For the icon that does no harm: every alert has the same one. The
    /// severity is applied only for a critical message, and a critical
    /// message's alert stands on a view of its own (as `MainWindowView`'s
    /// `offerHost` does), never on a chain with others. The severity alone
    /// would show the triangle without the icon.
    @ViewBuilder
    func alertLook(_ messages: ProblemMessage...) -> some View {
        if AlertLook.isCritical(messages) {
            dialogIcon(AlertLook.icon)
                .dialogSeverity(DialogSeverity.critical)
        } else {
            dialogIcon(AlertLook.icon)
        }
    }
}

/// The look of an alert that says any one of several messages.
nonisolated enum AlertLook {

    // MARK: - Computed properties

    /// Plantoir's icon. macOS shows it by itself only on an alert that
    /// stands alone, not on one that belongs to a window (ruling 221.1).
    @MainActor
    static var icon: Image {
        return Image(nsImage: NSApp.applicationIconImage)
    }

    // MARK: - Functions

    static func isCritical(_ messages: [ProblemMessage]) -> Bool {
        for message in messages {
            if message.isCritical {
                return true
            }
        }
        return false
    }
}
