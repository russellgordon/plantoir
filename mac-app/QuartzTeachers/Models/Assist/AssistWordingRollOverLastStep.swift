import Foundation

/// The words of a re-date's table, of Roll Over…'s first and last steps, and
/// of the sheet when it could not be done (page nine, accepted by ruling
/// 200). In the contract as `assist-wording.json`.
nonisolated extension AssistWording {

    // MARK: - The re-date table

    static let menuDateNowColumn: String = "Date now"
    static let menuNewDateColumn: String = "New date"
    static let menuWhyColumn: String = "Why"

    /// A page that has no date yet.
    static let menuNoDateNow: String = "no date"

    static func menuPagesWouldMove(_ count: Int) -> String {
        return "\(count) \(count == 1 ? "page" : "pages") would move."
    }

    /// Why Key Links moves.
    static func menuWhyTheFirstDay(noun: ClassNoun = .class) -> String {
        return noun == .class ? "the first day of class" : "the first meeting day"
    }

    /// Why a page Key Links points at moves.
    static let menuWhyKeyLinksPointsAtIt: String = "Key Links points at it"

    static func menuWhyWithItsClass(_ page: String) -> String {
        return "with “\(page)”"
    }

    static func menuWhyItBecomesADraft(noun: ClassNoun = .class) -> String {
        return "is hidden from students because it has no \(noun.singular) date"
    }

    // MARK: - Roll Over…'s steps

    static func menuClassDatesLabel(noun: ClassNoun = .class) -> String {
        return noun == .class ? "Class dates" : "Meeting dates"
    }

    static func menuClassDatesValue(first: String, last: String) -> String {
        return "\(first) to \(last)"
    }

    static let menuRollOverWebsiteLabel: String = "Website"
    static let menuRollOverScheduledDeployLabel: String = "Scheduled deploy"
    static let menuRollOverPublishedPagesLabel: String = "Published pages"

    static let menuRollOverNewAddressValue: String = "A new address. The old website stays as it is"

    static func menuRollOverSameAddressValue(noun: ClassNoun = .class) -> String {
        if noun == .class {
            return "The same address. The new class's pages replace the old ones there"
        }
        return "The same address. The new club's pages replace the old ones there"
    }

    static let menuRollOverNoWebsiteYetValue: String = "A new one, made the next time this section is deployed"
    static let menuRollOverFolderValue: String = "None. This section deploys to a folder"
    static let menuRollOverTurnedOff: String = "Turned off"
    static let menuRollOverRecordSetAside: String = "The old record is set aside"

    static func menuRollOverDomainRemovedValue(address: String) -> String {
        return "Removed. Links to the new website use its \(address) address"
    }

    static func menuRollOverDomainKeptValue(domain: String, service: String) -> String {
        return "\(domain). After you deploy, point it at the new website in \(service)"
    }

    static func menuRollOverDomainChangedValue(domain: String, service: String) -> String {
        return "\(domain), which you set up in \(service)"
    }

    // MARK: - Make Room for Classes… (#1151)

    /// The cells under "What changes", and the line under the table.
    static let menuMakeRoomNewPage: String = "new, and hidden until you publish it"

    static func menuMakeRoomBecomes(_ page: String) -> String {
        return "becomes \(page)"
    }

    static func menuMakeRoomLinks(_ count: Int) -> String {
        if count == 1 {
            return "1 link to the renamed pages would be updated to match."
        }
        return "\(count) links to the renamed pages would be updated to match."
    }

    // MARK: - Roll Over… could not be done

    static func rollOverStoppedTitle(course: String, section: String) -> String {
        return "\(course) Section \(section) was not rolled over. Nothing was changed."
    }

    static let rollOverStoppedAtTheOldWebsite: String =
        "Plantoir could not update its record of the old website."
    static let rollOverStoppedAtPublishedPages: String =
        "Plantoir could not update the old website's record of published pages."
    static let rollOverStoppedAtTheAnswers: String =
        "Plantoir could not update your earlier answers about publishing."
    static func rollOverStoppedAtAPage(_ page: String) -> String {
        return "Plantoir could not change the page “\(page)”."
    }
    static func rollOverStoppedAtClassesKept(noun: ClassNoun = .class) -> String {
        return "Plantoir could not update its list of \(noun.plural) kept published."
    }
    /// A page locked in the Finder, or read-only, and how to put it right
    /// (ruling 216): the whole of what the sheet says under its title.
    static func rollOverPageLocked(_ page: String) -> String {
        return "“\(page)” is locked. To unlock it, select it in the Finder, choose File ▸ Get Info, "
            + "and clear the Locked checkbox. Then choose Try Again."
    }
    static func rollOverPageReadOnly(_ page: String) -> String {
        return "“\(page)” is read-only. To change that, select it in the Finder, choose File ▸ Get Info, "
            + "and under Sharing & Permissions set your own name to Read & Write. Then choose Try Again."
    }
    /// Said only by the Windows app; here for the contract, which this app writes.
    static func rollOverPageReadOnlyOnWindows(_ page: String) -> String {
        return "“\(page)” is read-only. To change that, right-click it in File Explorer, choose Properties, "
            + "and clear the Read-only checkbox. Then choose Try Again."
    }
    static let rollOverMayBeUsingIt: String =
        "Another program, such as one that syncs your files, may be using it."
    static let rollOverMayBeUsingThem: String =
        "Another program, such as one that syncs your files, may be using them."
    static let rollOverWaitAndTryAgain: String = "Wait a moment, then choose Try Again."
    static let rollOverTryAgainButton: String = "Try Again"
    static let rollOverDoneButton: String = "Done"
}
