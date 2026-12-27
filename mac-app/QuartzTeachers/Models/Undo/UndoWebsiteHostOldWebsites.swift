import Foundation

/// The real web host as the list of old websites uses it (#723): the same
/// DELETE as after an Undo of Roll Over (`askForTheDeletion`), with
/// Cloudflare's own reasons kept when it refuses.
nonisolated extension UndoWebsiteHostOverHTTPS: OldWebsiteHost {

    // MARK: - Functions

    func whyTheOldWebsiteWasNotDeleted(name: String) async -> OldWebsiteNotDeleted? {
        let asked: (whyNot: String?, answer: (status: Int, data: Data)?) = await askForTheDeletion(
            destination: "cloudflare_pages", site: name
        )
        return UndoWebsiteHostOverHTTPS.oldWebsiteNotDeleted(whyNot: asked.whyNot, answer: asked.answer)
    }

    /// What Cloudflare's answer means: nil when the website is gone.
    /// Cloudflare can report a failure inside a 200 (`whenItFails.rule`), so
    /// a 2xx whose body says `success` is false is a refusal.
    static func oldWebsiteNotDeleted(whyNot: String?, answer: (status: Int, data: Data)?) -> OldWebsiteNotDeleted? {
        var why: String? = whyNot
        if why == nil, let answer, answer.status != 404, saysItFailed(answer.data) {
            why = "the host answered \(answer.status)"
        }
        guard let why else {
            return nil
        }
        return OldWebsiteNotDeleted(why: why, cloudflareSaid: messages(in: answer?.data))
    }

    /// Whether an answer's body says `success` is false; one with no such
    /// body does not.
    static func saysItFailed(_ data: Data) -> Bool {
        guard let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let success = object["success"] as? Bool else {
            return false
        }
        return !success
    }

    /// Each `errors[].message` of a Cloudflare answer, in its order; none
    /// when there is no answer or it holds none.
    static func messages(in data: Data?) -> [String] {
        guard let data,
              let object = (try? JSONSerialization.jsonObject(with: data)) as? [String: Any],
              let errors = object["errors"] as? [Any] else {
            return []
        }
        var messages: [String] = []
        for error in errors {
            guard let fields = error as? [String: Any], let message = fields["message"] as? String else {
                continue
            }
            let said: String = message.trimmingCharacters(in: .whitespacesAndNewlines)
            if !said.isEmpty {
                messages.append(said)
            }
        }
        return messages
    }
}
