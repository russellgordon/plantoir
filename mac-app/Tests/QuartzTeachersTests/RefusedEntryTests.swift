import SwiftUI
import XCTest
@testable import QuartzTeachers

/// The one mark a box wears when it refuses what was typed (#1154;
/// `contracts/shared-rules.json` → `refusedEntry`).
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

    // MARK: - Functions

    /// Each place of the contract's list the Mac has. Roll Over's box comes
    /// with #957.
    func testEveryBoxThatRefusesWearsTheMark() throws {
        let places: [Place] = [
            Place(file: "Views/CourseSettings/MyProgressSettingsView.swift", boxes: 1, sentences: 1),
            Place(file: "Views/CourseSettings/CustomDomainField.swift", boxes: 1, sentences: 1),
            Place(file: "Views/CourseSettings/StringListEditorView.swift", boxes: 1, sentences: 1),
            Place(file: "Views/CourseSettings/UnitWordRenameSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/CourseCodePickerView.swift", boxes: 1, sentences: 0),
            Place(file: "Views/Wizard/NewCourseWizardView.swift", boxes: 4, sentences: 5),
            Place(file: "Views/SidebarView.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/AddSectionSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/KeepACopyForReferenceSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Wizard/ReferenceGroupNameSheet.swift", boxes: 1, sentences: 1),
            Place(file: "Views/Console/CredentialRequestSheet.swift", boxes: 2, sentences: 1),
            Place(file: "Views/Settings/DeployingSettingsView.swift", boxes: 1, sentences: 1),
        ]
        for place in places {
            let source: String = try AccessibilityNamesTests.source(place.file)
            XCTAssertEqual(source.components(separatedBy: ".refusedEntry(").count - 1, place.boxes, place.file)
            XCTAssertEqual(source.components(separatedBy: "RefusedEntry.sentence(").count - 1, place.sentences, place.file)
        }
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
