import AppKit
import Observation
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Return and Escape on this release's questions and sheets (#832), pressed
/// for real: each one is drawn in an `NSWindow` that is never put on the
/// screen, a key-down is sent to the sheet the question opens, and the test
/// reads which button answered.
///
/// **What was measured first (#832).** In a SwiftUI alert each button gets
/// ONE key. The shape this release used for "Cancel is the default"
/// (`role: .cancel` and `.keyboardShortcut(.defaultAction)` on Cancel) gave
/// Cancel Return and NOTHING Escape, so Escape did not close the Remove
/// Group question, Start the Groups Again or the question about a taken name. The alternatives
/// measured: Cancel with `role: .cancel` alone takes Escape, and a plain
/// action button beside it then takes Return; given `role: .destructive`
/// the action takes no key. No arrangement gives one button both keys. So
/// each question's risky button is destructive and Cancel is the cancel
/// button: Escape closes the question, and a Return presses nothing at all.
/// A SHEET can have both, and the two-lists sheet does: Cancel keeps Return
/// and `.onExitCommand` gives the sheet Escape, which its
/// `.interactiveDismissDisabled()` had taken away. The share's console
/// already closed on Escape (SwiftUI closes a sheet that has no Cancel of
/// its own), measured, so it is pinned here and not changed.
///
/// **Since #987 (Russell's rulings Q1 and Q3 on #975)** the risky facts
/// questions' go-ahead is no longer red (it was chosen on purpose), the
/// two-lists sheet has no default button (Cancel is Escape), and "Set up
/// {tool}?" has Download and Set Up as its default.
///
/// **Since #834** the question about a taken name, Remove Group and Start the Groups Again are
/// `FactsQuestionSheet`s, and since #833 so are the public-address warning
/// and the dialog after Change Password. **Since #973 (Russell, 2026-11-15,
/// following Apple's Human Interface Guidelines)** the risky ones have no
/// default button: Return leaves the sheet showing and answers nothing, and
/// Escape runs the sheet's `cancel`. After Change Password, Share Again is
/// the default (Return) and Later is Escape. Each test checks which closure
/// answered, not only that the sheet closed: with Keyboard Navigation off
/// (the macOS default) `.onExitCommand` alone never fired, and SwiftUI
/// closed the sheet around `cancel` (#973, measured on the second Mac; the
/// main Mac has Keyboard Navigation on and hid it). Nothing here depends on
/// Keyboard Navigation being on.
///
/// Measured failing on the code before #832: put
/// `.keyboardShortcut(.defaultAction)` back under any question's Cancel
/// (Escape stops closing it), take `role: .destructive` off the public
/// warning's Share Without a Password (Return presses it), or delete the
/// `.keyboardShortcut(.cancelAction)` from `PlanShareFilesStep` (Escape
/// does nothing).
@MainActor
final class QuestionKeysTests: XCTestCase {

    // MARK: - Types

    /// The keys a test sends.
    enum Key {
        case escape
        case returnKey
        case commandPeriod
    }

    /// A sheet's two possible answers, written by the sheet's closures.
    @Observable
    final class Answers {

        // MARK: - Stored properties

        var showing: Bool = true {
            didSet {
                if oldValue && !showing {
                    answerWhenClosed = answer
                }
            }
        }

        var answer: String = ""

        /// How many times `cancel` ran (#973: exactly once per question).
        var cancelCount: Int = 0

        /// The answer as it stood at the moment the presenter's state said
        /// the question was closed, or nil before it closed (#973 review:
        /// only the binding route answers before that moment).
        var answerWhenClosed: String?

        /// The item `ItemPage` asks about, or nil.
        var asked: Asked? {
            didSet {
                if oldValue != nil && asked == nil {
                    answerWhenClosed = answer
                }
            }
        }

        /// The ids of the items whose `cancel` ran, in order.
        var cancelled: [String] = []
    }

    /// An item a question is shown for, as the question about a taken name is shown for its
    /// warning.
    struct Asked: Identifiable {

        // MARK: - Stored properties

        let id: String
        let question: FactsQuestion
        let goAheadIsTheDefault: Bool
    }

    /// A question shown for an item, through `.factsQuestionSheet(item:)`
    /// as `ReplaceReferenceCourseAlert` shows its question (#973 review).
    /// Its `cancel` clears only its own item, as that presenter's does.
    struct ItemPage: View {

        // MARK: - Stored properties

        let answers: Answers

        // MARK: - Body

        var body: some View {
            @Bindable var answers = answers
            Color.white
                .factsQuestionSheet(item: $answers.asked) { (shown: Asked) in
                    FactsQuestionSheet(
                        question: shown.question,
                        identifier: "test",
                        goAheadIsTheDefault: shown.goAheadIsTheDefault,
                        goAhead: {
                            answers.answer = "go"
                            answers.asked = nil
                        },
                        cancel: {
                            answers.answer = "cancel"
                            answers.cancelled.append(shown.id)
                            if answers.asked?.id == shown.id {
                                answers.asked = nil
                            }
                        }
                    )
                }
        }
    }

    /// What a question with up to three answers was answered, in order.
    @Observable
    final class ThreeAnswers {

        // MARK: - Stored properties

        var asked: Asked?
        var given: [String] = []
        var answerRaisesAnAlert: Bool = false
        var alertIsShown: Bool = false

        // MARK: - Initializer

        init(question: FactsQuestion) {
            asked = Asked(id: "one", question: question, goAheadIsTheDefault: false)
        }
    }

    /// A question presented as the sidebar presents Restore from Backup…
    /// (#1002): each answer clears the item, and an alert of the same view
    /// may follow at once.
    struct ThreeAnswersPage: View {

        // MARK: - Stored properties

        let answers: ThreeAnswers

        // MARK: - Body

        var body: some View {
            @Bindable var answers = answers
            Color.white
                .factsQuestionSheet(item: $answers.asked) { (shown: Asked) in
                    FactsQuestionSheet(
                        question: shown.question,
                        identifier: "test",
                        otherGoAhead: {
                            answers.given.append("other")
                            answers.asked = nil
                        },
                        goAhead: {
                            answers.given.append("go")
                            answers.asked = nil
                            if answers.answerRaisesAnAlert {
                                Task { @MainActor in
                                    answers.alertIsShown = true
                                }
                            }
                        },
                        cancel: {
                            answers.given.append("cancel")
                            answers.asked = nil
                        }
                    )
                }
                .alert("ICS3U was not restored", isPresented: $answers.alertIsShown) {
                    Button("OK") {
                    }
                }
        }
    }

    /// The step with the two tables, in a sheet.
    struct ListsPage: View {

        // MARK: - Stored properties

        let answers: Answers

        // MARK: - Body

        var body: some View {
            @Bindable var answers = answers
            Color.white
                .sheet(isPresented: $answers.showing) {
                    PlanShareFilesStep(
                        model: PlanShareTablesModel(lists: QuestionKeysTests.oneDocument()),
                        asksAboutThePasswordNext: false,
                        goOn: {
                            answers.answer = "share"
                            answers.showing = false
                        },
                        cancel: {
                            answers.answer = "cancel"
                            answers.showing = false
                        }
                    )
                    // As `PlanShareSheet` has it, on every step that asks.
                    .interactiveDismissDisabled()
                }
        }
    }

    /// A question with its facts, as the tables' sheet presents the
    /// public-address warning and the console presents the dialog after
    /// Change Password (#833, on #834's sheet), through
    /// `.factsQuestionSheet`, as every presenter does since #973.
    struct FactsPage: View {

        // MARK: - Stored properties

        let question: FactsQuestion
        let goAheadIsTheDefault: Bool
        let answers: Answers

        // MARK: - Body

        var body: some View {
            @Bindable var answers = answers
            Color.white
                .factsQuestionSheet(isPresented: $answers.showing) {
                    FactsQuestionSheet(
                        question: question,
                        identifier: "test",
                        goAheadIsTheDefault: goAheadIsTheDefault,
                        goAhead: {
                            answers.answer = "go"
                            answers.showing = false
                        },
                        cancel: {
                            answers.answer = "cancel"
                            answers.cancelCount += 1
                            answers.showing = false
                        }
                    )
                }
        }
    }

    /// The tables' rows, one document.
    static func oneDocument() -> PlanShareLists {
        var lists: PlanShareLists = PlanShareLists()
        lists.year = 2026
        lists.documents = [
            PlanShareDocument(place: "unit-1/pdfs/Quiz 1.pdf", name: "Quiz 1.pdf", unit: "unit-1", unitOrder: 0,
                              folder: "pdfs", kind: "PDF", answerKey: nil, movable: true, start: .shared),
        ]
        lists.isComplete = true
        return lists
    }

    /// The question about a name that is taken, as `ReplacePage` asks it.
    static func replaceQuestion() -> FactsQuestion {
        return FactsQuestion(
            title: ReferenceReplaceWording.title(course: "EXC2O", group: "2025–26"),
            message: ReferenceReplaceWording.message,
            rows: ReferenceReplaceWording.rows(
                sections: "1 section", pages: "2 pages", date: "12 November 2026", folder: "EXC2O",
                keepBothAdds: "EXC2O 2"
            ),
            action: ReferenceReplaceWording.confirmButton,
            cancel: ReferenceReplaceWording.stopButton,
            otherAction: ReferenceReplaceWording.keepBothButton,
            otherActionLeads: true
        )
    }

    /// "Set up {tool}?", presented as Settings ▸ Other Assistants presents
    /// it (#987, D3): its closures write their answer, and the system closing
    /// the sheet (Command-Period) only clears the item, as `confirming = nil`
    /// does there.
    struct SetUpPage: View {

        // MARK: - Stored properties

        let answers: Answers

        // MARK: - Body

        var body: some View {
            @Bindable var answers = answers
            Color.white
                .sheet(isPresented: $answers.showing) {
                    AssistantSetUpSheet(
                        agent: AssistantSetUp.codex,
                        setUp: {
                            answers.answer = "setUp"
                            answers.showing = false
                        },
                        cancel: {
                            answers.answer = "cancel"
                            answers.showing = false
                        }
                    )
                }
        }
    }

    /// The New Course wizard's course-code field beside its Create Course,
    /// in a sheet (#987 review). The field is the wizard's own
    /// `CourseCodePickerView`, and Create Course takes Return by the
    /// wizard's own rule, `NewCourseWizardView.createCourseIsTheDefault`,
    /// with the form complete. `answers.showing` is whether the list is
    /// shown: choosing the highlighted code puts it away, as the wizard's
    /// `selectCourseCodeSuggestion` does. `answers.answer` says what Return
    /// did: "chose ICS3U", then "created".
    struct CodeFieldPage: View {

        // MARK: - Stored properties

        let answers: Answers

        @State var sheetIsShown: Bool = true

        @State var courseCode: String = "ICS"

        @State var fieldIsFocused: Bool = true

        // MARK: - Body

        var body: some View {
            Color.white
                .sheet(isPresented: $sheetIsShown) {
                    VStack {
                        CourseCodePickerView(
                            courseCode: $courseCode,
                            isFocused: $fieldIsFocused,
                            onCommitHighlight: {
                                if !answers.showing {
                                    return false
                                }
                                courseCode = "ICS3U"
                                answers.answer = "chose ICS3U"
                                answers.showing = false
                                return true
                            }
                        )
                        Button("Create Course") {
                            answers.answer = "created"
                        }
                        .defaultButton(
                            isEnabled: true,
                            isTheDefault: NewCourseWizardView.createCourseIsTheDefault(
                                formIsComplete: true,
                                suggestionsAreShown: answers.showing
                            )
                        )
                    }
                    .frame(width: 400, height: 200)
                    .padding()
                }
        }
    }

    /// The share's sheet, presented as `PlanShareBar` presents it.
    struct ConsolePage: View {

        // MARK: - Stored properties

        let planRunner: PlanShareRunner
        let settings: AppSettings = AppSettings(store: TestDefaults.makeStore())

        // MARK: - Body

        var body: some View {
            Color.white
                .sheet(isPresented: Binding(
                    get: { return planRunner.isShowingSheet },
                    set: { (showing: Bool) in
                        planRunner.isShowingSheet = showing
                    }
                )) {
                    PlanShareSheet(planRunner: planRunner, settings: settings)
                }
        }
    }

    /// The question about a name that is taken, through its own modifier.
    struct ReplacePage: View {

        // MARK: - Stored properties

        @State var nameIsTaken: ReferenceReplacer.NameIsTaken? = ReferenceReplacer.NameIsTaken(
            folderName: "EXC2O", folderNumber: nil, question: QuestionKeysTests.replaceQuestion()
        )

        let replaced: Answers

        // MARK: - Body

        var body: some View {
            Color.white
                .replaceReferenceCourseAlert($nameIsTaken) { (_: ReferenceReplacer.Answer) in
                    replaced.answer = "replace"
                }
        }
    }

    // MARK: - Stored properties

    private var rootURL: URL?

    // MARK: - Functions

    override func setUp() async throws {
        // Removed when the test ends, after the store is put back (#978).
        useThrowawayTrail(prefix: "question-keys-trail")
    }

    override func tearDown() async throws {
        if let rootURL {
            try? FileManager.default.removeItem(at: rootURL)
        }
    }

    private func runUntil(timeout: TimeInterval, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    /// A window off the screen holding `view`, with the question it opens
    /// attached and settled (the keys are given out after the sheet first
    /// appears: read at once, they came back empty).
    func windowShowing(_ view: some View) -> NSWindow {
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 700, height: 600),
            styleMask: [.titled],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        window.contentView = NSHostingView(rootView: view)
        window.orderFrontRegardless()
        XCTAssertTrue(runUntil(timeout: 5) { window.attachedSheet != nil }, "the question opened")
        _ = runUntil(timeout: 0.7) { false }
        return window
    }

    func close(_ window: NSWindow) {
        if let sheet = window.attachedSheet {
            window.endSheet(sheet)
        }
        window.orderOut(nil)
        window.contentView = nil
    }

    /// The width a button needs to show all of `title`.
    private func widthNeeded(for title: String) -> CGFloat {
        let button: some View = Button {
        } label: {
            Text(title)
        }
        .controlSize(.large)
        return NSHostingView(rootView: button).fittingSize.width
    }

    /// The buttons of the window's question as VoiceOver is given them,
    /// from the leading edge. The window is given a title of its own first,
    /// because the tree is read by title.
    func sheetButtons(in window: NSWindow) -> [AccessibilityTree.Element] {
        window.title = "Question \(UUID().uuidString)"
        var buttons: [AccessibilityTree.Element] = AccessibilityTree(ofWindowTitled: window.title).elements(withRole: "AXButton")
        buttons.sort { (left: AccessibilityTree.Element, right: AccessibilityTree.Element) -> Bool in
            return left.frame.minX < right.frame.minX
        }
        return buttons
    }

    /// Sends `key` to the window's question.
    func press(_ key: Key, in window: NSWindow) {
        guard let sheet = window.attachedSheet else {
            XCTFail("no question to press a key in")
            return
        }
        let characters: String
        let code: UInt16
        var modifiers: NSEvent.ModifierFlags = []
        switch key {
        case .escape:
            characters = "\u{1b}"
            code = 53
        case .returnKey:
            characters = "\r"
            code = 36
        case .commandPeriod:
            characters = "."
            code = 47
            modifiers = [.command]
        }
        guard let event = NSEvent.keyEvent(
            with: .keyDown, location: .zero, modifierFlags: modifiers, timestamp: 0,
            windowNumber: sheet.windowNumber, context: nil,
            characters: characters, charactersIgnoringModifiers: characters,
            isARepeat: false, keyCode: code
        ) else {
            XCTFail("could not make the key")
            return
        }
        if !sheet.performKeyEquivalent(with: event) {
            sheet.sendEvent(event)
        }
    }

    func allViews(in view: NSView?) -> [NSView] {
        guard let view else {
            return []
        }
        var found: [NSView] = [view]
        for child in view.subviews {
            found.append(contentsOf: allViews(in: child))
        }
        return found
    }

    /// A risky facts sheet's keys as a teacher meets them (#973): Return
    /// leaves the question showing and goes ahead with nothing, and Escape
    /// closes it through Cancel without going ahead. Each key is pressed on
    /// a question opened afresh by `open`, which hands back the window,
    /// whether it is still asked, and whether it went ahead.
    ///
    /// Closing is not enough (#973): SwiftUI closes a sheet on Escape by
    /// itself, through its binding, without running `cancel`, and the real
    /// presenters' `cancel` clears the same state the binding does, so they
    /// cannot tell the two apart. So each key is pressed again on the same
    /// `question` in `FactsPage`, whose closures write their answer: Escape
    /// must answer `cancel`, and Return must answer nothing.
    func checkReturnDoesNothingAndEscapeCancels(
        what: String,
        question: FactsQuestion,
        open: () throws -> (window: NSWindow, stillAsked: () -> Bool, wentAhead: () -> Bool)
    ) rethrows {
        let afterReturn: (window: NSWindow, stillAsked: () -> Bool, wentAhead: () -> Bool) = try open()
        XCTAssertTrue(afterReturn.stillAsked(), "\(what): the question was not asked")
        press(.returnKey, in: afterReturn.window)
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertTrue(afterReturn.stillAsked(), "\(what): Return closed the question")
        XCTAssertFalse(afterReturn.wentAhead(), "\(what): Return went ahead")
        // The positive check (#987 review): the same question, still up,
        // answers a key, so Return's nothing is the question's and not a
        // key that never reached it.
        press(.escape, in: afterReturn.window)
        XCTAssertTrue(runUntil(timeout: 3) { !afterReturn.stillAsked() }, "\(what): after Return, Escape did not reach the question")
        XCTAssertFalse(afterReturn.wentAhead(), "\(what): Escape after Return went ahead")
        close(afterReturn.window)

        let afterEscape: (window: NSWindow, stillAsked: () -> Bool, wentAhead: () -> Bool) = try open()
        XCTAssertTrue(afterEscape.stillAsked(), "\(what): the question was not asked")
        press(.escape, in: afterEscape.window)
        XCTAssertTrue(runUntil(timeout: 3) { !afterEscape.stillAsked() }, "\(what): Escape did not close the question")
        _ = runUntil(timeout: 0.3) { false }
        XCTAssertFalse(afterEscape.wentAhead(), "\(what): Escape went ahead instead of cancelling")
        close(afterEscape.window)

        checkTheAnswer(to: question, goAheadIsTheDefault: false, key: Key.escape, is: "cancel", what: what)
        checkReturnAnswersNothing(to: question, what: what)
    }

    /// Presses Return on a risky `question` in `FactsPage`: the sheet must
    /// still be showing and neither closure may have answered (#973).
    func checkReturnAnswersNothing(to question: FactsQuestion, what: String) {
        let answers: Answers = Answers()
        let page: FactsPage = FactsPage(question: question, goAheadIsTheDefault: false, answers: answers)
        let window: NSWindow = windowShowing(page)
        press(.returnKey, in: window)
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertTrue(answers.showing, "\(what): Return closed the sheet")
        XCTAssertEqual(answers.answer, "", "\(what): Return answered the question")
        // The positive check (#987 review): the sheet Return left alone
        // answers Escape with its Cancel, so the key reached it.
        press(.escape, in: window)
        XCTAssertTrue(runUntil(timeout: 3) { !answers.showing }, "\(what): after Return, Escape did not reach the sheet")
        XCTAssertEqual(answers.answer, "cancel", "\(what): Escape after Return")
        close(window)
    }

    /// Presses `key` on `question` in `FactsPage` and checks which of the
    /// sheet's closures answered: `go`, `cancel`, or nothing ("") when the
    /// sheet was closed around them (#973).
    func checkTheAnswer(
        to question: FactsQuestion, goAheadIsTheDefault: Bool, key: Key, is expected: String, what: String
    ) {
        let answers: Answers = Answers()
        let page: FactsPage = FactsPage(question: question, goAheadIsTheDefault: goAheadIsTheDefault, answers: answers)
        let window: NSWindow = windowShowing(page)
        press(key, in: window)
        XCTAssertTrue(runUntil(timeout: 3) { !answers.showing }, "\(what): \(key) did not answer the question")
        XCTAssertEqual(answers.answer, expected, "\(what): \(key)")
        close(window)
    }

    /// The trail as it stands, so a test can tell whether going ahead wrote
    /// its line.
    var trailNow: String {
        return ActivityTrail.store.activityText(includingPrompts: false)
    }

    // MARK: - Tests

    func testReturnDoesNothingAndEscapeIsStopWhenTheNameIsTaken() {
        checkReturnDoesNothingAndEscapeCancels(what: "The name is taken", question: QuestionKeysTests.replaceQuestion()) {
            let replaced: Answers = Answers()
            let page: ReplacePage = ReplacePage(replaced: replaced)
            let window: NSWindow = windowShowing(page)
            return (window: window,
                    stillAsked: { return window.attachedSheet != nil },
                    wentAhead: { return replaced.answer == "replace" })
        }
    }

    /// Command-Period is the other standard way to cancel (Alerts, Human
    /// Interface Guidelines). Measured, not assumed (#973): pressed on both
    /// layouts, it must run `cancel`.
    func testCommandPeriodIsCancelInBothLayouts() {
        let risky: FactsQuestion = QuestionKeysTests.replaceQuestion()
        checkTheAnswer(to: risky, goAheadIsTheDefault: false, key: Key.commandPeriod, is: "cancel", what: "The name is taken")
        let ordinary: FactsQuestion = PlanSharing.newPasswordQuestion(earlierYearShared: true)
        checkTheAnswer(to: ordinary, goAheadIsTheDefault: true, key: Key.commandPeriod, is: "cancel", what: "after Change Password")
    }

    /// A question that goes away without an answer has been cancelled, by
    /// whatever route it went away (#973, Russell 2026-11-16), and `cancel`
    /// runs exactly once: closed by its presenter with nothing pressed, by
    /// Command-Period, and by Escape (where Cancel itself answers first and
    /// the sheet's closing must not answer again), in both layouts.
    func testASheetClosedWithNoAnswerIsCancelledOnce() {
        let questions: [(question: FactsQuestion, goAheadIsTheDefault: Bool, what: String)] = [
            (question: QuestionKeysTests.replaceQuestion(), goAheadIsTheDefault: false, what: "The name is taken"),
            (question: PlanSharing.newPasswordQuestion(earlierYearShared: true), goAheadIsTheDefault: true, what: "after Change Password"),
        ]
        for asked in questions {
            for route in ["closed by its presenter", "Command-Period", "Escape"] {
                let answers: Answers = Answers()
                let page: FactsPage = FactsPage(question: asked.question, goAheadIsTheDefault: asked.goAheadIsTheDefault, answers: answers)
                let window: NSWindow = windowShowing(page)
                if route == "Command-Period" {
                    press(.commandPeriod, in: window)
                } else if route == "Escape" {
                    press(.escape, in: window)
                } else {
                    answers.showing = false
                }
                XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "\(asked.what), \(route): the sheet did not go away")
                // Long enough for the sheet's own dismissal to have finished
                // and reported, so a second `cancel` would be counted.
                _ = runUntil(timeout: 0.5) { false }
                XCTAssertEqual(answers.answer, "cancel", "\(asked.what), \(route): closing with no answer is not Cancel")
                XCTAssertEqual(answers.cancelCount, 1, "\(asked.what), \(route): cancel ran \(answers.cancelCount) times")
                close(window)
            }
        }
    }

    /// A question that was answered records nothing more when its sheet
    /// goes away (#973): after Change Password, Return is Share Again, the
    /// sheet closes, and `cancel` never runs. (A risky question's action
    /// carries no key, and SwiftUI draws its buttons without an `NSButton`
    /// to press, so going ahead is pressed here where it has a key.)
    func testAnAnsweredSheetRecordsNothingMoreWhenItCloses() {
        let ordinary: FactsQuestion = PlanSharing.newPasswordQuestion(earlierYearShared: true)
        let ordinaryAnswers: Answers = Answers()
        let ordinaryWindow: NSWindow = windowShowing(FactsPage(question: ordinary, goAheadIsTheDefault: true, answers: ordinaryAnswers))
        press(.returnKey, in: ordinaryWindow)
        XCTAssertTrue(runUntil(timeout: 3) { ordinaryWindow.attachedSheet == nil }, "after Change Password: Return did not close the sheet")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(ordinaryAnswers.answer, "go", "after Change Password: Return was not Share Again")
        XCTAssertEqual(ordinaryAnswers.cancelCount, 0, "after Change Password: the sheet closing after Share Again ran cancel")
        close(ordinaryWindow)
    }

    /// The same rule through `.factsQuestionSheet(item:)`, the presenter
    /// the question about a taken name uses (#973 review): closed with no answer, by its
    /// presenter, Command-Period or Escape, the question's `cancel` runs
    /// exactly once, for that item, in both layouts.
    func testAnItemQuestionClosedWithNoAnswerIsCancelledOnce() {
        let layouts: [(question: FactsQuestion, goAheadIsTheDefault: Bool, what: String)] = [
            (question: QuestionKeysTests.replaceQuestion(), goAheadIsTheDefault: false, what: "The name is taken"),
            (question: PlanSharing.newPasswordQuestion(earlierYearShared: true), goAheadIsTheDefault: true, what: "after Change Password"),
        ]
        for layout in layouts {
            for route in ["closed by its presenter", "Command-Period", "Escape"] {
                let answers: Answers = Answers()
                answers.asked = Asked(id: "A", question: layout.question, goAheadIsTheDefault: layout.goAheadIsTheDefault)
                let window: NSWindow = windowShowing(ItemPage(answers: answers))
                if route == "Command-Period" {
                    press(.commandPeriod, in: window)
                } else if route == "Escape" {
                    press(.escape, in: window)
                } else {
                    answers.asked = nil
                }
                XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "\(layout.what), \(route): the sheet did not go away")
                _ = runUntil(timeout: 0.5) { false }
                XCTAssertEqual(answers.cancelled, ["A"], "\(layout.what), \(route): cancel ran for \(answers.cancelled)")
                XCTAssertNil(answers.asked, "\(layout.what), \(route): the question is still asked")
                close(window)
            }
        }
    }

    /// An item question that was answered records nothing more when its
    /// sheet goes away (#973 review): Return is Share Again after Change
    /// Password, and `cancel` never runs.
    func testAnAnsweredItemQuestionRecordsNothingMoreWhenItCloses() {
        let answers: Answers = Answers()
        answers.asked = Asked(id: "A", question: PlanSharing.newPasswordQuestion(earlierYearShared: true), goAheadIsTheDefault: true)
        let window: NSWindow = windowShowing(ItemPage(answers: answers))
        press(.returnKey, in: window)
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "Return did not close the sheet")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(answers.answer, "go", "Return was not Share Again")
        XCTAssertEqual(answers.cancelled, [], "the sheet closing after Share Again ran cancel")
        close(window)
    }

    /// When the item changes from A to B while A's question is open, A's
    /// dismissal cancels A, the question that was showing, and B stays
    /// asked (#973 review: the presenter once remembered only the newest
    /// item, so A's dismissal cancelled B). Then B, closed unanswered, is
    /// cancelled once as itself.
    func testChangingTheItemCancelsOnlyTheQuestionThatWasShowing() {
        let question: FactsQuestion = QuestionKeysTests.replaceQuestion()
        let answers: Answers = Answers()
        answers.asked = Asked(id: "A", question: question, goAheadIsTheDefault: false)
        let window: NSWindow = windowShowing(ItemPage(answers: answers))
        answers.asked = Asked(id: "B", question: question, goAheadIsTheDefault: false)
        XCTAssertTrue(runUntil(timeout: 3) { answers.cancelled == ["A"] }, "A's dismissal did not cancel A (cancelled \(answers.cancelled))")
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet != nil }, "B's question is not showing")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(answers.cancelled, ["A"], "A's dismissal cancelled \(answers.cancelled)")
        XCTAssertEqual(answers.asked?.id, "B", "B is no longer asked")
        XCTAssertNotNil(window.attachedSheet, "B's question closed with A's")
        answers.asked = nil
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "B's sheet did not go away")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(answers.cancelled, ["A", "B"], "closing B with no answer: cancel ran for \(answers.cancelled)")
        close(window)
    }

    /// The system closing a sheet answers Cancel BEFORE the presenter's
    /// state reads closed (#973 review). `cancelOperation` on the sheet's
    /// window is the route Command-Period took on the second Mac, measured:
    /// SwiftUI sets the presentation's binding to false and runs no button.
    /// The binding route answers at that moment; `onDismiss` alone would
    /// answer only after the presenter's state already read closed with no
    /// answer (measured with the setter's `cancel` taken out: the answer
    /// read at closing was ""). Checked for both presenters.
    func testTheSystemClosingASheetAnswersCancelBeforeThePresenterSeesItClosed() {
        let question: FactsQuestion = QuestionKeysTests.replaceQuestion()

        let answers: Answers = Answers()
        let window: NSWindow = windowShowing(FactsPage(question: question, goAheadIsTheDefault: false, answers: answers))
        window.attachedSheet?.cancelOperation(nil)
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "isPresented: the system did not close the sheet")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(answers.answerWhenClosed, "cancel", "isPresented: the presenter saw the question closed before it was answered")
        XCTAssertEqual(answers.cancelCount, 1, "isPresented: cancel ran \(answers.cancelCount) times")
        close(window)

        let itemAnswers: Answers = Answers()
        itemAnswers.asked = Asked(id: "A", question: question, goAheadIsTheDefault: false)
        let itemWindow: NSWindow = windowShowing(ItemPage(answers: itemAnswers))
        itemWindow.attachedSheet?.cancelOperation(nil)
        XCTAssertTrue(runUntil(timeout: 3) { itemWindow.attachedSheet == nil }, "item: the system did not close the sheet")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(itemAnswers.answerWhenClosed, "cancel", "item: the presenter saw the question closed before it was answered")
        XCTAssertEqual(itemAnswers.cancelled, ["A"], "item: cancel ran for \(itemAnswers.cancelled)")
        close(itemWindow)
    }

    /// A question asked again after it was answered is a new question
    /// (#973 review): its Cancel runs again, once. Checked for both
    /// presenters, since each keeps its "answered" fact per showing.
    func testAQuestionAskedAgainCanBeCancelledAgain() {
        let question: FactsQuestion = QuestionKeysTests.replaceQuestion()

        let answers: Answers = Answers()
        let window: NSWindow = windowShowing(FactsPage(question: question, goAheadIsTheDefault: false, answers: answers))
        press(.escape, in: window)
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "isPresented: the first Escape did not close the question")
        _ = runUntil(timeout: 0.5) { false }
        answers.showing = true
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet != nil }, "isPresented: the question was not asked again")
        _ = runUntil(timeout: 0.7) { false }
        press(.escape, in: window)
        XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "isPresented: the second Escape did not close the question")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(answers.cancelCount, 2, "isPresented: cancel ran \(answers.cancelCount) times for two showings")
        close(window)

        let itemAnswers: Answers = Answers()
        itemAnswers.asked = Asked(id: "A", question: question, goAheadIsTheDefault: false)
        let itemWindow: NSWindow = windowShowing(ItemPage(answers: itemAnswers))
        press(.escape, in: itemWindow)
        XCTAssertTrue(runUntil(timeout: 3) { itemWindow.attachedSheet == nil }, "item: the first Escape did not close the question")
        _ = runUntil(timeout: 0.5) { false }
        itemAnswers.asked = Asked(id: "A", question: question, goAheadIsTheDefault: false)
        XCTAssertTrue(runUntil(timeout: 3) { itemWindow.attachedSheet != nil }, "item: the question was not asked again")
        _ = runUntil(timeout: 0.7) { false }
        press(.escape, in: itemWindow)
        XCTAssertTrue(runUntil(timeout: 3) { itemWindow.attachedSheet == nil }, "item: the second Escape did not close the question")
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertEqual(itemAnswers.cancelled, ["A", "A"], "item: cancel ran for \(itemAnswers.cancelled) over two showings")
        close(itemWindow)
    }

    /// Every question with its facts is presented through
    /// `.factsQuestionSheet`, which makes closing without an answer Cancel
    /// (#973); a bare `.sheet` around one would lose that silently.
    func testEveryQuestionIsPresentedSoThatClosingIsCancel() throws {
        let app: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers")
        let sheetItself: String = app.appendingPathComponent("Views/Helpers/FactsQuestionSheet.swift").path
        var questionsFound: Int = 0
        var presentedSo: Int = 0
        var filesWithABareSheet: [String] = []
        let walker: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(at: app, includingPropertiesForKeys: nil)
        while let file = walker?.nextObject() as? URL {
            if file.pathExtension != "swift" || file.path == sheetItself {
                continue
            }
            let text: String = try String(contentsOf: file, encoding: .utf8)
            let questionsHere: Int = text.components(separatedBy: "FactsQuestionSheet(").count - 1
            let presentedHere: Int = text.components(separatedBy: ".factsQuestionSheet(").count - 1
            questionsFound += questionsHere
            presentedSo += presentedHere
            if questionsHere != presentedHere {
                filesWithABareSheet.append(file.lastPathComponent)
            }
        }
        XCTAssertEqual(questionsFound, 8, """
            The name is taken, Restore from Backup, Stop Sharing, \
            the two that remove an assistant (#1002), Remove Token, a pasted token's class websites (#1129), \
            and deleting an old website (#723)
            """)
        // The class websites question alone takes the place of the box in the
        // box's own sheet; the test below closes it by each route.
        XCTAssertEqual(filesWithABareSheet, ["DeployTokenRows.swift"], "a question is presented with a bare .sheet")
        XCTAssertEqual(presentedSo, 7)
    }

    /// The class websites question is Cancel however its sheet closes: by
    /// Escape, by Command-Period, or by no button at all.
    func testClosingTheClassWebsitesQuestionIsCancel() async throws {
        let ways: [Key?] = [Key.escape, Key.commandPeriod, nil]
        for way in ways {
            let panel: DeployTokenPanel = DeployTokenPanel(destination: .netlify)
            panel.states = DeployTokenStates()
            panel.settings = AppSettings(store: TestDefaults.makeStore())
            panel.findWorkingFolder = {
                return URL(fileURLWithPath: "/nonexistent-working-folder")
            }
            var timesSent: Int = 0
            panel.runLauncher = { _, _, _ in
                timesSent += 1
                return DeployTokenAnswer(
                    saved: false, answer: "accepted", endsOn: nil, problem: "tokenCannotReachSites", unreachable: ["ICS3U/2"]
                )
            }
            panel.openTheSheet()
            await panel.save(pasted: "an-invented-token")
            XCTAssertTrue(panel.isAskingAboutWebsites)
            let window: NSWindow = windowShowing(Form { DeployTokenRows(panel: panel) })
            if let way {
                press(way, in: window)
            } else {
                panel.isShowingChange = false
            }
            XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "it closed")
            XCTAssertTrue(runUntil(timeout: 3) { !panel.isAskingAboutWebsites }, "it was answered")
            XCTAssertFalse(panel.isShowingChange)
            XCTAssertEqual(panel.pasteForTheSheet, "")
            XCTAssertEqual(timesSent, 1, "nothing was saved")
            close(window)
        }
    }

    /// The five questions that moved from alerts (#1002): Return answers
    /// nothing, and Escape and Command-Period cancel, once each.
    func testReturnDoesNothingAndEscapeIsCancelOnTheFiveQuestionsThatWereAlerts() throws {
        for (what, question) in try QuestionRowsContractTests.fiveQuestions() {
            checkReturnAnswersNothing(to: question, what: what)
            for key in [Key.escape, Key.commandPeriod] {
                let answers: ThreeAnswers = ThreeAnswers(question: question)
                let window: NSWindow = windowShowing(ThreeAnswersPage(answers: answers))
                press(key, in: window)
                XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "\(what): \(key) did not close it")
                XCTAssertEqual(answers.given, ["cancel"], "\(what): \(key)")
                close(window)
            }
        }
    }

    /// R43-83: a backup made for one section has three buttons in this
    /// order, each does its own action once, and none is the default. A
    /// question with two answers draws two.
    func testEachButtonOfAQuestionRunsItsOwnActionOnce() throws {
        for (what, question) in try QuestionRowsContractTests.fiveQuestions() + [("The name is taken", QuestionKeysTests.replaceQuestion())] {
            var expected: [(title: String, answer: String, identifier: String)] = [
                (title: question.cancel, answer: "cancel", identifier: "testCancel"),
            ]
            if let otherAction = question.otherAction {
                let other: (title: String, answer: String, identifier: String) =
                    (title: otherAction, answer: "other", identifier: "testOtherGoAhead")
                if question.otherActionLeads {
                    expected.insert(other, at: 0)
                } else {
                    expected.append(other)
                }
            }
            expected.append((title: question.action, answer: "go", identifier: "testGoAhead"))
            for each in expected {
                let answers: ThreeAnswers = ThreeAnswers(question: question)
                let window: NSWindow = windowShowing(ThreeAnswersPage(answers: answers))
                let buttons: [AccessibilityTree.Element] = sheetButtons(in: window)
                var titles: [String] = []
                for button in buttons {
                    let title: String = button.names.joined(separator: ", ")
                    titles.append(title)
                    XCTAssertEqual(button.frame.height, buttons[0].frame.height, "\(what): \(title)")
                    XCTAssertGreaterThanOrEqual(
                        button.frame.width + 0.5, widthNeeded(for: title), "\(what): \(title) is cut off"
                    )
                }
                var expectedTitles: [String] = []
                for one in expected {
                    expectedTitles.append(one.title)
                }
                XCTAssertEqual(titles, expectedTitles, what)
                XCTAssertEqual(AccessibilityTree.press(identifiedAs: each.identifier, inWindowTitled: window.title).count, 1, each.title)
                XCTAssertTrue(runUntil(timeout: 3) { window.attachedSheet == nil }, "\(what): \(each.title) did not close it")
                XCTAssertEqual(answers.given, [each.answer], "\(what): \(each.title)")
                close(window)
            }
        }
    }

    /// VoiceOver reads each fact as "label, value": the colon that is drawn
    /// (R43-92) is not in it.
    func testVoiceOverReadsEachFactWithNoColon() throws {
        let question: FactsQuestion = try QuestionRowsContractTests.fiveQuestions()[1].1
        let window: NSWindow = windowShowing(ThreeAnswersPage(answers: ThreeAnswers(question: question)))
        window.title = "Question \(UUID().uuidString)"
        let tree: AccessibilityTree = AccessibilityTree(ofWindowTitled: window.title)
        var read: [String] = []
        for element in tree.elements(identifiedAs: "testRow") {
            read.append(element.value)
        }
        var expected: [String] = []
        for row in question.rows {
            expected.append("\(row.label), \(row.value)")
        }
        XCTAssertEqual(read, expected, tree.described())
        close(window)
    }

    /// A restore that is refused at once says so in an alert on the same
    /// view: the alert still comes up after the sheet has gone (#1002).
    func testAnAlertRaisedByAnAnswerShowsAfterTheSheetCloses() throws {
        let five: [(String, FactsQuestion)] = try QuestionRowsContractTests.fiveQuestions()
        let answers: ThreeAnswers = ThreeAnswers(question: five[1].1)
        answers.answerRaisesAnAlert = true
        let window: NSWindow = windowShowing(ThreeAnswersPage(answers: answers))
        window.title = "Question \(UUID().uuidString)"
        XCTAssertEqual(AccessibilityTree.press(identifiedAs: "testGoAhead", inWindowTitled: window.title).count, 1)
        XCTAssertTrue(runUntil(timeout: 5) {
            for view in allViews(in: window.attachedSheet?.contentView) {
                if let button = view as? NSButton, button.title == "OK" {
                    return true
                }
            }
            return false
        }, "the alert did not come up")
        close(window)
    }

    /// The public-address warning: Share Without a Password used to take
    /// Return (the note in #832). Since #833 it comes after the two tables,
    /// on #834's sheet, and since #973 Return answers nothing there and
    /// Escape is Cancel.
    func testReturnDoesNothingAndEscapeIsCancelOnThePublicAddressWarning() {
        let question: FactsQuestion = PlanSharing.warningQuestion(shared: 3, heldBack: 1, keysInShared: 1)
        checkReturnDoesNothingAndEscapeCancels(what: "the public-address warning", question: question) {
            let answers: Answers = Answers()
            let page: FactsPage = FactsPage(
                question: question,
                goAheadIsTheDefault: false,
                answers: answers
            )
            let window: NSWindow = windowShowing(page)
            return (window: window,
                    stillAsked: { return window.attachedSheet != nil },
                    wentAhead: { return answers.answer == "go" })
        }
    }

    /// After Change Password (#833): Share Again is the default, Russell's
    /// choice, and Escape is Later.
    func testReturnIsShareAgainAndEscapeIsLaterAfterChangePassword() {
        let question: FactsQuestion = PlanSharing.newPasswordQuestion(earlierYearShared: true)
        checkTheAnswer(to: question, goAheadIsTheDefault: true, key: Key.returnKey, is: "go", what: "after Change Password")
        checkTheAnswer(to: question, goAheadIsTheDefault: true, key: Key.escape, is: "cancel", what: "after Change Password")
    }

    /// The two-lists sheet (#987, D4): no button is the default, so Return
    /// shares nothing and the sheet stays; Escape is Cancel. Until #987
    /// Cancel was the default and Return cancelled.
    func testTheTwoListsSheetHasNoDefaultAndEscapeIsCancel() {
        let afterReturn: Answers = Answers()
        let returnWindow: NSWindow = windowShowing(ListsPage(answers: afterReturn))
        press(.returnKey, in: returnWindow)
        _ = runUntil(timeout: 0.5) { false }
        XCTAssertTrue(afterReturn.showing, "Return closed the two-lists sheet")
        XCTAssertEqual(afterReturn.answer, "", "Return answered the two-lists sheet")
        // The positive check (#987 review): the same sheet answers Escape.
        press(.escape, in: returnWindow)
        XCTAssertTrue(runUntil(timeout: 3) { !afterReturn.showing }, "after Return, Escape did not reach the two-lists sheet")
        XCTAssertEqual(afterReturn.answer, "cancel", "Escape after Return on the two-lists sheet")
        close(returnWindow)

        let afterEscape: Answers = Answers()
        let escapeWindow: NSWindow = windowShowing(ListsPage(answers: afterEscape))
        press(.escape, in: escapeWindow)
        XCTAssertTrue(runUntil(timeout: 3) { !afterEscape.showing }, "Escape did not close the two-lists sheet")
        XCTAssertEqual(afterEscape.answer, "cancel", "Escape on the two-lists sheet is Cancel")
        close(escapeWindow)
    }

    /// Command-Period on the two-lists sheet is its Cancel, and never
    /// shares (#987; Keyboards: "Command-Period: Cancel an operation"): its
    /// Cancel tells the share it was not answered, so a close that skipped
    /// it would leave the share waiting. A Command-Period that did nothing
    /// fails here too (#987 review).
    func testCommandPeriodOnTheTwoListsSheetNeverShares() {
        let answers: Answers = Answers()
        let window: NSWindow = windowShowing(ListsPage(answers: answers))
        press(.commandPeriod, in: window)
        XCTAssertTrue(runUntil(timeout: 3) { !answers.showing }, "Command-Period did not close the two-lists sheet")
        XCTAssertNotEqual(answers.answer, "share", "Command-Period shared")
        XCTAssertEqual(answers.answer, "cancel", "Command-Period closed the two-lists sheet without its Cancel")
        close(window)
    }

    /// Return in the wizard's course-code field with a code highlighted
    /// chooses that code, and does not create the course (#987 review): a
    /// default button is offered Return before the field's `onKeyPress`.
    /// With the list put away and the form complete, Return is Create
    /// Course (D32): the positive check, in the same sheet.
    func testReturnInTheCodeFieldChoosesTheSuggestion() {
        let answers: Answers = Answers()
        let window: NSWindow = windowShowing(CodeFieldPage(answers: answers))
        if let sheet = window.attachedSheet {
            for view in allViews(in: sheet.contentView) {
                if let field = view as? NSTextField, field.isEditable {
                    sheet.makeFirstResponder(field)
                }
            }
        }
        _ = runUntil(timeout: 0.3) { false }
        press(.returnKey, in: window)
        _ = runUntil(timeout: 1) { !answers.answer.isEmpty }
        XCTAssertEqual(answers.answer, "chose ICS3U", "Return with a code highlighted")
        XCTAssertFalse(answers.showing, "the list did not go away")
        _ = runUntil(timeout: 0.5) { false }
        press(.returnKey, in: window)
        XCTAssertTrue(runUntil(timeout: 2) { answers.answer == "created" }, "with the list away, Return is not Create Course")
        close(window)
    }

    /// The wizard's two key rules (#987): Create Course takes Return once
    /// the form is complete and the course-code list is away; Cancel takes
    /// Escape except while the list is shown or the course is being made
    /// (Russell, 2026-11-18).
    func testTheWizardsKeyRules() {
        XCTAssertTrue(NewCourseWizardView.createCourseIsTheDefault(formIsComplete: true, suggestionsAreShown: false))
        XCTAssertFalse(NewCourseWizardView.createCourseIsTheDefault(formIsComplete: true, suggestionsAreShown: true))
        XCTAssertFalse(NewCourseWizardView.createCourseIsTheDefault(formIsComplete: false, suggestionsAreShown: false))
        XCTAssertTrue(NewCourseWizardView.cancelAnswersEscape(suggestionsAreShown: false, isCreating: false))
        XCTAssertFalse(NewCourseWizardView.cancelAnswersEscape(suggestionsAreShown: true, isCreating: false))
        XCTAssertFalse(NewCourseWizardView.cancelAnswersEscape(suggestionsAreShown: false, isCreating: true))
    }

    /// "Set up {tool}?" (#987, D3): going ahead loses no work, so Download
    /// and Set Up is the default and takes Return; Cancel takes Escape; and
    /// Command-Period closes it without setting anything up.
    func testReturnSetsUpAndEscapeCancelsOnTheSetUpQuestion() {
        let afterReturn: Answers = Answers()
        let returnWindow: NSWindow = windowShowing(SetUpPage(answers: afterReturn))
        press(.returnKey, in: returnWindow)
        XCTAssertTrue(runUntil(timeout: 3) { !afterReturn.showing }, "Return did not answer the set-up question")
        XCTAssertEqual(afterReturn.answer, "setUp", "Return on the set-up question")
        close(returnWindow)

        let afterEscape: Answers = Answers()
        let escapeWindow: NSWindow = windowShowing(SetUpPage(answers: afterEscape))
        press(.escape, in: escapeWindow)
        XCTAssertTrue(runUntil(timeout: 3) { !afterEscape.showing }, "Escape did not close the set-up question")
        XCTAssertEqual(afterEscape.answer, "cancel", "Escape on the set-up question is Cancel")
        close(escapeWindow)

        let afterPeriod: Answers = Answers()
        let periodWindow: NSWindow = windowShowing(SetUpPage(answers: afterPeriod))
        press(.commandPeriod, in: periodWindow)
        XCTAssertTrue(runUntil(timeout: 3) { !afterPeriod.showing }, "Command-Period did not close the set-up question")
        XCTAssertNotEqual(afterPeriod.answer, "setUp", "Command-Period set the assistant up")
        close(periodWindow)
    }

    /// The facts sheet's go-ahead is not red on a risky question (#987,
    /// Russell's ruling Q1 on #975): the teacher chose it deliberately.
    /// Read from the source, since SwiftUI draws a sheet's plain button
    /// without an `NSButton` to ask.
    func testTheRiskyGoAheadIsNotRed() throws {
        let file: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Helpers/FactsQuestionSheet.swift")
        let code: String = TextFieldStyleScanTests.codeWithoutComments(try String(contentsOf: file, encoding: .utf8))
        XCTAssertFalse(code.contains(".destructive"), "a facts question's go-ahead is drawn red")
    }

    /// Already true before #832; kept so a Cancel added to the console
    /// later cannot take Escape away unnoticed.
    func testReturnAndEscapeCloseTheFinishedShareConsole() {
        for key in [Key.returnKey, Key.escape] {
            let planRunner: PlanShareRunner = PlanShareRunner()
            planRunner.isShowingSheet = true
            let window: NSWindow = windowShowing(ConsolePage(planRunner: planRunner))
            press(key, in: window)
            XCTAssertTrue(runUntil(timeout: 3) { !planRunner.isShowingSheet }, "\(key) did not close the finished share's console")
            close(window)
        }
    }
}
