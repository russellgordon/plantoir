import SwiftUI

/// The line at the top of a course's page while a change of the whole course,
/// its Curriculum connections, is left part way (#1070, ruling 240.1): a
/// section's own (`ChangeLeftPartWayNoticeView`), with the same two buttons.
/// Nothing at all when there is no such change.
struct CourseChangeLeftPartWayNotice: View {

    // MARK: - Stored properties

    let choice: CurriculumConnectionChoice

    /// The folder's drive is not connected, so neither button could work.
    let folderIsAway: Bool

    // MARK: - Body

    var body: some View {
        if let change = choice.leftPartWay {
            ChangeLeftPartWayNoticeView(
                title: change.title,
                canPress: ChangesLeftPartWay.shared.canBeSettledNow(change) && !folderIsAway,
                putEverythingBack: {
                    Task {
                        await choice.settleFromTheLine(change, .everythingBack)
                    }
                },
                finish: {
                    Task {
                        await choice.settleFromTheLine(change, .everythingMade)
                    }
                }
            )
        }
    }
}
