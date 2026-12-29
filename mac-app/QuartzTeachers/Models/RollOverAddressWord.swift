import Foundation

/// The short word that tells a section's new Cloudflare website from its old
/// one (#915). A Cloudflare website is named for the course, the section and
/// the calendar year, and deploying goes on with a website of that name, so a
/// section rolled over to a new address twice in one year would land on the
/// old website. Roll Over asks for the word, and leaves the whole name beside
/// the section's website records, where `deploy.py` reads it when it makes the
/// website. In the contract as `shared-rules.json` →
/// `subjectMenus.rollOverSheet.addressWord`.
///
/// GitHub Pages works the same way (#669: `file-formats.json` ->
/// `firstDeployMarkers.theNameForANewWebsite.gitHubPages`): its repository is
/// named as a Cloudflare website is, and a deploy asks for another name when
/// that one is taken.
nonisolated enum RollOverAddressWord {

    // MARK: - Types

    /// One website record the section keeps on Cloudflare: its name, and the
    /// word in it, when a word made the name.
    struct Kept: Equatable, Sendable {
        let name: String
        var word: String = ""
    }

    /// One web host the word names a new website on, and the section's records
    /// there, the newest first.
    struct Host: Equatable, Sendable {
        var destinationType: String = "cloudflare_pages"
        let kept: [Kept]

        /// The GitHub account the section's repositories are in.
        var owner: String = ""
    }

    /// What the word box holds, and what it is judged against.
    struct Question: Equatable, Sendable {

        // MARK: - Stored properties

        /// The web hosts that need the word, in the course's own order; the
        /// address shown is the first one's.
        let hosts: [Host]

        /// The course, the section and the year, as a website's name has them.
        let stem: String

        /// What is in the box: always settled (`settled(_:)`).
        var word: String = ""

        // MARK: - Computed properties

        /// The section's records on every host that needs the word.
        var kept: [Kept] {
            var records: [Kept] = []
            for host in hosts {
                records.append(contentsOf: host.kept)
            }
            return records
        }

        /// Whether an earlier website of this section already has the word.
        var isUsed: Bool {
            for host in hosts where RollOverAddressWord.isUsed(word, kept: host.kept, stem: stem) {
                return true
            }
            return false
        }

        /// Whether Continue can be pressed.
        var goesOn: Bool {
            return !word.isEmpty && !isUsed
        }

        /// The new website's name, on the first host.
        var name: String {
            return RollOverAddressWord.name(word: word, kept: hosts.first?.kept ?? [], stem: stem)
        }

        /// The address as the sheet shows it (GitHub's as its addresses are
        /// shown everywhere, `GitHubPagesAddress`), with an ellipsis where the word
        /// goes until one is typed.
        var address: String {
            var shownName: String = name
            if word.isEmpty {
                shownName = RollOverAddressWord.base(kept: hosts.first?.kept ?? [], stem: stem) + "-…"
            }
            if let host = hosts.first, host.destinationType == "github_pages" {
                return GitHubPagesAddress.address(owner: host.owner, repository: shownName)
            }
            return "https://" + shownName + ".pages.dev"
        }

        // MARK: - Initializer

        init(hosts: [Host], stem: String, word: String = "") {
            self.hosts = hosts
            self.stem = stem
            self.word = word
        }

        /// For a section on Cloudflare alone.
        init(kept: [Kept], stem: String, word: String = "") {
            self.init(hosts: [Host(kept: kept)], stem: stem, word: word)
        }

        // MARK: - Functions

        /// The new website's name on one host, or nil when that host needs no
        /// word.
        func name(on destinationType: String) -> String? {
            for host in hosts where host.destinationType == destinationType {
                return RollOverAddressWord.name(word: word, kept: host.kept, stem: stem)
            }
            return nil
        }
    }

    // MARK: - Stored properties

    static let longestWord: Int = 12

    /// The destinations whose new websites Plantoir names by itself.
    static let destinationTypes: [String] = ["cloudflare_pages", "github_pages"]

    /// The longest website name, as `deploy.py` makes one.
    static let longestName: Int = 58

    /// The words an assistant's example is taken from, the first not used.
    static let examples: [String] = ["fall", "winter", "spring", "summer", "fall2"]

    /// The key a rollover's call carries the word under.
    static let argument: String = "address_word"

    // MARK: - Functions

    /// What the box keeps of what is typed: letters and digits, capitals made
    /// small, at most twelve.
    static func settled(_ typed: String) -> String {
        var kept: String = ""
        for character in typed.lowercased() {
            let isLetter: Bool = character >= "a" && character <= "z"
            let isDigit: Bool = character >= "0" && character <= "9"
            if (isLetter || isDigit) && character.isASCII && kept.count < longestWord {
                kept.append(character)
            }
        }
        return kept
    }

    /// What the box holds after a change: what is before the insertion point
    /// and what is after it. When it is too long, what was typed last goes,
    /// never what was already there.
    static func settled(before: String, after: String) -> (before: String, after: String) {
        let keptAfter: String = settled(after)
        let keptBefore: String = String(settled(before).prefix(longestWord - keptAfter.count))
        return (keptBefore, keptAfter)
    }

    /// The word an assistant shows as its example: never one that is used.
    static func example(kept: [Kept], stem: String) -> String {
        for word in examples where !isUsed(word, kept: kept, stem: stem) {
            return word
        }
        return examples[0]
    }

    /// The name a new website would have without a word: the newest record of
    /// this year, less its own word, so the surname in it is kept.
    static func base(kept: [Kept], stem: String) -> String {
        for record in kept where record.name == stem || record.name.hasPrefix(stem + "-") {
            let ending: String = "-" + record.word
            if !record.word.isEmpty && record.name.hasSuffix(ending) {
                return String(record.name.dropLast(ending.count))
            }
            return record.name
        }
        return stem
    }

    /// The new website's whole name. The word is never what is cut when the
    /// name is too long.
    static func name(word: String, kept: [Kept], stem: String) -> String {
        var start: String = String(base(kept: kept, stem: stem).prefix(longestName - word.count - 1))
        while start.hasSuffix("-") {
            start.removeLast()
        }
        return start + "-" + word
    }

    /// Whether one of the section's websites already has the word. This
    /// computer's records only: a website made on another computer is not seen.
    static func isUsed(_ word: String, kept: [Kept], stem: String) -> Bool {
        if word.isEmpty {
            return false
        }
        let wanted: String = name(word: word, kept: kept, stem: stem)
        for record in kept {
            if record.name == wanted {
                return true
            }
            if record.name.hasPrefix(stem + "-") && record.name.hasSuffix("-" + word) {
                return true
            }
        }
        return false
    }

    // MARK: - The name waiting for the next deploy

    /// `.cloudflare_sites/section<N>.address.json` (`.github_sites/…` for
    /// GitHub Pages): the word, and the whole
    /// name the next new website gets. `deploy.py` reads it, and only when the
    /// section has no website record.
    static func waitingURL(
        forSection sectionNumber: Int, in courseDirectory: URL, destinationType: String = "cloudflare_pages"
    ) -> URL {
        return courseDirectory
            .appendingPathComponent(destinationType == "github_pages" ? ".github_sites" : ".cloudflare_sites")
            .appendingPathComponent("section\(sectionNumber).address.json")
    }

    /// The name waiting for the section's next new website, or nil.
    static func waitingName(
        forSection sectionNumber: Int, in courseDirectory: URL, destinationType: String = "cloudflare_pages"
    ) -> String? {
        let url: URL = waitingURL(forSection: sectionNumber, in: courseDirectory, destinationType: destinationType)
        guard let data = try? Data(contentsOf: url),
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let name = object["name"] as? String,
              !name.isEmpty else {
            return nil
        }
        return name
    }

    /// Whether a name is waiting that none of the section's websites has: the
    /// next deploy then makes a website of its own.
    static func aNewNameIsWaiting(
        forSection sectionNumber: Int, in courseDirectory: URL, kept: [Kept],
        destinationType: String = "cloudflare_pages"
    ) -> Bool {
        guard let waiting = waitingName(
            forSection: sectionNumber, in: courseDirectory, destinationType: destinationType
        ) else {
            return false
        }
        for record in kept where record.name == waiting {
            return false
        }
        return true
    }

    /// The file's text for a word that was chosen.
    static func waitingText(word: String, name: String) -> String {
        return "{\n  \"name\": \"\(name)\",\n  \"word\": \"\(word)\"\n}\n"
    }
}
