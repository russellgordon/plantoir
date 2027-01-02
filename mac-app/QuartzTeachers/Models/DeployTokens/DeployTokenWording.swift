import Foundation

/// Every sentence Plantoir ▸ Settings ▸ Deploying says about the teacher's
/// deploy tokens, and the warning a section's Deploy screen shows (#696).
///
/// One place, pinned key by key to `contracts/shared-rules.json` →
/// `deployTokens.words` by `DeployTokenTests`, so Windows says the same words.
/// "Token" is the hosts' own word for what the teacher pasted, and the word
/// the deploy's own sheet already uses; nothing here names where it is kept.
nonisolated enum DeployTokenWording {

    // MARK: - Stored properties

    nonisolated static let sectionHeaderNetlify: String = "Netlify"
    nonisolated static let statusChecking: String = "Checking the token…"
    nonisolated static let statusConnected: String = "Connected to {service}."
    nonisolated static let statusConnectedEndsOn: String = "Connected to {service}. The token ends on {date}."
    nonisolated static let statusConnectedEndsSoon: String =
        "Connected to {service}. The token ends on {date}, less than 30 days from now. Make a new one before then."
    nonisolated static let statusConnectedEnded: String =
        "Connected to {service}, though the token's end date, {date}, has passed. Make a new one now."
    nonisolated static let statusNotConnected: String = "None yet"
    nonisolated static let statusRefused: String =
        "{service} no longer accepts the saved token. Change it before the next deploy."
    nonisolated static let statusExpired: String = "The saved token has expired. Change it before the next deploy."
    nonisolated static let statusDisabled: String =
        "{service} says the saved token is turned off. Change it before the next deploy."
    nonisolated static let statusCannotUseAccount: String =
        "The saved token cannot deploy to the Cloudflare account above. Check its permission and its account, or change it."
    nonisolated static let statusUnheard: String =
        "Plantoir could not reach {service} just now to check the token. It is still saved."
    nonisolated static let statusNoWorkingFolder: String = "Open a working folder to check the token."
    nonisolated static let statusNotAnswered: String =
        "Plantoir could not check the {service} token just now. Choose Check Again."
    nonisolated static let changeButton: String = "Change Token…"
    nonisolated static let removeButton: String = "Remove Token"
    nonisolated static let checkAgainButton: String = "Check Again"
    nonisolated static let removeTitle: String = "Remove the {service} token?"
    nonisolated static let removeMessage: String = "Deploys to {service} stop until you add a new token."
    nonisolated static let removeConfirm: String = "Remove"
    nonisolated static let changeTitle: String = "Change the {service} Token"
    nonisolated static let changeConfirm: String = "Save"
    nonisolated static let checkingNewToken: String = "Checking the new token with {service}…"
    nonisolated static let problemTokenEmpty: String = "Paste the token first."
    nonisolated static let problemTokenHasSpaces: String =
        "What was pasted has a space or a line break inside it. Copy the token again, and paste only the token itself."
    nonisolated static let problemTokenNotPlainText: String =
        "What was pasted has a character no token has, such as a curly quote. Copy the token again from {service}'s page."
    nonisolated static let problemTokenRefused: String = "{service} did not accept that token. Nothing was changed."
    nonisolated static let problemTokenRefusedCloudflare: String =
        "Cloudflare did not accept that token. Check that it has the 'Cloudflare Pages - Edit' permission, then try again."
    nonisolated static let problemTokenExpired: String = "That token has already expired. Nothing was changed."
    nonisolated static let problemTokenDisabled: String = "{service} says that token is turned off. Nothing was changed."
    nonisolated static let problemTokenCannotUseAccount: String =
        "That token cannot deploy to the Cloudflare account in Settings. Check that it has the 'Cloudflare Pages - Edit' permission and names that account."
    /// GitHub only (#1275): the token signs in, and may not make a website.
    nonisolated static let problemTokenCannotDoThis: String =
        "Your {service} token can’t deploy to your account.\n\n“All repositories” was probably not chosen when the token was made, or the form was filled in without Plantoir’s link.\n\nChoose “All repositories”."
    nonisolated static let problemUnheard: String =
        "Plantoir could not reach {service} to check this token, so it was not saved.\n\nThis {machine} may be offline, or the network may be waiting for you to sign in.\n\nConnect, then choose Save again."
    nonisolated static let problemCouldNotSave: String =
        "{service} accepted this token, but it could not be saved on this {machine}.\n\nThe {machine}’s {passwordStore}, where passwords are kept, may be locked.\n\nRestart the {machine}, then add the token again."
    nonisolated static let problemAccountNotValid: String =
        "The Cloudflare Account ID in Settings is not a whole ID, so the token was not checked or saved. Correct the Account ID first."
    nonisolated static let problemNotAnswered: String =
        "Plantoir could not check that token just now, so nothing was changed. Try again."
    nonisolated static let unreachableTitle: String = "That token cannot reach {count} of your class websites."
    nonisolated static let unreachableTitleOne: String = "That token cannot reach one of your class websites."
    nonisolated static let unreachableMessage: String = "A deploy with it would make a new website at a new address."
    /// The question's button that backs out (#987): "Keep My Old Token", or
    /// "Don't Save It" when there was none, until then. The teacher started
    /// the change, so it is Cancel. Alerts: "Always use 'Cancel' to title a
    /// button that cancels the alert's action."
    nonisolated static let cancelButton: String = "Cancel"
    nonisolated static let useNewToken: String = "Use the New Token"
    nonisolated static let placeSection: String = "{course} section {section}"
    nonisolated static let placeUnitPlans: String = "{course} unit plans for {year}"
    nonisolated static let deployScreenEndsSoon: String =
        "The {service} token ends on {date}. Make a new one and change it in {deployingSettings} before then."
    nonisolated static let deployScreenEnded: String =
        "The {service} token ended on {date}, so deploys to {service} will stop. Change it in {deployingSettings}."
    nonisolated static let openSettingsButton: String = "Open Settings…"

    // The words of #1129 and #925, from the accepted drawings.
    nonisolated static let tokenLabel: String = "Token"
    nonisolated static let addButton: String = "Add Token…"
    nonisolated static let removeScheduledLabel: String = "Deploys set for later"
    nonisolated static let removeScheduledValue: String = "Will not run"
    nonisolated static let addTitle: String = "Add your {service} token"
    nonisolated static let websiteLabel: String = "Website"
    nonisolated static let websitesLabel: String = "Websites"
    nonisolated static let linksLabel: String = "Students’ links"
    nonisolated static let linksValue: String = "Would stop working"
    nonisolated static let causeLabel: String = "Likely cause"
    nonisolated static let unreachableCause: String = "The token belongs to another {service} account"
    nonisolated static let sitesNotCheckedTitle: String = "Plantoir could not check {count} of your class websites."
    nonisolated static let sitesNotCheckedTitleOne: String = "Plantoir could not check one of your class websites."
    nonisolated static let sitesNotCheckedMessage: String =
        "{service} accepted the token. If it belongs to a different {service} account, a deploy with it would make a new website at a new address."
    nonisolated static let sitesNotCheckedCause: String = "{service} is slow, or not answering properly just now"
    nonisolated static let whatToDoLabel: String = "What to do"
    nonisolated static let sitesNotCheckedWhatToDo: String =
        "Try again. If that fails, use the token if it is from the same {service} account"
    nonisolated static let tryAgainButton: String = "Try Again"

    // GitHub Pages' own (ruling 321.2): a deploy with a token of another
    // account stops there, where the other two services make a new website.
    nonisolated static let unreachableMessageOnGitHub: String =
        "A deploy with it would stop, and nothing would be deployed."
    nonisolated static let linksValueOnGitHub: String = "Will keep working"
    nonisolated static let unreachableWhatToDoOnGitHub: String =
        "Choose Cancel, sign in to GitHub as {account}, and make a new token there"
    nonisolated static let sitesNotCheckedMessageOnGitHub: String =
        "GitHub accepted the token. If it belongs to a different GitHub account, a deploy with it would stop, and nothing would be deployed."

    /// Where this platform keeps passwords, for the `{passwordStore}`
    /// placeholder (`deployTokens.placeholders.passwordStore`).
    nonisolated static let passwordStorePlaceholder: String = "{passwordStore}"
    nonisolated static let passwordStoreOnThisPlatform: String = "keychain"

    /// This platform's path to the Deploying settings, for the
    /// `{deployingSettings}` placeholder (`deployTokens.placeholders`, review
    /// W5): the contract writes the sentence once and each app puts in its
    /// own menu path.
    nonisolated static let deployingSettingsPlaceholder: String = "{deployingSettings}"

    /// The Help page about the tokens (`help/outline.json` → `deploy-tokens`),
    /// opened from the Change Token sheet's Help button.
    nonisolated static let helpAnchor: String = "deploy-tokens"
    nonisolated static let deployingSettingsOnThisPlatform: String = "Plantoir ▸ Settings ▸ Deploying"

    // MARK: - Computed properties

    /// Every sentence by its contract key, for the test that pins them.
    nonisolated static var everyKey: [String: String] {
        return [
            "sectionHeaderNetlify": sectionHeaderNetlify,
            "statusChecking": statusChecking,
            "statusConnected": statusConnected,
            "statusConnectedEndsOn": statusConnectedEndsOn,
            "statusConnectedEndsSoon": statusConnectedEndsSoon,
            "statusConnectedEnded": statusConnectedEnded,
            "statusNotConnected": statusNotConnected,
            "statusRefused": statusRefused,
            "statusExpired": statusExpired,
            "statusDisabled": statusDisabled,
            "statusCannotUseAccount": statusCannotUseAccount,
            "statusUnheard": statusUnheard,
            "statusNoWorkingFolder": statusNoWorkingFolder,
            "statusNotAnswered": statusNotAnswered,
            "changeButton": changeButton,
            "removeButton": removeButton,
            "checkAgainButton": checkAgainButton,
            "removeTitle": removeTitle,
            "removeMessage": removeMessage,
            "removeConfirm": removeConfirm,
            "changeTitle": changeTitle,
            "changeConfirm": changeConfirm,
            "checkingNewToken": checkingNewToken,
            "problemTokenEmpty": problemTokenEmpty,
            "problemTokenHasSpaces": problemTokenHasSpaces,
            "problemTokenNotPlainText": problemTokenNotPlainText,
            "problemTokenRefused": problemTokenRefused,
            "problemTokenRefusedCloudflare": problemTokenRefusedCloudflare,
            "problemTokenExpired": problemTokenExpired,
            "problemTokenDisabled": problemTokenDisabled,
            "problemTokenCannotUseAccount": problemTokenCannotUseAccount,
            "problemTokenCannotDoThis": problemTokenCannotDoThis,
            "problemUnheard": problemUnheard,
            "problemCouldNotSave": problemCouldNotSave,
            "problemAccountNotValid": problemAccountNotValid,
            "problemNotAnswered": problemNotAnswered,
            "unreachableTitle": unreachableTitle,
            "unreachableTitleOne": unreachableTitleOne,
            "unreachableMessage": unreachableMessage,
            "cancelButton": cancelButton,
            "useNewToken": useNewToken,
            "placeSection": placeSection,
            "placeUnitPlans": placeUnitPlans,
            "deployScreenEndsSoon": deployScreenEndsSoon,
            "deployScreenEnded": deployScreenEnded,
            "openSettingsButton": openSettingsButton,
            "tokenLabel": tokenLabel,
            "addButton": addButton,
            "removeScheduledLabel": removeScheduledLabel,
            "removeScheduledValue": removeScheduledValue,
            "addTitle": addTitle,
            "websiteLabel": websiteLabel,
            "websitesLabel": websitesLabel,
            "linksLabel": linksLabel,
            "linksValue": linksValue,
            "causeLabel": causeLabel,
            "unreachableCause": unreachableCause,
            "sitesNotCheckedTitle": sitesNotCheckedTitle,
            "sitesNotCheckedTitleOne": sitesNotCheckedTitleOne,
            "sitesNotCheckedMessage": sitesNotCheckedMessage,
            "sitesNotCheckedCause": sitesNotCheckedCause,
            "whatToDoLabel": whatToDoLabel,
            "sitesNotCheckedWhatToDo": sitesNotCheckedWhatToDo,
            "unreachableMessageOnGitHub": unreachableMessageOnGitHub,
            "linksValueOnGitHub": linksValueOnGitHub,
            "unreachableWhatToDoOnGitHub": unreachableWhatToDoOnGitHub,
            "sitesNotCheckedMessageOnGitHub": sitesNotCheckedMessageOnGitHub,
            "tryAgainButton": tryAgainButton,
        ]
    }

    // MARK: - Functions

    /// A sentence with its placeholders filled in: the values given, in the
    /// order of their names so the result never depends on a dictionary's
    /// order, then this platform's word for the computer and its path to the
    /// Deploying settings, which every sentence takes the same way.
    nonisolated static func filled(_ sentence: String, _ values: [String: String]) -> String {
        var result: String = sentence
        let names: [String] = values.keys.sorted()
        for name in names {
            let value: String = values[name] ?? ""
            result = result.replacingOccurrences(of: "{" + name + "}", with: value)
        }
        result = MachineWord.filling(result)
        result = result.replacingOccurrences(of: deployingSettingsPlaceholder, with: deployingSettingsOnThisPlatform)
        result = result.replacingOccurrences(of: passwordStorePlaceholder, with: passwordStoreOnThisPlatform)
        return result
    }

    /// The date a teacher reads, in the Mac's own way of writing dates.
    nonisolated static func shownDate(_ date: Date, in timeZone: TimeZone, locale: Locale = Locale.current) -> String {
        let formatter: DateFormatter = DateFormatter()
        formatter.locale = locale
        formatter.timeZone = timeZone
        formatter.dateStyle = .long
        formatter.timeStyle = .none
        return formatter.string(from: date)
    }

    /// The status line under a destination's heading for a check's answer.
    nonisolated static func statusLine(
        for answer: DeployTokenAnswer,
        destination: DeployTokenDestination,
        now: Date,
        timeZone: TimeZone,
        locale: Locale = Locale.current
    ) -> String {
        let service: String = destination.serviceName
        switch answer.answer {
        case DeployTokenAnswer.notAnsweredWord:
            return filled(statusNotAnswered, ["service": service])
        case "notSaved":
            return filled(statusNotConnected, ["service": service])
        case "unheard":
            return filled(statusUnheard, ["service": service])
        case "refused":
            if answer.problem == "tokenExpired" {
                return statusExpired
            }
            if answer.problem == "tokenDisabled" {
                return filled(statusDisabled, ["service": service])
            }
            if answer.problem == "tokenCannotUseAccount" {
                return statusCannotUseAccount
            }
            return filled(statusRefused, ["service": service])
        case "accepted":
            let reading: DeployTokenEndDate.Reading = DeployTokenEndDate.reading(
                endsOn: answer.endsOn, now: now, timeZone: timeZone
            )
            guard let endDate = reading.endDate else {
                return filled(statusConnected, ["service": service])
            }
            let date: String = shownDate(endDate, in: timeZone, locale: locale)
            switch reading.state {
            case .ended:
                // Accepted although its end date has passed: a clock set
                // wrong, or a service that is late to stop it (review M1).
                return filled(statusConnectedEnded, ["service": service, "date": date])
            case .endsSoon:
                return filled(statusConnectedEndsSoon, ["service": service, "date": date])
            case .ends, .none:
                return filled(statusConnectedEndsOn, ["service": service, "date": date])
            }
        default:
            return filled(statusUnheard, ["service": service])
        }
    }

    /// Whether an answer turns away the token itself, so the box it was
    /// pasted in is marked. Not a service that did not answer, websites that
    /// could not be asked about, or a token that could not be saved.
    nonisolated static func refusesTheToken(_ answer: DeployTokenAnswer) -> Bool {
        if answer.saved {
            return false
        }
        let aboutTheToken: Set<String> = [
            "tokenEmpty", "tokenHasSpaces", "tokenNotPlainText", "tokenRefused",
            "tokenExpired", "tokenDisabled", "tokenCannotUseAccount", "tokenCannotDoThis",
        ]
        return aboutTheToken.contains(answer.problem ?? "")
    }

    /// What the Change Token sheet says under the field when a save did not
    /// keep the new token, or nil when there is nothing to say (it was saved,
    /// or the answer is the list of class websites, which has its own
    /// question).
    nonisolated static func sheetProblem(for answer: DeployTokenAnswer, destination: DeployTokenDestination) -> String? {
        if answer.saved {
            return nil
        }
        let service: String = destination.serviceName
        if answer.answer == DeployTokenAnswer.notAnsweredWord {
            return problemNotAnswered
        }
        switch answer.problem {
        case "tokenEmpty":
            return problemTokenEmpty
        case "tokenHasSpaces":
            return problemTokenHasSpaces
        case "tokenNotPlainText":
            return filled(problemTokenNotPlainText, ["service": service])
        case "tokenRefused":
            if destination == .cloudflare {
                return problemTokenRefusedCloudflare
            }
            return filled(problemTokenRefused, ["service": service])
        case "tokenExpired":
            return problemTokenExpired
        case "tokenDisabled":
            return filled(problemTokenDisabled, ["service": service])
        case "tokenCannotUseAccount":
            return problemTokenCannotUseAccount
        case "tokenCannotDoThis":
            return filled(problemTokenCannotDoThis, ["service": service])
        case "couldNotSave":
            return filled(problemCouldNotSave, ["service": service])
        case "accountNotValid":
            return problemAccountNotValid
        case "tokenCannotReachSites", "sitesNotChecked":
            return nil
        default:
            return filled(problemUnheard, ["service": service])
        }
    }

    /// "ICS3U section 2" for the launcher's "ICS3U/2", and "MPM2D unit plans
    /// for 2026" for its "MPM2D/plans-2026"; a place in any other shape is
    /// shown as it came.
    nonisolated static func place(_ courseAndSection: String) -> String {
        let parts: [Substring] = courseAndSection.split(separator: "/")
        if parts.count != 2 {
            return courseAndSection
        }
        let course: String = String(parts[0])
        let second: String = String(parts[1])
        let plansPrefix: String = "plans-"
        if second.hasPrefix(plansPrefix) {
            let year: String = String(second.dropFirst(plansPrefix.count))
            return filled(placeUnitPlans, ["course": course, "year": year])
        }
        return filled(placeSection, ["course": course, "section": second])
    }

    /// The question's title when a new token cannot reach some websites.
    nonisolated static func unreachableQuestionTitle(count: Int) -> String {
        if count == 1 {
            return unreachableTitleOne
        }
        return filled(unreachableTitle, ["count": String(count)])
    }

    /// Remove Token's question (rows page, drawing 4).
    nonisolated static func removeQuestion(destination: DeployTokenDestination) -> FactsQuestion {
        let service: [String: String] = ["service": destination.serviceName]
        return FactsQuestion(
            title: filled(removeTitle, service),
            message: filled(removeMessage, service),
            rows: [FactsQuestionRow(label: removeScheduledLabel, value: removeScheduledValue)],
            action: removeConfirm,
            cancel: cancelButton
        )
    }

    /// The question when a new token cannot reach some websites (rows page,
    /// drawing 5).
    /// `recordedAccount` is the GitHub account the first of them was made
    /// with (`DeployTokenRecordedAccount`); the other services have none.
    nonisolated static func unreachableQuestion(
        places: [String],
        destination: DeployTokenDestination,
        recordedAccount: String? = nil
    ) -> FactsQuestion {
        let isGitHub: Bool = destination == .github
        var rows: [FactsQuestionRow] = [
            websitesRow(places),
            FactsQuestionRow(label: linksLabel, value: isGitHub ? linksValueOnGitHub : linksValue),
            FactsQuestionRow(label: causeLabel, value: filled(unreachableCause, ["service": destination.serviceName])),
        ]
        if isGitHub, let recordedAccount {
            rows.append(FactsQuestionRow(
                label: whatToDoLabel, value: filled(unreachableWhatToDoOnGitHub, ["account": recordedAccount])
            ))
        }
        return FactsQuestion(
            title: unreachableQuestionTitle(count: places.count),
            message: isGitHub ? unreachableMessageOnGitHub : unreachableMessage,
            rows: rows,
            action: useNewToken,
            cancel: cancelButton
        )
    }

    /// The question when some websites gave no usable answer (#925, page
    /// four): Try Again is its default, and Use the New Token a way forward
    /// when trying again never helps.
    nonisolated static func sitesNotCheckedQuestion(
        places: [String],
        destination: DeployTokenDestination
    ) -> FactsQuestion {
        let service: [String: String] = ["service": destination.serviceName]
        var rows: [FactsQuestionRow] = []
        if !places.isEmpty {
            rows.append(websitesRow(places))
        }
        rows.append(FactsQuestionRow(label: causeLabel, value: filled(sitesNotCheckedCause, service)))
        rows.append(FactsQuestionRow(label: whatToDoLabel, value: filled(sitesNotCheckedWhatToDo, service)))
        var title: String = sitesNotCheckedTitleOne
        if places.count > 1 {
            title = filled(sitesNotCheckedTitle, ["count": String(places.count)])
        }
        let message: String = destination == .github ? sitesNotCheckedMessageOnGitHub : sitesNotCheckedMessage
        return FactsQuestion(
            title: title,
            message: filled(message, service),
            rows: rows,
            action: tryAgainButton,
            cancel: cancelButton,
            otherAction: useNewToken
        )
    }

    /// The row that names the websites, one to a line.
    nonisolated static func websitesRow(_ places: [String]) -> FactsQuestionRow {
        var named: [String] = []
        for courseAndSection in places {
            named.append(place(courseAndSection))
        }
        let label: String = named.count == 1 ? websiteLabel : websitesLabel
        return FactsQuestionRow(label: label, value: named.joined(separator: "\n"))
    }

    /// The warning a section's Deploy screen shows, or nil when there is
    /// none: only for a service's token whose remembered end date is under
    /// 30 days away or past (`deployTokens.endDate.rule`).
    nonisolated static func deployScreenWarning(
        for destination: DeployTokenDestination,
        rememberedEndsOn: String,
        now: Date,
        timeZone: TimeZone,
        locale: Locale = Locale.current
    ) -> String? {
        let reading: DeployTokenEndDate.Reading = DeployTokenEndDate.reading(
            endsOn: rememberedEndsOn, now: now, timeZone: timeZone
        )
        guard let endDate = reading.endDate else {
            return nil
        }
        let date: String = shownDate(endDate, in: timeZone, locale: locale)
        switch reading.state {
        case .endsSoon:
            return filled(deployScreenEndsSoon, ["service": destination.serviceName, "date": date])
        case .ended:
            return filled(deployScreenEnded, ["service": destination.serviceName, "date": date])
        case .ends, .none:
            return nil
        }
    }
}
