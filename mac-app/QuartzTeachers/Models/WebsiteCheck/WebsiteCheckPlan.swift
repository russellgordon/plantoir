import Foundation

/// Which website a check opens, and which of its pages: read from what the
/// last deploy left on this Mac (`contracts/shared-rules.json` →
/// `websiteCheck.website` and `websiteCheck.pages`). Nothing here asks the
/// network anything.
nonisolated struct WebsiteCheckPlan: Equatable, Sendable {

    // MARK: - Types

    /// A page to open.
    struct Page: Equatable, Sendable {

        // MARK: - Stored properties

        /// Its place in the course folder, without `.md`.
        let place: String
        let address: URL
        /// The page as it was built; nil when nothing has to be compared.
        var built: String? = nil
        /// The folder of its host the website is served from, `/name`, or
        /// empty: GitHub Pages serves each website from one.
        var folder: String = ""
    }

    /// The website a section was last deployed to.
    struct Website: Equatable, Sendable {

        // MARK: - Stored properties

        /// The newest fragment's name, without `.json`.
        let deploy: String
        let address: URL
    }

    // MARK: - Functions

    /// The newest published-pages fragment that names a website, or nil. Its
    /// name is `<time>-<destination>`, so the last in order is the newest.
    static func newestDeploy(courseFolder: URL, sectionNumber: Int) -> (name: String, destination: String, url: URL)? {
        let folder: URL = UndoDeployRecord.fragmentFolder(courseDirectory: courseFolder, section: sectionNumber)
        let names: [String] = ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []).sorted()
        for fileName in names.reversed() where fileName.hasSuffix(".json") && !fileName.hasPrefix(".") {
            let name: String = String(fileName.dropLast(".json".count))
            // The record has a word of its own for each destination.
            for destination in WebsiteCheckRules.destinations
            where name.hasSuffix("-" + UndoWebsite.recordWord(forDestinationType: destination)) {
                return (name: name, destination: destination, url: folder.appendingPathComponent(fileName))
            }
        }
        return nil
    }

    /// The website to check, or nil when the section has none.
    static func website(courseFolder: URL, sectionNumber: Int, ownDomains: [String: String]) -> Website? {
        guard let newest = newestDeploy(courseFolder: courseFolder, sectionNumber: sectionNumber) else {
            return nil
        }
        let records: String = DeployCommand.markerFolderName(destinationType: newest.destination)
        let record: [String: Any] = object(
            at: courseFolder.appendingPathComponent(records).appendingPathComponent("section\(sectionNumber).json")
        ) ?? [:]
        guard let address = WebsiteCheckRules.address(
            destination: newest.destination, ownDomain: ownDomains[newest.destination] ?? "", record: record
        ) else {
            return nil
        }
        return Website(deploy: newest.name, address: address)
    }

    /// The pages to open: the ones the last deploy showed students whose
    /// built page holds something that runs, in the order of their places.
    /// Reads every built page, so never on the main actor. While the host may
    /// still show the version before (`websiteCheck.newVersion.asks`) the built
    /// page goes with it, to be compared.
    @concurrent
    static func pages(
        courseFolder: URL, sectionNumber: Int, website: Website, why: WebsiteCheckReason, now: Date = Date()
    ) async -> [Page] {
        let fragment: URL = UndoDeployRecord.fragmentFolder(courseDirectory: courseFolder, section: sectionNumber)
            .appendingPathComponent(website.deploy + ".json")
        let output: URL = WebsiteCheckRecord.sectionOutput(courseFolder: courseFolder, sectionNumber: sectionNumber)
        let record: [String: Any] = object(at: fragment) ?? [:]
        let places: [String] = (record["places"] as? [String]) ?? []
        let isCompared: Bool = WebsiteCheckRules.asksForTheNewVersion(
            why: why, deploy: website.deploy, servedAt: record["servedAt"] as? String, now: now
        )
        let list: [String: Any] = object(at: output.appendingPathComponent(PreviewedPageSource.listFileName)) ?? [:]
        let sources: [String: Any] = (list["pages"] as? [String: Any]) ?? [:]
        var slugs: [String: String] = [:]
        for (slug, value) in sources {
            if let entry = value as? [String: Any], let source = entry["source"] as? String, source.hasSuffix(".md") {
                slugs[String(source.dropLast(".md".count))] = slug
            }
        }
        var pages: [Page] = []
        for place in places.sorted() {
            if Task.isCancelled {
                return []
            }
            guard let slug = slugs[place],
                  let html = try? String(
                      contentsOf: output.appendingPathComponent("public").appendingPathComponent(slug + ".html"),
                      encoding: .utf8
                  ) else {
                continue
            }
            if WebsiteCheckRules.isOpened(html: html) {
                pages.append(Page(
                    place: place, address: WebsiteCheckRules.pageAddress(slug: slug, website: website.address),
                    built: isCompared ? html : nil,
                    folder: WebsiteCheckRules.folder(of: website.address)
                ))
            }
        }
        return pages
    }

    private static func object(at url: URL) -> [String: Any]? {
        guard let data = try? Data(contentsOf: url) else {
            return nil
        }
        return try? JSONSerialization.jsonObject(with: data) as? [String: Any]
    }
}
