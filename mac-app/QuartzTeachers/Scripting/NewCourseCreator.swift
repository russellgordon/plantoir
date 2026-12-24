import Foundation
import Observation

/// Creates a new course by driving the real setup wizard.
///
/// The app writes the teacher's chosen settings to `course_config.json` in a
/// hidden staged folder it claimed first, then runs `./setup.sh` inside it
/// (`--staging-folder`), and takes the finished course in at
/// `courses/<CODE>` as one Undo step (#899, U4c-7). The
/// wizard treats that file as its saved answers and offers each one as a
/// default, so this type simply watches the output and "presses Return" at
/// every prompt (typing the course code at the one prompt that needs it).
/// All folder scaffolding, backups, and Quartz patching happen inside the
/// real script — the app adds no logic of its own.
@Observable
class NewCourseCreator {

    // MARK: - Types

    /// A staged folder claimed for one run of setup (#899, U4c-7).
    struct StagedRun: Equatable {

        // MARK: - Stored properties

        /// The name the claim was taken under.
        let claimName: String

        /// The hidden folder setup builds the course in.
        let stagingURL: URL

        /// The working folder's `courses` folder.
        let coursesDirectoryURL: URL

        // MARK: - Computed properties

        /// The staged folder's name, as setup is told it.
        var stagingName: String {
            return stagingURL.lastPathComponent
        }
    }

    /// What came of getting a staged folder ready for a run.
    enum Preparation: Equatable {
        case ready(StagedRun)
        /// Not started, for the reason the teacher is told.
        case refused(String)
    }

    /// What came of a run once it ended.
    enum Finished: Equatable {
        /// The course is at `courses/<code>`, as one step.
        case landed(String)
        /// The run failed, was stopped, or named no course: nothing was made.
        case notLanded
        /// The run finished but the course could not be put at its place,
        /// for the reason the teacher is told.
        case refused(String)
    }

    // MARK: - Stored properties

    /// The maker of a reference course made in the wizard (#899 U4c-9): the
    /// teacher chose New Course, so its step is `newCourse`, made by the
    /// wizard (U7g's title: Undo New Course).
    nonisolated static let referenceCourseMaker: UndoStepMaker = UndoStepMaker(madeBy: "wizard", action: "newCourse")

    let runner: ScriptRunner = ScriptRunner()

    /// True from start until setup.sh finishes.
    var isCreating: Bool = false

    /// A problem preparing the run (before the script started), if any.
    var preparationProblem: String?

    /// The code of the example course that was installed, once it has been.
    /// The example is normally EXC2O, but installs under another code when
    /// that one is taken — so the app has to be told which it got.
    var installedExampleCode: String?

    /// The folder a course made for reference was given, once it is on the
    /// shelf (#572), so the wizard's Close can land the teacher on it.
    var madeReferenceFolderName: String?

    /// The code the course made by Create Course landed under, once it has:
    /// "ICS3U 2" when another window was making ICS3U, never the code typed.
    var landedCourseCode: String?

    /// True once the sidebar has been taken to what was made, so that a
    /// finished window put away with Close does it once.
    private var whatWasMadeHasBeenShown: Bool = false

    /// Why a course made for reference did not reach the shelf, once setup
    /// has ended, in the sentence the teacher reads.
    var finishingProblem: String?

    /// What is being made, for the sentence that says it was not when the
    /// website builder cannot be used (#969).
    var taskForBuilderTrouble: BuilderTrouble.Task = .other

    /// The course code being created, uppercased.
    private var courseCode: String = ""

    /// True once the teacher has pressed Cancel during a run, so the course
    /// being made is tidied away as stopped rather than landed or reported
    /// as failed.
    private var wasCancelled: Bool = false

    /// How much of the transcript the pump has already responded to.
    private var respondedLength: Int = 0

    /// Safety valve so a confused run cannot send input forever.
    private var responsesSent: Int = 0

    // MARK: - Computed properties

    /// The code of whatever this run made: a course, the example, or a course
    /// kept for reference (its folder's name). Nil when nothing was made.
    private var madeCode: String? {
        return landedCourseCode ?? installedExampleCode ?? madeReferenceFolderName
    }

    /// Whether this run made anything.
    var madeSomething: Bool {
        return madeCode != nil
    }

    // MARK: - Functions

    /// The course this run made, the first time it is asked for: the wizard
    /// takes the sidebar to it as the finished window goes away (#1165).
    /// Nil when nothing was made, and from the second time on.
    func takeWhatWasMade() -> String? {
        if whatWasMadeHasBeenShown {
            return nil
        }
        guard let madeCode else {
            return nil
        }
        whatWasMadeHasBeenShown = true
        return madeCode
    }

    /// Makes a new course as ONE Undo step (#899, U4c-7): claims a hidden
    /// staged folder for the course's code and writes the config INTO it
    /// (`prepareTheStagedCourse`), runs `setup.sh` inside it with
    /// `--staging-folder`, then lands the finished course at
    /// `courses/<CODE>` or takes the staged folder away
    /// (`finishTheRun`). Nothing is ever written under the course's code
    /// before the landing, so a failed or cancelled run leaves no half-made
    /// course to block a retry (#476). The tidy-up is here rather than in
    /// the wizard so a Cancel, which dismisses the sheet, still reaches it.
    func createCourse(configuration: [String: Any], workspaceURL: URL) {
        preparationProblem = nil
        finishingProblem = nil
        landedCourseCode = nil
        wasCancelled = false
        // BEFORE anything is claimed or written (#476): a folder whose tools
        // are still being copied, or whose copy failed, makes no course yet.
        if let reason = ToolchainReadiness.shared.reasonToWait(workspaceURL) {
            preparationProblem = reason
            return
        }

        guard let storedCode = configuration["course_code"] as? String else {
            preparationProblem = "The course needs a code."
            return
        }
        courseCode = storedCode.uppercased()

        let coursesDirectoryURL: URL = workspaceURL.appendingPathComponent("courses")
        let preparation: Preparation = NewCourseCreator.prepareTheStagedCourse(
            configuration: configuration, courseCode: courseCode, coursesDirectoryURL: coursesDirectoryURL
        )
        guard case .ready(let run) = preparation else {
            if case .refused(let reason) = preparation {
                preparationProblem = reason
            }
            return
        }
        // The name it was claimed under: "ICS3U 2" when another window is
        // making ICS3U (#899 night-5). Setup is answered, and the course
        // lands, under it.
        courseCode = run.claimName
        taskForBuilderTrouble = .newCourse(named: courseCode)

        // Read from the configuration the wizard has just written, so the
        // line says what was actually asked for; written only once the
        // course has landed (`finishTheRun`).
        let line: String = NewCourseCreator.startingContentLine(
            configuration: configuration, typedCode: storedCode.uppercased(), landedCode: courseCode
        )

        respondedLength = 0
        responsesSent = 0
        isCreating = true
        runner.milestones = TaskMilestones.courseCreation
        runner.run(
            scriptNamed: "setup.sh",
            arguments: ["--", "--staging-folder", run.stagingName],
            workingDirectory: workspaceURL
        )

        Task {
            await pumpAnswers()
            let succeeded: Bool = await runner.waitUntilFinished()
            let finished: Finished = NewCourseCreator.finishTheRun(
                run, setupSucceeded: succeeded, wasStopped: wasCancelled, landsAs: courseCode,
                action: "newCourse",
                trailLine: { _ in
                    return line
                }
            )
            switch finished {
            case .landed(let landedCode):
                landedCourseCode = landedCode
            case .refused(let reason):
                finishingProblem = reason
            case .notLanded:
                break
            }
            isCreating = false
        }
    }

    /// Makes a course straight onto the Reference Courses shelf (#572), even
    /// when a live course has its code: claims a hidden staging folder and
    /// writes the settings there (`ReferenceCreation.prepare`), runs the real
    /// setup INSIDE it with `--reference-staging-folder`, then finishes or
    /// takes everything away (`ReferenceCreation.finish`). The tidy-up is
    /// here rather than in the wizard so a Cancel, which dismisses the sheet,
    /// still reaches it.
    ///
    /// No `courseCreated` line: it is written before setup runs and names the
    /// code alone, which beside a live course of the same code would read as
    /// that course. `ReferenceCreation` writes its own pair.
    func createReferenceCourse(
        configuration: [String: Any],
        schoolYear: Int?,
        workspaceURL: URL,
        existingFolderNames: [String],
        shelved: [ReferenceCourseRule.Shelved],
        answer: ReferenceReplacer.Answer? = nil,
        replaceWorld: ReferenceReplacer.World = ReferenceReplacer.World(),
        madeGroupID: String? = nil
    ) {
        preparationProblem = nil
        finishingProblem = nil
        madeReferenceFolderName = nil
        wasCancelled = false
        if let reason = ToolchainReadiness.shared.reasonToWait(workspaceURL) {
            preparationProblem = reason
            return
        }

        let coursesDirectoryURL: URL = workspaceURL.appendingPathComponent("courses")
        let prepared: ReferenceCreation.Prepared
        do {
            prepared = try ReferenceCreation.prepare(
                configuration: configuration,
                schoolYear: schoolYear,
                coursesDirectoryURL: coursesDirectoryURL,
                existingFolderNames: existingFolderNames,
                shelved: shelved,
                answer: answer,
                madeGroupID: madeGroupID
            )
        } catch {
            preparationProblem = error.localizedDescription
            return
        }
        courseCode = prepared.displayCode
        taskForBuilderTrouble = .newCourse(named: nil)

        respondedLength = 0
        responsesSent = 0
        isCreating = true
        runner.milestones = TaskMilestones.courseCreation
        runner.run(
            scriptNamed: "setup.sh",
            arguments: ["--", "--reference-staging-folder", prepared.stagingName],
            workingDirectory: workspaceURL
        )

        Task {
            await pumpAnswers()
            let succeeded: Bool = await runner.waitUntilFinished()
            do {
                let made: ReferenceCopier.Made
                if prepared.replacing != nil {
                    // A replace (#572): the old course is backed up, the
                    // backup checked, and the new one swapped in under its
                    // folder name, only now that the new one is complete.
                    made = try await ReferenceCreation.finishByReplacing(
                        prepared,
                        setupSucceeded: succeeded,
                        wasStopped: wasCancelled,
                        transcript: runner.transcript.displayText,
                        world: replaceWorld
                    )
                } else {
                    made = try ReferenceCreation.finish(
                        prepared,
                        setupSucceeded: succeeded,
                        wasStopped: wasCancelled,
                        transcript: runner.transcript.displayText,
                        madeBy: NewCourseCreator.referenceCourseMaker
                    )
                }
                madeReferenceFolderName = made.folderName
            } catch {
                finishingProblem = error.localizedDescription
            }
            isCreating = false
        }
    }

    /// The wizard's Cancel while a run is going: stops it, and the course
    /// being made is then tidied away as stopped.
    func cancel() {
        wasCancelled = true
        runner.terminate()
    }

    /// Installs the example course as ONE Undo step (#899, U4c-7). Nothing
    /// is asked of the teacher: the setup script is run with the flag that
    /// installs it outright, into an empty staged folder claimed for it
    /// (`claimForTheExample`), and the course is landed at the code the run
    /// names, or the staged folder is taken away.
    func installExampleCourse(workspaceURL: URL) {
        preparationProblem = nil
        finishingProblem = nil
        installedExampleCode = nil
        wasCancelled = false
        if let reason = ToolchainReadiness.shared.reasonToWait(workspaceURL) {
            preparationProblem = reason
            return
        }
        let coursesDirectoryURL: URL = workspaceURL.appendingPathComponent("courses")
        let preparation: Preparation = NewCourseCreator.claimForTheExample(coursesDirectoryURL: coursesDirectoryURL)
        guard case .ready(let run) = preparation else {
            if case .refused(let reason) = preparation {
                preparationProblem = reason
            }
            return
        }
        respondedLength = 0
        responsesSent = 0
        isCreating = true
        taskForBuilderTrouble = .exampleCourse
        runner.milestones = TaskMilestones.exampleCourse
        runner.run(
            scriptNamed: "setup.sh",
            arguments: ["--", "--install-example", "--staging-folder", run.stagingName],
            workingDirectory: workspaceURL
        )

        Task {
            let succeeded: Bool = await runner.waitUntilFinished()
            // The same line a course made through the wizard leaves, because
            // this button makes a course too — one a teacher will later ask
            // about by name. It is written AFTER the course has landed and
            // from the run's own output, never before and never guessed: the
            // example normally installs as EXC2O but takes another code when
            // that one is taken, so the code is not known until the script
            // says it. A run that installed nothing says nothing.
            let namedCode: String? = NewCourseCreator.exampleCourseCode(in: runner.transcript.displayText)
            let finished: Finished = NewCourseCreator.finishTheRun(
                run, setupSucceeded: succeeded, wasStopped: wasCancelled, landsAs: namedCode,
                action: "installExampleCourse",
                trailLine: { installedCode in
                    return NewCourseCreator.startingContentLine(
                        courseCode: installedCode,
                        takesExampleContent: true,
                        usesSkeleton: false,
                        skeletonSubject: nil,
                        asAClub: nil
                    )
                }
            )
            switch finished {
            case .landed(let installedCode):
                installedExampleCode = installedCode
            case .refused(let reason):
                finishingProblem = reason
            case .notLanded:
                break
            }
            isCreating = false
        }
    }

    /// The line for a course the wizard made, read from the configuration
    /// it wrote, for the code the course LANDED under. Setup finds the
    /// ready-made pages and the curriculum pages by the exact code, so a
    /// course that landed as "ICS3U 2" (another window was making ICS3U,
    /// #899 night-5) got neither, and its line never says it did (night-5
    /// review, LOW 1); the skeleton is found by the code's first three
    /// letters, so that part stays true.
    static func startingContentLine(configuration: [String: Any], typedCode: String, landedCode: String) -> String {
        let landedUnderTheTypedCode: Bool = landedCode == typedCode
        let tookThePages: Bool = configuration["prepopulate_example_content"] as? Bool ?? false
        let askedForCurriculumPages: Bool = configuration["include_curriculum_pages"] as? Bool ?? false
        let takesExampleContent: Bool = tookThePages && landedUnderTheTypedCode
        let withCurriculumPages: Bool = askedForCurriculumPages && landedUnderTheTypedCode
        return NewCourseCreator.startingContentLine(
            courseCode: landedCode,
            takesExampleContent: takesExampleContent,
            usesSkeleton: configuration["use_skeleton"] as? Bool ?? false,
            skeletonSubject: NewCourseCreator.skeletonSubject(forCode: landedCode),
            withCurriculumPages: withCurriculumPages,
            asAClub: NewCourseCreator.clubWords(in: configuration)
        )
    }

    /// The line the trail keeps for a new course: the code, and which of
    /// the three starting points it began from.
    ///
    /// Written as a sentence a teacher would recognise rather than as the
    /// three config keys it is read from — "created ICS4U from the computer
    /// studies skeleton", never "use_skeleton=true". Pure, so it can be
    /// tested without creating a course; the flags come straight out of
    /// the configuration the wizard just wrote, so the line says what was
    /// actually asked for rather than what the interface last showed.
    ///
    /// A skeleton course now has two outcomes that differ by fifty-nine
    /// pages and by whether the curriculum coverage map works at all
    /// (GitHub issue #251), so `withCurriculumPages` tells them apart. The
    /// report this line exists to answer is "my new course came out
    /// wrong"; one that could not say which of the two happened could not
    /// answer it. The example-content sentence is untouched — those pages
    /// have always carried their own curriculum.
    static func startingContentLine(courseCode: String,
                                    takesExampleContent: Bool,
                                    usesSkeleton: Bool,
                                    skeletonSubject: String?,
                                    withCurriculumPages: Bool = false,
                                    asAClub club: (pageWord: String, classFolder: String)? = nil) -> String {
        // A club (#267) starts with empty folders and one page, and the
        // line says so in the club's own words — so "my club's pages are
        // not being seen" can be answered from the trail: which word, which
        // folder. Checked FIRST, because a club takes neither the ready-made
        // pages nor a skeleton whatever the other keys say.
        if let club {
            return "created \(courseCode) as a club, with pages named “\(club.pageWord) 1” "
                 + "in “\(club.classFolder)”"
        }
        if takesExampleContent {
            return "created \(courseCode) from the ready-made pages written for it"
        }
        if usesSkeleton {
            var line: String
            if let skeletonSubject, !skeletonSubject.isEmpty {
                line = "created \(courseCode) from the \(skeletonSubject.lowercased()) skeleton"
            } else {
                line = "created \(courseCode) from the general course skeleton"
            }
            if withCurriculumPages {
                line += " with the \(courseCode) curriculum pages"
            }
            return line
        }
        return "created \(courseCode) with empty folders"
    }

    /// A club's page word and class folder, read from the configuration the
    /// wizard has just written — nil for any course whose pages are not
    /// numbered, so every other line is byte-identical to before #267.
    static func clubWords(in configuration: [String: Any]) -> (pageWord: String, classFolder: String)? {
        let scheme: ClassPageScheme = ClassPageScheme.reading(configuration["class_page_scheme"] as? String)
        guard scheme == .numbered else {
            return nil
        }
        let word: String = ClassPageTerm.cleaned(configuration["unit_word"] as? String)
        let folder: String = (configuration["class_folder"] as? String) ?? ClubVocabulary.club.classFolder
        return (word, folder)
    }

    /// The subject a code's skeleton is shaped for, or nil for the general
    /// family — which has no subject to name.
    static func skeletonSubject(forCode code: String) -> String? {
        guard let family = SkeletonCatalog.family(forCode: code) else {
            return nil
        }
        if family.name == SkeletonCatalog.generalFamilyName {
            return nil
        }
        return family.label
    }

    /// Gets a course ready to be built in a hidden staged folder (#899,
    /// U4c-7): claims the staged folder for the course's code
    /// (`ReferenceStaging.claim`, so a crash leaves a leftover the existing
    /// sweep clears) and writes `course_config.json` INTO it. Nothing is
    /// written under `courses/<CODE>`: the course appears there only when
    /// the finished run is taken in, whole, as one step. Refused, nothing is
    /// left behind and the claim is given back.
    static func prepareTheStagedCourse(
        configuration: [String: Any], courseCode: String, coursesDirectoryURL: URL
    ) -> Preparation {
        let claimed: Preparation = NewCourseCreator.claimAStagedFolder(
            named: courseCode, coursesDirectoryURL: coursesDirectoryURL
        )
        guard case .ready(let run) = claimed else {
            return claimed
        }
        // Claimed under the next free name (#899 night-5): the course code
        // is that name too, written before setup reads it (Russell: folder
        // and code both become "ICS3U 2").
        var settings: [String: Any] = configuration
        if run.claimName != courseCode {
            settings["course_code"] = run.claimName
        }
        let configFileURL: URL = run.stagingURL.appendingPathComponent("course_config.json")
        do {
            let options: JSONSerialization.WritingOptions = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
            var data: Data = try JSONSerialization.data(withJSONObject: settings, options: options)
            data.append(contentsOf: [0x0A])
            try data.write(to: configFileURL, options: [.atomic])
        } catch {
            ReferenceStaging.remove(at: run.stagingURL)
            ReferenceStaging.giveBack(run.claimName, inCoursesDirectory: coursesDirectoryURL)
            return .refused("Could not write the course configuration: \(error.localizedDescription)")
        }
        return .ready(run)
    }

    /// Claims the empty staged folder the example course is copied into
    /// (#899, U4c-7), under a name no course code can have (an underscore,
    /// which `CourseCodeRule` refuses), so it can never meet the claim of a
    /// course being made with the wizard. The code is not known until the
    /// run says it.
    static func claimForTheExample(coursesDirectoryURL: URL) -> Preparation {
        let unique: String = String(UUID().uuidString.replacingOccurrences(of: "-", with: "").prefix(8)).lowercased()
        return NewCourseCreator.claimAStagedFolder(
            named: NewCourseCreator.exampleClaimPrefix + unique, coursesDirectoryURL: coursesDirectoryURL
        )
    }

    /// How the example course's claim begins; the leftover sweep reads it to
    /// name a leftover as the example course (#899 U4d-8).
    static let exampleClaimPrefix: String = "example_"

    /// Takes the staged folder for `claimName`, in the words its callers
    /// already use for each refusal.
    /// Another window or another copy of Plantoir making the same name is
    /// no refusal (#899 night-5): the claim takes the next free name, the
    /// Finder's way, and the run is made under it.
    static func claimAStagedFolder(named claimName: String, coursesDirectoryURL: URL) -> Preparation {
        switch ReferenceStaging.claimTheNextFreeName(claimName, inCoursesDirectory: coursesDirectoryURL) {
        case .claimed(let landingName):
            let stagingURL: URL = coursesDirectoryURL.appendingPathComponent(
                ReferenceStaging.stagingName(for: landingName)
            )
            return .ready(StagedRun(
                claimName: landingName, stagingURL: stagingURL, coursesDirectoryURL: coursesDirectoryURL
            ))
        case .couldNotStart(let reason):
            return .refused(reason)
        }
    }

    /// Finishes a run once setup has ended (#899, U4c-7): a run that
    /// succeeded, was not stopped and named its course is taken in at
    /// `courses/<code>` as ONE step (`land`), and only then is the
    /// `courseCreated` line written, from what landed. Anything else takes
    /// the staged folder away. The claim is given back last, however it
    /// ended, after the tidy-up, so a sweep can never land in between.
    static func finishTheRun(
        _ run: StagedRun, setupSucceeded: Bool, wasStopped: Bool, landsAs courseCode: String?,
        action: String, trailLine: (String) -> String
    ) -> Finished {
        defer {
            ReferenceStaging.giveBack(run.claimName, inCoursesDirectory: run.coursesDirectoryURL)
        }
        guard setupSucceeded, !wasStopped, let courseCode else {
            ReferenceStaging.remove(at: run.stagingURL)
            return .notLanded
        }
        do {
            try NewCourseCreator.land(
                stagedAt: run.stagingURL, courseCode: courseCode,
                coursesDirectoryURL: run.coursesDirectoryURL, action: action
            )
        } catch {
            // Refused or not made, the staged folder is still ours.
            ReferenceStaging.remove(at: run.stagingURL)
            let placeURL: URL = run.coursesDirectoryURL.appendingPathComponent(courseCode)
            if FileManager.default.fileExists(atPath: placeURL.path) {
                return .refused(CourseCodeRule.Trouble.alreadyTaken(courseCode).sentence)
            }
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                return .refused(RefusedForAnotherChange.said(RefusedForAnotherChange.newCourse(course: courseCode)))
            }
            return .refused(error.localizedDescription)
        }
        ActivityTrail.note(.courseCreated, trailLine(courseCode))
        return .landed(courseCode)
    }

    /// Takes the finished course in at `courses/<courseCode>` as ONE step
    /// through the door (#899, U4c-7): one `createTree` by row 1's
    /// `takeInTree`, made by the wizard, holding the whole course, with no
    /// section. Forward it is one rename that never replaces anything, so a
    /// course of that code made meanwhile refuses it. Throws, having taken
    /// nothing in, when the door refuses; the staged folder is then still
    /// the caller's.
    static func land(stagedAt stagingURL: URL, courseCode: String, coursesDirectoryURL: URL, action: String) throws {
        let placeURL: URL = coursesDirectoryURL.appendingPathComponent(courseCode, isDirectory: true)
        let step: JournaledStep = JournaledStep(
            courseCode: courseCode, courseDirectory: placeURL, section: nil,
            maker: UndoStepMaker(madeBy: "wizard", action: action), holds: "course"
        )
        try step.takeInTree(from: stagingURL, at: placeURL)
        try step.make()
    }

    /// Reads the installed example's code out of the output.
    static func exampleCourseCode(in output: String) -> String? {
        let marker: String = "EXAMPLE_COURSE_CODE="
        var found: String?
        for rawLine in output.split(separator: "\n", omittingEmptySubsequences: false) {
            let line: String = String(rawLine).trimmingCharacters(in: .whitespaces)
            guard let markerRange = line.range(of: marker) else {
                continue
            }
            let code: String = String(line[markerRange.upperBound...]).trimmingCharacters(in: .whitespaces)
            if !code.isEmpty {
                found = code
            }
        }
        return found
    }

    /// Watches the wizard's output; whenever a prompt is waiting, answers
    /// it — the course code at the code prompt, Return everywhere else.
    private func pumpAnswers() async {
        while runner.isRunning {
            try? await Task.sleep(for: .milliseconds(400))

            if responsesSent > 300 {
                // Something is looping; stop feeding it.
                runner.terminate()
                break
            }

            let displayText: String = runner.transcript.displayText
            if displayText.count == respondedLength {
                // No new output since our last response; the script is
                // either busy working or waiting at a prompt we already
                // answered. Only answer when NEW output ends in a prompt.
                continue
            }

            let lastLine: String = currentPromptLine(in: displayText)
            if !looksLikePrompt(lastLine) {
                continue
            }

            respondedLength = displayText.count
            responsesSent += 1

            if lastLine.contains("Enter the course code") {
                runner.send(line: courseCode)
            } else {
                runner.send(line: "")
            }
        }
    }

    /// The last non-empty line of output — the prompt currently waiting.
    private func currentPromptLine(in text: String) -> String {
        let lines: [Substring] = text.split(separator: "\n", omittingEmptySubsequences: false)
        var index: Int = lines.count - 1
        while index >= 0 {
            let line: String = String(lines[index]).trimmingCharacters(in: .whitespaces)
            if !line.isEmpty {
                return line
            }
            index -= 1
        }
        return ""
    }

    /// Heuristics for "the wizard is waiting for input on this line" —
    /// matched to the actual prompt shapes in setup_course.py.
    private func looksLikePrompt(_ line: String) -> Bool {
        if line.hasSuffix(":") {
            return true
        }
        if line.hasSuffix(": ") {
            return true
        }
        if line == ">" {
            return true
        }
        if line.hasPrefix("Use ← / →") {
            // The colour scheme picker: Return accepts the saved default.
            return true
        }
        if line.hasSuffix("?") {
            return true
        }
        return false
    }
}
