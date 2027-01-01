import Foundation

/// A course's materials in an archive or a backup of it
/// (`contracts/course-management.json` → `backups.materials`): a folder of
/// their own beside the course's at the top of the zip.
nonisolated enum MaterialsInAZip {

    // MARK: - Types

    enum Place: Equatable {
        case insideTheWorkingFolder
        case outsideTheWorkingFolder
        /// It holds the courses, or is among them: a copy would hold every
        /// course and every backup.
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

    /// The folder a zip of the course takes in, or nil: none is there. Throws
    /// when it may be there and cannot be read, so that no zip is made that
    /// leaves work out.
    static func folder(ofCourseAt courseURL: URL) throws -> URL? {
        let path: String = MaterialsFolder.location(courseDirectory: courseURL).path
        if place(of: path, workingFolder: workingFolder(ofCourseAt: courseURL)) == .aroundTheCourses {
            return nil
        }
        if isAFolder(path) {
            return URL(fileURLWithPath: path)
        }
        if RememberedFolder.volumeIsMissing(for: path) {
            throw MaterialsNotCopied.driveIsNotConnected(folder: path, course: courseURL.lastPathComponent)
        }
        var information: stat = stat()
        if stat(path, &information) != 0 && errno != ENOENT && errno != ENOTDIR {
            throw MaterialsNotCopied.couldNotBeRead(folder: path, course: courseURL.lastPathComponent)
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
            // A locked file is copied locked, and could not be deleted.
            _ = run("/usr/bin/chflags", ["-R", "nouchg", staging.path], in: staging)
            try? fileManager.removeItem(at: staging)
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

    /// The bytes the materials add to an archive of the course.
    static func bytes(ofCourseAt courseURL: URL) -> Int64 {
        guard let folder = try? folder(ofCourseAt: courseURL) else {
            return 0
        }
        return WholeCourseRestore.sizeOfWhatAnArchiveHolds(folder)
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
/// could not go into it (rulings 376 and 377;
/// `contracts/course-management.json` → `backups.materials.wording`).
nonisolated enum MaterialsNotCopied: LocalizedError {
    case driveIsNotConnected(folder: String, course: String)
    case couldNotBeRead(folder: String, course: String)

    // MARK: - Computed properties

    var errorDescription: String? {
        switch self {
        case .driveIsNotConnected(let folder, let course):
            return "\(course) keeps its materials in the folder “\(UndoPlacePath.lastPart(of: folder))”, which is on a drive that is not connected.\n\nNothing has been changed. Connect the drive, then try again."
        case .couldNotBeRead(let folder, let course):
            return "\(course) keeps its materials in the folder “\(UndoPlacePath.lastPart(of: folder))”, and Plantoir could not copy them.\n\nNothing has been changed. In the Finder, check that every file in the folder opens, then try again."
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

    /// The new folder's path in the working folder, for the teacher.
    var putInsteadAt: String? {
        return isInstead ? placeURL.lastPathComponent : nil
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
    func put() throws {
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
            if !UndoPlacePath.renameExclusively(stagedURL.path, onto: placeURL.path) {
                // Another disk: copied beside its place first, so that the
                // place never holds half of it.
                let copy: URL = holder.appendingPathComponent(".plantoir-materials-" + UUID().uuidString)
                do {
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

    /// Only those that are empty: `rmdir` takes no other.
    private func takeAwayTheFoldersMade() {
        for folder in foldersMade {
            _ = rmdir(folder)
        }
        foldersMade = []
    }
}
