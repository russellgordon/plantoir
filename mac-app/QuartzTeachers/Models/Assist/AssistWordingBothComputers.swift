import Foundation

/// The assistant's sentences the owner settled for both computers: three of
/// ruling 283, the card of ruling 286.1, and the pairs that differed only in the apostrophe (ruling
/// 211.F3) or in the computer's name (211.19). In the contract as
/// `assist-wording.json`; what a platform says its own way is a placeholder
/// there, recorded in `shared-rules.json` → `specialNames.platformWording`.
nonisolated extension AssistWording {

    // MARK: - What this platform says its own way

    /// What the contract writes where `awakeThenOnThisPlatform` goes.
    static let awakeThenPlaceholder: String = "{awakeThen}"

    /// What has to be true of this Mac when a scheduled deploy runs. Not
    /// "plugged in if it is a laptop", said until #521: launchd runs the job
    /// on battery, so being awake is what the deploy needs. A PC says
    /// "and you signed in" as well (ruling 257.2).
    static let awakeThenOnThisPlatform: String = "on and awake then, with the lid open."

    /// What the contract writes where `assistantSettingsOnThisPlatform` goes.
    static let assistantSettingsPlaceholder: String = "{assistantSettings}"

    /// Where the Assistant settings are on a Mac. A PC says "File".
    static let assistantSettingsOnThisPlatform: String = "Plantoir ▸ Settings ▸ Assistant"

    // MARK: - A course that is not in the folder (ruling 283.1)

    /// `courses` is every course in the working folder, so the right one can
    /// be seen. With none there is nothing to list, and `noCoursesYet` says
    /// all there is to say.
    static func noSuchCourse(_ code: String, courses: [String]) -> String {
        if courses.isEmpty {
            return noCoursesYet
        }
        let opening: String = "There is no course called “\(code)” in this working folder. "
        if courses.count == 1 {
            return opening + "The only course here is \(courses[0])."
        }
        return opening + "The courses here are \(MultiDestinationDeployRunner.joinedWithAnd(courses))."
    }

    // MARK: - A deploy set for later (rulings 283.2 and 211.19)

    /// Said after a deploy is set for later.
    static func scheduledDeployNeedsTheComputerAwake(
        machine: String = MachineWord.onThisPlatform,
        awakeThen: String = awakeThenOnThisPlatform
    ) -> String {
        return "This \(machine) has to be \(awakeThen) Plantoir cannot wake it up. "
             + "To cancel the deploy, ask me."
    }

    /// The card shown before a deploy is set for later. `place` is the course
    /// and section, as "ICS3U Section 1".
    static func scheduleDeployCard(
        _ place: String,
        to destination: String,
        at moment: String,
        machine: String = MachineWord.onThisPlatform,
        awakeThen: String = awakeThenOnThisPlatform
    ) -> String {
        return "Set this \(machine) to deploy \(place) to \(destination) at \(moment). "
             + "It has to be \(awakeThen) Plantoir cannot wake it up."
    }

    // MARK: - The card after fifteen accepted plans (ruling 286.1)

    static let stopAskingOfferTitle: String = "There is a setting for this"

    /// `plans` is `AssistPlanMode.plansBeforeMentioningTheSetting`, which the
    /// main actor holds, so it is handed in.
    static func stopAskingOffer(
        plans: Int,
        settings: String = assistantSettingsOnThisPlatform
    ) -> String {
        return "You have said yes to \(plans) of my plans now. If you would rather I just did what you ask, "
             + "there is a switch for it in \(settings) — “Ask me before changing anything”. You can turn it "
             + "back on there whenever you like, and “Undo that” still takes back anything I do. "
             + "I always ask before deploying."
    }

    /// Turns the setting off, as the switch in Settings does.
    static let stopAskingOfferJustDoIt: String = "Just Do It"

    /// Leaves it on. The default button.
    static let stopAskingOfferKeepChecking: String = "Keep Checking"

    // MARK: - A time or a date that cannot be read (rulings 283.4 and 211.F3)

    static func unreadableTime(_ given: String) -> String {
        return "“\(given)” isn’t a time I can read. Use YYYY-MM-DD HH:MM, for example 2026-09-09 06:30."
    }

    /// `argument` is the name of the argument the date was given for.
    static func unreadableDate(_ given: String, for argument: String) -> String {
        return "“\(given)” isn’t a date \(argument) can use. Give it as YYYY-MM-DD, for example 2026-09-15."
    }

    // MARK: - Only the apostrophe differed (ruling 211.F3)

    /// `place` is the course and section, as "ICS3U Section 1".
    static func noClassPagesInTheUnit(unitWord: String, unit: Int, in place: String) -> String {
        return "I can’t find any class pages in \(unitWord) \(unit) of \(place)."
    }

    /// The heading over the visible pages nothing links to.
    static func visiblePagesLinkedFromNowhere(_ count: Int) -> String {
        return "\(count) visible \(count == 1 ? "page is" : "pages are") linked from nowhere. "
             + "Students can still reach these through the site’s explorer, and no publish or hide rule "
             + "that follows links will ever touch them:"
    }

    static func doNotKnowWhenItMeets(_ place: String) -> String {
        return "I don’t know when \(place) meets yet."
    }
}
