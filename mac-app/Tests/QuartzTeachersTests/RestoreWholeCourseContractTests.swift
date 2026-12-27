import XCTest
@testable import QuartzTeachers

/// Runs `contracts/course-management.json` → `backups.restoreWholeCourse`
/// (#909): every fault case through the real engine on the fixture the
/// contract describes, every recovery case through the rule, every refusal,
/// space, summary, disk-full and reason case, the names kept in place, and
/// every sentence. Windows runs the same cases against its own code.
final class RestoreWholeCourseContractTests: XCTestCase {

    // MARK: - Functions: the fault cases, through the engine

    /// Every `faultCases` case on a fresh fixture.
    @MainActor
    func testEveryFaultCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try RestoreWholeCourseContractTests.block()["faultCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 17, "faultCases has shrunk")
        for testCase in cases {
            try runFaultCase(testCase)
        }
    }

    @MainActor
    private func runFaultCase(_ testCase: [String: Any]) throws {
        let name: String = try XCTUnwrap(testCase["name"] as? String)
        let fault: [String: Any] = (testCase["fault"] as? [String: Any]) ?? [:]
        let fixture: WholeCourseFixture = try WholeCourseFixture(
            smallBackupNoPicturesFound: fault["smallBackupNoPicturesFound"] as? Bool ?? false,
            backupSettingsUnreadable: fault["backupSettingsUnreadable"] as? Bool ?? false
        )
        defer { fixture.tearDown() }
        if fault["noCourse"] as? Bool == true {
            try FileManager.default.removeItem(at: fixture.courseURL)
        }
        if let locked = fault["lockedAtTop"] as? String {
            XCTAssertEqual(lchflags(fixture.courseURL.appendingPathComponent(locked).path, UInt32(UF_IMMUTABLE)), 0, name)
        }
        if let readOnly = fault["readOnlyAtTop"] as? String {
            XCTAssertEqual(chmod(fixture.courseURL.appendingPathComponent(readOnly).path, 0o555), 0, name)
        }
        if fault["readOnlyCourseFolder"] as? Bool == true {
            XCTAssertEqual(chmod(fixture.courseURL.path, 0o555), 0, name)
        }
        if let lockedInside = fault["lockedInside"] as? String {
            XCTAssertEqual(lchflags(fixture.courseURL.appendingPathComponent(lockedInside).path, UInt32(UF_IMMUTABLE)), 0, name)
        }
        var deeper: [String: Data] = [:]
        for path in (fault["deeperLeftOut"] as? [String]) ?? [] {
            try WholeCourseFixture.write("deeper: \(path)\n", to: fixture.courseURL.appendingPathComponent(path))
            deeper[path] = Data("deeper: \(path)\n".utf8)
        }
        var hold: RestoreSwap.CourseHold = RestoreSwap.CourseHold.notHeld
        if fault["heldByAnotherRestore"] as? Bool == true {
            hold = RestoreSwap.holdTheCourse("ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL)
            XCTAssertNotEqual(hold, RestoreSwap.CourseHold.notHeld, name)
        }
        defer { RestoreSwap.letGo(hold) }
        var live: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        if !deeper.isEmpty {
            // What the course should be is the backup's; the deeper items are
            // judged by keptIn below.
            for path in deeper.keys {
                live[path] = nil
            }
        }

        var moves: [String] = []
        let hooks: RestoreSwap.Hooks = fixture.hooks(
            failForward: fault["failForward"] as? Int,
            failBack: fault["failBack"] as? Int,
            intruder: fault["intruder"] as? String,
            seen: { (move: String) in
                moves.append(move)
            }
        )
        // As the door runs it: the course archived first, when there is one
        // (with no archive over a folder that is there, the engine keeps the
        // old copy whole: keptFolders).
        var archive: (url: URL, began: Date)? = nil
        if RestoreSwap.itemExists(at: fixture.courseURL) {
            archive = try fixture.archiveTheCourse()
        }
        var thrown: Error?
        do {
            try WholeCourseRestore.restore(
                fromZipAt: fixture.zipURL,
                courseCode: "ICS3U",
                coursesDirectoryURL: fixture.coursesDirectoryURL,
                archiveURL: archive?.url,
                archiveBegan: archive?.began,
                beforeTheSwap: { (_: URL) throws in
                    if fault["refusedBeforeTheSwap"] as? Bool == true {
                        throw CourseRestorer.Problem.refused("REFUSED BEFORE THE SWAP")
                    }
                },
                hooks: hooks
            )
        } catch {
            thrown = error
        }

        if let expectMoves = testCase["expectMoves"] as? [String] {
            XCTAssertEqual(moves, expectMoves, name)
        }
        if fault["readOnlyCourseFolder"] as? Bool == true {
            XCTAssertEqual(chmod(fixture.courseURL.path, 0o755), 0, name)
        }
        let now: [String: Data] = try WholeCourseFixture.snapshot(of: fixture.courseURL)
        if let settingsInTheCourse = testCase["settingsInTheCourse"] as? Bool {
            // The implementation review's I1: a course that is a mix never
            // has its settings, so nothing builds or deploys it.
            XCTAssertEqual(
                RestoreSwap.itemExists(at: fixture.courseURL.appendingPathComponent("course_config.json")),
                settingsInTheCourse, "\(name): the course's settings"
            )
        }
        let expectedCourse: String = try XCTUnwrap(testCase["course"] as? String, name)
        switch expectedCourse {
        case "asItWas":
            XCTAssertEqual(now, live, "\(name): the course is not as it was")
        case "theBackup":
            XCTAssertEqual(now, fixture.backupWithWhatIsKeptInPlace(liveGit: live[".git/HEAD"]), "\(name): the course is not the backup's")
        case "mix":
            XCTAssertNotEqual(now, live, name)
            XCTAssertNotEqual(now, fixture.backupWithWhatIsKeptInPlace(liveGit: live[".git/HEAD"]), name)
            // Nothing lost: every original is in the course or kept.
            let kept: [String: Data] = try fixture.everythingKept()
            for (path, bytes) in live where now[path] != bytes && kept[path] != bytes {
                XCTFail("\(name): \(path) is in neither the course nor the kept folder")
            }
        default:
            XCTFail("\(name): unknown course \(expectedCourse)")
        }
        XCTAssertEqual(fixture.somethingWasKept(), try XCTUnwrap(testCase["kept"] as? Bool, name), "\(name): kept")
        if testCase["keptIn"] as? String == "notInTheArchive" {
            XCTAssertEqual(try fixture.keptIn(folderStartingWith: RestoreSwap.notInTheArchiveName("ICS3U") + " "), deeper, "\(name): keptIn")
        }
        let staging: String = try XCTUnwrap(testCase["staging"] as? String, name)
        XCTAssertEqual(fixture.leftInRestoring() == 0, staging == "removed", "\(name): staging")

        let says: String? = testCase["says"] as? String
        guard let says else {
            XCTAssertNil(thrown, "\(name): \(String(describing: thrown))")
            return
        }
        let said: String = try XCTUnwrap(thrown, "\(name): nothing was said").localizedDescription
        switch says {
        case "leftAsItWas":
            XCTAssertTrue(said.hasPrefix("ICS3U was left as it was, because the restore could not finish: "), "\(name): \(said)")
            XCTAssertFalse(RestoreSwap.mentionsStaging(said), "\(name): a staging path was shown: \(said)")
        case "leftAsItWas+newcomersKept":
            XCTAssertTrue(said.hasPrefix("ICS3U was left as it was, because the restore could not finish: "), "\(name): \(said)")
            XCTAssertTrue(said.contains("Files made in ICS3U while the restore was unfinished are in the folder \"courses/_backups/ICS3U/ICS3U made while a restore was unfinished "), "\(name): \(said)")
        case "leftAsItWasLocked":
            let lockedName: String = try XCTUnwrap(testCase["lockedName"] as? String, name)
            XCTAssertEqual(
                said,
                RestoreWholeCourseWording.leftAsItWasLocked(course: "ICS3U", name: lockedName) + " " + RestoreWholeCourseWording.unlockIt,
                name
            )
        case "leftAsItWasFolderLocked":
            XCTAssertEqual(
                said,
                RestoreWholeCourseWording.leftAsItWasFolderLocked(course: "ICS3U") + " " + RestoreWholeCourseWording.unlockIt,
                name
            )
        case "stoppedPartWay":
            XCTAssertTrue(said.hasPrefix("The restore of ICS3U stopped part way"), "\(name): \(said)")
            XCTAssertFalse(said.contains(RestoreWholeCourseWording.notInTheSidebar(course: "ICS3U")), name)
        case "stoppedPartWay+notInTheSidebar":
            XCTAssertTrue(said.hasPrefix("The restore of ICS3U stopped part way"), "\(name): \(said)")
            XCTAssertTrue(
                said.contains(
                    RestoreWholeCourseWording.notInTheSidebar(course: "ICS3U") + " "
                    + RestoreWholeCourseWording.restoreAgainToPutItRight(course: "ICS3U")
                ),
                "\(name): \(said)"
            )
        case "backups.sharedMedia mediaNotPutBack":
            XCTAssertEqual(said, SharedMediaStore.Problem.mediaNotPutBack(fixture.zipURL.lastPathComponent).localizedDescription, name)
        case "backupSettingsUnreadable":
            XCTAssertEqual(said, RestoreWholeCourseWording.backupSettingsUnreadable(course: "ICS3U"), name)
        case "the refusal":
            XCTAssertEqual(said, "REFUSED BEFORE THE SWAP", name)
        case "anotherRestoreUnderWay":
            XCTAssertEqual(said, RestoreWholeCourseWording.anotherRestoreUnderWay(course: "ICS3U"), name)
        default:
            XCTFail("\(name): unknown says \(says)")
        }
        // A stop writes the stopped-part-way line; a restore left as it was
        // writes the left-as-it-was line (the implementation review's I4); a
        // refusal is noted by the door that refused, which knows which one.
        let stoppedLine: String = "a whole-course restore stopped part way and could not move every file back"
        let leftLine: String = "a whole-course restore from \(fixture.zipURL.lastPathComponent) did not go ahead, and the course was left as it was: "
        let trail: String? = testCase["trail"] as? String
        XCTAssertEqual(fixture.trailText().contains(stoppedLine), trail == "course restore stopped part way", "\(name): trail")
        XCTAssertEqual(fixture.trailText().contains(leftLine), trail == "course restore left as it was", "\(name): trail")
        for line in fixture.trailText().components(separatedBy: "\n") where line.contains("a whole-course restore") {
            XCTAssertEqual(LogRedactor.redacting(line), line, "\(name): the trail line passes the redactor unchanged")
        }
    }

    // MARK: - Functions: what the archive holds (round four)

    /// Every `keptFolders.notInTheArchiveCases` case: faultFixture's course,
    /// the act, the archive made as `CourseArchiver` makes it, the restore,
    /// and exactly the paths the case names found in the kept folder.
    @MainActor
    func testEveryNotInTheArchiveCase() throws {
        let kept: [String: Any] = try XCTUnwrap(try RestoreWholeCourseContractTests.block()["keptFolders"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(kept["notInTheArchiveCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 11, "notInTheArchiveCases has shrunk")
        XCTAssertEqual(kept["leftOutNamesMadeAgain"] as? [String], RestoreSwap.leftOutNamesMadeAgain)
        for testCase in cases {
            try runNotInTheArchiveCase(testCase)
        }
    }

    @MainActor
    private func runNotInTheArchiveCase(_ testCase: [String: Any]) throws {
        let name: String = try XCTUnwrap(testCase["name"] as? String)
        let act: String = try XCTUnwrap(testCase["act"] as? String, name)
        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let course: URL = fixture.courseURL
        var everyFile: [String: Data] = try WholeCourseFixture.snapshot(of: course)
        everyFile[".git/HEAD"] = nil
        let outside: URL = fixture.rootURL.appendingPathComponent("Downloads")
        func oldDated(_ text: String, before moment: Date) throws -> URL {
            let source: URL = outside.appendingPathComponent(UUID().uuidString)
            try WholeCourseFixture.write(text, to: source)
            let hourBefore: Date = moment.addingTimeInterval(-3_600)
            try FileManager.default.setAttributes([.modificationDate: hourBefore, .creationDate: hourBefore], ofItemAtPath: source.path)
            return source
        }
        func moveIn(_ source: URL, to inside: String) throws {
            let destination: URL = course.appendingPathComponent(inside)
            try FileManager.default.createDirectory(at: destination.deletingLastPathComponent(), withIntermediateDirectories: true)
            XCTAssertEqual(rename(source.path, destination.path), 0, "\(name): \(inside)")
        }
        // Acts BEFORE the archive.
        switch act {
        case "deeperLeftOutName":
            try WholeCourseFixture.write("ref: refs/heads/sample\n", to: course.appendingPathComponent("section1/Sample App/.git/HEAD"))
        case "deeperMadeAgainName":
            try WholeCourseFixture.write("finder\n", to: course.appendingPathComponent("section1/.DS_Store"))
        case "addOnLeftOutOnPurpose":
            let addOn: URL = course.appendingPathComponent(".obsidian/plugins/tikzjax")
            try WholeCourseFixture.write("add-on\n", to: addOn.appendingPathComponent("main.js"))
            try WholeCourseFixture.write("marker\n", to: addOn.appendingPathComponent(ObsidianFigureAddOns.markerName))
        case "hiddenEditedAfterTheArchive":
            try WholeCourseFixture.write("{\"days\": 4}\n", to: course.appendingPathComponent(".internal/timetable/section1.json"))
        default:
            break
        }
        let archive: (url: URL, began: Date) = try fixture.archiveTheCourse()
        // Acts AFTER the archive.
        switch act {
        case "nothing", "deeperLeftOutName", "deeperMadeAgainName", "addOnLeftOutOnPurpose":
            break
        case "editInPlaceAfterTheArchive":
            try WholeCourseFixture.write("LIVE concept, edited after the archive\n", to: course.appendingPathComponent("Concepts/Unit 1/Concept 1.md"))
        case "movedInWithOldDates":
            try moveIn(try oldDated("moved in\n", before: archive.began), to: "Concepts/Dropped.md")
        case "folderMovedInWithOldDates":
            let folder: URL = outside.appendingPathComponent("Unit 9")
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            for index in 1...2 {
                let page: URL = try oldDated("lesson \(index)\n", before: archive.began)
                XCTAssertEqual(rename(page.path, folder.appendingPathComponent("Lesson \(index).md").path), 0, name)
            }
            try moveIn(folder, to: "section1/Unit 9")
        case "movedToTheTopWithOldDates":
            try moveIn(try oldDated("a handout\n", before: archive.began), to: "Handout.md")
        case "replacedBySameSizeWithOldDates":
            try moveIn(try oldDated("XXXX front page\n", before: archive.began), to: "index.md")
        case "hiddenEditedAfterTheArchive":
            try WholeCourseFixture.write("{\"days\": 5}\n", to: course.appendingPathComponent(".internal/timetable/section1.json"))
        case "archiveUnreadable":
            try Data("not a zip".utf8).write(to: archive.url)
        default:
            XCTFail("\(name): unknown act \(act)")
        }
        let before: [String: Data] = try WholeCourseFixture.snapshot(of: course)

        try WholeCourseRestore.restore(
            fromZipAt: fixture.zipURL, courseCode: "ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL,
            archiveURL: archive.url, archiveBegan: archive.began
        )

        let found: [String: Data] = try fixture.keptIn(folderStartingWith: RestoreSwap.notInTheArchiveName("ICS3U") + " ")
        if testCase["kept"] as? String == "everyFile" {
            XCTAssertEqual(found, everyFile, name)
            return
        }
        let paths: [String] = try XCTUnwrap(testCase["kept"] as? [String], name)
        var expected: [String: Data] = [:]
        for path in paths {
            expected[path] = before[path]
        }
        XCTAssertEqual(found, expected, name)
    }

    // MARK: - Functions: the rule and the pure cases

    /// Every `recoveryCases` case through `RestoreSettleRule.decide`.
    func testEveryRecoveryCase() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let cases: [[String: Any]] = try XCTUnwrap(block["recoveryCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 13, "recoveryCases has shrunk")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let facts: [String: Any] = try XCTUnwrap(testCase["facts"] as? [String: Any], name)
            var phase: RestoreSwap.Phase? = nil
            if let phaseName = facts["phase"] as? String {
                phase = try XCTUnwrap(RestoreSwap.Phase(rawValue: phaseName), name)
            }
            let decided: (action: RestoreSettleRule.Action, says: RestoreSettleRule.Saying?) = RestoreSettleRule.decide(
                RestoreSettleRule.Facts(
                    hasRecord: try XCTUnwrap(facts["hasRecord"] as? Bool, name),
                    phase: phase,
                    ownerIsAlive: try XCTUnwrap(facts["ownerIsAlive"] as? Bool, name),
                    claimedByALiveSettler: try XCTUnwrap(facts["claimedByALiveSettler"] as? Bool, name),
                    writtenHere: try XCTUnwrap(facts["writtenHere"] as? Bool, name),
                    ageSeconds: try XCTUnwrap(facts["ageSeconds"] as? Double, name),
                    holdsOnlyAnUnpack: try XCTUnwrap(facts["holdsOnlyAnUnpack"] as? Bool, name),
                    anOriginalIsAtNeitherEnd: try XCTUnwrap(facts["anOriginalIsAtNeitherEnd"] as? Bool, name)
                )
            )
            XCTAssertEqual(decided.action.rawValue, try XCTUnwrap(testCase["action"] as? String, name), name)
            XCTAssertEqual(decided.says?.rawValue, testCase["says"] as? String, name)
        }
        let waits: [String: Any] = try XCTUnwrap(block["recoveryWaits"] as? [String: Any])
        XCTAssertEqual(RestoreSettleRule.unrecordedWaitSeconds, waits["unrecordedSeconds"] as? Double)
        XCTAssertEqual(RestoreSettleRule.anotherComputersWaitSeconds, waits["anotherComputersSeconds"] as? Double)
    }

    /// Every `refusalCases` case through `WholeCourseRestore.refusal`.
    @MainActor
    func testEveryRefusalCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try RestoreWholeCourseContractTests.block()["refusalCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 8, "refusalCases has shrunk")
        var renameCases: Int = 0
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let facts: [String: Any] = try XCTUnwrap(testCase["facts"] as? [String: Any], name)
            var given: WholeCourseRestore.RefusalFacts = WholeCourseRestore.RefusalFacts()
            // Missing is false: the clause now holds on both platforms (Windows since W8b-19a2).
            given.folderRenameUnderWay = facts["folderRenameUnderWay"] as? Bool ?? false
            if given.folderRenameUnderWay {
                renameCases += 1
            }
            given.busyHere = try XCTUnwrap(facts["busyHere"] as? Bool, name)
            given.revisingAssistant = facts["revisingAssistant"] as? String
            given.unsettledRestore = try XCTUnwrap(facts["unsettledRestore"] as? Bool, name)
            given.earlierRestoreLeftOver = facts["earlierRestoreLeftOver"] as? Bool ?? false
            given.buildingElsewhere = try XCTUnwrap(facts["buildingElsewhere"] as? Bool, name)
            XCTAssertEqual(WholeCourseRestore.refusal(given)?.rawValue, testCase["refusal"] as? String, name)
        }
        XCTAssertGreaterThanOrEqual(renameCases, 1, "the rename's case is read (#909)")
        // The sentences each refusal says are the ones the contract names.
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: .folderRenameUnderWay, courseCode: "ICS3U", assistant: nil),
            CourseActivity.folderRenameIsUnderWay(course: "ICS3U")
        )
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: .courseIsBeingBuiltElsewhere, courseCode: "ICS3U", assistant: nil),
            AssistWording.courseIsBeingBuiltElsewhere(course: "ICS3U")
        )
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: .claudeIsRevisingTheCourseRestore, courseCode: "ICS3U", assistant: "Claude"),
            AssistWording.sessionIsRevisingTheCourse(course: "ICS3U", then: "restore", assistant: "Claude")
        )
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: .anotherRestoreUnderWay, courseCode: "ICS3U", assistant: nil),
            RestoreWholeCourseWording.anotherRestoreUnderWay(course: "ICS3U")
        )
        XCTAssertEqual(
            WholeCourseRestore.sentence(for: .anEarlierRestoreDidNotFinish, courseCode: "ICS3U", assistant: nil),
            RestoreWholeCourseWording.earlierRestoreNotTidied(course: "ICS3U")
        )
    }

    /// Every `spaceCases`, `summaryCases`, `diskFullCases` and `reasonCases`
    /// case.
    func testTheSpaceSummaryDiskFullAndReasonCases() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        for testCase in try XCTUnwrap(block["spaceCases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            var courseBytes: Int64? = nil
            if let bytes = testCase["courseBytes"] as? Int {
                courseBytes = Int64(bytes)
            }
            let shortfall: Int64? = WholeCourseRestore.shortfall(
                courseBytes: courseBytes,
                unpackedBytes: Int64(try XCTUnwrap(testCase["unpackedBytes"] as? Int, name)),
                free: Int64(try XCTUnwrap(testCase["free"] as? Int, name))
            )
            var expected: Int64? = nil
            if let bytes = testCase["shortfall"] as? Int {
                expected = Int64(bytes)
            }
            XCTAssertEqual(shortfall, expected, name)
        }
        for testCase in try XCTUnwrap(block["summaryCases"] as? [[String: Any]]) {
            let summary: String = try XCTUnwrap(testCase["summary"] as? String)
            var expected: Int64? = nil
            if let bytes = testCase["bytes"] as? Int {
                expected = Int64(bytes)
            }
            XCTAssertEqual(WholeCourseRestore.uncompressedSize(inSummary: summary), expected, summary)
        }
        for testCase in try XCTUnwrap(block["diskFullCases"] as? [[String: Any]]) {
            let message: String = try XCTUnwrap(testCase["message"] as? String)
            XCTAssertEqual(RestoreSwap.saysTheDiskIsFull(message), try XCTUnwrap(testCase["diskFull"] as? Bool), message)
        }
        for testCase in try XCTUnwrap(block["reasonCases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let given: [String: Any] = try XCTUnwrap(testCase["error"] as? [String: Any], name)
            // 785b-6b: the unpacker's own words name the backup's file, so
            // the reason is a fixed one, never theirs.
            if let unpackerSaid = given["unpacker"] as? String {
                let reason: String = try XCTUnwrap(testCase["reason"] as? String, name)
                XCTAssertEqual(RestoreSwap.reasonWhenTheUnpackerFails, reason, name)
                XCTAssertFalse(reason.contains("/"), name)
                XCTAssertTrue(unpackerSaid.contains("_backups"), "the row shows words that name a backup's file")
                continue
            }
            var error: Error = NSError(domain: "test", code: 0)
            if let code = given["posix"] as? Int {
                error = NSError(domain: NSCocoaErrorDomain, code: NSFileWriteNoPermissionError, userInfo: [
                    NSUnderlyingErrorKey: NSError(domain: NSPOSIXErrorDomain, code: code)
                ])
            } else if let message = given["message"] as? String {
                error = NSError(domain: "test", code: 1, userInfo: [NSLocalizedDescriptionKey: message])
            }
            XCTAssertEqual(RestoreSwap.reasonWithoutStagingPaths(error), testCase["reason"] as? String, name)
        }
    }

    /// The names kept in place are the contract's, and every one of them is
    /// a name backups leave out.
    @MainActor
    func testTheNamesKeptInPlaceAreTheContracts() throws {
        let listed: [String] = try XCTUnwrap(try RestoreWholeCourseContractTests.block()["keptInPlace"] as? [String])
        XCTAssertEqual(WholeCourseRestore.keptInPlace, listed)
        for name in listed {
            XCTAssertTrue(CourseArchiver.excludedFromArchives.contains(name), name)
        }
        XCTAssertFalse(listed.contains(BuildOutputLocation.linkName), "the built site's link goes with the old copy")
    }

    /// `keptFolders`: the four names are the engine's, the deeper names
    /// kept are names backups leave out, and a kept folder follows the
    /// one-section restore's rule: never read as a backup or an archive,
    /// never pruned (the fix review's I-b).
    @MainActor
    func testTheKeptFoldersAreTheContractsAndAreNeverPruned() throws {
        let kept: [String: Any] = try XCTUnwrap(try RestoreWholeCourseContractTests.block()["keptFolders"] as? [String: Any])
        let names: [String: String] = try XCTUnwrap(kept["names"] as? [String: String])
        func named(_ key: String) throws -> String {
            return try XCTUnwrap(names[key], key).replacingOccurrences(of: "<CODE>", with: "ICS3U")
        }
        XCTAssertEqual(RestoreSwap.stoppedRestoreName("ICS3U"), try named("stoppedPartWay"))
        XCTAssertEqual(RestoreSwap.newcomersKeptName("ICS3U"), try named("newcomers"))
        XCTAssertEqual(RestoreSwap.keptBeforeRestoringAgainName("ICS3U"), try named("keptWhatWasReplaced"))
        XCTAssertEqual(RestoreSwap.notInTheArchiveName("ICS3U"), try named("notInTheArchive"))
        XCTAssertFalse(
            RestoreSwap.keptBeforeRestoringAgainName("ICS3U").hasPrefix(RestoreSwap.stoppedRestoreName("ICS3U")),
            "a teacher can tell the two apart by their names"
        )
        let deeper: [String] = try XCTUnwrap(kept["leftOutNamesKeptAtAnyDepth"] as? [String])
        XCTAssertEqual(RestoreSwap.leftOutNamesKeptAtAnyDepth, deeper)
        for name in deeper {
            XCTAssertTrue(CourseArchiver.excludedFromArchives.contains(name), name)
        }

        let fixture: WholeCourseFixture = try WholeCourseFixture()
        defer { fixture.tearDown() }
        let shelf: URL = fixture.coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        var folders: [URL] = []
        for key in ["stoppedPartWay", "newcomers", "keptWhatWasReplaced", "notInTheArchive"] {
            let folder: URL = shelf.appendingPathComponent(try named(key) + " 2020-01-01_000000")
            try WholeCourseFixture.write("kept\n", to: folder.appendingPathComponent("index.md"))
            folders.append(folder)
            XCTAssertNil(BackupItem.from(fileURL: folder, courseCode: "ICS3U"), key)
            XCTAssertNil(ArchivedItem.from(fileURL: folder, courseCode: "ICS3U"), key)
        }
        CourseArchiver.pruneBackups(forCourseCode: "ICS3U", coursesDirectoryURL: fixture.coursesDirectoryURL)
        for folder in folders {
            XCTAssertTrue(RestoreSwap.itemExists(at: folder.appendingPathComponent("index.md")), folder.lastPathComponent)
        }
    }

    /// Every sentence equals the contract's template, filled with the same
    /// values.
    func testEverySentenceIsTheContractsTemplate() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        // The per-platform words, as deployTokens.placeholders carries
        // {deployingSettings} (the implementation review's I6).
        let placeholders: [String: Any] = try XCTUnwrap(block["placeholders"] as? [String: Any])
        let unlockWords: [String: String] = try XCTUnwrap(placeholders["unlockInTheFileManager"] as? [String: String])
        XCTAssertEqual(unlockWords["mac"], RestoreWholeCourseWording.unlockInTheFileManagerOnThisPlatform)
        XCTAssertNotNil(unlockWords["windows"], "Windows has its own words")
        XCTAssertEqual(wording["unlockIt"] as? String, RestoreWholeCourseWording.unlockItTemplate)
        XCTAssertTrue(RestoreWholeCourseWording.unlockItTemplate.contains(RestoreWholeCourseWording.unlockInTheFileManagerPlaceholder))
        XCTAssertFalse(RestoreWholeCourseWording.unlockIt.contains(RestoreWholeCourseWording.unlockInTheFileManagerPlaceholder))
        let keptAt: String = "courses/_backups/ICS3U/ICS3U before a restore 2026-11-14_031500"
        func filled(_ key: String, reason: String = "", name: String = "", size: String = "") throws -> String {
            let template: String = try XCTUnwrap(wording[key] as? String, key)
            return template
                .replacingOccurrences(of: "{CODE}", with: "ICS3U")
                .replacingOccurrences(of: "{REASON}", with: reason)
                .replacingOccurrences(of: "{NAME}", with: name)
                .replacingOccurrences(of: "{SIZE}", with: size)
                .replacingOccurrences(of: "{KEPT}", with: keptAt)
                .replacingOccurrences(of: "{unlockInTheFileManager}", with: unlockWords["mac"] ?? "")
        }
        XCTAssertEqual(RestoreWholeCourseWording.leftAsItWas(course: "ICS3U", reason: "disk full"), try filled("leftAsItWas", reason: "disk full"))
        XCTAssertEqual(RestoreWholeCourseWording.leftAsItWasLocked(course: "ICS3U", name: "index.md"), try filled("leftAsItWasLocked", name: "index.md"))
        XCTAssertEqual(RestoreWholeCourseWording.unlockIt, try filled("unlockIt"))
        XCTAssertEqual(RestoreWholeCourseWording.leftAsItWasFolderLocked(course: "ICS3U"), try filled("leftAsItWasFolderLocked"))
        XCTAssertEqual(RestoreWholeCourseWording.restoreAgainToPutItRight(course: "ICS3U"), try filled("restoreAgainToPutItRight"))
        XCTAssertEqual(RestoreWholeCourseWording.didNotFinishFromArchived(course: "ICS3U"), try filled("didNotFinishFromArchived"))
        XCTAssertEqual(RestoreWholeCourseWording.earlierRestoreNotTidiedTitle(course: "ICS3U"), try filled("earlierRestoreNotTidiedTitle"))
        XCTAssertEqual(RestoreWholeCourseWording.earlierRestoreNotTidied(course: "ICS3U"), try filled("earlierRestoreNotTidied"))
        XCTAssertEqual(RestoreWholeCourseWording.doneButton, try filled("doneButton"))
        XCTAssertEqual(RestoreWholeCourseWording.folderInTheWayTitle(course: "ICS3U"), try filled("folderInTheWayTitle"))
        XCTAssertEqual(RestoreWholeCourseWording.folderInTheWay(course: "ICS3U"), try filled("folderInTheWay"))
        XCTAssertEqual(RestoreWholeCourseWording.sectionNeedsItsCourse(course: "ICS3U"), try filled("sectionNeedsItsCourse"))
        // Russell's ruling 269.1, word for word.
        XCTAssertEqual(
            RestoreWholeCourseWording.restoreTheCourseForThisSection(course: "ICS3U"), try filled("restoreTheCourseForThisSection")
        )
        XCTAssertEqual(RestoreWholeCourseWording.unfinishedOnAnotherComputer(course: "ICS3U"), try filled("unfinishedOnAnotherComputer"))
        XCTAssertEqual(RestoreWholeCourseWording.leftAsItWasInUse(course: "ICS3U", name: "index.md"), try filled("leftAsItWasInUse", name: "index.md"))
        // #873 R5m, Russell's ruling 5 of 2026-12-07 and his answer to the
        // brief's question 1: the safety copy refused because a file is open
        // in another program, letter for letter.
        XCTAssertEqual(RestoreWholeCourseWording.notRestoredTitle(course: "ICS3U"), try filled("notRestoredTitle"))
        XCTAssertEqual(RestoreWholeCourseWording.safetyCopyBlockedByAnOpenFile(course: "ICS3U", name: "notes.md"), try filled("safetyCopyBlockedByAnOpenFile", name: "notes.md"))
        XCTAssertEqual(RestoreWholeCourseWording.tryAgainButton, try filled("tryAgainButton"))
        XCTAssertEqual(RestoreWholeCourseWording.notEnoughSpace(course: "ICS3U", size: "1.2 GB"), try filled("notEnoughSpace", size: "1.2 GB"))
        XCTAssertEqual(RestoreWholeCourseWording.ranOutOfSpace(course: "ICS3U"), try filled("ranOutOfSpace"))
        XCTAssertEqual(RestoreWholeCourseWording.stoppedPartWay(course: "ICS3U", keptAt: keptAt), try filled("stoppedPartWay"))
        XCTAssertEqual(RestoreWholeCourseWording.stoppedPartWayNothingToOpen(course: "ICS3U"), try filled("stoppedPartWayNothingToOpen"))
        XCTAssertEqual(RestoreWholeCourseWording.notInTheSidebar(course: "ICS3U"), try filled("notInTheSidebar"))
        XCTAssertEqual(RestoreWholeCourseWording.didNotFinishTitle, try filled("didNotFinishTitle"))
        XCTAssertEqual(RestoreWholeCourseWording.didNotFinish(course: "ICS3U"), try filled("didNotFinish"))
        // #873 R1m, Russell's ruling 1: the likely cause, letter for letter.
        XCTAssertEqual(RestoreWholeCourseWording.didNotFinishCause, try filled("didNotFinishCause"))
        XCTAssertEqual(RestoreWholeCourseWording.newcomersKept(course: "ICS3U", keptAt: keptAt), try filled("newcomersKept"))
        // #873 R2m, Russell's ruling 2 and his answers to its two questions:
        // the approved words, the course's code for ABC, no path.
        XCTAssertEqual(RestoreWholeCourseWording.setAsideFilesKept(course: "ICS3U"), try filled("setAsideFilesKept"))
        XCTAssertEqual(RestoreWholeCourseWording.setAsideFilesKeptCourseUnknown, try filled("setAsideFilesKeptCourseUnknown"))
        XCTAssertEqual(
            RestoreWholeCourseWording.setAsideFilesKeptBeforeARestore(course: "ICS3U"), try filled("setAsideFilesKeptBeforeARestore")
        )
        for key in ["setAsideFilesKept", "setAsideFilesKeptCourseUnknown", "setAsideFilesKeptBeforeARestore"] {
            let template: String = try XCTUnwrap(wording[key] as? String, key)
            XCTAssertFalse(template.contains("{KEPT}"), "\(key) names no path")
        }
        XCTAssertEqual(RestoreWholeCourseWording.anotherRestoreUnderWay(course: "ICS3U"), try filled("anotherRestoreUnderWay"))
        XCTAssertEqual(RestoreWholeCourseWording.restoredTitle(course: "ICS3U"), try filled("restoredTitle"))
        XCTAssertEqual(RestoreWholeCourseWording.keptWhatWasInTheFolder(course: "ICS3U", keptAt: keptAt), try filled("keptWhatWasInTheFolder"))
        XCTAssertEqual(
            RestoreWholeCourseWording.keptWhatTheArchiveMayNotHold(course: "ICS3U", keptAt: keptAt), try filled("keptWhatTheArchiveMayNotHold")
        )
        XCTAssertEqual(RestoreWholeCourseWording.confirmMessage(course: "ICS3U"), try filled("confirmMessage"))
        // #785 pm-3: a restore that could not find some pictures shows them
        // in a dialog of their own, as rows of a table, never in a sentence.
        // The two sentences that named them are retired.
        XCTAssertEqual(RestoreWholeCourseWording.picturesMissingTitle, try filled("picturesMissingTitle"))
        XCTAssertEqual(RestoreWholeCourseWording.picturesMissing, try filled("picturesMissing"))
        XCTAssertEqual(RestoreWholeCourseWording.picturesMissingColumn, try filled("picturesMissingColumn"))
        XCTAssertEqual(RestoreWholeCourseWording.copyListButton, try filled("copyListButton"))
        XCTAssertNil(wording["picturesNotPutBack"], "retired by #785 pm-3: no sentence names a picture")
        XCTAssertNil(wording["onePictureNotPutBack"], "retired by #785 pm-3: no sentence names a picture")
        let paragraphs: [String] = RestoreWholeCourseWording.picturesMissing.components(separatedBy: "\n\n")
        XCTAssertEqual(paragraphs.count, 2, "the message is two paragraphs")
        // " store" with its space: "Restore from Backup..." is the menu's name.
        for word in [" store", "shared", "checksum", "sweep"] {
            XCTAssertFalse(RestoreWholeCourseWording.picturesMissing.lowercased().contains(word), "THE MODEL line 4: no \(word)")
        }

        // The joins, as wording.joins says.
        XCTAssertEqual(
            CourseRestorer.Problem.courseRestoreStoppedPartWay("ICS3U", keptAt: keptAt, archived: true, settingsAreBack: false).localizedDescription,
            try filled("stoppedPartWay") + " " + filled("notInTheSidebar") + " " + filled("restoreAgainToPutItRight")
                + " " + OneSectionRestoreWording.stoppedPartWayArchived
        )
        XCTAssertEqual(
            CourseRestorer.Problem.courseRestoreStoppedPartWay("ICS3U", keptAt: nil, archived: false, settingsAreBack: true).localizedDescription,
            try filled("stoppedPartWayNothingToOpen")
        )
        XCTAssertEqual(
            CourseRestorer.Problem.courseLeftAsItWasLocked("ICS3U", "index.md").localizedDescription,
            try filled("leftAsItWasLocked", name: "index.md") + " " + filled("unlockIt")
        )
        XCTAssertEqual(
            CourseRestorer.Problem.courseFolderLocked("ICS3U").localizedDescription,
            try filled("leftAsItWasFolderLocked") + " " + filled("unlockIt")
        )
        XCTAssertEqual(
            CourseRestorer.Problem.courseLeftAsItWas("ICS3U", "disk full", newcomersKeptAt: keptAt).localizedDescription,
            try filled("leftAsItWas", reason: "disk full") + " " + filled("newcomersKept")
        )
        XCTAssertEqual(
            CourseRestorer.Problem.notEnoughSpace("ICS3U", 1_200_000_000).localizedDescription,
            try filled("notEnoughSpace", size: WholeCourseRestore.sizeText(1_200_000_000))
        )
    }

    // MARK: - Functions: the set-aside alert's button (#873 R3m, rulings 3 and 8)

    /// The button's title is the contract's, letter for letter, and is the
    /// working-folder path bar's reveal action's words on each platform:
    /// the same words and the same act as every Show in Finder in the app.
    @MainActor
    func testShowSetAsideFolderButtonIsTheRevealActionsWords() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        XCTAssertEqual(wording["showSetAsideFolderButton"] as? String, RestoreWholeCourseWording.showSetAsideFolderButton)
        XCTAssertEqual(RestoreWholeCourseWording.showSetAsideFolderButton, "Show in Finder")
        let pathBar: [String: Any] = try SharedRulesContractTests.section("workingFolderPathBar")
        let actions: [[String: Any]] = try XCTUnwrap(pathBar["actions"] as? [[String: Any]])
        var reveal: [String: Any]? = nil
        for action in actions where action["action"] as? String == "reveal" {
            reveal = action
        }
        let revealAction: [String: Any] = try XCTUnwrap(reveal, "workingFolderPathBar has a reveal action")
        XCTAssertEqual(wording["showSetAsideFolderButton"] as? String, revealAction["macLabel"] as? String)
        XCTAssertEqual(wording["showSetAsideFolderButtonOnWindows"] as? String, revealAction["windowsLabel"] as? String)
        XCTAssertNotNil(wording["showSetAsideFolderButtonOnWindows"] as? String, "Windows has its own words")
    }

    // MARK: - Functions: another computer's restore, and Check Again (#873 R10m, ruling 10)

    /// Russell's sentence of 2026-12-07 (ruling 10), letter for letter, is
    /// the contract's and the Swift copy's; it says no likely cause.
    @MainActor
    func testUnfinishedOnAnotherComputerIsRussellsSentence() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        let template: String = try XCTUnwrap(wording["unfinishedOnAnotherComputer"] as? String)
        XCTAssertEqual(
            template,
            "{CODE} is being restored on another computer that shares this folder, and the restore has not finished yet. "
                + "{CODE} will appear here when it has. If {CODE} does not appear, open Plantoir on the other computer "
                + "and leave it open until the restore finishes."
        )
        XCTAssertEqual(
            RestoreWholeCourseWording.unfinishedOnAnotherComputer(course: "ICS3U"),
            template.replacingOccurrences(of: "{CODE}", with: "ICS3U")
        )
    }

    /// The alert's second button there: the contract's words, the same
    /// "Check Again" the app already says for a button that looks again.
    @MainActor
    func testCheckAgainButtonIsTheContractsWords() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        XCTAssertEqual(wording["checkAgainButton"] as? String, RestoreWholeCourseWording.checkAgainButton)
        XCTAssertEqual(RestoreWholeCourseWording.checkAgainButton, "Check Again")
    }

    // MARK: - Functions: a backup that will not unpack (#785 MP2, ruling 9)

    /// Russell's title and message of 2026-12-07 (ruling 9, approved as
    /// written), letter for letter, are the contract's and the Swift copy's,
    /// and the block's joins say where they are said.
    @MainActor
    func testBackupCouldNotBeOpenedIsRussellsWords() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        XCTAssertEqual(wording["backupCouldNotBeOpenedTitle"] as? String, RestoreWholeCourseWording.backupCouldNotBeOpenedTitle)
        XCTAssertEqual(wording["backupCouldNotBeOpened"] as? String, RestoreWholeCourseWording.backupCouldNotBeOpened)
        XCTAssertEqual(RestoreWholeCourseWording.backupCouldNotBeOpenedTitle, "This backup could not be opened.")
        XCTAssertEqual(
            RestoreWholeCourseWording.backupCouldNotBeOpened,
            "Your course has not been changed. The backup file is damaged or incomplete, which can happen when a sync "
                + "service such as iCloud Drive or OneDrive has not finished downloading it. Wait a few minutes and try "
                + "again, or choose another backup."
        )
        let joins: String = try XCTUnwrap(wording["joins"] as? String)
        XCTAssertTrue(joins.contains("backupCouldNotBeOpenedTitle"), "the joins say where the title is said")
        XCTAssertTrue(joins.contains("backupCouldNotBeOpened "), "the joins say where the message is said")
    }

    // MARK: - Functions: three backups that cannot be read (#785 night-1, pm round 2)

    /// Russell's three messages of 2026-12-12 (pm round 2, approved as
    /// written) are the contract's and the Swift copy's, {CODE} the course,
    /// each three paragraphs joined by one blank line; the joins say where.
    func testThreeUnreadableBackupsAreRussellsWords() throws {
        let block: [String: Any] = try RestoreWholeCourseContractTests.block()
        let wording: [String: Any] = try XCTUnwrap(block["wording"] as? [String: Any])
        let pairs: [(key: String, swift: String)] = [
            ("backupHoldsNoCopy", RestoreWholeCourseWording.backupHoldsNoCopy(course: "ICS3U")),
            ("backupSettingsUnreadable", RestoreWholeCourseWording.backupSettingsUnreadable(course: "ICS3U")),
            ("backupPictureListUnreadable", RestoreWholeCourseWording.backupPictureListUnreadable(course: "ICS3U"))
        ]
        for pair in pairs {
            let template: String = try XCTUnwrap(wording[pair.key] as? String, "the contract has \(pair.key)")
            XCTAssertEqual(template.replacingOccurrences(of: "{CODE}", with: "ICS3U"), pair.swift, pair.key)
            XCTAssertEqual(pair.swift.components(separatedBy: "\n\n").count, 3, "three paragraphs: \(pair.key)")
            XCTAssertFalse(pair.swift.contains("\n\n\n"), "one blank line between paragraphs: \(pair.key)")
            XCTAssertTrue(pair.swift.hasPrefix("Your course has not been changed.\n\n"), pair.key)
        }
        XCTAssertEqual(
            RestoreWholeCourseWording.backupSettingsUnreadable(course: "ICS3U"),
            "Your course has not been changed.\n\nThe course settings inside this backup could not be read, so "
                + "Plantoir cannot tell how to put the course back. The backup may be damaged, or may not have "
                + "finished syncing.\n\nWait a few minutes and try again, or choose an earlier backup of ICS3U."
        )
        let joins: String = try XCTUnwrap(wording["joins"] as? String)
        for pair in pairs {
            XCTAssertTrue(joins.contains(pair.key), "the joins say where \(pair.key) is said")
        }
        XCTAssertTrue(
            joins.contains("On Windows, Escape closes the alert as OK does; on the Mac OK is the default button and answers Return"),
            "the Esc clause is Windows only (pm round 3)"
        )
    }

    // MARK: - Functions: the contract

    static func block() throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts/course-management.json")
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        let backups: [String: Any] = try XCTUnwrap(all["backups"] as? [String: Any])
        return try XCTUnwrap(backups["restoreWholeCourse"] as? [String: Any], "No backups.restoreWholeCourse")
    }
}

/// The contract's `faultFixture`: a course ICS3U and a backup zip of it.
@MainActor
struct WholeCourseFixture {

    // MARK: - Stored properties

    let rootURL: URL
    let coursesDirectoryURL: URL
    let courseURL: URL
    let zipURL: URL

    /// The backup's own files, by path inside the course.
    let backupFiles: [String: Data]

    let previousTrail: ProblemReportStore

    /// How far before the archive's start `archiveTheCourse` dates the
    /// files it is meant to hold, and how far after it a test dates a file
    /// it means to be newer: far beyond zip's two-second rounding.
    static let secondsBeforeTheStart: TimeInterval = 60

    // MARK: - Initializer

    /// `smallBackupNoPicturesFound` makes the backup a REAL small backup
    /// (`SharedMediaStore.writeSmallBackup`, into `courses/_backups/ICS3U/`)
    /// of a course holding `Media/diagram.png`, whose store's `files/` is
    /// then emptied: a small backup none of whose pictures can be found.
    init(smallBackupNoPicturesFound: Bool = false, backupSettingsUnreadable: Bool = false, reference: Bool = false) throws {
        let fileManager: FileManager = FileManager.default
        rootURL = fileManager.temporaryDirectory.appendingPathComponent("restore-909-\(UUID().uuidString)")
        coursesDirectoryURL = rootURL.appendingPathComponent("courses")
        courseURL = coursesDirectoryURL.appendingPathComponent("ICS3U")
        previousTrail = ActivityTrail.store
        ActivityTrail.store = ProblemReportStore(folderURL: rootURL.appendingPathComponent("trail"))

        let then: URL = rootURL.appendingPathComponent("then")
        try WholeCourseFixture.writeCourse(at: then.appendingPathComponent("ICS3U"), tag: "BACKUP", reference: reference)
        if backupSettingsUnreadable {
            try Data("not settings".utf8).write(to: then.appendingPathComponent("ICS3U/course_config.json"))
        }
        if smallBackupNoPicturesFound {
            let picture: URL = then.appendingPathComponent("ICS3U/Media/diagram.png")
            try fileManager.createDirectory(at: picture.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("BACKUP diagram\n".utf8).write(to: picture)
        }
        backupFiles = try WholeCourseFixture.snapshot(of: then.appendingPathComponent("ICS3U"))
        if smallBackupNoPicturesFound {
            let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: coursesDirectoryURL)
            let course: URL = then.appendingPathComponent("ICS3U")
            let written: SharedMediaStore.Written = try store.writeSmallBackup(
                courseFolderURL: course, courseCode: "ICS3U",
                zipName: "ICS3U_backup_2026-11-13_201500_menu-section1_shared-media.zip",
                rules: CourseArchiver.archiveRules(forFolderAt: course)
            )
            zipURL = written.zipURL
            for name in try fileManager.contentsOfDirectory(atPath: store.filesURL.path) {
                try fileManager.removeItem(at: store.filesURL.appendingPathComponent(name))
            }
        } else {
            zipURL = rootURL.appendingPathComponent("ICS3U_backup_2026-11-13_201500.zip")
            let zip: Process = Process()
            zip.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
            zip.arguments = ["-r", "-q", "-X", zipURL.path, "ICS3U"]
            zip.currentDirectoryURL = then
            try zip.run()
            zip.waitUntilExit()
        }
        try fileManager.removeItem(at: then)

        try WholeCourseFixture.writeCourse(at: courseURL, tag: "LIVE", reference: reference)
        try WholeCourseFixture.write("ref: refs/heads/main\n", to: courseURL.appendingPathComponent(".git/HEAD"))
    }

    // MARK: - Functions

    /// A course whose every file says `tag`; `reference` makes it one kept
    /// for reference, as `ReferenceReplacerTests` writes one.
    static func writeCourse(at url: URL, tag: String, reference: Bool = false) throws {
        var settings: [String: Any] = ["course_code": "ICS3U", "course_name": "\(tag) course", "section_numbers": [1]]
        if reference {
            settings["kept_for_reference"] = true
            settings["reference_school_year"] = 2025
            settings["deploy_target"] = "local_folder"
        }
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: settings).write(to: url.appendingPathComponent("course_config.json"))
        try write("{\"tag\": \"\(tag)\"}", to: url.appendingPathComponent(".obsidian/app.json"))
        try write("\(tag) concept\n", to: url.appendingPathComponent("Concepts/Unit 1/Concept 1.md"))
        try write("\(tag) front page\n", to: url.appendingPathComponent("index.md"))
        try write("\(tag) class\n", to: url.appendingPathComponent("section1/All Classes/Unit 1, Day 1.md"))
    }

    static func write(_ text: String, to url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(text.utf8).write(to: url)
    }

    /// Hooks that count moves (`seen` gets "out NAME" or "in NAME"), make
    /// the k-th forward move or the j-th move back fail, or write an
    /// intruder into the course just before the first move in.
    func hooks(failForward: Int?, failBack: Int?, intruder: String?, seen: @escaping (String) -> Void) -> RestoreSwap.Hooks {
        var forward: Int = 0
        var back: Int = 0
        var intruded: Bool = false
        let course: URL = courseURL
        return RestoreSwap.Hooks(
            step: { (_: String) throws in
            },
            move: { (source: URL, destination: URL) throws in
                forward += 1
                let isIn: Bool = source.path.contains("/backup/")
                seen((isIn ? "in " : "out ") + (isIn ? destination.lastPathComponent : source.lastPathComponent))
                if isIn, let intruder, !intruded {
                    intruded = true
                    try WholeCourseFixture.write("intruder\n", to: course.appendingPathComponent(intruder))
                }
                if forward == failForward {
                    throw CocoaError(.fileWriteUnknown)
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            moveBack: { (source: URL, destination: URL) throws in
                back += 1
                if back == failBack {
                    throw CocoaError(.fileWriteUnknown)
                }
                try FileManager.default.moveItem(at: source, to: destination)
            },
            flushes: false
        )
    }

    /// What the course should hold after a restore that worked: the
    /// backup's files, and the live `.git` left where it was.
    func backupWithWhatIsKeptInPlace(liveGit: Data?) -> [String: Data] {
        var expected: [String: Data] = backupFiles
        if let liveGit {
            expected[".git/HEAD"] = liveGit
        }
        return expected
    }

    /// Whether any folder was kept under `courses/_backups/ICS3U/` (an
    /// archive made first is a zip beside them, not a kept folder).
    func somethingWasKept() -> Bool {
        let shelf: URL = coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        let names: [String] = (try? FileManager.default.contentsOfDirectory(atPath: shelf.path)) ?? []
        for name in names {
            let values: URLResourceValues? = try? shelf.appendingPathComponent(name)
                .resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey])
            let isFolder: Bool = values?.isDirectory == true
            let isLink: Bool = values?.isSymbolicLink == true
            if isFolder && !isLink {
                return true
            }
        }
        return false
    }

    /// The archive the door makes first, as `CourseArchiver` makes it: the
    /// course as it is now, zipped with the app's own arguments and
    /// exclusions (`CourseArchiver.archiveRules`) into
    /// `courses/_backups/ICS3U/`, and the moment it began.
    ///
    /// The order is STATED, never left to the clock (#909, 2026-11-26): the
    /// start is a whole second, and before zipping, every file in the
    /// course is dated `secondsBeforeTheStart` before it (made and changed),
    /// so the archive holds each one as clearly older. A page in
    /// `changedAtTheStart` (a path inside the course) is changed at exactly
    /// the start instead. A test that writes a file after this call, meaning
    /// it to be newer, dates it with `date(_:changed:made:)`. Writing the
    /// pages a fraction of a millisecond before taking the start made the
    /// engine judge them written after it, in 4 of 5 runs.
    func archiveTheCourse(changedAtTheStart: [String] = []) throws -> (url: URL, began: Date) {
        let shelf: URL = coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        try FileManager.default.createDirectory(at: shelf, withIntermediateDirectories: true)
        let archive: URL = RestoreSwap.unusedURL(shelf.appendingPathComponent("ICS3U_2026-11-14_031500.zip"))
        let began: Date = Date(timeIntervalSince1970: (Date().timeIntervalSince1970).rounded(.down))
        let older: Date = began.addingTimeInterval(-WholeCourseFixture.secondsBeforeTheStart)
        for inside in try WholeCourseFixture.snapshot(of: courseURL).keys {
            let changed: Date = changedAtTheStart.contains(inside) ? began : older
            try WholeCourseFixture.date(courseURL.appendingPathComponent(inside), changed: changed, made: older)
        }
        var arguments: [String] = ["-r", "-q", "-X", archive.path, "ICS3U", "-x"]
        arguments.append(contentsOf: CourseArchiver.archiveRules(forFolderAt: courseURL).zipExclusions)
        let zip: Process = Process()
        zip.executableURL = URL(fileURLWithPath: "/usr/bin/zip")
        zip.arguments = arguments
        zip.currentDirectoryURL = coursesDirectoryURL
        try zip.run()
        zip.waitUntilExit()
        XCTAssertEqual(zip.terminationStatus, 0, "the archive was made")
        return (url: archive, began: began)
    }

    /// Every file kept under `courses/_backups/ICS3U/`, by its path inside
    /// the course.
    func everythingKept() throws -> [String: Data] {
        let shelf: URL = coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        var all: [String: Data] = [:]
        for name in (try? FileManager.default.contentsOfDirectory(atPath: shelf.path)) ?? [] {
            for (path, bytes) in try WholeCourseFixture.snapshot(of: shelf.appendingPathComponent(name)) {
                all[path] = bytes
            }
        }
        return all
    }

    /// Every file kept under `courses/_backups/ICS3U/` in folders whose name
    /// starts with `prefix`, by its path inside the course.
    func keptIn(folderStartingWith prefix: String) throws -> [String: Data] {
        let shelf: URL = coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        var all: [String: Data] = [:]
        for name in (try? FileManager.default.contentsOfDirectory(atPath: shelf.path)) ?? [] where name.hasPrefix(prefix) {
            for (path, bytes) in try WholeCourseFixture.snapshot(of: shelf.appendingPathComponent(name)) {
                all[path] = bytes
            }
        }
        return all
    }

    /// The name of the one kept folder under `courses/_backups/ICS3U/`
    /// whose name starts with `prefix`, or nil.
    func keptFolderName(startingWith prefix: String) -> String? {
        let shelf: URL = coursesDirectoryURL.appendingPathComponent("_backups/ICS3U")
        for name in ((try? FileManager.default.contentsOfDirectory(atPath: shelf.path)) ?? []).sorted() where name.hasPrefix(prefix) {
            return name
        }
        return nil
    }

    /// How many entries `courses/.internal/restoring` holds.
    func leftInRestoring() -> Int {
        let folder: URL = RestoreSwap.restoringFolder(coursesDirectoryURL)
        return ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []).count
    }

    func trailText() -> String {
        return ActivityTrail.store.activityText(includingPrompts: true)
    }

    func tearDown() {
        ActivityTrail.store = previousTrail
        _ = RestoreSwap.removeUnlocking(rootURL)
    }

    /// Every file under a folder, by relative path, with its bytes. Links
    /// are not followed.
    /// Dates a file through its attributes: changed and made. A locked
    /// file (`uchg`) is unlocked for the moment it takes and locked again,
    /// since a locked file's dates cannot be set.
    static func date(_ url: URL, changed: Date, made: Date) throws {
        var status: stat = stat()
        let wasLocked: Bool = lstat(url.path, &status) == 0 && (status.st_flags & UInt32(UF_IMMUTABLE)) != 0
        if wasLocked {
            _ = lchflags(url.path, status.st_flags & ~UInt32(UF_IMMUTABLE))
        }
        try FileManager.default.setAttributes([.modificationDate: changed, .creationDate: made], ofItemAtPath: url.path)
        if wasLocked {
            _ = lchflags(url.path, status.st_flags)
        }
    }

    static func snapshot(of folder: URL) throws -> [String: Data] {
        var result: [String: Data] = [:]
        let rootPath: String = folder.standardizedFileURL.path + "/"
        let keys: [URLResourceKey] = [.isDirectoryKey, .isSymbolicLinkKey]
        guard let walker = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: keys) else {
            return result
        }
        while let entry = walker.nextObject() as? URL {
            let values: URLResourceValues = try entry.resourceValues(forKeys: Set(keys))
            if values.isDirectory == true || values.isSymbolicLink == true {
                continue
            }
            let path: String = entry.standardizedFileURL.path
            result[String(path.dropFirst(rootPath.count))] = try Data(contentsOf: entry)
        }
        return result
    }
}
