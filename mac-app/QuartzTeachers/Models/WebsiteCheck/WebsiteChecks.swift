import Foundation

/// Every section's website check, by folder, course and section (#1233), and
/// the three ways one begins: after a deploy, for a deploy made while Plantoir
/// was closed, and Section ▸ Check Website
/// (`contracts/shared-rules.json` → `websiteCheck.when`).
///
/// Not `@Observable`, as `SectionRuns` is not: a view asks for its section's
/// run while it is drawn, and that first ask makes it.
@MainActor
final class WebsiteChecks {

    // MARK: - Stored properties

    static let shared: WebsiteChecks = WebsiteChecks()

    /// What a check reaches out with; a test sets its own.
    var tools: WebsiteCheckRun.Tools = WebsiteCheckRun.Tools(scripts: WebsiteCheckScripts.bundled())

    private var runs: [String: WebsiteCheckRun] = [:]

    /// The deploys whose owed check has begun since Plantoir opened, so one
    /// that was cancelled, or had no connection, does not begin again.
    private var begunForADeploy: Set<String> = []

    /// The newest deploy of each section now being deployed, before it began.
    private var newestBeforeTheDeploy: [String: String] = [:]

    // MARK: - Functions

    func run(folder: URL, courseCode: String, sectionNumber: Int) -> WebsiteCheckRun {
        let key: String = SectionRuns.key(folderPath: folder.path, courseCode: courseCode, sectionNumber: sectionNumber)
        if let existing = runs[key] {
            return existing
        }
        let made: WebsiteCheckRun = WebsiteCheckRun()
        runs[key] = made
        return made
    }

    /// Looks for the section's website again: two small files, read when one
    /// can have changed and never while a view is drawn.
    @discardableResult
    func lookForTheWebsite(folder: URL, course: Course, sectionNumber: Int) -> WebsiteCheckPlan.Website? {
        var ownDomains: [String: String] = [:]
        for destination in WebsiteCheckRules.destinations {
            ownDomains[destination] = course.configuration.customDomain(
                forSection: sectionNumber, destinationType: destination
            )
        }
        var found: WebsiteCheckPlan.Website?
        if !course.isKeptForReference {
            found = WebsiteCheckPlan.website(
                courseFolder: course.directoryURL, sectionNumber: sectionNumber, ownDomains: ownDomains
            )
        }
        run(folder: folder, courseCode: course.code, sectionNumber: sectionNumber).noteTheWebsite(found)
        return found
    }

    /// Begins a check of the section, when it has a website to check, no
    /// check of it is running and it is not being deployed. True when it began.
    @discardableResult
    func start(
        folder: URL, course: Course, sectionNumber: Int, why: WebsiteCheckReason,
        whenEnded: @escaping @MainActor () -> Void = {}
    ) -> Bool {
        guard let website = lookForTheWebsite(folder: folder, course: course, sectionNumber: sectionNumber) else {
            return false
        }
        let sectionRun: WebsiteCheckRun = run(folder: folder, courseCode: course.code, sectionNumber: sectionNumber)
        if sectionRun.isRunning {
            return false
        }
        if CourseActivity.sectionIsBeingDeployed(
            folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber
        ) {
            return false
        }
        let request: WebsiteCheckRun.Request = WebsiteCheckRun.Request(
            courseFolder: course.directoryURL, courseCode: course.code, courseShown: course.displayCode,
            sectionNumber: sectionNumber, website: website, why: why
        )
        sectionRun.start(request, tools: tools) {
            SectionProblems.shared.reload(folder: folder, course: course)
            whenEnded()
        }
        return true
    }

    /// A deploy of the section is beginning: its check stops, and the newest
    /// deploy so far is kept to tell whether this one reached a website.
    func aDeployBegins(folder: URL, course: Course, sectionNumber: Int) {
        run(folder: folder, courseCode: course.code, sectionNumber: sectionNumber).stopForADeploy()
        let key: String = SectionRuns.key(folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber)
        newestBeforeTheDeploy[key] = WebsiteCheckPlan.newestDeploy(
            courseFolder: course.directoryURL, sectionNumber: sectionNumber
        )?.name ?? ""
    }

    /// That deploy has ended and the section has been given back. Checks the
    /// website when the deploy put one up: its record is newer than any
    /// before it. One that failed, or went to a folder, left none.
    func aDeployEnded(folder: URL, course: Course, sectionNumber: Int) {
        let key: String = SectionRuns.key(folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber)
        guard let before = newestBeforeTheDeploy.removeValue(forKey: key) else {
            return
        }
        let newest: String? = WebsiteCheckPlan.newestDeploy(
            courseFolder: course.directoryURL, sectionNumber: sectionNumber
        )?.name
        if WebsiteCheckRules.isOwed(newestDeploy: newest, lastChecked: before) {
            if start(folder: folder, course: course, sectionNumber: sectionNumber, why: .deploy) {
                begunForADeploy.insert(key + "\n" + (newest ?? ""))
            }
        }
    }

    /// Checks every section deployed since Plantoir last checked it: a
    /// scheduled deploy that ran with Plantoir closed. A section looked at for
    /// the first time has its last deploy noted, so its next one counts.
    /// One section at a time: the next begins when this one has ended.
    func startTheOwed(folder: URL, courses: [Course]) {
        var oneIsRunning: Bool = false
        for (_, run) in runs where run.isRunning {
            oneIsRunning = true
        }
        for course in courses where !course.isKeptForReference {
            for sectionNumber in course.sectionNumbers {
                // Its website, for the menu, by the same look.
                lookForTheWebsite(folder: folder, course: course, sectionNumber: sectionNumber)
                let newest: String? = WebsiteCheckPlan.newestDeploy(
                    courseFolder: course.directoryURL, sectionNumber: sectionNumber
                )?.name
                let url: URL = WebsiteCheckRecord.url(courseFolder: course.directoryURL, sectionNumber: sectionNumber)
                let last: String? = WebsiteCheckRecord.read(url)?.deploy
                if WebsiteCheckRules.isOwed(newestDeploy: newest, lastChecked: last) {
                    let deploy: String = SectionRuns.key(
                        folderPath: folder.path, courseCode: course.code, sectionNumber: sectionNumber
                    ) + "\n" + (newest ?? "")
                    if oneIsRunning || begunForADeploy.contains(deploy) {
                        continue
                    }
                    let hasBegun: Bool = start(
                        folder: folder, course: course, sectionNumber: sectionNumber, why: .owed,
                        whenEnded: { [weak self] in
                            self?.startTheOwed(folder: folder, courses: courses)
                        }
                    )
                    if hasBegun {
                        begunForADeploy.insert(deploy)
                        oneIsRunning = true
                    }
                } else if last == nil {
                    WebsiteCheckRecord.write(
                        to: url, course: course.code, section: sectionNumber, deploy: newest ?? "",
                        checkedAt: nil, pages: [], rows: []
                    )
                }
            }
        }
    }

    /// Starts from nothing, for tests.
    func reset() {
        for (_, run) in runs {
            run.stopForADeploy()
        }
        runs = [:]
        begunForADeploy = []
        newestBeforeTheDeploy = [:]
        tools = WebsiteCheckRun.Tools(scripts: WebsiteCheckScripts.bundled())
    }
}
