import Foundation

/// What `typeset_pdf` and `picture_of_pdf_page` answer (#1254): a `.tex` file
/// in the course's folder for materials made into a PDF, and a page of a PDF
/// made into a picture, in the website builder, with nothing installed on the
/// Mac. The sentences are `assist-cases.json` →
/// `outsideAssistantTools.materials.says`; all but three come from
/// `setup.sh` and the program it runs.
nonisolated enum AssistMaterials {

    // MARK: - Types

    /// How one run of the launcher ended.
    struct Answer: Equatable, Sendable {

        // MARK: - Stored properties

        let succeeded: Bool
        let message: String
    }

    // MARK: - Stored properties

    /// What begins each line of the launcher's that is for the assistant.
    static let saidAfter: String = "PLANTOIR_MATERIALS: "

    /// The launcher ended and said nothing about the file: the website builder
    /// could not be started or built.
    static let builderNotReady: String =
        "Nothing was made, because Plantoir’s website builder could not be started on this computer. "
        + "Ask the teacher to preview a section in Plantoir, which says what is wrong, then try again."

    static let insideACourse: String =
        "“{folder}” is inside a course. Handouts and vocabulary sets are kept outside the courses. "
        + "Use the course’s folder for materials."

    static let folderHoldsTooMuch: String =
        "“{folder}” holds the teacher’s whole home folder, and a .tex file can read everything in the folder "
        + "it is given. Use the course’s folder for materials."

    // MARK: - Functions

    static func pdfArguments(folder: String, file: String, in workspaceURL: URL) -> [String] {
        return ["--typeset-pdf", wholePath(folder, in: workspaceURL), file]
    }

    static func pictureArguments(folder: String, file: String, page: String, in workspaceURL: URL) -> [String] {
        return ["--picture-of-page", wholePath(folder, in: workspaceURL), file, page]
    }

    /// Why a PDF may not be made here, or nil. `typeset_pdf` names no course,
    /// so no gate on a course holds it back; this is what keeps it out of
    /// one. A file inside a course can reach the class website, and a course
    /// kept for reference stays as it is.
    static func reasonNotToWrite(folder: String, file: String, in workspaceURL: URL) -> String? {
        let place: URL = URL(fileURLWithPath: wholePath(folder, in: workspaceURL), isDirectory: true)
        let pdf: URL = place.appendingPathComponent(file).standardizedFileURL
        let courses: URL = workspaceURL.appendingPathComponent("courses", isDirectory: true).standardizedFileURL
        if holds(courses, pdf) || isInsideACourse(pdf) {
            return insideACourse.replacingOccurrences(of: "{folder}", with: folder)
        }
        // A .tex file may run programs (minted does), and they can read all
        // of the folder it is given.
        let home: URL = FileManager.default.homeDirectoryForCurrentUser.standardizedFileURL
        if holds(place.standardizedFileURL, home) {
            return folderHoldsTooMuch.replacingOccurrences(of: "{folder}", with: folder)
        }
        return nil
    }

    /// What the assistant is told, out of everything the launcher printed.
    static func answer(succeeded: Bool, output: String) -> Answer {
        var said: [String] = []
        for line in output.components(separatedBy: .newlines) where line.hasPrefix(saidAfter) {
            said.append(String(line.dropFirst(saidAfter.count)))
        }
        if said.isEmpty {
            return Answer(succeeded: false, message: builderNotReady)
        }
        return Answer(succeeded: succeeded, message: said.joined(separator: "\n"))
    }

    /// The folder may be a name, which is a folder inside the working folder
    /// (#1257 records it so), and an assistant may write the home folder as `~`.
    private static func wholePath(_ folder: String, in workspaceURL: URL) -> String {
        if folder.hasPrefix("/") || folder.hasPrefix("~") {
            return (folder as NSString).expandingTildeInPath
        }
        return workspaceURL.appendingPathComponent(folder, isDirectory: true).standardizedFileURL.path
    }

    /// Whether `outer` is `inner` or has it somewhere inside. Capital letters
    /// do not tell two folders apart on a Mac's disk.
    private static func holds(_ outer: URL, _ inner: URL) -> Bool {
        let outerParts: [String] = outer.pathComponents
        let innerParts: [String] = inner.pathComponents
        if outerParts.count > innerParts.count {
            return false
        }
        for (index, part) in outerParts.enumerated() {
            if part.compare(innerParts[index], options: .caseInsensitive) != .orderedSame {
                return false
            }
        }
        return true
    }

    /// A course of any working folder, known by its settings file.
    private static func isInsideACourse(_ file: URL) -> Bool {
        var folder: URL = file.deletingLastPathComponent()
        while folder.pathComponents.count > 1 {
            let settings: URL = folder.appendingPathComponent("course_config.json")
            if FileManager.default.fileExists(atPath: settings.path) {
                return true
            }
            folder = folder.deletingLastPathComponent()
        }
        return false
    }
}

/// Runs the launcher for `AssistMaterials`. A seam, so a test can ask for a
/// PDF without a website builder.
@MainActor
protocol AssistMaterialsWork {

    // MARK: - Functions

    func run(arguments: [String], in workspaceURL: URL) async -> AssistMaterials.Answer
}

/// The real thing: the working folder's own `setup.sh`, through the same
/// `ScriptRunner` a preview uses.
@MainActor
final class AssistMaterialsLauncher: AssistMaterialsWork {

    // MARK: - Functions

    func run(arguments: [String], in workspaceURL: URL) async -> AssistMaterials.Answer {
        // The app's own copy of the folder's tools is waited for (#476).
        await ToolchainReadiness.shared.waitUntilReady(workspaceURL)
        let runner: ScriptRunner = ScriptRunner()
        runner.run(scriptNamed: "setup.sh", arguments: arguments, workingDirectory: workspaceURL)
        if let problem = runner.launchProblem {
            return AssistMaterials.Answer(succeeded: false, message: problem)
        }
        let succeeded: Bool = await runner.waitUntilFinished()
        return AssistMaterials.answer(
            succeeded: succeeded, output: runner.transcript.recentText(maximumCharacters: 20_000)
        )
    }
}
