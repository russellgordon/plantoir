import Foundation

/// The page of Help each sheet's, and each `NSAlert`'s, Help button opens
/// (#886). The raw value is the page's id in `help/outline.json`, whose
/// `opensFrom` lines give each its page: the one list the Windows app reads too
/// (`DialogHelpPages`). `DialogHelpButtonTests` holds them to it.
nonisolated enum DialogHelpPage: String, CaseIterable {
    case addNextClass = "add-next-class"
    case addSection = "add-section"
    case backups
    case classDates = "class-dates"
    case cloudflare
    case copyAPage = "copy-a-page"
    case courseFolders = "course-folders"
    case deployFailed = "deploy-failed"
    case deployTokens = "deploy-tokens"
    case githubPages = "github-pages"
    case importForReference = "import-for-reference"
    case keepForReference = "keep-for-reference"
    case laterClasses = "later-classes"
    case linksChecklist = "links-checklist"
    case localAssistant = "local-assistant"
    case makeRoom = "make-room"
    case netlify
    case newCourse = "new-course"
    case preview
    case publishClassForDate = "publish-class-for-date"
    case publishPages = "publish-pages"
    case quitting
    case reDate = "redate"
    case referenceGroups = "reference-groups"
    case replaceReferenceCourse = "replace-reference-course"
    case report
    case reviseWith = "revise-with"
    case rollOver = "roll-over"
    case scheduleDeploy = "schedule-deploy"
    case schoolYear = "school-year"
    case setUpAssistant = "set-up-assistant"
    case sharePlan = "share-plan"
    case siteAddress = "site-address"
    case specialFolders = "special-folders"
    case startOfYear = "start-of-year"
    case undo
    case unitWord = "unit-word"
    case updates
    case writeInObsidian = "write-in-obsidian"

    // MARK: - Functions

    /// The page for a question a deploy asks, by the request's name
    /// (`CredentialRequest.name`); nil for one the outline gives no page.
    static func forCredential(named name: String) -> DialogHelpPage? {
        switch name {
        case "cloudflareToken", "cloudflareAccountID", "cloudflareAccountIDHelp":
            return .cloudflare
        case "netlifyToken":
            return .netlify
        case "githubToken":
            return .githubPages
        case "teacherSurname", "siteName", "siteNameConflict", "repositoryNameConflict":
            return .siteAddress
        default:
            return nil
        }
    }
}

extension SectionVerbSheetModel.Kind {

    // MARK: - Computed properties

    /// The page about this command, the same at every step of its sheet.
    var helpPage: DialogHelpPage {
        switch self {
        case .publishPages, .hidePages:
            return .publishPages
        case .publishClass:
            return .publishClassForDate
        case .reDateClasses:
            return .reDate
        case .makeRoom:
            return .makeRoom
        case .addClass:
            return .addNextClass
        case .rollOver:
            return .rollOver
        case .laterClassesAtDeploy:
            return .laterClasses
        case .classDates:
            return .classDates
        case .result:
            // Only a refused Rebuild Preview has no sheet of its own.
            return .preview
        }
    }
}
