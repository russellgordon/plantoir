import CryptoKit
import Foundation

/// Where a section's built website is kept — outside the working folder.
///
/// A built site is derived: every file in it comes from the teacher's notes
/// and can be produced again. It used to live at
/// `courses/<CODE>/.merged_output`, INSIDE the working folder, and Plantoir's
/// own backups already knew to skip it by name. Everything outside Plantoir
/// did not. A synced folder uploads every build to the cloud and charges it
/// against the teacher's quota; Time Machine backs it up; Finder's Get Info
/// counts it; a teacher who zips their folder to hand to a colleague carries
/// it. Windows moved its build output out for exactly this reason
/// (`PLANTOIR_BUILD_ROOT`), and this is the mac's half.
///
/// **It is done for EVERY working folder, not only synced ones.** The benefit
/// is not confined to syncing — a backup, a copy and a folder size are all
/// smaller for it — and one code path is one code path: a rule that applied
/// only to folders Plantoir believes are synced would be a rule tested in one
/// case and running in another.
///
/// **`.merged_output` becomes a SYMLINK** to `<builds root>/<folder id>/<CODE>`
/// rather than the path being computed everywhere. Three launchers, three Swift
/// readers, a launchd deploy and a teacher at the command line all name that
/// path today; the link means every one of them keeps working, resolves to the
/// same place, and cannot disagree about where the build went. The launchers
/// bind-mount the builds folder into the container at the SAME absolute path,
/// so the link resolves identically inside and out.
///
/// The rule is pinned by `contracts/shared-rules.json` → `buildOutputLocation`,
/// and the launchers carry the same rule in shell for the command line and for
/// launchd, which have no app to ask.
nonisolated enum BuildOutputLocation {

    // MARK: - Types

    /// What ensuring the link actually did, so a caller can say so on the
    /// trail — and so a test can tell "nothing needed doing" apart from
    /// "a teacher's built site was moved".
    enum Outcome: Equatable {
        /// The link was already pointing where it should.
        case alreadyLinked
        /// A real `.merged_output` folder was moved out of the working folder.
        case migrated
        /// There was nothing to move: a fresh link over a fresh folder.
        case linked
        /// A link pointing somewhere else — a course renamed outside the app,
        /// or a folder synced from a second Mac — was replaced, and any build
        /// sitting at the new place was cleared, because nothing left says it
        /// belongs to this course as it now stands.
        case relinked
    }

    // MARK: - Stored properties

    /// The name the link has inside a course folder. Unchanged from the folder
    /// it replaces, because every reader already knows it.
    static let linkName: String = ".merged_output"

    /// Names the working folder a builds folder belongs to, so a sweep can
    /// tell an abandoned one from a live one — the hash cannot be reversed.
    static let workingFolderMarkerName: String = "working-folder.txt"

    /// The folder beside a course's built sites that holds the copies of
    /// geogebra.org sketches its pages name (`scripts/geogebra.py`
    /// `CACHE_FOLDER`). It is the one thing under a builds folder that is not
    /// derived from the teacher's notes: a cleared copy comes back only while
    /// the Mac is online. Each copy is named by the key of the fence that
    /// asked for it, so it is right for any page that still carries that
    /// fence, which is why every clear here keeps it while the built sites
    /// go (#789, `contracts/shared-rules.json` →
    /// `buildOutputLocation.keptCopiesSurviveTheClear`). The launchers keep
    /// the same folder as `KEPT_COPIES_FOLDER`.
    static let keptCopiesFolderName: String = ".geogebra-cache"

    /// The folder beside the working folder's courses, in its builds folder,
    /// that holds the files their pages had downloaded the first time a page
    /// used them: PhET simulations (#674), and the sounds a tune names (#679)
    /// (`scripts/kept_downloads.py` `FOLDER`, `contracts/shared-rules.json` →
    /// `keptDownloads.where`). It is not a course, and it serves every course,
    /// so the sweep for courses that are gone keeps it, as it keeps the
    /// working folder's marker (`buildOutputLocation.keptDownloadsSurviveTheSweep`).
    /// Without it the next build would need the internet again, or stop.
    static let keptDownloadsFolderName: String = ".downloaded"

    /// Where builds go. Replaceable so a test can point it somewhere of its
    /// own rather than writing into the teacher's real Application Support.
    nonisolated static let buildsRootOverrideSeam: LockedValue<URL?> = LockedValue(nil)

    /// `buildsRootOverrideSeam`'s value, read and written under its lock (#1094).
    nonisolated static var buildsRootOverride: URL? {
        get {
            return buildsRootOverrideSeam.value
        }
        set {
            buildsRootOverrideSeam.value = newValue
        }
    }

    /// True inside the test bundle — and inside the APP process a UI test is
    /// driving, which is a different process with no XCTest in it at all.
    /// Without the second half, a UI-tested app writes builds folders for
    /// fixture paths into the teacher's real Application Support, where the
    /// sweep will never find them again: their working folders were under
    /// `/private/var`, and only folders under HOME are ever swept.
    ///
    /// Still true under a UI test's state folder (#154): what it guards
    /// besides where builds go — `launchctl`, most of all — stays refused
    /// there. Where builds go under a state folder is `buildsRoot`'s own
    /// question, asked of `RealHome.keepsTestStateInThrowawayFolders`.
    static let isRunningTests: Bool = RealHome.isInsideTestBundle || RealHome.isUnderUITest

    /// One temporary builds root for the whole test run, so a test that goes
    /// through `CourseArchiver` or `CourseRenamer` without setting an override
    /// still cannot touch the real one.
    static let buildsRootWhileTesting: URL = FileManager.default.temporaryDirectory
        .appendingPathComponent("plantoir-builds-under-test-" + RealHome.testRunIdentifier)

    // MARK: - Computed properties

    /// `~/Library/Application Support/Plantoir/builds`.
    ///
    /// Under the home folder deliberately: the Colima VM mounts only `$HOME`,
    /// so a builds folder anywhere else would bind-mount into the container as
    /// an empty folder and every build would appear to vanish.
    ///
    /// **Under tests this answers a temporary folder instead**, and that is
    /// not tidiness. Archiving and renaming a course now reach in here, and
    /// their own tests do those things to fixtures with made-up paths — so
    /// without this, running the suite would scatter folders through the
    /// teacher's real Application Support and delete things out of it. The
    /// real answer stays testable as `buildsRoot(inHomeFolder:)`.
    ///
    /// **Under a UI test's state folder (#154) it is the real rule inside
    /// that folder**, so the one root a test inspects holds the builds too.
    static var buildsRoot: URL {
        if let buildsRootOverride {
            return buildsRootOverride
        }
        return buildsRoot(
            isInsideTestBundle: RealHome.isInsideTestBundle,
            isUnderUITest: RealHome.isUnderUITest,
            stateDirectory: RealHome.stateDirectory,
            homeForFiles: RealHome.forFiles
        )
    }

    // MARK: - Functions

    /// Which builds root a process uses, as a pure function: the throwaway
    /// one while `RealHome` says test state belongs in one, otherwise the
    /// real rule in the home `RealHome` resolves (the state folder, when
    /// there is one). `homeForFiles` is only consulted without a state
    /// folder, so a test can pass anything there.
    static func buildsRoot(
        isInsideTestBundle: Bool,
        isUnderUITest: Bool,
        stateDirectory: URL?,
        homeForFiles: URL
    ) -> URL {
        if RealHome.keepsTestStateInThrowawayFolders(
            isInsideTestBundle: isInsideTestBundle,
            isUnderUITest: isUnderUITest,
            stateDirectory: stateDirectory
        ) {
            return buildsRootWhileTesting
        }
        return buildsRoot(inHomeFolder: stateDirectory ?? homeForFiles)
    }

    /// Where builds live for a given home folder — the real rule, as a pure
    /// function so it can be checked without writing anything anywhere.
    static func buildsRoot(inHomeFolder home: URL) -> URL {
        return home
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("builds")
    }

    /// The eight hex characters that stand for one working folder.
    ///
    /// The launchers derive the same value with `/bin/pwd -P | shasum -a 256`
    /// after moving into `$(/bin/pwd -P)`, so the trailing newline is part of
    /// the hashed input here too, and the path is the disk's own spelling of
    /// the folder from `FolderIdentity.canonicalPath` — the same function
    /// every comparison of two folder paths uses (#189), so the folder a
    /// workspace is named after and the folder a window is "in" can never be
    /// two different answers. Change one and you change the other.
    static func folderIdentifier(forWorkingFolder path: String) -> String {
        let physical: String = FolderIdentity.canonicalPath(path)
        let hashed: SHA256.Digest = SHA256.hash(data: Data((physical + "\n").utf8))
        var hex: String = ""
        for byte in hashed {
            hex += String(format: "%02x", byte)
        }
        return String(hex.prefix(8))
    }

    /// Every build belonging to one working folder.
    static func buildsFolder(forWorkingFolder workingFolderURL: URL) -> URL {
        let identifier: String = folderIdentifier(forWorkingFolder: workingFolderURL.path)
        return buildsRoot.appendingPathComponent(identifier)
    }

    /// Where one course's built sites live.
    static func buildFolder(forWorkingFolder workingFolderURL: URL, courseCode: String) -> URL {
        return buildsFolder(forWorkingFolder: workingFolderURL).appendingPathComponent(courseCode)
    }

    /// The line the trail carries when a course's built website moves.
    ///
    /// Named here rather than typed at the call site, because there are TWO
    /// call sites — the app and the launchers' shell — and a sentence typed
    /// twice is a sentence that stops matching. Pinned against
    /// `contracts/shared-rules.json` → `activityTrail.mustRecord`, where the
    /// launchers' copy is checked against it too.
    static func trailLine(courseCode: String) -> String {
        return "moved \(courseCode)'s built website out of the working folder, "
            + "so it is no longer copied, synced or backed up with the course"
    }

    /// The link inside a course folder.
    static func linkURL(courseDirectory: URL) -> URL {
        return courseDirectory.appendingPathComponent(linkName)
    }

    /// Points `courses/<CODE>/.merged_output` at this course's builds folder,
    /// moving an existing built site out of the working folder on the way.
    ///
    /// Safe to call as often as you like: when the link is already right it
    /// touches nothing and answers `.alreadyLinked`.
    ///
    /// **A course with no link is a course whose build cannot be trusted.**
    /// Archiving a course, restoring one from a backup and replacing a
    /// course's contents all remove the link along with everything else in the
    /// folder — and each of them leaves content whose timestamps may be OLDER
    /// than the built site standing outside. Reusing that build would let a
    /// restored course publish last month's pages while every check said it
    /// was up to date, which is the silent wrong answer this codebase exists
    /// to refuse. So a build folder found with no link pointing at it is
    /// cleared rather than adopted.
    @discardableResult
    static func ensureLink(courseDirectory: URL, workingFolderURL: URL) throws -> Outcome {
        let fileManager: FileManager = FileManager.default
        let link: URL = linkURL(courseDirectory: courseDirectory)
        let target: URL = buildFolder(
            forWorkingFolder: workingFolderURL,
            courseCode: courseDirectory.lastPathComponent
        )

        let existingTarget: String? = try? fileManager.destinationOfSymbolicLink(atPath: link.path)
        if let existingTarget {
            if existingTarget == target.path && directoryExists(target) {
                return .alreadyLinked
            }
            try fileManager.removeItem(at: link)
            // A link that is not this machine's own is a link this machine
            // cannot read anything into — including a link left by a SECOND
            // MAC sharing the folder, which is the common case, since the link
            // syncs along with everything else.
            //
            // **Adopting the local build here was proposed and rejected**, and
            // the reasoning is the point. Adopting looks better: a teacher
            // switching between two Macs would keep each machine's build
            // instead of rebuilding after every switch. But the second Mac
            // cannot tell "the folder came back unchanged" from "the folder
            // was archived and restored while I was shut", and in the second
            // case the restored pages are OLDER than the build it just
            // adopted — so the freshness check says up to date and the teacher
            // publishes what they undid. Clearing costs one rebuild, which is
            // visible and cheap; adopting risks a wrong site nobody is told
            // about, which is the failure this whole family of checks exists
            // to refuse. A generation stamp carried in the course folder would
            // buy both, and is not worth a new synced file for a case this
            // rare — see `contracts/shared-rules.json` →
            // `buildOutputLocation.aBuildWithNoLinkIsNotAdopted`.
            try linkFreshly(target: target, at: link, workingFolderURL: workingFolderURL)
            return .relinked
        }

        if directoryExists(link) {
            // A real folder: the teacher's current built site, and the one
            // thing here that is authoritative. Anything already standing at
            // the target belongs to an earlier life of this course code,
            // except its kept copies of geogebra.org sketches. Those go INTO
            // the site being moved first, so the clear below cannot reach
            // them and the move, and the put-back if the link fails, carry
            // them along. The moved site's copy wins a key both hold. If a
            // copy cannot be carried, this throws before anything is cleared,
            // and every copy is still in one of the two folders.
            // Only out of a REAL builds folder: when it is a link, the copies
            // seen through it belong to whatever it points at.
            if isRealDirectory(target) {
                try carryKeptCopies(
                    from: target.appendingPathComponent(keptCopiesFolderName),
                    into: link.appendingPathComponent(keptCopiesFolderName)
                )
            }
            if fileManager.fileExists(atPath: target.path) {
                try? fileManager.removeItem(at: target)
            }
            try fileManager.createDirectory(
                at: target.deletingLastPathComponent(),
                withIntermediateDirectories: true
            )
            try fileManager.moveItem(at: link, to: target)
            do {
                try writeWorkingFolderMarker(workingFolderURL: workingFolderURL)
                try fileManager.createSymbolicLink(at: link, withDestinationURL: target)
            } catch {
                // The move worked and the link did not. Put it BACK rather
                // than leave the course with no built site at all: a course
                // with its website in the old place still builds and still
                // publishes; a course with neither has lost it for nothing —
                // and the next reload would clear the orphan outside, because
                // nothing points at it any more.
                try? fileManager.moveItem(at: target, to: link)
                throw error
            }
            return .migrated
        }

        if fileManager.fileExists(atPath: link.path) {
            // Neither a link nor a folder — a stray file wearing the name.
            try fileManager.removeItem(at: link)
        }
        try linkFreshly(target: target, at: link, workingFolderURL: workingFolderURL)
        return .linked
    }

    /// Throws away a course's built sites, because the course itself has gone
    /// or its contents have been replaced.
    static func discardBuild(forWorkingFolder workingFolderURL: URL, courseCode: String) {
        let target: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: courseCode)
        try? FileManager.default.removeItem(at: target)
    }

    /// Throws away a course's built sites and keeps its kept copies of
    /// geogebra.org sketches, because the course's contents have been
    /// replaced (a whole course restored from a backup) while the course
    /// itself stays. The built sites can be older than the pages put back;
    /// a kept copy is named by its fence and cannot be (#789).
    static func discardBuiltSites(forWorkingFolder workingFolderURL: URL, courseCode: String) {
        let target: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: courseCode)
        clearBuiltSitesKeepingCopies(at: target)
    }

    /// Throws away ONE section's built site, for a section that has been
    /// archived out of a course that stays.
    static func discardSectionBuild(
        forWorkingFolder workingFolderURL: URL,
        courseCode: String,
        sectionNumber: Int
    ) {
        let section: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: courseCode)
            .appendingPathComponent("section\(sectionNumber)")
        try? FileManager.default.removeItem(at: section)
    }

    /// Carries a course's built sites across a rename, so renaming a course
    /// does not silently throw its website away — which is what happened
    /// before the output moved, since the folder travelled with the course.
    ///
    /// The link inside the renamed folder still names the old target; it is
    /// re-pointed here rather than left for `ensureLink` to notice, because
    /// `ensureLink`'s answer to a link pointing elsewhere is to start again
    /// from nothing.
    @discardableResult
    static func moveBuild(
        forWorkingFolder workingFolderURL: URL,
        fromCourseCode oldCode: String,
        toCourseCode newCode: String,
        renamedCourseDirectory: URL
    ) -> Bool {
        let fileManager: FileManager = FileManager.default
        let oldTarget: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: oldCode)
        let newTarget: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: newCode)
        let holdsASite: Bool = directoryExists(oldTarget)
        if holdsASite {
            try? fileManager.removeItem(at: newTarget)
        }
        // Re-pointed by hand rather than by calling `ensureLink`, and this is
        // the whole reason this function exists: `ensureLink`'s answer to a
        // link pointing somewhere else is to clear the target and start from
        // nothing, which would throw away the site being carried across.
        //
        // Pointed BEFORE the site moves (#1158): stopped between the two, the
        // site is still where recovery looks for it, and moving it again
        // finishes the work. The other way round, the site would be in place
        // with nothing left to say its link is wrong.
        let link: URL = linkURL(courseDirectory: renamedCourseDirectory)
        if (try? fileManager.destinationOfSymbolicLink(atPath: link.path)) != nil {
            try? fileManager.removeItem(at: link)
        }
        try? fileManager.createSymbolicLink(at: link, withDestinationURL: newTarget)
        if UndoKillPoints.stopsHere(.whileTheBuiltSiteMoves) {
            return false
        }
        if holdsASite {
            try? fileManager.moveItem(at: oldTarget, to: newTarget)
        }
        try? fileManager.createDirectory(at: newTarget, withIntermediateDirectories: true)
        try? writeWorkingFolderMarker(workingFolderURL: workingFolderURL)
        return true
    }

    /// The folder names a Rename Course step moves its course between, from
    /// the step's own move; nil for a step that moves no course's folder.
    static func codesOfARename(_ ops: [UndoOp]) -> (old: String, new: String)? {
        var codes: (old: String, new: String)? = nil
        for op in ops {
            if op.kind == UndoOpKind.move.rawValue, op.listingSha != nil,
               let from = op.from, let to = op.to,
               let fromName = courseFolderName(from), let toName = courseFolderName(to),
               fromName != toName {
                codes = (old: fromName, new: toName)
            }
        }
        return codes
    }

    /// After recovery closes a cut-off Rename Course any other way than as
    /// finished: the course's link and its built site go to the code its
    /// folder is under now, whichever way they were being carried (#1158).
    ///
    /// The course's link, which moved with its folder, says how far the site
    /// had got. One naming the other code's place with the site there: the
    /// site is carried here. One naming it with no site there: the site never
    /// left, so only the link is pointed back. One naming this code's place
    /// with the site still at the other: the site's move is finished. A site
    /// of an earlier course at the other code is never taken for this one's:
    /// the link does not name it.
    ///
    /// Answers false only when a test stopped it part way.
    static func bringTheSiteToItsCourse(_ ops: [UndoOp], workingFolder workingFolderURL: URL) -> Bool {
        guard let (oldCode, newCode) = codesOfARename(ops) else {
            return true
        }
        let coursesURL: URL = workingFolderURL.appendingPathComponent("courses", isDirectory: true)
        let isUnderTheOldCode: Bool = directoryExists(coursesURL.appendingPathComponent(oldCode, isDirectory: true))
        let isUnderTheNewCode: Bool = directoryExists(coursesURL.appendingPathComponent(newCode, isDirectory: true))
        if isUnderTheOldCode == isUnderTheNewCode {
            return true
        }
        let codeNow: String = isUnderTheNewCode ? newCode : oldCode
        let otherCode: String = isUnderTheNewCode ? oldCode : newCode
        let courseDirectory: URL = coursesURL.appendingPathComponent(codeNow, isDirectory: true)
        let siteHere: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: codeNow)
        let siteThere: URL = buildFolder(forWorkingFolder: workingFolderURL, courseCode: otherCode)
        let link: URL = linkURL(courseDirectory: courseDirectory)
        guard let named = try? FileManager.default.destinationOfSymbolicLink(atPath: link.path) else {
            return true
        }
        let namesTheOther: Bool = named == siteThere.path
        let namesThisWithoutASite: Bool = named == siteHere.path && !directoryExists(siteHere)
        if !namesTheOther && !namesThisWithoutASite {
            return true
        }
        if directoryExists(siteThere) {
            return moveBuild(
                forWorkingFolder: workingFolderURL,
                fromCourseCode: otherCode,
                toCourseCode: codeNow,
                renamedCourseDirectory: courseDirectory
            )
        }
        if namesTheOther {
            try? FileManager.default.removeItem(at: link)
            try? FileManager.default.createSymbolicLink(at: link, withDestinationURL: siteHere)
        }
        return true
    }

    /// The built site of a renamed course goes with its folder: forward when
    /// a Rename Course step is made or redone, back when it is undone (#1074,
    /// Russell's ruling of 2026-12-12, pm round 4). The site is no op of the
    /// step, so it is carried BEFORE the step is closed, and by recovery when
    /// it closes a cut-off step as finished (#1158): a stop at any moment
    /// leaves a step recovery still finishes, site and all. Called twice, the
    /// second moves nothing.
    ///
    /// The codes are the folder names of the step's own move, `courses/<OLD>`
    /// to `courses/<NEW>`; no other step moves a course's own folder. (Not
    /// asked of its `course_code` edit: settings no member edit can name are
    /// written whole, and that rename carries the site too.) A site that is
    /// not there is not an error, and nothing is made in its place.
    ///
    /// Answers false only when a test stopped it part way.
    static func followRenamedCourse(
        _ ops: [UndoOp], direction: UndoDirection, workingFolder workingFolderURL: URL
    ) -> Bool {
        guard let (oldCode, newCode) = codesOfARename(ops) else {
            return true
        }
        let fromCode: String = direction == .backward ? newCode : oldCode
        let toCode: String = direction == .backward ? oldCode : newCode
        let courseDirectory: URL = workingFolderURL
            .appendingPathComponent("courses", isDirectory: true)
            .appendingPathComponent(toCode, isDirectory: true)
        // Only to where the course really is, and only a site that is there.
        if !directoryExists(courseDirectory)
            || !directoryExists(buildFolder(forWorkingFolder: workingFolderURL, courseCode: fromCode)) {
            return true
        }
        return moveBuild(
            forWorkingFolder: workingFolderURL,
            fromCourseCode: fromCode,
            toCourseCode: toCode,
            renamedCourseDirectory: courseDirectory
        )
    }

    /// `<name>` for a step path `courses/<name>`, nil for any other path.
    private static func courseFolderName(_ path: String) -> String? {
        let parts: [String] = path.components(separatedBy: "/")
        if parts.count == 2 && parts[0] == "courses" && !parts[1].isEmpty {
            return parts[1]
        }
        return nil
    }

    /// Removes builds belonging to courses this working folder no longer has.
    ///
    /// Archiving a course removes its folder and its link in one step, and the
    /// build standing outside would otherwise sit in Application Support for
    /// ever, invisible. Only ever touches this folder's own builds folder, and
    /// only entries whose course is genuinely absent.
    ///
    /// A preview's report file (#899 U4d-P2) is kept while a run in the app
    /// still names it (`reportFilesInUse`, names only), with the `.tmp-<pid>`
    /// copy the build writes it through; any other is a leftover no run will
    /// read, and goes (#899 U4d-Q).
    static func discardBuildsForMissingCourses(
        workingFolderURL: URL,
        courseCodesPresent: [String],
        reportFilesInUse: [String]
    ) {
        let fileManager: FileManager = FileManager.default
        let builds: URL = buildsFolder(forWorkingFolder: workingFolderURL)
        guard let entries = try? fileManager.contentsOfDirectory(
            at: builds, includingPropertiesForKeys: [.isDirectoryKey], options: []
        ) else {
            return
        }
        for entry in entries {
            let name: String = entry.lastPathComponent
            if name == workingFolderMarkerName {
                continue
            }
            if name == keptDownloadsFolderName {
                continue
            }
            // A preview's report file (#899 U4d-P2): kept while a run names
            // it, since the build may be writing it right now; a leftover
            // goes (#899 U4d-Q).
            if PreviewSettingsStep.isAReportFile(named: name) {
                var named: Bool = false
                for inUse in reportFilesInUse where name.hasPrefix(inUse) {
                    named = true
                }
                if !named {
                    try? fileManager.removeItem(at: entry)
                }
                continue
            }
            if courseCodesPresent.contains(name) {
                continue
            }
            try? fileManager.removeItem(at: entry)
        }
    }

    /// Removes the builds of working folders that no longer exist.
    ///
    /// A teacher who throws a working folder away leaves its builds behind,
    /// and the folder's identifier is a hash that cannot be turned back into a
    /// path — so each builds folder writes down which working folder it serves
    /// and this reads it. A builds folder with no marker is left alone: it was
    /// written by a version that did not record one, and guessing is not worth
    /// deleting somebody's site over.
    ///
    /// **Only folders under the home folder are ever swept**, and that is the
    /// guard that makes this safe rather than a way to lose work. "The folder
    /// is not there" and "the disk it is on is not plugged in" look exactly
    /// alike from here; the home volume is always mounted, so a path under it
    /// that does not exist is genuinely gone, while a path on `/Volumes` might
    /// be back tomorrow. Builds for those simply accumulate, which is the
    /// cheaper mistake.
    ///
    /// The folder's toolchain index goes with it (#683), found by the builds
    /// folder's own NAME — the same eight characters — in the index folder
    /// under `homeDirectory`, so a test that passes its own home never
    /// reaches the real one.
    static func discardBuildsForMissingWorkingFolders(
        homeDirectory: URL = RealHome.forFiles
    ) {
        let indexFolder: URL = ToolchainFingerprints.indexFolder(inHomeFolder: homeDirectory)
        let fileManager: FileManager = FileManager.default
        guard let entries = try? fileManager.contentsOfDirectory(
            at: buildsRoot, includingPropertiesForKeys: [.isDirectoryKey], options: []
        ) else {
            return
        }
        let homePrefix: String = homeDirectory.path.hasSuffix("/")
            ? homeDirectory.path
            : homeDirectory.path + "/"
        for entry in entries {
            let marker: URL = entry.appendingPathComponent(workingFolderMarkerName)
            guard let recorded = try? String(contentsOf: marker, encoding: .utf8) else {
                continue
            }
            let path: String = recorded.trimmingCharacters(in: .whitespacesAndNewlines)
            if path.isEmpty || !path.hasPrefix(homePrefix) {
                continue
            }
            if workingFolderMayStillExist(atPath: path) {
                continue
            }
            try? fileManager.removeItem(at: entry)
            ToolchainFingerprints.removeIndex(named: entry.lastPathComponent, in: indexFolder)
        }
    }

    /// Whether a working folder might still be there.
    ///
    /// `lstat` and its errno, not `fileExists`: that answers false for a
    /// folder Plantoir is not ALLOWED to look at as readily as for one that
    /// is gone, and the two must not be confused here. A working folder on
    /// the Desktop or in Documents sits behind a macOS permission grant that
    /// can be absent at launch, denied, or reset by a re-signed build — and
    /// reading "false" as "deleted" would throw away the built websites of a
    /// folder the teacher still has. Only ENOENT (and ENOTDIR, a path whose
    /// parent is no longer a folder) is deletion.
    private static func workingFolderMayStillExist(atPath path: String) -> Bool {
        var details: stat = stat()
        if lstat(path, &details) == 0 {
            return true
        }
        return !(errno == ENOENT || errno == ENOTDIR)
    }

    /// A fresh target and a fresh link, clearing whatever was standing at the
    /// target: see `ensureLink`'s note on why an unclaimed build is not
    /// adopted.
    private static func linkFreshly(target: URL, at link: URL, workingFolderURL: URL) throws {
        let fileManager: FileManager = FileManager.default
        clearBuiltSitesKeepingCopies(at: target)
        try fileManager.createDirectory(at: target, withIntermediateDirectories: true)
        try writeWorkingFolderMarker(workingFolderURL: workingFolderURL)
        try fileManager.createSymbolicLink(at: link, withDestinationURL: target)
    }

    /// Clears one course's builds folder and keeps its kept copies, in place.
    ///
    /// In place rather than set aside and put back: no step puts the copies
    /// anywhere else, so a clear stopped halfway leaves fewer built files and
    /// never fewer copies, and `discardBuildsForMissingCourses`, which removes
    /// every entry of the builds folder that is not a course code, has no
    /// set-aside folder to throw away. A link or a file standing where the
    /// folder belongs goes whole, and so does a kept-copies entry that is not
    /// a real folder (a file, a link, a link to itself): left standing, no
    /// build could keep a copy in it again, and a link would send the copies
    /// out of the builds folder. Removing a link never touches what it points
    /// at. Best-effort, like the clear it replaces.
    private static func clearBuiltSitesKeepingCopies(at target: URL) {
        let fileManager: FileManager = FileManager.default
        if !isRealDirectory(target) {
            if (try? fileManager.attributesOfItem(atPath: target.path)) != nil {
                try? fileManager.removeItem(at: target)
            }
            return
        }
        guard let entries = try? fileManager.contentsOfDirectory(atPath: target.path) else {
            return
        }
        for name in entries {
            if name == keptCopiesFolderName && isRealDirectory(target.appendingPathComponent(name)) {
                continue
            }
            try? fileManager.removeItem(at: target.appendingPathComponent(name))
        }
    }

    /// Moves the kept copies in `source` into `destination`, keeping the
    /// destination's copy of any key both hold, then removes `source`. Every
    /// entry moves, a name starting with a dot included, as the launchers'
    /// copy of this rule moves them.
    /// Throws, having removed nothing, when a copy cannot be moved.
    private static func carryKeptCopies(from source: URL, into destination: URL) throws {
        let fileManager: FileManager = FileManager.default
        if !isRealDirectory(source) {
            return
        }
        if (try? fileManager.attributesOfItem(atPath: destination.path)) == nil {
            try fileManager.moveItem(at: source, to: destination)
            return
        }
        if !isRealDirectory(destination) {
            throw CocoaError(.fileWriteFileExists)
        }
        let names: [String] = try fileManager.contentsOfDirectory(atPath: source.path)
        for name in names {
            let arriving: URL = destination.appendingPathComponent(name)
            if (try? fileManager.attributesOfItem(atPath: arriving.path)) != nil {
                continue
            }
            try fileManager.moveItem(at: source.appendingPathComponent(name), to: arriving)
        }
        try? fileManager.removeItem(at: source)
    }

    /// True for a real directory only: a symlink, even to a directory, is not.
    private static func isRealDirectory(_ url: URL) -> Bool {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: url.path) else {
            return false
        }
        return attributes[.type] as? FileAttributeType == .typeDirectory
    }

    /// Where a restore from Archived says it happened, for the course's next
    /// build to read (`contracts/shared-rules.json` →
    /// `keptDownloads.newYearLook.signs.restored`). Outside the working
    /// folder, so Undo finds the course as the restore left it.
    static func restoredFromArchivedMark(forWorkingFolder workingFolderURL: URL, courseFolder: String) -> URL {
        return buildsFolder(forWorkingFolder: workingFolderURL)
            .appendingPathComponent(keptDownloadsFolderName)
            .appendingPathComponent(".looks/restored")
            .appendingPathComponent(courseFolder + ".json")
    }

    /// Says that a whole course came back from Archived, one way a teacher
    /// starts a new year: its next build looks once for newer versions of the
    /// simulations it keeps (#1232). A course kept for reference is not
    /// taught, so nothing is said for one. Best-effort: the restore has
    /// succeeded, and without the mark the kept copies still serve.
    static func markRestoredFromArchived(
        forWorkingFolder workingFolderURL: URL, courseFolder: String, at moment: Date = Date()
    ) {
        let courseURL: URL = workingFolderURL.appendingPathComponent("courses").appendingPathComponent(courseFolder)
        if CourseRestorer.keptForReferenceOnDisk(courseAt: courseURL) != nil {
            return
        }
        let mark: URL = restoredFromArchivedMark(forWorkingFolder: workingFolderURL, courseFolder: courseFolder)
        let contents: [String: String] = ["restoredAt": moment.formatted(.iso8601)]
        do {
            try FileManager.default.createDirectory(at: mark.deletingLastPathComponent(), withIntermediateDirectories: true)
            try JSONEncoder().encode(contents).write(to: mark, options: .atomic)
        } catch {
            return
        }
    }

    /// Writes which working folder this builds folder serves.
    private static func writeWorkingFolderMarker(workingFolderURL: URL) throws {
        let builds: URL = buildsFolder(forWorkingFolder: workingFolderURL)
        try FileManager.default.createDirectory(at: builds, withIntermediateDirectories: true)
        let marker: URL = builds.appendingPathComponent(workingFolderMarkerName)
        let physical: String = FolderIdentity.canonicalPath(workingFolderURL.path)
        try (physical + "\n").write(to: marker, atomically: true, encoding: .utf8)
    }

    /// True for a real directory, or a symlink that resolves to one.
    private static func directoryExists(_ url: URL) -> Bool {
        var isDirectory: ObjCBool = false
        let exists: Bool = FileManager.default.fileExists(atPath: url.path, isDirectory: &isDirectory)
        return exists && isDirectory.boolValue
    }
}
