import Foundation

/// Every sentence a whole-course restore says (#909), as
/// `contracts/course-management.json` → `backups.restoreWholeCourse.wording`
/// holds them, so Windows shows the same words. Pinned by
/// `RestoreWholeCourseContractTests`.
nonisolated enum RestoreWholeCourseWording {

    // MARK: - Stored properties

    static let didNotFinishTitle: String = "A restore did not finish."

    /// The default button beside Cancel under `notRestoredTitle`: restores
    /// from the same backup at once (#873 R5m, Russell's ruling 5).
    static let tryAgainButton: String = "Try Again"

    /// The second button of the alert that tells of files a restore set
    /// aside, beside OK (#873 R3m, Russell's rulings 3 and 8 of
    /// 2026-12-07): it shows the kept folder selected in its parent, so it
    /// carries the words every Show in Finder in the app carries
    /// (`shared-rules.json` → `workingFolderPathBar`'s reveal action).
    static let showSetAsideFolderButton: String = "Show in Finder"

    /// The second button of the alert that says another computer's restore
    /// has not finished, beside OK (#873 R10m, Russell's ruling 10 of
    /// 2026-12-07): it looks once more, as File ▸ Reload Courses does, and
    /// shows the course if the restore has finished. The words the app
    /// already says for a button that looks again.
    static let checkAgainButton: String = "Check Again"

    /// The likely cause (#873 R1m, Russell's ruling 1 of 2026-12-07), said
    /// once at the end of an alert that holds at least one sentence from
    /// this computer's settles (`WorkspaceModel.reloadCourses`).
    static let didNotFinishCause: String =
        "This happens when Plantoir is closed, or the computer shuts down or restarts, before a restore finishes."

    /// `setAsideFilesKept` when no course could be told from the folder:
    /// "a course" in place of the code (#873 R2m, Russell's answer to
    /// ruling 2's question 1).
    static let setAsideFilesKeptCourseUnknown: String =
        "A course is as it was before the restore. Some files the restore had moved out of the way were "
        + "kept as well, in a folder named \"Files a restore set aside\" in a course's backups. "
        + "You do not need them unless something is missing from a course. Delete that folder whenever you like."

    /// The way to unlock an item, which differs by platform: the contract
    /// writes `unlockIt` once with the `{unlockInTheFileManager}`
    /// placeholder, and each app puts in its own (`wording.placeholders`,
    /// the implementation review's I6, after `deployTokens.placeholders`
    /// → `{deployingSettings}`).
    static let unlockInTheFileManagerPlaceholder: String = "{unlockInTheFileManager}"

    /// This platform's words for the placeholder.
    static let unlockInTheFileManagerOnThisPlatform: String =
        "In the Finder, select it, choose File ▸ Get Info, and untick Locked, or give yourself Read & Write under Sharing & Permissions."

    /// The contract's `unlockIt`, as written there.
    static let unlockItTemplate: String = "{unlockInTheFileManager}"

    /// The title of the backup alert when a restore is refused because the
    /// backup file will not unpack, from Restore and from Restore Section N
    /// (#785 MP2, Russell's ruling 9 of 2026-12-07, approved as written).
    static let backupCouldNotBeOpenedTitle: String = "This backup could not be opened."

    /// The message under `backupCouldNotBeOpenedTitle` (#785 MP2, Russell's
    /// ruling 9 of 2026-12-07, approved as written).
    static let backupCouldNotBeOpened: String =
        "Your course has not been changed. The backup file is damaged or incomplete, which can happen when "
        + "a sync service such as iCloud Drive or OneDrive has not finished downloading it. "
        + "Wait a few minutes and try again, or choose another backup."

    // MARK: - Computed properties

    /// `unlockIt` with this platform's words put in.
    static var unlockIt: String {
        return unlockItTemplate.replacingOccurrences(
            of: unlockInTheFileManagerPlaceholder, with: unlockInTheFileManagerOnThisPlatform
        )
    }

    // MARK: - Functions

    static func leftAsItWas(course: String, reason: String) -> String {
        return "\(course) was left as it was, because the restore could not finish: \(reason)"
    }

    /// A move refused for a lock or a permission at the top of the course
    /// (Russell's held question M13: nothing changes and the item is named).
    /// This platform's way to unlock it follows (`unlockIt`); Windows also
    /// says `leftAsItWasInUse` for a file another program holds open, which
    /// the mac never meets.
    static func leftAsItWasLocked(course: String, name: String) -> String {
        return "\(course) was left as it was, because \"\(name)\" in it is locked or cannot be changed. "
             + "Unlock it, then restore again."
    }

    /// The course folder ITSELF is read-only or Locked (the implementation
    /// review's M-b), so it is the folder that is named.
    static func leftAsItWasFolderLocked(course: String) -> String {
        return "\(course) was left as it was, because its folder, \"\(course)\", is locked or cannot be changed. "
             + "Unlock the folder, then restore again."
    }

    static func leftAsItWasInUse(course: String, name: String) -> String {
        return "\(course) was left as it was, because \"\(name)\" in it is open in another program. "
             + "Close it there, then restore again."
    }

    /// The title when the safety copy made before a restore was refused
    /// because a file in the course is open in another program (#873 R5m,
    /// Russell's rulings 5 and 9 of 2026-12-07, letter for letter). Said on
    /// Windows: macOS lets a program read a file another program has open,
    /// so the Mac's copy (`CourseArchiver.archive`, `/usr/bin/zip`) never
    /// meets this cause and has no way to tell it from any other failure.
    static func notRestoredTitle(course: String) -> String {
        return "\(course) was not restored."
    }

    /// The message under `notRestoredTitle`; `name` is the open file's own
    /// name, said twice.
    static func safetyCopyBlockedByAnOpenFile(course: String, name: String) -> String {
        return "\"\(name)\" is open in another program, so Plantoir could not make a safety copy of \(course) "
             + "before restoring. Nothing in \(course) has changed. Close \"\(name)\", then choose Try Again."
    }

    static func notEnoughSpace(course: String, size: String) -> String {
        return "\(course) was left as it was, because the disk it is on does not have room for the restore. "
             + "About \(size) more free space is needed."
    }

    static func ranOutOfSpace(course: String) -> String {
        return "\(course) was left as it was, because the disk it is on ran out of room while the backup was being opened."
    }

    static func stoppedPartWay(course: String, keptAt: String) -> String {
        return "The restore of \(course) stopped part way, so \(course) may now hold some files from the backup "
             + "and some as they were. Nothing was deleted: the files that were set aside are in the folder "
             + "\"\(keptAt)\" inside your working folder."
    }

    static func stoppedPartWayNothingToOpen(course: String) -> String {
        return "The restore of \(course) stopped part way, so \(course) may now hold some files from the backup "
             + "and some as they were. Nothing was deleted, and none of your pages are left set aside."
    }

    /// Added after a stop that left the course without its settings file,
    /// so the sentence before it does not point at a course the sidebar
    /// does not show (the plan review, L4).
    static func notInTheSidebar(course: String) -> String {
        return "Until its settings are back, \(course) does not show in the sidebar."
    }

    /// After `notInTheSidebar`: how the teacher gets the course back (the
    /// implementation review's I1). A restore of a course folder no archive
    /// was made of keeps what is in it first (`CourseRestorer.restoreBackup`).
    static func restoreAgainToPutItRight(course: String) -> String {
        return "To put it right, restore a backup of \(course) again: what is in its folder now is kept first, not deleted."
    }

    /// Under `backupCouldNotBeOpenedTitle`: the backup holds no copy of the
    /// course (#785 night-1, Russell's pm round 2 of 2026-12-12, approved
    /// as written). Three paragraphs, each after a blank line.
    static func backupHoldsNoCopy(course: String) -> String {
        return "Your course has not been changed.\n\n"
            + "This backup does not hold a copy of \(course). The file may have been renamed, "
            + "or it may be a backup of a different course.\n\n"
            + "Choose another backup of \(course)."
    }

    /// Under `backupCouldNotBeOpenedTitle`: the course settings inside the
    /// backup cannot be read (#785 night-1, pm round 2, approved as written).
    static func backupSettingsUnreadable(course: String) -> String {
        return "Your course has not been changed.\n\n"
            + "The course settings inside this backup could not be read, so Plantoir cannot tell "
            + "how to put the course back. The backup may be damaged, or may not have finished syncing.\n\n"
            + "Wait a few minutes and try again, or choose an earlier backup of \(course)."
    }

    /// Under `backupCouldNotBeOpenedTitle`: a restore's backup whose list of
    /// pictures cannot be read (#785 night-1, pm round 2, approved as
    /// written). Import for Reference keeps `SharedMediaWording.listUnreadable`.
    static func backupPictureListUnreadable(course: String) -> String {
        return "Your course has not been changed.\n\n"
            + "The list of pictures inside this backup could not be read, so Plantoir cannot tell "
            + "which pictures belong to the course. The backup may be damaged, or may not have finished syncing.\n\n"
            + "Wait a few minutes and try again, or choose an earlier backup of \(course)."
    }

    /// The title of the alert a restore that worked shows when it kept
    /// files (`keptWhatWasInTheFolder`, `keptWhatTheArchiveMayNotHold`).
    static func restoredTitle(course: String) -> String {
        return "\(course) is restored."
    }

    /// After a restore over a course folder no archive was made of (the fix
    /// review's I-b): where what was in it went. Kept as the one-section
    /// restore's set-aside folders are, in the course's backups folder until
    /// the teacher deletes it.
    static func keptWhatWasInTheFolder(course: String, keptAt: String) -> String {
        return "What was in the \(course) folder before the restore is kept in the folder \u{201C}\(keptAt)\u{201D} inside your "
             + "working folder.\n\n"
             + "You do not need that folder unless something is missing from \(course). Delete it whenever you like."
    }

    /// After a restore that worked, when the materials could not go back where
    /// they were (ruling 378; `backups.materials.wording`).
    static func materialsPutInstead(course: String, folder: String) -> String {
        return "The materials of \(course) could not go back to the folder they were in.\n\n"
             + "They are now in the folder “\(folder)” in your working folder, and \(course) uses that folder from now on."
    }

    /// After a restore from Archived that kept the materials folder there,
    /// while the archive holds more (`backups.materials.wording`).
    static func materialsArchiveKept(course: String, folder: String) -> String {
        return "The folder “\(folder)” was still there, so it was kept as it is.\n\n"
             + "The archive of \(course) holds other materials, or older versions of them, so the archive is still in Archived.\n\n"
             + "To get them, rename the folder, then restore the archive again. The pages of \(course) then come back from "
             + "the archive too, and the course as it is now moves to Archived."
    }

    /// After an Undo or a Redo that brought courses back and could not put
    /// their materials back (`backups.materials.wording`). The same move made
    /// again tries again; after another change the archive is in Archived.
    static func materialsNotPutBack(courses: [String], after direction: UndoDirection) -> String {
        let named: String = courses.formatted(.list(type: .and).locale(Locale(identifier: "en_CA")))
        let whatHappened: String = "The materials of \(named) could not be put back. Plantoir still has a copy of them.\n\n"
        switch direction {
        case .backward:
            return whatHappened
                 + "Check that the disk has free space. Then choose Redo in the Edit menu, and then Undo, to try again.\n\n"
                 + "If you make another change first, the copy goes to Archived. Restore it from there."
        case .forward:
            return whatHappened
                 + "Check that the disk has free space. Then choose Undo in the Edit menu, and then Redo, to try again."
        }
    }

    /// After an Undo that brought several courses back.
    static func restoredTitle(courses: [String]) -> String {
        if courses.count == 1 {
            return restoredTitle(course: courses[0])
        }
        return courses.formatted(.list(type: .and).locale(Locale(identifier: "en_CA"))) + " are restored."
    }

    /// After a restore that worked, when files of the course as it was may
    /// not be in the archive made first (the third case).
    static func keptWhatTheArchiveMayNotHold(course: String, keptAt: String) -> String {
        return "Some files that were in \(course) may not be in the copy that moved to Archived, because they were added "
             + "or changed while that copy was being made or are of a kind backups leave out. They are kept in the folder "
             + "\"\(keptAt)\" inside your working folder."
    }

    /// The question's sentence for what stands where the course goes: none
    /// with no folder there, since nothing goes back to how it was (#1163).
    static func confirmMessage(course: String, courseNow: CourseBeforeARestore) -> String {
        switch courseNow {
        case .listed, .folderNotListed:
            return confirmMessage(course: course)
        case .noFolder:
            return ""
        }
    }

    /// The question's one sentence (R43-86); its facts are `confirmRows`.
    static func confirmMessage(course: String) -> String {
        return "\(course) goes back to how it was when this backup was made."
    }

    /// The button that goes ahead.
    static let restoreButton: String = "Restore"

    static func asItIsNowLabel(course: String) -> String {
        return "\(course) as it is now"
    }

    static let movesToArchived: String = "Moves to Archived, at the bottom of the sidebar"

    /// The question's facts, in the contract's order (`questionRows`).
    /// A folder that is not a course the sidebar lists is not archived (the
    /// fix review's I-b); with no folder nothing is replaced, so the row
    /// says what the course comes back as instead (#1163).
    @MainActor
    static func confirmRows(
        course: String, maker: BackupMaker, noun: ClassNoun, when: String, courseNow: CourseBeforeARestore
    ) -> [FactsQuestionRow] {
        var rows: [FactsQuestionRow] = [FactsQuestionRow(label: "Backed up", value: when)]
        if maker == .teacher {
            rows.append(FactsQuestionRow(label: "Made by", value: "You"))
        } else {
            rows.append(FactsQuestionRow(label: "Made", value: startingWithACapital(maker.description(noun: noun))))
        }
        rows.append(FactsQuestionRow(label: "Not included", value: "Anything added since then"))
        switch courseNow {
        case .listed:
            rows.append(FactsQuestionRow(label: asItIsNowLabel(course: course), value: movesToArchived))
        case .folderNotListed:
            rows.append(FactsQuestionRow(
                label: asItIsNowLabel(course: course), value: "Kept in a folder of its own with its backups"
            ))
        case .noFolder:
            rows.append(FactsQuestionRow(
                label: "Comes back as", value: "A course named \(course), beside the courses you have now"
            ))
        }
        rows.append(FactsQuestionRow(label: "This backup", value: "Kept"))
        return rows
    }

    /// `words` as a fact's value: its first letter a capital.
    static func startingWithACapital(_ words: String) -> String {
        return words.prefix(1).uppercased() + words.dropFirst()
    }

    static func didNotFinish(course: String) -> String {
        return "The restore of \(course) from a backup did not finish, so \(course) was left as it was. "
             + "The backup is still in Backups, and you can restore it again."
    }

    /// `didNotFinish` for a restore from Archived (the implementation
    /// review's M-a): its zip is still in Archived, not in Backups.
    static func didNotFinishFromArchived(course: String) -> String {
        return "The restore of \(course) from Archived did not finish, so \(course) was left as it was. "
             + "Its archive is still in Archived, and you can restore it again."
    }

    static func newcomersKept(course: String, keptAt: String) -> String {
        return "Files made in \(course) while the restore was unfinished are in the folder \"\(keptAt)\" inside your working folder."
    }

    /// Files a cut-short restore had set aside, kept in the folder "Files a
    /// restore set aside" in the course's backups (#873 R2m, Russell's
    /// ruling 2 of 2026-12-07, letter for letter). No path is named.
    static func setAsideFilesKept(course: String) -> String {
        return "\(course) is as it was before the restore. Some files the restore had moved out of the way were "
             + "kept as well, in a folder named \"Files a restore set aside\" in \(course)'s backups. "
             + "You do not need them unless something is missing from \(course). Delete that folder whenever you like."
    }

    /// The same for this computer's own record, whose kept folder keeps its
    /// name "ABC before a restore" (Russell's answer to question 2).
    static func setAsideFilesKeptBeforeARestore(course: String) -> String {
        return "\(course) is as it was before the restore. Some files the restore had moved out of the way were "
             + "kept as well, in a folder named \"\(course) before a restore\" in \(course)'s backups. "
             + "You do not need them unless something is missing from \(course). Delete that folder whenever you like."
    }

    static func anotherRestoreUnderWay(course: String) -> String {
        return "\(course) is being restored somewhere else right now, in another copy of Plantoir or on another "
             + "computer that uses this folder. Wait for that to finish, then restore."
    }

    /// The title of the sheet for what an earlier restore left that could not
    /// be tidied up at the press (#1163).
    static func earlierRestoreNotTidiedTitle(course: String) -> String {
        return "\(course) was not restored. Nothing was changed."
    }

    /// That sheet's two paragraphs.
    static func earlierRestoreNotTidied(course: String) -> String {
        return "Plantoir could not finish tidying up after an earlier restore of \(course).\n\n"
             + "Another program, such as one that syncs your files, may be using those files."
    }

    /// Closes that sheet; `tryAgainButton`, the default, presses Restore again.
    static let doneButton: String = "Done"

    /// The title of the alert for a restore from Archived stopped by a folder
    /// with the course's name that is not a listed course (#1162, ruling
    /// 217.3): the earlier restore's sheet has the same title.
    static func folderInTheWayTitle(course: String) -> String {
        return earlierRestoreNotTidiedTitle(course: course)
    }

    /// That alert's message, Show in Finder beside its OK.
    static func folderInTheWay(course: String) -> String {
        return "There is already a folder named \u{201C}\(course)\u{201D} in the courses folder of your working folder, "
             + "but it is not a course you teach. Rename that folder or move it somewhere else, then restore again."
    }

    /// What the Archived page says of a section whose course is not in the
    /// sidebar, its Restore grey (#1162, ruling 213.1).
    static func sectionNeedsItsCourse(course: String) -> String {
        return "\(course) is not in Courses & Clubs. Restore the course first, then restore this section into it."
    }

    /// The end of the line on the page of a section inside an archived course,
    /// after when the course was archived (#1002, ruling 269.1).
    static func restoreTheCourseForThisSection(course: String) -> String {
        return "To bring this section back, restore \(course)."
    }

    /// Said once per opening when another computer's restore of a course
    /// has not settled and the course has no settings here, so it is
    /// missing from the sidebar (the implementation review's I2), and again
    /// at each Check Again that finds it still unfinished. Russell's words
    /// (#873 R10m, ruling 10 of 2026-12-07), letter for letter.
    static func unfinishedOnAnotherComputer(course: String) -> String {
        return "\(course) is being restored on another computer that shares this folder, and the restore has not "
             + "finished yet. \(course) will appear here when it has. If \(course) does not appear, open Plantoir on "
             + "the other computer and leave it open until the restore finishes."
    }

    /// The dialog after a restore from Backups that could not find some
    /// pictures (#785 pm-3, `wording.picturesMissingTitle`). Russell's
    /// words, ruling 9 of 2026-12-07, letter for letter.
    static let picturesMissingTitle: String = "The course was restored, but some pictures are missing."

    /// That dialog's message, two paragraphs (Russell's round 6, approved),
    /// above the table of pictures. No picture is named in it: the table's
    /// rows name them.
    static let picturesMissing: String =
        "Everything else in the course is back as it was in the backup. The pictures listed below could not be found "
        + "on this computer. This can happen when the backup was made on another computer and its pictures have not "
        + "finished syncing.\n\nTo get them back, wait until the working folder has finished syncing, then choose "
        + "Restore from Backup\u{2026} and pick this same backup again. Or copy the pictures into the course's Media "
        + "folder yourself, in the folders shown below."

    /// The heading of that dialog's one column (round 5 Q3), and the
    /// table's name for VoiceOver.
    static let picturesMissingColumn: String = "Picture"

    /// The button at the dialog's bottom left that puts every row on the
    /// clipboard, one picture per line (round 6).
    static let copyListButton: String = "Copy List"

    /// A path inside the course, as the path inside its Media folder.
    static func pathInsideMedia(_ pathInTheCourse: String) -> String {
        let mediaPrefix: String = "Media/"
        if pathInTheCourse.hasPrefix(mediaPrefix) {
            return String(pathInTheCourse.dropFirst(mediaPrefix.count))
        }
        return pathInTheCourse
    }
}
