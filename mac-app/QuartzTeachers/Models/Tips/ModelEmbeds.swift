import Foundation

/// Whether a page names a 3D model's file as a picture is named
/// (`contracts/shared-rules.json` → `modelFences.embeds`). The rules, and the
/// patterns, are those of the build's own `scripts/models.py` →
/// `embeds_on_page`.
nonisolated enum ModelEmbeds {

    // MARK: - Stored properties

    /// The kinds of file whose embed is a model's (`embeds.named`).
    static let kinds: [String] = ["stl", "glb", "gltf", "3mf", "obj"]

    /// Obsidian's form, its file's name (1).
    private static let obsidianForm: NSRegularExpression? = try? NSRegularExpression(
        pattern: #"!\[\[([^\[\]|#\n]+)(?:#[^\[\]|\n]*)?(?:\|[^\[\]|\n]*)*\]\]"#
    )

    /// Markdown's form, its address in angle brackets (1) or not (2).
    private static let markdownForm: NSRegularExpression? = try? NSRegularExpression(
        pattern: #"!\[[^\[\]\n]*\]\((?:<([^<>\n]+)>|([^()\s]+))\)"#
    )

    private static let pageSettings: NSRegularExpression? = try? NSRegularExpression(
        pattern: #"\A\s*---[ \t]*\n.*?^-{3,}[ \t]*$"#,
        options: [.dotMatchesLineSeparators, .anchorsMatchLines, .useUnixLineSeparators]
    )

    private static let htmlComment: NSRegularExpression? = try? NSRegularExpression(
        pattern: "<!--.*?-->", options: [.dotMatchesLineSeparators]
    )

    // MARK: - Functions

    /// Whether the page shows a model by its file's name: outside code,
    /// notes, comments, the page's settings and a table's row. The page's
    /// line ends are line feeds.
    static func areOn(_ text: String) -> Bool {
        if !text.contains("![") {
            return false
        }
        let starts: [Int] = modelsNamed(in: text)
        if starts.isEmpty {
            return false
        }
        let leftOut: [NSRange] = leftOut(of: text)
        for start in starts {
            if !isInside(leftOut, start) && !isInATablesRow(text, start) {
                return true
            }
        }
        return false
    }

    /// Where each embed that names a model's file starts, wherever on the
    /// page it is.
    private static func modelsNamed(in text: String) -> [Int] {
        let page: NSString = text as NSString
        let whole: NSRange = NSRange(location: 0, length: page.length)
        var starts: [Int] = []
        for embed in obsidianForm?.matches(in: text, range: whole) ?? [] {
            if isAModel(page.substring(with: embed.range(at: 1))) {
                starts.append(embed.range.location)
            }
        }
        for embed in markdownForm?.matches(in: text, range: whole) ?? [] {
            let inBrackets: NSRange = embed.range(at: 1)
            let address: String = page.substring(
                with: inBrackets.location == NSNotFound ? embed.range(at: 2) : inBrackets
            )
            if address.contains("://") {
                continue
            }
            let name: String = address.components(separatedBy: "#")[0]
            if isAModel(name.removingPercentEncoding ?? name) {
                starts.append(embed.range.location)
            }
        }
        return starts
    }

    private static func isAModel(_ name: String) -> Bool {
        let bare: String = name.trimmingCharacters(in: .whitespacesAndNewlines)
        return kinds.contains((bare as NSString).pathExtension.lowercased())
    }

    /// Code, notes, the page's settings, and the comments that start in none
    /// of them.
    private static func leftOut(of text: String) -> [NSRange] {
        let whole: NSRange = NSRange(location: 0, length: text.utf16.count)
        var ranges: [NSRange] = MarkdownCode.notALinkRanges(in: text)
        if let settings = pageSettings?.firstMatch(in: text, range: whole) {
            ranges.append(settings.range)
        }
        var comments: [NSRange] = []
        for comment in htmlComment?.matches(in: text, range: whole) ?? [] {
            if !isInside(ranges, comment.range.location) {
                comments.append(comment.range)
            }
        }
        return ranges + comments
    }

    private static func isInside(_ ranges: [NSRange], _ position: Int) -> Bool {
        for range in ranges {
            if NSLocationInRange(position, range) {
                return true
            }
        }
        return false
    }

    /// A block cannot stand in a table, so the site leaves an embed there as
    /// it was typed.
    private static func isInATablesRow(_ text: String, _ position: Int) -> Bool {
        let before: String = (text as NSString).substring(to: position)
        let line: String = before.components(separatedBy: "\n").last ?? ""
        for character in line {
            if character == " " || character == "\t" || character == ">" {
                continue
            }
            return character == "|"
        }
        return false
    }
}
