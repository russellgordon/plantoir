import Foundation

/// A deploy that stopped because Plantoir could not open one of the course's
/// folders (#870, ruling 209.23), read from the line the shared build prints,
/// and the words a teacher reads for it
/// (`contracts/shared-rules.json` → `folderNotOpened`).
///
/// The build looks into every folder the website is made from before it
/// changes anything, so nothing was built or sent: the website is as it was.
struct DeployFolderNotOpened: Equatable, Identifiable {

    // MARK: - Stored properties

    /// `folderNotOpened.marker.prefix`. The line is machinery and never shown.
    nonisolated static let markerPrefix: String = "PLANTOIR_FOLDER_NOT_OPENED:"

    /// `folderNotOpened.marker.trailLine`: never the folder's name, which is
    /// the teacher's.
    nonisolated static let trailSentence: String =
        "could not open one of the course's folders, so the website was not built"

    /// `folderNotOpened.words`, for the Mac: the reason is in two parts, the
    /// folder's name between them.
    nonisolated static let reasonStart: String = "Plantoir could not open the folder “"
    nonisolated static let reasonEnd: String = "”, so the website was left as it was."
    nonisolated static let advice: String =
        "In the Finder, select the folder and choose File ▸ Get Info. "
        + "Under Sharing & Permissions, give yourself Read & Write. Then deploy again."
    nonisolated static let showInFinder: String = "Show in Finder"
    nonisolated static let done: String = "Done"

    /// The course's folder name, and the section being deployed.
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
        return DeployFolderNotOpened.reasonStart + folderName + DeployFolderNotOpened.reasonEnd
    }

    /// What happened and what to do, for the places that say it in a line.
    nonisolated var explanation: String {
        return DeployFolderNotOpened.explanation(reason: reason)
    }

    // MARK: - Functions

    /// The sheet's title, with the course as a teacher knows it.
    nonisolated static func title(course: String, section: String) -> String {
        return "\(course) Section \(section) was not deployed"
    }

    /// What an assistant that asked for the deploy is told.
    nonisolated func answer(course: String, section: String) -> String {
        return DeployFolderNotOpened.title(course: course, section: section) + ". " + explanation
    }

    /// Where the folder is on this Mac.
    nonisolated func folderURL(inCourseAt courseDirectory: URL) -> URL {
        return courseDirectory.appendingPathComponent(folder, isDirectory: true)
    }

    nonisolated static func explanation(reason: String) -> String {
        return reason + " " + advice
    }

    /// The same, read from the sentence the build printed: the console, and
    /// the record kept of a run, hold that line and not the machine one.
    nonisolated static func explanation(in output: String) -> String? {
        for line in SiteHealthFinding.linesOf(output) {
            if line.contains(reasonStart) && line.contains(reasonEnd) {
                return explanation(reason: FailureExplainer.liftedSentence(from: Substring(line)))
            }
        }
        return nil
    }

    /// The trouble in a deploy's output, or nil when it is another one. A
    /// line that is not whole is not read.
    nonisolated static func reading(_ output: String) -> DeployFolderNotOpened? {
        for line in SiteHealthFinding.linesOf(output) {
            guard let prefixRange = line.range(of: markerPrefix) else {
                continue
            }
            let payload: Data = Data(line[prefixRange.upperBound...].utf8)
            guard let object = try? JSONSerialization.jsonObject(with: payload) as? [String: Any],
                  let course = object["course"] as? String,
                  let section = object["section"] as? Int,
                  let folder = object["folder"] as? String, !folder.isEmpty else {
                continue
            }
            return DeployFolderNotOpened(course: course, section: section, folder: folder)
        }
        return nil
    }

    /// The same for a run that has ended by failing: never for one still
    /// running or stopped on purpose.
    @MainActor
    static func reading(theEndOf runner: ScriptRunner) -> DeployFolderNotOpened? {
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
            .folderCouldNotBeOpenedForADeploy, trailSentence, course: found.course, section: found.section
        )
    }
}
