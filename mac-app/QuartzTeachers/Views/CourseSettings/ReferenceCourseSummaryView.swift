import SwiftUI

/// What a teacher lands on when they click a reference course's row: a short
/// READ-ONLY summary, never the settings form.
///
/// **Why not the ordinary form.** It carries a "Deploying" section, and a
/// reference course is deliberately left with no deploy folder — so the form
/// said *"Choose the folder this course deploys into."* on a course the app
/// had just told the teacher is never deployed, and greyed Save for ever with
/// no explanation. Worse, Save WORKED for everything else: `course_config.json`
/// is never locked (the school year has to be changeable, and the build's own
/// preflight rewrites it), so a teacher could rename a frozen course, change
/// its graded folders, or quietly undo the neutralisation that makes an older
/// Plantoir refuse it. The contract's `frozen.rule` — "Plantoir itself offers
/// nothing that changes a page, a setting or the shape of the course" — was
/// false as shipped. This makes it true.
///
/// Two things still change, and neither is a page: the school year, through its
/// own action, and the folder for materials, in the same row as any course's
/// (#1257, ruling 383), because a folder on a drive that is gone keeps the
/// course from being removed until another is chosen.
struct ReferenceCourseSummaryView: View {

    // MARK: - Stored properties

    let course: Course

    /// Opens the "Set School Year…" sheet. Held by the sidebar, which owns
    /// every sheet in this window.
    let setSchoolYear: () -> Void

    let today: CalendarDay

    /// The group the teacher put it in on the shelf (#572, third piece), or
    /// nil when it sits where its school year puts it — in which case the
    /// school year already says where it is.
    let groupName: String?

    /// The folder's drive is not connected (#1068, ruling 225.5): the school
    /// year cannot be changed meanwhile.
    let folderIsAway: Bool

    let presence: OutsideAssistantPresence

    /// What the materials row could not write is said from here, as on the
    /// settings form.
    @State private var session: CourseSettingsSession

    // MARK: - Computed properties

    var schoolYearText: String {
        guard let startingYear = course.schoolYear(on: today) else {
            return SchoolYear.otherGroupName
        }
        return SchoolYear.label(forStartingYear: startingYear)
    }

    /// What the course looks like on disk right now. Read when the pane is
    /// drawn rather than kept: a folder that came back from another Mac is
    /// not locked until something asks.
    var census: ReferenceLock.Census {
        return ReferenceLock.census(courseDirectory: course.directoryURL)
    }

    var sectionsText: String {
        var spelled: [String] = []
        for number in course.sectionNumbers {
            spelled.append(String(number))
        }
        if spelled.isEmpty {
            return "none"
        }
        return spelled.joined(separator: ", ")
    }

    // MARK: - Body

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                VStack(alignment: .leading, spacing: 4) {
                    Text(course.displayCode)
                        .font(.largeTitle)
                    Text(course.configuration.shownCourseName)
                        .font(.title3)
                        .foregroundStyle(.secondary)
                }

                // Facts, not fields, and nothing here is a control that can
                // never become available.
                Grid(alignment: .leading, horizontalSpacing: 16, verticalSpacing: 8) {
                    GridRow {
                        Text("School year").foregroundStyle(.secondary)
                        HStack(spacing: 10) {
                            Text(schoolYearText)
                                .accessibilityIdentifier("referenceSchoolYear")
                            Button(ReferenceWording.setSchoolYearMenuItem) {
                                setSchoolYear()
                            }
                            .buttonStyle(.link)
                            .disabled(folderIsAway)
                            .accessibilityIdentifier("referenceSetSchoolYear")
                        }
                    }
                    if let groupName {
                        GridRow {
                            Text(ReferenceGroupWording.summaryGroupLabel).foregroundStyle(.secondary)
                            Text(groupName)
                                .accessibilityIdentifier("referenceGroup")
                        }
                    }
                    GridRow {
                        Text("Sections").foregroundStyle(.secondary)
                        Text(sectionsText)
                    }
                    GridRow {
                        Text("Folder").foregroundStyle(.secondary)
                        // The one place the folder name IS the fact.
                        Text(course.code)
                            .foregroundStyle(.secondary)
                            .accessibilityIdentifier("referenceFolderName")
                    }
                }

                if MaterialsFolder.rowIsShown(for: course, presence: presence) {
                    VStack(alignment: .leading, spacing: 8) {
                        MaterialsFolderView(course: course, session: session, folderIsAway: folderIsAway)
                            .id(course.directoryURL)
                        if let saveProblem = session.saveProblem {
                            StatusColour.blocking.sentence(saveProblem)
                                .font(.callout)
                        }
                    }
                }

                VStack(alignment: .leading, spacing: 6) {
                    Text(ReferenceWording.neverDeployed(course: course.displayCode))
                    // Said only when it is TRUE. A volume that cannot carry
                    // the flag — a network home — locks nothing, and telling
                    // a teacher their pages are kept locked there would be
                    // the product promising something it did not do. The
                    // census is what knows, and it is independent of the walk
                    // that does the locking.
                    if census.agrees {
                        Text(ReferenceWording.pagesAreLocked)
                        Text(ReferenceWording.obsidianOpensThemForReading)
                    }
                }
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)

                Spacer(minLength: 0)
            }
            .padding(24)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .navigationTitle(course.displayCode)
        .modifier(SettingsNotWrittenAlerts(course: course, session: session))
    }

    // MARK: - Initializer

    init(
        course: Course,
        today: CalendarDay = CalendarDay.today(),
        groupName: String? = nil,
        folderIsAway: Bool = false,
        presence: OutsideAssistantPresence = OutsideAssistantPresence.shared,
        session: CourseSettingsSession = CourseSettingsSession(),
        setSchoolYear: @escaping () -> Void
    ) {
        self.course = course
        self.today = today
        self.groupName = groupName
        self.folderIsAway = folderIsAway
        self.presence = presence
        _session = State(initialValue: session)
        self.setSchoolYear = setSchoolYear
    }
}
