import Foundation

/// A group that Remove Group took to Archived, with the courses of it that
/// are still there (#1002; `referenceCourses.groups.archived` in
/// `contracts/shared-rules.json`).
struct ArchivedGroup: Identifiable, Equatable {

    // MARK: - Stored properties

    let group: ReferenceShelf.MadeGroup

    /// The archives of its courses, in Archived's own order. Never empty.
    var items: [ArchivedItem]

    // MARK: - Computed properties

    var id: String {
        return group.id
    }

    var title: String {
        return group.name
    }

    /// The picture a group the teacher made has on the shelf.
    var symbolName: String {
        return "folder"
    }

    /// "Archived 10 August 2026", by its newest archive; Remove Group
    /// archives every course in one go.
    var subtitle: String {
        return items.first?.subtitle ?? ""
    }

    /// The command that deletes the group: "Delete 3 Archives".
    var deleteCommand: String {
        return BackupDeleteWording.deleteArchivesCommand(count: items.count)
    }
}

/// What the question a drive with no Trash asks is about: one archive, or
/// several of one group in Archived (#1002, ruling 269.2).
struct ArchivesToDeleteForGood: Equatable {

    // MARK: - Stored properties

    /// Never empty.
    let items: [ArchivedItem]

    /// The group's name; "" for an archive deleted by itself.
    let groupName: String

    // MARK: - Computed properties

    /// The question: about one archive by its file's name, and about several
    /// by how many and the group's name (ruling 274.3).
    var questionTitle: String {
        if items.count == 1 {
            return BackupDeleteWording.noTrashTitle(fileName: items[0].fileURL.lastPathComponent)
        }
        return BackupDeleteWording.deleteSeveralArchivesTitle(count: items.count, groupName: groupName)
    }

    /// What stands under the question: why Undo cannot bring it, or them,
    /// back, then what will happen (rulings 277 and 281.4).
    var questionMessage: String {
        if items.count == 1 {
            return BackupDeleteWording.noTrashForOneArchive
        }
        return BackupDeleteWording.noTrashForSeveralArchives
    }
}

/// What Archived shows, from the top: the groups Remove Group took there,
/// holding their courses, and every other archive on its own (Russell's
/// ruling 23: the same hierarchy as the courses above it).
enum ArchivedShelf {

    // MARK: - Types

    enum Row: Identifiable, Equatable {
        case item(ArchivedItem)
        case group(ArchivedGroup)

        // MARK: - Computed properties

        var id: String {
            switch self {
            case .item(let item):
                return "item|" + item.id
            case .group(let group):
                return "group|" + group.id
            }
        }
    }

    // MARK: - Functions

    /// The rows of `items` (newest first), grouped by what
    /// `reference-shelf.json` says of each archive's file name. A group
    /// stands where the first of its archives does; two groups of one name
    /// are told apart by their ids.
    static func rows(of items: [ArchivedItem], archivedGroups: [String: ReferenceShelf.MadeGroup]) -> [Row] {
        var rows: [Row] = []
        var rowOfGroup: [String: Int] = [:]
        for item in items {
            guard item.sectionNumber == nil, let group = archivedGroups[item.fileURL.lastPathComponent] else {
                rows.append(.item(item))
                continue
            }
            if let row = rowOfGroup[group.id], case .group(var begun) = rows[row] {
                begun.items.append(item)
                rows[row] = .group(begun)
                continue
            }
            rowOfGroup[group.id] = rows.count
            rows.append(.group(ArchivedGroup(group: group, items: [item])))
        }
        return rows
    }
}
