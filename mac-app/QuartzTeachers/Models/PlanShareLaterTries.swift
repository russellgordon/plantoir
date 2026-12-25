import Foundation
import Observation

/// The later tries at a stopped share of unit plans (#992, rulings 191 and
/// 197; contracts/shared-rules.json → unitPlanning.share.stopPutsBack
/// .laterTries): as a working folder opens, and then every three minutes with
/// `PlanShareWatcher`'s rounds, each share still to be put back is put back,
/// and one past its point of no return is finished. Nobody asked for these,
/// so no sheet opens and nothing is said but what the Planning tab shows, and
/// a quit leaves one to the next opening without a question (ruling 209.11).
@MainActor
@Observable
final class PlanShareLaterTries {

    // MARK: - Stored properties

    static let shared: PlanShareLaterTries = PlanShareLaterTries()

    /// The folder of the course a try is running for now, whose share bar is
    /// grey meanwhile.
    private(set) var courseFolder: String?

    /// Moves when a try ends, so the share bar reads its files again.
    private(set) var triesEnded: Int = 0

    /// The before files whose last try failed: until one succeeds, the tries
    /// after it are not on the trail.
    @ObservationIgnored private var failedLastTime: Set<URL> = []

    /// The latest round, which the next one waits for: never two at once,
    /// whichever windows are open.
    @ObservationIgnored private var latestRound: Task<Void, Never>?

    // MARK: - Functions

    /// One round over a folder's courses, after any other has ended. A try
    /// that has begun is let finish when the folder's window closes: stopped
    /// part way it would only be due again.
    func round(folder: URL, courses: [Course], cloudflareAccountID: String, isTheOpening: Bool) async {
        let before: Task<Void, Never>? = latestRound
        let round: Task<Void, Never> = Task { @MainActor in
            await before?.value
            for course in courses {
                for year in PlanShareLaterTries.yearsDue(course, isTheOpening: isTheOpening) {
                    if Task.isCancelled || FolderRenameRun.quitIsGoingAhead {
                        return
                    }
                    await self.tryOnce(course, folder: folder, year: year, cloudflareAccountID: cloudflareAccountID)
                }
            }
        }
        latestRound = round
        await withTaskCancellationHandler {
            await round.value
        } onCancel: {
            round.cancel()
        }
    }

    /// The school years of a course a try has something to do for, newest
    /// first. A reference course has none (laterTries.referenceCourses,
    /// #1181): the launcher refuses one, so a try could never succeed.
    static func yearsDue(_ course: Course, isTheOpening: Bool) -> [Int] {
        if course.isKeptForReference {
            return []
        }
        var years: [Int] = []
        for (year, before) in PlanShareBefore.all(courseDirectory: course.directoryURL) {
            if before.isDue(isTheOpening: isTheOpening) {
                years.append(year)
            }
        }
        years.sort(by: >)
        return years
    }

    /// One try. A share or deploy of the course running anywhere waits for
    /// the next round: a share under way has the same file beside its marker.
    private func tryOnce(_ course: Course, folder: URL, year: Int, cloudflareAccountID: String) async {
        if PlanShareWatcher.isHeld(course, folder: folder) {
            return
        }
        let planRunner: PlanShareRunner = PlanShareRunner()
        let beforeFile: URL = PlanShareBefore.url(courseDirectory: course.directoryURL, year: year)
        planRunner.runner.isRecordedOnlyIfItSucceeds = failedLastTime.contains(beforeFile)
        courseFolder = course.directoryURL.path
        let hasStarted: Bool = planRunner.putBack(
            course: course, folder: folder, year: year, cloudflareAccountID: cloudflareAccountID, showsTheSheet: false
        )
        if hasStarted {
            _ = await planRunner.runner.waitUntilFinished()
            planRunner.finished()
            if planRunner.runner.lastExitCode == 0 {
                failedLastTime.remove(beforeFile)
            } else {
                failedLastTime.insert(beforeFile)
            }
        }
        courseFolder = nil
        triesEnded += 1
        PlanShareWatcher.shared.read(course)
    }
}
