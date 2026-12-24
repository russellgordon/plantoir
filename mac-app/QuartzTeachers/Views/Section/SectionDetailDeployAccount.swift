import SwiftUI

/// What a section says when a deploy needs something from Settings, or its
/// custom address cannot be one (#1129). Both are banners above the site;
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
        if deployRun.wentOutWithACustomAddressThatCannotBeOne && savedCustomAddressCannotBeOne {
            DeployNoticeView(
                title: DeployAccountWording.customAddressTitle(course: course.displayCode, section: sectionNumber),
                message: DeployAccountWording.customAddressMessage,
                buttonTitle: DeployAccountWording.customAddressButton,
                identifier: "customAddressNotValidNotice",
                buttonIdentifier: "customAddressOpenCourseSettings"
            ) {
                workspace.selection = SidebarSelection.course(course.code)
            }
        }
    }

    /// Whether the settings file holds a custom address for this section that
    /// cannot be an address, for a place the course deploys to.
    var savedCustomAddressCannotBeOne: Bool {
        guard let saved = CourseConfiguration.decodedDictionary(course.configuration.lastSavedData) else {
            return false
        }
        return SectionDetailView.customAddressCannotBeOne(
            in: CourseConfiguration(values: saved, lastSavedData: course.configuration.lastSavedData),
            section: sectionNumber
        )
    }

    // MARK: - Functions

    static func customAddressCannotBeOne(in configuration: CourseConfiguration, section: Int) -> Bool {
        for destination in configuration.allDeployDestinations {
            let stored: String = configuration.customDomain(forSection: section, destinationType: destination.type)
            if !CourseConfiguration.canBeAnAddress(CourseConfiguration.normalizedCustomDomain(stored)) {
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
                Image(systemName: "exclamationmark.triangle")
                    .foregroundStyle(StatusColour.warning.style)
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
