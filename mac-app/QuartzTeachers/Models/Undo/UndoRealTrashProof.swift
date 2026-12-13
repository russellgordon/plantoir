#if DEBUG
import Foundation

/// A Debug-only proof (#899 U5b, step 0) that the app, run the way a teacher
/// runs it and WITHOUT Full Disk Access, can move a file to the real Trash,
/// read its identity where the Trash put it, and rename it back with the
/// same call Undo uses. Started with
/// `--prove-the-real-trash <file> <report>`; it writes each result to
/// `<report>` and the process exits. It touches only `<file>` and the one
/// place its own trash call gave back. The control only asks whether
/// listing the Trash is refused; it reads nothing from the listing.
///
/// The whole file is Debug only, so a Release build holds none of it.
nonisolated enum UndoRealTrashProof {

    // MARK: - Stored properties

    static let flag: String = "--prove-the-real-trash"

    // MARK: - Functions

    /// The file and report paths, when the launch asked for the proof.
    static func request(from arguments: [String]) -> (file: String, report: String)? {
        guard let index = arguments.firstIndex(of: flag), index + 2 < arguments.count else {
            return nil
        }
        return (file: arguments[index + 1], report: arguments[index + 2])
    }

    /// Runs the proof and writes its report. Never throws.
    static func run(file: String, report: String) {
        var lines: [String] = []
        // The home comes through the one door (`RealHome`): the proof runs
        // only from its launch flag, outside the suite, so this is the real
        // home there, and the tripwire keeps every other file off it.
        let trashFolder: String = RealHome.forFiles.appendingPathComponent(".Trash").path

        // The control: is listing the Trash refused (no Full Disk Access)?
        do {
            _ = try FileManager.default.contentsOfDirectory(atPath: trashFolder)
            lines.append("control listing: ALLOWED")
        } catch {
            lines.append("control listing: REFUSED (\(describe(error)))")
        }

        let before: UndoIdentityReading = UndoFileIdentity.read(atPath: file)
        lines.append("identity before: \(before)")

        let resulting: URL
        do {
            resulting = try UndoSystemTrash().moveToTrash(URL(fileURLWithPath: file))
            lines.append("trash: OK at \(resulting.path)")
        } catch {
            lines.append("trash: FAILED (\(describe(error)))")
            write(lines, to: report)
            return
        }

        let inTheTrash: UndoIdentityReading = UndoFileIdentity.read(atPath: resulting.path)
        lines.append("identity in the Trash: \(inTheTrash)")
        if inTheTrash == before {
            lines.append("identity read: OK (matches before)")
        } else {
            lines.append("identity read: FAILED (does not match before)")
        }

        let pairState: UndoOpState
        if case .file(let identity) = before {
            pairState = UndoCheck.trashPairState(atThePath: file, inTheTrash: resulting.path, identity: identity)
        } else {
            pairState = .cannotTell
        }
        lines.append("pair state after the trash: \(pairState)")

        if UndoPlacePath.renameExclusively(resulting.path, onto: file) {
            lines.append("rename back: OK")
        } else {
            let code: Int32 = errno
            lines.append("rename back: FAILED (errno \(code) \(String(cString: strerror(code))))")
        }
        let after: UndoIdentityReading = UndoFileIdentity.read(atPath: file)
        lines.append("identity back at the path: \(after)")
        if after == before {
            lines.append("result: PROVED")
        } else {
            lines.append("result: NOT PROVED")
        }
        write(lines, to: report)
    }

    private static func describe(_ error: Error) -> String {
        let nsError: NSError = error as NSError
        return "\(nsError.domain) \(nsError.code): \(nsError.localizedDescription)"
    }

    private static func write(_ lines: [String], to report: String) {
        let text: String = lines.joined(separator: "\n") + "\n"
        try? text.write(toFile: report, atomically: true, encoding: .utf8)
    }
}
#endif
