import Foundation

/// Whether a page shows a YouTube or Vimeo video: an address the class website
/// makes a player of, written as a picture (`contracts/shared-rules.json` →
/// `videoEmbeds`). The addresses are those of the site's own `videoRules.js` →
/// `playerFor`.
nonisolated enum VideoAddresses {

    // MARK: - Stored properties

    /// A picture: its words, which may hold brackets of their own, then its
    /// address, in angle brackets (1) or not (2), and a title.
    private static let picture: NSRegularExpression? = try? NSRegularExpression(
        pattern: #"(?<!\\)!\[(?:[^\[\]\\]|\\.|\[[^\[\]]*\])*\]\([ \t]*(?:<([^<>\n]*)>|([^\s<>()]+))"#
            + #"(?:\s+(?:"[^"]*"|'[^']*'|\([^()]*\)))?\s*\)"#
    )

    private static let atYouTube: String =
        #"(?i)^(?:(?:https?:)?//)?(?:[a-z0-9-]+\.)*(?:youtube(?:-nocookie|kids|education)?\.com|youtube\.googleapis\.com|youtu\.be)/"#

    /// The site's own pattern, its video's id (1) eleven characters long.
    private static let youTubeVideo: NSRegularExpression? = try? NSRegularExpression(
        pattern: #"^.*(?:youtu.be/|v/|u/[A-Za-z0-9_]/|embed/|watch\?v=|&v=)([^#&?]*).*"#
    )

    private static let shortOrLive: String = #"^/(?:shorts|live)/[A-Za-z0-9_-]{11}/?$"#

    // MARK: - Functions

    /// Whether the page shows a video, outside its code and comments.
    static func areOn(_ text: String) -> Bool {
        guard text.contains("]("), let picture else {
            return false
        }
        let notALink: [NSRange] = MarkdownCode.notALinkRanges(in: text)
        let whole: NSString = text as NSString
        for match in MarkdownCode.matches(of: picture, in: text, outside: notALink) {
            let inBrackets: NSRange = match.range(at: 1)
            let address: NSRange = inBrackets.location == NSNotFound ? match.range(at: 2) : inBrackets
            if hasAPlayer(whole.substring(with: address)) {
                return true
            }
        }
        return false
    }

    /// Whether the website makes a player of this address.
    static func hasAPlayer(_ address: String) -> Bool {
        let read: URLComponents? = URLComponents(string: address)
        let scheme: String = (read?.scheme ?? "").lowercased()
        let host: String = (read?.host ?? "").lowercased()
        let isOnTheWeb: Bool = scheme == "https" || scheme == "http"
        if let read, isOnTheWeb, ["vimeo.com", "www.vimeo.com", "player.vimeo.com"].contains(host) {
            return isOneVimeoVideo(read, host: host)
        }
        return isAYouTubePlayer(address, path: isOnTheWeb ? read?.path : nil, host: host)
    }

    private static func isAYouTubePlayer(_ address: String, path: String?, host: String) -> Bool {
        if !holds(atYouTube, in: address) {
            return false
        }
        if holds("[?&]list=", in: address) {
            return true
        }
        if let path, host == "youtube.com" || host.hasSuffix(".youtube.com"), holds(shortOrLive, in: path) {
            return true
        }
        let whole: NSRange = NSRange(location: 0, length: address.utf16.count)
        guard let video = youTubeVideo?.firstMatch(in: address, range: whole) else {
            return false
        }
        return video.range(at: 1).length == 11
    }

    private static func isOneVimeoVideo(_ address: URLComponents, host: String) -> Bool {
        var parts: [String] = []
        for part in address.path.split(separator: "/") {
            parts.append(String(part))
        }
        var privacyPart: String?
        if host == "player.vimeo.com" {
            if parts.count != 2 || parts[0] != "video" || !isANumber(parts[1]) {
                return false
            }
        } else if let first = parts.first, isANumber(first), parts.count <= 2 {
            privacyPart = parts.count == 2 ? parts[1] : nil
        } else if !isAVideoInAGroup(parts) {
            return false
        }
        if privacyPart == nil {
            for part in (address.percentEncodedQuery ?? "").split(separator: "&") {
                if part.hasPrefix("h=") && part.count > 2 {
                    privacyPart = String(part.dropFirst(2))
                    break
                }
            }
        }
        guard let privacyPart else {
            return true
        }
        return holds("^[A-Za-z0-9]+$", in: privacyPart)
    }

    /// A video inside a channel, a group or a showcase, or on the page its
    /// owner manages it from. After that last one's number comes the privacy
    /// part or the name of a settings page, which is not asked about.
    private static func isAVideoInAGroup(_ parts: [String]) -> Bool {
        if parts.count == 3 && parts[0] == "channels" {
            return isANumber(parts[2])
        }
        if parts.count == 4 && parts[0] == "groups" && parts[2] == "videos" {
            return isANumber(parts[3])
        }
        if parts.count == 4 && parts[0] == "showcase" && parts[2] == "video" {
            return isANumber(parts[3])
        }
        if (parts.count == 3 || parts.count == 4) && parts[0] == "manage" && parts[1] == "videos" {
            return isANumber(parts[2])
        }
        return false
    }

    private static func isANumber(_ part: String) -> Bool {
        return holds("^[0-9]+$", in: part)
    }

    private static func holds(_ pattern: String, in text: String) -> Bool {
        return text.range(of: pattern, options: .regularExpression) != nil
    }
}
