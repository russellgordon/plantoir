import Foundation

/// What `read_guide` answers (#1243): a guide the app ships, whole, for an
/// assistant that cannot open the guide's file. The sentences are
/// `assist-cases.json` → `outsideAssistantTools.guides`, the same on both
/// computers.
nonisolated enum AssistGuides {

    // MARK: - Types

    enum Answer: Equatable, Sendable {

        /// The guide's whole text.
        case guide(String)

        /// Why there is no text, in words for the assistant.
        case notHandedOver(String)
    }

    // MARK: - Stored properties

    /// What Claude Code reads in a listed tool's `_meta`.
    static let largestAnswerKey: String = "anthropic/maxResultSizeChars"

    // MARK: - Functions

    /// The answer for one name. `guidanceURL` is the app's own
    /// `support/agent_guidance`, nil in an app built without it. The name is
    /// only ever compared with the guides there are, never made into a path.
    static func answer(forGuide asked: String, in guidanceURL: URL?) -> Answer {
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
                return .guide(guideText)
            }
        }
        return .notHandedOver(noSuchGuide(name, guides: names))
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
