import Foundation
import Observation

/// Looks again, every few minutes while a working folder is open and once as
/// it opens, at unit plans whose address may still be open (#1087, Russell's
/// ruling 187), and keeps which courses have such plans for the sidebar's
/// warning symbol. What a look does and never does is `PlanAddressLook`.
@MainActor
@Observable
final class PlanShareWatcher {

    // MARK: - Stored properties

    static let shared: PlanShareWatcher = PlanShareWatcher()

    /// The newest school year whose plans may still be open, by the course
    /// folder's path; a course with none is absent. Kept here so a sidebar
    /// row reads no file as it draws.
    private(set) var yearsStillOpen: [String: Int] = [:]

    /// Moves when a look cleared a notice, so the share bar reads its
    /// markers again.
    private(set) var noticesCleared: Int = 0

    /// The latest round, which the next one waits for: never two at once,
    /// whichever windows are open.
    @ObservationIgnored private var latestRound: Task<Void, Never>?

    // MARK: - Functions

    /// Looks now, then again `PlanAddressLook.everyMinutes` after each round
    /// ends, until the task is cancelled: the window's folder has closed.
    func watch(
        folder: URL,
        courses: @escaping @MainActor () -> [Course],
        asking: @escaping @MainActor () -> any PlanAddressAsking,
        puttingBack: @escaping @MainActor (_ isTheOpening: Bool) async -> Void = { (_: Bool) in },
        rest: @escaping @MainActor () async throws -> Void = PlanShareWatcher.restBetweenRounds
    ) async {
        var isTheOpening: Bool = true
        while !Task.isCancelled {
            // A stopped share first: while one is still to be put back, what
            // the year's marker says is not looked at (#992).
            await puttingBack(isTheOpening)
            isTheOpening = false
            await round(folder: folder, courses: courses(), asking: asking())
            do {
                try await rest()
            } catch {
                return
            }
        }
    }

    /// The genuine interval between two rounds, which waits for nothing.
    static func restBetweenRounds() async throws {
        try await Task.sleep(for: .seconds(PlanAddressLook.everyMinutes * 60))
    }

    /// One round, after any other has ended.
    func round(folder: URL, courses: [Course], asking: any PlanAddressAsking) async {
        // Every row's symbol first: a look at one course can take a minute.
        for course in courses {
            read(course)
        }
        let before: Task<Void, Never>? = latestRound
        let round: Task<Void, Never> = Task { @MainActor in
            await before?.value
            for course in courses {
                if Task.isCancelled {
                    return
                }
                await self.lookAgain(at: course, folder: folder, asking: asking)
            }
        }
        latestRound = round
        await withTaskCancellationHandler {
            await round.value
        } onCancel: {
            round.cancel()
        }
    }

    /// One course's plans with a notice, each year on its own.
    func lookAgain(at course: Course, folder: URL, asking: any PlanAddressAsking) async {
        for plans in PlanAddressLook.plans(courseDirectory: course.directoryURL) {
            let before: PlanShareBefore? = PlanShareBefore.read(courseDirectory: course.directoryURL, year: plans.year)
            if before?.phase == .sending || before?.phase == .closing {
                continue
            }
            let isClosed: Bool = await PlanAddressLook.everyAddressIsClosed(plans, asking: asking) {
                return !PlanShareWatcher.isHeld(course, folder: folder)
            }
            // Nothing is awaited from here to the write, so no share this
            // Plantoir starts can come between.
            if !isClosed || Task.isCancelled || PlanShareWatcher.isHeld(course, folder: folder) {
                continue
            }
            if PlanAddressLook.clearTheNotice(plans) {
                noticesCleared += 1
                if let found = PlanAddressLook.trailLine(for: plans, courseCode: course.code) {
                    ActivityTrail.note(found.event, found.line)
                }
            }
        }
        read(course)
    }

    /// Whether a deploy or share of the course runs, here or in another
    /// program.
    static func isHeld(_ course: Course, folder: URL) -> Bool {
        if CourseActivity.coursePublishIsRunning(folderPath: folder.path, courseCode: course.code) {
            return true
        }
        let elsewhere: [WorkLeaseFiles.Holding] = WorkLeaseFiles.heldElsewhere(
            courseCode: course.code, coursesDirectory: course.directoryURL.deletingLastPathComponent()
        )
        for holding in elsewhere {
            if holding.kind == WorkLeaseFiles.publishKind {
                return true
            }
        }
        return false
    }

    /// Reads which of a course's years may still be open: as a round looks
    /// at the course, and when a share of it ends.
    func read(_ course: Course) {
        let year: Int? = PlanSharing.newestYearStillOpen(PlanSharing.markers(courseDirectory: course.directoryURL))
        if yearsStillOpen[course.directoryURL.path] != year {
            yearsStillOpen[course.directoryURL.path] = year
        }
    }

    /// The words of a course row's warning symbol, or nil for none.
    func courseRowMark(for course: Course) -> String? {
        guard let year = yearsStillOpen[course.directoryURL.path] else {
            return nil
        }
        return PlanSharingWording.courseRowMark.replacingOccurrences(of: "{year}", with: PlanSharing.yearLabel(year))
    }
}

/// What a window's watch depends on: a folder closing, or a course coming,
/// going or being renamed, ends the watch and begins another.
struct PlanShareWatchedFolder: Equatable {

    // MARK: - Stored properties

    let folder: URL?
    let courseCodes: [String]

    // MARK: - Initializer

    init(folder: URL?, courses: [Course]) {
        self.folder = folder
        var codes: [String] = []
        for course in courses {
            codes.append(course.code)
        }
        courseCodes = codes
    }
}
