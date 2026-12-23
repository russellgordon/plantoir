import SwiftUI

/// The settings editor for one course: the same choices the setup wizard
/// offers, presented as a form. Each finished change is written to
/// `course_config.json`, the file the command-line scripts read, at once
/// (#986, `SettingsAutosave`).
struct CourseSettingsView: View {

    // MARK: - Stored properties

    /// What the form says after a Save, for three seconds; the Planning tab
    /// says the same after ⌘S there (#708).
    static let savedConfirmation: String = "Saved ✓"

    let course: Course

    /// What the form says and remembers beyond the settings themselves (its
    /// notices, and whether "save held back" is on the trail), kept by the
    /// course's page so they outlive this view (#708): the page draws this
    /// form only while Settings is chosen. Nil gives the form a session of
    /// its own, as a test that draws it alone wants.
    var session: CourseSettingsSession? = nil

    /// The session used when none was handed in.
    @State var ownSession: CourseSettingsSession = CourseSettingsSession()

    @State var isShowingFoldersHelp: Bool = false

    /// Create and Open while the Undo list is busy (#899 mac-c): greyed
    /// with a small spinner until the page is made.
    @State var howITeachWait: ButtonWaitsForTheList = ButtonWaitsForTheList()

    /// The renames this page owns, one per folder list that renames
    /// (#899 U4b2-8): halted while they only plan when the page goes away.
    @State var renames: CourseSettingsRenames = CourseSettingsRenames()
    @State var isRenamingUnitWord: Bool = false

    /// Counts the times this window has become key, so the page is drawn
    /// again — and the course folder walked again for the marks questions —
    /// when the teacher comes back from Finder or Obsidian (issue #152). The
    /// floor now depends on what is on disk, and `onAppear` does not fire
    /// when a window merely becomes key again.
    @State var marksWalkGeneration: Int = 0

    /// Whether this window is key, read only to notice it BECOMING key.
    @Environment(\.controlActiveState) var controlActiveState: ControlActiveState

    /// The window's model: How I Teach opens through its Obsidian route
    /// (#995). Optional because the form is also built outside any window
    /// (`CourseDetailView.planningCommands`, and tests), where a required
    /// environment object stops the process; in a window there always is one.
    @Environment(WorkspaceModel.self) var workspace: WorkspaceModel?


    // MARK: - Body

    var body: some View {
        @Bindable var configuration = course.configuration
        @Bindable var settings = AppSettings.shared
        // ONE walk of the course folder per drawing, shared by the Marks
        // checklist and by all three folder lists' protections (issue #152).
        // A walk per row cost 53 ms each on a 400-folder course; the rows are
        // drawn from this, and a click is decided afresh (`protectionWhenActedOn`).
        let _ = marksWalkGeneration
        let marks: MarksFloor.Snapshot = marksSnapshot()

        VStack(spacing: 0) {
            Form {
                Section {
                    TextField("Course name", text: $configuration.courseName)
                        .borderedTextField()
                        // The visible title, said explicitly: in the grouped
                        // form VoiceOver read only the value (#993, D40).
                        .accessibilityLabel(Text("Course name"))
                        .accessibilityIdentifier("courseNameField")
                        .writtenWhenTheEditEnds("course_name")

                    if configuration.isClub {
                        TextField("Short label beside emoji (clubs, ≤ 12 characters)", text: $configuration.customShortName)
                            .borderedTextField()
                            // Its title shows only as a placeholder, which
                            // assistive apps do not read as the field's
                            // name (#993, the second review).
                            .accessibilityLabel(Text("Short label beside emoji"))
                            .accessibilityIdentifier("customShortNameField")
                            .writtenWhenTheEditEnds("custom_short_name")
                    }

                    VStack(alignment: .leading, spacing: 4) {
                        Picker(CourseSettingsWording.localeLabel, selection: $configuration.locale) {
                            ForEach(LocaleCatalog.codes, id: \.self) { code in
                                Text(LocaleCatalog.displayName(forCode: code))
                                    .tag(code)
                            }
                        }
                        .accessibilityIdentifier("localePicker")
                        ExampleCaption(CourseSettingsWording.localeCaption)
                            .accessibilityIdentifier("localeCaption")
                    }

                    Toggle("Show page read-time estimates to students", isOn: $configuration.showReadingTime)
                        .accessibilityLabel(Text("Show page read-time estimates to students"))
                        .accessibilityIdentifier("readingTimeToggle")

                    // The map is drawn from this site's own links to the
                    // curriculum pages, and its explanatory sections live on
                    // it — so the second switch is off and unavailable
                    // whenever the first one is off.
                    Toggle("Include the curriculum coverage map", isOn: $configuration.includesCurriculumCoverage)
                        .accessibilityLabel(Text("Include the curriculum coverage map"))
                        .accessibilityIdentifier("coverageToggle")
                    Toggle("Explain the map on the page", isOn: $configuration.includesCoverageNotes)
                        .disabled(!configuration.includesCurriculumCoverage)
                        .accessibilityLabel(Text("Explain the map on the page"))
                        .accessibilityIdentifier("coverageNotesToggle")

                    Picker("Sidebar folders expand when clicking", selection: $configuration.expandOnFolderClick) {
                        Text("Chevron or folder name").tag(true)
                        Text("Chevron only (name opens the folder)").tag(false)
                    }

                    // NOT a field saved with the form. Changing the word
                    // renames every class page in the course, so it goes
                    // through a sheet that shows the plan and commits straight
                    // away — Save and Revert never touch `unit_word`.
                    LabeledContent(UnitWordRenameWording.fieldLabel) {
                        HStack {
                            Text(configuration.unitWord)
                                .accessibilityIdentifier("unitWordValue")
                            Button(UnitWordRenameWording.renameButton) {
                                unitWordNotice = nil
                                isRenamingUnitWord = true
                            }
                            // A numbered course's word is part of the
                            // vocabulary chosen in the wizard (#267); and
                            // greyed while the course is being renamed or
                            // restored (#899 u7-24, Round 23 number 4).
                            .disabled(configuration.classPageNaming.isNumbered || unitWordRenameWaits != nil)
                            .accessibilityIdentifier("renameUnitWordButton")
                        }
                    }
                    if !configuration.classPageNaming.isNumbered, let unitWordRenameWaits {
                        Text(unitWordRenameWaits)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                            .accessibilityIdentifier("unitWordRenameWaits")
                    }
                    Text(UnitWordRenameWording.rowCaption(naming: configuration.classPageNaming))
                        .font(.callout)
                        .foregroundStyle(.secondary)
                    if configuration.classPageNaming.isNumbered {
                        Text(UnitWordRenameWording.renameLockedNumbered)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("unitWordLockedNotice")
                    }
                    if let unitWordNotice {
                        Text(unitWordNotice)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                            .accessibilityIdentifier("unitWordNotice")
                    }
                } header: {
                    FormSectionHeader("Settings — Overall")
                }

                // The words the course was made with (#267): shown, and
                // LOCKED — a club's are chosen in the wizard and are not
                // switchable afterwards, and an existing course (CODING
                // included) can never become one from here. Only what the
                // course RECORDED is shown, and the group goes when that is
                // nothing — every course but a club made since #267 (#376).
                let lockedRows: [ClassPagesLockedRows.Row] = ClassPagesLockedRows.rows(for: configuration)
                if !lockedRows.isEmpty {
                    Section {
                        ForEach(lockedRows, id: \.key) { row in
                            LabeledContent(row.label) {
                                Text(row.value)
                                    .accessibilityIdentifier(row.identifier)
                            }
                        }
                        Text(WizardWording.settingsLockedCaption)
                            .font(.callout)
                            .foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    } header: {
                        FormSectionHeader("Class Pages")
                    }
                }

                Section {
                    PublishingChoiceView(
                        deployTarget: $configuration.deployTarget,
                        deployFolderPath: $configuration.deployFolderPath,
                        cloudflareAccountID: settings.cloudflareAccountID,
                        additionalDeployTargets: $configuration.additionalDeployTargets
                    )
                    ScheduledDeployLatenessPicker(
                        days: $configuration.scheduledDeployMayRunLateDays
                    )
                } header: {
                    FormSectionHeader("Deploying")
                }

                Section {
                    FooterEditorView(footerHTML: $configuration.footerHTML)
                } header: {
                    FormSectionHeader("Footer")
                }

                // What a printed handout carries in its corners (#454).
                Section {
                    PrintSettingsView(configuration: configuration, displayedCourseCode: course.displayCode)
                } header: {
                    FormSectionHeader(CourseSettingsWording.printingHeader)
                }

                Section {
                    StringListEditorView(
                        title: "Shared folders (all sections)",
                        removalTrail: removalTrail(for: .sharedFolders),
                        items: $configuration.sharedFolders,
                        onRemove: { name in
                            folderWasRemoved(name, scope: .shared)
                        },
                        onAdd: { name in
                            folderWasAdded(name, scope: .shared)
                        },
                        protection: { folder in
                            return sharedFolderProtection(for: folder, marks: marks)
                        },
                        protectionWhenActedOn: sharedFolderProtection,
                        renameProblem: { oldName, newName, finishing in
                            return folderRenameProblem(
                                oldName, to: newName, scope: .shared, finishing: finishing
                            )
                        },
                        interruptedRenameTarget: { oldName in
                            return SpecialFolderRenamer.interruptedRenameTarget(
                                from: oldName, scope: .shared,
                                courseDirectory: course.directoryURL,
                                sectionNumbers: course.configuration.sectionNumbers
                            )
                        },
                        onRename: renameFromTheSheet(scope: .shared),
                        onRenamePutBackAnswer: { answer, offer in
                            return CourseSettingsView.answerARenameOffer(answer, to: offer, course: course)
                        },
                        renameCanNoLongerBeHalted: renameSwapHasBegun,
                        noticeAfterChange: { name, change in
                            return noticeAfterFolderChange(name, change: change, scope: .shared)
                        },
                        noticeAfterAdding: { name in
                            return await noticeAfterAddingAFolder(name, scope: .shared)
                        },
                        renameRun: renames.sharedFolders
                    )
                    // Which of those hold curriculum expectations, each with a
                    // coverage map of its own (#128) — offered, never decided
                    // for the teacher, and only when there is a choice.
                    if !offeredCurriculumFolders.isEmpty {
                        VStack(alignment: .leading, spacing: 4) {
                            MembershipToggleListView(
                                title: CurriculumFoldersOffer.label,
                                removalTrail: removalTrail(for: .curriculumFolders),
                                allItems: offeredCurriculumFolders,
                                members: curriculumFolderTicksBinding,
                                protection: curriculumFolderTickProtection
                            )
                            ExampleCaption(CurriculumFoldersOffer.caption)
                        }
                    }
                    howITeachRow
                    StringListEditorView(
                        title: "Shared files (all sections)",
                        removalTrail: removalTrail(for: .sharedFiles),
                        hidesMarkdownExtension: true,
                        items: $configuration.sharedFiles,
                        onRemove: { name in
                            fileWasRemoved(name, scope: .shared)
                        },
                        onAdd: { name in
                            fileWasAdded(name, scope: .shared)
                        }
                    )
                    StringListEditorView(
                        title: "Per-section folders",
                        removalTrail: removalTrail(for: .perSectionFolders),
                        items: $configuration.perSectionFolders,
                        onRemove: { name in
                            folderWasRemoved(name, scope: .perSection)
                        },
                        onAdd: { name in
                            folderWasAdded(name, scope: .perSection)
                        },
                        protection: { folder in
                            return perSectionFolderProtection(for: folder, marks: marks)
                        },
                        protectionWhenActedOn: perSectionFolderProtection,
                        renameProblem: { oldName, newName, finishing in
                            return folderRenameProblem(
                                oldName, to: newName, scope: .perSection, finishing: finishing
                            )
                        },
                        interruptedRenameTarget: { oldName in
                            return SpecialFolderRenamer.interruptedRenameTarget(
                                from: oldName, scope: .perSection,
                                courseDirectory: course.directoryURL,
                                sectionNumbers: course.configuration.sectionNumbers
                            )
                        },
                        onRename: renameFromTheSheet(scope: .perSection),
                        onRenamePutBackAnswer: { answer, offer in
                            return CourseSettingsView.answerARenameOffer(answer, to: offer, course: course)
                        },
                        renameCanNoLongerBeHalted: renameSwapHasBegun,
                        noticeAfterChange: { name, change in
                            return noticeAfterFolderChange(name, change: change, scope: .perSection)
                        },
                        noticeAfterAdding: { name in
                            return await noticeAfterAddingAFolder(name, scope: .perSection)
                        },
                        renameRun: renames.perSectionFolders
                    )
                    StringListEditorView(
                        title: "Per-section files",
                        removalTrail: removalTrail(for: .perSectionFiles),
                        hidesMarkdownExtension: true,
                        items: $configuration.perSectionFiles,
                        onRemove: { name in
                            fileWasRemoved(name, scope: .perSection)
                        },
                        onAdd: { name in
                            fileWasAdded(name, scope: .perSection)
                        },
                        protection: perSectionFileProtection
                    )
                    Text(SpecialNames.contentStructureTip)
                        .font(.callout)
                        .foregroundStyle(.secondary)
                } header: {
                    FormSectionHeader("Content Structure")
                }

                Section {
                    MembershipToggleListView(
                        title: GradedFolderWording.listTitle,
                        removalTrail: removalTrail(for: .marks),
                        allItems: marks.choices,
                        members: gradedFoldersBinding(offered: marks.choices),
                        protection: { folder in
                            return gradedFolderProtection(for: folder, marks: marks)
                        },
                        protectionWhenActedOn: gradedFolderProtection
                    )
                    Text(GradedFolderWording.caption)
                        .font(.callout)
                        .foregroundStyle(.secondary)
                    Button(SpecialFoldersHelpView.openedBy) {
                        isShowingFoldersHelp = true
                    }
                    .buttonStyle(.link)
                } header: {
                    FormSectionHeader("Marks")
                }

                Section {
                    SidebarVisibilityTableView(
                        allItems: configuration.allSidebarItems,
                        hidden: $configuration.hiddenItems,
                        expandable: $configuration.expandableItems
                    )
                } header: {
                    FormSectionHeader("Sidebar Visibility")
                }

                ForEach(course.sectionNumbers, id: \.self) { sectionNumber in
                    SectionSettingsView(
                        configuration: configuration,
                        sectionNumber: sectionNumber
                    )
                }
            }
            .formStyle(.grouped)

            Divider()

            if let saveNotice {
                HStack(alignment: .firstTextBaseline) {
                    Image(systemName: "info.circle")
                        .foregroundStyle(.secondary)
                        // Decorative: the sentence beside it says it all (#993, D20).
                        .accessibilityHidden(true)
                    VStack(alignment: .leading, spacing: 4) {
                        ForEach(saveNotice.sentences, id: \.self) { sentence in
                            Text(sentence)
                                .font(.callout)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                        // The preview this was about has stopped, or its
                        // window closed: say so rather than leave a button
                        // that does nothing (the review's L2).
                        if !saveNotice.sectionsToPreviewAgain.isEmpty
                            && sectionsStillPreviewed(offered: saveNotice.sectionsToPreviewAgain).isEmpty {
                            Text(SpecialNames.settingsPreviewAgainNothingOpen)
                                .font(.callout)
                                .foregroundStyle(.secondary)
                                .fixedSize(horizontal: false, vertical: true)
                                .accessibilityIdentifier("settingsPreviewAgainNothingOpen")
                        }
                    }
                    Spacer()
                    if !saveNotice.sectionsToPreviewAgain.isEmpty {
                        Button(SpecialNames.settingsSavedWhilePreviewingButton) {
                            previewAgain(sections: sectionsStillPreviewed(offered: saveNotice.sectionsToPreviewAgain))
                        }
                        .disabled(sectionsStillPreviewed(offered: saveNotice.sectionsToPreviewAgain).isEmpty)
                        .accessibilityIdentifier("settingsPreviewAgainButton")
                    }
                }
                .padding(.horizontal, 12)
                .padding(.top, 10)
                // A container element with its own identifier (#353): without `.contain`
                // SwiftUI applies an identifier on a stack to every element inside it,
                // and the inner identifiers (settingsPreviewAgainButton, settingsPreviewAgainNothingOpen) never reach the tree.
                .accessibilityElement(children: .contain)
                .accessibilityIdentifier("settingsSaveNotice")
            }

            HStack {
                // "Revert", not "Cancel": this is a settings form, not a
                // dialog — the button puts the values back the way the last
                // save left them. The FILE's values, not this copy's memory
                // of them: another window may have saved since (issue #265).
                Button("Revert") {
                    revertToFile()
                }
                .disabled(!revertIsEnabled)
                .accessibilityIdentifier("revertButton")

                Spacer()

                // The press-time problem wins when both exist; otherwise,
                // when there is something to save and a destination problem
                // holds it back, the reason is said HERE, beside the button
                // it explains (#373). It used to be said only under
                // Deploying, screens away from a section's settings.
                if let saveProblem {
                    StatusColour.blocking.sentence(saveProblem)
                        .font(.callout)
                    if settingsSession.canTryAgain {
                        Button(RestoreWholeCourseWording.tryAgainButton) {
                            tryARefusedChangeAgain()
                        }
                        .accessibilityIdentifier("settingsTryAgainButton")
                    }
                } else if course.isRenamingAFolder && course.configuration.hasUnsavedChanges {
                    // Save is disabled while a Rename folder of this course
                    // runs, in any window (#899 U4b): said beside it, as a
                    // destination problem is, in the menus' words (pm-5).
                    Text(CourseSettingsView.whySaveWaitsForTheRename(folderPath: course.workingFolderPath, courseCode: course.code))
                        .foregroundStyle(.secondary)
                        .font(.callout)
                        .accessibilityIdentifier("saveWaitsForTheRename")
                } else if course.isBeingRestored && course.configuration.hasUnsavedChanges {
                    // And while the course is being restored (#899 u7-23).
                    Text(CourseActivity.availableOnceTheCourseIsRestored)
                        .foregroundStyle(.secondary)
                        .font(.callout)
                        .accessibilityIdentifier("saveWaitsForTheRestore")
                } else if course.isRenamingItsUnitWord && course.configuration.hasUnsavedChanges {
                    // And while its Unit word is being renamed (#899 u7-19c).
                    Text(CourseActivity.availableOnceTheUnitWordIsRenamed)
                        .foregroundStyle(.secondary)
                        .font(.callout)
                        .accessibilityIdentifier("saveWaitsForTheUnitWordRename")
                } else if saveIsHeldBack, let holdingProblem {
                    // It stops Save, so the stopping red and its symbol (#994).
                    StatusColour.blocking.sentence(CourseSettingsWording.saveHeldBack(reason: holdingProblem.sentence))
                        .font(.callout)
                        .fixedSize(horizontal: false, vertical: true)
                        .accessibilityIdentifier("saveHeldBackReason")
                }
                if didJustSave {
                    Text(CourseSettingsView.savedConfirmation)
                        .foregroundStyle(.secondary)
                        .font(.callout)
                        .accessibilityIdentifier("savedConfirmation")
                }

                saveButton
                    .greyedWithASpinner(whileWaiting: saveWait.isWaiting)
            }
            .padding(12)
        }
        .environment(\.settingsAutosave, settingsSession.autosave(for: course))
        // The ONE place a change is noticed (#986): every control's binding
        // ends in these values. One action changes them in one go, however
        // many settings it touches. It looks once as it appears, too: the
        // settings may have changed while Planning was shown.
        .onChange(of: NSDictionary(dictionary: course.configuration.values), initial: true) {
            settingsSession.autosave(for: course).valuesChanged()
        }
        .alert(
            CourseSettingsWording.couldNotBeSavedTitle(course: course.displayCode),
            isPresented: Bindable(settingsSession).couldNotBeSaved
        ) {
            Button("OK") {}
        } message: {
            Text(CourseSettingsWording.couldNotBeSavedMessage)
        }
        .settingPutBackAlert(offer: Bindable(settingsSession).putBackOffer) { answer, shown in
            if answer == .notNow {
                ActivityTrail.note(.settingsCouldNotBeSaved, SettingStopTrail.notNow(setting: shown.setting, course: course.code))
            }
            if answer == .putItBack, let refused = putBackKeepingWhatIsTyped(shown) {
                saveProblem = refused
            }
        }
        .sheet(isPresented: $isShowingFoldersHelp) {
            SpecialFoldersHelpView(course: course)
        }
        .sheet(isPresented: $isRenamingUnitWord) {
            UnitWordRenameSheet(course: course) { sentence in
                unitWordNotice = sentence
            }
        }
        .navigationTitle(course.displayCode)
        // Course ▸ Save Course Settings ⌘S and Revert Course Settings (#457).
        // ⌘S lived on the Save button until then — a shortcut hung on a
        // button is one nobody discovers, and the menu item is where macOS
        // advertises it. Same predicates as the buttons, same actions.
        .focusedSceneValue(\.courseSettingsMenu, CourseSettingsCommands(
            maySave: saveIsEnabled,
            mayRevert: revertIsEnabled,
            perform: performSettingsMenuItem
        ))
        // Open in Obsidian is in the course page's toolbar
        // (`CourseDetailView`), so it is there on both tabs (#708).
        .navigationSubtitle(course.configuration.courseName)
        // The page going away (Settings left for Planning, the course
        // closed or switched, the window closed) halts a rename that only
        // plans (#899 U4b2-8, review 1's M1). Here, on the page, which is
        // not drawn lazily, never on a list inside the grouped form.
        .onDisappear {
            renames.pageIsGoingAway()
        }
        .onAppear {
            // The file may have moved on since this window read it: a build
            // adds folders it discovers, and another window on the same
            // folder may have saved. Never over unsaved edits (issue #265).
            course.configuration.reloadIfNothingUnsaved(url: course.configFileURL)
        }
        .task {
            // Start the How I Teach Page… makes a step on the main actor:
            // the list is read off it while the settings are open (#899,
            // ruling 8 on U1's third round; the first review of U3a, LOW 6).
            await JournaledStep.readTheListAhead(forWorkingFolderAt: course.workingFolderURL)
        }
        .onChange(of: controlActiveState) { oldState, newState in
            if newState == .key {
                marksWalkGeneration += 1
            }
        }
        .onChange(of: saveIsHeldBack) { wasHeldBack, isHeldBack in
            noteHeldBackIfNew(wasHeldBack: wasHeldBack, isHeldBack: isHeldBack)
        }
    }

    // MARK: - Computed properties

    /// The session this form reads and writes: the page's, or its own.
    var settingsSession: CourseSettingsSession {
        return session ?? ownSession
    }

    /// What the last unit-word rename did, shown under the row until the
    /// sheet is opened again.
    var unitWordNotice: String? {
        get { return settingsSession.unitWordNotice }
        nonmutating set { settingsSession.unitWordNotice = newValue }
    }

    var saveProblem: String? {
        get { return settingsSession.saveProblem }
        nonmutating set { settingsSession.saveProblem = newValue }
    }

    /// Why the How I Teach page could not be made, shown under its row until
    /// the next press (#329).
    var howITeachProblem: String? {
        get { return settingsSession.howITeachProblem }
        nonmutating set { settingsSession.howITeachProblem = newValue }
    }

    var didJustSave: Bool {
        get { return settingsSession.didJustSave }
        nonmutating set { settingsSession.didJustSave = newValue }
    }

    /// What the last Save could not reach (issue #265); see the session.
    var saveNotice: SettingsSaveNotice? {
        get { return settingsSession.saveNotice }
        nonmutating set { settingsSession.saveNotice = newValue }
    }

    /// The offer to put back a write that stopped part way; see the session.
    var putBackOffer: SettingPutBackOffer? {
        get { return settingsSession.putBackOffer }
        nonmutating set { settingsSession.putBackOffer = newValue }
    }

    /// Whether `settings save held back` has been written on this visit to
    /// the course; see the session.
    var heldBackWasNoted: Bool {
        get { return settingsSession.heldBackWasNoted }
        nonmutating set { settingsSession.heldBackWasNoted = newValue }
    }

    /// The course's How I Teach page, in Obsidian (#329): "Open" when the
    /// course has one, "Create and Open" when it has none — the page is then
    /// made with its settings and nothing else, never a starter text
    /// (`HowITeachPage.startOrFindOffTheMainActor`). Shown for every course this form is
    /// drawn for; a course kept for reference never reaches this form.
    /// Whether the page is there is read on every drawing, and the drawing
    /// is redone when the window becomes key (`marksWalkGeneration`), so a
    /// page made or deleted in Obsidian meanwhile is noticed.
    var howITeachRow: some View {
        let pageExists: Bool = HowITeachPage.existingURL(for: course) != nil
        return VStack(alignment: .leading, spacing: 4) {
            LabeledContent(HowITeachButtonWording.rowLabel) {
                Button(pageExists ? HowITeachButtonWording.openButton : HowITeachButtonWording.createButton) {
                    howITeachWait.start {
                        await openOrStartHowITeachPage()
                    }
                }
                .disabled(!FolderActions.obsidianIsInstalled || howITeachWait.isWaiting)
                .help("Edit this course's pages in Obsidian")
                .accessibilityIdentifier("howITeachButton")
                // Greyed with the small spinner while the new page waits
                // for the Undo list (#899 mac-c, u7-11b's wait in sight).
                .greyedWithASpinner(whileWaiting: howITeachWait.isWaiting)
            }
            ExampleCaption(HowITeachButtonWording.caption)
                .accessibilityIdentifier("howITeachCaption")
            if let howITeachProblem {
                StatusColour.blocking.sentence(howITeachProblem)
                    .font(.caption)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("howITeachProblem")
            }
        }
    }

    /// Save, wearing the accent colour ONLY when it can be pressed (#364).
    /// v1.4.0's dark marketing picture showed a disabled accent Save —
    /// (17,70,126) against Revert's disabled (38,38,38) — and it read as
    /// enabled to everyone who looked. Otherwise it is a plain bordered
    /// button: Revert's own look, the system's disabled button in both
    /// appearances. ONE predicate decides both the look and the state, so
    /// they cannot disagree.
    @ViewBuilder
    var saveButton: some View {
        // Off the accent while a Save waits for the Undo list (#899
        // u7-11b-2): greyed, it must look greyed (#364).
        if !saveWait.isWaiting && SaveEnablement.saveWearsTheAccent(
            hasUnsavedChanges: course.configuration.hasUnsavedChanges, holdingProblem: holdingProblem
        ) {
            Button("Save") {
                save()
            }
            .buttonStyle(.borderedProminent)
            .disabled(!saveIsEnabled)
            .accessibilityIdentifier("saveButton")
        } else {
            Button("Save") {
                save()
            }
            .buttonStyle(.bordered)
            .disabled(!saveIsEnabled)
            .accessibilityIdentifier("saveButton")
        }
    }

    /// Nothing holds a change back any more (#986): a destination with
    /// something missing is written like any other choice, and Deploying says
    /// what is missing beside the control.
    var holdingProblem: SaveEnablement.DestinationProblem? {
        return nil
    }

    var saveIsEnabled: Bool {
        // Not while a Rename folder is under way (#899 U4b): the rename's
        // step changes the settings file, and a Save between its plan and
        // its swap would be refused or would race it. Nor while the course
        // is being restored (#899 u7-23), which replaces that file.
        if course.isRenamingAFolder || course.isBeingRestored {
            return false
        }
        // Nor while its Unit word is being renamed (#899 u7-19c), whose
        // step rewrites that file too.
        if course.isRenamingItsUnitWord {
            return false
        }
        // Nor for the moment an Undo is moving the course (#899 u7-12b).
        if course.isBeingUndone {
            return false
        }
        // Nor while this Save waits for the Undo list (#899 u7-11b-2): a
        // second press, or ⌘S, does nothing.
        if saveWait.isWaiting {
            return false
        }
        return SaveEnablement.saveIsEnabled(
            hasUnsavedChanges: course.configuration.hasUnsavedChanges, holdingProblem: holdingProblem
        )
    }

    /// Revert, greyed too while a Save waits for the Undo list (#899
    /// u7-11b-2): as when the window waited, nothing can be put back
    /// between the press and the save, which then reads the file again.
    var revertIsEnabled: Bool {
        if saveWait.isWaiting {
            return false
        }
        return SaveEnablement.revertIsEnabled(hasUnsavedChanges: course.configuration.hasUnsavedChanges)
    }

    var saveIsHeldBack: Bool {
        return SaveEnablement.saveIsHeldBack(
            hasUnsavedChanges: course.configuration.hasUnsavedChanges, holdingProblem: holdingProblem
        )
    }

    /// Every folder that could hold work counting for marks.
    ///
    /// Not just the top-level lists. The build matches a graded folder at ANY
    /// DEPTH, so a course with `Portfolios/Tasks` has assessed work that the
    /// declared lists never mention — and a control that showed only the
    /// top-level folders would have let a teacher's first tick freeze a pool
    /// that silently dropped it. That is the same silent mark-loss that made
    /// seeding every course with ["Tasks"] unsafe, arriving through the
    /// interface instead.
    ///
    /// The rule itself is `GradedFolderChoices`, so that the walk — its depth
    /// cap, its skip list, its order and the folders a teacher has REMOVED —
    /// can be run against the contract's own cases instead of living in a view
    /// nothing tests.
    var gradedFolderChoices: [String] {
        return GradedFolderChoices.choices(
            for: course.configuration, courseDirectory: course.directoryURL
        )
    }

    /// The "Curriculum folders" checkboxes (#128), shown only when the course
    /// has two or more folders to choose between.
    var offeredCurriculumFolders: [String] {
        return CurriculumFoldersOffer.offered(
            folders: course.configuration.sharedFolders,
            declared: course.configuration.curriculumFolders
        )
    }

    /// Ticked: the folders the build maps, read from the disk, or — while none
    /// holds a page — the ones the course declares.
    var tickedCurriculumFolders: [String] {
        let declared: [String] = course.configuration.curriculumFolders
        let mapped: [String] = CurriculumFolderRule.mappedFolders(
            declared: declared,
            in: course.configuration.sharedFolders,
            withPages: CurriculumFolderRule.foldersWithPages(for: course),
            withLetterFirstPages: CurriculumFolderRule.foldersWithLetterFirstPages(for: course)
        )
        return CurriculumFoldersOffer.ticked(
            folders: course.configuration.sharedFolders, declared: declared, mapped: mapped
        )
    }

    /// A tick or an untick, written as `curriculum_folders` — the folders
    /// already ticked first, so the primary folder stays primary.
    var curriculumFolderTicksBinding: Binding<[String]> {
        return Binding(
            get: {
                return tickedCurriculumFolders
            },
            set: { newValue in
                let current: [String] = tickedCurriculumFolders
                for folder in newValue where !current.contains(folder) {
                    course.configuration.curriculumFolders = CurriculumFoldersOffer.ticking(
                        folder, ticked: current, folders: course.configuration.sharedFolders
                    )
                    return
                }
                for folder in current where !newValue.contains(folder) {
                    if let written = CurriculumFoldersOffer.unticking(folder, ticked: current) {
                        course.configuration.curriculumFolders = written
                    }
                    return
                }
            }
        )
    }

    func curriculumFolderTickProtection(for folder: String) -> ItemProtection {
        if CurriculumFoldersOffer.canUntick(folder, ticked: tickedCurriculumFolders) {
            return .ordinary
        }
        return .blocked(reason: CurriculumFoldersOffer.lastStaysTicked)
    }

    /// The pool, shown as ticks.
    ///
    /// When the course has never been asked (`gradedFolders` is nil), the
    /// folders the build currently counts are shown ticked — the historical
    /// rule, any folder whose name mentions tasks — so what a teacher sees is
    /// what is actually happening rather than a blank list. Nothing is written
    /// until they change something, and the moment they do, the answer becomes
    /// explicit and the historical rule stops applying to this course.
    ///
    /// Which is why the derived list must be as complete as it can afford to
    /// be: the first tick freezes it, so anything the build counts today and
    /// this list omits loses its marks without a word.
    var gradedFoldersBinding: Binding<[String]> {
        return gradedFoldersBinding(offered: nil)
    }

    /// The same, inferring a never-asked course's pool from `offered` — the
    /// list the page was drawn with — rather than walking the course folder
    /// again. Nil walks, as the property above does.
    func gradedFoldersBinding(offered: [String]?) -> Binding<[String]> {
        return Binding(
            get: {
                if let chosen = course.configuration.gradedFolders {
                    return chosen
                }
                // The offered list is already de-duplicated by exact name, so
                // asking the shared rule — which de-duplicates too — gives the
                // answer the hand-written loop here gave.
                if let offered {
                    return GradedFolderRule.inferredPool(from: offered)
                }
                return GradedFolderRule.inferredPool(from: gradedFolderChoices)
            },
            set: { newValue in
                course.configuration.gradedFolders = newValue
            }
        )
    }

    // MARK: - Functions

    /// Opens the course's How I Teach page, making an empty one first when
    /// there is none (#329).
    func openOrStartHowITeachPage() async {
        howITeachProblem = nil
        do {
            let page: (url: URL, created: Bool) = try await HowITeachPage.startOrFindOffTheMainActor(for: course)
            // Through the route's question (#995): a course Obsidian has never
            // seen is added only once the teacher agrees to close Obsidian.
            workspace?.openHowITeachPageInObsidian(page.url, course: course)
            if page.created {
                marksWalkGeneration += 1
            }
        } catch {
            howITeachProblem = HowITeachButtonWording.couldNotCreate(reason: error.localizedDescription)
        }
    }

    /// What a blocked removal in one of this course's lists leaves on the
    /// trail: the course, by its code (#171).
    func removalTrail(for list: RemovalTrail.List) -> RemovalTrail {
        return RemovalTrail.inCourseSettings(courseCode: course.code, list: list)
    }

    /// Writes `settings save held back` on the change into the held-back
    /// state, once per visit (#373): the one state in which the form
    /// changes and no act follows, so without it a "Save would not light
    /// up" report finds nothing on the trail.
    func noteHeldBackIfNew(wasHeldBack: Bool, isHeldBack: Bool) {
        guard SaveEnablement.shouldNoteHeldBack(
            wasHeldBack: wasHeldBack, isHeldBack: isHeldBack, alreadyNoted: heldBackWasNoted
        ) else {
            return
        }
        guard let holdingProblem else {
            return
        }
        heldBackWasNoted = true
        ActivityTrail.note(
            .settingsSaveHeldBack,
            SaveEnablement.heldBackTrailLine(courseCode: course.code, check: holdingProblem.check)
        )
    }

    /// Save, greyed with a spinner beside it, from the press until the
    /// settings are saved (#899 u7-11b-2, Round 19 number 2): the page's
    /// own, shared with the Planning tab's Save.
    var saveWait: ButtonWaitsForTheList {
        return settingsSession.saveWait
    }

    /// Save's press: the save runs while Save is greyed with a spinner
    /// beside it, its step made off the main actor (#899 u7-11b-2); a press
    /// while one waits does nothing.
    /// `afterwards` runs once the Save has ended, saved or not.
    func save(afterwards: @escaping @MainActor () -> Void = {}) {
        saveWait.start {
            await settingsSession.autosave(for: course).untilEverythingIsWritten()
            await saveNow()
            afterwards()
        }
    }

    func saveNow() async {
        if course.isRenamingAFolder {
            // Every control that saves is disabled meanwhile, in every
            // window; this is the same rule for any path that reaches here
            // anyway, said beside Save.
            saveProblem = CourseActivity.folderRenameIsUnderWay(course: course.displayCode)
            return
        }
        if case .failed(let error) = await writeSettings(only: nil) {
            if case .refused? = error as? JournaledStepError {
                saveProblem = "Could not save: " + JournaledStepError.notMade.localizedDescription
            } else {
                saveProblem = "Could not save: \(error.localizedDescription)"
            }
            ActivityTrail.note(.settingsCouldNotBeSaved, "could not save the settings for " + course.code + " — " + error.localizedDescription)
        }
    }

    /// Try Again, beside the sentence for a change refused because another
    /// was under way.
    func tryARefusedChangeAgain() {
        saveProblem = nil
        settingsSession.canTryAgain = false
        settingsSession.autosave(for: course).writeWhatWasNotKept()
    }

    /// Writes one finished change as one step (#986), for the autosave,
    /// which decides when, tries a failure again and says so if it must.
    func writeAFinishedChange(_ change: SettingsAutosave.Change) async -> SettingsAutosave.Outcome {
        let saved: [String: Any] = course.configuration.savedValues
        if change.folders.isEmpty && NSDictionary(dictionary: change.applied(to: saved)).isEqual(to: saved) {
            // The file was read again, or a change was taken back before it
            // was written: nothing to write, no step, no trail line.
            return .done
        }
        let outcome: SettingsAutosave.Outcome = await writeSettings(only: change)
        if case .failed(let error) = outcome {
            for folder in change.folders {
                folder.problem = error
            }
        }
        return outcome
    }

    /// Writes this copy's settings, or only one change to them, as ONE step,
    /// with the notice and the trail line for what was written. What it
    /// could not do and has not said itself is `.failed`.
    func writeSettings(only change: SettingsAutosave.Change?) async -> SettingsAutosave.Outcome {
        saveProblem = nil
        settingsSession.canTryAgain = false
        // The file's bytes before this Save: which settings a Save that
        // cannot finish would put back, and what they held (#899).
        let bytesBefore: Data? = try? Data(contentsOf: course.configFileURL)
        do {
            // What the file hid BEFORE this Save, for the trail — read from
            // the file, not this copy, because the file is what the site was
            // built from.
            var hiddenBefore: [String] = []
            let onDisk: CourseConfiguration? = try? CourseConfiguration(contentsOf: course.configFileURL)
            if let onDisk {
                hiddenBefore = onDisk.hiddenItems
            }
            // ONE step on the list, whatever it changes: one `editJSON` per
            // setting it changes (#899 U4a). Revert writes nothing.
            // What the Save reports is read while the copy is the file as
            // saved (#899 u7-11b-3): an edit typed while it waited is kept
            // in the form, unsaved, and never called saved.
            var hiddenAfter: [String] = []
            var printingAfter: SettingsSaveNotice.PrintingSnapshot? = nil
            var scheduledDeploysAtSave: [SettingsSaveNotice.ScheduledDeployAtSave] = []
            // A folder added is made in the same step as its name reaches
            // the list, and the step is Add Folder's (#986).
            let addedFolders: [SettingsAutosave.AddedFolder] = change?.folders ?? []
            var foldersMade: [FolderScaffold.Outcome] = []
            let result: CourseConfiguration.WriteResult = try await course.configuration.writeAsOneStepOffTheMainActor(
                to: course.configFileURL,
                madeBy: UndoStepMaker.sheet(addedFolders.isEmpty ? "saveCourseSettings" : "addFolder"),
                only: change,
                planningAlso: { (step: JournaledStep) in
                    foldersMade = []
                    for folder in addedFolders {
                        foldersMade.append(planFoldersOnDisk(
                            named: folder.name, scope: folder.scope, created: SectionAdder.timestamp(), into: step
                        ))
                    }
                },
                whileTheFileIsShown: {
                    hiddenAfter = course.configuration.hiddenItems
                    printingAfter = SettingsSaveNotice.PrintingSnapshot(course.configuration)
                    scheduledDeploysAtSave = SettingsSaveNotice.scheduledDeploysAtSave(
                        before: onDisk,
                        saved: course,
                        scheduled: SettingsSaveNotice.scheduledDeploysStillToCome(
                            courseCode: course.code, workingFolder: URL(fileURLWithPath: workingFolderPath)
                        ),
                        cloudflareAccountID: AppSettings.shared.cloudflareAccountID
                    )
                }
            )
            for (index, folder) in addedFolders.enumerated() {
                folder.made = foldersMade[index]
                noteFoldersMade(folder.name, scope: folder.scope, outcome: foldersMade[index])
            }
            if change != nil && result.settingsWritten.isEmpty {
                return .done
            }
            let notice: SettingsSaveNotice? = SettingsSaveNotice.afterSave(
                folderPath: workingFolderPath,
                courseCode: course.code,
                previewLeases: PreviewLeases.active,
                publishes: CourseActivity.activePublishes,
                replacedChangesFromElsewhere: result.replacedChangesFromElsewhere,
                scheduledDeploys: scheduledDeploysAtSave
            )
            saveNotice = SettingsSaveNotice.showing(
                notice, after: saveNotice,
                stillToCome: SettingsSaveNotice.scheduledDeploysStillToCome(
                    courseCode: course.code, workingFolder: URL(fileURLWithPath: workingFolderPath)
                )
            )
            var printingBefore: SettingsSaveNotice.PrintingSnapshot? = nil
            if let onDisk {
                printingBefore = SettingsSaveNotice.PrintingSnapshot(onDisk)
            }
            ActivityTrail.note(.settingsSaved, SettingsSaveNotice.trailLine(
                courseCode: course.code,
                hiddenBefore: hiddenBefore,
                hiddenAfter: hiddenAfter,
                result: result,
                notice: notice,
                printingBefore: printingBefore,
                printingAfter: printingAfter
            ))
            if change == nil {
                didJustSave = true
                Task {
                    try? await Task.sleep(for: .seconds(3))
                    didJustSave = false
                }
            }
            return .done
        } catch JournaledStepError.couldNotFinish(let seq, _) {
            // Stopped part way and could not be finished at once: offered
            // to be put back, never a sentence naming the file (#899).
            // Only what this write asked for: what is half typed, or waits
            // its turn, is no part of the offer (#986).
            putBackOffer = CourseSettingsView.putBackOffer(
                seq: seq, before: bytesBefore ?? Data(),
                wanted: change?.applied(to: course.configuration.savedValues) ?? course.configuration.values
            )
            ActivityTrail.note(.settingsCouldNotBeSaved, "could not save the settings for " + course.code + " — stopped part way, offered to put back")
            return .stoppedPartWay
        } catch {
            // A refusal never names the file to a teacher (#899, the
            // settings sweep's LOW A2): it is the course's settings file
            // every time, and the trail keeps the full sentence. Refused
            // because the list was held by another change: Round 27's
            // sentence (#899 u7-24), told by type.
            if RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
                saveProblem = RefusedForAnotherChange.said(RefusedForAnotherChange.saveCourseSettings(
                    course: course.displayCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
                ))
                settingsSession.canTryAgain = true
                ActivityTrail.note(.settingsCouldNotBeSaved, "could not save the settings for " + course.code + " — " + error.localizedDescription)
                return .refused
            }
            return .failed(error)
        }
    }

    /// Why the Unit word's "Rename…" is greyed, or nil when it is not
    /// (#899 u7-24, Round 23 number 4): while the course, or a folder in
    /// it, is being renamed, the rename's line; while it is being restored,
    /// the restore's; the other controls' words.
    static func whyTheUnitWordRenameWaits(course: Course) -> String? {
        if course.isRenamingAFolder {
            return whySaveWaitsForTheRename(folderPath: course.workingFolderPath, courseCode: course.code)
        }
        if course.isBeingRestored {
            return CourseActivity.availableOnceTheCourseIsRestored
        }
        return nil
    }

    /// The reason line under the Unit word's "Rename…", read where it renders.
    var unitWordRenameWaits: String? {
        return CourseSettingsView.whyTheUnitWordRenameWaits(course: course)
    }

    /// The line beside the greyed Save while a rename holds the course: the
    /// course's own line while the course itself is being renamed, the
    /// folder's otherwise, by the rule the menus use (#899 pm-5;
    /// Russell, 2026-12-12, round 6 Q4: "the same words everywhere").
    static func whySaveWaitsForTheRename(folderPath: String, courseCode: String) -> String {
        let renamingTheCourse: Bool = CourseActivity.courseRenameTarget(folderPath: folderPath, courseCode: courseCode) != nil
        return SidebarView.renameMenuReason(renamingTheCourse: renamingTheCourse)
    }

    /// The offer for a Save that stopped part way: one setting by its own
    /// name and old value when exactly one changed and it is named in
    /// `CourseConfiguration.settingsNamedOneAtATime` with a value a teacher can read; otherwise
    /// the course settings, put back as they were.
    static func putBackOffer(seq: Int, before: Data, wanted: [String: Any]) -> SettingPutBackOffer {
        let together: SettingPutBackOffer = SettingPutBackOffer(seq: seq, setting: "course settings", valueBefore: nil)
        guard let found = CourseConfiguration.memberChanges(from: before, to: wanted),
              found.changes.count == 1,
              let key = found.changes[0].keyPath.first,
              let name = CourseConfiguration.settingsNamedOneAtATime[key],
              case .string(let text)? = found.changes[0].before else {
            return together
        }
        let shown: String = CourseConfiguration.oldValueAsTheAlertSaysIt(key: key, text)
        if shown.isEmpty {
            return together
        }
        return SettingPutBackOffer(seq: seq, setting: name, valueBefore: shown)
    }

    /// Put It Back for a Save: the old values written back through the door
    /// as recovery would, the step closed, the settings in memory read from
    /// the file again; the save's own failure sentence, with no file name,
    /// when that fails too.
    static func putBack(_ offer: SettingPutBackOffer, course: Course) -> String? {
        let verdict: UndoPutBackVerdict = UndoStoppedStep.putBackAtOnce(
            seq: offer.seq, inWorkingFolderAt: course.workingFolderURL
        )
        try? course.configuration.replaceWithTheFile(url: course.configFileURL)
        ActivityTrail.note(
            .settingsCouldNotBeSaved,
            SettingStopTrail.putItBack(setting: offer.setting, course: course.code, verdict: verdict)
        )
        if verdict == .putBack {
            return nil
        }
        return "Could not save: " + JournaledStepError.notMade.localizedDescription
    }

    /// Put It Back, with what is being typed left in its field (#986).
    func putBackKeepingWhatIsTyped(_ offer: SettingPutBackOffer) -> String? {
        let autosave: SettingsAutosave = settingsSession.autosave(for: course)
        let keysNotWritten: Set<String> = autosave.keysNotWritten
        let onScreen: [String: Any] = course.configuration.values
        let refused: String? = CourseSettingsView.putBack(offer, course: course)
        for key in keysNotWritten {
            course.configuration.values[key] = onScreen[key]
        }
        if refused == nil {
            // What was finished behind the write that stopped (#986).
            autosave.writeWhatWasNotKept()
        }
        return refused
    }

    /// The answer to a rename's alert (#899, the settings sweep's MEDIUM),
    /// on the offer the alert showed. Put It Back writes the folder's old
    /// name back as recovery would and closes the step; when that fails
    /// too, the rename's existing sentence for a step it could not put all
    /// back (`renameFolderStoppedPartWay`), with no file name. Not Now
    /// leaves the step to the next launch's recovery. Each leaves its line.
    static func answerARenameOffer(
        _ answer: SettingPutBackAnswer, to offer: SettingPutBackOffer, course: Course
    ) -> String? {
        let setting: String = "folder name " + (offer.valueBefore ?? "")
        switch answer {
        case .notNow:
            ActivityTrail.note(.folderRenamed, SettingStopTrail.notNow(setting: setting, course: course.code))
            return nil
        case .putItBack:
            let verdict: UndoPutBackVerdict = UndoStoppedStep.putBackAtOnce(
                seq: offer.seq, inWorkingFolderAt: course.workingFolderURL
            )
            try? course.configuration.replaceWithTheFile(url: course.configFileURL)
            ActivityTrail.note(
                .folderRenamed,
                SettingStopTrail.putItBack(setting: setting, course: course.code, verdict: verdict)
            )
            if verdict == .putBack {
                return nil
            }
            return SpecialFolderRenamer.stoppedPartWay(
                renaming: offer.valueBefore ?? "", said: JournaledStepError.notMade.localizedDescription
            )
        }
    }

    /// The working folder this course lives in — the folder a preview's
    /// lease and a publish's record name.
    var workingFolderPath: String {
        return course.directoryURL
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .path
    }

    /// Of `offered`, the sections whose preview Preview Again can still reach.
    /// Reads `PreviewLeases.active`, which is observable, so this view is
    /// drawn again when a preview stops or its window closes.
    func sectionsStillPreviewed(offered: [Int]) -> [Int] {
        let folderPath: String = workingFolderPath
        let courseCode: String = course.code
        return SettingsSaveNotice.sectionsStillPreviewed(
            offered: offered,
            folderPath: folderPath,
            courseCode: courseCode,
            previewLeases: PreviewLeases.active,
            previewIsRunning: { section in
                guard let controller = SectionWindowControllers.shared.controller(
                    folderPath: folderPath, courseCode: courseCode, sectionNumber: section
                ) else {
                    return nil
                }
                return controller.isPreviewRunning()
            }
        )
    }

    /// Builds each open preview of this course again, so it shows what was
    /// just saved. The preview belongs to the section's own view — in another
    /// window, since leaving a section for its course's settings stops that
    /// section's preview — so this goes through the same registered controls
    /// the assistant uses, which stop and start it the way its own button
    /// does. A section whose preview has since stopped is left alone.
    func previewAgain(sections: [Int]) {
        // The preview sentence is answered; a sentence about the Save itself
        // (another window's sidebar change replaced) stays to be read.
        saveNotice = saveNotice?.withoutPreviewAgain()
        let folderPath: String = workingFolderPath
        let courseCode: String = course.code
        Task { @MainActor in
            var rebuilt: [String] = []
            for section in sections {
                guard let controller = SectionWindowControllers.shared.controller(
                    folderPath: folderPath, courseCode: courseCode, sectionNumber: section
                ) else {
                    continue
                }
                if controller.previewState() == .notRunning {
                    continue
                }
                await controller.stopPreview()
                controller.startPreview()
                rebuilt.append(String(section))
            }
            if !rebuilt.isEmpty {
                ActivityTrail.note(
                    .previewAgainAfterSettingsSaved,
                    "previewed " + courseCode + " again after saving its settings (section "
                        + rebuilt.joined(separator: ", ") + ")"
                )
            } else {
                // The button is disabled when nothing is reachable, so this
                // is the instant between drawing it and pressing it — rare,
                // and still worth a line rather than silence.
                ActivityTrail.note(
                    .previewAgainAfterSettingsSaved,
                    "pressed Preview Again for " + courseCode + ", but no preview of it was open any more"
                )
            }
        }
    }

    /// A folder removed from the course leaves the marks pool as well — with
    /// the two exceptions `contracts/shared-rules.json` →
    /// `gradedFolders.removingAFolder` pins, both of which exist to stop a
    /// removal quietly taking marks OFF the coverage map. The rule is
    /// `MarksPoolRemoval.poolAfterRemoving`, which the marks floor asks too,
    /// so the removal and the floor cannot disagree about what a removal
    /// leaves in the pool (issue #152).
    ///
    /// Called after the name has already left its list and been written into
    /// `excluded_items`, which is what makes `gradedFolderChoices` — walked
    /// again HERE, not the drawing's snapshot — the right question to ask.
    /// That order is `folderWasRemoved`'s, and issue #183's must-fails pin it.
    func dropFromMarksPool(_ name: String) {
        let current: [String]? = course.configuration.gradedFolders
        let remaining: [String]? = MarksPoolRemoval.poolAfterRemoving(
            name, from: current, choicesAfter: gradedFolderChoices
        )
        if remaining != current {
            course.configuration.gradedFolders = remaining
        }
    }

    // MARK: - Adding and removing folders and files

    /// What removing a name from one of the Content Structure lists does
    /// beyond taking it out of the list: records it in `excluded_items`, so
    /// the build stops publishing it, and takes it out of the marks pool.
    ///
    /// Named methods rather than closures written at the call site so that a
    /// test can run exactly what the list runs — the goldens for issue #266
    /// drive these, and a closure in `body` cannot be reached from a test.
    ///
    /// **The trail line is written HERE, on the click, saved or not** —
    /// Russell's decision of 2026-09-06
    /// (overnight/issues/09-item-excluded-trail-on-click.md), confirmed for
    /// issue #152 after a first build recorded at the write instead. The
    /// attempt must leave a trace even if the teacher crashes before saving;
    /// a Revert that takes it back writes `exclusions reverted`
    /// (`revertToFile()`). `contracts/shared-rules.json` →
    /// `excludedItems.recordedOnClick`.
    func folderWasRemoved(_ name: String, scope: FolderScope) {
        course.configuration.exclude(name, inScope: scope.exclusionKey)
        dropFromMarksPool(name)
        ActivityTrail.note(.itemExcluded, "excluded " + trailWord(for: scope) + " folder " + name + " in " + course.code)
    }

    /// A folder name added back to a list is taken out of `excluded_items`,
    /// and its folder is made in the step that writes the name (#986).
    func folderWasAdded(_ name: String, scope: FolderScope) {
        settingsSession.autosave(for: course).folderWasAdded(name, scope: scope)
        if course.configuration.reinclude(name, inScope: scope.exclusionKey) {
            ActivityTrail.note(.itemReincluded, "re-included " + trailWord(for: scope) + " folder " + name + " in " + course.code)
        }
    }

    /// The file twin of `folderWasRemoved`: a file is never in the marks pool.
    func fileWasRemoved(_ name: String, scope: FolderScope) {
        course.configuration.exclude(name, inScope: scope.exclusionKey)
        ActivityTrail.note(.itemExcluded, "excluded " + trailWord(for: scope) + " file " + name + " in " + course.code)
    }

    /// The file twin of `folderWasAdded`.
    func fileWasAdded(_ name: String, scope: FolderScope) {
        if course.configuration.reinclude(name, inScope: scope.exclusionKey) {
            ActivityTrail.note(.itemReincluded, "re-included " + trailWord(for: scope) + " file " + name + " in " + course.code)
        }
    }

    /// How the trail names a scope: "shared" or "per-section".
    func trailWord(for scope: FolderScope) -> String {
        switch scope {
        case .shared:
            return "shared"
        case .perSection:
            return "per-section"
        }
    }

    /// Course ▸ Save Course Settings and Revert Course Settings, each asking
    /// its button's own predicate again at the click.
    func performSettingsMenuItem(_ item: SubjectMenuRules.Item) {
        switch item {
        case .saveCourseSettings:
            if saveIsEnabled {
                save()
            }
        case .revertCourseSettings:
            if revertIsEnabled {
                revertToFile()
            }
        default:
            break
        }
    }

    /// What the Revert button does: puts the form back to the FILE (issue
    /// #265), and — when that took back exclusion changes whose click lines
    /// are already on the trail — says so, with how many (issue #152).
    ///
    /// Counted against what THIS copy last read or wrote, never against the
    /// file: a Revert discards exactly this copy's unsaved changes, and an
    /// exclusion another window saved meanwhile is not one of them. Counting
    /// against the file reported "reverted 1 unsaved exclusion change" for
    /// a removal this window never made (#152's implementation review, M1).
    func revertToFile() {
        let sharedUnsaved: Int = CourseSettingsView.namesThatDiffer(
            course.configuration.excludedItems(forScope: FolderScope.shared.exclusionKey),
            course.configuration.savedExcludedItems(forScope: FolderScope.shared.exclusionKey)
        )
        let perSectionUnsaved: Int = CourseSettingsView.namesThatDiffer(
            course.configuration.excludedItems(forScope: FolderScope.perSection.exclusionKey),
            course.configuration.savedExcludedItems(forScope: FolderScope.perSection.exclusionKey)
        )
        do {
            try course.configuration.revertToFile(at: course.configFileURL)
        } catch {
            return
        }
        let takenBack: Int = sharedUnsaved + perSectionUnsaved
        if takenBack > 0 {
            var noun: String = " unsaved exclusion changes"
            if takenBack == 1 {
                noun = " unsaved exclusion change"
            }
            ActivityTrail.note(
                .exclusionsReverted,
                "reverted " + String(takenBack) + noun + " in " + course.code
            )
        }
    }

    /// How many names are in one list and not the other, either way round.
    static func namesThatDiffer(_ first: [String], _ second: [String]) -> Int {
        var count: Int = 0
        for name in first {
            if !second.contains(name) {
                count += 1
            }
        }
        for name in second {
            if !first.contains(name) {
                count += 1
            }
        }
        return count
    }

    // MARK: - Renaming a folder

    /// Why this folder cannot take that name, or nil when it can.
    ///
    /// The names it is checked against are the ones in its OWN scope. A shared
    /// folder and a per-section folder may legitimately share a name — they
    /// live in different places on disk, and `discover_shared_items` and
    /// `discover_section_items` scan for them separately — so checking both
    /// lists would refuse a rename that is perfectly fine.
    func folderRenameProblem(
        _ oldName: String, to newName: String, scope: FolderScope, finishing: Bool = false
    ) -> String? {
        let namesInScope: [String]
        switch scope {
        case .shared:
            namesInScope = course.configuration.sharedFolders
        case .perSection:
            namesInScope = course.configuration.perSectionFolders
        }
        // A rename of this course under way in any window (#899 U4b): the
        // sheet's Rename is disabled, and says why.
        if course.isRenamingAFolder {
            return CourseActivity.folderRenameIsUnderWay(course: course.displayCode)
        }
        // And while the course is being restored (#899 u7-23).
        if course.isBeingRestored {
            return CourseActivity.availableOnceTheCourseIsRestored
        }
        // And while its Unit word is being renamed (#899 u7-19c).
        if course.isRenamingItsUnitWord {
            return CourseActivity.availableOnceTheUnitWordIsRenamed
        }
        // A copy of the course being zipped (#351), a backup or the archive
        // before a removal or restore: the same, naming the copy (part
        // seven's review, L1).
        if CourseActivity.courseIsBeingCopied(folderPath: course.workingFolderPath, courseCode: course.code) {
            return AssistWording.courseIsBeingCopiedFromTheMenu(course: course.displayCode)
        }
        // `finishing` is settled once when the sheet opens, not here: it
        // touches the filesystem, and this runs on every keystroke.
        return SpecialFolderRenamer.problem(
            renaming: oldName, to: newName, existingNames: namesInScope,
            isFinishingAnInterruptedRename: finishing
        )
    }

    /// What a rename sheet's Rename runs (#899 U4b2-7): `renameFolder`,
    /// awaited inline, never in a fresh task, so that the sheet's Cancel,
    /// its going away and a quit reach the plan through `FolderRenameRun`.
    /// Named, so the sheet-chain test runs the very closure the sheet is
    /// handed.
    func renameFromTheSheet(scope: FolderScope) -> (_ oldName: String, _ newName: String) async -> RenameResult {
        return { oldName, newName in
            return await renameFolder(oldName, to: newName, scope: scope)
        }
    }

    /// Whether this course's rename has begun its check and swap, after
    /// which it can no longer be halted (#899 U4b).
    func renameSwapHasBegun() -> Bool {
        return CourseActivity.folderRenameIsSwapping(
            folderPath: course.workingFolderPath, courseCode: course.code
        )
    }

    /// A rename refused because the Undo list is held by another change
    /// (#899 u7-24, Round 27 number 2): its two paragraphs, the folder named
    /// as the sidebar shows it before the rename; nil for any other refusal.
    /// Told by type, never by text.
    func refusedForAnotherChange(_ error: Error, renaming oldName: String) -> String? {
        if !RefusedForAnotherChange.isAnotherChangeUnderWay(error) {
            return nil
        }
        return RefusedForAnotherChange.said(RefusedForAnotherChange.renameFolder(
            folder: oldName, course: course.displayCode, listIsBusy: RefusedForAnotherChange.listIsBusy(error)
        ))
    }

    /// Renames the folder on disk, relinks the pages that named it and
    /// rewrites the configuration keys that named it, as ONE step through
    /// the door (#899 U4b, key `renameFolder`): every folder's move, every
    /// page's relink and one `editJSON` per settings member it changes, all
    /// of them or none. A rename that is refused writes nothing and says so.
    /// The old order (disk first, settings after) could leave the folder
    /// moved and the settings not knowing as an ordinary outcome; now that is
    /// left only when a refused step cannot all be put back, which is said
    /// (`renamedOnlyInPart`, `stoppedPartWay`) and written on the trail.
    func renameFolder(_ oldName: String, to newName: String, scope: FolderScope) async -> RenameResult {
        // One rename at a time per course FOLDER, from any window, and no
        // Save meanwhile (U4b part six's review, M2): the claim is recorded in
        // `CourseActivity`, which every window and ⌘Q read, so a second
        // rename can neither overwrite nor clear this one's record. Every
        // control that starts either is disabled while it is held, so this
        // refusal is reached only by a path that is not a control.
        guard let claim = CourseActivity.beginFolderRename(
            folderPath: course.workingFolderPath, courseCode: course.code
        ) else {
            return .failed(CourseActivity.folderRenameIsUnderWay(course: course.displayCode))
        }
        defer {
            CourseActivity.endFolderRename(claim)
        }
        // Nor while a copy of the course is being zipped (#351): a removal
        // or restore waiting on that zip would take a course half renamed.
        // Said as the other busy refusals are, naming the copy (part seven's
        // review, L1); the sheet's Rename is disabled with it beforehand.
        if CourseActivity.courseIsBeingCopied(folderPath: course.workingFolderPath, courseCode: course.code) {
            return .failed(AssistWording.courseIsBeingCopiedFromTheMenu(course: course.displayCode))
        }
        let courseDirectory: URL = course.directoryURL
        let sectionNumbers: [Int] = course.configuration.sectionNumbers
        // Read BEFORE the move, while the folder still has its old name: which
        // curriculum folders hold expectation pages decides whether this one
        // is a curriculum folder whose name must be written down (#128).
        let curriculumWithPages: [String] = CurriculumFolderRule.foldersWithPages(for: course)
        let curriculumWithLetterFirstPages: [String] = CurriculumFolderRule.foldersWithLetterFirstPages(for: course)
        let change: ([String: Any]) -> [String: Any] = { values in
            return SpecialFolderRenamer.renaming(
                oldName, to: newName, scope: scope, in: values, foldersWithPages: curriculumWithPages,
                foldersWithLetterFirstPages: curriculumWithLetterFirstPages
            )
        }
        var attempts: Int = 0
        // A record an older version left (another folder's interrupted
        // rename, or the one this run finishes) is never cleared by a
        // refusal (the final sweep, L4; U4b2-3). Read once, before the loop.
        let record: RenameRecordClaim = RenameRecordClaim(
            from: oldName, to: newName, scope: scope, courseDirectory: courseDirectory,
            changesTheSettings: true
        )
        var outcome: FolderRenameOutcome = FolderRenameOutcome(foldersMoved: 0, pagesRelinked: 0)
        while true {
            // The walk OFF the main thread: reading every page in the course
            // to find the links is not quick on an iCloud-backed vault, where
            // an evicted file downloads on read. Nothing is written by it.
            // Cancel gives the course back at once (part seven's review, M1):
            // the walk is told to stop, and this does not wait for it, so the
            // claim below ends now even if a read is stuck inside the system.
            let planned: FolderRenamePlan
            do {
                planned = try await SpecialFolderRenamer.planHaltingAtCancel(
                    oldName, to: newName, scope: scope,
                    courseDirectory: courseDirectory,
                    sectionNumbers: sectionNumbers
                )
            } catch is CancellationError {
                // Halted at Cancel while planning: nothing was written and no
                // record was made. The sheet has gone; this is said to no one.
                return .failed(SpecialFolderRenamer.nothingWasChanged(
                    renaming: oldName, said: CancellationError().localizedDescription
                ))
            } catch let refused as JournaledStepError {
                return .failed(refusedForAnotherChange(refused, renaming: oldName) ?? SpecialFolderRenamer.nothingWasChanged(
                    renaming: oldName, said: refused.localizedDescription
                ))
            } catch {
                return .failed(error.localizedDescription)
            }
            let step: JournaledStep = JournaledStep(
                course: course, section: nil, maker: UndoStepMaker.sheet("renameFolder"), holds: "course"
            )
            SpecialFolderRenamer.apply(planned, to: step)
            let plannedSettings: CourseConfiguration.PlannedWrite
            do {
                plannedSettings = try course.configuration.planRecordOnDisk(change, at: course.configFileURL, into: step)
            } catch {
                if let said = refusedForAnotherChange(error, renaming: oldName) {
                    return .failed(said)
                }
                return .failed(SpecialFolderRenamer.nothingWasChanged(
                    renaming: oldName, said: error.localizedDescription
                ))
            }
            // Halted at Cancel while it was only planning (the plan writes
            // nothing): nothing is made. Asked here, on the main actor, in the
            // same turn as the swap is marked begun, so a Cancel lands either
            // before this (and halts it) or after (and is disabled). The swap
            // also refuses a claim no longer held: an ended claim is never
            // taken up again; and it refuses once a quit is going ahead, so
            // the quit's wait never misses a swap (U4b2-7 review 1, M1).
            if Task.isCancelled || !FolderRenameRun.swapBegins(claim) {
                return .failed(SpecialFolderRenamer.nothingWasChanged(
                    renaming: oldName, said: CancellationError().localizedDescription
                ))
            }
            // No record is written (#899 u7-19, M0): the list's recovery
            // settles a killed rename.
            do {
                // The check and the swap read and hash every file in each
                // moved folder: OFF the main actor, so the window stays live
                // (U4b part four's review, M1). The list's one lock is held
                // only while the step is begun and finished; the check and
                // the swap run outside it, so what keeps another step of this
                // course out meanwhile is this rename's claim in
                // `CourseActivity` (every Save, rename and structural act of
                // the course, in every window, is refused while it is held)
                // and, for anything else, the swap's content checks.
                try await SpecialFolderRenamer.make(step)
            } catch JournaledStepError.refused(.changedSince, _) where attempts < 3 {
                // A page or a setting the step changes was changed between the
                // plan and the make (a build's preflight, Obsidian): planned
                // again from the disk as it is then, as Save does.
                // Nothing was changed (a refusal comes only once everything
                // is put back).
                attempts += 1
                continue
            } catch let partWay as JournaledStepError {
                if case .leftPartWay(_, _, let keptOriginals) = partWay {
                    // Said as the disk is: each of this rename's folders at its
                    // new name is named there (part four's review, L1),
                    // whether this run moved it or an earlier, interrupted run
                    // of it did (U4b2-5: a run finishing a rename moves
                    // nothing), and a folder that was never this rename's is
                    // not (review 1, M1). A place that cannot be read, or that
                    // an earlier run whose record did not say may have moved,
                    // is told on the trail and, when nothing is known at the
                    // new name, on the sheet (U4b2-6).
                    // Each part-way ending leaves its line on the trail BEFORE
                    // it returns (the final sweep, M1): these are the states
                    // somebody will be asked to explain next week.
                    let left: SpecialFolderRenamer.LeftAtTheNewName = SpecialFolderRenamer.foldersAtTheirNewName(
                        renaming: oldName, to: newName, scope: scope,
                        courseDirectory: courseDirectory, sectionNumbers: sectionNumbers,
                        planned: planned.moves, earlierRecord: record.earlierRecord
                    )
                    let ending: (line: String, sentence: String) = SpecialFolderRenamer.partWayEnding(
                        renaming: oldName, to: newName, course: course.code, scope: scope, left: left,
                        keptBeside: keptOriginals.count, said: partWay.localizedDescription
                    )
                    ActivityTrail.note(.folderRenamed, ending.line)
                    return .failed(ending.sentence)
                }
                if case .couldNotFinish(let seq, _) = partWay {
                    // The settings file alone (a folder no section has, no
                    // page relinked), stopped part way and not finished at
                    // once by content: the same alert as every other
                    // setting, by its own name and old value (#899, the
                    // settings sweep's MEDIUM). The step stays in flight
                    // for Put It Back or the next launch.
                    ActivityTrail.note(
                        .folderRenamed,
                        SettingStopTrail.offered(setting: "folder name " + oldName, course: course.code)
                    )
                    return .couldNotFinish(SettingPutBackOffer(seq: seq, setting: "folder name", valueBefore: oldName))
                }
                if case .stoppedByATest = partWay {
                    return .failed(SpecialFolderRenamer.nothingWasChanged(
                        renaming: oldName, said: partWay.localizedDescription
                    ))
                }
                // Refused because the list was held by another change
                // (#899 u7-24, Round 27 number 2): its own sentence.
                if let said = refusedForAnotherChange(partWay, renaming: oldName) {
                    return .failed(said)
                }
                return .failed(SpecialFolderRenamer.nothingWasChanged(
                    renaming: oldName, said: partWay.localizedDescription
                ))
            } catch {
                return .failed(SpecialFolderRenamer.nothingWasChanged(
                    renaming: oldName, said: error.localizedDescription
                ))
            }
            course.configuration.finishRecord(plannedSettings, change)
            outcome = planned.outcome
            break
        }
        // The step is made, so the rename is whole: its record goes, and an
        // earlier run's record of another folder is left as it was.
        record.renameIsWhole(movedSomething: outcome.foldersMoved > 0)
        ActivityTrail.note(
            .folderRenamed,
            "renamed the folder " + oldName + " to " + newName + " in " + course.code
            + " (" + scope.configurationKey + ", " + String(outcome.foldersMoved) + " moved, "
            + String(outcome.pagesRelinked) + " pages relinked)"
        )
        // A rename that moved nothing is not a failure — a per-section folder
        // may legitimately be missing from a section a teacher never filled in
        // — but it must not be reported as though folders had moved. Told
        // plainly, because the alternative is a teacher going to Obsidian to
        // look for a folder that was never there.
        //
        // Guarded on the LINKS as well as the folders: a page can carry a
        // qualified link into a folder no section actually has, and saying
        // "only this course's settings changed" while pages were rewritten
        // would be false. Rare, and this sentence exists to be exact.
        if outcome.foldersMoved == 0 && outcome.pagesRelinked == 0 {
            return .renamed(
                SpecialNames.renameFolderDone(from: oldName, to: newName)
                + " " + SpecialNames.renameFolderNothingWasThere
            )
        }
        return .renamed(
            SpecialNames.renameFolderDone(from: oldName, to: newName)
            + " " + SpecialNames.renameFolderRelinked(pages: outcome.pagesRelinked)
        )
    }

    /// What a teacher is told after adding or removing a folder — including
    /// the folder Plantoir has just made for them, which would otherwise
    /// appear in their vault unexplained.
    func noticeAfterFolderChange(_ name: String, change: ListChange, scope: FolderScope) -> String? {
        switch change {
        case .added:
            let outcome: FolderScaffold.Outcome = createFoldersOnDisk(named: name, scope: scope)
            return noticeAfterFoldersMade(name, scope: scope, outcome: outcome)
        case .removed:
            return SpecialNames.removeLeavesTheFolderOnDiskMessage(name: name)
        }
    }

    /// `noticeAfterFolderChange(_, change: .added, ...)` from Add's press
    /// (#899 u7-11b-3): the folders made, with the name in its list, in the
    /// one step of the autosave's write (#986), the add popover open
    /// meanwhile.
    func noticeAfterAddingAFolder(_ name: String, scope: FolderScope) async -> String? {
        let added: SettingsAutosave.AddedFolder = await settingsSession.autosave(for: course)
            .untilTheFolderIsMade(name, scope: scope)
        if let made = added.made {
            return noticeOfFoldersMade(name, outcome: made)
        }
        if let problem = added.problem {
            ActivityTrail.note(.actionMetAnError, CourseSettingsView.foldersNotMadeTrailLine(
                name: name, courseCode: course.code, scope: scope, error: problem
            ))
        }
        return nil
    }

    /// The trail line and the notice once a folder's folders are made.
    func noticeAfterFoldersMade(_ name: String, scope: FolderScope, outcome: FolderScaffold.Outcome) -> String? {
        noteFoldersMade(name, scope: scope, outcome: outcome)
        return noticeOfFoldersMade(name, outcome: outcome)
    }

    /// The trail line once a folder's folders are made.
    func noteFoldersMade(_ name: String, scope: FolderScope, outcome: FolderScaffold.Outcome) {
        if outcome.foldersCreated > 0 {
            ActivityTrail.note(
                .folderCreated,
                CourseSettingsView.folderCreatedTrailLine(
                    name: name, courseCode: course.code, scope: scope, outcome: outcome
                )
            )
        }
    }

    /// What the teacher is told once a folder's folders are made.
    func noticeOfFoldersMade(_ name: String, outcome: FolderScaffold.Outcome) -> String? {
        if outcome.foldersCreated > 0 {
            return SpecialNames.addCreatesTheFolderMessage(name: name)
        }
        return nil
    }

    /// The trail's line for a folder added in Course Settings: which folder,
    /// which list, and — since #506 — the pages Plantoir put inside it, so a
    /// teacher asking "where did this page come from?" has an answer. Only
    /// what was actually written is named.
    static func folderCreatedTrailLine(
        name: String, courseCode: String, scope: FolderScope, outcome: FolderScaffold.Outcome
    ) -> String {
        var line: String = "created the folder " + name + " in " + courseCode
            + " (" + scope.configurationKey + ")"
        if outcome.indexPagesWritten > 0 && outcome.templatesWritten > 0 {
            line += ", with its index page and a page to duplicate"
        } else if outcome.indexPagesWritten > 0 {
            line += ", with its index page"
        } else if outcome.templatesWritten > 0 {
            // Its index.md appeared between the folder being made and the
            // pages being written, and stays the teacher's; the template is
            // still Plantoir's, so the line still says so.
            line += ", with a page to duplicate"
        }
        return line
    }

    /// Makes the folder the teacher just named, wherever its scope says it
    /// lives, with the two pages a folder made with the course starts with,
    /// and reports what was made.
    ///
    /// Adding a name used to write a configuration entry pointing at nothing,
    /// so the folder had to be made in Obsidian afterwards or the entry named
    /// something that did not exist. Until #506 the folder was then left
    /// EMPTY, on the reasoning that inventing a page would put words in the
    /// teacher's mouth — but with no `index.md` the site's sidebar never
    /// showed the folder, and with no template there was nothing to copy, so
    /// a folder added later behaved unlike every folder made with the course.
    /// The pages are the course creator's own (`FolderScaffold`), written only
    /// into a folder this call has just made and never over a file.
    ///
    /// `created` is the pages' `created` moment, now unless a test fixes it
    /// (the recorded action step, `undo-action-steps.json`).
    func createFoldersOnDisk(
        named name: String, scope: FolderScope, created: String = SectionAdder.timestamp()
    ) -> FolderScaffold.Outcome {
        guard let planned = planFoldersOnDisk(named: name, scope: scope, created: created) else {
            return FolderScaffold.Outcome()
        }
        do {
            try planned.step.make()
        } catch {
            ActivityTrail.note(.actionMetAnError, CourseSettingsView.foldersNotMadeTrailLine(
                name: name, courseCode: course.code, scope: scope, error: error
            ))
            return FolderScaffold.Outcome()
        }
        return planned.outcome
    }

    /// The trail's line when Add Folder's step is refused or fails (the
    /// u7-11b-3 review, LOW 1): the list busy past its wait, or a write
    /// that failed. The name stays in the list and nothing is made; the
    /// teacher is told nothing new, so this line is what a support log
    /// shows. The error by its kind alone (`ActivityTrail.errorKind`).
    static func foldersNotMadeTrailLine(
        name: String, courseCode: String, scope: FolderScope, error: Error
    ) -> String {
        return ActivityTrail.actionMetAnErrorLine(
            action: "addFolder",
            step: "making the folder " + name + " in " + courseCode,
            about: scope.configurationKey,
            errorKind: ActivityTrail.errorKind(error),
            next: "No folder was made."
        )
    }

    /// The folders a new name needs, planned into a step of their own; nil
    /// when every folder is already there.
    func planFoldersOnDisk(
        named name: String, scope: FolderScope, created: String
    ) -> (step: JournaledStep, outcome: FolderScaffold.Outcome)? {
        let step: JournaledStep = JournaledStep(
            course: course, section: nil, maker: UndoStepMaker.sheet("addFolder"), holds: "course"
        )
        let outcome: FolderScaffold.Outcome = planFoldersOnDisk(named: name, scope: scope, created: created, into: step)
        if outcome.foldersCreated == 0 {
            return nil
        }
        return (step: step, outcome: outcome)
    }

    /// The folders a new name needs, planned into `step` with their pages:
    /// each folder made whole with its two pages, as one `createTree`, all
    /// of them or none (#899 U4a). From Add's press the step also holds the
    /// list's own change (#986). Nothing is planned for a folder already
    /// there.
    func planFoldersOnDisk(
        named name: String, scope: FolderScope, created: String, into step: JournaledStep
    ) -> FolderScaffold.Outcome {
        let sectionNumbers: [Int] = course.configuration.sectionNumbers
        let locations: [URL] = SpecialFolderRenamer.folderLocations(
            named: name, scope: scope,
            courseDirectory: course.directoryURL,
            sectionNumbers: sectionNumbers
        )
        // Re-adding a name whose folder is already there is the common case
        // and is not worth a word.
        var newFolders: [URL] = []
        for location in locations {
            if FileManager.default.fileExists(atPath: location.path) {
                continue
            }
            newFolders.append(location)
        }
        if newFolders.isEmpty {
            return FolderScaffold.Outcome()
        }
        let pages: [FolderScaffold.Page] = FolderScaffold.pages(
            forFolderNamed: name,
            scope: scope,
            sectionNumbers: sectionNumbers,
            curriculumPageNames: FolderScaffold.curriculumPageNames(for: course),
            created: created,
            template: FolderScaffold.bundledTemplate()
        )
        return FolderScaffold.planPages(
            pages, intoNewFolders: newFolders, courseDirectory: course.directoryURL, into: step
        )
    }

    // MARK: - What a removal or an untick may do

    /// One walk of the course folder, and what the Marks checklist offers
    /// from it — what the page's marks questions are answered from
    /// (`MarksFloor`, issue #152). The body takes one per drawing; every
    /// one-argument protection below takes its own, which is the fresh walk
    /// a teacher's click is decided with.
    func marksSnapshot() -> MarksFloor.Snapshot {
        return MarksFloor.snapshot(
            sharedFolders: course.configuration.sharedFolders,
            perSectionFolders: course.configuration.perSectionFolders,
            courseDirectory: course.directoryURL,
            excludedShared: course.configuration.excludedItems(forScope: FolderScope.shared.exclusionKey),
            excludedPerSection: course.configuration.excludedItems(forScope: FolderScope.perSection.exclusionKey)
        )
    }

    /// What the marks floor reads from this course's settings.
    var marksSettings: MarksFloor.Settings {
        return MarksFloor.Settings(
            sharedFolders: course.configuration.sharedFolders,
            perSectionFolders: course.configuration.perSectionFolders,
            gradedFolders: course.configuration.gradedFolders,
            includesCurriculumCoverage: course.configuration.includesCurriculumCoverage
        )
    }

    /// How the floor's answer about removing `folder` is shown.
    func removalProtection(for folder: String, outcome: MarksFloor.Outcome) -> ItemProtection {
        switch outcome {
        case .refused:
            return .blocked(reason: SpecialNames.lastGradedFolderBlocked)
        case .confirmed:
            return .consequential(
                title: SpecialNames.removeGradedFolderTitle(for: folder),
                message: SpecialNames.removeGradedFolderMessage
            )
        case .ordinary:
            return .ordinary
        }
    }

    /// Asked with a FRESH walk: what a click is decided with, and what every
    /// test through `CourseSettingsGestureScript` calls. Nothing but the
    /// two-argument form with a new snapshot — if the two ever did different
    /// things, every test through the script would stay green while the page
    /// drew something else (the #183 seam; `testTheBodyDrawsTheMarksQuestionsFromOneWalk`).
    func sharedFolderProtection(for folder: String) -> ItemProtection {
        return sharedFolderProtection(for: folder, marks: marksSnapshot())
    }

    func sharedFolderProtection(for folder: String, marks: MarksFloor.Snapshot) -> ItemProtection {
        // Every curriculum folder with a map, read from the disk (#128): only
        // the LAST one is refused while the map is on. See
        // `CurriculumFolderProtection`, which the wizard asks too.
        if let curriculum = CurriculumFolderProtection.decide(
            folder: folder,
            resolved: CurriculumFolderRule.resolvedFolders(for: course),
            coverageOn: course.configuration.includesCurriculumCoverage,
            pagesOn: false,
            declaredPayloadFolder: nil,
            surface: .settings,
            jurisdiction: ""
        ) {
            return curriculum
        }
        let outcome: MarksFloor.Outcome = MarksFloor.outcome(
            of: .remove(folder, .shared), settings: marksSettings, snapshot: marks
        )
        return removalProtection(for: folder, outcome: outcome)
    }

    /// Asked with a fresh walk — see `sharedFolderProtection(for:)`.
    func perSectionFolderProtection(for folder: String) -> ItemProtection {
        return perSectionFolderProtection(for: folder, marks: marksSnapshot())
    }

    func perSectionFolderProtection(for folder: String, marks: MarksFloor.Snapshot) -> ItemProtection {
        if course.configuration.perSectionFolders.count <= 1 {
            return .blocked(reason: SpecialNames.lastPerSectionFolderBlocked)
        }
        let outcome: MarksFloor.Outcome = MarksFloor.outcome(
            of: .remove(folder, .perSection), settings: marksSettings, snapshot: marks
        )
        if outcome == .refused {
            return .blocked(reason: SpecialNames.lastGradedFolderBlocked)
        }
        // "All Classes" — exactly that folder — is never removable (Russell,
        // 2026-08-24): the next-class button and the schedule write pages
        // into it, so a confirmation would be asking the teacher to break
        // both. Every other per-section folder can be added or removed.
        if ClassFolder.isTheAllClassesFolder(folder, configured: course.configuration.classFolder) {
            return .blocked(reason: SpecialNames.classFolderBlocked)
        }
        return removalProtection(for: folder, outcome: outcome)
    }

    func perSectionFileProtection(for file: String) -> ItemProtection {
        let normalized: String = file.lowercased()
        if normalized == "index.md" || normalized == "index" {
            return .blocked(reason: SpecialNames.sectionIndexFileBlocked)
        }
        return .ordinary
    }

    /// The Marks checklist's untick, asked with a fresh walk — see
    /// `sharedFolderProtection(for:)`.
    func gradedFolderProtection(for folder: String) -> ItemProtection {
        return gradedFolderProtection(for: folder, marks: marksSnapshot())
    }

    func gradedFolderProtection(for folder: String, marks: MarksFloor.Snapshot) -> ItemProtection {
        let outcome: MarksFloor.Outcome = MarksFloor.outcome(
            of: .untick(folder), settings: marksSettings, snapshot: marks
        )
        if outcome == .refused {
            return .blocked(reason: SpecialNames.lastGradedFolderBlocked)
        }
        return .ordinary
    }
}
