import XCTest
@testable import QuartzTeachers

/// Said by `errorThrown(by:)` when the act threw nothing, so a check of
/// the error it expected fails.
struct NothingWasThrown: Error, Equatable {}

/// What an awaited act threw, or `NothingWasThrown`: the async form of
/// `XCTAssertThrowsError`, for Rename Course since it became `async`
/// (#899 pm-5), which XCTest's own assertion cannot await.
@MainActor
func errorThrown(by act: () async throws -> Void) async -> Error {
    do {
        try await act()
        return NothingWasThrown()
    } catch {
        return error
    }
}
