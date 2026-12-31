import XCTest
@testable import QuartzTeachers

/// #1001, same words, one entry: an answer line whose words
/// `contracts/assist-wording.json` holds is read from its member of
/// `AssistWording`, and is never typed where it is said. `AssistContractTests`
/// compares the members with the contract; this reads the source of the tools
/// and the planners, so a line typed again goes red even while its words are
/// still right. Windows' twin is `KeyedAnswerLinesTests.cs`.
@MainActor
final class KeyedAnswerLinesTests: XCTestCase {

    // MARK: - Stored properties

    /// The lines of the first slice: the plans, and what carrying one out
    /// says. Beside each, words of the contract's sentence that only the
    /// typed line would put in these files, or nil where they are too
    /// ordinary to look for (the line is then held by being read at all).
    private static let slice: [(key: String, words: String?)] = [
        ("planPagesWouldChange", " would change:"),
        ("andSoManyMore", "…and "),
        ("planPagesAlreadyPublished", " already published."),
        ("planPagesAlreadyHidden", " already hidden."),
        ("planLinkedPagesStayPublished", nil),
        ("staysAsAFoldersLandingPage",
         "it is a folder's landing page, which following links never takes down."),
        ("staysInKeyLinks", "it is in this section's Key Links."),
        ("staysAsACurriculumPage", "it is a curriculum page."),
        ("staysLinkedFrom", " still links to it."),
        ("planTakesTheSameDateAs", " will take the same date as "),
        ("noPageInThisSectionIsCalled", "No page in this section is called "),
        ("nothingNeededChanging", "Nothing needed changing."),
        ("aWholeUnitWasPublished", nil),
        ("aWholeUnitWasHidden", nil),
        ("backedUpBeforeThisConversation",
         "The course was backed up before this conversation changed anything, so this can also be undone from Plantoir's Backups list."),
        ("reDatePlanChangesNothing", "Every page is already on the day it should be."),
        ("reDatePagesWouldMove", " would move:"),
        ("movesToADay", "” moves to "),
        ("curriculumPagesAreLeftAlone",
         "Curriculum pages are left alone — Plantoir dates those itself every time it builds the site."),
        ("recordedDatesLeftOver", " left over at the end."),
        ("makeRoomWouldChangeNothing", "Nothing would change in "),
        ("makeRoomPlanRenamed", "Renamed — "),
        ("makeRoomPlanNoLinks", "No links point at any of those names, so nothing else needs changing."),
        ("makeRoomPlanLinks", " at those names and would be updated to match."),
        ("unitAndDayNumbersStartAtOne", "Unit and day numbers start at 1."),
        ("noPagesToMakeRoomIn", "so there is nothing to make room in."),
        ("nothingNeededMoving", "Nothing needed moving."),
        ("madeRoomByRenamingAndMoving", " onto later class days, and updated "),
        ("unitNumberStartsAtOne", "A unit number starts at 1."),
        ("dayNumberStartsAtOne", "A day number starts at 1."),
        ("pagesAlreadyThereLeftAlone", nil),
        ("nothingToAddToThePage", "Nothing to add to "),
        ("wouldAddExpectations", nil),
        ("expectationsJoinTheBlock", "They join the curriculum block already on the page."),
        ("expectationsGetABlock",
         "A curriculum block is added for them, before the list of things to do."),
        ("nothingElseOnThePageChanges", "Nothing else on the page changes, and no page's visibility changes."),
        ("notExpectationsInTheCourse", " left out."),
        ("expectationsAreWrappedInTheMarkers",
         "They are wrapped in the curriculum markers, so a course installed without curriculum still builds."),
        ("noExpectationMatches", "No curriculum expectation in "),
        ("courseHasNoExpectations",
         " has no curriculum expectations — this course was installed without them."),
        ("nothingWasCreatedThePageIsThere",
         "Nothing was created, because the page is already there. A page with that name is never written over: it may be a lesson written months ago."),
        ("addedThePageDated", nil),
        ("codeIsShownByOneKeptForReference", "No course you are teaching is called "),
        ("codeIsShownBySeveralKeptForReference", "These are kept for reference and show that code: "),
        ("pageUnreadableNothingChanged", " could not be read, so nothing was changed."),
        ("aDateWithNoPageYet", "(page not yet created)"),
        ("theOnesILeftAlone", "The ones I left alone:"),
        ("scheduledADeploy", " deploys to "),
        ("morePagesThanListed", " to narrow this down."),
        ("rollOverPlanStartsANewWebsite",
         "Start a new website for this section, so deploying it no longer replaces the old one. The old website's details are kept, and any deploy set to happen on its own is turned off."),
        ("rollOverPlanWouldAlsoStartANewWebsite",
         "It would also start a new website for this section, so deploying it no longer replaces the old one. The old website's details are kept, and any deploy set to happen on its own is turned off."),
        ("rollOverPlanKeepsTheOldWebsite", "Keep deploying this section to the old website."),
        ("reDatingPublishedNothing",
         "Nothing was published or hidden, so students see no change until you deploy."),
        ("askBeforeGoingAhead",
         "Nothing has been changed. Show this to the teacher and ask before going ahead."),
        // Rulings 304.9 and 304.11, and Restore Section.
        ("noSuchSection", " has no Section "),
        ("alreadyPointsAt", " already points at "),
        ("expectationsAlreadyThere", "Already there, left alone: "),
        ("addedExpectations", nil),
        ("createdClassPages", " class pages in "),
        ("noPageCalled", " is called “"),
        ("pagesArePublished", nil),
        ("publishedThePage", nil),
        ("thePageIsNowHidden", " is now hidden."),
        ("sectionRestoreNothingToPutBack",
         "This conversation hasn't changed anything yet, so there is nothing to put back."),
        ("sectionRestoreNoWorkingFolder", "Plantoir cannot find the working folder these courses live in."),
        ("sectionRestoreBannerTitle", "This conversation has changed Section "),
        ("sectionRestoreBannerDetail", "A copy from before it started is saved."),
        ("sectionRestoreDone", " back to how it was when this conversation started."),
        ("sectionRestoreEditUndoTakesItBack", "To take this back, choose Edit > Undo."),
    ]

    // MARK: - Functions

    /// MUST FAIL with any line of the slice typed where it is said.
    func testEveryLineOfTheSliceIsReadFromItsKey() throws {
        let wording: [String: String] = try KeyedAnswerLinesTests.wording()
        let sources: [String: String] = try KeyedAnswerLinesTests.sources()
        for line in KeyedAnswerLinesTests.slice {
            let sentence: String = try XCTUnwrap(wording[line.key], "the contract has no \(line.key)")
            var isRead: Bool = false
            for (file, source) in sources {
                if KeyedAnswerLinesTests.reads(line.key, in: source) {
                    isRead = true
                }
                guard let words = line.words else {
                    continue
                }
                XCTAssertTrue(sentence.contains(words), "\(line.key) no longer says “\(words)”")
                XCTAssertFalse(source.contains(words), "\(file) types “\(words)”: read it from AssistWording.\(line.key)")
            }
            XCTAssertTrue(isRead, "nothing reads AssistWording.\(line.key): the line is typed again, or it moved")
        }
    }

    /// A whole sentence of the contract with no value in it, of four words or
    /// more, is typed in none of these files.
    /// MUST FAIL with such a sentence typed where it is said.
    func testNoWholeSentenceOfTheContractIsTyped() throws {
        let sources: [String: String] = try KeyedAnswerLinesTests.sources()
        var looked: Int = 0
        for (key, sentence) in try KeyedAnswerLinesTests.wording() {
            let words: [String] = sentence.components(separatedBy: " ")
            let isASentence: Bool = sentence.hasSuffix(".") || sentence.hasSuffix("?") || sentence.hasSuffix(":")
            if sentence.contains("{") || words.count < 4 || !isASentence {
                continue
            }
            looked += 1
            for (file, source) in sources {
                XCTAssertFalse(source.contains(sentence), "\(file) types \(key): “\(sentence)”")
            }
        }
        XCTAssertGreaterThan(looked, 100, "this checked almost nothing")
        XCTAssertGreaterThan(sources.count, 10, "this read almost nothing")
    }

    // MARK: - Helpers

    private static var repository: URL {
        return URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
    }

    private static func wording() throws -> [String: String] {
        let file: URL = repository.appendingPathComponent("contracts/assist-wording.json")
        let contents: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: file)) as? [String: Any]
        )
        return try XCTUnwrap(contents["wording"] as? [String: String])
    }

    /// Whether the source has `AssistWording.<key>` as a whole name.
    private static func reads(_ key: String, in source: String) -> Bool {
        return source.range(of: "AssistWording\\.\(key)\\b", options: .regularExpression) != nil
    }

    /// The assistant's own files and the three planners it calls, by name.
    /// Left out: the files that ARE the wording, the contract's generator,
    /// and the tools' descriptions, which are written for a model.
    private static func sources() throws -> [String: String] {
        let models: URL = repository.appendingPathComponent("mac-app/QuartzTeachers/Models")
        let assist: URL = models.appendingPathComponent("Assist")
        var files: [URL] = [
            models.appendingPathComponent("SectionReDatePlanner.swift"),
            models.appendingPathComponent("ClassInsertionPlanner.swift"),
            models.appendingPathComponent("PlaceholderClassPlanner.swift"),
        ]
        for file in try FileManager.default.contentsOfDirectory(at: assist, includingPropertiesForKeys: nil) {
            let name: String = file.lastPathComponent
            let holdsTheWords: Bool = name.hasPrefix("AssistWording") || name.hasPrefix("AssistContract")
                || name.hasPrefix("AssistToolSurface")
            if name.hasSuffix(".swift") && !holdsTheWords {
                files.append(file)
            }
        }
        var sources: [String: String] = [:]
        for file in files {
            sources[file.lastPathComponent] = withoutCommentsOrJoins(try String(contentsOf: file, encoding: .utf8))
        }
        return sources
    }

    /// The code without its comment lines and without the part of a planner's
    /// file that is itself `AssistWording`, a string split over lines joined
    /// into one.
    private static func withoutCommentsOrJoins(_ text: String) -> String {
        var code: String = text
        if let wordingStarts = code.range(of: "\nnonisolated extension AssistWording {") {
            code = String(code[..<wordingStarts.lowerBound])
        }
        code = code.replacingOccurrences(of: "(?m)^\\s*//.*$", with: "", options: .regularExpression)
        return code.replacingOccurrences(of: "\"\\s*\\+\\s*\"", with: "", options: .regularExpression)
    }
}
