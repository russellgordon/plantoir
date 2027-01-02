import Foundation

/// A course's materials in an archive or a backup of it
/// (`contracts/course-management.json` → `backups.materials`): a folder of
/// their own beside the course's at the top of the zip.
nonisolated enum MaterialsInAZip {

    // MARK: - Types

    enum Place: Equatable {
        case insideTheWorkingFolder
        case outsideTheWorkingFolder
        /// It is, or holds, the working folder, or is inside `courses`.
        case aroundTheCourses
    }

    // MARK: - Stored properties

    /// No course's folder can have this name: a code has no underscore.
    static let nameInTheZip: String = "_Materials"

    // MARK: - Functions

    static func place(of path: String, workingFolder: URL) -> Place {
        let folder: String = UndoPlacePath.canonical(path)
        let root: String = UndoPlacePath.canonical(workingFolder.path)
        if folder == root || root.hasPrefix(folder == "/" ? "/" : folder + "/") {
            return .aroundTheCourses
        }
        guard let inside = UndoPlacePath.relative(of: path, under: workingFolder) else {
            return .outsideTheWorkingFolder
        }
        let first: String = UndoPlacePath.parts(of: inside).first ?? ""
        return first.lowercased() == "courses" ? .aroundTheCourses : .insideTheWorkingFolder
    }

    /// What keeps a zip of the course from taking its materials in, as far as
    /// two cheap looks at the disk can tell (`backups.materials.greyed`). Nil
    /// for a folder that is simply gone, which keeps nothing from being done.
    static func hold(ofCourseAt courseURL: URL) -> MaterialsHold? {
        let path: String = MaterialsFolder.location(courseDirectory: courseURL).path
        let root: URL = workingFolder(ofCourseAt: courseURL)
        if place(of: path, workingFolder: root) == .aroundTheCourses {
            var parts: [String] = []
            if let inside = UndoPlacePath.relative(of: path, under: root) {
                parts = UndoPlacePath.parts(of: inside)
            }
            // A folder inside this course, or another, is one like any other.
            // Not the whole of `courses`, nor its backups.
            if parts.count < 2 || parts[1].hasPrefix("_") || parts[1].hasPrefix(".") {
                return .holdsTheCourses
            }
        }
        if !isAFolder(path) && RememberedFolder.volumeIsMissing(for: path) {
            return .driveIsNotConnected
        }
        return nil
    }

    /// The folder a zip of the course takes in, or nil: none is there, or it
    /// is inside the course and so in the zip already. Throws when its work
    /// would be left out: what `hold` says, asked again here because a drive
    /// can go between the two, or a folder that cannot be read.
    static func folder(ofCourseAt courseURL: URL) throws -> URL? {
        let path: String = MaterialsFolder.location(courseDirectory: courseURL).path
        switch hold(ofCourseAt: courseURL) {
        case .driveIsNotConnected:
            throw MaterialsNotCopied.driveIsNotConnected(folder: path)
        case .holdsTheCourses:
            throw MaterialsNotCopied.holdsTheCourses(course: name(ofCourseAt: courseURL))
        case nil:
            break
        }
        if let inside = UndoPlacePath.relative(of: path, under: workingFolder(ofCourseAt: courseURL)) {
            let parts: [String] = UndoPlacePath.parts(of: inside)
            if parts.count > 1 && parts[0].lowercased() == "courses"
                && parts[1].lowercased() == courseURL.lastPathComponent.lowercased() {
                return nil
            }
        }
        if isAFolder(path) {
            return URL(fileURLWithPath: path)
        }
        var information: stat = stat()
        if stat(path, &information) != 0 && errno != ENOENT && errno != ENOTDIR {
            throw MaterialsNotCopied.couldNotBeRead(file: nil, folder: path)
        }
        return nil
    }

    /// Adds a copy of `folder` to the zip, and reads the copy back. Throws
    /// when it is not whole: the caller then has no zip at all, so nothing
    /// is ever removed on the strength of a copy that was not made.
    static func add(_ folder: URL, to zipURL: URL) throws {
        let fileManager: FileManager = FileManager.default
        // The zip names a folder as it is on the disk, so it is copied under
        // the name it has in there: on the same disk, where a copy takes no
        // room of its own on a Mac's usual kind.
        let staging: URL = try fileManager.url(
            for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: zipURL, create: true
        )
        defer {
            remove(staging)
        }
        try fileManager.copyItem(at: folder, to: staging.appendingPathComponent(nameInTheZip))
        let zipped: (status: Int32, said: ProgramPipes.Collected) = run(
            "/usr/bin/zip", ["-r", "-q", "-X", zipURL.path, nameInTheZip, "-x", "*/.DS_Store"], in: staging
        )
        if zipped.status != 0 {
            throw CourseArchiver.couldNotWriteTheArchive(status: zipped.status, zipSaid: zipped.said)
        }
        let readBack: (status: Int32, said: ProgramPipes.Collected) = run(
            "/usr/bin/unzip", ["-tqq", zipURL.path, nameInTheZip + "/*"], in: staging
        )
        if readBack.status != 0 {
            throw CourseArchiver.couldNotWriteTheArchive(status: readBack.status, zipSaid: readBack.said)
        }
    }

    /// Deletes a copy made here. A locked file is copied locked, and could not
    /// be deleted.
    static func remove(_ staging: URL) {
        _ = run("/usr/bin/chflags", ["-R", "nouchg", staging.path], in: staging)
        try? FileManager.default.removeItem(at: staging)
    }

    /// The bytes the materials add to an archive of the course.
    static func bytes(ofCourseAt courseURL: URL) -> Int64 {
        guard let folder = try? folder(ofCourseAt: courseURL) else {
            return 0
        }
        return WholeCourseRestore.sizeOfWhatAnArchiveHolds(folder)
    }

    /// The room a copy needs on the working folder's disk while it is made. A
    /// folder on that disk is copied there first at no cost, when the disk can
    /// share a file's bytes between two copies; any other is there twice.
    static func roomNeeded(ofCourseAt courseURL: URL) -> Int64 {
        guard let folder = try? folder(ofCourseAt: courseURL) else {
            return 0
        }
        let canShare: Bool? = try? courseURL.resourceValues(forKeys: [.volumeSupportsFileCloningKey]).volumeSupportsFileCloning
        return roomNeeded(
            bytes: bytes(ofCourseAt: courseURL),
            isShared: canShare == true && ReferenceZipSource.areOnTheSameDisk(folder, courseURL)
        )
    }

    static func roomNeeded(bytes: Int64, isShared: Bool) -> Int64 {
        return isShared ? bytes : 2 * bytes
    }

    /// The course as a teacher reads its name.
    static func name(ofCourseAt courseURL: URL) -> String {
        return CourseRestorer.keptForReferenceOnDisk(courseAt: courseURL) ?? courseURL.lastPathComponent
    }

    /// Whether a zip holds materials. False for a file that is no zip.
    static func areIn(_ zipURL: URL) -> Bool {
        return run("/usr/bin/zipinfo", ["-1", zipURL.path, nameInTheZip + "/*"], in: zipURL.deletingLastPathComponent()).status == 0
    }

    /// Takes one folder out of a zip. `tar`, because it can take one alone and
    /// writes its names as the zip has them, accents included.
    static func take(_ name: String, outOf zipURL: URL, into folder: URL) -> Bool {
        return run("/usr/bin/tar", ["-xf", zipURL.path, "-C", folder.path, name], in: folder).status == 0
    }

    /// Whether `copy` holds a file that `folder` does not: none at that place
    /// in it, or, when `orDiffers`, another one. True when it cannot be told.
    static func holdsMore(_ copy: URL, than folder: URL, orDiffers: Bool) -> Bool {
        let fileManager: FileManager = FileManager.default
        guard let paths = try? fileManager.subpathsOfDirectory(atPath: copy.path) else {
            return true
        }
        for path in paths {
            let copied: String = copy.appendingPathComponent(path).path
            if isAFolder(copied) {
                continue
            }
            let there: String = folder.appendingPathComponent(path).path
            if !fileManager.fileExists(atPath: there) {
                return true
            }
            if orDiffers && !fileManager.contentsEqual(atPath: copied, andPath: there) {
                return true
            }
        }
        return false
    }

    /// Whether a zip holds materials that are not in the course's folder for
    /// them, so that deleting the zip would lose them. `inZip` is the course's
    /// folder in the zip, whose record is read when the course is gone.
    static func areOnly(in zipURL: URL, ofCourseAt courseURL: URL, inZip: String, orDiffer: Bool) -> Bool {
        if !areIn(zipURL) {
            return false
        }
        guard let staging = try? FileManager.default.url(
            for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: zipURL, create: true
        ) else {
            return true
        }
        defer {
            remove(staging)
        }
        if !take(nameInTheZip, outOf: zipURL, into: staging) {
            return true
        }
        var recordedIn: URL? = nil
        if !isAFolder(courseURL.path) {
            _ = take(inZip + "/.internal/handouts", outOf: zipURL, into: staging)
            recordedIn = staging.appendingPathComponent(inZip)
        }
        let folder: String = MaterialsFolder.location(courseDirectory: courseURL, recordedIn: recordedIn).path
        return holdsMore(
            staging.appendingPathComponent(nameInTheZip), than: URL(fileURLWithPath: folder), orDiffers: orDiffer
        )
    }

    static func workingFolder(ofCourseAt courseURL: URL) -> URL {
        return courseURL.deletingLastPathComponent().deletingLastPathComponent()
    }

    static func isAFolder(_ path: String) -> Bool {
        var isDirectory: ObjCBool = false
        return FileManager.default.fileExists(atPath: path, isDirectory: &isDirectory) && isDirectory.boolValue
    }

    private static func run(
        _ program: String, _ arguments: [String], in folder: URL
    ) -> (status: Int32, said: ProgramPipes.Collected) {
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: program)
        process.arguments = arguments
        process.currentDirectoryURL = folder
        if program == "/usr/bin/tar" {
            var environment: [String: String] = ProcessInfo.processInfo.environment
            environment["LC_ALL"] = "en_US.UTF-8"
            process.environment = environment
        }
        let output: Pipe = Pipe()
        process.standardOutput = output
        let errors: Pipe = Pipe()
        process.standardError = errors
        do {
            try process.run()
        } catch {
            return (status: -1, said: ProgramPipes.Collected(output: Data(), errors: Data(error.localizedDescription.utf8)))
        }
        let collected: ProgramPipes.Collected = ProgramPipes.readToTheEnd(output: output, errors: errors)
        process.waitUntilExit()
        return (status: process.terminationStatus, said: collected)
    }
}

/// No zip was made and nothing was changed, because the course's materials
/// could not go into it (rulings 376 to 378 and 384;
/// `contracts/course-management.json` → `backups.materials.wording.notCopied`).
nonisolated enum MaterialsNotCopied: LocalizedError, Equatable {
    case driveIsNotConnected(folder: String)
    /// `file` is the name of the file that could not be read, when it is known.
    case couldNotBeRead(file: String?, folder: String)
    case holdsTheCourses(course: String)

    // MARK: - Types

    enum Wording {

        // MARK: - Functions

        static func notRemovedTitle(course: String) -> String {
            return "\(course) was not removed."
        }

        static func notBackedUpTitle(course: String) -> String {
            return "\(course) was not backed up."
        }

        static func groupNotRemovedTitle(group: String) -> String {
            return "The group “\(group)” was not removed."
        }
    }

    // MARK: - Computed properties

    /// Under the title, which says that nothing was done.
    var paragraphs: [String] {
        switch self {
        case .driveIsNotConnected(let folder):
            return [
                "Its materials folder, “\(UndoPlacePath.lastPart(of: folder))”, is on a drive that is not connected.",
                "Connect the drive, then choose Try Again.",
            ]
        case .couldNotBeRead(let file?, let folder):
            return [
                "Plantoir could not read “\(file)” in its materials folder, “\(UndoPlacePath.lastPart(of: folder))”.",
                "Check that the file opens, then choose Try Again.",
            ]
        case .couldNotBeRead(nil, let folder):
            return [
                "Plantoir could not read a file in its materials folder, “\(UndoPlacePath.lastPart(of: folder))”.",
                "Check that every file in the folder opens, then choose Try Again.",
            ]
        case .holdsTheCourses(let course):
            return [MaterialsHold.holdsTheCourses.removeButtonHelp(course: course)]
        }
    }

    /// What stopped it, for the activity record and for an assistant, which
    /// has no Try Again. A teacher reads `paragraphs`.
    var errorDescription: String? {
        return paragraphs[0]
    }

    // MARK: - Functions

    /// What stopped a copy of `folder`, which names the file when the system
    /// does.
    static func couldNotBeRead(_ folder: URL, because error: Error) -> MaterialsNotCopied {
        var file: String? = nil
        if let path = (error as NSError).userInfo[NSFilePathErrorKey] as? String, path.hasPrefix(folder.path + "/") {
            file = UndoPlacePath.lastPart(of: path)
        }
        return .couldNotBeRead(file: file, folder: folder.path)
    }
}

/// What a teacher is told of a course's materials when it has come back.
nonisolated enum MaterialsNews: Equatable, Sendable {
    /// Their own place could not be made: they are in this new folder.
    case putInstead(URL)
    /// Their folder was there and was kept, and the archive holds files that
    /// are not in it, or other versions: the archive stays in Archived.
    case archiveKept(URL)

    // MARK: - Computed properties

    /// The folder to show in the Finder.
    var folder: URL {
        switch self {
        case .putInstead(let folder), .archiveKept(let folder):
            return folder
        }
    }

    var sentence: String {
        switch self {
        case .putInstead(let folder):
            return RestoreWholeCourseWording.materialsPutInstead(folder: folder.lastPathComponent)
        case .archiveKept(let folder):
            return RestoreWholeCourseWording.materialsArchiveKept(folder: folder.lastPathComponent)
        }
    }
}

/// The materials an unpacked zip holds, coming back with their course: to the
/// folder the course records, when none is there (ruling 372.1); when that
/// place cannot be made, to a new folder in the working folder, which the
/// course then records (ruling 378).
nonisolated final class MaterialsComingBack {

    // MARK: - Stored properties

    /// Where the zip was unpacked.
    let stagedURL: URL

    let placeURL: URL

    /// A place outside the working folder cannot be named by an Undo step:
    /// the folder then stays when the restore is undone.
    let isInsideTheWorkingFolder: Bool

    /// True when the place recorded could not be made. The course as it was
    /// unpacked then records this one, and is not as its zip holds it.
    let isInstead: Bool

    /// What was put there, so that only that is ever taken away again.
    private var listingPutThere: String?

    /// The folders made to hold it, the innermost first.
    private var foldersMade: [String] = []

    // MARK: - Computed properties

    var news: MaterialsNews? {
        return isInstead ? MaterialsNews.putInstead(placeURL) : nil
    }

    // MARK: - Initializer

    private init(stagedURL: URL, placeURL: URL, isInsideTheWorkingFolder: Bool, isInstead: Bool) {
        self.stagedURL = stagedURL
        self.placeURL = placeURL
        self.isInsideTheWorkingFolder = isInsideTheWorkingFolder
        self.isInstead = isInstead
    }

    // MARK: - Functions

    /// Decides where they go. Nil when the zip holds none, or their folder is
    /// there: it is kept as it is, newer work included. `payload` is the
    /// course as it was unpacked, `courseURL` where it goes, and `taken` the
    /// places other courses' materials go to in the same step.
    ///
    /// One that goes outside the working folder is there when this returns,
    /// because only putting it there tells whether it can be. One that goes
    /// inside waits for the step, or for `put()`.
    static func plan(
        besideTheCourseUnpackedAt payload: URL, goingTo courseURL: URL, taken: [URL] = []
    ) throws -> MaterialsComingBack? {
        let staged: URL = payload.deletingLastPathComponent().appendingPathComponent(MaterialsInAZip.nameInTheZip)
        if !MaterialsInAZip.isAFolder(staged.path) {
            return nil
        }
        let recorded: URL = URL(fileURLWithPath: MaterialsFolder.location(courseDirectory: courseURL, recordedIn: payload).path)
        if MaterialsInAZip.isAFolder(recorded.path) {
            return nil
        }
        var holdsATakenPlace: Bool = false
        for other in taken {
            if (recorded.path + "/").hasPrefix(other.path + "/") {
                // Courses that share a folder: it comes back once.
                return nil
            }
            if other.path.hasPrefix(recorded.path + "/") {
                holdsATakenPlace = true
            }
        }
        let workingFolder: URL = MaterialsInAZip.workingFolder(ofCourseAt: courseURL)
        let place: MaterialsInAZip.Place = MaterialsInAZip.place(of: recorded.path, workingFolder: workingFolder)
        if !holdsATakenPlace && place != .aroundTheCourses && canBeMade(recorded.path) {
            let materials: MaterialsComingBack = MaterialsComingBack(
                stagedURL: staged, placeURL: recorded,
                isInsideTheWorkingFolder: place == .insideTheWorkingFolder, isInstead: false
            )
            if materials.isInsideTheWorkingFolder {
                return materials
            }
            do {
                try materials.put()
                return materials
            } catch {
                // Put in the working folder instead, below.
            }
        }
        let instead: URL = freePlace(forCourse: courseURL.lastPathComponent, in: workingFolder, taken: taken)
        try MaterialsFolder.record(instead.lastPathComponent, inTheCourseAt: payload)
        return MaterialsComingBack(stagedURL: staged, placeURL: instead, isInsideTheWorkingFolder: true, isInstead: true)
    }

    /// The folder that was there and is kept, when the zip holds a file that is
    /// not in it, or another version of one; nil when nothing would be lost
    /// with the zip. `comingBack` are the materials of other courses in the
    /// same step: a folder that is not there yet comes from one of them.
    static func folderKept(
        besideTheCourseUnpackedAt payload: URL, goingTo courseURL: URL, comingBack: [MaterialsComingBack] = []
    ) -> URL? {
        let staged: URL = payload.deletingLastPathComponent().appendingPathComponent(MaterialsInAZip.nameInTheZip)
        if !MaterialsInAZip.isAFolder(staged.path) {
            return nil
        }
        let recorded: URL = URL(fileURLWithPath: MaterialsFolder.location(courseDirectory: courseURL, recordedIn: payload).path)
        var willHold: URL = recorded
        for other in comingBack where !MaterialsInAZip.isAFolder(recorded.path) {
            if (recorded.path + "/").hasPrefix(other.placeURL.path + "/") {
                let inside: String = String(recorded.path.dropFirst(other.placeURL.path.count))
                willHold = URL(fileURLWithPath: other.stagedURL.path + inside)
            }
        }
        return MaterialsInAZip.holdsMore(staged, than: willHold, orDiffers: true) ? recorded : nil
    }

    /// The folder an archive's page names: the one `folderKept` would keep if
    /// the archive were restored now, over the course at `courseURL`, and in
    /// which something of the archive's is missing or differs. Nil when the
    /// archive holds no materials, or none that is not in that folder, or is of
    /// a course kept for reference, which comes back beside it. Off the
    /// main actor: the archive's materials are unpacked to be compared.
    @concurrent
    static func folderKept(byRestoring item: ArchivedItem, over courseURL: URL) async -> URL? {
        let zipURL: URL = item.fileURL
        if !MaterialsInAZip.areIn(zipURL) || CourseRestorer.isKeptForReference(item) {
            return nil
        }
        guard let staging = try? FileManager.default.url(
            for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: zipURL, create: true
        ) else {
            return nil
        }
        defer {
            MaterialsInAZip.remove(staging)
        }
        // None recorded in there: the folder is the course's default.
        _ = MaterialsInAZip.take(item.courseCode + "/.internal/handouts", outOf: zipURL, into: staging)
        let payload: URL = staging.appendingPathComponent(item.courseCode)
        let recorded: String = MaterialsFolder.location(courseDirectory: courseURL, recordedIn: payload).path
        if !MaterialsInAZip.isAFolder(recorded)
            || !MaterialsInAZip.take(MaterialsInAZip.nameInTheZip, outOf: zipURL, into: staging) {
            return nil
        }
        return folderKept(besideTheCourseUnpackedAt: payload, goingTo: courseURL)
    }

    /// Whether a folder can be made at `path`: nothing is there, and the
    /// nearest thing above it is a folder that takes new ones.
    private static func canBeMade(_ path: String) -> Bool {
        if UndoPlacePath.somethingIsAt(path) {
            return false
        }
        var above: String = (path as NSString).deletingLastPathComponent
        while above != "/" && !UndoPlacePath.somethingIsAt(above) {
            above = (above as NSString).deletingLastPathComponent
        }
        return MaterialsInAZip.isAFolder(above) && FileManager.default.isWritableFile(atPath: above)
    }

    /// "ICS3U Materials" in the working folder, or the next name that is
    /// free, as the Finder numbers them.
    private static func freePlace(forCourse courseName: String, in workingFolder: URL, taken: [URL]) -> URL {
        let name: String = courseName + " Materials"
        var place: URL = workingFolder.appendingPathComponent(name)
        var takenPaths: Set<String> = []
        for other in taken {
            takenPaths.insert(other.path)
        }
        var number: Int = 2
        while UndoPlacePath.somethingIsAt(place.path) || takenPaths.contains(place.path) {
            place = workingFolder.appendingPathComponent(name + " \(number)")
            number += 1
        }
        return place
    }

    /// The folder's op in a step whose zip is `zip`; nil for a place outside
    /// the working folder.
    func op(workingFolder: URL, heldBy zip: String, identity: UndoFileIdentity) throws -> (op: UndoOp, blob: Data)? {
        if !isInsideTheWorkingFolder {
            return nil
        }
        guard let path = UndoPlacePath.relative(of: placeURL.path, under: workingFolder),
              case .tree(let listing, _) = UndoTreeReading.read(at: stagedURL, rule: UndoTreeListing.Rule.forPlace(path)) else {
            throw JournaledStepError.couldNotRecordTheStep
        }
        var op: UndoOp = UndoOp.tree(.createTree, path: path, listing: listing)
        op.blobs = [listing.sha]
        op.heldBy = UndoHeldBy(zip: zip, identity: identity, inZip: MaterialsInAZip.nameInTheZip)
        return (op: op, blob: listing.data)
    }

    /// Puts them at their place, unless they are there by now. When it throws,
    /// nothing is there.
    ///
    /// `byCopying` is for a test: the way to another disk, on this one.
    func put(byCopying: Bool = false) throws {
        if listingPutThere != nil {
            return
        }
        let fileManager: FileManager = FileManager.default
        let holder: URL = placeURL.deletingLastPathComponent()
        var above: String = holder.path
        while above != "/" && !UndoPlacePath.somethingIsAt(above) {
            foldersMade.append(above)
            above = (above as NSString).deletingLastPathComponent
        }
        do {
            try fileManager.createDirectory(at: holder, withIntermediateDirectories: true)
            if byCopying || !UndoPlacePath.renameExclusively(stagedURL.path, onto: placeURL.path) {
                // Another disk: copied beside its place first, so that the
                // place never holds half of it.
                let copy: URL = holder.appendingPathComponent(MaterialsComingBack.copyPrefix + UUID().uuidString)
                do {
                    try Data(copy.path.utf8).write(
                        to: MaterialsComingBack.copyNote(inStaging: MaterialsComingBack.staging(of: stagedURL))
                    )
                    try fileManager.copyItem(at: stagedURL, to: copy)
                    try fileManager.moveItem(at: copy, to: placeURL)
                } catch {
                    try? fileManager.removeItem(at: copy)
                    throw error
                }
            }
        } catch {
            takeAwayTheFoldersMade()
            throw error
        }
        listingPutThere = UndoTreeReading.read(at: placeURL, rule: .everyItem).listingSha
    }

    /// Takes them away again, when the restore did not go ahead and they are
    /// still as they were put.
    func takeAway() {
        guard let listingPutThere else {
            return
        }
        if UndoTreeReading.read(at: placeURL, rule: .everyItem).listingSha == listingPutThere {
            try? FileManager.default.removeItem(at: placeURL)
        }
        takeAwayTheFoldersMade()
        self.listingPutThere = nil
    }

    /// The same after a step of the list's own that was not made. One left part
    /// way may yet be finished, and then needs them (`letGoOfLeftOut`'s rule).
    func takeAway(after error: Error) {
        if let stepError = error as? JournaledStepError {
            switch stepError {
            case .stoppedByATest, .leftPartWay, .couldNotFinish:
                return
            default:
                break
            }
        }
        takeAway()
    }

    // MARK: - Functions: a copy left half made

    /// Names the copy being made on another disk, in the restore's staging
    /// folder: when Plantoir is stopped during it, whoever clears that folder
    /// clears the copy too (`RestoreSwap.removeStaging`).
    private static let copyNoteName: String = "materials-copy"

    private static let copyPrefix: String = ".plantoir-materials-"

    /// The materials are unpacked one folder down in the staging folder.
    private static func staging(of stagedURL: URL) -> URL {
        return stagedURL.deletingLastPathComponent().deletingLastPathComponent()
    }

    static func copyNote(inStaging staging: URL) -> URL {
        return staging.appendingPathComponent(copyNoteName)
    }

    static func clearACopyLeft(byStaging staging: URL) {
        guard let data = try? Data(contentsOf: copyNote(inStaging: staging)) else {
            return
        }
        let copy: URL = URL(fileURLWithPath: String(decoding: data, as: UTF8.self))
        if copy.lastPathComponent.hasPrefix(copyPrefix) {
            try? FileManager.default.removeItem(at: copy)
        }
    }

    /// Only those that are empty: `rmdir` takes no other.
    private func takeAwayTheFoldersMade() {
        for folder in foldersMade {
            _ = rmdir(folder)
        }
        foldersMade = []
    }
}
