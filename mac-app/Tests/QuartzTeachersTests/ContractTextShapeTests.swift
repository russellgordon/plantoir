import XCTest
@testable import QuartzTeachers

/// The two things the Fable sweep of #866 found the contract writer doing
/// without a word: deleting an authored key that `generated.keys` named, and
/// re-sorting a whole file whose only fault was its whitespace. Both tests go
/// through calls that existed before the fix (`AppRulesContract.write(into:)`
/// and `ContractText.encode`), so each is red on the code before it.
@MainActor
final class ContractTextShapeTests: XCTestCase {

    // MARK: - Functions

    /// A `generated.keys` that names an AUTHORED key stops the run, names the
    /// key, and leaves the file as it was. Before the fix the key was deleted
    /// and the run answered as if it had written an ordinary file.
    func testAnAuthoredKeyNamedInGeneratedKeysIsRefusedAndKept() throws {
        let folder: URL = FileManager.default.temporaryDirectory
            .appendingPathComponent("ContractTextShapeTests-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer {
            try? FileManager.default.removeItem(at: folder)
        }
        let committedText: String = """
        {
          "generated" : {
            "keys" : [
              "credentialRequests",
              "milestones",
              "linkRules"
            ]
          },
          "linkRules" : {
            "why" : "a rule written by hand"
          },
          "note" : "A test file."
        }

        """
        let url: URL = folder.appendingPathComponent(AppRulesContract.fileName)
        try Data(committedText.utf8).write(to: url)

        let answer: String = AppRulesContract.write(into: folder)

        XCTAssertTrue(answer.hasPrefix("Could not write the app rules"), answer)
        XCTAssertTrue(answer.contains("linkRules"), answer)
        XCTAssertEqual(String(decoding: try Data(contentsOf: url), as: UTF8.self), committedText)
    }

    /// A committed file with CRLF line ends, a blank line between members and
    /// a space after a member's comma keeps its authored keys in the committed
    /// order: only the stray whitespace goes. Before the fix any one of the
    /// three sent the whole file to the sorted encoding.
    func testStrayWhitespaceDoesNotReSortTheFile() throws {
        let committedLines: [String] = [
            "{",
            "  \"zebra\" : {",
            "    \"why\" : \"written first by its author\"",
            "  }, ",
            "",
            "  \"apple\" : [",
            "    \"written second\"",
            "  ]",
            "}",
            "",
        ]
        let committed: Data = Data(committedLines.joined(separator: "\r\n").utf8)
        let value: [String: Any] = try XCTUnwrap(
            try JSONSerialization.jsonObject(with: committed) as? [String: Any]
        )

        let written: String = String(
            decoding: try ContractText.encode(value, keepingTheTextOf: committed), as: UTF8.self
        )

        let expected: String = """
        {
          "zebra" : {
            "why" : "written first by its author"
          },
          "apple" : [
            "written second"
          ]
        }

        """
        XCTAssertEqual(written, expected)
    }

    /// No top-level key is both a readout the app writes and text a person
    /// wrote (#948). The writer keeps text one top-level key at a time, so a
    /// mixed key would be rewritten whole when its readout moved. Checked on
    /// every place that lists the hand-written keys by name: the note inside
    /// `assist-cases.json`, and `contracts/README.md` for both files.
    func testNoKeyIsListedAsBothGeneratedAndHandWritten() throws {
        let casesNote: String = try generatedEntry(of: AssistContract.casesFileName).note
        let readme: String = try String(
            contentsOf: AssistContractTests.contractsFolder().appendingPathComponent("README.md"), encoding: .utf8
        )
        let casesRow: String = try XCTUnwrap(
            line(containing: "**Hand-written intent.**", in: readme), "README.md has no row of hand-written keys"
        )
        let handWritten: [(place: String, file: String, keys: [String])] = [
            (
                place: "the note in assist-cases.json", file: AssistContract.casesFileName,
                keys: commaSeparatedNames(
                    in: try part(of: casesNote, from: "Every other top-level key — ", upTo: " — is hand-written")
                )
            ),
            (
                place: "README.md's table", file: AssistContract.casesFileName,
                keys: namesInBackticks(in: try part(of: casesRow, from: "| ", upTo: " | **Hand-written"))
            ),
            (
                place: "README.md's paragraph on app-rules.json", file: AppRulesContract.fileName,
                keys: namesInBackticks(in: try part(of: readme, from: "both overwritten; ", upTo: " are authored and"))
            ),
        ]
        for (place, file, keys) in handWritten {
            XCTAssertGreaterThan(keys.count, 1, "\(place) names no hand-written keys, so this checks nothing")
            let generatedKeys: [String] = try generatedEntry(of: file).keys
            XCTAssertFalse(generatedKeys.isEmpty, "\(file) names no generated keys, so this checks nothing")
            for key in keys {
                XCTAssertFalse(
                    generatedKeys.contains(key),
                    "\(file): \"\(key)\" is in generated.keys and \(place) lists it as hand-written. A key is one or "
                    + "the other: move the hand-written part to a top-level key of its own."
                )
            }
        }
    }

    // MARK: - Functions: helpers

    /// The `generated` entry of a committed contract file.
    private func generatedEntry(of file: String) throws -> (keys: [String], note: String) {
        let data: Data = try Data(contentsOf: AssistContractTests.contractsFolder().appendingPathComponent(file))
        let contents: [String: Any] = try XCTUnwrap(try JSONSerialization.jsonObject(with: data) as? [String: Any])
        let generated: [String: Any] = try XCTUnwrap(contents["generated"] as? [String: Any], "\(file) has no generated")
        return (
            keys: try XCTUnwrap(generated["keys"] as? [String], "\(file) has no generated.keys"),
            note: try XCTUnwrap(generated["note"] as? String, "\(file) has no generated.note")
        )
    }

    private func line(containing words: String, in text: String) -> String? {
        for line in text.components(separatedBy: "\n") {
            if line.contains(words) {
                return line
            }
        }
        return nil
    }

    private func part(of text: String, from start: String, upTo end: String) throws -> String {
        let opening: Range<String.Index> = try XCTUnwrap(text.range(of: start), "\"\(start)\" is not there any more")
        let rest: Substring = text[opening.upperBound...]
        let closing: Range<String.Index> = try XCTUnwrap(rest.range(of: end), "\"\(end)\" is not there any more")
        return String(rest[..<closing.lowerBound])
    }

    private func commaSeparatedNames(in text: String) -> [String] {
        var names: [String] = []
        for piece in text.components(separatedBy: ",") {
            names.append(piece.trimmingCharacters(in: .whitespacesAndNewlines))
        }
        return names
    }

    private func namesInBackticks(in text: String) -> [String] {
        var names: [String] = []
        for (index, piece) in text.components(separatedBy: "`").enumerated() {
            // Between an opening backtick and its closing one.
            if index % 2 == 1 {
                names.append(piece)
            }
        }
        return names
    }
}
