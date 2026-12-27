import Foundation

/// A share of unit plans that was stopped part way (#992): what the shared
/// `share_plan.py` keeps beside the year's marker so the stop can be taken
/// back, the lines it prints on the way, and what the bar and the share's
/// sheet say. The rules are contracts/shared-rules.json →
/// unitPlanning.share.stopPutsBack.
nonisolated struct PlanShareBefore: Equatable {

    // MARK: - Types

    /// How far the stopped share had got (stopPutsBack.beforeFile.phases).
    enum Phase: String, CaseIterable {
        /// Nothing had been asked of Cloudflare.
        case asking
        /// Still to be put back as it was before the share.
        case sending
        /// Past the point of no return: still to be finished.
        case closing
        /// A Stop Sharing whose delete is on its way (#1153): a Cancel that
        /// met it finishes it, and nothing else reads it.
        case stopping
        /// Put back.
        case putBack
    }

    // MARK: - Stored properties

    var phase: Phase

    /// Whether the teacher stopped the share, so there is nothing to tell
    /// once it is put back.
    var wasCancelled: Bool

    /// Whether the stopped share asked for a password.
    var askedForProtection: Bool

    /// Whether the next opening looks once for a copy that came late.
    var looksOnceMore: Bool = false

    // MARK: - Computed properties

    /// Whether a later try has something to do (stopPutsBack.laterTries).
    /// `isTheOpening` is the first round after a working folder opens.
    func isDue(isTheOpening: Bool) -> Bool {
        switch phase {
        case .sending, .closing:
            return true
        case .putBack:
            return looksOnceMore && isTheOpening
        case .asking, .stopping:
            return false
        }
    }

    /// The one line after a power cut (choice 6 of prototype page seven):
    /// put back, and not by the teacher's own Cancel.
    var saysTheLastShareDidNotFinish: Bool {
        return phase == .putBack && !wasCancelled
    }

    // MARK: - Functions

    static func url(courseDirectory: URL, year: Int) -> URL {
        return courseDirectory
            .appendingPathComponent(PlanSharing.markerFolderName, isDirectory: true)
            .appendingPathComponent("plans-\(year).before")
    }

    static func from(_ data: Data) -> PlanShareBefore? {
        guard let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let phaseName = object["phase"] as? String,
              let phase = Phase(rawValue: phaseName) else {
            return nil
        }
        return PlanShareBefore(
            phase: phase,
            wasCancelled: object["cancelled"] as? Bool ?? false,
            askedForProtection: object["asked"] as? String == "protected",
            looksOnceMore: object["lookOnceMore"] as? Bool ?? false
        )
    }

    static func read(courseDirectory: URL, year: Int) -> PlanShareBefore? {
        guard let data = try? Data(contentsOf: url(courseDirectory: courseDirectory, year: year)) else {
            return nil
        }
        return from(data)
    }

    /// Whether a file's name is a school year's record, or that of one
    /// waiting beside it as `.before-kept` (beforeFile.inAReferenceCopy).
    static func isARecordsName(_ name: String) -> Bool {
        return name.wholeMatch(of: /plans-[0-9]{4}\.before(-kept)?/) != nil
    }

    /// Every school year of a course that has one, by year.
    static func all(courseDirectory: URL) -> [Int: PlanShareBefore] {
        let folder: URL = courseDirectory.appendingPathComponent(PlanSharing.markerFolderName, isDirectory: true)
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path) else {
            return [:]
        }
        var found: [Int: PlanShareBefore] = [:]
        for name in names {
            if !name.hasPrefix("plans-") || !name.hasSuffix(".before") {
                continue
            }
            let middle: Substring = name.dropFirst("plans-".count).dropLast(".before".count)
            guard middle.count == 4, let year = Int(middle) else {
                continue
            }
            if let before = read(courseDirectory: courseDirectory, year: year) {
                found[year] = before
            }
        }
        return found
    }
}

/// How far a share or a putting back has got (stopPutsBack.steps).
nonisolated enum PlanShareStep: String, CaseIterable {
    /// The website builder is about to be given a Stop Sharing or a Change
    /// Password: one stopped before this has changed nothing (#1153).
    case handedOver
    case sending
    case tooLateToCancel
    case closingOlderCopy
    case puttingBack
    case newVersionWasLive

    // MARK: - Stored properties

    static let prefix: String = "PLANTOIR_PLAN_STEP:"

    // MARK: - Functions

    /// The steps in a stretch of whole lines, in order.
    static func steps(in lines: [String]) -> [PlanShareStep] {
        var found: [PlanShareStep] = []
        for line in lines {
            guard let words = PlanShareReport.words(after: prefix, in: line), words.count == 2,
                  let step = PlanShareStep(rawValue: words[1]) else {
                continue
            }
            found.append(step)
        }
        return found
    }

    /// Whether the run is putting something back now, by itself: a share
    /// never proved, one that failed, or one stopped earlier that the next
    /// share puts back before it sends anything.
    static func isPuttingBack(_ steps: [PlanShareStep]) -> Bool {
        for step in steps.reversed() {
            switch step {
            case .puttingBack:
                return true
            case .handedOver, .sending, .tooLateToCancel, .closingOlderCopy:
                return false
            case .newVersionWasLive:
                continue
            }
        }
        return false
    }
}

nonisolated extension PlanSharing {

    // MARK: - Types

    /// Why a stopped share could not be put back
    /// (stopPutsBack.outcomes.notPutBack).
    enum NotPutBackCause: CaseIterable {
        /// Cloudflare could not be reached, or did not say that it was done.
        case cloudflare
        /// The website builder could not be used: its own words follow.
        case websiteBuilder
        /// A program of the stopped share would not end.
        case stillInUse
    }

    // MARK: - Stored properties

    /// What a putting back came to (stopPutsBack.outcomes.marker).
    static let putBackPrefix: String = "PLANTOIR_PLAN_PUT_BACK:"

    // MARK: - Functions

    /// Whether a putting back said that a program of the stopped share is
    /// still in the way (outcomes.causeStillInUse): nothing was asked of
    /// Cloudflare, so it is not the cause.
    static func saysItIsStillInUse(in lines: [String]) -> Bool {
        for line in lines {
            if let words = PlanShareReport.words(after: putBackPrefix, in: line), words.count == 5,
               words[2] == "notPutBack", words[4] == "cause:stillInUse" {
                return true
            }
        }
        return false
    }

    /// unitPlanning.share.barCases with the year's `before`: a stopped share
    /// still to be put back comes before anything the marker says.
    static func barStatus(for marker: Marker?, before: PlanShareBefore?) -> BarStatus {
        if before?.phase == .sending {
            return .notPutBack
        }
        return barStatus(for: marker)
    }

    /// The launcher's arguments for a putting back (app-rules.json →
    /// deployArguments.planPutBackCases). It asks nothing.
    static func putBackArguments(
        courseCode: String, year: Int, wasCancelled: Bool, waits: Bool, cloudflareAccountID: String
    ) -> [String] {
        var arguments: [String] = [courseCode, "--plans", "--put-back"]
        if wasCancelled {
            arguments.append("--cancelled")
        }
        if !waits {
            arguments.append("--do-not-wait")
        }
        arguments.append("--year")
        arguments.append(String(year))
        let identifier: String = cloudflareAccountID.trimmingCharacters(in: .whitespacesAndNewlines)
        if !identifier.isEmpty {
            arguments.append("--account")
            arguments.append(identifier)
        }
        arguments.append("--non-interactive")
        return arguments
    }

    /// What is said while Plantoir could not put the plans back: the sheet
    /// gives the cause and the advice, the Planning tab only what may be open.
    /// When a program of the share is still in the way, the one sentence for
    /// that says that Plantoir tries again as well (ruling 217.9). `cause` has
    /// no default, so that no caller blames Cloudflare by leaving it out.
    static func notPutBackNotice(
        askedForProtection: Bool, inTheSheet: Bool, cause: NotPutBackCause
    ) -> Notice {
        var lines: [String] = []
        if askedForProtection {
            lines.append(PlanSharingWording.notPutBackPassword)
        } else {
            lines.append(PlanSharingWording.notPutBackOpen)
        }
        if inTheSheet {
            switch cause {
            case .cloudflare:
                lines.append(PlanSharingWording.notPutBackAdvice)
                lines.append(PlanSharingWording.notPutBackKeepsTrying)
            case .websiteBuilder:
                lines.append(PlanSharingWording.notPutBackKeepsTrying)
            case .stillInUse:
                lines.append(PlanSharingWording.notPutBackStillInUse)
            }
        } else {
            lines.append(PlanSharingWording.notPutBackKeepsTryingInTheTab)
        }
        return Notice(title: PlanSharingWording.notPutBackTitle, lines: lines, tryAgain: nil, isCaution: true)
    }

    /// The lines under the sheet's title while a share runs or is put back:
    /// "Checking the plans…" until a share says what it is doing; none then
    /// for a Stop Sharing or a Change Password.
    static func statusLines(steps: [PlanShareStep], isPuttingBack: Bool, isAShare: Bool) -> [String] {
        if isPuttingBack {
            var lines: [String] = [PlanSharingWording.puttingBack]
            if steps.contains(.newVersionWasLive) {
                lines.append(PlanSharingWording.puttingBackMinute)
            }
            return lines
        }
        if steps.contains(.closingOlderCopy) {
            return [PlanSharingWording.closingOlderCopy]
        }
        if steps.contains(.sending) {
            return [PlanSharingWording.sendingThePlans]
        }
        return isAShare ? [PlanSharingWording.checkingThePlans] : []
    }
}
