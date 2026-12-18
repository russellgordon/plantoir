import Darwin
import Foundation
import Synchronization

/// A pseudo-terminal (PTY) pair.
///
/// The toolchain's scripts run `docker exec -it`, which insists on having a
/// real terminal on standard input. Running the scripts with plain pipes
/// would make that step fail, so the app attaches each script to the slave
/// side of a PTY and reads/writes the master side instead — exactly what
/// Terminal.app does for a shell.
struct PseudoTerminal {

    // MARK: - Stored properties

    /// The app's side: read script output here, write keystrokes here.
    let masterHandle: FileHandle

    /// The script's side: becomes the child process's stdin/stdout/stderr.
    let slaveHandle: FileHandle

    // MARK: - Initializer

    init() throws {
        var masterDescriptor: Int32 = -1
        var slaveDescriptor: Int32 = -1
        let result: Int32 = openpty(&masterDescriptor, &slaveDescriptor, nil, nil, nil)
        if result != 0 {
            throw PseudoTerminalError.couldNotOpen
        }
        self.masterHandle = FileHandle(fileDescriptor: masterDescriptor, closeOnDealloc: true)
        self.slaveHandle = FileHandle(fileDescriptor: slaveDescriptor, closeOnDealloc: true)
    }
}

enum PseudoTerminalError: Error {
    case couldNotOpen
}

/// Reads a script's output from the app's side of its pseudo-terminal,
/// and reads it to its end when the script exits (#1099).
///
/// Chunks arrive through the handle's readability handler, on a reading
/// thread of its own. The script's exit is reported on another thread,
/// and nothing orders the two: the exit could be reported while the last
/// chunk was still waiting to be read, and the run then finished without
/// its last line. A deploy whose last line was its
/// `PLANTOIR_DEPLOY_REPLACED:` marker was recorded without its website.
///
/// So the exit does not finish the run directly. It first reads, here,
/// everything the script wrote before it exited: that is already in the
/// pseudo-terminal, because a script's write is complete before it can
/// exit. Every read, the handler's and this last one, goes through one
/// lock, in order, and the handler reads nothing once the last read has
/// been made. The run's end then depends on its output having been read,
/// not on which thread happened to run first.
///
/// Read "to its end" means to the end of what the script wrote, not to an
/// end of file: the pseudo-terminal stays open while anything the script
/// started in the background holds it (a server, a helper program), and
/// the run must not wait on those.
nonisolated final class PseudoTerminalReader: Sendable {

    // MARK: - Stored properties

    /// The app's side of the pseudo-terminal.
    private let handle: FileHandle

    /// True once the last read has been made; every read holds this lock.
    private let hasReadToTheEnd: Mutex<Bool> = Mutex(false)

    // MARK: - Initializer

    init(handle: FileHandle) {
        self.handle = handle
    }

    // MARK: - Functions

    /// Starts handing each chunk of output to `deliver` as it arrives.
    func start(delivering deliver: @escaping @Sendable (String) -> Void) {
        handle.readabilityHandler = { readyHandle in
            ScriptRunner.runTheReadHookForTests()
            self.readTheWaitingChunk(from: readyHandle, delivering: deliver)
        }
    }

    /// Called once the script has exited: hands over everything it wrote
    /// that has not been read yet, then reads nothing more.
    func readToTheEnd(delivering deliver: @escaping @Sendable (String) -> Void) {
        let descriptor: Int32 = handle.fileDescriptor
        hasReadToTheEnd.withLock { isDone in
            if isDone {
                return
            }
            isDone = true
            handle.readabilityHandler = nil
            // Never wait here for output that is not there: whatever the
            // script wrote is already waiting, and a program it left
            // running may hold the terminal open for a long time.
            let flags: Int32 = fcntl(descriptor, F_GETFL)
            if flags >= 0 {
                _ = fcntl(descriptor, F_SETFL, flags | O_NONBLOCK)
            }
            var chunk: [UInt8] = [UInt8](repeating: 0, count: 65536)
            while true {
                let count: Int = chunk.withUnsafeMutableBytes { buffer in
                    return Darwin.read(descriptor, buffer.baseAddress, buffer.count)
                }
                if count < 0 && errno == EINTR {
                    continue
                }
                if count <= 0 {
                    // Nothing more waiting (EAGAIN), the end of the file,
                    // or the terminal closed (EIO): all of it has been read.
                    break
                }
                let data: Data = Data(chunk[0..<count])
                deliver(String(decoding: data, as: UTF8.self))
            }
        }
    }

    /// One chunk the handler was woken for, unless the last read was made.
    private func readTheWaitingChunk(from readyHandle: FileHandle, delivering deliver: @Sendable (String) -> Void) {
        hasReadToTheEnd.withLock { isDone in
            if isDone {
                return
            }
            let data: Data = readyHandle.availableData
            if data.isEmpty {
                return
            }
            deliver(String(decoding: data, as: UTF8.self))
        }
    }
}
