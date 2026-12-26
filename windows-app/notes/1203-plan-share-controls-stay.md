# The sharing controls under a unit plan (#1203)

The controls never left the tab. Once the browser puts the plan's page in the accessibility tree (seen after 3 seconds and after 125), UI Automation's search of the whole window ends with that page, so what comes after the web view is not found. Measured on a Windows virtual machine: at that moment and after it the share bar was still the web view's next sibling, and still what is at its place on the screen.

- **Mend:** the window tests' search (`DrivenApp.FirstPastWebViews`) goes on after a web view, for `Find`, `FindOrNull` and `AssertAbsent`.
- **Not taken:** a group round the web view (measured: no help), and the bar before the plan in the tree (measured: found for 150 seconds, but it would be read before the plan).
- **Tests:** `PastWebViewsRuleTests`; `PlanningTabUiTests.TheSharingControlsAreFoundOnceThePlansPageIsInTheTree`.
- **The size tests** (`InTheSmallestWindow…`, `AtTheLargestText…`) measure each control once the keyboard on it has brought it into sight. Measured at 225% text: the Tab key scrolls the bar to the control it reaches; UI Automation's own Focus did not, and what is scrolled out of sight has no box.
- **In the app:** `PlanningTabView.BringIntoSight`: what takes the keyboard, however it came to it, comes into sight; a press moves nothing.
- **Open in Browser's test** deletes its page only once the first press is over; a page gone earlier greys the button, as it should.
