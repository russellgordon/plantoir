import Foundation

/// The two files in `contracts/`, written from the app's own types.
///
/// **What this is for.** The Windows app is built from what this side learns,
/// by somebody who cannot read the Swift or watch it being tested. Handing
/// them a document that describes the assistant's behaviour means they retype
/// it as tests, by hand, once per change — a day each time, and the sentences
/// drift the moment one side edits without telling the other. Handing them
/// DATA means an xUnit `[Theory]` reads the same file this app is built from.
///
/// **Why generated rather than hand-kept.** A hand-kept contract is a fifth
/// copy of the same sentences, and copies drift silently: the identical deploy
/// failure was already worded two ways depending only on which function ran
/// it. Generating from `AssistWording`, `AssistCardCommand` and the tool
/// surface means the contract cannot describe behaviour the app does not have.
/// `AssistContractTests` runs this in-process and fails when what is committed
/// no longer matches, so a changed sentence fails HERE, in the same test run
/// that changed it — not on a Windows machine three weeks later.
///
/// **What it deliberately does NOT generate.** Fourteen top-level keys of the
/// cases file are hand-written and are preserved on every run: `nearMisses`,
/// `scenarios`, `promptHistory`, `deployAtATime`, `windowBinding`,
/// `hideIsUnpublish`, `echoedRequest`, `linksQuestion` (#167),
/// `pagesNamingNoPage` (#197), `toolDescriptions` (#114),
/// `scheduleAndCancel` (#424, proposed from Windows; read here since #449),
/// `nextClassUnits` (#440), `undoFiles` (#555) and `openInObsidian` (#610).
/// Nothing
/// in the code says which near-miss phrasings are worth guarding, which ORDER
/// events must happen in, which spellings of a time a teacher actually types,
/// or which arguments a window takes back from the model and which it refuses
/// the turn over — those are decisions, and a decision cannot be read off the
/// thing it produced.
/// The list is spelled out rather than summarised because it was already two
/// short when somebody checked, and a key nobody mentions is a key somebody
/// deletes believing it was generated. `generatedCaseKeys` below is the one
/// that decides; this is the sentence a developer reads first, so the two are
/// kept in step by hand.
/// Main-actor, because the tool surface is: `AssistToolRunner` is a
/// `@MainActor` type and its three lists are its properties. Nothing here
/// waits on anything, so this costs a hop and buys not having a second,
/// nonisolated copy of the surface to keep in step.
@MainActor
enum AssistContract {

    // MARK: - Stored properties

    /// The placeholder a course code leaves in a generated template.
    static let coursePlaceholder: String = "{course}"

    /// The placeholder a section number leaves in a generated template.
    static let sectionPlaceholder: String = "{section}"
    /// The busy sentences' one slot for who is working on the course (#783).
    static let assistantPlaceholder: String = "{assistant}"

    /// The OTHER course — the one the model named instead of this window's.
    ///
    /// A second course placeholder rather than a second use of `{course}`,
    /// because the two refusal sentences name both and a rendering that spelt
    /// them the same way could not be checked against anything.
    static let otherCoursePlaceholder: String = "{otherCourse}"

    /// Stands in for a change's own past-tense clause in the undo sentences.
    static let changePlaceholder: String = "{change}"

    /// Stands in for the Edit menu item's own title in the window's replies
    /// to "undo that" and "redo that" (#1090).
    static let titlePlaceholder: String = "{title}"

    /// Stands in for the step's own name, the item's title without its Undo
    /// or Redo, in the window's replies after Cancel (Round 37 number 3).
    static let stepPlaceholder: String = "{step}"

    /// The page a teacher named, in the duplicate sentences.
    static let pagePlaceholder: String = "{page}"

    /// The moment an existing scheduled deploy was set for, in the sentence
    /// saying scheduling again replaces it.
    static let momentPlaceholder: String = "{moment}"

    /// What the copy of that page is called.
    static let copyPlaceholder: String = "{copy}"

    /// Something the teacher can type next, in the every-page refusals (#197).
    static let examplePlaceholder: String = "{example}"

    /// Two or more names, already quoted and joined with "or", in the
    /// refusal for names that match no page (#197).
    static let pagesPlaceholder: String = "{pages}"

    /// A course's sections as a phrase, "Sections 1 and 2", in the refusal
    /// for a call that named no section (#865).
    static let sectionsPlaceholder: String = "{sections}"

    /// Where a list of class dates came from, in the teacher's own words.
    static let sourcePlaceholder: String = "{source}"

    static let wordingFileName: String = "assist-wording.json"
    static let casesFileName: String = "assist-cases.json"

    /// The top-level keys of the cases file that this writes. Everything else
    /// in that file is hand-written and survives a regeneration.
    static let generatedCaseKeys: [String] = ["cardPhrasings", "tools", "toolSchemas"]

    /// How the flag is spelled.
    ///
    /// It writes every contract, not only the assistant's — the name changed
    /// from `--assist-contract` when `app-rules.json` joined them, because a
    /// flag that writes three files and names one of them is the kind of small
    /// lie that costs somebody an afternoon.
    static let flag: String = "--write-contracts"

    // MARK: - Functions

    /// The question "deploy at 6:30" is answered with, rendered through the
    /// same two functions the assistant calls.
    static func morningOrEveningForSixThirty() -> String {
        guard let question = AssistCardCommand.morningOrEvening("deploy at 6:30") else {
            return ""
        }
        return AssistWording.morningOrEvening(
            clock: question.clock, sayMorning: question.sayMorning, sayEvening: question.sayEvening
        )
    }

    /// The answer to "deploy at 6.30 pm", and the form it takes when a comma
    /// is all that stood in the way — each rendered
    /// through the same two functions the assistant calls (issue #277).
    static func sayTheTimeAs(for sentence: String) -> String {
        guard let respelling = AssistCardCommand.timeToSayAs(sentence) else {
            return ""
        }
        return AssistWording.sayTheTimeAs(
            written: respelling.written, say: respelling.say, onlyDifference: respelling.onlyDifference
        )
    }

    /// A backup's file name, for the sentences that say when one was made.
    static let sampleBackup: String = "{course}_backup_2026-09-08_190000.zip"

    /// A sentence built with `sampleBackup`, its moment put back as
    /// `{when}`: a date reads as each computer writes it, so the file holds
    /// the placeholder.
    static func sayingWhen(_ sentence: String) -> String {
        let shown: String = SharedMediaWording.shownInBackups(sampleBackup).when
        return sentence.replacingOccurrences(of: shown, with: "{when}")
    }

    /// The wording file's contents.
    ///
    /// Every value here comes from calling the real function with the
    /// placeholders as its arguments — which is the whole reason
    /// `AssistWording` takes Strings where the rest of the app has an Int.
    static func wording() -> [String: Any] {
        let course: String = coursePlaceholder
        let section: String = sectionPlaceholder
        let assistant: String = assistantPlaceholder
        let place: String = "\(course) Section \(section)"
        let table: [String: String] = [
            "deployApproval": AssistWording.deployApproval,
            "deployQuestion": AssistWording.deployQuestion,
            "scheduleQuestion": AssistWording.scheduleQuestion,
            "planQuestion": AssistWording.planQuestion,
            // Rendered through the REAL question for "deploy at 6:30", not
            // from placeholders, so the sentence in the contract is the one a
            // teacher reads for that input — and the scenario that types it can
            // match it as written. The answer sentences for every other input
            // are in assist-cases.json → deployAtATime.asked (issue #194).
            "morningOrEvening": AssistContract.morningOrEveningForSixThirty(),
            // The same, for a time written a way the family can read but does
            // not set (issue #277): the sentence for "deploy at 6.30 pm", and
            // the form a comma alone gives it. What every other
            // input is answered with is in assist-cases.json →
            // deployAtATime.sayItAs.
            "sayTheTimeAs": AssistContract.sayTheTimeAs(for: "deploy at 6.30 pm"),
            "sayTheTimeAsWithoutTheComma": AssistContract.sayTheTimeAs(for: "deploy at 6:30 pm,"),
            // "Schedule a deploy" with no time, and a deploy-now answer to a
            // later time (#449): adopted from Windows byte for byte.
            "scheduleADeployNeedsATime": AssistWording.scheduleADeployNeedsATime,
            // Settler S3's answer (#440), in the three course shapes the
            // contract's nextClassUnits.pointerSentences rows name — each
            // row's `plainNext` ("Unit 2, Day 6") gives the latest unit, 2.
            "nextClassNeedsItsOwnPhrasing": AssistWording.nextClassNeedsItsOwnPhrasing(
                unitWord: "Unit", isNumbered: false, noun: .class, latestUnit: 2
            ),
            "nextClassNeedsItsOwnPhrasingInAModuleCourse": AssistWording.nextClassNeedsItsOwnPhrasing(
                unitWord: "Module", isNumbered: false, noun: .class, latestUnit: 2
            ),
            "nextClassNeedsItsOwnPhrasingInANumberedCourse": AssistWording.nextClassNeedsItsOwnPhrasing(
                unitWord: "Week", isNumbered: true, noun: .meeting, latestUnit: 9
            ),
            "deployAccepted": AssistWording.deployAccepted,
            "planAccepted": AssistWording.planAccepted,
            "cancelled": AssistWording.cancelled,
            "deployWasCancelled": AssistWording.deployWasCancelled,
            "rolloverWebsiteQuestion": AssistWording.rolloverWebsiteQuestion,
            "rolloverWebsiteQuestionForAMeeting": AssistWording.rolloverWebsiteQuestion(for: .meeting),
            "rolloverSayToStartANewWebsite": AssistCardCommand.rollOverOntoANewWebsite,
            "rolloverSayToKeepTheSameWebsite": AssistCardCommand.rollOverKeepingTheSameWebsite,
            "rolloverCouldNotStartANewWebsite": AssistWording.rolloverCouldNotStartANewWebsite,
            "rolloverCouldNotTell": AssistWording.rolloverCouldNotTell,
            "rolloverCouldNotTurnOffTheScheduledPublish":
                AssistWording.rolloverCouldNotTurnOffTheScheduledPublish,
            "rolloverStartedANewWebsite": AssistWording.rolloverStartedANewWebsite,
            "rolloverIsOnANewWebsite": AssistWording.rolloverIsOnANewWebsite,
            "rolloverHadNoWebsiteYet": AssistWording.rolloverHadNoWebsiteYet,
            "rolloverKeptTheSameWebsite": AssistWording.rolloverKeptTheSameWebsite,
            "rolloverWebsiteNotDecided": AssistWording.rolloverWebsiteNotDecided,
            "rolloverNeedsAWord": AssistWording.rolloverNeedsAWord(example: "{example}"),
            "rolloverSayTheWord": AssistWording.rolloverSayTheWord(example: "{example}"),
            "rolloverUntilAWordIsChosen": AssistWording.rolloverUntilAWordIsChosen,
            "rolloverTurnedOffTheScheduledPublish": AssistWording.rolloverTurnedOffTheScheduledPublish,
            "undoScheduleStartsAtTheNextLogin": AssistWording.undoScheduleStartsAtTheNextLogin,
            "noCoursesYet": AssistWording.noCoursesYet,
            "whatPublishingMeans": AssistWording.whatPublishingMeans,
            "publishingAlreadyExplained": AssistWording.publishingAlreadyExplained(
                course: course, section: section
            ),
            // The classes a publish followed a link onto and left alone. Two
            // keys for one function, the way `otherClassesWouldMove…` is: one
            // rendering cannot show both branches.
            //
            // The class names are LITERALS rather than `{page}`, for the same
            // reason `copiedTo` passes a real date. Half of what the other
            // platform has to match here is the LISTING — the curly quotes and
            // the word "and" between two names — and a placeholder pair would
            // have had to borrow `{copy}`, which means something else
            // entirely.
            "linkedClassWasLeftAlone": AssistWording.linkedClassesWereLeftAlone(
                AssistPublishPlan.listing(["Unit 2, Day 4"]), count: 1
            ),
            "linkedClassesWereLeftAlone": AssistWording.linkedClassesWereLeftAlone(
                AssistPublishPlan.listing(["Unit 2, Day 4", "Unit 2, Day 5"]), count: 2
            ),
            // A linked class an unpublish stopped at and left visible (#201),
            // rendered through the plan's own line so what Windows matches is
            // the frame, the curly quotes and the page name as well as the
            // reason — literal names, for the reason given just above.
            "linkedClassStaysVisible": AssistPublishPlan.stayingVisibleLine(
                title: "Unit 2, Day 4", reason: .aClassOfItsOwn, noun: .class
            ),
            // The plan's one-page pieces (#524): what the card's lines and
            // the menu's plan table are both made of.
            "planWillBecomeVisible": AssistWording.planWillBecomeVisible,
            "planWillBecomeHidden": AssistWording.planWillBecomeHidden,
            "planWillBecomeVisibleWithTheDateOf": AssistWording.planWillBecome(
                visible: true, withTheDatesOf: ["Unit 4, Day 24"]
            ),
            "planStaysVisibleBecause": AssistWording.planStaysVisibleBecause(
                AssistPublishKept.Reason.keyLinks.finishing(noun: .class)
            ),
            "planNothingWouldChange": AssistWording.planNothingWouldChange,
            // A plan's first line, and a whole unit's two (ruling 223.12):
            // a key for each verb, for the reason the pieces above have one.
            "planPublishingPages": AssistWording.planForPages(course: course, section: section, publishing: true),
            "planHidingPages": AssistWording.planForPages(course: course, section: section, publishing: false),
            "planPublishingAUnit": AssistWording.planForAUnit(
                course: course, section: section, unit: "Unit 4", publishing: true
            ),
            "planHidingAUnit": AssistWording.planForAUnit(
                course: course, section: section, unit: "Unit 4", publishing: false
            ),
            "workedOutPublishingAUnit": AssistWording.workedOutAUnit("Unit 4", publishing: true),
            "workedOutHidingAUnit": AssistWording.workedOutAUnit("Unit 4", publishing: false),
            "workedOutHidingPages": AssistWording.workedOutHidingPages,
            "planClassesWouldBePublished": AssistWording.planClassesInAUnit(
                count: 3, startingWith: "Unit 4, Day 3", publishing: true
            ),
            "planClassesWouldBeHidden": AssistWording.planClassesInAUnit(
                count: 3, startingWith: "Unit 4, Day 1", publishing: false
            ),
            "planLinkedPagesArePublishedToo": AssistWording.planLinkedPagesArePublishedToo,
            "backingUpFirst": AssistWording.backingUpFirst(course: course),
            "changedWhileSavingACopy": AssistWording.changedWhileSavingACopy(course: course, section: section),
            "backedUpCourse": sayingWhen(AssistWording.backedUpCourse(
                course: course, to: sampleBackup
            )),
            "backupCouldNotBeRead": sayingWhen(AssistWording.backupCouldNotBeRead(sampleBackup)),
            "backedUpFirstThenTheWayBack": sayingWhen(AssistWording.backedUpFirstThenTheWayBack(sampleBackup)),
            // Two keys for one function again, for the same reason, and
            // with literal page names for the reason `linkedClassWasLeftAlone`
            // gives: half of what the other platform has to match is the
            // LISTING (#186).
            "pagesWhoseSettingsCannotBeAddedTo": AssistWording.pagesWhoseSettingsCannotBeAddedTo(
                AssistPublishPlan.listingAFew(["Unit 2, Day 4"]), count: 1
            ),
            "pagesWhoseSettingsCannotBeAddedToNamingSeveral": AssistWording.pagesWhoseSettingsCannotBeAddedTo(
                AssistPublishPlan.listingAFew(
                    ["Unit 2, Day 4", "Unit 2, Day 5", "Unit 2, Day 6", "Unit 2, Day 7", "Unit 2, Day 8"]
                ),
                count: 5
            ),
            "pageWhoseNewDateCouldNotBeSet": AssistWording.pagesWhoseNewDateCouldNotBeSet(
                AssistPublishPlan.listingAFew(["Unit 2, Day 4"]), count: 1
            ),
            "pagesWhoseNewDatesCouldNotBeSet": AssistWording.pagesWhoseNewDateCouldNotBeSet(
                AssistPublishPlan.listingAFew(["Unit 2, Day 4", "Unit 2, Day 5"]), count: 2
            ),
            // Two keys for one function: the sentence changes every pronoun
            // in it between one page and several, and one rendering cannot
            // show both (#182).
            "sharedPageWhoseSettingCouldNotBePutBack":
                AssistWording.sharedPagesWhoseSettingsCouldNotBePutBack(count: 1, section: section),
            "sharedPagesWhoseSettingsCouldNotBePutBack":
                AssistWording.sharedPagesWhoseSettingsCouldNotBePutBack(count: 2, section: section),
            "planWasCancelled": AssistWording.planWasCancelled,
            "deployed": AssistWording.deployed(course: course, section: section),
            "couldNotBuildBeforeDeploying": AssistWording.couldNotBuildBeforeDeploying(
                course: course, section: section
            ),
            "deployDidNotFinish": AssistWording.deployDidNotFinish(course: course, section: section),
            "deployNeedsAnAnswer": AssistWording.deployNeedsAnAnswer(course: course, section: section),
            "deployRefusedWhileALaterDeployWorks": AssistWording.deployRefusedWhileALaterDeployWorks(
                course: course, section: section
            ),
            "deployRefusedWhileItsSectionDeploys": AssistWording.deployRefusedWhileItsSectionDeploys(
                course: course, section: section
            ),
            "deployRefusedWhileItsSectionIsBeingBuilt": AssistWording.deployRefusedWhileItsSectionIsBeingBuilt(
                course: course, section: section
            ),
            "deployNeedsAnAnswerAt": AssistWording.deployNeedsAnAnswerAt(
                course: course, section: section, destinations: "{destinations}"
            ),
            "deployWentOutTo": AssistWording.deployWentOutTo(destinations: "{destinations}"),
            "previewBuildNeedsAnAnswer": AssistWording.previewBuildNeedsAnAnswer(course: course, section: section),
            "sectionIsBusy": AssistWording.sectionIsBusy(course: course, section: section),
            "courseIsBusy": AssistWording.courseIsBusy(course: course),
            "courseIsBeingBuilt": AssistWording.courseIsBeingBuilt(course: course),
            "pagesAChangeCouldNotFinish": AssistWording.pagesAChangeCouldNotFinish(
                AssistPublishPlan.listingAFew(["Unit 1, Day 3"]), count: 1
            ),
            "pagesAChangeCouldNotFinishNamingSeveral": AssistWording.pagesAChangeCouldNotFinish(
                AssistPublishPlan.listingAFew(["Unit 1, Day 3", "Unit 1, Day 4"]), count: 2
            ),
            "publishStoppedPartWay": AssistWording.publishStoppedPartWay(what: "{what}", problem: "{problem}"),
            "restoreSectionPutsItBack": AssistWording.restoreSectionPutsItBack(section: section),
            "openEndedPublishRefused": AssistWording.openEndedPublishRefused(day: "{day}"),
            "changesAreSavedPreviewShowsTheOldPages": AssistWording.changesAreSavedPreviewShowsTheOldPages(
                course: course, section: section
            ),
            "changesAreSavedWhileTheCourseIsBuilt": AssistWording.changesAreSavedWhileTheCourseIsBuilt(
                course: course, section: section
            ),
            "deployClosedAnOpenPreview": AssistWording.deployClosedAnOpenPreview(course: course, section: section),
            "courseIsBeingCopied": AssistWording.courseIsBeingCopied(course: course),
            // A Claude, Codex or GitHub Copilot session opened from Plantoir holding its course (#458).
            // Two keys for each counted sentence, one rendering per branch.
            // Each with the slot left as {assistant} (#783), filled from
            // what the hold records: shared-rules.json -> doorCourseHold.naming.
            "availableOnceYouFinishRevisingWithClaude": AssistWording.availableOnceYouFinishRevising(with: assistant),
            "courseIsAlreadyBeingRevised": AssistWording.courseIsAlreadyBeingRevised(course: course),
            "finishTheClaudeSessionFirst": AssistWording.finishTheSessionFirst(assistant: assistant),
            "claudeIsRevisingTheCourseRename": AssistWording.sessionIsRevisingTheCourse(
                course: course, then: "rename", assistant: assistant
            ),
            "claudeIsRevisingTheCourseRestore": AssistWording.sessionIsRevisingTheCourse(
                course: course, then: "restore", assistant: assistant
            ),
            "claudeIsRevisingTheCourseAddSection": AssistWording.sessionIsRevisingTheCourse(
                course: course, then: "add the section", assistant: assistant
            ),
            "backupKeptForAClaudeSession": AssistWording.backupsKeptForASession(
                course: course, count: 1, assistant: assistant
            ),
            "backupsKeptForAClaudeSession": AssistWording.backupsKeptForASession(
                course: course, count: 2, assistant: assistant
            ),
            "finishTheClaudeSessionToDeleteItsBackup": AssistWording.finishTheSessionToDeleteItsBackup(
                course: course, count: 1, assistant: assistant
            ),
            "finishTheClaudeSessionToDeleteItsBackups": AssistWording.finishTheSessionToDeleteItsBackup(
                course: course, count: 2, assistant: assistant
            ),
            "courseIsBeingBuiltElsewhere": AssistWording.courseIsBeingBuiltElsewhere(course: course),
            "sectionIsBeingDeployed": AssistWording.sectionIsBeingDeployed(course: course, section: section),
            "sectionIsBeingBuiltElsewhere": AssistWording.sectionIsBeingBuiltElsewhere(course: course, section: section),
            "previewIsRebuilding": AssistWording.previewIsRebuilding(course: course, section: section),
            // The assistant's Open in Obsidian (#610).
            "openedThePageInObsidian": AssistWording.openedThePageInObsidian(page: pagePlaceholder),
            "openedTheSectionNoPageShowing": AssistWording.openedTheSectionNoPageShowing(
                course: course, section: section
            ),
            "openedTheSectionPageNotFound": AssistWording.openedTheSectionPageNotFound(
                course: course, section: section
            ),
            "obsidianOpensAfterTheQuestion": AssistWording.obsidianOpensAfterTheQuestion(
                course: course, section: section
            ),
            "obsidianIsAlreadyOpening": AssistWording.obsidianIsAlreadyOpening(course: course),
            "obsidianIsNotOnThisMachine": AssistWording.obsidianIsNotOnThisMachine(
                machine: MachineWord.placeholder
            ),
            "openInObsidianIsInTheSectionWindow": AssistWording.openInObsidianIsInTheSectionWindow(
                course: course, section: section
            ),
            "openInObsidianFoundNoWindow": AssistWording.openInObsidianFoundNoWindow(
                course: course, section: section
            ),
            "openInObsidianDidNotOpen": AssistWording.openInObsidianDidNotOpen(
                course: course, section: section
            ),
            "builtWithNoWindowOpen": AssistWording.builtWithNoWindowOpen(course: course, section: section),
            "rebuiltForACallerWithNoWindow": AssistWording.rebuiltForACallerWithNoWindow(
                course: course, section: section
            ),
            "previewDidNotBuild": AssistWording.previewDidNotBuild(course: course, section: section),
            "previewDidNotBuildForACallerWithNoWindow": AssistWording.previewDidNotBuildForACallerWithNoWindow(
                course: course, section: section
            ),
            "previewDidNotBuildBecause": AssistWording.previewDidNotBuildBecause(
                course: course, section: section, reason: "{reason}"
            ),
            "whereTheOutputIs": AssistWording.whereTheOutputIs,
            "nothingToDo": AssistWording.nothingToDo,
            // "Already the way you asked" (#174): one key per branch, and the
            // whole-unit forms with a concrete unit, the way `wouldMakeRoom`
            // shows a concrete position — neither runner substitutes {unit}.
            "alreadyPublishedOne": AssistWording.alreadyPublishedOne,
            "alreadyHiddenOne": AssistWording.alreadyHiddenOne,
            "alreadyPublishedSeveral": AssistWording.alreadyPublishedSeveral,
            "alreadyHiddenSeveral": AssistWording.alreadyHiddenSeveral,
            "unitAlreadyPublished": AssistWording.unitAlreadyPublished(unitWord: "Unit", unit: 4),
            "unitAlreadyHidden": AssistWording.unitAlreadyHidden(unitWord: "Unit", unit: 4),
            "answerWasCutOff": AssistWording.answerWasCutOff,
            "answerLeftOutWhatItWasFor": AssistWording.answerLeftOutWhatItWasFor,
            "wentRoundWithoutFinishing": AssistWording.wentRoundWithoutFinishing,
            "noCourseNamed": AssistWording.noCourseNamed,
            // A call that named no section (#865), and add_classes with no
            // unit or no count.
            "noSectionNamed": AssistWording.noSectionNamed(course: course, sections: sectionsPlaceholder),
            "noSectionNamedAndNoSections": AssistWording.noSectionNamedAndNoSections(course: course),
            "addClassesNeedsAUnit": AssistWording.addClassesNeedsAUnit(),
            "addClassesNeedsAUnitForAMeeting": AssistWording.addClassesNeedsAUnit(noun: .meeting),
            "addClassesNeedsACount": AssistWording.addClassesNeedsACount(),
            "addClassesNeedsACountForAMeeting": AssistWording.addClassesNeedsACount(noun: .meeting),
            "didNotFollowThat": AssistWording.didNotFollowThat,
            // A call naming a course that is not this window's. Two keys for
            // two different facts, not two phrasings of one: the first can
            // tell a teacher to go and open that course, the second cannot,
            // because there is no such course to open.
            "askedAboutAnotherCourse": AssistWording.askedAboutAnotherCourse(
                course: course, otherCourse: otherCoursePlaceholder
            ),
            "askedAboutACourseThatIsNotHere": AssistWording.askedAboutACourseThatIsNotHere(
                course: course, otherCourse: otherCoursePlaceholder
            ),
            // A course kept for reference. The first of these is also in
            // shared-rules.json, because the shared Python has to say it and
            // cannot read this file; a test pins the two together.
            "deployRefusedForAReferenceCourse": AssistWording.deployRefusedForAReferenceCourse(
                course: course
            ),
            "askedAboutAReferenceCourse": AssistWording.askedAboutAReferenceCourse(
                course: course, otherCourse: otherCoursePlaceholder
            ),
            // Taking something back. The placeholder stands in for the change's
            // own past-tense clause — "hid Unit 4, Day 23" — which is
            // what makes these sentences rather than slots: the undo used to
            // read "Undid unpublished 2 pages in ADA1O Section 1."
            "scheduleReplaces": AssistWording.scheduleReplaces(moment: momentPlaceholder),
            "undid": AssistWording.undid(changePlaceholder),
            "undidPartly": AssistWording.undidPartly(changePlaceholder, leftAlone: 2),
            "couldNotUndo": AssistWording.couldNotUndo(changePlaceholder, leftAlone: 2),
            "undoIsStillAvailable": AssistWording.undoIsStillAvailable,
            "nothingToUndo": AssistWording.nothingToUndo,
            // The window's "undo that" and "redo that" are Edit > Undo and
            // Redo (Round 34 number 1, Round 37 numbers 2 and 3; #1090).
            "editUndoDone": AssistWording.editUndoDone(titlePlaceholder),
            "editRedoDone": AssistWording.editRedoDone(titlePlaceholder),
            "nothingToUndoInThisWorkingFolder": AssistWording.nothingToUndoInThisWorkingFolder,
            "nothingToRedoInThisWorkingFolder": AssistWording.nothingToRedoInThisWorkingFolder,
            "editUndoCancelled": AssistWording.editUndoCancelled(stepPlaceholder),
            "editRedoCancelled": AssistWording.editRedoCancelled(stepPlaceholder),
            "startOfYearNeedsItsPlan": AssistWording.startOfYearNeedsItsPlan(course: course, section: section),
            "startOfYearPlanHasChanged": AssistWording.startOfYearPlanHasChanged(
                course: course, section: section
            ),
            "startOfYearNeedsABackup": AssistWording.startOfYearNeedsABackup(course: course),
            "undoDoesNotReachTheLiveSite": AssistWording.undoDoesNotReachTheLiveSite,
            "aCreatedPageCanBeTakenBack": AssistWording.aCreatedPageCanBeTakenBack,
            "previewNotRebuiltForAHiddenPage": AssistWording.previewNotRebuiltForAHiddenPage,
            // Duplicating a class. The date is a LITERAL rather than a
            // placeholder: Windows formats a real date before its own
            // sentence ever sees it, so "{date}" is a shape that side cannot
            // render, and `backedUpCourse` above already passes a real file
            // name for the same reason.
            "duplicated": AssistWording.duplicated(page: pagePlaceholder, as: copyPlaceholder),
            "everyLinkWorks": AssistWording.everyLinkWorks,
            // The last sweep of #1001 (2026-12-27): sentences the answers
            // typed where they were said. `AssistWordingLastSweep.swift`.
            "planPagesOnlyTheyUseComeDown": AssistWording.planPagesOnlyTheyUseComeDown,
            "foundPages": AssistWording.foundPages(12, in: place),
            "foundPagesNamingOne": AssistWording.foundPages(1, in: place),
            "nothingMatchedInASection": AssistWording.nothingMatchedInASection(place),
            "sectionHasNoPages": AssistWording.sectionHasNoPages(place),
            "noPageMatches": AssistWording.noPageMatches("Day 3", in: place),
            "studentsWouldSee": AssistWording.studentsWouldSee(12, in: place),
            "studentsWouldSeeNamingOne": AssistWording.studentsWouldSee(1, in: place),
            "linksToAPageThatIsNotThere": AssistWording.linksToAPageThatIsNotThere(12),
            "linksToAPageThatIsNotThereNamingOne": AssistWording.linksToAPageThatIsNotThere(1),
            "eitherPublishOrTakeTheLinkOff": AssistWording.eitherPublishOrTakeTheLinkOff,
            "previewIsBuildingNow": AssistWording.previewIsBuildingNow(showing: 12),
            "previewIsBuildingNowNamingOne": AssistWording.previewIsBuildingNow(showing: 1),
            "nothingIsBeingPreviewed": AssistWording.nothingIsBeingPreviewed,
            "noDeployScheduled": AssistWording.noDeployScheduled(place),
            "noDeployScheduledSoNothingToCallOff": AssistWording.noDeployScheduledSoNothingToCallOff(place),
            "cancelledTheScheduledDeploy": AssistWording.cancelledTheScheduledDeploy(place),
            "nothingWasScheduled": AssistWording.nothingWasScheduled,
            "thatCouldNotBeCancelled": AssistWording.thatCouldNotBeCancelled,
            "theNextClassPageAlreadyExists": AssistWording.theNextClassPageAlreadyExists(),
            "theNextClassPageAlreadyExistsForAMeeting": AssistWording.theNextClassPageAlreadyExists(noun: .meeting),
            "nothingNeededAddingThePageExists": AssistWording.nothingNeededAddingThePageExists,
            "everyDateOnFile": AssistWording.everyDateOnFile(place),
            "thereAreMoreDates": AssistWording.thereAreMoreDates(3),
            "thereAreMoreDatesNamingOne": AssistWording.thereAreMoreDates(1),
            "lookThePageOverInPlantoir": AssistWording.lookThePageOverInPlantoir,
            "workedOutPublishingAClassOnADay": AssistWording.workedOutPublishingAClassOnADay("2026-09-15"),
            "workedOutPublishingPages": AssistWording.workedOutPublishingPages,
            "workedOutTheStartOfTheYear": AssistWording.workedOutTheStartOfTheYear(course: course, section: section),
            "workedOutSchedulingADeploy": AssistWording.workedOutSchedulingADeploy,
            "workedOutTheNextClassPage": AssistWording.workedOutTheNextClassPage,
            "workedOutDuplicatingAPage": AssistWording.workedOutDuplicatingAPage(pagePlaceholder),
            "workedOutRollingOver": AssistWording.workedOutRollingOver,
            "workedOutReDating": AssistWording.workedOutReDating,
            "workedOutMakingRoom": AssistWording.workedOutMakingRoom,
            "workedOutPointingAtExpectations": AssistWording.workedOutPointingAtExpectations(pagePlaceholder),
            "workedOutWhereHowITeachGoes": AssistWording.workedOutWhereHowITeachGoes,
            "workedOutReplacingHowITeach": AssistWording.workedOutReplacingHowITeach,
            // #1001, same words, one entry, the first slice: the plans and
            // what carrying one out says. `AssistWordingPlans.swift`.
            "planPagesWouldChange": AssistWording.planPagesWouldChange(3),
            "planPagesWouldChangeNamingOne": AssistWording.planPagesWouldChange(1),
            "andSoManyMore": AssistWording.andSoManyMore(5),
            "planPagesAlreadyPublished": AssistWording.planPagesAlreadyPublished(3),
            "planPagesAlreadyPublishedNamingOne": AssistWording.planPagesAlreadyPublished(1),
            "planPagesAlreadyHidden": AssistWording.planPagesAlreadyHidden(3),
            "planPagesAlreadyHiddenNamingOne": AssistWording.planPagesAlreadyHidden(1),
            "planLinkedPagesStayPublished": AssistWording.planLinkedPagesStayPublished(2),
            "planLinkedPagesStayPublishedNamingOne": AssistWording.planLinkedPagesStayPublished(1),
            "staysAsAFoldersLandingPage": AssistWording.staysAsAFoldersLandingPage,
            "staysInKeyLinks": AssistWording.staysInKeyLinks,
            "staysAsACurriculumPage": AssistWording.staysAsACurriculumPage,
            "staysLinkedFrom": AssistWording.staysLinkedFrom(pagePlaceholder),
            "planTakesTheSameDateAs": AssistWording.planTakesTheSameDateAs("Unit 2, Day 4", page: "“\(pagePlaceholder)”"),
            "noPageInThisSectionIsCalled": AssistWording.noPageInThisSectionIsCalled("“Unit 9, Day 9” and “Unit 9, Day 10”"),
            "nothingNeededChanging": AssistWording.nothingNeededChanging,
            "aWholeUnitWasPublished": AssistWording.aWholeUnitWasPublished("Unit 4"),
            "aWholeUnitWasHidden": AssistWording.aWholeUnitWasHidden("Unit 4"),
            "backedUpBeforeThisConversation": AssistWording.backedUpBeforeThisConversation,
            "reDatePlanChangesNothing": AssistWording.reDatePlanChangesNothing,
            "reDatePagesWouldMove": AssistWording.reDatePagesWouldMove(3),
            "reDatePagesWouldMoveNamingOne": AssistWording.reDatePagesWouldMove(1),
            "movesToADay": AssistWording.movesToADay(page: pagePlaceholder, to: "2026-12-15"),
            "movesToADayWithItsClass": AssistWording.movesToADay(page: pagePlaceholder, to: "2026-12-15", with: "Unit 2, Day 4"),
            "curriculumPagesAreLeftAlone": AssistWording.curriculumPagesAreLeftAlone,
            "recordedDatesLeftOver": AssistWording.recordedDatesLeftOver(8),
            "recordedDatesLeftOverNamingOne": AssistWording.recordedDatesLeftOver(1),
            "makeRoomWouldChangeNothing": AssistWording.makeRoomWouldChangeNothing(place),
            "makeRoomPlanRenamed": AssistWording.makeRoomPlanRenamed(3),
            "makeRoomPlanRenamedNamingOne": AssistWording.makeRoomPlanRenamed(1),
            "makeRoomPlanNoLinks": AssistWording.makeRoomPlanNoLinks,
            "makeRoomPlanLinks": AssistWording.makeRoomPlanLinks(4),
            "makeRoomPlanLinksNamingOne": AssistWording.makeRoomPlanLinks(1),
            "unitAndDayNumbersStartAtOne": AssistWording.unitAndDayNumbersStartAtOne,
            "noPagesToMakeRoomIn": AssistWording.noPagesToMakeRoomIn(place, shape: "Unit N, Day N"),
            "nothingNeededMoving": AssistWording.nothingNeededMoving,
            "madeRoomByRenamingAndMoving": AssistWording.madeRoomByRenamingAndMoving(renamed: 3, moved: 5, links: 2),
            "madeRoomByRenamingAndMovingNamingOneLink": AssistWording.madeRoomByRenamingAndMoving(renamed: 3, moved: 5, links: 1),
            "unitNumberStartsAtOne": AssistWording.unitNumberStartsAtOne,
            "dayNumberStartsAtOne": AssistWording.dayNumberStartsAtOne,
            "pagesAlreadyThereLeftAlone": AssistWording.pagesAlreadyThereLeftAlone(["Unit 4, Day 1", "Unit 4, Day 2"]),
            "pagesAlreadyThereLeftAloneNamingOne": AssistWording.pagesAlreadyThereLeftAlone(["Unit 4, Day 1"]),
            "nothingToAddToThePage": AssistWording.nothingToAddToThePage(pagePlaceholder),
            "wouldAddExpectations": AssistWording.wouldAddExpectations(2, to: pagePlaceholder, in: place),
            "wouldAddExpectationsNamingOne": AssistWording.wouldAddExpectations(1, to: pagePlaceholder, in: place),
            "expectationsJoinTheBlock": AssistWording.expectationsJoinTheBlock,
            "expectationsGetABlock": AssistWording.expectationsGetABlock,
            "nothingElseOnThePageChanges": AssistWording.nothingElseOnThePageChanges,
            "notExpectationsInTheCourse": AssistWording.notExpectationsInTheCourse("A1.9, A2.9", count: 2, course: course),
            "notExpectationsInTheCourseNamingOne": AssistWording.notExpectationsInTheCourse("A1.9", count: 1, course: course),
            "expectationsAreWrappedInTheMarkers": AssistWording.expectationsAreWrappedInTheMarkers,
            "noExpectationMatches": AssistWording.noExpectationMatches("A1", course: course),
            "courseHasNoExpectations": AssistWording.courseHasNoExpectations(course),
            "nothingWasCreatedThePageIsThere": AssistWording.nothingWasCreatedThePageIsThere,
            "addedThePageDated": AssistWording.addedThePageDated("Unit 4, Day 3", on: "2026-12-15"),
            "codeIsShownByOneKeptForReference": AssistWording.codeIsShownByOneKeptForReference(course, kept: "ICS3U 2"),
            "codeIsShownBySeveralKeptForReference": AssistWording.codeIsShownBySeveralKeptForReference(course, kept: "ICS3U 2, ICS3U 3"),
            "pageUnreadableNothingChanged": AssistWording.pageUnreadableNothingChanged(pagePlaceholder),
            "aDateWithNoPageYet": AssistWording.aDateWithNoPageYet,
            "theOnesILeftAlone": AssistWording.theOnesILeftAlone,
            "scheduledADeploy": AssistWording.scheduledADeploy(place, to: "{destination}", at: "{moment}"),
            "morePagesThanListed": AssistWording.morePagesThanListed(40, of: 240),
            "rollOverPlanStartsANewWebsite": AssistWording.rollOverPlanStartsANewWebsite,
            "rollOverPlanWouldAlsoStartANewWebsite": AssistWording.rollOverPlanWouldAlsoStartANewWebsite,
            "rollOverPlanKeepsTheOldWebsite": AssistWording.rollOverPlanKeepsTheOldWebsite,
            "reDatingPublishedNothing": AssistWording.reDatingPublishedNothing,
            "askBeforeGoingAhead": AssistWording.askBeforeGoingAhead,
            // One wording for both computers (rulings 283, 211.F3 and 211.19).
            // `AssistWordingBothComputers.swift`.
            "noSuchCourse": AssistWording.noSuchCourse("{otherCourse}", courses: ["ICS3U", "MPM2D"]),
            "noSuchCourseNamingOne": AssistWording.noSuchCourse("{otherCourse}", courses: ["ICS3U"]),
            "scheduledDeployNeedsTheComputerAwake": AssistWording.scheduledDeployNeedsTheComputerAwake(
                machine: MachineWord.placeholder, awakeThen: AssistWording.awakeThenPlaceholder
            ),
            "scheduleDeployCard": AssistWording.scheduleDeployCard(
                place, to: "{destination}", at: "{moment}",
                machine: MachineWord.placeholder, awakeThen: AssistWording.awakeThenPlaceholder
            ),
            "stopAskingOfferTitle": AssistWording.stopAskingOfferTitle,
            "stopAskingOffer": AssistWording.stopAskingOffer(
                plans: AssistPlanMode.plansBeforeMentioningTheSetting,
                settings: AssistWording.assistantSettingsPlaceholder
            ),
            "stopAskingOfferJustDoIt": AssistWording.stopAskingOfferJustDoIt,
            "stopAskingOfferKeepChecking": AssistWording.stopAskingOfferKeepChecking,
            "unreadableTime": AssistWording.unreadableTime("{given}"),
            "unreadableDate": AssistWording.unreadableDate("{given}", for: "{argument}"),
            "noClassPagesInTheUnit": AssistWording.noClassPagesInTheUnit(unitWord: "Unit", unit: 9, in: place),
            "visiblePagesLinkedFromNowhere": AssistWording.visiblePagesLinkedFromNowhere(2),
            "visiblePagesLinkedFromNowhereNamingOne": AssistWording.visiblePagesLinkedFromNowhere(1),
            "doNotKnowWhenItMeets": AssistWording.doNotKnowWhenItMeets(place),
            "pageIsNowHidden": AssistWording.pagesAreNowHidden(1),
            "pagesAreNowHidden": AssistWording.pagesAreNowHidden(3),
            // Rulings 304.9 and 304.11, and Restore Section (#1001).
            // `AssistWordingOneEntry.swift`.
            "thePageIsNowHidden": AssistWording.thePageIsNowHidden(pagePlaceholder),
            "pagesArePublished": AssistWording.pagesArePublished(3),
            "pagesArePublishedNamingOne": AssistWording.pagesArePublished(1),
            "publishedThePage": AssistWording.publishedThePage(pagePlaceholder),
            "noSuchSection": AssistWording.noSuchSection(course: course, section: 4, sections: [1, 2]),
            "noSuchSectionNamingOne": AssistWording.noSuchSection(course: course, section: 4, sections: [1]),
            "alreadyPointsAt": AssistWording.alreadyPointsAt(page: pagePlaceholder, codes: ["A1.1", "A2.2"]),
            "expectationsAlreadyThere": AssistWording.expectationsAlreadyThere(["A1.1", "A2.2"]),
            "addedExpectations": AssistWording.addedExpectations(["A1.1", "A2.2"], to: pagePlaceholder),
            "addedExpectationsNamingOne": AssistWording.addedExpectations(["A1.1"], to: pagePlaceholder),
            "createdClassPages": AssistWording.createdClassPages(
                count: 3, in: "Unit 4 of \(place)", from: "2026-12-15", to: "2026-12-17"
            ),
            "createdClassPagesNamingOne": AssistWording.createdClassPages(
                count: 1, in: "Unit 4 of \(place)", from: "2026-12-15", to: "2026-12-15"
            ),
            "sectionRestoreNothingToPutBack": AssistWording.sectionRestoreNothingToPutBack,
            "sectionRestoreNoWorkingFolder": AssistWording.sectionRestoreNoWorkingFolder,
            "sectionRestoreBannerTitle": AssistWording.sectionRestoreBannerTitle(section: section),
            "sectionRestoreBannerDetail": AssistWording.sectionRestoreBannerDetail,
            "sectionRestoreDone": AssistWording.sectionRestoreDone(course: course, section: section),
            "sectionRestoreEditUndoTakesItBack": AssistWording.sectionRestoreEditUndoTakesItBack,
            // The How I Teach page (#209): shared-rules.json -> howITeachPage.
            "howITeachRead": AssistWording.howITeachRead(course: course, text: "{text}"),
            "howITeachMissing": AssistWording.howITeachMissing(course: course),
            "howITeachEmpty": AssistWording.howITeachEmpty(course: course),
            "howITeachDraftingBrief": AssistWording.howITeachDraftingBrief,
            "howITeachCutShort": AssistWording.howITeachCutShort(course: course, path: "{path}"),
            "howITeachPlanCreates": AssistWording.howITeachPlanCreates(course: course, path: "{path}"),
            "howITeachPlanReplaces": AssistWording.howITeachPlanReplaces(
                course: course, path: "{path}", words: "{words}", changed: "{changed}", mark: "{mark}"
            ),
            "howITeachAlreadyWritten": AssistWording.howITeachAlreadyWritten(course: course),
            "howITeachChangedSincePlanned": AssistWording.howITeachChangedSincePlanned(course: course),
            "howITeachNeedsWords": AssistWording.howITeachNeedsWords,
            "howITeachTooLong": AssistWording.howITeachTooLong,
            "howITeachCarriesNoSettings": AssistWording.howITeachCarriesNoSettings,
            "howITeachAnotherChange": AssistWording.howITeachAnotherChange,
            "howITeachOtherVersionKept": AssistWording.howITeachOtherVersionKept(kept: "{kept}"),
            "howITeachSaved": AssistWording.howITeachSaved(course: course),
            "howITeachIsNeverPublished": AssistWording.howITeachIsNeverPublished(course: course),
            // The links checklist (#379): the finding's sentence for an assistant.
            "linksIntoHiddenPagesWillBeOffered": AssistWording.linksIntoHiddenPagesWillBeOffered(
                course: course, section: section
            ),
            "howITeachBriefing": AssistWording.howITeachBriefing(courses: [course]),
            "howITeachListedAsWritten": AssistWording.howITeachListedAsWritten,
            "howITeachListedAsNotWritten": AssistWording.howITeachListedAsNotWritten,
            // "What does <page> link to?", answered in code (#167).
            "pageLinksTo": AssistWording.pageLinksTo(page: pagePlaceholder),
            "pageLinksToNothing": AssistWording.pageLinksToNothing(page: pagePlaceholder),
            "linkedPageIsADraft": AssistWording.linkedPageIsADraft,
            "linkedPageIsMissing": AssistWording.linkedPageIsMissing,
            "noPageCalled": AssistWording.noPageCalled(
                page: pagePlaceholder, course: course, section: section
            ),
            // A publish or a hide that named no page (#197).
            "noPagesCalled": AssistWording.noPagesCalled(
                pages: pagesPlaceholder, course: course, section: section
            ),
            "everyPageIsNotAPageToPublish": AssistWording.everyPageIsNotAPageToPublish(
                example: examplePlaceholder
            ),
            "everyPageIsNotAPageToHide": AssistWording.everyPageIsNotAPageToHide(
                example: examplePlaceholder
            ),
            "morePagesThanOneAreCalled": AssistWording.morePagesThanOneAreCalled(
                page: pagePlaceholder, course: course, section: section
            ),
            "pageCouldNotBeRead": AssistWording.pageCouldNotBeRead(page: pagePlaceholder),
            "copiedTo": AssistWording.copiedTo(
                page: pagePlaceholder, as: copyPlaceholder, on: "2026-09-14"
            ),
            "wouldBeCopiedTo": AssistWording.wouldBeCopiedTo(
                page: pagePlaceholder, as: copyPlaceholder, on: "2026-09-14"
            ),
            "theCopyStartsHidden": AssistWording.theCopyStartsHidden,
            // Two keys for one function: a rendering cannot show both
            // branches, and the branch that says nothing is renamed is the
            // one the mac did not say at all until 2026-09-19.
            "otherClassesWouldMoveAndLinksFollow": AssistWording.otherClassesWouldMove(
                moving: 2, renaming: 1
            ),
            "otherClassesWouldMoveKeepingTheirNames": AssistWording.otherClassesWouldMove(
                moving: 2, renaming: 0
            ),
            "otherClassesMoved": AssistWording.otherClassesMoved,
            "notANumberedClassPage": AssistWording.notANumberedClassPage(page: pagePlaceholder),
            "notANumberedClassPageForAMeeting": AssistWording.notANumberedClassPage(page: pagePlaceholder, noun: .meeting),
            "thePlaceForTheCopyIsStillTaken": AssistWording.thePlaceForTheCopyIsStillTaken(
                page: copyPlaceholder, backupNamed: nil
            ),
            "thePlaceForTheCopyIsStillTakenForAMeeting": AssistWording.thePlaceForTheCopyIsStillTaken(
                page: copyPlaceholder, backupNamed: nil, noun: .meeting
            ),
            "thePlaceForTheCopyIsStillTakenNamingTheBackupForAMeeting":
                sayingWhen(AssistWording.thePlaceForTheCopyIsStillTaken(
                    page: copyPlaceholder,
                    backupNamed: sampleBackup,
                    noun: .meeting
                )),
            "theCopyCouldNotBeMadeHiddenForAMeeting": AssistWording.theCopyCouldNotBeMadeHidden(
                page: pagePlaceholder, as: copyPlaceholder, backupNamed: nil, noun: .meeting
            ),
            "theCopyCouldNotBeMadeHiddenNamingTheBackupForAMeeting":
                sayingWhen(AssistWording.theCopyCouldNotBeMadeHidden(
                    page: pagePlaceholder, as: copyPlaceholder,
                    backupNamed: sampleBackup,
                    noun: .meeting
                )),
            "thePlaceForTheCopyIsStillTakenNamingTheBackup":
                sayingWhen(AssistWording.thePlaceForTheCopyIsStillTaken(
                    page: copyPlaceholder,
                    backupNamed: sampleBackup
                )),
            "theCopyCouldNotBeMadeHidden": AssistWording.theCopyCouldNotBeMadeHidden(
                page: pagePlaceholder, as: copyPlaceholder, backupNamed: nil
            ),
            "theCopyCouldNotBeMadeHiddenNamingTheBackup":
                sayingWhen(AssistWording.theCopyCouldNotBeMadeHidden(
                    page: pagePlaceholder, as: copyPlaceholder,
                    backupNamed: sampleBackup
                )),
            // A club's noun (#267). Every sentence a teacher reads that says
            // "class" in a club course has a `…ForAMeeting` twin here, rendered
            // from the same function with `noun: .meeting`, beside the "class"
            // form it has always had — some of which are keys for the first
            // time, having been typed inline in a planner until now. Both forms
            // take the SAME inputs apart from the noun and, where a page is
            // named, the page's shape ("Unit 3, Day 4" against "Week 5"), so
            // the difference between the two keys is the noun and nothing else.
            // None of the twins is ever part of what a model reads; see
            // documentation/10-local-ai-assistant.md. The one line a model
            // does read is the last of its instructions in a club (#1041).
            "instructionsSayMeeting": AssistWording.instructionsSayMeeting,
            "otherClassesWouldMoveAndLinksFollowForAMeeting": AssistWording.otherClassesWouldMove(
                moving: 2, renaming: 1, noun: .meeting
            ),
            "otherClassesWouldMoveKeepingTheirNamesForAMeeting": AssistWording.otherClassesWouldMove(
                moving: 2, renaming: 0, noun: .meeting
            ),
            "linkedClassWasLeftAloneForAMeeting": AssistWording.linkedClassesWereLeftAlone(
                AssistPublishPlan.listing(["Week 4"]), count: 1, noun: .meeting
            ),
            "linkedClassesWereLeftAloneForAMeeting": AssistWording.linkedClassesWereLeftAlone(
                AssistPublishPlan.listing(["Week 4", "Week 5"]), count: 2, noun: .meeting
            ),
            "linkedClassStaysVisibleForAMeeting": AssistPublishPlan.stayingVisibleLine(
                title: "Week 4", reason: .aClassOfItsOwn, noun: .meeting
            ),
            "giveDatesButton": AssistWording.giveDatesButton,
            "declineDatesButton": AssistWording.declineDatesButton,
            "mayIAskForYourDates": AssistWording.mayIAskForYourDates(for: .class),
            "mayIAskForYourDatesForAMeeting": AssistWording.mayIAskForYourDates(for: .meeting),
            "datesNotGivenYet": AssistWording.datesNotGivenYet(for: .class),
            "datesNotGivenYetForAMeeting": AssistWording.datesNotGivenYet(for: .meeting),
            "wouldMakeRoom": AssistWording.wouldMakeRoom(
                count: 2, at: "Unit 3, Day 4", course: course, section: section
            ),
            "wouldMakeRoomForAMeeting": AssistWording.wouldMakeRoom(
                count: 2, at: "Week 5", course: course, section: section, noun: .meeting
            ),
            "movedToLaterDays": AssistWording.movedToLaterDays(count: 3),
            "movedToLaterDaysForAMeeting": AssistWording.movedToLaterDays(count: 3, noun: .meeting),
            // The last words of make-room's answer, after what it says of the
            // new pages.
            "lookTheSectionOverBeforePublishing": AssistWording.lookTheSectionOverBeforePublishing,
            "madeRoom": AssistWording.madeRoom(count: 1, at: "Unit 3, Day 4"),
            "madeRoomForAMeeting": AssistWording.madeRoom(count: 1, at: "Week 5", noun: .meeting),
            "madeRoomNewPageIsHidden": AssistWording.madeRoomNewPagesAreHidden(count: 1),
            "madeRoomNewPagesAreHidden": AssistWording.madeRoomNewPagesAreHidden(count: 2),
            "newClassPageNote": AssistWording.newClassPageNote,
            "addClassesPlanNewPageIsHidden": AssistWording.addClassesPlanNewPagesAreHidden(count: 1),
            "addClassesPlanNewPagesAreHidden": AssistWording.addClassesPlanNewPagesAreHidden(count: 2),
            "addedClassesNewPageIsHidden": AssistWording.addedClassesNewPagesAreHidden(count: 1),
            "addedClassesNewPagesAreHidden": AssistWording.addedClassesNewPagesAreHidden(count: 2),
            "makeRoomPlanNewPage": AssistWording.makeRoomPlanNewPages(count: 1),
            "makeRoomPlanNewPages": AssistWording.makeRoomPlanNewPages(count: 2),
            "publishedTheClassOn": AssistWording.publishedTheClassOn("2026-09-14"),
            "publishedTheClassOnForAMeeting": AssistWording.publishedTheClassOn(
                "2026-09-14", noun: .meeting
            ),
            "publishedTheClassesOn": AssistWording.publishedTheClassesOn("2026-09-14", count: 2),
            "publishedTheClassesOnForAMeeting": AssistWording.publishedTheClassesOn(
                "2026-09-14", count: 2, noun: .meeting
            ),
            "wouldAddPages": AssistWording.wouldAddPages(
                count: 1, to: "Unit 4 of \(course) Section \(section)"
            ),
            "wouldAddPagesForAMeeting": AssistWording.wouldAddPages(
                count: 1, to: "\(course) Section \(section)", noun: .meeting
            ),
            "spareDatesAfterThese": AssistWording.spareDatesAfterThese(
                count: 3, source: "timetable.xlsx, block H"
            ),
            "spareDatesAfterTheseForAMeeting": AssistWording.spareDatesAfterThese(
                count: 3, source: "timetable.xlsx, block H", noun: .meeting
            ),
            "sharingTheLastDay": AssistWording.sharingTheLastDay(count: 1),
            "sharingTheLastDayForAMeeting": AssistWording.sharingTheLastDay(count: 1, noun: .meeting),
            "addedTheNextPage": AssistWording.addedTheNextPage(),
            "addedTheNextPageForAMeeting": AssistWording.addedTheNextPage(noun: .meeting),
            "reDatingOntoTheDatesOnFile": AssistWording.reDatingOntoTheDatesOnFile(
                course: course, section: section
            ),
            "reDatingOntoTheDatesOnFileForAMeeting": AssistWording.reDatingOntoTheDatesOnFile(
                course: course, section: section, noun: .meeting
            ),
            "reDatingOntoTheNewTimetable": AssistWording.reDatingOntoTheNewTimetable(
                course: course, section: section
            ),
            "reDatingBecomesTheDatesOnFile": AssistWording.reDatingBecomesTheDatesOnFile(),
            "reDatingReplacesTheDatesOnFile": AssistWording.reDatingReplacesTheDatesOnFile(),
            "reDatingUndoLeavesTheDatesOnFile": AssistWording.reDatingUndoLeavesTheDatesOnFile(),
            "reDatingUndoTwiceLeavesTheDatesOnFile": AssistWording.reDatingUndoTwiceLeavesTheDatesOnFile(),
            "pagesRunFrom": AssistWording.pagesRunFrom(
                count: 12, first: "2026-09-08 (Tuesday)", last: "2026-12-15 (Tuesday)"
            ),
            "pagesRunFromForAMeeting": AssistWording.pagesRunFrom(
                count: 12, first: "2026-09-08 (Tuesday)", last: "2026-12-15 (Tuesday)", noun: .meeting
            ),
            "pagesWithNoDayOfTheirOwn": AssistWording.pagesWithNoDayOfTheirOwn(
                count: 2, lastDay: "2026-12-15"
            ),
            "pagesWithNoDayOfTheirOwnForAMeeting": AssistWording.pagesWithNoDayOfTheirOwn(
                count: 2, lastDay: "2026-12-15", noun: .meeting
            ),
            "movesAndBecomesADraft": AssistWording.movesAndBecomesADraft(
                page: pagePlaceholder, to: "2026-12-15"
            ),
            "movesAndBecomesADraftForAMeeting": AssistWording.movesAndBecomesADraft(
                page: pagePlaceholder, to: "2026-12-15", noun: .meeting
            ),
            "movesToTheFirstDay": AssistWording.movesToTheFirstDay(
                page: pagePlaceholder, to: "2026-09-08"
            ),
            "movesToTheFirstDayForAMeeting": AssistWording.movesToTheFirstDay(
                page: pagePlaceholder, to: "2026-09-08", noun: .meeting
            ),
            "datesToFindADaysPage": AssistWording.datesToFindADaysPage(),
            "datesToFindADaysPageForAMeeting": AssistWording.datesToFindADaysPage(noun: .meeting),
            "datesToReplace": AssistWording.datesToReplace(for: "\(course) Section \(section)"),
            "datesToReplaceForAMeeting": AssistWording.datesToReplace(
                for: "\(course) Section \(section)", noun: .meeting
            ),
            // #1027: the Class Dates sheet's own sentences, each with its twin.
            "classDatesCourseMissing": AssistWording.classDatesCourseMissing(course: course),
            "classDatesCourseMissingForAMeeting": AssistWording.classDatesCourseMissing(course: course, noun: .meeting),
            "classDatesNoneGiven": AssistWording.classDatesNoneGiven(place: place),
            "classDatesNoneGivenForAMeeting": AssistWording.classDatesNoneGiven(place: place, noun: .meeting),
            "classDatesNotWrittenAsDates": AssistWording.classDatesNotWrittenAsDates(offenders: "2026-13-01", count: 1, place: place),
            "classDatesNotWrittenAsDatesForAMeeting": AssistWording.classDatesNotWrittenAsDates(offenders: "2026-13-01", count: 1, place: place, noun: .meeting),
            "classDatesOnFileUnreadable": AssistWording.classDatesOnFileUnreadable(place: place),
            "classDatesOnFileUnreadableForAMeeting": AssistWording.classDatesOnFileUnreadable(place: place, noun: .meeting),
            "classDatesTooFarFromToday": AssistWording.classDatesTooFarFromToday(offenders: "2569-09-08", count: 1, place: place),
            "classDatesTooFarFromTodayForAMeeting": AssistWording.classDatesTooFarFromToday(offenders: "2569-09-08", count: 1, place: place, noun: .meeting),
            "classDatesCouldNotBeSaved": AssistWording.classDatesCouldNotBeSaved(place: place),
            "classDatesCouldNotBeSavedForAMeeting": AssistWording.classDatesCouldNotBeSaved(place: place, noun: .meeting),
            "classDatesAreRemembered": AssistWording.classDatesAreRemembered(place: place),
            "classDatesAreRememberedForAMeeting": AssistWording.classDatesAreRemembered(place: place, noun: .meeting),
            "classDatesSetAside": AssistWording.classDatesSetAside(naming: "2569-09-08"),
            "classDatesSetAsideForAMeeting": AssistWording.classDatesSetAside(naming: "2569-09-08", noun: .meeting),
            "classDatesAlreadyRecorded": AssistWording.classDatesAlreadyRecorded(count: 12, place: place),
            "classDatesAlreadyRecordedForAMeeting": AssistWording.classDatesAlreadyRecorded(count: 12, place: place, noun: .meeting),
            "classDatesCameFrom": AssistWording.classDatesCameFrom(sourcePlaceholder),
            "classDatesReplace": AssistWording.classDatesReplace(count: 12, recorded: "2026-09-01", source: sourcePlaceholder),
            "classDatesReplaceNamingOne": AssistWording.classDatesReplace(count: 1, recorded: "2026-09-01", source: sourcePlaceholder),
            "classDatesReplaceWithNoDay": AssistWording.classDatesReplace(count: 12, recorded: nil, source: sourcePlaceholder),
            "classDatesToRemember": AssistWording.classDatesToRemember(count: 12, place: place, first: "2026-09-08 (Tuesday)", last: "2026-12-15 (Tuesday)"),
            "classDatesToRememberForAMeeting": AssistWording.classDatesToRemember(count: 12, place: place, first: "2026-09-08 (Tuesday)", last: "2026-12-15 (Tuesday)", noun: .meeting),
            "classDatesHalfRead": AssistWording.classDatesHalfRead(offenders: "2026-13-01", count: 1, from: "the pasted dates"),
            // #1027 round 3: the trail counts of Add Class… and of Deploy's
            // hide, the plan problems the menu sheets show, and the dates
            // card's summaries, each with its club twin.
            "addClassCountsNext": AssistWording.addClassCountsNext(),
            "addClassCountsNextForAMeeting": AssistWording.addClassCountsNext(noun: .meeting),
            "addClassCountsAsACopy": AssistWording.addClassCountsAsACopy(),
            "addClassCountsAsACopyForAMeeting": AssistWording.addClassCountsAsACopy(noun: .meeting),
            "untickedAtDeployCounts": AssistWording.untickedAtDeployCounts(count: 3),
            "untickedAtDeployCountsForAMeeting": AssistWording.untickedAtDeployCounts(count: 3, noun: .meeting),
            "timetableTooShortFrom": AssistWording.timetableTooShortFrom(needed: 4, from: "2026-12-08", has: 2),
            "timetableTooShortFromForAMeeting": AssistWording.timetableTooShortFrom(
                needed: 4, from: "2026-12-08", has: 2, noun: .meeting
            ),
            "timetableTooShortAfter": AssistWording.timetableTooShortAfter(count: 3, from: "2026-12-08", has: 2),
            "timetableTooShortAfterForAMeeting": AssistWording.timetableTooShortAfter(
                count: 3, from: "2026-12-08", has: 2, noun: .meeting
            ),
            "noDaysAfterTheLastPage": AssistWording.noDaysAfterTheLastPage(),
            "noDaysAfterTheLastPageForAMeeting": AssistWording.noDaysAfterTheLastPage(noun: .meeting),
            // #1027 round 4: the planners' refusals, each with its club twin.
            "askForAtLeastOneClass": AssistWording.askForAtLeastOneClass(),
            "askForAtLeastOneClassForAMeeting": AssistWording.askForAtLeastOneClass(noun: .meeting),
            "cannotMoveClassesWithoutDates": AssistWording.cannotMoveClassesWithoutDates(code: "COMP", number: 2),
            "cannotMoveClassesWithoutDatesForAMeeting": AssistWording.cannotMoveClassesWithoutDates(
                code: "COMP", number: 2, noun: .meeting
            ),
            "cannotDateNewClassesWithoutDates": AssistWording.cannotDateNewClassesWithoutDates(code: "COMP", number: 2),
            "cannotDateNewClassesWithoutDatesForAMeeting": AssistWording.cannotDateNewClassesWithoutDates(
                code: "COMP", number: 2, noun: .meeting
            ),
            "cannotDateANewClassWithoutDates": AssistWording.cannotDateANewClassWithoutDates(code: "COMP", number: 2),
            "cannotDateANewClassWithoutDatesForAMeeting": AssistWording.cannotDateANewClassWithoutDates(
                code: "COMP", number: 2, noun: .meeting
            ),
            "cannotReDateWithoutDates": AssistWording.cannotReDateWithoutDates(code: "COMP", number: 2),
            "cannotReDateWithoutDatesForAMeeting": AssistWording.cannotReDateWithoutDates(
                code: "COMP", number: 2, noun: .meeting
            ),
            "noNumberedClassPagesToReDate": AssistWording.noNumberedClassPagesToReDate(code: "COMP", number: 2),
            "noNumberedClassPagesToReDateForAMeeting": AssistWording.noNumberedClassPagesToReDate(
                code: "COMP", number: 2, noun: .meeting
            ),
            "noClassOnThatDay": AssistWording.noClassOnThatDay(
                weekday: "Tuesday", date: "2026-12-08", code: "COMP", number: 2
            ),
            "noClassOnThatDayForAMeeting": AssistWording.noClassOnThatDay(
                weekday: "Tuesday", date: "2026-12-08", code: "COMP", number: 2, noun: .meeting
            ),
            "linkedOnlyFromHiddenClasses": AssistWording.linkedOnlyFromHiddenClasses(count: 2, noun: .class),
            "linkedOnlyFromHiddenClassesForAMeeting": AssistWording.linkedOnlyFromHiddenClasses(count: 2, noun: .meeting),
            "linkedOnlyFromHiddenClassesWhatToDo": AssistWording.linkedOnlyFromHiddenClassesWhatToDo(noun: .class),
            "linkedOnlyFromHiddenClassesWhatToDoForAMeeting": AssistWording.linkedOnlyFromHiddenClassesWhatToDo(noun: .meeting),
            "nothingToAddEveryClassExists": AssistWording.nothingToAddEveryClassExists(where: "{where}", noun: .class),
            "nothingToAddEveryClassExistsForAMeeting": AssistWording.nothingToAddEveryClassExists(where: "{where}", noun: .meeting),
            "hiddenSoTheDeployShipsWithoutIt": AssistWording.hiddenSoTheDeployShipsWithoutIt,
            "theClassesThisDeployCarries": AssistWording.theClassesThisDeployCarries(noun: .class),
            "theClassesThisDeployCarriesForAMeeting": AssistWording.theClassesThisDeployCarries(noun: .meeting),
            "couldBeWellAfterTheClass": AssistWording.couldBeWellAfterTheClass(noun: .class),
            "couldBeWellAfterTheClassForAMeeting": AssistWording.couldBeWellAfterTheClass(noun: .meeting),
            "partWayTheClassDates": AssistWording.PartWayWhat.theClassDates.said(noun: .class),
            "partWayTheClassDatesForAMeeting": AssistWording.PartWayWhat.theClassDates.said(noun: .meeting),
            "partWayTheSectionsClassDates": AssistWording.PartWayWhat.theSectionsClassDates.said(noun: .class),
            "partWayTheSectionsClassDatesForAMeeting": AssistWording.PartWayWhat.theSectionsClassDates.said(noun: .meeting),
            "partWayTheClasses": AssistWording.PartWayWhat.theClasses.said(noun: .class),
            "partWayTheClassesForAMeeting": AssistWording.PartWayWhat.theClasses.said(noun: .meeting),
            "partWayTheClassesAndTheCopy": AssistWording.PartWayWhat.theClassesAndTheCopy.said(noun: .class),
            "partWayTheClassesAndTheCopyForAMeeting": AssistWording.PartWayWhat.theClassesAndTheCopy.said(noun: .meeting),
            "partWayTheCopyOfTheClass": AssistWording.PartWayWhat.theCopyOfTheClass.said(noun: .class),
            "partWayTheCopyOfTheClassForAMeeting": AssistWording.PartWayWhat.theCopyOfTheClass.said(noun: .meeting),
            "partWayTheClassesYouMadeRoomAmong": AssistWording.PartWayWhat.theClassesYouMadeRoomAmong.said(noun: .class),
            "partWayTheClassesYouMadeRoomAmongForAMeeting": AssistWording.PartWayWhat.theClassesYouMadeRoomAmong.said(noun: .meeting),
            "partWayTheClassesYouAskedFor": AssistWording.PartWayWhat.theClassesYouAskedFor.said(noun: .class),
            "partWayTheClassesYouAskedForForAMeeting": AssistWording.PartWayWhat.theClassesYouAskedFor.said(noun: .meeting),
            "undoneReDatedWhatTheClassesUse": AssistWording.undoneReDated(classes: 0, noun: .class),
            "undoneReDatedWhatTheClassesUseForAMeeting": AssistWording.undoneReDated(classes: 0, noun: .meeting),
            "undoneReDatedTheClasses": AssistWording.undoneReDated(classes: 3, noun: .class),
            "undoneReDatedTheClassesForAMeeting": AssistWording.undoneReDated(classes: 3, noun: .meeting),
            "undoneAddedTheClassPage": AssistWording.undoneAddedClassPages(["{page}"], noun: .class),
            "undoneAddedTheClassPageForAMeeting": AssistWording.undoneAddedClassPages(["{page}"], noun: .meeting),
            "undoneAddedTwoClassPages": AssistWording.undoneAddedClassPages(["{first}", "{second}"], noun: .class),
            "undoneAddedTwoClassPagesForAMeeting": AssistWording.undoneAddedClassPages(["{first}", "{second}"], noun: .meeting),
            "undoneAddedClassPages": AssistWording.undoneAddedClassPages(["1", "2", "3"], noun: .class),
            "undoneAddedClassPagesForAMeeting": AssistWording.undoneAddedClassPages(["1", "2", "3"], noun: .meeting),
            "trailChoseToAddTheNextClass": AssistWording.trailChoseToAddTheNextClass(asked: "{asked}", noun: .class),
            "trailChoseToAddTheNextClassForAMeeting": AssistWording.trailChoseToAddTheNextClass(asked: "{asked}", noun: .meeting),
            "noClassDateLeftForTheCopy": AssistWording.noClassDateLeftForTheCopy(),
            "noClassDateLeftForTheCopyForAMeeting": AssistWording.noClassDateLeftForTheCopy(noun: .meeting),
            "whichDayShouldTheNewClassTake": AssistWording.whichDayShouldTheNewClassTake(),
            "whichDayShouldTheNewClassTakeForAMeeting": AssistWording.whichDayShouldTheNewClassTake(noun: .meeting),
            "unusedDatesRunShort": AssistWording.unusedDatesRunShort(free: 1, undated: 2),
            "unusedDatesRunShortForAMeeting": AssistWording.unusedDatesRunShort(free: 1, undated: 2, noun: .meeting),
            "pagesNotNamedTheCoursesWay": AssistWording.pagesNotNamedTheCoursesWay(count: 2, shape: "Unit N, Day N"),
            "pagesNotNamedTheCoursesWayForAMeeting": AssistWording.pagesNotNamedTheCoursesWay(
                count: 2, shape: "Week N", noun: .meeting
            ),
            "workedOutTheClassDates": AssistWording.workedOutTheClassDates(),
            "workedOutTheClassDatesForAMeeting": AssistWording.workedOutTheClassDates(noun: .meeting),
            "rememberedTheClassDates": AssistWording.rememberedTheClassDates(count: 12, place: place),
            "rememberedTheClassDatesForAMeeting": AssistWording.rememberedTheClassDates(
                count: 12, place: place, noun: .meeting
            ),
            "classDatesHalfReadForAMeeting": AssistWording.classDatesHalfRead(offenders: "2026-13-01", count: 1, from: "the pasted dates", noun: .meeting),
            "datesForTheNextPage": AssistWording.datesForTheNextPage(),
            "datesForTheNextPageForAMeeting": AssistWording.datesForTheNextPage(noun: .meeting),
            "datesToDuplicate": AssistWording.datesToDuplicate(),
            "datesToDuplicateForAMeeting": AssistWording.datesToDuplicate(noun: .meeting),
            "datesToReDate": AssistWording.datesToReDate(),
            "datesToReDateForAMeeting": AssistWording.datesToReDate(noun: .meeting),
            "theSemesterBegins": AssistWording.theSemesterBegins(
                on: "Tuesday, 2026-09-08", showing: 3
            ),
            "theSemesterBeginsForAMeeting": AssistWording.theSemesterBegins(
                on: "Tuesday, 2026-09-08", showing: 3, noun: .meeting
            ),
            "allScheduledDatesHaveConcluded": AssistWording.allScheduledDatesHaveConcluded(
                count: 12, for: "\(course) Section \(section)", last: "Tuesday, 2026-12-15"
            ),
            "allScheduledDatesHaveConcludedForAMeeting": AssistWording.allScheduledDatesHaveConcluded(
                count: 12, for: "\(course) Section \(section)", last: "Tuesday, 2026-12-15", noun: .meeting
            ),
            "yourNextUpcoming": AssistWording.yourNextUpcoming(
                count: 3, for: "\(course) Section \(section)"
            ),
            "yourNextUpcomingForAMeeting": AssistWording.yourNextUpcoming(
                count: 3, for: "\(course) Section \(section)", noun: .meeting
            ),
            "pagesAcrossTheDates": AssistWording.pagesAcrossTheDates(
                for: "\(course) Section \(section)", pages: 4, dates: 12, spare: 8
            ),
            "pagesAcrossTheDatesForAMeeting": AssistWording.pagesAcrossTheDates(
                for: "\(course) Section \(section)", pages: 4, dates: 12, spare: 8, noun: .meeting
            ),
            "everyDateIsSpokenFor": AssistWording.everyDateIsSpokenFor(),
            "everyDateIsSpokenForForAMeeting": AssistWording.everyDateIsSpokenFor(noun: .meeting),
            "theNextWouldFallOn": AssistWording.theNextWouldFallOn("2026-09-14 (Monday)"),
            "theNextWouldFallOnForAMeeting": AssistWording.theNextWouldFallOn(
                "2026-09-14 (Monday)", noun: .meeting
            ),
            "reDated": AssistWording.reDated(count: 12, pagesTheyUse: 5),
            "reDatedForAMeeting": AssistWording.reDated(count: 12, pagesTheyUse: 5, noun: .meeting),
            "reDatedOnlyPagesTheyUse": AssistWording.reDatedOnlyPagesTheyUse(pagesTheyUse: 3),
            "everyPageIsAlreadyOnItsDay": AssistWording.everyPageIsAlreadyOnItsDay(course: "ICS3U", section: 1),
            "reDatedOnlyPagesTheyUseForAMeeting": AssistWording.reDatedOnlyPagesTheyUse(
                pagesTheyUse: 3, noun: .meeting
            ),
            // The Section menu (#457 batch B): the assistant's functions run
            // from the menu bar, and the `…FromTheMenu` twins of what they
            // say in the first person. Rendered with the same literals as
            // their conversational originals, so the two can be read side by
            // side.
            "pagesAChangeCouldNotFinishFromTheMenu": AssistWording.pagesAChangeCouldNotFinishFromTheMenu(
                AssistPublishPlan.listingAFew(["Unit 1, Day 3"]), count: 1
            ),
            "pagesAChangeCouldNotFinishFromTheMenuNamingSeveral": AssistWording.pagesAChangeCouldNotFinishFromTheMenu(
                AssistPublishPlan.listingAFew(["Unit 1, Day 3", "Unit 1, Day 4"]), count: 2
            ),
            "changedWhileSavingACopyFromTheMenu": AssistWording.changedWhileSavingACopyFromTheMenu(
                course: course, section: section
            ),
            "pagesWhoseSettingsCannotBeAddedToFromTheMenu": AssistWording.pagesWhoseSettingsCannotBeAddedToFromTheMenu(
                AssistPublishPlan.listingAFew(["Unit 2, Day 4"]), count: 1
            ),
            "pagesWhoseSettingsCannotBeAddedToFromTheMenuNamingSeveral":
                AssistWording.pagesWhoseSettingsCannotBeAddedToFromTheMenu(
                    AssistPublishPlan.listingAFew(
                        ["Unit 2, Day 4", "Unit 2, Day 5", "Unit 2, Day 6", "Unit 2, Day 7", "Unit 2, Day 8"]
                    ),
                    count: 5
                ),
            "pageWhoseNewDateCouldNotBeSetFromTheMenu": AssistWording.pagesWhoseNewDateCouldNotBeSetFromTheMenu(
                AssistPublishPlan.listingAFew(["Unit 2, Day 4"]), count: 1
            ),
            "pagesWhoseNewDatesCouldNotBeSetFromTheMenu": AssistWording.pagesWhoseNewDateCouldNotBeSetFromTheMenu(
                AssistPublishPlan.listingAFew(["Unit 2, Day 4", "Unit 2, Day 5"]), count: 2
            ),
            "noPageCalledFromTheMenu": AssistWording.noPageCalledFromTheMenu(
                page: pagePlaceholder, course: course, section: section
            ),
            "noPagesCalledFromTheMenu": AssistWording.noPagesCalledFromTheMenu(
                pages: pagesPlaceholder, course: course, section: section
            ),
            "noClassOnFromTheMenu": AssistWording.noClassOnFromTheMenu(
                day: "Monday, 2026-09-14", course: course, section: section
            ),
            "noClassOnFromTheMenuForAMeeting": AssistWording.noClassOnFromTheMenu(
                day: "Monday, 2026-09-14", course: course, section: section, noun: .meeting
            ),
            "courseIsBeingCopiedFromTheMenu": AssistWording.courseIsBeingCopiedFromTheMenu(course: course),
            "restoreFromBackupPutsItBack": AssistWording.restoreFromBackupPutsItBack,
            "datesToMakeRoom": AssistWording.datesToMakeRoom(),
            "datesToMakeRoomForAMeeting": AssistWording.datesToMakeRoom(noun: .meeting),
            "menuPublishPagesTitle": AssistWording.menuPublishPagesTitle(course: course, section: section),
            "menuHidePagesTitle": AssistWording.menuHidePagesTitle(course: course, section: section),
            "menuPublishClassTitle": AssistWording.menuPublishClassTitle(course: course, section: section),
            "menuPublishClassTitleForAMeeting": AssistWording.menuPublishClassTitle(
                course: course, section: section, noun: .meeting
            ),
            "menuReDateTitle": AssistWording.menuReDateTitle(course: course, section: section),
            "menuReDateTitleForAMeeting": AssistWording.menuReDateTitle(course: course, section: section, noun: .meeting),
            "menuMakeRoomTitle": AssistWording.menuMakeRoomTitle(course: course, section: section),
            "menuMakeRoomTitleForAMeeting": AssistWording.menuMakeRoomTitle(
                course: course, section: section, noun: .meeting
            ),
            "menuPickPagesToPublish": AssistWording.menuPickPagesToPublish(),
            "menuPickPagesToPublishForAMeeting": AssistWording.menuPickPagesToPublish(noun: .meeting),
            "menuPickPagesToHide": AssistWording.menuPickPagesToHide,
            "menuNoHiddenPages": AssistWording.menuNoHiddenPages(course: course, section: section),
            "menuNoVisiblePages": AssistWording.menuNoVisiblePages(course: course, section: section),
            "menuPickClassDay": AssistWording.menuPickClassDay(),
            "menuPickClassDayForAMeeting": AssistWording.menuPickClassDay(noun: .meeting),
            "menuMakeRoomAt": AssistWording.menuMakeRoomAt(),
            "menuMakeRoomAtForAMeeting": AssistWording.menuMakeRoomAt(noun: .meeting),
            "menuFindAPage": AssistWording.menuFindAPage,
            // #900: the tree of checkboxes in Publish Pages… and Hide Pages….
            "menuPageGroupOtherClasses": AssistWording.menuPageGroupOtherClasses(),
            "menuPageGroupOtherClassesForAMeeting": AssistWording.menuPageGroupOtherClasses(noun: .meeting),
            "menuPageGroupAllClasses": AssistWording.menuPageGroupAllClasses(),
            "menuPageGroupAllClassesForAMeeting": AssistWording.menuPageGroupAllClasses(noun: .meeting),
            "menuPageGroupTickedCount": AssistWording.menuPageGroupTickedCount(ticked: 5, of: 12),
            "menuTickedButNotShown": AssistWording.menuTickedButNotShown(count: 2),
            "menuTickedButNotShownOnePage": AssistWording.menuTickedButNotShown(count: 1),
            "menuPickDateColumn": AssistWording.menuPickDateColumn,
            "menuContinueButton": AssistWording.menuContinueButton,
            "menuPublishButton": AssistWording.menuPublishButton,
            "menuHideButton": AssistWording.menuHideButton,
            "menuReDateButton": AssistWording.menuReDateButton,
            "menuMakeRoomButton": AssistWording.menuMakeRoomButton,
            // Make Room's table (#1151).
            "menuMakeRoomNewPage": AssistWording.menuMakeRoomNewPage,
            "menuMakeRoomBecomes": AssistWording.menuMakeRoomBecomes("{page}"),
            "menuMakeRoomLinks": AssistWording.menuMakeRoomLinks(2),
            "menuMakeRoomLinksOneLink": AssistWording.menuMakeRoomLinks(1),
            "menuCancelButton": AssistWording.menuCancelButton,
            "menuDoneButton": AssistWording.menuDoneButton,
            // The Section menu's plan table (#524): the line above it, its
            // columns, and the cells only the table has.
            "menuPlanSummary": AssistWording.menuPlanSummary(changing: 8, already: 8, publishing: true),
            "menuPlanSummaryHiding": AssistWording.menuPlanSummary(changing: 3, already: 2, publishing: false),
            "menuPlanSummaryOnePage": AssistWording.menuPlanSummary(changing: 1, already: 0, publishing: true),
            "menuPlanPageColumn": AssistWording.menuPlanPageColumn,
            "menuPlanFolderColumn": AssistWording.menuPlanFolderColumn,
            "menuPlanChangeColumn": AssistWording.menuPlanChangeColumn,
            "menuPlanAlreadyVisible": AssistWording.menuPlanAlreadyVisible,
            "menuPlanAlreadyHidden": AssistWording.menuPlanAlreadyHidden,
            // #622: the checkbox under the table that holds them (#654).
            "menuPlanShowAlready": AssistWording.menuPlanShowAlready(count: 16, publishing: true),
            "menuPlanShowAlreadyHiding": AssistWording.menuPlanShowAlready(count: 2, publishing: false),
            "menuPlanShowAlreadyOnePage": AssistWording.menuPlanShowAlready(count: 1, publishing: true),
            "menuPlanShowAlreadyOnePageHiding": AssistWording.menuPlanShowAlready(count: 1, publishing: false),
            "menuPlanStaysAsItIs": AssistWording.menuPlanStaysAsItIs(),
            "menuPlanStaysAsItIsForAMeeting": AssistWording.menuPlanStaysAsItIs(noun: .meeting),
            "menuPlanStaysExactlyAsItIs": AssistWording.menuPlanStaysExactlyAsItIs,
            "menuSavingACopy": AssistWording.menuSavingACopy(course: course),
            "menuWorking": AssistWording.menuWorking,
            "menuRebuildPreviewTitle": AssistWording.menuRebuildPreviewTitle,
            // No longer the title of any Mac sheet since #897 replaced Add Next
            // Class with Add Class…. KEPT on purpose: Windows reads it
            // (AssistWording.Menu.cs) until it makes the same change, so it
            // leaves the contract in that piece, not before.
            "menuAddNextClassTitle": AssistWording.menuAddNextClassTitle(),
            "menuAddNextClassTitleForAMeeting": AssistWording.menuAddNextClassTitle(noun: .meeting),
            // #897: Classes ▸ Add Class…, in a new unit or as a copy of a class.
            "menuAddClassTitle": AssistWording.menuAddClassTitle(course: course, section: section),
            "menuAddClassTitleForAMeeting": AssistWording.menuAddClassTitle(
                course: course, section: section, noun: .meeting
            ),
            "menuHowToAddAClass": AssistWording.menuHowToAddAClass(),
            "menuHowToAddAClassForAMeeting": AssistWording.menuHowToAddAClass(noun: .meeting),
            "menuAddClassNextInThisUnit": AssistWording.menuAddClassNextInThisUnit(),
            "menuAddClassNextInThisUnitForAMeeting": AssistWording.menuAddClassNextInThisUnit(noun: .meeting),
            "menuAddClassNextInANumberedCourse": AssistWording.menuAddClassNextInThisUnit(numbered: true),
            "menuAddClassNextInANumberedCourseForAMeeting": AssistWording.menuAddClassNextInThisUnit(
                noun: .meeting, numbered: true
            ),
            "menuAddClassInANewUnit": AssistWording.menuAddClassInANewUnit(),
            "menuAddClassInANewUnitForAMeeting": AssistWording.menuAddClassInANewUnit(noun: .meeting),
            "menuAddClassInANewUnitInAModuleCourse": AssistWording.menuAddClassInANewUnit(unit: "module"),
            "menuAddClassNextInThisUnitInAModuleCourse": AssistWording.menuAddClassNextInThisUnit(unit: "module"),
            "menuAddClassGreyedNoUnits": AssistWording.menuAddClassGreyedNoUnits(),
            "menuAddClassGreyedNoUnitsForAMeeting": AssistWording.menuAddClassGreyedNoUnits(noun: .meeting),
            "menuAddClassGreyedNothingToCopy": AssistWording.menuAddClassGreyedNothingToCopy(),
            "menuAddClassGreyedNothingToCopyForAMeeting": AssistWording.menuAddClassGreyedNothingToCopy(noun: .meeting),
            "menuAddClassGreyedRenameUnfinished": AssistWording.menuAddClassGreyedRenameUnfinished(),
            "menuAddClassGreyedRenameUnfinishedForAMeeting": AssistWording.menuAddClassGreyedRenameUnfinished(
                noun: .meeting
            ),
            "menuAddClassGreyedRenameHoldsANewUnit": AssistWording.menuAddClassGreyedRenameUnfinished(copy: false),
            "menuAddClassGreyedRenameHoldsACopyInANumberedCourse": AssistWording.menuAddClassGreyedRenameUnfinished(
                newUnit: false, numbered: true
            ),
            "menuAddClassGreyedRenameHoldsACopyInANumberedCourseForAMeeting":
                AssistWording.menuAddClassGreyedRenameUnfinished(noun: .meeting, newUnit: false, numbered: true),
            "menuNeedsClassDatesFirst": AssistWording.menuNeedsClassDatesFirst(),
            "menuNeedsClassDatesFirstForAMeeting": AssistWording.menuNeedsClassDatesFirst(noun: .meeting),
            "menuAddClassAsACopy": AssistWording.menuAddClassAsACopy(),
            "menuAddClassAsACopyForAMeeting": AssistWording.menuAddClassAsACopy(noun: .meeting),
            "menuAddButton": AssistWording.menuAddButton,
            "menuPickClassToDuplicate": AssistWording.menuPickClassToDuplicate(),
            "menuPickClassToDuplicateForAMeeting": AssistWording.menuPickClassToDuplicate(noun: .meeting),
            "menuDuplicateButton": AssistWording.menuDuplicateButton,
            "duplicatedFromTheMenu": AssistWording.duplicatedFromTheMenu(
                page: pagePlaceholder, as: copyPlaceholder, on: "2026-09-14"
            ),
            "theCopyCouldNotBeMadeHiddenFromTheMenu": AssistWording.theCopyCouldNotBeMadeHiddenFromTheMenu(
                page: pagePlaceholder
            ),
            "menuTheNextPageIsAlreadyThere": AssistWording.menuTheNextPageIsAlreadyThere(page: copyPlaceholder),
            "menuUnitWordRenameUnfinished": AssistWording.menuUnitWordRenameUnfinished(),
            "menuUnitWordRenameUnfinishedForAMeeting": AssistWording.menuUnitWordRenameUnfinished(noun: .meeting),
            // #897 piece B: Classes ▸ Roll Over….
            "menuRollOverTitle": AssistWording.menuRollOverTitle(course: course, section: section),
            "menuDateNowColumn": AssistWording.menuDateNowColumn,
            "menuNewDateColumn": AssistWording.menuNewDateColumn,
            "menuWhyColumn": AssistWording.menuWhyColumn,
            "menuNoDateNow": AssistWording.menuNoDateNow,
            "menuPagesWouldMove": AssistWording.menuPagesWouldMove(5),
            "menuPagesWouldMoveOnePage": AssistWording.menuPagesWouldMove(1),
            "menuWhyTheFirstDay": AssistWording.menuWhyTheFirstDay(),
            "menuWhyTheFirstDayForAMeeting": AssistWording.menuWhyTheFirstDay(noun: .meeting),
            "menuWhyKeyLinksPointsAtIt": AssistWording.menuWhyKeyLinksPointsAtIt,
            "menuWhyWithItsClass": AssistWording.menuWhyWithItsClass("{page}"),
            "menuWhyItBecomesADraft": AssistWording.menuWhyItBecomesADraft(),
            "menuWhyItBecomesADraftForAMeeting": AssistWording.menuWhyItBecomesADraft(noun: .meeting),
            "menuClassDatesLabel": AssistWording.menuClassDatesLabel(),
            "menuClassDatesLabelForAMeeting": AssistWording.menuClassDatesLabel(noun: .meeting),
            "menuClassDatesValue": AssistWording.menuClassDatesValue(first: "{first}", last: "{last}"),
            "menuRollOverWebsiteLabel": AssistWording.menuRollOverWebsiteLabel,
            "menuRollOverScheduledDeployLabel": AssistWording.menuRollOverScheduledDeployLabel,
            "menuRollOverPublishedPagesLabel": AssistWording.menuRollOverPublishedPagesLabel,
            "menuRollOverNewAddressValue": AssistWording.menuRollOverNewAddressValue,
            "menuRollOverSameAddressValue": AssistWording.menuRollOverSameAddressValue(),
            "menuRollOverSameAddressValueForAMeeting": AssistWording.menuRollOverSameAddressValue(noun: .meeting),
            "menuRollOverNoWebsiteYetValue": AssistWording.menuRollOverNoWebsiteYetValue,
            "menuRollOverFolderValue": AssistWording.menuRollOverFolderValue,
            "menuRollOverTurnedOff": AssistWording.menuRollOverTurnedOff,
            "menuRollOverRecordSetAside": AssistWording.menuRollOverRecordSetAside,
            "menuRollOverDomainRemovedValue": AssistWording.menuRollOverDomainRemovedValue(address: "{address}"),
            "menuRollOverDomainKeptValue": AssistWording.menuRollOverDomainKeptValue(domain: "{domain}", service: "{service}"),
            "menuRollOverDomainChangedValue": AssistWording.menuRollOverDomainChangedValue(domain: "{domain}", service: "{service}"),
            "rollOverStoppedTitle": AssistWording.rollOverStoppedTitle(course: course, section: section),
            "rollOverStoppedAtTheOldWebsite": AssistWording.rollOverStoppedAtTheOldWebsite,
            "rollOverStoppedAtPublishedPages": AssistWording.rollOverStoppedAtPublishedPages,
            "rollOverStoppedAtTheAnswers": AssistWording.rollOverStoppedAtTheAnswers,
            "rollOverStoppedAtAPage": AssistWording.rollOverStoppedAtAPage("{page}"),
            "rollOverStoppedAtClassesKept": AssistWording.rollOverStoppedAtClassesKept(),
            "rollOverStoppedAtClassesKeptForAMeeting": AssistWording.rollOverStoppedAtClassesKept(noun: .meeting),
            "rollOverPageLocked": AssistWording.rollOverPageLocked("{page}"),
            "rollOverPageReadOnly": AssistWording.rollOverPageReadOnly("{page}"),
            "rollOverPageReadOnlyOnWindows": AssistWording.rollOverPageReadOnlyOnWindows("{page}"),
            "rollOverMayBeUsingIt": AssistWording.rollOverMayBeUsingIt,
            "rollOverMayBeUsingThem": AssistWording.rollOverMayBeUsingThem,
            "rollOverWaitAndTryAgain": AssistWording.rollOverWaitAndTryAgain,
            "rollOverTryAgainButton": AssistWording.rollOverTryAgainButton,
            "rollOverDoneButton": AssistWording.rollOverDoneButton,
            "menuRollOverDatesAreOld": AssistWording.menuRollOverDatesAreOld(),
            "menuRollOverDatesAreOldForAMeeting": AssistWording.menuRollOverDatesAreOld(noun: .meeting),
            "menuRollOverKeepWebsite": AssistWording.menuRollOverKeepWebsite,
            "menuRollOverNewWebsite": AssistWording.menuRollOverNewWebsite,
            "menuRollOverNewWebsiteLine": AssistWording.menuRollOverNewWebsiteLine,
            "menuRollOverKeepWebsiteLine": AssistWording.menuRollOverKeepWebsiteLine(),
            "menuRollOverKeepWebsiteLineForAMeeting": AssistWording.menuRollOverKeepWebsiteLine(noun: .meeting),
            "rollOverDomainTitle": AssistWording.rollOverDomainTitle(domain: "{domain}"),
            "rollOverDomainExplanation": AssistWording.rollOverDomainExplanation(service: "{service}"),
            "rollOverDomainRemove": AssistWording.rollOverDomainRemove,
            "rollOverDomainRemoveLine": AssistWording.rollOverDomainRemoveLine(address: "{address}"),
            "rollOverDomainKeep": AssistWording.rollOverDomainKeep,
            "rollOverDomainKeepLine": AssistWording.rollOverDomainKeepLine(service: "{service}"),
            "rollOverDomainChange": AssistWording.rollOverDomainChange,
            "rollOverDomainChangeLine": AssistWording.rollOverDomainChangeLine(service: "{service}"),
            "rollOverDomainLabel": AssistWording.rollOverDomainLabel,
            "rollOverDomainLabelOnAService": AssistWording.rollOverDomainLabel(onAService: "{service}"),
            "rollOverDomainNotPossible": AssistWording.rollOverDomainNotPossible,
            "rollOverDomainBack": AssistWording.rollOverDomainBack,
            "rollOverDomainNeedsTheMenu": AssistWording.rollOverDomainNeedsTheMenu(),
            "rollOverDomainNeedsTheMenuForAMeeting": AssistWording.rollOverDomainNeedsTheMenu(noun: .meeting),
            "menuRollOverNotDeployedYet": AssistWording.menuRollOverNotDeployedYet,
            "menuRollOverDeploysToAFolder": AssistWording.menuRollOverDeploysToAFolder,
            "menuRollOverWordLabel": AssistWording.menuRollOverWordLabel,
            "menuRollOverWordExample": AssistWording.menuRollOverWordExample,
            "menuRollOverStudentsWillOpen": AssistWording.menuRollOverStudentsWillOpen(address: "{address}"),
            "menuRollOverWordUsed": AssistWording.menuRollOverWordUsed,
            "menuRollOverButton": AssistWording.menuRollOverButton,
            "rolloverCouldNotStartANewWebsiteFromTheMenu": AssistWording.rolloverCouldNotStartANewWebsiteFromTheMenu,
            "rolloverCouldNotTellFromTheMenu": AssistWording.rolloverCouldNotTellFromTheMenu,
            "rolloverCouldNotUpdateThePublishedPagesRecord": AssistWording.rolloverCouldNotUpdateThePublishedPagesRecord,
            "rolloverDeploysToAFolderFromTheMenu": AssistWording.rolloverDeploysToAFolderFromTheMenu,
            "rolloverStartedANewWebsiteFromTheMenu": AssistWording.rolloverStartedANewWebsiteFromTheMenu(),
            "rolloverANewWebsiteIsMadeAtTheNextDeploy": AssistWording.rolloverANewWebsiteIsMadeAtTheNextDeploy,
            "rolloverStartedANewWebsiteFromTheMenuDeployingToAFolder": AssistWording.rolloverStartedANewWebsiteFromTheMenu(
                deploysToAFolder: true
            ),
            "curriculumConnectionsGoOnActivities": AssistWording.curriculumConnectionsGoOnActivities,
            "publishingAndDeployingTitle": AssistWording.publishingAndDeployingTitle,
            "sectionIsChangingFromTheMenu": AssistWording.sectionIsChangingFromTheMenu(course: course, section: section, noun: .class),
            "sectionIsChangingFromTheMeetingsMenu": AssistWording.sectionIsChangingFromTheMenu(
                course: course, section: section, noun: .meeting
            ),
            // Classes dated after the next class (#475): the question asked
            // at Deploy (and, since #694, never at Section ▸ Publish
            // Pages…), and what an assistant is told when it cannot be asked.
            "laterClassesTitle": AssistWording.laterClassesTitle(),
            "laterClassesTitleForAMeeting": AssistWording.laterClassesTitle(noun: .meeting),
            "laterClassesAtDeploy": AssistWording.laterClassesAtDeploy(nextDay: "Friday, 2026-10-09"),
            "laterClassesAtDeployForAMeeting": AssistWording.laterClassesAtDeploy(
                nextDay: "Friday, 2026-10-09", noun: .meeting
            ),
            "laterClassesKeptNote": AssistWording.laterClassesKeptNote(),
            "laterClassesKeptNoteForAMeeting": AssistWording.laterClassesKeptNote(noun: .meeting),
            "laterClassesDay": AssistWording.laterClassesDay(weekday: "Wednesday", date: "2026-10-14"),
            "deployTickedButton": AssistWording.deployTickedButton,
            "deployHasClassesDatedLater": AssistWording.deployHasClassesDatedLater(
                course: course, section: section, pages: AssistPublishPlan.listingAFew(["Unit 2, Day 5"]), count: 1
            ),
            "deployHasClassesDatedLaterNamingSeveral": AssistWording.deployHasClassesDatedLater(
                course: course, section: section,
                pages: AssistPublishPlan.listingAFew(["Unit 2, Day 5", "Unit 2, Day 6"]), count: 2
            ),
            "deployHasClassesDatedLaterAndNoWindow": AssistWording.deployHasClassesDatedLaterAndNoWindow(
                course: course, section: section, pages: AssistPublishPlan.listingAFew(["Unit 2, Day 5"]), count: 1
            ),
            "deployHasClassesDatedLaterForAMeeting": AssistWording.deployHasClassesDatedLater(
                course: course, section: section, pages: AssistPublishPlan.listingAFew(["Week 5"]), count: 1,
                noun: .meeting
            ),
            "deployHasClassesDatedLaterNamingSeveralForAMeeting": AssistWording.deployHasClassesDatedLater(
                course: course, section: section,
                pages: AssistPublishPlan.listingAFew(["Week 5", "Week 6"]), count: 2, noun: .meeting
            ),
            "deployHasClassesDatedLaterAndNoWindowForAMeeting": AssistWording.deployHasClassesDatedLaterAndNoWindow(
                course: course, section: section, pages: AssistPublishPlan.listingAFew(["Week 5"]), count: 1,
                noun: .meeting
            ),
            "deployWaitsForAnOpenQuestion": AssistWording.deployWaitsForAnOpenQuestion(
                course: course, section: section
            ),
        ]
        return [
            "note": "Generated from mac-app AssistWording by `Plantoir --write-contracts`. "
                  + "Do not hand-edit; see contracts/README.md.",
            "placeholders": [
                "course": "a course code, e.g. ICS3U",
                "section": "a section number, e.g. 1",
                "otherCourse": "the course the model named instead of the window's own, "
                             + "e.g. MCV4U — or, in askedAboutACourseThatIsNotHere and noSuchCourse, a code "
                             + "naming no course in the working folder at all",
                "change": "what was done, as a past-tense clause naming it: "
                        + "\"hid Unit 4, Day 23\". Never a bare count — the "
                        + "teacher asked about a class, not about a number of files.",
                "source": "where a list of class dates came from, in the teacher's own words, "
                        + "e.g. timetable.xlsx, block H",
                "leftAlone": "how many pages an undo could not put back, here 2",
                "title": "the Edit menu item's own title for the step, as the menu drew it: "
                       + "Undo Add Section, Redo Add Section",
                "step": "the step's own name, the Edit menu item's title without its Undo or Redo: "
                      + "Rename Course",
                "moment": "when a deploy already scheduled for the section was set for — or, in "
                        + "scheduleDeployCard, when the one being asked for would run — "
                        + "written the way the scheduled card writes its own moment "
                        + "(day, date and time in this Mac's own style), e.g. "
                        + "Friday 25 September, 6:30 AM",
                "page": "a page's title, e.g. Unit 3, Day 2 — the page being copied, or one a "
                      + "re-date moves",
                "copy": "what the copy is called, e.g. Unit 3, Day 3",
                "example": "something a teacher can type next, built from the section's own pages: "
                         + "Publish (or Hide) and the lowest unit that has class pages, named the "
                         + "course's way (Publish Unit 3, Hide Module 2); in a numbered course its "
                         + "first class page (Publish Week 1). See pagesNamingNoPage in "
                         + "assist-cases.json",
                "pages": "two or more names that match no page, each in curly quotes, joined "
                       + "with commas and a final \"or\" — at most three named and the rest "
                       + "counted: “Unit 9, Day 9” or “Unit 9, Day 10”; “a”, “b”, “c” or 2 others",
                "moving": "how many later classes move, counted once each even when a page is "
                        + "both renamed and re-dated — here 2",
                "renaming": "how many of those are also renamed, here 1 in the "
                          + "…AndLinksFollow key and 0 in the …KeepingTheirNames one",
                "machine": "the teacher's computer as a bare noun, which each app puts in itself: "
                         + "Mac on the mac, PC on Windows (#698). Recorded in shared-rules.json "
                         + "-> specialNames.platformWording.machine, whose usedIn names every "
                         + "sentence that carries it",
                "assistant": "the outside assistant whose session holds the course, as the menus "
                           + "name it: Claude, Codex or GitHub Copilot; two doors joined with or "
                           + "in menu order; all three when the hold names none (#783). Filled from "
                           + "the assist lease's fifth line by shared-rules.json -> "
                           + "doorCourseHold.naming",
                "awakeThen": "what the computer has to be when a scheduled deploy runs, full stop "
                           + "included, which each app puts in itself, since a PC also needs the "
                           + "teacher signed in (ruling 257.2). Recorded in shared-rules.json "
                           + "-> specialNames.platformWording.awakeThen",
                "assistantSettings": "the path to the Assistant settings, which each app puts in "
                                   + "itself, since Settings is in another menu on a PC (ruling "
                                   + "283.3). Recorded in shared-rules.json -> "
                                   + "specialNames.platformWording.assistantSettings",
                "destination": "every place the deploy goes, by type, e.g. Netlify and Cloudflare Pages",
                "given": "what was given for a date or a time, as it was given, e.g. 06:30",
                "argument": "the name of the argument the date was given for, e.g. onOrAfter",
            ],
            "wording": table,
            "staysClass": AssistContract.wordingThatStaysClass,
        ]
    }

    /// Every key of `wording` whose words say class with no `…ForAMeeting`
    /// twin (nor a `…FromTheMeetingsMenu` one), and why that is right
    /// (#1027): a club's teacher never reads it in that form. Both apps'
    /// tests fail on a class key that is on neither list.
    static let wordingThatStaysClass: [String: String] = [
        "curriculumConnectionsGoOnActivities": "ruling 145, word for word: one sentence about where "
            + "connections go, in a course and in a club",
        "howITeachDraftingBrief": "read only by the model: it is appended to a tool result's detail",
        "madeRoomByRenamingAndMoving": "read only by the model: a club's teacher reads madeRoomForAMeeting",
        "madeRoomByRenamingAndMovingNamingOneLink": "read only by the model: a club's teacher reads "
            + "madeRoomForAMeeting",
        "instructionsSayMeeting": "read only by the model, in a club: the line that tells it to say meeting",
        "createdClassPages": "the outcome of add_classes, whose words are the model's",
        "createdClassPagesNamingOne": "the outcome of add_classes, whose words are the model's",
        "openEndedPublishRefused": "written to the model, naming publish_class_on and its onOrAfter and "
            + "before arguments; the model asks again in a narrower way",
        "menuAddClassGreyedRenameHoldsANewUnit": "about a new unit: a club numbers its pages without units",
        "menuAddClassInANewUnitInAModuleCourse": "a course whose unit word is module only",
        "menuAddClassNextInThisUnitInAModuleCourse": "a course whose unit word is module only",
        "nextClassNeedsItsOwnPhrasing": "the form for a course with units; a club is numbered, and the "
            + "numbered form takes the course's noun",
        "nextClassNeedsItsOwnPhrasingInAModuleCourse": "a course whose unit word is module only",
        "planClassesWouldBePublished": "about a whole unit: a club numbers its pages without units",
        "planClassesWouldBeHidden": "about a whole unit: a club numbers its pages without units",
        "noClassPagesInTheUnit": "about a whole unit: a club numbers its pages without units",
        "reDatingBecomesTheDatesOnFile": "only an outside assistant brings a timetable, and "
            + "it is always given the class form",
        "reDatingReplacesTheDatesOnFile": "only an outside assistant brings a timetable, and "
            + "it is always given the class form",
        "reDatingUndoLeavesTheDatesOnFile": "only an outside assistant brings a timetable, and "
            + "it is always given the class form",
        "reDatingUndoTwiceLeavesTheDatesOnFile": "only an outside assistant brings a timetable, and "
            + "it is always given the class form",
        "workedOutPublishingAClassOnADay": "a plan's summary, which no teacher is shown",
        "workedOutTheNextClassPage": "a plan's summary, which no teacher is shown",
    ]

    /// The generated half of the cases file, by top-level key.
    static func generatedCases() -> [String: Any] {
        return [
            "cardPhrasings": cardPhrasings(),
            "tools": tools(),
            "toolSchemas": toolSchemas(),
        ]
    }

    /// The tool definitions EXACTLY as a model is sent them.
    ///
    /// **Why the descriptions are contract rather than commentary.** They are
    /// measured artifacts. The "TEACHERS SAY:" phrasings in them came out of
    /// the routing suite, and changing one is a routing change: adding a
    /// single clarifying sentence to `publish_pages`' description to fix one
    /// typo probe took the score from 110/110 to 90/110 and broke three
    /// probes that had been perfect. A small model reads a sentence naming
    /// another tool as a recommendation, not a boundary.
    ///
    /// So the surface a measurement runs against must be the surface that
    /// ships. This emits both lists in the OpenAI shape the client sends, so
    /// the routing suite can be pointed at the contract instead of at a
    /// hand-written copy, and so Windows can compare its own schemas to these
    /// rather than to a description of them.
    private static func toolSchemas() -> [String: Any] {
        return [
            "note": "The tool definitions exactly as each client sends them. The DESCRIPTIONS are "
                  + "measured, not decorative — see the note on steering with code rather than with "
                  + "tool descriptions. `local` is what the on-device model is shown; `mcp` is what "
                  + "Claude Code sees. Point a routing measurement at these rather than at a copy.",
            "local": schemas(for: AssistToolRunner.localTools),
            "mcp": schemas(for: AssistToolRunner.mcpTools),
            "departures": departures(),
        ]
    }

    /// Where this surface departs from the Windows server's, and why.
    ///
    /// Until 2026-09-08 the only record of these was a doc comment on
    /// `AssistToolSurface`, so Windows' own contract test kept a hand-written
    /// array restating them — `AssertOnlyTheDeparturesWeHaveAgreed`, whose
    /// comment says in as many words that it is waiting for this key. Issue #83.
    ///
    /// Only what this side can PROVE is emitted: the shape on its own surface,
    /// never a claim about what Windows does. Derived from the DECLARATION
    /// (`Kind.separatedList`), never by matching English in the descriptions.
    ///
    /// The reasoning, and the shape that was rejected, is in
    /// `documentation/10-local-ai-assistant.md` → "Where the two surfaces'
    /// SCHEMAS differ". Not repeated here.
    private static func departures() -> [String: Any] {
        var separators: [String: String] = [:]
        var surfaces: [String: [String]] = [:]
        collectListShaped(from: AssistToolRunner.localTools, surface: "local",
                          separators: &separators, surfaces: &surfaces)
        collectListShaped(from: AssistToolRunner.mcpTools, surface: "mcp",
                          separators: &separators, surfaces: &surfaces)

        var names: [String] = []
        for (name, _) in separators {
            names.append(name)
        }
        names.sort()

        var listShaped: [[String: Any]] = []
        for name in names {
            listShaped.append([
                "parameter": name,
                "separator": separators[name] ?? "",
                "surfaces": surfaces[name] ?? [],
            ])
        }

        return [
            "note": "How this surface's schemas differ from the Windows server's. Emitted so that "
                  + "side can READ them instead of keeping a hand-written copy — the copy is what "
                  + "made the two surfaces drift in the first place.",
            "listShapedStringParameters": listShaped,
            "howToReadThis": "Each entry says a parameter is a string carrying a list, on which "
                  + "surfaces, and the separator this surface ADVERTISES to the model. It does NOT "
                  + "say what the other platform does — the mac cannot check that. A suite seeing "
                  + "both should intersect this list with its own schemas, and there are FOUR "
                  + "outcomes, not three: an ARRAY there is a real type departure; a string there "
                  + "with a DIFFERENT separator is a separator difference, worth asserting "
                  + "deliberately; a string there with the SAME separator is an agreement and "
                  + "nothing should be asserted about it; anything else is a real disagreement. "
                  + "Leaving the third case out turns a suite red for an agreement, which is how "
                  + "this note first read.",
            "advertisedNotAccepted": "The separator is what the SCHEMA tells the model, not the only "
                  + "character the runner accepts. AssistToolRunner is deliberately forgiving and "
                  + "splits on several — pages on semicolon or newline, codes and dates on comma, "
                  + "semicolon, newline and more. So a difference recorded here is a difference in "
                  + "what each side TELLS the model, which is worth knowing; it is not necessarily "
                  + "an incompatibility, and a suite should not assert one from it.",
            "absentHere": [
                [
                    "parameter": "preview",
                    "why": "On Windows a batch of edits can be made with the preview suppressed and "
                         + "rebuilt once at the end. Here every change rebuilds, which is what the "
                         + "assistant's own system prompt promises a teacher, so there is nothing "
                         + "for the flag to mean.",
                    "rejected": "Adding it for symmetry. There is no boolean anywhere on this "
                              + "surface at all; the last was includeLinked, which asked the MODEL "
                              + "how far a publish or an unpublish should reach — the exact "
                              + "reasoning this design exists to keep out of a router. The rules "
                              + "live in AssistPublishPlanner instead, where they are written down "
                              + "once and tested.",
                ],
            ],
            "notEnumeratedHere": "Arguments the Windows server takes that this surface does not "
                  + "DECLARE. Mostly extra parameters on tools BOTH platforms serve — "
                  + "read_remembered_timetable is the clearest, with the same name and different "
                  + "parameters on the two servers (GUI-IMPROVEMENTS.md row 447). Said precisely "
                  + "because the first version of this key said they were tools the mac does not "
                  + "serve at all, which is false: it serves both. The reason they stay in that "
                  + "platform's own list is that the mac does not declare those arguments, so it can "
                  + "neither test them nor notice when they change.",
        ]
    }

    /// Every list-shaped string parameter on one surface, by `tool.parameter`.
    private static func collectListShaped(
        from definitions: [AssistToolDefinition],
        surface: String,
        separators: inout [String: String],
        surfaces: inout [String: [String]]
    ) {
        for definition in definitions {
            for (parameterName, property) in definition.parameters {
                if let separator = property.kind.listSeparator {
                    let key: String = "\(definition.name).\(parameterName)"
                    separators[key] = separator
                    var seenOn: [String] = surfaces[key] ?? []
                    if !seenOn.contains(surface) {
                        seenOn.append(surface)
                    }
                    surfaces[key] = seenOn
                }
            }
        }
    }

    private static func schemas(for definitions: [AssistToolDefinition]) -> [[String: Any]] {
        var written: [[String: Any]] = []
        for definition in definitions {
            written.append([
                "type": "function",
                "function": [
                    "name": definition.name,
                    "description": definition.description,
                    "parameters": definition.parametersJSON,
                ],
            ])
        }
        return written
    }

    private static func cardPhrasings() -> [String: Any] {
        var matches: [[String: Any]] = []
        for shape in AssistCardCommand.everyFixedShape {
            matches.append([
                "phrasing": shape.phrasing,
                "tool": shape.command.toolName,
                "arguments": shape.command.arguments,
            ])
        }
        var parsed: [[String: Any]] = []
        for shape in AssistCardCommand.everyParsedShape {
            var family: [String: Any] = [
                "shape": shape.shape,
                "tool": shape.tool,
                "fills": shape.fills,
                "example": shape.example,
                "notThis": shape.notThis,
                "becauseNotThis": shape.becauseNotThis,
            ]
            // Only the family that reads the window's course carries it, so
            // every other family is byte-for-byte what it was (#267).
            if let word = shape.numberedPageWord {
                family["inANumberedCourseWhosePagesAre"] = word
            }
            parsed.append(family)
        }
        return [
            "note": "Matched in CODE and never sent to the model. Trimmed, case-folded, trailing . and ! "
                  + "removed, then compared for EQUALITY. Measured: the model misrouted five of the "
                  + "eleven suggested phrasings in every trial while filling arguments perfectly, so the "
                  + "shapes with no ambiguity in them do not reach it.",
            "matches": matches,
            "parsedNote": "Families the matcher PARSES rather than compares, because the number or "
                        + "title in them is unbounded. They are matched in code for the same reason "
                        + "the literals are — the whole sentence IS the request, and reading an "
                        + "integer or a title off a fixed shape is not a judgement anybody needs a "
                        + "language model for. `notThis` is the near-miss each family must REFUSE, "
                        + "and it is the half that stops a family swallowing requests that belong "
                        + "to the model. A family carrying `inANumberedCourseWhosePagesAre` matches "
                        + "only in a window whose course names its pages with one number and that "
                        + "word (#267): a runner passes the word to its matcher for the example AND "
                        + "the near miss, and the family matches nothing in any other course.",
            "parsed": parsed,
        ]
    }

    private static func tools() -> [String: Any] {
        var all: [String] = []
        for tool in AssistToolRunner.tools {
            all.append(tool.name)
        }
        var local: [String] = []
        for tool in AssistToolRunner.localTools {
            local.append(tool.name)
        }
        var mcpOnly: [String] = []
        for tool in AssistToolRunner.mcpOnlyTools {
            mcpOnly.append(tool.name)
        }

        // Asked of each definition rather than listed, so a tool that starts
        // or stops needing a button changes this file by being built.
        var needsApproval: [String] = []
        var twins: [String: String] = [:]
        var everyName: Set<String> = []
        for tool in AssistToolRunner.mcpTools {
            everyName.insert(tool.name)
        }
        for tool in AssistToolRunner.mcpTools {
            if tool.needsApproval {
                needsApproval.append(tool.name)
            }
            // A twin's NAME is not a twin's existence, so this asks the
            // surface too, as plan mode does. It is how this list once left
            // `add_curriculum_mentions` out without a word: its name derived
            // to `plan_add_curriculum_mentions`, which does not exist, until
            // #327 listed the pair in `AssistToolDefinition.irregularPlanTwins`.
            if let twin = tool.planTwinName, everyName.contains(twin) {
                twins[tool.name] = twin
            }
        }

        return [
            "note": "Three lists, deliberately. `all` is what the runner can execute; `local` is what the "
                  + "small model is SHOWN (the plan twins and remember_timetable are taken off, because "
                  + "the model never has to name a plan and dates it supplies are dates it may have "
                  + "invented); `mcpOnly` is the twenty-three offered to Claude Code on top of everything — six "
                  + "asking for judgement about meaning (the three curriculum tools and the three "
                  + "for the How I Teach page), two that get a whole section ready for the start of "
                  + "the year (a change a person should read in full, with a button of its own in the "
                  + "app), the rest either never needed by a model scoped to one section or already "
                  + "reachable by it through a fixed phrasing.",
            "all": all,
            "local": local,
            "mcpOnly": mcpOnly,
            "needsApproval": needsApproval.sorted(),
            "planTwins": twins,
            "planTwinsNote": "A write with a twin is shown as a plan first. Six writes have none, "
                           + "deliberately: rebuild_preview changes no page, undo_last_change IS the "
                           + "remedy, deploy_section waits on its own button whatever plan mode says, "
                           + "a cancelled scheduled deploy is remedied by scheduling it again, "
                           + "back_up_course writes a copy outside the course and changes no page, and "
                           + "typeset_pdf makes a PDF outside every course.",
        ]
    }

    /// Write both files into `directory`, keeping the hand-written keys of the
    /// cases file exactly as they were.
    ///
    /// Returns what to say to whoever ran it — the paths, or what stopped it.
    static func write(into directory: URL) -> String {
        let wordingURL: URL = directory.appendingPathComponent(wordingFileName)
        let casesURL: URL = directory.appendingPathComponent(casesFileName)

        // The cases file is READ first, because most of it is not ours to
        // write. A regeneration that dropped the scenarios would look like a
        // successful run and lose the reasoning in the same stroke.
        var cases: [String: Any] = [:]
        let committedCases: Data? = try? Data(contentsOf: casesURL)
        if let data = committedCases,
           let existing = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
            // The generated keys are taken out before the generator's go in,
            // and a name there the app does not generate stops the run (#866).
            do {
                cases = try ContractText.withoutGeneratedKeys(existing, generating: generatedCaseKeys)
            } catch {
                return "Could not write the contract: \(error.localizedDescription)"
            }
        }
        for (key, value) in generatedCases() {
            cases[key] = value
        }
        cases["generated"] = [
            "note": "These top-level keys are written by `Plantoir --write-contracts` from the app's own "
                  + "types and will be overwritten: " + generatedCaseKeys.joined(separator: ", ")
                  + ". Every other top-level key — nearMisses, scenarios, promptHistory, "
                  + "deployAtATime, windowBinding, hideIsUnpublish, echoedRequest, linksQuestion, "
                  + "pagesNamingNoPage, toolDescriptions, outsideAssistantTools, scheduleAndCancel, nextClassUnits, undoFiles, "
                  + "openInObsidian, redoThat — "
                  + "is hand-written "
                  + "intent and is PRESERVED by a regeneration, so "
                  + "a case may be proposed from either platform. Listing them rather than naming "
                  + "two: the list was already two short when this was noticed, and a key nobody "
                  + "mentions is a key somebody deletes believing it was generated.",
            "keys": generatedCaseKeys,
        ]
        if cases["note"] == nil {
            cases["note"] = "Generated from the macOS app by `Plantoir --write-contracts`. "
                          + "Do not hand-edit; see contracts/README.md."
        }

        // A file with an authored half is written over its committed text:
        // authors edit those keys as text, and their order is not sorted
        // order (#866, `ContractText`).
        var answer: String = "Wrote \(wordingURL.path)\nWrote \(casesURL.path)\n"
        do {
            try encode(wording()).write(to: wordingURL)
            let written: ContractText.Written = try ContractText.write(
                cases, over: committedCases, fileName: casesFileName,
                generatedKeys: Set(generatedCaseKeys + ["generated"])
            )
            try written.data.write(to: casesURL)
            for remark in written.remarks {
                answer += remark + "\n"
            }
        } catch {
            return "Could not write the contract: \(error.localizedDescription)"
        }
        return answer + AppRulesContract.write(into: directory)
    }

    /// Sorted keys and a trailing newline, so a regeneration that changed
    /// nothing produces no diff at all.
    static func encode(_ value: [String: Any]) throws -> Data {
        return try ContractText.sortedEncoding(value)
    }

    /// The folder asked for on the command line, if this run is a generation.
    static func requestedDirectory(from arguments: [String]) -> URL? {
        guard let index = arguments.firstIndex(of: flag) else {
            return nil
        }
        let next: Int = index + 1
        if next < arguments.count {
            return URL(fileURLWithPath: arguments[next])
        }
        return URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
            .appendingPathComponent("contracts")
    }
}
