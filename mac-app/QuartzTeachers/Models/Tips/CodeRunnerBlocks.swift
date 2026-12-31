import Foundation

/// Whether a page holds a program students can run
/// (`contracts/shared-rules.json` → `codeRunnerBlocks`), as
/// `scripts/page_features.py` → `runner_for` reads it.
nonisolated enum CodeRunnerBlocks {

    // MARK: - Stored properties

    /// The languages the website runs, by the first word of a block
    /// (`languages`).
    static let languages: [String] = ["python", "swift"]

    /// What parts the words after a block's fence: the site's and the
    /// build's own set (`INFO_SPACE`), not Swift's whitespace, which has more.
    private static let infoSpaces: Set<UInt32> = [
        0x09, 0x20, 0xA0, 0x1680, 0x2000, 0x2001, 0x2002, 0x2003, 0x2004, 0x2005, 0x2006, 0x2007,
        0x2008, 0x2009, 0x200A, 0x202F, 0x205F, 0x3000,
    ]

    // MARK: - Functions

    /// Whether a block with these words after its fence runs, on a page that
    /// asks for it (`fences.cases`).
    static func runs(info: String) -> Bool {
        var words: [String] = []
        for part in info.unicodeScalars.split(whereSeparator: { (scalar: Unicode.Scalar) in infoSpaces.contains(scalar.value) }) {
            words.append(String(part))
        }
        guard let language = words.first, languages.contains(language) else {
            return false
        }
        return words.dropFirst().contains("run")
    }

    /// Whether the page holds a block that runs, once it asks for it
    /// (`fences.pageShapes`). One inside a second container on its line does
    /// not.
    static func areOn(_ text: String) -> Bool {
        for block in FigureFenceScan.blocks(in: text) {
            if !block.nested && runs(info: block.info) {
                return true
            }
        }
        return false
    }
}
