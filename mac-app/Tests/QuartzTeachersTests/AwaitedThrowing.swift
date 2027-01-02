import XCTest

/// `XCTAssertThrowsError` for work that is awaited, which XCTest has none of.
@MainActor
func assertThrowsWhenAwaited(
    _ work: @MainActor () async throws -> Void, _ message: String = "", file: StaticString = #filePath, line: UInt = #line,
    check: @MainActor (any Error) -> Void = { (_: any Error) in }
) async {
    do {
        try await work()
    } catch {
        check(error)
        return
    }
    XCTFail("nothing was thrown. " + message, file: file, line: line)
}
