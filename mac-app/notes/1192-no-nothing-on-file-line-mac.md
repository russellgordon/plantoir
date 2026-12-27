**Invariant:** when nothing is on file about when a section meets, Class Dates and the assistant's offer show no line saying so; a command that needs the dates still says why.

# No "Nothing on file says when … meets." (#1192, ruling 231.3, Mac)

- `AssistToolRunner.readRememberedTimetable` was the only place that made the line. It offers Class Dates with no reason now.
- The window and the offer already leave the line out when there is none, with no space kept for it (`AssistToolRunnerTests.testNoGapIsLeftWhereTheLineWas`). `SectionScheduleSheet.swift` is not touched: tree seventeen (ruling 225.4) shows the title alone there when there is no reason, and nothing more is needed when the two join.
- The assistant's own answer, "I don't know when ICS3U Section 1 meets yet. …", is unchanged.
- `AssistDatesOfferView` is no longer private, so the test can measure it.

HIG, Sheets, read live 2026-12-25: "A sheet helps people perform a scoped task that’s closely related to their current context." It says nothing about a line under the title.

Windows never had the line. Nothing to copy; its check is that no such line is added, and that a command that needs the dates still says why.
