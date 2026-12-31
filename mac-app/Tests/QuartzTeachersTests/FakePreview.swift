import Foundation
@testable import QuartzTeachers

/// A stand-in for a section window, which records the ORDER of what the
/// assistant did to it — its preview, and its Deploy.
///
/// The order is the point. Stopping, writing and starting can all happen and
/// still be wrong: a preview stopped after the pages were rewritten was
/// serving a half-changed site in between, and that is exactly the fault the
/// first attempt at this had. So this notes a "write" the moment the watched
/// page changes on disk, and the test reads the three events back as a
/// sequence rather than as a set.
@MainActor
final class FakePreview {

    // MARK: - Stored properties

    static let shared: FakePreview = FakePreview()

    /// What a real window's Deploy answers with, asked of the one place that
    /// sentence is written. A literal here would let the app's wording change
    /// while every test still passed against the old words.
    static let deployedMessage: String = AssistWording.deployed(course: "ICS3U", section: "1")

    private(set) var events: [String] = []

    /// What the window's Deploy was pressed with (#1019).
    private(set) var answersDeployedWith: AnswersAtDeploy?
    private var state: SectionWindowControllers.PreviewState = .showing
    private var deployRefusal: String?

    /// The sentence the window's Preview is refused with (#1033), or nil.
    var previewRefusal: String?

    /// Whether the window shows that refusal in its own alert.
    var refusalIsShownInTheWindow: Bool = false
    private var watchedURL: URL?
    private var textWhenWatched: String?

    /// The preview lease a running preview holds, as a real window's does
    /// (#899): only when `holdingALease` is asked for, so the whole-course
    /// restore sees this preview as the course being busy.
    private var heldLease: PreviewLeases.Lease?
    private var leaseKey: (folderPath: String, courseCode: String, sectionNumber: Int)?

    // MARK: - Functions

    /// Pretend a section window is open.
    ///
    /// `running` and `refusingToDeploy` exist because the contract's scenarios
    /// need them: "deploy with no preview running" and "deploy while that
    /// section is already busy" are two of the eight, and a fake that could
    /// only be one thing could only test one of them.
    func register(folderPath: String,
                  courseCode: String,
                  sectionNumber: Int,
                  running previewIsRunning: Bool = true,
                  showing: SectionWindowControllers.PreviewState? = nil,
                  refusingToDeploy refusal: String? = nil,
                  answeringLaterClasses laterClassesAnswer: LaterClassesAnswer = .nothingToAsk,
                  answeringTheAddress addressAnswer: WebsiteAddressAnswer = .goAhead(AnswersAtDeploy.nothingAsked),
                  pressingObsidian obsidianPress: OpenInObsidianPress = .noWindow,
                  holdingALease: Bool = false) {
        events = []
        answersDeployedWith = nil
        releaseTheLease()
        leaseKey = nil
        if holdingALease {
            leaseKey = (folderPath: folderPath, courseCode: courseCode, sectionNumber: sectionNumber)
        }
        // `running` is kept for the callers that only care whether there is
        // something to stop; `showing` is for the tests that care WHICH of the
        // two running states it is in.
        state = showing ?? (previewIsRunning ? .showing : .notRunning)
        deployRefusal = refusal
        watchedURL = nil
        textWhenWatched = nil
        if state != .notRunning {
            takeTheLease()
        }
        SectionWindowControllers.shared.register(
            folderPath: folderPath,
            courseCode: courseCode,
            sectionNumber: sectionNumber,
            controller: SectionWindowControllers.Controller(
                previewState: { [weak self] in self?.state ?? .notRunning },
                pressPreview: { [weak self] in
                    if let refusal = self?.previewRefusal {
                        self?.events.append("start-refused")
                        return SectionWindowControllers.PreviewAnswer(
                            sentence: refusal, isShownInTheWindow: self?.refusalIsShownInTheWindow ?? false
                        )
                    }
                    self?.noteWriteIfItHappened()
                    self?.state = .showing
                    self?.takeTheLease()
                    self?.events.append("start")
                    return nil
                },
                howTheStartWent: { return nil },
                stopPreview: { [weak self] in
                    // Records the stop as two events with a real suspension
                    // between them, so the test can tell "called the stop"
                    // apart from "waited for the stop to finish". The real
                    // one reaches into the container and takes time; a caller
                    // that does not await it starts a rebuild the stop then
                    // kills.
                    self?.noteWriteIfItHappened()
                    self?.events.append("stop-begins")
                    try? await Task.sleep(for: .milliseconds(60))
                    self?.state = .notRunning
                    self?.releaseTheLease()
                    self?.noteWriteIfItHappened()
                    self?.events.append("stop-ends")
                },
                // The window's Deploy, which the assistant presses rather
                // than running the launcher where nobody can see it. It goes
                // into the same sequence as the preview events, because the
                // order is the whole question: deploying while the preview is
                // still up is what the button in the window will not let a
                // teacher do.
                deploy: { [weak self] (maker: UndoStepMaker, answers: AnswersAtDeploy) in
                    self?.events.append("deploy")
                    self?.answersDeployedWith = answers
                    // A window that is already busy answers with a sentence
                    // rather than deploying. The event still fires: the
                    // assistant DID press the button — the window is what
                    // declined, which is the real shape of it.
                    if let refusal = self?.deployRefusal {
                        return AssistSiteWorkResult(succeeded: false, message: refusal)
                    }
                    return AssistSiteWorkResult(
                        succeeded: true, message: FakePreview.deployedMessage
                    )
                },
                // #1019: the window's sheet for the address, recorded only
                // when it is shown, as the question below is.
                askForTheWebsiteAddress: { [weak self] in
                    if addressAnswer != .goAhead(AnswersAtDeploy.nothingAsked) {
                        self?.events.append("askForTheWebsiteAddress")
                    }
                    return addressAnswer
                },
                // #475: the window's question about classes dated after the
                // next class. Recorded only when it is put — a window with
                // nothing to ask records nothing, so every older case's
                // sequence is unchanged.
                askAboutClassesDatedLater: { [weak self] in
                    if laterClassesAnswer != .nothingToAsk {
                        self?.events.append("askAboutClassesDatedLater")
                    }
                    return laterClassesAnswer
                },
                // #610: the window's Open in Obsidian, pressed by the
                // assistant. Recorded in the same sequence, and answering
                // with whatever the case says the press came to.
                openInObsidian: { [weak self] in
                    self?.events.append("openInObsidian")
                    return obsidianPress
                }
            )
        )
    }

    /// Watch a page, so a change to it lands in the sequence as "write".
    func watch(pageAt url: URL) {
        watchedURL = url
        textWhenWatched = try? String(contentsOf: url, encoding: .utf8)
    }

    func forget() {
        releaseTheLease()
        leaseKey = nil
        SectionWindowControllers.shared.forgetAll()
        events = []
        watchedURL = nil
        textWhenWatched = nil
    }

    // MARK: - Private

    private func takeTheLease() {
        guard let key = leaseKey, heldLease == nil else {
            return
        }
        heldLease = try? PreviewLeases.lease(
            folderPath: key.folderPath, courseCode: key.courseCode, sectionNumber: key.sectionNumber
        )
    }

    private func releaseTheLease() {
        if let lease = heldLease {
            PreviewLeases.release(lease)
        }
        heldLease = nil
    }

    private func noteWriteIfItHappened() {
        guard let watchedURL, events.last != "write" else {
            return
        }
        let now: String? = try? String(contentsOf: watchedURL, encoding: .utf8)
        if now != textWhenWatched {
            textWhenWatched = now
            events.append("write")
        }
    }
}
