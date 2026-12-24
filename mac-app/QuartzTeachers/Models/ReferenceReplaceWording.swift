import Foundation

/// What a teacher reads when a reference course they are bringing in has a
/// name that is taken (Keep Both, Stop or Replace, #1002), and about replacing
/// the one that is there (#572, second piece). Every sentence is
/// `contracts/shared-rules.json` → `referenceCourses.replacing.wording`, and a
/// test holds each one to it.
///
/// `{course}` is the code a teacher reads (`ICS3U`), `{group}` the group it
/// sits in as the sidebar names it (`2025–26`, `Other`, or a made group's name), `{folder}` the name its
/// row carries in Backups, which is its folder's, and `{file}` an open file's own name, never a path.
nonisolated enum ReferenceReplaceWording {

    // MARK: - Stored properties

    /// The question's three buttons, in the order they are drawn.
    static let keepBothButton: String = "Keep Both"
    static let stopButton: String = "Stop"
    static let confirmButton: String = "Replace"

    /// The question's one sentence. The facts are rows under it (#834).
    static let message: String = "Plantoir backs up the one that’s there before replacing it."

    /// The rows' labels.
    static let alreadyThereLabel: String = "Already there"
    static let keptOnLabel: String = "Kept on"
    static let backedUpLabel: String = "Backed up as"
    static let keepBothAddsLabel: String = "Keep Both adds"

    // MARK: - Functions

    /// The question's title.
    static func title(course: String, group: String) -> String {
        return "A course named “\(course)” already exists in Reference Courses for \(group). "
             + "Do you want to replace it with the one you’re bringing in?"
    }

    /// The title for a course in the group with no school year, under the
    /// sidebar's name for that group (ruling 209.24J).
    static func titleInNoYear(course: String, group: String) -> String {
        return "A course named “\(course)” already exists in Reference Courses, in \(group). "
             + "Do you want to replace it with the one you’re bringing in?"
    }

    /// What the course on the shelf holds.
    /// Never the course's size (Russell, 2026-12-07, "Remove it too.").
    static func alreadyThereValue(sections: String, pages: String) -> String {
        return "\(sections), \(pages)"
    }

    /// The backup's name, as its row in Backups carries it, and where it is
    /// (plan review M9). `folder` is the folder of the course already there.
    static func backedUpValue(folder: String) -> String {
        return "\(folder), in Backups in the sidebar"
    }

    /// The question's rows. "Kept on" is absent when the day the course was
    /// kept cannot be read: a fact that is missing is no row (#834).
    /// `keepBothAdds` is the name Keep Both gives, "ICS3U 2".
    static func rows(
        sections: String,
        pages: String,
        date: String?,
        folder: String,
        keepBothAdds: String
    ) -> [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = []
        rows.append(FactsQuestionRow(
            label: alreadyThereLabel, value: alreadyThereValue(sections: sections, pages: pages)
        ))
        if let date {
            rows.append(FactsQuestionRow(label: keptOnLabel, value: date))
        }
        rows.append(FactsQuestionRow(label: backedUpLabel, value: backedUpValue(folder: folder)))
        rows.append(FactsQuestionRow(label: keepBothAddsLabel, value: keepBothAdds))
        return rows
    }

    /// "1 section" or "3 sections".
    static func sections(_ count: Int) -> String {
        return count == 1 ? "1 section" : "\(count) sections"
    }

    /// "1 page" or "40 pages".
    static func pages(_ count: Int) -> String {
        return count == 1 ? "1 page" : "\(count) pages"
    }

    /// Refused while the course is previewing, or a copy of it is being
    /// saved: the folder is about to be swapped.
    static func replaceWhileBusy(course: String) -> String {
        return "\(course) is previewing or being backed up right now. Wait for that to finish, then replace it."
    }

    /// Refused while Obsidian has the course open as a vault (plan review
    /// M2): swapping the folder would leave Obsidian showing pages that are
    /// no longer there.
    static func openInObsidian(course: String) -> String {
        return "\(course) is open in Obsidian. Close it there first, then replace it."
    }

    /// Refused for anything that is not on the Reference Courses shelf. No
    /// door offers it; this is the act's own guard.
    static func notOnTheShelf(course: String) -> String {
        return "Only a course kept for reference can be replaced, and \(course) is not one."
    }

    /// The backup could not be made, or did not hold the whole course.
    static func couldNotBackUp(course: String) -> String {
        return "\(course) could not be backed up, so it was not replaced."
    }

    /// A backup was made and did not hold every file of the course: the
    /// course is left exactly as it was, the backup is kept and said by the
    /// name its row has in Backups, and the teacher is told what they can
    /// do (implementation review M1).
    static func backupIsIncomplete(course: String, folder: String) -> String {
        return "\(course) was not replaced, and it is exactly as it was: some of its files could not go into "
             + "a backup. The backup that was made is in Backups in the sidebar as \(folder), without those "
             + "files. Keep \(course) and choose another school year for the new one, or delete that backup "
             + "if you do not need it."
    }

    /// Replace was pressed for a course that has since moved to another
    /// group or gone, so nothing was replaced. `course` is the code shown.
    static func notTheCourseInTheWay(course: String) -> String {
        return "The \(course) you were replacing has been moved or changed, so nothing was replaced. "
             + "Look at the choices again."
    }

    /// Replace was pressed while the same course is already being replaced
    /// in another window or another copy of Plantoir (Russell, 2026-12-12,
    /// round 6 Q1): nothing is made here, and the other replace will leave
    /// the new copy in place. Two short paragraphs.
    static func alreadyBeingReplaced(folder: String) -> String {
        return "\(folder) is already being replaced in another window, or in another copy of Plantoir, "
             + "so nothing was made here.\n\n"
             + "When that finishes, \(folder) will hold the new copy. There is nothing more to do."
    }

    /// Something after the backup failed, for any cause but an open file, and
    /// the course was put back.
    static func couldNotReplace(course: String) -> String {
        return "\(course) could not be replaced. It is as it was."
    }

    /// The swap was refused because another program has a file of the course
    /// open (ruling 209.14). `file` is that file's own name.
    static func fileIsOpen(course: String, file: String) -> String {
        return "\(course) was left as it was, because “\(file)” in it is open in another program. "
             + "Close it there, then try again."
    }

    /// The same when it cannot be told which file is open, or it is a hidden
    /// one.
    static func aFileIsOpen(course: String) -> String {
        return "\(course) was left as it was, because a file in it is open in another program. "
             + "Close it there, then try again."
    }

    /// Something after the backup failed, and putting the course back failed
    /// too. The next reading of the folder puts it back.
    static func couldNotPutBackYet(course: String) -> String {
        return "\(course) could not be replaced, and it could not be put back straight away. "
             + "Plantoir puts it back the next time this working folder is opened, "
             + "and its backup is in Backups in the sidebar."
    }

    /// Said once a replace has happened, where a sheet stays up to say so.
    static func replacedNote(course: String, group: String, folder: String) -> String {
        return "The \(course) in \(group) was replaced. Its backup is in Backups in the sidebar as \(folder)."
    }
}
