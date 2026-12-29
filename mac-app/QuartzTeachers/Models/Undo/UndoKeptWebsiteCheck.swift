import Foundation

/// #669: whether the website a GitHub Pages leg kept on this computer is still
/// there, so an Undo or Redo that could not finish is greyed and never chosen
/// (`contracts/shared-rules.json` -> `githubPages.undoDeploy`). In the kept
/// folder, `<version>.json` lists every file of that version, and `files/<id>`
/// holds each one the other version does not have.
nonisolated enum UndoKeptWebsiteCheck {

    // MARK: - Functions

    /// Whether `step`, going `direction`, needs a kept website that is gone.
    /// A first deploy's Undo needs none: the one page takes its place.
    static func aKeptWebsiteIsGone(_ step: UndoStep, direction: UndoDirection, root: URL) -> Bool {
        for op in step.ops where op.knownKind == .external {
            guard let target = op.target, UndoDeployStep.destination(ofTarget: target) == "github_pages",
                  let keptIn = op.keptIn, UndoHeldByZip.isInTheHeldPlace(keptIn) else {
                continue
            }
            let wanted: UndoJSON? = direction == .backward ? op.valueBefore : op.valueAfter
            let other: UndoJSON? = direction == .backward ? op.valueAfter : op.valueBefore
            guard let wantedVersion = UndoWebsitePlace.parts(of: wanted, destination: "github_pages")?.version else {
                continue
            }
            let folder: URL = root.appendingPathComponent(keptIn, isDirectory: true)
            guard let wantedFiles = fileIDs(ofVersion: wantedVersion, in: folder) else {
                return true
            }
            // Which files were kept is known only beside the other version's
            // list; with none, the launcher checks each one as it is sent.
            guard let otherVersion = UndoWebsitePlace.parts(of: other, destination: "github_pages")?.version,
                  let otherFiles = fileIDs(ofVersion: otherVersion, in: folder) else {
                continue
            }
            for fileID in wantedFiles.subtracting(otherFiles) {
                let file: URL = folder.appendingPathComponent("files").appendingPathComponent(fileID)
                if !FileManager.default.fileExists(atPath: file.path) {
                    return true
                }
            }
        }
        return false
    }

    /// The ids of every file in a kept version's list, or nil when the list is
    /// gone or cannot be read.
    static func fileIDs(ofVersion version: String, in folder: URL) -> Set<String>? {
        guard let data = try? Data(contentsOf: folder.appendingPathComponent(version + ".json")),
              let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let files = object["files"] as? [String: String] else {
            return nil
        }
        return Set(files.values)
    }
}
