import Foundation

/// Why the website builder could not be used, read from what a launcher
/// printed last, and the words a teacher reads for it (#969; drawing 12 of
/// the third prototype page, ruling 103).
///
/// Every launcher starts the builder in the same way and ends with the same
/// lines when it cannot, so one reading serves a preview, a deploy, a new
/// course and the example course.
enum BuilderTrouble: Equatable {

    // MARK: - Stored properties

    /// It was started, and never answered.
    case couldNotStart

    /// macOS says this Mac can never run it (`kern.hv_support` is 0), so
    /// nothing was started and nothing was waited for.
    case cannotRunHere

    /// What the teacher had asked for, which decides the sentences that are
    /// about their course.
    enum Task: Equatable {
        /// Create Course. The name is nil for a course made for reference:
        /// its own sentence, under the panel, already says it was not made.
        case newCourse(named: String?)
        /// Add Example Course.
        case exampleCourse
        /// A preview of a section of the course named.
        case preview(course: String)
        /// A deploy of one section.
        case deploy(course: String, section: Int)
        /// Anything else: a share of unit plans.
        case other
    }

    /// The first line the launchers print for each, word for word
    /// (`ensure_container_runtime`, the same in all three;
    /// `scripts/test_helper_bootstrap.py` pins them there).
    static let couldNotStartMarker: String = "The website builder did not start."
    static let cannotRunHereMarker: String = "This Mac can't run the website builder."

    // MARK: - Computed properties

    /// The sentence that heads the panel.
    var title: String {
        switch self {
        case .couldNotStart:
            return "The website builder could not start."
        case .cannotRunHere:
            return "This Mac can’t run the website builder."
        }
    }

    // MARK: - Functions

    /// The trouble in a failed task's output, or nil when it is another one.
    ///
    /// A Mac that is offline is told so instead of being told to restart:
    /// the builder's first start may download its disk.
    static func reading(_ output: String) -> BuilderTrouble? {
        if output.contains(cannotRunHereMarker) {
            return .cannotRunHere
        }
        if output.contains(couldNotStartMarker) && FailureExplainer.connectionExplanation(in: output) == nil {
            return .couldNotStart
        }
        return nil
    }

    /// The short paragraphs under the title
    /// (`contracts/app-rules.json` → `builderTrouble`).
    ///
    /// A course is never half made: setup works in a hidden folder that is
    /// taken away when it fails (`NewCourseCreator.finishTheRun`), so the
    /// fact to state is always that the course was not added, and the last step
    /// is to add it again (ruling 150).
    func paragraphs(for task: Task) -> [String] {
        var paragraphs: [String] = []
        switch task {
        case .newCourse(let name):
            if let name {
                paragraphs.append("\(name) was not added.")
            }
        case .exampleCourse:
            paragraphs.append("The example course was not added.")
        case .deploy(let course, let section):
            paragraphs.append("\(course) Section \(section) was not deployed.")
        case .preview, .other:
            break
        }
        switch self {
        case .couldNotStart:
            switch task {
            case .newCourse, .exampleCourse:
                paragraphs.append("Restarting the Mac usually fixes this. Then add the course again.")
            case .preview(let course):
                paragraphs.append("Restarting the Mac usually fixes this. Then open \(course) and choose Preview.")
            case .deploy, .other:
                paragraphs.append("Restarting the Mac usually fixes this.")
            }
            paragraphs.append("If it happens again, choose Report a Problem… from the Help menu.")
        case .cannotRunHere:
            paragraphs.append(
                "The builder needs a feature that this Mac does not have. "
                + "This happens when macOS is running inside another computer’s virtual machine."
            )
            paragraphs.append("Open your working folder in Plantoir on another Mac.")
        }
        return paragraphs
    }

    /// Everything as one run of sentences, for the places that say a reason
    /// in a line: the assistant's answer and the problem report.
    func explanation(for task: Task) -> String {
        return ([title] + paragraphs(for: task)).joined(separator: " ")
    }
}
