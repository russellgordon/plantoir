import Foundation

/// Whether the selected row is one the sidebar's list is showing (ruling
/// 213.10, #1164; `sidebarDeleteKey.rowInTheList` in
/// `contracts/shared-rules.json`).
///
/// The − button and the keys belong to the list, so they act only on such a
/// row. A course the Filter box hides, or that is under a folded heading,
/// stays selected with its page open, and the menus still act on it. A row
/// scrolled out of view is in the list.
extension WorkspaceModel {

    // MARK: - Computed properties

    var selectedRowIsInTheList: Bool {
        switch selection {
        case .course(let code):
            return courseRowIsInTheList(code)
        case .section(let code, let number):
            guard expandedCourseCodes.contains(code), courseRowIsInTheList(code) else {
                return false
            }
            return selectedCourse?.sectionNumbers.contains(number) == true
        case .referenceGroup:
            // Already nil for a group the filter or the heading's fold hides.
            return selectedReferenceGroup != nil
        case .allBackups:
            return isShowingBackups && !backupItems.isEmpty
        case .backup:
            return isShowingBackups && selectedBackupItem != nil
        case .archived:
            guard isShowingArchived, let item = selectedArchivedItem else {
                return false
            }
            return archivedRowIsUnfolded(item)
        case .archivedGroup:
            return isShowingArchived && selectedArchivedGroup != nil
        case .archivedSection:
            return selectedArchivedSectionIsInTheList
        case nil:
            return false
        }
    }

    // MARK: - Functions

    /// Whether the filter shows a course's row, and no folded heading or
    /// group is over it.
    func courseRowIsInTheList(_ courseCode: String) -> Bool {
        for course in teachingCourses where course.code == courseCode {
            return true
        }
        if !isShowingReferenceCourses {
            return false
        }
        for group in referenceShelfGroups() where referenceGroupIsOpen(group.place) {
            for course in group.courses where course.code == courseCode {
                return true
            }
        }
        return false
    }

    /// Whether a group of the Reference Courses shelf is open: years and the
    /// no-year group are remembered by year, made groups by their id.
    func referenceGroupIsOpen(_ place: ReferenceShelf.Place) -> Bool {
        switch place {
        case .year(let year):
            return expandedReferenceYears.contains(year)
        case .noYear:
            return expandedReferenceYears.contains(ReferenceShelfGroup.otherIdentifier)
        case .made(let id):
            return expandedReferenceGroups.contains(id)
        }
    }
}
