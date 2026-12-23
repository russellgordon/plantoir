import Foundation
import Observation

/// Writes each finished change in Course Settings to the course's settings
/// file at once, with no Save pressed (#986;
/// `contracts/shared-rules.json` → `savingSettings.whenAChangeIsWritten`).
///
/// The form tells this ONE object that its values changed; no control saves
/// for itself. What changed is worked out here, setting by setting, against
/// what was last seen, so:
///
/// - a setting being TYPED waits (`fieldsBeingEdited`) until its field says
///   the edit ended, while any other setting is written without it;
/// - a change made while a write is under way is kept as its own change and
///   written when that write ends, in the order made: one Undo step each;
/// - several settings changed by one action are seen together, once, and are
///   one step.
@MainActor
final class SettingsAutosave {

    // MARK: - Types

    /// The settings one action changed, by top-level key.
    struct Change {

        // MARK: - Stored properties

        /// The settings that now have a value.
        var values: [String: Any] = [:]

        /// The settings that are now absent from the file altogether.
        var absent: Set<String> = []

        // MARK: - Computed properties

        /// Every setting this change touches.
        var keys: Set<String> {
            var all: Set<String> = absent
            for key in values.keys {
                all.insert(key)
            }
            return all
        }

        // MARK: - Functions

        /// Takes one setting's value (or absence) from a whole copy.
        mutating func take(_ key: String, from whole: [String: Any]) {
            if let value = whole[key] {
                values[key] = value
                absent.remove(key)
            } else {
                values.removeValue(forKey: key)
                absent.insert(key)
            }
        }

        /// A whole copy with this change made in it.
        func applied(to whole: [String: Any]) -> [String: Any] {
            var changed: [String: Any] = whole
            for (key, value) in values {
                changed[key] = value
            }
            for key in absent {
                changed.removeValue(forKey: key)
            }
            return changed
        }
    }

    /// How one write ended.
    enum Outcome {

        /// Written, or nothing in it differed from the file.
        case done

        /// Not written; worth trying again.
        case failed(any Error)

        /// Not written because another change is under way, and already said.
        case refused

        /// Stopped part way, and the offer to put it back is on screen.
        case stoppedPartWay
    }

    // MARK: - Stored properties

    /// How long the footer box waits after the last keystroke
    /// (`savingSettings.whenAChangeIsWritten.footerPauseSeconds`).
    nonisolated static let footerPauseSeconds: Int = 2

    private let course: Course

    /// Writes one change as one step.
    private let write: @MainActor (Change) async -> Outcome

    /// Tells the teacher once that a change could not be written, given why.
    private let couldNotBeWritten: @MainActor (any Error) -> Void

    /// The footer box's pause; throws when more is typed meanwhile.
    private let pause: @MainActor () async throws -> Void

    /// The settings as this last looked at them.
    private var lastSeen: [String: Any]

    /// Finished changes not written yet, oldest first.
    private var waiting: [Change] = []

    /// Settings a write could not keep; the next write carries them.
    private var notKept: Set<String> = []

    /// The setting each field with the keyboard is typing into.
    private var fieldsBeingEdited: [UUID: String] = [:]

    /// The writing under way, if any.
    private var writing: Task<Void, Never>? = nil

    // MARK: - Initializer

    init(
        course: Course,
        write: @escaping @MainActor (Change) async -> Outcome,
        couldNotBeWritten: @escaping @MainActor (any Error) -> Void,
        pause: @escaping @MainActor () async throws -> Void = {
            try await Task.sleep(for: .seconds(SettingsAutosave.footerPauseSeconds))
        }
    ) {
        self.course = course
        self.write = write
        self.couldNotBeWritten = couldNotBeWritten
        self.pause = pause
        self.lastSeen = course.configuration.savedValues
    }

    // MARK: - Functions

    /// The form's values changed: whatever is finished is written.
    func valuesChanged() {
        takeWhatChanged(evenWhileEdited: nil)
    }

    /// A field took the keyboard: what is typed into it waits.
    func editBegan(field: UUID, key: String) {
        fieldsBeingEdited[field] = key
    }

    /// Return was pressed in a field that still has the keyboard.
    func editEnded(field: UUID) {
        guard let key = fieldsBeingEdited[field] else {
            return
        }
        takeWhatChanged(evenWhileEdited: key)
    }

    /// The keyboard left a field, or the field left the window.
    func fieldWasLeft(field: UUID) {
        guard let key = fieldsBeingEdited.removeValue(forKey: field) else {
            return
        }
        takeWhatChanged(evenWhileEdited: key)
    }

    /// Something was typed in the footer box: written once the pause has
    /// passed. The caller cancels this when more is typed.
    func editMayPause(field: UUID) async {
        do {
            try await pause()
        } catch {
            return
        }
        editEnded(field: field)
    }

    /// Returns once nothing is being written and nothing waits.
    func untilEverythingIsWritten() async {
        while let writing {
            await writing.value
        }
    }

    // MARK: - Private helpers

    /// Lines up what changed since the last look as ONE change, leaving out
    /// every setting still being typed except `finished`.
    private func takeWhatChanged(evenWhileEdited finished: String?) {
        let current: [String: Any] = course.configuration.values
        var held: Set<String> = []
        for key in fieldsBeingEdited.values {
            if key != finished {
                held.insert(key)
            }
        }
        var keys: Set<String> = []
        for key in current.keys {
            keys.insert(key)
        }
        for key in lastSeen.keys {
            keys.insert(key)
        }
        var change: Change = Change()
        for key in keys {
            if held.contains(key) {
                continue
            }
            // Return again on a value a write could not keep tries it again.
            let isTriedAgain: Bool = key == finished && notKept.contains(key)
            if !isTriedAgain && CourseConfiguration.sameValue(current[key], lastSeen[key]) {
                continue
            }
            change.take(key, from: current)
        }
        if change.keys.isEmpty {
            return
        }
        lastSeen = change.applied(to: lastSeen)
        waiting.append(change)
        if writing == nil {
            writing = Task { @MainActor in
                await writeWhatWaits()
                writing = nil
            }
        }
    }

    /// Writes the waiting changes one at a time, each when the one before
    /// has ended.
    private func writeWhatWaits() async {
        while !waiting.isEmpty {
            if course.settingsWaitForAnotherAction {
                await untilTheCourseIsFree()
                takeWaitingChangesAsTheyAreNow()
                continue
            }
            var change: Change = waiting.removeFirst()
            for key in notKept {
                if !change.keys.contains(key) && !fieldsBeingEdited.values.contains(key) {
                    change.take(key, from: course.configuration.values)
                }
            }
            var outcome: Outcome = await write(change)
            if case .failed = outcome {
                outcome = await write(change)
            }
            switch outcome {
            case .done, .stoppedPartWay:
                notKept.subtract(change.keys)
            case .refused:
                keepForTheNextWrite(change)
            case .failed(let error):
                keepForTheNextWrite(change)
                couldNotBeWritten(error)
            }
        }
    }

    /// A change that could not be written, and those behind it, are carried
    /// by the next write: the same trouble is said once, not once each.
    private func keepForTheNextWrite(_ change: Change) {
        notKept.formUnion(change.keys)
        for later in waiting {
            notKept.formUnion(later.keys)
        }
        waiting = []
    }

    /// After a rename, a restore or an Undo, which may have changed the same
    /// settings: what waited is written as the form has it NOW, never as it
    /// was before.
    private func takeWaitingChangesAsTheyAreNow() {
        var together: Change = Change()
        for change in waiting {
            for key in change.keys {
                if fieldsBeingEdited.values.contains(key) {
                    // Being typed again: written when that edit ends.
                    notKept.insert(key)
                } else {
                    together.take(key, from: course.configuration.values)
                }
            }
        }
        waiting = [together]
    }

    /// Returns when no rename, restore or Undo is changing the course.
    private func untilTheCourseIsFree() async {
        while course.settingsWaitForAnotherAction {
            await withCheckedContinuation { (continuation: CheckedContinuation<Void, Never>) in
                withObservationTracking {
                    _ = course.settingsWaitForAnotherAction
                } onChange: {
                    continuation.resume()
                }
            }
            // `onChange` runs just BEFORE the value changes, in the same turn
            // of the main actor; this goes on in a later one, with it changed.
        }
    }
}
