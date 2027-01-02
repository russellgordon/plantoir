import Foundation

/// Every sentence of the website check (#1233): page thirty-eight's words
/// (ruling 296), retyped from `contracts/shared-rules.json` →
/// `websiteCheck.words` and `websiteCheck.rows` and pinned against them key by
/// key (`WebsiteCheckRulesTests`), as `SectionProblemsWording` is.
nonisolated enum WebsiteCheckWording {

    // MARK: - Types

    /// A Problems row's words, as templates.
    struct RowTemplate: Equatable, Sendable {

        // MARK: - Stored properties

        let kind: String
        let item: String
        let sentence: String
        let detail: String
        /// What an outside assistant is handed, for a row whose `item` names
        /// neither the thing nor its page; nil hands on `item`.
        var prompt: String? = nil
        /// The row's words in the list and its explanation
        /// (`sectionProblems.problemParts`, #1235).
        let name: String
        let place: String
        let whatWentWrong: String
        var likelyCause: String? = nil
        let whatToDo: String
    }

    /// The same, filled in for one row.
    struct RowWords: Equatable, Sendable {

        // MARK: - Stored properties

        let kind: String
        /// What the row says, the section's front page by its name.
        let item: String
        /// What an outside assistant is handed: every page by its place.
        let handedOn: String
        let sentence: String
        let detail: String
        /// What the list says, with its line when it has one.
        let name: String
        /// The page as the Page column says it, and where on it.
        let place: String
        let whatWentWrong: String
        let likelyCause: String?
        let whatToDo: String
    }

    // MARK: - Stored properties

    static let menuItem: String = "Check Website"

    static let done: String = "Done"

    static let cancel: String = "Cancel"

    static let noProblems: String = "No problems found."

    static let nothingToCheck: String = "This website has no pages that need checking."

    static let websiteNotReached: String =
        "The website could not be checked. Make sure that you are connected to the internet, then choose Section ▸ Check Website."

    static let languageNames: [String: String] = ["python": "Python", "swift": "Swift"]

    static let hostNames: [String: String] = ["youtube": "YouTube", "vimeo": "Vimeo"]

    /// `websiteCheck.rows`, by what was judged.
    static let rows: [String: RowTemplate] = [
        "sketch": RowTemplate(
            kind: "sketchNotOpenOnTheWebsite",
            item: "“{page}”, sketch {number}: it did not open on the website.",
            sentence: "A GeoGebra sketch on “{page}” in {course} Section {section} did not open on the website.",
            detail: "Part of the page may not have arrived. Open the page on the website. If the sketch is missing there too, deploy the section again.",
            name: "Did not open on the website",
            place: "{page}, sketch {number}",
            whatWentWrong: "A GeoGebra sketch did not open on the website.",
            likelyCause: "Part of the page may not have arrived.",
            whatToDo: "Open the page on the website. If the sketch is missing there too, deploy the section again."
        ),
        "sketchLine": RowTemplate(
            kind: "sketchLineNotUnderstood",
            item: "“{page}”, sketch {number}, line {line}: GeoGebra did not understand “{text}”.",
            sentence: "GeoGebra did not understand a line of a sketch on “{page}” in {course} Section {section}.",
            detail: "Correct the line in your notes, then deploy the section again.",
            name: "Command not understood",
            place: "{page}, sketch {number}, line {line}",
            whatWentWrong: "GeoGebra did not understand “{text}”.",
            whatToDo: "Correct the line in your notes, then deploy the section again."
        ),
        "simulation": RowTemplate(
            kind: "simulationNotStartedOnTheWebsite",
            item: "“{page}”, simulation {number}: it did not start on the website.",
            sentence: "A science simulation on “{page}” in {course} Section {section} did not start on the website.",
            detail: "Part of the page may not have arrived. Open the page on the website. If the simulation does not start there either, deploy the section again.",
            name: "Did not start on the website",
            place: "{page}, simulation {number}",
            whatWentWrong: "A science simulation did not start on the website.",
            likelyCause: "Part of the page may not have arrived.",
            whatToDo: "Open the page on the website. If the simulation does not start there either, deploy the section again."
        ),
        "code": RowTemplate(
            kind: "codeNotStartedOnTheWebsite",
            item: "“{page}”: {language} did not start on the website, so its programs cannot run.",
            sentence: "{language} did not start on “{page}” in {course} Section {section}.",
            detail: "Part of the page may not have arrived. Open the page on the website and press Run. If nothing happens there either, deploy the section again.",
            name: "{language} did not start on the website",
            place: "{page}",
            whatWentWrong: "{language} did not start on the website, so its programs cannot run.",
            likelyCause: "Part of the page may not have arrived.",
            whatToDo: "Open the page on the website and press Run. If nothing happens there either, deploy the section again."
        ),
        "diagram": RowTemplate(
            kind: "diagramNotDrawnOnTheWebsite",
            item: "“{page}”, diagram {number}: it was not drawn on the website.",
            sentence: "A diagram on “{page}” in {course} Section {section} was not drawn on the website.",
            detail: "Part of the page may not have arrived, or the diagram may have a typing mistake. Open the page on the website. If the diagram is missing there too, check it in your notes, then deploy the section again.",
            name: "Not drawn on the website",
            place: "{page}, diagram {number}",
            whatWentWrong: "A diagram was not drawn on the website.",
            likelyCause: "Part of the page may not have arrived, or the diagram may have a typing mistake.",
            whatToDo: "Open the page on the website. If the diagram is missing there too, check it in your notes, then deploy the section again."
        ),
        "graph": RowTemplate(
            kind: "graphNotDrawnOnTheWebsite",
            item: "“{page}”, graph {number}: it was not drawn on the website.",
            sentence: "A graph on “{page}” in {course} Section {section} was not drawn on the website.",
            detail: "Part of the page may not have arrived. Open the page on the website. If the graph is missing there too, deploy the section again.",
            name: "Not drawn on the website",
            place: "{page}, graph {number}",
            whatWentWrong: "A graph was not drawn on the website.",
            likelyCause: "Part of the page may not have arrived.",
            whatToDo: "Open the page on the website. If the graph is missing there too, deploy the section again."
        ),
        "question": RowTemplate(
            kind: "questionNotAnsweredOnTheWebsite",
            item: "“{page}”, question {number}: it could not be answered on the website.",
            sentence: "A self-check question on “{page}” in {course} Section {section} could not be answered on the website.",
            detail: "Part of the page may not have arrived. Open the page on the website. If the question does not work there either, deploy the section again.",
            name: "Could not be answered on the website",
            place: "{page}, question {number}",
            whatWentWrong: "A self-check question could not be answered on the website.",
            likelyCause: "Part of the page may not have arrived.",
            whatToDo: "Open the page on the website. If the question does not work there either, deploy the section again."
        ),
        "mathematics": RowTemplate(
            kind: "mathematicsNotShownOnTheWebsite",
            item: "“{page}”: some mathematics did not show properly on the website.",
            sentence: "Some mathematics on “{page}” in {course} Section {section} did not show properly on the website.",
            detail: "The mathematics may have a typing mistake, or use a command the website does not know. Open the page on the website and look for words in red. Change them in your notes, then deploy the section again.",
            name: "Did not show properly on the website",
            place: "{page}",
            whatWentWrong: "Some mathematics did not show properly on the website.",
            likelyCause: "The mathematics may have a typing mistake, or use a command the website does not know.",
            whatToDo: "Open the page on the website and look for words in red. Change them in your notes, then deploy the section again."
        ),
        "picture": RowTemplate(
            kind: "pictureMissingOnTheWebsite",
            item: "“{page}”, picture {number}: it is missing from the website.",
            sentence: "A picture on “{page}” in {course} Section {section} is missing from the website.",
            detail: "The picture may have been moved or renamed. Check that it shows in your notes, then deploy the section again.",
            name: "Missing from the website",
            place: "{page}, picture {number}",
            whatWentWrong: "A picture is missing from the website.",
            likelyCause: "The picture may have been moved or renamed.",
            whatToDo: "Check that it shows in your notes, then deploy the section again."
        ),
        "video": RowTemplate(
            kind: "videoNotLoadedOnTheWebsite",
            item: "“{page}”: the {host} video did not load.",
            sentence: "A {host} video on “{page}” in {course} Section {section} did not load.",
            detail: "The video’s owner may have removed it. Open the page on the website. If the video does not play there either, choose another one in your notes, then deploy the section again.",
            name: "Did not load on the website",
            place: "{page}, video {number}",
            whatWentWrong: "A {host} video did not load.",
            likelyCause: "The video’s owner may have removed it.",
            whatToDo: "Open the page on the website. If the video does not play there either, choose another one in your notes, then deploy the section again."
        ),
        "model": RowTemplate(
            kind: "modelNotOpenOnTheWebsite",
            item: "Did not open on the website",
            sentence: "A 3D model did not open on the website.",
            detail: "{page}, model {number}\n\nPart of the page may not have arrived. Until it is fixed, students may not be able to open the model.\n\nOpen the page on the website. If the model does not open there either, deploy the section again.",
            prompt: "{page}, model {number}: A 3D model did not open on the website.",
            name: "Did not open on the website",
            place: "{page}, model {number}",
            whatWentWrong: "A 3D model did not open on the website.",
            likelyCause: "Part of the page may not have arrived. Until it is fixed, students may not be able to open the model.",
            whatToDo: "Open the page on the website. If the model does not open there either, deploy the section again."
        ),
        "tune": RowTemplate(
            kind: "tuneNotPlayedOnTheWebsite",
            item: "Did not play on the website",
            sentence: "A tune did not play on the website.",
            detail: "{page}, tune {number}\n\nPart of the page may not have arrived. Until it is fixed, students may not be able to play the tune.\n\nOpen the page on the website. If the tune does not play there either, deploy the section again.",
            prompt: "{page}, tune {number}: A tune did not play on the website.",
            name: "Did not play on the website",
            place: "{page}, tune {number}",
            whatWentWrong: "A tune did not play on the website.",
            likelyCause: "Part of the page may not have arrived. Until it is fixed, students may not be able to play the tune.",
            whatToDo: "Open the page on the website. If the tune does not play there either, deploy the section again."
        ),
    ]

    // MARK: - Functions

    static func title(course: String, section: String) -> String {
        return "Checking \(course)-S\(section)"
    }

    static func progress(page: String, count: String) -> String {
        return "Checking the website: page \(page) of \(count)"
    }

    static func pagesChecked(count: String) -> String {
        return "\(count) pages checked."
    }

    static let pagesCheckedOne: String = "1 page checked."

    static func problems(count: String) -> String {
        return "\(count) problems found."
    }

    static let problemsOne: String = "1 problem found."

    static func couldNotBeChecked(count: String) -> String {
        return "\(count) pages could not be checked. The website may have been slow to answer. To try again, choose Section ▸ Check Website."
    }

    static let couldNotBeCheckedOne: String =
        "1 page could not be checked. The website may have been slow to answer. To try again, choose Section ▸ Check Website."

    /// What a finished check says, a line at a time (`words.summaryCases`).
    static func summary(_ count: WebsiteCheckEnding.Count) -> [String] {
        if count.checked == 0 && count.notChecked == 0 {
            return [nothingToCheck]
        }
        var lines: [String] = []
        if count.checked > 0 {
            let pages: String = count.checked == 1 ? pagesCheckedOne : pagesChecked(count: String(count.checked))
            var found: String = noProblems
            if count.problems == 1 {
                found = problemsOne
            } else if count.problems > 1 {
                found = problems(count: String(count.problems))
            }
            lines.append(pages + " " + found)
        }
        if count.notChecked == 1 {
            lines.append(couldNotBeCheckedOne)
        } else if count.notChecked > 1 {
            lines.append(couldNotBeChecked(count: String(count.notChecked)))
        }
        return lines
    }

    /// The Problems row for a broken `item`, or nil for a kind that has none.
    static func row(for item: WebsiteCheckItem, page: String, courseShown: String, section: Int) -> RowWords? {
        guard let template = rows[item.kind] else {
            return nil
        }
        var values: [(name: String, value: String)] = [
            (name: "{number}", value: String(item.number)),
            (name: "{line}", value: String(item.line ?? 0)),
            (name: "{course}", value: courseShown),
            (name: "{section}", value: String(section)),
            (name: "{language}", value: languageNames[item.language ?? ""] ?? ""),
            (name: "{host}", value: hostNames[item.host ?? ""] ?? ""),
        ]
        // What a teacher typed goes in last, so a brace in it is never filled.
        values.append((name: "{page}", value: page))
        values.append((name: "{text}", value: item.text ?? ""))
        let isTheFrontPage: Bool = page == "section\(section)/index"
        // A `place` and a ruled row's `detail` name the page with no marks.
        let pageAsShown: String = isTheFrontPage ? SaveThatStopped.Wording.frontPage : page
        var name: String = filled(template.name, with: values)
        if let line = item.line {
            name = SectionProblemsWording.nameWithItsLine(name: name, line: String(line))
        }
        var likelyCause: String? = nil
        if let cause = template.likelyCause {
            likelyCause = filled(cause, with: values)
        }
        return RowWords(
            kind: template.kind,
            item: filled(namingTheFrontPage(template.item, isTheFrontPage: isTheFrontPage), with: values),
            handedOn: filled(template.prompt ?? template.item, with: values),
            sentence: filled(namingTheFrontPage(template.sentence, isTheFrontPage: isTheFrontPage), with: values),
            detail: filled(template.detail.replacingOccurrences(of: "{page}", with: pageAsShown), with: values),
            name: name,
            place: filled(template.place.replacingOccurrences(of: "{page}", with: pageAsShown), with: values),
            whatWentWrong: filled(template.whatWentWrong, with: values),
            likelyCause: likelyCause,
            whatToDo: filled(template.whatToDo, with: values)
        )
    }

    /// The section's own front page by its name, without quotation marks
    /// (`sectionProblems.theFrontPage`).
    private static func namingTheFrontPage(_ template: String, isTheFrontPage: Bool) -> String {
        if !isTheFrontPage {
            return template
        }
        return template.replacingOccurrences(of: "“{page}”", with: SaveThatStopped.Wording.frontPage)
    }

    private static func filled(_ template: String, with values: [(name: String, value: String)]) -> String {
        var text: String = template
        for value in values {
            text = text.replacingOccurrences(of: value.name, with: value.value)
        }
        return text
    }
}
