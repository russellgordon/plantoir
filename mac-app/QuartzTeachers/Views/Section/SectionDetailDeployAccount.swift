import SwiftUI

/// What a section says when a deploy needs something from Settings, or its
/// custom domain cannot be one (#1129). Both are banners above the site;
/// neither is ever an alert.
extension SectionDetailView {

    // MARK: - Computed properties

    /// What a deploy pressed now would be short of, by the one rule, from the
    /// SAVED destinations and the last answers kept. Nil when nothing is.
    var deployAccountNeed: DeployAccountNeed? {
        return DeployAccountNeed.first(
            destinations: course.configuration.savedDeployDestinations ?? [],
            accountID: AppSettings.shared.cloudflareAccountID,
            tokens: DeployTokenStates.shared.tokens
        )
    }

    @ViewBuilder
    var deployAccountNeedNotice: some View {
        if let need = deployAccountNeed, !course.isKeptForReference {
            DeployNoticeView(
                mark: .blocking,
                title: need.title,
                message: need.message,
                buttonTitle: DeployTokenWording.openSettingsButton,
                identifier: "deployAccountNeedNotice",
                buttonIdentifier: "deployAccountOpenSettings"
            ) {
                SettingsPane.select(.deploying)
                openSettings()
            }
        }
    }

    @ViewBuilder
    var customAddressNotValidNotice: some View {
        if showsTheCustomAddressBanner {
            DeployNoticeView(
                mark: .warning,
                title: DeployAccountWording.customAddressTitle(course: course.displayCode, section: sectionNumber),
                message: DeployAccountWording.customAddressMessage,
                buttonTitle: DeployAccountWording.customAddressButton,
                identifier: "customAddressNotValidNotice",
                buttonIdentifier: "customAddressOpenCourseSettings"
            ) {
                workspace.openCourseSettings(courseCode: course.code, section: sectionNumber)
            }
        }
    }

    /// Whether the section has been deployed while the settings file holds a
    /// custom domain for it that cannot be an address. Worked out each time,
    /// so it stays until the domain is corrected or removed (ruling 154).
    var showsTheCustomAddressBanner: Bool {
        if course.isKeptForReference {
            return false
        }
        guard let saved = course.configuration.savedCopy else {
            return false
        }
        return SectionDetailView.hasDeployedWithACustomAddressThatCannotBeOne(saved, course: course, section: sectionNumber)
    }

    // MARK: - Functions

    /// True when a place the course deploys to has a custom domain that
    /// cannot be an address, and this section has been deployed there.
    static func hasDeployedWithACustomAddressThatCannotBeOne(
        _ configuration: CourseConfiguration, course: Course, section: Int
    ) -> Bool {
        for destination in configuration.allDeployDestinations {
            let stored: String = configuration.customDomain(forSection: section, destinationType: destination.type)
            if CourseConfiguration.canBeAnAddress(CourseConfiguration.normalizedCustomDomain(stored)) {
                continue
            }
            if DeployCommand.hasDeployedBefore(section: section, in: course, destinationType: destination.type) {
                return true
            }
        }
        return false
    }
}

/// A banner above a section's site: a title, what to do, and one button that
/// goes there. Drawn like `DeployTokenEndNoticeView`, and with no
/// `fixedSize` on the words for the reason `DeployedFolderNoticeView` gives.
struct DeployNoticeView: View {

    // MARK: - Stored properties

    /// Red while Deploy cannot be pressed, the triangle for a warning
    /// (`problemMarks`, ruling 278.1).
    let mark: StatusColour

    let title: String
    let message: String
    let buttonTitle: String
    let identifier: String
    let buttonIdentifier: String
    let press: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            HStack(alignment: .firstTextBaseline) {
                Image(systemName: mark.symbolName)
                    .foregroundStyle(mark.style)
                    // Decorative: the words beside it say it all (#993, D20).
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 2) {
                    Text(title)
                        .font(.callout)
                        .bold()
                    Text(message)
                        .font(.callout)
                }
                Spacer()
                Button(buttonTitle) {
                    press()
                }
                .accessibilityIdentifier(buttonIdentifier)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            .accessibilityElement(children: .contain)
            .accessibilityIdentifier(identifier)
            Divider()
        }
    }
}
