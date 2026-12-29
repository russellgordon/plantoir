import AppKit
import WebKit
import XCTest
@testable import QuartzTeachers

/// Section ▸ Draw a Circuit (#487, ruling 305.2): the words and the address
/// are the contract's, the drawing page is never remembered as a page of the
/// site, and a file the simulator saves lands where the teacher chose. The
/// saving runs in a real `WKWebView` with the simulator's own way of saving
/// (a link to a blob with a `download` name, clicked by its script); only
/// the panel is stood in for.
@MainActor
final class CircuitDrawingTests: XCTestCase {

    // MARK: - Stored properties

    private var folder: URL = URL(fileURLWithPath: "/")

    // MARK: - Functions

    override func setUp() async throws {
        folder = FileManager.default.temporaryDirectory
            .appendingPathComponent("plantoir-487-" + UUID().uuidString, isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    }

    override func tearDown() async throws {
        try FileManager.default.removeItem(at: folder)
    }

    private func address(_ text: String) throws -> URL {
        return try XCTUnwrap(URL(string: text))
    }

    /// A page that saves `first` as the simulator does, under the name
    /// `RC charging.txt`, and can be asked by a script to save another.
    private func pageSaving(_ first: String) -> String {
        return """
            <!DOCTYPE html><html><body><script>
            function save(text) {
                const a = document.createElement("a");
                a.href = URL.createObjectURL(new Blob([text], { type: "text/plain" }));
                a.setAttribute("download", "RC charging.txt");
                document.body.appendChild(a);
                a.click();
            }
            save("\(first)");
            </script></body></html>
            """
    }

    private func source(_ relativePath: String) throws -> String {
        return try SectionProblemsTests().readSource("QuartzTeachers/" + relativePath)
    }

    // MARK: - Tests: the contract

    func testTheWordsAndTheAddressAreTheContracts() throws {
        let circuits: [String: Any] = try SharedRulesContractTests.section("circuitFences")
        let page: [String: Any] = try XCTUnwrap(circuits["drawingPage"] as? [String: Any])
        XCTAssertEqual(CircuitDrawing.address, page["address"] as? String)
        let notSaved: [String: Any] = try XCTUnwrap(page["notSaved"] as? [String: Any])
        XCTAssertEqual(CircuitDrawing.notSavedTitle, notSaved["title"] as? String)
        XCTAssertEqual(CircuitDrawing.notSavedMessage, notSaved["message"] as? String)

        let menus: [String: Any] = try SharedRulesContractTests.section("subjectMenus")
        let layout: [String: Any] = try XCTUnwrap(menus["layout"] as? [String: Any])
        let item: [String: Any] = try XCTUnwrap(layout["drawACircuit"] as? [String: Any])
        XCTAssertEqual(CircuitDrawing.menuItem, item["title"] as? String)
        XCTAssertEqual(SectionMenu.title(for: .drawACircuit, noun: .class), item["title"] as? String)
    }

    func testThePageIsOnThePreviewsOwnServer() throws {
        let page: URL? = CircuitDrawing.page(previewRoot: try address("http://localhost:8083/"))
        XCTAssertEqual(page?.absoluteString, "http://localhost:8083/plantoir/draw-a-circuit/")
    }

    func testOnlyThePreviewsSimulatorIsTheSimulator() throws {
        XCTAssertTrue(CircuitDrawing.isTheSimulator(try address("http://localhost:8083/plantoir/draw-a-circuit/?startCircuit=blank.txt")))
        XCTAssertTrue(CircuitDrawing.isTheSimulator(try address("http://127.0.0.1:8083/static/circuitjs/index.html?running=true")))
        XCTAssertFalse(CircuitDrawing.isTheSimulator(try address("http://localhost:8083/Unit-1/Lamps")))
        XCTAssertFalse(CircuitDrawing.isTheSimulator(try address("https://example.com/plantoir/draw-a-circuit/")))
        XCTAssertFalse(CircuitDrawing.isTheSimulator(nil))
    }

    /// Preview at Last Viewed never opens the drawing page (#504), and an
    /// assistant is never told the teacher is reading it (#518).
    func testTheDrawingPageIsNeverAPageOfTheSite() throws {
        let root: URL = try address("http://localhost:8083/")
        XCTAssertNil(PreviewStartPage.rememberedPath(
            page: try address("http://localhost:8083/plantoir/draw-a-circuit/?startCircuit=blank.txt"), previewRoot: root
        ))
        XCTAssertEqual(PreviewStartPage.rememberedPath(
            page: try address("http://localhost:8083/plantoir/notes"), previewRoot: root
        ), "plantoir/notes")
    }

    // MARK: - Tests: the window

    /// The menu asks the section window, which runs it: a missing link in
    /// either place is an item that does nothing.
    func testTheItemReachesTheSectionWindow() throws {
        let menus: String = try source("App/SubjectMenus.swift")
        XCTAssertTrue(menus.contains(".stopShowingDeployedFolder, .drawACircuit,"), "the section window is asked")
        let view: String = try source("Views/Section/SectionDetailView.swift")
        XCTAssertTrue(view.contains("case .drawACircuit:\n            drawACircuit()"), "and it draws")
        XCTAssertTrue(view.contains("watchingTheCircuitFiles("), "and says when a circuit is not saved")
        let site: String = try source("Views/Section/SectionDetailCoverage.swift")
        XCTAssertTrue(site.contains("readyTheCircuitFiles()"), "and names the course's Media")
        let circuit: String = try source("Views/Section/SectionDetailCircuit.swift")
        XCTAssertTrue(circuit.contains("selectedTabBinding.wrappedValue = .website"), "in the Website tab")
    }

    /// Chosen again, the circuit being drawn is left alone.
    func testTheDrawingPageIsNotLoadedOverItself() async throws {
        let controller: WebPreviewController = WebPreviewController()
        let root: URL = try address("http://127.0.0.1:1/")
        let loaded: XCTestExpectation = expectation(description: "the page loaded")
        loaded.assertForOverFulfill = false
        controller.navigationWatcher.whenEnded = { _ in
            loaded.fulfill()
        }
        controller.webView.loadHTMLString("<p>A circuit</p>", baseURL: CircuitDrawing.page(previewRoot: root))
        await fulfillment(of: [loaded], timeout: 30)
        XCTAssertFalse(controller.showTheDrawingPage(previewRoot: root))
    }

    /// Deciding about downloads stops WebKit handing an email address, or
    /// another app's link, to the Mac, so the watcher must do it.
    func testAnAddressTheWebViewCannotLoadGoesToTheMac() async throws {
        for link in ["mailto:teacher@example.com", "obsidian://open?vault=Notes"] {
            let controller: WebPreviewController = WebPreviewController()
            var handed: [String] = []
            let opened: XCTestExpectation = expectation(description: link)
            controller.navigationWatcher.openOutside = { url in
                handed.append(url.absoluteString)
                opened.fulfill()
            }
            let page: String = """
                <!DOCTYPE html><html><body><a id="link" href="\(link)">Write to me</a>
                <script>document.getElementById("link").click();</script></body></html>
                """
            controller.webView.loadHTMLString(page, baseURL: try address("http://127.0.0.1:1/"))
            await fulfillment(of: [opened], timeout: 30)
            XCTAssertEqual(handed, [link])
        }
    }

    // MARK: - Tests: saving

    func testThePanelsStartInMediaAndElseInTheCourse() throws {
        let files: CircuitFilePanels = CircuitFilePanels()
        XCTAssertNil(files.startingFolder)
        files.courseFolder = folder
        XCTAssertEqual(files.startingFolder?.path, folder.path)
        let media: URL = folder.appendingPathComponent("Media", isDirectory: true)
        try FileManager.default.createDirectory(at: media, withIntermediateDirectories: true)
        XCTAssertEqual(files.startingFolder?.path, media.path)
    }

    func testTheSavePanelOffersTheSimulatorsNameWithItsEnding() {
        let panel: NSSavePanel = CircuitFilePanels.savePanel(suggestedName: "RC charging.txt", startingIn: folder)
        XCTAssertEqual(panel.nameFieldStringValue, "RC charging.txt")
        XCTAssertEqual(panel.directoryURL?.standardizedFileURL.path, folder.standardizedFileURL.path)
        XCTAssertFalse(panel.isExtensionHidden, "a circuit block names the whole of it")
    }

    /// Cancel for the first, a place for the second: the second is written,
    /// over the file already there, and the first is not, and not complained of.
    func testASavedCircuitLandsWhereTheTeacherChose() async throws {
        let destination: URL = folder.appendingPathComponent("RC charging.txt")
        try Data("an older circuit".utf8).write(to: destination)
        let controller: WebPreviewController = WebPreviewController()
        controller.circuitFiles.courseFolder = folder
        var asked: [String] = []
        var places: [URL?] = []
        var complaints: Int = 0
        let cancelled: XCTestExpectation = expectation(description: "the first was asked about")
        controller.circuitFiles.askWhereToSave = { name, place, _ in
            asked.append(name)
            places.append(place)
            if asked.count == 1 {
                cancelled.fulfill()
                return nil
            }
            return destination
        }
        controller.circuitFiles.whenNotSaved = {
            complaints += 1
        }
        let saved: XCTestExpectation = expectation(description: "the circuit was saved")
        controller.circuitFiles.whenSaved = { _ in
            saved.fulfill()
        }
        let base: URL? = CircuitDrawing.page(previewRoot: try address("http://127.0.0.1:1/"))
        controller.webView.loadHTMLString(pageSaving("first"), baseURL: base)
        await fulfillment(of: [cancelled], timeout: 30)
        _ = try await controller.webView.evaluateJavaScript("save('second'); true")
        await fulfillment(of: [saved], timeout: 30)
        XCTAssertEqual(asked, ["RC charging.txt", "RC charging.txt"])
        XCTAssertEqual(places, [folder, folder])
        XCTAssertEqual(complaints, 0, "Cancel is not a failure")
        XCTAssertEqual(try String(contentsOf: destination, encoding: .utf8), "second")
    }

    func testACircuitThatCannotBeWrittenIsSaid() async throws {
        let controller: WebPreviewController = WebPreviewController()
        let nowhere: URL = folder.appendingPathComponent("gone/RC charging.txt")
        controller.circuitFiles.askWhereToSave = { _, _, _ in
            return nowhere
        }
        let said: XCTestExpectation = expectation(description: "the teacher is told")
        controller.circuitFiles.whenNotSaved = {
            said.fulfill()
        }
        let base: URL? = CircuitDrawing.page(previewRoot: try address("http://127.0.0.1:1/"))
        controller.webView.loadHTMLString(pageSaving("a circuit"), baseURL: base)
        await fulfillment(of: [said], timeout: 30)
    }
}
