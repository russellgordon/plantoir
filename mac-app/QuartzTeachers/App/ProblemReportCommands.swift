import AppKit
import SwiftUI

/// "Report a Problem…", in the Help menu.
///
/// The words a teacher reads here never mention logs, records or files that
/// only make sense to whoever built this. What they are being offered is a
/// thing they can send to the person helping them, and a chance to read it
/// first.
struct ProblemReportCommands: View {

    // MARK: - Body

    var body: some View {
        Button("Report a Problem…") {
            ProblemReportPresenter.offerToMakeOne()
        }
    }
}

/// Help ▸ Publishing and Deploying (#457 batch B): opens Help's page about
/// the difference between the two words. It was an alert that only informed
/// until #991 (HIG, Alerts: "Avoid using an alert merely to provide
/// information"); no dots, since it asks for nothing more.
struct PublishingAndDeployingCommand: View {

    // MARK: - Stored properties

    /// The id of Help's page (`help/outline.json`).
    nonisolated static let helpPage: String = "publish-and-deploy"

    // MARK: - Body

    var body: some View {
        Button(AssistWording.publishingAndDeployingTitle) {
            PlantoirHelpPage.open(anchor: PublishingAndDeployingCommand.helpPage)
        }
    }
}

/// Asks the teacher what to include, saves the report where they choose, and
/// then shows the address to send it to until they press Done (#1084).
@MainActor
enum ProblemReportPresenter {

    // MARK: - Functions

    /// The whole flow, from the menu item to a file on their Desktop.
    static func offerToMakeOne(now: Date = Date()) {
        _ = makeAReport(after: nil, now: now)
    }

    /// The two steps (#1084): what to include and where to save it, then a
    /// second dialog that stays until Done, with the address to send it to.
    /// `run` is the run that ended by itself when this is the offer made at
    /// launch, nil from Help ▸ Report a Problem…. Returns the answer, for
    /// the trail: "Not Now" (or "Cancel"), "the save panel closed",
    /// "nothing to report", "could not be saved", or "saved {file name}".
    @discardableResult
    static func makeAReport(after run: EndedByItself.EndedRun?, now: Date = Date()) -> String {
        let store: ProblemReportStore = ProblemReportStore.standard
        // Asked first. Walking somebody through a choice and a save panel and
        // THEN telling them there was nothing to send is a small rudeness
        // that costs nothing to avoid.
        if !store.hasAnythingToReport {
            showNothingYet()
            return "nothing to report"
        }
        let builder: ProblemReportBuilder = ProblemReportBuilder(store: store)

        // Only ask about the assistant if there is anything to ask about.
        // A teacher who has never used it should not be shown a question
        // implying they might have.
        guard let choice = askWhatToInclude(offeringAssistantPrompts: store.hasAssistantPrompts, after: run) else {
            return run == nil ? cancelButton : notNowButton
        }
        let workingParent: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent(UUID().uuidString, isDirectory: true)
        try? FileManager.default.createDirectory(at: workingParent, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: workingParent)
        }
        guard let folderURL = builder.assembleFolder(
            includingAssistantPrompts: choice, in: workingParent, now: now
        ) else {
            showNothingYet()
            return "nothing to report"
        }
        guard let destination = askWhereToSave(now: now) else {
            return "the save panel closed"
        }
        if !zip(folderURL, to: destination) {
            showCouldNotSave()
            return "could not be saved"
        }
        showSaved(destination)
        return "saved " + destination.lastPathComponent
    }

    /// Ruled words (#1084, Round 31; `problemReportDialog.wording`).
    static let helpTitle: String = "Send a report about a problem"
    static let quitUnexpectedlyTitle: String = "Plantoir quit unexpectedly."
    static let forcedToQuitTitle: String = "Plantoir was forced to quit."
    static let saveReportButton: String = "Save Report…"
    static let cancelButton: String = "Cancel"
    static let notNowButton: String = "Not Now"
    static let usualParagraphs: String = """
        This gathers what Plantoir did on the last few things you asked it \
        to do, so somebody can see what went wrong.

        It includes the messages Plantoir showed you while it worked, your \
        course codes and section numbers, the names of your pages, and what \
        kind of Mac this is. It leaves out what you have written on your \
        pages, your sign-in details for Netlify or Cloudflare, and your name.

        Save the report first. Plantoir will then help you send it.
        """
    static let savedTitle: String = "Your report is saved."
    /// Windows' words too (ruling 220.16; `shared-rules.json` → `problemMessages`).
    static let nothingToReportYetTitle: String = "Nothing to report yet"
    static let couldNotBeSavedTitle: String = "The report could not be saved."
    static let doneButton: String = "Done"
    static let showInFinderButton: String = "Show in Finder"

    /// "This happened on December 16 at 9:40 PM. A report about it can help
    /// get the problem fixed."
    static func happenedParagraph(endedAt: Date, timeZone: TimeZone = TimeZone.current, locale: Locale = Locale.current) -> String {
        let day: DateFormatter = DateFormatter()
        day.locale = locale
        day.timeZone = timeZone
        day.setLocalizedDateFormatFromTemplate("MMMMd")
        let time: DateFormatter = DateFormatter()
        time.locale = locale
        time.timeZone = timeZone
        time.dateStyle = .none
        time.timeStyle = .short
        return "This happened on " + day.string(from: endedAt) + " at " + time.string(from: endedAt)
            + ". A report about it can help get the problem fixed."
    }

    /// The title for a run that ended by itself, or Help's own.
    static func title(after run: EndedByItself.EndedRun?) -> String {
        guard let run else {
            return helpTitle
        }
        switch run.ending {
        case .crashed:
            return quitUnexpectedlyTitle
        default:
            return forcedToQuitTitle
        }
    }

    /// The first dialog's text.
    static func informativeText(after run: EndedByItself.EndedRun?) -> String {
        guard let run else {
            return usualParagraphs
        }
        return happenedParagraph(endedAt: run.endedAt) + "\n\n" + usualParagraphs
    }

    /// "Click the address below to start an email to support. Then attach
    /// the report, “{file name}”, and send the email." The name is the one
    /// the teacher saved.
    static func savedText(fileName: String) -> String {
        return "Click the address below to start an email to support. Then attach the report, “"
            + fileName + "”, and send the email."
    }

    /// The one question worth asking. Returns nil if they back out.
    ///
    /// Their own sentences are the only thing in the report that is
    /// unmistakably theirs rather than the app's, so it is the only thing
    /// they are asked about — and it starts unticked. Everything else is
    /// described rather than offered, because a list of nine checkboxes is a
    /// list nobody reads.
    static func askWhatToInclude(offeringAssistantPrompts: Bool, after run: EndedByItself.EndedRun? = nil) -> Bool? {
        let alert: NSAlert = whatToIncludeAlert(after: run)
        var includePrompts: NSButton?
        if offeringAssistantPrompts {
            let checkbox: NSButton = NSButton(
                checkboxWithTitle: ProblemReportPresenter.includePromptsLabel,
                target: nil,
                action: nil
            )
            checkbox.state = .off
            includePrompts = checkbox
            alert.accessoryView = ProblemReportPresenter.accessoryView(rows: [checkbox])
        }

        if alert.runModal() != .alertFirstButtonReturn {
            return nil
        }
        return includePrompts?.state == .on
    }

    /// The first dialog, built but not shown, without its checkbox.
    static func whatToIncludeAlert(after run: EndedByItself.EndedRun?) -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .sendAReport)
        alert.wearHelp(opening: .report)
        alert.messageText = title(after: run)
        alert.informativeText = informativeText(after: run)
        alert.addButton(withTitle: saveReportButton)
        let backOut: NSButton = alert.addButton(withTitle: run == nil ? cancelButton : notNowButton)
        // NSAlert gives Escape only to a button titled Cancel; Not Now backs
        // out the same way (#1084 review, L2).
        backOut.keyEquivalent = "\u{1b}"
        return alert
    }

    /// The second dialog (#1084): it stays until Done. Show in Finder shows
    /// the report and leaves the dialog, and its address, where they are.
    static func showSaved(_ destination: URL) {
        let alert: NSAlert = savedAlert(destination)
        let showButton: NSButton = alert.addButton(withTitle: showInFinderButton)
        let shower: FinderShower = FinderShower(destination: destination)
        showButton.target = shower
        showButton.action = #selector(FinderShower.show(_:))
        alert.accessoryView = ProblemReportPresenter.accessoryView(rows: [supportLink()])
        withExtendedLifetime(shower) {
            _ = alert.runModal()
        }
    }

    /// The second dialog, built but not shown, without Show in Finder and
    /// the address.
    static func savedAlert(_ destination: URL) -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .reportIsSaved)
        alert.wearHelp(opening: .report)
        alert.messageText = savedTitle
        alert.informativeText = savedText(fileName: destination.lastPathComponent)
        alert.addButton(withTitle: doneButton)
        return alert
    }

    /// "the LOCAL AI assistant", not "the assistant".
    ///
    /// Plantoir will grow ways to connect a teacher's own account with a
    /// hosted assistant, and at that point an unqualified "the assistant" is
    /// a question about the wrong thing — with the wrong answer about where
    /// their words have been.
    static let includePromptsLabel: String = "Include what I typed to the local AI assistant" 

    /// The second dialog's address, as a link they can click, or the first
    /// dialog's one question.
    ///
    /// The address has to live in the accessory view rather than in the
    /// alert's own text, because `informativeText` is a plain string and
    /// nothing in it can be clicked. An address a teacher has to retype by
    /// hand from a dialog is an address that gets retyped wrong.
    static func accessoryView(rows: [NSView]) -> NSView {
        // The alert takes its width from the widest thing in it, so the
        // accessory view is what decides it. This is the width the dialog
        // already read well at; it is not a number to tune for anything else.
        let width: CGFloat = 420
        let stack: NSStackView = NSStackView(views: rows)
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = ProblemReportPresenter.stackSpacing
        // Line the link and the checkbox up with the left edge of the text
        // above them. An alert whose lower half starts a few points further
        // left reads as two dialogs glued together, and a checkbox draws its
        // box slightly inside its own frame, so the two need different nudges
        // to LOOK aligned — which is the only kind of aligned that matters.
        stack.edgeInsets = NSEdgeInsets(
            top: ProblemReportPresenter.stackEndInset,
            left: ProblemReportPresenter.textInset,
            bottom: ProblemReportPresenter.stackEndInset,
            right: 0
        )
        stack.translatesAutoresizingMaskIntoConstraints = true
        stack.frame = NSRect(x: 0, y: 0, width: width, height: stack.fittingSize.height)
        return stack
    }

    /// How far the alert insets its own message and informative text from
    /// the left edge of the accessory view.
    static let textInset: CGFloat = 6

    /// The gap the alert leaves between its own paragraphs, which everything
    /// below them is spaced to match.
    ///
    /// Measured from the running dialog rather than guessed: the informative
    /// text is 146 points tall for nine line-heights, so a line — and
    /// therefore the blank one between paragraphs — is a shade over 16.
    static let paragraphGap: CGFloat = 16

    /// What the stack must be told, to LOOK like `paragraphGap`.
    ///
    /// A text field and a checkbox each leave about a point of their own
    /// space above and below the glyphs, so a stack spaced at 10 measures 8
    /// on screen. The difference is added back here rather than left as a
    /// mystery for whoever next wonders why these are not the same number.
    static let stackSpacing: CGFloat = paragraphGap + 2

    /// The alert's own padding above and below an accessory view comes out at
    /// 14, so each end needs a little more to match the paragraphs.
    static let stackEndInset: CGFloat = 2

    /// The support address as a real link: clicking it opens the teacher's
    /// mail app with the subject already filled in.
    static func supportLink() -> NSTextField {
        let field: NSTextField = NSTextField(labelWithString: ProblemReportBuilder.supportEmail)
        field.isSelectable = true
        field.allowsEditingTextAttributes = true
        guard let mailURL = ProblemReportBuilder.supportMailURL else {
            // No link is still an address they can read and copy.
            return field
        }
        let linked: NSMutableAttributedString = NSMutableAttributedString(
            string: ProblemReportBuilder.supportEmail
        )
        linked.addAttributes(
            [
                .link: mailURL,
                .font: NSFont.systemFont(ofSize: NSFont.systemFontSize),
            ],
            range: NSRange(location: 0, length: linked.length)
        )
        field.attributedStringValue = linked
        return field
    }

    /// Where it goes. Their Desktop, unless they say otherwise.
    static func askWhereToSave(now: Date) -> URL? {
        let panel: NSSavePanel = NSSavePanel()
        panel.nameFieldStringValue = ProblemReportBuilder.suggestedFileName(now: now)
        panel.directoryURL = RealHome.forFiles.appendingPathComponent("Desktop", isDirectory: true)
        panel.canCreateDirectories = true
        if panel.runModal() != .OK {
            return nil
        }
        return panel.url
    }

    /// Zips a folder using the same machinery the Finder's own "Compress"
    /// uses, so what lands on the Desktop is an ordinary zip a teacher can
    /// open by double-clicking and an email client will accept.
    static func zip(_ folderURL: URL, to destination: URL) -> Bool {
        let coordinator: NSFileCoordinator = NSFileCoordinator()
        var coordinationError: NSError?
        var succeeded: Bool = false
        coordinator.coordinate(
            readingItemAt: folderURL, options: [.forUploading], error: &coordinationError
        ) { zippedURL in
            do {
                try? FileManager.default.removeItem(at: destination)
                try FileManager.default.copyItem(at: zippedURL, to: destination)
                succeeded = true
            } catch {
                succeeded = false
            }
        }
        if coordinationError != nil {
            return false
        }
        return succeeded
    }

    /// Nothing has happened yet worth reporting.
    static func showNothingYet() {
        nothingYetAlert().runModal()
    }

    static func nothingYetAlert() -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .nothingToReportYet)
        alert.wearHelp(opening: .report)
        alert.messageText = nothingToReportYetTitle
        alert.informativeText = """
            Plantoir keeps a note of the things it does for you, and it has not \
            done anything yet. Try what went wrong once more, then make the \
            report — it will have what happened in it.
            """
        alert.addButton(withTitle: "OK")
        return alert
    }

    /// The save itself failed.
    static func showCouldNotSave() {
        couldNotSaveAlert().runModal()
    }

    static func couldNotSaveAlert() -> NSAlert {
        let alert: NSAlert = NSAlert()
        alert.wearLook(of: .reportCouldNotBeSaved)
        alert.wearHelp(opening: .report)
        alert.messageText = couldNotBeSavedTitle
        alert.informativeText = """
            Nothing was written. Try saving it somewhere else — your Desktop is \
            usually a safe choice.
            """
        alert.addButton(withTitle: "OK")
        return alert
    }
}

/// Show in Finder for the second dialog: shows the report without ending
/// the dialog, which stays until Done (#1084).
@MainActor
final class FinderShower: NSObject {

    // MARK: - Stored properties

    let destination: URL

    // MARK: - Initializer

    init(destination: URL) {
        self.destination = destination
    }

    // MARK: - Functions

    @objc func show(_ sender: Any?) {
        NSWorkspace.shared.activateFileViewerSelecting([destination])
    }
}
