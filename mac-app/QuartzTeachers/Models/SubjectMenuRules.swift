import Foundation

/// Which items in the menu bar's File, Course and Section menus can be used
/// right now — decided in ONE pure place, from facts the window publishes
/// (#457).
///
/// **Presence follows the Mac, enablement follows the selection.** Whether
/// "Revise With ▸ Claude…" is DRAWN depends on whether Claude is installed
/// (`OutsideAssistantPresence`); whether it can be USED depends on what is
/// selected, and that is this type's whole job. The menu bar GREYS an item
/// that does not apply rather than hiding it, because a menu whose items come
/// and go with the selection is a menu a teacher cannot learn; the sidebar's
/// context menus keep HIDING what does not apply, because they are about one
/// row.
///
/// **A sheet or an alert greys everything** (`sheetIsUp`). A menu item's key
/// equivalent fires even while a sheet is attached to its window — measured
/// by the plan review: a real ⇧⌘D sent through `NSApp.sendEvent` with a sheet
/// up ran Deploy — so without this a teacher half-way through Add Section…
/// could start a deploy behind it. Greying is the first guard; `MenuRoute`
/// asks the window again at the click, which is the one that counts.
///
/// The cases live in `contracts/shared-rules.json` → `subjectMenus`, and
/// `SubjectMenuRulesTests` runs them; the raw values below are that
/// contract's item names.
nonisolated enum SubjectMenuRules {

    // MARK: - Types

    /// What kind of sidebar row is selected.
    enum Row: String, CaseIterable, Sendable {
        case none
        case course
        case section
        case backup
        case archived
        case allBackups
        /// A group's own row on the Reference Courses shelf (#1014, Russell's
        /// ruling 210).
        case referenceGroup
        /// A group's own row in Archived (#1002).
        case archivedGroup
        /// A section of an archived course, which no command acts on: it
        /// comes back only with its course (#1002).
        case archivedSection
    }

    /// The kinds of group on the Reference Courses shelf, for the group
    /// commands: a year's name is its year, and only a made group can go.
    enum GroupKind: String, CaseIterable, Sendable {
        case none
        case year
        case noYear
        case made
    }

    /// The outside assistants and the local one, for the Revise With items.
    enum ReviseTarget: String, CaseIterable, Sendable {
        case claude
        case codex
        case copilot
        case localAssistant
    }

    /// Every item whose enablement is decided here.
    enum Item: String, CaseIterable, Sendable {
        // File
        case openWorkingFolder
        case openRecent
        case newCourse
        case importCoursesForReference
        case restoreFromArchive
        case reloadCourses
        // Course
        case addSection
        case copyAPage
        case rename
        case setSchoolYear
        /// Move to Group ▸ (#572, third piece): a submenu, live where Set
        /// School Year is, and acting on the same course.
        case moveToGroup
        case keepACopyForReference
        /// Rename Group… and Remove Group (#1014): on the SELECTED GROUP,
        /// never on the group of a selected course (ruling 210).
        case renameGroup
        case removeGroup
        case backUpNow
        case restoreFromBackup
        case courseReviseWithClaude
        case courseReviseWithCodex
        case courseReviseWithCopilot
        case courseReviseWithLocalAssistant
        case courseOpenInObsidian
        case courseShowInFinder
        case courseNewTerminalAtFolder
        case deleteBackup
        case deleteArchive
        case removeCourse
        // Section
        case preview
        case deploy
        case openInBrowser
        /// Stop Showing Deployed Folder (#850).
        case stopShowingDeployedFolder
        case drawACircuit
        case scheduleDeploy
        /// Change Deploy Time… (#525): the Schedule Deploy sheet, already
        /// holding the time that was set.
        case changeDeployTime
        case cancelScheduledDeploy
        /// Check Website (#1233): whether what runs on the deployed website's
        /// pages works.
        case checkWebsite
        case getReadyForTheStartOfTheYear
        case publishPagesLinksLeadTo
        case sectionReviseWithClaude
        case sectionReviseWithCodex
        case sectionReviseWithCopilot
        case sectionReviseWithLocalAssistant
        case sectionOpenInObsidian
        case sectionShowInFinder
        case sectionNewTerminalAtFolder
        case removeSection
        // Section: the assistant's own functions (#457 batch B), run from
        // the menu through the tools' own code (`SectionVerbs`).
        case publishPages
        case hidePages
        case publishClassForADate
        case rebuildPreview
        /// Add Class… (#897): one item, whose sheet asks HOW the class is
        /// added (`AddClassWay`): the next class in this unit (what Add Next
        /// Class did, the item it replaces), in a new unit, or as a copy of a
        /// class. The last two were only the built-in assistant's window's
        /// before (Russell, 2026-11-13 night: only Add Class… remains).
        case addClass
        case reDateClasses
        case makeRoomForClasses
        case classDates
        /// Roll Over… (#897 piece B): the rollover only the
        /// built-in assistant's window offered before, its website question
        /// asked in a sheet (`RollOverFromTheMenu`). Greyed exactly as
        /// Re-date Classes… is, since it is a re-date first.
        case rollOverToANewYear
        // View
        case back
        case forward
        case reloadPage
    }

    /// The ways Add Class…'s sheet offers, in the order it lists them
    /// (`shared-rules.json` → `subjectMenus.addClassSheet.ways`). A way is a
    /// case here and a name in the contract, so a third way joins as data:
    /// a case, its line in `addClassWays`, its wording and its call.
    enum AddClassWay: String, CaseIterable, Sendable {
        /// The next class in the unit under way: what Section ▸ Add Next
        /// Class did until #897 replaced it, call for call.
        case nextInThisUnit
        /// The first class of the next unit, Unit 5, Day 1.
        case inANewUnit
        /// A copy of one of this section's classes, as the next class.
        case asACopyOfAClass
    }

    /// Everything the rule needs to know, gathered from the window's
    /// publishers. Equatable so a republish that changes nothing the menu
    /// shows does not rebuild the menu bar.
    struct Situation: Equatable, Sendable {

        // MARK: - Stored properties

        /// A Plantoir window is in front with a working folder open.
        var hasFolder: Bool = false
        /// That folder is on a drive that is not connected, as the last look
        /// found it (#1068, ruling 225.5).
        var folderIsAway: Bool = false
        /// That folder's tools are still being copied, or the copy failed (#476).
        var folderGettingReady: Bool = false
        /// A sheet or alert is attached to the window, or the app is modal.
        var sheetIsUp: Bool = false

        var row: Row = .none
        /// The selected course (or the selected section's course) is kept
        /// for reference.
        var keptForReference: Bool = false
        /// Rename and Add Section must wait: previewing, deploying, or a
        /// Claude, Codex or GitHub Copilot session open on the course (#458).
        var structuralHold: Bool = false
        /// The course is previewing or deploying (Keep a Copy waits).
        var busy: Bool = false
        /// A copy of the course is being zipped (#351), or an Undo or Redo is
        /// moving part of it (`WorkspaceModel.copyOrRemovalWaits`).
        var copying: Bool = false
        /// The course's materials cannot be copied, as the last look found
        /// (#1257, `backups.materials.greyed`), so no whole copy of it can be
        /// made: not a backup, and not the archive a removal makes.
        var materialsHeld: Bool = false
        /// The course of the selected archive, or one of the selected group's,
        /// is being restored, so its archive cannot be deleted (#1257).
        var restoring: Bool = false
        /// The selected section is the course's only one: removing it removes
        /// the course.
        var isTheOnlySection: Bool = false
        /// A deploy of the course is running, from this app or by another
        /// program (#1152).
        var deploying: Bool = false
        /// A deploy of the selected SECTION is running, from this app or by
        /// another program: Rebuild Preview waits for it, as Preview does. A
        /// deploy of a sibling section leaves it false (#835).
        var sectionDeploying: Bool = false
        /// One of the long changes holds the selected course, or the selected
        /// section's course (#1067): a Rename Folder, a Rename Course, a
        /// rename of the Unit word, a restore, or an Undo moving part of it.
        /// Get Ready for the Start of the Year…, Publish Pages That Links
        /// Lead To…, Copy a Page… and the assistant's functions wait for it.
        /// Narrower than `structuralHold`, which a preview and an open
        /// outside assistant also set and which leaves these live.
        var folderRenameUnderWay: Bool = false
        /// The selected section has a deploy scheduled.
        var hasSchedule: Bool = false
        /// That deploy is being removed now: the three commands about it wait
        /// (#1284). The Mac's own, not the contract's.
        var scheduleIsBeingRemoved: Bool = false
        /// The selected section's last build left a links checklist (#379).
        var hasLinksOffer: Bool = false
        /// Revise items greyed for a reason (#458).
        var reviseBlocked: Set<ReviseTarget> = []
        var obsidianInstalled: Bool = false

        /// The section window's own buttons, read off the same predicates
        /// the toolbar uses so the menu and the button cannot disagree.
        var previewButtonEnabled: Bool = false
        var deployButtonEnabled: Bool = false
        var previewIsShowing: Bool = false
        /// A preview of the selected section is running — building or
        /// showing. Rebuild Preview is live only then (Russell's decision 5
        /// on batch B's plan: otherwise it is Preview under a second name).
        var previewIsRunning: Bool = false
        /// One of the assistant's functions is running on the selected
        /// section — from this window's menu, from another window's, or in
        /// the assistant's own window (#457's plan review, note 14).
        var verbIsRunning: Bool = false
        var canGoBack: Bool = false
        var canGoForward: Bool = false
        /// The selected section's deployed folder can be opened in the
        /// browser (#850, `DeployedFolderOffer.decide` says offered).
        var deployedFolderReady: Bool = false
        /// This app is showing the selected section's deployed folder.
        var deployedFolderShown: Bool = false
        /// The selected section has a website on Netlify, Cloudflare Pages or GitHub Pages
        /// whose address is known (`websiteCheck.website`, #1233).
        var hasWebsiteToCheck: Bool = false
        /// That website is being checked now.
        var websiteCheckIsRunning: Bool = false
        /// Which kind of group is selected; `.none` for every other row, a
        /// course inside a group included.
        var groupKind: GroupKind = .none
        /// The groups cannot be changed: their arrangement cannot be read,
        /// or a newer Plantoir wrote it.
        var groupsCannotChange: Bool = false
        /// A course of the selected group is busy or open in Obsidian, or has
        /// materials that cannot be copied, or the group is already being removed.
        var groupHeld: Bool = false
    }

    /// What Add Class…'s sheet decides its ways from (#897), read when the
    /// sheet OPENS (`SectionVerbs.addClassFacts`), never per drawing of the
    /// menu: the item itself is live wherever Add Next Class was, because its
    /// first way always is. In the contract as
    /// `subjectMenus.addClassSheet.factDefaults`.
    struct AddClassFacts: Equatable, Sendable {

        // MARK: - Stored properties

        /// The course names its class pages with one number ("Week 3", a
        /// club, #267): it has no units.
        var classPagesAreNumbered: Bool = false
        /// A rename of the course's unit word stopped part way, as the
        /// rename itself judges it (`UnitWordRenamer.interruptedRenameTarget`,
        /// which reads a stale record as stale). Pages under the new word do not
        /// read under the old one, so the highest unit would be read too low.
        var unitWordRenameUnfinished: Bool = false
        /// The section has at least one page in its class folders.
        var hasAClassPage: Bool = false
    }

    /// Why a way is greyed in Add Class…'s sheet, said under the ways in a
    /// sentence a teacher can act on (`AssistWording.menuAddClassGreyed…`).
    enum AddClassGreyedBecause: String, CaseIterable, Sendable {
        case theCourseHasNoUnits
        case thereIsNoClassToCopy
        case aRenameIsUnfinished
    }

    /// Which line a way is drawn with (`subjectMenus.addClassSheet.labels`).
    /// A numbered course (a club) has no "unit under way", and its word is
    /// the whole page name ("Week"), never a unit, so its new-unit line says
    /// "unit" plainly, beside the reason that it has none (the fix review's
    /// finding 1).
    enum AddClassLabel: String, CaseIterable, Sendable {
        /// "As the next class in the <word> under way".
        case nextInTheUnitUnderWay
        /// "As the next meeting": a numbered course.
        case nextInANumberedCourse
        /// "In a new <word>, as its first class".
        case inANewUnitInTheCoursesWord
        /// "In a new unit, as its first meeting": a numbered course, where
        /// the way is greyed and the word "Week" would make a false line.
        case inANewUnitPlainly
        case asACopy
    }

    /// One line under the ways (`subjectMenus.addClassSheet.reasonLines`).
    /// The rename's line names ONLY the ways the rename holds back, so it
    /// never promises a way that stays greyed for another reason after the
    /// rename is finished (the fix review's finding 1).
    enum AddClassReasonLine: String, CaseIterable, Sendable {
        case theCourseHasNoUnits
        case thereIsNoClassToCopy
        case aRenameHoldsBackANewUnitAndACopy
        case aRenameHoldsBackANewUnit
        case aRenameHoldsBackACopy
    }

    // MARK: - Functions

    /// Whether Get Ready for the Start of the Year… and the list of hidden
    /// pages wait: for a deploy of the course, and for a change moving parts
    /// of it (`Situation.folderRenameUnderWay`). The menu bar's items and the
    /// band's Review… (#991) all ask this.
    static func startOfYearGroupWaits(deploying: Bool, folderRenameUnderWay: Bool) -> Bool {
        return deploying || folderRenameUnderWay
    }

    /// Whether the assistant's functions (Publish Pages… and the rest) wait
    /// on a section: for a deploy of its course, a copy of it being zipped or
    /// an Undo moving part of it, another of the functions, or a change that
    /// holds the course. The menu bar dims them and a section row's
    /// right-click menu leaves them out by this one rule (#1014).
    static func sectionFunctionsWait(
        deploying: Bool, copying: Bool, verbIsRunning: Bool, heldByAChange: Bool
    ) -> Bool {
        return deploying || copying || verbIsRunning || heldByAChange
    }

    /// The items that can be used in `situation`.
    static func enabledItems(_ situation: Situation) -> Set<Item> {
        var enabled: Set<Item> = []
        if situation.sheetIsUp {
            return enabled
        }
        let isLive: Bool = !situation.keptForReference
        let isCourse: Bool = situation.row == .course
        let isSection: Bool = situation.row == .section
        let isCourseOrSection: Bool = isCourse || isSection

        // File. Open Working Folder… and Open Recent are live with NO
        // window (they open one) and in any window without a sheet; they grey
        // under a sheet like every other verb, because the folder they choose
        // would otherwise open a SECOND window behind it (the director's
        // ruling on the implementation review, #457).
        enabled.insert(.openWorkingFolder)
        enabled.insert(.openRecent)
        if situation.hasFolder && !situation.folderGettingReady {
            enabled.insert(.newCourse)
        }
        if situation.hasFolder {
            enabled.insert(.importCoursesForReference)
            enabled.insert(.reloadCourses)
        }
        // On a backup or archived row, `structuralHold` is the row's course
        // under a Rename folder (#909): the restore waits for it.
        // A group in Archived waits while any course in it does (#1002).
        if (situation.row == .archived || situation.row == .archivedGroup) && !situation.structuralHold {
            enabled.insert(.restoreFromArchive)
        }

        // Course: with a section selected these act on its course.
        if isCourseOrSection {
            // Copy a Page… waits while a Rename Folder holds the course
            // (#1067); the sheet's own refusal stays as the backstop.
            if !situation.folderRenameUnderWay {
                enabled.insert(.copyAPage)
            }
            // Any deploy of the course, another program's included (#1152,
            // ruling 209.19): both change what the deploy is reading.
            if isLive && !situation.structuralHold && !situation.deploying {
                enabled.insert(.addSection)
                enabled.insert(.rename)
            }
            if !isLive {
                enabled.insert(.setSchoolYear)
                // Moving a course between groups writes nothing in it, so
                // it is live whatever the course is doing.
                enabled.insert(.moveToGroup)
            }
            if isLive && !situation.busy {
                enabled.insert(.keepACopyForReference)
            }
            if !situation.copying && !situation.materialsHeld {
                enabled.insert(.backUpNow)
            }
        }
        if situation.row == .referenceGroup && !situation.groupsCannotChange {
            if situation.groupKind == .noYear || situation.groupKind == .made {
                enabled.insert(.renameGroup)
            }
            if situation.groupKind == .made && !situation.groupHeld {
                enabled.insert(.removeGroup)
            }
        }
        if situation.row == .backup && !situation.copying && !situation.structuralHold {
            enabled.insert(.restoreFromBackup)
        }
        // The Revise and folder group acts on the course ROW only: with a
        // section selected, the Section menu's copy of it is the live one,
        // so ⇧⌘O and its neighbours are never enabled in both menus at once.
        if isCourse && isLive {
            if !situation.reviseBlocked.contains(.claude) {
                enabled.insert(.courseReviseWithClaude)
            }
            if !situation.reviseBlocked.contains(.codex) {
                enabled.insert(.courseReviseWithCodex)
            }
            if !situation.reviseBlocked.contains(.copilot) {
                enabled.insert(.courseReviseWithCopilot)
            }
            // The local assistant works per SECTION, so it is never live
            // on a course row (Russell, 2026-10-08: greyed, not hidden).
        }
        if isCourse && situation.obsidianInstalled {
            enabled.insert(.courseOpenInObsidian)
        }
        if isCourse || situation.row == .backup || situation.row == .archived {
            enabled.insert(.courseShowInFinder)
        }
        if isCourse {
            enabled.insert(.courseNewTerminalAtFolder)
        }
        if situation.row == .backup {
            enabled.insert(.deleteBackup)
        }
        // A group in Archived is deleted whole (#1002, ruling 269.2).
        // Not while the course is being restored: its archive is being read.
        if (situation.row == .archived || situation.row == .archivedGroup) && !situation.restoring {
            enabled.insert(.deleteArchive)
        }
        if isCourse && !situation.copying && !situation.materialsHeld {
            enabled.insert(.removeCourse)
        }

        // Section
        if isSection {
            if situation.previewButtonEnabled {
                enabled.insert(.preview)
            }
            if situation.deployButtonEnabled && isLive {
                enabled.insert(.deploy)
            }
            // One Open in Browser for both (#850, Russell 2026-11-13): the
            // preview while one shows, the deployed folder otherwise.
            if situation.previewIsShowing || situation.deployedFolderReady {
                enabled.insert(.openInBrowser)
            }
            // Stop writes nothing, so nothing holds it back.
            if situation.deployedFolderShown {
                enabled.insert(.stopShowingDeployedFolder)
            }
            // #487: the drawing page is the preview's own server's.
            if situation.previewIsShowing {
                enabled.insert(.drawACircuit)
            }
            // Neither on a course kept for reference: nothing deploys from
            // one, and its section row's context menu offers neither — the
            // menu bar and the context menu may not disagree (the director's
            // ruling on the implementation review, #457). Plantoir turns off a
            // schedule a kept course still has on its own
            // (`ScheduledDeployCleanup.Reason.theCourseIsKeptForReference`).
            if isLive && !situation.hasSchedule && !situation.scheduleIsBeingRemoved {
                enabled.insert(.scheduleDeploy)
            }
            if isLive && situation.hasSchedule && !situation.scheduleIsBeingRemoved {
                enabled.insert(.changeDeployTime)
                enabled.insert(.cancelScheduledDeploy)
            }
            if isLive && situation.hasWebsiteToCheck && !situation.websiteCheckIsRunning && !situation.sectionDeploying {
                enabled.insert(.checkWebsite)
            }
            // The start-of-the-year group waits for a deploy and for a
            // Rename Folder of the course (#1067); each item's refusal at
            // the click stays as the backstop.
            if isLive && !SubjectMenuRules.startOfYearGroupWaits(
                deploying: situation.deploying, folderRenameUnderWay: situation.folderRenameUnderWay
            ) {
                enabled.insert(.getReadyForTheStartOfTheYear)
                if situation.hasLinksOffer {
                    enabled.insert(.publishPagesLinksLeadTo)
                }
            }
            if isLive {
                if !situation.reviseBlocked.contains(.claude) {
                    enabled.insert(.sectionReviseWithClaude)
                }
                if !situation.reviseBlocked.contains(.codex) {
                    enabled.insert(.sectionReviseWithCodex)
                }
                if !situation.reviseBlocked.contains(.copilot) {
                    enabled.insert(.sectionReviseWithCopilot)
                }
                if !situation.reviseBlocked.contains(.localAssistant) {
                    enabled.insert(.sectionReviseWithLocalAssistant)
                }
            }
            // The assistant's functions (#457 batch B). Each writes to the
            // section, so none on a course kept for reference (the runner
            // refuses anyway — greyed is the courtesy, the gate is the
            // guard), none while the section is held (`sectionFunctionsWait`),
            // and one at a time. Rebuild Preview writes only the built site, so it
            // is live on a reference course, as the tool is
            // (`toolsAllowedOnAReferenceCourse`).
            let verbsMayRun: Bool = isLive && !SubjectMenuRules.sectionFunctionsWait(
                deploying: situation.deploying, copying: situation.copying,
                verbIsRunning: situation.verbIsRunning, heldByAChange: situation.folderRenameUnderWay
            )
            if verbsMayRun {
                enabled.insert(.publishPages)
                enabled.insert(.hidePages)
                enabled.insert(.publishClassForADate)
                // #897: live wherever Add Next Class was, since its sheet's
                // first way is exactly Add Next Class. Which other ways the
                // sheet offers is `addClassWays`, decided when it opens.
                enabled.insert(.addClass)
                enabled.insert(.reDateClasses)
                enabled.insert(.makeRoomForClasses)
                enabled.insert(.classDates)
                enabled.insert(.rollOverToANewYear)
            }
            // It waits for a deploy of this section only, as Preview does
            // (#1152, ruling 209.19): the running preview's own button stays
            // live, since it is Stop Preview. It waits for a copy being
            // zipped and for a long change too, as its press does
            // (`SectionDetailView.verbMayRunNow`).
            if situation.previewIsRunning && situation.previewButtonEnabled && !situation.verbIsRunning
                && !situation.sectionDeploying && !situation.copying && !situation.folderRenameUnderWay {
                enabled.insert(.rebuildPreview)
            }
            if situation.obsidianInstalled {
                enabled.insert(.sectionOpenInObsidian)
            }
            enabled.insert(.sectionShowInFinder)
            enabled.insert(.sectionNewTerminalAtFolder)
            // Not on a course kept for reference: `interface.whatIsWithheld`
            // withholds "Remove Section N (removing the whole course
            // stays)". Until the HIG sweep (#457) this item was live there,
            // against that contract; Remove Course stays live on one.
            if isLive && !situation.copying && !(situation.materialsHeld && situation.isTheOnlySection) {
                enabled.insert(.removeSection)
            }
        }

        // View: the embedded preview's own navigation.
        if situation.previewIsShowing {
            enabled.insert(.reloadPage)
            if situation.canGoBack {
                enabled.insert(.back)
            }
            if situation.canGoForward {
                enabled.insert(.forward)
            }
        }
        if situation.folderIsAway {
            return keepWhatNeedsNoFolder(from: enabled, previewIsRunning: situation.previewIsRunning)
        }
        return enabled
    }

    /// What `subjectMenus.whileTheFolderIsAway.staysLive` names: the items
    /// that need nothing from the working folder.
    static let needNoFolder: Set<Item> = [
        .openWorkingFolder, .openRecent, .preview, .openInBrowser,
        .stopShowingDeployedFolder, .back, .forward, .reloadPage,
    ]

    /// The enabled items that stay enabled while the working folder's drive
    /// is not connected (#1068, ruling 225.5). Preview stays only as Stop
    /// Preview: starting one reads the folder.
    static func keepWhatNeedsNoFolder(from enabled: Set<Item>, previewIsRunning: Bool) -> Set<Item> {
        var kept: Set<Item> = []
        for item in enabled where needNoFolder.contains(item) {
            if item == .preview && !previewIsRunning {
                continue
            }
            kept.insert(item)
        }
        return kept
    }

    /// The ways Add Class…'s sheet can use, in the sheet's
    /// order (#897). The next class in this unit always, exactly as Add Next
    /// Class was. Not in a new unit in a numbered course: it has no units,
    /// and the tool would refuse in the conversation's words. Not as a copy
    /// with no class page to copy. Neither of those two while a unit-word
    /// rename is unfinished: the planner reads only the pages named the old
    /// way. (The next class in this unit keeps Add Next Class's rule, which
    /// did not wait for one; that is a known limit, not changed here.)
    static func addClassWays(_ facts: AddClassFacts) -> [AddClassWay] {
        var ways: [AddClassWay] = []
        for way in AddClassWay.allCases where whyGreyed(way, facts) == nil {
            ways.append(way)
        }
        return ways
    }

    /// The line `way` is drawn with.
    static func label(of way: AddClassWay, _ facts: AddClassFacts) -> AddClassLabel {
        switch way {
        case .nextInThisUnit:
            return facts.classPagesAreNumbered ? .nextInANumberedCourse : .nextInTheUnitUnderWay
        case .inANewUnit:
            return facts.classPagesAreNumbered ? .inANewUnitPlainly : .inANewUnitInTheCoursesWord
        case .asACopyOfAClass:
            return .asACopy
        }
    }

    /// The lines under the ways, in the ways' order: one per reason, and
    /// the rename's one line naming exactly the ways it holds back.
    static func reasonLines(_ facts: AddClassFacts) -> [AddClassReasonLine] {
        var lines: [AddClassReasonLine] = []
        var renameHoldsANewUnit: Bool = false
        var renameHoldsACopy: Bool = false
        for way in AddClassWay.allCases {
            guard let reason = whyGreyed(way, facts) else {
                continue
            }
            switch reason {
            case .theCourseHasNoUnits:
                lines.append(.theCourseHasNoUnits)
            case .thereIsNoClassToCopy:
                lines.append(.thereIsNoClassToCopy)
            case .aRenameIsUnfinished:
                if way == .inANewUnit {
                    renameHoldsANewUnit = true
                } else if way == .asACopyOfAClass {
                    renameHoldsACopy = true
                }
            }
        }
        if renameHoldsANewUnit && renameHoldsACopy {
            lines.append(.aRenameHoldsBackANewUnitAndACopy)
        } else if renameHoldsANewUnit {
            lines.append(.aRenameHoldsBackANewUnit)
        } else if renameHoldsACopy {
            lines.append(.aRenameHoldsBackACopy)
        }
        return lines
    }

    /// Why `way` cannot be chosen, or nil when it can. One reason per way,
    /// the first that applies: a club has no units before anything else.
    static func whyGreyed(_ way: AddClassWay, _ facts: AddClassFacts) -> AddClassGreyedBecause? {
        switch way {
        case .nextInThisUnit:
            return nil
        case .inANewUnit:
            if facts.classPagesAreNumbered {
                return .theCourseHasNoUnits
            }
            if facts.unitWordRenameUnfinished {
                return .aRenameIsUnfinished
            }
            return nil
        case .asACopyOfAClass:
            if !facts.hasAClassPage {
                return .thereIsNoClassToCopy
            }
            if facts.unitWordRenameUnfinished {
                return .aRenameIsUnfinished
            }
            return nil
        }
    }

    /// The menu item the Delete key asks for on the selected sidebar row,
    /// or nil for a row it means nothing on (#457, the HIG sweep: Delete
    /// removes the selected item, as in Finder and Mail).
    ///
    /// The key runs the MENU ITEM — its own enablement and its own closure —
    /// so it asks the same "Remove…?" or "Delete…?" question the menu does,
    /// and can never do what the greyed item would not (`sidebarDeleteKey`
    /// in `contracts/shared-rules.json`). It is not a key equivalent on the
    /// item: a menu key equivalent is matched before the field editor, so ⌫
    /// or ⌘⌫ there would be taken from every text field in the window.
    static func deleteKeyItem(for row: Row) -> Item? {
        switch row {
        case .course:
            return .removeCourse
        case .section:
            return .removeSection
        case .backup:
            return .deleteBackup
        case .archived, .archivedGroup:
            return .deleteArchive
        case .referenceGroup:
            return .removeGroup
        case .archivedSection, .allBackups, .none:
            return nil
        }
    }

    /// The menu item the sidebar's − button runs for the selected row, or
    /// nil where it does nothing (a backup or an archive is deleted, only
    /// through its own item). A group is removed as the menu removes it
    /// (ruling 213.9). The button is never enabled when that item is not
    /// (`minusButtonIsEnabled`) — until the HIG sweep's review the − button
    /// still asked to remove a section of a course kept for reference, which
    /// the menu and the key withhold (#457).
    static func minusButtonItem(for row: Row) -> Item? {
        switch row {
        case .course:
            return .removeCourse
        case .section:
            return .removeSection
        case .referenceGroup:
            return .removeGroup
        case .backup, .archived, .archivedGroup, .archivedSection, .allBackups, .none:
            return nil
        }
    }

    /// The menu item Return runs on the selected sidebar row, or nil where it
    /// does nothing (`sidebarDeleteKey.renameKey`): a course is renamed in its
    /// row, and Rename Group… opens on a selected group (ruling 213.8). A
    /// school year's own group is named by its year, so it has none.
    static func returnKeyItem(for situation: Situation) -> Item? {
        switch situation.row {
        case .course:
            if situation.keptForReference {
                return nil
            }
            return .rename
        case .referenceGroup:
            if situation.groupKind == .year {
                return nil
            }
            return .renameGroup
        case .section, .backup, .archived, .archivedGroup, .archivedSection, .allBackups, .none:
            return nil
        }
    }

    /// Whether the − button can be pressed in `situation`. It belongs to the
    /// list, so its row must be in it (ruling 213.10, #1164;
    /// `WorkspaceModel.selectedRowIsInTheList`), where the menus act on the
    /// selection whether its row is there or not.
    static func minusButtonIsEnabled(_ situation: Situation, rowIsInTheList: Bool) -> Bool {
        if !rowIsInTheList {
            return false
        }
        guard let item = minusButtonItem(for: situation.row) else {
            return false
        }
        return enabledItems(situation).contains(item)
    }
}
