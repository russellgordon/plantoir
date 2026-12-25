import AppKit
import SwiftUI

/// The foot of the Planning tab (#709): share the course's unit plans as a
/// small website of their own on Cloudflare Pages, one for each school year,
/// open to anyone with the address or protected by a username and password.
///
/// What it shows comes from the markers a share leaves behind
/// (`PlanSharing.markers`), never from what the bar remembers, so a share
/// made from Terminal reads the same. The rules are contract cases:
/// whether a share is protected (`modeCases`), when the public-address
/// warning is owed (`warningCases`; since #833 it comes after the two
/// tables, in their sheet, with their counts), and the launcher's arguments
/// (`planShareCases`).
struct PlanShareBar: View {

    // MARK: - Stored properties

    let course: Course

    /// The working folder the launcher runs in.
    let folder: URL

    /// The folder's drive is not connected (#1068, ruling 225.5).
    var folderIsAway: Bool = false

    /// Begins a choice only when the working folder is there (#1068, ruling
    /// 225.5).
    var whenTheFolderIsThere: (_ command: @escaping @MainActor () -> Void) -> Void = { command in
        command()
    }

    @State var planRunner: PlanShareRunner = PlanShareRunner()

    /// Every school year this course shares, newest first.
    @State var markers: [PlanSharing.Marker] = []

    /// What a stopped share left beside a year's marker, by year (#992).
    @State var befores: [Int: PlanShareBefore] = [:]

    /// Before the first share this year: protect it with a password.
    @State var protect: Bool = false

    /// A share without a password: keep the answer keys in.
    @State var includeAnswerKeys: Bool = false

    /// The school year waiting on the Stop Sharing question.
    @State var markerAwaitingStop: PlanSharing.Marker?

    // MARK: - Computed properties

    var thisYear: Int {
        return PlanSharing.schoolYear(on: CalendarDay.today())
    }

    /// This school year's marker, when the plans are shared.
    var current: PlanSharing.Marker? {
        for marker in markers {
            if marker.year == thisYear {
                return marker
            }
        }
        return nil
    }

    /// Earlier school years still shared, each with its own Stop Sharing.
    var earlierYears: [PlanSharing.Marker] {
        var earlier: [PlanSharing.Marker] = []
        for marker in markers {
            if marker.year != thisYear {
                earlier.append(marker)
            }
        }
        return earlier
    }

    /// Whether the course's class websites go to Netlify, so the bar says
    /// plainly why the plans go to Cloudflare Pages instead.
    var classSitesGoToNetlify: Bool {
        let target: String = course.configuration.deployTarget
        return target.isEmpty || target == "netlify"
    }

    /// Earlier school years with a stopped share still to be put back and no
    /// marker of their own, newest first.
    var earlierYearsToPutBack: [Int] {
        var years: [Int] = []
        for (year, before) in befores {
            if before.phase != .sending || year == thisYear {
                continue
            }
            var hasAMarker: Bool = false
            for marker in markers {
                if marker.year == year {
                    hasAMarker = true
                }
            }
            if !hasAMarker {
                years.append(year)
            }
        }
        years.sort(by: >)
        return years
    }

    /// While a share runs, or a later try puts one back by itself, nothing
    /// here can start another; nor while the folder's drive is away.
    var isBusy: Bool {
        return folderIsAway || planRunner.runner.isRunning || PlanShareLaterTries.shared.courseFolder == course.directoryURL.path
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Divider()
            Group {
                if PlanSharing.barStatus(for: current, before: befores[thisYear]) == .notPutBack {
                    notPutBackRow(year: thisYear, marker: current)
                } else if let marker = current {
                    sharedRow(marker)
                } else {
                    notSharedRow
                }
                ForEach(earlierYears, id: \.year) { (marker: PlanSharing.Marker) in
                    if PlanSharing.barStatus(for: marker, before: befores[marker.year]) == .notPutBack {
                        notPutBackRow(year: marker.year, marker: marker)
                    } else {
                        earlierRow(marker)
                    }
                }
                ForEach(earlierYearsToPutBack, id: \.self) { (year: Int) in
                    notPutBackRow(year: year, marker: nil)
                }
            }
            .padding(.horizontal, 12)
        }
        .padding(.bottom, 8)
        // A container with its own identifier, keeping its controls' (#832).
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planShareBar")
        .task {
            lookAgain()
        }
        .onChange(of: planRunner.runner.isRunning) { (_: Bool, isRunning: Bool) in
            if !isRunning {
                planRunner.finished()
                lookAgain()
                PlanShareWatcher.shared.read(course)
            }
        }
        .onChange(of: PlanShareWatcher.shared.noticesCleared) {
            lookAgain()
            planRunner.lookAgain()
        }
        .onChange(of: PlanShareLaterTries.shared.triesEnded) {
            lookAgain()
            planRunner.lookAgain()
        }
        .sheet(isPresented: Binding(
            get: { planRunner.isShowingSheet },
            set: { (showing: Bool) in
                planRunner.isShowingSheet = showing
            }
        )) {
            PlanShareConsoleSheet(planRunner: planRunner)
        }
        .factsQuestionSheet(item: $markerAwaitingStop) { (marker: PlanSharing.Marker) in
            FactsQuestionSheet(
                question: PlanSharing.stopQuestion(year: marker.year, address: marker.address),
                identifier: "planShareStop",
                goAhead: {
                    markerAwaitingStop = nil
                    start(.stop, year: marker.year)
                },
                cancel: {
                    markerAwaitingStop = nil
                }
            )
        }
        .alert(
            PlanSharingWording.share,
            isPresented: Binding(
                get: { planRunner.couldNotStart != nil },
                set: { (showing: Bool) in
                    if !showing {
                        planRunner.couldNotStart = nil
                    }
                }
            )
        ) {
            Button("OK") {
                planRunner.couldNotStart = nil
            }
        } message: {
            Text(planRunner.couldNotStart ?? "")
        }
        .alertLook(.shareCouldNotStart)
    }

    /// A stopped share Plantoir has still to put back (#992): what may be
    /// open, Try Again, and Stop Sharing when there is an address to stop.
    /// Nothing that shares: a share puts the stopped one back first.
    func notPutBackRow(year: Int, marker: PlanSharing.Marker?) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            if let marker {
                addressRow(marker)
            }
            PlanShareNoticeView(
                // The tab says the same for every cause.
                notice: PlanSharing.notPutBackNotice(
                    askedForProtection: befores[year]?.askedForProtection ?? false, inTheSheet: false,
                    cause: .cloudflare
                ),
                isBusy: isBusy,
                tryAgain: {
                    whenTheFolderIsThere {
                        planRunner.putBack(
                            course: course, folder: folder, year: year,
                            cloudflareAccountID: AppSettings.shared.cloudflareAccountID, showsTheSheet: true
                        )
                    }
                }
            )
            if let marker {
                HStack {
                    Spacer()
                    Button(PlanSharingWording.stopSharing) {
                        whenTheFolderIsThere {
                            markerAwaitingStop = marker
                        }
                    }
                    .disabled(isBusy)
                    .accessibilityIdentifier("planShareStop")
                }
            }
        }
    }

    /// After a share stopped by a power cut was put back (#992): one line,
    /// until the next share.
    @ViewBuilder
    func putBackLine(year: Int) -> some View {
        if befores[year]?.saysTheLastShareDidNotFinish == true {
            Text(PlanSharingWording.putBackAfterStopping)
                .font(.callout)
                .accessibilityIdentifier("planSharePutBackLine")
        }
    }

    /// Before the first share this school year.
    var notSharedRow: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(PlanSharingWording.sharedThroughCloudflare)
                .font(.callout)
                .foregroundStyle(.secondary)
            if classSitesGoToNetlify {
                Text(PlanSharingWording.netlifyTeacher)
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
            putBackLine(year: thisYear)
            HStack(spacing: 12) {
                Toggle(PlanSharingWording.protect, isOn: $protect)
                    .accessibilityIdentifier("planShareProtect")
                if !protect {
                    Toggle(PlanSharingWording.includeAnswerKeys, isOn: $includeAnswerKeys)
                        .accessibilityIdentifier("planShareAnswerKeys")
                }
                Spacer()
                Button(PlanSharingWording.share) {
                    choose(protect ? .shareProtected : .shareOpen)
                }
                .disabled(isBusy)
                .accessibilityIdentifier("planShareButton")
            }
        }
    }

    /// The address, and Copy Link.
    func addressRow(_ marker: PlanSharing.Marker) -> some View {
        HStack(spacing: 8) {
            if let address = URL(string: marker.address) {
                Link(marker.address, destination: address)
                    .accessibilityIdentifier("planShareAddress")
            } else {
                Text(marker.address)
            }
            Button(PlanSharingWording.copyLink) {
                NSPasteboard.general.clearContents()
                NSPasteboard.general.setString(marker.address, forType: .string)
            }
            .accessibilityIdentifier("planShareCopyLink")
            Spacer()
        }
    }

    /// Once shared this school year.
    func sharedRow(_ marker: PlanSharing.Marker) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            addressRow(marker)
            statusLines(marker)
            putBackLine(year: marker.year)
            if let flood = PlanSharing.floodSentence(for: marker) {
                Text(flood)
                    .font(.callout)
                    .foregroundStyle(.secondary)
            }
            if let when = marker.lastShared {
                Text(PlanSharingWording.lastShared.replacingOccurrences(
                    of: "{when}", with: when.formatted(date: .abbreviated, time: .shortened)
                ))
                .font(.callout)
                .foregroundStyle(.secondary)
            }
            if !marker.isProtected && marker.answerKeysLeftOut > 0 {
                Text(PlanSharingWording.answerKeysLeftOutLine(count: marker.answerKeysLeftOut))
                .font(.callout)
                .foregroundStyle(.secondary)
            }
            HStack(spacing: 8) {
                if !marker.askedForProtection {
                    Toggle(PlanSharingWording.includeAnswerKeys, isOn: $includeAnswerKeys)
                }
                Spacer()
                Button(PlanSharingWording.shareAgain) {
                    choose(.shareAgain)
                }
                .accessibilityIdentifier("planShareAgain")
                if marker.askedForProtection {
                    Button(PlanSharingWording.changePassword) {
                        choose(.changePassword)
                    }
                    .help(PlanSharingWording.changePasswordNote)
                    Button(PlanSharingWording.removePassword) {
                        choose(.removePassword)
                    }
                } else {
                    Button(PlanSharingWording.addPassword) {
                        choose(.addPassword)
                    }
                }
                Button(PlanSharingWording.stopSharing) {
                    whenTheFolderIsThere {
                        markerAwaitingStop = marker
                    }
                }
                .accessibilityIdentifier("planShareStop")
            }
            .disabled(isBusy)
        }
    }

    /// What the share is, never more than the site does (barCases): a share
    /// that did not finish may be open, and a Stop Sharing that was not
    /// confirmed may still be answering.
    @ViewBuilder
    func statusLines(_ marker: PlanSharing.Marker) -> some View {
        if let notice = notice(for: marker) {
            PlanShareNoticeView(notice: notice, isBusy: isBusy, tryAgain: tryAgain(notice, marker: marker))
        } else {
            plainStatusLines(marker)
        }
        ForEach(furtherLines(for: marker), id: \.self) { (line: PlanSharing.FurtherLine) in
            switch line {
            case .newPasswordNotInUse:
                // Said in words on the bar, never in a tooltip only (#833).
                StatusColour.warning.sentence(PlanSharingWording.newPasswordNotInUse)
                    .font(.callout)
                    .accessibilityIdentifier("planShareNewPasswordWaiting")
            case .oldCopyStillThere:
                Text(PlanSharingWording.oldCopyStillThere)
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("planShareOldCopy")
            }
        }
    }

    /// The status when no banner says it.
    @ViewBuilder
    func plainStatusLines(_ marker: PlanSharing.Marker) -> some View {
        switch PlanSharing.barStatus(for: marker) {
        // The lines that say the share may not be what the teacher
        // expects wear the caution's colour and triangle (#993, D19), so
        // they are told apart from the plain status lines by more than
        // their words; VoiceOver hears the sentence alone.
        case .unfinished:
            StatusColour.warning.sentence(PlanSharingWording.lastShareUnfinished)
                .font(.callout)
                .accessibilityIdentifier("planShareUnfinished")
        case .stopping, .stopNotChecked, .stillOpen, .notPutBack:
            // Said by the banner (`PlanSharing.notice`, `notPutBackRow`), always.
            EmptyView()
        case .protected:
            Text(PlanSharingWording.withPassword)
                .font(.callout)
        case .open, .notShared:
            Text(PlanSharingWording.openToAnyone)
                .font(.callout)
        }
    }

    /// An earlier school year still shared.
    func earlierRow(_ marker: PlanSharing.Marker) -> some View {
        HStack(spacing: 8) {
            VStack(alignment: .leading, spacing: 2) {
                Text(PlanSharingWording.earlierYear
                    .replacingOccurrences(of: "{year}", with: marker.yearLabel)
                    .replacingOccurrences(of: "{address}", with: marker.address))
                    .font(.callout)
                    .foregroundStyle(.secondary)
                    .textSelection(.enabled)
                if notice(for: marker) != nil || PlanSharing.barStatus(for: marker) == .unfinished
                    || !furtherLines(for: marker).isEmpty {
                    statusLines(marker)
                }
                putBackLine(year: marker.year)
            }
            Spacer()
            Button(PlanSharingWording.stopSharing) {
                whenTheFolderIsThere {
                    markerAwaitingStop = marker
                }
            }
            .disabled(isBusy)
        }
    }

    // MARK: - Functions

    /// Whether a Stop Sharing of this school year is running now.
    func isStopping(_ marker: PlanSharing.Marker) -> Bool {
        return planRunner.runner.isRunning && planRunner.choice == .stop && planRunner.year == marker.year
    }

    func notice(for marker: PlanSharing.Marker) -> PlanSharing.Notice? {
        return PlanSharing.notice(
            for: marker, isStoppingNow: isStopping(marker), isEarlierYear: marker.year != thisYear
        )
    }

    func furtherLines(for marker: PlanSharing.Marker) -> [PlanSharing.FurtherLine] {
        return PlanSharing.furtherLines(for: marker, isStoppingNow: isStopping(marker))
    }

    /// What a banner's Try Again does. A Stop Sharing was agreed to already,
    /// so it is not asked about twice.
    func tryAgain(_ notice: PlanSharing.Notice, marker: PlanSharing.Marker) -> (() -> Void)? {
        guard let choice = notice.tryAgain else {
            return nil
        }
        if choice == .stop {
            return {
                whenTheFolderIsThere {
                    start(.stop, year: marker.year)
                }
            }
        }
        return {
            choose(choice)
        }
    }

    func lookAgain() {
        markers = PlanSharing.markers(courseDirectory: course.directoryURL)
        befores = PlanShareBefore.all(courseDirectory: course.directoryURL)
    }

    /// A choice. The public-address warning, when it is owed, comes after
    /// the two tables, in their sheet, so it can say what goes (#833, #834).
    func choose(_ choice: PlanSharing.Choice) {
        whenTheFolderIsThere {
            var asked: Bool?
            if let marker = current {
                asked = marker.askedForProtection
            }
            start(choice, warns: PlanSharing.warns(markerAskedForProtection: asked, choice: choice))
        }
    }

    func start(_ choice: PlanSharing.Choice, year: Int? = nil, warns: Bool = false) {
        planRunner.earlierYearShared = !earlierYears.isEmpty
        planRunner.start(
            course: course,
            folder: folder,
            choice: choice,
            includeAnswerKeys: includeAnswerKeys,
            year: year ?? thisYear,
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            warns: warns
        )
    }
}

/// A banner on the share bar (#1087): what is happening to a school year's
/// plans, or that their address is still open, with Try Again.
struct PlanShareNoticeView: View {

    // MARK: - Stored properties

    let notice: PlanSharing.Notice

    /// True while a share or a Stop Sharing runs: Try Again waits.
    let isBusy: Bool

    /// Nil when there is nothing to try.
    let tryAgain: (() -> Void)?

    // MARK: - Body

    var body: some View {
        HStack(alignment: .firstTextBaseline) {
            if notice.isCaution {
                Image(systemName: StatusColour.warning.symbolName)
                    .foregroundStyle(StatusColour.warning.style)
                    // Decorative: the words beside it say it all (#993, D20).
                    .accessibilityHidden(true)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(notice.title)
                    .bold()
                ForEach(notice.lines, id: \.self) { (line: String) in
                    Text(line)
                }
            }
            .font(.callout)
            Spacer()
            if let tryAgain {
                Button(PlanSharingWording.tryAgain) {
                    tryAgain()
                }
                .disabled(isBusy)
                .accessibilityIdentifier("planShareTryAgain")
            }
        }
        .padding(.vertical, 4)
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("planShareNotice")
    }
}
