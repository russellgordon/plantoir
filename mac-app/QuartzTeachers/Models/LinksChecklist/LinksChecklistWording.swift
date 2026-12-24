import Foundation

/// Every sentence the links checklist says to a teacher (#379).
///
/// Retyped from `contracts/shared-rules.json` → `linksChecklist.wording` and
/// pinned against it key by key (`LinksChecklistTests`), the arrangement
/// `StartOfYearWording` and `CopyPageWording` use: these are the app's own
/// sentences, said beside the act. The one sentence an outside assistant
/// meets is `AssistWording.linksIntoHiddenPagesWillBeOffered`.
///
/// **The parameters are Strings** so the pin can call each one with its
/// `{placeholder}` and get the contract's template back. `{pages}` is the
/// word "page" or "pages" that agrees with `{count}`. `{name}` is a page named
/// by `LinksChecklistNaming` — #362's `pageName`, quotes included, so these
/// sentences add none of their own (#385).
nonisolated enum LinksChecklistWording {

    // MARK: - Functions

    /// "page" or "pages", to agree with a count.
    static func pageWord(_ count: Int) -> String {
        return count == 1 ? "page" : "pages"
    }

    // MARK: - Where it is found

    static let menuItem: String = "Publish Pages That Links Lead To…"

    /// The line in the band at the top of the section's page (#991).
    static func band(count: String) -> String {
        return "Pages students can see link to \(count) hidden pages."
    }

    static let bandOne: String = "Pages students can see link to a hidden page."

    static let review: String = "Review…"

    /// The band's line for this many pages, or nil for none.
    static func bandLine(count: Int) -> String? {
        if count < 1 {
            return nil
        }
        if count == 1 {
            return bandOne
        }
        return band(count: String(count))
    }

    // MARK: - The sheet

    static func sheetTitle(course: String, section: String) -> String {
        return "Links to Hidden Pages in \(course) Section \(section)"
    }

    static let intro: String =
        "Pages students can see link to these pages, which are still hidden. The ticked pages will be published."

    static func fromAClassHeading(noun: ClassNoun) -> String {
        return "Used by a \(noun.singular) students can see"
    }

    static let notReachedHeading: String = "Linked from other pages students can see"

    static func classesHeading(noun: ClassNoun) -> String {
        return "\(noun.pluralCapitalized) not yet published"
    }

    // MARK: - A row's second line

    static func datedLike(name: String) -> String {
        return "will have the same date as \(name)"
    }

    static func alreadyDatedLike(name: String) -> String {
        return "has the same date as \(name)"
    }

    static let keepsItsDate: String = "was published before, so it keeps its date"

    static let keepsTheDateItHas: String = "keeps the date it has"

    static func datedAsTheFirstClass(name: String, noun: ClassNoun) -> String {
        if noun == .meeting {
            return "will have the date of \(name), the club’s first meeting"
        }
        return "will have the date of \(name), the first class of the year"
    }

    static func firstUsedIn(name: String, noun: ClassNoun) -> String {
        return "first used in \(name) — it will come with that \(noun.singular)"
    }

    static func classRow(noun: ClassNoun) -> String {
        return "a \(noun.singular) of its own — tick it to publish it now"
    }

    static func comesWith(count: String, pages: String) -> String {
        return "brings \(count) more \(pages) with it"
    }

    static func linkedFrom(name: String) -> String {
        return "linked from \(name)"
    }

    static func linkedFromSeveral(name: String, count: String) -> String {
        return "linked from \(name) and \(count) more"
    }

    /// A row reached only through other offered rows (#385), named by the
    /// one it is listed under. Never "only linked from": a hidden class may
    /// link it too (its "first used in" part), which `dependsOn` leaves out
    /// (implementation review, S1).
    static func linkedFromRow(name: String) -> String {
        return "linked from \(name) — it goes when that page goes"
    }

    /// A row a ticked class brings (#398): shown ticked and disabled until
    /// the class is unticked. Says nothing about dates, because a page
    /// published before keeps its own.
    static func comesWithAClass(name: String, noun: ClassNoun) -> String {
        return "comes with \(name) — it goes when that \(noun.singular) goes"
    }

    static func linkedFromSeveralRows(name: String, count: String, pages: String) -> String {
        return "linked from \(name) and \(count) more hidden \(pages) — it goes when one of them goes"
    }

    // MARK: - A row's title

    /// A row whose title another page in the section also has (#385).
    static func rowInFolder(page: String, folder: String) -> String {
        return "\(page) (in \(folder))"
    }

    // MARK: - Under the list

    static func frontPageStaysPut(noun: ClassNoun) -> String {
        return "Publishing a \(noun.singular) here does not change which \(noun.singular) the front page shows."
    }

    static let nothingChangesUntilYouDeploy: String = "Nothing changes for students until you deploy."

    // MARK: - The buttons

    static func publishButton(count: String, pages: String) -> String {
        return "Publish \(count) \(pages)"
    }

    static let publishNothingTicked: String = "Publish"

    static let notNow: String = "Not Now"

    /// What the small wheel beside Publish says to VoiceOver while the
    /// safety copy is saved (#912 pm-8, RULINGS-pm round 1). Spoken only: a
    /// spinning wheel carries no visible label (HIG, Progress indicators).
    static let wheel: String = "Saving a copy"

    // MARK: - Refusals and results

    static func deployUnderWay(course: String) -> String {
        return "\(course) is being deployed just now. Try again when that has finished."
    }

    static func needsAPreviewFirst(course: String, section: String) -> String {
        return "Pages in \(course) have changed since Section \(section) was last previewed or deployed. "
             + "Preview it again, and this list will be up to date."
    }

    static let nothingLeftToPublish: String =
        "Those pages have all been published or removed since the website was made."

    static func pageChangedSince(name: String) -> String {
        return "\(name) changed since it was checked, so it was left as it is."
    }

    /// The `{what}` of `AssistWording.publishStoppedPartWay` when a Publish
    /// from the list stopped part way (`linksChecklist.wording.pagesYouTicked`,
    /// #899 U4b2-9).
    static let pagesYouTicked: String = "the pages you ticked"

    static func published(count: String, pages: String) -> String {
        return "\(count) \(pages) will be on the website the next time you deploy."
    }
}
