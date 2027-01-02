import XCTest
@testable import QuartzTeachers

/// Obsidian's add-ons for diagrams and graphs (#495): the pins, the scan, the
/// install table, the list, the asking, the words and the trail — each run
/// against `contracts/shared-rules.json` → `obsidianAddOnsForFigures`, so the
/// Windows side runs the identical cases.
///
/// No test here reaches the teacher's Obsidian: the route is driven through
/// `WorkspaceModel.obsidianOpening`, whose every door to Obsidian, its
/// registry and the disk outside a temporary folder is replaced.
@MainActor
final class ObsidianFigureAddOnsTests: XCTestCase {

    // MARK: - Stored properties

    var rootURL: URL = URL(fileURLWithPath: "/")

    /// How many times the cost of reading every page the scan of 4,000
    /// pages may take (#905): a bound relative to the Mac running it, set
    /// at about four times the worst ratio measured under load.
    static let scanCostsAtMostThisManyReads: Double = 10

    /// How many times its cost per read on 500 pages the scan of 4,000
    /// pages may cost per read (#905). A scan whose work grows with the
    /// pages measured 2.71 to 6.45; today's measured 0.58 to 1.98 under
    /// load (with `smallCourseTimingsPerRound` timings of 500 pages).
    static let perPageCostGrowsAtMost: Double = 2.5

    /// How many times the 500-page pair is timed in each of the five
    /// rounds (#905). Reading 500 pages takes about 10 ms, so one timing
    /// per round let a burst of load catch all five and shrink the
    /// denominator of the growth figure: 5 of 75 loaded runs failed that
    /// way. Four timings per round add about 0.2 s.
    static let smallCourseTimingsPerRound: Int = 4

    // MARK: - Setting up

    override func setUp() async throws {
        rootURL = URL(fileURLWithPath: NSTemporaryDirectory())
            .appendingPathComponent("obsidian-figure-add-ons-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: rootURL, withIntermediateDirectories: true)
        ObsidianFigureAddOnsThisRun.forget()
    }

    override func tearDown() async throws {
        ObsidianFigureAddOnsThisRun.forget()
        try? FileManager.default.removeItem(at: rootURL)
    }

    // MARK: - The pins and the carried copy

    func testThePinsAreTheContracts() throws {
        let addOns: [[String: Any]] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["addOns"] as? [[String: Any]])
        XCTAssertEqual(addOns.count, ObsidianFigureAddOns.pinned.count)
        for (index, contractAddOn) in addOns.enumerated() {
            let pinned: ObsidianFigureAddOn = ObsidianFigureAddOns.pinned[index]
            XCTAssertEqual(contractAddOn["kind"] as? String, pinned.kind)
            XCTAssertEqual(contractAddOn["id"] as? String, pinned.id)
            XCTAssertEqual(contractAddOn["name"] as? String, pinned.name)
            XCTAssertEqual(contractAddOn["version"] as? String, pinned.version)
            let files: [[String: Any]] = try XCTUnwrap(contractAddOn["files"] as? [[String: Any]])
            XCTAssertEqual(files.count, pinned.files.count, pinned.id)
            for (fileIndex, file) in files.enumerated() {
                let pinnedFile: ObsidianFigureAddOn.CarriedFile = pinned.files[fileIndex]
                XCTAssertEqual(file["name"] as? String, pinnedFile.name, pinned.id)
                XCTAssertEqual(file["bytes"] as? Int, pinnedFile.bytes, "\(pinned.id)/\(pinnedFile.name)")
                XCTAssertEqual(file["sha256"] as? String, pinnedFile.sha256, "\(pinned.id)/\(pinnedFile.name)")
            }
        }
    }

    /// The bundle carries every pinned file, exactly — and a copy with one
    /// byte changed is refused before anything is written.
    func testTheCarriedFilesMatchThePins() throws {
        let carriedURL: URL = try XCTUnwrap(Bundle.main.resourceURL).appendingPathComponent(ObsidianFigureAddOns.carriedFolderName)
        XCTAssertTrue(
            ObsidianFigureAddOns.carriedCopyMatches(ObsidianFigureAddOns.pinned, in: carriedURL),
            "Contents/Resources/obsidian-addons does not match the pins — run mac-app/Vendor/fetch-obsidian-addons.sh, then xcodegen generate"
        )
        var expected: Set<String> = []
        for addOn in ObsidianFigureAddOns.pinned {
            for file in addOn.files {
                expected.insert(addOn.id + "/" + file.name)
            }
        }
        var carried: Set<String> = []
        let walker: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(at: carriedURL, includingPropertiesForKeys: [.isRegularFileKey])
        while let fileURL = walker?.nextObject() as? URL {
            if (try? fileURL.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) == true {
                carried.insert(fileURL.deletingLastPathComponent().lastPathComponent + "/" + fileURL.lastPathComponent)
            }
        }
        XCTAssertEqual(carried, expected, "the bundle carries exactly the pinned files")

        let flippedURL: URL = rootURL.appendingPathComponent("flipped")
        try FileManager.default.copyItem(at: carriedURL, to: flippedURL)
        let licenceURL: URL = flippedURL.appendingPathComponent("obsidian-functionplot/LICENSE")
        var bytes: Data = try Data(contentsOf: licenceURL)
        bytes[0] = bytes[0] ^ 0x01
        try bytes.write(to: licenceURL)
        XCTAssertFalse(ObsidianFigureAddOns.carriedCopyMatches(ObsidianFigureAddOns.pinned, in: flippedURL))
        let courseURL: URL = try makeCourse(named: "MPM2D")
        let results: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
            ObsidianFigureAddOns.pinned, inCourseAt: courseURL, carriedFrom: flippedURL, defaultsFrom: defaultsURL()
        )
        for result in results {
            XCTAssertEqual(result.outcome, .refusedCarriedCopy)
        }
        XCTAssertNil(try? FileManager.default.contentsOfDirectory(atPath: courseURL.appendingPathComponent(".obsidian/plugins").path))
    }

    func testTheFetchScriptCarriesNoPinOfItsOwn() throws {
        let script: String = try String(
            contentsOf: UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("Vendor/fetch-obsidian-addons.sh"), encoding: .utf8
        )
        let hexRun: NSRegularExpression = try NSRegularExpression(pattern: "[0-9a-fA-F]{64}")
        XCTAssertEqual(hexRun.numberOfMatches(in: script, range: NSRange(script.startIndex..., in: script)), 0,
                       "the pins are the contract's; the script reads them")
        XCTAssertTrue(script.contains("obsidianAddOnsForFigures.addOns"))
        XCTAssertFalse(script.contains("0.5.2") || script.contains("1.2.1"), "no version of its own either")
    }

    func testPublishAndTheProjectRunTheFetch() throws {
        let root: URL = UserFacingLabelWordsTests.macAppRoot()
        let publish: String = try String(contentsOf: root.appendingPathComponent("publish.sh"), encoding: .utf8)
        XCTAssertTrue(publish.contains("./Vendor/fetch-obsidian-addons.sh"))
        let project: String = try String(contentsOf: root.appendingPathComponent("project.yml"), encoding: .utf8)
        XCTAssertTrue(project.contains("- path: Vendor/obsidian-addons"))
    }

    // MARK: - Which add-ons a course needs

    /// The Swift walker finds exactly the figures the build finds, on every
    /// `figureFences.fences` case — the three readers agree on one set of data
    /// (plan review S1).
    func testFenceKindsFollowEveryFigureFencesCase() throws {
        let figureFences: [String: Any] = try SharedRulesContractTests.section("figureFences")
        let fences: [String: Any] = try XCTUnwrap(figureFences["fences"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(fences["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 13)
        let kinds: Set<String> = ["tikz", "functionplot"]
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            var expected: [String] = []
            var expectedKinds: Set<String> = []
            for found in try XCTUnwrap(testCase["found"] as? [[String: Any]]) {
                let engine: String = try XCTUnwrap(found["engine"] as? String)
                expected.append(engine + "@" + String(try XCTUnwrap(found["line"] as? Int)))
                expectedKinds.insert(engine)
            }
            var got: [String] = []
            for block in FigureFenceScan.blocks(in: page) where !block.nested && kinds.contains(block.lang) {
                got.append(block.lang + "@" + String(block.line))
            }
            XCTAssertEqual(got, expected, name)
            XCTAssertEqual(FigureFenceScan.kinds(in: page, among: kinds), expectedKinds, name)
        }
    }

    /// A `plot` block is read where the build reads it
    /// (`plotFences.fences.cases`), and no add-on is offered for it: the
    /// website draws it, and no Obsidian add-on does (#1093).
    func testAPlotNeedsNoAddOn() throws {
        let plotFences: [String: Any] = try SharedRulesContractTests.section("plotFences")
        let fences: [String: Any] = try XCTUnwrap(plotFences["fences"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(fences["cases"] as? [[String: Any]])
        var pagesWithAPlot: Int = 0
        for (index, testCase) in cases.enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let page: String = try XCTUnwrap(testCase["page"] as? String)
            var expected: [Int] = []
            for found in try XCTUnwrap(testCase["found"] as? [[String: Any]]) {
                expected.append(try XCTUnwrap(found["line"] as? Int))
            }
            var got: [Int] = []
            for block in FigureFenceScan.blocks(in: page) where !block.nested && block.lang == "plot" {
                got.append(block.line)
            }
            XCTAssertEqual(got, expected, name)
            if expected.isEmpty {
                continue
            }
            pagesWithAPlot += 1
            let courseURL: URL = rootURL.appendingPathComponent("plots-\(index)/MDM4U")
            try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
            try Data(page.utf8).write(to: courseURL.appendingPathComponent("Survey.md"))
            XCTAssertEqual(neededIDs(inCourseAt: courseURL), [], name)
        }
        XCTAssertGreaterThanOrEqual(pagesWithAPlot, 4)
    }

    func testWhichPagesCases() throws {
        let whichPages: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["whichPages"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(whichPages["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 12)
        for (index, testCase) in cases.enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let courseURL: URL = rootURL.appendingPathComponent("pages-\(index)/MPM2D")
            try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
            for (path, text) in try XCTUnwrap(testCase["files"] as? [String: String]) {
                let fileURL: URL = courseURL.appendingPathComponent(path)
                try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
                try Data(text.utf8).write(to: fileURL)
            }
            XCTAssertEqual(neededIDs(inCourseAt: courseURL), try XCTUnwrap(testCase["needs"] as? [String]), name)
        }
    }

    /// A page that begins with a byte-order mark and then a figure uses that
    /// figure (#1247, `file-formats.json` → `pageText`).
    func testAFigureAfterAByteOrderMarkIsFound() throws {
        let courseURL: URL = try makeCourse(named: "MPM2D")
        let page: Data = Data([0xEF, 0xBB, 0xBF]) + Data("```tikz\n\\begin{document}\n\\end{document}\n```\n".utf8)
        try page.write(to: courseURL.appendingPathComponent("Figures.md"))
        XCTAssertEqual(ObsidianFigureAddOns.kindsUsed(inCourseAt: courseURL, among: ["tikz", "functionplot"]), ["tikz"])
    }

    /// A page the cloud has not downloaded is never read — the predicate is
    /// injected, because the dataless flag cannot be set by a test (it is the
    /// file provider's; `chflags` refuses it). The real predicate reads
    /// `SF_DATALESS` from `lstat`, unmeasured on an evicted file here.
    func testAnEvictedPageIsNotRead() throws {
        let courseURL: URL = try makeCourse(named: "MPM2D")
        try Data("```tikz\n\\begin{document}\n\\end{document}\n```\n".utf8).write(to: courseURL.appendingPathComponent("Figures.md"))
        let kinds: Set<String> = ["tikz", "functionplot"]
        XCTAssertEqual(ObsidianFigureAddOns.kindsUsed(inCourseAt: courseURL, among: kinds), ["tikz"])
        XCTAssertEqual(ObsidianFigureAddOns.kindsUsed(inCourseAt: courseURL, among: kinds, isEvicted: { _ in true }), [])
        XCTAssertFalse(ObsidianFigureAddOns.pageIsEvicted(courseURL.appendingPathComponent("Figures.md")))
    }

    /// What the scan must not do, on any Mac (#905), pinned with no clock:
    /// read a page twice, read a file that is not a page, or reach into a
    /// folder whose name starts with a dot. Both doors the scan has to a
    /// page are injected and counted: `isEvicted` is asked of every page
    /// once, and `readPage` reads every page once. A read that went around
    /// `readPage` would not be counted here; the next test pins that the
    /// scan has no other way to read.
    func testTheScanOfTwoThousandPagesReadsEachPageOnce() throws {
        let courseURL: URL = try makePages(count: 2000, named: "BIG")
        let trashURL: URL = courseURL.appendingPathComponent(".trash")
        try FileManager.default.createDirectory(at: trashURL, withIntermediateDirectories: true)
        try Data("```tikz\n\\begin{document}\n\\end{document}\n```\n".utf8).write(to: trashURL.appendingPathComponent("Old.md"))
        try Data("```tikz\n\\begin{document}\n\\end{document}\n```\n".utf8)
            .write(to: courseURL.appendingPathComponent("Unit 0/Not a page.txt"))
        var askedOf: [String] = []
        var readsOfEachPage: [String: Int] = [:]
        let kinds: Set<String> = ObsidianFigureAddOns.kindsUsed(
            inCourseAt: courseURL,
            among: ["tikz", "functionplot"],
            isEvicted: { (fileURL: URL) -> Bool in
                askedOf.append(fileURL.standardizedFileURL.path)
                return false
            },
            readPage: { (fileURL: URL) -> Data? in
                let path: String = fileURL.standardizedFileURL.path
                let readsSoFar: Int = readsOfEachPage[path] ?? 0
                readsOfEachPage[path] = readsSoFar + 1
                return ObsidianFigureAddOns.readPage(fileURL)
            }
        )
        XCTAssertEqual(kinds, ["functionplot"], "nothing in .trash or in a file that is not a page was read")
        XCTAssertEqual(askedOf.count, 2000, "every page asked of, and nothing else")
        XCTAssertEqual(Set(askedOf).count, askedOf.count, "no page asked of twice")
        XCTAssertEqual(readsOfEachPage.count, 2000, "every page read, and nothing else")
        for (path, reads) in readsOfEachPage {
            XCTAssertEqual(reads, 1, "\(path) was read \(reads) times")
            XCTAssertTrue(path.hasSuffix(".md"), path)
            XCTAssertFalse(path.contains("/.trash/"), path)
        }
    }

    /// The count above sees only reads that go through `readPage`, so the
    /// scan must have no other way to read a page (#905): its body names
    /// `readPage` and no reading call of its own.
    func testTheScanReadsPagesOnlyThroughItsReader() throws {
        let sourceURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Models/ObsidianFigureAddOns.swift")
        let source: String = try String(contentsOf: sourceURL, encoding: .utf8)
        let startRange: Range<String.Index> = try XCTUnwrap(source.range(of: "static func kindsUsed("))
        let endRange: Range<String.Index> = try XCTUnwrap(
            source.range(of: "\n    }\n", range: startRange.upperBound..<source.endIndex)
        )
        let body: String = String(source[startRange.lowerBound..<endRange.upperBound])
        XCTAssertTrue(body.contains("readPage(fileURL)"), "the scan reads through readPage")
        let readingCalls: [String] = ["contentsOf", "FileHandle", "InputStream", "mmap", "fopen", "read("]
        for call in readingCalls {
            XCTAssertFalse(body.contains(call), "the scan reads a page with \(call) as well as through readPage")
        }
    }

    /// Quick against this Mac rather than against a number of seconds, and
    /// no worse per page in a big course than in a small one (#905). The
    /// scan and plain reading (`readEveryPage`, the least any scan that
    /// reads the pages must cost) are timed on 500 pages and on 4,000 in
    /// the same run, in five interleaved rounds, and the fastest of each
    /// kept, so a burst of load slows both or neither. The 500-page pair is
    /// timed `smallCourseTimingsPerRound` times a round, since one quick
    /// sample a round could be caught by load all five times. Two bounds,
    /// neither in seconds: on 4,000 pages the scan costs under
    /// `scanCostsAtMostThisManyReads` reads; and its cost per read on 4,000
    /// pages is under `perPageCostGrowsAtMost` times its cost per read on
    /// 500, which a scan whose work per page grows with the course cannot
    /// meet. Measured standalone at -Onone on the M4 Pro (12 cores), four
    /// timings a round: 0 of 55 runs failed with 24 busy loops, 0 of 148
    /// with 6 and 0 of 100 with none (growth at most 1.98); a scan that
    /// searched a list of the pages it had read failed 8 of 8, 21 of 21
    /// and 20 of 20. With one timing a round, 5 of 75 loaded runs failed.
    func testTheScanIsQuickAndGrowsNoFasterThanThePages() throws {
        let smallCourseURL: URL = try makePages(count: 500, named: "SMALL")
        let largeCourseURL: URL = try makePages(count: 4000, named: "LARGE")
        var fastestSmallRead: Double = Double.infinity
        var fastestSmallScan: Double = Double.infinity
        var fastestLargeRead: Double = Double.infinity
        var fastestLargeScan: Double = Double.infinity
        for _ in 0..<5 {
            for _ in 0..<ObsidianFigureAddOnsTests.smallCourseTimingsPerRound {
                fastestSmallRead = min(fastestSmallRead, ObsidianFigureAddOnsTests.secondsToReadEveryPage(inCourseAt: smallCourseURL))
                fastestSmallScan = min(fastestSmallScan, ObsidianFigureAddOnsTests.secondsToScan(courseAt: smallCourseURL))
            }
            fastestLargeRead = min(fastestLargeRead, ObsidianFigureAddOnsTests.secondsToReadEveryPage(inCourseAt: largeCourseURL))
            fastestLargeScan = min(fastestLargeScan, ObsidianFigureAddOnsTests.secondsToScan(courseAt: largeCourseURL))
        }
        let smallRatio: Double = fastestSmallScan / fastestSmallRead
        let largeRatio: Double = fastestLargeScan / fastestLargeRead
        let growth: Double = largeRatio / smallRatio
        print("obsidian add-ons scan: 4000 pages in \(String(format: "%.0f", fastestLargeScan * 1000)) ms, reading them alone \(String(format: "%.0f", fastestLargeRead * 1000)) ms, \(String(format: "%.2f", largeRatio)) times; 500 pages \(String(format: "%.2f", smallRatio)) times; growth \(String(format: "%.2f", growth))")
        XCTAssertLessThan(
            largeRatio, ObsidianFigureAddOnsTests.scanCostsAtMostThisManyReads,
            "the scan of 4,000 pages took \(String(format: "%.2f", largeRatio)) times as long as reading every page"
        )
        XCTAssertLessThan(
            growth, ObsidianFigureAddOnsTests.perPageCostGrowsAtMost,
            "per page, the scan of 4,000 pages cost \(String(format: "%.2f", growth)) times what the scan of 500 cost"
        )
    }

    // MARK: - What a pass writes

    func testEveryVaultCase() throws {
        let vaultCases: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["vaultCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(vaultCases["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 22)
        for (index, testCase) in cases.enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let caseURL: URL = rootURL.appendingPathComponent("vault-\(index)")
            // Inside a working folder's `courses`, as every teacher's course
            // is: the pass is a step, recorded in its working folder.
            let courseURL: URL = caseURL.appendingPathComponent("courses").appendingPathComponent("MPM2D")
            try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
            let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns(
                in: caseURL, mismatched: (testCase["carried"] as? String) == "mismatch"
            )
            try build(before: try XCTUnwrap(testCase["before"] as? [String: Any]), course: courseURL, caseURL: caseURL)

            var needed: [ObsidianFigureAddOn] = []
            for id in try XCTUnwrap(testCase["needs"] as? [String]) {
                for addOn in made.addOns where addOn.id == id {
                    needed.append(addOn)
                }
            }
            let defaults: URL = (testCase["defaults"] as? String) == "missing"
                ? caseURL.appendingPathComponent("no-defaults-here")
                : try fakeDefaults(in: caseURL)
            let results: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
                needed, inCourseAt: courseURL, carriedFrom: made.carried, defaultsFrom: defaults
            )

            var outcomes: [String: String] = [:]
            for result in results {
                outcomes[result.addOn.id] = ObsidianFigureAddOnsTests.contractWords(for: result.outcome)
            }
            XCTAssertEqual(outcomes, try XCTUnwrap(testCase["outcomes"] as? [String: String]), name)

            let listURL: URL = courseURL.appendingPathComponent(".obsidian/community-plugins.json")
            let listAfter: String? = try? String(contentsOf: listURL, encoding: .utf8)
            XCTAssertEqual(listAfter, testCase["listAfter"] as? String, "\(name): the list")

            if let written = testCase["written"] as? [String] {
                for addOn in made.addOns {
                    let folderURL: URL = courseURL.appendingPathComponent(".obsidian/plugins/\(addOn.id)")
                    let main: Data? = try? Data(contentsOf: folderURL.appendingPathComponent("main.js"))
                    let carriedMain: Data = try Data(contentsOf: made.carried.appendingPathComponent("\(addOn.id)/main.js"))
                    if written.contains(addOn.id) {
                        for file in addOn.files {
                            XCTAssertEqual(
                                try? Data(contentsOf: folderURL.appendingPathComponent(file.name)),
                                try Data(contentsOf: made.carried.appendingPathComponent("\(addOn.id)/\(file.name)")),
                                "\(name): \(addOn.id)/\(file.name)"
                            )
                        }
                        XCTAssertEqual(
                            try? String(contentsOf: folderURL.appendingPathComponent(ObsidianFigureAddOns.markerName), encoding: .utf8),
                            ObsidianFigureAddOns.markerText(version: addOn.version), "\(name): the marker"
                        )
                    } else {
                        XCTAssertNotEqual(main, carriedMain, "\(name): \(addOn.id) was written")
                    }
                }
            }
            if testCase["seeded"] as? Bool == true {
                XCTAssertTrue(FileManager.default.fileExists(atPath: courseURL.appendingPathComponent(".obsidian/appearance.json").path),
                              "\(name): the course defaults came first (plan finding P7)")
            }
            if let partialAfter = testCase["partialAfter"] as? [String] {
                var partials: [String] = []
                for entry in (try? FileManager.default.contentsOfDirectory(atPath: courseURL.appendingPathComponent(".obsidian/plugins").path)) ?? [] {
                    if entry.hasSuffix(ObsidianFigureAddOns.partialSuffix) {
                        partials.append(entry)
                    }
                }
                XCTAssertEqual(partials, partialAfter, "\(name): leftover partial folders")
            }
        }
    }

    func testEveryListCase() throws {
        let listCases: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["listCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(listCases["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 11)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var listData: Data?
            if let text = testCase["list"] as? String {
                listData = Data(text.utf8)
            }
            let after: ObsidianFigureAddOns.ListAfter = ObsidianFigureAddOns.listAfterAdding(
                try XCTUnwrap(testCase["adding"] as? [String]), to: listData
            )
            let expected: String = try XCTUnwrap(testCase["after"] as? String)
            switch after {
            case .write(let text):
                XCTAssertEqual(text, expected, name)
            case .unchanged:
                XCTAssertEqual("unchanged", expected, name)
            case .refused:
                XCTAssertEqual("refused", expected, name)
            }
        }
    }

    /// The real carried add-ons, written twice: the second pass changes no
    /// byte and no modification date, and says so with no trail line.
    func testASecondPassChangesNoByte() throws {
        let courseURL: URL = try makeCourse(named: "MPM2D")
        let carriedURL: URL = try XCTUnwrap(Bundle.main.resourceURL).appendingPathComponent(ObsidianFigureAddOns.carriedFolderName)
        let first: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
            ObsidianFigureAddOns.pinned, inCourseAt: courseURL, carriedFrom: carriedURL, defaultsFrom: defaultsURL()
        )
        for result in first {
            XCTAssertEqual(result.outcome, .added, result.addOn.id)
        }
        let before: [String: String] = ObsidianFigureAddOnsTests.snapshot(of: courseURL.appendingPathComponent(".obsidian"))
        let second: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
            ObsidianFigureAddOns.pinned, inCourseAt: courseURL, carriedFrom: carriedURL, defaultsFrom: defaultsURL()
        )
        for result in second {
            XCTAssertEqual(result.outcome, .alreadyThere, result.addOn.id)
        }
        XCTAssertEqual(ObsidianFigureAddOnsTests.snapshot(of: courseURL.appendingPathComponent(".obsidian")), before)
        XCTAssertNil(ObsidianFigureAddOnsTrail.pass(course: "MPM2D", trigger: .afterAPreview, results: second))
        XCTAssertEqual(
            try String(contentsOf: courseURL.appendingPathComponent(".obsidian/community-plugins.json"), encoding: .utf8),
            "[\n  \"obsidian-tikzjax\",\n  \"obsidian-functionplot\"\n]"
        )
    }

    /// Passes over the same course, asked for at once, never overlap (plan
    /// review S2): the queue runs one at a time, and every pass sees a whole
    /// course.
    func testPassesNeverOverlap() async throws {
        let courseURL: URL = try makeCourse(named: "MPM2D")
        let made: (addOns: [ObsidianFigureAddOn], carried: URL) = try fakeAddOns(in: rootURL, mismatched: false)
        let defaults: URL = try fakeDefaults(in: rootURL)
        ObsidianFigureAddOns.forgetMostPassesAtOnce()
        let coursePath: String = courseURL.path
        let addOns: [ObsidianFigureAddOn] = made.addOns
        let carried: URL = made.carried
        var addedCount: Int = 0
        await withTaskGroup(of: [ObsidianFigureAddOns.Result].self) { group in
            for _ in 0..<8 {
                group.addTask {
                    return await ObsidianFigureAddOnsQueue.shared.install(addOns, inCourseAt: coursePath, carriedFrom: carried, defaultsFrom: defaults)
                }
            }
            for await results in group {
                for result in results where result.outcome == .added {
                    addedCount += 1
                }
            }
        }
        XCTAssertEqual(ObsidianFigureAddOns.mostPassesAtOnce, 1, "two passes ran at once")
        XCTAssertEqual(addedCount, addOns.count, "each add-on is added once, by the first pass")
    }

    // MARK: - Asking

    func testTheAnswerCases() throws {
        let answer: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["answer"] as? [String: Any])
        var values: [String] = []
        for value in ObsidianFigureAddOnsAnswer.allCases {
            values.append(value.rawValue)
        }
        XCTAssertEqual(answer["values"] as? [String], values)
        XCTAssertEqual(answer["default"] as? String, ObsidianFigureAddOnsAnswer.reading(stored: nil).rawValue)
        for testCase in try XCTUnwrap(answer["cases"] as? [[String: Any]]) {
            let stored: String? = testCase["stored"] as? String
            XCTAssertEqual(ObsidianFigureAddOnsAnswer.reading(stored: stored).rawValue, testCase["reads"] as? String, stored ?? "nil")
        }
        for testCase in try XCTUnwrap(answer["toggle"] as? [[String: Any]]) {
            let on: Bool = try XCTUnwrap(testCase["on"] as? Bool)
            XCTAssertEqual(ObsidianSettingsView.answer(turnedOn: on).rawValue, testCase["stores"] as? String)
        }
        // Kept in the preferences it was given.
        let preferenceStore: PreferenceStore = TestDefaults.makeStore()
        let settings: AppSettings = AppSettings(store: preferenceStore)
        XCTAssertEqual(settings.obsidianFigureAddOns, .notAsked)
        settings.obsidianFigureAddOns = .yes
        XCTAssertEqual(AppSettings(store: preferenceStore).obsidianFigureAddOns, .yes)
    }

    func testEveryOfferCase() throws {
        let offerCases: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["offerCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(offerCases["cases"] as? [[String: Any]])
        var decisionsSeen: Set<String> = []
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let situation: ObsidianFigureAddOnsOffer.Situation = ObsidianFigureAddOnsOffer.Situation(
                reference: try XCTUnwrap(testCase["reference"] as? Bool),
                obsidianInstalled: try XCTUnwrap(testCase["obsidianInstalled"] as? Bool),
                answer: try XCTUnwrap(ObsidianFigureAddOnsAnswer(rawValue: try XCTUnwrap(testCase["answer"] as? String))),
                suppressedThisRun: try XCTUnwrap(testCase["suppressedThisRun"] as? Bool),
                wouldAdd: try XCTUnwrap(testCase["wouldAdd"] as? Bool),
                vaultIsTheCourse: try XCTUnwrap(testCase["vaultIsTheCourse"] as? Bool),
                courseOpenInObsidian: try XCTUnwrap(testCase["courseOpenInObsidian"] as? Bool),
                reopenDeclinedThisRun: try XCTUnwrap(testCase["reopenDeclinedThisRun"] as? Bool)
            )
            XCTAssertEqual(ObsidianFigureAddOnsOffer.decision(situation).rawValue, testCase["decision"] as? String, name)
            XCTAssertEqual(
                ObsidianFigureAddOnsOffer.scans(
                    reference: situation.reference, obsidianInstalled: situation.obsidianInstalled,
                    answer: situation.answer, suppressedThisRun: situation.suppressedThisRun
                ),
                testCase["scans"] as? Bool, "\(name): scans"
            )
            decisionsSeen.insert(try XCTUnwrap(testCase["decision"] as? String))
        }
        var everyDecision: Set<String> = []
        for decision in ObsidianFigureAddOnsOffer.Decision.allCases {
            everyDecision.insert(decision.rawValue)
        }
        XCTAssertEqual(decisionsSeen, everyDecision, "every decision has a case")
    }

    func testEveryPreviewCase() throws {
        let previewCases: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["previewCases"] as? [String: Any])
        for testCase in try XCTUnwrap(previewCases["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let decision: ObsidianFigureAddOnsOffer.PreviewDecision = ObsidianFigureAddOnsOffer.afterAPreview(
                reference: try XCTUnwrap(testCase["reference"] as? Bool),
                obsidianInstalled: try XCTUnwrap(testCase["obsidianInstalled"] as? Bool),
                answer: try XCTUnwrap(ObsidianFigureAddOnsAnswer(rawValue: try XCTUnwrap(testCase["answer"] as? String))),
                wouldAdd: try XCTUnwrap(testCase["wouldAdd"] as? Bool),
                vaultIsTheCourse: try XCTUnwrap(testCase["vaultIsTheCourse"] as? Bool),
                courseOpenInObsidian: try XCTUnwrap(testCase["courseOpenInObsidian"] as? Bool)
            )
            XCTAssertEqual(decision.rawValue, testCase["decision"] as? String, name)
        }
    }

    func testWhichVaultOpensCases() throws {
        let rules: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["whichVaultOpens"] as? [String: Any])
        for testCase in try XCTUnwrap(rules["cases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let registry: Data = try ObsidianFigureAddOnsTests.registry(vaults: try XCTUnwrap(testCase["vaults"] as? [String]))
            let target: String = try XCTUnwrap(testCase["target"] as? String)
            let course: String = try XCTUnwrap(testCase["course"] as? String)
            XCTAssertEqual(ObsidianFigureAddOnsOffer.vaultThatOpens(targetPath: target, registryData: registry), testCase["opens"] as? String, name)
            XCTAssertEqual(
                ObsidianFigureAddOnsOffer.vaultIsTheCourse(targetPath: target, coursePath: course, registryData: registry),
                testCase["isTheCourse"] as? Bool, name
            )
        }
    }

    /// The contract's sequence is eight steps, and the route follows them —
    /// the route tests below walk steps 1, 2, 5, 6, 7 and 8 through the real
    /// function.
    func testTheSequenceIsTheContracts() throws {
        let sequence: [[String: Any]] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["sequence"] as? [[String: Any]])
        var steps: [Int] = []
        for step in sequence {
            steps.append(try XCTUnwrap(step["step"] as? Int))
            XCTAssertNotNil(step["then"] as? String)
        }
        XCTAssertEqual(steps, [1, 2, 3, 4, 5, 6, 7, 8])
    }

    // MARK: - The route, driven without Obsidian

    /// Step 6: a course with a figure, never asked — the offer is set and
    /// Obsidian is NOT opened; Add Them writes the add-ons, THEN opens.
    func testOpenInObsidianAsksBeforeOpening() async throws {
        let made: Driven = try drive(answer: .notAsked)
        let opened: Bool = made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        XCTAssertFalse(opened)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertEqual(made.log.opened, [], "Obsidian opened before the teacher answered")
        let request: ObsidianAddOnsRequest = try XCTUnwrap(made.workspace.obsidianAddOnsOfferRequest, "the offer is waiting")
        XCTAssertFalse(request.courseIsOpen)
        var ids: [String] = []
        for addOn in request.needed {
            ids.append(addOn.id)
        }
        XCTAssertEqual(ids, ["obsidian-tikzjax"], "only what the course uses")

        await made.workspace.answerObsidianAddOnsOffer(request, .addThem)
        XCTAssertNil(made.workspace.obsidianAddOnsOfferRequest)
        XCTAssertEqual(made.settings.obsidianFigureAddOns, .yes)
        XCTAssertEqual(made.log.opened, [made.course.directoryURL.path])
        XCTAssertEqual(made.log.pluginsAtOpen, [["obsidian-tikzjax"]], "the add-on was written before Obsidian opened")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(trail.contains(ObsidianFigureAddOnsTrail.offered(course: made.course.code, answered: .addThem)))
        XCTAssertTrue(trail.contains("TikZJax 0.5.2 added"), trail)
    }

    /// Not Now asks no more this run; Not Now with "Don't ask again" stores
    /// no. Obsidian opens after either.
    func testNotNowAndDontAskAgain() async throws {
        let made: Driven = try drive(answer: .notAsked)
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        await made.workspace.answerObsidianAddOnsOffer(try XCTUnwrap(made.workspace.obsidianAddOnsOfferRequest), .notNow)
        XCTAssertEqual(made.log.opened.count, 1)
        XCTAssertEqual(made.settings.obsidianFigureAddOns, .notAsked)
        XCTAssertTrue(made.workspace.openInObsidian(course: made.course, sectionNumber: nil), "Not Now: opened at once, no scan")
        XCTAssertEqual(made.log.scans, 1)
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path))

        ObsidianFigureAddOnsThisRun.forget()
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        await made.workspace.answerObsidianAddOnsOffer(try XCTUnwrap(made.workspace.obsidianAddOnsOfferRequest), .notNowDontAskAgain)
        XCTAssertEqual(made.settings.obsidianFigureAddOns, .no)
        XCTAssertTrue(made.workspace.openInObsidian(course: made.course, sectionNumber: nil), "the answer no: opened at once")
        XCTAssertEqual(made.log.scans, 2)
    }

    /// Step 7: the answer yes — the add-ons are written, then Obsidian opens,
    /// with no question.
    func testWithYesItInstallsThenOpens() async throws {
        let made: Driven = try drive(answer: .yes)
        XCTAssertFalse(made.workspace.openInObsidian(course: made.course, sectionNumber: 1))
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertNil(made.workspace.obsidianAddOnsOfferRequest)
        XCTAssertEqual(made.log.opened, [made.course.sectionDirectoryURL(forSection: 1).path], "the section's own folder, as before")
        XCTAssertEqual(made.log.pluginsAtOpen, [["obsidian-tikzjax"]])
    }

    /// Step 1: a reference course is never scanned and never offered.
    func testAReferenceCourseIsNeverScanned() async throws {
        let notesBefore: UserDefaults = LockedPagesNote.defaults
        LockedPagesNote.defaults = TestDefaults.make()
        defer { LockedPagesNote.defaults = notesBefore }
        let made: Driven = try drive(answer: .yes)
        made.course.configuration.keptForReference = true
        LockedPagesNote.remember(courseCode: made.course.code)
        let opened: Bool = made.workspace.openInObsidian(course: made.course, sectionNumber: nil) { _ in }
        XCTAssertTrue(opened)
        XCTAssertEqual(made.log.scans, 0)
        XCTAssertEqual(made.log.opened.count, 1)
        made.workspace.addObsidianAddOnsAfterAPreview(course: made.course)
        XCTAssertNil(made.workspace.obsidianAddOnsWork)
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path))
    }

    /// Step 8: open in Obsidian — nothing is written under it; Reopen quits
    /// first, writes, then reopens every vault that was open.
    func testWithTheCourseOpenItAsksToReopenAndNeverWritesUnderIt() async throws {
        let made: Driven = try drive(answer: .yes)
        made.log.running = true
        made.log.openVaults = [made.course.directoryURL.path, "/elsewhere/Other"]
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        let request: ObsidianAddOnsRequest = try XCTUnwrap(made.workspace.obsidianReopenRequest)
        XCTAssertEqual(made.log.opened, [])
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path),
                       "written into a course open in Obsidian")
        await made.workspace.answerObsidianReopen(request, reopen: true)
        XCTAssertEqual(made.log.quits, 1)
        // Every vault the registry marked open, sorted, so the hidden ones come back too.
        XCTAssertEqual(made.log.reopened, [["/elsewhere/Other", made.course.directoryURL.path].sorted()])
        XCTAssertEqual(made.log.pluginsAtOpen, [["obsidian-tikzjax"]])
        XCTAssertTrue(ActivityTrail.store.activityText(includingPrompts: false).contains(ObsidianFigureAddOnsTrail.reopened(course: made.course.code)))
    }

    /// Implementation review B1, the measured shape: Obsidian running and
    /// HIDDEN (no window on screen at all), the registry marking the course
    /// open. It counts as open — the reopen question, never a write — and the
    /// preview pass waits.
    func testAHiddenObsidianStillCountsAsOpen() async throws {
        XCTAssertEqual(
            ObsidianFigureAddOnsOffer.vaultsOpen(obsidianRunning: true, registryData: try ObsidianFigureAddOnsTests.registry(vaults: ["/w/MPM2D"], open: true)),
            ["/w/MPM2D"], "no window is counted"
        )
        XCTAssertEqual(ObsidianFigureAddOnsOffer.vaultsOpen(obsidianRunning: false, registryData: try ObsidianFigureAddOnsTests.registry(vaults: ["/w/MPM2D"], open: true)), [])
        let made: Driven = try drive(answer: .yes)
        made.log.running = true
        made.log.registry = try ObsidianFigureAddOnsTests.registry(vaults: [made.course.directoryURL.path], open: true)
        made.workspace.addObsidianAddOnsAfterAPreview(course: made.course)
        await made.workspace.obsidianAddOnsWork?.value
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertNotNil(made.workspace.obsidianReopenRequest, "the reopen question, not a write")
        XCTAssertEqual(made.log.opened, [])
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path),
                       "written under a hidden Obsidian")
    }

    /// Fixes review N1: while Obsidian runs, a registry that cannot be read
    /// (caught mid-write) counts as open — no write. No registry at all is
    /// closed (Russell's ruling on #742).
    func testAnUnreadableRegistryWhileRunningCountsAsOpen() async throws {
        XCTAssertTrue(ObsidianFigureAddOnsOffer.courseIsOpen(coursePath: "/w/MPM2D", obsidianRunning: true, registryData: Data("{\"vaults\": {\"a".utf8)))
        XCTAssertFalse(ObsidianFigureAddOnsOffer.courseIsOpen(coursePath: "/w/MPM2D", obsidianRunning: true, registryData: nil))
        XCTAssertFalse(ObsidianFigureAddOnsOffer.courseIsOpen(coursePath: "/w/MPM2D", obsidianRunning: false, registryData: nil))
        XCTAssertFalse(ObsidianFigureAddOnsOffer.courseIsOpen(coursePath: "/w/MPM2D", obsidianRunning: true, registryData: try ObsidianFigureAddOnsTests.registry(vaults: ["/w/ICS3U"], open: true)))
        let made: Driven = try drive(answer: .yes)
        made.log.running = true
        made.log.registry = Data("{\"vaults\": {\"a".utf8)
        made.workspace.addObsidianAddOnsAfterAPreview(course: made.course)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path),
                       "written while the registry could not be read")
    }

    /// #742: every `openStateCases` case, against the one function.
    func testEveryOpenStateCase() throws {
        let rules: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["openStateCases"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rules["cases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 14)
        // The folder the `platform: mac` cases make their folders in, as
        // Foundation spells it (under /var, which is a link to /private/var).
        let temp: String = rootURL.path
        XCTAssertTrue(temp.hasPrefix("/var/"), "the /private case needs a temporary folder under /var, not \(temp)")
        var madeFolders: Int = 0
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let running: Bool = try XCTUnwrap(testCase["running"] as? Bool, name)
            let expect: String = try XCTUnwrap(testCase["expect"] as? String, name)
            let caseFolder: URL = rootURL.appendingPathComponent("case-\(madeFolders)")
            madeFolders += 1
            let folders: [String] = testCase["folders"] as? [String] ?? []
            for folder in folders {
                try FileManager.default.createDirectory(at: caseFolder.appendingPathComponent(folder), withIntermediateDirectories: true)
            }
            let links: [String: String] = testCase["links"] as? [String: String] ?? [:]
            for (link, target) in links {
                try FileManager.default.createSymbolicLink(
                    at: caseFolder.appendingPathComponent(link), withDestinationURL: caseFolder.appendingPathComponent(target)
                )
            }
            let filled = { (text: String) -> String in
                return text
                    .replacingOccurrences(of: "{privateTemp}", with: "/private" + caseFolder.path)
                    .replacingOccurrences(of: "{temp}", with: caseFolder.path)
            }
            let course: String = filled(try XCTUnwrap(testCase["course"] as? String, name))
            var registryData: Data? = nil
            if let registryText = testCase["registryText"] as? String {
                registryData = Data(filled(registryText).utf8)
            }
            let state: ObsidianFigureAddOnsOffer.CourseOpenState = ObsidianFigureAddOnsOffer.courseOpenState(
                coursePath: course, obsidianRunning: running, registryData: registryData
            )
            XCTAssertEqual(state.rawValue, expect, name)
            XCTAssertEqual(
                ObsidianFigureAddOnsOffer.courseIsOpen(coursePath: course, obsidianRunning: running, registryData: registryData),
                expect != "closed", name + ": what the app does counts cannotTell as open"
            )
        }
    }

    /// #742: the offer names the course as open only when it knows; when it
    /// cannot tell it says what is true either way, and closed says neither.
    func testTheOfferSaysOnlyWhatIsKnown() throws {
        let message: String = ObsidianFigureAddOnsWording.filling(ObsidianFigureAddOnsWording.offerMessage, course: "ADA1O")
        let certain: String = ObsidianFigureAddOnsWording.filling(ObsidianFigureAddOnsWording.offerWhileOpen, course: "ADA1O")
        let known: String = ObsidianFigureAddOnsWording.filling(ObsidianFigureAddOnsWording.offerWhileObsidianIsOpen, course: "ADA1O")
        let facts: String = ObsidianFigureAddOnsWording.closingLines(course: "ADA1O")
        XCTAssertEqual(ObsidianFigureAddOnsWording.offerText(course: "ADA1O", openState: .open), message + "\n\n" + certain + "\n" + facts)
        XCTAssertEqual(ObsidianFigureAddOnsWording.offerText(course: "ADA1O", openState: .cannotTell), message + "\n\n" + known + "\n" + facts)
        XCTAssertFalse(ObsidianFigureAddOnsWording.offerText(course: "ADA1O", openState: .closed).contains(facts))
        XCTAssertEqual(ObsidianFigureAddOnsWording.offerText(course: "ADA1O", openState: .closed), message)
        XCTAssertFalse(ObsidianFigureAddOnsWording.offerText(course: "ADA1O", openState: .cannotTell).contains(certain))
    }

    /// #742, through the route: the request carries what Plantoir could
    /// tell — no list at all is a plain offer, a list it cannot read is
    /// cannot-tell (and still goes the reopen way), and only the course's
    /// own folder marked open is open.
    func testTheOfferRequestCarriesWhatPlantoirCouldTell() async throws {
        let absent: Driven = try drive(answer: .notAsked)
        absent.log.running = true
        absent.log.noRegistry = true
        absent.workspace.openInObsidian(course: absent.course, sectionNumber: nil)
        await absent.workspace.obsidianAddOnsWork?.value
        XCTAssertEqual(try XCTUnwrap(absent.workspace.obsidianAddOnsOfferRequest).openState, .closed)

        ObsidianFigureAddOnsThisRun.forget()
        let unreadable: Driven = try drive(answer: .notAsked)
        unreadable.log.running = true
        unreadable.log.registry = Data("{\"vaults\": {\"a".utf8)
        unreadable.log.quitCloses = false
        unreadable.workspace.openInObsidian(course: unreadable.course, sectionNumber: nil)
        await unreadable.workspace.obsidianAddOnsWork?.value
        let request: ObsidianAddOnsRequest = try XCTUnwrap(unreadable.workspace.obsidianAddOnsOfferRequest)
        XCTAssertEqual(request.openState, .cannotTell)
        XCTAssertTrue(request.courseIsOpen)
        await unreadable.workspace.answerObsidianAddOnsOffer(request, .addThem)
        XCTAssertEqual(unreadable.log.quits, 1, "cannot tell still goes the reopen way")
        XCTAssertFalse(FileManager.default.fileExists(atPath: unreadable.course.directoryURL.appendingPathComponent(".obsidian/plugins").path),
                       "written while Plantoir could not tell")

        ObsidianFigureAddOnsThisRun.forget()
        let sameName: Driven = try drive(answer: .notAsked)
        sameName.log.running = true
        sameName.log.openVaults = ["/elsewhere/Teaching/" + sameName.course.directoryURL.lastPathComponent]
        sameName.workspace.openInObsidian(course: sameName.course, sectionNumber: nil)
        await sameName.workspace.obsidianAddOnsWork?.value
        XCTAssertEqual(try XCTUnwrap(sameName.workspace.obsidianAddOnsOfferRequest).openState, .closed, "a same-named vault elsewhere is not the course")

        ObsidianFigureAddOnsThisRun.forget()
        let open: Driven = try drive(answer: .notAsked)
        open.log.running = true
        open.log.openVaults = [open.course.directoryURL.path]
        open.workspace.openInObsidian(course: open.course, sectionNumber: nil)
        await open.workspace.obsidianAddOnsWork?.value
        XCTAssertEqual(try XCTUnwrap(open.workspace.obsidianAddOnsOfferRequest).openState, .open)
    }

    /// #742: the real registry read gives nil only for a file that is not
    /// there, and empty data for one that is there but cannot be read.
    func testTheRegistryReadTellsAbsentFromUnreadable() throws {
        let registryURL: URL = rootURL.appendingPathComponent("obsidian.json")
        XCTAssertNil(ObsidianOpening.readRegistry(at: registryURL))
        try Data("{\"vaults\":{}}".utf8).write(to: registryURL)
        XCTAssertEqual(ObsidianOpening.readRegistry(at: registryURL), Data("{\"vaults\":{}}".utf8))
        try FileManager.default.setAttributes([.posixPermissions: 0o000], ofItemAtPath: registryURL.path)
        defer {
            try? FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: registryURL.path)
        }
        let unreadable: Data? = ObsidianOpening.readRegistry(at: registryURL)
        XCTAssertEqual(unreadable, Data())
        XCTAssertEqual(
            ObsidianFigureAddOnsOffer.courseOpenState(coursePath: "/w/ADA1O", obsidianRunning: true, registryData: unreadable),
            .cannotTell
        )
    }

    /// Fixes review N2: the course opened in Obsidian WHILE the offer was up —
    /// Add Them asks again and goes the reopen way, never writing under it.
    /// Since #995 (D21, ruling Q13) the reopen way ASKS before it closes
    /// Obsidian: the button pressed said "Add Them", not that Obsidian would
    /// close, so the reopen question comes up and nothing is closed until it
    /// is answered. (Until #995 this asserted one quit straight away.)
    func testAddThemChecksAgainWhenAnswered() async throws {
        let made: Driven = try drive(answer: .notAsked)
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        let request: ObsidianAddOnsRequest = try XCTUnwrap(made.workspace.obsidianAddOnsOfferRequest)
        XCTAssertFalse(request.courseIsOpen)
        made.log.running = true
        made.log.openVaults = [made.course.directoryURL.path]
        made.log.quitCloses = false
        await made.workspace.answerObsidianAddOnsOffer(request, .addThem)
        XCTAssertEqual(made.log.quits, 0, "Obsidian closed by a button that did not say so")
        XCTAssertEqual(made.log.opened, [])
        let reopen: ObsidianAddOnsRequest = try XCTUnwrap(made.workspace.obsidianReopenRequest, "the reopen question asks first")
        await made.workspace.answerObsidianReopen(reopen, reopen: true)
        XCTAssertEqual(made.log.quits, 1, "the reopen way, once asked")
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path),
                       "written under an Obsidian opened while the offer was up")
    }

    /// Later: opened as it is, nothing written, not asked again this run.
    func testLaterWritesNothingAndIsNotAskedAgain() async throws {
        let made: Driven = try drive(answer: .yes)
        made.log.running = true
        made.log.openVaults = [made.course.directoryURL.path]
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        await made.workspace.answerObsidianReopen(try XCTUnwrap(made.workspace.obsidianReopenRequest), reopen: false)
        XCTAssertEqual(made.log.opened.count, 1)
        XCTAssertEqual(made.log.quits, 0)
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertNil(made.workspace.obsidianReopenRequest)
        XCTAssertEqual(made.log.opened.count, 2)
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path))
    }

    /// If Obsidian does not close, nothing is written.
    func testObsidianThatDoesNotCloseIsNeverWrittenUnder() async throws {
        let made: Driven = try drive(answer: .yes)
        made.log.running = true
        made.log.openVaults = [made.course.directoryURL.path]
        made.log.quitCloses = false
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        await made.workspace.answerObsidianReopen(try XCTUnwrap(made.workspace.obsidianReopenRequest), reopen: true)
        XCTAssertEqual(made.log.quits, 1)
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path))
        XCTAssertEqual(made.log.opened.count, 1)
    }

    /// Step 5: a larger vault holds the course — nothing offered, one line.
    func testALargerVaultIsNeverOfferedAndSaysWhyOnce() async throws {
        let made: Driven = try drive(answer: .notAsked)
        made.log.registry = try ObsidianFigureAddOnsTests.registry(vaults: [made.course.directoryURL.deletingLastPathComponent().path])
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        made.workspace.openInObsidian(course: made.course, sectionNumber: nil)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertNil(made.workspace.obsidianAddOnsOfferRequest)
        XCTAssertEqual(made.log.opened.count, 2)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertEqual(trail.components(separatedBy: ObsidianFigureAddOnsTrail.notTheVault(course: made.course.code)).count - 1, 1)
    }

    /// The second trigger: after the yes, a finished preview adds them —
    /// but never into a course open in Obsidian (plan review S3).
    func testAPreviewAddsThemOnlyWhileTheCourseIsClosed() async throws {
        let made: Driven = try drive(answer: .yes)
        made.log.running = true
        made.log.openVaults = [made.course.directoryURL.path]
        made.workspace.addObsidianAddOnsAfterAPreview(course: made.course)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertFalse(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins").path))
        made.log.running = false
        made.workspace.addObsidianAddOnsAfterAPreview(course: made.course)
        await made.workspace.obsidianAddOnsWork?.value
        XCTAssertTrue(FileManager.default.fileExists(atPath: made.course.directoryURL.appendingPathComponent(".obsidian/plugins/obsidian-tikzjax/manifest.json").path))
        XCTAssertEqual(made.log.opened, [], "a preview never opens Obsidian")
        XCTAssertTrue(ActivityTrail.store.activityText(includingPrompts: false).contains("(after a preview): TikZJax 0.5.2 added"))
    }

    func testEveryRouteIsStillTheOneFunction() throws {
        let route: String = try String(
            contentsOf: UserFacingLabelWordsTests.macAppRoot().appendingPathComponent("QuartzTeachers/Models/OpenInObsidianRoute.swift"),
            encoding: .utf8
        )
        // Updated deliberately for #518: every open in the route — after the
        // note, the offer, the reopen question or none — goes through ONE
        // helper, which hands Obsidian the previewed page or the folder.
        let code: String = TextFieldStyleScanTests.codeWithoutComments(route)
        XCTAssertEqual(SaveEnablesTests.occurrences(of: "obsidianOpening.open(", in: code), 1)
        XCTAssertEqual(SaveEnablesTests.occurrences(of: "obsidianOpening.openPage(", in: code), 1)
        XCTAssertTrue(route.contains("obsidianOpening.open(folder, course.directoryURL)"))
        let detail: String = try String(
            contentsOf: TextFieldStyleScanTests.viewsURL().appendingPathComponent("Section/SectionDetailView.swift"), encoding: .utf8
        )
        XCTAssertTrue(detail.contains("workspace.addObsidianAddOnsAfterAPreview(course: course)"), "the preview trigger is wired")
    }

    // MARK: - Words and trail

    func testTheWordsAreTheContracts() throws {
        let wording: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["wording"] as? [String: Any])
        let ours: [String: String] = ObsidianFigureAddOnsTests.ourWords()
        var contractKeys: Set<String> = Set(wording.keys)
        contractKeys.remove("note")
        // The rule for the closing facts (#834), not a sentence.
        contractKeys.remove("closingRule")
        XCTAssertEqual(contractKeys, Set(ours.keys), "the contract and the app name the same words")
        for (key, words) in ours {
            XCTAssertEqual(wording[key] as? String, words, key)
        }
        let windowsWording: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["windowsWording"] as? [String: Any])
        for key in windowsWording.keys where key != "note" {
            XCTAssertNotNil(ours[key], "windowsWording.\(key) names a sentence the app does not have")
        }
        XCTAssertEqual(
            ObsidianFigureAddOnsWording.offerText(course: "MPM2D", openState: .open),
            ObsidianFigureAddOnsWording.filling(ObsidianFigureAddOnsWording.offerMessage, course: "MPM2D") + "\n\n"
                + ObsidianFigureAddOnsWording.filling(ObsidianFigureAddOnsWording.offerWhileOpen, course: "MPM2D")
                + "\n" + ObsidianFigureAddOnsWording.closingLines(course: "MPM2D")
        )
        // #834 (Russell on #742): the facts say that every OTHER course open
        // in Obsidian closes too and only this one opens again, one line
        // each, labelled, in the contract's order.
        let rows: [FactsQuestionRow] = ObsidianFigureAddOnsWording.closingRows(course: "MPM2D")
        XCTAssertEqual(rows.count, 3)
        XCTAssertEqual(rows[0].label, try XCTUnwrap(wording["closesLabel"] as? String))
        XCTAssertEqual(rows[1].label, try XCTUnwrap(wording["opensAgainLabel"] as? String))
        XCTAssertEqual(rows[2].label, try XCTUnwrap(wording["keptLabel"] as? String))
        XCTAssertEqual(
            ObsidianFigureAddOnsWording.closingLines(course: "MPM2D").components(separatedBy: "\n").count, 3,
            "one fact a line"
        )
    }

    /// Rule 1, with Obsidian's own quoted labels taken out first: those are
    /// Obsidian's words, which the teacher must recognise on its screen.
    func testTheWordsNeverNameTheMachinery() throws {
        let banned: [String] = ["plugin", "vault", "json", "folder", "script", "toolchain", "cannot", "docker", "container",
                                "pyodide", "webassembly", "worker", "sidecar", "marker"]
        let quoted: NSRegularExpression = try NSRegularExpression(pattern: "“[^”]*”")
        for (key, words) in ObsidianFigureAddOnsTests.ourWords() {
            let unquoted: String = quoted.stringByReplacingMatches(
                in: words, range: NSRange(words.startIndex..., in: words), withTemplate: ""
            ).lowercased()
            for word in banned {
                XCTAssertFalse(unquoted.contains(word), "\(key) says “\(word)”")
            }
        }
    }

    func testTheTrailLinesAreTheContracts() throws {
        let trail: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["trail"] as? [String: Any])
        let offered: [String: String] = try XCTUnwrap(trail["offered"] as? [String: String])
        for answered in ObsidianFigureAddOnsTrail.Answered.allCases {
            XCTAssertEqual(
                ObsidianFigureAddOnsTrail.offered(course: "MPM2D", answered: answered),
                try XCTUnwrap(offered[answered.rawValue]).replacingOccurrences(of: "{course}", with: "MPM2D")
            )
        }
        XCTAssertEqual(ObsidianFigureAddOnsTrail.notTheVault(course: "MPM2D"),
                       try XCTUnwrap(trail["notTheVault"] as? String).replacingOccurrences(of: "{course}", with: "MPM2D"))
        let reopened: [String: String] = try XCTUnwrap(trail["reopened"] as? [String: String])
        XCTAssertEqual(ObsidianFigureAddOnsTrail.reopened(course: "C"), reopened["reopened"]?.replacingOccurrences(of: "{course}", with: "C"))
        XCTAssertEqual(ObsidianFigureAddOnsTrail.reopenDeclined(course: "C"), reopened["later"]?.replacingOccurrences(of: "{course}", with: "C"))
        XCTAssertEqual(ObsidianFigureAddOnsTrail.didNotClose(course: "C"), reopened["didNotClose"]?.replacingOccurrences(of: "{course}", with: "C"))
        let setting: [String: String] = try XCTUnwrap(trail["settingChanged"] as? [String: String])
        XCTAssertEqual(ObsidianFigureAddOnsTrail.settingChanged(on: true), setting["on"])
        XCTAssertEqual(ObsidianFigureAddOnsTrail.settingChanged(on: false), setting["off"])

        let pass: [String: Any] = try XCTUnwrap(trail["pass"] as? [String: Any])
        let triggers: [String: String] = try XCTUnwrap(pass["triggers"] as? [String: String])
        for trigger in ObsidianFigureAddOnsTrail.Trigger.allCases {
            XCTAssertEqual(ObsidianFigureAddOnsTrail.triggerWords(trigger), triggers[trigger.rawValue])
        }
        let parts: [String: String] = try XCTUnwrap(pass["parts"] as? [String: String])
        let tikz: ObsidianFigureAddOn = ObsidianFigureAddOns.pinned[0]
        let samples: [ObsidianFigureAddOns.Outcome] = [
            .added, .alreadyThere, .alreadyThereSwitchedOff, .leftAloneTheirs(version: "0.6.0"),
            .leftAloneOtherVersion(version: "0.6.0"), .leftAloneUnreadable, .couldNotWrite(reason: "The disk is full."),
        ]
        for outcome in samples {
            let template: String = try XCTUnwrap(parts[outcome.contractName], outcome.contractName)
            let expected: String = template
                .replacingOccurrences(of: "{name}", with: tikz.name)
                .replacingOccurrences(of: "{pinned}", with: tikz.version)
                .replacingOccurrences(of: "{version}", with: "0.6.0")
                .replacingOccurrences(of: "{reason}", with: "The disk is full.")
            XCTAssertEqual(ObsidianFigureAddOnsTrail.words(for: ObsidianFigureAddOns.Result(addOn: tikz, outcome: outcome)), expected)
        }
        let refusals: [String: String] = try XCTUnwrap(pass["refusals"] as? [String: String])
        let refused: [ObsidianFigureAddOns.Outcome] = [.refusedListUnreadable, .refusedLink, .refusedCarriedCopy, .refusedSettingsNotSeeded]
        for outcome in refused {
            XCTAssertEqual(ObsidianFigureAddOnsTrail.refusalWords(outcome), refusals[outcome.contractName], outcome.contractName)
        }
        let example: String = try XCTUnwrap(pass["example"] as? String)
        XCTAssertEqual(
            ObsidianFigureAddOnsTrail.pass(course: "MPM2D", trigger: .openInObsidian, results: [
                ObsidianFigureAddOns.Result(addOn: tikz, outcome: .added),
                ObsidianFigureAddOns.Result(addOn: ObsidianFigureAddOns.pinned[1], outcome: .alreadyThere),
            ]),
            example
        )
    }

    /// A refusal is said once per course per run, not at every preview
    /// (plan review N4); an addition is always said.
    func testARefusalIsSaidOncePerRun() throws {
        let previous: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))
        defer { ActivityTrail.store = previous }
        let refused: [ObsidianFigureAddOns.Result] = [ObsidianFigureAddOns.Result(addOn: ObsidianFigureAddOns.pinned[0], outcome: .refusedListUnreadable)]
        ObsidianFigureAddOnsThisRun.notePass(course: "MPM2D", trigger: .afterAPreview, results: refused)
        ObsidianFigureAddOnsThisRun.notePass(course: "MPM2D", trigger: .afterAPreview, results: refused)
        ObsidianFigureAddOnsThisRun.notePass(course: "MPM2D", trigger: .openInObsidian, results: refused)
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertEqual(trail.components(separatedBy: "could not be read").count - 1, 1, trail)
    }

    // MARK: - Backups

    /// A REAL zip of a course, read back: Plantoir's add-on is left out, the
    /// teacher's own is kept, and so is the list.
    func testBackupsLeavePlantoirsAddOnsOut() async throws {
        let rules: [String: Any] = try XCTUnwrap(try ObsidianFigureAddOnsTests.rules()["backups"] as? [String: Any])
        // A folder name zip would read as wildcards (implementation review N1).
        for folderName in ["MPM2D", "MPM2D [old]"] {
        for (index, testCase) in try XCTUnwrap(rules["cases"] as? [[String: Any]]).enumerated() {
            let name: String = try XCTUnwrap(testCase["name"] as? String) + " (" + folderName + ")"
            let coursesURL: URL = rootURL.appendingPathComponent("backups-\(index)-\(folderName.count)/courses")
            let courseURL: URL = coursesURL.appendingPathComponent(folderName)
            let pluginsURL: URL = courseURL.appendingPathComponent(".obsidian/plugins")
            try FileManager.default.createDirectory(at: pluginsURL, withIntermediateDirectories: true)
            try Data("{}".utf8).write(to: courseURL.appendingPathComponent(".obsidian/app.json"))
            try Data("[]".utf8).write(to: courseURL.appendingPathComponent(".obsidian/community-plugins.json"))
            try Data("# Hi\n".utf8).write(to: courseURL.appendingPathComponent("index.md"))
            for (folder, value) in try XCTUnwrap(testCase["plugins"] as? [String: [String: Bool]]) {
                let folderURL: URL = pluginsURL.appendingPathComponent(folder)
                try FileManager.default.createDirectory(at: folderURL, withIntermediateDirectories: true)
                try Data("x".utf8).write(to: folderURL.appendingPathComponent("main.js"))
                if value["marker"] == true {
                    try Data(ObsidianFigureAddOns.markerText(version: "0.5.2").utf8).write(to: folderURL.appendingPathComponent(ObsidianFigureAddOns.markerName))
                }
            }
            let zipURL: URL = try await CourseArchiver.backingUp(
                courseDirectoryPath: courseURL.path, code: "MPM2D", coursesDirectoryPath: coursesURL.path, for: .teacherPressedBackUp
            )
            let listing: Set<String> = try ObsidianFigureAddOnsTests.zipListing(zipURL)
            for path in try XCTUnwrap(testCase["inZip"] as? [String]) {
                XCTAssertTrue(listing.contains(folderName + "/" + path), "\(name): \(path) is missing from the zip")
            }
            for path in try XCTUnwrap(testCase["notInZip"] as? [String]) {
                XCTAssertFalse(listing.contains(folderName + "/" + path), "\(name): \(path) is in the zip")
            }
        }
        }
    }

    // MARK: - Helpers

    /// What a driven route did, and what the fake world says.
    @MainActor
    final class Log {
        var opened: [String] = []
        var pluginsAtOpen: [[String]] = []
        var scans: Int = 0
        var quits: Int = 0
        var quitCloses: Bool = true
        /// Obsidian is running (hidden or not: no window is ever counted).
        var running: Bool = false
        var reopened: [[String]] = []
        var openVaults: [String] = []
        var registry: Data?
        /// Obsidian has no list of vaults at all (#742).
        var noRegistry: Bool = false
    }

    struct Driven {
        let workspace: WorkspaceModel
        let course: Course
        let settings: AppSettings
        let log: Log
    }

    /// A course with a tikz fence on a section page, and a workspace whose
    /// every door to Obsidian is a fake that writes in `log`. The trail goes
    /// to a throwaway folder.
    func drive(answer: ObsidianFigureAddOnsAnswer) throws -> Driven {
        let fixtureURL: URL = try FixtureWorkspace.materialize()
        addTeardownBlock {
            try? FileManager.default.removeItem(at: fixtureURL)
        }
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: fixtureURL.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        try Data("```tikz\n\\begin{document}\n\\end{document}\n```\n".utf8)
            .write(to: course.sectionDirectoryURL(forSection: 1).appendingPathComponent("Figures.md"))
        let previous: ProblemReportStore = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail-\(UUID().uuidString)"))
        addTeardownBlock {
            ActivityTrail.store = previous
        }

        let settings: AppSettings = AppSettings(store: TestDefaults.makeStore())
        settings.obsidianFigureAddOns = answer
        let log: Log = Log()
        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        var opening: ObsidianOpening = ObsidianOpening()
        opening.settings = settings
        opening.isInstalled = { return true }
        opening.isRunning = { return log.running }
        opening.registryData = {
            if log.noRegistry {
                return nil
            }
            if let registry = log.registry {
                return registry
            }
            return try? ObsidianFigureAddOnsTests.registry(vaults: log.openVaults, open: true)
        }
        opening.open = { folder, vault in
            log.opened.append(folder.path)
            let entries: [String] = (try? FileManager.default.contentsOfDirectory(atPath: vault.appendingPathComponent(".obsidian/plugins").path)) ?? []
            log.pluginsAtOpen.append(entries.sorted())
            return .handedOver
        }
        opening.quitAndWait = {
            log.quits += 1
            if log.quitCloses {
                log.running = false
            }
        }
        opening.reopen = { paths in
            log.reopened.append(paths)
        }
        opening.scan = { coursePath in
            await MainActor.run {
                log.scans += 1
            }
            return await ObsidianFigureAddOns.scan(courseAt: coursePath)
        }
        opening.carriedFolder = Bundle.main.resourceURL?.appendingPathComponent(ObsidianFigureAddOns.carriedFolderName)
        opening.defaultsFolder = defaultsURL()
        workspace.obsidianOpening = opening
        return Driven(workspace: workspace, course: course, settings: settings, log: log)
    }

    func makeCourse(named code: String) throws -> URL {
        // Inside a working folder's `courses`, as every teacher's course is.
        let courseURL: URL = rootURL.appendingPathComponent(UUID().uuidString)
            .appendingPathComponent("courses").appendingPathComponent(code)
        try FileManager.default.createDirectory(at: courseURL, withIntermediateDirectories: true)
        return courseURL
    }

    /// `count` pages in 20 unit folders, the last one with a functionplot
    /// fence and none with a tikz one, so a scan reads every page.
    func makePages(count: Int, named code: String) throws -> URL {
        let courseURL: URL = try makeCourse(named: code)
        let page: String = String(repeating: "A line of a lesson with `code` and [[a link]].\n", count: 60)
        for index in 0..<count {
            let folder: URL = courseURL.appendingPathComponent("Unit \(index % 20)")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try Data((page + (index == count - 1 ? "\n```functionplot\ny = x\n```\n" : "")).utf8)
                .write(to: folder.appendingPathComponent("Page \(index).md"))
        }
        return courseURL
    }

    /// The least any scan that reads the pages must cost: walk the course
    /// the way the scan walks it and read every page's bytes. Answers the
    /// bytes read, so the work cannot be left out.
    static func readEveryPage(inCourseAt courseURL: URL) -> Int {
        var bytesRead: Int = 0
        guard let walker = FileManager.default.enumerator(
            at: courseURL,
            includingPropertiesForKeys: [.isRegularFileKey],
            options: [.skipsHiddenFiles]
        ) else {
            return bytesRead
        }
        for case let fileURL as URL in walker {
            if fileURL.pathExtension.lowercased() != "md" {
                continue
            }
            if let data = try? Data(contentsOf: fileURL) {
                bytesRead += data.count
            }
        }
        return bytesRead
    }

    /// How long `readEveryPage` takes on the course, in seconds.
    static func secondsToReadEveryPage(inCourseAt courseURL: URL) -> Double {
        let started: Date = Date()
        let bytesRead: Int = ObsidianFigureAddOnsTests.readEveryPage(inCourseAt: courseURL)
        let seconds: Double = Date().timeIntervalSince(started)
        XCTAssertGreaterThan(bytesRead, 0)
        return seconds
    }

    /// How long the scan takes on the course, in seconds; it must find the
    /// one functionplot fence on the last page.
    static func secondsToScan(courseAt courseURL: URL) -> Double {
        let started: Date = Date()
        let kinds: Set<String> = ObsidianFigureAddOns.kindsUsed(inCourseAt: courseURL, among: ["tikz", "functionplot"])
        let seconds: Double = Date().timeIntervalSince(started)
        XCTAssertEqual(kinds, ["functionplot"])
        return seconds
    }

    func defaultsURL() -> URL? {
        return Bundle.main.resourceURL?.appendingPathComponent("support/obsidian_defaults/.obsidian")
    }

    func neededIDs(inCourseAt courseURL: URL) -> [String] {
        var kinds: Set<String> = []
        for addOn in ObsidianFigureAddOns.pinned {
            kinds.insert(addOn.kind)
        }
        var ids: [String] = []
        for addOn in ObsidianFigureAddOns.addOns(forKinds: ObsidianFigureAddOns.kindsUsed(inCourseAt: courseURL, among: kinds)) {
            ids.append(addOn.id)
        }
        return ids
    }

    /// Small stand-ins for the pinned add-ons — the same ids and versions,
    /// a few bytes each, pinned to their own hashes — so 22 cases do not
    /// copy 13 MB each. `mismatched` changes a file after it is pinned.
    func fakeAddOns(in folderURL: URL, mismatched: Bool) throws -> (addOns: [ObsidianFigureAddOn], carried: URL) {
        let carriedURL: URL = folderURL.appendingPathComponent("carried")
        var addOns: [ObsidianFigureAddOn] = []
        for pinned in ObsidianFigureAddOns.pinned {
            let addOnURL: URL = carriedURL.appendingPathComponent(pinned.id)
            try FileManager.default.createDirectory(at: addOnURL, withIntermediateDirectories: true)
            var files: [ObsidianFigureAddOn.CarriedFile] = []
            for file in pinned.files {
                let text: String
                if file.name == "manifest.json" {
                    text = "{\"id\":\"\(pinned.id)\",\"version\":\"\(pinned.version)\"}"
                } else {
                    text = "Plantoir's copy of \(pinned.id)/\(file.name)"
                }
                let data: Data = Data(text.utf8)
                try data.write(to: addOnURL.appendingPathComponent(file.name))
                files.append(ObsidianFigureAddOn.CarriedFile(name: file.name, bytes: data.count, sha256: ObsidianFigureAddOns.sha256(of: data)))
            }
            addOns.append(ObsidianFigureAddOn(kind: pinned.kind, id: pinned.id, name: pinned.name, version: pinned.version, files: files))
        }
        if mismatched {
            try Data("Plantoir's copy of obsidian-tikzjax/main.jz".utf8).write(to: carriedURL.appendingPathComponent("obsidian-tikzjax/main.js"))
        }
        return (addOns: addOns, carried: carriedURL)
    }

    func fakeDefaults(in folderURL: URL) throws -> URL {
        let defaultsURL: URL = folderURL.appendingPathComponent("defaults/.obsidian")
        try FileManager.default.createDirectory(at: defaultsURL, withIntermediateDirectories: true)
        try Data("{\"attachmentFolderPath\":\"Media\"}".utf8).write(to: defaultsURL.appendingPathComponent("app.json"))
        try Data("{}".utf8).write(to: defaultsURL.appendingPathComponent("appearance.json"))
        return defaultsURL
    }

    /// Builds a vault case's `before`.
    func build(before: [String: Any], course courseURL: URL, caseURL: URL) throws {
        let fileManager: FileManager = FileManager.default
        let settingsURL: URL = courseURL.appendingPathComponent(".obsidian")
        let settings: String = (before["settings"] as? String) ?? "present"
        switch settings {
        case "absent":
            break
        case "link":
            let elsewhere: URL = caseURL.appendingPathComponent("elsewhere-settings")
            try fileManager.createDirectory(at: elsewhere, withIntermediateDirectories: true)
            try Data("{}".utf8).write(to: elsewhere.appendingPathComponent("app.json"))
            try fileManager.createSymbolicLink(at: settingsURL, withDestinationURL: elsewhere)
        case "presentWithoutAppJson":
            try fileManager.createDirectory(at: settingsURL, withIntermediateDirectories: true)
        default:
            try fileManager.createDirectory(at: settingsURL, withIntermediateDirectories: true)
            try Data("{}".utf8).write(to: settingsURL.appendingPathComponent("app.json"))
        }
        let pluginsURL: URL = settingsURL.appendingPathComponent("plugins")
        if before["plugins"] as? String == "readOnly" {
            try fileManager.createDirectory(at: pluginsURL, withIntermediateDirectories: true)
            try fileManager.setAttributes([.posixPermissions: 0o555], ofItemAtPath: pluginsURL.path)
            addTeardownBlock {
                try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: pluginsURL.path)
            }
        }
        if before["plugins"] as? String == "link" {
            let elsewhere: URL = caseURL.appendingPathComponent("elsewhere-plugins")
            try fileManager.createDirectory(at: elsewhere, withIntermediateDirectories: true)
            try fileManager.createSymbolicLink(at: pluginsURL, withDestinationURL: elsewhere)
        }
        if let list = before["list"] as? String {
            try Data(list.utf8).write(to: settingsURL.appendingPathComponent("community-plugins.json"))
        }
        if let addOns = before["addOns"] as? [String: Any] {
            for (id, state) in addOns {
                let folderURL: URL = pluginsURL.appendingPathComponent(id)
                if state as? String == "file" {
                    try fileManager.createDirectory(at: pluginsURL, withIntermediateDirectories: true)
                    try Data("not a folder".utf8).write(to: folderURL)
                    continue
                }
                let described: [String: Any] = try XCTUnwrap(state as? [String: Any])
                try fileManager.createDirectory(at: folderURL, withIntermediateDirectories: true)
                try Data("the copy that was there".utf8).write(to: folderURL.appendingPathComponent("main.js"))
                if let version = described["version"] as? String {
                    try Data("{\"id\":\"\(id)\",\"version\":\"\(version)\"}".utf8).write(to: folderURL.appendingPathComponent("manifest.json"))
                } else {
                    try Data("{ not json".utf8).write(to: folderURL.appendingPathComponent("manifest.json"))
                }
                if described["marker"] as? Bool == true {
                    try Data(ObsidianFigureAddOns.markerText(version: (described["version"] as? String) ?? "0.5.2").utf8)
                        .write(to: folderURL.appendingPathComponent(ObsidianFigureAddOns.markerName))
                }
            }
        }
        for id in (before["partial"] as? [String]) ?? [] {
            let partialURL: URL = pluginsURL.appendingPathComponent(id + ObsidianFigureAddOns.partialSuffix)
            try fileManager.createDirectory(at: partialURL, withIntermediateDirectories: true)
            try Data("half".utf8).write(to: partialURL.appendingPathComponent("main.js"))
        }
    }

    /// An outcome as the contract writes it: the name, and `:<version>` for
    /// the left-alone ones.
    static func contractWords(for outcome: ObsidianFigureAddOns.Outcome) -> String {
        switch outcome {
        case .leftAloneTheirs(let version), .leftAloneOtherVersion(let version):
            return outcome.contractName + ":" + version
        default:
            return outcome.contractName
        }
    }

    /// Every file under a folder: its hash and modification date.
    static func snapshot(of folderURL: URL) -> [String: String] {
        var result: [String: String] = [:]
        let walker: FileManager.DirectoryEnumerator? = FileManager.default.enumerator(
            at: folderURL, includingPropertiesForKeys: [.contentModificationDateKey, .isRegularFileKey]
        )
        while let fileURL = walker?.nextObject() as? URL {
            let values: URLResourceValues? = try? fileURL.resourceValues(forKeys: [.contentModificationDateKey, .isRegularFileKey])
            if values?.isRegularFile != true {
                continue
            }
            let data: Data = (try? Data(contentsOf: fileURL)) ?? Data()
            let date: String = String(values?.contentModificationDate?.timeIntervalSince1970 ?? 0)
            result[fileURL.path] = ObsidianFigureAddOns.sha256(of: data) + " " + date
        }
        return result
    }

    static func registry(vaults: [String], open: Bool = false) throws -> Data {
        var entries: [String: Any] = [:]
        for (index, path) in vaults.enumerated() {
            if open {
                entries[String(format: "%016x", index + 1)] = ["path": path, "ts": 1, "open": true]
            } else {
                entries[String(format: "%016x", index + 1)] = ["path": path, "ts": 1]
            }
        }
        return try JSONSerialization.data(withJSONObject: ["vaults": entries])
    }

    static func zipListing(_ zipURL: URL) throws -> Set<String> {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/zipinfo")
        process.arguments = ["-1", zipURL.path]
        let output: Pipe = Pipe()
        process.standardOutput = output
        try process.run()
        let data: Data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        var listing: Set<String> = []
        for line in String(decoding: data, as: UTF8.self).split(separator: "\n") {
            listing.insert(String(line))
        }
        return listing
    }

    static func ourWords() -> [String: String] {
        return [
            "offerTitle": ObsidianFigureAddOnsWording.offerTitle,
            "offerMessage": ObsidianFigureAddOnsWording.offerMessage,
            "offerWhileOpen": ObsidianFigureAddOnsWording.offerWhileOpen,
            "offerWhileObsidianIsOpen": ObsidianFigureAddOnsWording.offerWhileObsidianIsOpen,
            "closesLabel": ObsidianFigureAddOnsWording.closesLabel,
            "closesValue": ObsidianFigureAddOnsWording.closesValue,
            "opensAgainLabel": ObsidianFigureAddOnsWording.opensAgainLabel,
            "opensAgainValue": ObsidianFigureAddOnsWording.opensAgainValue,
            "keptLabel": ObsidianFigureAddOnsWording.keptLabel,
            "keptValue": ObsidianFigureAddOnsWording.keptValue,
            "offerAdd": ObsidianFigureAddOnsWording.offerAdd,
            "offerNotNow": ObsidianFigureAddOnsWording.offerNotNow,
            "dontAskAgain": ObsidianFigureAddOnsWording.dontAskAgain,
            "reopenTitle": ObsidianFigureAddOnsWording.reopenTitle,
            "reopenMessage": ObsidianFigureAddOnsWording.reopenMessage,
            "reopen": ObsidianFigureAddOnsWording.reopen,
            "later": ObsidianFigureAddOnsWording.later,
            "paneTitle": ObsidianFigureAddOnsWording.paneTitle,
            "settingLabel": ObsidianFigureAddOnsWording.settingLabel,
            "settingFooter": ObsidianFigureAddOnsWording.settingFooter,
        ]
    }

    static func rules() throws -> [String: Any] {
        return try SharedRulesContractTests.section("obsidianAddOnsForFigures")
    }
}
