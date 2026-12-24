import XCTest
@testable import QuartzTeachers

/// What greys Deploy, and the banner that says why (#1129): every case of
/// `contracts/shared-rules.json` → `deployTokens.deployGreyed`.
@MainActor
final class DeployAccountNeedTests: XCTestCase {

    // MARK: - Functions

    func section() throws -> [String: Any] {
        let tokens: [String: Any] = try SharedRulesContractTests.section("deployTokens")
        return try XCTUnwrap(tokens["deployGreyed"] as? [String: Any])
    }

    func testEveryGreyingCase() throws {
        let cases: [[String: Any]] = try XCTUnwrap(try section()["cases"] as? [[String: Any]])
        XCTAssertFalse(cases.isEmpty)
        for testCase in cases {
            let name: String = try XCTUnwrap(testCase["name"] as? String)
            let tokens: [String: String] = try XCTUnwrap(testCase["tokens"] as? [String: String])
            let need: DeployAccountNeed? = DeployAccountNeed.first(
                deployTypes: try XCTUnwrap(testCase["destinations"] as? [String]),
                accountID: try XCTUnwrap(testCase["accountID"] as? String),
                cloudflareToken: try XCTUnwrap(DeployAccountNeed.TokenState(rawValue: tokens["cloudflare"] ?? "")),
                netlifyToken: try XCTUnwrap(DeployAccountNeed.TokenState(rawValue: tokens["netlify"] ?? ""))
            )
            let expect: [String: Any] = try XCTUnwrap(testCase["expect"] as? [String: Any])
            XCTAssertEqual(need != nil, expect["greyed"] as? Bool, name)
            XCTAssertEqual(need?.kind.rawValue, expect["banner"] as? String, name)
            if let need {
                XCTAssertEqual(need.destination.serviceName, expect["service"] as? String, name)
            }
        }
    }

    func testTheBannersAreTheContracts() throws {
        let banners: [String: [String]] = try XCTUnwrap(try section()["banners"] as? [String: [String]])
        XCTAssertEqual(banners.count, DeployAccountNeed.Kind.allCases.count)
        for kind in DeployAccountNeed.Kind.allCases {
            let words: (title: String, message: String) = DeployAccountNeed.words(for: kind)
            XCTAssertEqual(banners[kind.rawValue], [words.title, words.message], kind.rawValue)
            let need: DeployAccountNeed = DeployAccountNeed(kind: kind, destination: .netlify)
            XCTAssertFalse((need.title + need.message).contains("{"), kind.rawValue)
        }
    }

    /// A token that cannot use the account does not grey Deploy, and an
    /// answer that is no answer never does.
    func testTheStateEachAnswerLeaves() {
        func state(_ answer: String, _ problem: String? = nil) -> DeployAccountNeed.TokenState {
            return DeployAccountNeed.tokenState(
                from: DeployTokenAnswer(saved: true, answer: answer, endsOn: nil, problem: problem, unreachable: [])
            )
        }
        XCTAssertEqual(state("notSaved"), .notSaved)
        XCTAssertEqual(state("accepted"), .saved)
        XCTAssertEqual(state("refused", "tokenExpired"), .refused)
        XCTAssertEqual(state("refused", "tokenCannotUseAccount"), .saved)
        XCTAssertEqual(state("unheard"), .unknown)
        XCTAssertEqual(state(DeployTokenAnswer.notAnsweredWord), .unknown)
    }
}
