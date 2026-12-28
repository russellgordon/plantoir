import SwiftUI

/// The banner on a section only some of whose last change was made (#1068,
/// page four, drawing 25c, with the triangle since ruling 278.5): it stays
/// until Put Everything Back or Finish has worked. No `fixedSize` on the sentence, as for every notice in this column
/// (`DeployedFolderNoticeView`).
struct ChangeLeftPartWayNoticeView: View {

    // MARK: - Stored properties

    let title: String

    /// False while the course is being deployed, a button is at work or the
    /// folder's drive is not connected.
    let canPress: Bool

    let putEverythingBack: () -> Void
    let finish: () -> Void

    // MARK: - Body

    var body: some View {
        VStack(spacing: 0) {
            HStack(alignment: .firstTextBaseline) {
                Image(systemName: StatusColour.warning.symbolName)
                    .foregroundStyle(StatusColour.warning.style)
                    // Decorative: the words beside it say it all.
                    .accessibilityHidden(true)
                Text(title)
                    .font(.callout)
                    .accessibilityIdentifier("changeLeftPartWayNotice")
                Spacer()
                Button(ChangeLeftPartWay.Wording.putEverythingBackButton) {
                    putEverythingBack()
                }
                .disabled(!canPress)
                .accessibilityIdentifier("changeLeftPartWayPutBack")
                Button(ChangeLeftPartWay.Wording.finishButton) {
                    finish()
                }
                .prominentButton(isEnabled: canPress)
                .accessibilityIdentifier("changeLeftPartWayFinish")
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            Divider()
        }
    }
}

extension SectionDetailView {

    // MARK: - Computed properties

    /// This section's own change left part way, or nothing; and what there is
    /// to say once a button here has worked, on the window: an alert, or for
    /// several pages a sheet with a table.
    var changeLeftPartWayNotice: some View {
        VStack(spacing: 0) {
            changeLeftPartWayBanner
        }
        // The change may be a Publish from Links to Hidden Pages, whose
        // answer is one of its files: put back, that line comes back, and
        // finished, it goes, whoever did it.
        .onChange(of: changeOnTheBanner?.id) {
            refreshEditedMarker()
            // Its pages may be ones it hides, too (#1222).
            reloadTheFindings()
        }
        .stoppedChangeAlert(anotherProgramsChange, leave: {
            anotherProgramsChange = nil
            // What waited for this alert to go (`showAnythingWaiting`).
            showAnythingWaiting()
            showAVerbResultIfWaiting()
        }, tryAgain: {
        })
        .versionsKeptSheet($versionsKept, whenGone: {
            showAnythingWaiting()
            showAVerbResultIfWaiting()
        })
    }

    private var changeOnTheBanner: ChangeLeftPartWay? {
        guard let folder = workspace.workspaceURL?.path else {
            return nil
        }
        return ChangesLeftPartWay.shared.change(
            folderPath: folder, courseCode: course.code, sectionNumber: sectionNumber
        )
    }

    @ViewBuilder
    private var changeLeftPartWayBanner: some View {
        if let change = changeOnTheBanner {
            ChangeLeftPartWayNoticeView(
                title: change.title,
                canPress: ChangesLeftPartWay.shared.canBeSettledNow(change) && !workspace.folderIsAway,
                putEverythingBack: {
                    Task { @MainActor in
                        sayWhatWasKept(await ChangesLeftPartWay.shared.putEverythingBack(change))
                    }
                },
                finish: {
                    Task { @MainActor in
                        sayWhatWasKept(await ChangesLeftPartWay.shared.finish(change))
                    }
                }
            )
        }
    }

    // MARK: - Functions

    private func sayWhatWasKept(_ change: ChangeLeftPartWay?) {
        guard let kept = change?.anotherProgramsVersion else {
            return
        }
        if kept.isSaidInATable {
            versionsKept = kept
        } else {
            anotherProgramsChange = StoppedChange(kept)
        }
    }
}
