import Foundation

/// Why a deploy to GitHub Pages stopped, in the parts the window shows
/// (#669, ruling 304.5): short paragraphs, and the files that are too large
/// between them.
nonisolated struct GitHubPagesFailure: Equatable, Sendable {

    // MARK: - Stored properties

    /// What went wrong, then the paragraphs before any list of files.
    var paragraphs: [String]

    /// The files that are too large, each with its size.
    var files: [PageListRow] = []

    /// The last line of a list cut short: "…and 3 more."
    var filesNotListed: String = ""

    /// What to do, after the list of files; empty when there is no list.
    var paragraphsAfterTheFiles: [String] = []

    /// How the launcher writes a file and its size.
    static let sizeMark: String = " \u{2014} "

    // MARK: - Computed properties

    /// Everything, for a place that shows only text.
    var text: String {
        var blocks: [String] = paragraphs
        if !files.isEmpty {
            var lines: [String] = []
            for file in files {
                lines.append(file.page + GitHubPagesFailure.sizeMark + file.says)
            }
            if !filesNotListed.isEmpty {
                lines.append(filesNotListed)
            }
            blocks.append(lines.joined(separator: "\n"))
        }
        blocks.append(contentsOf: paragraphsAfterTheFiles)
        return blocks.joined(separator: "\n\n")
    }

    // MARK: - Functions

    /// One more of the deploy's lines. It says "this computer", for both
    /// platforms; the teacher reads "this Mac".
    mutating func addParagraph(_ line: String) {
        let words: String = line.replacingOccurrences(
            of: "This computer may be offline", with: "This " + MachineWord.onThisPlatform + " may be offline"
        )
        if files.isEmpty {
            paragraphs.append(words)
        } else {
            paragraphsAfterTheFiles.append(words)
        }
    }

    /// One line of the list: a file and its size, or how many are not listed.
    mutating func addFile(_ line: String) {
        guard let mark = line.range(of: GitHubPagesFailure.sizeMark, options: .backwards) else {
            filesNotListed = line
            return
        }
        files.append(PageListRow(
            position: files.count, page: String(line[..<mark.lowerBound]), says: String(line[mark.upperBound...])
        ))
    }
}
