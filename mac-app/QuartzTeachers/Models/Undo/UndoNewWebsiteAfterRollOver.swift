import Foundation

/// #899 u7-28 (#1071): after Edit ▸ Undo takes back a Roll Over whose new
/// website has been deployed since and is still online, the teacher is
/// asked once what becomes of that website, and only Delete Website deletes
/// it (Round 22 number 1, every word ruled).
///
/// **Which website.** The Roll Over's step moved each website record of the
/// section aside (`moveApart`, `from` the record's place `to` its kept
/// place). A deploy since wrote the new website's record in the emptied
/// place, so the Undo left both records where they are (`leftApart`). The
/// website asked about is the one the record in that place names, read from
/// the step's own op, never found by a name or a guess. A record missing
/// there, one that names no site, or one that names last year's website (the
/// kept record's) offers nothing. A deploy to a folder only keeps no record,
/// and with no deploy since nothing is left apart: neither is asked about.
///
/// **When.** Asked after the Undo has been made and the list let go, so the
/// question never holds the list's lock. Keep Website changes nothing.
/// Delete Website acts at once: the host deletes the website, then last
/// year's record goes back in its place, so the section deploys to last
/// year's website as before the Roll Over.
///
/// **A deletion that fails** (Round 35 number 1, Round 37 number 8): the
/// alert says so, naming the host, with Try Again and Keep Website. Try
/// Again asks the host again, and a second failure shows the same alert;
/// Keep Website leaves the website and its record and says nothing more.
/// The trail line says "not deleted" and why (the kind of error, never a
/// token or an address).
nonisolated enum UndoNewWebsiteAfterRollOver {

    // MARK: - Stored properties

    /// The new website a Roll Over's record names now.
    struct NewWebsite: Equatable, Sendable {

        // MARK: - Stored properties

        /// The web host, as a website op names it.
        let destination: String

        /// The Netlify site id, the Cloudflare Pages project name, or the
        /// GitHub repository (`<owner>/<name>`).
        let site: String

        /// The number GitHub gave the repository when Plantoir made it
        /// (#669); nil on the other hosts.
        var repositoryNumber: Int? = nil

        /// The record's place, from the working folder (the op's `from`).
        let recordPath: String

        /// Where last year's record is kept (the op's `to`).
        let keptPath: String
    }

    /// How the question ended, for the trail and the tests.
    enum Answer: String, Equatable, Sendable {
        case notOffered = "not offered"
        case kept = "offered, kept"
        case deleted = "offered, deleted"
        case notDeleted = "offered, not deleted"
    }

    /// The action key of a Roll Over's step.
    static let rollOverActionKey: String = "rollOver"

    static let title: String = "Delete the new website too?"

    /// What is true of the two websites, in the question's first paragraph;
    /// an outside assistant's undo that gives up on the website answers with
    /// these words alone (#959, Round 42 number 13).
    static let stillOnline: String = "The new website you deployed is still online, and this section still uses it. "
        + "The old website was not changed."

    /// Said of a website on GitHub Pages alone (rulings 304.8 and 313.15).
    static let repositoryGoesToo: String =
        "Its repository on GitHub will be deleted too, with anything you added to it. "
        + "Its pages may stay visible for up to 10 minutes."

    static let keepButton: String = "Keep Website"

    static let deleteButton: String = "Delete Website"

    /// The alert when the deletion failed (Round 35 number 1), letter for
    /// letter, with its full stop (Round 38 number 4).
    static let notDeletedTitle: String = "The new website wasn’t deleted."

    static let tryAgainButton: String = "Try Again"

    // MARK: - Functions

    /// The words of the question, Round 22 number 1, letter for letter: the
    /// text, then the second paragraph; for GitHub Pages one more (ruling
    /// 304.8), since the repository goes with the website.
    static func message(course: String, section: Int, destination: String = "") -> String {
        let first: String = "Section \(section) of \(course) is back as it was before Roll Over. "
            + stillOnline
        let second: String = "If you delete the new website, links students have saved to it will stop working, "
            + "and Undo can’t bring it back."
        if destination == "github_pages" {
            return first + "\n\n" + second + "\n\n" + repositoryGoesToo
        }
        return first + "\n\n" + second
    }

    /// The host as the alert names it: Netlify's words are Russell's, and
    /// Cloudflare's follow them (Round 37 number 8).
    static func hostName(destination: String) -> String {
        if destination == "cloudflare_pages" {
            return "Cloudflare"
        }
        if destination == "github_pages" {
            return "GitHub"
        }
        return "Netlify"
    }

    /// The alert's text for the website's host and section. On GitHub it names
    /// the section's own repository (ruling 313.14), without the account that
    /// `site` has in front of it.
    static func notDeletedMessage(destination: String, site: String, section: Int) -> String {
        if destination == "github_pages" {
            let repository: String = site.components(separatedBy: "/").last ?? site
            return notDeletedMessageOnGitHub(repository: repository, section: section)
        }
        return notDeletedMessage(hostName: hostName(destination: destination), section: section)
    }

    /// The alert's text, Round 35 number 1, with the host named.
    static func notDeletedMessage(hostName: String, section: Int) -> String {
        return hostName + " didn’t answer, so the website you deployed for Section \(section) is still online. "
            + "Check your internet connection. To delete it yourself, open " + hostName + " and delete the website there."
    }

    /// The alert's text for a website on GitHub Pages, ruling 313.14.
    static func notDeletedMessageOnGitHub(repository: String, section: Int) -> String {
        return "GitHub didn’t answer, so the website you deployed for Section \(section) is still online. "
            + "Check your internet connection.\n\n"
            + "To delete it yourself, open GitHub and delete the repository “" + repository + "”."
    }

    /// The new website the step's records name now, after an Undo that left
    /// `leftApart` where they were; nil when there is nothing to ask about.
    static func newWebsite(step: UndoStep, leftApart: [String], root: URL) -> NewWebsite? {
        var found: [NewWebsite] = []
        for op in step.ops {
            if op.knownKind != .moveApart {
                continue
            }
            guard let from = op.from, let to = op.to, leftApart.contains(from) else {
                continue
            }
            guard let destination = destination(ofRecordAt: from) else {
                continue
            }
            let newSite: String? = site(inRecordAt: root.appendingPathComponent(from), destination: destination)
            guard let newSite else {
                continue
            }
            let lastYearsSite: String? = site(inRecordAt: root.appendingPathComponent(to), destination: destination)
            // Without last year's kept record nothing says which website
            // is new, so nothing is offered.
            guard let lastYearsSite else {
                continue
            }
            var newNumber: Int?
            if destination == "github_pages" {
                // By the number GitHub gave each, never by name (#669): a
                // repository can be renamed, and a name used again.
                newNumber = repositoryNumber(inRecordAt: root.appendingPathComponent(from))
                let lastYearsNumber: Int? = repositoryNumber(inRecordAt: root.appendingPathComponent(to))
                if newNumber == nil || lastYearsNumber == nil || newNumber == lastYearsNumber {
                    continue
                }
            } else if lastYearsSite == newSite {
                continue
            }
            var website: NewWebsite = NewWebsite(
                destination: destination, site: newSite, recordPath: from, keptPath: to
            )
            website.repositoryNumber = newNumber
            found.append(website)
        }
        // One website in the ruled words: a section deployed since to two
        // new websites at once is set aside.
        if found.count != 1 {
            return nil
        }
        return found[0]
    }

    /// The host a record's folder belongs to.
    static func destination(ofRecordAt path: String) -> String? {
        if path.contains("/.netlify_sites/") || path.hasPrefix(".netlify_sites/") {
            return "netlify"
        }
        if path.contains("/.cloudflare_sites/") || path.hasPrefix(".cloudflare_sites/") {
            return "cloudflare_pages"
        }
        if path.contains("/.github_sites/") || path.hasPrefix(".github_sites/") {
            return "github_pages"
        }
        return nil
    }

    /// The site a record names, as a deploy goes on with it: Netlify's `id`
    /// else `site_id`; Cloudflare's `name`; GitHub's `owner` and `name`. Nil
    /// when missing or unreadable.
    static func site(inRecordAt url: URL, destination: String) -> String? {
        guard let data = try? Data(contentsOf: url) else {
            return nil
        }
        return site(inRecord: data, destination: destination)
    }

    /// The number GitHub gave the repository a record names, or nil.
    static func repositoryNumber(inRecordAt url: URL) -> Int? {
        guard let data = try? Data(contentsOf: url) else {
            return nil
        }
        return UndoWebsiteHostOverHTTPS.repositoryNumber(in: data)
    }

    /// The same, from a record's bytes.
    static func site(inRecord data: Data, destination: String) -> String? {
        guard let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any] else {
            return nil
        }
        if destination == "netlify" {
            if let id = object["id"] as? String, !id.isEmpty {
                return id
            }
            if let id = object["site_id"] as? String, !id.isEmpty {
                return id
            }
            return nil
        }
        if let name = object["name"] as? String, !name.isEmpty {
            if destination == "github_pages" {
                guard let owner = object["owner"] as? String, !owner.isEmpty else {
                    return nil
                }
                return owner + "/" + name
            }
            return name
        }
        return nil
    }

    /// The whole question, after the Undo: found, asked, acted on, and one
    /// trail line. `ask` answers true for Delete Website; `tellNotDeleted`
    /// shows the alert of a deletion that failed and answers true for Try
    /// Again.
    @MainActor
    static func afterTheUndo(
        step: UndoStep,
        leftApart: [String],
        root: URL,
        course: String,
        section: Int,
        ask: @MainActor (_ title: String, _ message: String) async -> Bool,
        tellNotDeleted: @MainActor (_ title: String, _ message: String) async -> Bool,
        host: UndoWebsiteHost
    ) async -> Answer {
        guard let website = newWebsite(step: step, leftApart: leftApart, root: root) else {
            return Answer.notOffered
        }
        let deleteIt: Bool = await ask(title, message(course: course, section: section, destination: website.destination))
        var answer: Answer = Answer.kept
        var why: String? = nil
        var tryingToDelete: Bool = deleteIt
        while tryingToDelete {
            let deletion: (answer: Answer, why: String?) = await delete(website, root: root, host: host)
            answer = deletion.answer
            why = deletion.why
            if answer == Answer.deleted {
                putTheDomainBack(with: step, website: website, section: section, root: root)
            }
            if answer != Answer.notDeleted {
                break
            }
            // Try Again goes round once more; Keep Website ends it here.
            tryingToDelete = await tellNotDeleted(
                notDeletedTitle,
                notDeletedMessage(destination: website.destination, site: website.site, section: section)
            )
        }
        note(answer, why: why, course: course, section: section)
        return answer
    }

    /// The section uses the old website again, so the custom domain it had
    /// there goes back in the course's settings (#957).
    @MainActor
    private static func putTheDomainBack(with step: UndoStep, website: NewWebsite, section: Int, root: URL) {
        do {
            try RollOverCustomDomain.putBack(
                with: step, destination: website.destination, forSection: section, root: root
            )
        } catch {
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: "Undo", step: "putting the old website's custom domain back", about: website.destination,
                errorKind: nil, next: "The section's settings keep the domain chosen in Roll Over."
            )
            ActivityTrail.note(.actionMetAnError, line)
        }
    }

    /// Deletes the website on its host, then puts last year's record back in
    /// its place. The record stays as it is when the host did not delete it.
    @concurrent
    static func delete(_ website: NewWebsite, root: URL, host: UndoWebsiteHost) async -> (answer: Answer, why: String?) {
        var whyNot: String?
        if website.destination == "github_pages" {
            if let number = website.repositoryNumber {
                whyNot = await host.whyTheRepositoryWasNotDeleted(website.site, number: number)
            } else {
                // Never deleted on its name alone.
                whyNot = "its record has no number"
            }
        } else {
            whyNot = await host.whyTheSiteWasNotDeleted(destination: website.destination, site: website.site)
        }
        if let whyNot {
            return (answer: Answer.notDeleted, why: whyNot)
        }
        let record: URL = root.appendingPathComponent(website.recordPath)
        let kept: URL = root.appendingPathComponent(website.keptPath)
        // One rename over the deleted website's record: the place never
        // stands empty, so no deploy meanwhile starts another new website.
        if rename(kept.path, record.path) != 0 {
            let line: String = ActivityTrail.actionMetAnErrorLine(
                action: "Undo", step: RollOverLastStep.TrailWords.puttingTheRecordBack, about: website.destination,
                errorKind: nil, next: "The next deploy of this section starts from the record in its place."
            )
            ActivityTrail.note(.actionMetAnError, line)
        }
        return (answer: Answer.deleted, why: nil)
    }

    /// The trail line: what became of the new website, never a token, a
    /// site id or a page's text.
    static func note(_ answer: Answer, why: String?, course: String, section: Int) {
        ActivityTrail.note(ActivityTrail.Event.undoMovedAStep, trailLine(answer, why: why), course: course, section: section)
    }

    /// The trail line, with why in brackets after "not deleted" (#899
    /// u7-11b-3): "offered, not deleted (no token)".
    static func trailLine(_ answer: Answer, why: String?) -> String {
        var line: String = "Undo Roll Over: the new website " + answer.rawValue
        if let why {
            line += " (" + why + ")"
        }
        return line
    }
}

/// A host that answers nothing and deletes nothing: the Edit menu model's
/// default, so a test that does not name a host never reaches one.
nonisolated struct UndoNoWebsiteHost: UndoWebsiteHost, Sendable {

    // MARK: - Functions

    func live(destination: String, site: String) -> UndoWebsiteLive {
        return .notAnswered
    }

    func makeLive(destination: String, site: String, version: String) -> Bool {
        return false
    }
}
