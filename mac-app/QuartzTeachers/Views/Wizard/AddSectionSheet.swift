import SwiftUI

/// A small dialog for adding one section to an existing course: a number
/// field with a stepper, validated as you type in the stopping red every
/// problem that holds an action back wears (#994), so a section that
/// already exists is called out
/// before the Add button will do anything.
struct AddSectionSheet: View {

    // MARK: - Stored properties

    let course: Course

    /// Called after the section has been created, so the sidebar can reload
    /// and select it.
    let onAdd: (Int) -> Void

    @Environment(\.dismiss) var dismiss

    /// The typed section number. Text rather than Int so a half-typed or
    /// invalid entry can be seen, warned about, and corrected in place.
    @State var entry: String = ""

    /// A failure from the add itself (not the typing) — say it in the same
    /// warning slot and leave the sheet up so the entry can be corrected.
    @State var addProblem: String?

    /// Add Section, greyed with a spinner beside it, from the press until
    /// the section is made (#899 u7-11b-2, Round 19 number 2).
    @State var addWait: ButtonWaitsForTheList = ButtonWaitsForTheList()

    // MARK: - Computed properties

    var existingSections: [Int] {
        return course.sectionNumbers
    }

    /// The live warning under the field, if the entry has earned one.
    var entryProblem: String? {
        if let addProblem {
            return addProblem
        }
        return SectionAdder.entryProblem(entry, existing: existingSections, courseCode: course.displayCode)
    }

    /// Why the number typed cannot be added, for the box's mark (#1154): not
    /// a press of Add that failed, nor a remark about one that can be added.
    var refusedNumber: String? {
        if addProblem != nil || canAdd {
            return nil
        }
        return entryProblem
    }

    /// What kind of problem the line under the field is (#994): a number that
    /// cannot be added, or a press of Add that failed, stops the teacher (red);
    /// a remark about a number that can be added is a caution (orange); nil
    /// when there is nothing to say.
    var entryProblemKind: StatusColour? {
        if entryProblem == nil {
            return nil
        }
        if addProblem != nil || refusedNumber != nil {
            return .blocking
        }
        return .warning
    }

    var lineUnderTheBox: Text {
        return AddSectionSheet.line(entryProblem ?? " ", wornAs: entryProblemKind)
    }

    var canAdd: Bool {
        return SectionAdder.entryIsAddable(entry, existing: existingSections)
    }

    /// Why Add Section waits, in any window, or nil (#899 u7-19d, Round 19
    /// number 1): a Rename folder, a restore of the whole course or a rename
    /// of its Unit word that began after the sheet opened. Read through the
    /// observable store, so the button greys and comes back by itself.
    var whyAddWaits: String? {
        return CourseActivity.longChangeHoldReason(folderPath: course.workingFolderPath, courseCode: course.code)
    }

    /// The sections that already exist, listed so the choice is informed:
    /// "ICS3U already has sections 1 and 3."
    var existingSectionsSentence: String {
        let numbers: [Int] = existingSections
        var spelled: [String] = []
        for number in numbers {
            spelled.append("\(number)")
        }
        if spelled.isEmpty {
            return "\(course.displayCode) has no sections yet."
        }
        if spelled.count == 1 {
            return "\(course.displayCode) already has section \(spelled[0])."
        }
        let allButLast: String = spelled.dropLast().joined(separator: ", ")
        return "\(course.displayCode) already has sections \(allButLast) and \(spelled[spelled.count - 1])."
    }

    // MARK: - Body

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 4) {
                Text("Section number:")
                TextField("", text: $entry)
                    .borderedTextField()
                    .refusedEntry(refusedNumber)
                    .frame(width: 56)
                    .accessibilityLabel(Text(AccessibilityNames.sectionNumber))
                    .accessibilityIdentifier("addSectionNumberField")
                    .onChange(of: entry) {
                        // Integer entry only: anything that is not a digit
                        // never lands in the field.
                        var digitsOnly: String = ""
                        for character in entry {
                            if character.isNumber {
                                digitsOnly.append(character)
                            }
                        }
                        if digitsOnly != entry {
                            entry = digitsOnly
                        }
                        addProblem = nil
                    }
                Stepper("Section number", onIncrement: {
                    step(by: 1)
                }, onDecrement: {
                    step(by: -1)
                })
                .labelsHidden()
                // Its own title names it; a label as well made VoiceOver
                // say "Section number, Section number" (#993 review).
                .accessibilityIdentifier("addSectionStepper")
            }

            // The warning keeps a reserved line so the sheet does not jump
            // as it appears and disappears.
            lineUnderTheBox
                .font(.caption)
                .frame(minHeight: 26, alignment: .topLeading)
                .accessibilityIdentifier("addSectionWarning")

            // Why Add Section waits, above the row: with Help in the row too
            // the sheet has no room for a sentence beside the button.
            if let whyAddWaits {
                Text(whyAddWaits)
                    .foregroundStyle(.secondary)
                    .font(.callout)
                    .fixedSize(horizontal: false, vertical: true)
                    .accessibilityIdentifier("addSectionWaits")
            }

            HStack {
                DialogHelpButton(.addSection)
                Spacer()
                // While the add waits for the Undo list, Cancel and Escape
                // do nothing, as they did when the window waited: the change
                // is already handed over and cannot be called back, and the
                // sheet closes once it is made.
                Button("Cancel", role: .cancel) {
                    dismiss()
                }
                .keyboardShortcut(.cancelAction)
                .disabled(addWait.isWaiting)
                Button("Add Section") {
                    addWait.start {
                        await performAdd()
                    }
                }
                // Off the accent while it waits, as any greyed default
                // button is (#364): a disabled accent button reads as enabled.
                .defaultButton(isEnabled: canAdd && whyAddWaits == nil && !addWait.isWaiting)
                .accessibilityIdentifier("addSectionConfirmButton")
                .greyedWithASpinner(whileWaiting: addWait.isWaiting)
            }
        }
        .padding([.horizontal, .bottom], 20)
        .sheetTitle("Add a Section to \(course.displayCode)", explanation: {
            Text(existingSectionsSentence)
                .font(.callout)
                .foregroundStyle(.secondary)
        })
        .frame(width: 320)
        .interactiveDismissDisabled(addWait.isWaiting)
        .onAppear {
            entry = "\(SectionAdder.suggestedNumber(existing: existingSections))"
        }
    }

    // MARK: - Functions

    /// The line under the box: what stops the teacher is red with no sign
    /// (ruling 221.2), and only a caution keeps its triangle.
    static func line(_ words: String, wornAs kind: StatusColour?) -> Text {
        if kind == .blocking {
            return RefusedEntry.sentence(words)
        }
        return StatusColour.sentence(words, wornAs: kind)
    }

    /// The stepper walks the typed number up and down, never below 1. An
    /// empty field steps to the suggested number rather than from nowhere.
    func step(by amount: Int) {
        guard let current = Int(entry) else {
            entry = "\(SectionAdder.suggestedNumber(existing: existingSections))"
            return
        }
        let next: Int = max(current + amount, 1)
        entry = "\(next)"
        addProblem = nil
    }

    func performAdd() async {
        guard let number = Int(entry) else {
            return
        }
        do {
            try await SectionAdder.addSectionOffTheMainActor(number, to: course)
        } catch {
            // Stay open with the reason in the warning slot — the whole
            // point is a chance to correct and try again.
            addProblem = error.localizedDescription
            return
        }
        dismiss()
        onAdd(number)
    }
}
