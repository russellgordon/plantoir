import AppKit
import SwiftUI
import Synchronization
import XCTest
@testable import QuartzTeachers

final class FinderPathBarTests: XCTestCase {

    // MARK: - Functions

    /// Turns the main run loop until `condition` holds, or ten seconds pass.
    @MainActor
    private func runUntil(_ condition: () -> Bool) -> Bool {
        let limit: Date = Date(timeIntervalSinceNow: 10)
        while Date() < limit {
            if condition() {
                return true
            }
            RunLoop.main.run(until: Date(timeIntervalSinceNow: 0.01))
        }
        return condition()
    }

    @MainActor
    func testAncestorPathsWalkFromRootToFolder() {
        let url: URL = URL(fileURLWithPath: "/Users/jordanteacher/Desktop/Class Websites")
        let paths: [String] = FinderPathBarView.ancestorPaths(for: url)
        XCTAssertEqual(paths, [
            "/",
            "/Users",
            "/Users/jordanteacher",
            "/Users/jordanteacher/Desktop",
            "/Users/jordanteacher/Desktop/Class Websites",
        ])
    }

    @MainActor
    func testRootDisplayNameIsTheVolumeName() {
        // Finder's path bar starts at the volume ("Macintosh HD"), which
        // is how FileManager names "/".
        let rootName: String = FileManager.default.displayName(atPath: "/")
        XCTAssertFalse(rootName.isEmpty)
        XCTAssertNotEqual(rootName, "/")
    }

    // MARK: - Drawing asks the disk nothing

    /// A disk that answers only once a test lets it, as a network drive that
    /// has stopped answering does.
    final class HeldDisk: Sendable {
        private let isHeld: Mutex<Bool> = Mutex(true)
        private let pathsAsked: Mutex<[String]> = Mutex([])
        private let askedOnTheMainThread: Mutex<Bool> = Mutex(false)

        var asked: [String] {
            return pathsAsked.withLock { paths in
                return paths
            }
        }

        var wasAskedOnTheMainThread: Bool {
            return askedOnTheMainThread.withLock { wasAsked in
                return wasAsked
            }
        }

        func letGo() {
            isHeld.withLock { held in
                held = false
            }
        }

        /// Blocks its thread while held. The limit is only for a build that
        /// asks on the main thread, which would otherwise never fail.
        func answer(_ path: String) -> FolderCrumb {
            if Thread.isMainThread {
                askedOnTheMainThread.withLock { wasAsked in
                    wasAsked = true
                }
            }
            pathsAsked.withLock { paths in
                paths.append(path)
            }
            let limit: Date = Date(timeIntervalSinceNow: 5)
            while Date() < limit {
                let stillHeld: Bool = isHeld.withLock { held in
                    return held
                }
                if !stillHeld {
                    break
                }
                Thread.sleep(forTimeInterval: 0.005)
            }
            return FolderCrumb(isThere: path != "/Volumes/School/site", name: "Found " + path, icon: NSImage())
        }
    }

    /// A trail on a drive that does not answer comes up at once with the
    /// names its path gives, asks about one folder at a time, and is filled
    /// in when the answers come.
    @MainActor
    func testTheTrailIsDrawnBeforeTheDiskAnswersAndFilledInAfter() {
        let disk: HeldDisk = HeldDisk()
        defer {
            disk.letGo()
        }
        let looks: FolderCrumbLooks = FolderCrumbLooks(askAbout: disk.answer)
        let trail: FinderPathBarView = FinderPathBarView(
            folderURL: URL(fileURLWithPath: "/Volumes/School/site"), looks: looks
        )
        let host: TableHost = TableHost(trail)
        defer {
            host.close()
        }
        XCTAssertTrue(runUntil { !disk.asked.isEmpty }, "the trail looks when it appears")
        XCTAssertEqual(disk.asked, ["/"], "one folder at a time")
        XCTAssertEqual(looks.crumb(forFolder: "/Volumes/School/site").name, "site")
        XCTAssertTrue(looks.crumb(forFolder: "/Volumes/School/site").isThere, "nothing is greyed before an answer")

        disk.letGo()
        XCTAssertTrue(runUntil { looks.crumbs["/Volumes/School/site"] != nil }, "the answers arrive")
        XCTAssertEqual(looks.crumb(forFolder: "/").name, "Found /")
        XCTAssertFalse(looks.crumb(forFolder: "/Volumes/School/site").isThere)
        XCTAssertFalse(disk.wasAskedOnTheMainThread)
    }

    /// What draws the row reads what is known, never the disk.
    @MainActor
    func testDrawingTheRowAsksTheDiskNothing() throws {
        let file: URL = TextFieldStyleScanTests.viewsURL().appendingPathComponent("Helpers/FinderPathBarView.swift")
        let source: String = try String(contentsOf: file, encoding: .utf8)
        let rowStart: Range<String.Index> = try XCTUnwrap(source.range(of: "func row(namingEveryCrumb: Bool)"))
        let rowEnd: Range<String.Index> = try XCTUnwrap(
            source.range(of: "// MARK: - Functions", range: rowStart.upperBound..<source.endIndex)
        )
        let row: Substring = source[rowStart.upperBound..<rowEnd.lowerBound]
        XCTAssertTrue(row.contains("looks.crumb("))
        XCTAssertFalse(row.contains("FileManager"))
        XCTAssertFalse(row.contains("NSWorkspace"))
    }
}
