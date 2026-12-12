import Foundation

/// The trail's words for the shared Media store (#785). Counts and backup
/// FILE names only: a backup's name is a course code, a moment and
/// who made it, while a picture's name is the teacher's own and can carry a
/// student's (#785 plan review, amendment 5), so no Media path is ever
/// written here.
extension ActivityTrail {

    // MARK: - Functions

    /// "ICS3U · could not save ICS3U_backup_…_shared-media.zip: zip I/O
    /// error: Permission denied". The program's or the system's own words,
    /// which the teacher's sentence never carries (785b-3 review 1).
    nonisolated static func backupCouldNotBeSavedLine(course: String, backupFileName: String, detail: String) -> String {
        return "\(course) · could not save \(backupFileName): \(detail)"
    }

    /// "ICS3U · saved ICS3U_backup_…_shared-media.zip: 118 pictures
    /// already saved, 2 added". Counts only: no size, since no backup shows
    /// one, and no word of how the pictures are kept, since a teacher can
    /// open the trail (#785, 785b-7; Russell, 2026-12-07). `bytesAdded`
    /// stays in the store's result for #1063; the trail does not print it.
    nonisolated static func backupKeptItsMediaOnceLine(
        course: String,
        backupFileName: String,
        alreadyKept: Int,
        added: Int
    ) -> String {
        return "\(course) · saved \(backupFileName): "
            + "\(alreadyKept) pictures already saved, \(added) added"
    }

    /// What a sweep did, or why it kept everything. A count of pictures, no
    /// size and no word of how they are kept (785b-7).
    nonisolated static func sharedMediaSweptLine(_ result: SharedMediaStore.SweepResult) -> String {
        if let why = result.keptEverything {
            return "removed no pictures: " + sharedMediaKeptWords(why)
        }
        let pictures: String = result.filesDeleted == 1 ? "1 picture" : "\(result.filesDeleted) pictures"
        var line: String = "removed \(pictures) no backup needs"
        if result.leftoversRemoved > 0 {
            line += "; removed \(result.leftoversRemoved) left by a backup that stopped part way"
        }
        return line
    }

    /// Whether a sweep writes its line: only when pictures or leftovers
    /// went. A sweep that removed only what it keeps for backups would read
    /// "removed 0 pictures no backup needs", which tells a reader nothing
    /// (785b-7 review 2, LOW 1).
    nonisolated static func sweptLineIsWritten(filesDeleted: Int, leftoversRemoved: Int) -> Bool {
        return filesDeleted > 0 || leftoversRemoved > 0
    }

    /// Why a sweep kept everything. A backup is named by its FILE name; a
    /// part of what Plantoir keeps for backups is never named, by folder,
    /// file or the system's own words, since a teacher can open the trail
    /// (785b-7 review 2, MEDIUM 1).
    nonisolated static func sharedMediaKeptWords(_ why: SharedMediaSweepRule.KeptEverything) -> String {
        switch why {
        case .aBackupCouldNotBeRead(let name):
            return "\(name) could not be read"
        case .aListCouldNotBeRead:
            return "something Plantoir keeps for backups could not be read"
        case .theStoreIsBusy:
            return "a backup was being saved or put back"
        case .theStoreCouldNotBeRead:
            return "something Plantoir keeps for backups could not be read"
        }
    }

    /// "ICS3U · restoring ICS3U_backup_…_shared-media.zip: 2 of 120 Media
    /// files could not be found". The count, never which, and no word of
    /// where they were looked for (785b-7).
    nonisolated static func backupMediaNotFoundLine(
        course: String,
        backupFileName: String,
        missing: Int,
        listed: Int
    ) -> String {
        return "\(course) · restoring \(backupFileName): \(missing) of \(listed) Media files "
            + "could not be found"
    }
}
