import SwiftUI

/// The sheet that renames a course's word for a unit after the course is in
/// use — the half of `unit_word` that waited for an undo.
///
/// It reads like the folder rename sheet next to it and behaves the same
/// way: it commits to disk straight away and says so. What it adds is the
/// plan — how many pages, in which sections, how many links — shown BEFORE
/// the teacher agrees, because this renames pages their links point at.
/// The survey is made when the sheet opens and again after a failure, from
/// the course's CURRENT word alone: it is a preview made before a word has
/// been typed, so when a stopped rename is being finished it counts the
/// pages still to move rather than the links the plan will also follow.
/// What depends on the word — a page already sitting where a renamed page
/// would go — is checked when Rename is pressed.
///
/// The walks leave the main actor (`Task.detached`), for the reason the
/// folder rename gives: reading every page in an iCloud-backed vault
/// downloads the evicted ones, one network round trip per page. The backup
/// and the configuration write stay on the main actor, and the sheet cannot
/// be dismissed while the work is under way, so a failure always has a view
/// to land on.
struct UnitWordRenameSheet: View {

    // MARK: - Stored properties

    let course: Course

    /// Told the sentence to show once the sheet has closed on a success.
    let onRenamed: (String) -> Void

    /// Saves the copy of the course made first. A test gives its own.
    var backUp: @MainActor (Course, URL, BackupOccasion) async throws -> URL = { course, coursesDirectoryURL, occasion in
        return try await CourseArchiver.backUpCourse(course, coursesDirectoryURL: coursesDirectoryURL, for: occasion)
    }

    @Environment(\.dismiss) var dismiss

    @State var proposedWord: String = ""
    @State var survey: UnitWordSurvey? = nil
    @State var interruptedTarget: String? = nil
    @State var failure: String? = nil

    /// The rename that changed nothing because the backup could not be saved,
    /// the disk is full or a place could not be written to: said in the
    /// system's alert over this sheet.
    @State var stoppedChange: StoppedChange? = nil

    @State var isRenaming: Bool = false

    // MARK: - Computed properties

    var currentWord: String {
        return course.configuration.unitWord
    }

    /// The live objection under the field, or nil when the word is usable.
    var problem: String? {
        return UnitWordRenamer.problem(
            renaming: currentWord, to: proposedWord, interruptedTarget: interruptedTarget
        )
    }

    var coursesDirectoryURL: URL {
        return course.directoryURL.deletingLastPathComponent()
    }

    /// The working folder, which is how the preview and deploy leases name
    /// the folder they are busy in.
    var workingFolderPath: String {
        return coursesDirectoryURL.deletingLastPathComponent().path
    }

    /// The proposal in the word typed so far, so "Unit 1, Day 1 becomes
    /// Module 1, Day 1" follows the field.
    var previewLines: [String] {
        guard let survey else {
            return []
        }
        let typed: String = ClassPageTerm.cleaned(proposedWord)
        var lines: [String] = [
            UnitWordRenameWording.previewPages(
                courseCode: course.code, pages: survey.pages,
                sections: survey.sections, old: currentWord, new: typed
            ),
        ]
        if survey.pages > 0 {
            lines.append(UnitWordRenameWording.previewLinks(count: survey.links))
        }
        return lines
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            if let interruptedTarget {
                StatusColour.warning.sentence(UnitWordRenameWording.interruptedRename(from: currentWord, to: interruptedTarget))
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("unitWordInterrupted")
            }

            LabeledContent(UnitWordRenameWording.fieldLabel) {
                TextField("", text: $proposedWord, prompt: Text(ClassPageTerm.standard))
                    .borderedTextField()
                    .refusedEntry(failure == nil && !isRenaming ? problem : nil)
                    .accessibilityIdentifier("unitWordRenameField")
                    .disabled(isRenaming)
                    .onChange(of: proposedWord) {
                        // A failure is about the word it was tried with; a
                        // new word gets the live objection instead.
                        failure = nil
                    }
                    .onSubmit {
                        Task { await performRename() }
                    }
            }

            if survey != nil {
                VStack(alignment: .leading, spacing: 4) {
                    ForEach(previewLines, id: \.self) { line in
                        Text(line)
                            .font(.callout)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
                .accessibilityIdentifier("unitWordPreview")
            } else {
                HStack(spacing: 6) {
                    ProgressView()
                        .controlSize(.small)
                    Text(UnitWordRenameWording.lookingOver)
                        .font(.callout)
                        .foregroundStyle(.secondary)
                }
            }

            Text(UnitWordRenameWording.explanation)
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            Text(UnitWordRenameWording.proseIsLeftAlone)
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)

            if let sentence = failure ?? problem {
                RefusedEntry.sentence(sentence)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("unitWordRenameProblem")
            }

            HStack {
                Spacer()
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                .disabled(isRenaming)
                if isRenaming {
                    ProgressView()
                        .controlSize(.small)
                        .padding(.trailing, 4)
                }
                Button("Rename") {
                    Task { await performRename() }
                }
                .defaultButton(isEnabled: problem == nil && survey != nil && !isRenaming)
                .accessibilityIdentifier("unitWordRenameButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(UnitWordRenameWording.sheetTitle(for: currentWord))
        .frame(width: 460)
        .interactiveDismissDisabled(isRenaming)
        .stoppedChangeAlert(stoppedChange, leave: {
            // Cancel is of the message, not of the renaming: back to this
            // sheet, with the word still in its box (ruling 225.3).
        }, tryAgain: {
            Task { @MainActor in
                await performRename()
            }
        })
        .task {
            await lookOverTheCourse()
        }
    }

    // MARK: - Functions

    /// Fills the field and makes the survey — off the main actor, because it
    /// reads every page in the course. Run when the sheet opens, and AGAIN
    /// after a rename fails part way, so the sheet's own rules about a
    /// stopped rename apply to its own failure: without that, a teacher
    /// could retry with a different word and leave three words in one course.
    func lookOverTheCourse() async {
        if proposedWord.isEmpty {
            proposedWord = currentWord
        }
        let facts: UnitWordRenameCourseFacts = UnitWordRenamer.facts(for: course)
        let interrupted: String? = await Task.detached(priority: .userInitiated) {
            return UnitWordRenamer.interruptedRenameTarget(facts: facts)
        }.value
        interruptedTarget = interrupted
        if let interrupted {
            proposedWord = interrupted
        }
        survey = await Task.detached(priority: .userInitiated) {
            return UnitWordRenamer.survey(facts: facts)
        }.value
    }

    /// Why the rename cannot start now, or nil. First a Rename folder of the
    /// course under way, in any window (#1065: asked before the busy question,
    /// named by the course's display code); then `courseIsBusy` — this
    /// process's previews, deploys and copies — and deliberately NOT a Claude or
    /// Codex session holding the course elsewhere (#458 ruling 2: Windows does not
    /// hold its unit-word rename, so the mac does not either).
    static func busyProblem(courseCode: String, displayCode: String, workingFolderPath: String) -> String? {
        if CourseActivity.courseIsRenamingAFolder(folderPath: workingFolderPath, courseCode: courseCode) {
            return CourseActivity.folderRenameIsUnderWay(course: displayCode)
        }
        if CourseActivity.courseIsRenamingItsUnitWord(folderPath: workingFolderPath, courseCode: courseCode) {
            return RefusedForAnotherChange.said(RefusedForAnotherChange.unitWord(course: displayCode, listIsBusy: false))
        }
        if CourseActivity.courseIsBusy(folderPath: workingFolderPath, courseCode: courseCode) {
            return UnitWordRenameWording.problemBusy(courseCode: courseCode)
        }
        return nil
    }

    func performRename() async {
        if problem != nil || survey == nil || isRenaming {
            return
        }
        failure = nil
        stoppedChange = nil
        if let busy = UnitWordRenameSheet.busyProblem(
            courseCode: course.code, displayCode: course.displayCode, workingFolderPath: workingFolderPath
        ) {
            failure = busy
            return
        }
        // The claim every window and the assistant read (#899 u7-19b), taken
        // before the plan and let go on every way out of this rename.
        guard let claim = CourseActivity.beginUnitWordRename(
            folderPath: workingFolderPath, courseCode: course.code
        ) else {
            failure = UnitWordRenamer.refusedWhileAnotherRenameRuns(course).sentence
            return
        }
        defer { CourseActivity.endUnitWordRename(claim) }
        isRenaming = true
        defer { isRenaming = false }

        let oldWord: String = currentWord
        let newWord: String = ClassPageTerm.cleaned(proposedWord)
        let facts: UnitWordRenameCourseFacts = UnitWordRenamer.facts(for: course)

        // 1. Planned again with the real word — the survey on screen was made
        //    when the sheet opened, and Obsidian may be open — and every page
        //    read, both off the main actor. Nothing has changed yet.
        let planned: Result<UnitWordRenamePlan, Error> = await Task.detached(priority: .userInitiated) {
            let freshPlan: UnitWordRenamePlan = UnitWordRenamer.plan(from: oldWord, to: newWord, facts: facts)
            if let refusal = freshPlan.problems.first {
                return .failure(UnitWordRenameProblem(
                    sentence: refusal, pagesRenamed: 0, linksRewritten: 0, changedTheCourse: false
                ))
            }
            do {
                _ = try UnitWordRenamer.readEveryPage(of: freshPlan)
                return .success(freshPlan)
            } catch {
                return .failure(error)
            }
        }.value
        let freshPlan: UnitWordRenamePlan
        switch planned {
        case .success(let plan):
            freshPlan = plan
        case .failure(let error):
            failure = error.localizedDescription
            return
        }

        // 2. The way back. The zip itself runs off the main actor, as every
        //    zip does since #351; the pruning after it comes back here.
        let backupURL: URL
        do {
            backupURL = try await backUp(course, coursesDirectoryURL, .beforeAnAction)
        } catch {
            // Nothing changed, so what the sheet shows still holds.
            stoppedChange = StoppedChange.unitWordNotRenamed(course: course.displayCode, backupStoppedBy: error)
            return
        }

        // 3. The work: ONE step, the pages and the word together (#899
        //    U4d-3). The pages are planned and the step is made off the main
        //    actor; the trail line is written after the step, by the renamer.
        let outcome: UnitWordRenameOutcome
        do {
            outcome = try await UnitWordRenamer.carryOut(freshPlan, in: course, backupURL: backupURL, claim: claim)
        } catch {
            let sentence: String = error.localizedDescription
            // A step the door left part way is the one outcome the trail
            // exists for here: from then on the course may have two words in
            // it. A refused step changed nothing.
            var changedTheCourse: Bool = false
            if let problem = error as? UnitWordRenameProblem {
                if let reason = problem.nothingRenamedBecause {
                    // Nothing changed, so what the sheet shows still holds.
                    stoppedChange = StoppedChange.unitWordNotRenamed(because: reason)
                    return
                }
                changedTheCourse = problem.changedTheCourse
            }
            if changedTheCourse {
                ActivityTrail.note(
                    .unitWordRenamed,
                    UnitWordRenamer.stoppedLine(
                        courseCode: course.code, from: oldWord, to: newWord,
                        backupName: backupURL.lastPathComponent, sentence: sentence
                    )
                )
            }
            failure = sentence
            // The course may now be part way through a rename; look again so
            // the field is held to that rename's word.
            survey = nil
            await lookOverTheCourse()
            failure = sentence
            return
        }

        let sentence: String = UnitWordRenameWording.doneSentence(
            from: oldWord, to: newWord, pages: outcome.pagesRenamed,
            links: outcome.linksRewritten, pagesNotWritten: outcome.pagesNotWritten
        )
        dismiss()
        onRenamed(sentence)
    }
}
