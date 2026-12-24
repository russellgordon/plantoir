import Foundation
import XCTest
@testable import QuartzTeachers

/// A real process that is running and that this test run did NOT start, as
/// far as the process table says: the "other program" of a lease test.
///
/// A process started with `Process` is this app's child, and since #962 the
/// leases of a child are this app's own (`WorkLeaseFiles.isStarted(_:by:)`).
/// So a shell starts a `/bin/sleep`, prints its id and ends, and the system
/// hands the sleep to launchd, the way a launcher left behind by a Plantoir
/// that was ended is handed on.
final class StrangerProcess {

    // MARK: - Stored properties

    let processIdentifier: Int32

    // MARK: - Computed properties

    var isRunning: Bool {
        return ProcessLiveness.ownerIsAlive(pid: processIdentifier, recordedName: "sleep", recordedStart: nil)
    }

    // MARK: - Initializer

    init(seconds: Int = 120) throws {
        let shell: Process = Process()
        let output: Pipe = Pipe()
        shell.executableURL = URL(fileURLWithPath: "/bin/sh")
        shell.arguments = ["-c", "/bin/sleep \(seconds) >/dev/null 2>&1 & echo $!"]
        shell.standardOutput = output
        try shell.run()
        let printed: Data = output.fileHandleForReading.readDataToEndOfFile()
        // Waited for, so the sleep has been handed on before anybody asks.
        shell.waitUntilExit()
        let text: String = String(decoding: printed, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        processIdentifier = try XCTUnwrap(Int32(text), "The shell did not say which process it started: \(text)")
        // The shell's child is called `sh` until it becomes the sleep, and a
        // lease that names `sleep` would be read as somebody else's until then.
        waitFor(UInt32(NOTE_EXEC), unless: { return self.isRunning })
    }

    // MARK: - Functions

    func terminate() {
        kill(processIdentifier, SIGTERM)
    }

    /// Waits for the kernel to say the process has ended. A process that has
    /// already gone cannot be watched, and there is then nothing to wait for.
    func waitUntilExit() {
        waitFor(UInt32(NOTE_EXIT), unless: { return false })
    }

    /// Asks the kernel to be told of one event, then looks whether it has
    /// already happened, and only then waits: in that order, so it cannot
    /// slip by between the look and the wait.
    private func waitFor(_ event: UInt32, unless itHasHappened: () -> Bool) {
        let queue: Int32 = kqueue()
        if queue < 0 {
            return
        }
        defer {
            close(queue)
        }
        var request: kevent = kevent(
            ident: UInt(processIdentifier), filter: Int16(EVFILT_PROC),
            flags: UInt16(EV_ADD | EV_ONESHOT), fflags: event, data: 0, udata: nil
        )
        if kevent(queue, &request, 1, nil, 0, nil) != 0 {
            return
        }
        if itHasHappened() {
            return
        }
        var happened: kevent = kevent()
        var longest: timespec = timespec(tv_sec: 30, tv_nsec: 0)
        _ = kevent(queue, nil, 0, &happened, 1, &longest)
    }
}
