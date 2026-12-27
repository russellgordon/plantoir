import XCTest

/// Getting past the question Deploy asks about classes dated after the next
/// one (#475), shared by the UI tests that must get past it (#492).
extension XCTestCase {

    // MARK: - Functions

    /// Waits for a deploy to describe its progress, first answering the
    /// question Deploy asks about classes dated after the next one, if it
    /// appears. Returns whether progress is being described; when it is not,
    /// the test has already failed with which of the three waits ran out.
    ///
    /// Every class in the question starts ticked to go out, so Return, its
    /// "Deploy Ticked" button, keeps them all. That is what the Keep All and
    /// Deploy button did until #694 removed it. Return rather than a click,
    /// so the pointer stays where a picture had it parked.
    ///
    /// Both outcomes are watched for together. Waiting for the question alone
    /// would use up a deploy that asks nothing and is over in seconds.
    func keepAllClassesDatedLaterIfAsked(
        in application: XCUIApplication, orUntil progress: XCUIElement,
        file: StaticString = #filePath, line: UInt = #line
    ) -> Bool {
        let question: XCUIElement = application.descendants(matching: .any)
            .matching(identifier: "laterClassesTable")
            .firstMatch
        let deadline: Date = Date().addingTimeInterval(60)
        while Date() < deadline {
            if progress.exists {
                return true
            }
            if question.exists {
                application.typeKey(.return, modifierFlags: [])
                // The sheet has to be gone before the window is used or photographed.
                guard question.waitForNonExistence(timeout: 20) else {
                    XCTFail("Return did not answer the question about classes dated later: it is still up", file: file, line: line)
                    return false
                }
                guard progress.waitForExistence(timeout: 60) else {
                    XCTFail("The question about classes dated later was answered, but no deploy progress followed", file: file, line: line)
                    return false
                }
                return true
            }
            Thread.sleep(forTimeInterval: 0.05)
        }
        XCTFail("Deploy was pressed, but neither its progress nor the question about classes dated later appeared", file: file, line: line)
        return false
    }
}
