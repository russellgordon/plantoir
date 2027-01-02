import CryptoKit
import Foundation

/// What each archive holds of its course's materials, for the line on the
/// archive's page (`contracts/course-management.json` →
/// `backups.materials.restoreFromArchived`).
///
/// An archive never changes, so its materials are unpacked once. After that
/// only the folder is looked at again, and of its files only those that have
/// changed are read. An actor: none of it runs on the main actor, and one look
/// runs at a time.
actor ArchivedMaterials {

    // MARK: - Types

    /// An archive, and the course it would be restored over.
    private struct Asked: Hashable {

        // MARK: - Stored properties

        let archive: URL
        let course: URL
    }

    /// Where an archive's materials belong.
    private enum Belongs {
        case nowhere
        case inFolder(String)
    }

    private struct FileRead {

        // MARK: - Stored properties

        let size: Int64
        let changed: Date
        let digest: SHA256.Digest
    }

    private struct FileHeld {

        // MARK: - Stored properties

        let size: Int64
        let digest: SHA256.Digest
    }

    // MARK: - Stored properties

    static let shared: ArchivedMaterials = ArchivedMaterials()

    private var belongs: [Asked: Belongs] = [:]

    /// The files of each archive's materials, by their place in the folder.
    private var held: [URL: [String: FileHeld]] = [:]

    /// The files of the folders, by their full path, as they were last read.
    private var filesRead: [String: FileRead] = [:]

    // MARK: - Functions

    /// The folder an archive's page names: the one that would be kept if the
    /// archive were restored now, over the course at `courseURL`, and in which
    /// something of the archive's is missing or differs. Nil when the archive
    /// holds no materials, or none that is not in that folder, or is of a
    /// course kept for reference, which comes back beside it. Nil too when
    /// nobody waits for the answer any more.
    func folderKept(byRestoring item: ArchivedItem, over courseURL: URL) -> URL? {
        if Task.isCancelled {
            return nil
        }
        guard case .inFolder(let folder) = whereTheyBelong(item, over: courseURL),
              MaterialsInAZip.isAFolder(folder), !Task.isCancelled,
              let files = filesHeld(in: item.fileURL) else {
            return nil
        }
        for (place, file) in files {
            if Task.isCancelled {
                return nil
            }
            if !isTheSame(file, at: folder + "/" + place) {
                return URL(fileURLWithPath: folder)
            }
        }
        return nil
    }

    private func whereTheyBelong(_ item: ArchivedItem, over courseURL: URL) -> Belongs {
        let asked: Asked = Asked(archive: item.fileURL, course: courseURL)
        if let known = belongs[asked] {
            return known
        }
        // An archive that is away now is read when it is back.
        if !FileManager.default.fileExists(atPath: item.fileURL.path) {
            return .nowhere
        }
        if !MaterialsInAZip.areIn(item.fileURL) || CourseRestorer.isKeptForReference(item) {
            belongs[asked] = .nowhere
            return .nowhere
        }
        guard let staging = makeStaging(for: item.fileURL) else {
            return .nowhere
        }
        defer {
            MaterialsInAZip.remove(staging)
        }
        // None recorded in there: the folder is the course's default.
        _ = MaterialsInAZip.take(item.courseCode + "/.internal/handouts", outOf: item.fileURL, into: staging)
        let recorded: MaterialsFolder.Location = MaterialsFolder.location(
            courseDirectory: courseURL, recordedIn: staging.appendingPathComponent(item.courseCode)
        )
        belongs[asked] = .inFolder(recorded.path)
        return .inFolder(recorded.path)
    }

    /// Nil when they cannot be unpacked now.
    private func filesHeld(in archive: URL) -> [String: FileHeld]? {
        if let known = held[archive] {
            return known
        }
        guard let staging = makeStaging(for: archive) else {
            return nil
        }
        defer {
            MaterialsInAZip.remove(staging)
        }
        let unpacked: URL = staging.appendingPathComponent(MaterialsInAZip.nameInTheZip)
        guard MaterialsInAZip.take(MaterialsInAZip.nameInTheZip, outOf: archive, into: staging),
              let places = try? FileManager.default.subpathsOfDirectory(atPath: unpacked.path) else {
            return nil
        }
        var files: [String: FileHeld] = [:]
        for place in places {
            let path: String = unpacked.path + "/" + place
            if MaterialsInAZip.isAFolder(path) {
                continue
            }
            guard let size = sizeAndDate(ofFileAt: path)?.size, let digest = digest(ofFileAt: path) else {
                return nil
            }
            files[place] = FileHeld(size: size, digest: digest)
        }
        held[archive] = files
        return files
    }

    private func isTheSame(_ file: FileHeld, at path: String) -> Bool {
        guard let now = sizeAndDate(ofFileAt: path), now.size == file.size else {
            return false
        }
        if let read = filesRead[path], read.size == now.size, read.changed == now.changed {
            return read.digest == file.digest
        }
        guard let digest = digest(ofFileAt: path) else {
            return false
        }
        filesRead[path] = FileRead(size: now.size, changed: now.changed, digest: digest)
        return digest == file.digest
    }

    /// Nil for anything that is not a file.
    private func sizeAndDate(ofFileAt path: String) -> (size: Int64, changed: Date)? {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: path),
              attributes[.type] as? FileAttributeType == .typeRegular,
              let size = attributes[.size] as? NSNumber,
              let changed = attributes[.modificationDate] as? Date else {
            return nil
        }
        return (size: size.int64Value, changed: changed)
    }

    /// Read a piece at a time, because a video can be among the materials.
    private func digest(ofFileAt path: String) -> SHA256.Digest? {
        guard let file = FileHandle(forReadingAtPath: path) else {
            return nil
        }
        defer {
            try? file.close()
        }
        var hasher: SHA256 = SHA256()
        do {
            while let piece = try file.read(upToCount: 1_048_576), !piece.isEmpty {
                hasher.update(data: piece)
            }
        } catch {
            return nil
        }
        return hasher.finalize()
    }

    private func makeStaging(for archive: URL) -> URL? {
        return try? FileManager.default.url(
            for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: archive, create: true
        )
    }
}
