# The sharing controls under a unit plan (#1203)

The controls never left the tab. Once the browser puts the plan's page in the accessibility tree (seen after 3 seconds and after 125), UI Automation's search of the whole window ends with that page, so what comes after the web view is not found. Measured on a Windows virtual machine: at that moment and after it the share bar was still the web view's next sibling, and still what is at its place on the screen.

- **Mend:** the window tests' search (`DrivenApp.FirstPastWebViews`) goes on after a web view, for `Find`, `FindOrNull` and `AssertAbsent`.
- **Not taken:** a group round the web view (measured: no help), and the bar before the plan in the tree (measured: found for 150 seconds, but it would be read before the plan).
- **Tests:** `PastWebViewsRuleTests`; `PlanningTabUiTests.TheSharingControlsAreFoundOnceThePlansPageIsInTheTree`.
- **The size tests** (`InTheSmallestWindow…`, `AtTheLargestText…`) measure each control when the Tab key itself has reached it (Shift+Tab for the first). Measured at 225% text, with no scrolling code of Plantoir's: every Tab and every Shift+Tab through the share bar brought the control it reached into sight, from the web view and from the folder trail too. That is WinUI's own (`ScrollViewer.BringIntoViewOnFocusChange`, true unless set).
- **Not in the app:** a handler that scrolled to whatever took the keyboard. After a mouse click, WinUI gives what UI Automation's Focus chose the focus state `Pointer`, so the handler could not tell it from a press, and for the keys it did what WinUI does already. The tests had used Focus, which is no key.
- **Open in Browser's test** deletes its page only once the first press is over; a page gone earlier greys the button, as it should.
