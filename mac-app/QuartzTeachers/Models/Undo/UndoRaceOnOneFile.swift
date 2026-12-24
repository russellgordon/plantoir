import Foundation

/// How a step of one file went in when another program saved the same file
/// in the same instant (#1068): the file holds the step's new content, and
/// this is what became of the other program's version.
nonisolated struct UndoRaceLanding: Equatable, Sendable {

    // MARK: - Stored properties

    /// The other program's version, under a name the teacher can see beside
    /// the page. Empty when both programs saved the same thing: there was
    /// nothing to keep.
    let versionsKept: [URL]

    // MARK: - Computed properties

    /// The names a teacher reads: as Obsidian shows a page, without `.md`.
    var namesKept: [String] {
        var names: [String] = []
        for version in versionsKept {
            names.append(version.deletingPathExtension().lastPathComponent)
        }
        return names
    }
}

/// `shared-rules.json` → `undo.rule.aRaceOnOneFile` (#1068): Plantoir clears
/// up after itself when another program wrote into the one file of a step as
/// the step went in, and what it wrote could not be put back.
nonisolated enum UndoRaceOnOneFile {

    // MARK: - Functions

    /// Settles what is beside the file, or answers nil, having changed
    /// nothing, when this is not such a race: the file does not hold exactly
    /// the step's new content, so recovery settles the step instead.
    static func settle(
        _ targets: [UndoSwapTarget],
        keptOriginals: [String],
        course: String,
        section: Int?,
        root: URL
    ) -> UndoRaceLanding? {
        guard targets.count == 1, let target = targets.first, let newContent = target.replacement else {
            return nil
        }
        guard UndoItem.read(at: target.url).data == newContent else {
            return nil
        }
        var versionsKept: [URL] = []
        for name in keptOriginals {
            let keptURL: URL = UndoPlacePath.url(beside: target.place, named: name)
            let kept: Data? = UndoItem.read(at: keptURL).data
            // The same as the page, or the page as Plantoir read it, which
            // the Undo list holds: nothing is lost when it goes.
            if let kept, kept == newContent || kept == target.expected {
                _ = UndoSwap.removeStaged(keptURL)
                continue
            }
            var visibleURL: URL? = nil
            let named: Bool = UndoSwap.renameToAVisibleName(
                keptURL, place: target.placeURL, isAPage: true, tellingFirst: { (candidate: URL) in
                    visibleURL = candidate
                    UndoTrailHook.keptAPageLine?(
                        course, section, target.relativePath, UndoRecovery.insideTheFolder(candidate, root: root)
                    )
                }
            )
            if named, let visibleURL {
                versionsKept.append(visibleURL)
            }
        }
        return UndoRaceLanding(versionsKept: versionsKept)
    }
}
