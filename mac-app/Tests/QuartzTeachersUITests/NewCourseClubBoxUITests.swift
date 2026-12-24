import XCTest

/// "This is a club" in New Course, through the real window with real keys
/// (#1146): the box follows the code as it is typed and as a suggestion is
/// picked, until the teacher ticks it, and from then on it is theirs.
///
/// `ReferencePanelTypingTests` asks the same of the panel drawn off the
/// screen, where the fault showed in 9 runs of 124: after "chem" the box
/// stayed off although the panel had read the code. Every wait here is for
/// the thing itself, so a box that never moves fails the test; do not answer
/// such a failure with a longer wait.
final class NewCourseClubBoxUITests: XCTestCase {

    // MARK: - Set up

    override func setUp() {
        super.setUp()
        continueAfterFailure = false
    }

    // MARK: - Helpers

    /// Opens New Course and returns the app with the wizard showing.
    private func openNewCourse() throws -> XCUIApplication {
        let application: XCUIApplication = try IsolatedLaunch.launch().application
        let newCourseButton: XCUIElement = application.buttons["addCourseButton"].firstMatch
        XCTAssertTrue(newCourseButton.waitForExistence(timeout: 20))
        newCourseButton.click()
        XCTAssertTrue(codeField(in: application).waitForExistence(timeout: 10), "New Course never opened.")
        XCTAssertTrue(clubBox(in: application).waitForExistence(timeout: 10), "No club box.")
        return application
    }

    private func codeField(in application: XCUIApplication) -> XCUIElement {
        return application.textFields["wizardCourseCodeField"]
    }

    private func clubBox(in application: XCUIApplication) -> XCUIElement {
        return application.descendants(matching: .any).matching(identifier: "clubToggle").firstMatch
    }

    /// Replaces what the code box holds, with the keys a teacher presses.
    private func type(_ text: String, in application: XCUIApplication) {
        let field: XCUIElement = codeField(in: application)
        field.click()
        field.typeKey("a", modifierFlags: .command)
        field.typeText(text)
        wait(for: field, toMatch: NSPredicate(format: "value == %@", text), saying: "the code box holds \(text)")
    }

    /// Picks a course from the list under the code box.
    private func pick(_ code: String, in application: XCUIApplication) {
        let row: XCUIElement = application.buttons["courseCodeSuggestion-\(code)"]
        XCTAssertTrue(row.waitForExistence(timeout: 10), "\(code) is not among the suggestions")
        row.click()
        wait(
            for: codeField(in: application), toMatch: NSPredicate(format: "value == %@", code),
            saying: "the code box holds the picked \(code)"
        )
    }

    private func waitForTheClubBox(toBeOn isOn: Bool, in application: XCUIApplication, saying what: String) {
        wait(
            for: clubBox(in: application),
            toMatch: NSPredicate(format: "value == %@", NSNumber(value: isOn ? 1 : 0)),
            saying: what
        )
    }

    /// The panel has read the code: the empty name box shows the name that
    /// code gives. Asked before "the box did NOT move", which would otherwise
    /// pass on a panel that had not read the code yet.
    private func waitForTheName(_ name: String, in application: XCUIApplication) {
        wait(
            for: application.textFields["wizardCourseNameField"],
            toMatch: NSPredicate(format: "placeholderValue == %@", name),
            saying: "the panel has read the code for \(name)"
        )
    }

    private func wait(for element: XCUIElement, toMatch predicate: NSPredicate, saying what: String) {
        let expectation: XCTNSPredicateExpectation = XCTNSPredicateExpectation(predicate: predicate, object: element)
        let result: XCTWaiter.Result = XCTWaiter().wait(for: [expectation], timeout: 10)
        XCTAssertEqual(result, .completed, "Never happened: \(what). Value: \(String(describing: element.value))")
    }

    // MARK: - Tests

    /// "chem" has the shape of a club's code, "SCH3U" a course's.
    func testTheClubBoxFollowsTypingAndAPickedSuggestion() throws {
        let application: XCUIApplication = try openNewCourse()
        waitForTheClubBox(toBeOn: false, in: application, saying: "the box starts off")

        type("chem", in: application)
        waitForTheClubBox(toBeOn: true, in: application, saying: "chem ticks the box")

        type("SCH3U", in: application)
        waitForTheClubBox(toBeOn: false, in: application, saying: "SCH3U unticks the box")

        type("chem", in: application)
        waitForTheClubBox(toBeOn: true, in: application, saying: "chem ticks the box again")

        pick("SCH3U", in: application)
        waitForTheClubBox(toBeOn: false, in: application, saying: "picking SCH3U unticks the box")
    }

    /// A tick of the teacher's own stays through typing and picking.
    func testATeachersOwnTickOfTheClubBoxIsKept() throws {
        let application: XCUIApplication = try openNewCourse()
        type("chem", in: application)
        pick("SCH3U", in: application)
        waitForTheName("Chem", in: application)
        waitForTheClubBox(toBeOn: false, in: application, saying: "SCH3U is not a club")

        clubBox(in: application).click()
        waitForTheClubBox(toBeOn: true, in: application, saying: "the teacher's tick is taken")

        type("ICS3U", in: application)
        waitForTheName("Intro to Comp Sci", in: application)
        waitForTheClubBox(toBeOn: true, in: application, saying: "the tick is kept while a course's code is typed")

        type("chem", in: application)
        pick("SCH3U", in: application)
        waitForTheName("Chem", in: application)
        waitForTheClubBox(toBeOn: true, in: application, saying: "the tick is kept when a course is picked")
    }
}
