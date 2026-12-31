import Foundation

/// The section windows that are on screen, and the work each one owns: its
/// preview, its deploy, and its Open in Obsidian (#610).
///
/// **Why a registry of closures rather than a request an observer notices.**
/// The assistant needs to do three things in order — stop the preview, change
/// the files, start it again — and the middle step must not begin until the
/// first has finished. A request that a view observes and acts on later cannot
/// express that: the runner posts, carries on, and the window stops the
/// preview at whatever moment SwiftUI next evaluates a body, which may be
/// after the writes. That is exactly the fault this replaced. It also failed
/// silently, which is worse than failing: the files changed, the preview did
/// not move, and nothing anywhere said why.
///
/// So the window hands over the things it alone can do, and the runner calls
/// them directly, in order, on the main actor. Ordering becomes ordinary
/// sequential code.
///
/// **Why the window still owns them.** A preview is a server on a leased port
/// and a web view; both belong to the section window, and the assistant has
/// neither. A deploy is the same story for a different reason: the window
/// carries the console the output streams into, the progress header, and the
/// live-site link at the end. Registering the window's own `startPreview()`,
/// `stopPreview()` and `startDeploy()` means the assistant and the toolbar
/// buttons run the SAME code rather than two versions of it that drift.
///
/// Nothing registered is not an error. A teacher can change pages, or set a
/// deploy for half six in the morning, with no section window open at all —
/// and then there is nothing to press. The caller does the work itself and
/// says where the answer went.
@MainActor
final class SectionWindowControllers {

    /// What a preview that was asked for is answered with (#1033).
    struct PreviewAnswer: Equatable {

        // MARK: - Stored properties

        let sentence: String

        /// True when the section's window has already shown the sentence, in
        /// its own alert or in the Coverage tab: a menu command then shows
        /// it no second time.
        var isShownInTheWindow: Bool = false
    }

    // MARK: - Types

    /// Which section a window is showing.
    struct Key: Hashable {

        // MARK: - Stored properties

        let folderPath: String
        let courseCode: String
        let sectionNumber: Int

        // MARK: - Initializer

        init(folderPath: String, courseCode: String, sectionNumber: Int) {
            // Put in one spelling on the way IN, so a caller cannot fail to
            // match by spelling the same folder a different way: the folder
            // in the disk's own spelling (links, `/private`, case and Unicode
            // form — `FolderIdentity`, #189) and the course code in lower
            // case. The previous mechanism compared raw strings, and a
            // mismatch there would have been invisible. (Until #189 this said
            // "case-folded" of both, and only the code was.)
            self.folderPath = FolderIdentity.canonicalPath(URL(fileURLWithPath: folderPath).standardizedFileURL.path)
            self.courseCode = courseCode.lowercased()
            self.sectionNumber = sectionNumber
        }
    }

    /// Where a section's preview has got to, from the teacher's side of the
    /// glass.
    ///
    /// A single "is it running" boolean could not tell the two useful states
    /// apart, because the launcher keeps running the whole time it SERVES the
    /// site — so a preview mid-build and a preview sitting finished on screen
    /// looked identical, and the assistant said "once any rebuild in progress
    /// finishes" to a teacher who was already looking at the finished thing.
    enum PreviewState: Equatable {

        /// Nothing is up: no build running and nothing on screen.
        case notRunning

        /// Building. The teacher is watching a progress view, not a site.
        case building

        /// Built, served, and on screen.
        case showing
    }

    /// What a section window can be asked to do.
    struct Controller {

        // MARK: - Stored properties

        let previewState: () -> PreviewState

        /// Presses this window's Preview and answers with what it was
        /// refused with, or nil when it went ahead (#1033).
        let pressPreview: () -> PreviewAnswer?

        /// Waits until the start `pressPreview` let go ahead has run its
        /// launcher or been given up: nil when a run began, otherwise what to
        /// tell the teacher (#1133).
        let howTheStartWent: () async -> PreviewAnswer?

        /// Asynchronous, and that is the whole point of it.
        ///
        /// Stopping a preview reaches into the container and kills the
        /// processes belonging to that section. Started as fire-and-forget —
        /// which is right behind a button, where the teacher has already moved
        /// on — it is still running when the next preview begins, and kills
        /// that one too. Awaiting it is what makes "stop, write, start" mean
        /// what it says.
        let stopPreview: () async -> Void

        /// Press this window's Deploy, and do not come back until the section
        /// is out — or until something stopped it going out.
        ///
        /// Awaited for a plainer reason than the stop: the assistant has to
        /// tell the teacher what happened, and a deploy it did not wait for
        /// can only be reported as "started". A teacher who is told a section
        /// is deployed, when the upload has three minutes left, will go and
        /// look at a site that is not there yet.
        ///
        /// Given who the deploy's step is made by (#1071 D3a): the asking
        /// assistant's maker. The answers are what `askForTheWebsiteAddress`
        /// came back with.
        let deploy: (UndoStepMaker, AnswersAtDeploy) async -> AssistSiteWorkResult

        /// Ask the teacher, in this window, for the section's website address
        /// or last name (#1019), before the question below and before
        /// anything is stopped. Defaults to nothing to ask.
        var askForTheWebsiteAddress: () async -> WebsiteAddressAnswer = {
            return .goAhead(AnswersAtDeploy.nothingAsked)
        }

        /// Ask the teacher, in this window, about classes dated after the
        /// next class (#475) — before the in-app assistant's deploy stops
        /// anything (the director's ruling on batch B's plan review). Comes
        /// back when the teacher has answered; `.cannotAsk` at once when the
        /// window already has something up, rather than waiting on it.
        /// Defaults to nothing to ask, for a window that has no question.
        var askAboutClassesDatedLater: () async -> LaterClassesAnswer = {
            return .nothingToAsk
        }

        /// The address below the preview's root of the page this window's
        /// preview is showing at this moment, read from its web view — or
        /// nil when no page is showing (#518, Open in Obsidian). Defaults to
        /// none, for a window that has no preview.
        var previewedPage: () -> String? = {
            return nil
        }

        /// Press this window's Open in Obsidian, as the toolbar button does,
        /// and say what the press came to (#610, the in-app assistant's
        /// `open_in_obsidian`). The window's own model runs it, because the
        /// questions the press can ask are shown only by the window that owns
        /// the model. Defaults to `.noWindow`, for a window that has no
        /// button to press.
        var openInObsidian: () async -> OpenInObsidianPress = {
            return .noWindow
        }

        /// Press this window's Make the Map Again, on its Coverage tab
        /// (#793): the button's own action, so whatever presses it (a test
        /// of the real page, the 793b fix review's H1) runs the steps the
        /// teacher's click runs. Defaults to nothing, for a window with no
        /// Coverage tab.
        var makeTheCoverageMapAgain: () -> Void = {
        }

        /// Changes a front page left behind, before a preview the teacher
        /// asked for outside this window (#1175): Course Settings' Preview
        /// Again. Defaults to nothing, for a window with no section page.
        var putTheFrontPageRight: () -> Void = {
        }

        // MARK: - Functions

        /// Whether there is a preview to stop — building or showing, both
        /// count. Derived rather than stored, so it cannot disagree with
        /// `previewState`.
        func isPreviewRunning() -> Bool {
            return previewState() != .notRunning
        }

        // MARK: - Functions

        /// The caller that reports to the teacher reads the answer; one that
        /// only wants the preview back need not.
        @discardableResult
        func startPreview() -> PreviewAnswer? {
            return pressPreview()
        }

        /// The same press, for a caller that says "rebuilding": answered nil
        /// only once a run has begun (#1133).
        func startPreviewAndHearHowItWent() async -> PreviewAnswer? {
            if let refusal = pressPreview() {
                return refusal
            }
            return await howTheStartWent()
        }
    }

    // MARK: - Stored properties

    private var controllers: [Key: Controller] = [:]

    static let shared: SectionWindowControllers = SectionWindowControllers()

    // MARK: - Functions

    /// A section window says it is on screen and can drive its own work.
    func register(
        folderPath: String,
        courseCode: String,
        sectionNumber: Int,
        controller: Controller
    ) {
        controllers[Key(folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber)]
            = controller
    }

    /// A section window says it has gone.
    func unregister(folderPath: String, courseCode: String, sectionNumber: Int) {
        controllers.removeValue(
            forKey: Key(folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber)
        )
    }

    /// The window showing this section, if one is open.
    func controller(folderPath: String, courseCode: String, sectionNumber: Int) -> Controller? {
        return controllers[
            Key(folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber)
        ]
    }

    /// The sections of a course whose windows are open, in order: Restore
    /// Course after a part-way Get Ready stops their previews (#899).
    func sectionsShowing(folderPath: String, courseCode: String) -> [Int] {
        let wanted: Key = Key(folderPath: folderPath, courseCode: courseCode, sectionNumber: 0)
        var sections: [Int] = []
        for key in controllers.keys {
            if key.folderPath == wanted.folderPath && key.courseCode == wanted.courseCode {
                sections.append(key.sectionNumber)
            }
        }
        sections.sort()
        return sections
    }

    /// Forget everything. Tests only — the app's windows manage their own.
    func forgetAll() {
        controllers.removeAll()
    }
}
