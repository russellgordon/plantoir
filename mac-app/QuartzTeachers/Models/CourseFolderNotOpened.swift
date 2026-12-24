import Foundation

/// A deploy or a preview that stopped because Plantoir could not open one of
/// the course's folders (#870, rulings 209.23 and 211.4), read from the line
/// the shared build prints, and the words a teacher reads for it
/// (`contracts/shared-rules.json` → `folderNotOpened`).
///
/// The build looks into every folder the website is made from before it
/// changes anything, so nothing was built or sent: the website is as it was.
struct CourseFolderNotOpened: Equatable, Identifiable {

    // MARK: - Types

    /// What the build was for. The words are the raw values of the marker's
    /// `for`.
    nonisolated enum Purpose: String {
        case deploy
        case preview
    }

    // MARK: - Stored properties

    /// `folderNotOpened.marker.prefix`. The line is machinery and never shown.
    nonisolated static let markerPrefix: String = "PLANTOIR_FOLDER_NOT_OPENED:"

    /// `folderNotOpened.marker.trailLine`: never the folder's name, which is
    /// the teacher's.
    nonisolated static let trailSentence: String =
        "could not open one of the course's folders, so the website was not built"

    /// `folderNotOpened.words`, for the Mac: every reason is in two parts,
    /// the folder's name between them.
    nonisolated static let reasonStart: String = "Plantoir could not open the folder “"
    nonisolated static let showInFinder: String = "Show in Finder"
    nonisolated static let done: String = "Done"

    /// What stopped: the marker's word, except for a preview an assistant
    /// rebuilds, which is a `--build-only` run (`forAPreview()`).
    var purpose: Purpose

    /// The course's folder name, and the section being built.
    let course: String
    let section: Int

    /// The folder's place in the course, with "/" between names.
    let folder: String

    // MARK: - Computed properties

    nonisolated var id: String {
        return folder
    }

    /// The folder's own name: a teacher is never shown a path.
    nonisolated var folderName: String {
        return (folder as NSString).lastPathComponent
    }

    /// What happened, in one sentence.
    nonisolated var reason: String {
        return CourseFolderNotOpened.reasonStart + folderName + CourseFolderNotOpened.reasonEnd(for: purpose)
    }

    /// What to do about it.
    nonisolated var advice: String {
        return CourseFolderNotOpened.advice(for: purpose)
    }

    /// What happened and what to do, for the places that say it in a line.
    nonisolated var explanation: String {
        return reason + " " + advice
    }

    // MARK: - Functions

    nonisolated static func reasonEnd(for purpose: Purpose) -> String {
        switch purpose {
        case .deploy:
            return "”, so the website was left as it was."
        case .preview:
            return "”."
        }
    }

    nonisolated static func advice(for purpose: Purpose) -> String {
        let steps: String = "In the Finder, select the folder and choose File ▸ Get Info. "
            + "Under Sharing & Permissions, give yourself Read & Write. "
        switch purpose {
        case .deploy:
            return steps + "Then deploy again."
        case .preview:
            return steps + "Then preview again."
        }
    }

    /// The sheet's title, with the course as a teacher knows it.
    nonisolated func title(course: String, section: String) -> String {
        switch purpose {
        case .deploy:
            return "\(course) Section \(section) was not deployed."
        case .preview:
            return "\(course) Section \(section) could not be previewed."
        }
    }

    /// All of it in one paragraph: what an assistant that asked is told, and
    /// what is said of a deploy set for later.
    nonisolated func answer(course: String, section: String) -> String {
        return title(course: course, section: section) + " " + explanation
    }

    /// The same folder, said as a preview's: an assistant's rebuild runs as a
    /// deploy's build does, and only its caller knows it was not one.
    nonisolated func forAPreview() -> CourseFolderNotOpened {
        var preview: CourseFolderNotOpened = self
        preview.purpose = .preview
        return preview
    }

    /// Where the folder is on this Mac.
    nonisolated func folderURL(inCourseAt courseDirectory: URL) -> URL {
        return courseDirectory.appendingPathComponent(folder, isDirectory: true)
    }

    /// The same, read from the sentence the build printed: the console, and
    /// the record kept of a run, hold that line and not the machine one.
    nonisolated static func explanation(in output: String) -> String? {
        for line in SiteHealthFinding.linesOf(output) {
            if !line.contains(reasonStart) {
                continue
            }
            let sentence: String = FailureExplainer.liftedSentence(from: Substring(line))
            // A deploy's first: its ending is the longer of the two.
            for purpose in [Purpose.deploy, Purpose.preview] {
                if sentence.hasSuffix(reasonEnd(for: purpose)) {
                    return sentence + " " + advice(for: purpose)
                }
            }
        }
        return nil
    }

    /// The trouble in a build's output, or nil when it is another one. A
    /// line that is not whole is not read.
    nonisolated static func reading(_ output: String) -> CourseFolderNotOpened? {
        for line in SiteHealthFinding.linesOf(output) {
            guard let prefixRange = line.range(of: markerPrefix) else {
                continue
            }
            let payload: Data = Data(line[prefixRange.upperBound...].utf8)
            guard let object = try? JSONSerialization.jsonObject(with: payload) as? [String: Any],
                  let purpose = Purpose(rawValue: object["for"] as? String ?? ""),
                  let course = object["course"] as? String,
                  let section = object["section"] as? Int,
                  let folder = object["folder"] as? String, !folder.isEmpty else {
                continue
            }
            return CourseFolderNotOpened(purpose: purpose, course: course, section: section, folder: folder)
        }
        return nil
    }

    /// The same for a run that has ended by failing: never for one still
    /// running or stopped on purpose.
    @MainActor
    static func reading(theEndOf runner: ScriptRunner) -> CourseFolderNotOpened? {
        guard !runner.isRunning, !runner.isBetweenPhases, let exitCode = runner.lastExitCode, exitCode != 0 else {
            return nil
        }
        if runner.wasCancelled || runner.wasStoppedByUser || runner.wasClosedForADeploy {
            return nil
        }
        return runner.folderNotOpened
    }

    /// Writes the stop onto the trail, from the console of a run the app
    /// started and from the log of a deploy set for later.
    nonisolated static func noteOnTheTrail(from text: String) {
        guard let found = reading(text) else {
            return
        }
        ActivityTrail.note(
            .folderCouldNotBeOpenedForABuild, trailSentence, course: found.course, section: found.section
        )
    }
}
