import Foundation

/// What the window does about a course whose materials cannot be copied
/// (#1257, ruling 384; `contracts/course-management.json` →
/// `backups.materials`).
extension WorkspaceModel {

    // MARK: - Computed properties

    /// What the sidebar's remove button says under the pointer: why it is
    /// greyed when the materials are the reason, and what it does otherwise.
    var removeButtonHelp: String {
        if let group = selectedReferenceGroup, let held = materialsHold(ofGroup: group) {
            return held.hold.removeButtonHelp(course: held.course)
        }
        if let removal = removalOfTheSelection(), removal.sectionNumber == nil,
           let course = selectedCourse, let hold = materialsHold(ofCourse: course.code) {
            return hold.removeButtonHelp(course: course.displayCode)
        }
        return "Remove the selected course, section, or group"
    }

    // MARK: - Functions: what is known beforehand

    /// Looks at the materials of every course again and returns at once.
    func lookAtTheMaterials() {
        for course in courses {
            materialsLooks.look(atCourse: course.directoryURL)
        }
        for item in archivedItems where CourseRestorer.courseItMayReplace(item, courses: courses) != nil {
            materialsLooks.look(atArchive: item)
        }
    }

    /// Why the course cannot be copied now, as the last look found it; nil
    /// too for a course that is not in the window.
    func materialsHold(ofCourse courseCode: String) -> MaterialsHold? {
        for course in courses where course.code == courseCode {
            return materialsLooks.hold(ofCourseAt: course.directoryURL)
        }
        return nil
    }

    /// The first course of a group that cannot be copied now.
    func materialsHold(ofGroup group: ReferenceShelfGroup) -> (course: String, hold: MaterialsHold)? {
        for course in referenceCourses(in: group) {
            if let hold = materialsHold(ofCourse: course.code) {
                return (course: course.displayCode, hold: hold)
            }
        }
        return nil
    }

    /// Why this archive cannot come back now: the course it replaces is
    /// archived first. Nil for one that comes back beside it, or alone. Asked
    /// while a page is drawn, so the zip is not read here.
    func materialsHold(onRestoring item: ArchivedItem) -> MaterialsHold? {
        guard let replaced = CourseRestorer.courseItMayReplace(item, courses: courses),
              !materialsLooks.isKnownToBeKeptForReference(item) else {
            return nil
        }
        return materialsHold(ofCourse: replaced.code)
    }

    // MARK: - Functions: when the copy stops

    /// Says that a change stopped with nothing changed, because the materials
    /// could not be copied, with Try Again, which does `command` again. A
    /// folder found only now to hold the courses says nothing: the look greys
    /// the command, and the reason shows in place.
    func say(
        _ stopped: MaterialsNotCopied, title: String, goingOnWith command: @escaping @MainActor () -> Void
    ) {
        lookAtTheMaterials()
        if case .holdsTheCourses = stopped {
            return
        }
        say(StoppedChange.materialsNotCopied(stopped, title: title), goingOnWith: command)
    }

    /// Says that an Undo or a Redo brought courses back without their
    /// materials, in the first window on their folder. `putBackAgain` is Try
    /// Again's: it puts the materials back, and nothing else.
    static func sayMaterialsNotPutBack(
        ofCourses names: [String], folderPath: String, in models: [WorkspaceModel] = windowModels,
        putBackAgain: @escaping @MainActor () -> Void
    ) {
        if names.isEmpty {
            return
        }
        for model in models {
            if let shownPath = model.undoMenuFolderPath, FolderIdentity.isSameFolder(shownPath, folderPath) {
                model.say(StoppedChange.materialsNotPutBack(ofCourses: names), goingOnWith: putBackAgain)
                return
            }
        }
    }
}
