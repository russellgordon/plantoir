import Darwin
import Foundation

/// Which files inside a folder another program on this Mac has open, asked of
/// the system's own list of every program's open files.
///
/// Asked only when a change to the folder was refused as in use, to name the
/// file a teacher can close (ruling 209.14): macOS lets a folder be renamed
/// while a file in it is open, so an open file on its own refuses nothing. It
/// sees the programs of this account, not another account's or another
/// computer's on a shared drive.
nonisolated enum FilesOpenElsewhere {

    // MARK: - Functions

    /// The same look, off the main actor (`@concurrent`, for the reason
    /// `ReferenceTreeCopier.copy` gives).
    @concurrent
    static func lookingOffTheMainActor(inside folderURL: URL) async -> [String] {
        return FilesOpenElsewhere.look(inside: folderURL)
    }

    /// The open files, by their paths inside the folder, each once. Only
    /// files: a program that merely stands in a folder has none open. Empty
    /// when nothing is open, or it cannot be told.
    static func look(inside folderURL: URL) -> [String] {
        guard let folderPath = FilesOpenElsewhere.pathTheSystemGives(for: folderURL) else {
            return []
        }
        let start: String = folderPath + "/"
        let thisProgram: pid_t = getpid()
        var found: Set<String> = []
        for program in FilesOpenElsewhere.everyProgram() {
            if program == thisProgram {
                continue
            }
            for path in FilesOpenElsewhere.filesOpen(in: program) {
                if path.hasPrefix(start) {
                    found.insert(String(path.dropFirst(start.count)))
                }
            }
        }
        return found.sorted()
    }

    /// The folder's path spelled as the system spells an open file's.
    private static func pathTheSystemGives(for folderURL: URL) -> String? {
        let descriptor: Int32 = open(folderURL.path, O_EVTONLY)
        if descriptor < 0 {
            return nil
        }
        defer {
            close(descriptor)
        }
        var letters: [CChar] = [CChar](repeating: 0, count: Int(MAXPATHLEN))
        if fcntl(descriptor, F_GETPATH, &letters) != 0 {
            return nil
        }
        return FilesOpenElsewhere.text(of: letters)
    }

    /// The process id of every program running.
    private static func everyProgram() -> [pid_t] {
        let count: Int32 = proc_listallpids(nil, 0)
        if count <= 0 {
            return []
        }
        // Room for the ones that start between the two questions.
        var programs: [pid_t] = [pid_t](repeating: 0, count: Int(count) + 64)
        let bytes: Int32 = Int32(programs.count * MemoryLayout<pid_t>.stride)
        let filled: Int32 = proc_listallpids(&programs, bytes)
        if filled <= 0 {
            return []
        }
        return Array(programs.prefix(Int(filled)))
    }

    /// The paths of the ordinary files a program has open. None for a program
    /// this account may not ask about.
    private static func filesOpen(in program: pid_t) -> [String] {
        let bytes: Int32 = proc_pidinfo(program, PROC_PIDLISTFDS, 0, nil, 0)
        if bytes <= 0 {
            return []
        }
        let size: Int = MemoryLayout<proc_fdinfo>.stride
        var openThings: [proc_fdinfo] = [proc_fdinfo](repeating: proc_fdinfo(), count: Int(bytes) / size)
        let filled: Int32 = proc_pidinfo(program, PROC_PIDLISTFDS, 0, &openThings, Int32(openThings.count * size))
        if filled <= 0 {
            return []
        }
        var paths: [String] = []
        for openThing in openThings.prefix(Int(filled) / size) {
            if openThing.proc_fdtype != UInt32(PROX_FDTYPE_VNODE) {
                continue
            }
            var about: vnode_fdinfowithpath = vnode_fdinfowithpath()
            let wanted: Int32 = Int32(MemoryLayout<vnode_fdinfowithpath>.size)
            let answered: Int32 = proc_pidfdinfo(
                program, openThing.proc_fd, PROC_PIDFDVNODEPATHINFO, &about, wanted
            )
            if answered < wanted {
                continue
            }
            if about.pvip.vip_vi.vi_stat.vst_mode & S_IFMT != S_IFREG {
                continue
            }
            let letters: [CChar] = withUnsafeBytes(of: about.pvip.vip_path) { bytes in
                return Array(bytes.bindMemory(to: CChar.self))
            }
            paths.append(FilesOpenElsewhere.text(of: letters))
        }
        return paths
    }

    /// The text before the first zero.
    private static func text(of letters: [CChar]) -> String {
        var bytes: [UInt8] = []
        for letter in letters {
            if letter == 0 {
                break
            }
            bytes.append(UInt8(bitPattern: letter))
        }
        return String(decoding: bytes, as: UTF8.self)
    }
}
