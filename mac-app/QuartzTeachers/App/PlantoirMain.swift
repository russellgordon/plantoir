import Foundation

/// Where the process starts (#850's fix round).
///
/// `--serve-deployed-folder` is decided HERE, before SwiftUI's `App.main`
/// creates an `NSApplication`, because a process that has one can be an
/// application to the window server: it may show in the Dock and take the
/// key window from whatever the teacher is typing in. (Whether the old
/// dispatch, inside `App.main`, already had one is measured by
/// `browser-checks/check_headless_modes.py`; this order holds either way.) The headless server is
/// for checks run from the command line and from `verify.sh`, which run
/// while the teacher works, so it must never become one. It imports no
/// AppKit, touches no `NSApp`, and calls `exit` itself; nothing after the
/// check below runs for it. (The other headless modes, `--mcp-stdio` and
/// `--write-contracts`, are still decided in `QuartzTeachersApp.init`; see
/// `documentation/09-mac-app.md` → "A deployed folder opened in the
/// browser (#850)" for how that was checked.)
///
/// Everything else is the ordinary app.
@main
enum PlantoirMain {

    // MARK: - Functions

    static func main() {
        if let folder = DeployedFolderCommandLine.requestedFolder(from: CommandLine.arguments) {
            DeployedFolderCommandLine.serve(folder: folder)
        }
        #if DEBUG
        // #899 U5b step 0: a Debug-only proof that the real Trash can be
        // read and renamed back without Full Disk Access.
        if let proof = UndoRealTrashProof.request(from: CommandLine.arguments) {
            UndoRealTrashProof.run(file: proof.file, report: proof.report)
            exit(0)
        }
        // A test asking what this copy writes outside its state folder
        // (#985). First, so nothing the app writes comes before it.
        RealWriteRecorder.startIfAsked(arguments: CommandLine.arguments)
        #endif
        // Undo's runners, before the app starts: before any Edit menu, the
        // launch's recovery, the assistant's server or a scheduled deploy
        // (#899, mac-d).
        UndoAppStartUp.registerTheAppsMaintainers()
        QuartzTeachersApp.main()
    }
}
