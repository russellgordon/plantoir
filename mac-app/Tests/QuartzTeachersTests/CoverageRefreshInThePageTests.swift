import AppKit
import SwiftUI
import XCTest
@testable import QuartzTeachers

/// Make the Map Again driven through the REAL section page (#793, the 793b
/// fix review's H1): the real `SectionDetailView` in an `NSWindow` that is
/// never put on screen, with a stand-in `preview.sh` in the working folder.
/// The page starts a preview that "serves" (sleeps); the teacher's press on
/// the Coverage tab stops it, and the stand-in's stop takes a second, so
/// the old run's end, and the page's own readings of the record that it
/// brings, land DURING the stop, as they do on a teacher's Mac. The second
/// run writes `.build-id`, the map and its record, then the problems line.
///
/// To see it fail: delete the `starting` guard at the top of
/// `SectionCoverage.settle` (the code ccd76e83d shipped), and the press
/// starts no second run and the map is never made again.
@MainActor
final class CoverageRefreshInThePageTests: XCTestCase {

    // MARK: - Types

    /// The page, with its working folder, as the window gives it.
    struct Page: View {

        // MARK: - Stored properties

        let course: Course
        let workspace: WorkspaceModel

        // MARK: - Body

        var body: some View {
            SectionDetailView(course: course, sectionNumber: 1)
                .environment(workspace)
        }
    }

    // MARK: - Stored properties

    private var rootURL: URL?

    // MARK: - Functions

    override func setUp() async throws {
        // The store is put back before the folder goes (#978 follow-ups).
        useThrowawayTrail(prefix: "coverage-refresh-trail")
        SectionCoverage.shared.reset()
        SectionProblems.shared.reset()
    }

    override func tearDown() async throws {
        SectionCoverage.shared.reset()
        SectionProblems.shared.reset()
        if let rootURL {
            try? FileManager.default.removeItem(at: rootURL)
        }
    }

    private func runUntil(timeout: TimeInterval, _ condition: () -> Bool) -> Bool {
        let end: Date = Date(timeIntervalSinceNow: timeout)
        while Date() < end {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.02))
        }
        return condition()
    }

    /// The stand-in launcher. `--stop` takes a second, as the real stop
    /// mode takes seconds. The first run serves the map that is already
    /// there; every later run is a build that writes its own.
    static let standIn: String = """
        #!/bin/bash
        here="$(cd "$(dirname "$0")" && pwd)"
        log="$here/.stand-in-log"
        for word in "$@"; do
          if [ "$word" = "--stop" ]; then
            echo stop >> "$log"
            sleep 1
            exit 0
          fi
        done
        port=8081
        previous=""
        for word in "$@"; do
          if [ "$previous" = "--port" ]; then
            port="$word"
          fi
          previous="$word"
        done
        echo run >> "$log"
        runs=$(grep -c '^run$' "$log")
        out="$here/courses/$1/.merged_output/section$2"
        mkdir -p "$out/public"
        if [ "$runs" -ge 2 ]; then
          id="build-$runs"
          printf '%s\\n' "$id" > "$out/.build-id"
          printf '<p>map</p>' > "$out/.coverage-tab/map-$id.html"
          printf '{"version": 1, "buildId": "%s", "page": "map-%s.html", "startedNs": null, "maps": [{"title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 2, "notYetAddressed": 1, "pages": {}}]}' "$id" "$id" > "$out/.coverage-tab/about.json"
          echo "PLANTOIR_PROBLEMS: {\\"course\\": \\"$1\\", \\"section\\": $2, \\"buildId\\": \\"$id\\", \\"rows\\": 0}"
        fi
        echo "Preview will be available at: http://127.0.0.1:$port"
        printf '<p>site %s</p>' "$runs" > "$out/public/index.html"
        echo "Launching Quartz preview"
        echo "Started a Quartz server"
        echo "PLANTOIR_SITE_LANDED: {\\"course\\":\\"$1\\",\\"section\\":$2}"
        exec /usr/bin/python3 -m http.server "$port" --bind 127.0.0.1 --directory "$out/public"
        """

    private func runs(in folder: URL) -> (runs: Int, stops: Int) {
        let text: String = (try? String(contentsOf: folder.appendingPathComponent(".stand-in-log"), encoding: .utf8)) ?? ""
        var runs: Int = 0
        var stops: Int = 0
        for line in text.components(separatedBy: "\n") {
            if line == "run" {
                runs += 1
            } else if line == "stop" {
                stops += 1
            }
        }
        return (runs: runs, stops: stops)
    }

    // MARK: - Tests

    /// #811: the course's settings change while the section's page is up, as
    /// an Undo or another window's Course Settings changes them, and the tab
    /// says so without the app being left and come back to.
    ///
    /// To see it fail: delete the `lastSavedData` watcher in
    /// `watchingTheCoverageTab`.
    func testASettingSavedWhileThePageIsUpIsSaid() throws {
        let root: URL = try FixtureWorkspace.materialize()
        rootURL = root
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: root.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        let settings: URL = course.directoryURL.appendingPathComponent("course_config.json")
        var values: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: Data(contentsOf: settings)) as? [String: Any]
        )
        values["graded_folders"] = ["Tasks"]
        for key in ["curriculum_folders", "curriculum_folder", "class_folder", "excluded_items"] {
            values.removeValue(forKey: key)
        }
        try JSONSerialization.data(withJSONObject: values).write(to: settings)
        try course.configuration.reloadFromDisk(url: settings)

        let output: URL = CoverageTab.sectionOutput(courseFolder: course.directoryURL, sectionNumber: 1)
        try? FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent(BuildOutputLocation.linkName))
        let coverageFolder: URL = output.appendingPathComponent(CoverageTab.folderName, isDirectory: true)
        try FileManager.default.createDirectory(at: coverageFolder, withIntermediateDirectories: true)
        try Data("build-1\n".utf8).write(to: output.appendingPathComponent(CoverageTab.buildIdName))
        try Data("<p>map</p>".utf8).write(to: coverageFolder.appendingPathComponent("map-build-1.html"))
        var names: [String] = []
        for name in try FileManager.default.contentsOfDirectory(atPath: course.directoryURL.path) {
            if !name.hasPrefix(".") {
                names.append(name)
            }
        }
        let marker: URL = output.appendingPathComponent(".build-started.pending")
        try Data().write(to: marker)
        let attributes: [FileAttributeKey: Any] = try FileManager.default.attributesOfItem(atPath: marker.path)
        let started: Date = try XCTUnwrap(attributes[.modificationDate] as? Date)
        let record: [String: Any] = [
            "version": 1, "buildId": "build-1", "page": "map-build-1.html",
            "startedNs": NSNumber(value: Int64(started.timeIntervalSince1970 * 1_000_000_000)),
            "topNames": names,
            "madeWith": [
                "marks": ["chosen": ["Tasks"], "used": ["Tasks"]],
                "curriculum": ["chosen": NSNull(), "used": ["Curriculum"]],
                "classPages": ["chosen": NSNull(), "used": ["All Classes"]],
                "takenOut": ["shared": [String](), "perSection": [String]()],
            ],
            "maps": [
                ["title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 2, "notYetAddressed": 2,
                 "pages": [String: String]()],
            ],
        ]
        try JSONSerialization.data(withJSONObject: record)
            .write(to: coverageFolder.appendingPathComponent(CoverageTab.recordName))

        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 900, height: 700),
            styleMask: [.titled, .resizable],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSHostingView<Page> = NSHostingView(rootView: Page(course: course, workspace: workspace))
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        defer {
            window.contentView = nil
            window.close()
        }

        let coverage: SectionCoverage = SectionCoverage.shared
        let key: String = coverage.key(folder: root, course: course, sectionNumber: 1)
        XCTAssertTrue(runUntil(timeout: 20) {
            host.layoutSubtreeIfNeeded()
            return coverage.entry(key).walkedFor == "build-1"
        }, "the page read its map")
        XCTAssertEqual(coverage.entry(key).changed, CoverageChange.none, "nothing has changed yet")

        values["graded_folders"] = ["Tasks", "Tests"]
        try JSONSerialization.data(withJSONObject: values).write(to: settings)
        try course.configuration.reloadFromDisk(url: settings)
        XCTAssertTrue(runUntil(timeout: 20) {
            host.layoutSubtreeIfNeeded()
            return coverage.entry(key).changed == .settings
        }, "a folder ticked under Marks is said (\(coverage.entry(key).changed))")
    }

    func testAPressWithAPreviewServingStopsItAndMakesTheMapAgain() throws {
        let root: URL = try FixtureWorkspace.materialize()
        rootURL = root
        try CoverageRefreshInThePageTests.standIn.write(to: root.appendingPathComponent("preview.sh"), atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: root.appendingPathComponent("preview.sh").path)
        let courses: [Course] = try WorkspaceModel.discoverCourses(in: root.appendingPathComponent("courses"))
        let course: Course = try XCTUnwrap(courses.first)
        // The map an earlier build made, beside a real (not linked) output.
        let output: URL = CoverageTab.sectionOutput(courseFolder: course.directoryURL, sectionNumber: 1)
        try? FileManager.default.removeItem(at: course.directoryURL.appendingPathComponent(BuildOutputLocation.linkName))
        let coverageFolder: URL = output.appendingPathComponent(CoverageTab.folderName, isDirectory: true)
        try FileManager.default.createDirectory(at: coverageFolder, withIntermediateDirectories: true)
        try Data("build-1\n".utf8).write(to: output.appendingPathComponent(CoverageTab.buildIdName))
        try Data("<p>map</p>".utf8).write(to: coverageFolder.appendingPathComponent("map-build-1.html"))
        try Data("""
            {"version": 1, "buildId": "build-1", "page": "map-build-1.html", "startedNs": null,
             "maps": [{"title": "Curriculum Coverage", "folder": "Curriculum", "expectations": 2, "notYetAddressed": 2, "pages": {}}]}
            """.utf8).write(to: coverageFolder.appendingPathComponent(CoverageTab.recordName))

        let workspace: WorkspaceModel = WorkspaceModel(defaults: TestDefaults.make())
        workspace.workspaceURL = root
        let window: NSWindow = NSWindow(
            contentRect: NSRect(x: -7000, y: -7000, width: 900, height: 700),
            styleMask: [.titled, .resizable],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        let host: NSHostingView<Page> = NSHostingView(rootView: Page(course: course, workspace: workspace))
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        defer {
            window.contentView = nil
            window.close()
        }

        let registry: SectionWindowControllers = SectionWindowControllers.shared
        XCTAssertTrue(runUntil(timeout: 10) {
            registry.controller(folderPath: root.path, courseCode: course.code, sectionNumber: 1) != nil
        }, "the page registered itself")
        let controller: SectionWindowControllers.Controller = try XCTUnwrap(
            registry.controller(folderPath: root.path, courseCode: course.code, sectionNumber: 1)
        )
        // The teacher previewed first: a preview is serving, its site
        // answering.
        controller.startPreview()
        XCTAssertTrue(runUntil(timeout: 20) { runs(in: root).runs == 1 && controller.previewState() == .showing },
                      "the first preview is showing (state \(controller.previewState()))")

        let coverage: SectionCoverage = SectionCoverage.shared
        let key: String = coverage.key(folder: root, course: course, sectionNumber: 1)
        SectionProblems.shared.show(.coverage, folder: root, courseCode: course.code, sectionNumber: 1)
        XCTAssertTrue(runUntil(timeout: 10) {
            host.layoutSubtreeIfNeeded()
            return coverage.entry(key).reading?.kind == .thisBuild
        }, "the Coverage tab reads its map")
        // The button as the teacher meets it: enabled, and the tab saying
        // before the press that the preview will start again.
        let before: CoverageTabDisplay.Display = CoverageTabDisplay.display(CoverageTabView.facts(
            entry: coverage.entry(key), rulesFailed: coverage.rulesFailed,
            ownBuildBeforeItsMap: false, ownBuildRunning: controller.previewState() == .building,
            deploying: false, otherWindow: false,
            previewIsShowing: controller.previewState() == .showing, browserHasThePreview: false,
            obsidianInstalled: true
        ))
        XCTAssertTrue(before.buttonEnabled, "Make the Map Again is enabled with a preview showing")
        XCTAssertTrue(before.lines.contains("previewRestarts"), "and the tab says the preview starts again: \(before.lines)")
        // The button's own action, through the page's registration: SwiftUI
        // offers no control to click in a window that is never on screen
        // (measured: no NSButton and no accessibility element in the tree).
        controller.makeTheCoverageMapAgain()
        XCTAssertTrue(runUntil(timeout: 2) { coverage.entry(key).refresh == .starting }, "recorded at the press")
        // The stop runs for a second; the old run ends inside it, and the
        // page reads the record as that happens.
        XCTAssertTrue(runUntil(timeout: 20) { runs(in: root).runs == 2 },
                      "the press started its build after the stop (runs \(runs(in: root)), refresh \(coverage.entry(key).refresh))")
        XCTAssertTrue(runUntil(timeout: 20) {
            return coverage.entry(key).reading?.record?.buildId == "build-2" && coverage.entry(key).refresh == .none
        }, "the map was made again, in place (refresh \(coverage.entry(key).refresh))")
        XCTAssertGreaterThanOrEqual(runs(in: root).stops, 1, "the old preview was stopped")
        let trail: String = ActivityTrail.store.activityText(includingPrompts: false)
        XCTAssertTrue(trail.contains(CoverageTabTrail.madeAgain), trail)
        XCTAssertTrue(runUntil(timeout: 20) { controller.previewState() == .showing },
                      "the preview is showing again after the refresh")

        // Leave nothing running.
        var stopped: Bool = false
        Task { @MainActor in
            await controller.stopPreview()
            stopped = true
        }
        XCTAssertTrue(runUntil(timeout: 20) { stopped })
    }
}
