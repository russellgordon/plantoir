import XCTest

/// A first deploy to Netlify, through the real window (#125, #1019): one
/// sheet asks for the last name and the website address before anything
/// starts, and nothing is asked afterwards.
///
/// `deploy.sh` is replaced by a script this test writes. It asks as
/// `deploy.py` does when the app runs it: the `PLANTOIR_QUESTION:` line, then
/// the words, which are read from `contracts/app-rules.json` →
/// `credentialPrompts.cases`.
///
/// **What it proves:**
/// 1. Deploy opens the sheet and starts no launcher;
/// 2. the address follows the last name as it is typed;
/// 3. what was typed in both boxes reaches the launcher, with no other sheet;
/// 4. a second section is asked for its address only, with the saved last
///    name in it;
/// 5. Cancel there starts nothing;
/// 6. the trail never holds an answer.
///
/// Launched through `IsolatedLaunch`, so the trail read in 6 is the
/// redirected one and nothing reaches the teacher's own.
final class NewSiteDialogUITests: XCTestCase {

    // MARK: - Stored properties

    private var deployPIDFileURL: URL?

    /// The app under test, so a failure can print what was on screen.
    private var applicationUnderTest: XCUIApplication?

    /// Prints the element tree at the first failure: a dialog nobody had
    /// driven before is read off the real tree, not assumed.
    override func record(_ issue: XCTIssue) {
        if issue.type == .assertionFailure, let applicationUnderTest {
            print("=== NEW SITE DIALOG TREE AT FAILURE ===")
            print(applicationUnderTest.debugDescription)
            self.applicationUnderTest = nil
        }
        super.record(issue)
    }

    // MARK: - Setting up and tearing down

    /// Stops at the first failure: each step drives the next, so a red step
    /// otherwise cascades into minutes of timeouts that bury the one line
    /// that says what broke.
    override func setUp() {
        super.setUp()
        continueAfterFailure = false
    }

    override func tearDown() {
        if let deployPIDFileURL {
            StubLaunchers.reap(pidFileURL: deployPIDFileURL, expectingNamePrefix: "bash")
        }
        deployPIDFileURL = nil
        super.tearDown()
    }

    // MARK: - The test

    func testAFirstDeployAsksBeforeItStartsAndCancelStartsNothing() throws {
        let contract: CredentialContract = try CredentialContract.read()
        let fixtureURL: URL = try UITestFolders.makeFixture()
        for section in [1, 2] {
            let publicURL: URL = fixtureURL
                .appendingPathComponent("courses/EXC2O/.merged_output/section\(section)/public")
            try FileManager.default.createDirectory(at: publicURL, withIntermediateDirectories: true)
            try "<html></html>".write(
                to: publicURL.appendingPathComponent("index.html"), atomically: true, encoding: .utf8
            )
        }
        // A preview launcher that does nothing, in case a deploy decides to
        // rebuild first: under a state folder only stubs may run, and the
        // fixture's copy of the REAL preview.sh would resolve the real home.
        let quietPreview: URL = fixtureURL.appendingPathComponent("preview.sh")
        try "#!/bin/bash\necho \"Build finished (stub)\"\nexit 0\n".write(to: quietPreview, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: quietPreview.path)
        let stub: StubDeploy = try StubDeploy.write(in: fixtureURL, contract: contract)
        deployPIDFileURL = stub.pidFileURL

        let launch: IsolatedLaunch = try IsolatedLaunch.launch(workspace: fixtureURL)
        let application: XCUIApplication = launch.application
        applicationUnderTest = application

        // 1 — Section 1: the sheet, and no launcher yet.
        select(section: 1, in: application)
        application.buttons["deployButton"].click()
        let lastName: XCUIElement = application.textFields["websiteAddressLastNameField"]
        let address: XCUIElement = application.textFields["websiteAddressField"]
        let deploy: XCUIElement = application.buttons["websiteAddressDeployButton"]
        XCTAssertTrue(lastName.waitForExistence(timeout: 20), "Deploy did not ask for the last name.")
        XCTAssertTrue(address.exists, "The address is not in the same sheet.")
        XCTAssertFalse(deploy.isEnabled, "Deploy can be pressed with no last name.")
        XCTAssertFalse(stub.hasStarted(), "The launcher started before the sheet was answered.")

        // 2 — the address follows the last name. The box has the keyboard.
        application.typeText("Testerson")
        XCTAssertEqual(lastName.value as? String, "Testerson", "The last name's box does not have the keyboard.")
        XCTAssertEqual(address.value as? String, StubDeploy.expectedDefault(section: 1, surname: "testerson"))

        // 3 — what was typed reaches the launcher, and nothing else is asked.
        address.click()
        address.typeKey("a", modifierFlags: .command)
        address.typeKey(.delete, modifierFlags: [])
        address.typeText("Typed-address-154")
        XCTAssertEqual(address.value as? String, "typed-address-154")
        address.typeKey(.return, modifierFlags: [])
        let answered: Bool = StateDirectoryUITests.waitUntil(seconds: 20) {
            return stub.answers().contains("section1=typed-address-154")
        }
        XCTAssertTrue(answered, "The launcher never received the address. It had: \(stub.answers())")
        XCTAssertTrue(stub.answers().contains("lastName=Testerson"), "The launcher never received the last name.")
        let firstFinished: Bool = StateDirectoryUITests.waitUntil(seconds: 20) {
            return application.buttons["deployButton"].isEnabled
        }
        XCTAssertTrue(firstFinished, "Section 1's deploy never finished.")
        XCTAssertFalse(application.sheets.firstMatch.exists, "Something else was asked.")

        // 4 — Section 2: the address only.
        let startsBefore: Int32 = try stub.recordedProcessID()
        select(section: 2, in: application)
        application.buttons["deployButton"].click()
        XCTAssertTrue(address.waitForExistence(timeout: 20), "Section 2 was not asked for its address.")
        XCTAssertFalse(lastName.exists, "Section 2 was asked for the last name.")
        XCTAssertEqual(address.value as? String, StubDeploy.expectedDefault(section: 2, surname: "testerson"))

        // 5 — Cancel starts nothing.
        application.buttons["websiteAddressCancelButton"].click()
        XCTAssertTrue(address.waitForNonExistence(timeout: 10), "Cancel left the sheet up.")
        XCTAssertTrue(application.buttons["deployButton"].isEnabled, "Deploy is not available again after Cancel.")
        XCTAssertEqual(try stub.recordedProcessID(), startsBefore, "Cancel started the launcher.")
        XCTAssertFalse(stub.answers().contains("section2="), "Section 2 was answered despite Cancel.")

        // 6 — the trail never holds an answer.
        var carriesAnAnswer: [String] = []
        for line in launch.trailLines() {
            if line.lowercased().contains("testerson") || line.contains("typed-address-154") {
                carriesAnAnswer.append(line)
            }
        }
        XCTAssertEqual(carriesAnAnswer, [], "The trail recorded an answer.")

        application.typeKey("q", modifierFlags: .command)
    }

    // MARK: - Functions

    private func select(section: Int, in application: XCUIApplication) {
        let courseRow: XCUIElement = application.outlines.staticTexts["EXC2O"]
        XCTAssertTrue(courseRow.waitForExistence(timeout: 20))
        let sectionRow: XCUIElement = application.outlines.staticTexts["Section \(section)"]
        if !sectionRow.exists {
            courseRow.click()
            application.typeKey(.rightArrow, modifierFlags: [])
        }
        XCTAssertTrue(sectionRow.waitForExistence(timeout: 10), "Section \(section) is not in the sidebar.")
        sectionRow.click()
    }
}

/// The strings this test takes from the contract rather than retyping.
struct CredentialContract {

    // MARK: - Stored properties

    let surnamePrompt: String
    let siteNamePrompt: String

    // MARK: - Functions

    static func read() throws -> CredentialContract {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/app-rules.json")
        let parsed: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let prompts: [String: Any] = try XCTUnwrap(parsed["credentialPrompts"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(prompts["cases"] as? [[String: Any]])
        return CredentialContract(
            surnamePrompt: try firstPrompt(expecting: "teacherSurname", in: cases),
            siteNamePrompt: try firstPrompt(expecting: "siteName", in: cases)
        )
    }

    static func firstPrompt(expecting name: String, in cases: [[String: Any]]) throws -> String {
        for item in cases {
            if item["expectRequest"] as? String == name, let prompt = item["prompt"] as? String {
                return prompt
            }
        }
        throw XCTSkip("contracts/app-rules.json has no credentialPrompts case for \(name)")
    }
}

/// A `deploy.sh` that asks deploy.py's two first-publish questions and
/// writes down what it was told.
struct StubDeploy {

    // MARK: - Stored properties

    let pidFileURL: URL
    let stateURL: URL

    // MARK: - Functions

    static func expectedDefault(section: Int, surname: String) -> String {
        let year: Int = Calendar.current.component(.year, from: Date())
        return "exc2o-s\(section)-\(year)-\(surname)"
    }

    static func write(in fixtureURL: URL, contract: CredentialContract) throws -> StubDeploy {
        let pidFileURL: URL = fixtureURL.appendingPathComponent("stub-deploy.pid")
        let stateURL: URL = fixtureURL.appendingPathComponent("stub-state", isDirectory: true)
        try FileManager.default.createDirectory(at: stateURL, withIntermediateDirectories: true)
        // Where deploy.py saves the last name, and where the app looks for it.
        let profileURL: URL = fixtureURL.appendingPathComponent("courses/.internal/profile.json")
        try FileManager.default.createDirectory(
            at: profileURL.deletingLastPathComponent(), withIntermediateDirectories: true
        )

        // deploy.py's `prompt()` writes `text [default]: `; the contract
        // holds the text with its colon, as a teacher's terminal shows it
        // without a default.
        var siteQuestion: String = contract.siteNamePrompt.trimmingCharacters(in: .whitespaces)
        if siteQuestion.hasSuffix(":") {
            siteQuestion = String(siteQuestion.dropLast())
        }
        let surnameQuestion: String = contract.surnamePrompt.trimmingCharacters(in: .whitespaces)

        let script: String = """
        #!/bin/bash
        # Written by NewSiteDialogUITests. $1 is the course, $2 the section.
        # The app also asks which tokens are saved, as the folder opens and
        # around a deploy (#1129). The real launcher answers that before
        # anything of a deploy, and asks nobody a question.
        if [ "$1" = "--token" ]; then
            echo '{"saved":true,"answer":"notChecked","endsOn":null,"problem":null,"unreachable":[],"unchecked":[]}'
            exit 0
        fi
        echo $$ > \(shellQuoted(pidFileURL.path))
        state=\(shellQuoted(stateURL.path))
        section="$2"
        echo "Getting this folder's website builder ready…"
        if [ ! -f \(shellQuoted(profileURL.path)) ]; then
            echo 'PLANTOIR_QUESTION: teacherSurname {}'
            printf '%s ' \(shellQuoted(surnameQuestion))
            read -r surname
            echo "lastName=${surname}" >> "$state/answers"
            printf '{"teacher_last_name": "%s"}' "$(echo "$surname" | tr '[:upper:]' '[:lower:]')" > \(shellQuoted(profileURL.path))
        fi
        default="offered-by-the-launcher"
        echo 'PLANTOIR_QUESTION: siteName {"suggested": "offered-by-the-launcher"}'
        printf '%s [%s]: ' \(shellQuoted(siteQuestion)) "$default"
        read -r site
        echo "section${section}=${site}" >> "$state/answers"
        echo "Published (stub)"
        exit 0
        """
        let stubURL: URL = fixtureURL.appendingPathComponent("deploy.sh")
        try script.write(to: stubURL, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: stubURL.path)
        return StubDeploy(pidFileURL: pidFileURL, stateURL: stateURL)
    }

    func hasStarted() -> Bool {
        return FileManager.default.fileExists(atPath: pidFileURL.path)
    }

    func answers() -> String {
        return (try? String(contentsOf: stateURL.appendingPathComponent("answers"), encoding: .utf8)) ?? ""
    }

    func recordedProcessID() throws -> Int32 {
        let text: String = try String(contentsOf: pidFileURL, encoding: .utf8)
        return try XCTUnwrap(Int32(text.trimmingCharacters(in: .whitespacesAndNewlines)))
    }

    private static func shellQuoted(_ value: String) -> String {
        return "'" + value.replacingOccurrences(of: "'", with: "'\\''") + "'"
    }
}
