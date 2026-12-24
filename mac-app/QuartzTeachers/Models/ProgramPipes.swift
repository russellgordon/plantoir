import Foundation

/// What a program writes, read through pipes while it runs: never through a
/// file, which needs room on the disk the program may just have filled
/// (#595), and never after it has ended, when a long output would already
/// have filled the pipe and stopped it.
nonisolated enum ProgramPipes {

    // MARK: - Types

    struct Collected: Sendable {

        // MARK: - Stored properties

        let output: Data
        let errors: Data
    }

    // MARK: - Functions

    /// Reads both pipes of a program that has been started until it has
    /// closed them. One thread waits on the two at once, so neither can fill
    /// while the other is read, and nothing is shared.
    static func readToTheEnd(output: Pipe, errors: Pipe) -> Collected {
        let pieceSize: Int = 65_536
        var piece: [UInt8] = [UInt8](repeating: 0, count: pieceSize)
        var collected: [Data] = [Data(), Data()]
        var waitingOn: [pollfd] = [
            pollfd(fd: output.fileHandleForReading.fileDescriptor, events: Int16(POLLIN), revents: 0),
            pollfd(fd: errors.fileHandleForReading.fileDescriptor, events: Int16(POLLIN), revents: 0),
        ]
        var stillOpen: Int = waitingOn.count
        while stillOpen > 0 {
            let ready: Int32 = poll(&waitingOn, nfds_t(waitingOn.count), -1)
            if ready < 0 {
                if errno == EINTR {
                    continue
                }
                break
            }
            for index in waitingOn.indices {
                if waitingOn[index].revents == 0 {
                    continue
                }
                let count: Int = read(waitingOn[index].fd, &piece, pieceSize)
                if count > 0 {
                    collected[index].append(contentsOf: piece[0..<count])
                } else if count == 0 || errno != EINTR {
                    // The end of this one: `poll` passes over a number below 0.
                    waitingOn[index].fd = -1
                    stillOpen -= 1
                }
            }
        }
        return Collected(output: collected[0], errors: collected[1])
    }
}
