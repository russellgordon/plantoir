import Foundation

/// Which Redo Deploy the host was asked about (#1071 D7): the list, the
/// step, and the list's state (its last line) when it was asked. An answer
/// is used only while all three are still so.
nonisolated struct UndoRedoAsked: Hashable, Sendable {

    // MARK: - Stored properties

    /// The list's own folder.
    let listFolder: String

    let seq: Int

    /// Where the list's last line was.
    let listState: UndoPosition?
}

/// The host's answer for one Redo Deploy: the line under the greyed item
/// when the website was changed after the Undo, nil when it was not or
/// when it cannot tell (offered).
nonisolated struct UndoRedoHostAnswer: Equatable, Sendable {

    // MARK: - Stored properties

    let asked: UndoRedoAsked

    let reason: String?
}

/// #1071 D7, Russell's words: "Redo shouldn't be offered if the website was
/// changed after an undo." When the step Redo would take next is a deploy
/// with a Netlify or Cloudflare leg, the host is asked which version is
/// live, off the main actor and holding no lock, by the move's own reading
/// and verdict (D4a), so the menu and the move judge alike. Never under
/// the test host with the app's own host.
nonisolated enum UndoRedoChangedSince {

    // MARK: - Functions

    /// The app's own host, or nil under the test host (no test reads a real
    /// host, the Keychain or the network). The Account ID is read on the
    /// main actor, as the move reads it.
    @MainActor
    static func appsHost() -> UndoWebsiteHost? {
        if RealHome.isInsideTestBundle {
            return nil
        }
        return UndoWebsiteHostOverHTTPS(cloudflareAccountID: AppSettings.shared.cloudflareAccountID)
    }

    /// Whether `step` has a web-host leg: only then is a host asked.
    static func hasAWebHostLeg(_ step: UndoStep) -> Bool {
        if step.action?.key != UndoDeployOffer.deployActionKey {
            return false
        }
        for op in step.ops where op.knownKind == .external {
            guard let target = op.target, UndoDeployStep.isWebsiteTarget(target),
                  let destination = UndoDeployStep.destination(ofTarget: target) else {
                continue
            }
            if UndoDeployStep.webHosts.contains(destination) {
                return true
            }
        }
        return false
    }

    /// The Redo Deploy `journal` offers now, as it would be asked about, or
    /// nil when the next Redo is not a deploy with a web-host leg. Reads
    /// the list without its lock.
    @concurrent
    static func asked(in journal: UndoJournal) async -> UndoRedoAsked? {
        guard let found = candidate(in: journal) else {
            return nil
        }
        return found.asked
    }

    /// Asks `host` about the Redo Deploy `journal` offers now, if it is
    /// still the one `expected` names (nil: whichever it is). Nil when
    /// there is none to ask about.
    @concurrent
    static func ask(_ expected: UndoRedoAsked?, in journal: UndoJournal, host: UndoWebsiteHost) async -> UndoRedoHostAnswer? {
        guard let found = candidate(in: journal) else {
            return nil
        }
        if let expected, expected != found.asked {
            return nil
        }
        let reason: String? = await reasonFromTheHost(found.step, journal: journal, host: host)
        return UndoRedoHostAnswer(asked: found.asked, reason: reason)
    }

    /// `redoGreyedChangedSince` for the first web-host leg the move would
    /// find changed since the Undo, or nil (offered).
    static func reasonFromTheHost(_ step: UndoStep, journal: UndoJournal, host: UndoWebsiteHost) async -> String? {
        // Stubbed in the tests-first commit.
        if !step.ops.isEmpty {
            return nil
        }
        let places: UndoMovePlaces = UndoMovePlaces(website: host)
        await places.readAhead(step)
        for op in step.ops where op.knownKind == .external {
            guard let target = op.target, UndoDeployStep.isWebsiteTarget(target),
                  let destination = UndoDeployStep.destination(ofTarget: target),
                  UndoDeployStep.webHosts.contains(destination) else {
                continue
            }
            let stoodIn: UndoJSON? = UndoCheck.stoodIn(target, ofStep: step.seq, journal: journal, places: places)
            let verdict: UndoDeployStep.Verdict? = UndoCheck.websiteVerdict(
                of: op, target: target, direction: .forward, places: places, stoodIn: stoodIn
            )
            if verdict != UndoDeployStep.Verdict.changedSince {
                continue
            }
            let section: Int = UndoDeployStep.sectionNumber(ofTarget: target) ?? step.section ?? 1
            let situation: UndoDeployStep.Situation = UndoDeployStep.Situation(
                connected: true,
                tokenInSettings: true,
                beforeCreated: nil,
                changedAfterTheUndo: true,
                now: Date()
            )
            if let line = UndoDeployStep.greyedReason(destination: destination, redo: true, section: section, situation: situation) {
                return line
            }
        }
        return nil
    }

    /// `answers` with Redo greyed by `kept`, when it is the answer for the
    /// Redo offered now (`now`) and says the website was changed; an
    /// item already greyed keeps its own line.
    static func applied(_ kept: UndoRedoHostAnswer?, now: UndoRedoAsked?, to answers: UndoMenuJudgedAnswers) -> UndoMenuJudgedAnswers {
        guard let kept, let now, kept.asked == now, let reason = kept.reason else {
            return answers
        }
        if !answers.redo.isEnabled || answers.redo.seq != now.seq {
            return answers
        }
        return UndoMenuJudgedAnswers(undo: answers.undo, redo: answers.redo.greyed(saying: reason))
    }

    /// The Redo candidate, when it is a deploy with a web-host leg, and
    /// what identifies it.
    private static func candidate(in journal: UndoJournal) -> (asked: UndoRedoAsked, step: UndoStep)? {
        guard let fold = try? journal.read() else {
            return nil
        }
        guard let record = fold.offer(now: journal.now()).redoCandidate else {
            return nil
        }
        let seq: Int = record.step.seq
        if !hasAWebHostLeg(record.step) {
            return nil
        }
        let asked: UndoRedoAsked = UndoRedoAsked(
            listFolder: journal.folderURL.standardizedFileURL.path, seq: seq, listState: fold.newestPosition
        )
        return (asked, record.step)
    }
}
