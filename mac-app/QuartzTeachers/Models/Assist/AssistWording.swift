import Foundation

/// Every sentence the assistant says to a teacher about deploying, previewing,
/// agreeing to things and changing the class pages themselves — written once,
/// here.
///
/// **Why a table rather than the sentences where they are used.** They were
/// where they were used, and the same sentence existed four times: in the
/// Swift that says it, in the Swift test that pins it, in `GUI-IMPROVEMENTS.md`
/// where it was specified (the log closed on 2026-10-08), and in documentation/10-local-ai-assistant.md where Windows is told to
/// copy it. Three of those four were already drifting — "the output is in that
/// section's console" against "…that section's window", the same failure told
/// two ways depending on which of two functions ran it. A sentence a teacher
/// reads is a specification, and a specification kept in four places is three
/// places to be wrong.
///
/// **Why the parameters are Strings.** `section` is an `Int` everywhere else,
/// and it is a `String` here so the CONTRACT GENERATOR can call these same
/// functions with `{course}` and `{section}` and get the template out. That is
/// the whole trick: the file Windows tests against is produced by running this
/// table, so it cannot describe wording the mac does not actually say.
/// See `AssistContract` and `contracts/README.md`.
///
/// **What belongs here.** Sentences BOTH platforms say — the approval card,
/// the cancels, what a deploy or a preview reports, and since 2026-09-19 what
/// duplicating a class says and refuses. Not the model's own words, not
/// anything composed from a list (a plan naming eleven pages is written where
/// the pages are known), and nothing platform-specific.
///
/// The class-change sentences came in from the other direction, and it is
/// worth saying which: Windows gathered them in a `ClassChangeWording` of its
/// own precisely BECAUSE the mac worded them inline and a generated file
/// cannot gain keys from that side. Both apps said nearly the same eight
/// sentences with nothing holding them together, which is the drift this table
/// exists to stop.
nonisolated enum AssistWording {

    // MARK: - Agreeing to something

    /// The deploy approval card, said before "Shall I deploy?".
    ///
    /// Twice cut. It began as a label with the warnings stapled on — "the one
    /// thing that changes what students see, and Plantoir cannot take it back
    /// for you. Looking the preview over first is the safer order" — which
    /// announces a limitation of the app to somebody who has already decided,
    /// and second-guesses the order they work in. The middle draft named the
    /// act, "OK, I'll deploy CIA4U Section 1 to Netlify.", and read oddly
    /// against the question that follows it: agreeing to do a thing and then
    /// asking permission for it. What is left is the consequence and one piece
    /// of advice a teacher can act on.
    ///
    /// **"This happens now." was added in front of those two, and it is the
    /// only thing this sentence says about TIME.** The two approval cards were
    /// asymmetric exactly where a misroute lands: `schedule_deploy`'s names the
    /// whole moment, and this one named no time at all — so a teacher who
    /// asked for 6:30 tomorrow and was routed to an immediate deploy read a
    /// card that was perfectly true and said nothing to contradict them
    /// (measured: ten trials out of ten on the smaller assistant, issue #168).
    /// It says WHEN rather than WHAT, so it does not reinstate the naming of
    /// the act that was cut above, and it is first because the word that
    /// contradicts the teacher has to be the one they read first.
    ///
    /// The property is pinned rather than the sentence:
    /// `contracts/shared-rules.json` → `assistantConfirmation.`
    /// `theImmediateDeployCardSaysItIsImmediate`, which asks only that the
    /// sentence carry the word. This will be reworded again; the rule is meant
    /// to outlive the wording.
    static let deployApproval: String =
        "This happens now. Students will see what is deployed. "
      + "Be certain to review changes you have made."

    /// The question under the deploy card. The act is named HERE, which is why
    /// the sentence above does not name it.
    static let deployQuestion: String = "Shall I deploy?"

    /// The question under a SCHEDULED deploy's card (issue #184).
    ///
    /// Its own sentence because `deployQuestion` reads as "now", and the card
    /// above it has just named a moment that is not now — so the question
    /// contradicted the card it sat under. It mattered more once "deploy at
    /// <time>" was matched in code (#168) and scheduling stopped being the rare
    /// path. It must never carry the word "now", and it must differ from
    /// `deployQuestion`; a test pins both rather than the words.
    ///
    /// A FIRST DRAFT for Russell's wording pass. It names "the deploy" rather
    /// than saying "it", because the card above ends on a sentence about this
    /// Mac, and "it" would read as the Mac.
    static let scheduleQuestion: String = "Shall I schedule the deploy?"

    /// Said under a scheduled deploy's card, and in the schedule sheet, when
    /// setting it will REPLACE a deploy already set for that section
    /// (issue #195). `moment` is when the old one was set for, written the
    /// way the card writes its own moment.
    ///
    /// The card is the only moment before anything is written, so it is the
    /// only place a teacher can still act on it: scheduling a section again
    /// removes the one already set, on purpose, and until this sentence the
    /// teacher was told nothing about it. The fact and nothing else, in the
    /// house style of `deployWasCancelled`. A FIRST DRAFT for Russell's
    /// wording pass. It names only a deploy set from THIS working folder —
    /// since #237 a section's scheduled deploy is one per working folder, and
    /// another folder's is a different alarm that scheduling here leaves
    /// standing. (Until #237 it could name another folder's, one per Mac.)
    static func scheduleReplaces(moment: String) -> String {
        return "This replaces the deploy already set for \(moment)."
    }

    /// The answer to "deploy at 6:30" — a time that is morning or evening,
    /// and nobody can tell which (issue #194). Asked in code; nothing is
    /// scheduled and nothing is sent to the model.
    ///
    /// **Both halves or neither**, as with the rollover question: the two
    /// sentences it names are built by `AssistCardCommand.morningOrEvening`
    /// and are sentences the matcher already accepts, so a teacher who types
    /// either one gets the scheduled deploy's card on the very next turn. It
    /// says "Nothing is set yet" because the sentence the teacher typed looked
    /// like an instruction, and a teacher who glances away should not believe
    /// a deploy was scheduled. A FIRST DRAFT for Russell's wording pass.
    static func morningOrEvening(clock: String, sayMorning: String, sayEvening: String) -> String {
        return "Is that \(clock) in the morning or in the evening? Nothing is set yet. "
            + "Say “\(sayMorning)” or “\(sayEvening)”."
    }

    /// The answer to "schedule a deploy" with no time the app can set, and
    /// to a deploy-now answer from the model for a sentence that named a
    /// later time (#449, from Windows' #424). Asked in code; nothing is
    /// scheduled, nothing runs, and the question is never sent to the model.
    ///
    /// **Windows' sentence byte for byte**, curly quotes and apostrophe
    /// included: it was written there first and Windows' wording comparison
    /// reads this generated key. The example it names, "deploy tomorrow at
    /// 6:30 am", is one the deploy-at-a-time family accepts, so typing it
    /// puts the scheduled deploy's card up on the very next turn —
    /// `ScheduleAndCancelFramesTests` pins that.
    static let scheduleADeployNeedsATime: String =
        "What time should this section deploy? Say it with the time, for example “deploy tomorrow at "
        + "6:30 am”, and I’ll set it up for you to agree to."

    /// Settler S3's answer (#440): the model chose a plain add_next_class for
    /// a sentence asking for a new unit, a unit or day other than the next
    /// one, or several pages. Nothing is added, and the teacher is given the
    /// sentences that DO it.
    ///
    /// **Every sentence it quotes is one the window accepts, in that very
    /// course** (ruling 1 of the #440 review, pinned by `NextClassUnitsTests`
    /// for a Unit, a Module and a numbered course): "Start a new unit" and
    /// "Add five more days to Unit 2" are answered in code, term-blind, and
    /// plan the course's own word ("Module 2, Day 7"). The days sentence
    /// names `latestUnit` — the unit the plain next page goes in — rather
    /// than a fixed example: typed back, "Add five more days to Unit 4" in a
    /// course whose latest unit is 2 would start Unit 4 at Day 1 and skip
    /// Unit 3 (review N-impl F4). A numbered course has
    /// no units, so it is told the one thing it can do — "Add the next
    /// meeting page" — once per page. Quoting the course's own word ("Start a
    /// new module") was REJECTED: the frames read only "unit", so that
    /// sentence would go to the model and be stopped here again, round and
    /// round (review finding F2).
    static func nextClassNeedsItsOwnPhrasing(
        unitWord: String,
        isNumbered: Bool,
        noun: ClassNoun,
        latestUnit: Int
    ) -> String {
        if isNumbered {
            return "Nothing was added. This course numbers its pages one after another and has no units, "
                + "so I add one \(noun.singular) at a time: say “Add the next \(noun.singular) page” once for "
                + "each one you want."
        }
        let word: String = unitWord.lowercased()
        let opening: String = "Nothing was added. I add one \(noun.singular) at a time, after the last one in "
            + "your latest \(word)."
        if word == "unit" {
            return opening + " To start a new unit, say “Start a new unit”. To add several days to Unit "
                + "\(latestUnit), say “Add five more days to Unit \(latestUnit)”."
        }
        return opening + " To start a new \(word), say “Start a new unit”. To add several days to "
            + "\(unitWord) \(latestUnit), say “Add five more days to Unit \(latestUnit)”, since I read the "
            + "word unit as \(unitWord) here."
    }

    /// The answer to a deploy time written a way the app can read but does
    /// not set — "deploy at 6.30 pm", "deploy at 6:30 tonight" (issue #277).
    /// Answered in code; nothing is scheduled and nothing is sent to the
    /// model.
    ///
    /// ONE sentence to type, never two: the time is already placed (the am
    /// or pm, or the part of the day, says which), so there is nothing to
    /// choose between, only a spelling to use. `say` is built by
    /// `AssistCardCommand.timeToSayAs` and is a sentence the matcher accepts,
    /// so typing it puts the scheduled deploy's card up on the very next
    /// turn. It names the time as the teacher wrote it — unless all that
    /// stood in the way was a comma (without it, their own sentence sets the
    /// same moment), when naming their time back would look like calling it
    /// the problem: then it says to leave the comma out instead (the
    /// director's rulings, 2026-09-25; a "without “please”" form was ruled
    /// too and measured unreachable, see `onlyDifference`). "Nothing is
    /// set yet" for the reason `morningOrEvening` gives it. A FIRST DRAFT for
    /// Russell's wording pass.
    static func sayTheTimeAs(
        written: String,
        say: String,
        onlyDifference: AssistTimeRespelling.OnlyDifference
    ) -> String {
        switch onlyDifference {
        case .spelling:
            return "To set a deploy for “\(written)”, say it as “\(say)”. Nothing is set yet."
        case .theComma:
            return "To set that deploy, say it as “\(say)”, without the comma. Nothing is set yet."
        }
    }

    /// The question under a plan card.
    static let planQuestion: String = "Shall I go ahead?"

    /// What the teacher's own bubble says when they press the deploy card's Go.
    static let deployAccepted: String = "Deploy"

    /// The same, for a plan.
    static let planAccepted: String = "Go"

    /// The same, for either card's Cancel.
    static let cancelled: String = "Cancel"

    /// A cancelled DEPLOY. The fact, and nothing else: a teacher who has just
    /// pressed Cancel knows nothing was changed, and being reassured of it
    /// reads as the assistant explaining itself.
    static let deployWasCancelled: String = "Deploy cancelled."

    /// A cancelled PLAN — and here the reassurance IS the answer, because the
    /// plan described changes to pages and whether they happened is the part
    /// genuinely in doubt.
    static let planWasCancelled: String = "Left as it was — nothing was changed."

    // MARK: - Deploying

    static func deployed(course: String, section: String) -> String {
        return "\(course) Section \(section) is deployed. Students can reach it now."
    }

    static func couldNotBuildBeforeDeploying(course: String, section: String) -> String {
        return "\(course) Section \(section) could not be built, so nothing was sent to students. "
             + AssistWording.whereTheOutputIs
    }

    static func deployDidNotFinish(course: String, section: String) -> String {
        return "The deploy of \(course) Section \(section) did not finish. " + AssistWording.whereTheOutputIs
    }

    /// A deploy from the in-app assistant or an outside assistant's
    /// `deploy_section` was refused by the launchers because the section was
    /// still being deployed by a deploy that was set for later — its run
    /// still working, including one ended by setting the section again
    /// (GitHub #439). Said instead of "did not finish", which would send the
    /// teacher looking for a fault. Names what is deploying, because after a
    /// re-set the app shows only the new time, and says it is RUNNING (#835:
    /// a schedule that has not fired is in nobody's way). `shared-rules.json`
    /// → `deployWhileItsSectionDeploys.sentences.assistant`.
    static func deployRefusedWhileALaterDeployWorks(course: String, section: String) -> String {
        return "\(course) Section \(section) is still being deployed by a scheduled deploy that is still running, "
             + "so it was not deployed again. Try again once that deploy has finished."
    }

    /// The same refusal when what was in the way is another deploy of the
    /// section — one typed in Terminal, say (GitHub #439).
    static func deployRefusedWhileItsSectionDeploys(course: String, section: String) -> String {
        return "\(course) Section \(section) is already being deployed, so it was not deployed again. "
             + "Try again once that deploy has finished."
    }

    /// The same refusal when what was in the way is another BUILD of the
    /// section, not a deploy: the assistant's rebuild of the preview, or a
    /// build typed in Terminal (GitHub #729). "Not deployed again" would be
    /// false here, since nothing was deploying.
    static func deployRefusedWhileItsSectionIsBeingBuilt(course: String, section: String) -> String {
        return "\(course) Section \(section) is already being built, so it was not deployed. "
             + "Try again once that build has finished."
    }

    /// A deploy from a caller with no window (an assistant in another app,
    /// or the in-app assistant with no section window open) stopped at a
    /// question — a site name, a surname, a token — rather than waiting for
    /// an answer nobody on this path can give (GitHub #378). Nothing was sent
    /// to students. The window can answer it, and once it is answered it is
    /// remembered, so the next deploy from here goes through.
    static func deployNeedsAnAnswer(course: String, section: String) -> String {
        return "\(course) Section \(section) needs one answer before it can be deployed from here, so nothing "
             + "was sent to students. Deploy it once from its window in Plantoir, where the question can be "
             + "answered; after that it can be deployed from here."
    }

    /// The same, when a course deploys to more than one place and the
    /// question came from some of them. `destinations` is already joined
    /// ("Cloudflare Pages", "Netlify and your folder").
    static func deployNeedsAnAnswerAt(course: String, section: String, destinations: String) -> String {
        return "\(course) Section \(section) was not deployed to \(destinations): it needs one answer there "
             + "that can only be given from its window in Plantoir. Deploy it once from there; after that it "
             + "can be deployed from here."
    }

    /// Added after `deployNeedsAnAnswerAt` when the other destinations did
    /// go out, so the teacher is not left thinking nothing happened.
    static func deployWentOutTo(destinations: String) -> String {
        return "It did go out to \(destinations)."
    }

    /// Said only when a course has MORE THAN ONE deploy destination
    /// configured and every one of them succeeded — a course with exactly
    /// one destination (the overwhelming majority) always uses `deployed`
    /// above instead, unchanged, so nothing about a teacher's experience
    /// changes unless they opted into redundancy.
    static func deployedToMultipleDestinations(course: String, section: String, destinationCount: Int) -> String {
        return "\(course) Section \(section) is deployed to all \(destinationCount) destinations you "
             + "configured. Students can reach it now."
    }

    /// Said when a multi-destination deploy finished with SOME destinations
    /// succeeding and others not. `failedDestinations` is already joined
    /// into words ("Cloudflare Pages" or "Cloudflare Pages and your
    /// folder") by the caller, which is the one place that knows the list —
    /// this table only ever holds whole sentences, never list-joining logic.
    static func deployPartiallySucceeded(course: String, section: String, failedDestinations: String) -> String {
        return "\(course) Section \(section) deployed to some of its destinations, but not "
             + "\(failedDestinations). " + AssistWording.whereTheOutputIs
    }

    /// Said when a multi-destination deploy finished and NONE of its
    /// destinations succeeded.
    static func deployToMultipleDestinationsDidNotFinish(course: String, section: String) -> String {
        return "The deploy of \(course) Section \(section) did not finish, on any of its destinations. "
             + AssistWording.whereTheOutputIs
    }

    /// What hiding pages did (ruling 132): the state they are in now, the
    /// word the plan the teacher agreed to uses.
    static func pagesAreNowHidden(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "page is" : "pages are") now hidden."
    }

    /// The section check's answer when no page students can see links to one
    /// they cannot (ruling 132).
    static let everyLinkWorks: String =
        "None of the published pages link to hidden pages, so every link works for students."

    /// Said when the section's own window is already running something. The
    /// Deploy button is simply greyed out then; the assistant reaches this by
    /// pressing a button a teacher could not have pressed, and needs a
    /// sentence rather than nothing happening.
    static func sectionIsBusy(course: String, section: String) -> String {
        return "\(course) Section \(section) is busy in Plantoir. Wait for that to finish, then deploy."
    }

    /// Said when any of the course's sections is previewing or publishing and
    /// there is no window to press.
    ///
    /// A whole sentence on purpose. `CourseActivity.busyDescription` returns
    /// "Available once preview completed", which is written to sit under a
    /// greyed-out menu item and says nothing about what was asked for when it
    /// is read out on its own in a conversation.
    ///
    /// Since #433 this is said only by THIS copy of Plantoir about its own
    /// work (where an open preview does make the course busy); an outside
    /// assistant held back by ANOTHER program is told `courseIsBeingBuilt`.
    static func courseIsBusy(course: String) -> String {
        return "\(course) is busy in Plantoir — a preview or a deploy is running. "
             + "Wait for that to finish, then ask again."
    }

    /// Pages a change could not finish writing (#425, adopted from Windows'
    /// `PagesAChangeCouldNotFinish`; the mac's words are now the source).
    /// Said after making room for a class when a rename, a date, a page's
    /// links or a new class could not be written. "Before it goes on your
    /// website", not Windows' "before you publish": publishing marks a page,
    /// and what the teacher should check before is the deploy.
    static func pagesAChangeCouldNotFinish(_ listing: String, count: Int) -> String {
        if count == 1 {
            return "I couldn’t finish changing \(listing), so look it over in Obsidian before it goes on your website."
        }
        return "I couldn’t finish changing \(listing), so look them over in Obsidian before they go on your website."
    }

    /// Said when a publish or a hide (marking pages, not a deploy) stopped
    /// part way — a page Obsidian moved between the plan and the write, a
    /// locked file, a permission change (#412, from Windows' #165). Some
    /// pages may already be written, so "nothing was changed" would be
    /// untrue; the undo entry is abandoned on a throw, so when the
    /// conversation saved a copy, `restoreSectionPutsItBack` follows.
    /// `what` is "Unit 3" or "the pages you named"; `problem` is the system's
    /// own sentence about what went wrong.
    static func publishStoppedPartWay(what: String, problem: String) -> String {
        return "Only part of \(what) was changed before this stopped: \(problem)"
    }

    /// Follows `publishStoppedPartWay` in the in-app assistant when this
    /// conversation saved a copy of the course (#412). Names the banner's own
    /// button (`AssistSectionRestore.buttonTitle`). Not said to an outside
    /// assistant: the button is in Plantoir's assistant window, which a
    /// Claude, Codex or GitHub Copilot session does not have.
    static func restoreSectionPutsItBack(section: String) -> String {
        // The button's own title, spelled out so the contract can show
        // {section}; a test pins it to `AssistSectionRestore.buttonTitle`.
        return "A copy from before this conversation changed anything is saved — "
             + "Restore Section \(section) puts the section back."
    }

    /// The refusal of an open-ended publish — a start date with no end, which
    /// would mark every class from that day to the end of the course (#352,
    /// #412). Read by the model, which then asks again in a narrower way.
    static func openEndedPublishRefused(day: String) -> String {
        return "That asks to publish every class from \(day) to the end of the course, which is "
             + "almost certainly not what was meant. For ONE day's class, use publish_class_on with "
             + "that date. For a stretch of classes, give both onOrAfter and before. To publish "
             + "particular pages, name them."
    }

    /// Said to an outside assistant (Claude, Codex or GitHub Copilot) whose change, rebuild
    /// or deploy was held back because Plantoir is BUILDING the course's
    /// website — a preview that is still being built, or a deploy (#433).
    /// Nothing was written, and it says so: a preview that is only open does
    /// not hold anything back, so "a preview is running" would be untrue.
    static func courseIsBeingBuilt(course: String) -> String {
        return "Plantoir is building the \(course) website right now, for a preview or a deploy, "
             + "so nothing was changed. Ask again once it has finished."
    }

    /// Said to an outside assistant after its change was SAVED while a
    /// preview of the course is open in Plantoir, and when it asks for the
    /// preview to be rebuilt then (#433, Russell 2026-10-03). The open preview
    /// is left exactly as it is; the teacher sees the change by stopping and
    /// starting it. The controls are named as the section window labels them
    /// (`SectionDetailView`: "Stop Preview", then "Preview"). Never a refusal
    /// word: the change succeeded (a test pins that).
    static func changesAreSavedPreviewShowsTheOldPages(course: String, section: String) -> String {
        return "Your changes to \(course) Section \(section) are saved. The preview open in Plantoir "
             + "still shows the pages as they were — press Stop Preview, then Preview, to see them."
    }

    /// Said to an outside assistant after its change was SAVED, when Plantoir
    /// started building the course in the moment after the change was let
    /// through (#433). Saved, never "busy": the change succeeded.
    static func changesAreSavedWhileTheCourseIsBuilt(course: String, section: String) -> String {
        return "Your changes to \(course) Section \(section) are saved. Plantoir is building the "
             + "\(course) website right now; press Preview once that has finished to see them."
    }

    /// Added to an outside assistant's successful deploy when a preview of
    /// the course was open in Plantoir (#433, Russell 2026-10-03: the deploy
    /// goes ahead). Deploying a section ends that section's preview, as the
    /// window's own Deploy does; "if" because a lease that names no section
    /// holds the whole course (#835), and a preview of another section stays.
    static func deployClosedAnOpenPreview(course: String, section: String) -> String {
        return "If a preview of \(course) Section \(section) was open in Plantoir, deploying closed it — "
             + "press Preview there to open it again."
    }

    /// Said when a copy of the course is being saved in Plantoir (#351) — a
    /// backup, or the archive before a restore or a removal — and the
    /// assistant was asked to preview or deploy it. Not `courseIsBusy`, whose
    /// "a preview or a deploy is running" would be untrue.
    static func courseIsBeingCopied(course: String) -> String {
        return "A copy of \(course) is being saved in Plantoir. Wait for that to finish, then ask again."
    }

    /// Said when ANOTHER program on this computer is previewing, building or
    /// publishing the course — an assistant working from another app, another
    /// copy of Plantoir, or a scheduled deploy that is running (#156) — to a teacher who
    /// pressed Preview or Deploy, or asked the in-app assistant for either.
    ///
    /// Names the COURSE, not the section, for a lease that names no section
    /// (Windows', an older Plantoir's, course-wide work); the window names
    /// the section when the lease does (`sectionIsBeingBuiltElsewhere`,
    /// #835). Names no program: the same
    /// sentence has to be true whichever of the three is in the way, and an
    /// assistant reached from Claude Code and one reached from Codex are the
    /// same thing to a teacher. The third is "a scheduled deploy that is
    /// running" since #835 ("running", not "running now", because the
    /// sentence already says "right now"): "a deploy set for later" read as
    /// if a deploy that is only scheduled held the course, and it holds
    /// nothing until it runs. An assistant working from another app is told
    /// `courseIsBusy` instead — it is the one talking to the program that is
    /// busy, so "busy in Plantoir" is the true sentence there.
    static func courseIsBeingBuiltElsewhere(course: String) -> String {
        return "\(course) is being previewed or deployed somewhere else on this computer right now — "
             + "by an assistant working from another app, another copy of Plantoir, or a scheduled "
             + "deploy that is running. Both would build the same pages in the same place, so doing "
             + "it here as well would spoil both. Try again once that has finished."
    }

    /// The same, in the window, when the lease in the way names the SECTION
    /// asked about (#835): since then another program's work on a sibling
    /// section does not stand in the way, so the sentence says which section
    /// is busy. Said in the window's Cannot Preview Yet alert only; the
    /// in-app assistant is still told `courseIsBeingBuiltElsewhere`, which
    /// stays true. `shared-rules.json` → `workLeases.declining.sections`.
    static func sectionIsBeingBuiltElsewhere(course: String, section: String) -> String {
        return "\(course) Section \(section) is being previewed or deployed somewhere else on this computer "
             + "right now — by an assistant working from another app, another copy of Plantoir, or a "
             + "scheduled deploy that is running. Both would build the same pages in the same place, so "
             + "doing it here as well would spoil both. Try again once that has finished."
    }

    /// Said when a preview of a section was asked for while THIS copy of
    /// Plantoir is deploying that same section — from any of its windows, or
    /// by the assistant with no window open (GitHub #381, Russell's decision
    /// 4 on #378). Shown under "Cannot Preview Yet".
    ///
    /// Names the SECTION, unlike `courseIsBeingBuiltElsewhere`, because the
    /// in-app publish record it comes from knows the section, and the rule
    /// is about the section. "Deployed" is the word on the button that
    /// started it. `shared-rules.json` → `previewWhileItsSectionDeploys`.
    static func sectionIsBeingDeployed(course: String, section: String) -> String {
        return "\(course) Section \(section) is being deployed right now. "
             + "Preview it once the deploy has finished."
    }

    // MARK: - Previewing

    /// A section window is open, so its own Preview is what runs.
    static func previewIsRebuilding(course: String, section: String) -> String {
        return "The preview for \(course) Section \(section) is rebuilding now, and will appear in "
             + "that section's window when it is ready."
    }

    /// No window is open, so the site is brought up to date on disk and the
    /// answer says so rather than claiming a preview nobody can see.
    static func builtWithNoWindowOpen(course: String, section: String) -> String {
        return "Rebuilt the site for \(course) Section \(section). Open that section in Plantoir and "
             + "press Preview to look it over — no window is showing it at the moment."
    }

    static func rebuiltForACallerWithNoWindow(course: String, section: String) -> String {
        return "Rebuilt the preview for \(course) Section \(section). Open that section in Plantoir "
             + "to look it over."
    }

    /// A rebuild for a caller with no window stopped at a question rather
    /// than waiting for ever (#378) — the course-code check a build asks.
    static func previewBuildNeedsAnAnswer(course: String, section: String) -> String {
        return "The preview for \(course) Section \(section) needs one answer before it can be built from "
             + "here. Build it once from its window in Plantoir, where the question can be answered."
    }

    /// Kept for the contract and for Windows, which still says it in one
    /// place: nothing on the mac says it since #471 — the two keys below
    /// replaced it on the only path that said it, which has no window.
    /// Deleting it would shrink `assist-wording.json` and redden Windows'
    /// `ContractTests`.
    static func previewDidNotBuild(course: String, section: String) -> String {
        return "The preview for \(course) Section \(section) did not finish building. "
             + AssistWording.whereTheOutputIs
    }

    /// `previewDidNotBuild` for a caller with NO window (#471): an outside
    /// assistant over MCP, or the in-app assistant with no section window
    /// open. `whereTheOutputIs` points at a window that nothing on this path
    /// has, so it is not said; the window is where the teacher can go to see
    /// why. Said when nothing in the output was recognised.
    static func previewDidNotBuildForACallerWithNoWindow(course: String, section: String) -> String {
        return "The preview for \(course) Section \(section) did not finish building. Build it once from "
             + "its window in Plantoir to see what stopped it."
    }

    /// The same, when the output WAS recognised — the launcher's own refusal
    /// because the section is still being deployed (#471, `shared-rules.json`
    /// → `deployWhileItsSectionDeploys.refusedBuildAnswers`), or any other
    /// reason `FailureExplainer` lifts. `reason` is a whole sentence, the way
    /// the window shows it, so the teacher reads the same words in both
    /// places.
    static func previewDidNotBuildBecause(course: String, section: String, reason: String) -> String {
        return "The preview for \(course) Section \(section) did not finish building: \(reason)"
    }

    // MARK: - Opening a page in Obsidian (#610)

    /// The section window's Open in Obsidian handed Obsidian the page its
    /// preview was showing. Names the page as the teacher reads it in the
    /// sidebar; whether it is hidden from students is the trail's to say.
    static func openedThePageInObsidian(page: String) -> String {
        return "Opened \(page) in Obsidian."
    }

    /// No page of the preview was showing, so the section opened, as the
    /// button did before #518.
    static func openedTheSectionNoPageShowing(course: String, section: String) -> String {
        return "No page of the preview was showing, so Obsidian opened \(course) Section \(section) "
             + "instead."
    }

    /// A page was showing but could not be matched to one of the course's
    /// own pages (any other reason the route falls back); the trail says
    /// which.
    static func openedTheSectionPageNotFound(course: String, section: String) -> String {
        return "Obsidian opened \(course) Section \(section), because the page on screen could not be "
             + "matched to one of the course's own pages."
    }

    /// The press put a question up in the section window — the note about a
    /// course kept for reference, or the offer of Obsidian's add-ons — and
    /// Obsidian opens once it is answered. Never says "opened".
    static func obsidianOpensAfterTheQuestion(course: String, section: String) -> String {
        return "There is a question waiting in the \(course) Section \(section) window. Obsidian "
             + "opens once you have answered it."
    }

    /// An earlier press is still looking the course over.
    static func obsidianIsAlreadyOpening(course: String) -> String {
        return "Obsidian is already opening \(course). It will be on screen in a moment."
    }

    /// Nothing on this computer opens Obsidian's links; the button is greyed
    /// out for the same reason.
    ///
    /// Names the computer through `MachineWord` (#698), as every sentence
    /// both apps say does: the contract writes it once with the placeholder
    /// and each app puts in its own word, so Windows says "this PC" from the
    /// same key rather than from a Windows-only copy of the sentence. Renamed
    /// from `obsidianIsNotOnThisMac` with it, because a key that says Mac
    /// for a sentence Windows says too is the drift the placeholder removes.
    static func obsidianIsNotOnThisMachine(machine: String = MachineWord.onThisPlatform) -> String {
        return "Obsidian is not on this \(machine), so there is nothing to open the page in. Install it "
             + "from obsidian.md, then ask again."
    }

    /// An assistant working from another app has no window to read the page
    /// on screen from, or to ask the add-ons question in.
    static func openInObsidianIsInTheSectionWindow(course: String, section: String) -> String {
        return "Opening a page in Obsidian happens in Plantoir itself: open \(course) Section "
             + "\(section) there and press Open in Obsidian. Nothing was opened."
    }

    /// The in-app assistant could not bring a window for the section up.
    static func openInObsidianFoundNoWindow(course: String, section: String) -> String {
        return "Open \(course) Section \(section) in Plantoir, then ask again. No window is showing "
             + "it, so nothing was opened in Obsidian."
    }

    /// The press went ahead but Obsidian was never handed anything (#698):
    /// the add-ons scan, the add-ons pass or the open itself failed. Says
    /// plainly that nothing opened, and where to try again — the window's
    /// own button, which is what the assistant pressed.
    ///
    /// Windows answered this with `openInObsidianIsInTheSectionWindow`
    /// until it had a sentence of its own: every clause of that one is true,
    /// but it is written for an assistant in ANOTHER app, and reads oddly
    /// from the window's own.
    static func openInObsidianDidNotOpen(course: String, section: String) -> String {
        return "Something went wrong before Obsidian could open \(course) Section \(section), so "
             + "nothing was opened. Press Open in Obsidian in that section's window to try again."
    }

    // MARK: - Taking something back

    /// Every one of these is a whole sentence with a subject and a verb, and
    /// that is the point of them being here rather than assembled at the call
    /// site.
    ///
    /// They used to be built by pushing a stored clause into a slot —
    /// `"Undid \(description)."` — which produced **"Undid unpublished 2 pages
    /// in ADA1O Section 1."** for a teacher who had asked to unpublish one
    /// class. Three things were wrong with it at once: it was ungrammatical,
    /// it counted files rather than naming what the teacher had asked for, and
    /// the same slot was reused for a refusal, so a REFUSAL to undo anything
    /// also came out reading like a report of success.
    ///
    /// `whatHappened` is always a past-tense clause naming what was done —
    /// "hid Unit 4, Day 23" — so it can only ever land inside a
    /// sentence written on purpose.

    /// The word that begins `whatHappened` after a publish or a hide, as it
    /// follows "you": "you hid Unit 4" (ruling 225.G1). The other form,
    /// "Unit 4 was hidden.", is a different word, so neither is made from the
    /// other.
    static func whatYouDid(publishing: Bool) -> String {
        return publishing ? "published" : "hid"
    }

    /// The undo worked, and everything went back.
    static func undid(_ whatHappened: String) -> String {
        return "Earlier, you \(whatHappened). Then you asked me to undo that, and I have done so."
    }

    /// The undo worked, but some files had been edited since and were left as
    /// they are — so this must NOT read like a clean success.
    static func undidPartly(_ whatHappened: String, leftAlone: Int) -> String {
        let pages: String = leftAlone == 1 ? "one page" : "\(leftAlone) pages"
        return "Earlier, you \(whatHappened). You have asked me to undo that, and I have put back "
             + "everything I still recognised — but I left \(pages) alone, because they have been "
             + "edited since."
    }

    /// Nothing could go back, because every file has been edited since.
    ///
    /// The one that most needed writing. It used to fall through to the
    /// success sentence, so a teacher was told their change had been undone
    /// when not one file had moved.
    static func couldNotUndo(_ whatHappened: String, leftAlone: Int) -> String {
        let pages: String = leftAlone == 1 ? "that page has" : "those \(leftAlone) pages have"
        return "Earlier, you \(whatHappened), and you have asked me to undo that — but I have not "
             + "changed anything, because \(pages) been edited since. Putting my old copy back "
             + "would throw away that newer work."
    }

    /// A section restore that could not put the backup's setting back on
    /// some shared pages, because the settings at the top of those pages are
    /// written with no place a new line can safely go (indented, or written as
    /// a list). Those pages were left exactly as they are — so the restore is
    /// not "back to how it was" for them, and a sentence saying only that
    /// would be the silence #182 closes. Past tense, said once the restore is
    /// done, after `AssistSectionRestore.doneMessage`'s own sentence.
    ///
    /// Counted, not named: the restore walks every shared page without a
    /// title to hand, and it is almost always zero.
    static func sharedPagesWhoseSettingsCouldNotBePutBack(count: Int, section: String) -> String {
        if count == 1 {
            return "One shared page kept the setting it has now for Section \(section): the settings "
                 + "at the top of it are written in a way I can’t add to, so I left that page exactly "
                 + "as it is."
        }
        return "\(count) shared pages kept the settings they have now for Section \(section): the "
             + "settings at the top of them are written in a way I can’t add to, so I left those "
             + "pages exactly as they are."
    }

    /// Why a partly-done undo is still on the list.
    static let undoIsStillAvailable: String =
        "That change is still on the list, so you can ask me to undo it again once you have "
        + "dealt with the pages I left alone."

    // MARK: - Rolling a section over to a new year

    /// The question a rollover asks, and the only one it asks.
    ///
    /// **Neither answer is guessed**, which is the whole decision (Russell,
    /// 2026-09-08). A teacher who keeps one address across years has every
    /// link anybody saved still working; a teacher who starts fresh leaves
    /// last year's site up for last year's students. Both are ordinary things
    /// to want, and the sentence says nothing about which is better.
    static let rolloverWebsiteQuestion: String =
        "Which address should the new class use?"

    /// The same question in the course's own noun: a club's is about the new
    /// club, never a class or a year (ruling 201). Only what the teacher
    /// reads says it this way; the model's copy keeps
    /// `rolloverWebsiteQuestion` as it is (#267).
    static func rolloverWebsiteQuestion(for noun: ClassNoun) -> String {
        if noun == .class {
            return rolloverWebsiteQuestion
        }
        return "Which address should the new club use?"
    }

    /// Confirming a new website, when the section had one to be cut loose from.
    ///
    /// It carries the CONSEQUENCE rather than only the fact, because the next
    /// thing that happens to this teacher is a publish that asks them
    /// something new.
    ///
    /// It names no file (ruling 189, 2026-12-23): the record is still kept
    /// in a file, whose name the activity trail carries.
    static let rolloverStartedANewWebsite: String =
        rolloverIsOnANewWebsite + rolloverKeepsTheOldWebsitesDetails
        + "The next time you deploy this section, Plantoir will ask what to call the new website."

    /// The sentence every new-website reply begins with, named so a contract
    /// case can assert it whichever way the reply ends.
    static let rolloverIsOnANewWebsite: String =
        "This section is no longer tied to the old website."

    /// What follows it, with the space on each side.
    private static let rolloverKeepsTheOldWebsitesDetails: String =
        " Plantoir keeps the old website's details, so you can go back to it. "

    /// Confirming a new website for a section that had never been deployed.
    static let rolloverHadNoWebsiteYet: String =
        "This section had not been deployed anywhere yet, so there was no website to move away "
        + "from. The first time you deploy it, Plantoir will ask what to call it."

    /// Confirming the same website.
    static let rolloverKeptTheSameWebsite: String =
        "This section still deploys to the old website, so every link anybody "
        + "saved keeps working. Nothing goes out until you deploy."

    /// What a teacher is told when the question was never answered.
    ///
    /// **The honest half of the feature, and the reason it is a sentence
    /// rather than silence.** The re-dating has already happened by the time
    /// the question appears, so an offer a teacher ignores — or one that
    /// cannot appear at all, which is every request arriving over MCP — must
    /// not leave them believing the website was dealt with. Saying plainly
    /// that it was NOT is what stops this feature quietly recreating the
    /// defect it was built to fix.
    static let rolloverWebsiteNotDecided: String =
        "I have not changed which website this section deploys to — deploying it will still "
        + "go to the old website. Ask me to roll it over again if you would like to choose."

    /// The reply when a new address needs a word and none that can be used was
    /// given (#915, ruling 209.5): this and the next two, a paragraph each.
    static func rolloverNeedsAWord(example: String) -> String {
        return "The new website needs a short word to tell it from the old one, such as “\(example)”."
    }

    static func rolloverSayTheWord(example: String) -> String {
        return "To choose it, say “\(AssistCardCommand.rollOverOntoANewWebsite), \(example)”."
    }

    static let rolloverUntilAWordIsChosen: String =
        "Until then, this section still deploys to the old website."

    /// A destination that could not be released, so the section is still
    /// pinned to it.
    ///
    /// **Its own sentence because the alternative said the opposite.** A
    /// marker that exists and cannot be moved used to produce the same empty
    /// result as one that was never there, so a teacher was told "this section
    /// had not been published anywhere yet" (as it then said) about a section that is still
    /// deploying over last year's site. That is a lie about the one fact this
    /// whole feature turns on.
    static let rolloverCouldNotStartANewWebsite: String =
        "I could not start a new website for this section, so deploying it will still "
        + "replace the old website. Ask me to try again in a moment."

    /// Said when a rollover asked to start a new website met a website
    /// record that exists but cannot be read (#899 night-2; Russell's ruling
    /// of 2026-12-12, round 5, Q-N2). Its own sentence because "could not
    /// start a new website" is untrue there: nothing was moved or tried,
    /// and whether the section is still tied to the old website cannot
    /// be told. No file name, by the same ruling as the menu's twin.
    static let rolloverCouldNotTell: String =
        "I could not read the file that records which website this section deploys to, so I "
        + "could not tell whether the section is still tied to the old website. Nothing about "
        + "its website was changed.\n\nWait for the working folder to finish syncing, then ask me "
        + "again to roll the section over and start a new website."

    /// Added when releasing a website turned off a deploy that was set to
    /// happen on its own.
    ///
    /// A section cut loose has nowhere agreed to deploy TO, and the scheduled
    /// run has no one to ask, so it would silently create a website nobody
    /// named while the address students actually read stopped updating. The
    /// same shape as renaming a course, which turns the schedule off and says
    /// so for the same reason.
    static let rolloverTurnedOffTheScheduledPublish: String =
        "This section was set to deploy on its own. Starting a new website turned that off — "
        + "set it again from the section's menu once you have deployed the new website for the "
        + "first time."

    /// When turning that scheduled deploy off did NOT work.
    ///
    /// The dangerous state, and so the one that must not be described by the
    /// sentence above. A deploy still set to run has nobody to ask what the
    /// new website should be called, so it would go ahead and make one — the
    /// exact outcome turning it off exists to prevent. Renaming a course says
    /// the same thing for the same reason.
    static let rolloverCouldNotTurnOffTheScheduledPublish: String =
        "This section was also set to deploy on its own, and Plantoir could not turn that off. "
        + "It may still try to deploy, and it has no way to ask what the new website should be "
        + "called — turn it off from the section's menu."

    /// Undo (or Redo) of a rollover put a deploy set for later back, and
    /// the computer would not start it now (the re-review of U3b's fixes,
    /// LOW 2). Its file is back where it is read at login, so it starts the
    /// next time the teacher logs in, and not before: it will not run at its
    /// time unless they log out and back in first. Neither "it is back"
    /// (it will not run at its time) nor "it stays off" (it will run) is
    /// true, so it has a sentence of its own, for U7 to say beside the Undo.
    static let undoScheduleStartsAtTheNextLogin: String =
        "The deploy set for later is back, but it could not be started now. "
        + "It starts the next time you log in, so it will not run at its time "
        + "unless you log out and back in before then."

    // MARK: - Getting a section ready for the start of the year (#96)

    /// An outside assistant called `prepare_for_start_of_year` without the
    /// code its plan gave. Nothing is written; the reply carries the plan as
    /// it stands and its code, so the next call can be the right one.
    ///
    /// Only an MCP client meets this (the tool is MCP-only), which is why it
    /// may name the tool: it is read by the assistant, which then shows the
    /// teacher the plan.
    static func startOfYearNeedsItsPlan(course: String, section: String) -> String {
        return "Nothing was changed. Getting \(course) Section \(section) ready for the start of the "
             + "year needs the code from its plan. Show the teacher the plan below, and when they "
             + "agree, call prepare_for_start_of_year again with its code."
    }

    /// The code given no longer matches the plan — a page changed after the
    /// plan was made, or the code belongs to another plan. Nothing is written.
    static func startOfYearPlanHasChanged(course: String, section: String) -> String {
        return "Nothing was changed. \(course) Section \(section) is not what that plan described any "
             + "more, so its code no longer fits. Show the teacher the plan below, which is how things "
             + "stand now, and pass its code when they agree."
    }

    /// The fresh backup this write needs could not be made, so nothing was
    /// written. An assistant's sentence alone: the app says `BackupStopped`.
    static func startOfYearNeedsABackup(course: String) -> String {
        return "Nothing was changed. Plantoir could not save a copy of \(course) first, and this "
             + "change is too large to make without one."
    }

    /// There is nothing on the list at all.
    ///
    /// "No PAGES", not "nothing", and the distinction is load-bearing. The old
    /// sentence said "I have not changed anything in this conversation yet",
    /// which was a lie in two situations: after creating a class page (now
    /// undoable, so it no longer arises) and after remembering a timetable,
    /// which writes a course's settings and touches no page at all and is
    /// deliberately not on the list. Narrowing the claim to pages makes it
    /// true in every case without making it longer.
    static let nothingToUndo: String =
        "There is nothing on my undo list — I have not changed any pages in this conversation yet. "
        + "Anything older is in Plantoir's Backups list."

    /// The window's reply after "undo that" moved a step (Round 34 number 1):
    /// `title` is the Edit menu item's own title ("Undo Add Section").
    static func editUndoDone(_ title: String) -> String {
        return "Done: \(title). To put it back, say “redo that” or choose Edit > Redo."
    }

    /// The window's reply after "redo that" moved a step (Round 37 number 2):
    /// `title` is the Edit menu item's own title ("Redo Add Section").
    static func editRedoDone(_ title: String) -> String {
        return "Done: \(title). To take it back again, say “undo that” or choose Edit > Undo."
    }

    /// The window's reply after "undo that" when Cancel was chosen at the
    /// Obsidian question (Round 37 number 3): `step` is the step's own name,
    /// the item's title without its Undo ("Rename Course").
    static func editUndoCancelled(_ step: String) -> String {
        return "Plantoir did not undo \(step), because you chose Cancel."
    }

    /// The same after "redo that" (Round 37 number 3).
    static func editRedoCancelled(_ step: String) -> String {
        return "Plantoir did not redo \(step), because you chose Cancel."
    }

    /// The step's own name in an Edit menu item's title: "Undo Rename
    /// Course" less its "Undo " is "Rename Course". A title that does not
    /// start with the verb is named whole.
    static func theStep(inTitle title: String, verb: String) -> String {
        if title.hasPrefix(verb) {
            return String(title.dropFirst(verb.count))
        }
        return title
    }

    /// "undo that" with nothing to undo in the window's working folder
    /// (Round 34 number 1).
    static let nothingToUndoInThisWorkingFolder: String =
        "There is nothing to undo in this working folder right now. Anything older is in Plantoir's Backups list."

    /// "redo that" with nothing to redo there (Round 34 number 1).
    static let nothingToRedoInThisWorkingFolder: String =
        "There is nothing to redo in this working folder right now."

    /// Said when a class page is created, because a teacher has to know
    /// whether the way out is "Undo that" or the Finder.
    ///
    /// This sentence used to say the opposite — "“Undo that” does not take
    /// away a page it created — delete it in Obsidian if it isn't wanted" —
    /// which was true of the old undo list and is now wrong. A line describing
    /// what a feature USED to do is worse than no line, because it is believed.
    static let aCreatedPageCanBeTakenBack: String =
        "“Undo that” takes the page away again, as long as you have not written anything in it yet. "
        + "Once you have, it is yours and I will leave it alone."

    /// Said when class pages are added: they start hidden, so there is
    /// nothing new for the preview to show (#1001).
    static let previewNotRebuiltForAHiddenPage: String =
        "The preview was not rebuilt, because a hidden page does not appear on the site. "
        + "Publishing it when it is written rebuilds by itself."

    /// The standing caveat: an undo reaches the teacher's own files and their
    /// preview, and stops there.
    static let undoDoesNotReachTheLiveSite: String =
        "If you had already deployed this section, undoing it here does not change what students "
        + "see. Deploy again when you want the live site to match."

    // MARK: - Duplicating a class

    /// The one line a teacher reads in the chat when a copy is made.
    static func duplicated(page: String, as copy: String) -> String {
        return "Duplicated “\(page)” as “\(copy)”."
    }

    /// What the copy is, where it landed, and that nobody can see it yet.
    ///
    /// **The date is a String here, and it is a literal in the generated
    /// contract rather than a placeholder.** Windows formats a real date
    /// before it ever reaches its own sentence, so "{date}" is a shape that
    /// side cannot produce; a real date is the only form both apps can render.
    /// `backedUpCourse` set that precedent with a real file name.
    static func copiedTo(page: String, as copy: String, on date: String) -> String {
        return "“\(page)” was copied to “\(copy)”, dated \(date). It is hidden, so nothing changed "
             + "on the site — write it, then publish when it is ready."
    }

    /// The same fact in the future tense, for the plan a teacher agrees to.
    static func wouldBeCopiedTo(page: String, as copy: String, on date: String) -> String {
        return "“\(page)” would be copied to “\(copy)”, dated \(date)."
    }

    /// Said in the plan, because "hidden" is the part a teacher would
    /// otherwise have to ask about.
    static let theCopyStartsHidden: String =
        "The copy starts hidden, so nothing changes on the site until you publish it."

    /// What a plan says about the classes that would move along to make room.
    ///
    /// **`moving` is the UNION of renamed and re-dated pages, not the rename
    /// count** — `ClassInsertionPlan.otherClassesMoving`. Renames happen only
    /// WITHIN the unit being changed, so duplicating the last day of a unit
    /// renames nothing while re-dating every class of every later unit. Keyed
    /// on renames alone, this line was not printed at all in that case, and a
    /// teacher agreed to a plan smaller than what ran.
    ///
    /// Two branches rather than two names, because a caller never has to
    /// choose: the numbers decide. Both are in the contract, since one
    /// rendering cannot show the other.
    ///
    /// - Parameter moving: how many other class pages move, counted once each.
    /// - Parameter renaming: how many of those are also renamed.
    /// - Parameter noun: what the course calls one of them (#267). A club's
    ///   pages carry one number, so a renamed meeting moves "one along", not
    ///   "a day along".
    static func otherClassesWouldMove(moving: Int, renaming: Int, noun: ClassNoun = .class) -> String {
        let verb: String = moving == 1 ? "\(noun.singular) moves" : "\(noun.plural) move"
        if renaming > 0 {
            let along: String = noun == .class ? "a day along" : "one along"
            return "\(moving) later \(verb) \(along) to make room, and the links that point at "
                 + "them are rewritten to match."
        }
        // Nothing is renamed, so nothing links anywhere new — but the dates
        // still move, and that is the half a rename count leaves out.
        let theirs: String = moving == 1 ? "Its name does" : "Their names do"
        return "\(moving) later \(verb) onto a later \(noun.singular) day to make room. \(theirs) not change."
    }

    /// Said after a change that shuffled other classes: where the copy made
    /// before it is.
    ///
    /// The REPLY form, said after both changes that shuffle other classes —
    /// the duplicate and make-room. Its plan form went with Round 34
    /// number 2 (2026-12-17), and its first sentence, "“Undo that” will not
    /// take this back.", with Round 37 number 5: Edit > Undo takes it back.
    /// Windows' `ClassChangeWording.OtherClassesMoved` has a second form that
    /// names the backup's file; this is the form both apps say, and theirs
    /// is a platform extra measured against this one.
    static let otherClassesMoved: String =
        "The copy made before any of it is in Plantoir's Backups list."

    /// A page that is not "Unit N, Day N" has no next day to become.
    static func notANumberedClassPage(page: String, noun: ClassNoun = .class) -> String {
        return "“\(page)” isn’t a numbered \(noun.singular) page, so there is no next day for it to become."
    }

    /// The copy's place is still occupied, so nothing was written over it.
    ///
    /// **The one refusal here that has to admit to half a job.** It is
    /// answered AFTER the room has been made, so later classes may already
    /// have been renamed and re-dated when a teacher reads it — saying only
    /// "nothing was copied" would be true and would leave them believing
    /// nothing happened. Nothing else in this table fires after a change has
    /// begun, which is why this is the only sentence that says so.
    ///
    /// Two forms, the way Windows' has two: the backup is named when there is
    /// a name for it, because a teacher looking at a list of five backups is
    /// better off with the one to look for than with the category. It is
    /// named as the list shows it, by when it was made (ruling 211.23).
    static func thePlaceForTheCopyIsStillTaken(page: String, backupNamed name: String?, noun: ClassNoun = .class) -> String {
        var wayBack: String = "The copy of the course made before any of this is "
        if let name {
            wayBack += "\(SharedMediaWording.theBackup(name)), in Plantoir's Backups list."
        } else {
            wayBack += "in Plantoir's Backups list."
        }
        return "“\(page)” is still there — the \(noun.singular) that had to move out of the way did not, and "
             + "I will not write over a lesson. Nothing was copied, but other \(noun.plural) may already "
             + "have moved. \(wayBack) Look the section over in Plantoir."
    }

    /// The copy could not be made certainly hidden, so it was not made at all.
    ///
    /// **Reachable, and only where the page being copied is one this app
    /// cannot read well enough to answer about** — a tab used as indentation
    /// in the settings at the top of the page, or a value that runs on below
    /// its own line. Measured: both are pages the BUILD refuses too, so the
    /// honest answer is to stop rather than to guess, and a copy of a lesson
    /// students can already see is the one thing that must not be guessed at.
    ///
    /// Said after the room has been made, like its sibling
    /// `thePlaceForTheCopyIsStillTaken`, so it carries the same two facts that
    /// sentence carries and one of its own: other classes may already have
    /// moved, the backup is the way back — and a blank class page is standing
    /// on the day the copy was meant to have, because the planner wrote it
    /// before any of this was known. Leaving that unsaid would let a teacher
    /// read "was not copied" as "nothing happened", twice over.
    static func theCopyCouldNotBeMadeHidden(
        page: String, as copy: String, backupNamed name: String?, noun: ClassNoun = .class
    ) -> String {
        var wayBack: String = "The copy of the course made before any of this is "
        if let name {
            wayBack += "\(SharedMediaWording.theBackup(name)), in Plantoir's Backups list."
        } else {
            wayBack += "in Plantoir's Backups list."
        }
        return "“\(page)” was not copied — I could not be certain the copy would start hidden, "
             + "and a lesson students can already see must not turn up somewhere new where they "
             + "can read it. A blank \(noun.singular) page called “\(copy)” is waiting on that day instead, "
             + "and it is hidden. Other \(noun.plural) may already have moved. \(wayBack) "
             + "Look the section over in Plantoir."
    }

    // MARK: - Planning pages, in the course's own noun

    // What a club hears (#267). Every sentence in this section was typed
    // inline in a planner or in the tool runner until then; each moved here
    // so that its "meeting" form has a NAME, in the contract, beside the
    // "class" form it has always had. The `.class` rendering of every one is
    // byte-for-byte the sentence it replaced.
    //
    // **These are for the teacher's eyes only.** A plan's card, a write's
    // one-line summary, a line in the window: never a tool result's detail,
    // which is what a model reads. The runner renders the detail with
    // `.class` whatever the course says, so what the model is shown in a club
    // is byte-for-byte what it is shown anywhere else — see
    // `AssistToolOutcome.planned(_:plan:card:)` and
    // documentation/10-local-ai-assistant.md.

    /// The first line of a make-room plan.
    ///
    /// - Parameter position: where the room is made, as the course names a
    ///   page — "Unit 3, Day 4", "Week 5" (`ClassInsertionPlan.positionTitle`).
    static func wouldMakeRoom(
        count: Int, at position: String, course: String, section: String, noun: ClassNoun = .class
    ) -> String {
        let room: String = count == 1 ? "one new \(noun.singular)" : "\(count) new \(noun.plural)"
        return "Make room for \(room) at \(position) in \(course) Section \(section)."
    }

    /// The heading over a plan's list of pages that move to later dates.
    static func movedToLaterDays(count: Int, noun: ClassNoun = .class) -> String {
        return "Moved to later \(noun.singular) days — \(count):"
    }

    /// The one line a teacher reads when the room has been made.
    static func madeRoom(count: Int, at position: String, noun: ClassNoun = .class) -> String {
        return "Made room for \(count) \(noun.counted(count)) at \(position)."
    }

    /// The one line a teacher reads when a day's page has been published.
    static func publishedTheClassOn(_ date: String, noun: ClassNoun = .class) -> String {
        return "Published the \(noun.singular) on \(date)."
    }

    /// The same line when a day has more than one class (ruling 223.13).
    /// `count` is how many of them this answer published; for one, or none
    /// (only a page they link to needed it), today's sentence stays.
    static func publishedTheClassesOn(_ date: String, count: Int, noun: ClassNoun = .class) -> String {
        if count < 2 {
            return publishedTheClassOn(date, noun: noun)
        }
        return "Published the \(count) \(noun.plural) on \(date)."
    }

    /// The first line of a plan to add class pages.
    ///
    /// - Parameter place: where they go — "Unit 4 of ICS3U Section 1", or in a
    ///   numbered course just "CODING Section 1" (`PlaceholderClassPlan.whereTheyGo`).
    static func wouldAddPages(count: Int, to place: String, noun: ClassNoun = .class) -> String {
        let days: String = count == 1 ? "day" : "days"
        let who: String = noun == .class ? "this class" : "this group"
        return "Add \(count) \(noun.singular) page\(count == 1 ? "" : "s") to \(place), on the \(days) "
             + "\(who) actually meets:"
    }

    /// How many dates are left on file after a plan's new pages.
    static func spareDatesAfterThese(count: Int, source: String, noun: ClassNoun = .class) -> String {
        return "\(count) more \(noun.singular) date\(count == 1 ? "" : "s") \(count == 1 ? "is" : "are") "
             + "spare after these, out of the timetable recorded from \(source)."
    }

    /// Said when new pages ran out of dates and share the last one.
    static func sharingTheLastDay(count: Int, noun: ClassNoun = .class) -> String {
        return "\(count == 1 ? "This one has" : "\(count) of these have") "
             + "no \(noun.singular) date left, so \(count == 1 ? "it shares" : "they share") "
             + "the last day with the \(noun.singular) already on it. Give "
             + "\(count == 1 ? "it a day" : "them days") of your own when you "
             + "know what they are."
    }

    /// The one line a teacher reads when the next page was added and there
    /// is no title to name — which only a plan that added nothing leaves.
    static func addedTheNextPage(noun: ClassNoun = .class) -> String {
        return "Added the next \(noun.singular) page."
    }

    /// The first line of a re-dating plan.
    static func reDatingOntoTheDatesOnFile(course: String, section: String, noun: ClassNoun = .class) -> String {
        return "\(course) Section \(section): re-dating onto the \(noun.singular) dates on file."
    }

    /// The first line of a re-dating plan when a timetable came with the call
    /// (ruling 350.4).
    static func reDatingOntoTheNewTimetable(course: String, section: String) -> String {
        return "\(course) Section \(section): re-dating onto the dates in the new timetable."
    }

    /// What becomes of the dates on file when a timetable came with the call.
    /// Said in the class form only, like the three below: only an outside
    /// assistant brings a timetable, and it is always given that form.
    static func reDatingReplacesTheDatesOnFile() -> String {
        return "They would replace the class dates on file."
    }

    /// The same for a section with no dates on file yet (ruling 352.1).
    static func reDatingBecomesTheDatesOnFile() -> String {
        return "They would become the class dates on file."
    }

    /// What "undo that" does not bring back after that re-date.
    static func reDatingUndoLeavesTheDatesOnFile() -> String {
        return "“Undo that” would put the pages back, but not the class dates. "
             + "You can change those with \(classDatesPath(noun: .class))"
    }

    /// The same when the section also rolls over to a new website: the
    /// website is the first thing "undo that" takes back.
    static func reDatingUndoTwiceLeavesTheDatesOnFile() -> String {
        return "“Undo that”, said twice, would put the website and the pages back, but not the "
             + "class dates. You can change those with \(classDatesPath(noun: .class))"
    }

    /// How far a re-dated section's pages run.
    ///
    /// - Parameter first: the first day, written "2026-09-08 (Tuesday)".
    /// - Parameter last: the last day, written the same way.
    static func pagesRunFrom(count: Int, first: String, last: String, noun: ClassNoun = .class) -> String {
        let run: String = count == 1 ? "\(noun.singular) runs" : "\(noun.plural) run"
        return "\(count) \(run) from \(first) to \(last)."
    }

    /// Pages a re-date cannot give a day of their own.
    ///
    /// - Parameter lastDay: the last date on file, e.g. 2027-01-20.
    static func pagesWithNoDayOfTheirOwn(count: Int, lastDay: String, noun: ClassNoun = .class) -> String {
        let have: String = count == 1 ? "\(noun.singular) has" : "\(noun.plural) have"
        return "\(count) \(have) no day "
             + "of \(count == 1 ? "its" : "their") own this year, so "
             + "\(count == 1 ? "it goes" : "they all go") on "
             + "\(lastDay) with the last one, hidden from students. Move, publish or delete "
             + "\(count == 1 ? "it" : "them") when you have decided what to do."
    }

    /// One line of a re-dating plan: a page that runs out of dates.
    static func movesAndBecomesADraft(page: String, to date: String, noun: ClassNoun = .class) -> String {
        return "“\(page)” moves to \(date) and is hidden from students because it has no \(noun.singular) date."
    }

    /// One line of a re-dating plan: a page Key Links points at.
    static func movesToTheFirstDay(page: String, to date: String, noun: ClassNoun = .class) -> String {
        let firstDay: String = noun == .class ? "the first day of class" : "the first \(noun.singular) day"
        return "“\(page)” moves to \(date), \(firstDay), "
             + "because Key Links points at it."
    }

    /// The one line a teacher reads when a section has been re-dated.
    static func reDated(count: Int, pagesTheyUse: Int, noun: ClassNoun = .class) -> String {
        return "Re-dated \(count) "
             + "\(noun.counted(count)) and "
             + "\(pagesTheyUse) "
             + "\(pagesTheyUse == 1 ? "page" : "pages") "
             + "they use."
    }

    /// Said when re-dating a section wrote no date: its plan changed nothing,
    /// or everything it would have written was already right (#343's review,
    /// F4). The one no-change sentence, named so the reply and its twin
    /// cannot drift.
    static func everyPageIsAlreadyOnItsDay(course: String, section: Int) -> String {
        return "Every page in \(course) Section \(section) is already on the day it should be."
    }

    /// Said instead of `reDated` when every class was already on its day and
    /// only pages they use moved (#343) — where `reDated` would say
    /// "Re-dated 0 classes".
    static func reDatedOnlyPagesTheyUse(pagesTheyUse: Int, noun: ClassNoun = .class) -> String {
        return "Every \(noun.singular) was already on its day, so only the \(pagesTheyUse) "
             + "\(pagesTheyUse == 1 ? "page" : "pages") they use "
             + "\(pagesTheyUse == 1 ? "was" : "were") re-dated."
    }

    // MARK: - Publishing stops at a class

    /// Said when publishing followed a link onto another class and left it
    /// alone.
    ///
    /// A teacher who is not told this reads a plan quietly smaller than the one
    /// they pictured, and has no way to tell "it decided" from "it missed it".
    /// The class is NAMED rather than counted: "1 class was left alone" is a
    /// number about a lesson.
    ///
    /// **Only about a class students cannot already see.** Said about a class
    /// that is already published it is simply false — it would tell a teacher
    /// to publish a page that is already published — and the sentence exists to
    /// explain a link students cannot follow yet. `AssistPublishPlan` decides
    /// which classes reach this.
    ///
    /// Two branches rather than two names, because a caller never has to
    /// choose: the count decides. Both are in the contract, since one rendering
    /// cannot show the other.
    ///
    /// - Parameter listing: the classes, already quoted and joined — "“a” and
    ///   “b”".
    /// - Parameter count: how many classes that listing names.
    /// - Parameter noun: what the course calls one of them (#267).
    static func linkedClassesWereLeftAlone(_ listing: String, count: Int, noun: ClassNoun = .class) -> String {
        if count == 1 {
            return "\(listing) is a \(noun.singular) of its own, so it stays as it is — publish it when you "
                 + "get to that \(noun.singular)."
        }
        return "\(listing) are \(noun.plural) of their own, so they stay as they are — publish each one "
             + "when you get to it."
    }

    /// Why a linked class stays visible when an unpublish reached it (#201):
    /// the clause that finishes "“Unit 2, Day 4” stays published, because …".
    ///
    /// Said in the plan's "N linked pages stay published:" list rather than
    /// counted, beside the other pages that stay, because each of those is
    /// named with its reason and a class is one more page a student can still
    /// reach. **Only about a class students can SEE**: one already hidden is
    /// not "staying visible", and saying so would be false — the same
    /// visible-only rule every kept page follows.
    ///
    /// Not `linkedClassesWereLeftAlone`, the publishing sentence, because
    /// "publish it when you get to that class" is false about a class an
    /// unpublish left up. The contract renders it through
    /// `AssistPublishPlan.stayingVisibleLine` as `linkedClassStaysVisible`.
    ///
    /// - Parameter noun: what the course calls one of them (#267). The model
    ///   is always given `.class`; only a club's card says "meeting".
    static func aLinkedClassStaysBecause(noun: ClassNoun = .class) -> String {
        return "it is a \(noun.singular) of its own."
    }

    // The plan's one-page pieces (#524). `AssistPublishPlan.describe()` says
    // each change as "“Bananas” will be published." and each page an
    // unpublish keeps as "“Ohm's Law” stays published, because …"; the Section
    // menu's plan table shows the same piece in a cell, without the page's
    // name. One member for each, so the card and the table cannot drift.
    // Moved here from inline literals in `describe()` byte for byte: the card
    // did not change (measured before and after, documentation/09-mac-app.md
    // → "The plan as a table (#524)").

    /// "will be published" — a page a publish shows.
    static let planWillBecomeVisible: String = "will be published"

    /// "will be hidden" — a page an unpublish takes down.
    static let planWillBecomeHidden: String = "will be hidden"

    /// One of the two above, then ", with the same date as “Unit 4, Day 24”"
    /// once for each class whose date the page takes — in the plan's order,
    /// every one of them, as `describe()` has always said it.
    static func planWillBecome(visible: Bool, withTheDatesOf classes: [String] = []) -> String {
        var piece: String = visible ? planWillBecomeVisible : planWillBecomeHidden
        for takenFrom in classes {
            piece += ", with the same date as “\(takenFrom)”"
        }
        return piece
    }

    /// "stays published, because " and a reason that ends with its own full
    /// stop (`AssistPublishKept.Reason.finishing(noun:)`).
    static func planStaysVisibleBecause(_ reason: String) -> String {
        return "stays published, because \(reason)"
    }

    /// A plan in which no page would change (ruling 223.12).
    static let planNothingWouldChange: String = "No page would change."

    /// The first line of a plan to publish or hide pages (ruling 223.12).
    static func planForPages(course: String, section: String, publishing: Bool) -> String {
        return "\(course) Section \(section): \(publishing ? "publishing" : "hiding")."
    }

    /// The first line of a plan to publish or hide a whole unit. `unit` is
    /// the course's own name for it: "Unit 4", "Module 4".
    static func planForAUnit(course: String, section: String, unit: String, publishing: Bool) -> String {
        return "\(course) Section \(section): \(publishing ? "publishing" : "hiding") \(unit)."
    }

    /// The one-line summary that goes with a plan to publish or hide a whole
    /// unit (#1001). `unit` is the course's own name for it, as above.
    static func workedOutAUnit(_ unit: String, publishing: Bool) -> String {
        return "Worked out what \(publishing ? "publishing" : "hiding") \(unit) would do."
    }

    /// The one-line summary that goes with a plan to hide pages (#1001).
    static let workedOutHidingPages: String = "Worked out what hiding those pages would do."

    /// How many of a unit's classes a plan would publish or hide, and the
    /// one it starts with.
    static func planClassesInAUnit(count: Int, startingWith title: String, publishing: Bool) -> String {
        let word: String = count == 1 ? "class" : "classes"
        if publishing {
            return "\(count) \(word) would be published, starting at “\(title)”."
        }
        return "\(count) \(word) would be hidden, starting from “\(title)”."
    }

    /// The line after it, when a unit is published.
    static let planLinkedPagesArePublishedToo: String = "Everything they link to is published with them."

    // The Section menu's plan table (#524): its summary, its columns, and
    // the cells only the table has. The card says the same facts in its own
    // sentences; these are said about one page, beside its name.

    /// The line above the table: "8 pages would change, 8 already published."
    /// Counts the pages that change and the pages already the way asked;
    /// the pages an unpublish keeps are rows of their own, with their reason.
    static func menuPlanSummary(changing: Int, already: Int, publishing: Bool) -> String {
        if changing == 0 {
            return planNothingWouldChange
        }
        let word: String = changing == 1 ? "page" : "pages"
        if already == 0 {
            return "\(changing) \(word) would change."
        }
        return "\(changing) \(word) would change, \(already) already \(publishing ? "published" : "hidden")."
    }

    static let menuPlanPageColumn: String = "Page"
    static let menuPlanFolderColumn: String = "Folder"
    static let menuPlanChangeColumn: String = "What changes"

    /// A page that is already the way it was asked to be.
    static let menuPlanAlreadyVisible: String = "already published"
    static let menuPlanAlreadyHidden: String = "already hidden"

    /// The checkbox under the plan table (#622; a disclosure until #654),
    /// unticked to begin with: ticking it adds the pages already the way they were asked to be to
    /// the same table. "Show the 16 pages already published", "Show the 2
    /// pages already hidden", "Show the page already published". The summary
    /// above the table counts the same pages.
    static func menuPlanShowAlready(count: Int, publishing: Bool) -> String {
        let state: String = publishing ? "published" : "hidden"
        if count == 1 {
            return "Show the page already \(state)"
        }
        return "Show the \(count) pages already \(state)"
    }

    /// A class a publish followed a link onto and left alone — the row
    /// beside `linkedClassesWereLeftAlone`, which says it for all of them,
    /// and says it as the card does: "stays as it is", never "stays
    /// hidden". Such a class is usually hidden, but one whose flag this app
    /// will not read is listed too, and the app counts that page as visible
    /// (the #524 implementation review, M1).
    static func menuPlanStaysAsItIs(noun: ClassNoun = .class) -> String {
        return "stays as it is, because " + aLinkedClassStaysBecause(noun: noun)
    }

    /// A page whose settings have no room for a key — the row beside
    /// `pagesWhoseSettingsCannotBeAddedToFromTheMenu`, which names a few of
    /// them and says where to set them instead.
    static let menuPlanStaysExactlyAsItIs: String = "stays exactly as it is, because Plantoir cannot add to its settings."

    /// Pages nothing could be written to, NAMED rather than counted (#186).
    ///
    /// The settings at the top of a page can be written in a way that leaves
    /// no safe place for a new line: indented, or written as a list, so a line
    /// added there either folds into the one below it or makes settings the
    /// website builder cannot read. Measured 2026-09-25 — and in the shape
    /// that matters most, the fold leaves the page PUBLISHED while the teacher
    /// is told it was hidden. So nothing is written, and this is what says so.
    ///
    /// **One sentence for both tenses, deliberately.** It is said on a plan
    /// card before anything is done and again in a reply afterwards, and the
    /// page stays exactly as the teacher wrote it either way — so a sentence
    /// in the present tense is true in both places, and two nearly identical
    /// sentences are two sentences to keep in step. (The section restore's
    /// own sentence, `sharedPagesWhoseSettingsCouldNotBePutBack`, is past
    /// tense because it is only ever said afterwards, and counts rather than
    /// names.)
    ///
    /// - Parameter listing: the pages, already quoted and joined, at most a
    ///   few named — `AssistPublishPlan.listingAFew`.
    /// - Parameter count: how many pages that listing stands for.
    static func pagesWhoseSettingsCannotBeAddedTo(_ listing: String, count: Int) -> String {
        if count == 1 {
            return "I can’t add to the settings at the top of \(listing), so that page stays exactly "
                 + "as it is. Open it in Obsidian to set it there."
        }
        return "I can’t add to the settings at the top of \(listing), so those pages stay exactly "
             + "as they are. Open them in Obsidian to set them there."
    }

    /// Pages a re-date or a make-room could not give their new date (#186's
    /// review, B3). Not `pagesWhoseSettingsCannotBeAddedTo`: that one says the
    /// page "stays exactly as it is", and here it may just have been renamed,
    /// moved or had its links rewritten — what was NOT done is the date, so
    /// the sentence says the date.
    static func pagesWhoseNewDateCouldNotBeSet(_ listing: String, count: Int) -> String {
        if count == 1 {
            return "I couldn’t set the new date on \(listing): the settings at the top of it are "
                 + "written in a way I can’t add to. Open it in Obsidian to set the date there."
        }
        return "I couldn’t set the new dates on \(listing): the settings at the top of them are "
             + "written in a way I can’t add to. Open them in Obsidian to set the dates there."
    }

    // MARK: - Already the way you asked (#174)

    // Asked to publish what is already published, or to hide what is already
    // hidden, the assistant answers in four words rather than with a plan that
    // changes nothing. These were typed inline — the page forms once in
    // `AssistPublishPlan.nothingToDoSentence`, the whole-unit forms TWICE in
    // `AssistToolRunner` (the plan path and the path that writes) — and were
    // in no contract, so Windows' identical words were a coincidence nobody
    // could check. One key per branch, because a rendering can show only one.

    /// One page, asked to be published, already is.
    static let alreadyPublishedOne: String = "It's already been published."

    /// One page, asked to be hidden, already is.
    static let alreadyHiddenOne: String = "It's already hidden."

    /// Several pages, asked to be published, already are.
    static let alreadyPublishedSeveral: String = "They have already been published."

    /// Several pages, asked to be hidden, already are.
    static let alreadyHiddenSeveral: String = "They have already been hidden."

    /// Which of the four page sentences answers a request that changes nothing.
    static func alreadyTheWayYouAsked(publishing: Bool, pages: Int) -> String {
        if pages == 1 {
            if publishing {
                return alreadyPublishedOne
            } else {
                return alreadyHiddenOne
            }
        }
        if publishing {
            return alreadyPublishedSeveral
        } else {
            return alreadyHiddenSeveral
        }
    }

    /// A whole unit, asked to be published, already is.
    ///
    /// - Parameter unitWord: the course's own word for a unit ("Unit",
    ///   "Module"). No `…ForAMeeting` twin: nothing here says "class", and a
    ///   club has no whole unit to ask about.
    static func unitAlreadyPublished(unitWord: String, unit: Int) -> String {
        return "\(unitWord) \(unit) has already been published."
    }

    /// A whole unit, asked to be hidden, already is.
    static func unitAlreadyHidden(unitWord: String, unit: Int) -> String {
        return "\(unitWord) \(unit) is already hidden."
    }

    // MARK: - The club's word, in the model's instructions

    /// The last line of the in-app assistant's instructions in a club, and
    /// only there (#1041). Read by the model, never by a teacher. The tools
    /// and what they answer keep saying "class" (#267), so it speaks only of
    /// what the model writes.
    static let instructionsSayMeeting: String =
        "In this course a class is called a meeting. When you write to the teacher, say \"meeting\" "
        + "and \"meetings\", never \"class\" or \"classes\"."

    // MARK: - What publishing means here

    /// The two acts, in a teacher's words, said once.
    ///
    /// **The one thing a Claude Code session is never told.** The local model
    /// is given this in `AssistAgent.systemPrompt`, whose own comment says the
    /// paragraph "is not padding … saying plainly that they are different is
    /// what stops 'publish tomorrow's class' turning into a live site". The
    /// mac's MCP server sends no `instructions` in its `initialize` result, so
    /// a session driving it had no way to learn the distinction at all.
    static let whatPublishingMeans: String =
        "Publishing a page decides whether students can see it in this section's website. "
        + "Deploying sends the whole website out to the web. They are different acts: a page "
        + "can be published for days and still not be online, and deploying puts everything "
        + "already published in front of students straight away. Plantoir opens the preview "
        + "after a change so the teacher can look it over first, which is the safer order."

    /// Said instead when this section has already been told.
    ///
    /// **Written for the TEACHER, who is who reads it.** The first draft was
    /// addressed to a model — "carry on with what the teacher asked rather than
    /// saying it twice" — and a teacher who typed the phrasing twice read an
    /// instruction to a robot in their own conversation. A tool result is
    /// rendered as an ordinary assistant bubble; there is no channel here that
    /// only a model sees.
    static func publishingAlreadyExplained(course: String, section: String) -> String {
        return "I explained that for \(course) Section \(section) earlier in this conversation."
    }

    // MARK: - Backing a course up

    /// (T) A write refused because the section changed while the copy made
    /// before it was being saved (#351): what was worked out no longer fits,
    /// so nothing is written from it.
    static func changedWhileSavingACopy(course: String, section: String) -> String {
        return "Nothing was changed: \(course) Section \(section) changed while a copy of it was being "
             + "saved, so what I worked out no longer fits. Ask again and I’ll work it out afresh."
    }

    /// Shown under the three dots while the assistant saves a copy of a
    /// course before changing it (#351) — the wait a teacher approving a
    /// change used to see as a frozen window. It names the course and says
    /// why the wait is worth it; the time is said as "a minute" because a
    /// course full of pictures really does take that long.
    static func backingUpFirst(course: String) -> String {
        return "Saving a copy of \(course) first, so this can be undone — a course with lots of "
             + "pictures can take a minute."
    }

    /// Which backup it made, named as the Backups list shows it (ruling 211.23).
    static func backedUpCourse(course: String, to fileName: String) -> String {
        let madeWhen: String = SharedMediaWording.shownInBackups(fileName).when
        return "Backed up \(course). The backup made \(madeWhen) is in Backups, and restoring "
             + "from it puts the whole course back as it is right now."
    }

    /// A section could not be put back, because the backup could not be read.
    /// The backup is named by when it was made (ruling 223.3).
    static func backupCouldNotBeRead(_ fileName: String) -> String {
        return SharedMediaWording.withBackup("The backup of {CODE} made {WHEN} could not be read.", fileName)
    }

    /// What an assistant is told last, once a section is ready for the start
    /// of the year (ruling 223.3).
    static func backedUpFirstThenTheWayBack(_ fileName: String) -> String {
        return "The course was backed up first. After that, \(SharedMediaWording.theBackup(fileName)) is the way back."
    }

    // MARK: - Listing what is here

    /// A working folder with nothing in it yet.
    ///
    /// Says what to do next rather than only what is absent: a Claude Code
    /// session that reads "no courses" and stops has left the teacher exactly
    /// where they were.
    static let noCoursesYet: String =
        "This working folder has no courses in it yet. Add one in Plantoir, and it will appear here."

    // MARK: - Asking for the class dates

    /// The question that stands in front of the schedule sheet.
    ///
    /// The sheet used to open the moment something discovered it needed
    /// dates, ON TOP of the sentence explaining why — so a teacher was handed
    /// a form before they had read the request, and the request was behind it.
    /// A form that arrives unasked is a demand. This makes it an offer, which
    /// is the same courtesy every other write in the window already gets.
    static let mayIAskForYourDates: String = "May I ask you for your class dates?"

    /// The button that says yes to `mayIAskForYourDates` (#987, D9): it was
    /// "Yes". Alerts: "Aim for a one- or two-word title that describes the
    /// result of selecting the button"; "In informational alerts only, you
    /// can use 'OK' for acceptance, avoiding 'Yes' and 'No.'" The result is
    /// the class-dates sheet, so the title ends in an ellipsis (Buttons ▸
    /// macOS: "Append a trailing ellipsis to the title when a push button
    /// opens another window, view, or app."). "Dates" is the noun in a club
    /// too, so one title serves both.
    static let giveDatesButton: String = "Add Dates…"

    /// The button that declines `mayIAskForYourDates` (#987 review): "Not
    /// Now", because the card is an offer Plantoir raised by itself, and
    /// "Not Now" is the title for those (Russell's ruling Q2 on #975;
    /// "Cancel" is for an action the teacher started). It was "Cancel".
    static let declineDatesButton: String = "Not Now"

    /// The same question in the course's own noun (#267). Only the card in
    /// the window says it this way: the sentences that carry the question
    /// back to the model keep `mayIAskForYourDates` as it is.
    static func mayIAskForYourDates(for noun: ClassNoun) -> String {
        if noun == .class {
            return mayIAskForYourDates
        }
        return "May I ask you for your \(noun.singular) dates?"
    }

    // "When are my next classes?" — the answer is the teacher's summary AND,
    // in its "class" form, the model's copy; only the summary takes the
    // course's noun (#267).

    /// Before the first date on file.
    ///
    /// - Parameter day: the first date, written "Tuesday, 2026-09-08".
    /// - Parameter count: how many dates are listed below it.
    static func theSemesterBegins(on day: String, showing count: Int, noun: ClassNoun = .class) -> String {
        let first: String = count == 1 ? "first \(noun.singular) is" : "first \(count) \(noun.plural) are"
        return "The semester begins on \(day). The \(first):"
    }

    /// After the last date on file.
    ///
    /// - Parameter last: the last date, written "Tuesday, 2026-12-15".
    static func allScheduledDatesHaveConcluded(
        count: Int, for place: String, last: String, noun: ClassNoun = .class
    ) -> String {
        return "All \(count) scheduled \(noun.plural) for \(place) have concluded "
             + "(last \(noun.singular) was on \(last))."
    }

    /// The heading over the next few dates.
    static func yourNextUpcoming(count: Int, for place: String, noun: ClassNoun = .class) -> String {
        let upcoming: String = count == 1
            ? "upcoming \(noun.singular)"
            : "\(count) upcoming \(noun.plural)"
        return "Your next \(upcoming) for \(place):"
    }

    /// How the pages sit against the dates.
    static func pagesAcrossTheDates(
        for place: String, pages: Int, dates: Int, spare: Int, noun: ClassNoun = .class
    ) -> String {
        return "\(place) has \(pages) \(noun.singular) \(pages == 1 ? "page" : "pages") across "
             + "\(dates) recorded dates (\(spare) spare)."
    }

    /// No date left for another page.
    static func everyDateIsSpokenFor(noun: ClassNoun = .class) -> String {
        return "Every recorded date is spoken for, so another \(noun.singular) cannot be dated "
             + "until more dates are recorded."
    }

    /// Where the next page would go.
    ///
    /// - Parameter day: written "2026-09-14 (Monday)".
    static func theNextWouldFallOn(_ day: String, noun: ClassNoun = .class) -> String {
        return "The next \(noun.singular) would fall on \(day)."
    }

    // #1027: the Class Dates sheet's own sentences (Meetings ▸ Meeting Dates…
    // in a club), each with a "meeting" twin. The sheet says them in the
    // course's noun; every other caller (a tool result the model reads, the
    // store's refusal to `remember_timetable`) keeps the default, class.

    /// Said in place of the sheet when the course it was opened for is gone.
    static func classDatesCourseMissing(course: String, noun: ClassNoun = .class) -> String {
        return "\(course) could not be found in this working folder, so there is nothing to record "
             + "\(noun.singular) dates against."
    }

    /// A list with no dates in it.
    static func classDatesNoneGiven(place: String, noun: ClassNoun = .class) -> String {
        return "No \(noun.singular) dates were given for \(place), so there is nothing to remember."
    }

    /// A list holding something that is not a date written as 2026-09-08.
    ///
    /// - Parameter offenders: already listed, "2026-13-01 and 2026-14-01".
    static func classDatesNotWrittenAsDates(
        offenders: String, count: Int, place: String, noun: ClassNoun = .class
    ) -> String {
        let subject: String = count == 1 ? "isn’t a date" : "aren’t dates"
        return "\(offenders) \(subject) written as 2026-09-08, so nothing was remembered for \(place). "
             + "A half-remembered timetable would date the wrong \(noun.plural), so the whole list is refused "
             + "— send it again with those corrected."
    }

    /// A remembered timetable on disk that cannot be read whole (ruling
    /// 211.26G): which entry was wrong is the file's business, not said.
    static func classDatesOnFileUnreadable(place: String, noun: ClassNoun = .class) -> String {
        return "The \(noun.singular) dates remembered for \(place) could not be read, so they are being "
             + "ignored. Record the \(noun.singular) dates again."
    }

    /// A list holding a date too far from today to be believed.
    static func classDatesTooFarFromToday(
        offenders: String, count: Int, place: String, noun: ClassNoun = .class
    ) -> String {
        let tooFar: String = count == 1
            ? "is too far from today to be a \(noun.singular) date"
            : "are too far from today to be \(noun.singular) dates"
        let corrected: String = count == 1 ? "that date" : "those dates"
        return "\(offenders) \(tooFar), so nothing was remembered for \(place). "
             + "A half-remembered timetable would date the wrong \(noun.plural), so the whole list is refused "
             + "— send it again with \(corrected) corrected."
    }

    /// The dates could not be written down (ruling 211.25A): what to do,
    /// never the computer's own report, which the activity record keeps.
    static func classDatesCouldNotBeSaved(place: String, noun: ClassNoun = .class) -> String {
        return "The \(noun.singular) dates for \(place) could not be saved. Check that the working folder "
             + "is available, then give them again."
    }

    /// The dates are written down: the title of the alert said when they
    /// went in part way, a complete sentence (the HIG's Alerts page).
    static func classDatesAreRemembered(place: String, noun: ClassNoun = .class) -> String {
        return "The \(noun.singular) dates for \(place) are remembered."
    }

    /// The trail line when a remembered timetable is set aside.
    ///
    /// - Parameter date: the date that could not be one, "2569-09-08".
    static func classDatesSetAside(naming date: String, noun: ClassNoun = .class) -> String {
        return "remembered \(noun.singular) dates set aside: they include \(date), which cannot be a "
             + "\(noun.singular) date, so they will be asked for again"
    }

    /// The proposal, when the same dates from the same place are on file.
    static func classDatesAlreadyRecorded(count: Int, place: String, noun: ClassNoun = .class) -> String {
        return "\(place) already has exactly these \(count) \(noun.singular) dates recorded, "
             + "so nothing would change."
    }

    /// The proposal's first line.
    ///
    /// - Parameters:
    ///   - first: written "2026-09-08 (Tuesday)".
    ///   - last: written the same way.
    static func classDatesToRemember(
        count: Int, place: String, first: String, last: String, noun: ClassNoun = .class
    ) -> String {
        let dates: String = count == 1 ? "date" : "dates"
        return "Remember \(count) \(noun.singular) \(dates) for \(place), from \(first) to \(last)."
    }

    /// Where a list of dates came from: a line of the proposal, and of the
    /// answer that shows a section's dates.
    static func classDatesCameFrom(_ source: String) -> String {
        return "Where they came from: \(source)."
    }

    /// The proposal's line about the dates it would replace.
    ///
    /// - Parameters:
    ///   - count: how many dates are remembered now.
    ///   - recorded: the day they were recorded, "2026-09-01", when it is known.
    ///   - source: where those dates came from.
    static func classDatesReplace(count: Int, recorded: String?, source: String) -> String {
        let dates: String = count == 1 ? "date" : "dates"
        var recordedNote: String = ""
        if let recorded {
            recordedNote = ", recorded \(recorded)"
        }
        return "This replaces the \(count) \(dates) already remembered\(recordedNote) — from \(source)."
    }

    /// A column read with something in it that is not a date.
    ///
    /// - Parameter source: where the column came from, "the pasted dates".
    static func classDatesHalfRead(
        offenders: String, count: Int, from source: String, noun: ClassNoun = .class
    ) -> String {
        let subject: String = count == 1 ? "isn’t a date" : "aren’t dates"
        return "\(offenders) \(subject) Plantoir can read, so nothing was taken from \(source). "
             + "A half-read timetable would date the wrong \(noun.plural), so the whole list is refused "
             + "— fix those and try again. Dates written 2026-09-08 always work."
    }

    // Why the dates are being asked for — the line under the question on the
    // card, and on the sheet. The teacher's alone: none of these is ever part
    // of a tool result, so each has a "meeting" twin (#267).

    /// Asked for when a day's page was looked for and there are no dates.
    static func datesToFindADaysPage(noun: ClassNoun = .class) -> String {
        let taught: String = noun == .class ? "the class taught" : "the \(noun.singular) held"
        return "Finding \(taught) on a given day needs to know which days "
             + "this section meets."
    }

    /// Opened when the teacher offers a revised list.
    ///
    /// - Parameter place: "ICS3U Section 1".
    static func datesToReplace(for place: String, noun: ClassNoun = .class) -> String {
        return "Replacing the \(noun.singular) dates on file for \(place)."
    }

    /// Asked for by the next page.
    static func datesForTheNextPage(noun: ClassNoun = .class) -> String {
        return "Adding the next \(noun.singular) page needs to know which days this section meets."
    }

    /// Asked for by a duplicate.
    static func datesToDuplicate(noun: ClassNoun = .class) -> String {
        return "Duplicating a \(noun.singular) needs to know which days this section meets, "
             + "so the copy can be given a date."
    }

    /// Asked for by a re-date.
    static func datesToReDate(noun: ClassNoun = .class) -> String {
        return "Re-dating a section puts its \(noun.plural) onto the days it meets, so it needs "
             + "those days first."
    }

    /// What the teacher is told after saying no.
    ///
    /// Deliberately does not re-ask or explain again. They declined a
    /// question they had just read; repeating it is how an assistant becomes
    /// something to get past.
    static let datesNotGivenYet: String =
        "Right you are. I will not be able to date new classes until I have them — "
        + "say “I have a revised list of class dates” whenever you would like to give them."

    /// The same answer in the course's own noun (#267). The sentence it tells
    /// a teacher to say is matched in code in both nouns
    /// (`AssistCardCommand.fixedShapes`), so it is never an offer the matcher
    /// does not understand.
    static func datesNotGivenYet(for noun: ClassNoun) -> String {
        if noun == .class {
            return datesNotGivenYet
        }
        return "Right you are. I will not be able to date new \(noun.plural) until I have them — "
             + "say “I have a revised list of \(noun.singular) dates” whenever you would like to give them."
    }

    // MARK: - When the answer did not finish

    /// The engine stopped the assistant part way through its answer, so
    /// whatever it had begun to ask for was thrown away unread — or a finished
    /// answer's arguments could not be read at all, which the teacher cannot
    /// tell apart from the first and is mended the same way. NOT said when a
    /// finished answer wrote nothing: that one has its own sentence,
    /// `answerLeftOutWhatItWasFor` (issue #198), because the advice below is
    /// about the teacher's request and an empty answer is not its fault.
    ///
    /// Three things it has to do, in this order. **Say the answer did not
    /// finish**, because the teacher has just waited for one. **Say that
    /// nothing changed**, which is the fact genuinely in doubt — the same
    /// reasoning as `planWasCancelled`, and the opposite of
    /// `deployWasCancelled`, where the teacher already knew. And **say
    /// something they can act on**: the shape that causes this is a long
    /// list, so "fewer pages at a time" addresses the cause rather than
    /// shrugging politely. The advice is followable because the abandoned
    /// turn is wound out of the conversation as well — a shorter retry sent
    /// with the runaway request still in front of it would meet the same
    /// wall. See `AssistAgent.sayTheAnswerDidNotFinish`.
    ///
    /// **"I haven't changed anything" is true on every path that can reach
    /// this, and it was checked rather than assumed.** A turn only comes back
    /// to the model for another lap when a tool said to
    /// (`AssistToolOutcome.shouldContinue`), and that is true for exactly
    /// three outcomes — `read`, `couldNotRead` and `planned`. Every write
    /// answers `wrote` or `refused`, `read(` is built only by the tools that
    /// read (listing pages, reading a page, explaining publishing, listing
    /// courses, listing curriculum expectations), and a `planned` outcome is
    /// held behind the approval card and never reaches a second lap. So an
    /// answer cut off on a second lap follows a READ, and the sentence stays
    /// true there too.
    ///
    /// Says nothing about why. A teacher cannot act on a limit they cannot
    /// see, and naming it would be exactly the machinery rule 1 keeps out of
    /// the interface.
    static let answerWasCutOff: String =
        "I didn't get to the end of that, so I haven't changed anything. Ask me again — "
        + "a shorter sentence, or fewer pages at a time."

    /// One teacher action asked the model as many times as one may (#689),
    /// so the turn was stopped and taken back out of the conversation.
    ///
    /// Windows' sentence as it had shipped there since its agent was written,
    /// with the fact genuinely in doubt added in `answerWasCutOff`'s order:
    /// **say it did not finish**, **say nothing was changed** — a teacher who
    /// asked to publish needs to know it did not happen, and it is true on
    /// every path that reaches the cap (`AssistAgent.sayItWentRoundWithoutFinishing`
    /// says why) — and **give them something to do**. Names no number and no
    /// limit: a teacher cannot act on a limit they cannot see, and naming it
    /// is the machinery rule 1 keeps out of the interface.
    static let wentRoundWithoutFinishing: String =
        "I've gone round several times without finishing, so nothing was changed. Tell me what "
        + "you'd like me to do next."

    /// A tool was asked for with no course at all — which reaches the runner
    /// only from outside the app, over MCP, where nothing binds a window's own
    /// course onto the call (issue #198).
    ///
    /// Replaces "There is no course called “” in this working folder", which
    /// is false in its own terms (it names a course nobody named) and reads,
    /// relayed to a teacher, as a complaint about what they typed.
    static let noCourseNamed: String = "No course was named, so nothing was done."

    /// A call that named no section, for a course with more than one (#865).
    ///
    /// `sections` is the course's sections as a phrase, "Sections 1 and 2" or
    /// "Sections 1, 2 and 3". Replaces "MPM2D has no Section 0.", which read a
    /// missing argument as the number 0: true, no help, and a complaint about
    /// a section nobody sent.
    static func noSectionNamed(course: String, sections: String) -> String {
        return "No section was named. \(course) has \(sections); say which one."
    }

    /// A call that named no section, for a course that has none (#865).
    static func noSectionNamedAndNoSections(course: String) -> String {
        return "No section was named, and \(course) has no sections."
    }

    /// `add_classes` or its plan with no unit (#865). A missing unit used to
    /// send the call down the "next class" path, which planned one class
    /// after the last one in the section.
    static func addClassesNeedsAUnit(noun: ClassNoun = .class) -> String {
        return "No unit was named. Which unit should the \(noun.singular) pages be added to? "
             + "Give its number, for example 4."
    }

    /// `add_classes` or its plan with no count, or a count below one (#865).
    /// A missing count used to be read as 0, with the same result.
    static func addClassesNeedsACount(noun: ClassNoun = .class) -> String {
        return "No number of \(noun.singular) pages was given. How many should be added?"
    }

    /// A finished answer chose a tool that needs something this window cannot
    /// supply — which pages, which day, which time — and wrote nothing for it,
    /// so nothing was done (issue #198).
    ///
    /// Its own sentence rather than `answerWasCutOff`, whose advice ("a
    /// shorter sentence, or fewer pages") is about the teacher's request. Here
    /// the teacher had named what they meant and the assistant dropped it, so
    /// the sentence owns that — it is the assistant that did not work it out —
    /// and asks for nothing but the same request again. "Nothing was done" is
    /// true for the same reasons as in `answerWasCutOff`: the gate that says
    /// this sits above every tool.
    static let answerLeftOutWhatItWasFor: String =
        "I did not work out which pages, day or time you meant, so nothing was done. "
      + "Please ask me again."

    // MARK: - When the answer was the question again

    /// The assistant's whole reply was the teacher's own sentence, handed
    /// back.
    ///
    /// **Measured, twice over** (issue #215, 2026-09-19). Asked to "hide unit
    /// 4, day 21", the smaller assistant chose no tool and replied with the
    /// sentence it had just been given, date line and all — five phrasings out
    /// of five. Worse: that reply was kept in the conversation, and the model
    /// then copied the pattern it could see. "Unpublish Unit 4, Day 20", a
    /// sentence it gets right every time in a fresh conversation, came
    /// straight back as an echo too. One unrecognised phrase made the window
    /// useless until it was closed and opened again.
    ///
    /// Three things this sentence has to do, and they are the three
    /// `answerWasCutOff` does. **Say it did not follow**, because the teacher
    /// is looking at a reply that said nothing. **Say nothing changed**, which
    /// is the fact genuinely in doubt — and which is true on every path that
    /// can reach here, by the same walk `answerWasCutOff` records: a turn only
    /// comes back for another lap when a tool said to, and no write ever does.
    /// And **say something followable**.
    ///
    /// **Deliberately general, and that is the whole of the second sentence.**
    /// An earlier draft offered three verbs to start with — publish, unpublish
    /// or hide — and named the page. That is wrong advice for most of the
    /// sentences this fires on: the guard catches an echo of ANY request the
    /// model answers with plain words, including a deploy, a request to make
    /// room for a class, and a question about dates, none of which begin with
    /// a verb about publishing or name a page at all. A sentence that will be
    /// believed and is false in a whole class of cases is worse than a vaguer
    /// true one. The working phrasings belong in
    /// `documentation/10-local-ai-assistant.md`, not in a sentence said to
    /// everybody.
    ///
    /// **Never the echoed text.** Handing a teacher their own sentence back is
    /// the fault being fixed; repeating it inside an apology would be the same
    /// fault, politely.
    static let didNotFollowThat: String =
        "I didn't follow that, so I haven't changed anything. Try saying it again in "
        + "different words."

    // MARK: - A request that named another course

    /// The model filled in a COURSE that is not the one this window is for,
    /// and that course is here in the working folder.
    ///
    /// The window is opened for one section of one course, and the section is
    /// simply taken back from whatever the model answered — a fact the app
    /// already knows is not worth asking a model for. The COURSE is not, and
    /// the difference is the whole of this sentence: taking the course back
    /// too means "publish MCV4U's class", typed in an ICS3U window, quietly
    /// succeeding on ICS3U. A failure that reports success is the one failure
    /// a teacher cannot catch, so the request is refused and nothing runs.
    ///
    /// Three things it has to do. **Say which course this window is for**,
    /// because the teacher is looking at one window among several and the
    /// answer is not otherwise in front of them. **Say that nothing was
    /// done** — the fact genuinely in doubt, by the same test
    /// `planWasCancelled` passes and `deployWasCancelled` fails: somebody who
    /// asked for a publish and was refused does not know whether something
    /// happened in the wrong place. "Nothing was DONE" rather than "nothing
    /// was CHANGED", deliberately: the refusal fires on the four reading
    /// tools as well, and "I haven't changed anything" answers a question
    /// nobody asked of "what pages does MCV4U have?". And **say what to do
    /// next**, which is followable here precisely because that course is in
    /// this working folder — see `askedAboutACourseThatIsNotHere` for the
    /// case where it is not, and where this sentence would be a lie.
    ///
    /// Windows refuses the same request today from an inline literal of its
    /// own (`AssistWorkspace.cs`), whose session is locked to one course.
    /// That literal says "Start again from {wanted} in Plantoir", and it is
    /// replaced by this key so the two apps say the same thing about the same
    /// refusal. "Session" and "can't be reached from here" are dropped on the
    /// way across: rule 1, plain words about courses and windows rather than
    /// about how the assistant is wired.
    static func askedAboutAnotherCourse(course: String, otherCourse: String) -> String {
        return "This window is for \(course), so nothing was done for \(otherCourse). "
             + "Open \(otherCourse)'s section in Plantoir and ask me there."
    }

    /// The model filled in a course code that names NO course in this working
    /// folder — a typo, or a code it invented.
    ///
    /// A separate sentence rather than a second use of the one above, because
    /// that one ends by telling the teacher to open the course, and a teacher
    /// cannot open a course that is not there. Advice that cannot be followed
    /// is worse than no advice: it sends somebody looking in the sidebar for
    /// something they will not find.
    ///
    /// **Refused rather than bound to this window**, which is the decision
    /// worth writing down, because binding it is what the old code did and it
    /// looks harmless: a code matching nothing cannot reach another course.
    /// But "publish MCV4U's class" mistyped in an ICS3U window would then
    /// publish an ICS3U class and say it had — the very fault this change
    /// exists to fix, arriving through the one door left open. The measured
    /// cost of refusing instead is negligible: with the real course code
    /// written into the tool descriptions, which is what the app always does,
    /// the model wrote a course that was not this window's **0 times in 686
    /// recorded responses**. Every wrong course value in `research/ai-assist/`
    /// — 19 of them — sits in the one results file whose arms were shown a
    /// PLACEHOLDER code in the schema, and echoed it back.
    static func askedAboutACourseThatIsNotHere(course: String, otherCourse: String) -> String {
        return "There is no course called \(otherCourse) in this working folder, so nothing "
             + "was done. This window is for \(course)."
    }

    // MARK: - A course kept for reference

    /// A deploy was asked for on a course that is kept for reference.
    ///
    /// **The same string the shared Python says**, pinned against
    /// `contracts/shared-rules.json` → `referenceCourses.refusal.sentence` by
    /// a test on each side — because the launchers and `deploy.py` have to say
    /// it too, and `scripts/contracts.py` can read that file and not
    /// `assist-wording.json`. A teacher who is refused at the button and again
    /// at the Terminal must not read two different explanations of one rule.
    ///
    /// `course` is the code a TEACHER reads — `ICS3U`, never the folder name.
    ///
    /// **It does not tell them to copy anything**, and that was decided
    /// rather than overlooked. It stayed decided when Plantoir gained "Copy a
    /// Page from This Course…" (issue #207, same release): this is a refusal
    /// about DEPLOYING, the way out it names is the course they are actually
    /// teaching, and a refusal that advertises an unrelated feature is one a
    /// teacher has to read twice. The menu item is on the course's own row,
    /// where they will meet it.
    static func deployRefusedForAReferenceCourse(course: String) -> String {
        return "\(course) is kept for reference, so it is never deployed. "
             + "Deploy the course you are teaching instead."
    }

    /// The model named a course that is kept for reference.
    ///
    /// A third sentence rather than a second use of `askedAboutAnotherCourse`,
    /// which ends "Open that course's section in Plantoir and ask me there."
    /// — advice that cannot be followed here, because the assistant is not
    /// offered on a reference course at all.
    static func askedAboutAReferenceCourse(course: String, otherCourse: String) -> String {
        return "\(otherCourse) is kept for reference, so I can't work in it. "
             + "This window is for \(course)."
    }

    // MARK: - What a page links to (#167)

    /// The first line of the answer to "what does <page> link to?" — the list
    /// of the pages it links to follows it, one to a line.
    ///
    /// Answered in code and never by the model, so this is the whole reply a
    /// teacher reads. `page` is the name the sidebar shows, never a file name.
    static func pageLinksTo(page: String) -> String {
        return "“\(page)” links to:"
    }

    /// The same question, about a page with no links on it.
    static func pageLinksToNothing(page: String) -> String {
        return "“\(page)” doesn’t link to any other page."
    }

    /// Written after a linked page students cannot see yet.
    ///
    /// No placeholder, so the scenario that pins it can name it. "Draft" is
    /// the word the window already uses for a page that is not published.
    static let linkedPageIsADraft: String = "hidden, so students can’t open it yet"

    /// Written after a link that reaches no page at all — the link as the
    /// teacher wrote it goes in front, so they can find it on the page.
    static let linkedPageIsMissing: String = "no page is called this, so the link leads nowhere"

    /// No page in the section is called what the teacher asked about.
    ///
    /// This sentence goes straight to the teacher, so it names nothing of the
    /// machinery and says what they can do instead.
    static func noPageCalled(page: String, course: String, section: String) -> String {
        return "No page in \(course) Section \(section) is called “\(page)”. "
             + "Check the name as the sidebar shows it and ask again."
    }

    /// Two or more names, none of which is a page in the section (#197).
    ///
    /// `pages` is already rendered, "“a” or “b”" — see
    /// `AssistPublishPlan.listingEither`. Said to the teacher, so it names
    /// nothing of the machinery, the same as `noPageCalled` beside it.
    static func noPagesCalled(pages: String, course: String, section: String) -> String {
        return "No page in \(course) Section \(section) is called \(pages). "
             + "Check the names as the sidebar shows them and ask again."
    }

    /// A publish whose page list was only a word meaning every page — "all",
    /// "everything" — and no dates (#197).
    ///
    /// Measured on the smaller assistant: after listing a section's pages,
    /// "Publish all of those." came back as `"pages": "all"` three times in
    /// three on one real course, and this app used to answer that with
    /// "Nothing needed changing." — success, about a request that did
    /// nothing. `example` is something they can type next, built from the
    /// section's own pages ("Publish Unit 3"). In a Unit course that sentence
    /// is matched in code, so following the advice never reaches the model;
    /// a Module or numbered course's example ("Publish Module 2", "Publish
    /// Week 1") is read by the model, because the frames are term-blind.
    static func everyPageIsNotAPageToPublish(example: String) -> String {
        return "Nothing was published, because I need to know which pages. "
             + "Say which ones — for example “\(example)”."
    }

    /// The same, for hiding. "Hidden", the window's own word since #215.
    static func everyPageIsNotAPageToHide(example: String) -> String {
        return "Nothing was hidden, because I need to know which pages. "
             + "Say which ones — for example “\(example)”."
    }

    /// More than one page goes by the name the teacher asked about — two
    /// folders' landing pages called the same thing, say. The pages follow,
    /// one to a line, by where they are; the app does not choose between them.
    static func morePagesThanOneAreCalled(page: String, course: String, section: String) -> String {
        return "More than one page in \(course) Section \(section) is called “\(page)”, so I "
             + "haven’t chosen one. Ask again using the name at the end of one of these:"
    }

    /// The page was found and could not be opened.
    static func pageCouldNotBeRead(page: String) -> String {
        return "“\(page)” could not be opened, so I can’t say what it links to."
    }

    // MARK: - The How I Teach page (#209)

    // Said by the three MCP-only tools that read and write a course's How I
    // Teach page, and by publishing when a teacher names it. Agent-facing
    // unless marked (T): the teacher reads it, relayed or on screen. The rule
    // they serve is `contracts/shared-rules.json` → `howITeachPage`. FIRST
    // DRAFTS for Russell's wording pass.

    /// The page, as `read_how_i_teach` hands it over: a header naming the
    /// course and what to do with it, then the teacher's words.
    static func howITeachRead(course: String, text: String) -> String {
        return "Here is the How I Teach page for \(course): the teacher's own account of how this course "
             + "is taught. Keep to it in anything you draft or revise for \(course). It is never put on "
             + "the website.\n\n" + text
    }

    /// There is no page yet. States the exact name and place, so an agent
    /// relaying it sets the teacher up to write one that is kept private — a
    /// page with any other name is published (#209 plan review, item 8).
    static func howITeachMissing(course: String) -> String {
        return "\(course) has no How I Teach page yet. It would be a page named exactly “How I Teach”, "
             + "at the top of the \(course) course folder beside its other pages — only a page with "
             + "exactly that name, in exactly that place, is kept off the website. The teacher can write "
             + "it there in Obsidian, or you can offer to draft one."
    }

    /// The page is there and has nothing written in it (#329) — Course
    /// Settings' "Create and Open" makes exactly that. Said so an agent does
    /// not read an empty page as the teacher's account, and knows it may
    /// offer a draft without replacing anything.
    static func howITeachEmpty(course: String) -> String {
        return "\(course)’s How I Teach page has been started but has nothing written in it yet, so "
             + "there is nothing to keep to. The teacher can write it in Obsidian, or you can offer to "
             + "draft one; saving a draft fills the empty page, and needs no replacing mark."
    }

    /// How to offer, and draft, a page: the product decision in prose.
    ///
    /// Names no teaching approach on purpose. Whatever lean the ready-made
    /// courses have should be FOUND in the pages, not asserted by Plantoir
    /// about a teacher who may have rewritten every one of them.
    static let howITeachDraftingBrief: String =
        "If you offer to draft it: offer first, and draft only if the teacher says yes. Before drafting, "
      + "read the course's own pages with the plantoir tools — the section's landing page, class pages "
      + "from at least two different units, and a few of its warm-ups, tasks and discussions where "
      + "there are any; if a course kept for reference has the same code, read that too. Write in the "
      + "teacher's own first person. Say what the pages SHOW — how a class is shaped, whether ideas are "
      + "explored before they are named, how practice and feedback work, the kinds of page that keep "
      + "coming back and what each is for, and how the pages speak to students — and never invent "
      + "what they do not show. Aim for 200 to 500 words. Show the teacher the whole draft and change "
      + "it until they agree. Then save it with plan_write_how_i_teach and write_how_i_teach, never "
      + "with your own file tools, so it is kept off the website, backed up first and can be undone."

    /// The page is longer than one answer carries.
    static func howITeachCutShort(course: String, path: String) -> String {
        return "The How I Teach page for \(course) is longer than one answer can carry, so it stops "
             + "here. The rest is in \(path) — read it with your own tools."
    }

    /// The plan for a NEW page.
    static func howITeachPlanCreates(course: String, path: String) -> String {
        return "This would save a new How I Teach page for \(course) at \(path), set so it is never put "
             + "on the website. Show the teacher the whole text and wait for them to agree before "
             + "calling write_how_i_teach."
    }

    /// The plan for REPLACING the page the teacher has. The mark is what the
    /// write must be handed (`howITeachPage.tools.replacingIsAMarkNotABoolean`).
    static func howITeachPlanReplaces(course: String, path: String, words: String,
                                      changed: String, mark: String) -> String {
        return "\(course) already has a How I Teach page, at \(path) (\(words) words, last changed "
             + "\(changed)). Saving would REPLACE what it says; any settings at its top are kept. Show "
             + "the teacher the whole new text, tell them it replaces the page they have, and only if "
             + "they agree call write_how_i_teach with replacing: “\(mark)”."
    }

    /// Refused: a page is there, and nothing said it may be replaced.
    static func howITeachAlreadyWritten(course: String) -> String {
        return "Nothing was saved: \(course) already has a How I Teach page, and a teacher's own page is "
             + "never replaced without their agreement. Use plan_write_how_i_teach, show the teacher what "
             + "it says, and pass the mark it gives as replacing only if they agree to replace their page."
    }

    /// Refused: the page is not the one that was planned.
    static func howITeachChangedSincePlanned(course: String) -> String {
        return "Nothing was saved: the How I Teach page for \(course) is not the one that was planned — "
             + "it has changed since, or that is not its mark. Plan again with plan_write_how_i_teach "
             + "and show the teacher before replacing it."
    }

    /// Refused: no words.
    static let howITeachNeedsWords: String =
        "Nothing was saved: the page's text is empty. Pass the words of the page as text."

    /// Refused: too long.
    static let howITeachTooLong: String =
        "Nothing was saved: that is longer than a How I Teach page can be (\(HowITeachPage.mostCharacters) "
      + "characters). Make it shorter and show the teacher again."

    /// Refused: the text opens with a settings block.
    static let howITeachCarriesNoSettings: String =
        "Nothing was saved: pass the page's words only, without a --- settings block at the top. "
      + "Plantoir writes the page's settings itself."

    /// The answer when another program saved the page in the same instant
    /// (#1068, page four, place 7), in place of `howITeachSaved`.
    static let howITeachAnotherChange: String = "Another change reached the How I Teach page as it was saved. "
        + "The page holds the new text. The likely cause is Obsidian, or a sync service. "
        + "Open the page in Obsidian to check it."

    /// Follows `howITeachAnotherChange` when the two versions differ.
    static func howITeachOtherVersionKept(kept name: String) -> String {
        return "The other version is kept beside it as \(name)."
    }

    /// (T) Saved.
    static func howITeachSaved(course: String) -> String {
        return "Saved the How I Teach page for \(course). It’s in the course folder beside your other "
             + "pages, so you can change it in Obsidian any time. It’s never put on your website."
    }

    /// The one sentence an assistant says for the #333 finding when the
    /// build has written a links checklist offer the teacher has not yet
    /// answered (#379): a line on the section's page offers to publish them (#991),
    /// so the list of pairs is not read out.
    static func linksIntoHiddenPagesWillBeOffered(course: String, section: String) -> String {
        return "Some links on pages students can see lead to pages that are still hidden. "
             + "A line on \(course) Section \(section)'s page offers to publish them."
    }

    /// (T) Asked to publish or hide the page by name. The local window can
    /// show this, with no routing change: the model still picks
    /// `publish_pages`, and the refusal is in the tool.
    static func howITeachIsNeverPublished(course: String) -> String {
        return "The How I Teach page for \(course) is never put on the website — it is for you and your "
             + "assistant. To share something like it with students, make a page with a different name."
    }

    /// The outside surface's back-up tool, as the instructions name it
    /// (#899 M9): `AssistToolRunner.mcpTools` lists it.
    static let backUpToolName: String = "back_up_course"

    /// Said once in the MCP server's instructions, in every folder (#899 M9,
    /// Round 27 number 5): an outside assistant's changes are not on
    /// Edit ▸ Undo, so a backup is its way back beside its own
    /// `undo_last_change`.
    static let backUpBeforeTheFirstChange: String =
        "Before the first change you make to a course in this conversation, back up that course with "
        + backUpToolName + "."

    /// The first paragraph of the MCP server's instructions, the same words
    /// as on Windows (#1243, ruling 347): `contracts/app-rules.json` →
    /// `outsideAgents.toolInstructionsOnEditingPages`. Back up first, edit a
    /// page's file to change its words, and use the tools for the backup and
    /// everything else.
    static let editingPagesAndBackingUp: String =
        backUpBeforeTheFirstChange
        + " To change the words on a page, edit the page's file yourself. Do not look for a plantoir tool that does it. "
        + "Use the plantoir tools for the backup and for everything else to do with a course."

    /// The MCP session briefing's paragraph (mac only —
    /// `howITeachPage.briefingInInstructions`), naming each live course whose
    /// page exists.
    static func howITeachBriefing(courses: [String]) -> String {
        var lines: [String] = []
        lines.append(
            "These courses have a How I Teach page — the teacher's own account of how the course is "
            + "taught. Read it with read_how_i_teach before drafting or revising anything in that "
            + "course, and keep to it:"
        )
        for course in courses {
            lines.append("  \(course)")
        }
        return lines.joined(separator: "\n")
    }

    /// `list_courses`' line for a course, to an MCP client only
    /// (`howITeachPage.listCoursesLine`).
    static let howITeachListedAsWritten: String = "  How I Teach page: yes"
    static let howITeachListedAsNotWritten: String = "  How I Teach page: not written yet"

    // MARK: - Curriculum connections (#1070)

    /// Asked to add expectations to a class page, or to plan it (ruling 145,
    /// word for word; `shared-rules.json` →
    /// `curriculumRules.connectionForms.assistant.onAClassPage`). The same in
    /// a club: it has one wording.
    static let curriculumConnectionsGoOnActivities: String =
        "Curriculum connections go on the activities a class page links to, not on the class page itself, "
        + "so nothing was added."

    // MARK: - Shared fragments

    /// One phrasing for "go and look at what happened", because it was two:
    /// the same failure said "in that section's console in Plantoir" from one
    /// function and "in that section's window in Plantoir" from another,
    /// depending only on whether a window happened to be open. The window is
    /// the thing a teacher opens; the console is a part of it.
    static let whereTheOutputIs: String = "The output is in that section's window in Plantoir."

    /// The last words of make-room's answer, after what it says of the new
    /// pages (ruling 221.8), whether or not other classes moved.
    static let lookTheSectionOverBeforePublishing: String =
        "Look the section over in Plantoir before you deploy."

    /// The model answered with neither a tool nor anything to say.
    static let nothingToDo: String = "I am not sure what to do with that."

    // MARK: - An outside assistant's session holding its course (#458, #783)
    //
    // **Each sentence names the assistant that is working on the course**
    // (Russell, #783, 2026-11-13: "Let's name the assistant (Codex, Claude,
    // or GitHub Copilot)", reversing the same day's "name none", which read
    // as Plantoir's own assistant window and no longer told the teacher where
    // to look). The name comes through ONE slot, `assistant`, filled by
    // `outsideAssistantNamed(_:)` from what the hold records: the door writes
    // its key into the server's environment (`AssistMCPServer
    // .doorAssistantVariable`), and the server writes it as the `assist`
    // lease's fifth line (`contracts/file-formats.json` → `workLease.lines`).
    // A hold that carries no name (an older Plantoir, or Windows before it
    // writes one) lists all three, which is still true. From #458 until #783
    // these sentences said "Claude or Codex"; the shape and voice are kept.
    // The key names keep "Claude" because Windows reads them from
    // `contracts/assist-wording.json` by name.

    /// The name each outside door's assistant goes by in these sentences,
    /// by door key: the names in the menus, without the ellipsis.
    static let outsideAssistantNames: [(key: String, name: String)] = [
        (key: "claude", name: "Claude"),
        (key: "codex", name: "Codex"),
        (key: "copilot", name: "GitHub Copilot"),
    ]

    /// What fills the slot when the hold cannot say which assistant it is.
    static let anyOutsideAssistant: String = "Claude, Codex or GitHub Copilot"

    /// The slot's words for the assistants holding a course, from the keys
    /// their holds record (nil, or a key no door has, for a hold that names
    /// none). One known name when every hold names the same one; the known
    /// names in menu order joined with "or" when holds name different ones;
    /// all three when any hold names none, or there is no hold to read.
    ///
    /// Each key is read as `outsideAssistantName(forKey:)` reads it (trimmed,
    /// any case), and the function cannot trap whatever it is given: until
    /// the second fix round of #783 it stored the key unread, so " Copilot "
    /// matched no name and an empty list's `removeLast()` crashed (measured
    /// with a copy under swiftc, exit 133).
    static func outsideAssistantNamed(_ keys: [String?]) -> String {
        var seen: Set<String> = []
        for key in keys {
            guard let key, outsideAssistantName(forKey: key) != nil else {
                return anyOutsideAssistant
            }
            seen.insert(key.trimmingCharacters(in: .whitespacesAndNewlines).lowercased())
        }
        var names: [String] = []
        for entry in outsideAssistantNames where seen.contains(entry.key) {
            names.append(entry.name)
        }
        if names.isEmpty {
            return anyOutsideAssistant
        }
        if names.count == 1 {
            return names[0]
        }
        var leading: [String] = names
        let last: String = leading.removeLast()
        return leading.joined(separator: ", ") + " or " + last
    }

    /// The name for one door key, or nil for a key no door has.
    static func outsideAssistantName(forKey key: String) -> String? {
        let wanted: String = key.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        for entry in outsideAssistantNames where entry.key == wanted {
            return entry.name
        }
        return nil
    }

    /// Under the greyed items while an outside door's session is open on this
    /// course: the Revise items, Rename Course and Add Section….
    /// Menu-length, in the shape of `CourseActivity.busyDescription`'s lines.
    /// Key `availableOnceYouFinishRevisingWithClaude`.
    static func availableOnceYouFinishRevising(with assistant: String) -> String {
        return "Available once you finish revising with \(assistant)"
    }

    /// The title of the alert a Revise item gives when it is clicked while a
    /// session from an outside door is open on the course — the click-time
    /// re-check behind the greyed menu, since a session can start between the
    /// menu opening and the click. Windows' title for its own second-session refusal.
    static func courseIsAlreadyBeingRevised(course: String) -> String {
        return "\(course) is already being revised."
    }

    /// The message under `courseIsAlreadyBeingRevised`. Key
    /// `finishTheClaudeSessionFirst`.
    static func finishTheSessionFirst(assistant: String) -> String {
        return "A \(assistant) session is working on this course already. Finish that session, then start again here."
    }

    /// What Rename Course, Restore and Add Section say when they are asked
    /// for while a session from an outside door is open on the course — the
    /// click-time check behind the greyed menu item. `then` is the act, in a teacher's
    /// words: "rename", "restore", "add the section". Keys
    /// `claudeIsRevisingTheCourseRename`, `…Restore`, `…AddSection`.
    static func sessionIsRevisingTheCourse(course: String, then act: String, assistant: String) -> String {
        return "A \(assistant) session is working on \(course) right now. Finish that session, then \(act)."
    }

    /// The delete-several confirmation's sentence for backups a session from
    /// an outside door, still open on a course, made — and which are therefore kept.
    /// `count` is how many of the chosen backups that session holds. Keys
    /// `backupKeptForAClaudeSession`, `backupsKeptForAClaudeSession`.
    static func backupsKeptForASession(course: String, count: Int, assistant: String) -> String {
        if count == 1 {
            return "One of these is kept: a \(assistant) session still open on \(course) made it."
        }
        return "\(count) of these are kept: a \(assistant) session still open on \(course) made them."
    }

    /// What a delete that kept an outside session's backup tells the teacher
    /// afterwards, and what the single "Delete Backup…" says at once. Keys
    /// `finishTheClaudeSessionToDeleteItsBackup`, `…Backups`.
    static func finishTheSessionToDeleteItsBackup(course: String, count: Int, assistant: String) -> String {
        if count == 1 {
            return "Finish the \(assistant) session working on \(course) first. It made this backup, so it was kept."
        }
        return "Finish the \(assistant) session working on \(course) first. It made these backups, so they were kept."
    }

    // MARK: - The Section menu (#457 batch B)
    //
    // The assistant's own functions, reached from Section ▸ Publish Pages…,
    // Hide Pages…, Publish Class for a Date…, Rebuild Preview, Undo Last
    // Change, Add Class… (Add Next Class until #897), Re-date Classes… and
    // Make Room for Classes… —
    // the same tool code, called with a call built in code and never through
    // a model (`AssistToolRunner.Surface.menu`). What a teacher reads there is
    // not a conversation: nobody said "undo that", there is no "me" to ask
    // again, and the way out of a change is a menu item. So each sentence the
    // eight tools can say in the first person, or about asking, has a twin
    // here, ending `FromTheMenu`, chosen by the runner's surface. The
    // conversation's own sentences are unchanged, and so is every byte the
    // model is shown. The list of which sentences were twinned, and which
    // were kept as they are and why, is in documentation/10 → "The Section
    // menu, a third client".

    /// Make Room for Classes… could not finish changing some pages.
    static func pagesAChangeCouldNotFinishFromTheMenu(_ listing: String, count: Int) -> String {
        if count == 1 {
            return "\(listing) could not be finished, so look it over in Obsidian before it goes on your website."
        }
        return "\(listing) could not be finished, so look them over in Obsidian before they go on your website."
    }

    /// The section changed while its copy was being saved (#351), so the
    /// plan no longer fits and nothing was written.
    static func changedWhileSavingACopyFromTheMenu(course: String, section: String) -> String {
        return "Nothing was changed: \(course) Section \(section) changed while a copy of it was being "
             + "saved, so the plan no longer fits. Choose the menu item again to see it as things are now."
    }

    /// Pages whose settings could not be added to, so they were left as they are.
    static func pagesWhoseSettingsCannotBeAddedToFromTheMenu(_ listing: String, count: Int) -> String {
        if count == 1 {
            return "The settings at the top of \(listing) are written in a way Plantoir cannot add to, "
                 + "so that page stays exactly as it is. Open it in Obsidian to set it there."
        }
        return "The settings at the top of \(listing) are written in a way Plantoir cannot add to, "
             + "so those pages stay exactly as they are. Open them in Obsidian to set them there."
    }

    /// Pages a re-date could not give their new date.
    static func pagesWhoseNewDateCouldNotBeSetFromTheMenu(_ listing: String, count: Int) -> String {
        if count == 1 {
            return "The new date could not be set on \(listing): the settings at the top of it are "
                 + "written in a way Plantoir cannot add to. Open it in Obsidian to set the date there."
        }
        return "The new dates could not be set on \(listing): the settings at the top of them are "
             + "written in a way Plantoir cannot add to. Open them in Obsidian to set the dates there."
    }

    /// A page the list offered is not there any more — renamed, moved or
    /// removed in Obsidian between the list and the press.
    static func noPageCalledFromTheMenu(page: String, course: String, section: String) -> String {
        return "“\(page)” is no longer in \(course) Section \(section) — it may have been renamed or "
             + "moved since the list was shown. Choose the menu item again to see the pages as they are now."
    }

    /// The same, for two or more pages.
    static func noPagesCalledFromTheMenu(pages: String, course: String, section: String) -> String {
        return "\(pages) are no longer in \(course) Section \(section) — they may have been renamed or "
             + "moved since the list was shown. Choose the menu item again to see the pages as they are now."
    }

    /// Publish Class for a Date… on a day no class is dated.
    static func noClassOnFromTheMenu(day: String, course: String, section: String, noun: ClassNoun = .class) -> String {
        return "No \(noun.singular) in \(course) Section \(section) is dated \(day). Choose another day, "
             + "or publish the page by its name with Section ▸ Publish Pages…."
    }

    /// Rebuild Preview while a copy of the course is being saved.
    static func courseIsBeingCopiedFromTheMenu(course: String) -> String {
        return "A copy of \(course) is being saved in Plantoir. Wait for that to finish, then try again."
    }

    /// A publish or hide that stopped part way, from the menu: the copy made
    /// just before it is the way back (one per menu change, #457's ruling).
    static let restoreFromBackupPutsItBack: String =
        "A copy of the course from just before this change is in its Backups — Course ▸ Restore "
        + "from Backup… puts it back."

    /// Why Make Room for Classes… opens the class dates first.
    static func datesToMakeRoom(noun: ClassNoun = .class) -> String {
        return "Making room for a \(noun.singular) moves later \(noun.plural) onto the days this "
             + "section meets, so it needs those days first."
    }

    // The sheets' own words. A sheet's title is sentence case, as every
    // sheet's is since #457's HIG sweep; menu items and buttons are title case.

    static func menuPublishPagesTitle(course: String, section: String) -> String {
        return "Publish pages in \(course) Section \(section)"
    }

    static func menuHidePagesTitle(course: String, section: String) -> String {
        return "Hide pages in \(course) Section \(section)"
    }

    static func menuPublishClassTitle(course: String, section: String, noun: ClassNoun = .class) -> String {
        return "Publish a \(noun.singular) in \(course) Section \(section)"
    }

    static func menuReDateTitle(course: String, section: String, noun: ClassNoun = .class) -> String {
        return "Re-date the \(noun.plural) in \(course) Section \(section)"
    }

    static func menuMakeRoomTitle(course: String, section: String, noun: ClassNoun = .class) -> String {
        return "Make room for \(noun.plural) in \(course) Section \(section)"
    }

    static func menuPickPagesToPublish(noun: ClassNoun = .class) -> String {
        return "Tick the pages to publish. The pages they link to are published with them, as far as the next "
             + "\(noun.singular)."
    }

    static let menuPickPagesToHide: String =
        "Tick the pages to hide. Pages only they link to are hidden with them."

    static func menuNoHiddenPages(course: String, section: String) -> String {
        return "Every page in \(course) Section \(section) is already published."
    }

    static func menuNoVisiblePages(course: String, section: String) -> String {
        return "No page in \(course) Section \(section) is published."
    }

    static func menuPickClassDay(noun: ClassNoun = .class) -> String {
        return "Choose the day of the \(noun.singular) to publish. It is published with the pages it links to."
    }

    static func menuMakeRoomAt(noun: ClassNoun = .class) -> String {
        return "Choose the \(noun.singular) a new one goes in front of, and how many to make room for. "
             + "That \(noun.singular) and every later one move along to make room."
    }

    static let menuFindAPage: String = "Find a page"

    /// The tree of checkboxes in Publish Pages… and Hide Pages… (#900): the
    /// group for the class pages outside any unit ("Field Trip"), after the
    /// units. A club's twin says meetings.
    static func menuPageGroupOtherClasses(noun: ClassNoun = .class) -> String {
        switch noun {
        case .class:
            return "Other classes"
        case .meeting:
            return "Other meetings"
        }
    }

    /// The one group for every class page of a numbered course, which has no
    /// units (#900): a club's "Week 3".
    static func menuPageGroupAllClasses(noun: ClassNoun = .class) -> String {
        switch noun {
        case .class:
            return "All classes"
        case .meeting:
            return "All meetings"
        }
    }

    /// A group's count in the tree of checkboxes (#900), shown in the
    /// group's row, in the Date column, where VoiceOver reads it with the
    /// row: "5 of 12 ticked", over every page under the group, shown or
    /// hidden by the search. The box itself says on, off or mixed.
    static func menuPageGroupTickedCount(ticked: Int, of total: Int) -> String {
        return "\(ticked) of \(total) ticked"
    }

    /// Under the tree when the search hides ticked pages (#900): they stay
    /// ticked and Continue takes them along, as it did before the tree. The
    /// one sentence is shown in Publish Pages… and in Hide Pages…, so it
    /// says "ticked" and never "includes", which is the word the app uses
    /// for publishing (#694; the Fable sweep's first text item).
    static func menuTickedButNotShown(count: Int) -> String {
        if count == 1 {
            return "1 ticked page is not shown by the search. It is still ticked."
        }
        return "\(count) ticked pages are not shown by the search. They are still ticked."
    }

    /// The picker's and the later-classes list's third column (#608): a
    /// class's day, as `laterClassesDay` says it. The Page and Folder
    /// columns are the plan table's own (`menuPlanPageColumn`,
    /// `menuPlanFolderColumn`), so the two steps of one flow read alike.
    static let menuPickDateColumn: String = "Date"

    static let menuContinueButton: String = "Continue"
    static let menuPublishButton: String = "Publish"
    static let menuHideButton: String = "Hide"
    static let menuReDateButton: String = "Re-date"
    static let menuMakeRoomButton: String = "Make Room"
    static let menuCancelButton: String = "Cancel"
    static let menuDoneButton: String = "OK"

    /// While the sheet waits on the change: a copy of the course comes first.
    static func menuSavingACopy(course: String) -> String {
        return "Saving a copy of \(course) first…"
    }

    static let menuWorking: String = "Working…"

    /// Titles for the answer to Rebuild Preview and Add Next Class, which
    /// have no sheet of their own.
    static let menuRebuildPreviewTitle: String = "Rebuild preview"
    static func menuAddNextClassTitle(noun: ClassNoun = .class) -> String {
        return "Add next \(noun.singular)"
    }

    // #897: what only the built-in assistant's window could do before,
    // in the menu's voice. The window's own sentences are unchanged.

    /// Classes ▸ Add Class…'s sheet: its title, the question, and one
    /// line per way (`SubjectMenuRules.AddClassWay`), in the sheet's order.
    static func menuAddClassTitle(course: String, section: String, noun: ClassNoun = .class) -> String {
        return "Add a \(noun.singular) to \(course) Section \(section)"
    }

    static func menuHowToAddAClass(noun: ClassNoun = .class) -> String {
        return "How should the new \(noun.singular) be added? It is dated for this section's next "
             + "\(noun.singular) day and starts hidden."
    }

    /// The first way: what Add Next Class did. In a numbered course (a club)
    /// there are no units, and the line says only "the next". `unit` is the
    /// course's own word, as a teacher reads it in a sentence ("module" in a
    /// course that calls its units modules; #897a review, finding 10).
    static func menuAddClassNextInThisUnit(
        noun: ClassNoun = .class, unit: String = "unit", numbered: Bool = false
    ) -> String {
        if numbered {
            return "As the next \(noun.singular)"
        }
        return "As the next \(noun.singular) in the \(unit) under way"
    }

    /// The second way: Unit 5, Day 1 after Unit 4, in the course's word.
    static func menuAddClassInANewUnit(noun: ClassNoun = .class, unit: String = "unit") -> String {
        return "In a new \(unit), as its first \(noun.singular)"
    }

    /// Under the ways: why one is greyed, in a sentence a teacher can act on
    /// (`SubjectMenuRules.AddClassGreyedBecause`, #897a review, finding 1).
    static func menuAddClassGreyedNoUnits(noun: ClassNoun = .class) -> String {
        return "This course numbers its \(noun.plural) one after another, without units, so there is "
             + "no new unit to start."
    }

    static func menuAddClassGreyedNothingToCopy(noun: ClassNoun = .class) -> String {
        return "This section has no \(noun.singular) pages yet, so there is nothing to copy."
    }

    /// The rename's line names only the ways the rename holds back
    /// (`SubjectMenuRules.AddClassReasonLine`): a way greyed for another
    /// reason is not promised back by finishing it (the fix review's
    /// finding 1). In a numbered course the word renamed is the pages' own
    /// name, so the line says that, and only a copy can be held back there.
    static func menuAddClassGreyedRenameUnfinished(
        noun: ClassNoun = .class, unit: String = "unit", newUnit: Bool = true, copy: Bool = true,
        numbered: Bool = false
    ) -> String {
        var what: String = "a copy"
        if newUnit && copy {
            what = "a new \(unit) or a copy"
        } else if newUnit {
            what = "a new \(unit)"
        }
        if numbered {
            return "A rename of what this course calls its \(noun.plural) stopped part way, so some are "
                 + "named the old way and some the new. Finish the rename in the course's settings to add "
                 + "\(what)."
        }
        return "A rename of what this course calls a \(unit) stopped part way, so some \(noun.plural) "
             + "are named the old way. Finish the rename in the course's settings to add \(what)."
    }

    /// A copy asked for after the section's class dates went missing. It
    /// names the item where the menu bar has it: Classes ▸ Class Dates… in
    /// a course, and Meetings ▸ Meeting Dates… in a club, whose menu and
    /// items say meeting (Russell's rulings on #990 and #1027, 2026-11-20:
    /// "no sentence a club's teacher reads says 'class'"). The path comes
    /// from the layout, so it moves when the item does.
    static func menuNeedsClassDatesFirst(noun: ClassNoun = .class) -> String {
        return "This section has no \(noun.singular) dates on file, so nothing was copied. Add them with "
             + "\(classDatesPath(noun: noun)), then try again."
    }

    /// Where Class Dates… is, as the course's menu bar titles it:
    /// "Classes ▸ Class Dates…", or "Meetings ▸ Meeting Dates…" in a club.
    static func classDatesPath(noun: ClassNoun) -> String {
        let title: String = SubjectMenuLayout.titleSayingTheNoun(of: .classDates, noun: noun) ?? "Class Dates…"
        return SubjectMenuLayout.path(of: .classDates, titled: title, noun: noun)
    }

    /// The third way: a copy of one of this section's classes.
    static func menuAddClassAsACopy(noun: ClassNoun = .class) -> String {
        return "As a copy of a \(noun.singular) in this section"
    }

    static func menuPickClassToDuplicate(noun: ClassNoun = .class) -> String {
        return "Choose the \(noun.singular) to copy. The copy becomes the next \(noun.singular), dated for "
             + "this section's next \(noun.singular) day, and starts hidden. Nothing else moves."
    }

    /// The default button for a way that adds at once (a new unit).
    static let menuAddButton: String = "Add"

    static let menuDuplicateButton: String = "Duplicate"

    /// The finished sheet: the copy's name, its date, and that it is hidden
    /// (the plan review's amendment 7: `duplicated` alone says neither).
    static func duplicatedFromTheMenu(page: String, as copy: String, on date: String) -> String {
        return "Duplicated “\(page)” as “\(copy)”, dated \(date). The copy is hidden: write it, then "
             + "publish it when it is ready."
    }

    /// The copy's visibility could not be read back as hidden, so nothing
    /// was written: the menu writes the copy only once it reads hidden.
    static func theCopyCouldNotBeMadeHiddenFromTheMenu(page: String) -> String {
        return "“\(page)” was not copied, and nothing was written: the copy could not be made certainly "
             + "hidden, and a lesson students can already see must not turn up somewhere new where they "
             + "can read it. The settings at the top of “\(page)” are written in a way Plantoir cannot "
             + "read for certain; open it in Obsidian to look."
    }

    /// The page the copy would become is already there.
    static func menuTheNextPageIsAlreadyThere(page: String) -> String {
        return "A page called “\(page)” is already where the copy would go, so nothing was copied. "
             + "A page is never written over."
    }

    /// A unit-word rename stopped part way: Add Class… waits for it. Said
    /// the same way in every course, a numbered one (a club) included, whose
    /// renamed word is the pages' own name and never a unit (the Fable
    /// sweep's finding 5): the names given to the pages is true of both.
    static func menuUnitWordRenameUnfinished(noun: ClassNoun = .class) -> String {
        return "A rename of the names this course gives its \(noun.plural) stopped part way, so some are "
             + "named the old way and some the new. Nothing was changed. Finish the rename in the "
             + "course's settings, then choose this again."
    }

    // #897 piece B: Classes ▸ Roll Over…, the rollover the
    // built-in assistant's window asks about in words, in the menu's voice.
    // The window's own sentences are unchanged.

    static func menuRollOverTitle(course: String, section: String) -> String {
        return "Roll Over \(course) Section \(section)"
    }

    /// The last date on file is before today: probably last year's. It
    /// names the item as the menu bar has it, Meetings ▸ Meeting Dates… in
    /// a club (#1027), as `menuNeedsClassDatesFirst` does.
    static func menuRollOverDatesAreOld(noun: ClassNoun = .class) -> String {
        return "The last of these dates has passed, so they may be the old ones. To give the new "
             + "\(noun.singular) dates, cancel and choose \(classDatesPath(noun: noun)) first."
    }

    /// The question's two answers, under `rolloverWebsiteQuestion`.
    static let menuRollOverKeepWebsite: String =
        "The same address"

    /// The grey line under it (ruling 124), and a club's (ruling 201).
    static func menuRollOverKeepWebsiteLine(noun: ClassNoun = .class) -> String {
        if noun == .class {
            return "The new class's pages replace the old ones there."
        }
        return "The new club's pages replace the old ones there."
    }

    static let menuRollOverNewWebsite: String =
        "A new address"

    /// The grey line under it (rulings 124 and 163).
    static let menuRollOverNewWebsiteLine: String =
        "The old website stays as it is, for the students who used it."

    // MARK: Roll Over's second step, the custom domain (#957)

    static let rollOverDomainRemove: String = "Remove it"
    static let rollOverDomainKeep: String = "Keep it"
    static let rollOverDomainChange: String = "Change it"

    /// The label of the box under Change it, as Course Settings has it.
    static let rollOverDomainLabel: String = "Custom domain"

    /// The last step's label when the section has two: each names its
    /// service (ruling 209.8).
    static func rollOverDomainLabel(onAService service: String) -> String {
        return "Custom domain on \(service)"
    }

    static let rollOverDomainNotPossible: String =
        "A custom domain looks like ics3u.yourschool.ca, with no spaces."

    static let rollOverDomainBack: String = "Back"

    static func rollOverDomainTitle(domain: String) -> String {
        return "What should happen to \(domain)?"
    }

    /// `service` is the one host that holds this domain, never both.
    static func rollOverDomainExplanation(service: String) -> String {
        return "Plantoir uses this domain only in the links it makes. Your settings in \(service) decide which "
             + "website it opens. After you roll over, it still opens the old website until you change that in "
             + "\(service)."
    }

    /// `address` is the host's own: "Cloudflare Pages" or "Netlify".
    static func rollOverDomainRemoveLine(address: String) -> String {
        return "Links to the new website use its \(address) address."
    }

    static func rollOverDomainKeepLine(service: String) -> String {
        return "Links to the new website use this domain. After you deploy, point it at the new website in "
             + "\(service)."
    }

    static func rollOverDomainChangeLine(service: String) -> String {
        return "Links to the new website use another domain, which you set up in \(service)."
    }

    /// An assistant never guesses what happens to a custom domain: how it
    /// would ask is not ruled, so it names the menu.
    static func rollOverDomainNeedsTheMenu(noun: ClassNoun = .class) -> String {
        let path: String = SubjectMenuLayout.path(of: .rollOverToANewYear, titled: "Roll Over…", noun: noun)
        return "Nothing was changed. This section has its own custom domain, and only you can say what happens "
             + "to it. Choose \(path) to roll the section over."
    }

    /// No question: no record ties the section to a website at the moment.
    /// True of a section never deployed, of one whose website a rollover
    /// already set aside, of a course that deploys to a folder AND a web host
    /// (the folder half has been deployed, a website has not), and of
    /// Cloudflare, which asks for no name (the implementation review's W2).
    static let menuRollOverNotDeployedYet: String =
        "This section is not on a website at the moment, so there is no website to keep. A new "
        + "website is made the next time it is deployed."

    // MARK: Roll Over's word for a second website in one year (#915)

    /// The box's label, under A new address (rulings 125, 132 and 163).
    static let menuRollOverWordLabel: String =
        "A short word to tell the new website from the old one"

    /// The grey example in the empty box: never an answer.
    static let menuRollOverWordExample: String = "For example, fall"

    static func menuRollOverStudentsWillOpen(address: String) -> String {
        return "Students will open \(address)"
    }

    static let menuRollOverWordUsed: String =
        "This section already has a website with that word. Choose another."

    /// No question: the section deploys only to a folder.
    static let menuRollOverDeploysToAFolder: String =
        "This section deploys to a folder, so there is no website address to keep or replace."

    static let menuRollOverButton: String = "Roll Over"

    /// `rolloverCouldNotTell` in the menu's voice, for Classes ▸ Roll
    /// Over… (Russell's ruling of 2026-12-12, round 2, "Without the
    /// file's name").
    static let rolloverCouldNotTellFromTheMenu: String =
        "Plantoir could not read the file that records which website this section deploys to, "
        + "so it could not tell whether the section is still tied to the old website. Nothing "
        + "about its website was changed.\n\nWait for the working folder to finish syncing, then "
        + "roll the section over again and choose A new address."

    /// `rolloverCouldNotStartANewWebsite` without the first person (the plan
    /// review's amendment 13).
    static let rolloverCouldNotStartANewWebsiteFromTheMenu: String =
        "Plantoir could not start a new website for this section, so deploying it will still "
        + "replace the old website. Try again in a moment."

    /// The whole reply when the old website's record of published pages cannot be
    /// changed, so the rollover stopped (#958; Russell's words of
    /// 2026-12-23), from the menu and from the assistant.
    static let rolloverCouldNotUpdateThePublishedPagesRecord: String =
        "Nothing was changed, because Plantoir could not update the old record of "
        + "published pages. Try again in a moment."

    /// The finished line for a section that deploys only to a folder, in
    /// place of `rolloverKeptTheSameWebsite`, which says "website". The
    /// assistant says it too (#960).
    static let rolloverDeploysToAFolderFromTheMenu: String =
        "This section deploys to a folder, so where it deploys is unchanged. Nothing goes out until "
        + "you deploy."

    /// The finished line for a new website from the menu, in place of
    /// `rolloverStartedANewWebsite`, whose last sentence says Plantoir will
    /// ask what to call the new website. That is true of Netlify and untrue
    /// of Cloudflare, which names a new website itself (`deploy.py`
    /// `suggest_pages_name`; the Fable sweep's T1, as the implementation
    /// review's W2 found for `menuRollOverNotDeployedYet`). The first two
    /// sentences are the window's; the last is true on both hosts. A course
    /// that now deploys only to a folder, whose marker an old web host left,
    /// ends on `menuRollOverDeploysToAFolder` instead, since no website is
    /// made for it (the sweep's T7).
    static func rolloverStartedANewWebsiteFromTheMenu(deploysToAFolder: Bool = false) -> String {
        var ending: String = rolloverANewWebsiteIsMadeAtTheNextDeploy
        if deploysToAFolder {
            ending = menuRollOverDeploysToAFolder
        }
        return rolloverIsOnANewWebsite + rolloverKeepsTheOldWebsitesDetails + ending
    }

    /// The last sentence of that line, named so a test can find it.
    static let rolloverANewWebsiteIsMadeAtTheNextDeploy: String =
        "A new website is made the next time this section is deployed."

    /// Help ▸ Publishing and Deploying, which opens Help's own page (#991).
    static let publishingAndDeployingTitle: String = "Publishing and Deploying"

    // MARK: - Classes dated after the next class (#475)
    //
    // Asked at Deploy, and only there (#694: Section ▸ Publish Pages… never
    // asks, because publishing changes only the preview), when a class
    // students can see is dated after the next class day
    // (`class-planning.json` → `futureDatedClasses`; where it is asked and
    // where it never is: `shared-rules.json` → `classesDatedLater`). Every row
    // starts ticked, and a ticked class GOES OUT — a ticked box always means
    // included (Russell, 2026-10-25).

    static func laterClassesTitle(noun: ClassNoun = .class) -> String {
        return "Deploy \(noun.plural) dated later?"
    }

    /// At Deploy. `nextDay` is the next class day, as the row writes a day.
    static func laterClassesAtDeploy(nextDay: String, noun: ClassNoun = .class) -> String {
        return "These \(noun.plural) are published but dated after \(nextDay), the next \(noun.singular). "
             + "Ticked ones go to students when this section is deployed. Untick any \(noun.singular) "
             + "that should not go yet: it is hidden first, with any page only it links to, so the "
             + "preview shows what students will see."
    }

    /// Under the list. Unticking unpublishes (#694, Russell's ruling 2), so
    /// the teacher is told how to take it back — and, since Undo changes the
    /// preview only, that it goes online at the next deploy.
    static func laterClassesKeptNote(noun: ClassNoun = .class) -> String {
        return "A \(noun.singular) left ticked is not asked about again unless its date changes."
    }

    /// One row's day: "Wednesday, 2026-10-14".
    static func laterClassesDay(weekday: String, date: String) -> String {
        return "\(weekday), \(date)"
    }

    /// The question's default button (#694): the ticked classes are kept at
    /// their dates, the unticked hidden, and the section deployed. Every row
    /// starts ticked, so Return deploys them all. A fixed label rather than
    /// one with a count, and no second button: Keep All would only repeat
    /// Return. (It was "Hide Ticked and Deploy", under the key
    /// `hideTickedAndDeployButton`, until #694 turned the ticks round.)
    static let deployTickedButton: String = "Deploy Ticked"

    /// An assistant working from another app asked to deploy a section with
    /// a class dated later and no answer on file. Refused before anything is
    /// stopped, shaped like `deployNeedsAnAnswer`: the question is answered
    /// once in the section's window, and the answer is remembered.
    /// `pages` is the classes, named a few at a time.
    static func deployHasClassesDatedLater(
        course: String, section: String, pages: String, count: Int, noun: ClassNoun = .class
    ) -> String {
        let are: String = count == 1 ? "is" : "are"
        return "\(course) Section \(section) was not deployed, so nothing was sent to students: \(pages) "
             + "\(are) published and dated after the next \(noun.singular), and the teacher is asked about that before "
             + "the section goes out. Deploy it once from its window in Plantoir, where the question can be "
             + "answered; after that it can be deployed from here."
    }

    /// The in-app assistant asked to deploy while the section's window
    /// already has a question or a sheet up — the question about classes
    /// dated later cannot be shown, so nothing is deployed.
    static func deployWaitsForAnOpenQuestion(course: String, section: String) -> String {
        return "\(course) Section \(section) was not deployed: its window is waiting on another question. "
             + "Answer that first, then deploy."
    }

    /// The in-app assistant asked to deploy, and no window shows the section
    /// to ask in.
    static func deployHasClassesDatedLaterAndNoWindow(
        course: String, section: String, pages: String, count: Int, noun: ClassNoun = .class
    ) -> String {
        let are: String = count == 1 ? "is" : "are"
        return "\(course) Section \(section) was not deployed: \(pages) \(are) published and dated after "
             + "the next \(noun.singular). Deploy it from its window in Plantoir, where you are asked about that first."
    }

    /// An assistant's write refused while the Section or Classes menu is
    /// changing the same section (#457's ruling: the menu has its own claim).
    /// The claim does not say which menu, so this names both (#990), by the
    /// titles the course's menu bar gives them: "the Section or Meetings
    /// menu" in a club, whose sentences never say "class".
    static func sectionIsChangingFromTheMenu(course: String, section: String, noun: ClassNoun) -> String {
        return "\(course) Section \(section) is being changed from the \(SubjectMenuLayout.eitherMenu(noun: noun)) menu "
             + "right now, so nothing was changed. Try again once that has finished."
    }

    // MARK: - Trail counts, plan problems and the dates card, in the course's noun (#1027)

    /// The "ran from a menu" counts for Add Class… (Add Meeting… in a club):
    /// how the page was added, never its title (#897).
    static func addClassCountsNext(noun: ClassNoun = .class) -> String {
        return noun == .meeting ? "the next meeting" : "the next class in this unit"
    }

    static func addClassCountsAsACopy(noun: ClassNoun = .class) -> String {
        return "as a copy of a \(noun.singular)"
    }

    /// The counts of the hide that Deploy's question about later classes
    /// runs, for the "ran from a menu" line.
    static func untickedAtDeployCounts(count: Int, noun: ClassNoun = .class) -> String {
        let pages: String = count == 1 ? "1 \(noun.singular)" : "\(count) \(noun.plural)"
        return "\(pages) dated later, unticked at Deploy"
    }

    /// A make-room plan's problem: the remembered dates run out.
    static func timetableTooShortFrom(
        needed: Int, from: String, has: Int, noun: ClassNoun = .class
    ) -> String {
        let missing: Int = needed - has
        return "This needs \(needed) \(noun.singular) days from \(from) onwards and the timetable only has "
             + "\(has). Add \(missing) more \(noun.singular) date\(missing == 1 ? "" : "s") and ask again."
    }

    static func timetableTooShortAfter(
        count: Int, from: String, has: Int, noun: ClassNoun = .class
    ) -> String {
        let missing: Int = count - has
        return "This needs \(count) \(noun.singular) day\(count == 1 ? "" : "s") after \(from) and the "
             + "timetable only has \(has). Add \(missing) more \(noun.singular) date\(missing == 1 ? "" : "s") "
             + "and ask again."
    }

    static func noDaysAfterTheLastPage(noun: ClassNoun = .class) -> String {
        return "There are not enough \(noun.singular) days after the last page to move it onto. "
             + "Add more \(noun.singular) dates and ask again."
    }

    /// An add-pages plan's problem: fewer unused dates than pages.
    static func unusedDatesRunShort(free: Int, undated: Int, noun: ClassNoun = .class) -> String {
        return "Only \(free) unused \(noun.singular) \(free == 1 ? "date remains" : "dates remain") in the timetable, "
             + "so the last \(undated) can’t be dated. Add more \(noun.singular) dates and ask again."
    }

    /// A make-room plan's problem: pages not named the course's way.
    static func pagesNotNamedTheCoursesWay(count: Int, shape: String, noun: ClassNoun = .class) -> String {
        let one: Bool = count == 1
        return "\(count) \(noun.singular) page\(one ? " is" : "s are") not named “\(shape)”, so "
             + "\(one ? "it was" : "they were") left where \(one ? "it is" : "they are") — including "
             + "\(one ? "its" : "their") date."
    }

    /// The one-line summaries of `plan_remember_timetable` and
    /// `remember_timetable`, which the teacher reads in the window.
    static func workedOutTheClassDates(noun: ClassNoun = .class) -> String {
        return "Worked out what recording those \(noun.singular) dates would do."
    }

    static func rememberedTheClassDates(count: Int, place: String, noun: ClassNoun = .class) -> String {
        return "Remembered \(count) \(noun.singular) \(count == 1 ? "date" : "dates") for \(place)."
    }

    // MARK: - Planner refusals in the course's noun (#1027 round 4)

    /// A plan asked for no pages at all (make room, add classes).
    static func askForAtLeastOneClass(noun: ClassNoun = .class) -> String {
        return "Ask for at least one \(noun.singular)."
    }

    /// Making room needs the section's dates, and none are remembered.
    static func cannotMoveClassesWithoutDates(code: String, number: Int, noun: ClassNoun = .class) -> String {
        return "I don’t know when \(code) Section \(number) meets, so I can’t move \(noun.plural) onto real "
             + "days. Ask for the \(noun.singular) dates, then record them first."
    }

    /// Adding classes needs the section's dates, and none are remembered.
    static func cannotDateNewClassesWithoutDates(code: String, number: Int, noun: ClassNoun = .class) -> String {
        return "I don’t know when \(code) Section \(number) meets, so I can’t date new \(noun.plural). "
             + "Ask for the \(noun.singular) dates, then record them first."
    }

    /// The next class needs the section's dates, and none are remembered.
    static func cannotDateANewClassWithoutDates(code: String, number: Int, noun: ClassNoun = .class) -> String {
        return "I don’t know when \(code) Section \(number) meets, so I can’t date a new \(noun.singular). "
             + mayIAskForYourDates(for: noun)
    }

    /// Re-dating needs the section's dates, and none are remembered.
    static func cannotReDateWithoutDates(code: String, number: Int, noun: ClassNoun = .class) -> String {
        return "I don’t know when \(code) Section \(number) meets, so I can’t re-date it. "
             + mayIAskForYourDates(for: noun)
    }

    /// Re-dating found no numbered pages to move.
    static func noNumberedClassPagesToReDate(code: String, number: Int, noun: ClassNoun = .class) -> String {
        return "\(code) Section \(number) has no numbered \(noun.singular) pages, so there is nothing "
             + "to re-date."
    }

    /// A day asked for publishing has no page dated on it.
    static func noClassOnThatDay(
        weekday: String, date: String, code: String, number: Int, noun: ClassNoun = .class
    ) -> String {
        return "I can't find a \(noun.singular) on \(weekday), \(date), in \(code) "
             + "Section \(number). Ask me what dates you are teaching to see the ones I know "
             + "about, or tell me the name of the \(noun.singular) page you meant."
    }

    /// What a change stopped part way was changing: `publishStoppedPartWay`'s
    /// {what}, in the course's own noun for the teacher (#1031).
    enum PartWayWhat {
        case theClassDates
        case theSectionsClassDates
        case theClasses
        case theClassesAndTheCopy
        case theCopyOfTheClass
        case theClassesYouMadeRoomAmong
        case theClassesYouAskedFor

        /// Words that name no class: the same in every course.
        case other(String)

        // MARK: - Functions

        func said(noun: ClassNoun) -> String {
            switch self {
            case .theClassDates:
                return "the \(noun.singular) dates"
            case .theSectionsClassDates:
                return "the section's \(noun.singular) dates"
            case .theClasses:
                return "the \(noun.plural)"
            case .theClassesAndTheCopy:
                return "the \(noun.plural) and the copy"
            case .theCopyOfTheClass:
                return "the copy of the \(noun.singular)"
            case .theClassesYouMadeRoomAmong:
                return "the \(noun.plural) you made room among"
            case .theClassesYouAskedFor:
                return "the \(noun.plural) you asked for"
            case .other(let words):
                return words
            }
        }

        /// `reply`, made with the class form, as the teacher reads it. Only
        /// `publishStoppedPartWay` says {what}; every other reply is as it was.
        func inTheCoursesWords(_ reply: String, noun: ClassNoun) -> String {
            let asClass: String = AssistWording.publishStoppedPartWay(what: said(noun: .class), problem: "")
            if !reply.hasPrefix(asClass) {
                return reply
            }
            let inTheNoun: String = AssistWording.publishStoppedPartWay(what: said(noun: noun), problem: "")
            return inTheNoun + String(reply.dropFirst(asClass.count))
        }
    }

    /// The section check's third group (#96): what it found.
    static func linkedOnlyFromHiddenClasses(count: Int, noun: ClassNoun = .class) -> String {
        let pages: String = count == 1 ? "page is" : "pages are"
        return "\(count) visible \(pages) linked only from \(noun.plural) students cannot see "
             + "yet, and from no \(noun.singular) they can. Students can still open these through the "
             + "site's explorer:"
    }

    /// And what to do about it.
    static func linkedOnlyFromHiddenClassesWhatToDo(noun: ClassNoun = .class) -> String {
        return "Hide each one until the \(noun.singular) that uses it is published, or link "
             + "it from a \(noun.singular) students can already see."
    }

    /// The card for class pages that are all there already.
    static func nothingToAddEveryClassExists(where place: String, noun: ClassNoun = .class) -> String {
        return "Nothing to add — every \(noun.singular) asked for in \(place) already exists."
    }

    /// Above the classes a caller named for a deploy set for later.
    static func theClassesThisDeployCarries(noun: ClassNoun = .class) -> String {
        return "The \(noun.plural) this deploy is meant to carry:"
    }

    /// Of a named class students cannot see, after its title (rulings 131 and
    /// 225.G1: "hidden", never "not published").
    static let hiddenSoTheDeployShipsWithoutIt: String = "hidden, so the deploy would ship without it."

    /// The end of the sentence about a Mac asleep at a deploy's time.
    static func couldBeWellAfterTheClass(noun: ClassNoun = .class) -> String {
        return "which could be well after the \(noun.singular) it was meant for."
    }

    /// A re-date's clause for "Earlier, you …" (`undid`).
    static func undoneReDated(classes count: Int, noun: ClassNoun) -> String {
        if count == 0 {
            return "re-dated what the \(noun.plural) use"
        }
        return "re-dated \(count) \(noun.counted(count)) and what they use"
    }

    /// The clause for class pages added, named while there are few.
    static func undoneAddedClassPages(_ names: [String], noun: ClassNoun = .class) -> String {
        if names.count == 1 {
            return "added the \(noun.singular) page \(names[0])"
        }
        if names.count == 2 {
            return "added the \(noun.singular) pages \(names[0]) and \(names[1])"
        }
        return "added \(names.count) \(noun.singular) pages"
    }

    /// The activity line for settler S3 (`AssistAgent.nextClassPointedLine`).
    static func trailChoseToAddTheNextClass(asked: String, noun: ClassNoun = .class) -> String {
        return "chose to add the next \(noun.singular) for a request that " + asked
             + " — nothing was added, and the teacher was shown the sentences that do it"
    }

    /// Copying a class as the next class found no date left for it.
    static func noClassDateLeftForTheCopy(noun: ClassNoun = .class) -> String {
        return "There is no \(noun.singular) date left for another \(noun.singular)."
    }

    /// Making room was asked for with no day to give the new page.
    static func whichDayShouldTheNewClassTake(noun: ClassNoun = .class) -> String {
        return "Which day should the new \(noun.singular) take?"
    }
}
