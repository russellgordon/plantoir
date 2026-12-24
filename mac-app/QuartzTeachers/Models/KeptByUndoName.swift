import Foundation

/// Whether a name is one Undo gives to something it keeps where a teacher can
/// see it: "Unit 1, Day 3 (kept by Undo).md", "Unit 1 (kept by Undo) 2"
/// (`UndoSwap.visibleName`).
///
/// The rule is `contracts/shared-rules.json` → `keptByUndoOffTheWebsite`
/// (`matching`, `nameCases`): none of it is ever on a class website, so none
/// of it makes a section say "— Edited" (#1068, ruling 218.4). The build's
/// copy is `scripts/how_i_teach.py`.
nonisolated enum KeptByUndoName {

    // MARK: - Stored properties

    /// The words, as `HowITeachPage.folded` leaves them.
    private static let foldedWords: String = " (kept by undo)"

    // MARK: - Functions

    /// Whether one FILE name is a file kept by Undo. The words come before
    /// the file's extension, whatever the extension is.
    static func isAFileKeptByUndo(_ name: String) -> Bool {
        guard mayCarryTheWords(name) else {
            return false
        }
        let scalars: [Unicode.Scalar] = Array(HowITeachPage.folded(name).unicodeScalars)
        if endsInTheWords(scalars) {
            return true
        }
        guard let dot = scalars.lastIndex(of: ".") else {
            return false
        }
        let fileExtension: [Unicode.Scalar] = Array(scalars[(dot + 1)...])
        if fileExtension.isEmpty || fileExtension.contains(" ") {
            return false
        }
        return endsInTheWords(Array(scalars[..<dot]))
    }

    /// Whether one FOLDER name is a folder kept by Undo. A folder has no
    /// extension, so the words are at the very end of its name.
    static func isAFolderKeptByUndo(_ name: String) -> Bool {
        guard mayCarryTheWords(name) else {
            return false
        }
        return endsInTheWords(Array(HowITeachPage.folded(name).unicodeScalars))
    }

    /// Whether a FILE's path, relative to the course folder, is a file kept
    /// by Undo or is anywhere inside a folder kept by Undo.
    static func isInWhatUndoKeeps(relativePath: String) -> Bool {
        let parts: [Substring] = relativePath.split(separator: "/")
        for folderName in parts.dropLast() {
            if isAFolderKeptByUndo(String(folderName)) {
                return true
            }
        }
        guard let fileName = parts.last else {
            return false
        }
        return isAFileKeptByUndo(String(fileName))
    }

    /// A quick no for nearly every name in a course: the fingerprint asks
    /// about every file each time a window comes to the front.
    private static func mayCarryTheWords(_ name: String) -> Bool {
        return name.utf8.contains(UInt8(ascii: "("))
    }

    /// Whether a folded name ends in the words, or in the words and a number
    /// Undo gives: 2 and on, with no leading zero. Something must come before
    /// the words. Compared scalar by scalar, as the build compares.
    private static func endsInTheWords(_ scalars: [Unicode.Scalar]) -> Bool {
        var withoutTheNumber: [Unicode.Scalar] = scalars
        if let space = scalars.lastIndex(of: " ") {
            let last: [Unicode.Scalar] = Array(scalars[(space + 1)...])
            if isANumberUndoGives(last) {
                withoutTheNumber = Array(scalars[..<space])
            }
        }
        let words: [Unicode.Scalar] = Array(foldedWords.unicodeScalars)
        if withoutTheNumber.count <= words.count {
            return false
        }
        return Array(withoutTheNumber.suffix(words.count)) == words
    }

    /// "2", "12"; never "1", "0", "02" or an empty word.
    private static func isANumberUndoGives(_ scalars: [Unicode.Scalar]) -> Bool {
        guard let first = scalars.first, first != "0" else {
            return false
        }
        for scalar in scalars where scalar < "0" || scalar > "9" {
            return false
        }
        return !(scalars.count == 1 && first == "1")
    }
}
