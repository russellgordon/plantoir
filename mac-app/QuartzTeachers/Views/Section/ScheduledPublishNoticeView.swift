import SwiftUI

/// What a teacher sees when a publish that was set to happen on its own has
/// something to report — a red notice when an overnight run failed, an orange
/// one when it was never started, and a green one when it got through.
///
/// At the TOP of the section, above the console, because a teacher opening a
/// section after a failed overnight publish is looking for why their site is
/// out of date — and the console below is about what they are doing now, not
/// about what happened while they were asleep.
///
/// Its own view, with nothing read from the environment and Dismiss handed in
/// as a closure, so a test can put it in a hosting view of a known width and
/// MEASURE it. That is the same arrangement, for the same reason, as
/// `CloudSyncNoticeContentView` — and the reason is
/// `ProgressViewSizeTests.heightClaimedWhenSqueezed`, which is what catches a
/// sentence in here going rigid again.
struct ScheduledPublishNoticeView: View {

    // MARK: - Stored properties

    /// The run being reported, as it was written down.
    let outcome: ScheduledPublishOutcome.Stopped

    /// The course code the sentence names.
    let course: String

    /// The section number the sentence names.
    let sectionNumber: Int

    /// What Dismiss does.
    let dismiss: () -> Void

    // MARK: - Computed properties

    /// The mark the notice wears: red for a deploy that failed, the triangle
    /// for one that Plantoir did not start (`problemMarks`, ruling 278.2). A
    /// success is news rather than a problem, so it is green and quiet.
    var mark: StatusColour {
        if outcome.kind.isAFailure {
            return .blocking
        }
        if outcome.kind.needsAttention {
            return .warning
        }
        return .finished
    }

    /// The band's own colour is its mark's. The
    /// band is this colour at 12% over the window (#994, measured with the
    /// caution orange): the triangle on it is 5.05:1 in Light (5.85:1 with
    /// Increase Contrast), 6.05:1 in Dark (6.54:1), and the band's words
    /// 12.61:1 in Light and 9.75:1 in Dark. The system orange's triangle was
    /// 2.09:1 on the same band in Light. The green tick on its own band
    /// (#1005) is 5.56:1 in Light over a white window (4.78:1 over #ECECEC);
    /// the system green's was 2.01:1. The red circle on its own band is
    /// 5.18:1 in Light (6.73:1 with Increase Contrast) and 5.82:1 in Dark
    /// (6.32:1), worked out from the Color Sets.
    var bandColour: Color {
        return mark.color
    }

    /// The sentence itself, which lives in `ScheduledPublishOutcome` because
    /// both apps say one thing about one problem.
    var sentence: String {
        let whatHappened: String = ScheduledPublishOutcome.sentence(
            for: outcome, course: course, section: sectionNumber
        )
        // The first run after an update says how much longer it took (#836).
        if let longer = LongerScheduledDeploy.afterwardsSentence(for: outcome) {
            return whatHappened + " " + longer
        }
        return whatHappened
    }

    // MARK: - Body

    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            Image(systemName: mark.filledSymbolName)
                .foregroundStyle(bandColour)
                .accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 4) {
                // No `fixedSize` on this sentence, on purpose — the rule
                // `CloudSyncNoticeView` and `WebPreviewView.sizeThatFits`
                // already state: never make a wrapping text's height RIGID
                // inside a view a split-view column can measure. A text told
                // to keep its vertical size answers with the lines it needs
                // at the width it is PROPOSED, and the split view measures a
                // column by proposing next to no width at all — where this
                // sentence wraps to a character per line and claimed over
                // 1,800 points. The column took that as its height, the
                // window's content grew past the window, and the sidebar and
                // the console both slid out of the visible band, leaving a
                // teacher a blank window the morning after an overnight
                // publish. Measured, and pinned by `ProgressViewSizeTests`.
                Text(sentence)
                // The DATE as well as the day: a record can sit for a week
                // if nobody dismisses it and no later run gets through, and
                // "Tuesday 6:30 AM" with no date is a teacher wondering
                // WHICH Tuesday.
                Text(outcome.when, format: .dateTime.weekday(.wide).day().month().hour().minute())
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            Spacer(minLength: 8)
            // Dismissing is the mac's own addition. Windows clears this only
            // when a later scheduled run gets through, which leaves the message
            // standing after a teacher has already fixed the problem by hand —
            // and the next run that would clear it could be a week away.
            Button("Dismiss") {
                dismiss()
            }
            .accessibilityIdentifier("dismissStoppedPublish")
        }
        .padding(12)
        // `ignoresSafeAreaEdges: []` — the colour stops at the band's own
        // edges, and that is not a tidiness preference.
        //
        // `.background(_:)` ignores EVERY safe-area edge by default, so this
        // fill reached up into the top safe area, which on macOS is the strip
        // the window's toolbar sits in. A toolbar is a translucent material
        // that samples whatever is behind it, so the band tinted the toolbar
        // green — which is what Russell photographed on 2026-09-19, and the
        // only way the band's colour can get up there at all. The band itself
        // is laid out below the toolbar either way; it is the BACKGROUND, not
        // the layout, that bled.
        //
        // **Do not delete this on the strength of a clean screenshot**, and
        // that warning is measured rather than cautious. A review of this
        // change rendered the content view — which under a full-size content
        // window includes the strip behind the titlebar — and read the top
        // rows back: with the DEFAULT background the green is painted up there
        // in BOTH the old arrangement and the new one, and with
        // `ignoresSafeAreaEdges: []` nothing is painted there at all. So
        // moving the band above the stack did not stop the bleed; this did.
        // Whether the bleed SHOWS depends on the state of the toolbar's
        // material: two captures of the same shape on the pre-#219 build
        // disagree, one grey and one green. A toolbar that looks right in a
        // screenshot is therefore not evidence that the background is clipped.
        //
        // Measured after this change, dark and light, with a preview showing
        // and without: the toolbar above the detail column is identical with a
        // band and without one — a mean of (34.7, 34.7, 34.7) in dark and
        // (240.7, 240.7, 240.7) in light over 2,812 points sampled between
        // x = 350 and x = 1090 and y = 6 and y = 44 in window coordinates.
        .background(bandColour.opacity(0.12), ignoresSafeAreaEdges: [])
        // `.contain` BEFORE the identifier (#366, the rule of #353): SwiftUI
        // applies an identifier on a stack to every element inside it, and the
        // inner identifier (dismissStoppedPublish) never reaches the tree.
        .accessibilityElement(children: .contain)
        .accessibilityIdentifier("stoppedPublishNotice")
    }
}
