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
/// lines in the job's log, from where the log ended before the run.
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
        stampDestinations: [String]?
    ) -> Bool {
        let replaced: [UndoDeployRecord.Replaced] = replacedLines(in: logText)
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
        for leg in replaced {
            if leg.destination == "local_folder" {
                // A job's wrapper keeps nothing a folder leg replaced, so
                // Undo Deploy leaves the folder as the deploy made it.
                noteAFolderLegNotRecorded(courseCode: courseCode, section: section)
                continue
            }
            UndoDeployRecord.recordTheWebsite(into: step, courseCode: courseCode, section: section, replaced: leg)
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
                return stampDirectly(courseDirectory: courseDirectory, section: section,
                                     fingerprint: fingerprint, destinations: stampDestinations)
            }
            return stampPlanned
        }
        return stampPlanned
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
