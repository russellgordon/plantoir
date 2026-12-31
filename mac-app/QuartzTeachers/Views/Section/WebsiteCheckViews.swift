import SwiftUI

/// The website check in words (#1233): how far it is, with Cancel, and then
/// what it found, in one quiet line. Under the website's address when a deploy
/// ends, and inside `WebsiteCheckBand` when the teacher asked for it.
///
/// The Human Interface Guidelines, Progress indicators: "When possible, use a
/// determinate progress indicator" and "If people can interrupt a process
/// without causing negative side effects, include a Cancel button."
struct WebsiteCheckLines: View {

    // MARK: - Stored properties

    let run: WebsiteCheckRun

    // MARK: - Body

    var body: some View {
        switch run.state {
        case .idle:
            EmptyView()
        case .starting:
            progress(page: nil, count: nil)
        case .checking(let page, let count):
            progress(page: page, count: count)
        case .ended(.finished(let count)):
            VStack(alignment: .leading, spacing: 4) {
                ForEach(WebsiteCheckWording.summary(count), id: \.self) { line in
                    Text(line)
                        .foregroundStyle(.secondary)
                }
            }
            .accessibilityIdentifier("websiteCheckSummary")
        case .ended(.cancelled):
            // The teacher pressed Cancel: there is nothing to tell them.
            EmptyView()
        case .ended(.notReached):
            FailedLine(words: WebsiteCheckWording.websiteNotReached)
                .accessibilityIdentifier("websiteCheckNotReached")
        }
    }

    // MARK: - Functions

    private func progress(page: Int?, count: Int?) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            if let page, let count {
                Text(WebsiteCheckWording.progress(page: String(page), count: String(count)))
                ProgressView(value: Double(page - 1), total: Double(count))
            } else {
                ProgressView()
                    .progressViewStyle(.linear)
            }
            HStack {
                Spacer()
                Button(WebsiteCheckWording.cancel) {
                    run.cancel()
                }
                .accessibilityIdentifier("websiteCheckCancelButton")
            }
        }
        .accessibilityIdentifier("websiteCheckProgress")
    }
}

/// Section ▸ Check Website's place (304.4): above the section's tabs, so it is seen
/// over a preview, the Coverage tab and the Problems tab alike.
struct WebsiteCheckBand: View {

    // MARK: - Stored properties

    let run: WebsiteCheckRun
    let title: String

    // MARK: - Body

    var body: some View {
        if run.state != .ended(.cancelled) {
            VStack(alignment: .leading, spacing: 0) {
                VStack(alignment: .leading, spacing: 8) {
                    HStack {
                        Text(title)
                            .font(.headline)
                        Spacer()
                        if !run.isRunning {
                            Button(WebsiteCheckWording.done) {
                                run.clearTheEnding()
                            }
                            .accessibilityIdentifier("websiteCheckDoneButton")
                        }
                    }
                    if let address = run.address {
                        Link(address.absoluteString, destination: address)
                            .accessibilityIdentifier("websiteCheckAddress")
                    }
                    WebsiteCheckLines(run: run)
                }
                .padding(12)
                Divider()
            }
        }
    }
}
