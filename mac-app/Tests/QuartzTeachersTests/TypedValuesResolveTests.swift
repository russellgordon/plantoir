import SwiftUI
import XCTest
@testable import QuartzTeachers

/// #986 d: when an edit ends, an emptied course name stays empty, in the
/// field and in the file (Russell, 2026-12-23), and a custom domain that
/// cannot be an address has gone back to the last good one, with nothing said
/// (`contracts/course-management.json` → `defaultCourseName.whenEmptied`;
/// `contracts/shared-rules.json` → `savingSettings.customDomainAtTheEndOfAnEdit`).
@MainActor
final class TypedValuesResolveTests: XCTestCase {

    // MARK: - Stored properties

    var listFolder: URL = FileManager.default.temporaryDirectory

    var root: URL = FileManager.default.temporaryDirectory

    var previousTrail: ProblemReportStore = ActivityTrail.store

    var session: CourseSettingsSession = CourseSettingsSession()

    // MARK: - Setting up

    override func setUp() async throws {
        previousTrail = ActivityTrail.store
        startAfresh()
    }

    override func tearDown() async throws {
        UndoJournalLocation.folderOverride = nil
        ActivityTrail.store = previousTrail
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
    }

    // MARK: - Helpers

    /// A working folder, an Undo list and a page of their own, for each case.
    func startAfresh() {
        try? FileManager.default.removeItem(at: listFolder)
        try? FileManager.default.removeItem(at: root)
        let unique: String = UUID().uuidString
        listFolder = FileManager.default.temporaryDirectory
            .appendingPathComponent("typed-list-\(unique)", isDirectory: true)
        root = FileManager.default.temporaryDirectory
            .appendingPathComponent("typed-\(unique)", isDirectory: true)
        UndoJournalLocation.folderOverride = listFolder
        ActivityTrail.store = ProblemReportStore(folderURL: root.appendingPathComponent(".trail"))
        session = CourseSettingsSession()
    }

    func contract(_ fileName: String) throws -> [String: Any] {
        let url: URL = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
            .deletingLastPathComponent().appendingPathComponent("contracts/" + fileName)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as? [String: Any])
    }

    func domainRule() throws -> [String: Any] {
        let saving: [String: Any] = try XCTUnwrap(try contract("shared-rules.json")["savingSettings"] as? [String: Any])
        return try XCTUnwrap(saving["customDomainAtTheEndOfAnEdit"] as? [String: Any])
    }

    func journal() -> UndoJournal {
        return UndoJournal(folderURL: listFolder)
    }

    func stepCount() throws -> Int {
        return try journal().read().records.count
    }

    func onDisk(_ course: Course) throws -> [String: Any] {
        let data: Data = try Data(contentsOf: course.configFileURL)
        return try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    /// The course every case starts from, with these settings in its file
    /// (nil: the key is absent).
    func makeCourse(with settings: [String: Any?]) throws -> Course {
        let course: Course = try CourseSettingsGestureScript.makeCourse(in: root)
        var whole: [String: Any] = try onDisk(course)
        for (key, value) in settings {
            whole[key] = value
        }
        let data: Data = try JSONSerialization.data(withJSONObject: whole, options: [.prettyPrinted, .sortedKeys])
        try data.write(to: course.configFileURL)
        try course.configuration.reloadFromDisk(url: course.configFileURL)
        return course
    }

    /// Runs the main run loop until `isTrue`, or fails after ten seconds.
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

    func textField(holding text: String, in window: NSWindow) -> NSTextField? {
        for field in textFields(in: window.contentView) {
            if field.stringValue == text {
                return field
            }
        }
        return nil
    }

    func anEmptyFieldShows(_ placeholder: String, in window: NSWindow) -> Bool {
        for field in textFields(in: window.contentView) {
            let shown: String? = field.placeholderAttributedString?.string ?? field.placeholderString
            if field.stringValue.isEmpty && shown == placeholder {
                return true
            }
        }
        return false
    }

    func shown<Page: View>(_ page: Page) -> NSWindow {
        return window(showing: page.disclosureGroupStyle(OpenDisclosureGroupStyle()))
    }

    /// The page as it is, its Advanced opened and closed as the app does.
    func window<Page: View>(showing page: Page, height: CGFloat = 5000) -> NSWindow {
        let size: NSSize = NSSize(width: 900, height: height)
        let window: NSWindow = NSWindow(
            contentRect: NSRect(origin: .zero, size: size), styleMask: [.titled, .resizable],
            backing: .buffered, defer: false
        )
        window.isReleasedWhenClosed = false
        window.animationBehavior = .none
        window.contentView = NSHostingView(rootView: page)
        window.setFrameOrigin(TableHost.offScreenOrigin(for: size))
        window.orderFrontRegardless()
        return window
    }

    /// Replaces what a real field holds, as typing does, and returns its
    /// editor with the keyboard still in it.
    func type(
        _ text: String, over earlier: String, key: String, in window: NSWindow, autosave: SettingsAutosave
    ) async throws -> NSTextView {
        try await wait("the field is drawn", until: { return textField(holding: earlier, in: window) != nil })
        let field: NSTextField = try XCTUnwrap(textField(holding: earlier, in: window))
        XCTAssertTrue(window.makeFirstResponder(field))
        try await wait("the field has the keyboard", until: { return autosave.keysBeingTyped == [key] })
        let editor: NSTextView = try XCTUnwrap(field.currentEditor() as? NSTextView)
        editor.selectAll(nil)
        editor.insertText(text, replacementRange: editor.selectedRange())
        return editor
    }

    // MARK: - The contract's cases

    func testAnEmptiedNameStaysEmptyAndTheNameItsCodeGivesIsShown() async throws {
        let section: [String: Any] = try XCTUnwrap(try contract("course-management.json")["defaultCourseName"] as? [String: Any])
        let rule: [String: Any] = try XCTUnwrap(section["whenEmptied"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            startAfresh()
            let code: String = try XCTUnwrap(testCase["code"] as? String)
            let before: String = try XCTUnwrap(testCase["before"] as? String)
            let typed: String = try XCTUnwrap(testCase["typed"] as? String)
            let kept: String = try XCTUnwrap(testCase["kept"] as? String)
            let what: String = "\(code), “\(before)” to “\(typed)”"
            let course: Course = try makeCourse(with: ["course_code": code, "course_name": before])
            let autosave: SettingsAutosave = session.autosave(for: course)
            let field: UUID = UUID()

            autosave.editBegan(field: field, key: "course_name")
            course.configuration.courseName = typed
            autosave.valuesChanged()
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(course.configuration.courseName, typed, what + ": changed while being edited")
            XCTAssertEqual(try stepCount(), 0, what)

            autosave.fieldWasLeft(field: field)
            autosave.valuesChanged()
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(course.configuration.courseName, kept, what)
            XCTAssertEqual(try onDisk(course)["course_name"] as? String, kept, what)
            XCTAssertEqual(course.configuration.shownCourseName, try XCTUnwrap(testCase["expect"] as? String), what)
            XCTAssertEqual(try stepCount(), try XCTUnwrap(testCase["steps"] as? Int), what)
            if try stepCount() == 1 {
                XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1), what)
                XCTAssertEqual(try onDisk(course)["course_name"] as? String, before, what + ": Undo")
            }
        }
    }

    func testWhatCanBeAnAddress() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try domainRule()["canBeAnAddress"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let value: String = try XCTUnwrap(testCase["value"] as? String)
            XCTAssertEqual(CourseConfiguration.canBeAnAddress(value), try XCTUnwrap(testCase["expect"] as? Bool), value)
        }
    }

    /// Each case leaves the field, then presses Return in it instead.
    func testAnImpossibleDomainGoesBackToTheLastGoodOne() async throws {
        let cases: [[String: Any]] = try XCTUnwrap(try domainRule()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            for pressesReturn in [false, true] {
                startAfresh()
                let name: String = try XCTUnwrap(testCase["name"] as? String)
                let destination: String = try XCTUnwrap(testCase["destination"] as? String)
                let typed: String = try XCTUnwrap(testCase["typed"] as? String)
                let before: Any? = testCase["before"] is NSNull ? nil : testCase["before"]
                let after: Any? = testCase["after"] is NSNull ? nil : testCase["after"]
                let course: Course = try makeCourse(with: [
                    "deploy_target": "netlify",
                    "additional_deploy_targets": [["type": "cloudflare_pages"]],
                    "custom_domains": before,
                ])
                let bytesBefore: Data = try Data(contentsOf: course.configFileURL)
                let form: SectionSettingsView = SectionSettingsView(
                    configuration: course.configuration, sectionNumber: 1, showsAdvanced: .constant(false)
                )
                let autosave: SettingsAutosave = session.autosave(for: course)
                let field: UUID = UUID()

                autosave.editBegan(field: field, key: "custom_domains")
                form.customDomainBinding(forDestinationType: destination).wrappedValue = typed
                autosave.valuesChanged()
                await autosave.untilEverythingIsWritten()
                XCTAssertEqual(
                    course.configuration.customDomain(forSection: 1, destinationType: destination),
                    CourseConfiguration.normalizedCustomDomain(typed), name + ": changed while being edited"
                )
                XCTAssertEqual(try stepCount(), 0, name)

                if pressesReturn {
                    autosave.editEnded(field: field)
                } else {
                    autosave.fieldWasLeft(field: field)
                }
                autosave.valuesChanged()
                await autosave.untilEverythingIsWritten()
                XCTAssertTrue(CourseConfiguration.sameValue(course.configuration.values["custom_domains"], after), name)
                XCTAssertTrue(CourseConfiguration.sameValue(try onDisk(course)["custom_domains"], after), name)
                let steps: Int = try XCTUnwrap(testCase["steps"] as? Int)
                XCTAssertEqual(try stepCount(), steps, name)
                if steps == 0 {
                    XCTAssertEqual(try Data(contentsOf: course.configFileURL), bytesBefore, name)
                }
            }
        }
    }

    // MARK: - Beside other things

    /// Try Again finishes the edit in the field that has the keyboard, as
    /// Return does.
    func testTryAgainWritesTheEmptyNameEmpty() async throws {
        let course: Course = try makeCourse(with: ["course_name": "Computer Science"])
        let form: CourseSettingsView = CourseSettingsView(course: course, session: session)
        var failuresLeft: Int = 2
        let autosave: SettingsAutosave = SettingsAutosave(
            course: course,
            write: { (change: SettingsAutosave.Change) in
                if failuresLeft > 0 {
                    failuresLeft -= 1
                    return .failed(CocoaError(.fileWriteOutOfSpace))
                }
                return await form.writeAFinishedChange(change)
            },
            couldNotBeWritten: { (_: any Error) in }
        )
        let field: UUID = UUID()
        autosave.editBegan(field: field, key: "course_name")
        course.configuration.courseName = "Algorithms"
        autosave.editEnded(field: field)
        await autosave.untilEverythingIsWritten()
        XCTAssertTrue(autosave.hasSomethingToTryAgain, "the premise: the write failed")

        course.configuration.courseName = ""
        autosave.writeWhatWasNotKept(evenWhileEdited: true)
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try onDisk(course)["course_name"] as? String, "")
    }

    /// The same course in two windows: a domain that goes back in one writes
    /// nothing, so the other window's new domain stays in the file.
    func testGoingBackLeavesTheOtherWindowsDomainAlone() async throws {
        let first: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "custom_domains": ["sections": ["section1": ["netlify": "old.school.ca"]]],
        ])
        let second: Course = Course(
            code: first.code,
            directoryURL: first.directoryURL,
            configuration: try CourseConfiguration(contentsOf: first.configFileURL)
        )
        let otherSession: CourseSettingsSession = CourseSettingsSession()
        let firstAutosave: SettingsAutosave = session.autosave(for: first)
        let secondAutosave: SettingsAutosave = otherSession.autosave(for: second)

        let firstField: UUID = UUID()
        firstAutosave.editBegan(field: firstField, key: "custom_domains")
        first.configuration.setCustomDomain("new.school.ca", forSection: 1, destinationType: "netlify")
        firstAutosave.fieldWasLeft(field: firstField)
        await firstAutosave.untilEverythingIsWritten()

        let secondField: UUID = UUID()
        secondAutosave.editBegan(field: secondField, key: "custom_domains")
        second.configuration.setCustomDomain("nonsense", forSection: 1, destinationType: "netlify")
        secondAutosave.fieldWasLeft(field: secondField)
        await secondAutosave.untilEverythingIsWritten()

        XCTAssertEqual(second.configuration.customDomain(forSection: 1, destinationType: "netlify"), "old.school.ca")
        let written: CourseConfiguration = try CourseConfiguration(contentsOf: first.configFileURL)
        XCTAssertEqual(written.customDomain(forSection: 1, destinationType: "netlify"), "new.school.ca")
        XCTAssertEqual(try stepCount(), 1)
    }

    // MARK: - In a window

    /// The real name field, emptied: Return leaves it empty with its
    /// placeholder, one step, and the file holds no name. Undo reads the
    /// course again and the field shows the earlier name; filled with only
    /// spaces and left, it is empty again.
    func testTheRealNameFieldStaysEmptyBeforeAndAfterAnUndo() async throws {
        _ = try makeCourse(with: ["course_name": "Computer Science"])
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = root
        model.reloadCourses()
        let before: Course = try XCTUnwrap(model.courses.first)
        let window: NSWindow = shown(PageOfTheFirstCourse(workspace: model, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try await type(
            "", over: "Computer Science", key: "course_name", in: window, autosave: session.autosave(for: before)
        )
        try await wait("the form has it empty", until: { return before.configuration.courseName.isEmpty })
        XCTAssertEqual(try stepCount(), 0)
        editor.insertNewline(nil)
        try await wait("the file holds no name", until: { return try onDisk(before)["course_name"] as? String == "" })
        await session.autosave(for: before).untilEverythingIsWritten()
        XCTAssertEqual(try stepCount(), 1)
        XCTAssertTrue(anEmptyFieldShows("Intro to Comp Sci", in: window), "the field is empty, with its placeholder")
        XCTAssertNil(textField(holding: "Intro to Comp Sci", in: window), "Plantoir typed a name in")

        XCTAssertEqual(journal().undoNewest(resolveRoot: { _ in self.root }), .undone(seq: 1))
        WorkspaceModel.showTheResult(
            ofStepInFolderAt: UndoMenuFront.canonicalFolderPath(of: root), course: "ICS3U", chosenIn: model, in: [model]
        )
        let after: Course = try XCTUnwrap(model.courses.first)
        XCTAssertFalse(after === before, "the premise: the course is read again")
        try await wait("the form shows the new course", until: { return session.writesFor(after) })
        window.makeFirstResponder(nil)
        _ = try await type(
            "  ", over: "Computer Science", key: "course_name", in: window, autosave: session.autosave(for: after)
        )
        try await wait("the form has only spaces", until: { return after.configuration.courseName == "  " })
        window.makeFirstResponder(nil)
        try await wait("the file holds no name again", until: { return try onDisk(after)["course_name"] as? String == "" })
        try await wait("the field is empty again", until: { return anEmptyFieldShows("Intro to Comp Sci", in: window) })
        XCTAssertNil(textField(holding: "Intro to Comp Sci", in: window), "Plantoir typed a name in")
    }

    func testWhenTheDomainBoxIsMarked() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try domainRule()["markedCases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for one in cases {
            let found: String = one["found"] as? String ?? "old.school.ca"
            var box: CustomDomainEntry = CustomDomainEntry()
            var inTheBox: String = found
            if let typed = one["typed"] as? String {
                box.take(typed, setting: found)
                inTheBox = typed
            }
            if try XCTUnwrap(one["editHasEnded"] as? Bool) {
                box.editEnded()
            }
            let isMarked: Bool = try XCTUnwrap(one["marked"] as? Bool)
            XCTAssertEqual(box.isMarked(setting: found), isMarked, "\(one)")
            if isMarked {
                XCTAssertEqual(box.shown(setting: found), inTheBox, "\(one)")
            }
        }
        let wording: [String: Any] = try XCTUnwrap(try contract("shared-rules.json")["courseSettingsWording"] as? [String: Any])
        XCTAssertEqual(CourseSettingsWording.customDomainNotPossible, wording["customDomainNotPossible"] as? String)
    }

    /// Changed to another that cannot be an address, a found one is emptied,
    /// so the same words typed again are typed, not found: they stay.
    func testAFoundDomainTypedAgainAfterItWasEmptiedStaysMarked() {
        var box: CustomDomainEntry = CustomDomainEntry()
        box.take("my site", setting: "ics3u")
        box.editEnded()
        box.take("ics3u", setting: "")
        box.editEnded()
        XCTAssertEqual(box.shown(setting: ""), "ics3u")
        XCTAssertTrue(box.isMarked(setting: ""))
    }

    /// When Advanced opens by itself for a stored domain that cannot be an
    /// address, and that one the teacher closed is not opened again.
    func testWhenAdvancedOpensByItself() throws {
        let rule: [String: Any] = try XCTUnwrap(try domainRule()["advancedOpens"] as? [String: Any])
        let cases: [[String: Any]] = try XCTUnwrap(rule["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for one in cases {
            startAfresh()
            let name: String = try XCTUnwrap(one["name"] as? String)
            var sections: [String: Any] = [:]
            for (section, domain) in try XCTUnwrap(one["domains"] as? [String: String]) {
                sections["section" + section] = ["netlify": domain]
            }
            let course: Course = try makeCourse(with: ["deploy_target": "netlify", "custom_domains": ["sections": sections]])
            for step in try XCTUnwrap(one["steps"] as? [[String: Any]]) {
                if let section = step["shows"] as? Int {
                    session.sectionIsShown(section, of: course.configuration)
                } else {
                    session.showsAdvancedSectionSettings = false
                }
                XCTAssertEqual(session.showsAdvancedSectionSettings, try XCTUnwrap(step["open"] as? Bool), "\(name): \(step)")
            }
        }
    }

    /// Ruling 209.4: Course Settings opened from the sidebar shows the mark
    /// with nothing opened by the teacher, and Advanced closed stays closed
    /// when the form is drawn again.
    func testTheMarkIsSeenAsCourseSettingsOpens() async throws {
        let course: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "custom_domains": ["sections": ["section1": ["netlify": "ics3u"]]], "course_name": "Robotics",
        ])
        for isClosedByTheTeacher in [false, true] {
            let window: NSWindow = window(showing: CourseSettingsView(course: course, session: session))
            defer {
                window.orderOut(nil)
                window.close()
            }
            if isClosedByTheTeacher {
                try await wait("the form is drawn", until: { return textField(holding: "Robotics", in: window) != nil })
                XCTAssertFalse(session.showsAdvancedSectionSettings, "opened again over the teacher")
                XCTAssertFalse(isMarked(in: window))
            } else {
                try await wait("the box is there", until: { return textField(holding: "ics3u", in: window) != nil })
                try await wait("it is marked", until: { return isMarked(in: window) })
                session.showsAdvancedSectionSettings = false
                try await wait("Advanced closes", until: { return textField(holding: "ics3u", in: window) == nil })
            }
        }
    }

    /// Ruling 209.4: the banner's button opens Course Settings on its own
    /// section, with the mark there. Going to the course later by the sidebar
    /// is not sent to that section again.
    func testTheBannersButtonOpensTheSectionItIsAbout() async throws {
        _ = try makeCourse(with: [
            "course_name": "Robotics", "deploy_target": "netlify", "section_numbers": [1, 2],
            "custom_domains": ["sections": ["section2": ["netlify": "my-site"]]],
        ])
        try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
        let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        model.workspaceURL = root
        model.reloadCourses()
        let course: Course = try XCTUnwrap(model.courses.first)
        XCTAssertEqual(course.configuration.sectionNumbers, [1, 2], "the premise")

        model.openCourseSettings(courseCode: course.code, section: 2)
        XCTAssertEqual(model.selection, SidebarSelection.course(course.code))
        let window: NSWindow = window(showing: CourseDetailView(course: course).environment(model))
        defer {
            window.orderOut(nil)
            window.close()
        }
        try await wait("section 2's box is there", until: { return textField(holding: "my-site", in: window) != nil })
        try await wait("it is marked", until: { return isMarked(in: window) })
        XCTAssertNil(model.takeTheSectionToOpenOn(courseCode: course.code), "kept for the next time")

        let banner: String = try String(
            contentsOf: URL(fileURLWithPath: #filePath).deletingLastPathComponent().deletingLastPathComponent()
                .deletingLastPathComponent()
                .appendingPathComponent("QuartzTeachers/Views/Section/SectionDetailDeployAccount.swift"),
            encoding: .utf8
        )
        XCTAssertTrue(banner.contains("workspace.openCourseSettings(courseCode: course.code, section: sectionNumber)"))
    }

    /// Whether all of a real field is where the teacher can see it.
    func isInView(_ field: NSTextField?, in window: NSWindow) -> Bool {
        guard let field, let content = window.contentView else {
            return false
        }
        let frame: NSRect = field.convert(field.bounds, to: content)
        return field.visibleRect.height >= field.bounds.height && content.bounds.contains(frame)
    }

    func layOutAgain(_ window: NSWindow, height: CGFloat) {
        window.setContentSize(NSSize(width: 900, height: height))
        window.layoutIfNeeded()
        RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.1))
    }

    /// The scroll view the settings form is in.
    func formScroller(of field: NSTextField?) throws -> NSScrollView {
        return try XCTUnwrap(field?.enclosingScrollView, "the form does not scroll")
    }

    /// Ruling 209.4, in a window of the ordinary height: opened by the banner,
    /// the marked box is in view with nothing scrolled by the teacher; scrolled
    /// away, it is never brought back. Opened from the sidebar, the page
    /// starts at its top.
    func testOnlyTheBannerBringsTheMarkedBoxIntoViewAndOnlyOnce() async throws {
        for section in [1, 2] {
            for isTheBanner in [true, false] {
                startAfresh()
                let what: String = "section \(section), by the " + (isTheBanner ? "banner" : "sidebar")
                _ = try makeCourse(with: [
                    "course_name": "Robotics", "deploy_target": "netlify", "section_numbers": [1, 2],
                    "custom_domains": ["sections": ["section\(section)": ["netlify": "my-site"]]],
                ])
                try Data("#!/bin/bash\n".utf8).write(to: root.appendingPathComponent("preview.sh"))
                let model: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
                model.workspaceURL = root
                model.reloadCourses()
                let course: Course = try XCTUnwrap(model.courses.first)
                if isTheBanner {
                    model.openCourseSettings(courseCode: course.code, section: section)
                } else {
                    model.selection = SidebarSelection.course(course.code)
                }
                let window: NSWindow = window(showing: CourseDetailView(course: course).environment(model), height: 720)
                defer {
                    window.orderOut(nil)
                    window.close()
                }
                try await wait(what + ": the form is drawn", until: { return textField(holding: "Robotics", in: window) != nil })
                if isTheBanner {
                    try await wait(what + ": the marked box is in view", until: {
                        return isInView(textField(holding: "my-site", in: window), in: window)
                    })
                    XCTAssertFalse(isInView(textField(holding: "Robotics", in: window), in: window), what + ": the premise, a page longer than the window")
                    let scroller: NSScrollView = try formScroller(of: textField(holding: "my-site", in: window))
                    scroller.contentView.scroll(to: .zero)
                    scroller.reflectScrolledClipView(scroller.contentView)
                }
                // Laid out again, more than once, as a teacher at work would.
                for height: CGFloat in [700, 740, 720] {
                    layOutAgain(window, height: height)
                }
                XCTAssertTrue(isInView(textField(holding: "Robotics", in: window), in: window), what + ": the page was scrolled")
            }
        }
    }

    /// A found one changed, then another app chosen: the setting is emptied
    /// with the keyboard still in the box. The first words typed again stay.
    func testAFoundDomainEmptiedByLeavingPlantoirStaysWhenTypedAgain() async throws {
        let course: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "custom_domains": ["sections": ["section1": ["netlify": "ics3u"]]],
        ])
        let window: NSWindow = window(showing: CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let editor: NSTextView = try await type(
            "my site", over: "ics3u", key: "custom_domains", in: window, autosave: session.autosave(for: course)
        )
        try await wait("the form has it", until: {
            return course.configuration.customDomain(forSection: 1, destinationType: "netlify") == "my site"
        })
        AppDelegate().applicationDidResignActive(Notification(name: NSApplication.didResignActiveNotification))
        try await wait("the setting is emptied", until: {
            return course.configuration.customDomain(forSection: 1, destinationType: "netlify").isEmpty
        })
        await session.autosave(for: course).untilEverythingIsWritten()
        editor.selectAll(nil)
        editor.insertText("ics3u", replacementRange: editor.selectedRange())
        try await wait("the form has the first words", until: {
            return course.configuration.customDomain(forSection: 1, destinationType: "netlify") == "ics3u"
        })
        window.makeFirstResponder(nil)
        try await wait("the setting is empty again", until: {
            return course.configuration.customDomain(forSection: 1, destinationType: "netlify").isEmpty
        })
        try await wait("the box is marked", until: { return isMarked(in: window) })
        XCTAssertNotNil(textField(holding: "ics3u", in: window), "what was typed is gone")
    }

    /// Ruling 209.24D: a domain left half typed goes when Advanced is
    /// closed, whether its edit had ended or not, with nothing written;
    /// opened again, the box shows the setting.
    func testClosingAdvancedDropsADomainLeftHalfTyped() async throws {
        let course: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "custom_domains": ["sections": ["section1": ["netlify": "ics3u.school.ca"]]],
        ])
        let bytesBefore: Data = try Data(contentsOf: course.configFileURL)
        session.showsAdvancedSectionSettings = true
        let window: NSWindow = window(showing: CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let autosave: SettingsAutosave = session.autosave(for: course)
        for pressesReturn in [false, true] {
            let editor: NSTextView = try await type(
                "nowhere", over: "ics3u.school.ca", key: "custom_domains", in: window, autosave: autosave
            )
            try await wait("the form has it", until: {
                return course.configuration.customDomain(forSection: 1, destinationType: "netlify") == "nowhere"
            })
            if pressesReturn {
                editor.insertNewline(nil)
                try await wait("the box is marked", until: { return isMarked(in: window) })
            }
            session.showsAdvancedSectionSettings = false
            try await wait("the box goes", until: { return textField(holding: "nowhere", in: window) == nil })
            try await wait("its edit has ended", until: { return autosave.keysBeingTyped.isEmpty })
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(course.configuration.customDomain(forSection: 1, destinationType: "netlify"), "ics3u.school.ca")

            session.showsAdvancedSectionSettings = true
            try await wait("the box shows the setting", until: {
                return textField(holding: "ics3u.school.ca", in: window) != nil
            })
            XCTAssertNil(textField(holding: "nowhere", in: window), "what was half typed came back")
            XCTAssertFalse(isMarked(in: window))
            XCTAssertEqual(try Data(contentsOf: course.configFileURL), bytesBefore)
            XCTAssertEqual(try stepCount(), 0)
        }
    }

    /// The real domain field: what cannot be an address stays in the box,
    /// marked on Return and on leaving it, while the setting has the last
    /// good one and nothing is written. Corrected, the mark goes and it is
    /// one step.
    func testTheRealDomainFieldKeepsWhatWasTypedMarked() async throws {
        let course: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "custom_domains": ["sections": ["section1": ["netlify": "ics3u.school.ca"]]],
        ])
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let autosave: SettingsAutosave = session.autosave(for: course)
        var inTheBox: String = "ics3u.school.ca"
        for pressesReturn in [true, false] {
            let typed: String = pressesReturn ? "ics3u" : "ics3v"
            let editor: NSTextView = try await type(
                typed, over: inTheBox, key: "custom_domains", in: window, autosave: autosave
            )
            inTheBox = typed
            try await wait("the form has it", until: {
                return course.configuration.customDomain(forSection: 1, destinationType: "netlify") == typed
            })
            if pressesReturn {
                XCTAssertFalse(isMarked(in: window), "marked while typing")
                editor.insertNewline(nil)
            }
            window.makeFirstResponder(nil)
            try await wait("the setting has the last good one", until: {
                return course.configuration.customDomain(forSection: 1, destinationType: "netlify") == "ics3u.school.ca"
            })
            try await wait("the box is marked", until: { return isMarked(in: window) })
            XCTAssertNotNil(textField(holding: typed, in: window), "what was typed is gone")
            await autosave.untilEverythingIsWritten()
            XCTAssertEqual(try stepCount(), 0)
        }
        _ = try await type("cs.school.ca", over: inTheBox, key: "custom_domains", in: window, autosave: autosave)
        try await wait("the mark goes", until: { return !isMarked(in: window) })
        window.makeFirstResponder(nil)
        try await wait("the file has it", until: { return try stepCount() == 1 })
        XCTAssertEqual(course.configuration.customDomain(forSection: 1, destinationType: "netlify"), "cs.school.ca")
    }

    /// Whether the domain box says what is wrong.
    func isMarked(in window: NSWindow) -> Bool {
        return AccessibilityTree(ofWindowTitled: window.accessibilityTitle() ?? "").described().contains(CourseSettingsWording.customDomainNotPossible)
    }

    /// A domain that cannot be an address, saved by a released version: the
    /// real field shows it, marked from the start (ruling 209.4), and opening
    /// the page, or going through the field, writes nothing and leaves it marked. Something impossible typed over it leaves the
    /// setting empty, never with the stored one back.
    func testAStoredImpossibleDomainIsNeverTheLastGoodOne() async throws {
        let course: Course = try makeCourse(with: [
            "deploy_target": "netlify",
            "custom_domains": ["sections": ["section1": ["netlify": "ics3u"]]],
        ])
        let bytesBefore: Data = try Data(contentsOf: course.configFileURL)
        let window: NSWindow = shown(CourseSettingsView(course: course, session: session))
        defer {
            window.orderOut(nil)
            window.close()
        }
        let autosave: SettingsAutosave = session.autosave(for: course)
        try await wait("the field shows it", until: { return textField(holding: "ics3u", in: window) != nil })
        try await wait("it is marked from the start", until: { return isMarked(in: window) })
        let field: NSTextField = try XCTUnwrap(textField(holding: "ics3u", in: window))
        XCTAssertTrue(window.makeFirstResponder(field))
        try await wait("the field has the keyboard", until: { return autosave.keysBeingTyped == ["custom_domains"] })
        window.makeFirstResponder(nil)
        try await wait("the field was left", until: { return autosave.keysBeingTyped.isEmpty })
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(try Data(contentsOf: course.configFileURL), bytesBefore, "nothing was typed")
        XCTAssertTrue(isMarked(in: window), "left as it was found, it is no longer marked")
        XCTAssertEqual(course.configuration.customDomain(forSection: 1, destinationType: "netlify"), "ics3u")

        _ = try await type("my site", over: "ics3u", key: "custom_domains", in: window, autosave: autosave)
        try await wait("the form has it", until: {
            return course.configuration.customDomain(forSection: 1, destinationType: "netlify") == "my site"
        })
        window.makeFirstResponder(nil)
        try await wait("the field was left", until: { return autosave.keysBeingTyped.isEmpty })
        await autosave.untilEverythingIsWritten()
        XCTAssertEqual(course.configuration.customDomain(forSection: 1, destinationType: "netlify"), "")
        XCTAssertNotNil(textField(holding: "my site", in: window), "what was typed is gone")
        XCTAssertEqual(try stepCount(), 1)
    }
}
