import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one mark a box wears when it refuses what was typed (#1154;
/// `contracts/shared-rules.json` → `savingSettings.refusedEntry`).
@MainActor
final class RefusedEntryTests: XCTestCase {

    // MARK: - Types

    /// Where one box is, and how many boxes there wear the mark.
    struct Place {

        // MARK: - Stored properties

        let file: String

        let boxes: Int

        let sentences: Int
    }

    /// One box the contract names, and the line that gives it the mark.
    struct NamedBox {

        // MARK: - Stored properties

        let name: String

        let file: String

        let mark: String

        /// How often the line is in the file: a box drawn in two forms has it twice.
        let times: Int
    }

    // MARK: - Functions

    /// The boxes the contract names are the ones that wear the mark, both
    /// ways: one it names and none here has, or a mark on a box it does not
    /// name, fails.
    func testTheBoxesTheContractNamesAreTheOnesMarked() throws {
        let boxes: [NamedBox] = [
            NamedBox(name: "Course Settings: Success criteria headings", file: "CourseSettings/MyProgressSettingsView.swift", mark: ".refusedEntry(whatIsWrong)", times: 1),
            NamedBox(name: "Course Settings: a section's custom domain", file: "CourseSettings/CustomDomainField.swift", mark: ".refusedEntry(problem)", times: 1),
            NamedBox(name: "Course Settings: a folder's new name", file: "CourseSettings/StringListEditorView.swift", mark: ".refusedEntry(nameProblem)", times: 1),
            NamedBox(name: "Course Settings: the new word for a unit", file: "CourseSettings/UnitWordRenameSheet.swift", mark: ".refusedEntry(failure == nil && !isRenaming ? problem : nil)", times: 1),
            NamedBox(name: "Roll Over: the short word for a new address", file: "Section/RollOverAddressWordField.swift", mark: ".refusedEntry(problem)", times: 1),
            NamedBox(name: "Roll Over: the changed custom domain", file: "Section/RollOverDomainStep.swift", mark: ".refusedEntry(problem)", times: 1),
            NamedBox(name: "New Course: course code", file: "Wizard/CourseCodePickerView.swift", mark: ".refusedEntry(problem, trailingSpace: 24)", times: 1),
            NamedBox(name: "New Course: timetable section numbers", file: "Wizard/NewCourseWizardView.swift", mark: ".refusedEntry(sectionNumbersProblem)", times: 1),
            NamedBox(name: "New Course: the word for a unit, or a club's page word", file: "Wizard/NewCourseWizardView.swift", mark: ".refusedEntry(ClassPageTerm.problem(with: unitWord))", times: 2),
            NamedBox(name: "New Course: a club's folder for its pages", file: "Wizard/NewCourseWizardView.swift", mark: ".refusedEntry(NewCourseWizardView.clubClassFolderProblem(", times: 1),
            NamedBox(name: "Sidebar: renaming a course", file: "SidebarView.swift", mark: ".refusedEntry(problem)", times: 1),
            NamedBox(name: "Add Section: section number", file: "Wizard/AddSectionSheet.swift", mark: ".refusedEntry(refusedNumber)", times: 1),
            NamedBox(name: "Keep a Copy for Reference: folder name", file: "Wizard/KeepACopyForReferenceSheet.swift", mark: ".refusedEntry(refusedName)", times: 1),
            NamedBox(name: "A group of reference courses: its name", file: "Wizard/ReferenceGroupNameSheet.swift", mark: ".refusedEntry(refusedName)", times: 1),
            NamedBox(name: "Pasting a token, and the other answers that sheet asks for", file: "Console/CredentialRequestSheet.swift", mark: ".refusedEntry(refusedAnswer)", times: 2),
            NamedBox(name: "Deploying: a section's website address", file: "Helpers/WebsiteAddressField.swift", mark: ".refusedEntry(refusal)", times: 1),
            NamedBox(name: "Sharing unit plans: the password for them", file: "Planning/PlanShareAnswerSteps.swift", mark: ".refusedEntry(refusedPassword)", times: 1),
            NamedBox(name: "Settings, Deploying: Cloudflare Account ID", file: "Settings/DeployingSettingsView.swift", mark: ".refusedEntry(accountIDProblem)", times: 1),
        ]
        var namesHere: [String] = []
        var marksHere: Int = 0
        for box in boxes {
            let source: String = try AccessibilityNamesTests.source("Views/" + box.file)
            XCTAssertEqual(source.components(separatedBy: box.mark).count - 1, box.times, box.name)
            namesHere.append(box.name)
            marksHere += box.times
        }
        XCTAssertEqual(namesHere.sorted(), try boxesTheContractNames().sorted())
        XCTAssertEqual(try marksInEveryView(), marksHere, "a box the contract does not name wears the mark")
    }

    /// `savingSettings.refusedEntry.boxes`.
    func boxesTheContractNames() throws -> [String] {
        let url: URL = repositoryURL().appendingPathComponent("contracts/shared-rules.json")
        let rules: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let savingSettings: [String: Any] = try XCTUnwrap(rules["savingSettings"] as? [String: Any])
        let refusedEntry: [String: Any] = try XCTUnwrap(savingSettings["refusedEntry"] as? [String: Any])
        return try XCTUnwrap(refusedEntry["boxes"] as? [String])
    }

    /// How many times any view of the app gives a box the mark, comments aside.
    func marksInEveryView() throws -> Int {
        let views: URL = repositoryURL().appendingPathComponent("mac-app/QuartzTeachers/Views")
        let files: FileManager.DirectoryEnumerator = try XCTUnwrap(
            FileManager.default.enumerator(at: views, includingPropertiesForKeys: nil)
        )
        var count: Int = 0
        while let file = files.nextObject() as? URL {
            if file.pathExtension != "swift" {
                continue
            }
            let source: String = try String(contentsOf: file, encoding: .utf8)
            for line in source.components(separatedBy: "\n") {
                if line.trimmingCharacters(in: .whitespaces).hasPrefix("//") {
                    continue
                }
                count += line.components(separatedBy: ".refusedEntry(").count - 1
            }
        }
        return count
    }

    func repositoryURL() -> URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    /// Each place of the contract's list.
    func testEveryBoxThatRefusesWearsTheMark() throws {
        let places: [Place] = [
            Place(file: "Views/CourseSettings/MyProgressSettingsView.swift", boxes: 1, sentences: 1),
            Place(file: "Views/CourseSettings/CustomDomainField.swift", boxes: 1, sentences: 1),
            Place(file: "Views/CourseSettings/StringListEditorView.swift", boxes: 1, sentences: 1),
            Place(file: "Views/CourseSettings/UnitWordRenameSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Section/RollOverDomainStep.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/CourseCodePickerView.swift", boxes: 1, sentences: 0),
            Place(file: "Views/Wizard/NewCourseWizardView.swift", boxes: 4, sentences: 6),
            Place(file: "Views/SidebarView.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/AddSectionSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/KeepACopyForReferenceSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/ReferenceGroupNameSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Console/CredentialRequestSheet.swift", boxes: 2, sentences: 1),
            Place(file: "Views/Helpers/WebsiteAddressField.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Planning/PlanShareAnswerSteps.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Settings/DeployingSettingsView.swift", boxes: 1, sentences: 1),
        ]
        for place in places {
            let source: String = try AccessibilityNamesTests.source(place.file)
            XCTAssertEqual(source.components(separatedBy: ".refusedEntry(").count - 1, place.boxes, place.file)
            XCTAssertEqual(source.components(separatedBy: "RefusedEntry.sentence(").count - 1, place.sentences, place.file)
        }
    }

    /// Roll Over's box in a real window, as Course Settings' box is: marked
    /// when it is left, still marked at the next letter, with what was typed
    /// in it throughout and when its step comes back; unmarked at the
    /// keystroke that makes it a domain.
    func testRollOversBoxKeepsWhatWasTypedMarked() async throws {
        let step: DomainStepUnderTest = DomainStepUnderTest()
        let window: NSWindow = shown(DomainStepPage(step: step))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let field: NSTextField = try await box(in: window)
        XCTAssertTrue(window.makeFirstResponder(field))
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.insertText("ics3u", replacementRange: editor.selectedRange())
        try await wait("the step has it", until: { return step.question.typed == "ics3u" })
        XCTAssertFalse(isMarked(in: window), "marked while typing")

        window.makeFirstResponder(nil)
        try await wait("the box is marked", until: { return isMarked(in: window) })
        XCTAssertEqual(field.stringValue, "ics3u", "what was typed is gone")

        XCTAssertTrue(window.makeFirstResponder(field))
        let again: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        again.selectAll(nil)
        again.insertText("ics3u2", replacementRange: again.selectedRange())
        try await wait("the step has the next letter", until: { return step.question.typed == "ics3u2" })
        try await redrawn(window)
        XCTAssertTrue(isMarked(in: window), "the mark went before it was a domain")

        step.question.choice = .keep
        try await wait("the box is put away", until: { return textFields(in: window.contentView).isEmpty })
        step.question.choice = .change
        let back: NSTextField = try await box(in: window)
        try await wait("it comes back marked", until: { return isMarked(in: window) })
        XCTAssertEqual(back.stringValue, "ics3u2")

        XCTAssertTrue(window.makeFirstResponder(back))
        let last: NSTextView = try XCTUnwrap(back.currentEditor() as? NSTextView)
        last.selectAll(nil)
        last.insertText("ics3u.school.ca", replacementRange: last.selectedRange())
        try await wait("the mark goes", until: { return !isMarked(in: window) })
        XCTAssertTrue(step.question.goesOn)
    }

    /// The sentence carries no sign of its own.
    func testTheSentenceHasNoSign() {
        let words: String = "There is already a group called Robotics."
        let sentence: CGFloat = NSHostingView(rootView: RefusedEntry.sentence(words).fixedSize()).fittingSize.width
        let plain: CGFloat = NSHostingView(rootView: Text(words).fixedSize()).fittingSize.width
        XCTAssertEqual(sentence, plain, accuracy: 0.5)
    }

    /// Red is drawn at the trailing end and round the edge of a marked box
    /// only, and the box is no bigger for it.
    func testTheMarkIsDrawnInTheBox() throws {
        XCTAssertNotNil(NSImage(systemSymbolName: RefusedEntry.symbolName, accessibilityDescription: nil))
        let plain: NSBitmapImageRep = try drawn(problem: nil)
        let marked: NSBitmapImageRep = try drawn(problem: "Refused.")
        XCTAssertEqual(plain.size, marked.size)
        let width: Int = marked.pixelsWide
        XCTAssertEqual(redPixels(in: plain, from: 0, to: width), 0)
        XCTAssertGreaterThan(redPixels(in: marked, from: width * 3 / 4, to: width), redPixels(in: marked, from: 0, to: width / 4) + 40)
        XCTAssertGreaterThan(redPixels(in: marked, from: width / 4, to: width / 2), 20, "no outline")
    }

    /// A token turned away marks its box; a service that did not answer, or
    /// a token that could not be saved, does not.
    func testOnlyATokenTurnedAwayMarksItsBox() {
        for problem in ["tokenRefused", "tokenExpired", "tokenHasSpaces"] {
            XCTAssertTrue(DeployTokenWording.refusesTheToken(answer(problem)), problem)
        }
        for problem in ["couldNotSave", "sitesNotChecked", "accountNotValid"] {
            XCTAssertFalse(DeployTokenWording.refusesTheToken(answer(problem)), problem)
        }
    }

    func shown(_ page: DomainStepPage) -> NSWindow {
        let size: NSSize = NSSize(width: 520, height: 500)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled], backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        window.contentView = NSHostingView(rootView: page)
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        return window
    }

    /// Whether red is drawn in the window: only the mark and its sentence
    /// are red in this step.
    func isMarked(in window: NSWindow) -> Bool {
        guard let view = window.contentView, let picture = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
            return false
        }
        view.cacheDisplay(in: view.bounds, to: picture)
        return redPixels(in: picture, from: 0, to: picture.pixelsWide) > 0
    }

    /// The window drawn with what has changed.
    func redrawn(_ window: NSWindow) async throws {
        await Task.yield()
        window.contentView?.layoutSubtreeIfNeeded()
        window.displayIfNeeded()
    }

    func box(in window: NSWindow) async throws -> NSTextField {
        try await wait("the box is drawn", until: { return !textFields(in: window.contentView).isEmpty })
        return try XCTUnwrap(textFields(in: window.contentView).first)
    }

    func textFields(in view: NSView?) -> [NSTextField] {
        var found: [NSTextField] = []
        for child in view?.subviews ?? [] {
            if let field = child as? NSTextField, field.isEditable {
                found.append(field)
            }
            found += textFields(in: child)
        }
        return found
    }

    func wait(_ what: String, until isTrue: () throws -> Bool) async throws {
        let end: Date = Date().addingTimeInterval(10)
        while Date() < end {
            if try isTrue() {
                return
            }
            try await Task.sleep(for: .milliseconds(20))
        }
        XCTFail("never happened: " + what)
    }

    func answer(_ problem: String) -> DeployTokenAnswer {
        return DeployTokenAnswer(saved: false, answer: "no", endsOn: nil, problem: problem, unreachable: [])
    }

    func drawn(problem: String?) throws -> NSBitmapImageRep {
        let view: NSHostingView = NSHostingView(
            rootView: TextField("", text: .constant("")).borderedTextField().refusedEntry(problem).frame(width: 200)
        )
        view.appearance = NSAppearance(named: .aqua)
        view.frame = NSRect(origin: .zero, size: view.fittingSize)
        view.layoutSubtreeIfNeeded()
        let picture: NSBitmapImageRep = try XCTUnwrap(view.bitmapImageRepForCachingDisplay(in: view.bounds))
        view.cacheDisplay(in: view.bounds, to: picture)
        return picture
    }

    func redPixels(in picture: NSBitmapImageRep, from first: Int, to end: Int) -> Int {
        var count: Int = 0
        for x in first..<end {
            for y in 0..<picture.pixelsHigh {
                guard let colour = picture.colorAt(x: x, y: y)?.usingColorSpace(.sRGB) else {
                    continue
                }
                if colour.alphaComponent > 0.5 && colour.redComponent > colour.greenComponent + 0.3 {
                    count += 1
                }
            }
        }
        return count
    }
}

/// What the sheet's model keeps for the step.
@Observable
@MainActor
final class DomainStepUnderTest {

    // MARK: - Stored properties

    var question: RollOverCustomDomain.Question = RollOverCustomDomain.Question(
        destination: "netlify", domain: "old.school.ca", choice: .change
    )
}

struct DomainStepPage: View {

    // MARK: - Stored properties

    @Bindable var step: DomainStepUnderTest

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            RollOverDomainStep(question: $step.question)
        }
        .padding()
        .environment(\.colorScheme, .light)
    }
}
