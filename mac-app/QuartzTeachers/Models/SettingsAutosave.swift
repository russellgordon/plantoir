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
///
/// Closing the window, another app coming to the front and quitting finish
/// what is being typed too (`finishWhatIsBeingTyped`), by the same rules.
@MainActor
final class SettingsAutosave {

    // MARK: - Types

    /// A folder a list's Add names: made on disk in the same step as its
    /// name reaches the list.
    @MainActor
    final class AddedFolder {

        // MARK: - Stored properties

        let name: String

        let scope: FolderScope

        /// What was made, once it is.
        var made: FolderScaffold.Outcome? = nil

        /// Why the last write that should have made it did not.
        var problem: (any Error)? = nil

        /// Whether a change waiting, or being written, holds it.
        var isInAChange: Bool = false

        // MARK: - Initializer

        init(name: String, scope: FolderScope) {
            self.name = name
            self.scope = scope
        }
    }

    /// The settings one action changed, by top-level key.
    struct Change {

        // MARK: - Stored properties

        /// The settings that now have a value.
        var values: [String: Any] = [:]

        /// The settings that are now absent from the file altogether.
        var absent: Set<String> = []

        /// The folders made on disk by the same action, in the same step.
        var folders: [AddedFolder] = []

        // MARK: - Computed properties

        /// Whether there is nothing in it at all.
        var isEmpty: Bool {
            return keys.isEmpty && folders.isEmpty
        }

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

    /// A setting half typed when the course was read again: every setting as
    /// it was then, and as it was before the typing.
    struct HalfTyped {

        // MARK: - Stored properties

        let onScreen: [String: Any]

        let before: [String: Any]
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

    /// Every autosave there is, for the moments that concern them all: another
    /// app coming to the front, and a quit. Held weakly; one that is writing
    /// is kept by its writing, so a page already closed is still here.
    private static let everyAutosave: NSHashTable<SettingsAutosave> = NSHashTable<SettingsAutosave>.weakObjects()

    private let course: Course

    /// Writes one change as one step.
    private let write: @MainActor (Change) async -> Outcome

    /// Tells the teacher once that a change could not be written, given why.
    private let couldNotBeWritten: @MainActor (any Error) -> Void

    /// Told each time a change ends with nothing left that a write could not
    /// keep: there is nothing to try again.
    private let everythingIsKept: @MainActor () -> Void

    /// The footer box's pause; throws when more is typed meanwhile.
    private let pause: @MainActor () async throws -> Void

    /// The settings as this last looked at them.
    private var lastSeen: [String: Any]

    /// The file as this last looked at it.
    private var fileLastSeen: Data

    /// Finished changes not written yet, oldest first.
    private var waiting: [Change] = []

    /// Settings a write could not keep; the next write carries them.
    private var notKept: Set<String> = []

    /// Folders added in a list and not made yet, oldest first.
    private var addedFolders: [AddedFolder] = []

    /// The setting each field with the keyboard is typing into.
    private(set) var fieldsBeingEdited: [UUID: String] = [:]

    /// What was half typed when the course was read again, by setting: put
    /// into this copy the first time it is looked at.
    private var typedBeforeTheCourseWasReadAgain: [String: HalfTyped] = [:]

    /// What wrote for this page while it showed another working folder's
    /// course, with a field still being typed into: finished once the page
    /// has changed course (`thePageHasChangedCourse`).
    private var leftHalfTyped: SettingsAutosave? = nil

    /// The writing under way, if any.
    private var writing: Task<Void, Never>? = nil

    // MARK: - Computed properties

    /// Whether any write is under way or waiting, in any window or for a
    /// page already closed: a quit waits for it.
    static var anyIsWriting: Bool {
        for autosave in everyAutosave.allObjects {
            if autosave.writing != nil {
                return true
            }
        }
        return false
    }

    /// The settings being typed now, which wait for their edit to end.
    var keysBeingTyped: Set<String> {
        var keys: Set<String> = []
        for key in fieldsBeingEdited.values {
            keys.insert(key)
        }
        return keys
    }

    /// What is on screen and not in the file: what is being typed, and what
    /// a write could not keep.
    var keysNotWritten: Set<String> {
        return keysBeingTyped.union(notKept)
    }

    /// Whether a write could not keep something: Try Again has work to do.
    var hasSomethingToTryAgain: Bool {
        return !notKept.isEmpty
    }

    // MARK: - Initializer

    /// `earlier` wrote for the same page before the course was read again: a
    /// field that still has the keyboard goes on being typed into here, with
    /// what is half typed in it. A course in another working folder is not
    /// the same course: what was typed is written to the earlier one, by
    /// `thePageHasChangedCourse`. Nothing is finished here, since this is
    /// made while the form is being drawn.
    init(
        course: Course,
        takingOverFrom earlier: SettingsAutosave? = nil,
        write: @escaping @MainActor (Change) async -> Outcome,
        couldNotBeWritten: @escaping @MainActor (any Error) -> Void,
        everythingIsKept: @escaping @MainActor () -> Void = {},
        pause: @escaping @MainActor () async throws -> Void = {
            try await Task.sleep(for: .seconds(SettingsAutosave.footerPauseSeconds))
        }
    ) {
        self.course = course
        self.write = write
        self.couldNotBeWritten = couldNotBeWritten
        self.everythingIsKept = everythingIsKept
        self.pause = pause
        self.lastSeen = course.configuration.savedValues
        self.fileLastSeen = course.configuration.lastSavedData
        SettingsAutosave.everyAutosave.add(self)
        if let earlier {
            if earlier.course.hasTheSameSettingsFile(as: course) {
                self.typedBeforeTheCourseWasReadAgain = earlier.whatIsHalfTyped()
                self.fieldsBeingEdited = earlier.fieldsBeingEdited
                earlier.fieldsBeingEdited = [:]
            } else {
                self.fieldsBeingEdited = earlier.fieldsBeingEdited
                self.leftHalfTyped = earlier
            }
        }
    }

    // MARK: - Functions

    /// Another app comes to the front, or Plantoir is quitting: what is being
    /// typed in any window is finished.
    static func finishWhatIsBeingTypedEverywhere() {
        for autosave in everyAutosave.allObjects {
            autosave.finishWhatIsBeingTyped()
        }
    }

    /// Returns once no write is under way or waiting anywhere: the quit's
    /// wait, each an event, never a time.
    static func untilEveryWriteHasEnded() async {
        // Again until none is left: while one is waited for, another already
        // looked at may begin to write.
        while anyIsWriting {
            for autosave in everyAutosave.allObjects {
                await autosave.untilEverythingIsWritten()
            }
        }
    }

    /// The page shows another course than the one it showed: what was half
    /// typed for another working folder's course is written to that one.
    func thePageHasChangedCourse() {
        guard let earlier = leftHalfTyped else {
            return
        }
        leftHalfTyped = nil
        earlier.finishWhatIsBeingTyped()
        earlier.fieldsBeingEdited = [:]
    }

    /// The teacher is leaving: every field being typed into is finished as
    /// Return finishes it, and one that keeps the keyboard goes on.
    func finishWhatIsBeingTyped() {
        for key in keysBeingTyped {
            takeWhatChanged(evenWhileEdited: key)
        }
        takeAChangeNotNoticedYet()
    }

    /// Lines up a finished change the form's own look has not reached: the
    /// form notices one as it draws again, and a page going away, its window
    /// closing or the app quitting can come first (#1147). Asked of the
    /// settings themselves. Nothing when the file holds all this copy does,
    /// so a course read again behind a page nobody shows is no change. While
    /// a change is being written the file does not hold it yet, so a setting
    /// put back meanwhile looks like no change: then the settings are looked
    /// at whatever the file holds.
    func takeAChangeNotNoticedYet() {
        if writing != nil || course.configuration.hasUnsavedChanges {
            takeWhatChanged(evenWhileEdited: nil)
        }
    }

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

    /// A list's Add put a folder's name in its list: the change that holds
    /// the name makes the folder too. Called before the form looks.
    func folderWasAdded(_ name: String, scope: FolderScope) {
        addedFolders.append(AddedFolder(name: name, scope: scope))
    }

    /// The folder just added, once its change has been written or could not
    /// be.
    func untilTheFolderIsMade(_ name: String, scope: FolderScope) async -> AddedFolder {
        var added: AddedFolder? = nil
        for folder in addedFolders {
            if folder.name == name && folder.scope == scope {
                added = folder
            }
        }
        let folder: AddedFolder = added ?? AddedFolder(name: name, scope: scope)
        if added == nil {
            addedFolders.append(folder)
        }
        // The form may have looked already; then this finds nothing new.
        valuesChanged()
        await untilEverythingIsWritten()
        return folder
    }

    /// Returns once nothing is being written and nothing waits.
    func untilEverythingIsWritten() async {
        while let writing {
            await writing.value
        }
    }

    /// Writes what an earlier write could not keep, with nothing else having
    /// changed: Try Again was pressed, or Put It Back was chosen and changes
    /// had been waiting behind the write that stopped. Pressing Try Again
    /// finishes an edit as Return does (`evenWhileEdited`): a click leaves the
    /// keyboard in its field.
    func writeWhatWasNotKept(evenWhileEdited: Bool = false) {
        var change: Change = Change()
        for key in notKept {
            if evenWhileEdited || !fieldsBeingEdited.values.contains(key) {
                if fieldsBeingEdited.values.contains(key) {
                    putRight(key)
                }
                change.take(key, from: course.configuration.values)
            }
        }
        change.folders = takeFoldersToMake()
        if change.isEmpty {
            tellIfEverythingIsKept()
            return
        }
        lastSeen = change.applied(to: lastSeen)
        lineUp(change)
    }

    // MARK: - Private helpers

    /// What the fields being typed into hold that no write has taken yet.
    private func whatIsHalfTyped() -> [String: HalfTyped] {
        var typed: [String: HalfTyped] = typedBeforeTheCourseWasReadAgain
        for key in keysBeingTyped {
            if let value = course.configuration.values[key], !CourseConfiguration.sameValue(value, lastSeen[key]) {
                typed[key] = HalfTyped(onScreen: course.configuration.values, before: lastSeen)
            }
        }
        return typed
    }

    /// An edit of this setting has ended: a course name of only spaces becomes
    /// no name, and a custom domain that cannot be an address goes back to the
    /// last good one, before anything is written.
    private func putRight(_ key: String) {
        course.configuration.putRightAtTheEndOfAnEdit(key, lastGood: lastSeen)
    }

    /// When something else wrote the file (a rollover), the custom domains
    /// in it are the last good ones from then on (#957): a box that had the
    /// keyboard meanwhile otherwise put the old domain back as it was left.
    /// Not while a change of the same setting is on its way to the file.
    private func followTheFilesDomains() {
        let key: String = RollOverCustomDomain.settingKey
        if course.configuration.lastSavedData == fileLastSeen || writing != nil || notKept.contains(key) {
            return
        }
        fileLastSeen = course.configuration.lastSavedData
        lastSeen[key] = course.configuration.savedValues[key]
    }

    /// Lines up what changed since the last look as ONE change, leaving out
    /// every setting still being typed except `finished`.
    private func takeWhatChanged(evenWhileEdited finished: String?) {
        followTheFilesDomains()
        let typedEarlier: [String: HalfTyped] = typedBeforeTheCourseWasReadAgain
        typedBeforeTheCourseWasReadAgain = [:]
        for (key, typed) in typedEarlier where CourseConfiguration.sameValue(course.configuration.values[key], lastSeen[key]) {
            // Nothing newer has been typed into this copy.
            course.configuration.takeWhatWasTyped(key, from: typed.onScreen, before: typed.before)
        }
        if let finished {
            putRight(finished)
        }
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
        change.folders = takeFoldersToMake()
        if change.isEmpty {
            return
        }
        lastSeen = change.applied(to: lastSeen)
        lineUp(change)
    }

    /// The folders no change holds yet. One whose name has left its list
    /// again since is forgotten, never made.
    private func takeFoldersToMake() -> [AddedFolder] {
        var folders: [AddedFolder] = []
        for folder in addedFolders {
            if folder.isInAChange {
                continue
            }
            if isStillListed(folder) {
                folder.isInAChange = true
                folders.append(folder)
            } else {
                forget([folder])
            }
        }
        return folders
    }

    /// Puts a change behind those waiting, and starts writing if nothing is.
    private func lineUp(_ change: Change) {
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
            case .done:
                notKept.subtract(change.keys)
                forget(change.folders)
                tellIfEverythingIsKept()
            case .stoppedPartWay:
                // The teacher is being asked: nothing more is written
                // behind the question.
                notKept.subtract(change.keys)
                forget(change.folders)
                keepForTheNextWrite(Change())
            case .refused:
                keepForTheNextWrite(change)
            case .failed(let error):
                keepForTheNextWrite(change)
                couldNotBeWritten(error)
            }
        }
    }

    private func tellIfEverythingIsKept() {
        if !hasSomethingToTryAgain {
            everythingIsKept()
        }
    }

    /// A change that could not be written, and those behind it, are carried
    /// by the next write: the same trouble is said once, not once each.
    private func keepForTheNextWrite(_ change: Change) {
        for kept in [change] + waiting {
            notKept.formUnion(kept.keys)
            for folder in kept.folders {
                folder.isInAChange = false
            }
        }
        waiting = []
    }

    /// These folders are made, or are no longer to be made.
    private func forget(_ folders: [AddedFolder]) {
        for folder in folders {
            addedFolders.removeAll(where: { (added: AddedFolder) in
                return added === folder
            })
        }
    }

    /// Whether the folder's name is still in its list.
    private func isStillListed(_ folder: AddedFolder) -> Bool {
        let names: [String] = course.configuration.values[folder.scope.configurationKey] as? [String] ?? []
        return names.contains(folder.name)
    }

    /// After a rename, a restore or an Undo, which may have changed the same
    /// settings: what waited is written as the form has it NOW, never as it
    /// was before.
    private func takeWaitingChangesAsTheyAreNow() {
        var together: Change = Change()
        for change in waiting {
            for key in change.keys {
                // A field may keep the keyboard after its edit has ended (a
                // quit, a closed window), with no later end to write it.
                let isTypedSince: Bool = !CourseConfiguration.sameValue(course.configuration.values[key], change.values[key])
                if isTypedSince && fieldsBeingEdited.values.contains(key) {
                    // Being typed again: written when that edit ends.
                    notKept.insert(key)
                } else {
                    together.take(key, from: course.configuration.values)
                }
            }
            for folder in change.folders {
                if isStillListed(folder) {
                    together.folders.append(folder)
                } else {
                    forget([folder])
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
