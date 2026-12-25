---
id: my-progress
checked: 2.0.0
covers:
- contracts/shared-rules.json
- contracts/file-formats.json
- scripts/my_progress.py
- mac-app/QuartzTeachers/Views/CourseSettings/MyProgressSettingsView.swift
keywords:
- progress
- My Progress
- success criteria
- test of success
- tests of success
- learning goals
- tick box
- tick boxes
- checklist
- track progress
- self-assessment
- I can
- heading
- headings
- turn off My Progress
description: Tick boxes under a success-criteria heading give a section's website a My Progress page that counts each student's ticks in their own browser.
---
Students can tick boxes under a page's success criteria, and a page named My Progress counts their ticks. A section's website gets that page when your pages have such boxes. This page says what to write, how to choose the headings that count, and how to leave the page out.

## Write the success criteria

1. In Obsidian, open a page that students can see.
2. Add a heading named Success criteria, Test of success or Tests of success. These three count until you choose headings of your own, as described below. Capital letters do not matter, and a colon or other mark at the end is ignored.
3. Under the heading, type the criteria as a checklist:

```text wrap
## Success criteria

- [ ] I can name the parts of a circuit.
- [ ] I can explain why a switch stops the current.
```

4. Preview the section. If a preview is already running, choose {{menu:rebuildPreview}}.

{{picture:my-progress-1}}
alt: A page in Obsidian with a Success criteria heading and tick boxes under it.

The heading must be a heading of the page itself. A heading inside a box or a list does not count.

## Choose the headings that count

Your pages may use other words, such as I can or Learning goals. Give Plantoir your headings in the course's settings.

1. In the sidebar, select the course itself, not one of its sections. Its settings show in the window.
2. Find the part named {{control:courseSettingsMyProgressPart}}. It comes after {{control:courseSettingsMarksPart}}.
3. Look at the list named {{control:myProgressHeadings}}. Until you add a heading, it shows the three headings above in grey.
4. Press the + button. A new row opens for typing.
{{mac}}
5. Type the heading and press Return. The row takes its place in the list, in alphabetical order.
{{/mac}}

{{windows}}
5. Type the heading and press Enter. The row takes its place in the list, in alphabetical order.
{{/windows}}

Your headings replace the three in grey. If you add I can and still want Success criteria to count, add Success criteria as well.

{{mac}}
- **To change a heading**, double-click its row, type, and press Return. Escape leaves the heading as it was.
- **To remove a heading**, select its row and press the - button. Plantoir does not ask first. When you remove the last one, the three headings in grey show again.
- **A heading that is already in the list** is not added twice. The row stays open and is marked, and a sentence under the list names the heading it repeats. Type a different heading.
{{/mac}}

{{windows}}
- **To change a heading**, double-click its row, or select it and press F2. Then type, and press Enter. Escape leaves the heading as it was.
- **To remove a heading**, select its row and press the - button. Plantoir does not ask first. When you remove the last one, the three headings in grey show again.
- **A heading that is already in the list** is not added twice. The row stays open and is marked, and a sentence under the list names the heading it repeats. Type a different heading.
{{/windows}}

Each change is saved as you make it. To take one back, choose {{menu:editUndo}}.

## Leave the My Progress page out

1. Open the course's settings, as in the steps above.
2. In the part named {{control:courseSettingsMyProgressPart}}, turn off {{control:myProgressInclude}}.

No section of the course then gets the page. The tick boxes on your pages still work for students.

While the switch is off, the list of headings is greyed and cannot be changed. Your headings are kept, and they show as before when you turn the switch on again.

A preview that is already running keeps the settings it started with, and a website changes when its section is next deployed. See [Change a course's settings](page:course-settings).

## What the website gains

The section's website gains a page named {{control:myProgressTitle}} when two things are true. The switch {{control:myProgressInclude}} is on, as it is in a new course. At least one page that students can see has a box under a heading that counts. Plantoir makes the page when the website is made.

- It is listed first in Key Links.
- It is pinned in the sidebar.
- A section with no such box has no {{control:myProgressTitle}} page.

If your course has a page of its own named My Progress at the top of the course folder, yours is used. Plantoir writes nothing over it. Capital letters in the name do not matter.

## What students see

On each page, a student ticks the boxes under the success criteria. [Checklists students tick](page:task-boxes) says how the boxes work.

The {{control:myProgressTitle}} page counts the boxes that student has ticked. The counts are given page by page, grouped by the class that first linked each page. The page begins:

{{say:shared-rules#myProgress.words.intro}}

Two menus at the top show less of the page. The totals and the counts change with them.

- **The first menu** starts at All Units. A student can choose one unit instead. If your course uses another word, such as Thread, the menu uses it too. A club has no units, so its page does not have this menu.
- **The second menu** starts at {{control:myProgressAllDates}}. A student can choose {{control:myProgressLast7Days}}, {{control:myProgressLast30Days}} or {{control:myProgressCustomDates}}. The last one adds two boxes, for the first and the last date.

A page goes by the date of the class it is grouped under. A page that no class links has no date, so it shows only when both menus show everything. If no class on your website has boxes that count, or links a page that has them, the menus are not there.

Students can print the page with the browser's own Print command. It prints as it shows, with the student's own ticks.

{{picture:my-progress-2}}
alt: The My Progress page on the class website, with a count of ticked boxes for each page.

Nothing reaches you. You cannot see a student's ticks or counts.

## What a student may notice

The ticks are kept in one browser, for one website.

- Another computer or another browser starts without the student's ticks.
- If you change the first line of a criterion, its box goes back to how you wrote it.
- If you rename or move a page, every box on it goes back to how you wrote it.

A box written as `- [ ]`, as in the example above, is empty.

## If it does not work

- **The website has no My Progress page.** Check that {{control:myProgressInclude}} is on in the course's settings. Check the heading's words against the list of headings there. Check that the page with the boxes is published for this section. See [Publish or hide pages for a section](page:publish-pages).
- **The My Progress page says this:**
  {{say:shared-rules#myProgress.words.unreadable}}
  The website was opened as a file on a computer. Open it from its web address.
