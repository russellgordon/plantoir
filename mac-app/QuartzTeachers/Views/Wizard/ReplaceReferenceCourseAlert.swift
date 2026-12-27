import SwiftUI

/// The question asked when a reference course being brought in has a name that
/// is taken: Keep Both, Stop or Replace, the Finder's way (#1002). Shared by
/// the three doors that bring one in: the New Course wizard, Keep a Copy for
/// Reference… and a one-course import. Each asks it when its own button is
/// pressed, never while the teacher is still typing (Russell, 2026-12-23,
/// ruling 82).
///
/// The question sheet with its facts as rows (#834, ruling 92). No button is
/// the default, so Return does nothing; Stop answers Escape and Command-Period
/// (`FactsQuestionSheet`). Nothing is made, backed up or moved until Keep Both
/// or Replace is pressed.
struct ReplaceReferenceCourseAlert: ViewModifier {

    // MARK: - Stored properties

    /// The question on screen, or nil.
    @Binding var nameIsTaken: ReferenceReplacer.NameIsTaken?

    /// Called with the answer, once Keep Both or Replace is pressed. Stop
    /// calls nothing: the window that asked stays as it was.
    let onAnswer: (ReferenceReplacer.Answer) -> Void

    // MARK: - Functions

    func body(content: Content) -> some View {
        content
            .factsQuestionSheet(item: $nameIsTaken) { (shown: ReferenceReplacer.NameIsTaken) in
                FactsQuestionSheet(
                    question: shown.question,
                    identifier: "replaceReferenceCourse",
                    otherGoAhead: {
                        nameIsTaken = nil
                        onAnswer(.keepBoth)
                    },
                    helpPage: .replaceReferenceCourse,
                    goAhead: {
                        nameIsTaken = nil
                        onAnswer(.replace(folderName: shown.folderName, folderNumber: shown.folderNumber))
                    },
                    cancel: {
                        // Only this question's own answer clears it: a
                        // dismissal settles the question that was showing,
                        // never a newer one (#973).
                        if nameIsTaken?.id == shown.id {
                            nameIsTaken = nil
                        }
                    }
                )
            }
    }
}

extension View {

    /// The question asked when a reference course's name is taken.
    func replaceReferenceCourseAlert(
        _ nameIsTaken: Binding<ReferenceReplacer.NameIsTaken?>,
        onAnswer: @escaping (ReferenceReplacer.Answer) -> Void
    ) -> some View {
        return modifier(ReplaceReferenceCourseAlert(nameIsTaken: nameIsTaken, onAnswer: onAnswer))
    }
}
