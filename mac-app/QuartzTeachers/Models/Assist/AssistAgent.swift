import Foundation
import Observation

/// The conversation loop: what the teacher said, what the model chose, what
/// ran, and what came back.
///
/// The safety rules do NOT live here. They live in the tools — which is what
/// lets the built-in assistant and Claude Code drive the same server without
/// the rules drifting between them. This type's job is to route, to hold the
/// gate open for the one act that needs a button, and to keep the transcript.
@Observable
@MainActor
final class AssistAgent {

    // MARK: - Types

    /// One line of the conversation as the teacher sees it.
    struct Entry: Identifiable, Equatable {
        let id: UUID = UUID()
        let speaker: Speaker
        let text: String

        /// What unfolding this line shows, when there is more worth showing.
        ///
        /// A count is not something a teacher can act on: "1 broken link"
        /// says something is wrong and nothing about where. The list is the
        /// answer, and it belongs behind a disclosure rather than in the flow
        /// of the conversation, which is why the line stays one line.
        var detail: String? = nil

        /// The pages a publish or a hide changed, listed under the line; none
        /// when the line names the one page (#1001, ruling 304.11).
        var changedPages: [AssistChangedPages.Row] = []

        enum Speaker: Equatable {
            case teacher
            case assistant
            case toolResult(name: String)
            case problem
        }
    }

    /// A write waiting for the teacher to say yes.
    struct PendingApproval: Equatable {
        let call: AssistToolCall
        let explanation: String
    }

    /// What the agent is doing.
    enum Activity: Equatable {
        case idle
        case thinking
        case running(toolName: String)
        case waitingForApproval
    }

    // MARK: - Stored properties

    /// The conversation, oldest first.
    private(set) var entries: [Entry] = []

    /// What it is doing now.
    private(set) var activity: Activity = .idle

    /// The deploy waiting on a button, if any.
    private(set) var pendingApproval: PendingApproval?

    /// The course and section this window is about.
    let courseCode: String
    let sectionNumber: Int

    /// What the course calls a class, for the activity lines (#1031).
    private let noun: ClassNoun

    /// Where requests go.
    private let client: AssistModelClient

    /// What can be run.
    private let tools: AssistToolRunner

    /// Whether writes are shown before they happen.
    let planMode: AssistPlanMode

    /// The most times one teacher action may ask the model (#689).
    ///
    /// A small model that has lost the thread repeats itself rather than
    /// stopping, and until #689 nothing on the mac ended that: a read hands
    /// back for another lap, and a model that kept choosing the same read
    /// would ask, read and ask again for as long as the window stayed open,
    /// with nothing said to the teacher. Six is Windows' number
    /// (`MostStepsPerTurn`, there since that agent was written), so neither
    /// app's teachers meet a different limit, and it is the number in
    /// `contracts/shared-rules.json` → `assistantLapLimit`, which a test pins
    /// this against. Reading, planning and then acting is three; a turn
    /// that has not finished in six has gone round, not forward. What was
    /// rejected, and why, is in documentation/10-local-ai-assistant.md →
    /// "A turn asks the model at most six times (#689)".
    static let mostModelRequestsPerTurn: Int = 6

    /// The messages actually sent, including tool results.
    ///
    /// Readable from a test, not writable: two things about the user message
    /// are measured findings rather than preferences — the dateline goes on
    /// the END (prepending it cost 15 points of routing accuracy) and it
    /// carries the runner's day rather than a second reading of the clock —
    /// and neither could be asserted while this was private.
    private(set) var messages: [AssistMessage] = []

    /// How long `messages` was when the teacher's current turn began.
    ///
    /// The mark an abandoned turn is wound back to. Taken at the top of
    /// `say()` rather than beside the user message, so it is right for the
    /// fixed-phrase branch too — that one runs a tool without ever appending
    /// a user message, and the tool result it leaves behind belongs to the
    /// same turn.
    ///
    /// Readable from a test since #689, which pins that Go moves it past the
    /// approved call's result.
    private(set) var messageCountAtTheStartOfTheTurn: Int = 0

    /// What the teacher typed this turn, trimmed, BEFORE the date line was
    /// put on the end of it.
    ///
    /// Kept because nothing else keeps it: what goes into `messages` is the
    /// sentence and the date line together, and recomputing the date line to
    /// take it off again would read the clock a second time — the very thing
    /// `withTheDaySettled` exists to prevent. Read by
    /// `theReplyIsTheRequestBackAgain`, so that a model echoing the sentence
    /// WITHOUT the parenthetical is recognised as the same fault.
    ///
    /// Emptied when Go moves the turn past the approved call's result
    /// (#689), as Windows' `Approve` empties `_typedThisTurn`: a lap after
    /// Go begins with a tool result, not with anything the teacher typed,
    /// so settlers S1 and S3 have no sentence to read there. Readable from
    /// a test, which pins that.
    private(set) var sentenceThisTurnBeganWith: String = ""

    /// How many times this turn has asked the model so far (#689).
    ///
    /// A "turn" is one thing the teacher did: a sentence (`say`) or Go
    /// (`approvePending`), and both put it back to nought. Counted at the
    /// one place every request is made, `think()`, because a turn re-enters
    /// it from two places — a read handing back (`execute`) and a tool
    /// name that exists nowhere ("There is no tool by that name.", in
    /// `run(settledCall:)`) — and a cap on either alone would leave the
    /// other unbounded.
    private var modelRequestsThisTurn: Int = 0

    /// Whether the previous turn in this window was an Undo (#899 u7-16):
    /// "put it back" said straight after one is Edit ▸ Redo. Set by the turn
    /// that ran `undo_last_change` and moved a step, cleared at the start of
    /// every other turn; no timer.
    private(set) var previousTurnWasAnUndo: Bool = false

    /// Where the record of each turn is written. Replaceable so a test can
    /// point it somewhere of its own.
    var reportStore: ProblemReportStore = ProblemReportStore.standard

    // MARK: - Computed properties

    /// The tool surface for this window, with the examples naming the real
    /// course rather than a placeholder.
    private var toolDefinitions: [AssistToolDefinition] {
        var named: [AssistToolDefinition] = []
        for definition in tools.definitions {
            named.append(definition.namingTheRealCourse(courseCode))
        }
        return named
    }

    /// The course whose copy the assistant is saving right now, for the line
    /// under the three dots (#351); nil the rest of the time.
    var courseBeingBackedUp: String? {
        return tools.courseBeingBackedUp
    }

    /// Whether a teacher can type right now.
    var isBusy: Bool {
        return activity != .idle
    }

    /// Whether what is waiting is a DEPLOY rather than an ordinary plan.
    ///
    /// The two read differently to a teacher and should look different: a
    /// deploy puts work in front of students straight away (Undo Deploy takes
    /// it back, but not what they have already seen), while a plan is the
    /// assistant checking it understood.
    var pendingIsDeploy: Bool {
        guard let pending = pendingApproval else {
            return false
        }
        return tools.definition(named: pending.call.function.name)?.needsApproval ?? false
    }

    // MARK: - Initializer

    init(courseCode: String,
         sectionNumber: Int,
         client: AssistModelClient,
         tools: AssistToolRunner,
         planMode: AssistPlanMode,
         noun: ClassNoun = .class) {
        self.noun = noun
        self.courseCode = courseCode
        self.sectionNumber = sectionNumber
        self.client = client
        self.tools = tools
        self.planMode = planMode
        messages = [AssistMessage.system(
            AssistAgent.systemPrompt(course: courseCode, section: sectionNumber, noun: noun)
        )]
        // So that winding a turn back can never reach past the system prompt,
        // even if something were ever to reach `think()` without `say()`.
        messageCountAtTheStartOfTheTurn = messages.count
    }

    // MARK: - Functions

    /// Take what the teacher typed and see it through.
    func say(_ text: String) async {
        // The settings window and this one are open at the same time, so the
        // answer is read fresh rather than remembered from when the
        // conversation started.
        planMode.followTheSetting()

        let trimmed: String = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.isEmpty {
            return
        }
        // Where this turn starts, so a turn that has to be abandoned can be
        // wound back to exactly here. See `sayTheAnswerDidNotFinish`.
        messageCountAtTheStartOfTheTurn = messages.count
        sentenceThisTurnBeganWith = trimmed
        modelRequestsThisTurn = 0
        entries.append(Entry(speaker: .teacher, text: trimmed))

        // Recorded HERE — the moment the teacher's words are accepted, before
        // ANY branch below can decide what happens to them.
        //
        // This sat lower down, just before the message went to the model, and
        // that was wrong twice over. A sentence matching a fixed shape returns
        // early and never reaches the model at all, so a whole class of input
        // left no trace; and an engine that failed, or one still thinking when
        // the teacher gave up, lost the sentence that caused the trouble. The
        // rule the two share: **record what the teacher did where they did it,
        // above every branch, not at any later point that can be skipped.**
        ActivityTrail.note(
            .assistantAsked,
            AssistTurnRecord.askedLines(
                prompt: trimmed,
                courseCode: courseCode,
                sectionNumber: sectionNumber,
                at: Date()
            ),
            wholeLine: true
        )

        // "Redo that", and "put it back" straight after an Undo: Edit ▸ Redo
        // on this window's working folder, matched here before the model
        // sees the message (#899 u7-16, Russell 2026-11-14), and never put
        // in `messages`, so nothing the model is shown changes.
        let straightAfterAnUndo: Bool = previousTurnWasAnUndo
        previousTurnWasAnUndo = false
        if AssistCardCommand.isARedo(trimmed, straightAfterAnUndo: straightAfterAnUndo) {
            if await redoAsTheEditMenuDoes() {
                return
            }
        }

        // "What does Unit 2, Day 3 in SPH3U section 1 link to?", typed in
        // another course's window (#167). A card binds THIS window's course
        // into its call unconditionally, so the question is refused here, in
        // code, with the sentence a model-named course gets — nothing is read,
        // and the model is not asked.
        if case .anotherCourse(let named) = AssistCardCommand.linksQuestion(
            trimmed, windowCourse: courseCode, windowSection: sectionNumber
        ) {
            sayALinksQuestionNamedAnotherCourse(named)
            return
        }

        // The fixed shapes never reach the model — see AssistCardCommand for
        // the measurement that decided this.
        var matched: AssistCardCommand? = AssistCardCommand.matching(
            trimmed,
            numberedPageWord: tools.numberedPageWord(forCourse: courseCode),
            windowCourse: courseCode,
            windowSection: sectionNumber
        )
        // "What does The Water Cycle link to?" — a phrase beginning "the" is a
        // page title when this section has a page called that, and is then
        // answered in code like any other; otherwise it is a description
        // ("the quiz") and goes to the model (#167 fix review F2).
        if matched == nil,
           case .onlyIfAPageIsCalled(let title) = AssistCardCommand.linksQuestion(
               trimmed, windowCourse: courseCode, windowSection: sectionNumber
           ),
           tools.sectionHasAPage(called: title, course: courseCode, section: sectionNumber) {
            matched = AssistCardCommand.readLinks(of: title)
        }
        if let command = matched {
            // Built and SETTLED before the line is written, and then run
            // without being settled again. The order is the whole point: the
            // matcher is clock-free, so "deploy at 6:30 am" arrives here as
            // "06:30" and the day it means does not exist until the settler
            // has run. Writing the line first would record a time with no day
            // on it; settling twice would read the clock twice, which is the
            // bug `withTheDaySettled` exists to prevent.
            let call: AssistToolCall = settled(AssistToolCall(
                id: UUID().uuidString,
                type: "function",
                function: AssistToolCall.Function(
                    name: command.toolName,
                    arguments: encode(command.arguments)
                )
            ))
            // Worth its own line: "why did it not think about what I said?"
            // is answered by this and by nothing else in the trail.
            ActivityTrail.note(
                .assistantMatchedAFixedPhrase,
                AssistAgent.matchedInCodeLine(for: call),
                course: courseCode,
                section: sectionNumber
            )
            await run(settledCall: call)
            return
        }

        // "Deploy at 6:30" — morning or evening, and nobody can tell which.
        // Asked here, in code, rather than handed to the model, which answered
        // that shape of sentence with an IMMEDIATE deploy on the smaller
        // assistant (issue #194). The teacher's sentence and the question go
        // into the transcript only — never into `messages` — so the model
        // never sees either, on this turn or any later one: the answer is one
        // of the two sentences the question names, and that turn matches in
        // code above. Nothing is waiting afterwards, so there is no state to
        // clear if the teacher asks something else instead.
        if let question = AssistCardCommand.morningOrEvening(trimmed) {
            entries.append(Entry(
                speaker: .assistant,
                text: AssistWording.morningOrEvening(
                    clock: question.clock,
                    sayMorning: question.sayMorning,
                    sayEvening: question.sayEvening
                )
            ))
            ActivityTrail.note(
                .assistantMatchedAFixedPhrase,
                AssistAgent.askedMorningOrEveningLine,
                course: courseCode,
                section: sectionNumber
            )
            return
        }

        // "Schedule a deploy" with no time it can set (#449, from Windows'
        // #424): never a deploy now, and never the model, which sent this
        // shape of sentence to deploy_section 10 of 10 on Windows. Asked in
        // code, transcript only, nothing set — the same shape as the
        // morning-or-evening question above, and in the same place in the
        // order as on Windows.
        if AssistCardCommand.asksWhenToSchedule(trimmed) {
            entries.append(Entry(speaker: .assistant, text: AssistWording.scheduleADeployNeedsATime))
            ActivityTrail.note(
                .assistantMatchedAFixedPhrase,
                AssistAgent.askedWhenToScheduleLine,
                course: courseCode,
                section: sectionNumber
            )
            return
        }

        // "Deploy at 6.30 pm", "deploy at 6:30 tonight" — a time the app can
        // read but does not set, answered with the one sentence to type
        // instead (issue #277). The same shape as the question above, for the
        // same reason: every such sentence reached deploy_section 10 of 10 on
        // the smaller assistant. Transcript only, never `messages`; nothing is
        // set, and nothing waits for the answer — the sentence it names
        // matches in code on the next turn.
        if let respelling = AssistCardCommand.timeToSayAs(trimmed) {
            entries.append(Entry(
                speaker: .assistant,
                text: AssistWording.sayTheTimeAs(
                    written: respelling.written,
                    say: respelling.say,
                    onlyDifference: respelling.onlyDifference
                )
            ))
            ActivityTrail.note(
                .assistantMatchedAFixedPhrase,
                AssistAgent.askedToSayTheTimeAsLine,
                course: courseCode,
                section: sectionNumber
            )
            return
        }

        // The date goes on the END of the message. Prepended, the same line
        // cost 15 points of routing accuracy on the Windows measurements —
        // the position really is the finding, not the presence.
        messages.append(AssistMessage.user("\(trimmed) \(AssistAgent.dateline(on: tools.today))"))
        await think()
    }

    /// The teacher declined to give their class dates. Said back in the
    /// transcript, so a conversation reads as one somebody took part in.
    ///
    /// `noun` is what the course calls one of its pages (#267). The line goes
    /// into the transcript only — never into `messages` — so a club's
    /// "meeting" never reaches the model.
    func noteDatesDeclined(noun: ClassNoun = .class) {
        entries.append(Entry(speaker: .teacher, text: AssistWording.cancelled))
        entries.append(Entry(speaker: .assistant, text: AssistWording.datesNotGivenYet(for: noun)))
    }

    /// Approve the waiting deploy.
    func approvePending() async {
        guard let pending = pendingApproval else {
            return
        }
        // What the teacher chose is part of the history, in their own bubble.
        // Reading back a conversation where the assistant asked and nothing
        // answered — but something plainly happened — is worse than not being
        // able to read it back at all.
        entries.append(Entry(
            speaker: .teacher,
            text: pendingIsDeploy ? AssistWording.deployAccepted : AssistWording.planAccepted
        ))
        pendingApproval = nil
        planMode.recordAccepted()
        // Go is a teacher action of its own, so it gets its own six (#689),
        // as Windows' `Approve` does.
        modelRequestsThisTurn = 0
        await execute(call: pending.call, approvedByTheTeacher: true)
    }

    /// Decline the waiting deploy.
    func declinePending() {
        guard let pending = pendingApproval else {
            return
        }
        // Read before the pending call is cleared, because the answer depends
        // on which of the two things was being asked about.
        let wasDeploy: Bool = pendingIsDeploy
        entries.append(Entry(speaker: .teacher, text: AssistWording.cancelled))
        pendingApproval = nil
        activity = .idle
        // A Cancel resets the run of accepted plans. Somebody who has just
        // stopped the assistant doing the wrong thing should not then be
        // asked whether they would like it to stop asking.
        planMode.recordCancelled()
        messages.append(AssistMessage.toolResult(
            callID: pending.call.id,
            name: pending.call.function.name,
            text: "The teacher decided not to. Nothing was done."
        ))
        // A cancelled DEPLOY is answered with the fact and nothing else.
        // "Left as it was — nothing was changed." is true and reassuring about
        // a thing nobody was worried about: a teacher who has just pressed
        // Cancel knows nothing was changed, and being reassured of it reads as
        // the assistant explaining itself. A cancelled PLAN keeps that wording,
        // because there the reassurance is the answer — the plan described
        // changes to pages, and "nothing was changed" is the part in doubt.
        entries.append(Entry(
            speaker: .assistant,
            text: wasDeploy ? AssistWording.deployWasCancelled : AssistWording.planWasCancelled
        ))
    }

    /// Ask the model what to do next, then do it.
    private func think() async {
        // The lap cap (#689), at the ONE place a request is made. The
        // request that would be the seventh is never sent.
        if modelRequestsThisTurn >= AssistAgent.mostModelRequestsPerTurn {
            sayItWentRoundWithoutFinishing()
            return
        }
        modelRequestsThisTurn += 1
        activity = .thinking
        let askedAt: Date = Date()
        do {
            let answer: AssistReply = try await client.reply(
                messages: messages, tools: toolDefinitions
            )
            let reply: AssistMessage = answer.message

            // Recorded whatever happens to the turn below: the count of what
            // the model wrote is the evidence that it ran away, and a turn
            // thrown away is exactly the turn somebody reading a problem
            // report needs to see.
            // Settler S1 (#449, Windows' #424): a deploy-NOW answer to a
            // sentence that named a later time. Decided HERE, before the turn
            // is recorded, so the trail's chose-a-tool line never says it
            // waited for the button on a turn that puts no button up.
            let asksForATimeInstead: Bool = AssistAgent.isADeployNowForALaterTime(
                reply, typed: sentenceThisTurnBeganWith
            )
            recordTurn(reply: answer, askedAt: askedAt, asksForATimeInstead: asksForATimeInstead)

            // ABOVE the tool-call branch, because a reply the engine stopped
            // part way is not an instruction and is not something to read out
            // either.
            //
            // What the model was about to write next is unknowable, and for a
            // tool that changes pages the difference between "the four pages
            // you named" and the first four of forty is the whole of what was
            // asked. **Parsing is not the check.** Measured on this Mac
            // (llama.cpp b10435, the smaller assistant): the arguments object
            // is closed before the `</tool_call>` wrapper, so there is a
            // window one or two tokens wide where a generation was stopped
            // short and its arguments nevertheless parse perfectly — a
            // `deploy_section` call cut off at 28 tokens parsed as
            // `{"course": "VVH2O", "section": 1}`. And `undo_last_change`
            // takes no arguments at all, so a call to it cut off before it
            // wrote anything is readable by any check and would simply RUN.
            // The reason the turn ended is the only thing that catches those.
            //
            // The other branch matters just as much: cut off before the tool
            // name was parseable, the same measurement put a raw
            // `<tool_call>\n{\n"name": "publi` fragment in `content`, which
            // the plain-text branch below would print into the transcript.
            if answer.wasCutOff {
                sayTheAnswerDidNotFinish(
                    tool: reply.toolCalls?.first?.function.name, stoppedByTheEngine: true
                )
                return
            }

            if let calls = reply.toolCalls, let first = calls.first {
                // A tool that EXISTS but was not on the list this model was
                // shown (#327): refused before anything else looks at the
                // call. The window offers the local model thirteen tools; the
                // runner can run thirty-two, because the same runner answers
                // Claude Code over MCP. Until this, a name from the other
                // nineteen simply ran — `add_curriculum_mentions` with no plan
                // at all, since its twin's name was derived wrong, and
                // `re_date_classes`, kept off the local list precisely
                // because re-dating two hundred pages is too large a change to
                // reach through a router that is right four times in five.
                // What the model was not offered is not an answer, whatever
                // its arguments say, so this sits above the readability and
                // course gates rather than letting them word the refusal.
                //
                // A name that exists NOWHERE is left alone, deliberately: it
                // still reaches "There is no tool by that name." below, which
                // is documented behaviour this issue did not set out to
                // change. Cards never pass through here — a matched phrasing
                // goes straight to `run(settledCall:)` — so the tools only a
                // card reaches keep working.
                if tools.definition(named: first.function.name) != nil,
                   !wasOffered(toolNamed: first.function.name) {
                    sayTheModelNamedAToolItWasNotOffered(first.function.name)
                    return
                }

                // Arguments that cannot be read, with the turn finishing
                // normally: a small model writing bad JSON of its own accord.
                // Same answer — running a call whose arguments were lost means
                // running it against no course, which used to produce a
                // refusal reading as though the teacher's sentence was the
                // problem.
                //
                // And arguments that say NOTHING, for a tool that needs
                // something this window cannot supply (issue #198): a finished
                // `publish_pages` with `""` is not an answer, however readable
                // an empty string is — while a `rebuild_preview` with `""` is,
                // because the window supplies its course and section. Read
                // from the tool's own schema; an unknown name is judged
                // tool-blind, so it still reaches "no tool by that name".
                if !AssistAgent.argumentsAreReadable(
                    of: first, for: tools.definition(named: first.function.name)
                ) {
                    sayTheAnswerDidNotFinish(
                        tool: first.function.name,
                        stoppedByTheEngine: false,
                        wroteNothing: first.wroteNoArguments
                    )
                    return
                }

                // A COURSE that is not this window's, with the answer
                // otherwise perfect: refused here, above everything, so that
                // "no plan twin, no approval card, no tool ran" is true by
                // construction rather than by inspection. Everything that
                // acts on a call is downstream of the line below —
                // `run(call:)` settles it, the approval card holds it, the
                // plan twin runs on it — and a `return` from here reaches
                // none of them.
                //
                // BELOW the two gates above, deliberately. A reply the engine
                // stopped part way can carry a half-written course code (#166
                // measured a `deploy_section` cut off at 28 tokens whose
                // arguments parsed cleanly), and lecturing a teacher about a
                // course the model never finished naming would be a sentence
                // about the wrong thing entirely.
                if let other = courseTheModelNamedInsteadOfThisOne(in: first) {
                    sayTheRequestNamedAnotherCourse(other, tool: first.function.name)
                    return
                }

                // Settler S1 (#449, from Windows' #424, fix round 2). Measured
                // on Windows (Intel UHD 620, the small assistant): "Deploy
                // ICS3U section 1 at 6:30 tomorrow morning, before school
                // starts." reached deploy_section 10 of 10 — a Deploy-NOW
                // card for a teacher who asked for a later deploy. No card,
                // nothing run, the turn wound back, and the time asked for
                // with the sentence "schedule a deploy" with no time gets.
                // NOT converted into a schedule_deploy card: that would guess
                // the moment, which is what the deploy-at-a-time family
                // exists to refuse.
                if asksForATimeInstead {
                    askWhatTimeToScheduleTheDeployFor()
                    return
                }

                var call: AssistToolCall = first
                if first.function.name == "add_next_class" {
                    // Settler S3 (#440): a sentence asking for a new unit, a
                    // unit or day other than the next one, or several pages,
                    // answered with a plain add_next_class — measured 50 of
                    // 50 on the smaller assistant, each adding ONE page in
                    // the current unit and reporting success. Stopped, the
                    // turn wound back, and the teacher given the sentences
                    // that do it (answered in code). With no remembered
                    // dates there is no reading, and the call runs so the
                    // runner can ask for them (ruling 7).
                    let reading: AssistNextClassReading? = tools.nextClassReading(
                        forCourse: courseCode, section: sectionNumber
                    )
                    if let reading,
                       let kind = AssistNextClassUnits.kind(of: sentenceThisTurnBeganWith, reading: reading) {
                        pointAtTheNextClassPhrasings(kind, reading: reading)
                        return
                    }
                    // Settler S2 (#449), widened by #440 (ruling 2): the
                    // model's `unit` and `days` are taken out of EVERY
                    // add_next_class it sends. The local tool declares
                    // neither, but the runner reads both from any call, and
                    // Windows measured its router sending unit "next" on 50
                    // of 50 plain "add the next class" phrasings — which
                    // starts a NEW unit. S2 kept "next" whenever the sentence
                    // said "unit", so "Add the next class in this unit" could
                    // still start one; nothing the model sends can now. The
                    // MODEL's calls only: cards reach `run(settledCall:)`
                    // without passing through here and keep theirs, and the
                    // MCP surface never enters `think()`.
                    call = AssistAgent.withoutCardOnlyArguments(first)
                }
                messages.append(reply)
                // One tool at a time, on purpose: a model that batches has
                // decided an order, and the order is exactly the reasoning
                // we are trying not to leave with it.
                await run(call: call)
                return
            }

            // The reply IS the question, handed back. Below the tool-call
            // branch by definition — an echo is a reply with no tool call in
            // it — and above the append, because the whole point is that this
            // reply must not reach the history.
            if theReplyIsTheRequestBackAgain(reply) {
                sayItDidNotFollow()
                return
            }

            messages.append(reply)
            let text: String = (reply.content ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            entries.append(Entry(
                speaker: .assistant, text: text.isEmpty ? AssistWording.nothingToDo : text
            ))
            activity = .idle
        } catch {
            entries.append(Entry(speaker: .problem, text: error.localizedDescription))
            ActivityTrail.note(
                .assistantCouldNotAnswer,
                "the local AI assistant could not answer — " + error.localizedDescription,
                course: courseCode,
                section: sectionNumber
            )
            activity = .idle
        }
    }

    /// Throw an unfinished answer away, and say so.
    ///
    /// **The whole TURN is wound back, not just the reply.** The reply is not
    /// added to `messages` — a cut-off reply carrying a `tool_call` that no
    /// `tool` message ever answers is a conversation some chat templates
    /// reject outright — and the teacher's sentence goes with it, back to
    /// `messageCountAtTheStartOfTheTurn`.
    ///
    /// Dropping only the reply was the first version, and it made the
    /// assistant's own advice unfollowable. The sentence a teacher reads here
    /// asks them to try again with "a shorter sentence, or fewer pages at a
    /// time" — and the request that ran away was still sitting in the
    /// conversation, so the retry would have been sent with the runaway
    /// sentence still in front of it. The stated reason for dropping the
    /// reply is that it "leaves the history exactly as if the model had not
    /// answered, which is the truth"; that is not what the history says while
    /// the question is still in it. A second lap's read exchange goes too,
    /// which is the same answer: the turn was abandoned, and nothing it did
    /// changed a page (see `AssistWording.answerWasCutOff` for why that is
    /// true on every path that reaches here).
    ///
    /// **The `catch` path below is deliberately NOT wound back**, and has
    /// never been: an engine that could not be reached, or one that timed
    /// out, leaves the teacher's sentence in the conversation. Three reasons
    /// to leave it that way rather than "tidy it up" here. Nothing is being
    /// retried on our advice — that path says the engine failed rather than
    /// asking the teacher to rephrase. The failure is usually the engine
    /// rather than the sentence, so dropping the sentence would lose context
    /// the next turn wants. And `RelativeDayFreshnessTests` reads
    /// `messages` after exactly that path to pin the dateline's POSITION,
    /// which is a measured finding worth 15 points of routing accuracy; the
    /// place that finding is asserted should not be quietly removed by a
    /// change about something else.
    ///
    /// The TEACHER is told the same thing for the first two causes — from
    /// their side an answer that ran out of room and one that came out garbled
    /// are the same event, and both are mended by asking again. The TRAIL tells
    /// them apart, because whoever reads a report cannot: an answer stopped at
    /// the cap is a question about how much the model was asked to write, and
    /// a finished answer whose arguments will not parse is a question about
    /// the model itself. Same event, different sentence.
    ///
    /// The third cause (issue #198) — a finished answer that wrote NOTHING
    /// for a tool that needs more than the window supplies — gets its own
    /// sentence as well, `answerLeftOutWhatItWasFor`, because
    /// `answerWasCutOff`'s advice is about the teacher's request and an empty
    /// answer is not its fault.
    private func sayTheAnswerDidNotFinish(
        tool: String?,
        stoppedByTheEngine: Bool,
        wroteNothing: Bool = false
    ) {
        windTheTurnBack()
        // Its own sentence when the model wrote NOTHING (issue #198):
        // `answerWasCutOff` asks for a shorter sentence or fewer pages, which
        // is advice about the teacher's request, and an empty answer is not
        // the request's fault.
        let told: String = wroteNothing
            ? AssistWording.answerLeftOutWhatItWasFor
            : AssistWording.answerWasCutOff
        entries.append(Entry(speaker: .assistant, text: told))
        // The tool it had BEGUN to name, in the words a teacher would
        // recognise rather than the function's own: "it ran away trying to
        // publish" and "it ran away trying to deploy" are different reports.
        // Never what it had begun to WRITE — that is the teacher's page
        // titles.
        var said: String = "the assistant's answer was cut off"
        if stoppedByTheEngine {
            if let name = tool {
                said += " part way through " + AssistAgent.inWords(name)
            } else {
                said += " before it named a tool"
            }
        } else if wroteNothing {
            // A third phrasing (issue #198): it did not write something
            // unreadable, it wrote nothing at all for a tool that needs
            // something — a different question about the model, and one the
            // reader of a report cannot otherwise tell apart.
            said = "the assistant finished answering but wrote nothing for "
                + AssistAgent.inWords(tool ?? "that")
        } else {
            said = "the assistant finished answering but what it wrote for "
                + AssistAgent.inWords(tool ?? "that") + " could not be read"
        }
        ActivityTrail.note(
            .assistantAnswerWasCutOff,
            said + " — nothing was run from it",
            course: courseCode,
            section: sectionNumber
        )
        activity = .idle
    }

    /// Whether the model's whole answer was the teacher's own sentence, given
    /// back to them.
    ///
    /// **Measured, and it is worse than it looks** (issue #215, 2026-09-19,
    /// Qwen2.5-1.5B with the app's own flags and request body, temperature 0,
    /// replayed on two courses and two pages). "hide unit 4, day 21" came back
    /// word for word with the date line still on it and no tool chosen. The
    /// echoed reply was then KEPT in the conversation, and the model copied
    /// the pattern it could see — user says X, assistant says X — so the very
    /// next sentence echoed too, including "Unpublish Unit 4, Day 20", which
    /// the same model answers correctly every time in a fresh window. One
    /// unrecognised phrase made the assistant useless until the window was
    /// closed and opened again.
    ///
    /// **Compared against the message at the START of this turn, not against
    /// the last user message anywhere.** That is what makes a card-matched
    /// second lap safe by construction: on that path the turn begins with a
    /// TOOL RESULT, so this sees no user message and can never fire. Searching
    /// backwards for the most recent user message — the obvious
    /// implementation, and the one a reader of `windTheTurnBack` would reach
    /// for — would compare a read's narration against a sentence from some
    /// earlier turn.
    ///
    /// **Both spellings of the question are compared**: the message as SENT
    /// (with the date line on the end, which is what the measured echo carried)
    /// and the sentence the teacher actually typed. A model that trims the
    /// parenthetical is not a different fault.
    ///
    /// **Exact, modulo case and edge punctuation.** An echo with a preamble
    /// ("Sure: hide unit 4, day 21"), a partial echo, and a reply that poisons
    /// the history some other way all get through. Each of those would need a
    /// similarity measure, and a fuzzy rule that fires on a legitimate answer
    /// is worse than the fault it fixes: it would throw a real answer away and
    /// tell the teacher it did not follow. The one corner this leaves is a
    /// teacher typing a content-free token — "ok", "thanks" — to which the
    /// model replies with the same token. They then read one honest sentence
    /// instead of "ok", and a turn carrying nothing is wound out of a history
    /// it was adding nothing to. Nothing can be lost that way: everything with
    /// state in it (a plan, a deploy, the dates sheet) is a button or a sheet
    /// rather than free text, and `entries` keeps the teacher's own words on
    /// every path.
    private func theReplyIsTheRequestBackAgain(_ reply: AssistMessage) -> Bool {
        guard messageCountAtTheStartOfTheTurn < messages.count else {
            return false
        }
        let began: AssistMessage = messages[messageCountAtTheStartOfTheTurn]
        guard began.role == "user", let asked = began.content else {
            return false
        }
        return AssistAgent.isTheRequestBackAgain(
            sent: asked,
            typed: sentenceThisTurnBeganWith,
            reply: reply.content ?? "",
            hasToolCall: reply.toolCalls?.isEmpty == false
        )
    }

    /// The rule itself, as a pure function of what was sent, what the teacher
    /// typed, what came back, and whether the reply chose a tool.
    ///
    /// Separated from the message bookkeeping above so the contract's own
    /// cases (`assist-cases.json` → `echoedRequest`) can be run straight
    /// against it, on either platform, without a conversation to set up. The
    /// history question — WHICH message counts as "what was sent" — is the
    /// part that is not portable, and it stays above.
    ///
    /// `hasToolCall` is taken rather than assumed, although `think()` only
    /// asks about replies that have none: a reply choosing a tool is an
    /// instruction whatever its text says, and the text beside a tool call is
    /// often the model narrating the request back. A later caller that forgot
    /// that would quietly throw work away.
    static func isTheRequestBackAgain(
        sent: String, typed: String, reply: String, hasToolCall: Bool
    ) -> Bool {
        if hasToolCall {
            return false
        }
        let said: String = forComparing(reply)
        if said.isEmpty {
            return false
        }
        if said == forComparing(sent) {
            return true
        }
        let asTyped: String = forComparing(typed)
        return !asTyped.isEmpty && said == asTyped
    }

    /// Two pieces of text reduced to what they have to share to be the same
    /// sentence.
    ///
    /// Case-folded because the measured echo capitalised the first letter
    /// ("hide…" came back as "Hide…"), and stripped of the punctuation a model
    /// adds or drops at either end. Nothing else is normalised — the date line
    /// ends in a bracket, which neither side touches, so the symmetry holds.
    static func forComparing(_ text: String) -> String {
        return text.trimmingCharacters(in: .whitespacesAndNewlines)
            .trimmingCharacters(in: CharacterSet(charactersIn: ".!?"))
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .lowercased()
    }

    /// Say that it did not follow, and take the turn back.
    ///
    /// The wind-back is the half that cures the fault rather than reporting
    /// it: the measured failure is not one dead turn, it is every turn after
    /// it. The next request then meets the conversation the model gets right.
    ///
    /// The echoed text is never shown. Handing a teacher their own sentence
    /// back is the fault; repeating it inside an apology would be the same
    /// fault, politely.
    private func sayItDidNotFollow() {
        windTheTurnBack()
        entries.append(Entry(speaker: .assistant, text: AssistWording.didNotFollowThat))
        ActivityTrail.note(
            .assistantRepeatedTheRequestBack,
            "the assistant repeated the request back instead of answering it — nothing was run, "
            + "and the turn was taken back out of the conversation",
            course: courseCode,
            section: sectionNumber
        )
        activity = .idle
    }

    /// Whether this tool was on the list the model was shown in this window.
    private func wasOffered(toolNamed name: String) -> Bool {
        for definition in tools.definitions where definition.name == name {
            return true
        }
        return false
    }

    /// The model reached past the list it was given (#327): refused, and the
    /// turn wound back, as for an echo.
    ///
    /// **The sentence is `didNotFollowThat`, reused on purpose.** From the
    /// teacher's side this is a misroute — they asked for something and the
    /// assistant picked a tool that is not its to pick — and that sentence
    /// already says both halves that are true: nothing was changed, and
    /// saying it another way is the remedy. A sentence of its own would have
    /// to explain a tool list to somebody who has never seen one, which rule
    /// 1 forbids. The TRAIL line is where the two are told apart.
    private func sayTheModelNamedAToolItWasNotOffered(_ tool: String) {
        windTheTurnBack()
        entries.append(Entry(speaker: .assistant, text: AssistWording.didNotFollowThat))
        ActivityTrail.note(
            .assistantNamedAToolItWasNotOffered,
            AssistAgent.namedAToolItWasNotOfferedLine(tool: tool),
            course: courseCode,
            section: sectionNumber
        )
        activity = .idle
    }

    /// The trail's line for a tool the model was not offered. Named so a test
    /// can assert it without retyping it.
    static func namedAToolItWasNotOfferedLine(tool: String) -> String {
        return "the assistant chose " + inWords(tool) + ", which it is not offered in this window — "
            + "nothing was run from it, and the turn was taken back out of the conversation"
    }

    /// Stop a turn that has asked the model as many times as one turn may,
    /// and say so (#689).
    ///
    /// **Wound back, like every other turn the app abandons.** Six laps of
    /// the same call are exactly the poisoned history #215 measured: kept in
    /// the conversation, a model at temperature 0 copies what it can see, so
    /// the teacher's next sentence would start from six repeats of the
    /// pattern that ran away. Only `messages` is wound back; `entries` — the
    /// transcript the teacher reads — keeps every tool line the turn showed,
    /// and the sentence below goes there alone.
    ///
    /// **"Nothing was changed" is true here, and it was checked rather than
    /// assumed** — the same argument as `AssistWording.answerWasCutOff`'s. A
    /// turn only laps after an outcome with `shouldContinue` (a read, a read
    /// that could not answer, or a plan held behind the card) or after a
    /// tool name that exists nowhere, so everything this turn ran was a read.
    /// After Go the mark is moved past the approved call's result
    /// (`execute(call:approvedByTheTeacher:)`), so winding back can never
    /// erase a call that has run — Windows' `Approve` does the same.
    private func sayItWentRoundWithoutFinishing() {
        // The tool the turn kept choosing, read BEFORE the wind-back takes
        // its result away. In words, never its arguments.
        var lastTool: String? = nil
        var position: Int = messageCountAtTheStartOfTheTurn
        while position < messages.count {
            if messages[position].role == "tool" {
                lastTool = messages[position].name
            }
            position += 1
        }
        windTheTurnBack()
        entries.append(Entry(speaker: .assistant, text: AssistWording.wentRoundWithoutFinishing))
        var said: String = "the assistant went round \(modelRequestsThisTurn) times in one turn without finishing"
        if let lastTool {
            said += ", last choosing " + AssistAgent.inWords(lastTool)
        }
        said += " — stopped there, nothing more was run, and the turn was taken back out of the conversation"
        ActivityTrail.note(
            .assistantWentRoundWithoutFinishing,
            said,
            course: courseCode,
            section: sectionNumber
        )
        activity = .idle
    }

    /// Take the whole turn back out of the conversation, down to where it
    /// began.
    ///
    /// Shared by every place that abandons a turn — an answer that did
    /// not finish, a request that named another course, a reply that was
    /// the request back again, a tool the model was not offered (#327),
    /// and, since #689, a turn that reached the lap cap, among others —
    /// because they make the same claim about the history and must not
    /// drift. What the teacher can SEE is
    /// untouched: `entries` keeps their sentence on every path.
    ///
    /// Two reasons it is the whole turn rather than the reply alone, and both
    /// were learned rather than assumed. A reply carrying a `tool_call` that
    /// no `tool` message ever answers is a conversation some chat templates
    /// reject outright, so the reply cannot stay. And the sentence cannot
    /// stay either once the reply has gone: the model runs at temperature 0,
    /// so a next turn sent with the same sentence still in front of it gets
    /// the same answer, and an assistant that reliably repeats its own
    /// refusal is worse than the fault it replaced.
    private func windTheTurnBack() {
        if messages.count > messageCountAtTheStartOfTheTurn {
            messages.removeLast(messages.count - messageCountAtTheStartOfTheTurn)
        }
    }

    /// Settler S1's answer (#449): the turn wound back, nothing run, no card,
    /// and the teacher asked what time to schedule the deploy for — in the
    /// transcript only, so the model never sees the question.
    private func askWhatTimeToScheduleTheDeployFor() {
        windTheTurnBack()
        ActivityTrail.note(
            .assistantChoseATool,
            AssistAgent.choseADeployNowForALaterTimeLine,
            course: courseCode,
            section: sectionNumber
        )
        entries.append(Entry(speaker: .assistant, text: AssistWording.scheduleADeployNeedsATime))
        activity = .idle
    }

    /// Whether the model's reply is an immediate deploy for a sentence that
    /// named a later time — settler S1 (#449).
    nonisolated static func isADeployNowForALaterTime(_ reply: AssistMessage, typed: String) -> Bool {
        guard let first = reply.toolCalls?.first else {
            return false
        }
        guard first.function.name == "deploy_section" else {
            return false
        }
        return AssistAgent.saysALaterTime(typed)
    }

    /// The later-time words of settler S1, matched as WHOLE words in the
    /// teacher's own sentence: Windows' list exactly (`AssistAgent.LaterTimeWords`).
    ///
    /// Short and exact on purpose. "next" is not here ("deploy the next
    /// section"), nor "soon" or "after" ("after all"), nor "today" alone
    /// ("deploy today" is now, plausibly).
    nonisolated static let laterTimeWords: Set<String> = [
        "schedule", "scheduled", "later", "tonight", "tomorrow", "morning", "afternoon", "evening",
        "noon", "midnight",
        "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday",
    ]

    /// Whether the teacher's sentence names a later time: a word above, or
    /// "at" followed by a clock ("at 6:30", "at 7 pm", "at 7").
    ///
    /// Words are runs of the letters a to z, so "tomorrow's" counts as
    /// "tomorrow" — as Windows' `[a-z]+` reads it.
    nonisolated static func saysALaterTime(_ typed: String) -> Bool {
        let folded: String = typed.lowercased()
        var word: String = ""
        for character in folded {
            if character >= "a" && character <= "z" {
                word.append(character)
                continue
            }
            if laterTimeWords.contains(word) {
                return true
            }
            word = ""
        }
        if laterTimeWords.contains(word) {
            return true
        }
        return AssistAgent.saysAtAClock(folded)
    }

    /// "at", then spaces, then one or two digits that a further digit does
    /// not follow — Windows' `\bat\s+\d{1,2}` with the rest of its pattern
    /// optional. ("at 6:30", "at 7 pm" and "at 7" all start that way, and
    /// the optional minutes and meridiem cannot make a match fail.)
    nonisolated static func saysAtAClock(_ folded: String) -> Bool {
        let pattern: String = #"\bat\s+\d{1,2}(\s*(:|\.)\s*\d{2})?\s*(am|pm|a\.m\.?|p\.m\.?)?\b"#
        return folded.range(of: pattern, options: .regularExpression) != nil
    }

    /// Settler S3's answer (#440): the turn wound back, nothing run, no card,
    /// and the teacher given the sentences that do what they asked — in the
    /// transcript only, so the model never sees them.
    private func pointAtTheNextClassPhrasings(_ kind: AssistNextClassUnits.Kind, reading: AssistNextClassReading) {
        windTheTurnBack()
        ActivityTrail.note(
            .assistantChoseATool,
            AssistAgent.nextClassPointedLine(kind, noun: noun),
            course: courseCode,
            section: sectionNumber
        )
        entries.append(Entry(
            speaker: .assistant,
            text: AssistWording.nextClassNeedsItsOwnPhrasing(
                unitWord: reading.unitWord,
                isNumbered: reading.isNumbered,
                noun: reading.noun,
                latestUnit: reading.plainNextUnit
            )
        ))
        activity = .idle
    }

    /// The keys add_next_class reads that only a CARD may set: `unit` and
    /// `days` (#440, ruling 2). The local tool declares neither.
    nonisolated static let cardOnlyNextClassArguments: [String] = ["unit", "days"]

    /// Settler S2 (#449) as widened by #440: the model's `unit` and `days`
    /// taken out of an add_next_class call, whatever the sentence said.
    /// Everything else in the call is kept as sent.
    static func withoutCardOnlyArguments(_ call: AssistToolCall) -> AssistToolCall {
        var arguments: [String: Any] = call.argumentValues
        var removedAny: Bool = false
        for key in AssistAgent.cardOnlyNextClassArguments where arguments[key] != nil {
            arguments[key] = nil
            removedAny = true
        }
        if !removedAny {
            return call
        }
        guard let data = try? JSONSerialization.data(withJSONObject: arguments),
              let rewritten = String(data: data, encoding: .utf8) else {
            return call
        }
        return AssistToolCall(
            id: call.id,
            type: call.type,
            function: AssistToolCall.Function(name: call.function.name, arguments: rewritten)
        )
    }

    /// The course the model named, when the tool declares one and the code is
    /// not this window's.
    ///
    /// Nil covers four different things, all of which mean "there is nothing
    /// to refuse here": the tool's own schema does not declare `course` (so
    /// the course is not the window's to take back — `undo_last_change`
    /// declares neither argument and is untouched by all of this); the tool
    /// is not one that exists, so there is no schema to ask, and the call
    /// falls through to `run(settledCall:)`'s "There is no tool by that
    /// name."; the model left `course` out; or it wrote something that is not
    /// a non-empty string — a number, a null, an object. The last is the
    /// reason this reads the value ONCE, here, for both the guard and the
    /// fill: `AssistToolRunner.text` reads an `NSNumber` back as a string, so
    /// a `"course": 1` that one function calls absent and another calls
    /// present is a value that survives into a call. Absent, of whatever
    /// kind, means the binder writes this window's code over it.
    private func courseTheModelNamedInsteadOfThisOne(in call: AssistToolCall) -> String? {
        if !theToolDeclares("course", in: call) {
            return nil
        }
        guard let written = call.argumentValues["course"] as? String else {
            return nil
        }
        // `whitespacesAndNewlines`, exactly as `AssistToolRunner.text(_:in:)`
        // trims before `locate` ever sees the value. Trimming less here would
        // refuse `"ICS3U\n"` in an ICS3U window — a lost turn on the
        // teacher's own course, and told about in the wrong words.
        let named: String = written.trimmingCharacters(in: .whitespacesAndNewlines)
        if named.isEmpty || named.lowercased() == courseCode.lowercased() {
            return nil
        }
        return named
    }

    /// Whether this tool's OWN schema declares that argument.
    ///
    /// The one question both the guard and the binder ask, asked in one
    /// place. Gating on the schema rather than on a list of tool names is
    /// what keeps the next tool added from silently getting the wrong rule —
    /// today the schema and a hand-kept list of twelve would agree, which is
    /// exactly when a list looks harmless.
    private func theToolDeclares(_ argument: String, in call: AssistToolCall) -> Bool {
        guard let definition = tools.definition(named: call.function.name) else {
            return false
        }
        return definition.parameters[argument] != nil
    }

    /// Refuse a request that named another course, and say so.
    ///
    /// Nothing ran and nothing can: this is reached from `think()` above the
    /// line that hands the call on, so the plan twin, the approval card and
    /// the tool itself are all downstream of a `return` from here.
    ///
    /// Two sentences, chosen on ONE question — is that code a course in this
    /// working folder? A course that is here can be opened, and the teacher
    /// is told to; a code naming nothing cannot be, and telling them to open
    /// it would send them looking in the sidebar for something that is not
    /// there. Both are refusals either way: binding an invented code to this
    /// window would publish this window's class and report success, which is
    /// the fault the guard exists to remove.
    ///
    /// **`planMode`'s counters are deliberately not touched.** A refusal is
    /// neither an accepted plan nor a cancelled one — nothing was proposed —
    /// so neither `recordAccepted` nor `recordCancelled` belongs here, and
    /// saying so stops it being added later as an oversight.
    private func sayTheRequestNamedAnotherCourse(_ otherCourse: String, tool: String) {
        windTheTurnBack()
        // Named as the FOLDER spells it when the folder has it — a teacher
        // sent to open "mcv4u" is being sent to look for something their
        // sidebar does not show. When the folder does not have it there is
        // nothing else to show, so the model's own text stands (already
        // trimmed), and the other sentence is careful not to tell them to go
        // and open it.
        var said: String = AssistWording.askedAboutACourseThatIsNotHere(
            course: courseCode, otherCourse: otherCourse
        )
        if let known = tools.knownCourseCode(matching: otherCourse) {
            said = AssistWording.askedAboutAnotherCourse(course: courseCode, otherCourse: known)
        }
        entries.append(Entry(speaker: .assistant, text: said))
        // Both course codes and the tool, in the words a teacher would
        // recognise. Never their sentence — `assistantAsked` already has
        // that, on its own marked line — and never the argument values.
        //
        // What the MODEL wrote, deliberately, where the sentence above says
        // what the FOLDER calls it: the trail is evidence about the model, so
        // a code it spelt oddly is worth keeping as it spelt it.
        ActivityTrail.note(
            .assistantWasAskedAboutAnotherCourse,
            "the assistant was asked about " + otherCourse + " in this window, which is for "
                + courseCode + " — nothing was run from it, and it had chosen "
                + AssistAgent.inWords(tool),
            course: courseCode,
            section: sectionNumber
        )
        activity = .idle
    }

    /// A links question named another course (#167): refused in code, with
    /// the same two sentences `sayTheRequestNamedAnotherCourse` chooses
    /// between, and nothing read.
    ///
    /// Its own function rather than a call to that one, because that one's
    /// trail line says what the MODEL chose, and here no model was asked. The
    /// event is the same — the teacher's side of it is the same refusal.
    private func sayALinksQuestionNamedAnotherCourse(_ otherCourse: String) {
        var said: String = AssistWording.askedAboutACourseThatIsNotHere(
            course: courseCode, otherCourse: otherCourse
        )
        if let known = tools.knownCourseCode(matching: otherCourse) {
            said = AssistWording.askedAboutAnotherCourse(course: courseCode, otherCourse: known)
        }
        entries.append(Entry(speaker: .assistant, text: said))
        ActivityTrail.note(
            .assistantWasAskedAboutAnotherCourse,
            AssistAgent.linksQuestionNamedAnotherCourseLine(
                otherCourse: otherCourse, windowCourse: courseCode
            ),
            course: courseCode,
            section: sectionNumber
        )
        activity = .idle
    }

    /// The trail's line for a links question refused because it named another
    /// course (#167). Both codes, as the other one was TYPED — the evidence the
    /// event's entry asks for — and never the page title.
    static func linksQuestionNamedAnotherCourseLine(otherCourse: String, windowCourse: String) -> String {
        return "the assistant was asked about " + otherCourse + " in this window, which is for "
            + windowCourse + " — matched in code, not sent to the model: a question about what a "
            + "page links to; nothing was read"
    }

    /// A tool's name as somebody reading the trail would say it.
    private static func inWords(_ toolName: String) -> String {
        return toolName.replacingOccurrences(of: "_", with: " ")
    }

    /// Keeps a note of what the model was asked and what it chose.
    ///
    /// Only what the model DECIDED: the tool's name, the names of the
    /// arguments it filled in, how long it took and how many tokens it
    /// wrote. The argument values are the teacher's page titles and are not
    /// part of the routing question.
    /// The readability gate for a finished answer in a section window: the
    /// tool-aware rule when the tool is known, the tool-blind one otherwise.
    /// One function, so the gate and the trail's account of it cannot differ.
    static func argumentsAreReadable(of call: AssistToolCall, for definition: AssistToolDefinition?) -> Bool {
        guard let definition else {
            return call.argumentsAreReadable
        }
        var declared: [String] = []
        for name in definition.parameters.keys {
            declared.append(name)
        }
        return call.argumentsAreReadable(
            forToolRequiring: definition.required,
            declaring: declared,
            readOnly: definition.readOnly
        )
    }

    private func recordTurn(reply: AssistReply, askedAt: Date, asksForATimeInstead: Bool) {
        var toolName: String?
        var argumentNames: [String] = []
        var stoppedAtGate: Bool = false
        if let call = reply.message.toolCalls?.first {
            toolName = call.function.name
            argumentNames = AssistTurnRecord.argumentNames(inJSON: call.function.arguments)
            // "Waited for the button" only when a button went up: a reply the
            // engine cut off, or one the readability gate refused, never
            // reaches the card, and the trail used to say it had.
            let definition: AssistToolDefinition? = tools.definition(named: call.function.name)
            let needsApproval: Bool = definition?.needsApproval ?? false
            // Nor when settler S1 will wind the turn back and ask for a time
            // instead (#449): no card goes up on that turn either.
            stoppedAtGate = needsApproval
                && !reply.wasCutOff
                && !asksForATimeInstead
                && AssistAgent.argumentsAreReadable(of: call, for: definition)
        }
        let record: AssistTurnRecord = AssistTurnRecord(
            at: askedAt,
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            toolName: toolName,
            argumentNames: argumentNames,
            seconds: Date().timeIntervalSince(askedAt),
            completionTokens: reply.completionTokens,
            stoppedAtGate: stoppedAtGate
        )
        // Through the trail's own entry point, so this event is named like
        // every other and cannot be the one nobody accounted for.
        ActivityTrail.note(.assistantChoseATool, record.lines, wholeLine: true)
    }

    /// Run a tool, stopping at the gate when it needs one.
    /// The same call, about THIS window's section — and about this window's
    /// course, or the turn was refused before it ever reached here.
    ///
    /// The window is opened for one section and its title says so, yet the
    /// tools take `course` and `section` as arguments and the model fills them
    /// in — which is a question it should never have been asked. Every wrong
    /// answer is a lost turn, and one wrong answer in particular is common
    /// enough to have been reported twice: **"Unpublish Unit 4, Day 12" gets
    /// read as section 4**, and the teacher is told their course has no
    /// Section 4. It is a perfectly reasonable misreading of a page name that
    /// begins with a number, and no amount of describing the argument will
    /// stop it happening on the next page name that does.
    ///
    /// So the SECTION is taken back, present or absent. This is the same
    /// principle as the coarse tools and the boolean-free surface: a fact the
    /// app already knows is not a fact worth asking a model for. It cannot
    /// cost routing accuracy either, since it changes nothing the model reads
    /// — only what is done with what it said. Absent counts, and that is a
    /// change: none of the twelve local tools that take a section reads an
    /// omission as "every section", so a call that left it out used to be
    /// refused by the runner with a complaint that read as though the
    /// teacher's own sentence were the problem.
    ///
    /// **The COURSE is not taken back, and the difference is the point.**
    /// Rewriting it too meant "publish MCV4U's class", typed in an ICS3U
    /// window, succeeding on ICS3U — a failure that reports success, and the
    /// one kind a teacher cannot catch. A call naming a different course is
    /// refused up in `think()` and never arrives here, so by the time this
    /// runs the only course in play is this window's; writing it in is then a
    /// fill rather than an overwrite, and it is written in THIS WINDOW'S
    /// SPELLING so that the approval card a teacher reads before pressing Go
    /// says ICS3U rather than whatever casing the model chose.
    ///
    /// Gated on the TOOL'S OWN SCHEMA, never on a list of tool names: a tool
    /// declaring neither argument — `undo_last_change` — is left exactly as
    /// it came, and so is any future tool, without anybody having to remember
    /// a list.
    ///
    /// Done HERE rather than in the runner, because the runner also answers
    /// Claude Code over MCP, where the course and section are genuinely the
    /// caller's to choose. It is this WINDOW that is about one section.
    private func boundToThisSection(_ call: AssistToolCall) -> AssistToolCall {
        var arguments: [String: Any] = call.argumentValues
        if theToolDeclares("section", in: call) {
            arguments["section"] = sectionNumber
        }
        if theToolDeclares("course", in: call) {
            arguments["course"] = courseCode
        }
        guard let data = try? JSONSerialization.data(withJSONObject: arguments),
              let rewritten = String(data: data, encoding: .utf8) else {
            return call
        }
        return AssistToolCall(
            id: call.id,
            type: call.type,
            function: AssistToolCall.Function(name: call.function.name, arguments: rewritten)
        )
    }

    /// The same call, with "tomorrow" already turned into the date it means.
    ///
    /// **Here, and once.** Everything below reads these arguments more than
    /// once: plan mode runs the `plan_` twin on them, the card holds them
    /// while the teacher decides, and `approvePending` hands the very same
    /// call to `execute`. A relative WORD carried through all of that is read
    /// again at each step, against a clock that has moved — so a plan shown at
    /// 23:59 and agreed to at 00:01 publishes a class the plan never
    /// described. The runner used to be safe from that by freezing its idea of
    /// today when it was built, which bought the agreement and cost the
    /// freshness: a window left open across midnight then resolved "tomorrow"
    /// against the day the conversation BEGAN. Settling the word once, here,
    /// buys both.
    ///
    /// **Against the RUNNER's clock, not the machine's.** A second reading
    /// here would be a second clock in the process — two answers to what
    /// "today" is, differing on one night in a thousand, and no test able to
    /// pin the one the teacher's request actually used.
    ///
    /// This covers the model-routed path as well as the card's. The model is
    /// told to work the date out itself and a small one sometimes sends
    /// `date: "tomorrow"` anyway; it costs no routing accuracy to be ready
    /// for that, because the model sees nothing of what happens here.
    private func withTheDaySettled(_ call: AssistToolCall) -> AssistToolCall {
        guard let definition = tools.definition(named: call.function.name) else {
            return call
        }
        let settled: [String: Any] = AssistToolRunner.settlingTheClassDay(
            in: call.argumentValues, forTool: definition, today: tools.today
        )
        guard let data = try? JSONSerialization.data(withJSONObject: settled),
              let rewritten = String(data: data, encoding: .utf8) else {
            return call
        }
        // The id and the type are the call's identity, not its content: the
        // tool result is matched back to the model's request by `id`.
        return AssistToolCall(
            id: call.id,
            type: call.type,
            function: AssistToolCall.Function(name: call.function.name, arguments: rewritten)
        )
    }

    /// The same call, with a bare clock time turned into the whole moment it
    /// means.
    ///
    /// The sibling of `withTheDaySettled`, and here for the same reason:
    /// the card holds these arguments while the teacher decides, and
    /// `approvePending` hands the very same object to `execute`. The runner's
    /// own clock supplies the DAY, and `Date()` is read in exactly one place —
    /// here — so a card shown at 06:29 and agreed to at 06:31 still names the
    /// minute it named.
    ///
    /// **This covers the model's path too, quietly**, the way the day settler
    /// already does: a model that answers `when: "06:30"` used to meet the
    /// runner's "I could not read that time" and now gets the same reading a
    /// card gets. A model that answers `"6:30"` still meets the refusal — the
    /// settler reads an exact `HH:mm` and nothing looser.
    private func withTheMomentSettled(_ call: AssistToolCall) -> AssistToolCall {
        guard let definition = tools.definition(named: call.function.name) else {
            return call
        }
        let settled: [String: Any] = AssistToolRunner.settlingTheDeployMoment(
            in: call.argumentValues, forTool: definition, today: tools.today, now: Date()
        )
        guard let data = try? JSONSerialization.data(withJSONObject: settled),
              let rewritten = String(data: data, encoding: .utf8) else {
            return call
        }
        return AssistToolCall(
            id: call.id,
            type: call.type,
            function: AssistToolCall.Function(name: call.function.name, arguments: rewritten)
        )
    }

    /// A call ready to be run: bound to this window's section, with a relative
    /// day and a bare clock time already resolved.
    ///
    /// One function rather than three calls in a row at each site, because
    /// "settled" is a state the rest of the agent depends on and a caller that
    /// forgot one of the three would look exactly like a caller that had not.
    ///
    /// Nothing here decides whether a call may run at all: a model call naming
    /// a course that is not this window's is refused in `think()`, above the
    /// line that reaches this, so a settled call is one that was already
    /// allowed.
    private func settled(_ rawCall: AssistToolCall) -> AssistToolCall {
        return withTheMomentSettled(withTheDaySettled(boundToThisSection(rawCall)))
    }

    /// The trail's line for a time asked about rather than answered.
    ///
    /// No clock in it, deliberately: "6:30" is something the teacher wrote,
    /// and the trail never carries that (`assistantAsked` already has the
    /// sentence, which is where it belongs). "Nothing was set" is the half a
    /// reader of the trail needs — the line sits where a scheduled deploy's
    /// line would, and must not be mistaken for one.
    static let askedMorningOrEveningLine: String =
        "matched in code, not sent to the model — asked whether the time was morning or evening; "
        + "nothing was set"

    /// The trail's line for a time answered with the spelling to use
    /// (issue #277).
    ///
    /// No clock and nothing the teacher wrote, for the reason
    /// `askedMorningOrEveningLine` gives: `assistantAsked` already carries
    /// the sentence. "Nothing was set" because the line sits where a
    /// scheduled deploy's would, and must not be mistaken for one.
    static let askedToSayTheTimeAsLine: String =
        "matched in code, not sent to the model — asked for the time in a spelling it can set; "
        + "nothing was set"

    /// The trail's line for "schedule a deploy" with no time it can set,
    /// answered with `AssistWording.scheduleADeployNeedsATime` (#449).
    /// Windows' words, so a trail read on either platform says the same
    /// thing. No clock and nothing the teacher wrote, for the reason
    /// `askedMorningOrEveningLine` gives.
    static let askedWhenToScheduleLine: String =
        "matched in code, not sent to the model — asked what time to schedule the deploy for; "
        + "nothing was set"

    /// The trail's line for settler S1 (#449): the model chose an immediate
    /// deploy for a sentence that named a later time, and the app asked for
    /// the time instead. Windows' words. It follows the turn's own
    /// chose-a-tool line (which, for this turn, does NOT say it waited for
    /// the button), so the trail says both what the model chose and what the
    /// app did with it.
    static let choseADeployNowForALaterTimeLine: String =
        "chose to deploy now for a request that named a later time — no deploy card was shown, "
        + "nothing ran, and the teacher was asked what time to schedule it for"

    /// The trail's line for settler S3 (#440), after the turn's own
    /// chose-a-tool line: which of the three things the sentence asked for,
    /// and that nothing was added. Never the sentence — "assistant asked"
    /// carries it — and never a page title.
    static func nextClassPointedLine(_ kind: AssistNextClassUnits.Kind, noun: ClassNoun = .class) -> String {
        var asked: String = ""
        switch kind {
        case .newUnit:
            asked = "asked for a new unit"
        case .anotherUnitOrDay:
            asked = "named a unit or day other than the next one"
        case .several:
            asked = "asked for more than one page"
        }
        return AssistWording.trailChoseToAddTheNextClass(asked: asked, noun: noun)
    }

    /// The trail line for a sentence answered in code, naming the tool — and
    /// the MOMENT, when the sentence carried one.
    ///
    /// Named rather than typed where it is asserted, the way every sentence a
    /// teacher reads is. The moment is on the line because it is a guess made
    /// in code: "at 6:30" with no day on it becomes tomorrow morning, and a
    /// teacher who writes in saying "it went out on Saturday, I meant Friday"
    /// leaves a trail that otherwise records their sentence and the tool but
    /// not the day the app chose. The conversation is not on the trail, so
    /// this is the only place the choice is recoverable.
    ///
    /// Only a WHOLE moment is ever added — a value `moment(named:)` can read —
    /// so nothing a teacher wrote, and no half-settled word, can arrive here.
    static func matchedInCodeLine(for call: AssistToolCall) -> String {
        let line: String = "matched in code, not sent to the model — ran " + call.function.name
        guard let when = call.argumentValues["when"] as? String,
              AssistToolRunner.moment(named: when) != nil else {
            return line
        }
        return line + " for " + when
    }

    private func run(call rawCall: AssistToolCall) async {
        await run(settledCall: settled(rawCall))
    }

    /// The question put under an approval card, chosen by the tool the card
    /// is for (issue #184).
    ///
    /// A scheduled deploy gets its own question, because the immediate one
    /// reads as "now" under a card that has just named a later moment. Every
    /// OTHER tool that waits for approval gets `deployQuestion` — chosen by
    /// name rather than by `needsApproval`, so a third approval tool added
    /// later lands on the reading that is safe for anything that deploys:
    /// that it happens now.
    static func approvalQuestion(forToolNamed name: String) -> String {
        if name == "schedule_deploy" {
            return AssistWording.scheduleQuestion
        }
        return AssistWording.deployQuestion
    }

    private func run(settledCall call: AssistToolCall) async {
        guard let definition = tools.definition(named: call.function.name) else {
            messages.append(AssistMessage.toolResult(
                callID: call.id, name: call.function.name,
                text: "There is no tool by that name."
            ))
            await think()
            return
        }

        // Deploying ALWAYS waits for a button, whether it happens now or at a
        // moment the teacher set: either way it puts something in front of
        // students that Plantoir cannot take back for them.
        if definition.needsApproval {
            let explanation: String = tools.explain(call: call)
            entries.append(Entry(speaker: .assistant, text: explanation))
            entries.append(Entry(
                speaker: .assistant,
                text: AssistAgent.approvalQuestion(forToolNamed: call.function.name)
            ))
            pendingApproval = PendingApproval(call: call, explanation: explanation)
            activity = .waitingForApproval
            return
        }

        // In plan mode, so does anything else that changes a page — but the
        // teacher is shown the PLAN rather than the tool's name. Every write
        // has a `plan_` twin that works the change out and changes nothing,
        // so this is the assistant answering "what would that do?" in words
        // before it does it.
        // The twin has to actually exist. Six writes are their own reversal
        // and have none — rebuild_preview changes no page, undo_last_change
        // IS the undo, deploy_section already waits on its own button,
        // cancelling a scheduled deploy is remedied by scheduling it again,
        // back_up_course writes a copy outside the course (#343), and
        // typeset_pdf makes a PDF outside every course (#1254).
        // Asking the surface rather than assuming keeps that list in ONE
        // place: without this check, plan mode would ask for a tool that is
        // not there and show the teacher an error where their plan should be.
        if planMode.isOn,
           let twinName = definition.planTwinName,
           tools.definition(named: twinName) != nil {
            await showPlan(twinName: twinName, before: call)
            return
        }

        await execute(call: call)
    }

    /// Run the `plan_` twin and hold the real call behind it.
    ///
    /// The plan is written to be read aloud, so what a teacher sees is
    /// "publishing Unit 2, Day 3 would also publish the four pages it links
    /// to" rather than a tool name and a JSON blob. The model is not asked
    /// again: the same arguments it chose are carried through to the real
    /// call, so what runs on Go is exactly what was described.
    private func showPlan(twinName: String, before call: AssistToolCall) async {
        activity = .running(toolName: twinName)
        let planCall: AssistToolCall = AssistToolCall(
            id: UUID().uuidString,
            type: "function",
            function: AssistToolCall.Function(
                name: twinName,
                arguments: call.function.arguments
            )
        )
        let outcome: AssistToolOutcome = await tools.run(call: planCall)

        // The plan is SAID, not shown on a card that is taken away again.
        //
        // It used to live only in the approval card, which meant that the
        // moment a teacher pressed Go or Cancel the description of what they
        // had just agreed to disappeared — and with it the context for
        // everything after. A conversation you cannot scroll back through is
        // not a conversation. So the plan goes into the transcript like any
        // other thing the assistant says, and the card below it is reduced to
        // the two buttons.
        //
        // `forTheCard`, not `detail`: the detail ends with a sentence written
        // for whatever reads a plan on a surface with no Go and Cancel of its
        // own, and this surface has them.
        // A plan twin can come back with a REFUSAL — no such page, no such
        // section — and a refusal is an answer, not a proposal. Asking "Shall
        // I go ahead?" underneath one invites a teacher to approve an
        // explanation of why nothing can be done, which the transcript that
        // prompted this shows them declining four times in a row.
        if !outcome.isPlan {
            entries.append(Entry(speaker: .assistant, text: outcome.summary))
            messages.append(AssistMessage.toolResult(
                callID: call.id, name: call.function.name, text: outcome.detail
            ))
            activity = .idle
            return
        }

        entries.append(Entry(speaker: .assistant, text: outcome.forTheCard))
        // The question is a message too, so the card below can be nothing but
        // the two buttons. A card that carries its own heading is a second
        // voice in a conversation that already has two.
        entries.append(Entry(speaker: .assistant, text: AssistWording.planQuestion))
        pendingApproval = PendingApproval(call: call, explanation: outcome.forTheCard)
        activity = .waitingForApproval
    }

    /// Actually run it, and hand the result back to the model.
    ///
    /// `approvedByTheTeacher` is true for the call Go ran. A lap after it
    /// begins at its RESULT (#689), so a turn wound back from that lap —
    /// at the lap cap, or for any other reason — can never erase a call
    /// that has already run. No approval-gated call laps today (each answers
    /// `wrote` or `refused`), so this is safety by construction rather than
    /// a mend; Windows' `Approve` moves its mark the same way, and empties
    /// the teacher's sentence with it, as this does.
    private func execute(call: AssistToolCall, approvedByTheTeacher: Bool = false) async {
        activity = .running(toolName: call.function.name)
        let outcome: AssistToolOutcome = await tools.run(call: call)
        if call.function.name == "undo_last_change" {
            // Only an Undo that moved a step (the review of u7-16, LOW 1).
            previousTurnWasAnUndo = tools.theLastUndoMovedAStep
        }

        // An empty line is never shown: an Undo refused with no words of
        // its own says nothing in the window, as the menu does (the review
        // of Mac A, M1).
        if !outcome.summary.isEmpty {
            entries.append(Entry(
                speaker: .toolResult(name: call.function.name),
                text: outcome.summary,
                detail: outcome.teacherDetail,
                changedPages: outcome.changedPages?.rowsToShow ?? []
            ))
        }
        messages.append(AssistMessage.toolResult(
            callID: call.id, name: call.function.name, text: outcome.detail
        ))
        if approvedByTheTeacher {
            messageCountAtTheStartOfTheTurn = messages.count
            sentenceThisTurnBeganWith = ""
        }

        // A read hands back to the model so it can answer the question it was
        // reading for. A write is the end of the turn: the teacher asked for
        // something, it happened, and another lap round the model can only
        // invent a follow-up nobody asked for.
        if outcome.shouldContinue {
            await think()
        } else {
            activity = .idle
        }
    }

    /// Edit ▸ Redo chosen from this window (#899 u7-16): the outcome is
    /// shown as a tool's line, and the model is not asked. False when the
    /// runner is not a window's, so the message goes on as before.
    private func redoAsTheEditMenuDoes() async -> Bool {
        activity = .running(toolName: "undo_last_change")
        guard let outcome = await tools.redoFromThisWindow() else {
            activity = .idle
            return false
        }
        ActivityTrail.note(
            .assistantMatchedAFixedPhrase,
            AssistAgent.redoMatchedInCodeLine,
            course: courseCode,
            section: sectionNumber
        )
        if !outcome.summary.isEmpty {
            entries.append(Entry(speaker: .toolResult(name: "undo_last_change"), text: outcome.summary))
        }
        activity = .idle
        return true
    }

    /// The trail's line for the window's Redo (#899 u7-16).
    static let redoMatchedInCodeLine: String = "matched in code, not sent to the model — Edit ▸ Redo"

    private func encode(_ arguments: [String: String]) -> String {
        var payload: [String: Any] = [
            "course": courseCode,
            "section": sectionNumber,
        ]
        for (key, value) in arguments {
            payload[key] = value
        }
        guard let data = try? JSONSerialization.data(withJSONObject: payload),
              let text = String(data: data, encoding: .utf8) else {
            return "{}"
        }
        return text
    }

    /// Today, in the form the model reads best.
    ///
    /// **Given the day rather than reading one.** This is the other half of
    /// what the model needs to answer "publish the class tomorrow please" —
    /// it does that arithmetic itself, from this sentence — so a dateline
    /// built from its own reading of the clock would be the second clock in
    /// the process that `withTheDaySettled` above says there is not. One
    /// reading, `tools.today`, for both.
    ///
    /// Built from a `CalendarDay` rather than by formatting a `Date`, which
    /// also takes the locale out of it: the previous version asked
    /// `DateFormatter` for `EEEE` with no locale pinned, so a French-locale
    /// Mac would have told the model "a mardi", and a Thai-locale one would
    /// have dated it in the Buddhist calendar — 2569 for 2026. `CalendarDay`
    /// is three integers and `String(format:)`, and its `weekdayName` pins
    /// `en_US_POSIX`. The sentence is unchanged on an English machine, which
    /// is what the routing measurements were made against.
    nonisolated static func dateline(on day: CalendarDay) -> String {
        return "(Today is \(day.text), a \(day.weekdayName).)"
    }

    /// What the model is told it is.
    ///
    /// The publish/deploy paragraph is not padding. The two acts share a word
    /// in ordinary speech and the model will happily conflate them; saying
    /// plainly that they are different is what stops "publish tomorrow's
    /// class" turning into a live site.
    ///
    /// `noun` adds one last line in a club, so that what the model writes to
    /// the teacher says "meeting" (#1041, Russell 2026-11-25). In a course
    /// whose pages are classes nothing is added and the prompt is byte for
    /// byte the one the routing measurements were made against.
    nonisolated static func systemPrompt(course: String, section: Int, noun: ClassNoun = .class) -> String {
        let instructions: String = """
        You are Plantoir's assistant, helping a teacher with \(course) section \(section). \
        Choose exactly one tool at a time and fill in its arguments from what the teacher said. \
        Publishing and unpublishing are safe to do straight away — every change is backed up \
        and undo_last_change takes it back — so do what was asked without asking permission first. \
        Never guess a course, a section, a page title or a date — if you are not certain, look it \
        up or ask. If no tool fits, say so plainly instead of inventing one. \
        undo_last_change reverses only the assistant's own most recent action — a \
        teacher describing something THEY did earlier, even calling it a mistake, is \
        asking to publish or unpublish, not to undo. There is no tool to delete, \
        remove or rename a page or a folder — if asked for that, say so plainly \
        instead of choosing a tool that does something else.
        PUBLISHING a page decides whether students can see it in the site. \
        DEPLOYING sends the whole site to the web. They are different acts. \
        After a change, Plantoir opens the preview by itself so the teacher can look it over. \
        Do not offer to deploy unless they ask; when they do ask, say plainly that deploying puts \
        the change in front of students immediately and that reviewing the preview first is the \
        safer order — then do as they decide.
        """
        switch noun {
        case .class:
            return instructions
        case .meeting:
            return instructions + "\n" + AssistWording.instructionsSayMeeting
        }
    }
}
