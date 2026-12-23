import SwiftUI

/// A small likeness of the top-left corner of one section's website (#986).
///
/// A picture drawn from a value: it reads no page and shows no web page, and
/// it keeps the scheme's light colours in Dark Mode, as a photograph would.
/// Its words are sizes of a drawing, so they do not follow the text size; the
/// section's name under it does.
struct SectionPreviewThumbnail: View {

    // MARK: - Stored properties

    let look: SectionPreviewLook

    /// The likeness's size; the words run past its right edge, as they do in
    /// the corner of a page.
    static let size: CGSize = CGSize(width: 283, height: 150)
    static let cornerRadius: CGFloat = 7

    // MARK: - Computed properties

    var textColour: Color {
        return Color(hexString: look.textHex)
    }

    var linkColour: Color {
        return Color(hexString: look.linkHex)
    }

    /// The website's sidebar: its title, the search box and the list.
    var sidebar: some View {
        VStack(alignment: .leading, spacing: 5) {
            Text(look.siteTitle)
                .font(FontChoiceEditorView.previewFont(family: look.headerFont, size: 12).weight(.bold))
                .foregroundStyle(linkColour)
                .minimumScaleFactor(0.75)
            Text(CourseSettingsWording.sectionPreviewSearch)
                .opacity(0.75)
                .padding(.horizontal, 5)
                .padding(.vertical, 1)
                .frame(maxWidth: .infinity, alignment: .leading)
                .overlay {
                    RoundedRectangle(cornerRadius: 3).strokeBorder(.black.opacity(0.2))
                }
            ForEach(CourseSettingsWording.sectionPreviewSidebar, id: \.self) { name in
                Text(name)
            }
        }
        .font(FontChoiceEditorView.previewFont(family: look.bodyFont, size: 10))
        .lineLimit(1)
        .frame(width: 88, alignment: .leading)
    }

    /// The front page: its title and two lines.
    var page: some View {
        VStack(alignment: .leading, spacing: 7) {
            Text(look.pageTitle)
                .font(FontChoiceEditorView.previewFont(family: look.headerFont, size: 17).weight(.bold))
            Text(line(CourseSettingsWording.sectionPreviewWelcome, link: CourseSettingsWording.sectionPreviewWelcomeLink))
            Text(line(CourseSettingsWording.sectionPreviewStart, link: CourseSettingsWording.sectionPreviewStartLink))
        }
        .font(FontChoiceEditorView.previewFont(family: look.bodyFont, size: 11))
        .fixedSize(horizontal: false, vertical: true)
        .frame(width: 300, alignment: .leading)
    }

    // MARK: - Body

    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            sidebar
            page
        }
        .foregroundStyle(textColour)
        .padding(.top, 13)
        .padding(.leading, 11)
        .frame(
            width: SectionPreviewThumbnail.size.width, height: SectionPreviewThumbnail.size.height,
            alignment: .topLeading
        )
        .background(Color(hexString: look.backgroundHex))
        .clipShape(RoundedRectangle(cornerRadius: SectionPreviewThumbnail.cornerRadius))
        .environment(\.colorScheme, .light)
    }

    // MARK: - Functions

    /// A line with some of its words drawn as a link.
    func line(_ words: String, link: String) -> AttributedString {
        var drawn: AttributedString = AttributedString(words)
        if let linkRange = drawn.range(of: link) {
            drawn[linkRange].foregroundColor = linkColour
            drawn[linkRange].underlineStyle = .single
        }
        return drawn
    }
}
