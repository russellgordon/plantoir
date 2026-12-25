#if DEBUG
import CoreServices
import Foundation

/// Writes down everything this copy itself changes among the teacher's real
/// records (`foldersWatched`), for the test that proves a redirected launch leaves the teacher's real
/// records alone (#985).
///
/// **Why.** `StateDirectoryUITests` compares the real files before and after.
/// With the teacher's own Plantoir open, a changed file could be that copy's
/// doing, so the test had to skip. The recorder says which changes were made
/// by the copy under test.
///
/// **Only in the copy a test launches.** Debug builds only, and only when both
/// `--state-dir` and `--ui-test-record-real-writes <file>` are given. Any other
/// launch reads its arguments, finds no flag, and makes none of this.
///
/// **How.** macOS's file events mark each change made by the process that is
/// listening (`kFSEventStreamEventFlagOwnEvent`), whichever call made it, and
/// keep two processes' changes to one file apart. Measured on 2026-12-23; the
/// table is in `documentation/09-mac-app.md`.
///
/// **What it cannot see**, each with a line of its own in the record, so the
/// test can say "cannot tell" rather than pass:
/// - what a child process writes. The kernel says whether one was started
///   (`child`), not what it did.
/// - a real setting's file, which the preferences daemon writes. A change made
///   through `UserDefaults` is recorded by name (`setting`, or `appkit` for a
///   key AppKit keeps for itself). Every setting is looked at once more at the
///   end, for a change whose notice had not come, or that posts none
///   (`CFPreferences`). Another copy's change can be named too, when it lands
///   between two looks.
/// - a file held open for writing, which is reported only when it is closed.
///   Any still open at the end is recorded (`held`).
/// - events macOS said it dropped (`missed`).
///
/// **Never heard is not dropped.** `unheard` is written when no event came at
/// the start, and the record has `ended` and no `finished` when the last one
/// never came. Either may be a fault in the recorder, so the test fails.
///
/// **And with no line at all:** what a program macOS starts for the app writes
/// (a launch agent, a helper service, an app opened through the workspace),
/// a `CFPreferences` change put back before the end, and what another thread
/// does between the recorder's last look and the process's end. So a file missing
/// from the record is never proof that another Plantoir changed it, and the
/// test does not take it as that.
@MainActor
final class RealWriteRecorder {

    // MARK: - Stored properties

    nonisolated static let flag: String = "--ui-test-record-real-writes"

    /// The folders in the home folder listened to: every place the test judges
    /// a leak in (`RealWriteRecord.realPlaces`) and as little else as can be.
    /// Not the whole home folder, which this was until 2026-12-25: with
    /// anything being built there macOS dropped events, and the test could
    /// then say nothing.
    nonisolated static let foldersWatched: [String] = [
        "Library/Logs/Plantoir",
        "Library/Application Support/Plantoir",
        "Library/LaunchAgents",
        "Library/Preferences",
    ]

    /// The app's own recorder, held until the process ends.
    static private(set) var running: RealWriteRecorder?

    /// A run loop mode nothing else uses, so waiting for the last events at
    /// the end runs none of the app's other work.
    static let finishingMode: CFRunLoopMode = CFRunLoopMode("ca.russellgordon.Plantoir.real-write-recorder" as CFString)

    let recordURL: URL
    let homePath: String
    let statePath: String
    let preferencesDomain: String

    /// How long file events may take to come, at the start, where the app waits
    /// for them, and at the end. Met only on a Mac whose events have stopped or
    /// are far behind, or by a fault in the recorder. Nothing here can tell those
    /// apart, so the record says only what was not heard, and the test fails.
    nonisolated static let longestWaitAtTheStart: TimeInterval = 20
    /// How long the streams there are may hear nothing before another is made.
    nonisolated static let timeBeforeAnotherStream: TimeInterval = 4
    nonisolated static let longestWaitAtTheEnd: TimeInterval = 60

    /// The start of the names of the files made at the start, until macOS
    /// reports one.
    let startMarkerPath: String

    /// Written last of all: once its event arrives, every earlier one has.
    let endMarkerPath: String

    private var record: FileHandle?
    private var streams: [FSEventStreamRef] = []
    /// The address of the stream a start marker was reported to.
    private var hearingStream: Int?
    private var childNotices: Int32 = -1
    private var settingsObserver: NSObjectProtocol?
    private var settingsLastSeen: [String: Any] = [:]
    private var linesWritten: Set<String> = []
    private var endMarkerSeen: Bool = false

    // MARK: - Initializer

    init(recordURL: URL, home: URL, stateDirectory: URL, preferencesDomain: String) {
        self.recordURL = recordURL
        self.homePath = RealWriteRecorder.pathOnDisk(home)
        self.statePath = RealWriteRecorder.pathOnDisk(stateDirectory)
        self.preferencesDomain = preferencesDomain
        self.startMarkerPath = statePath + "/real-write-recorder-start-" + UUID().uuidString + "-"
        self.endMarkerPath = statePath + "/real-write-recorder-end-" + UUID().uuidString
    }

    // MARK: - Functions

    /// The file to record into and the state folder, when the arguments ask
    /// for a recorder and name a usable state folder; otherwise nil.
    nonisolated static func request(from arguments: [String]) -> (record: URL, stateDirectory: URL)? {
        guard let flagIndex = arguments.firstIndex(of: flag), flagIndex + 1 < arguments.count else {
            return nil
        }
        guard let stateDirectory = try? RealHome.stateDirectory(fromArguments: arguments) else {
            return nil
        }
        return (record: URL(fileURLWithPath: arguments[flagIndex + 1]), stateDirectory: stateDirectory)
    }

    /// Starts the app's recorder when the arguments ask for one. Called before
    /// anything else the app does, so nothing it writes comes first.
    static func startIfAsked(arguments: [String]) {
        guard let asked = request(from: arguments) else {
            return
        }
        let recorder: RealWriteRecorder = RealWriteRecorder(
            recordURL: asked.record,
            home: RealHome.realHomeForTheRecorder,
            stateDirectory: asked.stateDirectory,
            preferencesDomain: Bundle.main.bundleIdentifier ?? ""
        )
        running = recorder
        recorder.start()
        finishWhenTheProcessExits()
    }

    /// The last thing the process does, after the whole quit path. Without a
    /// `finished` line, the test fails.
    nonisolated private static func finishWhenTheProcessExits() {
        atexit {
            if Thread.isMainThread == false {
                return
            }
            MainActor.assumeIsolated {
                RealWriteRecorder.running?.finish()
            }
        }
    }

    /// Starts listening. `watching` is written only once macOS is heard, and
    /// `unheard` when it never was.
    func start() {
        FileManager.default.createFile(atPath: recordURL.path, contents: nil)
        record = try? FileHandle(forWritingTo: recordURL)
        let isListeningForChildren: Bool = listenForChildren()
        settingsLastSeen = PlantoirDefaults.savedSettings(inDomain: preferencesDomain)
        settingsObserver = NotificationCenter.default.addObserver(
            forName: UserDefaults.didChangeNotification, object: nil, queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                self?.recordChangedSettings()
            }
        }
        if listenForFiles() && isListeningForChildren {
            note(waitUntilHeard() ? "watching" : "unheard")
        }
    }

    /// Makes empty files in the state folder until macOS reports one, and
    /// keeps the stream it was reported to. False when none ever was.
    ///
    /// A stream that has started is not yet one that hears: on a busy Mac the
    /// first writes after it can go unreported, and now and then a stream hears
    /// nothing at all. So while none has, another is made beside those already
    /// there. The earlier ones stay: one that is only late may still answer.
    private func waitUntilHeard() -> Bool {
        let deadline: Date = Date().addingTimeInterval(RealWriteRecorder.longestWaitAtTheStart)
        var nextStream: Date = Date().addingTimeInterval(RealWriteRecorder.timeBeforeAnotherStream)
        var made: Int = 0
        while hearingStream == nil && Date() < deadline {
            if Date() >= nextStream {
                _ = listenForFiles()
                nextStream = Date().addingTimeInterval(RealWriteRecorder.timeBeforeAnotherStream)
            }
            made += 1
            FileManager.default.createFile(atPath: startMarkerPath + String(made), contents: nil)
            // Ends early on any event; a second marker then does no harm.
            CFRunLoopRunInMode(RealWriteRecorder.finishingMode, 0.5, true)
        }
        guard let hearingStream else {
            return false
        }
        stopStreams(except: hearingStream)
        return true
    }

    /// Stops every stream, or all but the one with this address.
    private func stopStreams(except kept: Int?) {
        var remaining: [FSEventStreamRef] = []
        for stream in streams {
            if Int(bitPattern: stream) == kept {
                remaining.append(stream)
                continue
            }
            FSEventStreamStop(stream)
            FSEventStreamInvalidate(stream)
            FSEventStreamRelease(stream)
        }
        streams = remaining
    }

    /// Waits for the last file events, then closes the record.
    func finish() {
        if streams.isEmpty {
            return
        }
        recordFilesHeldOpen()
        FileManager.default.createFile(atPath: endMarkerPath, contents: nil)
        // Ends on the marker's own event. At the limit `finished` is not
        // written. Not waited for when no stream has ever heard anything.
        let deadline: Date = Date().addingTimeInterval(RealWriteRecorder.longestWaitAtTheEnd)
        while hearingStream != nil && endMarkerSeen == false && Date() < deadline {
            CFRunLoopRunInMode(RealWriteRecorder.finishingMode, deadline.timeIntervalSinceNow, true)
        }
        // Again, now that the last events have come: another thread may have
        // opened a file, or changed a setting, since the first look. A
        // setting's own notice is delivered on the main queue, which the mode
        // above does not serve.
        recordFilesHeldOpen()
        recordChangedSettings()
        stopStreams(except: nil)
        if let settingsObserver {
            NotificationCenter.default.removeObserver(settingsObserver)
        }
        if aChildWasStarted() {
            note("child")
        }
        close(childNotices)
        // The app got this far, whether or not macOS was heard to the end.
        note("ended")
        if endMarkerSeen {
            note("finished")
        }
        try? record?.close()
        record = nil
    }

    // MARK: - Files

    /// Listens to `foldersWatched`, each whether or not it is there yet, and
    /// to the state folder for the end marker. On the main run loop, so there
    /// is one thread and no lock.
    ///
    /// `FSEventStreamScheduleWithRunLoop` is deprecated, and used knowingly:
    /// its only replacement takes a dispatch queue, which this project does
    /// not use, and nothing else in macOS says which process made a change
    /// without an entitlement. It warns in Debug builds only.
    private func listenForFiles() -> Bool {
        var context: FSEventStreamContext = FSEventStreamContext(
            version: 0, info: Unmanaged.passUnretained(self).toOpaque(), retain: nil, release: nil, copyDescription: nil
        )
        let flags: Int = kFSEventStreamCreateFlagUseCFTypes | kFSEventStreamCreateFlagFileEvents
            | kFSEventStreamCreateFlagMarkSelf
        var watchedPaths: [String] = [statePath]
        for folder in RealWriteRecorder.foldersWatched {
            watchedPaths.append(homePath + "/" + folder)
        }
        guard let made = FSEventStreamCreate(
            nil, RealWriteRecorder.eventsArrived, &context, watchedPaths as CFArray,
            FSEventStreamEventId(kFSEventStreamEventIdSinceNow), 0.2, FSEventStreamCreateFlags(flags)
        ) else {
            return false
        }
        FSEventStreamScheduleWithRunLoop(made, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        FSEventStreamScheduleWithRunLoop(made, CFRunLoopGetMain(), RealWriteRecorder.finishingMode.rawValue)
        streams.append(made)
        return FSEventStreamStart(made)
    }

    nonisolated private static let eventsArrived: FSEventStreamCallback = { stream, info, count, paths, flags, _ in
        guard let info else {
            return
        }
        let recorder: RealWriteRecorder = Unmanaged<RealWriteRecorder>.fromOpaque(info).takeUnretainedValue()
        let changedPaths: [String] = (Unmanaged<NSArray>.fromOpaque(paths).takeUnretainedValue() as? [String]) ?? []
        var changedFlags: [Int] = []
        for index in 0..<count {
            changedFlags.append(Int(flags[index]))
        }
        let streamAddress: Int = Int(bitPattern: stream)
        MainActor.assumeIsolated {
            recorder.filesChanged(paths: changedPaths, flags: changedFlags, streamAddress: streamAddress)
        }
    }

    private func filesChanged(paths: [String], flags: [Int], streamAddress: Int) {
        if paths.count != flags.count {
            note("missed")
            return
        }
        let dropped: Int = kFSEventStreamEventFlagMustScanSubDirs | kFSEventStreamEventFlagUserDropped
            | kFSEventStreamEventFlagKernelDropped | kFSEventStreamEventFlagEventIdsWrapped
        for (index, path) in paths.enumerated() {
            if path.hasPrefix(startMarkerPath) && hearingStream == nil {
                hearingStream = streamAddress
            }
            if path == endMarkerPath {
                endMarkerSeen = true
            }
            // Only once the app has gone on, and only in the stream kept.
            if flags[index] & dropped != 0 && streamAddress == hearingStream {
                note("missed")
            }
            if flags[index] & kFSEventStreamEventFlagOwnEvent != 0 && isReal(path) {
                note("file " + path)
            }
        }
    }

    /// In the home folder and not in the state folder.
    private func isReal(_ path: String) -> Bool {
        if path == statePath || path.hasPrefix(statePath + "/") {
            return false
        }
        return path.hasPrefix(homePath + "/")
    }

    /// Files this process still holds open for writing: their events would
    /// come only as they close, after the last one the recorder can hear.
    private func recordFilesHeldOpen() {
        for descriptor in 0..<getdtablesize() {
            let mode: Int32 = fcntl(descriptor, F_GETFL)
            if mode == -1 || mode & O_ACCMODE == O_RDONLY {
                continue
            }
            var buffer: [CChar] = [CChar](repeating: 0, count: Int(MAXPATHLEN))
            if fcntl(descriptor, F_GETPATH, &buffer) == -1 {
                continue
            }
            let path: String = RealWriteRecorder.text(from: buffer)
            if isReal(path) {
                note("held " + path)
            }
        }
    }

    // MARK: - Settings

    /// Names each real setting that differs since the last look: at each
    /// notice, which is posted only for a change made in this process, and
    /// once at the end.
    private func recordChangedSettings() {
        let now: [String: Any] = PlantoirDefaults.savedSettings(inDomain: preferencesDomain)
        for (key, value) in now {
            if let before = settingsLastSeen[key], (before as AnyObject).isEqual(value) {
                continue
            }
            noteSetting(key)
        }
        for (key, _) in settingsLastSeen where now[key] == nil {
            noteSetting(key)
        }
        settingsLastSeen = now
    }

    /// AppKit's own keys change on every run and are put back at once
    /// (`AppKitBookkeepingGuard`), so they are told from Plantoir's settings.
    private func noteSetting(_ key: String) {
        if PlantoirDefaults.isOwnedByAppKit(key, prefixes: PlantoirDefaults.appKitOwnedKeyPrefixes) {
            note("appkit " + key)
        } else {
            note("setting " + key)
        }
    }

    // MARK: - Child processes

    /// Asks the kernel to remember whether this process starts another.
    private func listenForChildren() -> Bool {
        childNotices = kqueue()
        var wanted: kevent = kevent(
            ident: UInt(getpid()), filter: Int16(EVFILT_PROC), flags: UInt16(EV_ADD | EV_CLEAR),
            fflags: UInt32(NOTE_FORK), data: 0, udata: nil
        )
        return kevent(childNotices, &wanted, 1, nil, 0, nil) == 0
    }

    /// Whether one was started since. An answer that cannot be read is yes.
    private func aChildWasStarted() -> Bool {
        var notice: kevent = kevent()
        var noWait: timespec = timespec()
        return kevent(childNotices, nil, 0, &notice, 1, &noWait) != 0
    }

    // MARK: - The record

    /// One line, once, on the disk at once.
    private func note(_ line: String) {
        let oneLine: String = line.replacingOccurrences(of: "\n", with: " ")
        if linesWritten.insert(oneLine).inserted {
            try? record?.write(contentsOf: Data((oneLine + "\n").utf8))
        }
    }

    /// The path as file events spell it (`/private/tmp`, not `/tmp`).
    private static func pathOnDisk(_ folder: URL) -> String {
        var buffer: [CChar] = [CChar](repeating: 0, count: Int(PATH_MAX))
        if realpath(folder.path, &buffer) == nil {
            return folder.standardizedFileURL.path
        }
        return text(from: buffer)
    }

    private static func text(from buffer: [CChar]) -> String {
        var bytes: [UInt8] = []
        for character in buffer {
            if character == 0 {
                break
            }
            bytes.append(UInt8(bitPattern: character))
        }
        return String(decoding: bytes, as: UTF8.self)
    }
}
#endif
