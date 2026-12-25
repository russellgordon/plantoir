import SwiftUI

/// The status of every configured destination in a multi-destination
/// deploy, shown above that run's own progress view. Only appears once a
/// course has more than one destination — a course with exactly one (the
/// overwhelming majority) never shows this at all, and the progress panel
/// beneath it looks exactly as it always has.
struct DeployDestinationChecklist: View {

    // MARK: - Stored properties

    let legs: [MultiDestinationDeployRunner.Leg]

    // MARK: - Body

    var body: some View {
        HStack(spacing: 16) {
            ForEach(legs) { leg in
                HStack(spacing: 4) {
                    Image(systemName: DeployDestinationChecklist.symbolName(for: leg))
                        .fontWeight(DeployDestinationChecklist.weight(for: leg))
                        .foregroundStyle(DeployDestinationChecklist.tint(for: leg))
                        // The state in words as well as colour (#993, D19):
                        // VoiceOver reads "Netlify, Done" rather than a
                        // symbol's name.
                        .accessibilityLabel(Text(DeployDestinationChecklist.stateName(
                            isFinished: leg.isFinished,
                            succeeded: leg.succeeded,
                            isRunning: leg.runner.isRunning
                        )))
                    Text(DeployCommand.destinationDescription(for: leg.destination))
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                .accessibilityElement(children: .combine)
                .accessibilityIdentifier("deployDestinationStatus-\(leg.destination.type)")
            }
        }
        .padding(.horizontal, 12)
        .padding(.top, 10)
    }

    // MARK: - Functions

    static func symbolName(for leg: MultiDestinationDeployRunner.Leg) -> String {
        if leg.isFinished {
            // A plain tick and a plain cross, as on Windows (rulings 223.14
            // and 225.G3); the red circle is the outcome line's below.
            return leg.succeeded ? "checkmark" : "xmark"
        }
        return leg.runner.isRunning ? "arrow.triangle.2.circlepath.circle.fill" : "circle"
    }

    /// The tick and the cross are one weight, heavy enough to be seen without
    /// a circle round them (ruling 225.G3). The other two marks are as they were.
    static func weight(for leg: MultiDestinationDeployRunner.Leg) -> Font.Weight {
        return leg.isFinished ? .bold : .regular
    }

    /// What a destination's symbol means, in a word, for VoiceOver (#993,
    /// D19). The same four states `symbolName(for:)` draws.
    static func stateName(isFinished: Bool, succeeded: Bool, isRunning: Bool) -> String {
        if isFinished {
            if succeeded {
                return AccessibilityNames.destinationDone
            }
            return AccessibilityNames.destinationFailed
        }
        if isRunning {
            return AccessibilityNames.destinationDeploying
        }
        return AccessibilityNames.destinationWaiting
    }

    static func tint(for leg: MultiDestinationDeployRunner.Leg) -> AnyShapeStyle {
        if leg.isFinished {
            if leg.succeeded {
                return AnyShapeStyle(StatusColour.finished.style)
            }
            // The cross is the colour of ordinary words, as on Windows
            // (ruling 223.14): its shape says the place failed.
            return AnyShapeStyle(Color.primary)
        }
        if leg.runner.isRunning {
            return AnyShapeStyle(DeployingSymbolColour.color)
        }
        return AnyShapeStyle(Color.secondary)
    }
}
