import Foundation

/// What happened to a publish that was set to happen on its own, kept where
/// the app can find it — the moment it is written if the section is on screen,
/// and whenever the teacher next opens that section otherwise.
///
/// A scheduled publish runs at half six in the morning with the app closed.
/// Until this existed, a run that did not get through said so in the section's
/// own log and nowhere else — so "my site did not update on Tuesday and I do
/// not know why" had no answer, and a run that stopped was indistinguishable
/// from one that was never scheduled.
///
/// **Every outcome is recorded, not only the unanswered question.** Russell's
/// decision on 2026-09-09 was that a teacher should learn their overnight
/// publish did not happen whatever the reason — a revoked token, a network
/// that was down, a build that failed — because the silence is the complaint,
/// not the cause. A run that got through is recorded for the same reason read
/// the other way round.
///
/// Where this stands against Windows is compared in ONE place and deliberately
/// not restated here, because a sentence naming what the other app does today
/// is stale the week after it is written: `contracts/shared-rules.json` →
/// `scheduledPublishStopped` → `platformDifferences`.
///
/// The record is per SECTION and holds the FIRST destination that stopped. A
/// course can publish to several places and only one may have gone wrong, so
/// "it published to the folder and not to Netlify" is the shape of the report;
/// overwriting would tell the teacher about the last thing that went wrong
/// rather than the first.
nonisolated enum ScheduledPublishOutcome {

    // MARK: - Types

    /// How a scheduled publish turned out.
    ///
    /// A launcher can report two failures without guessing: `preview.sh`,
    /// `deploy.sh` and `deploy.py` exit **3** when a question went unanswered
    /// and anything else non-zero for everything else. Each of those is split
    /// by WHICH LEG stopped — the build or a destination — because a scheduled
    /// publish builds before it publishes and the two legs send a teacher to
    /// two different buttons. That gives four failure kinds; the other kinds
    /// are a run that got through and runs that stood down without attempting
    /// anything. Which leg and code give which kind is a case list in the
    /// contract (`scheduledPublishStopped.whichKind`), run against the real
    /// wrapper by `ScheduledPublishOutcomeTests`. The list here and the one in
    /// `contracts/shared-rules.json` → `scheduledPublishStopped` → `kinds` are
    /// pinned against each other by a test, so a kind added on one platform
    /// cannot be missed on the other.
    enum Kind: String, Sendable, CaseIterable {

        /// Exit 3 from a DESTINATION — a question was asked of nobody.
        case neededAnAnswer = "needed an answer"

        /// Exit 3 from the BUILD, before any destination was reached.
        ///
        /// Proposed from Windows on 2026-09-09 (GitHub issue #132) and adopted
        /// here the same day. A scheduled publish builds before it publishes,
        /// and `preview.sh` has a question of its own — the 'Open' course-code
        /// guard — so under `--non-interactive` it refuses with the same exit 3
        /// having contacted nothing.
        ///
        /// A SEPARATE kind rather than `neededAnAnswer` with a stand-in
        /// destination, which is what this side did until #132: there is no
        /// destination to name, and telling a teacher that publishing to
        /// Netlify needed an answer when Netlify was never reached sends them
        /// to look in the wrong place. The sentence sends them to **Preview**
        /// instead, because previewing is what asks the question.
        ///
        /// REJECTED, and recorded so it is not proposed again: filling the
        /// destination in with the section's first configured one. It reads
        /// correctly and it is false.
        case buildNeededAnAnswer = "build needed an answer"

        /// Any other non-zero exit from the BUILD, before any destination
        /// was reached — so nothing was published anywhere. (#137)
        ///
        /// Russell's decision, 2026-09-23. A SEPARATE kind from
        /// `didNotFinish` for `buildNeededAnAnswer`'s reason: that sentence
        /// names a DESTINATION that stopped, and none was contacted. Until
        /// #137 this side filled the slot with `buildDestinationName` — a
        /// phrase that is not a destination — and sent the teacher to
        /// Publish; this sentence names nothing and sends them to PREVIEW,
        /// which is the button that rebuilds the pages and shows why they
        /// would not build.
        ///
        /// ANY code but 3, not only 1: a build launcher that could not be run
        /// at all, or was stopped by a signal, exits with another code, and
        /// the pages were not built either way.
        ///
        /// REJECTED, and recorded so they are not proposed again: merging the
        /// two build kinds (it loses `buildNeededAnAnswer`'s promise that one
        /// answer lets the section publish on its own after that); rewording
        /// `didNotFinish` to cover both (a sentence that fits a revoked token
        /// and a page that would not build names neither the place nor the
        /// fix); and telling the two apart by the record's destination line,
        /// which would make a display string carry meaning.
        case buildDidNotFinish = "build did not finish"

        /// Any other non-zero exit from a DESTINATION — a revoked token, a
        /// network that was down.
        ///
        /// A build that fails INSIDE a destination's own rebuild still lands
        /// here, as that destination's exit 1, because the exit code is all
        /// the wrapper has. See `documentation/07-deployment.md` for when a
        /// scheduled run can reach that.
        case didNotFinish = "did not finish"

        /// It worked.
        ///
        /// Recorded for the same reason the failures are, and the reason is
        /// the same sentence read the other way round: a scheduled publish
        /// that leaves NO trace cannot be told from one that never happened.
        /// A teacher who wonders whether last night's publish went out has
        /// nowhere to look, and "it did" is an answer worth having.
        case succeeded = "succeeded"

        /// The day it was set for had gone by, so the run stood down and
        /// deployed nothing.
        ///
        /// Nothing was attempted and nothing failed — which is exactly why it
        /// could not be filed under any of the failures above. `didNotFinish`'s
        /// own sentence names a DESTINATION that stopped, and there was none:
        /// filling that slot in would read correctly and be false, which is
        /// the mistake `buildNeededAnAnswer` was created to stop being made,
        /// and the contract records it as REJECTED in as many words.
        ///
        /// Added 2026-09-20 with the fix for a scheduled deploy outliving its
        /// course. **Windows does not have the fault**: their task is created
        /// with `/SC ONCE`, which has no annual recurrence to close. What they
        /// owe is to say whether their task is set to run after a MISSED
        /// start, and to carry this kind only if it is.
        case tooLateToRun = "too late to run"

        /// Another program on this Mac was still building or publishing the
        /// course after the run had waited ten minutes for it, so the run
        /// STOOD DOWN (#156): deployed nothing, cleared the job away, and said
        /// so. Two builds of one section clear the same folder, so going
        /// ahead would have spoiled both; standing down at once would have
        /// cost a night's publish to a build that finishes in thirty seconds.
        /// A separate kind for the reason `tooLateToRun` is one — nothing was
        /// attempted, so there is no destination for a sentence to name.
        case courseWasBusy = "course was busy"

        /// The run read the course's settings when it fired (GitHub #323)
        /// and would not deploy the way the course is set NOW: everything the
        /// schedule sheet refuses except a time already passed, or settings
        /// that could not be read. So it STOOD DOWN — deployed nothing,
        /// cleared the job away, and said why. Unlike the other stand-downs
        /// the record's second line is SHOWN: it is the reason
        /// (`ScheduledDeploy.RunRefusal.reasonClause`), a clause true at the
        /// run. One kind rather than one per refusal: seven kinds for one
        /// situation a teacher reads the same way, and the folder and account
        /// reasons carry varying text anyway.
        case couldNotRunAsSetNow = "could not run as set now"

        /// The run found its OWN section's earlier deploy still working after
        /// waiting thirty minutes for it (GitHub #439), so it STOOD DOWN:
        /// deployed nothing, cleared the job away, and said so. The earlier
        /// deploy is a leftover: setting the section again ended its run's app,
        /// and the deploy the app had started carried on by itself. Two
        /// deploys of one section at once build and upload the same folder,
        /// which is why the launchers refuse the second. Its own kind, for
        /// `courseWasBusy`'s reason: nothing was attempted, so no destination
        /// can be named, and what was in the way is different.
        case earlierDeployStillWorking = "earlier deploy still working"

        /// Whether this is something the teacher should be chased about.
        ///
        /// The test is not "did something break" but "is the site other than
        /// the teacher expects". Every failure is, and so is a run that
        /// stood down — which is NOT a failure, and still earns the badge,
        /// because the site the teacher was expecting is not there either way
        /// and the whole reason this type exists is that silence reads as
        /// "nothing was ever scheduled". `scheduledPublishStopped.attention`
        /// says the same in the contract, and said only "every failure" until
        /// 2026-09-20. A success is news rather than a problem, so it gets the
        /// sentence in the section and NOT a warning badge in the sidebar: a
        /// badge on every section that published fine overnight is a badge
        /// nobody reads by Wednesday.
        var needsAttention: Bool {
            switch self {
            case .neededAnAnswer, .buildNeededAnAnswer, .buildDidNotFinish, .didNotFinish,
                 .tooLateToRun, .courseWasBusy, .couldNotRunAsSetNow, .earlierDeployStillWorking:
                return true
            case .succeeded:
                return false
            }
        }

        /// Whether the deploy FAILED, rather than stood down before it was
        /// started. A failure wears the red mark, in the section and in the
        /// sidebar, and a run that stood down the triangle
        /// (`problemMarks.kinds` → `outcomes`, ruling 278.2).
        var isAFailure: Bool {
            switch self {
            case .neededAnAnswer, .buildNeededAnAnswer, .buildDidNotFinish, .didNotFinish:
                return true
            case .tooLateToRun, .courseWasBusy, .couldNotRunAsSetNow, .earlierDeployStillWorking, .succeeded:
                return false
            }
        }
    }

    /// One stopped run, as it was written down.
    struct Stopped: Equatable, Sendable {

        // MARK: - Stored properties

        let kind: Kind
        let destination: String
        let when: Date

        /// For a run that got through: how many seconds longer it took
        /// because Plantoir had been updated, as the run measured it (#836).
        /// Nil when it took no longer.
        var secondsLonger: Int? = nil

        /// For a build that stopped at a folder Plantoir could not open
        /// (#870): the folder's place in the course.
        var folderNotOpened: String? = nil
    }

    // MARK: - Stored properties

    /// The file's first line is the kind, the second the destination. A plain
    /// text file rather than JSON because a shell wrapper writes it, and two
    /// `echo` lines cannot go wrong the way a quoted JSON document can.
    ///
    /// Not because nothing of ours is loaded — Plantoir runs the wrapper, and
    /// writes the trail line itself the moment it returns. The record exists
    /// because the APP the teacher opens is a different process, days later.
    static let recordSeparator: String = "\n"

    /// What a success's third line starts with, when the run took longer
    /// because Plantoir had been updated (#836).
    static let secondsLongerPrefix: String = "longer "

    /// What a third line starts with when the build stopped at a folder
    /// Plantoir could not open (#870), the folder's place after it.
    static let folderPrefix: String = "folder "

    /// What the record calls the build, when the BUILD is what stopped.
    ///
    /// A scheduled publish builds before it publishes, so a run can stop
    /// before any destination is reached. It is written for BOTH build kinds
    /// and shown for NEITHER: `buildNeededAnAnswer`'s sentence and
    /// `buildDidNotFinish`'s name no destination, because there was none.
    /// (Until #137 a build that failed outright put this phrase in the
    /// teacher's sentence as though it were a destination.)
    ///
    /// The line is still written so every record has ONE shape — two lines, the kind and
    /// then a name — which is what `stopped(inHomeFolder:course:section:folderID:)`
    /// reads and what a person opening the file in TextEdit sees. A record
    /// whose second line was sometimes absent would be a second format for a
    /// shell script to get right at half six in the morning.
    ///
    /// The VALUE is kept although nobody sees it now. REJECTED renaming it
    /// when #137 stopped showing it: only a person opening the file would see
    /// the difference, and keeping it means a record written by a wrapper
    /// scheduled before #137 and one written after differ only in the kind.
    static let buildDestinationName: String = "your website (it could not be built)"

    /// The same stand-in, for a run that stood down without attempting
    /// anything.
    ///
    /// Written into the record and never shown, exactly as
    /// `buildDestinationName` is for `buildNeededAnAnswer`: every record has
    /// ONE shape — the kind, then a name — and a second line that is sometimes
    /// absent would be a second format for something else to get right.
    static let nothingWasDeployedName: String = "your website (nothing was deployed)"

    // MARK: - Functions

    /// Where stopped runs are kept, for a given home folder.
    ///
    /// A pure function of the home folder so a test can point it somewhere
    /// harmless instead of writing into the teacher's real Application
    /// Support — the same reason `BuildOutputLocation.buildsRoot` takes one.
    ///
    /// Named `stopped` where Windows says `unanswered`, because this side
    /// records more than unanswered questions. The paths are platform-local
    /// and were never shared; what is shared is the BEHAVIOUR, which the
    /// contract carries.
    static func directory(inHomeFolder home: URL) -> URL {
        return home
            .appendingPathComponent("Library")
            .appendingPathComponent("Application Support")
            .appendingPathComponent("Plantoir")
            .appendingPathComponent("scheduled")
            .appendingPathComponent("stopped")
    }

    /// The file that stands for one section IN ONE WORKING FOLDER:
    /// `<course>-section<N>.<folder id>.txt` (#237).
    ///
    /// The folder's id is `BuildOutputLocation.folderIdentifier`, the one a
    /// scheduled deploy's label ends with. Until #237 the record was named for
    /// the course and section alone — harmless while a section could have only
    /// one alarm on the Mac, and a race once two working folders could each
    /// hold one: both wrappers begin by clearing the record, so one folder's
    /// run erased the other's failure, and whichever finished last wore the
    /// badge in BOTH sidebars.
    static func recordURL(inHomeFolder home: URL, course: String, section: Int, folderID: String) -> URL {
        return directory(inHomeFolder: home)
            .appendingPathComponent("\(course)-section\(section).\(folderID).txt")
    }

    /// The name a record had before #237, which a wrapper written then still
    /// writes. Read only by `fileUnderTheFolder`, which moves it to the
    /// folder's own name straight after such a run — never by a badge or a
    /// notice, because nothing in it says which folder it belongs to, and
    /// reading it would show folder A's failure in folder B.
    static func legacyRecordURL(inHomeFolder home: URL, course: String, section: Int) -> URL {
        return directory(inHomeFolder: home)
            .appendingPathComponent("\(course)-section\(section).txt")
    }

    /// Straight after a run of a job set before #237: move the record its
    /// wrapper wrote under the old, folder-less name to this folder's name.
    ///
    /// Safe to attribute HERE and nowhere else, because this is the one moment
    /// the owner is known — the run was started for this folder's section, and
    /// the record was written by it a moment ago. (Only one job per section
    /// can carry the old label on a Mac, so no other run is writing that name
    /// at the same time.) A job whose label carries a folder id wrote the new
    /// name itself and this does nothing.
    static func fileUnderTheFolder(
        inHomeFolder home: URL,
        course: String,
        section: Int,
        folderID: String,
        jobLabel: String?
    ) {
        if let jobLabel, ScheduledDeploy.folderID(fromLabel: jobLabel) != nil {
            return
        }
        let legacy: URL = legacyRecordURL(inHomeFolder: home, course: course, section: section)
        if !FileManager.default.fileExists(atPath: legacy.path) {
            return
        }
        let destination: URL = recordURL(
            inHomeFolder: home, course: course, section: section, folderID: folderID
        )
        // This run's record replaces an older one of this folder's, as the
        // wrapper's own first line would have cleared it. `rename(2)` in one
        // folder, so the watcher sees one whole file arrive.
        try? FileManager.default.removeItem(at: destination)
        try? FileManager.default.moveItem(at: legacy, to: destination)
    }

    /// Where a record is assembled before it is moved into place, so that it is
    /// complete the instant it exists.
    ///
    /// **In the PARENT of the record folder, and that is measured rather than
    /// tidy.** `ScheduledPublishWatcher` watches the record folder for entries
    /// arriving, and what it sees depends entirely on how the wrapper writes:
    ///
    /// | how the record is written | events | first event readable |
    /// |---|---|---|
    /// | two `echo`s (what this used to do) | 1 | **0 of 40** |
    /// | one `printf` of both lines | 1 | **0 of 40** |
    /// | temp INSIDE the record folder, then `mv` | 3 | 2 of them carry no file |
    /// | temp in the PARENT, then `mv` | **1** | **40 of 40** |
    ///
    /// (Measured 2026-09-19 on this Mac — Apple silicon, APFS — 40 trials each,
    /// reading the record inside the event handler exactly as `record(at:)`
    /// does. The rename-OVER-an-existing-record case is 40 of 40 too.)
    ///
    /// The reason all three of the losing shapes lose is the same: the event is
    /// the directory entry being CREATED, which happens before any bytes are
    /// written, and the write that finishes the file changes no directory entry,
    /// so there is no second event to catch it with. `/bin/mv` within one
    /// filesystem is `rename(2)`, and both paths are under Application Support
    /// by construction, so the move is atomic and the entry appears whole.
    ///
    /// So: do NOT "tidy" this next to its target, and do not replace the move
    /// with a single write however much shorter it looks.
    static func partialRecordURL(inHomeFolder home: URL, course: String, section: Int, folderID: String) -> URL {
        return directory(inHomeFolder: home)
            .deletingLastPathComponent()
            .appendingPathComponent("\(course)-section\(section).\(folderID).txt.partial")
    }

    /// Write down that a scheduled publish stopped, unless one is already
    /// written for this section.
    ///
    /// The FIRST destination that stopped is the one kept; see the note on the
    /// type. Returns whether anything was written, so a caller can tell "the
    /// first leg failed" from "another leg had already failed".
    @discardableResult
    static func recordStopped(
        _ stopped: Stopped,
        inHomeFolder home: URL,
        course: String,
        section: Int,
        folderID: String
    ) -> Bool {
        let url: URL = recordURL(inHomeFolder: home, course: course, section: section, folderID: folderID)
        if FileManager.default.fileExists(atPath: url.path) {
            return false
        }
        do {
            try FileManager.default.createDirectory(
                at: directory(inHomeFolder: home), withIntermediateDirectories: true
            )
            let body: String = stopped.kind.rawValue + recordSeparator + stopped.destination
            try body.write(to: url, atomically: true, encoding: .utf8)
            return true
        } catch {
            // A record that cannot be written must not take the publish down
            // with it: the run has already finished by the time this is
            // called, and losing the note is better than losing the site.
            return false
        }
    }

    /// What is written down for this section, if anything.
    ///
    /// The date comes from the FILE, not from the app: it is when the run
    /// wrote its record, and reading it later must not re-date an overnight
    /// problem to the morning somebody noticed it.
    static func stopped(inHomeFolder home: URL, course: String, section: Int, folderID: String) -> Stopped? {
        return record(at: recordURL(inHomeFolder: home, course: course, section: section, folderID: folderID))
    }

    /// The same, for the working folder the teacher has open — the id
    /// computed by the one function the scheduling side baked in.
    static func stopped(inHomeFolder home: URL, course: String, section: Int, workingFolder: URL) -> Stopped? {
        return stopped(
            inHomeFolder: home, course: course, section: section,
            folderID: BuildOutputLocation.folderIdentifier(forWorkingFolder: workingFolder.path)
        )
    }

    /// The same read, of one record file, for a caller that has the path rather
    /// than the course and section.
    ///
    /// `ScheduledPublishWatcher` uses it to tell a record that can be acted on
    /// from one that is still being written: a half-written record — one line,
    /// or a kind nobody recognises — reads as `nil` here rather than as a wrong
    /// notice, which is why the watcher can watch a file until this stops
    /// returning `nil` and be sure of what it then shows.
    static func record(at url: URL) -> Stopped? {
        guard let body = try? String(contentsOf: url, encoding: .utf8) else {
            return nil
        }
        var lines: [String] = []
        for piece in body.components(separatedBy: recordSeparator) {
            lines.append(piece.trimmingCharacters(in: .whitespacesAndNewlines))
        }
        guard lines.count >= 2, let kind = Kind(rawValue: lines[0]), !lines[1].isEmpty else {
            return nil
        }
        let attributes: [FileAttributeKey: Any]? =
            try? FileManager.default.attributesOfItem(atPath: url.path)
        let when: Date = (attributes?[.modificationDate] as? Date) ?? Date()
        var secondsLonger: Int?
        if kind == .succeeded, lines.count >= 3, lines[2].hasPrefix(secondsLongerPrefix) {
            secondsLonger = Int(lines[2].dropFirst(secondsLongerPrefix.count))
        }
        var folder: String?
        if kind == .buildDidNotFinish, lines.count >= 3, lines[2].hasPrefix(folderPrefix) {
            folder = String(lines[2].dropFirst(folderPrefix.count))
        }
        return Stopped(
            kind: kind, destination: lines[1], when: when, secondsLonger: secondsLonger, folderNotOpened: folder
        )
    }

    /// Adds the folder this run's build could not open (#870), read from the
    /// run's own log, to the record its wrapper has just written, so the
    /// sentence can say which one. Called by the RUN, as `addSecondsLonger` is.
    @discardableResult
    static func addFolderNotOpened(
        log: String,
        writtenSince runStarted: Date,
        inHomeFolder home: URL,
        course: String,
        section: Int,
        folderID: String
    ) -> Bool {
        guard let found = CourseFolderNotOpened.reading(log) else {
            return false
        }
        return addThirdLine(
            folderPrefix + found.folder, to: .buildDidNotFinish, writtenSince: runStarted,
            inHomeFolder: home, course: course, section: section, folderID: folderID
        )
    }

    /// Adds how much longer this run took to the record its wrapper has just
    /// written (#836), as a third line. Called by the RUN, never by the app
    /// that reads the record. Returns whether it was added.
    @discardableResult
    static func addSecondsLonger(
        _ seconds: Double,
        writtenSince runStarted: Date,
        inHomeFolder home: URL,
        course: String,
        section: Int,
        folderID: String
    ) -> Bool {
        if seconds < LongerScheduledDeploy.leastSecondsWorthSaying {
            return false
        }
        return addThirdLine(
            secondsLongerPrefix + String(Int(seconds)), to: .succeeded, writtenSince: runStarted,
            inHomeFolder: home, course: course, section: section, folderID: folderID
        )
    }

    /// Only to a record of `kind` written since the run started: anything else
    /// there is another run's word. The record's moment is kept, and the file
    /// is moved into place whole, as the wrapper does it.
    private static func addThirdLine(
        _ line: String,
        to kind: Kind,
        writtenSince runStarted: Date,
        inHomeFolder home: URL,
        course: String,
        section: Int,
        folderID: String
    ) -> Bool {
        let url: URL = recordURL(inHomeFolder: home, course: course, section: section, folderID: folderID)
        // The file system keeps the moment to its own precision, so a record
        // of the very second the run started counts as this run's.
        guard let outcome = record(at: url), outcome.kind == kind,
              outcome.when.timeIntervalSince(runStarted) > -1 else {
            return false
        }
        let body: String = outcome.kind.rawValue + recordSeparator + outcome.destination
            + recordSeparator + line + recordSeparator
        let partial: URL = partialRecordURL(inHomeFolder: home, course: course, section: section, folderID: folderID)
        do {
            try body.write(to: partial, atomically: true, encoding: .utf8)
            try FileManager.default.setAttributes([.modificationDate: outcome.when], ofItemAtPath: partial.path)
            // The wrapper's own move: rename(2), whole or not at all.
            if rename(partial.path, url.path) != 0 {
                throw CocoaError(.fileWriteUnknown)
            }
            return true
        } catch {
            try? FileManager.default.removeItem(at: partial)
            return false
        }
    }

    /// Forget a stopped run.
    ///
    /// Called from two places, and the second is a decision rather than a
    /// convenience: a run that got all the way through clears it, AND the
    /// teacher can dismiss it by hand. Windows clears only on a successful
    /// run, which leaves the message standing after a teacher has already
    /// fixed the problem themselves — and the next scheduled run that would
    /// clear it could be a week away.
    static func clear(inHomeFolder home: URL, course: String, section: Int, folderID: String) {
        let url: URL = recordURL(inHomeFolder: home, course: course, section: section, folderID: folderID)
        try? FileManager.default.removeItem(at: url)
    }

    /// Put a stopped run on the breadcrumb trail.
    ///
    /// Called by the RUN — `ScheduledDeploy.runScheduled`, which is Plantoir
    /// itself under `--run-scheduled-deploy` — immediately after the wrapper
    /// finishes. That is why there is no "have I already noted this?" marker:
    /// the run writes the line once because the run happens once.
    ///
    /// An earlier draft had the app note it on opening the section, and it was
    /// wrong three ways at once. It needed a marker written back into the
    /// record, which changed the file's modification date and so made the
    /// notice show the morning the teacher opened it rather than the half six
    /// the run stopped at — the very thing the contract forbids. It skipped
    /// the trail entirely for a teacher who never opened that section, which
    /// is exactly the teacher who reports "my site did not update". And it
    /// rested on a false premise: that nothing of ours is loaded when the
    /// wrapper runs. Plantoir runs the wrapper.
    ///
    /// The line carries the course, the section and which destination stopped
    /// — or, when the BUILD stopped, for a question or outright, that it
    /// stopped before any destination was reached, because none was.
    ///
    /// NEVER the question's own text: that comes from a launcher's console,
    /// and a line naming a credential prompt would put a teacher's own words
    /// on the trail.
    @discardableResult
    static func noteOnTrail(inHomeFolder home: URL, course: String, section: Int, folderID: String) -> Bool {
        guard let stopped = stopped(inHomeFolder: home, course: course, section: section, folderID: folderID) else {
            return false
        }
        // One `ActivityTrail.note(.event, …)` per branch rather than a
        // variable passed to a single call. ActivityTrailWiringTests scans
        // product code for a visible call site — an event nothing can be seen
        // to record is an event nothing DOES record — and a variable hides it.
        // It also reads better: the branch and the sentence sit together.
        switch stopped.kind {
        case .neededAnAnswer:
            ActivityTrail.note(
                .scheduledPublishNeededAnAnswer,
                "a scheduled deploy stopped, deploying to " + stopped.destination,
                course: course, section: section, at: stopped.when
            )
        case .buildNeededAnAnswer:
            // The SAME event as the branch above, deliberately: that event is
            // about a question going unasked, which is what happened. A fourth
            // event would put a distinction on the trail that means nothing to
            // the person reading it. Windows proposed it this way in issue
            // #132 and the reasoning holds here.
            //
            // The line names no destination because none was reached — see
            // `activityTrail.mustRecord` for that event, which says so.
            ActivityTrail.note(
                .scheduledPublishNeededAnAnswer,
                "a scheduled deploy stopped — building the pages needed an answer",
                course: course, section: section, at: stopped.when
            )
        case .buildDidNotFinish:
            // The SAME event as didNotFinish, for buildNeededAnAnswer's reason:
            // the run did not finish, which is what that event is about, and
            // an event of its own would put a distinction on the trail that
            // means nothing to the person reading it. The line names no
            // destination because none was reached (#137) — see
            // `activityTrail.mustRecord` for that event, which says so.
            ActivityTrail.note(
                .scheduledPublishDidNotFinish,
                "a scheduled deploy stopped — the pages could not be built",
                course: course, section: section, at: stopped.when
            )
        case .didNotFinish:
            ActivityTrail.note(
                .scheduledPublishDidNotFinish,
                "a scheduled deploy stopped, deploying to " + stopped.destination,
                course: course, section: section, at: stopped.when
            )
        case .succeeded:
            ActivityTrail.note(
                .scheduledPublishFinished,
                "a scheduled deploy finished, deploying to " + stopped.destination,
                course: course, section: section, at: stopped.when
            )
        case .tooLateToRun:
            // The SAME event, and the same words, that removing a course
            // writes — because the same thing happened to the teacher's alarm.
            // The phrase comes from `ScheduledDeployCleanup.Reason` rather
            // than being retyped here, so the three ways a scheduled deploy
            // gets turned off cannot drift into three different sentences.
            ActivityTrail.note(
                .scheduledDeployTurnedOff,
                "turned off a scheduled deploy "
                + ScheduledDeployCleanup.Reason.theDayItWasSetForHadGoneBy.trailPhrase,
                course: course, section: section, at: stopped.when
            )
        case .courseWasBusy:
            // The same event as the branch above: the job was turned off by
            // something other than the teacher asking. The wait itself, with
            // the other program's process id, is its own line
            // (`scheduledPublishWaitedForTheCourse`), written by the run.
            ActivityTrail.note(
                .scheduledDeployTurnedOff,
                "turned off a scheduled deploy because the course was still being built "
                + "somewhere else after ten minutes",
                course: course, section: section, at: stopped.when
            )
        case .couldNotRunAsSetNow:
            // The same event again, and generic, the `courseWasBusy`
            // precedent: the run's own `scheduled publish read the course's
            // settings` line carries the reason, just above this one.
            ActivityTrail.note(
                .scheduledDeployTurnedOff,
                "turned off a scheduled deploy "
                + ScheduledDeployCleanup.Reason.itCouldNotDeployAsTheCourseIsSetNow.trailPhrase,
                course: course, section: section, at: stopped.when
            )
        case .earlierDeployStillWorking:
            // The same event again, the `courseWasBusy` precedent: the wait
            // itself is its own line (`scheduledDeployWaitedForItsEarlierDeploy`),
            // written by the run just before this one.
            ActivityTrail.note(
                .scheduledDeployTurnedOff,
                "turned off a scheduled deploy because this section's earlier deploy was still "
                + "working after thirty minutes",
                course: course, section: section, at: stopped.when
            )
        }
        return true
    }

    /// The sentence a teacher reads.
    ///
    /// Every one of these is pinned against
    /// `contracts/shared-rules.json` → `scheduledPublishStopped` → `sentences`
    /// by `SharedRulesContractTests`, so both apps say one thing about one
    /// problem. They are retyped here rather than read from the contract at
    /// run time — the app ships the JSON but does not parse it to speak, and
    /// Windows retypes them too — which is why the test is the gate.
    static func sentence(for stopped: Stopped, course: String, section: Int) -> String {
        switch stopped.kind {
        case .neededAnAnswer:
            return "\(course) Section \(section) was set to deploy on its own, and it stopped "
                 + "because deploying to \(stopped.destination) needed an answer nobody was "
                 + "there to give. Deploy this section once yourself, answer the question, and "
                 + "it can deploy on its own after that."
        case .buildNeededAnAnswer:
            // No destination, on purpose: none was reached. And it sends the
            // teacher to PREVIEW rather than Deploy, because previewing is
            // what asks the question.
            return "\(course) Section \(section) was set to deploy on its own, and it stopped "
                 + "before it started, because building the pages needed an answer nobody was "
                 + "there to give. Preview this section once yourself, answer the question, and "
                 + "it can deploy on its own after that."
        case .buildDidNotFinish:
            // A folder that could not be opened is said as itself, in a
            // deploy's words (#870, `folderNotOpened.scheduled`).
            if let folder = stopped.folderNotOpened {
                let found: CourseFolderNotOpened = CourseFolderNotOpened(
                    purpose: .deploy, course: course, section: section, folder: folder
                )
                return found.answer(course: course, section: String(section))
            }
            // No destination, on purpose: none was reached (#137). It sends
            // the teacher to PREVIEW, which rebuilds the pages and shows why
            // they would not build; the last clause echoes
            // `AssistWording.couldNotBuildBeforeDeploying`. Russell's starting
            // wording, 2026-09-23, his to polish.
            return "\(course) Section \(section) was set to deploy on its own, and it stopped "
                 + "before it started — the pages could not be built, so nothing went up "
                 + "anywhere. Preview this section once yourself, and the reason will be in "
                 + "that section's window."
        case .didNotFinish:
            return "\(course) Section \(section) was set to deploy on its own, and it did not "
                 + "finish — deploying to \(stopped.destination) stopped, so nothing went up "
                 + "there. Deploy it yourself to see what happens."
        case .succeeded:
            return "\(course) Section \(section) deployed on its own to "
                 + "\(stopped.destination). Your website has the new pages."
        case .tooLateToRun:
            // No destination, on purpose: none was reached, and none was
            // going to be. The sentence says what Plantoir chose and why, so
            // that a teacher meeting it does not go looking for a failure
            // there was not.
            //
            // Russell's wording, 2026-09-20. It is written for the ordinary
            // case — the computer was off or asleep when the moment came —
            // because that is what nearly every teacher meeting it has had
            // happen, and it tells them WHY. The check is `abs(now -
            // intended)`, so it also refuses a job whose moment is in the
            // FUTURE by more than the window (a clock that was wrong when the
            // deploy was set and was corrected afterwards); "too long has
            // passed" is slightly off there, and that trade was accepted
            // knowingly: the earlier always-true wording ("at a time that is
            // too far from now") read so awkwardly that it explained nothing.
            // "This computer", not "this Mac": the sentence is the shared
            // contract's, and Windows shows the same words if it adopts it.
            return "\(course) Section \(section) was set to deploy on its own, but this computer "
                 + "wasn’t awake at that time and too long has passed since. Plantoir left the site "
                 + "as it was. Deploy it yourself when you’re ready, or schedule another from the "
                 + "section’s menu."
        case .courseWasBusy:
            // No destination, for tooLateToRun's reason. Says what was in the
            // way without naming a program, since it may be any of three.
            return "\(course) Section \(section) was set to deploy on its own, but the course was "
                 + "still being built somewhere else on this computer after ten minutes of waiting, "
                 + "so Plantoir left the site as it was rather than build it twice at once. Deploy it "
                 + "yourself when that has finished, or schedule another from the section’s menu."
        case .couldNotRunAsSetNow:
            // A course kept for reference is never deployed, so "Deploy it
            // yourself" would be false (#323 review, L-a): its own sentence,
            // `sentences.couldNotRunAsSetNowForAReferenceCourse`, chosen by the
            // reason the record carries.
            if stopped.destination == ScheduledDeployRefusal.keptForReference.reasonClause {
                return "\(course) Section \(section) was set to deploy on its own, but the course is kept "
                     + "for reference now, and a course kept for reference is never deployed — so Plantoir "
                     + "left the site as it was and turned that deploy off."
            }
            // The reason is the record's second line: a clause true at the
            // run, with no remedy of its own (#323 review, M3) — the remedy is
            // this sentence's, and it is true for every reason.
            return "\(course) Section \(section) was set to deploy on its own, but it could not deploy "
                 + "the way the course is set now — \(stopped.destination) — so Plantoir left the site "
                 + "as it was. Deploy it yourself from the section, or schedule another from the "
                 + "section’s menu."
        case .earlierDeployStillWorking:
            // No destination, for courseWasBusy's reason. "A deploy that was
            // set earlier" rather than any word for what is left running: the
            // teacher set it, and that is all they need to recognise.
            return "\(course) Section \(section) was set to deploy on its own, but the deploy that was "
                 + "set before it was still working after thirty minutes of waiting, so Plantoir left the "
                 + "site as that deploy leaves it rather than deploy it twice at once. Deploy it yourself "
                 + "when that has finished, or schedule another from the section’s menu."
        }
    }
}
