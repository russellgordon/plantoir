import CryptoKit
import Foundation

/// Which pages of a course are still as Plantoir wrote them (#1194):
/// `contracts/file-formats.json` → `pagesAsTheyCame`, the Mac's reading of
/// `scripts/pages_as_they_came.py`. The record is a set of digests in the
/// course's own folder; it names no page and holds no word of one.
nonisolated enum PagesAsTheyCame {

    // MARK: - Stored properties

    /// The settings a tip can be about, in the order they are hashed
    /// (`settingsThatCount`).
    static let settingsThatCount: [String] = ["printable", "codeRunner"]

    private static let carriageReturn: UInt8 = 0x0D
    private static let lineFeed: UInt8 = 0x0A
    private static let byteOrderMark: [UInt8] = [0xEF, 0xBB, 0xBF]

    // MARK: - Functions

    /// Where the record of the course in this folder is.
    static func recordURL(inCourseAt courseFolder: URL) -> URL {
        return courseFolder.appendingPathComponent(".internal", isDirectory: true)
            .appendingPathComponent("pages-as-they-came.json")
    }

    /// A page's text from its bytes: one byte-order mark dropped and every
    /// line end a line feed, both on the BYTES, since "\r\n" is one
    /// `Character`. Nil for a page that is not UTF-8.
    static func text(of page: Data) -> String? {
        var bytes: [UInt8] = Array(page)
        if bytes.starts(with: byteOrderMark) {
            bytes.removeFirst(byteOrderMark.count)
        }
        var settled: [UInt8] = []
        settled.reserveCapacity(bytes.count)
        var index: Int = 0
        while index < bytes.count {
            if bytes[index] == carriageReturn {
                settled.append(lineFeed)
                if index + 1 < bytes.count && bytes[index + 1] == lineFeed {
                    index += 1
                }
            } else {
                settled.append(bytes[index])
            }
            index += 1
        }
        // What is not UTF-8 is put right on the way in, so it reads back as
        // other bytes.
        let text: String = String(decoding: settled, as: UTF8.self)
        return text.utf8.elementsEqual(settled) ? text : nil
    }

    /// The digest of a page's bytes, in lower-case hexadecimal; nil for a
    /// page that is not UTF-8.
    static func digest(of page: Data) -> String? {
        guard let text = text(of: page) else {
            return nil
        }
        return digest(ofText: text)
    }

    /// The digest of a page, from its text as `text(of:)` reads it.
    private static func digest(ofText text: String) -> String {
        var hashed: String = ""
        for name in settingsThatCount {
            if isOn(name, in: text) {
                hashed += name + ": true\n"
            }
        }
        hashed += "\n" + withoutLineFeedsAtItsEnds(textBelowTheSettings(text))
        var written: String = ""
        for byte in SHA256.hash(data: Data(hashed.utf8)) {
            written += String(format: "%02x", byte)
        }
        return written
    }

    /// Whether a page is as it came, by a record's digests: as it is, or
    /// with its curriculum connections in another form (`eitherForm`), since
    /// the change of a whole course's form writes no digest.
    static func isAsItCame(_ page: Data, digests: Set<String>) -> Bool {
        if digests.isEmpty {
            return false
        }
        guard let text = text(of: page) else {
            return false
        }
        if digests.contains(digest(ofText: text)) {
            return true
        }
        for form in CurriculumConnectionForm.allCases {
            if digests.contains(digest(ofText: form.rewriting(text))) {
                return true
            }
        }
        // A page that came folded with a `%%` note under its box: listing it
        // in full marks no end there, and folding again takes the note in.
        let listed: String = CurriculumConnectionForm.listed.rewriting(text)
        let foldedAsItCame: String = CurriculumConnectionPage(listed).foldedIntoABox(hiddenNotesStayOut: true)
        return digests.contains(digest(ofText: foldedAsItCame))
    }

    /// Whether the page's settings turn `name` on, as `pageOptIns` reads it:
    /// one of YAML's spellings of yes, without quotes. The last line that
    /// names it wins, as in the build.
    static func isOn(_ name: String, in text: String) -> Bool {
        guard let fences = PageVisibilityReader.fenceIndices(in: text) else {
            return false
        }
        let lines: [String] = text.components(separatedBy: "\n")
        let settings: [String] = Array(lines[(fences.openIndex + 1)..<fences.closeIndex])
        guard let entry = PageVisibilityReader.lastTopLevelEntry(forKey: name, in: settings) else {
            return false
        }
        let scalar: PageVisibilityReader.ScalarReading = PageVisibilityReader.reading(
            ofValue: entry.value, followedBy: entry.nextLine
        )
        guard case .text(let value, let wasQuoted) = scalar else {
            return false
        }
        return !wasQuoted && PageVisibilityReader.isYamlTrue(value)
    }

    /// The text below the page's settings; the whole page when it has none,
    /// or they never close.
    private static func textBelowTheSettings(_ text: String) -> String {
        guard let fences = PageVisibilityReader.fenceIndices(in: text) else {
            return text
        }
        let lines: [String] = text.components(separatedBy: "\n")
        return lines[(fences.closeIndex + 1)...].joined(separator: "\n")
    }

    private static func withoutLineFeedsAtItsEnds(_ text: String) -> String {
        var bytes: ArraySlice<UInt8> = Array(text.utf8)[...]
        while bytes.first == lineFeed {
            bytes.removeFirst()
        }
        while bytes.last == lineFeed {
            bytes.removeLast()
        }
        return String(decoding: bytes, as: UTF8.self)
    }

    /// The digests a record holds. No record, or one that cannot be made
    /// sense of, holds none.
    static func digests(in record: Data?) -> Set<String> {
        guard let record,
              let whole = try? JSONSerialization.jsonObject(with: record) as? [String: Any],
              let listed = whole["digests"] as? [Any] else {
            return []
        }
        var found: Set<String> = []
        for entry in listed {
            if let digest = entry as? String, isADigest(digest) {
                found.insert(digest)
            }
        }
        return found
    }

    private static func isADigest(_ text: String) -> Bool {
        let digitsAndLetters: Set<UInt8> = Set("0123456789abcdef".utf8)
        for byte in text.utf8 {
            if !digitsAndLetters.contains(byte) {
                return false
            }
        }
        return text.utf8.count == 64
    }

    /// The record's bytes once `added` is in it, in its one spelling: sorted,
    /// one to a line. `record` itself when it holds them all already. Nothing
    /// is ever taken out.
    static func adding(_ added: Set<String>, to record: Data?) -> Data? {
        let known: Set<String> = digests(in: record)
        if added.isSubset(of: known) {
            return record
        }
        var lines: [String] = []
        for digest in known.union(added).sorted() {
            lines.append("    \"" + digest + "\"")
        }
        return Data(("{\n  \"digests\": [\n" + lines.joined(separator: ",\n") + "\n  ]\n}\n").utf8)
    }
}
