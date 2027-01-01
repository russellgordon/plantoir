import Foundation

/// What `read_guide` answers (#1243): a guide the app ships, for an assistant
/// that cannot open the guide's file, a long one in numbered parts because an
/// assistant may be shown only so much of one answer. The sentences are
/// `assist-cases.json` → `outsideAssistantTools.guides`, the same on both
/// computers.
nonisolated enum AssistGuides {

    // MARK: - Types

    enum Answer: Equatable, Sendable {

        /// The guide's text, or one part of it with the lines that say so.
        case guide(String)

        /// Why there is no text, in words for the assistant.
        case notHandedOver(String)
    }

    // MARK: - Stored properties

    /// The longest a part's own text may be, in UTF-16 units, as Windows counts.
    static let partCharacters: Int = 20_000

    /// Closes the last part of a guide in parts.
    static let thatIsAll: String = "That is the whole guide."

    // MARK: - Functions

    /// The answer for one name and part, counted from 1. `guidanceURL` is the app's own
    /// `support/agent_guidance`, nil in an app built without it. The name is
    /// only ever compared with the guides there are, never made into a path.
    static func answer(forGuide asked: String, part: Int = 1, in guidanceURL: URL?) -> Answer {
        let name: String = asked.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let guidanceURL else {
            return .notHandedOver(couldNotRead(name))
        }
        let guideFolders: [URL] = AgentGuidance.skillFolders(in: guidanceURL)
        if guideFolders.isEmpty {
            return .notHandedOver(couldNotRead(name))
        }
        var names: [String] = []
        for folder in guideFolders {
            names.append(folder.lastPathComponent)
            if folder.lastPathComponent == name {
                let file: URL = folder.appendingPathComponent("SKILL.md")
                guard let guideText = try? String(contentsOf: file, encoding: .utf8) else {
                    return .notHandedOver(couldNotRead(name))
                }
                let guideParts: [String] = parts(of: guideText, atMost: partCharacters)
                if part < 1 || part > guideParts.count {
                    return .notHandedOver(noSuchPart(ofGuide: name, parts: guideParts.count))
                }
                return .guide(said(part, of: guideParts, guide: name))
            }
        }
        return .notHandedOver(noSuchGuide(name, guides: names))
    }

    /// The part a call asks for: the first when it is left out or null, and 0,
    /// which is no part, for anything that is not a whole number.
    static func partAsked(_ value: Any?) -> Int {
        guard let value, !(value is NSNull) else {
            return 1
        }
        if let number = value as? NSNumber {
            return Int(exactly: number.doubleValue) ?? 0
        }
        if let words = value as? String {
            return Int(words.trimmingCharacters(in: .whitespaces)) ?? 0
        }
        return 0
    }

    /// The guide's text in order, cut only where a section starts, each part
    /// taking as many whole sections as fit. Joined, they are the text again.
    static func parts(of guideText: String, atMost limit: Int) -> [String] {
        var found: [String] = []
        var current: String = ""
        for section in sections(of: guideText) {
            if !current.isEmpty && current.utf16.count + section.utf16.count > limit {
                found.append(current)
                current = ""
            }
            current += section
        }
        found.append(current)
        return found
    }

    /// The text before the first `## ` line, then each `## ` line with what
    /// follows it. One inside a code block is part of the block.
    private static func sections(of guideText: String) -> [String] {
        var found: [String] = []
        var current: String = ""
        var openFence: String? = nil
        let lines: [String] = guideText.components(separatedBy: "\n")
        for (index, line) in lines.enumerated() {
            if openFence == nil && line.hasPrefix("## ") && !current.isEmpty {
                found.append(current)
                current = ""
            }
            openFence = fence(after: line, whenOpen: openFence)
            current += line
            if index < lines.count - 1 {
                current += "\n"
            }
        }
        found.append(current)
        return found
    }

    /// The code fence still open after `line`, nil when there is none.
    private static func fence(after line: String, whenOpen openFence: String?) -> String? {
        let words: String = line.trimmingCharacters(in: .whitespaces)
        guard let mark = words.first, mark == "`" || mark == "~" else {
            return openFence
        }
        let run: String = String(words.prefix { character in
            return character == mark
        })
        let rest: Substring = words.dropFirst(run.count)
        if let openFence {
            let closes: Bool = run.hasPrefix(openFence) && rest.isEmpty
            return closes ? nil : openFence
        }
        let opens: Bool = run.count >= 3 && !rest.contains("`")
        return opens ? run : nil
    }

    /// One part as it is handed over. A guide in one part has nothing added.
    private static func said(_ part: Int, of guideParts: [String], guide: String) -> String {
        let partText: String = guideParts[part - 1]
        if guideParts.count == 1 {
            return partText
        }
        let closing: String = part == guideParts.count ? thatIsAll : moreToRead(guide: guide, next: part + 1)
        return opening(part, of: guideParts.count, guide: guide) + "\n\n" + partText + "\n" + closing
    }

    // MARK: - Functions: the sentences

    static func opening(_ part: Int, of parts: Int, guide: String) -> String {
        return "Part \(part) of \(parts) of the guide \(guide)."
    }

    static func moreToRead(guide: String, next: Int) -> String {
        return "This is not the whole guide. Before you write anything, call read_guide again with guide "
             + "\(guide) and part \(next)."
    }

    static func noSuchPart(ofGuide guide: String, parts: Int) -> String {
        if parts == 1 {
            return "The guide \(guide) is all in one part. Ask for part 1."
        }
        return "The guide \(guide) has \(parts) parts. Ask for a part from 1 to \(parts)."
    }

    /// A name that is no guide's: the right names, one on each line.
    static func noSuchGuide(_ asked: String, guides: [String]) -> String {
        var lines: [String] = ["There is no Plantoir guide called “\(asked)”. The guides are:"]
        for guide in guides {
            lines.append("- \(guide)")
        }
        return lines.joined(separator: "\n")
    }

    static func couldNotRead(_ guide: String) -> String {
        return "Plantoir could not read its own copy of the guide “\(guide)”. The same guide is in the "
             + "working folder, at .agents/skills/\(guide)/SKILL.md."
    }
}
