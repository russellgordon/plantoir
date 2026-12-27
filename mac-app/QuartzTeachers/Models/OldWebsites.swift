import Foundation

/// The words of a full Cloudflare account (#723, rulings 103 and 244), letter
/// for letter from `shared-rules.json` → `fullCloudflareAccount`;
/// `OldWebsitesTests` holds each to its key.
nonisolated enum FullCloudflareAccountWording {

    // MARK: - Stored properties

    // The message in the deploy panel (`message`).

    static let messageTitle: String = "Cloudflare has no room for another website."

    static let openCloudflareButton: String = "Open Cloudflare"

    /// `:account` is Cloudflare's own spelling, sent as it is.
    static let openCloudflareAddress: String = "https://dash.cloudflare.com/?to=/:account/workers-and-pages"

    static let deleteAnOldWebsiteButton: String = "Delete an Old Website…"

    static let doneButton: String = "Done"

    // The list (`list`).

    static let listTitle: String = "Delete an Old Website"

    static let listQuestion: String = "Which website do you no longer need?"

    static let classColumn: String = "Class"

    static let addressColumn: String = "Address"

    static let rolledOverColumn: String = "Rolled over"

    static let classValue: String = "{course} Section {section}"

    static let cancelButton: String = "Cancel"

    static let deleteButton: String = "Delete Website"

    /// How the day of the roll over is written, in English whatever the
    /// Mac's language is.
    static let dateShown: String = "d MMM yyyy"

    // The question (`confirmation`).

    static let questionTitle: String = "Delete the old website of {course} Section {section}?"

    static let questionAddressLabel: String = "Address"

    static let questionMessage: String = "Links students have saved to it will stop working, and Undo can't bring it back."

    // MARK: - Functions

    /// `words` with the course and the section in their places.
    static func filledIn(_ words: String, course: String, section: Int) -> String {
        return words
            .replacingOccurrences(of: "{section}", with: String(section))
            .replacingOccurrences(of: "{course}", with: course)
    }
}

/// One website a class left behind at Roll Over: one row of the list.
nonisolated struct OldWebsite: Identifiable, Equatable, Sendable {

    // MARK: - Stored properties

    /// The course whose Roll Over left it, by its folder.
    let course: String

    let section: Int

    /// The website's name on Cloudflare: what is deleted.
    let name: String

    /// The address students had, with no "https://".
    let address: String

    /// The day and time of the roll over as the kept record's name has
    /// them, "2026-08-25_101500": in this form, order by text is order by
    /// time.
    let rolledOverStamp: String

    // MARK: - Computed properties

    /// One row for each name, so the name tells the rows apart.
    var id: String {
        return name
    }

    /// The row's Class.
    var classShown: String {
        return FullCloudflareAccountWording.filledIn(
            FullCloudflareAccountWording.classValue, course: course, section: section
        )
    }

    /// The row's Rolled over.
    var rolledOverDay: String {
        guard let moment = OldWebsites.stampReader(OldWebsites.stampForm).date(from: rolledOverStamp) else {
            return ""
        }
        return OldWebsites.stampReader(FullCloudflareAccountWording.dateShown).string(from: moment)
    }
}

/// A website Cloudflare did not delete.
nonisolated struct OldWebsiteNotDeleted: Equatable, Sendable {

    // MARK: - Stored properties

    /// For the activity trail: "no token", "no account", "did not answer" or
    /// "the host answered {status}".
    let why: String

    /// Cloudflare's own reasons, never for the trail; empty when it gave
    /// none. Shown nowhere until the alert's words are ruled
    /// (`whenItFails.wordsOwed`).
    let cloudflareSaid: [String]
}

/// What deletes a website from the account; the tests answer for it.
nonisolated protocol OldWebsiteHost: Sendable {

    /// Deletes the website of that name: nil once it is gone, or was gone
    /// already. It cannot be undone.
    func whyTheOldWebsiteWasNotDeleted(name: String) async -> OldWebsiteNotDeleted?
}

/// The websites a teacher's classes left behind at Roll Over, and deleting
/// one (#723, ruling 244.1; `fullCloudflareAccount.list`, `whenDeleted`,
/// `whenItFails.rule`). A website is offered only when a class left it behind
/// and no class deploys to it now, read from the records on this Mac, never
/// from Cloudflare. Its records are removed only after Cloudflare says it is
/// gone.
nonisolated enum OldWebsites {

    // MARK: - Types

    /// One kept record: where it is, and which of two of the same moment.
    struct KeptRecord: Sendable {

        // MARK: - Stored properties

        let fileURL: URL
        let count: Int
        let website: OldWebsite
    }

    /// What a kept record's file name says.
    struct KeptName: Equatable, Sendable {

        // MARK: - Stored properties

        let section: Int
        let stamp: String

        /// 1, or the 2, 3 and on of a name that was already taken.
        let count: Int
    }

    // MARK: - Stored properties

    static let recordsFolder: String = ".cloudflare_sites"

    /// The stamp of `DeployCommand.releasedMarkerName`.
    static let stampForm: String = "yyyy-MM-dd_HHmmss"

    // MARK: - Functions

    /// The list's rows, in its order; empty when the message's button is
    /// greyed. Away from the main actor, since it reads files.
    @concurrent
    static func readList(inWorkingFolder workingFolder: URL) async -> [OldWebsite] {
        return list(inWorkingFolder: workingFolder)
    }

    /// `readList`, on the caller's own thread.
    static func list(inWorkingFolder workingFolder: URL) -> [OldWebsite] {
        let inUse: Set<String> = namesInUse(inWorkingFolder: workingFolder)
        var newestByName: [String: KeptRecord] = [:]
        for record in keptRecords(inWorkingFolder: workingFolder) {
            let name: String = record.website.name
            if inUse.contains(name) {
                continue
            }
            if let other = newestByName[name], !isNewer(record, than: other) {
                continue
            }
            newestByName[name] = record
        }
        var websites: [OldWebsite] = []
        for record in newestByName.values {
            websites.append(record.website)
        }
        websites.sort(by: { (one: OldWebsite, other: OldWebsite) -> Bool in
            return comesFirst(one, before: other)
        })
        return websites
    }

    static func isNewer(_ one: KeptRecord, than other: KeptRecord) -> Bool {
        if one.website.rolledOverStamp != other.website.rolledOverStamp {
            return one.website.rolledOverStamp > other.website.rolledOverStamp
        }
        return one.count > other.count
    }

    /// The oldest roll over first, then by course code, then by section.
    static func comesFirst(_ one: OldWebsite, before other: OldWebsite) -> Bool {
        if one.rolledOverStamp != other.rolledOverStamp {
            return one.rolledOverStamp < other.rolledOverStamp
        }
        if one.course != other.course {
            return one.course < other.course
        }
        if one.section != other.section {
            return one.section < other.section
        }
        return one.name < other.name
    }

    /// The names in any section's own record, in EVERY folder under
    /// courses: a course whose settings cannot be read, or one kept for
    /// reference, still has its website.
    static func namesInUse(inWorkingFolder workingFolder: URL) -> Set<String> {
        let courses: URL = workingFolder.appendingPathComponent("courses")
        var names: Set<String> = []
        for courseFolder in entries(in: courses) {
            let records: URL = courses.appendingPathComponent(courseFolder).appendingPathComponent(recordsFolder)
            for entry in entries(in: records) where isASectionsOwnRecord(entry) {
                if let record = RollOverFromTheMenu.cloudflareRecord(at: records.appendingPathComponent(entry)) {
                    names.insert(record.name)
                }
            }
        }
        return names
    }

    /// Every record a Roll Over set aside. Not those of a course kept for
    /// reference: they were set aside when the copy was made, under the same
    /// kind of name, and no class was rolled over then.
    static func keptRecords(inWorkingFolder workingFolder: URL) -> [KeptRecord] {
        let courses: URL = workingFolder.appendingPathComponent("courses")
        var records: [KeptRecord] = []
        for courseFolder in entries(in: courses) {
            let courseURL: URL = courses.appendingPathComponent(courseFolder)
            if courseFolder.hasPrefix(".") || !hasSettingsThatCanBeRead(courseURL) {
                continue
            }
            if CourseRestorer.keptForReferenceOnDisk(courseAt: courseURL) != nil {
                continue
            }
            let folder: URL = courseURL.appendingPathComponent(recordsFolder)
            for entry in entries(in: folder) {
                let fileURL: URL = folder.appendingPathComponent(entry)
                guard let kept = keptName(entry),
                      let record = RollOverFromTheMenu.cloudflareRecord(at: fileURL) else {
                    continue
                }
                var address: String = record.name + ".pages.dev"
                if !record.subdomain.isEmpty {
                    address = record.subdomain
                }
                let website: OldWebsite = OldWebsite(
                    course: courseFolder, section: kept.section, name: record.name,
                    address: address, rolledOverStamp: kept.stamp
                )
                records.append(KeptRecord(fileURL: fileURL, count: kept.count, website: website))
            }
        }
        return records
    }

    /// Whether a folder is a course: its settings are there and are JSON.
    private static func hasSettingsThatCanBeRead(_ courseURL: URL) -> Bool {
        guard let data = try? Data(contentsOf: courseURL.appendingPathComponent("course_config.json")) else {
            return false
        }
        return (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) != nil
    }

    /// What a folder holds, by name; nothing when it is not there.
    private static func entries(in folder: URL) -> [String] {
        let found: [String] = (try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []
        return found.sorted()
    }

    /// `section<N>.json`, where a class deploys now.
    static func isASectionsOwnRecord(_ fileName: String) -> Bool {
        guard fileName.hasPrefix("section"), fileName.hasSuffix(".json") else {
            return false
        }
        return wholeNumber(String(fileName.dropFirst("section".count).dropLast(".json".count))) != nil
    }

    /// `section<N>.previous-<stamp>.json`, or `.2.json`, `.3.json` and on.
    static func keptName(_ fileName: String) -> KeptName? {
        guard fileName.hasPrefix("section"), fileName.hasSuffix(".json") else {
            return nil
        }
        let middle: String = String(fileName.dropFirst("section".count).dropLast(".json".count))
        let halves: [String] = middle.components(separatedBy: ".previous-")
        guard halves.count == 2, let section = wholeNumber(halves[0]) else {
            return nil
        }
        let parts: [String] = halves[1].components(separatedBy: ".")
        let stamp: String = parts[0]
        guard stamp.count == stampForm.count, stampReader(stampForm).date(from: stamp) != nil else {
            return nil
        }
        if parts.count == 1 {
            return KeptName(section: section, stamp: stamp, count: 1)
        }
        guard parts.count == 2, let count = wholeNumber(parts[1]) else {
            return nil
        }
        return KeptName(section: section, stamp: stamp, count: count)
    }

    /// The number, when the text is digits and nothing else.
    private static func wholeNumber(_ text: String) -> Int? {
        for character in text {
            if character < "0" || character > "9" {
                return nil
            }
        }
        return Int(text)
    }

    /// Reads and writes a stamp's moment. In one fixed time zone, so that a
    /// day never moves and an hour the clocks skip can still be read.
    static func stampReader(_ form: String) -> DateFormatter {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone(secondsFromGMT: 0)
        formatter.dateFormat = form
        formatter.isLenient = false
        return formatter
    }

    /// The question before a website is deleted. No button is its default,
    /// and neither is red (`FactsQuestionSheet`).
    static func question(about website: OldWebsite) -> FactsQuestion {
        return FactsQuestion(
            title: FullCloudflareAccountWording.filledIn(
                FullCloudflareAccountWording.questionTitle, course: website.course, section: website.section
            ),
            message: FullCloudflareAccountWording.questionMessage,
            rows: [FactsQuestionRow(label: FullCloudflareAccountWording.questionAddressLabel, value: website.address)],
            action: FullCloudflareAccountWording.deleteButton,
            cancel: FullCloudflareAccountWording.cancelButton
        )
    }

    /// Deletes the website, for good, then the kept records that name it, and
    /// writes one line on the trail either way; nil when it is gone. Away
    /// from the main actor. Called once for each Delete Website a teacher
    /// presses in the question, and never without the question.
    @concurrent
    static func delete(
        _ website: OldWebsite, workingFolder: URL, host: any OldWebsiteHost
    ) async -> OldWebsiteNotDeleted? {
        let notDeleted: OldWebsiteNotDeleted? = await host.whyTheOldWebsiteWasNotDeleted(name: website.name)
        if notDeleted == nil {
            removeTheRecords(of: website, workingFolder: workingFolder)
        }
        ActivityTrail.note(
            .oldWebsiteDeleted, trailWords(website, notDeleted: notDeleted),
            course: website.course, section: website.section
        )
        return notDeleted
    }

    /// Removes every kept record that names the website; one that cannot be
    /// removed stays, and is listed again.
    private static func removeTheRecords(of website: OldWebsite, workingFolder: URL) {
        for record in keptRecords(inWorkingFolder: workingFolder) where record.website.name == website.name {
            try? FileManager.default.removeItem(at: record.fileURL)
        }
    }

    /// The trail line after the class: never the account, the token or
    /// Cloudflare's own words.
    static func trailWords(_ website: OldWebsite, notDeleted: OldWebsiteNotDeleted?) -> String {
        var ending: String = "deleted"
        if let notDeleted {
            ending = "not deleted (" + notDeleted.why + ")"
        }
        return "the old website " + website.address + " was " + ending
            + " on Cloudflare, asked for from the message that the account has no room"
    }
}
