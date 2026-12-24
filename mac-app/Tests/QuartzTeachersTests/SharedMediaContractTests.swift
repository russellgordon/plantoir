import XCTest
@testable import QuartzTeachers

/// Runs `contracts/course-management.json` → `backups.sharedMedia` and
/// `contracts/file-formats.json` → `sharedMediaStore` (#785, piece 785a).
///
/// The sweep is the rule that can lose a teacher's only copy of a picture,
/// and both apps sweep the same store when a working folder is synced
/// between them, so its cases are data both suites run rather than prose
/// either side re-reads.
final class SharedMediaContractTests: XCTestCase {

    // MARK: - Names

    /// Each name is a small backup or not, and every RELEASED parser leaves a
    /// small one unlisted. `FrozenBackupNames` is the parser as v1.9.3
    /// shipped it (unchanged from v1.0.0 in the part that matters), so this
    /// keeps passing after 785b teaches `BackupItem` the new names.
    func testTheNamesAreReadAsTheContractSays() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let cases: [[String: Any]] = try XCTUnwrap(shared["nameCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 7)
        XCTAssertEqual(shared["nameEnding"] as? String, SharedMediaStore.smallBackupEnding)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let small: Bool = try XCTUnwrap(testCase["small"] as? Bool)
            XCTAssertEqual(SharedMediaStore.isSmallBackupName(name), small, name)
            XCTAssertEqual(
                SharedMediaStore.smallBackupNameBehindPlaceholder(name),
                testCase["behindPlaceholder"] as? String,
                name
            )
            let readByOlder: Bool = try XCTUnwrap(testCase["readByOlderVersions"] as? Bool)
            XCTAssertEqual(
                FrozenBackupNames.isListed(name, courseCode: "ICS3U"), readByOlder,
                "\(name): what every released Plantoir does with this name"
            )
        }
    }

    /// Today's parser lists a small backup exactly as its whole twin would
    /// be listed (THE MODEL, line 1: every backup in the list is a whole
    /// course at a point in time), and every RELEASED parser still lists no
    /// small backup at all, so an older version never restores one without
    /// its pictures (785b-5a-1).
    @MainActor
    func testTodaysParserListsASmallBackupAsItsWholeTwin() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        for testCase in try XCTUnwrap(shared["nameCases"] as? [[String: Any]]) {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let small: Bool = try XCTUnwrap(testCase["small"] as? Bool)
            let listedAs: String? = testCase["listedAs"] as? String
            XCTAssertTrue(testCase.keys.contains("listedAs"), "\(name): the case says how it is listed")
            let listed: BackupItem? = BackupItem.from(
                fileURL: URL(fileURLWithPath: "/x/\(name)"), courseCode: "ICS3U"
            )
            XCTAssertEqual(listed != nil, listedAs != nil, "\(name): listed exactly when the contract says")
            if small {
                XCTAssertFalse(
                    FrozenBackupNames.isListed(name, courseCode: "ICS3U"),
                    "\(name): no released Plantoir lists a small backup"
                )
            }
            guard let listed, let listedAs else {
                continue
            }
            let twin: BackupItem = try XCTUnwrap(
                BackupItem.from(fileURL: URL(fileURLWithPath: "/x/\(listedAs)"), courseCode: "ICS3U"),
                "\(listedAs): the whole twin is a backup"
            )
            XCTAssertEqual(listed.courseCode, twin.courseCode, name)
            XCTAssertEqual(listed.backedUpAt, twin.backedUpAt, name)
            XCTAssertEqual(listed.maker, twin.maker, name)
            XCTAssertEqual(listed.title, twin.title, name)
            let nouns: [ClassNoun] = [.class, .meeting]
            for noun in nouns {
                XCTAssertEqual(listed.subtitle(noun: noun), twin.subtitle(noun: noun), name)
                XCTAssertEqual(listed.paneRows(noun: noun), twin.paneRows(noun: noun), name)
            }
            XCTAssertEqual(listed.symbolName, twin.symbolName, name)
            XCTAssertEqual(listed.isSmall, small, "\(name): small, read by code only")
        }
    }

    /// What a sentence shows for a small backup is what it shows for its
    /// whole twin (piece 4 took the ending off itself; this guards the one
    /// reader that replaced it).
    func testASmallBackupIsShownInSentencesAsItsWholeTwin() {
        let small: String = "ICS3U_backup_2026-11-13_183800_assistant-section1_shared-media.zip"
        let whole: String = "ICS3U_backup_2026-11-13_183800_assistant-section1.zip"
        let shownForSmall: (code: String, when: String) = SharedMediaWording.shownInBackups(small)
        let shownForWhole: (code: String, when: String) = SharedMediaWording.shownInBackups(whole)
        XCTAssertEqual(shownForSmall.code, shownForWhole.code)
        XCTAssertEqual(shownForSmall.when, shownForWhole.when)
        XCTAssertNotEqual(shownForSmall.when, SharedMediaWording.whenNotRead)
    }

    // MARK: - The sweep

    func testEverySweepCaseIsDecidedAsTheContractSays() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let honoured: [String: Any] = try XCTUnwrap(shared["honoured"] as? [String: Any])
        XCTAssertEqual(honoured["pendingListHours"] as? Int, Int(SharedMediaSweepRule.pendingHonouredFor / 3600))
        XCTAssertEqual(honoured["listWithoutItsZipHours"] as? Int, Int(SharedMediaSweepRule.pendingHonouredFor / 3600))
        XCTAssertEqual(honoured["undoListDays"] as? Int, Int(SharedMediaSweepRule.undoHonouredFor / 86_400))
        XCTAssertEqual(honoured["unneededBeforeDeletedHours"] as? Int, Int(SharedMediaSweepRule.unneededFor / 3600))
        XCTAssertEqual(
            honoured["unneededBeforeDeletedWhenSharedDays"] as? Int, Int(SharedMediaSweepRule.unneededForWhenShared / 86_400)
        )
        XCTAssertEqual(honoured["futureAllowedHours"] as? Int, Int(SharedMediaSweepRule.futureAllowed / 3600))
        XCTAssertEqual(honoured["leftoverHours"] as? Int, Int(SharedMediaSweepRule.leftoverAge / 3600))

        // When the sweep runs: words for Windows, built by 785b-8's doors.
        XCTAssertNotNil(shared["sweepRunsWhen"] as? String)

        let cases: [[String: Any]] = try XCTUnwrap(shared["sweepCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 38)
        let now: Date = Date(timeIntervalSince1970: 1_800_000_000)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let inputs: SharedMediaSweepRule.Inputs = try SharedMediaContractTests.inputs(of: testCase, now: now)
            let decision: SharedMediaSweepRule.Decision = SharedMediaSweepRule.decide(inputs)

            let expectKept: Bool = (testCase["expectKeptEverything"] as? Bool) ?? false
            XCTAssertEqual(decision.keptEverything != nil, expectKept, "\(name): keeps everything")
            var expectedDeleted: [String] = []
            for token in try XCTUnwrap(testCase["expectDeleted"] as? [String]) {
                expectedDeleted.append(SharedMediaContractTests.entryPath(token))
            }
            expectedDeleted.sort()
            XCTAssertEqual(decision.entriesToDelete, expectedDeleted, "\(name): deleted")
            var expectedRecorded: Set<String> = []
            for token in try XCTUnwrap(testCase["expectStillRecorded"] as? [String]) {
                expectedRecorded.insert(SharedMediaContractTests.entryPath(token))
            }
            var recorded: Set<String> = []
            for (path, _) in decision.unneededSince {
                recorded.insert(path)
            }
            XCTAssertEqual(recorded, expectedRecorded, "\(name): recorded as unneeded")
            if let removed = testCase["expectListsRemoved"] as? [String] {
                XCTAssertEqual(decision.listFilesToRemove, removed.sorted(), "\(name): lists removed")
            }
            if let firstSeen = testCase["expectFirstSeenRecorded"] as? [String] {
                var recordedSeen: Set<String> = []
                for (fileName, _) in decision.listsFirstSeen {
                    recordedSeen.insert(fileName)
                }
                XCTAssertEqual(recordedSeen, Set(firstSeen), "\(name): first seen")
            }
            if let firstSeenHours = testCase["expectFirstSeenHoursAgo"] as? [String: Any] {
                for (fileName, hours) in firstSeenHours {
                    let hoursAgo: Double = try XCTUnwrap(hours as? NSNumber).doubleValue
                    let expectedMoment: Date = now.addingTimeInterval(-hoursAgo * 3600)
                    XCTAssertEqual(
                        decision.listsFirstSeen[fileName], expectedMoment, "\(name): \(fileName) first seen at"
                    )
                }
            }
            if let leftovers = testCase["expectLeftoversRemoved"] as? [String] {
                XCTAssertEqual(decision.leftoversToRemove, leftovers.sorted(), "\(name): leftovers removed")
            }
        }
    }

    // MARK: - First sight never in the future (785b-1)

    /// The measured F1 scenario in miniature (#785): a first sight recorded
    /// 400 days in this computer's future is replaced by now, so the sweep
    /// after a day and an hour no longer honours the finished pending list.
    /// Kept as recorded, the list was honoured for 400 days more.
    func testAFirstSightInTheFutureDoesNotHoldTheNextSweep() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let cases: [[String: Any]] = try XCTUnwrap(shared["sweepCases"] as? [[String: Any]])
        var futureCase: [String: Any]? = nil
        for testCase in cases {
            let name: String = (testCase["name"] as? String) ?? ""
            if name.hasPrefix("another computer's finished pending list, first recorded as seen at a moment in this") {
                futureCase = testCase
            }
        }
        let firstCase: [String: Any] = try XCTUnwrap(futureCase, "No F1 pending-list case in sweepCases")
        let now: Date = Date(timeIntervalSince1970: 1_800_000_000)
        let firstInputs: SharedMediaSweepRule.Inputs = try SharedMediaContractTests.inputs(of: firstCase, now: now)
        let firstDecision: SharedMediaSweepRule.Decision = SharedMediaSweepRule.decide(firstInputs)

        let later: Date = now.addingTimeInterval(25 * 3600)
        var secondInputs: SharedMediaSweepRule.Inputs = SharedMediaSweepRule.Inputs(
            storeEntries: firstInputs.storeEntries,
            backups: firstInputs.backups,
            listsWithoutTheirZips: firstInputs.listsWithoutTheirZips,
            holds: firstInputs.holds,
            unreadableListFiles: firstInputs.unreadableListFiles,
            unneededSince: firstDecision.unneededSince,
            now: later,
            thisComputer: firstInputs.thisComputer
        )
        secondInputs.listsFirstSeen = firstDecision.listsFirstSeen
        secondInputs.sharedWithAnotherComputer = firstDecision.sharedWithAnotherComputer
        let secondDecision: SharedMediaSweepRule.Decision = SharedMediaSweepRule.decide(secondInputs)

        XCTAssertEqual(secondDecision.listFilesToRemove, ["pending0"], "the pending list is no longer honoured")
        let entryA: String = SharedMediaContractTests.entryPath("a")
        XCTAssertEqual(secondDecision.unneededSince[entryA], later, "a is found unneeded from this sweep on")
    }

    // MARK: - The restore, through a real store

    func testEveryRestoreCaseIsWhatTheContractSays() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let cases: [[String: Any]] = try XCTUnwrap(shared["restoreCases"] as? [[String: Any]])
        XCTAssertGreaterThanOrEqual(cases.count, 6)
        let fileManager: FileManager = FileManager.default
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let top: URL = fileManager.temporaryDirectory.appendingPathComponent("shared-media-restore-\(UUID().uuidString)")
            defer {
                try? fileManager.removeItem(at: top)
            }
            let courses: URL = top.appendingPathComponent("courses")
            let current: URL = courses.appendingPathComponent("ICS3U")
            try SharedMediaTestFiles.write(Data("{}".utf8), to: current.appendingPathComponent("course_config.json"))
            let store: SharedMediaStore = SharedMediaStore(coursesDirectoryURL: courses)

            var media: [SharedMediaList.MediaFile] = []
            var folders: [SharedMediaList.MediaFolder] = [SharedMediaList.MediaFolder(path: "Media", mode: 0o755)]
            var bytesForPath: [String: Data] = [:]
            for file in try XCTUnwrap(testCase["files"] as? [[String: Any]]) {
                let path: String = try XCTUnwrap(file["path"] as? String)
                let bytes: Data = SharedMediaTestFiles.randomData(2000)
                bytesForPath[path] = bytes
                let checksum: String = SharedMediaTestFiles.checksum(of: bytes)
                let parent: String = (path as NSString).deletingLastPathComponent
                if parent != "Media" {
                    folders.append(SharedMediaList.MediaFolder(path: parent, mode: 0o755))
                }
                media.append(SharedMediaList.MediaFile(
                    path: path, sha256: checksum, size: Int64(bytes.count),
                    modified: Date(timeIntervalSince1970: 1_700_000_000), mode: 0o644
                ))
                switch try XCTUnwrap(file["where"] as? String) {
                case "store":
                    try SharedMediaTestFiles.write(bytes, to: store.fileURL(forChecksum: checksum))
                case "damagedInStore":
                    try SharedMediaTestFiles.write(SharedMediaTestFiles.randomData(2000), to: store.fileURL(forChecksum: checksum))
                case "course":
                    let elsewhere: URL = current.appendingPathComponent("Media/elsewhere")
                        .appendingPathComponent((path as NSString).lastPathComponent)
                    try SharedMediaTestFiles.write(bytes, to: elsewhere)
                default:
                    break
                }
            }
            let list: SharedMediaList = SharedMediaList(
                course: "ICS3U", backupName: "ICS3U_backup_2026-11-13_183800_menu-section1_shared-media.zip",
                writtenAt: Date(), host: "TEST", media: media, folders: folders
            )
            let restore: SharedMediaRestore = store.beginRestore(of: list, currentCourseFolderURL: current)
            let expectedMissing: [String] = try XCTUnwrap(testCase["expectMissing"] as? [String])
            XCTAssertEqual(restore.missing, expectedMissing, "\(name): missing, found before anything changes")
            XCTAssertEqual(restore.canBeRestored, try XCTUnwrap(testCase["expectCanBeRestored"] as? Bool), "\(name)")
            if restore.canBeRestored {
                let payload: URL = top.appendingPathComponent("staging/ICS3U")
                let filled: SharedMediaRestore.Filled = try restore.fill(
                    intoCourseAt: payload, backupFileName: list.backupName
                )
                XCTAssertEqual(filled.missing, expectedMissing, "\(name): the same files named again, never skipped")
                XCTAssertEqual(filled.filesTakenFromTheCourse, try XCTUnwrap(testCase["expectFromTheCourse"] as? Int), name)
                for file in media where !filled.missing.contains(file.path) {
                    XCTAssertEqual(
                        try Data(contentsOf: payload.appendingPathComponent(file.path)), bytesForPath[file.path],
                        "\(name): \(file.path) put back byte for byte"
                    )
                }
                var isFolder: ObjCBool = false
                XCTAssertTrue(
                    fileManager.fileExists(atPath: payload.appendingPathComponent("Media").path, isDirectory: &isFolder)
                        && isFolder.boolValue,
                    "\(name): the Media folder is made, empty or not"
                )
            }
            restore.end()
        }
    }

    // MARK: - The format

    func testTheFormatsExampleListReadsAndWritesBack() throws {
        let format: [String: Any] = try SharedMediaContractTests.contract("file-formats.json", key: "sharedMediaStore")
        let list: [String: Any] = try XCTUnwrap(format["list"] as? [String: Any])
        let example: Data = try JSONSerialization.data(withJSONObject: try XCTUnwrap(list["example"]))
        let decoded: SharedMediaList = try SharedMediaList.decoded(from: example)
        XCTAssertEqual(decoded.media.count, 2)
        XCTAssertEqual(decoded.folders.count, 4)
        XCTAssertEqual(try SharedMediaList.decoded(from: try decoded.encoded()), decoded)
        for unsafe in try XCTUnwrap(list["unsafeExamples"] as? [String]) {
            XCTAssertFalse(SharedMediaList.isSafeMediaPath(unsafe), unsafe)
        }
        let layout: [String: Any] = try XCTUnwrap(format["layout"] as? [String: Any])
        XCTAssertNotNil(layout["files/<aa>/<sha256>"])
        XCTAssertNotNil(layout["lists/undo-<step id>.json"])
        XCTAssertEqual(SharedMediaStore.storeFolderName, ".shared-media")
        XCTAssertEqual(SharedMediaList.nameInsideTheZip, ".plantoir-backup.json")
    }

    // MARK: - The store's sentences (785b-3)

    /// Every case's sentence is the contract's template for its key, with
    /// the sample's values put in (F3; CLAUDE.md rule 2).
    @MainActor
    func testEveryStoreSentenceIsTheContractsWording() throws {
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        var keysSampled: Set<String> = []
        for sample in try SharedMediaContractTests.everyProblemSample() {
            let key: String = SharedMediaContractTests.contractKey(for: sample.problem)
            keysSampled.insert(key)
            let template: String = try XCTUnwrap(wording[key], "No backups.sharedMedia.wording.\(key)")
            var expected: String = template
            for (placeholder, value) in sample.values {
                expected = expected.replacingOccurrences(of: placeholder, with: value)
            }
            XCTAssertEqual(sample.problem.errorDescription, expected, key)
        }
        var caseKeys: Set<String> = Set(wording.keys)
        for fillerKey in SharedMediaContractTests.notReadKeys {
            caseKeys.remove(fillerKey)
        }
        for backUpNowKey in SharedMediaContractTests.backUpNowKeys {
            caseKeys.remove(backUpNowKey)
        }
        for windowsOnlyKey in SharedMediaContractTests.windowsOnlyKeys {
            caseKeys.remove(windowsOnlyKey)
        }
        XCTAssertEqual(keysSampled, caseKeys, "Every key has a case, and every case a key")
    }

    /// Back Up Now's own title and message for the plain failure (#785
    /// MP3, Russell's ruling 9 of 2026-12-07, approved as written): the
    /// contract's words, letter for letter, in the Swift copy.
    func testBackUpNowsPlainFailureIsTheContractsWording() throws {
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        XCTAssertEqual(wording["backupCouldNotBeSavedTitle"], SharedMediaWording.backupCouldNotBeSavedTitle)
        XCTAssertEqual(wording["backupCouldNotBeSaved"], SharedMediaWording.backupCouldNotBeSaved)
        XCTAssertEqual(SharedMediaWording.backupCouldNotBeSavedTitle, "The backup could not be saved.")
        XCTAssertEqual(
            SharedMediaWording.backupCouldNotBeSaved,
            "Your course has not been changed. This can happen when the working folder is busy syncing "
            + "or cannot be reached. Try again in a moment. If it happens again, check that the working "
            + "folder is available."
        )
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let why: String = try XCTUnwrap(shared["wordingWhy"] as? String)
        XCTAssertTrue(why.contains("backupCouldNotBeSavedTitle"), "the wordingWhy says whose the title is")
    }

    /// "Could not be read" says what to do next (#912 pm-1; Russell's
    /// ruling "The "could not be read" safety-copy message, final"): the
    /// reason as before, a blank line, then the next step naming the same
    /// path. The contract's words, letter for letter, in the Swift copy.
    func testCouldNotBeReadGivesTheReasonThenTheNextStep() throws {
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        let expectedTemplate: String =
            "\"{PATH}\" could not be read, so no backup was saved.\n\n"
            + "Wait for the working folder to finish syncing, then try again. "
            + "If it happens again, open \"{PATH}\" to check that the file is not damaged."
        XCTAssertEqual(wording["mediaUnreadable"], expectedTemplate)
        XCTAssertEqual(SharedMediaWording.mediaUnreadable, expectedTemplate)

        let path: String = "unit 2/graph.png"
        let sentence: String = try XCTUnwrap(SharedMediaStore.Problem.mediaUnreadable(path).errorDescription)
        XCTAssertEqual(sentence.components(separatedBy: "\"\(path)\"").count - 1, 2, "the path, quoted, twice")
        XCTAssertEqual(sentence.components(separatedBy: "\n").count - 1, 2, "one blank line, no other break")
        XCTAssertEqual(sentence.components(separatedBy: "\n\n").count - 1, 1, "exactly one blank line")
        XCTAssertTrue(sentence.hasPrefix("\"\(path)\" could not be read, so no backup was saved.\n\nWait"))
    }

    /// The file's {PATH} is its path inside the Media folder, without
    /// "Media/" (#912 eve-2b; the morning ruling's words, "unit 2/graph.png"),
    /// as the folder's is: the contract says so.
    func testTheFilesPathIsItsPathInsideMedia() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let why: String = try XCTUnwrap(shared["wordingWhy"] as? String)
        XCTAssertTrue(why.contains("(\"unit 2/graph.png\")"), "the wordingWhy names the file's path inside Media")
        XCTAssertTrue(why.contains("#912 eve-2b"), "the wordingWhy says which piece")
    }

    /// A folder inside the Media folder that cannot be opened gets its own
    /// ending (#912 night-6; Russell's ruling "A folder inside Media that
    /// cannot be read", "Folder's own ending"): the reason as for a file, a
    /// blank line, then the folder's next step naming the same path. The
    /// contract's words, letter for letter, in the Swift copy; Windows'
    /// "in File Explorer" lives in its own key.
    func testAFolderThatCannotBeReadGetsItsOwnEnding() throws {
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        let expectedTemplate: String =
            "\"{PATH}\" could not be read, so no backup was saved.\n\n"
            + "Wait for the working folder to finish syncing, then try again. "
            + "If it happens again, open the folder \"{PATH}\" in the Finder to check that it can be opened."
        let expectedOnWindows: String =
            "\"{PATH}\" could not be read, so no backup was saved.\n\n"
            + "Wait for the working folder to finish syncing, then try again. "
            + "If it happens again, open the folder \"{PATH}\" in File Explorer to check that it can be opened."
        XCTAssertEqual(wording["mediaFolderUnreadable"], expectedTemplate)
        XCTAssertEqual(wording["mediaFolderUnreadableOnWindows"], expectedOnWindows)
        XCTAssertEqual(SharedMediaWording.mediaFolderUnreadable, expectedTemplate)

        let path: String = "unit 2"
        let sentence: String = try XCTUnwrap(
            SharedMediaStore.Problem.mediaFolderUnreadable(path).errorDescription
        )
        XCTAssertEqual(sentence.components(separatedBy: "\"\(path)\"").count - 1, 2, "the path, quoted, twice")
        XCTAssertEqual(sentence.components(separatedBy: "in the Finder").count - 1, 1, "the Finder, once")
        XCTAssertFalse(sentence.contains("File Explorer"), "the Mac names its own program")
        XCTAssertFalse(sentence.contains("the file is not damaged"), "a folder is not called a file")
        XCTAssertEqual(sentence.components(separatedBy: "\n").count - 1, 2, "one blank line, no other break")
        XCTAssertEqual(sentence.components(separatedBy: "\n\n").count - 1, 1, "exactly one blank line")

        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let why: String = try XCTUnwrap(shared["wordingWhy"] as? String)
        XCTAssertTrue(why.contains("mediaFolderUnreadableOnWindows"), "the wordingWhy names the Windows key")
    }

    /// Guard (#912 pm-1): the two-paragraph sentence still writes ONE trail
    /// line when a safety copy is refused for it. `ActivityTrail.note` puts
    /// every `what` through `safeTrailLine(..., keepingLineBreaks: false)`,
    /// so this holds by construction, before and after the new paragraph.
    func testARefusedSafetyCopyForAnUnreadablePictureWritesOneTrailLine() {
        let problem: SharedMediaStore.Problem = SharedMediaStore.Problem.mediaUnreadable("Media/unit 2/graph.png")
        let what: String = ActivityTrail.assistantCouldNotBackUpLine(reason: problem.localizedDescription)
        let written: String = ProblemReportStore.safeTrailLine(
            ActivityTrail.line(what, at: Date(timeIntervalSince1970: 1_786_000_000)), keepingLineBreaks: false
        )
        XCTAssertFalse(written.contains("\n"), written)
        XCTAssertFalse(written.contains("\r"), written)
        XCTAssertTrue(written.contains("could not be read"), written)
    }

    /// No template names the machinery (CLAUDE.md rule 1; THE MODEL, line
    /// 4), word by word and case ignored, so "restore" is not "store".
    func testNoStoreSentenceNamesTheMachinery() throws {
        let barredWords: [String] = [
            "store", "stores", "shared", "checksum", "checksums", "sha", "sha256", "json", "toolchain",
            "script", "list", "lists", "sweep", "sweeps", "zip", "unzip", "ditto", "small"
        ]
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        XCTAssertFalse(wording.isEmpty)
        for (key, template) in wording {
            let wordsInTemplate: [String] = SharedMediaContractTests.lowercaseWords(in: template)
            for barred in barredWords {
                XCTAssertFalse(wordsInTemplate.contains(barred), "\(key) says \"\(barred)\"")
            }
        }
    }

    /// Every placeholder a case carries is filled.
    @MainActor
    func testEveryPlaceholderIsFilled() throws {
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        XCTAssertFalse(wording.isEmpty)
        for sample in try SharedMediaContractTests.everyProblemSample() {
            let sentence: String = try XCTUnwrap(sample.problem.errorDescription)
            XCTAssertFalse(sentence.contains("{"), sentence)
            XCTAssertFalse(sentence.contains("}"), sentence)
        }
    }

    /// No BUILT sentence names the mechanism: not a small backup's file
    /// name or its suffix, not the file inside a backup, not a folder of the
    /// mechanism, and never a program's or the system's own message, which
    /// goes to the trail (THE MODEL, line 4; review 1, MEDIUMs 1 and 2).
    @MainActor
    func testNoBuiltSentenceNamesTheMechanism() throws {
        let barredWords: [String] = [
            "store", "stores", "shared", "checksum", "checksums", "sha", "sha256", "json", "toolchain",
            "script", "list", "lists", "sweep", "sweeps", "zip", "unzip", "ditto", "small", "pending"
        ]
        let barredText: [String] = [
            "_shared-media", ".zip", SharedMediaList.nameInsideTheZip, ".writing-", "/usr/bin",
            SharedMediaStore.storeFolderName, SharedMediaContractTests.rawProgramMessage
        ]
        for sample in try SharedMediaContractTests.everyProblemSample() {
            let sentence: String = try XCTUnwrap(sample.problem.errorDescription)
            let wordsInSentence: [String] = SharedMediaContractTests.lowercaseWords(in: sentence)
            for barred in barredWords {
                XCTAssertFalse(wordsInSentence.contains(barred), "\(sentence) says \"\(barred)\"")
            }
            for text in barredText {
                XCTAssertFalse(sentence.contains(text), "\(sentence) holds \"\(text)\"")
            }
        }
    }

    /// A reason Plantoir can name is a case with its own contract sentence,
    /// so no throw in the store's source hands `couldNotSave` words in
    /// quotes; `couldNotSave` carries only the system's or a program's own
    /// message, for the trail (785b-3, M4; review 1, MEDIUM 2).
    func testNoReasonIsWrittenInSwift() throws {
        let sourceURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Models/SharedMedia/SharedMediaStore.swift")
        let source: String = try String(contentsOf: sourceURL, encoding: .utf8)
        var lineNumber: Int = 0
        for line in source.components(separatedBy: "\n") {
            lineNumber += 1
            XCTAssertFalse(line.contains("couldNotSave(\""), "SharedMediaStore.swift:\(lineNumber) writes its own reason")
        }
    }

    // MARK: - Why each copy is made (785b-4)

    /// The setup wizard's own zip stays whole (ANSWERS, 2026-12-06, reading
    /// 3), and it is the only copy made before adding a class.
    func testNoCopyBeforeAddingAClassIsSmall() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let smallWhenMadeBy: [String] = try XCTUnwrap(shared["smallWhenMadeBy"] as? [String], "No smallWhenMadeBy")
        XCTAssertFalse(smallWhenMadeBy.isEmpty)
        for maker in smallWhenMadeBy {
            XCTAssertFalse(maker.contains("adding a class"), "smallWhenMadeBy holds \"\(maker)\"")
        }
    }

    /// A name that does not read as a backup is reached only by a
    /// programmer's mistake; its sentence still never shows the file's name
    /// (785b-1 to 3 review 2, LOW 2).
    @MainActor
    func testAnUnreadableNamesSentenceShowsNoFileName() throws {
        let wording: [String: String] = try SharedMediaContractTests.storeWording()
        let codeNotRead: String = try XCTUnwrap(wording["codeNotRead"], "No backups.sharedMedia.wording.codeNotRead")
        let whenNotRead: String = try XCTUnwrap(wording["whenNotRead"], "No backups.sharedMedia.wording.whenNotRead")
        let template: String = try XCTUnwrap(wording["listUnreadable"])
        let cases: [(name: String, code: String)] = [
            (name: "ICS3U_backup_not-a-time_shared-media.zip", code: "ICS3U"),
            (name: "notes.zip", code: codeNotRead)
        ]
        for unreadable in cases {
            let sentence: String = SharedMediaWording.withBackup(SharedMediaWording.listUnreadable, unreadable.name)
            let stem: String = (unreadable.name as NSString).deletingPathExtension
            XCTAssertFalse(sentence.contains(stem), sentence)
            XCTAssertFalse(sentence.contains("_backup_"), sentence)
            let expected: String = template
                .replacingOccurrences(of: "{CODE}", with: unreadable.code)
                .replacingOccurrences(of: "{WHEN}", with: whenNotRead)
            XCTAssertEqual(sentence, expected)
        }
    }

    /// The two sentences of ruling 223.3 are the contract's own, and one
    /// about a file whose name holds no date is still a sentence that names
    /// no file. MUST FAIL with either old sentence back.
    @MainActor
    func testTheTwoSentencesOfRuling223NameNoFile() throws {
        let wording: [String: String] = try MenuVoiceTests.contractWording()
        let unreadable: String = try XCTUnwrap(wording["backupCouldNotBeRead"])
        let wayBack: String = try XCTUnwrap(wording["backedUpFirstThenTheWayBack"])
        let read: String = "ICS3U_backup_2026-09-08_190000.zip"
        let names: [(file: String, when: String)] = [
            (file: read, when: SharedMediaWording.shownInBackups(read).when),
            (file: "ICS3U_backup_not-a-time.zip", when: SharedMediaWording.whenNotRead),
        ]
        for name in names {
            let said: String = AssistSectionRestore.Problem.unreadableBackup(name.file).localizedDescription
            XCTAssertEqual(
                said,
                unreadable.replacingOccurrences(of: "{course}", with: "ICS3U")
                    .replacingOccurrences(of: "{when}", with: name.when)
            )
            XCTAssertEqual(
                AssistWording.backedUpFirstThenTheWayBack(name.file),
                wayBack.replacingOccurrences(of: "{course}", with: "ICS3U")
                    .replacingOccurrences(of: "{when}", with: name.when)
            )
            XCTAssertFalse(said.contains("_backup_"), said)
        }
    }

    // MARK: - A backup named as today (785b-5a-2)

    /// Every sentence that names a backup names a small one exactly as its
    /// whole twin (THE MODEL, lines 1 and 4), by when it was made and never
    /// by its file (ruling 211.23), but for `buildersThatNameTheFile`.
    @MainActor
    func testEverySentenceNamesASmallBackupAsItsWholeTwin() {
        let small: String = "ICS3U_backup_2026-12-06_101500_menu-section2_shared-media.zip"
        let whole: String = "ICS3U_backup_2026-12-06_101500_menu-section2.zip"
        let madeWhen: String = SharedMediaWording.shownInBackups(whole).when
        XCTAssertNotEqual(madeWhen, SharedMediaWording.whenNotRead)
        let sentencesForSmall: [(builder: String, sentence: String)] = SharedMediaContractTests.everySentenceNaming(small)
        let sentencesForWhole: [(builder: String, sentence: String)] = SharedMediaContractTests.everySentenceNaming(whole)
        XCTAssertEqual(sentencesForSmall.count, sentencesForWhole.count)
        var index: Int = 0
        for built in sentencesForSmall {
            if SharedMediaContractTests.buildersThatNameTheFile.contains(built.builder) {
                XCTAssertTrue(built.sentence.contains(whole), "\(built.builder): \(built.sentence)")
            } else {
                XCTAssertTrue(built.sentence.contains("made \(madeWhen)"), "\(built.builder): \(built.sentence)")
                XCTAssertFalse(built.sentence.contains("_backup_"), "\(built.builder): \(built.sentence)")
            }
            XCTAssertFalse(built.sentence.contains("shared-media"), "\(built.builder): \(built.sentence)")
            XCTAssertEqual(built.sentence, sentencesForWhole[index].sentence, built.builder)
            index += 1
        }
    }

    /// `shownNameCases`: each name, put in a sentence, is shown as the case
    /// says, and never with the ending. Compared through a builder, so the
    /// case is the sentence a teacher reads.
    @MainActor
    func testEveryShownNameCaseIsWhatTheContractSays() throws {
        let shared: [String: Any] = try SharedMediaContractTests.sharedMedia()
        let cases: [[String: Any]] = try XCTUnwrap(shared["shownNameCases"] as? [[String: Any]], "No shownNameCases")
        XCTAssertGreaterThanOrEqual(cases.count, 4)
        XCTAssertNotNil(shared["shownNameWhy"] as? String, "No shownNameWhy")
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let shownAs: String = try XCTUnwrap(testCase["shownAs"] as? String)
            XCTAssertEqual(BackupItem.nameAsShown(name), shownAs, name)
            let sentence: String = StartOfYearWording.writeFailed(backup: name)
            XCTAssertEqual(sentence, StartOfYearWording.writeFailed(backup: shownAs), name)
            XCTAssertTrue(sentence.contains(shownAs), "\(name): \(sentence)")
            XCTAssertFalse(sentence.contains(SharedMediaStore.smallBackupEnding), "\(name): \(sentence)")
        }
    }

    /// Import for Reference on a Backups row hands the sheet the backup's
    /// own zip. Every refusal sentence the sheet can show names a small
    /// backup as its whole twin; a zip chosen from elsewhere that is not a
    /// backup keeps its own name, exactly as today (review 1, M1).
    func testEveryImportRefusalNamesASmallBackupAsItsWholeTwin() {
        let small: String = "ICS3U_backup_2026-12-06_101500_menu-section2_shared-media.zip"
        let whole: String = "ICS3U_backup_2026-12-06_101500_menu-section2.zip"
        let chosenElsewhere: String = "Last year's ICS3U.zip"
        let sentencesForSmall: [(builder: String, sentence: String)] =
            SharedMediaContractTests.everyImportRefusalNaming(small)
        let sentencesForWhole: [(builder: String, sentence: String)] =
            SharedMediaContractTests.everyImportRefusalNaming(whole)
        let sentencesForElsewhere: [(builder: String, sentence: String)] =
            SharedMediaContractTests.everyImportRefusalNaming(chosenElsewhere)
        XCTAssertEqual(sentencesForSmall.count, 6)
        var index: Int = 0
        while index < sentencesForSmall.count {
            let builder: String = sentencesForSmall[index].builder
            let sentence: String = sentencesForSmall[index].sentence
            XCTAssertEqual(sentence, sentencesForWhole[index].sentence, builder)
            XCTAssertTrue(sentence.contains(whole), "\(builder): \(sentence)")
            XCTAssertFalse(sentence.contains("shared-media"), "\(builder): \(sentence)")
            XCTAssertTrue(
                sentencesForElsewhere[index].sentence.contains(chosenElsewhere),
                "\(builder): \(sentencesForElsewhere[index].sentence)"
            )
            index += 1
        }
    }

    /// The same, through the door the sheet calls: a small backup that
    /// cannot be opened is refused by its whole twin's name, and a zip from
    /// elsewhere by its own.
    func testAnImportFromASmallBackupIsRefusedByItsWholeTwinsName() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ImportRefusal-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        let small: URL = folder.appendingPathComponent("ICS3U_backup_2026-12-06_101500_shared-media.zip")
        let elsewhere: URL = folder.appendingPathComponent("Last year's ICS3U.zip")
        try Data("not a zip".utf8).write(to: small)
        try Data("not a zip".utf8).write(to: elsewhere)

        let smallOutcome: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(small, into: folder)
        XCTAssertEqual(
            smallOutcome,
            .refused(ReferenceImportWording.zipCouldNotBeOpened(zip: "ICS3U_backup_2026-12-06_101500.zip"))
        )
        if case .refused(let sentence) = smallOutcome {
            XCTAssertTrue(sentence.hasPrefix("ICS3U_backup_2026-12-06_101500.zip "), sentence)
        }
        let elsewhereOutcome: ReferenceZipSource.Outcome = ReferenceZipSource.openNow(elsewhere, into: folder)
        if case .refused(let sentence) = elsewhereOutcome {
            XCTAssertTrue(sentence.hasPrefix("Last year's ICS3U.zip "), sentence)
        } else {
            XCTFail("a file that is not a zip was opened")
        }
    }

    /// The sheet's reading view shows the chosen zip's name while it reads;
    /// every `Text` that shows the chosen file goes through the one function
    /// (review 1, M1). Code lines only: a comment neither passes nor fails it.
    func testTheImportSheetShowsTheChosenZipByItsShownName() throws {
        let sourceURL: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("QuartzTeachers/Views/Wizard/ImportCoursesForReferenceSheet.swift")
        let source: String = try String(contentsOf: sourceURL, encoding: .utf8)
        var lineNumber: Int = 0
        var textsOfTheChosenFile: Int = 0
        for line in source.components(separatedBy: "\n") {
            lineNumber += 1
            var code: String = line
            if let commentStart = code.range(of: "//") {
                code = String(code[code.startIndex..<commentStart.lowerBound])
            }
            if code.contains("Text(") && code.contains("chosenURL") {
                textsOfTheChosenFile += 1
                XCTAssertTrue(
                    code.contains("BackupItem.nameAsShown(chosenURL.lastPathComponent)"),
                    "ImportCoursesForReferenceSheet.swift:\(lineNumber) shows the chosen file's real name"
                )
            }
        }
        XCTAssertEqual(textsOfTheChosenFile, 1, "the reading view's name was not found")
    }

    // MARK: - Functions

    /// Every import refusal that names the chosen zip, by builder.
    static func everyImportRefusalNaming(_ zip: String) -> [(builder: String, sentence: String)] {
        var sentences: [(builder: String, sentence: String)] = []
        sentences.append((
            builder: "zipCouldNotBeOpened", sentence: ReferenceImportWording.zipCouldNotBeOpened(zip: zip)
        ))
        sentences.append((
            builder: "zipIsNotSafeToOpen", sentence: ReferenceImportWording.zipIsNotSafeToOpen(zip: zip)
        ))
        sentences.append((
            builder: "zipHoldsSeveralCourses", sentence: ReferenceImportWording.zipHoldsSeveralCourses(zip: zip)
        ))
        sentences.append((
            builder: "zipIsFarLargerThanACourse",
            sentence: ReferenceImportWording.zipIsFarLargerThanACourse(zip: zip)
        ))
        sentences.append((
            builder: "zipNeedsMoreRoom", sentence: ReferenceImportWording.zipNeedsMoreRoom(zip: zip)
        ))
        sentences.append((
            builder: "zipHoldsNoCourse", sentence: ReferenceImportWording.zipHoldsNoCourse(zip: zip)
        ))
        return sentences
    }

    /// The sentences that still name the file: ruling 211.23 does not list
    /// them.
    static let buildersThatNameTheFile: [String] = [
        "StartOfYearWording.writeFailed",
    ]

    /// Every sentence a teacher (or an assistant speaking for one) reads
    /// that names a backup, filled with `fileName`, each with
    /// the builder's name for a failing line (785b-5a-2).
    @MainActor
    static func everySentenceNaming(_ fileName: String) -> [(builder: String, sentence: String)] {
        var sentences: [(builder: String, sentence: String)] = []
        sentences.append((builder: "StartOfYearWording.takeThisBack",
                          sentence: StartOfYearWording.takeThisBack(backup: fileName)))
        sentences.append((builder: "StartOfYearWording.writeFailed",
                          sentence: StartOfYearWording.writeFailed(backup: fileName)))
        sentences.append((builder: "StartOfYearWording.restoreOffer",
                          sentence: StartOfYearWording.restoreOffer(course: "ICS3U", backup: fileName)))
        sentences.append((builder: "CopyPageWording.theBackupTaken",
                          sentence: CopyPageWording.theBackupTaken(course: "ICS3U", named: fileName)))
        sentences.append((builder: "AssistWording.thePlaceForTheCopyIsStillTaken",
                          sentence: AssistWording.thePlaceForTheCopyIsStillTaken(page: "Day 2", backupNamed: fileName)))
        sentences.append((builder: "AssistWording.theCopyCouldNotBeMadeHidden",
                          sentence: AssistWording.theCopyCouldNotBeMadeHidden(
                            page: "Day 2", as: "Day 3", backupNamed: fileName
                          )))
        sentences.append((builder: "AssistWording.backedUpCourse",
                          sentence: AssistWording.backedUpCourse(course: "ICS3U", to: fileName)))
        sentences.append((builder: "AssistSectionRestore.Problem.unreadableBackup",
                          sentence: AssistSectionRestore.Problem.unreadableBackup(fileName).errorDescription ?? ""))
        sentences.append((builder: "AssistWording.backedUpFirstThenTheWayBack",
                          sentence: AssistWording.backedUpFirstThenTheWayBack(fileName)))
        return sentences
    }

    /// The two wording keys that fill `{CODE}` and `{WHEN}` for a name that
    /// does not read, rather than being a case's sentence (785b-4, LOW 2).
    static let notReadKeys: [String] = ["codeNotRead", "whenNotRead"]

    /// Back Up Now's own title and message (#785 MP3), which no store case
    /// says: the alert a plain failed Back Up Now shows.
    static let backUpNowKeys: [String] = ["backupCouldNotBeSavedTitle", "backupCouldNotBeSaved"]

    /// A case's sentence as Windows says it, where only a program's name
    /// differs (#912 night-6): no Mac case says it.
    static let windowsOnlyKeys: [String] = ["mediaFolderUnreadableOnWindows"]

    /// `backups.sharedMedia.wording`, every key a sentence.
    static func storeWording() throws -> [String: String] {
        let shared: [String: Any] = try sharedMedia()
        return try XCTUnwrap(shared["wording"] as? [String: String], "No backups.sharedMedia.wording")
    }

    /// The words of a sentence, lowercased, split at anything not a letter
    /// or a digit.
    static func lowercaseWords(in sentence: String) -> [String] {
        var words: [String] = []
        var current: String = ""
        for character in sentence.lowercased() {
            if character.isLetter || character.isNumber {
                current.append(character)
            } else {
                if !current.isEmpty {
                    words.append(current)
                }
                current = ""
            }
        }
        if !current.isEmpty {
            words.append(current)
        }
        return words
    }

    /// The contract key of each case. No `default`: a case added later
    /// without a key does not compile.
    static func contractKey(for problem: SharedMediaStore.Problem) -> String {
        switch problem {
        case .notASmallBackupName:
            return "notASmallBackupName"
        case .nameAlreadyTaken:
            return "nameAlreadyTaken"
        case .mediaUnreadable:
            return "mediaUnreadable"
        case .mediaFolderUnreadable:
            return "mediaFolderUnreadable"
        case .mediaNameCannotBeKept:
            return "mediaNameCannotBeKept"
        case .mediaChangedWhileBeingSaved:
            return "mediaChangedWhileBeingSaved"
        case .storeCopyDidNotMatch:
            return "copyDidNotMatch"
        case .mediaHasTooManyEntries:
            return "tooManyEntries"
        case .couldNotSave:
            return "couldNotSave"
        case .backupFolderUnreadable:
            return "backupFolderUnreadable"
        case .backupDidNotReadBack:
            return "backupDidNotReadBack"
        case .restoreFolderUnreadable:
            return "restoreFolderUnreadable"
        case .couldNotMakeAFolder:
            return "couldNotMakeAFolder"
        case .listUnreadable:
            return "listUnreadable"
        case .couldNotKeepForUndo:
            return "couldNotKeepForUndo"
        case .mediaNotPutBack:
            return "mediaNotPutBack"
        }
    }

    /// One sample of every case, with the value each placeholder takes. The
    /// backup's name is a small backup's real file name, suffix and all, and
    /// `{CODE}` and `{WHEN}` are what the Backups list shows for it: its
    /// Course and Made columns (`BackupItem`), never the file name (THE
    /// MODEL, lines 1 and 4; review 1, MEDIUM 1).
    @MainActor
    static func everyProblemSample() throws -> [(problem: SharedMediaStore.Problem, values: [String: String])] {
        let name: String = "ICS3U_backup_2026-12-06_101500_shared-media.zip"
        let listed: BackupItem? = BackupItem.from(
            fileURL: URL(fileURLWithPath: "/x/ICS3U_backup_2026-12-06_101500.zip"), courseCode: "ICS3U"
        )
        let when: String = try XCTUnwrap(listed?.whenDescription, "the sample's name no longer reads as a backup")
        let shown: [String: String] = ["{CODE}": "ICS3U", "{WHEN}": when]
        let path: String = "Media/Unit 1/diagram.png"
        return [
            (.notASmallBackupName("ICS3U 2026-12-06.zip"), [:]),
            (.nameAlreadyTaken(name), shown),
            (.mediaUnreadable(path), ["{PATH}": path]),
            (.mediaFolderUnreadable("Unit 1"), ["{PATH}": "Unit 1"]),
            (.mediaNameCannotBeKept(path), ["{PATH}": path]),
            (.mediaChangedWhileBeingSaved(path), ["{PATH}": path]),
            (.storeCopyDidNotMatch(path), ["{PATH}": path]),
            (.mediaHasTooManyEntries(200_000), ["{COUNT}": 200_000.formatted()]),
            (.couldNotSave(SharedMediaContractTests.rawProgramMessage), [:]),
            (.backupFolderUnreadable, [:]),
            (.backupDidNotReadBack, [:]),
            (.restoreFolderUnreadable, [:]),
            (.couldNotMakeAFolder("Media/Unit 1"), ["{PATH}": "Media/Unit 1"]),
            (.listUnreadable(name), shown),
            (.couldNotKeepForUndo("step-1"), [:]),
            (.mediaNotPutBack(name), shown)
        ]
    }

    /// What `run` reports when a program cannot start: Plantoir's trail
    /// text, never a teacher's (THE MODEL, line 4).
    static let rawProgramMessage: String = "could not start /usr/bin/zip"

    static func sharedMedia() throws -> [String: Any] {
        let backups: [String: Any] = try contract("course-management.json", key: "backups")
        return try XCTUnwrap(backups["sharedMedia"] as? [String: Any], "No backups.sharedMedia in course-management.json")
    }

    /// One top-level key of one file in `contracts/`.
    static func contract(_ file: String, key: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("contracts")
            .appendingPathComponent(file)
        let all: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: try Data(contentsOf: url)) as? [String: Any]
        )
        return try XCTUnwrap(all[key] as? [String: Any], "No \(key) in \(file)")
    }

    /// A single letter a to f is a checksum of 64 of that letter.
    static func checksum(_ token: String) -> String? {
        if token.count == 1 {
            return String(repeating: token, count: 64)
        }
        return nil
    }

    static func entryPath(_ token: String) -> String {
        if let checksum = checksum(token) {
            return "\(checksum.prefix(2))/\(checksum)"
        }
        return "aa/\(token)"
    }

    static func checksums(_ any: Any?) -> Set<String> {
        var result: Set<String> = []
        for token in (any as? [String]) ?? [] {
            if let checksum = checksum(token) {
                result.insert(checksum)
            }
        }
        return result
    }

    static func inputs(of testCase: [String: Any], now: Date) throws -> SharedMediaSweepRule.Inputs {
        var entries: [SharedMediaSweepRule.StoreEntry] = []
        for token in try XCTUnwrap(testCase["store"] as? [String]) {
            entries.append(SharedMediaSweepRule.StoreEntry(
                relativePath: entryPath(token),
                checksum: checksum(token),
                isUnfinishedCopy: token.hasPrefix(".incoming-")
            ))
        }
        var backups: [SharedMediaSweepRule.BackupSeen] = []
        var index: Int = 0
        for backup in (testCase["backups"] as? [[String: Any]]) ?? [] {
            let unreadable: Bool = (backup["unreadable"] as? Bool) ?? false
            var seen: SharedMediaSweepRule.BackupSeen = SharedMediaSweepRule.BackupSeen(
                name: "backup\(index)", checksums: unreadable ? nil : checksums(backup["lists"])
            )
            seen.host = backup["computer"] as? String == "another" ? "ANOTHER" : "THIS"
            backups.append(seen)
            index += 1
        }
        var withoutZips: [SharedMediaSweepRule.ListWithoutItsZip] = []
        var firstSeen: [String: Date] = [:]
        index = 0
        for list in (testCase["listsWithoutTheirZips"] as? [[String: Any]]) ?? [] {
            let hours: Double = try XCTUnwrap(list["hoursAgo"] as? NSNumber).doubleValue
            var withoutZip: SharedMediaSweepRule.ListWithoutItsZip = SharedMediaSweepRule.ListWithoutItsZip(
                fileName: "withoutZip\(index)", writtenAt: now.addingTimeInterval(-hours * 3600),
                checksums: checksums(list["lists"])
            )
            if let computer = list["computer"] as? String {
                withoutZip.host = computer == "this" ? "THIS" : "ANOTHER"
            }
            if let seenHours = list["firstSeenHoursAgo"] as? NSNumber {
                firstSeen["withoutZip\(index)"] = now.addingTimeInterval(-seenHours.doubleValue * 3600)
            }
            withoutZips.append(withoutZip)
            index += 1
        }
        var holds: [SharedMediaSweepRule.HoldSeen] = []
        index = 0
        for list in (testCase["undoLists"] as? [[String: Any]]) ?? [] {
            let days: Double = try XCTUnwrap(list["daysAgo"] as? NSNumber).doubleValue
            if let seenDays = list["firstSeenDaysAgo"] as? NSNumber {
                firstSeen["undo\(index)"] = now.addingTimeInterval(-seenDays.doubleValue * 86_400)
            }
            let host: String = list["computer"] as? String == "this" ? "THIS" : "ANOTHER"
            holds.append(SharedMediaSweepRule.HoldSeen(
                fileName: "undo\(index)",
                hold: SharedMediaHold(
                    kind: .undo, id: "step\(index)", writtenAt: now.addingTimeInterval(-days * 86_400),
                    host: host, pid: 0, checksums: checksums(list["lists"])
                ),
                writerIsRunningHere: false
            ))
            index += 1
        }
        index = 0
        for list in (testCase["pendingLists"] as? [[String: Any]]) ?? [] {
            let hours: Double = try XCTUnwrap(list["hoursAgo"] as? NSNumber).doubleValue
            let host: String = list["computer"] as? String == "this" ? "THIS" : "ANOTHER"
            var hold: SharedMediaHold = SharedMediaHold(
                kind: .pending, id: "pending\(index)", writtenAt: now.addingTimeInterval(-hours * 3600),
                host: host, pid: 4321, checksums: checksums(list["lists"])
            )
            if let finished = list["finishedHoursAgo"] as? NSNumber {
                hold.finishedAt = now.addingTimeInterval(-finished.doubleValue * 3600)
            }
            if let seenHours = list["firstSeenHoursAgo"] as? NSNumber {
                firstSeen["pending\(index)"] = now.addingTimeInterval(-seenHours.doubleValue * 3600)
            }
            holds.append(SharedMediaSweepRule.HoldSeen(
                fileName: "pending\(index)",
                hold: hold,
                writerIsRunningHere: try XCTUnwrap(list["running"] as? Bool)
            ))
            index += 1
        }
        var unreadable: [String] = []
        let unreadableCount: Int = (testCase["unreadableListFiles"] as? Int) ?? 0
        for number in 0..<unreadableCount {
            unreadable.append("lists/unreadable\(number).json")
        }
        var since: [String: Date] = [:]
        for (token, hours) in try XCTUnwrap(testCase["unneededSinceHoursAgo"] as? [String: Any]) {
            let hoursAgo: Double = try XCTUnwrap(hours as? NSNumber).doubleValue
            since[entryPath(token)] = now.addingTimeInterval(-hoursAgo * 3600)
        }
        var leftovers: [SharedMediaSweepRule.Leftover] = []
        for leftover in (testCase["leftovers"] as? [[String: Any]]) ?? [] {
            let hours: Double = try XCTUnwrap(leftover["hoursAgo"] as? NSNumber).doubleValue
            leftovers.append(SharedMediaSweepRule.Leftover(
                path: try XCTUnwrap(leftover["path"] as? String), modified: now.addingTimeInterval(-hours * 3600)
            ))
        }
        var inputs: SharedMediaSweepRule.Inputs = SharedMediaSweepRule.Inputs(
            storeEntries: entries,
            backups: backups,
            listsWithoutTheirZips: withoutZips,
            holds: holds,
            unreadableListFiles: unreadable,
            unneededSince: since,
            now: now,
            thisComputer: "THIS"
        )
        inputs.sharedWithAnotherComputer = (testCase["sharedWithAnotherComputer"] as? Bool) ?? false
        inputs.anotherComputersSweepRecordIsThere = (testCase["anotherComputersSweepRecord"] as? Bool) ?? false
        inputs.listsFirstSeen = firstSeen
        inputs.leftovers = leftovers
        return inputs
    }
}

/// The backup-name reader every RELEASED Plantoir carries: copied from
/// `BackupItem.from` at v1.9.3 (the same in this part since v1.0.0, checked
/// by the #785 plan review). Frozen on purpose: when 785b teaches the app to
/// list small backups, this goes on saying what an older version does with
/// one, which is the guard that matters. Extend it if a later release
/// changes the reader; never replace it.
enum FrozenBackupNames {

    // MARK: - Functions

    static func isListed(_ fileName: String, courseCode: String) -> Bool {
        let url: URL = URL(fileURLWithPath: "/x").appendingPathComponent(fileName)
        if url.pathExtension.lowercased() != "zip" {
            return false
        }
        let name: String = url.deletingPathExtension().lastPathComponent
        let expectedPrefix: String = "\(courseCode)_backup_"
        if !name.hasPrefix(expectedPrefix) {
            return false
        }
        let remainder: String = String(name.dropFirst(expectedPrefix.count))
        let pieces: [String] = remainder.components(separatedBy: "_")
        if pieces.count < 2 || pieces.count > 3 {
            return false
        }
        var timePiece: String = pieces[1]
        if let dash = timePiece.firstIndex(of: "-") {
            let counter: String = String(timePiece[timePiece.index(after: dash)...])
            guard let number = Int(counter), number >= 2 else {
                return false
            }
            timePiece = String(timePiece[..<dash])
        }
        if ArchiveStamp.moment(from: pieces[0] + "_" + timePiece) == nil {
            return false
        }
        if pieces.count == 3 {
            let piece: String = pieces[2]
            let makers: [String] = ["assistant-section", "menu-section"]
            for maker in makers where piece.hasPrefix(maker) {
                if Int(piece.dropFirst(maker.count)) != nil {
                    return true
                }
            }
            return false
        }
        return true
    }
}
