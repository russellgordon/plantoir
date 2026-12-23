import XCTest

/// Scrolling a form until a control is on screen, shared by every UI test
/// class: XCUITest does not scroll a SwiftUI form by itself, and a click on a
/// control below the window fails with "Unable to find hit point" (#982).
extension XCTestCase {

    // MARK: - Functions

    /// Scroll the form under the pointer until `target` sits inside the
    /// window with `margin` points to spare below it — "on screen" by a
    /// sliver is a picture with the subject cut off at the bottom edge. It gives
    /// up after 40 steps; `linesAStep` sets how far each goes, for a long form.
    /// `topMargin` is for a form in a sheet: a control inside the window but
    /// under the sheet's own heading is not on screen, and a click there
    /// presses nothing.
    func scrollForm(
        in application: XCUIApplication, until target: XCUIElement,
        margin: CGFloat = 140, topMargin: CGFloat = 0, linesAStep: Int32 = 4
    ) -> Bool {
        let window: XCUIElement = application.windows.firstMatch
        // Judged by the frame alone: a table (or a row in one) can be on
        // screen and still report itself not hittable, and waiting for that
        // scrolled the curriculum table 1,900 points past the window. An
        // element off screen reports a zero frame outside the window.
        func placed() -> Bool {
            guard target.exists else {
                return false
            }
            let frame: CGRect = target.frame
            return window.frame.contains(frame) && frame.maxY <= window.frame.maxY - margin
                && frame.minY >= window.frame.minY + topMargin
        }
        for _ in 0..<40 {
            if placed() {
                return true
            }
            // A real scroll-wheel event, posted where the pointer is. Neither
            // scroll(byDeltaX:deltaY:) nor swipeUp() moves these SwiftUI forms
            // (measured again 2026-09-27: the curriculum table stayed 950
            // points below the window through 25 swipes). The pointer is put
            // over the form first — the right-hand part of the window, clear
            // of the sidebar — because a wheel event scrolls what is under it.
            let overForm: XCUICoordinate = window.coordinate(withNormalizedOffset: CGVector(dx: 0.62, dy: 0.55))
            overForm.hover()
            // Back up when the target has gone past the top of the window.
            var isAbove: Bool = target.exists && target.frame.height > 0 && target.frame.maxY < window.frame.minY + 60
            if topMargin > 0, target.exists, target.frame.height > 0, target.frame.minY < window.frame.minY + topMargin {
                isAbove = true
            }
            scrollWheel(lines: isAbove ? linesAStep : -linesAStep)
            Thread.sleep(forTimeInterval: 0.35)
        }
        return placed()
    }

    /// One scroll-wheel event at the pointer; negative lines scroll down.
    func scrollWheel(lines: Int32) {
        let event: CGEvent? = CGEvent(scrollWheelEvent2Source: nil, units: .line, wheelCount: 1,
                                      wheel1: lines, wheel2: 0, wheel3: 0)
        event?.post(tap: .cghidEventTap)
    }
}
