import Foundation

/// Every sentence "Get Ready for the Start of the Year" says to a teacher, in
/// the app's sheet and in the plan an outside assistant is shown (#96).
///
/// Retyped from `contracts/shared-rules.json` → `startOfYear.wording` and
/// pinned against it key by key (`StartOfYearPlannerTests`), the arrangement
/// `ReferenceWording` and `CopyPageWording` use: these are the app's own
/// sentences, said beside the act, so they belong with the act rather than in
/// `AssistWording` — which carries only the two refusals an outside assistant
/// meets (`startOfYearNeedsItsPlan`, `startOfYearPlanHasChanged`).
///
/// **The parameters are Strings** so the pin can call each one with its
/// `{placeholder}` and get the contract's template back. `{noun}` and
/// `{nouns}` are what the course calls one class page and several — "class"
/// and "classes", or "meeting" and "meetings" in a club (#267). `{pages}` is a
/// number with its word, "1 page" or "12 pages".
nonisolated enum StartOfYearWording {

    // MARK: - Functions

    /// "1 page", "12 pages".
    static func pages(_ count: Int) -> String {
        return count == 1 ? "1 page" : "\(count) pages"
    }

    /// "1 class", "85 classes" — or meetings, in a club.
    static func counted(_ count: Int, noun: ClassNoun) -> String {
        return "\(count) \(noun.counted(count))"
    }

    // MARK: - Where it is found

    static let menuItem: String = "Get Ready for the Start of the Year…"

    static let undoMenuItem: String = "Undo Getting Ready for the Start of the Year…"

    // MARK: - The sheet, before

    static func sheetTitle(course: String, section: String) -> String {
        return "Get \(course) Section \(section) Ready for the Start of the Year"
    }

    static func intro(first: String, noun: String) -> String {
        return "Every \(noun) after “\(first)” goes into draft, with the pages students won't need until "
             + "a later \(noun), and the pages nothing students can still see links to. "
             + "Students keep “\(first)”, the pages it links to, your Key Links and the pages they list. "
             + "Nothing changes for students until you deploy."
    }

    static func classesHeading(classes: String) -> String {
        return "Going into draft: \(classes)"
    }

    static func pagesHeading(pages: String) -> String {
        return "Also going into draft: \(pages) students won't need yet"
    }

    static func staysHeading(pages: String) -> String {
        return "Staying as they are: \(pages)"
    }

    static func alreadyInDraft(classes: String) -> String {
        return "Already in draft, and left as they are: \(classes)."
    }

    // MARK: - Why each page goes

    static func reasonLaterClass(first: String) -> String {
        return "comes after “\(first)”"
    }

    static func reasonFirstUsedIn(page: String) -> String {
        return "first used in “\(page)”"
    }

    static func reasonOnlyHiddenPagesLink(page: String) -> String {
        return "only “\(page)” links to it, and students will not see that page"
    }

    static func reasonOnlyAFolderLists(page: String) -> String {
        return "only the “\(page)” folder's own page lists it"
    }

    static let reasonNothingLinks: String = "nothing links to it"

    /// The table's third column (#589): the reason a page goes, beside its
    /// Page and Folder (`AssistWording.menuPlanPageColumn`,
    /// `menuPlanFolderColumn`, reused from #524). "Why", not #524's "What
    /// changes": every row here goes into draft, so that column would say one
    /// phrase on every row.
    static let reasonColumn: String = "Why"

    // MARK: - What stays

    static func staysFirstClass(first: String, pages: String) -> String {
        return "“\(first)”, and the \(pages) it links to"
    }

    static func staysKeyLinks(pages: String) -> String {
        return "Key Links, and the \(pages) it lists"
    }

    static let staysEverythingElse: String =
        "Every folder's own page, every curriculum page, and every page something students can "
      + "still see links to."

    // MARK: - Links left pointing at hidden pages

    static let linksLeftHeading: String =
        "After this, links on these pages will lead to pages students cannot see yet:"

    /// `{name}` is a page as `pageName` or `pageNameInFolder` says it (#362).
    static func linksLeftLine(name: String, links: String) -> String {
        return "\(name): \(links)"
    }

    // MARK: - Naming a page (#362)

    /// A page by its title — never a path to its file.
    static func pageName(page: String) -> String {
        return "“\(page)”"
    }

    /// A page whose title another page in the section also has, with the
    /// folder it is in within the course.
    static func pageNameInFolder(page: String, folder: String) -> String {
        return "“\(page)” (in \(folder))"
    }

    /// One line of a list of pages going into draft.
    static func draftLine(name: String, reason: String) -> String {
        return "\(name) — \(reason)"
    }

    /// The consequence the plan review's H3 found, said before Go and in the
    /// result — follow-up #333 is the fix.
    static func publishingFromNowOn(noun: String) -> String {
        return "From now on, each \(noun) you publish needs the pages it uses published with it. "
             + "Publishing through the assistant does that for you. Publishing a \(noun) by changing "
             + "its page in Obsidian does not, and would leave it with links students cannot follow."
    }

    // MARK: - Warnings

    static func alreadyTaught(classes: String) -> String {
        return "Dated before today, and going into draft: \(classes). If you have already taught "
             + "them, students will lose them when you next deploy."
    }

    static func scheduledDeploy(moment: String) -> String {
        return "This section is set to deploy on its own at \(moment). That will put these changes in "
             + "front of students."
    }

    static func firstClassIsHidden(first: String, noun: String) -> String {
        return "“\(first)” is in draft itself, so students will see no \(noun) until you publish it."
    }

    // MARK: - Pressing Go

    static let goButton: String = "Put These into Draft"

    /// What the sheet's spinning wheel says to VoiceOver, while the sheet
    /// reads the section and while it carries out Go (#912 pm-2). Spoken
    /// only: a spinning wheel carries no visible label (HIG, Progress
    /// indicators).
    static let wheel: String = "Getting ready for the start of the year"

    static func nothingToDo(first: String, nouns: String) -> String {
        return "There is nothing to do: every one of the \(nouns) after “\(first)” is already in "
             + "draft, and so is every page only later \(nouns) use."
    }

    static func done(pages: String) -> String {
        return "Put into draft: \(pages). Nothing has changed for students yet — that happens when "
             + "you deploy."
    }

    /// Every builder here that names a backup's file names it as
    /// `BackupItem.nameAsShown` gives it (785b-5a-2).
    static func undoAvailable(backup fileName: String) -> String {
        let backup: String = BackupItem.nameAsShown(fileName)
        return "You can undo this from this section's menu until the section is next deployed, until "
             + "any of its pages is next published or put into draft, or until you quit Plantoir. "
             + "After that, the backup “\(backup)” is the way back."
    }

    static let changedSinceShown: String =
        "The section changed after this list was made, so nothing was changed. This is the list as "
      + "it stands now."

    static func deployUnderWay(course: String) -> String {
        return "\(course) is being deployed right now, so nothing was changed. Try again once the "
             + "deploy has finished."
    }

    static func backupFailed(course: String) -> String {
        return "Plantoir could not save a copy of \(course) first, so nothing was changed."
    }

    static func writeFailed(backup fileName: String) -> String {
        let backup: String = BackupItem.nameAsShown(fileName)
        return "Plantoir could not finish putting the pages into draft. The backup “\(backup)” holds "
             + "the course as it was before you pressed the button."
    }

    // MARK: - The sheet, after a part-way stop (#899)

    /// Said when the write stopped part way: some pages went into draft and
    /// some are as they were. Russell's ruling of 2026-11-26, word for word.
    static func stoppedPartWay(course: String, section: String) -> String {
        return "Plantoir stopped part way through putting the pages into draft, so Section \(section) of "
             + "\(course) now has some pages in draft and some as they were."
    }

    /// The offer under it. Names `restoreCourseButton` and `goButton` as
    /// they are titled (`StartOfYearRestoreOfferTests` holds them together).
    static func restoreOffer(course: String, backup fileName: String) -> String {
        let backup: String = BackupItem.nameAsShown(fileName)
        return "Restore Course puts \(course) back as it was before you pressed Put These into Draft, "
             + "from the backup “\(backup)”. The course as it is now moves to Archived, at the bottom of "
             + "the sidebar, so nothing is lost."
    }

    static let leaveAsItIsButton: String = "Leave As It Is"

    static let restoreCourseButton: String = "Restore Course"

    static func noFirstClass(course: String, section: String, noun: String) -> String {
        return "\(course) Section \(section) has no numbered \(noun) yet, so there is no first \(noun) "
             + "to keep. Nothing was changed."
    }

    // MARK: - Undoing it

    static func undoTitle(course: String, section: String) -> String {
        return "Undo Getting \(course) Section \(section) Ready?"
    }

    static func undoIntro(pages: String) -> String {
        return "Going back to how they were before you got this section ready for the start of the "
             + "year: \(pages). Nothing changes for students until you deploy."
    }

    static func undoSkipped(pages: String) -> String {
        return "Changed after that, so staying as they are: \(pages)."
    }

    static let undoButton: String = "Put Them Back"

    static func undone(pages: String) -> String {
        return "Put back as they were: \(pages)."
    }

    static func undoLeftSome(pages: String, backup fileName: String) -> String {
        let backup: String = BackupItem.nameAsShown(fileName)
        return "Left as they are, because they changed after the section was got ready: \(pages). "
             + "The backup “\(backup)” holds them as they were."
    }

    static let undoButtonAfterward: String = "Undo…"

    static let undoHasEnded: String =
        "This can no longer be undone here: the section has been deployed, or its pages have "
      + "changed, since."

    static func backupHoldsIt(backup fileName: String) -> String {
        let backup: String = BackupItem.nameAsShown(fileName)
        return "The backup “\(backup)” holds the course as it was before."
    }

    /// The undo sheet, and its result, when every page is already as it was
    /// before the change and none was changed since (#555): nothing to put
    /// back and nothing left alone, so "0 pages" would read as a fault.
    static let undoAllAlreadyBack: String = "Everything is already as it was before this change."

    static let undoEndsWhenYouQuit: String =
        "This undo is kept only while Plantoir is open. Quitting ends it."
}
