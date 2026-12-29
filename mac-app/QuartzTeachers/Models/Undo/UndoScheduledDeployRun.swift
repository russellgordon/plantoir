import Foundation

/// #1071 D6: a deploy set for later is a step when it runs. The run
/// (`Plantoir --run-scheduled-deploy`) records the deploy as ONE
/// `deploySection` step at the top of the list of the working folder the
/// job belongs to, made by the same code as an app deploy's step
/// (`UndoDeployRecord.recordTheWebsite`, `recordTheMadeFragments`, the
/// stamp through the door); in the lock that writes it, the Schedule Deploy
/// step that set the job leaves the list with nothing shown (Round 9 Q4).
/// A run where no leg succeeded records nothing, and the Schedule Deploy
/// step stays.
///
/// What the legs replaced is read from D1's `PLANTOIR_DEPLOY_REPLACED:`
/// lines in the job's log, from where the log ended before the run. A
/// folder leg keeps what it replaced in a held folder the run named, and
/// the build reports its preflight's changes in a file the run named; both
/// land in the step as an app deploy's do (#1071 D6b), so Undo Deploy takes
/// back the same things whichever way the deploy was started.
nonisolated enum UndoScheduledDeployRun {

    // MARK: - Stored properties

    /// Who made the step when the Schedule Deploy step is no longer on the
    /// list: the sheet, as a job set by the sheet would be.
    static let makerWhenTheSchedulingStepIsGone: String = "sheet"

    // MARK: - Functions

    /// Every line of `logText` that says what a leg replaced, in order.
    static func replacedLines(in logText: String?) -> [UndoDeployRecord.Replaced] {
        var result: [UndoDeployRecord.Replaced] = []
        guard let logText else {
            return result
        }
        for line in logText.components(separatedBy: "\n") {
            let trimmed: String = line.trimmingCharacters(in: .whitespacesAndNewlines)
            if let replaced = UndoDeployRecord.replaced(inLine: trimmed) {
                result.append(replaced)
            }
        }
        return result
    }

    /// The newest step on `journal`'s list that set the deploy for later
    /// `job` and is done, or nil.
    static func schedulingStep(of job: String, in journal: UndoJournal) -> UndoStepRecord? {
        guard let fold = try? journal.read() else {
            return nil
        }
        var newest: UndoStepRecord?
        for record in fold.stepsOnTheList where record.phase == .done {
            if record.step.setsTheScheduledDeploy(job) {
                newest = record
            }
        }
        return newest
    }

    /// Records the run as a step, and returns true when the stamp was
    /// written (through the step, or directly when the door refused it or
    /// no step was made). `stampDestinations` is nil when not every leg
    /// succeeded: no stamp, as an app deploy's.
    @discardableResult
    static func record(
        job: String?,
        courseCode: String,
        courseDirectory: URL,
        section: Int,
        logText: String?,
        fragmentsBefore: Set<String>,
        fingerprint: String?,
        stampDestinations: [String]?,
        folderLegs: [String: String] = [:],
        buildReportFile: URL? = nil
    ) -> Bool {
        let replaced: [UndoDeployRecord.Replaced] = replacedLines(in: logText)
        // The build's report is read (and its file removed) whatever
        // happens; it lands only in a step (#1071 D6b, as D3b).
        let report: PreviewSettingsStep.Report? = buildReport(in: logText, file: buildReportFile)
        var recordedKeptPlaces: Set<String> = []
        defer {
            removeKeptPlaces(folderLegs, exceptThoseNamedIn: recordedKeptPlaces)
        }
        guard !replaced.isEmpty else {
            // No leg succeeded (or none said what it replaced): nothing is
            // recorded, and the Schedule Deploy step stays.
            return stampDirectly(courseDirectory: courseDirectory, section: section,
                                 fingerprint: fingerprint, destinations: stampDestinations)
        }
        let workingFolder: URL = ScheduledDeploy.workingFolderURL(forCourseDirectory: courseDirectory)
        var madeBy: String = makerWhenTheSchedulingStepIsGone
        if let job, let journal = try? UndoJournalLocation.standardJournal(forWorkingFolderAt: workingFolder),
           let scheduling = schedulingStep(of: job, in: journal), let schedulingMaker = scheduling.step.madeBy {
            madeBy = schedulingMaker
        }
        let maker: UndoStepMaker = UndoStepMaker(madeBy: madeBy, action: UndoDeployOffer.deployActionKey)
        let step: JournaledStep = JournaledStep(
            courseCode: courseCode, courseDirectory: courseDirectory, section: section, maker: maker
        )
        // The website ops first, then the folders' (shared-rules.json ->
        // undo.deployStep.step), whatever order the legs ran in (#1098).
        for leg in replaced where leg.destination != "local_folder" {
            // The held folder the run named for its GitHub Pages leg (#669).
            var keptPlace: URL?
            for (kept, named) in folderLegs where named == leg.destination {
                keptPlace = URL(fileURLWithPath: kept, isDirectory: true)
            }
            let recorded: Bool = UndoDeployRecord.recordTheWebsite(
                into: step, courseCode: courseCode, section: section, replaced: leg, keptPlace: keptPlace
            )
            if recorded, let keptPlace {
                recordedKeptPlaces.insert(keptPlace.path)
            }
        }
        for leg in replaced where leg.destination == "local_folder" {
            // #1071 D6b: the run's wrapper named a held folder for the
            // leg, so its op is the one an app deploy's leg records.
            if let kept = leg.kept, let destinationPath = folderLegs[kept], let op = UndoDeployRecord.folderOp(
                destinationPath: destinationPath, section: section,
                keptPlace: URL(fileURLWithPath: kept, isDirectory: true),
                root: workingFolder, replaced: leg
            ) {
                step.recordAlreadyMade(op)
                recordedKeptPlaces.insert(kept)
            } else {
                noteAFolderLegNotRecorded(courseCode: courseCode, section: section)
            }
        }
        UndoDeployRecord.recordTheMadeFragments(
            into: step, courseDirectory: courseDirectory, section: section,
            workingFolder: workingFolder, before: fragmentsBefore
        )
        var stampPlanned: Bool = false
        if let fingerprint, let stampDestinations,
           let bytes = SectionPublishState.stampBytes(fingerprint: fingerprint, destinations: stampDestinations) {
            step.write(bytes, to: SectionPublishState.stampURL(courseDirectory: courseDirectory, sectionNumber: section))
            stampPlanned = true
        }
        if let report {
            landTheReport(report, courseDirectory: courseDirectory, courseCode: courseCode, section: section, into: step)
        }
        step.scheduledDeployThatRan = job
        do {
            try step.make()
        } catch {
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: JournaledStep.recordingAChange, step: "recording the deploy as a change Undo can take back",
                about: UndoDeployOffer.deployActionKey, errorKind: ActivityTrail.errorKind(error),
                next: "The website was deployed; Edit ▸ Undo does not list this deploy."
            )
            ActivityTrail.note(.actionMetAnError, line, course: courseCode, section: section)
            if MultiDestinationDeployRunner.theDoorChangedNothing(error) {
                recordedKeptPlaces = []
                return stampDirectly(courseDirectory: courseDirectory, section: section,
                                     fingerprint: fingerprint, destinations: stampDestinations)
            }
            // A step left part way: the stamp went out only if it is on the
            // disk now (review of D6, LOW 2).
            return stampPlanned && stampIsWritten(courseDirectory: courseDirectory, section: section,
                                                  fingerprint: fingerprint, destinations: stampDestinations)
        }
        return stampPlanned
    }

    /// Whether the stamp on the disk is the one this run planned.
    static func stampIsWritten(courseDirectory: URL, section: Int, fingerprint: String?, destinations: [String]?) -> Bool {
        guard let fingerprint, let destinations,
              let bytes = SectionPublishState.stampBytes(fingerprint: fingerprint, destinations: destinations) else {
            return false
        }
        let onTheDisk: Data? = try? Data(contentsOf: SectionPublishState.stampURL(courseDirectory: courseDirectory, sectionNumber: section))
        return onTheDisk == bytes
    }

    /// The build's report, from its `PLANTOIR_PREFLIGHT_CHANGES:` line in
    /// the run's log and its file (removed here whatever is found); nil
    /// when the build did not run, or the report does not read.
    static func buildReport(in logText: String?, file: URL?) -> PreviewSettingsStep.Report? {
        guard let file else {
            return nil
        }
        // The run is the app's own process, on its main thread.
        return MainActor.assumeIsolated {
            var markerLine: String?
            for line in (logText ?? "").components(separatedBy: "\n") {
                let trimmed: String = line.trimmingCharacters(in: .whitespacesAndNewlines)
                if trimmed.hasPrefix(PreviewSettingsStep.markerPrefix) {
                    markerLine = trimmed
                }
            }
            guard let markerLine else {
                try? FileManager.default.removeItem(at: file)
                return nil
            }
            return PreviewSettingsStep.report(line: markerLine, file: file)
        }
    }

    /// The report planned last into the run's step, compared on the bytes
    /// the plan is built from, as an app deploy's (D3b). A page or the
    /// settings changed since the build: its part is dropped, with one
    /// trail line, and the deploy is still a step.
    static func landTheReport(
        _ report: PreviewSettingsStep.Report, courseDirectory: URL, courseCode: String, section: Int,
        into step: JournaledStep
    ) {
        if report.members.isEmpty && report.pages.isEmpty {
            return
        }
        // The run is the app's own process, on its main thread, and the
        // step is this function's caller's alone. The step is captured as it
        // is: it is `Sendable`, its plan under its own lock (#1094), so the
        // compiler checks this capture and no wrapper is needed.
        let planned: Bool = MainActor.assumeIsolated {
            guard let configuration = try? CourseConfiguration(
                contentsOf: courseDirectory.appendingPathComponent("course_config.json")
            ) else {
                return false
            }
            let course: Course = Course(code: courseDirectory.lastPathComponent, directoryURL: courseDirectory,
                                        configuration: configuration)
            guard let reads = PreviewSettingsStep.comparedReads(of: report, in: course) else {
                return false
            }
            do {
                _ = try PreviewSettingsStep.plan(report, reads: reads, in: course, into: step)
                return true
            } catch {
                return false
            }
        }
        if !planned {
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: JournaledStep.recordingAChange, step: "recording the folders and folder notes the build found",
                about: UndoDeployOffer.deployActionKey, errorKind: nil,
                next: "A page or the settings changed during the upload; the next build finds them again."
            )
            ActivityTrail.note(.actionMetAnError, line, course: courseCode, section: section)
        }
    }

    /// Removes each held folder the run named for a folder leg that no
    /// recorded op names: a leg that failed, a line that did not match, a
    /// step the door refused. Only a folder in the held place is removed;
    /// one that cannot be removed is said on the trail, with no path.
    static func removeKeptPlaces(_ folderLegs: [String: String], exceptThoseNamedIn recorded: Set<String>) {
        for (kept, _) in folderLegs where !recorded.contains(kept) {
            let keptPlace: URL = URL(fileURLWithPath: kept, isDirectory: true)
            let parent: URL = keptPlace.deletingLastPathComponent()
            guard parent.lastPathComponent == (UndoHeldByZip.heldPlace as NSString).lastPathComponent,
                  keptPlace.lastPathComponent.hasPrefix(UndoDeployRecord.keptFolderPrefix),
                  FileManager.default.fileExists(atPath: keptPlace.path) else {
                continue
            }
            do {
                try FileManager.default.removeItem(at: keptPlace)
            } catch {
                let line: String = ActivityTrail.actionMetAnErrorLine(
                    action: JournaledStep.recordingAChange, step: "removing a deploy's kept folder",
                    about: UndoDeployOffer.deployActionKey, errorKind: ActivityTrail.errorKind(error),
                    next: "The folder is left as it was."
                )
                ActivityTrail.note(.actionMetAnError, line)
            }
        }
    }

    /// The stamp written as before the list, when no step holds it.
    static func stampDirectly(courseDirectory: URL, section: Int, fingerprint: String?, destinations: [String]?) -> Bool {
        guard let fingerprint, let destinations else {
            return false
        }
        return SectionPublishState.recordPublish(
            courseDirectory: courseDirectory,
            sectionNumber: section,
            fingerprint: fingerprint,
            destinations: destinations,
            rule: SectionPublishState.currentFingerprintRule
        )
    }

    /// The trail line for a folder leg of a deploy set for later: deployed,
    /// and not taken back by Undo Deploy.
    static func noteAFolderLegNotRecorded(courseCode: String, section: Int) {
        let line: String = ActivityTrail.actionMetAnErrorLine(
            action: JournaledStep.recordingAChange, step: "recording a deploy set for later to a folder",
            about: UndoDeployOffer.deployActionKey, errorKind: nil,
            next: "Edit ▸ Undo does not take back what this deploy put in the folder."
        )
        ActivityTrail.note(.actionMetAnError, line, course: courseCode, section: section)
    }
}
