import Foundation

/// A front page left refused, remembered in the course until it is put right
/// (#1175, rulings 227.5, 230.1 and 230.2; `class-planning.json` →
/// `sectionIndexPointer.whenItCannotFollow.afterDone`). A change moved a
/// section's pages, the front page could not follow, and the teacher pressed
/// Done, or it was an assistant that was refused it. The next time that
/// section is previewed or deployed, a scheduled deploy included, the front
/// page alone is changed first, and nothing is said.
///
/// **Only while it still shows the class it was refused with.** Never "the
/// newest class is not shown, so change it": another class there is one the
/// teacher chose.
///
/// The record is `file-formats.json` → `frontPageLeftBehind`: Plantoir's own
/// memory, so no Undo step and never the build's.
enum FrontPageLeftBehind {

    // MARK: - Functions: the record

    nonisolated static func fileURL(courseDirectory: URL, section: Int) -> URL {
        return courseDirectory
            .appendingPathComponent(".publish_state")
            .appendingPathComponent("section\(section).front-page-left-behind.json")
    }

    /// The class the front page showed when it was refused, by its file's
    /// name without `.md`, or nil when nothing is remembered.
    nonisolated static func refusedWith(courseDirectory: URL, section: Int) -> String? {
        guard let data = try? Data(contentsOf: fileURL(courseDirectory: courseDirectory, section: section)),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let shown = object["refusedWith"] as? String else {
            return nil
        }
        return shown
    }

    /// Remembers it, in place of an earlier one. False when it could not be
    /// written: the front page is then left as it is, as before rulings 227
    /// and 230. A course kept for reference is never written.
    @discardableResult
    static func remember(refusedWith shown: String, forSection sectionNumber: Int, in course: Course) -> Bool {
        if course.isKeptForReference {
            return false
        }
        let place: URL = fileURL(courseDirectory: course.directoryURL, section: sectionNumber)
        let object: [String: Any] = ["version": 1, "refusedWith": shown]
        do {
            let folder: URL = place.deletingLastPathComponent()
            if !FileManager.default.fileExists(atPath: folder.path) {
                // This folder alone: a course that has gone is not made anew.
                try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
            }
            let data: Data = try JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys])
            try data.write(to: place, options: [.atomic])
            return true
        } catch {
            return false
        }
    }

    /// Done on a sheet's message: through its window's commands, which then
    /// know what the course remembers, or straight into the course.
    static func leave(_ behind: FrontPageStillShows, in course: Course, windowsVerbs verbs: SectionVerbs?) {
        if let verbs {
            verbs.leaveTheFrontPageBehind(behind)
            return
        }
        remember(refusedWith: behind.stillShows, forSection: behind.sectionNumber, in: course)
    }

    nonisolated static func forget(courseDirectory: URL, section: Int) {
        try? FileManager.default.removeItem(at: fileURL(courseDirectory: courseDirectory, section: section))
    }

    /// Forgets it once the front page has gone in, is right, or shows
    /// another class than the one it was refused with; and a record that was
    /// read and names no class. One that cannot be read just now is kept.
    static func forgetUnlessStillBehind(forSection sectionNumber: Int, in course: Course) {
        guard !course.isKeptForReference else {
            return
        }
        guard let shown = refusedWith(courseDirectory: course.directoryURL, section: sectionNumber) else {
            let place: URL = fileURL(courseDirectory: course.directoryURL, section: sectionNumber)
            if (try? Data(contentsOf: place)) != nil {
                forget(courseDirectory: course.directoryURL, section: sectionNumber)
            }
            return
        }
        if SectionIndexPointer.lookAgain(atOneShowing: shown, forSection: sectionNumber, in: course) == .noLongerBehind {
            forget(courseDirectory: course.directoryURL, section: sectionNumber)
        }
    }

    // MARK: - Functions: the next preview or deploy

    /// Before the section is built: changes the front page as Try Again does,
    /// the front page alone and with no Undo step, and says nothing. Refused
    /// again, it is still remembered, and the preview or deploy goes on. True
    /// when the front page was written.
    @discardableResult
    static func putRight(forSection sectionNumber: Int, in course: Course) -> Bool {
        forgetUnlessStillBehind(forSection: sectionNumber, in: course)
        guard !course.isKeptForReference,
              let refusedWith = refusedWith(courseDirectory: course.directoryURL, section: sectionNumber) else {
            return false
        }
        guard case .changed(_, let nowShows) = SectionIndexPointer.repointIndex(forSection: sectionNumber, in: course) else {
            return false
        }
        forget(courseDirectory: course.directoryURL, section: sectionNumber)
        if let nowShows {
            ActivityTrail.note(
                .changedAFrontPageLeftBehind,
                "changed a front page left behind — \(nowShows) in place of \(refusedWith)",
                course: course.code, section: sectionNumber
            )
        }
        return true
    }

    // MARK: - Functions: Undo

    /// The change it was refused after is undone, so there is nothing left to
    /// put right: without this the next preview would replace a class the
    /// teacher may have chosen. One is remembered only from the newest change
    /// that moves the section's front page, so any such step undone is that
    /// one.
    nonisolated static func forget(
        afterTheUndoOf seq: Int, in journal: UndoJournal, resolveRoot: (UndoWorkingFolder) -> URL?
    ) {
        guard let record = (try? journal.read())?.records[seq],
              let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) else {
            return
        }
        for op in record.step.ops where op.knownKind == .recompute && op.maintainer == "sectionFrontPage" {
            guard let path = op.path, let sectionNumber = op.section else {
                continue
            }
            // courses/<CODE>/section<N>/index.md
            let parts: [Substring] = path.split(separator: "/", omittingEmptySubsequences: false)
            guard parts.count == 4, parts[0] == "courses" else {
                continue
            }
            let course: URL = root.appendingPathComponent("courses").appendingPathComponent(String(parts[1]))
            forget(courseDirectory: course, section: sectionNumber)
        }
    }
}
