import Foundation
import XCTest
@testable import QuartzTeachers

/// #1098: a deploy to a folder through the REAL `deploy.sh` (its folder
/// leg only: no website, no network, no container), into a folder this
/// test makes and removes. `deploy.sh` copies into `<folder>/section<N>`,
/// and every path its line names is inside that section folder, so the
/// step's `destination` must be the section folder (file-formats.json ->
/// undoJournal.opKinds.folderDeploy: "the folder the deploy copied the
/// website into"), or Undo looks one level too high.
@MainActor
final class UndoDeployRealFolderLegTests: XCTestCase {

    // MARK: - Stored properties

    var root: URL = URL(fileURLWithPath: "/")

    var listFolder: URL = URL(fileURLWithPath: "/")

    /// The folder the teacher chose in Settings.
    var chosenFolder: URL = URL(fileURLWithPath: "/")

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var host: FakeWebsiteHost = FakeWebsiteHost()

    var said: [String] = []

    /// The section folder's files before the deploy, by path inside it.
    var siteBefore: [String: Data] = [:]

    // MARK: - Computed properties

    var courseURL: URL {
        return root.appendingPathComponent("courses/ICS3U", isDirectory: true)
    }

    /// Where `deploy.sh` copies section 1.
    var sectionFolder: URL {
        return chosenFolder.appendingPathComponent("section1", isDirectory: true)
    }

    var folder: CourseConfiguration.DeployDestination {
        return CourseConfiguration.DeployDestination(type: "local_folder", path: chosenFolder.path)
    }

    // MARK: - Setting up

    override func setUp() async throws {
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        ScriptRunner.refusesNewRuns = false
        let unique: String = UUID().uuidString
        let temporary: URL = FileManager.default.temporaryDirectory
        root = temporary.appendingPathComponent("undo-real-folder-leg-\(unique)", isDirectory: true)
        listFolder = temporary.appendingPathComponent("undo-real-folder-leg-list-\(unique)", isDirectory: true)
        chosenFolder = temporary.appendingPathComponent("undo-real-folder-leg-site-\(unique)", isDirectory: true)
        try FileManager.default.createDirectory(
            at: courseURL.appendingPathComponent("section1/All Classes"), withIntermediateDirectories: true
        )
        let configuration: [String: Any] = [
            "course_code": "ICS3U",
            "course_name": "Introduction to Computer Science",
            "section_numbers": [1],
            "num_sections": 1,
            "per_section_folders": ["All Classes"],
            "per_section_files": [],
        ]
        try JSONSerialization.data(withJSONObject: configuration, options: [.prettyPrinted])
            .write(to: courseURL.appendingPathComponent("course_config.json"))
        // What an earlier deploy left in the section folder: each page a
        // different size from the new one, so rsync sees it changed.
        try FileManager.default.createDirectory(
            at: sectionFolder.appendingPathComponent("lessons"), withIntermediateDirectories: true
        )
        try Data("the older home page\n".utf8).write(to: sectionFolder.appendingPathComponent("index.html"))
        try Data("the older lesson\n".utf8).write(to: sectionFolder.appendingPathComponent("lessons/one.html"))
        try Data("a page the deploy removes\n".utf8).write(to: sectionFolder.appendingPathComponent("lessons/gone.html"))
        siteBefore = files(under: sectionFolder)
        try putTheRealLauncherInPlace()
        try makeTheBuiltSite()
        UndoJournalLocation.folderOverride = listFolder
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        ScheduledDeploy.launchAgentsDirectoryOverride = root.appendingPathComponent("LaunchAgents")
        ScheduledDeploy.scheduledScriptsDirectoryOverride = root.appendingPathComponent("scheduled")
        SectionWindowControllers.shared.forgetAll()
        host = FakeWebsiteHost()
        said = []
    }

    override func tearDown() async throws {
        XCTAssertEqual(host.everyCall(), [], "a folder deploy's Undo reaches no web host")
        CourseActivity.reset()
        PreviewLeases.reset()
        WorkLeaseRegistry.reset()
        UndoJournalLocation.folderOverride = nil
        ScheduledDeploy.launchAgentsDirectoryOverride = nil
        ScheduledDeploy.scheduledScriptsDirectoryOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: root)
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: chosenFolder)
    }

    // MARK: - Helpers

    /// The repository's own `deploy.sh`, beside a `deploy.sh` the app runs
    /// that hands it every word it was given, with a home folder of the
    /// test's own and an image name that is never looked for (the built
    /// site below names it, so nothing is built). rsync can reach no other
    /// computer.
    func putTheRealLauncherInPlace() throws {
        let real: URL = try XCTUnwrap(
            Bundle(for: UndoDeployRealFolderLegTests.self).url(forResource: "deploy", withExtension: "sh"),
            "the test bundle carries the repository's deploy.sh"
        )
        try FileManager.default.copyItem(at: real, to: root.appendingPathComponent("real-deploy.sh"))
        let script: String = """
        #!/bin/bash
        export HOME="\(root.path)/home"
        export RSYNC_RSH=false
        exec /bin/bash "\(root.path)/real-deploy.sh" "$@" --non-interactive --image no-such-image
        """
        try script.write(to: root.appendingPathComponent("deploy.sh"), atomically: true, encoding: .utf8)
        try "#!/bin/bash\nexit 0\n".write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
    }

    /// The built site where `deploy.sh` keeps it (the builds folder under
    /// its home, named after the working folder), linked from the course
    /// as it links it, and newer than every file of the course.
    func makeTheBuiltSite() throws {
        let spelled: String = try physicalPath(of: root) + "\n"
        let name: String = String(UndoHash.sha256(of: Data(spelled.utf8)).prefix(8))
        let builds: URL = root
            .appendingPathComponent("home/Library/Application Support/Plantoir/builds", isDirectory: true)
            .appendingPathComponent(name, isDirectory: true)
            .appendingPathComponent("ICS3U", isDirectory: true)
        let built: URL = builds.appendingPathComponent("section1/public", isDirectory: true)
        try FileManager.default.createDirectory(at: built.appendingPathComponent("lessons"), withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: built.appendingPathComponent("extra/deep"), withIntermediateDirectories: true)
        try FileManager.default.createSymbolicLink(
            at: courseURL.appendingPathComponent(".merged_output"), withDestinationURL: builds
        )
        // Dated after every change to the course (the deploy compares its
        // files' change times, which cannot be set back), and not in the
        // future (which it reads as a changed clock): so it is not built again.
        let later: Date = Date()
        try writeBuilt("new home\n", to: built.appendingPathComponent("index.html"), at: later)
        try writeBuilt("the new lesson, longer\n", to: built.appendingPathComponent("lessons/one.html"), at: later)
        try writeBuilt("a new page\n", to: built.appendingPathComponent("new.html"), at: later)
        try writeBuilt("a deep page\n", to: built.appendingPathComponent("extra/deep/page.html"), at: later)
        try writeBuilt("no-such-image\n", to: builds.appendingPathComponent("section1/.built-with-toolchain"), at: later)
        // What a folder deploy copies is beside it (#849), and is this
        // build's: the two ids agree. Undo cares for the files, not their
        // names, so the pages keep the names they have here.
        let section: URL = builds.appendingPathComponent("section1", isDirectory: true)
        try FileManager.default.copyItem(at: built, to: section.appendingPathComponent("folder-site", isDirectory: true))
        try writeBuilt("a-build\n", to: section.appendingPathComponent(".build-id"), at: later)
        try writeBuilt("a-build\n", to: section.appendingPathComponent(".folder-site-build-id"), at: later)
    }

    func writeBuilt(_ text: String, to url: URL, at moment: Date) throws {
        try Data(text.utf8).write(to: url)
        try FileManager.default.setAttributes([.modificationDate: moment], ofItemAtPath: url.path)
    }

    /// The folder's path as `/bin/pwd -P` spells it.
    func physicalPath(of folder: URL) throws -> String {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/pwd")
        process.arguments = ["-P"]
        process.currentDirectoryURL = folder
        let output: Pipe = Pipe()
        process.standardOutput = output
        try process.run()
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return String(decoding: data, as: UTF8.self).trimmingCharacters(in: .newlines)
    }

    func course() throws -> Course {
        let configuration: CourseConfiguration = try CourseConfiguration(
            contentsOf: courseURL.appendingPathComponent("course_config.json")
        )
        return Course(code: "ICS3U", directoryURL: courseURL, configuration: configuration)
    }

    func deploy() async throws {
        let runner: MultiDestinationDeployRunner = MultiDestinationDeployRunner()
        await runner.run(
            course: try course(),
            sectionNumber: 1,
            destinations: [folder],
            cloudflareAccountID: "acct",
            workingDirectory: root,
            buildReason: nil,
            maker: UndoStepMaker.sheet(UndoDeployOffer.deployActionKey)
        )
        XCTAssertTrue(runner.outcome.allSucceeded, "the real folder leg ran: \(runner.legs.first?.runner.transcript.displayText ?? "")")
    }

    func journal() throws -> UndoJournal {
        return try XCTUnwrap(UndoJournalLocation.existingJournal(forWorkingFolderAt: root), "the deploy made a list")
    }

    func head() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).head
    }

    func redoCandidate() throws -> UndoStepRecord? {
        return try journal().read().offer(now: Date()).redoCandidate
    }

    func folderOp() throws -> UndoOp {
        let step: UndoStep = try XCTUnwrap(try head()?.step ?? redoCandidate()?.step)
        var found: UndoOp?
        for op in step.ops where op.knownKind == .folderDeploy {
            found = op
        }
        return try XCTUnwrap(found, "the deploy recorded a folderDeploy op")
    }

    /// Every regular file under `folder`, by its path inside it, with its
    /// bytes.
    func files(under folder: URL) -> [String: Data] {
        var result: [String: Data] = [:]
        let base: String = folder.resolvingSymlinksInPath().path + "/"
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: [.isRegularFileKey]) else {
            return result
        }
        for case let url as URL in walker {
            let values: URLResourceValues? = try? url.resourceValues(forKeys: [.isRegularFileKey])
            if values?.isRegularFile != true {
                continue
            }
            let path: String = url.resolvingSymlinksInPath().path
            if path.hasPrefix(base), let data = try? Data(contentsOf: url) {
                result[String(path.dropFirst(base.count))] = data
            }
        }
        return result
    }

    func isAFile(_ url: URL) -> Bool {
        var isFolder: ObjCBool = false
        return FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) && !isFolder.boolValue
    }

    func isAFolder(_ url: URL) -> Bool {
        var isFolder: ObjCBool = false
        return FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder) && isFolder.boolValue
    }

    /// Chooses Edit ▸ Undo (or Redo) through the menu's own model.
    func choose(_ direction: UndoDirection) async throws {
        let list: UndoJournal = try journal()
        let workingFolder: URL = root
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        let state: UndoMenuState = UndoMenuState(
            journal: list,
            frontWindow: { UndoMenuFront(workingFolderPath: UndoMenuFront.canonicalFolderPath(of: workingFolder), courseCode: "ICS3U") },
            holdsInThisCopy: { UndoHoldsInThisCopy.nothing },
            resolveRoot: { _ in workingFolder }
        )
        await state.refresh()
        let model: EditUndoCommandsModel = EditUndoCommandsModel(
            menuState: state,
            focus: { EditUndoFocus.nothing },
            move: { (direction: UndoDirection, named: UndoJudgedStep, journal: UndoJournal) async -> UndoOutcome in
                return await UndoLeaseTaking.move(
                    direction, in: journal, named: named, resolveRoot: { _ in workingFolder }, places: places
                )
            },
            typing: { (_: UndoDirection) in },
            showCourse: { (_: String?, _: String?, _: WorkspaceModel?) in },
            say: { (sentence: String) in
                self.said.append(sentence)
            },
            sayTitled: { (title: String, message: String) in
                self.said.append(title)
                self.said.append(message)
            },
            showSection: { (_: String, _: Int, _: String?, _: WorkspaceModel?) in }
        )
        await model.choose(direction)
    }

    // MARK: - Tests

    /// The step names the section folder, and every path the line named
    /// is a real file or folder in it, with the bytes the deploy wrote.
    func testEveryRecordedPathIsARealFileInTheRecordedDestination() async throws {
        try await deploy()
        let op: UndoOp = try folderOp()
        XCTAssertEqual(op.destination, sectionFolder.path, "the folder the deploy copied into")
        let destination: URL = URL(fileURLWithPath: try XCTUnwrap(op.destination), isDirectory: true)
        let added: [String] = op.added ?? []
        XCTAssertEqual(Set(added), ["extra/deep/page.html", "new.html", "extra/deep", "extra"])
        XCTAssertEqual(Array(added.suffix(2)), ["extra/deep", "extra"], "folders after the files, deepest first")
        for path in added {
            let url: URL = destination.appendingPathComponent(path)
            XCTAssertTrue(isAFile(url) || isAFolder(url), "added \(path) is in the destination")
        }
        let keptFiles: [String: String] = op.keptFiles ?? [:]
        XCTAssertEqual(Set(keptFiles.keys), ["index.html", "lessons/one.html", "lessons/gone.html"])
        let written: [String: String] = op.written ?? [:]
        XCTAssertEqual(
            Set(written.keys), ["index.html", "lessons/one.html", "new.html", "extra/deep/page.html"],
            "every file the deploy wrote is hashed where it wrote it"
        )
        for (path, sha) in written {
            let url: URL = destination.appendingPathComponent(path)
            XCTAssertTrue(isAFile(url), "written \(path) is a real file in the destination")
            XCTAssertEqual(UndoHash.sha256(ofFileAt: url), sha, path)
        }
        XCTAssertTrue(UndoDeployStep.folderShapeIsKnown(op), "\(op)")
    }

    /// Undo puts the section folder back exactly; Redo makes it the
    /// deploy's again; a second Undo puts it back again.
    func testUndoAndRedoOfARealFolderDeploy() async throws {
        try await deploy()
        let deployed: [String: Data] = files(under: sectionFolder)
        XCTAssertNotEqual(deployed, siteBefore, "the deploy changed the folder")
        try await choose(.backward)
        XCTAssertEqual(said, [], "a folder Undo that goes in says nothing")
        XCTAssertEqual(files(under: sectionFolder), siteBefore, "the section folder is exactly as before the deploy")
        XCTAssertFalse(isAFolder(sectionFolder.appendingPathComponent("extra")), "the folders the deploy added are gone")
        XCTAssertNotNil(try redoCandidate(), "Redo Deploy is offered")
        try await choose(.forward)
        XCTAssertEqual(said, [])
        XCTAssertEqual(files(under: sectionFolder), deployed, "the section folder is exactly as the deploy left it")
        try await choose(.backward)
        XCTAssertEqual(files(under: sectionFolder), siteBefore, "and a second Undo puts it back again")
    }
}
