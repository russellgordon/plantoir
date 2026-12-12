import Foundation

/// A place Undo writes, as a `String` path whose UTF-8 is the name's bytes
/// (#899 U4d-0a, `shared-rules.json` → `undo.namesAreBytes`).
nonisolated enum UndoPlacePath {

    // MARK: - Functions

    /// A URL for `path` that keeps its bytes in `.path`. No URL derived
    /// from it (`standardizedFileURL`, `deletingLastPathComponent`,
    /// `appendingPathComponent`) keeps them.
    static func url(forPath path: String) -> URL {
        return path.withCString { characters in
            return URL(fileURLWithFileSystemRepresentation: characters, isDirectory: false, relativeTo: nil)
        }
    }

    /// The path of `path` inside `root`, forward slashes, or nil.
    static func relative(of path: String, under root: URL) -> String? {
        return UndoFolderPlaces.relativePath(of: URL(fileURLWithPath: path), under: root)
    }
}
