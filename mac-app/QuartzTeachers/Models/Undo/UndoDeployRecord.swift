import Foundation

/// #1071 D3a: what a deploy the app starts records, as ops of its ONE step
/// (`shared-rules.json` → `undo.deployStep`). Read from each leg's
/// `PLANTOIR_DEPLOY_REPLACED:` line (D1) and from the disk after the run;
/// nothing here reaches a host. `MultiDestinationDeployRunner` makes the
/// step through the door once its last leg has finished.
nonisolated enum UndoDeployRecord {

    // MARK: - Stored properties

    /// The line's prefix: `deploy.py`'s `DEPLOY_REPLACED_MARKER`, and the
    /// line `deploy.sh` prints for a folder leg.
    static let markerPrefix: String = "PLANTOIR_DEPLOY_REPLACED:"

    /// The start of a kept folder's name in the held place.
    static let keptFolderPrefix: String = "deploy-"

    // MARK: - Nested types

    /// What one leg's line says.
    struct Replaced: Equatable {

        // MARK: - Stored properties

        let destination: String

        /// Netlify's site id, Cloudflare's project name or GitHub's
        /// repository (`<owner>/<name>`); nil for a folder.
        let site: String?

        /// The version id live before, `nil` when nothing was live, or
        /// `UndoDeployStep.unknownBefore`.
        let before: String?

        let beforeCreated: String?

        /// The version the deploy made live; nil for a folder.
        let after: String?

        /// Where a folder leg kept what it replaced; nil when it kept
        /// nothing (D1's `"kept":null`).
        let kept: String?

        /// What a folder leg added, files then folders deepest first.
        let added: [String]
    }

    // MARK: - Functions

    /// What a line says, or nil when it does not read as D1 prints it.
    static func replaced(inLine line: String) -> Replaced? {
        guard line.hasPrefix(markerPrefix + " ") else {
            return nil
        }
        let json: String = String(line.dropFirst(markerPrefix.count + 1))
        guard let object = (try? JSONSerialization.jsonObject(with: Data(json.utf8))) as? [String: Any],
              let destination = object["destination"] as? String else {
            return nil
        }
        var added: [String] = []
        if let listed = object["added"] as? [Any] {
            for entry in listed {
                guard let path = entry as? String else {
                    return nil
                }
                added.append(path)
            }
        }
        var site: String? = object["site"] as? String
        if destination == "cloudflare_pages" {
            site = object["project"] as? String
        }
        if destination == "github_pages" {
            site = object["repository"] as? String
        }
        return Replaced(
            destination: destination,
            site: site,
            before: object["before"] as? String,
            beforeCreated: object["beforeCreated"] as? String,
            after: object["after"] as? String,
            kept: object["kept"] as? String,
            added: added
        )
    }

    /// The `website` op a web-host leg's line makes, or nil when the line
    /// does not carry what one needs (then the leg records nothing).
    ///
    /// `keptPlace` is where a GitHub Pages leg kept the website it replaced
    /// (#669); the other web hosts keep their own earlier versions.
    static func websiteOp(
        courseCode: String, section: Int, replaced: Replaced, keptPlace: URL? = nil
    ) -> UndoOp? {
        guard UndoDeployStep.webHosts.contains(replaced.destination),
              let site = replaced.site, !site.isEmpty,
              let after = replaced.after, !after.isEmpty else {
            return nil
        }
        var keptIn: String?
        if replaced.destination == "github_pages" {
            guard let keptPlace else {
                return nil
            }
            keptIn = UndoHeldByZip.heldPlace + "/" + keptPlace.lastPathComponent
        }
        let siteKey: String = UndoDeployStep.siteKey(replaced.destination)
        let afterValue: UndoJSON = .object([siteKey: .string(site), "version": .string(after)])
        var beforeValue: UndoJSON = .null
        if let before = replaced.before {
            if before == UndoDeployStep.unknownBefore {
                beforeValue = .string(UndoDeployStep.unknownBefore)
            } else if !before.isEmpty {
                beforeValue = .object([siteKey: .string(site), "version": .string(before)])
            }
        }
        let target: String = UndoDeployStep.family + ":" + courseCode + "/section" + String(section)
            + "/" + replaced.destination
        var op: UndoOp = UndoOp.external(target: target, before: beforeValue, after: afterValue)
        if replaced.destination == "netlify", beforeValue != .null, beforeValue != .string(UndoDeployStep.unknownBefore) {
            op.beforeCreated = replaced.beforeCreated
        }
        op.keptIn = keptIn
        return op
    }

    /// Whether a leg keeps, on this computer, what it replaces: a folder,
    /// and GitHub Pages, which keeps no earlier version itself (#669).
    static func keepsWhatItReplaces(destinationType: String) -> Bool {
        return destinationType == "local_folder" || destinationType == "github_pages"
    }

    /// A new folder for one deploy's leg to keep what it replaces
    /// in: a name of its own directly in the working folder's held place,
    /// `deploy-<pid>-<uuid>` with this process's id (the app, or its
    /// scheduled run), so the sweep at a later start can tell whether the
    /// deploy that made it may still be running (Round 39 number 5,
    /// `UndoKeptPlaceSweep`). `deploy.sh` makes it.
    static func newKeptPlace(forWorkingFolder root: URL) -> URL {
        let pid: Int32 = ProcessInfo.processInfo.processIdentifier
        return root
            .appendingPathComponent(UndoHeldByZip.heldPlace, isDirectory: true)
            .appendingPathComponent(keptFolderPrefix + String(pid) + "-" + UUID().uuidString, isDirectory: true)
    }

    /// The `folderDeploy` op a folder leg's line makes, or nil when it
    /// kept nothing (`"kept":null`, a full disk) or the kept folder is not
    /// the one this deploy named: then its Undo could only guess.
    ///
    /// `destinationPath` is the folder the teacher chose (the leg's
    /// `--to-folder`). `deploy.sh` copies into `section<N>` inside it, and
    /// every path its line names is inside that section folder, so the op's
    /// `destination` is the section folder (#1098), resolved as
    /// `deploy.sh` resolves it: a relative folder from the working folder
    /// `root`.
    static func folderOp(
        destinationPath: String, section: Int, keptPlace: URL, root: URL, replaced: Replaced
    ) -> UndoOp? {
        guard replaced.destination == "local_folder", let kept = replaced.kept,
              kept == keptPlace.path else {
            return nil
        }
        let heldFolder: String = UndoHeldByZip.heldPlace + "/" + keptPlace.lastPathComponent
        guard UndoHeldByZip.isInTheHeldPlace(heldFolder) else {
            return nil
        }
        let sectionFolderPath: String = DeployedFolderOffer.sectionFolderPath(
            setting: destinationPath.trimmingCharacters(in: .whitespaces),
            workingFolderPath: root.path,
            sectionNumber: section
        )
        let destination: URL = URL(fileURLWithPath: sectionFolderPath, isDirectory: true)
        let keptFiles: [String: String] = filesAndHashes(under: keptPlace)
        var written: [String: String] = [:]
        for (path, _) in keptFiles {
            if let sha = UndoHash.sha256(ofFileAt: destination.appendingPathComponent(path)) {
                written[path] = sha
            }
        }
        for path in replaced.added {
            var isFolder: ObjCBool = false
            let url: URL = destination.appendingPathComponent(path)
            if FileManager.default.fileExists(atPath: url.path, isDirectory: &isFolder), !isFolder.boolValue,
               let sha = UndoHash.sha256(ofFileAt: url) {
                written[path] = sha
            }
        }
        var op: UndoOp = UndoOp(kind: UndoOpKind.folderDeploy.rawValue, path: nil)
        op.destination = destination.path
        op.keptIn = heldFolder
        op.keptFiles = keptFiles
        op.written = written
        op.added = replaced.added
        return op
    }

    /// Every regular file under `folder`, by its path inside it, and its
    /// SHA-256.
    static func filesAndHashes(under folder: URL) -> [String: String] {
        var result: [String: String] = [:]
        let base: String = folder.resolvingSymlinksInPath().path + "/"
        guard let walker = FileManager.default.enumerator(
            at: folder, includingPropertiesForKeys: [.isRegularFileKey], options: []
        ) else {
            return result
        }
        for case let url as URL in walker {
            let values: URLResourceValues? = try? url.resourceValues(forKeys: [.isRegularFileKey])
            if values?.isRegularFile != true {
                continue
            }
            let path: String = url.resolvingSymlinksInPath().path
            guard path.hasPrefix(base), let sha = UndoHash.sha256(ofFileAt: url) else {
                continue
            }
            result[String(path.dropFirst(base.count))] = sha
        }
        return result
    }

    /// Where a section's published-pages fragments are
    /// (`deploy.py`'s `record_published_pages`).
    static func fragmentFolder(courseDirectory: URL, section: Int) -> URL {
        return courseDirectory
            .appendingPathComponent(".publish_state", isDirectory: true)
            .appendingPathComponent("section\(section).published-pages", isDirectory: true)
    }

    /// A web leg's `website` op, recorded as already made: the one place a
    /// deploy's step records it, the app's runner and a deploy set for
    /// later alike (#1071 D6).
    /// True when the leg's op was recorded; false when its line did not
    /// carry what one needs.
    @discardableResult
    static func recordTheWebsite(
        into step: JournaledStep, courseCode: String, section: Int, replaced: Replaced, keptPlace: URL? = nil
    ) -> Bool {
        if let op = websiteOp(courseCode: courseCode, section: section, replaced: replaced, keptPlace: keptPlace) {
            step.recordAlreadyMade(op)
            return true
        }
        return false
    }

    /// Each fragment the run made (names not in `before`), as a made
    /// `writeFile`: the one place a deploy's step records them (#1071 D6).
    static func recordTheMadeFragments(
        into step: JournaledStep, courseDirectory: URL, section: Int, workingFolder: URL, before: Set<String>
    ) {
        let folder: URL = fragmentFolder(courseDirectory: courseDirectory, section: section)
        var madeFragments: [String] = Array(fragmentNames(in: folder).subtracting(before))
        madeFragments.sort()
        for name in madeFragments {
            let url: URL = folder.appendingPathComponent(name)
            guard let bytes = try? Data(contentsOf: url),
                  let path = UndoFolderPlaces.relativePath(of: url, under: workingFolder) else {
                continue
            }
            let op: UndoOp = UndoOp.writeFile(
                path: path, beforeSha: nil, afterSha: UndoHash.sha256(of: bytes), permissions: UndoFilePermissions.read(at: url)
            )
            step.recordAlreadyMade(op, blobs: [bytes])
        }
    }

    /// The fragments' names now, by name alone, never by time.
    static func fragmentNames(in folder: URL) -> Set<String> {
        var names: Set<String> = []
        let found: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        for name in found where name.hasSuffix(".json") && !name.hasPrefix(".") {
            names.insert(name)
        }
        return names
    }
}
