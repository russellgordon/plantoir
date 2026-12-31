import Foundation

/// What the last website check of a section found (#1233):
/// `<builds root>/<COURSE>/section<N>/.website-check.json`, beside the build's
/// own `.problems.json` and written by this app alone
/// (`contracts/shared-rules.json` → `websiteCheck.record`).
nonisolated struct WebsiteCheckRecord: Equatable, Sendable {

    // MARK: - Stored properties

    static let fileName: String = ".website-check.json"

    static let version: Int = 1

    let course: String
    let section: Int
    /// The newest published-pages fragment when the check began, without
    /// `.json`; empty when there was none.
    let deploy: String
    let rows: [SectionProblemRow]

    // MARK: - Functions

    static func url(courseFolder: URL, sectionNumber: Int) -> URL {
        return sectionOutput(courseFolder: courseFolder, sectionNumber: sectionNumber)
            .appendingPathComponent(fileName)
    }

    /// The section's built output, through the course's `.merged_output`.
    static func sectionOutput(courseFolder: URL, sectionNumber: Int) -> URL {
        return courseFolder
            .appendingPathComponent(BuildOutputLocation.linkName)
            .appendingPathComponent("section\(sectionNumber)")
    }

    static func read(_ url: URL) -> WebsiteCheckRecord? {
        guard let object = object(at: url) else {
            return nil
        }
        var rows: [SectionProblemRow] = []
        for rowObject in rowObjects(in: object) {
            if let row = SectionProblemRow(rowObject) {
                rows.append(row)
            }
        }
        return WebsiteCheckRecord(
            course: (object["course"] as? String) ?? "",
            section: (object["section"] as? Int) ?? 0,
            deploy: (object["deploy"] as? String) ?? "",
            rows: rows
        )
    }

    /// The rows of the record at `url`, as they are written.
    static func rowObjects(at url: URL) -> [[String: Any]] {
        guard let object = object(at: url) else {
            return []
        }
        return rowObjects(in: object)
    }

    /// Writes a finished check, whole and in one step. False when it could
    /// not be written: the Problems tab then keeps what it had.
    @discardableResult
    static func write(
        to url: URL, course: String, section: Int, deploy: String, checkedAt: String?,
        pages: [WebsiteCheckPageResult], rows: [[String: Any]]
    ) -> Bool {
        var notChecked: [String] = []
        for page in pages where page.couldNotBeChecked {
            notChecked.append(page.place)
        }
        var object: [String: Any] = [
            "version": version, "course": course, "section": section, "deploy": deploy,
            "pagesChecked": pages.count - notChecked.count, "pagesNotChecked": notChecked, "rows": rows,
        ]
        if let checkedAt {
            object["checkedAt"] = checkedAt
        }
        guard let data = try? JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys]) else {
            return false
        }
        do {
            try data.write(to: url, options: .atomic)
            return true
        } catch {
            return false
        }
    }

    static func now() -> String {
        let formatter: ISO8601DateFormatter = ISO8601DateFormatter()
        formatter.formatOptions = [.withInternetDateTime]
        return formatter.string(from: Date())
    }

    private static func object(at url: URL) -> [String: Any]? {
        guard let data = try? Data(contentsOf: url),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              (object["version"] as? Int) == version else {
            return nil
        }
        return object
    }

    private static func rowObjects(in object: [String: Any]) -> [[String: Any]] {
        return (object["rows"] as? [[String: Any]]) ?? []
    }
}
