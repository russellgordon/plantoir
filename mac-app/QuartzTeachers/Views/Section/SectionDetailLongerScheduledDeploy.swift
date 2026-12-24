import SwiftUI

/// Where a section's window says that its scheduled deploy will take longer
/// after an update (#836).
extension SectionDetailView {

    // MARK: - Computed properties

    /// Which line stands now. Worked out afresh from the facts each time one
    /// of them moves, and never remembered: the builder's readiness, the jobs
    /// in this working folder, and the other programs' leases.
    var longerScheduledDeployLine: LongerScheduledDeploy.Line {
        let builder: BuilderWarmUp.Readiness = BuilderWarmUp.shared.readiness
        guard let workingFolderURL = workspace.workspaceURL, builder != .ready, builder != .notKnownYet else {
            return .nothing
        }
        // Read so that a deploy set, changed, cancelled or finished redraws
        // this.
        _ = ScheduledDeployJobsWatcher.shared.generation
        _ = ScheduledPublishWatcher.shared.generation
        return LongerScheduledDeploy.line(
            deployIsSet: LongerScheduledDeploy.deployIsSet(
                courseCode: course.code, sectionNumber: sectionNumber, inWorkingFolder: workingFolderURL
            ),
            anotherProgramIsDeployingTheSection: sectionIsBeingDeployedElsewhere,
            builder: builder
        )
    }

    /// The line itself, or nothing.
    @ViewBuilder
    var longerScheduledDeployNotice: some View {
        let line: LongerScheduledDeploy.Line = longerScheduledDeployLine
        if line != .nothing {
            LongerScheduledDeployNoticeView(line: line) {
                getReadyForTheScheduledDeploy(pressed: line)
            }
        }
    }

    // MARK: - Functions

    /// Get Ready Now, or Try Again.
    func getReadyForTheScheduledDeploy(pressed line: LongerScheduledDeploy.Line) {
        let button: String = line == .couldNotFinish
            ? LongerScheduledDeploy.tryAgainButton
            : LongerScheduledDeploy.getReadyNowButton
        ActivityTrail.note(
            .getReadyNowPressed,
            "asked Plantoir to get ready for the next scheduled deploy (\(button))",
            course: course.code, section: sectionNumber
        )
        Task { @MainActor in
            await BuilderWarmUp.shared.getReadyForTheTeacher()
        }
    }
}
