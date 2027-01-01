import Foundation

/// One file as it was before a change, and as the change left it.
struct AssistSavedFile: Equatable {

    // MARK: - Stored properties

    let fileURL: URL

    /// The whole file, before — or **nil when there was no file**, because the
    /// change CREATED it. Taking that back means deleting the page again
    /// rather than writing anything.
    ///
    /// Optional rather than an empty string on purpose: an empty page and an
    /// absent one are different states, and a change that created a page it
    /// then left empty must still be undone by deleting it.
    let before: String?

    /// The whole file, after — kept so an undo can tell "nobody has touched
    /// this since" from "the teacher has been editing it in Obsidian".
    ///
    /// Optional for the same reason `before` is, and it is what lets a MOVE be
    /// recorded: a move is two entries, the source with `after: nil` and the
    /// destination with `before: nil`. Until 2026-09-08 this was a plain
    /// `String`, so the source half of a move could not be expressed at all —
    /// the file is gone from there, it reads back as nil, and nil matches no
    /// `String`, so `undo()` skipped it every time. Cutting a section loose
    /// from its website is a move, and Windows' undo has always put the
    /// section back on last year's site; this is what lets the mac do the
    /// same. No logic below changed: `undo()` already compared an optional
    /// `current` against this, and already deletes when `before` is nil.
    let after: String?

    /// The permissions of a file the change moved away or removed (#961),
    /// as `UndoFilePermissions` spells them: `deploy.py` saves a Cloudflare
    /// marker readable by the teacher alone, and an undo puts it back so.
    /// Nil for the plain ones.
    var permissions: String? = nil

    /// Set on a rollover's website record (#959), which never holds its
    /// change on the list.
    var standsApart: AssistStandsApart? = nil
}

/// How a rollover's website record stands apart from the rest of its change,
/// as the Undo list's `moveApart` and `setAside` do (#959, Round 42 number
/// 13): changed since, it is left where it is and the change still comes off
/// the list. The rows are `contracts/assist-cases.json` →
/// `undoFiles.websiteGivenUp`.
nonisolated enum AssistStandsApart: Equatable {

    /// The record of the website the section deploys to. When one is changed
    /// since, every one of the change is left: the website is given up.
    case website

    /// An old record no deploy reads: judged on its own.
    case noDeployReads
}

/// What kind of change an `AssistChange` was, so an undo from either surface
/// can say which event it was undoing (#96). An enum rather than a Bool, so a
/// third kind is a case rather than a second flag.
nonisolated enum AssistChangeKind: Equatable {

    /// Everything the assistant has always recorded.
    case ordinary

    /// A section got ready for the start of the year, in one act.
    case startOfYear
}

/// One thing the assistant did, in a form that can be taken straight back.
struct AssistChange: Equatable {

    // MARK: - Stored properties

    /// What was done, as a past-tense clause with no course and no section:
    /// "hid Unit 4, Day 23", "added 2 curriculum expectations to
    /// “Journal Checklist”".
    ///
    /// Written to be DROPPED INTO A SENTENCE rather than shown on its own,
    /// which is the whole reason it is stored separately from `description`.
    /// The undo used to read "Undid unpublished 2 pages in ADA1O Section 1." —
    /// a past-tense clause pushed into a slot that wanted a noun, reported by a
    /// teacher. A clause that only ever appears inside a sentence somebody
    /// wrote on purpose cannot come out ungrammatical.
    ///
    /// It names the PAGES while there are few enough to name, because "2
    /// pages" is not what the teacher asked for and not what they will
    /// recognise a minute later — they asked to unpublish Unit 4, Day 23.
    let whatHappened: String

    /// The same clause in the course's own noun (#1031): `whatHappened` is
    /// the class form the model reads. The same words outside a club.
    let whatHappenedForTheTeacher: String

    /// Which section it happened in — so an undo can put that section's
    /// preview back, which it could not do while a change knew only its files.
    let courseCode: String
    let sectionNumber: Int

    /// Whether taking this back should stop and rebuild the section's preview.
    ///
    /// Set to whatever the CHANGE ITSELF did, so an undo costs a teacher the
    /// same rebuild the original cost them and no more. Publishing and hiding
    /// pages rebuild, so their undo rebuilds. Creating a class page does not —
    /// it arrives unpublished, so nothing about the site changes — and neither
    /// should deleting it again. A blanket rebuild would make "undo that" the
    /// slowest thing in the window for the one change that needs it least.
    let rebuildsThePreview: Bool

    let files: [AssistSavedFile]

    /// Which kind of change this was. `.ordinary` unless said otherwise.
    let kind: AssistChangeKind

    /// Whether the change belongs to the COURSE rather than to one section —
    /// the How I Teach page (#209), which is one page per course. Such a
    /// change still carries a section number, because an undo entry and a
    /// backup name need one, but `description` does not say it: "wrote the
    /// How I Teach page in ICS4U Section 1" would be wrong about a page that
    /// belongs to every section (#209 plan review, item 6).
    var appliesToTheWholeCourse: Bool = false

    /// When the conversation made it, for `list_recent_changes`; set as it is
    /// recorded.
    var madeAt: Date? = nil

    // MARK: - Computed properties

    /// The same clause with the section on the end, for anywhere that has not
    /// already said which section it is talking about: "hid Unit 4,
    /// Day 23 in ADA1O Section 1". A change to the whole course names the
    /// course alone.
    var description: String {
        if appliesToTheWholeCourse {
            return "\(whatHappened) in \(courseCode)"
        }
        return "\(whatHappened) in \(courseCode) Section \(sectionNumber)"
    }

    // MARK: - Initializer

    init(whatHappened: String,
         whatHappenedForTheTeacher: String? = nil,
         courseCode: String,
         sectionNumber: Int,
         rebuildsThePreview: Bool,
         files: [AssistSavedFile],
         appliesToTheWholeCourse: Bool = false,
         kind: AssistChangeKind = .ordinary) {
        self.whatHappened = whatHappened
        self.whatHappenedForTheTeacher = whatHappenedForTheTeacher ?? whatHappened
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.rebuildsThePreview = rebuildsThePreview
        self.files = files
        self.appliesToTheWholeCourse = appliesToTheWholeCourse
        self.kind = kind
    }
}

/// What an undo does with one saved file (#555), asked by the undo itself
/// (`AssistChangeHistory.undo()`).
/// The rows are `contracts/assist-cases.json` → `undoFiles.files`.
enum AssistUndoVerdict: String {

    /// The file is exactly as the change left it, so the copy from before is
    /// written back (or the page the change created is removed again).
    case putBack

    /// The file is ALREADY as it was before the change — an earlier press of
    /// Undo put it back, or the teacher did — so nothing is written, and it
    /// does not hold the change on the list. Until #555 such a file counted
    /// as "edited since", so a change that one press had taken back in part
    /// could never come off the list however the teacher tidied up.
    case alreadyBack

    /// The file is neither: the teacher has changed it since. Left exactly as
    /// it is, because putting the old copy back would throw newer work away.
    case leftAlone

    // MARK: - Functions

    /// Which of the three this file is, read off the disk now.
    ///
    /// **"No file" means the path is GONE**, never "could not be read as
    /// text". A folder, or a file that is not UTF-8, at the path reads back
    /// as nil through `String(contentsOf:)` exactly as an absent file does,
    /// and treating that nil as "absent" would call a created page that is
    /// still there "already back" and take the change off the list with the
    /// page never removed (#555 plan review, S1). So an unreadable file
    /// matches neither copy, and is left alone.
    ///
    /// **Both copies are compared, and "before" wins when both match.** They
    /// can only both match when the change left the file as it found it (an
    /// all-absent row is the plain case). Nothing would be written then, and
    /// checking "after" first would try to remove a file that is not there,
    /// fail, and hold the change on the list for ever (review S2).
    static func of(_ file: AssistSavedFile) -> AssistUndoVerdict {
        let matchesAfter: Bool = AssistUndoVerdict.disk(at: file.fileURL, holds: file.after)
        let matchesBefore: Bool = AssistUndoVerdict.disk(at: file.fileURL, holds: file.before)
        if matchesBefore {
            return .alreadyBack
        }
        if matchesAfter {
            return .putBack
        }
        return .leftAlone
    }

    /// Whether the disk holds this copy: `nil` is "there is nothing at this
    /// path at all", and text is "a readable file with exactly this text".
    private static func disk(at fileURL: URL, holds expected: String?) -> Bool {
        guard let expected else {
            return !FileManager.default.fileExists(atPath: fileURL.path)
        }
        var isFolder: ObjCBool = false
        if !FileManager.default.fileExists(atPath: fileURL.path, isDirectory: &isFolder) {
            return false
        }
        if isFolder.boolValue {
            return false
        }
        guard let current = try? String(contentsOf: fileURL, encoding: .utf8) else {
            return false
        }
        return current == expected
    }
}

/// Which of the assistant's sentences an undo is answered with — chosen in
/// one place so the conversation, the Section menu and the contract rows
/// (`undoFiles.presses`, by these names) agree. The raw values are the
/// `AssistWording` keys, except `gaveUpOnTheWebsite`, whose words are
/// `UndoNewWebsiteAfterRollOver.stillOnline`.
enum AssistUndoAnswer: String {

    /// There was nothing to take back.
    case nothingToUndo

    /// Nothing was written, because a file the change touched has been
    /// edited since. The change stays on the list.
    case couldNotUndo

    /// The change came off the list: every file is back, whether this press
    /// wrote it or it was back already (#555).
    case undid

    /// Some files went back and an edited one was left alone, so the change
    /// stays on the list and Undo can be pressed again.
    case undidPartly

    /// The section's new website has been deployed since, so its records
    /// were left as they are and the change came off the list (#959).
    case gaveUpOnTheWebsite
}

/// How an undo went.
struct AssistUndoResult {

    // MARK: - Stored properties

    /// What was undone, or why nothing was.
    let description: String

    /// The change's own clause, for the sentence the teacher reads.
    let whatHappened: String

    /// The same clause in the course's own noun, for the teacher (#1031).
    let whatHappenedForTheTeacher: String

    /// Files this press WROTE back — what the trail and the start-of-year
    /// sheet count as "put back".
    let restored: [URL]

    /// Files that were already as they were before the change (#555): not
    /// written, not counted as put back, and not holding the change on the
    /// list.
    let alreadyBack: [URL]

    /// Files left alone because they have changed since — putting the old copy
    /// back would throw away newer work.
    let skipped: [URL]

    /// A rollover's website records left as they are because they have
    /// changed since; they do not hold the change on the list (#959).
    var leftApart: [URL] = []

    /// Whether a new website, named by a record now where last year's was,
    /// is what was given up on.
    var theNewWebsiteIsOnline: Bool = false

    let succeeded: Bool

    // MARK: - Computed properties

    /// Which sentence answers this undo.
    var answer: AssistUndoAnswer {
        if restored.isEmpty && skipped.isEmpty && alreadyBack.isEmpty && leftApart.isEmpty {
            return .nothingToUndo
        }
        // Only when a new website really is online: a record rewritten since
        // that names none is answered with the ordinary sentences below.
        if skipped.isEmpty && theNewWebsiteIsOnline {
            return .gaveUpOnTheWebsite
        }
        if skipped.isEmpty && leftApart.isEmpty {
            return .undid
        }
        if restored.isEmpty {
            return .couldNotUndo
        }
        return .undidPartly
    }
}

/// What this conversation has changed, so it can be taken back.
///
/// Whole-file copies, in memory, for the length of one conversation. That is a
/// deliberately small promise, and it is the right size: it makes `undo that`
/// instant and exact, and everything older is covered by the course backup
/// taken before each change, which lives on disk and outlives the window.
///
/// The rule that matters is the SKIP. A file that has changed since the
/// assistant wrote it is left exactly as it is. A teacher who published a class
/// and then spent ten minutes writing it in Obsidian must not lose those ten
/// minutes to "undo that" — so the undo puts back only what it can prove it
/// still owns, and says plainly what it left behind. A file that is already
/// as it was before the change is neither (#555): see `AssistUndoVerdict`.
@MainActor
final class AssistChangeHistory {

    // MARK: - Stored properties

    /// Oldest first; the last one is what `undo_last_change` takes back.
    private(set) var changes: [AssistChange] = []

    // MARK: - Computed properties

    var isEmpty: Bool {
        return changes.isEmpty
    }

    /// The change `undo()` would take back, without taking it back.
    ///
    /// Needed because an undo has to stop that section's preview BEFORE it
    /// starts putting files back, and it cannot know which section that is
    /// until it has looked.
    var nextToUndo: AssistChange? {
        return changes.last
    }

    // MARK: - Functions

    func record(_ change: AssistChange) {
        if change.files.isEmpty {
            return
        }
        var kept: AssistChange = change
        kept.madeAt = Date()
        changes.append(kept)
    }

    /// Fold a step's files into what earlier steps touched.
    ///
    /// A page written more than once keeps the EARLIEST before and the LATEST
    /// after, so undoing the merged change puts it back the way it was before
    /// the whole unit was touched — not the way it was one step ago.
    static func merging(
        _ soFar: [AssistSavedFile], with newer: [AssistSavedFile]
    ) -> [AssistSavedFile] {
        var merged: [AssistSavedFile] = soFar
        for file in newer {
            var replaced: Bool = false
            for index in merged.indices where merged[index].fileURL == file.fileURL {
                merged[index] = AssistSavedFile(
                    fileURL: file.fileURL, before: merged[index].before, after: file.after
                )
                replaced = true
            }
            if !replaced {
                merged.append(file)
            }
        }
        return merged
    }

    /// The front page followed the newest change a moment late (#1175), once
    /// it could be written: it joins that change, so taking it back takes
    /// the front page back with the pages. Nothing when the newest change is
    /// another section's.
    func addToTheNewestChange(_ file: AssistSavedFile, courseCode: String, sectionNumber: Int) {
        guard let newest = changes.last, newest.courseCode == courseCode, newest.sectionNumber == sectionNumber else {
            return
        }
        var joined: AssistChange = AssistChange(
            whatHappened: newest.whatHappened, whatHappenedForTheTeacher: newest.whatHappenedForTheTeacher,
            courseCode: newest.courseCode, sectionNumber: newest.sectionNumber,
            rebuildsThePreview: newest.rebuildsThePreview,
            files: AssistChangeHistory.merging(newest.files, with: [file]),
            appliesToTheWholeCourse: newest.appliesToTheWholeCourse, kind: newest.kind
        )
        joined.madeAt = newest.madeAt
        changes[changes.count - 1] = joined
    }

    /// The newest change was taken back by the Undo list itself (Cancel at
    /// Deploy, #1068). Nothing when the newest change is another section's.
    func forgetTheNewestChange(courseCode: String, sectionNumber: Int) {
        guard let newest = changes.last, newest.courseCode == courseCode, newest.sectionNumber == sectionNumber else {
            return
        }
        changes.removeLast()
    }

    /// Put the most recent change back.
    func undo() -> AssistUndoResult {
        guard let change = changes.last else {
            return AssistUndoResult(
                description: AssistWording.nothingToUndo,
                whatHappened: "",
                whatHappenedForTheTeacher: "",
                restored: [],
                alreadyBack: [],
                skipped: [],
                succeeded: false
            )
        }

        var restored: [URL] = []
        var alreadyBack: [URL] = []
        var skipped: [URL] = []
        var leftApart: [URL] = []
        let givesUpOnTheWebsite: Bool = AssistChangeHistory.aWebsiteRecordIsChangedSince(change.files)
        var theNewWebsiteIsOnline: Bool = false
        for file in change.files {
            if givesUpOnTheWebsite && file.standsApart == .website {
                leftApart.append(file.fileURL)
                if AssistChangeHistory.namesANewWebsite(file) {
                    theNewWebsiteIsOnline = true
                }
                continue
            }
            // Covers the created page too: one the teacher has since deleted
            // themselves is GONE, which is what "before" says, so it is
            // already back — nothing is deleted and nothing holds the change
            // on the list (#555; until then it was skipped, which held the
            // entry for ever). A modified page the teacher deleted matches
            // neither copy and is left alone, on purpose: the change is still
            // there to take back once the teacher has decided about the page.
            let verdict: AssistUndoVerdict = AssistUndoVerdict.of(file)
            if verdict == .alreadyBack {
                alreadyBack.append(file.fileURL)
                continue
            }
            if verdict == .leftAlone && file.standsApart != nil {
                leftApart.append(file.fileURL)
                continue
            }
            if verdict == .leftAlone {
                skipped.append(file.fileURL)
                continue
            }
            do {
                if let before = file.before {
                    try before.write(to: file.fileURL, atomically: true, encoding: .utf8)
                    if let mode = UndoFilePermissions.mode(of: file.permissions) {
                        // A file moved away or removed goes back with the
                        // permissions it had (#961).
                        try FileManager.default.setAttributes(
                            [.posixPermissions: Int(mode)], ofItemAtPath: file.fileURL.path
                        )
                    }
                } else {
                    // There was no file before this change. Taking it back
                    // means taking the page away again.
                    try FileManager.default.removeItem(at: file.fileURL)
                }
                restored.append(file.fileURL)
            } catch {
                skipped.append(file.fileURL)
            }
        }

        // A change with something left behind stays on the list, so it can be
        // tried again once the teacher has dealt with the file in the way. A
        // file already back is not left behind (#555): a second press after
        // the teacher has dealt with it takes the entry off.
        let entryCameOff: Bool = skipped.isEmpty
        if entryCameOff {
            changes.removeLast()
        }

        return AssistUndoResult(
            description: change.description,
            whatHappened: change.whatHappened,
            whatHappenedForTheTeacher: change.whatHappenedForTheTeacher,
            restored: restored,
            alreadyBack: alreadyBack,
            skipped: skipped,
            leftApart: leftApart,
            theNewWebsiteIsOnline: theNewWebsiteIsOnline,
            succeeded: !restored.isEmpty || entryCameOff
        )
    }
    /// Whether any website record of a change is changed since: the one test
    /// that leaves them all where they are.
    private static func aWebsiteRecordIsChangedSince(_ files: [AssistSavedFile]) -> Bool {
        for file in files where file.standsApart == .website {
            if AssistUndoVerdict.of(file) == .leftAlone {
                return true
            }
        }
        return false
    }

    /// Whether the record now in the file's place names a website other than
    /// the one it named before the change.
    private static func namesANewWebsite(_ file: AssistSavedFile) -> Bool {
        guard let before = file.before,
              let destination = UndoNewWebsiteAfterRollOver.destination(ofRecordAt: file.fileURL.path),
              let lastYears = UndoNewWebsiteAfterRollOver.site(inRecord: Data(before.utf8), destination: destination),
              let now = UndoNewWebsiteAfterRollOver.site(inRecordAt: file.fileURL, destination: destination) else {
            return false
        }
        return now != lastYears
    }
}
