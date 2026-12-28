import Foundation

/// Reads what is truly happening to a section, for its row's mark (#1089).
///
/// Every answer comes from the records the work itself keeps: this app's
/// deploys and preview builds (`CourseActivity`), its open previews
/// (`PreviewLeases`), other programs' leases (`LeaseWatcher`), and the
/// section's own stamp on disk. All but the stamp are observable, and the
/// stamp is written before the deploy's record ends, so a row that reads
/// these while it draws is drawn again as each one changes.
@MainActor
enum SectionRowFacts {

    // MARK: - Functions

    /// The work and the open preview, with nothing read from disk.
    static func activity(folder: URL, courseCode: String, sectionNumber: Int) -> SectionRowMark.Facts {
        var facts: SectionRowMark.Facts = SectionRowMark.Facts()
        facts.deploying = CourseActivity.sectionPublishIsRunning(
            folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber
        )
        facts.buildingThePreview = CourseActivity.sectionPreviewIsBeingBuilt(
            folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber
        )
        facts.previewOpen = PreviewLeases.isHeld(
            folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber
        )
        if let watcher = LeaseWatchers.shared.watcher(forFolder: folder) {
            add(watcher.kindsNaming(section: sectionNumber, ofCourse: courseCode), to: &facts)
        }
        return facts
    }

    /// Everything the row's mark is worked out from.
    static func all(
        folder: URL,
        course: Course,
        sectionNumber: Int,
        stoppedDeploy: ScheduledPublishOutcome.Stopped?,
        problems: Bool,
        setForLater: Date?,
        visits: SectionVisits
    ) -> SectionRowMark.Facts {
        var facts: SectionRowMark.Facts = activity(
            folder: folder, courseCode: course.code, sectionNumber: sectionNumber
        )
        facts.keptForReference = course.isKeptForReference
        facts.deployedAt = SectionPublishState.stamp(
            courseDirectory: course.directoryURL, sectionNumber: sectionNumber
        )?.publishedAt
        facts.seenDeployAt = visits.seenDeploy(folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
        facts.deployStoppedAt = stoppedDeploy?.when
        facts.stoppedDeployFailed = stoppedDeploy?.kind.isAFailure ?? false
        facts.problems = problems
        facts.setForLater = setForLater
        return facts
    }

    /// Adds what another program's leases say. A deploy holds `build` beside
    /// `publish` the whole time, so `build` alone is a preview's.
    static func add(_ kinds: Set<String>, to facts: inout SectionRowMark.Facts) {
        if kinds.contains(WorkLeaseFiles.publishKind) {
            facts.deploying = true
        } else if kinds.contains(WorkLeaseFiles.buildKind) {
            facts.buildingThePreview = true
        }
        if kinds.contains(WorkLeaseFiles.previewKind) {
            facts.previewOpen = true
        }
    }
}
