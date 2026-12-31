import Foundation

/// Keeps a course's record of pages as they came (`PagesAsTheyCame`) true
/// when Plantoir itself writes the text of a page (#1194,
/// `pagesAsTheyCame.whoWritesIt`): the new digest is added in the same step
/// as the page, so Undo of the step finds and leaves every file as it was.
///
/// Nothing is ever taken out. A record that cannot be read or written stops
/// nothing and is not said: all it costs is a tip that stays away.
///
/// Not for the form of the curriculum connections: that change is outside
/// Undo, and is read instead (`pagesAsTheyCame.eitherForm`).
nonisolated struct PagesAsTheyCameInAStep {

    // MARK: - Stored properties

    private let place: URL
    private let record: Data?
    private let known: Set<String>
    private let canBeWritten: Bool
    private var added: Set<String> = []

    // MARK: - Computed properties

    /// The record as the step will leave it; `record` itself when nothing new
    /// is in it.
    var recordAfter: Data? {
        return PagesAsTheyCame.adding(added, to: record)
    }

    // MARK: - Initializer

    /// Reads the record of the course in `courseFolder` as it is now. One
    /// kept in iCloud only is not brought down.
    init(courseFolder: URL) {
        self.place = PagesAsTheyCame.recordURL(inCourseAt: courseFolder)
        self.record = PageUses.readIfHere(place)
        self.known = PagesAsTheyCame.digests(in: record)
        if record == nil {
            self.canBeWritten = !FileManager.default.fileExists(atPath: place.path)
        } else {
            self.canBeWritten = FileManager.default.isWritableFile(atPath: place.path)
        }
    }

    // MARK: - Functions

    /// Whether a page of this course is as it came.
    func isAsItCame(_ page: Data) -> Bool {
        return PagesAsTheyCame.isAsItCame(page, digests: known)
    }

    /// Plantoir changes a page from `before` to `after`: still as it came if
    /// it was. A page the teacher changed is left out.
    mutating func changed(from before: Data, to after: Data) {
        if isAsItCame(before) {
            made(after)
        }
    }

    /// Plantoir writes a page of its own, or brings in one that was as it
    /// came where it was.
    mutating func made(_ page: Data) {
        if let digest = PagesAsTheyCame.digest(of: page) {
            added.insert(digest)
        }
    }

    /// Plans the record into the step, when it holds something new.
    func plan(into step: JournaledStep) {
        if added.isSubset(of: known) || !canBeWritten {
            return
        }
        guard let after = recordAfter else {
            return
        }
        if let record {
            step.write(after, to: place, plannedFrom: record)
        } else {
            step.writeNew(after, to: place)
        }
    }
}
