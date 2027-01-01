import Foundation

/// What `typeset_pdf` and `picture_of_pdf_page` answer (#1254): a `.tex` file
/// in the course's folder for materials made into a PDF, and a page of a PDF
/// made into a picture, in the website builder, with nothing installed on the
/// Mac. The sentences are `assist-cases.json` →
/// `outsideAssistantTools.materials.says`; all but one come from `setup.sh`
/// and the program it runs.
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

    // MARK: - Functions

    static func pdfArguments(folder: String, file: String) -> [String] {
        return ["--typeset-pdf", wholePath(folder), file]
    }

    static func pictureArguments(folder: String, file: String, page: String) -> [String] {
        return ["--picture-of-page", wholePath(folder), file, page]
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

    /// An assistant may write the home folder as `~`.
    private static func wholePath(_ folder: String) -> String {
        return (folder as NSString).expandingTildeInPath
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
