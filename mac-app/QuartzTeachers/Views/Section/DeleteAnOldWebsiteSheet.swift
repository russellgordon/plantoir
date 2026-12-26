import SwiftUI

/// The way from "Delete an Old Website…" to a deleted website (#723, ruling
/// 244.1): the list, then the question, then the deleting. Nothing is deleted
/// without the question. Cancel in the question, and a delete that fails,
/// lead back to the list with the website still chosen; a delete that
/// succeeds ends it, and shows nothing.
///
/// One sheet at a time: the list closes, the question opens, and the list is
/// shown again after it. Sheets, Best practices: "If something people do
/// within a sheet results in another sheet appearing, close the first sheet
/// before displaying the new one. If necessary, you can display the first
/// sheet again after they dismiss the second one." Each sheet opens once
/// the one before it says it has gone, so nothing is timed.
///
/// It is not a step, and Undo never names it.
@Observable
final class DeletingAnOldWebsite {

    // MARK: - Stored properties

    let workingFolder: URL

    /// Makes the host for one deleting: one host remembers the token it read.
    let makeHost: () -> any OldWebsiteHost

    /// The list's rows, as last read from the records on this Mac.
    var websites: [OldWebsite] = []

    /// The row chosen in the list, by its website's name.
    var chosenID: OldWebsite.ID? = nil

    var isListOpen: Bool = false

    /// The website the question is up about.
    var askedAbout: OldWebsite? = nil

    /// Cloudflare is being asked to delete a website.
    var isDeleting: Bool = false

    /// The website to ask about once the list has gone.
    private var toAskAbout: OldWebsite? = nil

    /// The website to delete once the question has gone.
    private var toDelete: OldWebsite? = nil

    // MARK: - Computed properties

    /// Whether the message's button can be pressed: only when there is a
    /// website to delete, and none is being deleted.
    var canOpenTheList: Bool {
        return !websites.isEmpty && !isDeleting
    }

    /// The website whose row is chosen, or nil.
    var chosen: OldWebsite? {
        for website in websites {
            if website.id == chosenID {
                return website
            }
        }
        return nil
    }

    // MARK: - Initializer

    init(
        workingFolder: URL,
        makeHost: @escaping () -> any OldWebsiteHost = {
            return UndoWebsiteHostOverHTTPS(cloudflareAccountID: AppSettings.shared.cloudflareAccountID)
        }
    ) {
        self.workingFolder = workingFolder
        self.makeHost = makeHost
    }

    // MARK: - Functions

    /// Reads the rows again; a chosen website that has gone is let go of.
    func readTheList() async {
        websites = await OldWebsites.readList(inWorkingFolder: workingFolder)
        if chosen == nil {
            chosenID = nil
        }
    }

    /// The message's button: the list, with no row chosen.
    func openFromTheMessage() async {
        chosenID = nil
        await showTheList()
    }

    /// The list, with the chosen row still chosen; nothing when it would be
    /// empty.
    private func showTheList() async {
        await readTheList()
        if !websites.isEmpty {
            isListOpen = true
        }
    }

    /// Cancel in the list.
    func closeTheList() {
        isListOpen = false
    }

    /// The list's Delete Website: the question, once the list has gone.
    func askAboutTheChosen() {
        guard let chosen else {
            return
        }
        toAskAbout = chosen
        isListOpen = false
    }

    func theListHasGone() {
        askedAbout = toAskAbout
        toAskAbout = nil
    }

    /// The question's Delete Website.
    func goAhead() {
        toDelete = askedAbout
        askedAbout = nil
    }

    /// The question's Cancel.
    func cancelTheQuestion() {
        askedAbout = nil
    }

    /// The question has closed: the deleting, or the list again.
    func theQuestionHasGone() async {
        guard let website = toDelete else {
            await showTheList()
            return
        }
        toDelete = nil
        isDeleting = true
        let notDeleted: OldWebsiteNotDeleted? = await OldWebsites.delete(
            website, workingFolder: workingFolder, host: makeHost()
        )
        isDeleting = false
        if let notDeleted {
            await wasNotDeleted(website, notDeleted)
        } else {
            await readTheList()
        }
    }

    /// THE HOOK (#723, `whenItFails.wordsOwed`): Cloudflare did not delete
    /// the website, the question has closed, and the list is not open again
    /// yet. The alert that says so goes here, before the list, and nowhere
    /// else, once its words are ruled. `cloudflareSaid` is for it.
    private func wasNotDeleted(_ website: OldWebsite, _ notDeleted: OldWebsiteNotDeleted) async {
        await showTheList()
    }
}

/// The list of websites a teacher's classes left behind at Roll Over (#723;
/// `shared-rules.json` → `fullCloudflareAccount.list`): three columns, one
/// choice, and Delete Website greyed until a row is chosen.
struct DeleteAnOldWebsiteSheet: View {

    // MARK: - Stored properties

    @Bindable var deleting: DeletingAnOldWebsite

    // MARK: - Computed properties

    /// The list's height: every website up to the most that leaves the
    /// sheet's buttons on the smallest screen, then it scrolls
    /// (`PageListTable`, whose sheet has the same parts).
    var tableHeight: CGFloat {
        let rowCount: Int = min(deleting.websites.count, PageListTable.mostRowsShown)
        return ListTableMetrics.height(forRowCount: rowCount, showsHeader: true)
    }

    var body: some View {
        // The missing pictures' frame (`PicturesMissingSheet`).
        VStack(alignment: .leading, spacing: 12) {
            VStack(alignment: .leading, spacing: 12) {
                Text(FullCloudflareAccountWording.listQuestion)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("deleteAnOldWebsiteQuestion")
                websitesTable
            }
            .frame(maxHeight: .infinity, alignment: .top)
            buttons
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle(FullCloudflareAccountWording.listTitle)
        .frame(minWidth: SectionVerbSheet.width, idealWidth: SectionVerbSheet.width, maxWidth: .infinity)
        .background(SheetGrowsToItsMinimum(fitsItsContent: false).accessibilityHidden(true))
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("deleteAnOldWebsiteSheet")
        .presentationSizing(.fitted)
    }

    var websitesTable: some View {
        Table(deleting.websites, selection: $deleting.chosenID) {
            TableColumn(FullCloudflareAccountWording.classColumn) { (website: OldWebsite) in
                Text(website.classShown)
                    .help(website.classShown)
            }
            .width(min: 90, ideal: 130)
            TableColumn(FullCloudflareAccountWording.addressColumn) { (website: OldWebsite) in
                Text(website.address)
                    .help(website.address)
            }
            .width(min: 140, ideal: 270)
            TableColumn(FullCloudflareAccountWording.rolledOverColumn) { (website: OldWebsite) in
                Text(website.rolledOverDay)
            }
            .width(min: 85, ideal: 95)
        }
        .tableStyle(.bordered(alternatesRowBackgrounds: true))
        .flexibleTableHeight(tableHeight)
        .accessibilityLabel(Text(FullCloudflareAccountWording.listQuestion))
        .accessibilityIdentifier("oldWebsitesTable")
    }

    /// Cancel, then Delete Website, the default. Not red: the teacher chose
    /// to delete, and the question comes next.
    var buttons: some View {
        HStack {
            Spacer()
            Button(FullCloudflareAccountWording.cancelButton, role: .cancel) {
                deleting.closeTheList()
            }
            .keyboardShortcut(.cancelAction)
            .accessibilityIdentifier("deleteAnOldWebsiteCancel")
            Button(FullCloudflareAccountWording.deleteButton) {
                deleting.askAboutTheChosen()
            }
            .defaultButton(isEnabled: deleting.chosen != nil)
            .accessibilityIdentifier("deleteAnOldWebsiteDelete")
        }
    }
}

extension View {

    // MARK: - Functions

    /// The list and the question of `deleting`, as sheets over this window,
    /// one at a time.
    func deletingAnOldWebsiteSheets(_ deleting: DeletingAnOldWebsite) -> some View {
        @Bindable var shown: DeletingAnOldWebsite = deleting
        return self
            .sheet(isPresented: $shown.isListOpen, onDismiss: {
                deleting.theListHasGone()
            }) {
                DeleteAnOldWebsiteSheet(deleting: deleting)
            }
            .factsQuestionSheet(item: $shown.askedAbout, whenGone: {
                Task {
                    await deleting.theQuestionHasGone()
                }
            }) { (website: OldWebsite) in
                FactsQuestionSheet(
                    question: OldWebsites.question(about: website),
                    identifier: "deleteOldWebsite",
                    goAhead: {
                        deleting.goAhead()
                    },
                    cancel: {
                        deleting.cancelTheQuestion()
                    }
                )
            }
    }
}
