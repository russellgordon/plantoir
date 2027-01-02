import SwiftUI

/// The end-date warning for a Cloudflare or GitHub token on a section's
/// Deploy screen (#696, #1275). Shown only when the course deploys there and
/// the end date Plantoir last read is under 30 days away or past.
extension SectionDetailView {

    // MARK: - Types

    /// One service's warning.
    struct DeployTokenEndWarning: Equatable, Identifiable {

        // MARK: - Stored properties

        let destination: DeployTokenDestination
        let sentence: String

        // MARK: - Computed properties

        var id: String {
            return destination.rawValue
        }
    }

    // MARK: - Computed properties

    /// The warnings there are, one for each service at the most.
    var deployTokenEndWarnings: [DeployTokenEndWarning] {
        var warnings: [DeployTokenEndWarning] = []
        for destination in DeployTokenDestination.thatSayWhenATokenEnds {
            // Not under a banner that already sends the teacher to the same
            // place about the same service.
            if deployAccountNeed?.destination == destination {
                continue
            }
            let sentence: String? = SectionDetailView.deployTokenEndWarning(
                about: destination,
                destinations: course.configuration.allDeployDestinations,
                rememberedEndsOn: DeployTokenEndReport.kept(for: destination, in: AppSettings.shared),
                now: Date(),
                timeZone: TimeZone.current
            )
            if let sentence {
                warnings.append(DeployTokenEndWarning(destination: destination, sentence: sentence))
            }
        }
        return warnings
    }

    /// The notices, when there are any.
    @ViewBuilder
    var deployTokenEndNotice: some View {
        ForEach(deployTokenEndWarnings) { warning in
            DeployTokenEndNoticeView(sentence: warning.sentence) {
                SettingsPane.select(.deploying)
                openSettings()
            }
        }
    }

    // MARK: - Functions

    /// Whether any of a course's destinations is the service's.
    static func deploys(
        to service: DeployTokenDestination, _ destinations: [CourseConfiguration.DeployDestination]
    ) -> Bool {
        for destination in destinations {
            if destination.type == service.deployTargetType {
                return true
            }
        }
        return false
    }

    /// A service's warning for a course with these destinations: only when
    /// one of them is that service's, and only when the remembered end date
    /// is under 30 days away or past.
    static func deployTokenEndWarning(
        about service: DeployTokenDestination,
        destinations: [CourseConfiguration.DeployDestination],
        rememberedEndsOn: String,
        now: Date,
        timeZone: TimeZone
    ) -> String? {
        if !deploys(to: service, destinations) {
            return nil
        }
        return DeployTokenWording.deployScreenWarning(
            for: service, rememberedEndsOn: rememberedEndsOn, now: now, timeZone: timeZone
        )
    }
}
