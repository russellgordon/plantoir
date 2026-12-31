import SwiftUI

/// "Deploy tomorrow's class at 6:30 AM."
///
/// Picking the time and reading the plan happen here; the plan itself is
/// `ScheduledDeploy.plan(...)`, which changes nothing, so the teacher sees
/// exactly what would be set up before anything is. Their "Schedule"
/// consents to setting the alarm, not to a deploy happening now.
struct ScheduleDeploySheet: View {

    // MARK: - Stored properties

    let course: Course
    let sectionNumber: Int
    let workspaceURL: URL

    /// Called once an agent really has been set, so the sidebar can redraw
    /// with its clock.
    let onScheduled: () -> Void

    /// Which command opened the sheet, which is what Edit > Undo names
    /// (#525, ruling 143).
    let actionKey: String

    /// The time picked: tomorrow morning at first, or the time already set
    /// when the sheet was opened by Change Deploy Time… (#525).
    @State var when: Date

    /// Why scheduling failed, when it did. Refusals are shown live under
    /// the picker; this is for the rarer case of launchd itself saying no.
    @State var failure: String?

    @Environment(\.dismiss) var dismiss

    // MARK: - Computed properties

    /// What the sheet shows, read from the SAVED settings at every redraw
    /// (#335) — see `whatTheSheetShows`.
    var shown: (plan: ScheduledDeployPlan?, unreadable: String?) {
        return ScheduleDeploySheet.whatTheSheetShows(
            windowCourse: course,
            sectionNumber: sectionNumber,
            when: when,
            now: Date(),
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens,
            workspaceURL: workspaceURL
        )
    }

    /// The short Netlify note (#668), when the SAVED course deploys to
    /// Netlify, primary or additional — the same settings the plan is worked
    /// out from, for the reason `whatTheSheetShows` gives.
    var netlifyNote: String? {
        guard let saved = try? course.asSavedNow() else {
            return nil
        }
        return ScheduleDeploySheet.netlifyNote(for: saved.configuration)
    }

    // MARK: - Initializer

    init(request: ScheduledDeployRequest, workspaceURL: URL, onScheduled: @escaping () -> Void) {
        self.course = request.course
        self.sectionNumber = request.sectionNumber
        self.workspaceURL = workspaceURL
        self.onScheduled = onScheduled
        self.actionKey = request.actionKey
        self._when = State(initialValue: request.startingMoment)
    }

    // MARK: - Body

    var body: some View {
        let shown: (plan: ScheduledDeployPlan?, unreadable: String?) = self.shown
        VStack(alignment: .leading, spacing: 12) {
            DatePicker(
                "Deploy at",
                selection: $when,
                in: Date()...,
                displayedComponents: [.date, .hourAndMinute]
            )
            .accessibilityIdentifier("scheduleDeployDatePicker")

            if let netlifyNote {
                HStack(alignment: .firstTextBaseline) {
                    Image(systemName: "info.circle")
                        .foregroundStyle(.secondary)
                        // Decorative: the sentence beside it says it all (#993, D20).
                        .accessibilityHidden(true)
                    Text(netlifyNote)
                        .font(.callout)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer()
                }
                .accessibilityIdentifier("scheduleDeployNetlifyNote")
            }

            Divider()

            ScrollView {
                Group {
                    if let plan = shown.plan {
                        ScheduleDeploySheet.line(for: plan)
                    } else if let unreadable = shown.unreadable {
                        FailedLine(words: unreadable)
                    }
                }
                    .font(.callout)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .textSelection(.enabled)
                    .accessibilityIdentifier("scheduleDeployPlan")
            }
            .frame(minHeight: 160)

            if let failure = ScheduleDeploySheet.failureToSay(failure, saidAbove: shown.plan?.problem ?? shown.unreadable) {
                StatusColour.blocking.sentence(failure)
                    .font(.callout)
                    .accessibilityIdentifier("scheduleDeployFailure")
            }

            HStack {
                DialogHelpButton(.scheduleDeploy)
                Spacer()
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                .accessibilityIdentifier("scheduleDeployCancelButton")

                Button("Schedule") {
                    schedule()
                }
                // Return presses it, and it is grey while it cannot be
                // pressed (#457, the HIG sweep: it was dim blue, and Return
                // did nothing).
                .defaultButton(isEnabled: shown.plan?.isSchedulable == true)
                .accessibilityIdentifier("scheduleDeployConfirmButton")
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle("Schedule a deploy", identifier: "scheduleDeployTitle")
        .frame(width: 520)
        // What a press was refused for is said by the sheet's own line by now,
        // and is not true once that has been put right.
        .onChange(of: shown.plan?.problem ?? shown.unreadable) {
            failure = nil
        }
    }

    // MARK: - Functions

    /// The plan as the sheet draws it (`contracts/shared-rules.json` →
    /// `savingSettings.refusedEntry`). A reason the deploy cannot be scheduled
    /// yet is a waiting line: grey, with no mark, because nothing has failed.
    /// A time that has already passed is red after the mark (ruling 286.2),
    /// which stands beside the words, so that they can be copied. A plan that
    /// can go ahead is plain, but for the deploy it replaces: that is a
    /// warning, in orange after the triangle, as on Windows (#1204).
    @ViewBuilder
    static func line(for plan: ScheduledDeployPlan) -> some View {
        if plan.isSchedulable {
            if let whatItReplaces = plan.whatItReplaces {
                VStack(alignment: .leading, spacing: 12) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(plan.opening)
                        MarkedLine(kind: .warning, words: whatItReplaces)
                    }
                    Text(plan.whatItNeeds(noun: plan.noun))
                }
                // One group, so the plan's identifier stays on the whole.
                .accessibilityElement(children: .contain)
            } else {
                Text(plan.forTheTeacher)
            }
        } else if plan.timeHasPassed {
            FailedLine(words: plan.forTheTeacher)
        } else {
            Text(plan.forTheTeacher)
                .foregroundStyle(.secondary)
        }
    }

    /// Why the press scheduled nothing, or nil when the sheet's own line says
    /// the same by then: the time went by, or something changed, between the
    /// drawing and the press.
    static func failureToSay(_ failure: String?, saidAbove: String?) -> String? {
        if failure == saidAbove {
            return nil
        }
        return failure
    }

    /// `PublishingDestinations.netlifyScheduleNote` when these settings
    /// deploy to Netlify anywhere, otherwise nil.
    static func netlifyNote(for configuration: CourseConfiguration) -> String? {
        var additionalTypes: [String] = []
        for target in configuration.additionalDeployTargets {
            additionalTypes.append(target.type)
        }
        if PublishingDestinations.showsNetlifyNote(primary: configuration.deployTarget, additional: additionalTypes) {
            return PublishingDestinations.netlifyScheduleNote
        }
        return nil
    }

    /// What the sheet shows (#335): the plan worked out from the course as
    /// its settings file says it is NOW, or why it cannot be worked out when the
    /// file cannot be read.
    ///
    /// **Never from `windowCourse`'s settings.** Since #323 the run reads the
    /// file when it fires, so a sheet that followed unsaved edits could
    /// promise a folder while the run went to Netlify, or refuse over a
    /// destination nobody had saved. Read on every redraw — one small file —
    /// and never cached, because a cache is #322's bug.
    static func whatTheSheetShows(
        windowCourse: Course,
        sectionNumber: Int,
        when: Date,
        now: Date,
        cloudflareAccountID: String,
        tokens: SavedDeployTokens = .unknown,
        workspaceURL: URL
    ) -> (plan: ScheduledDeployPlan?, unreadable: String?) {
        let saved: Course
        do {
            saved = try windowCourse.asSavedNow()
        } catch {
            return (
                plan: nil,
                unreadable: SpecialNames.settingsCouldNotBeReadToDeploy(course: windowCourse.displayCode)
            )
        }
        let plan: ScheduledDeployPlan = ScheduledDeploy.plan(
            course: saved,
            sectionNumber: sectionNumber,
            when: when,
            now: now,
            cloudflareAccountID: cloudflareAccountID,
            tokens: tokens,
            inWorkingFolder: workspaceURL
        )
        return (plan: plan, unreadable: nil)
    }

    /// Tomorrow at 6:30 AM — before the first class, and after the Mac has
    /// usually been left on overnight.
    static func defaultMoment(from now: Date = Date(), calendar: Calendar = Calendar.current) -> Date {
        let tomorrow: Date = calendar.date(byAdding: .day, value: 1, to: now) ?? now
        let sixThirty: Date? = calendar.date(
            bySettingHour: 6,
            minute: 30,
            second: 0,
            of: tomorrow
        )
        return sixThirty ?? tomorrow
    }

    func schedule() {
        failure = nil
        if let problem = ScheduleDeploySheet.scheduleFromTheSavedSettings(
            windowCourse: course,
            sectionNumber: sectionNumber,
            when: when,
            workspaceURL: workspaceURL,
            cloudflareAccountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens,
            actionKey: actionKey
        ) {
            failure = problem
            return
        }
        // The first time a teacher schedules from the window, ask whether
        // Plantoir may tell them how it went (#212). Never at launch — most
        // teachers never schedule anything — and never from the run itself,
        // which has nobody to ask. Does nothing once asked.
        let courseCode: String = course.code
        let section: Int = sectionNumber
        Task {
            await ScheduledPublishNotice.askPermissionIfNotAskedYet(course: courseCode, section: section)
        }
        onScheduled()
        dismiss()
    }

    /// The press, free of the view so it can be tested (#335). Returns nil
    /// once a deploy is set, or what to say instead.
    ///
    /// **The file is read AGAIN here**, not taken from the plan the sheet
    /// drew: a Save can land between drawing and pressing, and what is
    /// written must be what the file says at the press.
    static func scheduleFromTheSavedSettings(
        windowCourse: Course,
        sectionNumber: Int,
        when: Date,
        workspaceURL: URL,
        cloudflareAccountID: String,
        tokens: SavedDeployTokens = .unknown,
        actionKey: String,
        runner: LaunchControlRunning = LaunchControl()
    ) -> String? {
        let saved: Course
        do {
            saved = try windowCourse.asSavedNow()
        } catch {
            return SpecialNames.settingsCouldNotBeReadToDeploy(course: windowCourse.displayCode)
        }
        // Checked again here, not only in the button's disabled state: the
        // clock moves while the sheet is open, so a time that was in the
        // future when it opened may not be by the time it is used.
        let plan: ScheduledDeployPlan = ScheduledDeploy.plan(
            course: saved,
            sectionNumber: sectionNumber,
            when: when,
            now: Date(),
            cloudflareAccountID: cloudflareAccountID,
            tokens: tokens,
            inWorkingFolder: workspaceURL
        )
        if let problem = plan.problem {
            // On the trail since #322: a refusal at the button is a teacher
            // who tried to schedule and could not.
            ScheduledDeploy.noteRefusedBeforeAnythingWasWritten(plan: plan, course: saved)
            return problem
        }
        if let problem = ScheduledDeploy.scheduleDeploy(
            course: saved,
            sectionNumber: sectionNumber,
            when: when,
            workspaceURL: workspaceURL,
            cloudflareAccountID: cloudflareAccountID,
            maker: UndoStepMaker.sheet(actionKey),
            runner: runner
        ) {
            return problem
        }
        return nil
    }
}
