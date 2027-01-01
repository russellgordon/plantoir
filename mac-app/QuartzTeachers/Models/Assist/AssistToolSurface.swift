import Foundation

/// The twenty-three tools that exist, and the thirteen of them the local model
/// is shown — plus the twenty-three only an MCP client is offered (`mcpOnlyTools`),
/// forty-six in all on that surface. (This said twenty-two, twelve and
/// thirty-four until #610; the last two were already stale.)
///
/// It was fifteen when routing accuracy was measured, and the seven that came
/// after — reading and recording a section's timetable, adding the next class
/// page, and re-dating a whole section — were added on purpose, knowing the
/// cost. A small local model routes worse the more it is shown, so the number
/// is worth re-measuring rather than assuming the old figure still holds.
/// `localTools` is the answer to that pressure: ten of the twenty-three are
/// never NAMED by the model, so they are not put in front of it.
///
/// **Keep these three numbers right.** They are 23, 13 and 10 as this is
/// written (#610 added `open_in_obsidian` and hid it), and all three are
/// pinned — `AssistCurriculumMentionsTests` asserts 23 and 13, and
/// `testTheHiddenToolsAreStillServedToClaudeCode` asserts that the ten it
/// names ARE the set difference, so hiding an eleventh tool fails a test
/// rather than quietly making this sentence wrong.
///
/// **A pin does not protect the PROSE, and the obvious lesson here is the
/// wrong one.** It is tempting to read the rot as "9 was the unpinned one, so
/// pinning fixes it" — but 22 was already pinned, by that same test, all the
/// while this comment said "twenty" and so did `CLAUDE.md`, two documents and
/// this file's own neighbour. A test compares the code to a number; nothing
/// compares a SENTENCE to one. What the set-difference assertion actually buys
/// is narrower and worth having anyway: hiding a tenth tool now fails rather
/// than silently widening a gap nobody restates. The prose still has to be
/// grepped for and corrected by hand, which is how these were found.
///
/// **There is ONE description per tool, and it is pinned in the contract**
/// (#114, decided 2026-09-09 and 2026-09-26): `contracts/assist-cases.json`
/// → `toolDescriptions`, hand-written, which `AssistToolDescriptionContractTests`
/// holds equal to every description below byte for byte. So editing one here
/// fails the mac suite until the contract is edited too — and a description
/// is a routing change, so measure first (doc 10, "One description per
/// tool"). The local model is shown the same text, never a shortened copy.
/// (This comment used to say the descriptions were the Windows server's own,
/// shortened; they had diverged — 28 of 32 by 2026-09-26. The mac serves the
/// pinned text; Windows is owed it, behaviour and measurement first — the
/// `windows` issue from #197/#114.)
///
/// The `TEACHERS SAY` phrasings are load-bearing rather than decorative — they
/// are what took routing from 69% to 91% — so they are COPIED, not improved.
/// The temptation to reword one is the temptation to spend a measurement
/// somebody else already paid for.
///
/// Two deliberate departures from the Windows schema, both forced by the shape
/// of the tool surface here. **Since 2026-09-08 this comment is no longer the
/// only record of them**: `--write-contracts` emits them into
/// `contracts/assist-cases.json` → `toolSchemas.departures`, derived from the
/// declarations rather than from this prose, so Windows reads them instead of
/// keeping a hand-written copy (issue #83). Kept here because a reader of this
/// file needs the reasoning; the contract is what a TEST should read.
///
/// * Lists of page names are semicolon-separated strings. The schema this
///   client speaks has strings, integers and booleans and no arrays — and a
///   COMMA-separated list would cut "Unit 2, Day 3" in half, which is the name
///   nearly every class page in these courses has.
/// * There is no `preview` flag. On Windows a batch of edits can be made with
///   the preview suppressed and rebuilt once at the end; here every change
///   rebuilds, which is what the assistant's own system prompt promises a
///   teacher, and it is one fewer boolean on a surface where booleans are the
///   thing that goes wrong.
///
/// There is now no boolean anywhere on this surface at all. The last one was
/// `includeLinked`, and it asked the MODEL how far a publish or an unpublish
/// should reach — the exact reasoning this design exists to keep out of a
/// router. The rules live in `AssistPublishPlanner` instead, where they can be
/// written down once and tested.
extension AssistToolRunner {

    // MARK: - The surface

    /// Every tool either client may call, narrowed from the Windows server's
    /// much larger surface.
    static let tools: [AssistToolDefinition] = [
        listPagesTool,
        readPageTool,
        checkSectionTool,
        planPublishClassOnTool,
        publishClassOnTool,
        planPublishPagesTool,
        publishPagesTool,
        planUnpublishPagesTool,
        unpublishPagesTool,
        rebuildPreviewTool,
        undoLastChangeTool,
        deploySectionTool,
        planScheduledDeployTool,
        scheduleDeployTool,
        cancelScheduledDeployTool,
        readRememberedTimetableTool,
        planRememberTimetableTool,
        rememberTimetableTool,
        planAddNextClassTool,
        addNextClassTool,
        planReDateClassesTool,
        reDateClassesTool,
        openInObsidianTool,
    ]

    /// The tools the LOCAL model is actually shown.
    ///
    /// Everything above still RUNS when code asks for it — plan mode, a
    /// matched phrasing, an MCP client; this is only what the model is asked
    /// to choose between, and every schema in the list costs it context and
    /// accuracy. A local model that names something NOT on this list is
    /// refused rather than obeyed (#327). Ten are left out — the seven `plan_` twins, plus the three
    /// named in `hiddenFromTheLocalModel` below — and none of them loses a
    /// teacher anything:
    ///
    /// * **The seven `plan_` twins.** Plan mode calls them IN CODE —
    ///   `AssistAgent.showPlan` builds the call itself from the write the model
    ///   already chose — so the model never has to name one. They were about a
    ///   third of the prompt and bought nothing.
    /// * **`remember_timetable`.** Dates the MODEL supplies are dates it may
    ///   have invented, and a wrong one silently schedules a class on the wrong
    ///   day. The schedule sheet owns recording them now.
    ///   `read_remembered_timetable` stays: reading back what a teacher already
    ///   said invents nothing.
    static let localTools: [AssistToolDefinition] = narrowedForTheLocalModel(tools)

    /// Names kept off the local list even though they are not plans.
    ///
    /// `re_date_classes` is here for a second reason worth stating: the
    /// phrasings that reach it are matched in code, so the model never needs
    /// to see it — and re-dating two hundred pages is far too large a change
    /// to reach through a router that is right four times in five. It stays on
    /// the MCP surface, where the client can hold a bigger list and a person
    /// is reading every step.
    ///
    /// `open_in_obsidian` (#610) is here because it was MEASURED: shown to
    /// the local model, the smaller assistant lost nine probes it had always
    /// answered (the hide inversion case among them, 10/10 to 0/10) and took
    /// "Open Unit 2, Day 3" and an edit request away from the tools they
    /// reach today (research/ai-assist/open-in-obsidian-610-results.txt). So
    /// the window reaches it through exact phrasings matched in code
    /// (`AssistCardCommand`), and an MCP client still sees it, where it
    /// refuses: that process has no window to press.
    static let hiddenFromTheLocalModel: Set<String> = ["remember_timetable", "re_date_classes", "open_in_obsidian"]

    /// The list above, with the plans and the hidden names taken out.
    private static func narrowedForTheLocalModel(
        _ all: [AssistToolDefinition]
    ) -> [AssistToolDefinition] {
        var shown: [AssistToolDefinition] = []
        for tool in all {
            if tool.name.hasPrefix("plan_") {
                continue
            }
            if hiddenFromTheLocalModel.contains(tool.name) {
                continue
            }
            shown.append(tool)
        }
        return shown
    }

    /// The tools the MCP client is offered ON TOP of the local surface.
    ///
    /// Kept apart because the local surface is a MEASUREMENT: routing accuracy
    /// was counted against exactly the tools a teacher asks for, and a small
    /// local model routes worse the more it is shown. Claude Code, on the other
    /// end of the MCP server, is not that model — it can hold a larger surface
    /// and it can do the one thing these tools need doing, which is deciding
    /// what a curriculum expectation MEANS. So the fuller surface is served
    /// there and nowhere else.
    /// **Not all "judgement about meaning" any more, and the list says why per
    /// tool.** It began as the three curriculum tools, which a large model does
    /// well and a 4B does not. `list_courses` joined for a different reason —
    /// the local model is scoped to one section and told its course, so it can
    /// never need it, while a Claude Code session is handed a folder and has no
    /// other way to look. The `add_classes` pair joined for a third: the local
    /// model already reaches that capability through a phrasing matched in
    /// CODE, so publishing its schema would spend routing accuracy to buy
    /// something it already has.
    ///
    /// The three How I Teach tools joined for the curriculum tools' reason
    /// (#209): drafting a teacher's account of their own teaching from the
    /// course's pages is judgement about meaning, and the wrong job for a
    /// small local model — and the local surface would owe a routing
    /// re-measurement for them.
    ///
    /// The start-of-year pair joined for a fourth reason (#96): getting a
    /// section ready puts every class after the first into draft at once,
    /// which is a whole-section change a person should read in full, and the
    /// app has its own button for it — so the local model needs no route to
    /// it, and showing it one would be a routing change that needs the suites
    /// re-run. **Appended here, never to `tools`**, so the local list and its
    /// hash do not move; a must-fail proves it (M8). Should a fixed phrasing
    /// ever reach it from the assistant window, the card must carry the
    /// twin's plan code to the write, or every attempt is refused (R9).
    ///
    /// What they share is only the test that matters: none of them costs the
    /// thirteen-tool surface the routing figures were measured against.
    static let mcpOnlyTools: [AssistToolDefinition] = [
        listCoursesTool,
        planAddClassesTool,
        addClassesTool,
        planMakeRoomForClassesTool,
        makeRoomForClassesTool,
        explainPublishingTool,
        backUpCourseTool,
        listCurriculumExpectationsTool,
        planCurriculumMentionsTool,
        addCurriculumMentionsTool,
        readHowITeachTool,
        planWriteHowITeachTool,
        writeHowITeachTool,
        planPrepareForStartOfYearTool,
        prepareForStartOfYearTool,
        listRecentChangesTool,
        readTimetableTool,
        planSyncPageDatesTool,
        syncPageDatesTool,
        rollOverSectionTool,
        readGuideTool,
        typesetPDFTool,
        pictureOfPDFPageTool,
    ]

    /// Everything the MCP client may call: every tool that exists, plus the
    /// ones only it is offered.
    ///
    /// Wider than the local list on purpose. Claude Code has no plan mode, so
    /// it needs the `plan_` twins by name to show a teacher what a write would
    /// do — and it is a model that can be trusted with a date, so
    /// `remember_timetable` is there too.
    static let mcpTools: [AssistToolDefinition] = tools + mcpOnlyTools

    // MARK: - Shared argument wording

    private static let courseHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string, description: "The course code, for example ICS3U."
    )

    private static let sectionHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .integer, description: "The section number, for example 1."
    )

    private static let dateHelp: String =
        "A date as YYYY-MM-DD, for example 2026-09-15. Leave empty for no limit."

    private static let classDateHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "The day the class is taught, as YYYY-MM-DD. For \"tomorrow\" or \"today\", work out "
                   + "the date first — the tool matches it exactly against each class's own date."
    )

    private static let whenHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "When to deploy, as YYYY-MM-DD HH:MM in 24-hour time — for example "
                   + "\"2026-09-09 06:30\"."
    )

    /// Semicolons, because "Unit 2, Day 3" is a page name and a comma-separated
    /// list of those names is a list of nonsense.
    private static func pagesHelp(_ verb: String) -> AssistSchemaProperty {
        return AssistSchemaProperty(
            kind: .separatedList(separator: ";"),
            description: "The page titles to \(verb), separated by semicolons — for example "
                       + "\"Unit 2, Day 3; Unit 2, Day 4\". May be empty if you give dates instead."
        )
    }

    private static let onOrAfterHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string, description: "Only classes on or after this date. " + dateHelp
    )

    private static let beforeHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string, description: "Only classes strictly before this date. " + dateHelp
    )

    // MARK: - Looking around

    private static let listPagesTool: AssistToolDefinition = AssistToolDefinition(
        name: "list_pages",
        description: "List the pages in one section of a course, as paths relative to the working folder.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "matching": AssistSchemaProperty(
                kind: .string,
                description: "Only list pages whose path contains this text. Leave empty to list everything."
            ),
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let readPageTool: AssistToolDefinition = AssistToolDefinition(
        name: "read_page",
        description: "Read one page's Markdown, including its frontmatter.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "page": AssistSchemaProperty(
                kind: .string,
                description: "The page title as it appears in the sidebar, for example \"Unit 2, Day 3\"."
            ),
        ],
        required: ["course", "section", "page"],
        readOnly: true,
        needsApproval: false
    )

    private static let checkSectionTool: AssistToolDefinition = AssistToolDefinition(
        name: "check_section",
        description: "TEACHERS SAY: \"what do students see right now?\", \"is anything broken?\", "
                   + "\"what's live?\". Check a section's website as students would meet it, "
                   + "changing nothing.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    /// Presses the section window's own Open in Obsidian (#610). No `page`
    /// argument: the page is the one ON SCREEN, never one the model names
    /// (#518 ruling 2), and a small model fills an optional argument it is
    /// offered (#411). Read-only — it writes no page — so it meets no
    /// approval card, no plan twin and no reference-course refusal. Its
    /// description shares no word with `rebuild_preview`'s but the
    /// TEACHERS SAY marker and "open", the verb of its own name: the two
    /// are near-synonyms to a small router, and "on screen" was taken out
    /// for that reason (plan review finding 5). Measured against the local
    /// model and kept OFF its list (`hiddenFromTheLocalModel`): the window
    /// reaches it through fixed phrasings; research/ai-assist/open-in-obsidian-610-*.
    private static let openInObsidianTool: AssistToolDefinition = AssistToolDefinition(
        name: "open_in_obsidian",
        description: "TEACHERS SAY: \"open this in Obsidian\", \"edit this in Obsidian\". Open this note in "
                   + "Obsidian, altering nothing.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    // MARK: - The commonest request of all

    private static let planPublishClassOnTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_publish_class_on",
        description: "TEACHERS SAY: \"what would publishing tomorrow's class do?\", \"show me before you "
                   + "put Monday up\". Work out what publishing the class taught on a given day would do, "
                   + "WITHOUT changing anything.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "date": classDateHelp,
        ],
        required: ["course", "section", "date"],
        readOnly: true,
        needsApproval: false
    )

    private static let publishClassOnTool: AssistToolDefinition = AssistToolDefinition(
        name: "publish_class_on",
        description: "TEACHERS SAY: \"publish tomorrow's class\", \"put up Monday's lesson\", \"put Unit 2, "
                   + "Day 3 up\", \"make Friday's class visible\", \"post next class\", \"put the class live "
                   + "for students\". Publish the class taught on a given day, along with the pages it links "
                   + "to, then rebuild the section's preview.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "date": classDateHelp,
        ],
        required: ["course", "section", "date"],
        readOnly: false,
        needsApproval: false
    )

    // MARK: - Publishing, and its own separate opposite

    private static let planPublishPagesTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_publish_pages",
        description: "Work out exactly what publishing pages would do, WITHOUT changing anything.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "pages": pagesHelp("publish"),
            "onOrAfter": onOrAfterHelp,
            "before": beforeHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let publishPagesTool: AssistToolDefinition = AssistToolDefinition(
        name: "publish_pages",
        // Left deliberately as it is. An attempt to steer a typo'd "publsh
        // tomorows class" away from here — by adding "NOT for one day's
        // class, use publish_class_on" — was MEASURED and made things worse:
        // it fixed that one probe and broke three, sending "Publish Unit 2,
        // Day 3" (a named page, no date at all) to publish_class_on 10 times
        // out of 10 and dropping the window's own suggestions from 110/110 to
        // 90/110. A small model reads a sentence naming another tool as a
        // recommendation rather than a boundary. The over-publish it was
        // meant to prevent is handled in code instead — see
        // `AssistToolRunner`'s refusal of an open-ended range — which cannot
        // cost accuracy because it changes nothing the model reads. So is
        // `"pages": "all"` (#197): a page list naming no page is answered in
        // `AssistToolRunner.pagePlan`, not by a sentence here.
        //
        // Pinned in `toolDescriptions` (#114). Windows' "optionally along
        // with every page they link to" was measured against this text on
        // the smaller assistant: it ran "Put up Unit 3, Day 2 … along with
        // everything it points at" to the length cap 10 times in 10, and this
        // text does not.
        description: "Make pages visible to students, along with every page they link to, then rebuild "
                   + "the section preview. The linked pages come by themselves — there is nothing to ask "
                   + "for and no way to leave them out, because a published page whose links lead nowhere "
                   + "is the one thing this must never make.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "pages": pagesHelp("publish"),
            "onOrAfter": onOrAfterHelp,
            "before": beforeHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        needsApproval: false
    )

    private static let planUnpublishPagesTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_unpublish_pages",
        description: "TEACHERS SAY: \"what happens if I take that down?\", \"check before you hide Unit 3, "
                   + "Day 2\". Work out exactly what unpublishing pages from students would do, WITHOUT "
                   + "changing anything.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "pages": pagesHelp("unpublish"),
            "onOrAfter": onOrAfterHelp,
            "before": beforeHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let unpublishPagesTool: AssistToolDefinition = AssistToolDefinition(
        name: "unpublish_pages",
        description: "TEACHERS SAY: \"take Unit 4, Day 5 back down\", \"students shouldn't see it yet\", "
                   + "\"hide that page\", \"I posted it by mistake\", \"make it a draft again\", \"pull that "
                   + "lesson\", \"un-publish it\". Unpublish pages, so students no longer see them, along "
                   + "with any page ONLY they link to; a page another class still links to stays put, and "
                   + "the result says which stayed and why.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "pages": pagesHelp("unpublish"),
            "onOrAfter": onOrAfterHelp,
            "before": beforeHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        needsApproval: false
    )

    // MARK: - Preview and undo

    private static let rebuildPreviewTool: AssistToolDefinition = AssistToolDefinition(
        name: "rebuild_preview",
        description: "TEACHERS SAY: \"preview the site\", \"show me the preview\", \"start the preview\", "
                   + "\"open the preview\", \"rebuild the preview\", \"refresh what I'm looking at\", "
                   + "\"update the preview\", \"build it again\". Build a section's preview and put it on "
                   + "screen, without changing any page.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        needsApproval: false
    )

    private static let undoLastChangeTool: AssistToolDefinition = AssistToolDefinition(
        name: "undo_last_change",
        description: "TEACHERS SAY: \"undo that\", \"put it back\", \"that was wrong, revert it\", \"never "
                   + "mind, undo\". Take back the most recent change this conversation made — the fix for "
                   + "publishing the wrong class in a hurry.",
        parameters: [:],
        required: [],
        readOnly: false,
        needsApproval: false
    )

    // MARK: - The one act that asks for a button

    private static let deploySectionTool: AssistToolDefinition = AssistToolDefinition(
        name: "deploy_section",
        description: "TEACHERS SAY: \"deploy the site\", \"put it online\", \"push it live\", \"send it to "
                   + "the website\", \"make it live for students\", \"upload the site\". Put a section's "
                   + "website where students can actually reach it.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        // Deploying is the one act that puts something in front of students
        // immediately and that Plantoir cannot undo for them.
        needsApproval: true
    )

    // MARK: - Deploying later

    private static let planScheduledDeployTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_scheduled_deploy",
        description: "TEACHERS SAY: \"what happens if I schedule it for 6:30?\", \"check before you set "
                   + "that up\". Work out what scheduling a deploy would mean, scheduling nothing.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "when": whenHelp,
            "classes": AssistSchemaProperty(
                kind: .separatedList(separator: ";"),
                description: "The class pages this deploy is meant to carry, separated by semicolons. "
                           + "Checked for whether they are published yet."
            ),
        ],
        required: ["course", "section", "when"],
        readOnly: true,
        needsApproval: false
    )

    private static let scheduleDeployTool: AssistToolDefinition = AssistToolDefinition(
        name: "schedule_deploy",
        description: "TEACHERS SAY: \"deploy tomorrow's class at 6:30 AM\", \"put it live before school\", "
                   + "\"send it out at 7am\", \"schedule the deploy for Monday morning\". Ask this computer "
                   + "to deploy a section at a set time.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "when": whenHelp,
        ],
        required: ["course", "section", "when"],
        readOnly: false,
        // A deploy that runs while nobody is watching is still a deploy.
        needsApproval: true
    )

    private static let cancelScheduledDeployTool: AssistToolDefinition = AssistToolDefinition(
        name: "cancel_scheduled_deploy",
        description: "TEACHERS SAY: \"cancel that scheduled deploy\", \"don't send it in the morning after "
                   + "all\", \"call it off\". Call off a deploy that was scheduled for a section.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        needsApproval: false
    )

    // MARK: - When this class meets
    //
    // Asked once, kept, and read back with WHERE IT CAME FROM. A teacher
    // answers "when does this class meet?" by finding a spreadsheet, working
    // out which column is their block and reading it out; without somewhere to
    // put that answer, every conversation asks again. Reading it back names the
    // source so a stale answer can be recognised and replaced.

    private static let readRememberedTimetableTool: AssistToolDefinition = AssistToolDefinition(
        name: "read_remembered_timetable",
        description: "TEACHERS SAY: \"when does this class meet?\", \"what dates do you have for us?\", "
                   + "\"do you know our timetable?\", \"how many class days are left?\". Read back the class "
                   + "dates recorded for a section, and where the teacher said they came from, changing "
                   + "nothing.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    /// Semicolons for the same reason the page lists use them, and because one
    /// separator on this surface is easier to get right than two.
    private static let datesHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .separatedList(separator: ";"),
        description: "Every day this class meets, as YYYY-MM-DD, separated by semicolons — for example "
                   + "\"2026-09-08; 2026-09-10; 2026-09-14\". Give the dates themselves; this tool does not "
                   + "open timetable files or work dates out from a pattern."
    )

    private static let timetableSourceHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "Where the dates came from, in the teacher's own words — for example "
                   + "\"timetable.xlsx, block H\" or \"typed in by hand\". Read back later, so a stale "
                   + "answer can be recognised. Leave empty if they did not say."
    )

    private static let planRememberTimetableTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_remember_timetable",
        description: "Work out what recording these class dates would do, WITHOUT changing anything. Says "
                   + "how many days it would remember, the first and the last, and what it would replace.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "dates": datesHelp,
            "source": timetableSourceHelp,
        ],
        required: ["course", "section", "dates"],
        readOnly: true,
        needsApproval: false
    )

    private static let rememberTimetableTool: AssistToolDefinition = AssistToolDefinition(
        name: "remember_timetable",
        description: "TEACHERS SAY: \"here are the days we meet\", \"remember our timetable\", \"these are "
                   + "our class dates\", \"save these dates\". Write down the days a section meets, so "
                   + "nothing has to ask for them again. Changes no page.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "dates": datesHelp,
            "source": timetableSourceHelp,
        ],
        required: ["course", "section", "dates"],
        readOnly: false,
        // Writes a note inside the course folder, nothing a student can see,
        // and recording the right dates over the wrong ones is the whole cure.
        needsApproval: false
    )

    // MARK: - The page for the next class

    private static let planAddNextClassTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_add_next_class",
        description: "TEACHERS SAY: \"what would the next class page be?\", \"which day comes next?\", "
                   + "\"show me before you add it\". Work out which page adding the next class would create "
                   + "and which day it would fall on, WITHOUT changing anything.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let addressWordHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "Only with website \"new\", and only after this tool has asked for it: the "
                   + "short word the teacher chose to tell the new website's address from the "
                   + "old one, letters and digits, at most 12. Never choose it for them."
    )

    private static let planReDateClassesTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_re_date_classes",
        description: "Work out what re-dating a whole section onto its recorded class dates would do, "
                   + "and change nothing. Shows every page that would move and why.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "timetable": timetableHelp,
            "block": blockHelp,
            "pages": classesToDateHelp(taking: "date"),
            "meetings": meetingNumbersHelp,
            "firstDay": firstDayHelp,
            "startYear": startYearHelp,
            // On the plan as on the change, so an assistant can show what
            // `roll_over_section` would do: it always starts a new website,
            // and a plan that is not told so says "undo that" once where it
            // takes two. Either answer makes the plan a rollover's, so
            // `rollover` stays off this schema too.
            "website": AssistSchemaProperty(
                kind: .string,
                description: "Either \"new\" or \"same\", when a teacher rolling this section over "
                           + "to a new year has said which website they want, and always \"new\" before "
                           + "roll_over_section, which starts a new one. LEAVE THE KEY OUT "
                           + "otherwise — any other text counts as a rollover and asks the teacher "
                           + "which website they want, which an ordinary re-dating must never do."
            ),
            RollOverAddressWord.argument: addressWordHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let reDateClassesTool: AssistToolDefinition = AssistToolDefinition(
        name: "re_date_classes",
        description: "TEACHERS SAY: \"re-date my classes\", \"roll this section over to a new year\", "
                   + "\"put my classes on this year's dates\". Re-date every class in a section onto the "
                   + "class dates on file, by POSITION — the first class takes the first date — and move "
                   + "the pages each class uses onto that class's day with it. Pages this section's Key "
                   + "Links points at move to the first day of class. Curriculum pages are left alone, "
                   + "because Plantoir dates those itself on every build. Set `website` when the "
                   + "teacher is rolling a section over to a NEW YEAR and has said which website "
                   + "they want: \"new\" starts a fresh one, so deploying no longer replaces the "
                   + "old site, and \"same\" keeps the old address. Ask them first — never "
                   + "choose for them, and leave it out for an ordinary re-dating.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "timetable": timetableHelp,
            "block": blockHelp,
            "pages": classesToDateHelp(taking: "date"),
            "meetings": meetingNumbersHelp,
            "firstDay": firstDayHelp,
            "startYear": startYearHelp,
            // `website` IS on the schema and `rollover` is not, and the split
            // is deliberate. In the app the rollover is a fixed phrasing, so
            // the card supplies both keys and no model is involved. Over MCP
            // there is no card and no sheet, so a client that cannot say which
            // website the teacher chose cannot roll a section over at all —
            // which was the hole in the first version of this, and it made the
            // "answer in words rather than with a sheet" reasoning wrong for
            // the one surface that reasoning was about.
            //
            // It costs no routing accuracy: `re_date_classes` is in
            // `hiddenFromTheLocalModel`, so the small model never sees this
            // schema. Only Claude Code does, and a person is reading each step.
            "website": AssistSchemaProperty(
                kind: .string,
                description: "Either \"new\" or \"same\", when a teacher rolling this section over "
                           + "to a new year has said which website they want. LEAVE THE KEY OUT "
                           + "otherwise — any other text counts as a rollover and asks the teacher "
                           + "which website they want, which an ordinary re-dating must never do."
            ),
            RollOverAddressWord.argument: addressWordHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        // Not a deploy — nothing reaches students — but it rewrites the date
        // on every page in the section, so it goes through the plan gate like
        // every other write and is undoable in one step.
        needsApproval: false
    )

    private static let addNextClassTool: AssistToolDefinition = AssistToolDefinition(
        name: "add_next_class",
        description: "TEACHERS SAY: \"add an entry for the next class\", \"add tomorrow's class page\", "
                   + "\"start the next class\", \"add the next class\", \"make a page for our next class\", "
                   + "\"set up next day's lesson\". Create the next class page in a section: it continues "
                   + "the unit the last class was in, and takes its date from the section's remembered "
                   + "timetable. Work out no numbers and no dates yourself — this tool does both. It starts "
                   + "unpublished, so students see nothing until the teacher publishes it.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        // Creates one unpublished page and writes over nothing, so it happens
        // when asked. Only deploying — the one act that reaches students and
        // that Plantoir cannot undo for them — waits for a button.
        needsApproval: false
    )

    // MARK: - Pointing a page at the curriculum
    //
    // The tools find the expectations and read out their FULL WORDING; which
    // ones fit a lesson is a judgement about meaning, and that judgement is
    // left to whoever is driving. Code cannot make it, and a tool that guessed
    // would put a teacher's name to a claim they never agreed to.

    private static let pageTitleHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string, description: "The page title, for example \"Movement Concepts\"."
    )

    /// Commas, not semicolons, and deliberately: an expectation code has no
    /// comma in it, and commas are what the Windows server's schema asks for.
    /// The one separator the two surfaces AGREE on, which is why it is worth
    /// recording rather than assuming.
    private static let codesHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .separatedList(separator: ","),
        description: "The expectation codes to add, separated by commas — for example \"A1.1, A2.2\"."
    )

    /// What courses are in this working folder.
    ///
    /// **MCP-ONLY, and the reason is the asymmetry between the two clients.**
    /// The local model is told which course and section it is working in by
    /// `AssistAgent.systemPrompt`, and its window is scoped to one section, so
    /// it never has to ask. A Claude Code session on the other end of
    /// `--mcp-stdio` is given a working FOLDER, which holds several courses,
    /// and the server answers only `initialize`, `tools/list` and
    /// `tools/call` — no `resources/list`, no `instructions`. So it has no way
    /// to find out what is there, and the first thing it does is guess a code
    /// or read raw folders. Being MCP-only, this costs the local surface
    /// nothing: routing accuracy is measured against the thirteen the model
    /// sees, and this is not one of them.
    ///
    /// Inherited from Windows (`PlantoirTools.ListCourses`), which has had it
    /// since before the mac's server existed.
    private static let listCoursesTool: AssistToolDefinition = AssistToolDefinition(
        name: "list_courses",
        description: "TEACHERS SAY: \"what courses do I have?\", \"list my courses\". List the courses "
                   + "in this working folder: the code, the name, which sections each one has, and where "
                   + "each deploys to. Call this first when a teacher mentions a course and you are not "
                   + "certain of its exact code — guessing a code reaches the wrong course silently.",
        parameters: [:],
        required: [],
        readOnly: true,
        needsApproval: false
    )

    /// How many days a unit needs, said once instead of five times.
    ///
    /// **The engine already shipped; only the door was missing.** "Add five
    /// more days to Unit 4" has reached `NextClassPlanner.plan(addingDays:
    /// toUnit:)` through a card phrasing since that phrasing was written — but
    /// `unit` and `days` are card-only keys, absent from `add_next_class`'
    /// schema, so no MCP client could ask for it. This publishes the same
    /// capability under a name of its own, which is how Windows has it.
    ///
    /// **No `firstDay`, and both platforms now agree.** Windows used to take
    /// one, defaulting to 1, described as "1 unless the earlier days already
    /// exist" — which is a question the caller has to answer by looking. The
    /// planner works it out instead: it continues from the last day that
    /// EXISTS in that unit, published or not, because a page a teacher has
    /// written and not yet shown anybody is still a day of the course and
    /// numbering over it would collide with a real file. An argument nobody
    /// can get wrong is better than one with a sensible default.
    ///
    /// Windows dropped theirs on 2026-09-09, having measured what the default
    /// cost: "add five more days to Unit 4" on a unit already holding Days 1–3
    /// planned Days 1–5, reported three as already there, and created TWO
    /// pages for a teacher who asked for five.
    private static let planAddClassesTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_add_classes",
        description: "Work out what adding several class pages to a unit would do, and change nothing. "
                   + "Shows what each page would be called and the day it would land on. Call this first "
                   + "and show the teacher what it said.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "unit": unitHelp,
            "howMany": howManyClassesHelp,
        ],
        required: ["course", "section", "unit", "howMany"],
        readOnly: true,
        needsApproval: false
    )

    private static let addClassesTool: AssistToolDefinition = AssistToolDefinition(
        name: "add_classes",
        description: "TEACHERS SAY: \"add five more days to Unit 4\". Add several class pages to a unit, "
                   + "dated to the days this section actually meets, continuing from the last day that unit "
                   + "already has. Call plan_add_classes first and show the teacher what it said.\n\n"
                   + "The pages arrive HIDDEN — empty skeletons for the teacher to write, which stay "
                   + "out of the site until they publish them. An existing page is never written over, the "
                   + "course is backed up first, and undo_last_change takes back what this created.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "unit": unitHelp,
            "howMany": howManyClassesHelp,
        ],
        required: ["course", "section", "unit", "howMany"],
        readOnly: false,
        needsApproval: false
    )

    /// Room for a class PART-WAY through a unit, not on the end of it.
    ///
    /// **The most dangerous thing on this surface, by its own engine's
    /// admission**: `ClassInsertionPlanner` renames the later days of a unit
    /// and rewrites every wikilink that pointed at them. That is why it is
    /// MCP-only — a person reads every step there — and why the write says
    /// plainly that "Undo that" cannot take it back once other classes moved.
    ///
    /// The engine has taken `unit`, `atDay` and `count` from the start; what
    /// was missing was any way to say them. Its one route was the fixed
    /// phrasing "duplicate <page> as my next class", which pins the insertion
    /// point to the day after a named page and the count to one.
    private static let planMakeRoomForClassesTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_make_room_for_classes",
        description: "Work out what making room part-way through a unit would do, and change nothing. "
                   + "Names every page that would be renamed, every class that would move to a later "
                   + "day, and every link that would be rewritten. Call this first and show the teacher "
                   + "what it said, in full — this moves more pages than anything else here.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "unit": unitHelp,
            "atDay": atDayHelp,
            "howMany": howManyRoomHelp,
        ],
        required: ["course", "section", "unit", "atDay"],
        readOnly: true,
        needsApproval: false
    )

    private static let makeRoomForClassesTool: AssistToolDefinition = AssistToolDefinition(
        name: "make_room_for_classes",
        description: "TEACHERS SAY: \"make room for a class at Unit 3, Day 4\". Insert one or more "
                   + "classes part-way through a unit: the later days of that unit are renumbered, every "
                   + "link that pointed at them is rewritten, the classes that follow move onto later "
                   + "class days, and the new pages arrive hidden.\n\n"
                   + "Call plan_make_room_for_classes FIRST and show the teacher what it said. The course "
                   + "is backed up first. Once other classes have moved, \"undo that\" can no longer take "
                   + "this back and the backup is the way out — so tell the teacher to look the section "
                   + "over in Plantoir before deploying anything.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "unit": unitHelp,
            "atDay": atDayHelp,
            "howMany": howManyRoomHelp,
        ],
        required: ["course", "section", "unit", "atDay"],
        readOnly: false,
        needsApproval: false
    )

    /// The distinction the local model is told and Claude Code was not.
    private static let explainPublishingTool: AssistToolDefinition = AssistToolDefinition(
        name: "explain_publishing",
        description: "Call this FIRST, before doing anything else with a section. It returns a short "
                   + "explanation of what publishing and deploying mean in Plantoir — say it to the "
                   + "teacher word for word. It answers once per section: after that it says so, and "
                   + "you should get straight on with what was asked rather than repeating it.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    /// A copy of a whole course, before somebody edits it by hand.
    ///
    /// **`readOnly: false` and NO plan twin, like `rebuild_preview`.** It has a
    /// side effect, so it is not read-only — but there is nothing to plan: a
    /// backup takes nothing away and changes nothing a teacher would want to
    /// approve. `AssistAgent` checks whether a twin exists before offering a
    /// plan and executes directly when there is none, so this is a supported
    /// shape rather than a gap.
    ///
    /// It exists even though `backUpOnceForThisConversation` already saves a
    /// copy before the assistant's first write, and Windows' own description
    /// says why: the case it does not cover is "edits you make DIRECTLY rather
    /// than through these tools" — a Claude Code session about to change
    /// Markdown with its own file tools, which no automatic backup sees.
    private static let backUpCourseTool: AssistToolDefinition = AssistToolDefinition(
        name: "back_up_course",
        description: "Make a full copy of one course, which the teacher can restore from inside "
                   + "Plantoir. Do this before any bulk editing of a course's files — INCLUDING "
                   + "edits you make directly rather than through these tools, which nothing else "
                   + "backs up. Course folders are not in version control, so a copy is the only "
                   + "way back.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        needsApproval: false
    )

    private static let atDayHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .integer,
        description: "The day number the new class takes. That day and every later day in the unit are "
                   + "renumbered to make room."
    )

    private static let howManyRoomHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .integer,
        description: "How many classes to make room for. Leave empty for one."
    )

    private static let unitHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .integer,
        description: "The unit number to add days to, for example 4."
    )

    private static let howManyClassesHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .integer,
        description: "How many class pages to add to that unit."
    )

    // MARK: - What Windows had first (#1244), MCP only

    private static let listRecentChangesTool: AssistToolDefinition = AssistToolDefinition(
        name: "list_recent_changes",
        description: "List what this conversation has changed, newest first, so the teacher can see what could be "
                   + "taken back. This history is only kept while this conversation is open. Anything older lives in "
                   + "Plantoir's Backups list, which is made before a conversation's first change.",
        parameters: [:],
        required: [],
        readOnly: true,
        needsApproval: false
    )

    private static let readTimetableTool: AssistToolDefinition = AssistToolDefinition(
        name: "read_timetable",
        description: "Read one block's class meetings out of a school timetable, changing nothing. Returns each meeting's "
                   + "number and date, plus the days that are NOT teaching days (mod breaks, intersessions, exams, "
                   + "closing). Call this before planning a re-date so you can see the shape of the year and decide "
                   + "which lesson belongs on which day — that choice depends on what is in each lesson, and the tools "
                   + "cannot see that.",
        parameters: [
            "timetable": timetableHelp,
            "block": blockHelp,
            "firstDay": firstDayHelp,
            "startYear": startYearHelp,
        ],
        required: ["timetable", "block"],
        readOnly: true,
        needsApproval: false
    )

    private static let timetableHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "A link to the timetable spreadsheet, or the path to a CSV of it on this computer. "
                   + "A Google Sheets link works if the sheet is shared so anyone with the link can view it."
    )

    private static let blockHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "The block or section letter the teacher is timetabled in, for example F."
    )

    private static let firstDayHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "The first day of class, as YYYY-MM-DD. Meetings before it are ignored — a block runs "
                   + "all year, a section does not. Leave empty to use the whole block."
    )

    private static let startYearHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .integer,
        description: "The calendar year the school year starts in. Leave empty to work it out from "
                   + "today's date."
    )

    private static let meetingNumbersHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .separatedList(separator: ","),
        description: "Meeting numbers, one for each entry in `pages`, in the same order, separated by commas."
    )

    /// `thing` is what each class takes: a date on file, or a meeting.
    private static func classesToDateHelp(taking thing: String) -> AssistSchemaProperty {
        return AssistSchemaProperty(
            kind: .separatedList(separator: ";"),
            description: "Class page titles, in the order they are taught, separated by semicolons. Leave empty to "
                       + "give the classes the \(thing)s in order, the first class the first \(thing)."
        )
    }

    /// Classes ▸ Roll Over…, with the new year's timetable. Its plan is
    /// `plan_re_date_classes`, which takes the same timetable.
    private static let rollOverSectionTool: AssistToolDefinition = AssistToolDefinition(
        name: "roll_over_section",
        description: "Start a section again for a new year, after the teacher has copied the course from a prior one. "
                   + "Re-dates every class onto the new timetable, moves each lesson's materials with it, and moves the "
                   + "year-round pages — what Key Links points at — to the first day of class. Curriculum pages are left "
                   + "alone, because Plantoir dates those itself on every build. "
                   + "Also cuts the section loose from last year's website so the next deploy makes a new one rather "
                   + "than overwriting it. The course is backed up first, automatically. "
                   + "\n\nAsk the teacher two things before calling this: what the first day of class is, and where their "
                   + "timetable spreadsheet is. Call plan_re_date_classes first, with the same timetable and with "
                   + "website \"new\", and show them the dates. "
                   + "\n\nThis deliberately does NOT hide anything: the teacher should preview the site and check the "
                   + "dates and structure before deciding what students see. Afterwards the section has to be deployed "
                   + "once from Plantoir, where the teacher chooses what the new site is called.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "timetable": timetableHelp,
            "block": blockHelp,
            "pages": classesToDateHelp(taking: "meeting"),
            "meetings": meetingNumbersHelp,
            "firstDay": firstDayHelp,
            "startYear": startYearHelp,
            RollOverAddressWord.argument: AssistSchemaProperty(
                kind: .string,
                description: "Only after this tool has asked for it: the short word the teacher chose to tell the new "
                           + "website's address from the old one, letters and digits, at most 12. Never choose it for them."
            ),
        ],
        required: ["course", "section", "timetable", "block"],
        readOnly: false,
        // Backed up first and one step, like `re_date_classes`; only
        // deploying waits for a button.
        needsApproval: false
    )

    private static let classesToBringIntoDateHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .separatedList(separator: ";"),
        description: "Class page titles whose linked pages should be brought into date, separated by semicolons. "
                   + "Leave empty for all."
    )

    private static let planSyncPageDatesTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_sync_page_dates",
        description: "Work out what bringing a lesson's materials into date with the lesson would do, WITHOUT changing "
                   + "anything. This is the fix for the date problems the other tools report — when a class is dated in "
                   + "June but the concept page it links to is dated in November, this brings the concept to the class. "
                   + "Name classes to fix just those; name none to bring every page into line with the earliest class "
                   + "that links to it. Always show the teacher the result before using sync_page_dates.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "classes": classesToBringIntoDateHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let syncPageDatesTool: AssistToolDefinition = AssistToolDefinition(
        name: "sync_page_dates",
        description: "Set the date of the pages a class links to, to match that class. The course is backed up first, "
                   + "automatically. Only call this after plan_sync_page_dates and after the teacher has agreed. "
                   + "This changes dates only — nothing is published, and no page's visibility changes.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "classes": classesToBringIntoDateHelp,
        ],
        required: ["course", "section"],
        readOnly: false,
        needsApproval: false
    )

    // MARK: - Plantoir's guides (#1243), MCP only

    /// The names are the folders under `support/agent_guidance/skills`, which
    /// `GuideToolTests` holds this list equal to.
    private static let readGuideTool: AssistToolDefinition = AssistToolDefinition(
        name: "read_guide",
        description: "Read one of Plantoir's guides by its exact name. A long guide comes in parts: read every "
                   + "part before you write. The guides say how to write what a "
                   + "class website can show and what a teacher prints. Whenever you are told to read or follow a "
                   + "plantoir guide or skill, read it with this tool: you do not need to open its file. Changes "
                   + "nothing. The guides:"
                   + "\n- plantoir-app-recordings"
                   + "\n- plantoir-handouts"
                   + "\n- plantoir-math-graphs"
                   + "\n- plantoir-page-authoring"
                   + "\n- plantoir-printing"
                   + "\n- plantoir-quizzes"
                   + "\n- plantoir-runnable-code"
                   + "\n- plantoir-test-authoring"
                   + "\n- plantoir-unit-planning",
        parameters: [
            "guide": AssistSchemaProperty(
                kind: .string,
                description: "The guide's exact name, for example plantoir-page-authoring."
            ),
            "part": AssistSchemaProperty(
                kind: .integer,
                description: "Which part of a long guide, counting from 1. Leave it out for the first."
            ),
        ],
        required: ["guide"],
        readOnly: true,
        needsApproval: false
    )

    // MARK: - Handouts and vocabulary sets (#1254), MCP only

    private static let materialsFolderHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "The folder the file is in, outside every course: the course's folder for materials, by its name "
                   + "when it is in the working folder, or by its whole path."
    )

    private static let typesetPDFTool: AssistToolDefinition = AssistToolDefinition(
        name: "typeset_pdf",
        description: "Make a .tex file into a PDF, put beside it with the same name; a PDF already there is replaced. "
                   + "For handouts, quizzes and vocabulary sets the teacher prints, never for a page of a website. "
                   + "Everything needed is in Plantoir, so install nothing: Tectonic (LaTeX with XeTeX), Pygments for "
                   + "the minted package, Latin Modern, and the fonts Noto Sans, Noto Sans SC, Noto Sans TC, Noto "
                   + "Sans JP and Noto Sans KR. The folder must be outside every course. A file the .tex file reads "
                   + "must be in the same folder or a folder inside it. Says "
                   + "how many pages it made, and what Tectonic warned about or stopped at. The first time can take "
                   + "several minutes.",
        parameters: [
            "folder": materialsFolderHelp,
            "file": AssistSchemaProperty(
                kind: .string,
                description: "The .tex file's name in that folder, or its path inside it."
            ),
        ],
        required: ["folder", "file"],
        readOnly: false,
        needsApproval: false
    )

    private static let pictureOfPDFPageTool: AssistToolDefinition = AssistToolDefinition(
        name: "picture_of_pdf_page",
        description: "Make a picture of one page of a PDF and say where the picture is, so you can open it and look "
                   + "at the page. Look at every page you made with typeset_pdf before you say it is done. Changes "
                   + "nothing in the folder.",
        parameters: [
            "folder": materialsFolderHelp,
            "file": AssistSchemaProperty(
                kind: .string,
                description: "The PDF's name in that folder, or its path inside it."
            ),
            "page": AssistSchemaProperty(
                kind: .integer,
                description: "Which page, counting from 1."
            ),
        ],
        required: ["folder", "file", "page"],
        readOnly: true,
        needsApproval: false
    )

    // MARK: - The How I Teach page (#209), MCP only

    private static let readHowITeachTool: AssistToolDefinition = AssistToolDefinition(
        name: "read_how_i_teach",
        description: "Read the teacher's How I Teach page for a course: their own account of how the course "
                   + "is taught. Read it before drafting or revising any page in the course, and keep to it. "
                   + "If there is none yet, it says how to offer to draft one. Changes nothing.",
        parameters: [
            "course": courseHelp,
        ],
        required: ["course"],
        readOnly: true,
        needsApproval: false
    )

    private static let howITeachTextHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "The whole page, in Markdown, as the teacher agreed to it — words only, with no --- "
                   + "settings block at the top."
    )

    /// A MARK, never a boolean: this surface carries no boolean anywhere, and
    /// a mark is tied to the exact bytes the plan described, so a page edited
    /// since the plan is not replaced (`howITeachPage.tools.replacingIsAMarkNotABoolean`).
    private static let howITeachReplacingHelp: AssistSchemaProperty = AssistSchemaProperty(
        kind: .string,
        description: "Only when replacing a page the teacher already has: the mark plan_write_how_i_teach "
                   + "gave for it, passed only after the teacher agreed to replace their page. Leave empty "
                   + "for a new page."
    )

    private static let planWriteHowITeachTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_write_how_i_teach",
        description: "Shows where the teacher's How I Teach page would be saved and whether it replaces one "
                   + "they already have, changing nothing. Use it before write_how_i_teach, and show the "
                   + "teacher the whole text.",
        parameters: [
            "course": courseHelp,
            "text": howITeachTextHelp,
            "replacing": howITeachReplacingHelp,
        ],
        required: ["course", "text"],
        readOnly: true,
        needsApproval: false
    )

    private static let writeHowITeachTool: AssistToolDefinition = AssistToolDefinition(
        name: "write_how_i_teach",
        description: "Save the teacher's How I Teach page for a course, once they have read the whole text "
                   + "and agreed. Call plan_write_how_i_teach FIRST. The course is backed up first, and the "
                   + "page is never put on the website.",
        parameters: [
            "course": courseHelp,
            "text": howITeachTextHelp,
            "replacing": howITeachReplacingHelp,
        ],
        required: ["course", "text"],
        readOnly: false,
        // Backed up first and taken back by `undo_last_change`, as every
        // write on this surface is; the teacher agreed to the text in the
        // conversation, and the write refuses to replace their page without
        // the mark its plan gave.
        needsApproval: false
    )

    private static let listCurriculumExpectationsTool: AssistToolDefinition = AssistToolDefinition(
        name: "list_curriculum_expectations",
        description: "List this course's curriculum expectations with their FULL WORDING, changing nothing. "
                   + "Call this when a teacher asks you to point a page at the expectations it covers. Read "
                   + "the page first, then read these, then decide which genuinely fit — that judgement is "
                   + "yours to make and the tools cannot make it. Propose the codes to the teacher with your "
                   + "reasons and let them choose; do not add expectations they have not agreed to.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "matching": AssistSchemaProperty(
                kind: .string,
                description: "Only list expectations whose code or wording contains this. Leave empty for all."
            ),
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let planCurriculumMentionsTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_curriculum_mentions",
        description: "Work out what adding curriculum transclusions to a page would do, changing nothing. "
                   + "Show the teacher what it says — it quotes each expectation's wording so they can tell "
                   + "whether it fits their lesson without looking it up — then wait for them to agree.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "page": pageTitleHelp,
            "codes": codesHelp,
        ],
        required: ["course", "section", "page", "codes"],
        readOnly: true,
        needsApproval: false
    )

    // MARK: - The start of the year (#96)

    private static let planPrepareForStartOfYearTool: AssistToolDefinition = AssistToolDefinition(
        name: "plan_prepare_for_start_of_year",
        description: "Work out what getting a section ready for the start of the year would do, changing "
                   + "nothing. Lists every page that would be hidden and why, what stays, the links "
                   + "that would lead to hidden pages, and the plan code prepare_for_start_of_year needs.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
        ],
        required: ["course", "section"],
        readOnly: true,
        needsApproval: false
    )

    private static let prepareForStartOfYearTool: AssistToolDefinition = AssistToolDefinition(
        name: "prepare_for_start_of_year",
        description: "TEACHERS SAY: \"get ready for the start of the year\", \"put everything after the "
                   + "first class into draft\", \"hide every class past Day 1\". Hide every class after "
                   + "the first, with the pages only later classes use, leaving the first "
                   + "class, the pages it links to, Key Links and the pages it lists, folder pages and "
                   + "curriculum pages as they are. Call plan_prepare_for_start_of_year FIRST, show the "
                   + "teacher the whole plan and wait for them to agree; then pass the code the plan "
                   + "gave. The course is backed up first, and undo_last_change takes it back. Nothing "
                   + "reaches students until they deploy.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            // NOT required, deliberately (the plan review's M4): a call
            // without it has to be REACHABLE, because the answer to it is
            // the plan and its code rather than an error the client cannot
            // act on — and the contract's scenario for exactly that call is
            // unrunnable through a real MCP client if the schema forbids it.
            "planCode": AssistSchemaProperty(
                kind: .string,
                description: "The code on the line that starts \"Plan code:\" in the plan "
                           + "plan_prepare_for_start_of_year gave, for example \"3f9a1c07\". Without it, or if the section has changed since, "
                           + "nothing is changed and the current plan comes back instead."
            ),
        ],
        required: ["course", "section"],
        readOnly: false,
        // Not a deploy — nothing reaches students — and it has a plan gate
        // of its own (the code) and an undo, the same reasoning as
        // `re_date_classes`.
        needsApproval: false
    )

    private static let addCurriculumMentionsTool: AssistToolDefinition = AssistToolDefinition(
        name: "add_curriculum_mentions",
        description: "Add transclusions of curriculum expectations to a page, inside the curriculum markers "
                   + "so a course installed without curriculum still builds. Call plan_curriculum_mentions "
                   + "FIRST and get the teacher's agreement to the specific codes. Changes nothing else on "
                   + "the page, and changes no page's visibility. The course is backed up first.",
        parameters: [
            "course": courseHelp,
            "section": sectionHelp,
            "page": pageTitleHelp,
            "codes": codesHelp,
        ],
        required: ["course", "section", "page", "codes"],
        readOnly: false,
        // Backed up before it writes and taken straight back by
        // `undo_last_change`, so it happens when asked. Only deploying — the
        // one act that reaches students and that Plantoir cannot undo for
        // them — waits for a button.
        needsApproval: false
    )

}
