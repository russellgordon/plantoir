import CryptoKit
import Foundation

/// #899 U4d-5 (tests first): the shape the tests compile against.
enum PreviewSettingsStep {

    // MARK: - Stored properties

    static let markerPrefix: String = "PLANTOIR_PREFLIGHT_CHANGES:"

    static let reportFlag: String = "--report-preflight-changes"

    static var afterTheReadsAreCompared: (() -> Void)?

    // MARK: - Nested types

    struct Report {
        var configReadSha: String?
        var pages: [String] = []
    }

    // MARK: - Functions

    static func appPreviewArguments(_ arguments: [String]) -> [String] {
        return arguments
    }

    static func sha256Hex(_ data: Data) -> String {
        return ""
    }

    static func report(in line: String) -> Report? {
        return Report()
    }

    static func land(_ report: Report, in course: Course, by maker: UndoStepMaker) -> Bool {
        return false
    }

    static func land(line: String, in course: Course, by maker: UndoStepMaker) -> Bool {
        return false
    }
}
