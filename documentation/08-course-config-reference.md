# 8. `course_config.json` Reference

[◀ Previous: Deployment](07-deployment.md) · [Back to index](README.md) · [Next: The macOS App ▶](09-mac-app.md)

`courses/<CODE>/course_config.json` is the single source of truth for a
course. It is **written** by the setup wizard
([`setup_course.py`](04-course-setup.md)) — and, for one kind of course only,
by the macOS app from scratch: a class imported from the older
folder-per-class layout has no settings file at all, so the importer writes
one (see "Reference courses" below) — **read and auto-extended** by the
build ([`build_site.py`](05-build-pipeline.md) appends newly discovered
folders/files, and never touches `hidden`), and **statically imported** by the patched Explorer
components at Quartz build time
([customizations C2-1](06-quartz-customizations.md#c2-applied-on-every-build)).

A representative example:

```json
{
  "course_code": "ICS3U",
  "course_name": "Introduction to Computer Science",
  "custom_short_name": "",
  "locale": "en-US",
  "emojis": { "sections": { "section1": "🖥️", "section3": "🔬" } },
  "num_sections": 2,
  "section_numbers": [1, 3],
  "shared_folders": ["Concepts", "Examples", "Exercises", "Ontario Curriculum", "Tutorials"],
  "shared_files": ["Learning Goals.md"],
  "per_section_folders": ["All Classes"],
  "per_section_files": ["Key Links.md"],
  "hidden": ["Ontario Curriculum", "Learning Goals.md", "Media"],
  "expandable": ["Concepts", "Examples", "Exercises", "Tutorials"],
  "expandOnFolderClick": false,
  "footer_html": "…licence notice…",
  "show_reading_time": false,
  "fonts": {
    "default": { "header": "Montserrat", "body": "Lora", "code": "JetBrains Mono" },
    "sections": { "section1": { "header": "Montserrat", "body": "Lora", "code": "JetBrains Mono" } }
  },
  "show_section_marker": { "sections": { "section1": true, "section3": false } },
  "show_grade_in_title": { "sections": { "section1": true, "section3": false } },
  "color_schemes": { "section1": "nordic-frost", "section3": "mlb-toronto-blue-jays" },
  "custom_domains": { "sections": { "section1": { "netlify": "ics3u.myschool.ca" } } }
}
```

## Key-by-key

| Key | Type | Written by | Consumed by | Meaning |
|---|---|---|---|---|
| `course_code` | string | setup | build | Uppercased code, e.g. `ICS3U`. The 4th character, if a digit, encodes grade (1→9 … 4→12) and selects "course mode"; a non-digit (e.g. `CODING`) selects "club mode". |
| `course_name` | string | setup | setup (starting titles) + build (computed landing title, every build) | Human name. The build recomputes each section's landing title from it every time, so renames reach the site. **Cleaned where it is read** (#780): a control character becomes a space and a bidirectional control is removed, by both apps and the shared Python; see "Control characters in `course_name`" below. |
| `custom_short_name` | string | setup (club mode only) | build | ≤ 12-char label shown beside the header emoji instead of the course code: for a course recorded as a club whatever its code, and for any other whose code has no grade in it (`contracts/shared-rules.json` → `clubShortLabel.onTheWebsite`). Empty → the code, in capitals; setup never fills an empty one in. **Cleaned where it is read** (#822), by the course name's rule; see "Control characters in `course_name`" below. Then written into the title as an escaped string, so a quote or a backslash reads back as typed (#871). |
| `locale` | string | setup | build → `quartz.config.ts` | One of Quartz's 27 locale codes; drives UI strings ([teacher-customized](06-quartz-customizations.md#d-locale-files-replaced-at-build-time)) and date formats. |
| `emojis.sections.section<N>` | string | setup | build (page title) | Single emoji per section, e.g. `"📚"`. Legacy `emojis.default` is honoured as a fallback. **Cleaned where it is read** (#822), as `course_name` is. |
| `num_sections` | int | setup | setup (prompt default) + build and launchers (fallback when `section_numbers` is absent) | Count of sections; normalized to `len(section_numbers)`. |
| `section_numbers` | int[] | setup | build (validation); `preview.ps1` also checks it host-side and asks | The teacher's actual timetable section numbers, e.g. `[1,3,4]`. Only these sections can be built or deployed. |
| `shared_folders` | string[] | setup + build discovery | build | Course-root folders copied into every section's site. `Media` never appears here (symlinked instead). A file in them that is not a page reaches the website only when a published page uses it (#901). |
| `shared_files` | string[] | setup + build discovery | build | Course-root loose `.md` files copied into every section's site. |
| `per_section_folders` | string[] | setup + build discovery | build | Folder names expected inside each `section<N>/`, copied only into that section's site. |
| `per_section_files` | string[] | setup + build discovery | build | Loose `.md` files inside each `section<N>/`. |
| `hidden` | string[] | setup + the apps ONLY — the build never changes it (#265); it adds `Media`, `Curriculum Coverage.md` and every other coverage map's file (#128) to the sidebar's list in memory, never to this file | build → Explorer omit set | Items filtered out of the sidebar. Still built, linkable, and searchable. Each entry is the STORED name of a TOP-LEVEL item — a file with `.md` (`"Key Links.md"`), a folder by name (`"Tasks"`) — matched ignoring case and Unicode normalisation; a name without `.md` also hides `<name>.md`; nothing nested is hidden by a name. Contract: `file-formats.json` → `sidebarHiding`. |
| `expandable` | string[] | setup + build discovery | patched Explorer (statically imported) | Folders rendered as collapsible trees; all other folders render as plain links to their index page. |
| `expandOnFolderClick` | bool | setup | build → `folderClickBehavior` + `data-expand-on-navigate` | `true`: clicking a folder name expands it. `false` (default): name navigates; only the chevron expands. |
| `footer_html` | string | setup | build → `Footer.tsx` | Raw HTML injected into every page's footer, written as an escaped string literal (#871, [Quartz customizations](06-quartz-customizations.md) → "Settings written inside a TypeScript string"). |
| `show_reading_time` | bool | setup | build → `ContentMeta.tsx` | Show "N min read" on pages. |
| `fonts.default` / `fonts.sections.section<N>` | object | setup | build → `quartz.config.ts` typography | `header`, `body`, `code` font family names (a font Plantoir offers, any other Google font by name, or a system stack; the site carries its own copy, #566). Section entry wins over default. |
| `show_section_marker.sections.section<N>` | bool | setup | build (page title + computed landing title) | Whether the header shows `S<N>` and the computed landing title carries ", Section N". The build also accepts several legacy shapes (plain bool, flat map, alternate key names). |
| `show_grade_in_title.sections.section<N>` | bool (default `true`) | app (New Course and per-section settings), and setup for a new club with no settings saved yet, which starts with it off (#1185, ruling 238.6; `contracts/shared-rules.json` → `wizard.clubToggle.gradeInTitle`). Adding a section, in the app or by setup, saves it as off when every section the course has is saved as off (`.addingASection`). Otherwise setup only honours an existing value when generating a section's starting `index.md` title | build (computed landing title) | Whether the landing title leads with the grade ("Grade 11 …"). Deliberately literal — the switch alone decides; the app shows an orange warning when the name already contains the grade label. A legacy course-wide bool is honoured. |
| `color_schemes.section<N>` | string | setup, either app's per-section settings | build → `quartz.config.ts` colors + social card | Scheme id from `support/colour_schemes.json` (43 offered, 44 entries). **One scheme has two ids** (#891): Grove Colours is `grove-colours` for every new pick and, for courses that chose it before 2.0.0, the older id that named a school. The older entry is kept with `"listed": false` and `"sameAs": "grove-colours"`, the same name and the same colours, so a course that stores it looks the same and is never rewritten; the pickers show it only to a section whose own scheme it is, in Grove Colours' place (`shared-rules.json` → `colourSchemePicker`). It cannot be removed without rewriting those courses' files, which was ruled out. The section's social sharing card is drawn in this scheme too. A FLAT map, with no `sections` level. In `contracts/file-formats.json` → `courseConfigKeys` since 2026-09-29 (#373's plan): the mac read it by subscript, so the key count never saw it. |
| `custom_domains.sections.section<N>` | object (per-destination-type map, e.g. `{"netlify": "…", "cloudflare_pages": "…"}`) | app (Advanced, per-section settings — one field per configured destination) | app (published-site links, per destination) + `build_site.py` (baseUrl, via the PRIMARY destination's own entry only — one build's sitemap/RSS/social-card links can only follow one domain; read through `custom_domains.for_destination`, #904) | The teacher's own domain for ONE destination of the section's published site. Links after a deploy swap that destination's own host for it (path preserved, https) — never another destination's. An OLDER shape (a bare string, from before a course could have more than one destination) is still read, as the domain for whichever destination is currently primary (`deploy_target`), never a folder's, which has no address. Any other shape is no domain (`customDomainReading`, #904). The domain itself must already be configured with that host (Netlify/Cloudflare Pages) — this key only changes what Plantoir LINKS to. Entries are normalized (scheme and path stripped) on the way in. |
| `prepopulate_example_content` | bool | setup | setup (remembered on a re-run) | Whether the teacher took the ready-made payload for this course code. |
| `use_skeleton` | bool | setup | setup (remembered on a re-run) | Whether the teacher took the subject skeleton instead. Mutually exclusive with the key above — a course gets one starting content source or neither. Offered for a code whose prefix has a family AND whose teacher is NOT taking the ready-made payload, which is the 39 payload codes as well as the ~1,900 without one: both apps wrote `false` for a payload code whatever the teacher chose until 2026-09-21, so declining the ready-made pages gave empty folders ([#248](https://github.com/russellgordon/plantoir/issues/248); 18 pages against the skeleton's 47, measured on ICS4U). |
| `include_curriculum_pages` | bool | setup | setup | Whether the curriculum pages written for this course code come with it — every expectation as its own page, and what the coverage map is built from. TWO starting points reach them since [#251](https://github.com/russellgordon/plantoir/issues/251) (2026-09-22): the teacher TAKING the payload gets its Curriculum folder, and the teacher who DECLINES the payload but keeps the subject's skeleton gets those same pages installed into the skeleton's Curriculum folder (ICS4U 2 pages to 61, MCMPR11 to 59 British Columbia standards, ICS2O — no payload — unchanged at 2). Declining it strips the `%%curriculum-start%%`…`%%curriculum-end%%` passages from every payload page and unlinks inline expectation references. |
| `include_curriculum_coverage` | bool (default `true`) | setup | build | Whether the generated coverage maps are produced — ONE switch for every map (#128): `Curriculum Coverage` and one `<Folder> Coverage` per further declared curriculum folder. A club (#267) is created with it `false` and no Curriculum folder; a teacher who turns it on later in Course Settings gets the build-health advisory `curriculumCoverageFoundNothing` until a curriculum folder with pages exists — advisory and correct, not a fault. |
| `curriculum_connections` | `"listed"` or `"folded"` (absent means `"listed"`) | setup, for a NEW course only ([#1070](https://github.com/russellgordon/plantoir/issues/1070), ruling 138): `"folded"` when the course has no page of its own yet, settings written first by an app's new-course window included; an existing course records nothing and stays listed in full. Course Settings' radio is each app's half | setup (`install_payload_file`, which turns each shipped page's Curriculum connection into a box); both apps (`CourseConfiguration.curriculumConnections`; `CourseConfiguration.CurriculumConnections`), for the page to duplicate in a folder added later |
| `include_my_progress` | bool, or a per-section map (default `true`) | Course Settings' **Include the My progress page** ([#595](https://github.com/russellgordon/plantoir/issues/595)), which writes a plain boolean and so replaces a per-section map | build (`build_site.resolve_include_my_progress`); both apps (`CourseConfiguration.includesMyProgress(inSection:)`; `CourseConfiguration.IncludesMyProgress`) | Whether a section gets the **My Progress** page and its Key Links entry (#545). Read EXACTLY as `include_curriculum_coverage` is read (`_resolve_section_switch`, ruling F4 on the #545 plan review): a boolean, or a map whose `sections.section<N>`, then `section<N>`, then `default` decides; absent, or a map that says nothing about the section, is TRUE — and any other value is its truth value, so the string `"false"` reads as on, as it does for the sibling. On does not mean a page: a section also needs a page students can see with a task item under a success-criteria heading (`shared-rules.json` → `myProgress.gate`). [`06`](06-quartz-customizations.md) → L. |
| `success_criteria_headings` | string[] or absent | Course Settings' **Success criteria headings** (#595): only the teacher's own rows, alphabetical; the last one removed leaves an empty list | build (`my_progress.headings_from`); both apps (`CourseConfiguration.successCriteriaHeadings`; `CourseConfiguration.SuccessCriteriaHeadings`, which answers the three defaults for a teacher with none) | The headings whose task items My Progress counts (#545). A list with at least one heading that is not blank REPLACES the three defaults (`Test of success`, `Tests of success`, `Success criteria` — `myProgress.headings.defaults`); absent, not a list, or nothing but blanks means the defaults; entries that are not strings are left out. Compared case-insensitively with trailing punctuation ignored and curly quotes made straight (`myProgress.headings.rule`). |
| `curriculum_folders` | string[] or absent | setup (the manifest's one folder, for a course with nothing recorded), either app's "Curriculum folders" checkboxes, and a rename in Course Settings | build, both apps | The course's curriculum folders in its own order (#128). Each one holding an expectation page gets a coverage map; the FIRST is the primary, whose map keeps the title `Curriculum Coverage`, and every other is `<Folder> Coverage`. Read unioned with the legacy `curriculum_folder` (the list first). ABSENT means none declared: the build maps the one folder the old scan finds (alphabetically first top-level folder mentioning `curriculum` that holds a page) — not additive. A setup re-run keeps a saved list exactly. Contract: `file-formats.json` → `courseConfigKeys`, `shared-rules.json` → `specialNames.curriculumFoldersResolution`; the deep dive is `05-build-pipeline.md` → "The curriculum coverage maps". |
| `curriculum_folder` | string or null | LEGACY in meaning, still WRITTEN: whenever `curriculum_folders` is written (setup, either app's checkboxes, a rename) it names the list's FIRST (primary) folder | build, both apps | One curriculum folder's name. Still read forever, unioned after `curriculum_folders`, so a folder an older Plantoir wrote down still counts. Written beside the list for the other direction (Russell's ruling on the #128 review): an older Plantoir on a second Mac reads only this key, and without it a primary folder renamed to a name without "curriculum" would leave that Mac publishing no map. A course with only this key keeps it as it is; setup no longer writes it from the manifest over a name a rename had recorded. |
| `class_folder` | string or null | setup, and a rename in Course Settings | build, both apps | Which per-section folder holds this course's class pages. **Absent falls back to the GUESS** — the first per-section folder whose name contains `class`, else the first, else the literal `All Classes` — which is what every course made before 2026-09-01 relies on. The key exists because the guess quietly decided what a teacher was allowed to CALL the folder: somebody whose vocabulary is "Thread 2, Day 3" would sensibly call it `All Days`, and the guess would then point the next-class button and the coverage map at whatever folder happened to be first. **A rename writes this key even on a course that never had one**, because a rename is the one moment Plantoir witnesses the change. A stale name loses to the guess; a name differing only in case yields the folder LIST's spelling, because file paths are built from the answer. **A club (#267) writes the name the teacher chose — `All Meetings` by default — and `setup_course.py` keeps a RECORDED name on a re-run** rather than rebuilding it from the guess, which reads `["Resources", "All Meetings"]` as `Resources` (measured). |
| `unit_word` | string | setup (new courses); Course Settings → Rename… (a course in use — both apps; Windows since 2026-09-30, [#158](https://github.com/russellgordon/plantoir/issues/158)); Import Courses for Reference… for a class kept a website folder per class (#256, only when its class pages agree on one word) | build, both apps | What this course calls the first half of a class page's name — `Unit 2, Day 3`, or `Module 2, Day 3`. **Absent means `Unit`**, and so does an empty string; unlike `graded_folders`, the two are not distinguished, because there is no sensible reading of "the teacher cleared the word". Chosen when the course is made, where the ready-made pages are written in that word as they are poured; changed later from Course Settings → Rename…, which renames every class page and follows the links before writing the key (see [09-mac-app.md](09-mac-app.md) → "Renaming a course's word for a unit"). `Day` is deliberately fixed. **Under `class_page_scheme: "numbered"` it is the whole word of a ONE-number name** — a club writes `Week`, so its pages are `Week 3` — reused rather than joined by a second word key, so the key's name under-describes it. A numbered course's word is not renamed afterwards: Course Settings disables Rename… for it. |
| `class_page_scheme` | string (`unit_day` or `numbered`) | setup (a club only, #267; the Windows wizard since 2026-10-01, #274) | build, both apps | The SHAPE of a class page's name: `unit_day` is `<unit_word> 2, Day 3`; `numbered` is `<unit_word> 3`, one number counting meetings. **Absent, empty and unknown all mean `unit_day`**, so a scheme a newer app wrote, opened by an older one, reads as today's shape (it then sees no class pages — degraded, never corrupting) and nothing is rewritten. Written by the wizard for a club only; every other course's file is byte-identical to before. **Not switchable after creation**, and an existing course — Russell's `CODING` included — can never become numbered from the app. In a numbered course there are NO units: "publish Week 1" acts on one page, "start a new unit" and "add days to a unit" are refused, and make-room keeps the section's date gaps ([10](10-local-ai-assistant.md) → "A numbered course has no units"). |
| `front_page_heading` | string | setup (a club only, #267) | setup only | The heading a new numbered course's section front pages are created with, above the embed of the newest page: a club writes `Most Recent Meeting`. **Absent means nothing is recorded**: the course's front pages keep whatever heading they have (`Most Recent Class` for a course set up before #267, or whatever it was edited to — CODING's reads `Most Recent Meeting`), and Course Settings shows no row for it (#376) rather than naming a default. Read only when a course is created; the assistant's repointing finds the embed by the class page it names, never by the heading, so it never reads or writes this — with ONE Windows exception: where no line on the front page names a class, Windows' pointer INSERTS one on the line after the course's heading, and this key (absent → `Most Recent Class`) is how it knows which heading that is (`class-planning.json` → `sectionIndexPointer.whenNoClassIsTransclusion`, #274). Not switchable afterwards; Course Settings shows it locked, when recorded (#376). |
| `class_noun` | string (`class` or `meeting`) | setup (a club only, #267) | both apps | What the assistant calls one page when it talks to the teacher: a club writes `meeting`. **Absent and unknown mean `class`.** A closed pair, not free text, because the sentences carry articles and plurals. The build never reads it, and it moves no byte of what the assistant's model is shown. Not switchable afterwards; Course Settings shows it locked, when recorded (#376). |
| `excluded_items` | object with `shared` and/or `per_section` arrays | Course Settings | build | Folder and file names the teacher removed in Settings, kept out of previews and deploys. **Authoritative at build time**: preflight drops an excluded name it finds back in the folder lists rather than re-adding it, and never un-hides it. Keyed by scope because the same bare name can legitimately exist in both, and the two are found by different scans. An exclusion does NOT expire when the folder is deleted and re-created — discovery is name-based, so the build cannot tell "the folder I excluded" from "the new folder I just made". **Matched EXACTLY, case included, at every consumer** — the drop pass, the discovery filters, the index.md note, the give-up path of preflight's compare-and-swap (`_dropping_excluded_items`, which lower-cased both sides until [#152](https://github.com/russellgordon/plantoir/issues/152)) and both apps' `isExcluded` and Marks walk (`contracts/shared-rules.json` → `excludedItems.matching`). So an exclusion is escaped by making the folder again in a different capitalisation (`Old Tests` removed, `old tests` made later, discovered and published): accepted and recorded there, not changed. A removal or an add-back is written on the trail (`item excluded` / `item re-included`) on the CLICK (`excludedItems.recordedOnClick`; Russell's decision of 2026-09-06). |
| `graded_folders` | array of strings | setup (the command line), each app's new-course wizard for every course it creates (a course taking ready-made pages included since [#292](https://github.com/russellgordon/plantoir/issues/292) — the payload manifest's own pool, `gradedFolders.newCourse`; Windows owes it), and the Marks checklist in Course Settings | build, both apps | The folders whose work counts for marks, which is what makes an expectation "assessed" on the coverage map. **Absent is not empty.** Absent means the teacher has never been asked, so the historical rule applies (any folder whose name contains `task`) and an existing course keeps exactly the marks it had; `[]` means they were asked and cleared it. Seeding existing courses would not have been safe — the mathematics skeleton ships `Thinking Tasks`, which the old rule counted and a pool of `["Tasks"]` does not. **The first tick FREEZES the pool**: the moment a teacher touches the checklist, the key is written with everything the course was already counting, and the historical rule stops applying to it. **A REMOVAL does not** — taking a folder out of the course in Settings is not an answer to the marks question, so a never-asked course is left with the key ABSENT rather than frozen to the historical answer minus that folder (which, on the ordinary course whose only marked folder is `Tasks`, would be `[]`: nothing counting for marks, permanently, from a gesture the teacher was told would do one narrow thing). The rule, its second exception and what it deliberately leaves unpinned are `gradedFolders.removingAFolder`, seven cases, run on both platforms (six since 2026-09-18, the seventh since 2026-09-19). The second exception — a name the checklist STILL OFFERS keeps its place — is asked CASE-INSENSITIVELY, the way the build asks it, since 2026-09-19 ([#172](https://github.com/russellgordon/plantoir/issues/172), raised from Windows): the checklist returns names as they are spelled on disk, so an exact test drops a pooled `Tasks` when `Portfolios/tasks` survives while the build goes on counting that folder. What remains unpinned is the DROP's own comparison, which the mac makes exactly and Windows with `OrdinalIgnoreCase`. **A re-run of `setup.sh` / `setup.ps1` writes a saved pool back exactly as it was** (a saved `null` as `[]`, an absent key left absent, and only entries that cannot name a folder — null, blank, non-string, an exact repeat — removed) — it used to re-check the pool against the top-level folder lists and emptied every pool naming a folder found inside another; `gradedFolders.rerunningSetup`, eleven cases ([#192](https://github.com/russellgordon/plantoir/issues/192)). Which is why what the checklist OFFERS matters as much as what it writes — the build matches a folder at any depth, so the apps offer the two folder lists plus every folder found inside the course, four levels deep. That rule, its skip list and what it deliberately leaves out are in [`contracts/shared-rules.json`](../contracts/shared-rules.json) → `gradedFolders.choices`, and both apps run its 14 cases. Two parts of it are easy to leave out and cost a teacher their marks: a folder named in `excluded_items` is NOT offered (it is still on disk, so the walk hands back a folder they just removed unless it is told not to), and each folder's children are sorted ORDINALLY and case-insensitively — see [`04-course-setup.md`](04-course-setup.md) for the measured table of which comparison, because the natural call on each platform is a different one. |
| `include_coverage_notes` | bool (default `true`) | setup | build | Whether that page carries its explanatory sections ("What counts", "Reading it honestly") or the map alone. |
| `kept_for_reference` | bool (default `false`) | app (Keep a Copy for Reference…, Import Courses for Reference…) | the app, `scripts/reference_course.py`, `deploy.sh`, `deploy.py` | `true` marks a REFERENCE COURSE: last year's course, or a course full of example content, kept in this year's sidebar to be read and never deployed. **Absent means false** — the only safe direction, since the reverse would make a live course silently undeployable. See "Reference courses" below. |
| `reference_school_year` | integer or null | app (Keep a Copy for Reference…, Import Courses for Reference…, Set School Year…) | the app (sidebar grouping, the MCP course listing) | Which school year a reference course was taught in, as the calendar year it STARTED in: `2025` means 2025–26. The label is derived, never stored. Absent, null, or anything that is not a whole number within the offered range reads as **Other**. |
| `reference_copy_number` | integer or absent | the app, once, when a reference course arrives | the app (the name on screen), `scripts/reference_course.py` (the refusal's sentence) | Which copy of its code a reference course is within its group: absent for the first, `2` for the one a teacher reads as "ICS3U 2" (#1002). `course_code` stays the real code, so the build, the website, `deploy.sh` and `deploy.ps1` never read this key; `deploy.py` and `share_plan.py` read it only to name the course in their refusals. Anything but a whole number of 2 or more, and any value on a course being taught, reads as absent. |
| `use_lcs_terminology` | bool | setup | setup (starting folder and file names) | "Use Grove-specific terminology" in the wizard and at the command line (#891; the key keeps its older name). Swaps the factory shared-folder and shared-file lists for one school's own words: "College Board Curriculum", "SIC Drop-In Sessions.md" and "Grove Time.md" in place of "Extra Help.md". Affects the names a new course starts with, nothing after that: a re-run offers the saved lists. |
| `print_school_name` | string (absent or `""` = none) | Course Settings → Printing (#454) | build → `quartz/plantoir_print.json` (`scripts/print_settings.py`) | The school's name in a printed handout's corner, on every page. Course-wide: a handout is the same paper for every section. An empty name REMOVES the key, so a course that never set one writes the file it always did. |
| `print_blanks` | string[] of `name`, `date`, `class_number` (absent or `null` = `["name","date"]`, `[]` = none) | Course Settings → Printing | build | The lines a student fills in, top right on every page, always in the order Name, Date, Class # (Meeting # when `class_noun` is `meeting`, in the setting and on the paper alike; the value stays `class_number`, #1031). Unknown values are ignored, not refused, and are left in the file until the teacher changes the setting. `null` is read as absent because that is what the build prints (`print_settings._blanks`); the corners case "blanks of null are the default" says so, and Windows tests it (#496, 2026-10-15); the mac read it as none until #537 (2026-10-16), and now reads null as absent and runs every corners case through Course Settings' sketch (`PrintablePagesTests.testEveryCornersCaseHoldsAsTheContractSays`), with `freshOpenCases` → "a print_blanks of null opens clean" proving the reading writes nothing. KNOWN, not covered: a list holding a non-string (`["name", 3]`) reads as none on the mac (`as? [String]` fails) but Name in the build; no app writes one, so no case was added. |
| `print_school_name_at` | `header_left` \| `footer_left` \| `none` (absent or unknown = `header_left`) | Course Settings → Printing | build | Which corner the school name prints in. Sharing a corner with the course code reads "School · CODE". |
| `print_course_code_at` | `header_left` \| `footer_left` \| `none` (absent or unknown = `footer_left`) | Course Settings → Printing | build | Which corner the course code prints in — the code a teacher reads (`course_code` for a reference course), in capitals. Cases: `shared-rules.json` → `printablePages.corners`. |

### Control characters in `course_name` (#780)

Since v2.0.0 ([#780](https://github.com/russellgordon/plantoir/issues/780),
ruled by Russell on 2026-11-12: no control character is legitimate in a
course's name). `course_name` is a JSON string, and JSON can carry any code
point as an escape, so a script, a hand edit or another tool can put a NUL, a
line break or a right-to-left override in it. Both decoders keep them:
measured, `JSONSerialization` decodes `"Phys\u0000ics\n‮"` with the NUL,
the line feed and the override intact, and Windows' Newtonsoft does the same
(#736's finding). Each one did harm somewhere: a NUL ended a Windows door's
command line, a line break forged a line on the breadcrumb trail and in the
assistant's `list_courses` reply, ESC started a terminal escape sequence, and
U+202E made a label read differently from what is stored.

**The rule** is `contracts/shared-rules.json` → `courseNameCharacters`, on
code points: C0 (tab and line breaks included), DEL, C1, U+2028 and U+2029
each become one space; the bidirectional embeddings, overrides and isolates
(U+202A to U+202E, U+2066 to U+2069) are removed; everything else is kept,
the zero-width joiner and non-joiner and the directional marks included,
because emoji, Persian, Hebrew and Arabic need them. Nothing is trimmed:
Course Settings reads and writes the name through the rule on every
keystroke, and a trimming rule would eat the space typed before "11". The set
was posted on the issue before any code and is what was built.

**Where it is applied.** On the mac, `CourseConfiguration.courseName`'s
getter AND setter (`CourseName.cleaned`, which is `OneLineText.cleaned`), so
every reader of the name is covered at once; `write(to:)`, so a Save of ANY
setting writes the cleaned name, not only a Save that edited it (the
implementation review's M2: the per-key merge kept the file's raw name for a
key this copy had not changed); `ReferenceImportSource`, the one direct read of the key; the New Course
window, before it trims; and the two older-layout importers. In the shared
Python, `scripts/course_names.py`, called by `build_site.computed_landing_title`
(the front page heading, the page title and a printed page's footer),
`social_card.py` (the card's title) and `setup_course.py` (the saved,
looked-up or typed name, before it is written anywhere). `deploy.py`'s site
names come from the course code, and no launcher reads the name. Windows owes
`CourseConfiguration.CourseName` and its New Course window (the `windows`
issue for #780); the Python reaches it with no change. The file on disk is
NOT rewritten when a bad name is read: a read that writes would surprise
Obsidian and the other app, and the next Save of any setting heals it.

**The breadcrumb trail is cleaned by the same rule**, line by line, and
redacted both before and after the clean whenever the clean changes the line,
because each single order lets a different shape of secret through; see
[09 → "One line per entry"](09-mac-app.md) and
`courseNameCharacters.trailLines.order`.

**`setup_course.py` shows the saved name cleaned** as its prompt's default,
and `prompt_with_default` and `prompt_select_multiple` show every default and
every listed folder cleaned, so an ESC or a line break in a saved value never
reaches the terminal of whoever runs `./setup.sh` again (the implementation
review's M1). What those two return is the value itself: cleaning a stored
value other than the name is each reader's decision. No launcher prints a
value read from `course_config.json`. A name that is nothing but control
characters, or only spaces, is treated as an absent one: the front page shows
the short title looked up for a known course code, else the code (#986, the
same as Course Settings and its previews), and the sharing card has that same
title, from the same function, `computed_landing_title` (Russell, 2026-12-23).

**What was measured.** The plan's 24 cases in Python and in Swift, all
passing and idempotent; the plan review added French with U+202F (one code
point after the removed range, the off-by-one case), Arabic plain, with its
letter mark and with vowel marks, the family emoji with skin tones, a keycap,
England's flag (tag characters in plane 14), the word joiner and three more,
all untouched. That made 41 contract cases. One RECORDED change: an Arabic
name that wraps a Latin course code in isolates (or an embedding) loses them;
the letters survive, and only spaces, punctuation and numbers beside the code
can sit differently on screen. Two cases name it.

**What was rejected**, each with its reason in `courseNameCharacters.rejected`:
refusing the name at entry (the character is invisible), cleaning only at the
doors and the trail (every reader would need its own copy), rewriting the
file on read, all of Unicode category Cf (breaks emoji and three scripts),
normalising to NFC at the same time (a different question), trimming, and
either single order of cleaning and redacting a trail line.

**The short label and the section labels, since #822.** Russell ruled on
2026-11-13 to clean both by the same rule: `custom_short_name` and each
`emojis.sections.section<N>` (and the legacy `emojis.default`). Both reach
`quartz.config.ts`'s `pageTitle` line, where a line feed breaks the line and
so the site's build. On the mac, `CourseConfiguration.customShortName` (getter
and setter), `emoji(forSection:)` and `setEmoji(_:forSection:)`, and
`write(to:)` through `cleanLabels(in:)`, so any Save heals both; the New Course
window's `shortLabelToWrite` and `sectionLabelToWrite`. In the shared Python,
`build_site.resolve_header_label` and `resolve_section_emoji` (cleaned, then
trimmed, each with its old fallback when nothing is left), `social_card`'s
section label, and `setup_course` (a saved label before it is offered again, a
typed short label before it is written). Cases:
`courseNameCharacters.labelCases` (9). Measured: the new Python tests fail
on the old scripts (10 failures in `test_course_names.py`) and pass on the
new. REJECTED: cleaning every one-line label a teacher types
(`front_page_heading`, `print_school_name` and the rest), which Russell did
not choose; and escaping a double quote or a backslash in the `pageTitle`
line, which is a different fault from a control character and is not in this
piece. Windows plans its readers under #822.

### A section's custom domain is read one way (#904)

Since v2.0.0 ([#904](https://github.com/russellgordon/plantoir/issues/904)).
`custom_domains.sections.section<N>` is read by one rule with cases,
`contracts/file-formats.json` → `customDomainReading`: from a map, the
value under the destination type asked for; from the older bare string, the
string only when that type is the primary (`deploy_target`, Netlify when
absent); `local_folder` never has a domain, because a folder has no site
address; and any other shape (a list, a number, a map whose value is not a
string, a `sections` that is not a map) is no domain rather than an error.
The value comes back as stored, and trimming a scheme or a slash is the
caller's (`clean_base_url`, `normalizedCustomDomain`).

Readers: `scripts/custom_domains.py` → `for_destination` in the shared Python
(`build_site.resolve_section_domain` asks it for the primary, the address a
build bakes in; it is baked into the website builder beside `build_site.py`),
and `CourseConfiguration.customDomain(forSection:destinationType:)` on the mac
(`FileFormatsContractTests.testACustomDomainIsReadTheContractsWay`).
`scripts/test_custom_domains.py` runs the cases on the host and
`scripts/test_build_site_domain_resolution.py` the build's address in the
image.

Measured before the change, Python 3.14 on the mac and the website builder's
Python: `resolve_section_domain` returned the bare string for a course whose
primary is a folder, and RAISED `AttributeError` for an entry that was a list
or a number, a map whose value was a number, and a `sections` that was a list;
it is called with no `try` (`build_site.py`, where the baseUrl is patched), so
each of those stopped the build. The four new build tests fail on the old file
(2 failures, 6 errors) and pass on the new. The mac's reader handed a
folder-primary course's bare string to its FOLDER leg (harmless, since a
folder deploy announces no site address for the link to wear, and corrected
for the rule's sake). Windows' #799 gave `deploy.py` its own
`leg_custom_domain`, written at the same time as this. Measured by the Fable
sweep of the batch on a trial merge with dev: its body and
`custom_domains.for_destination` differed on 4 of 24 shapes, two of them
contract cases (a folder asked for its domain got the older bare string, or
one written under its name) and two that no writer produces (a
`deploy_target` that is a list or a number). None was reachable, since it is
called only for `netlify` and `cloudflare_pages`. At the merge with dev
(2026-11-14) it keeps its read of `course_config.json` and asks
`custom_domains.for_destination`, and `build_site.py` asks
`custom_domains.primary_destination_type` for the primary's order of marker
files, so the shared Python reads the key one way. `test_custom_domains.py` →
`DeployAsksTheSameReader` runs every case through `leg_custom_domain` too and
reads `deploy.py` for any other `.get("custom_domains")`; on #799's body it
fails the two contract cases.
One baked address moves, and only one (the #904 implementation review, old
tree against new): a course whose primary is a FOLDER, with the older bare
string and a Netlify (or Cloudflare) secondary, used to bake the bare string
into its build's baseUrl, and now bakes what step 2 of
`resolve_section_domain` finds, the web destination's own site address (for
Netlify, the `.netlify.app` address from the section's site record). So the
sitemap, the feed and the sharing card's address follow that host's own
address. The app's link for the secondary never showed the bare string, so the
two now agree, and both addresses serve the site. A map entry, and a bare
string on a web primary, bake the same address as before. An empty
`deploy_target` is read as Netlify, as an absent one is (the case "an EMPTY
deploy_target").

REJECTED: leaving the reader inside `build_site.py` for `deploy.py` to import
(it pulls in the whole build and its `frontmatter` dependency to read one
key), and moving it into `toolchain_paths.py` (it is not a path).

### Publishing destination

| Key | Type | Written by | Read by | Meaning |
|---|---|---|---|---|
| `deploy_target` | string (absent = `netlify`) | the new-course window writes it for every course it makes (`cloudflare_pages` unless the teacher picks another, since #668), and Course Settings → Deploying changes it; `setup_course.py` writes `cloudflare_pages` for a course it makes with no saved file, keeps a saved one, and writes none over a saved file that names none | the app, which translates it into the launcher's `--target netlify` / `--target cloudflare` / `--target github` / `--to-folder <path>` flags, naming every destination (since #668); and `deploy.sh` itself when it is given NO destination (#668, Russell 2026-11-01) — it then reads this key and `additional_deploy_targets` and deploys each as a leg of its own; `deploy.ps1` likewise since 1.9.3 (#739). `deploy.py` does not read it | Where this course's sections deploy: `cloudflare_pages`, `netlify`, `github_pages` (#669), or `local_folder`. Absent or empty means `netlify`, so every existing course keeps working untouched — on purpose not the new-course default (`app-rules.json` → `publishingDestinations.whyTheyDiffer`). See [deployment](07-deployment.md) → "Choosing a destination (#668)". |
| `deploy_folder_path` | string | app (Publishing, folder mode) | the app, which passes it as `--to-folder <path>`; the launcher does the host-side copy from that flag — and, since #668, `deploy.sh` itself reads it (with `plutil`) when no destination is typed at the command line | Only for `local_folder`: the folder sections are mirrored into, one `sectionN` subfolder each. Validated live in the app — a missing, unwritable, file-not-folder or **not-a-full-path** path blocks Save rather than failing at publish time (the last since #227: a partial path was checked against the app's current folder and published into the working folder). Since #373 this blocks Save only when the unsaved edit sets or changes where the course publishes; a path already saved and now missing on this Mac is still said under Deploying and refused at Deploy. The app hands the launcher the path trimmed of surrounding spaces. |
| `scheduled_deploy_may_run_late_days` | integer (default `7`; only `1`, `3`, `7` or `14` mean themselves) | app (Course Settings → Deploying). **Not the wizard**, deliberately: a course that has never been deployed cannot be scheduled at all, so the question would have no consequence at the moment it is asked | the app, at the moment a scheduled deploy FIRES — read straight out of this file by a process with no `CourseConfiguration` loaded, so changing the setting after scheduling changes what a job already set will do. Nothing in `scripts/` reads it | How late a deploy set to happen on its own may still go ahead. The Mac may have been off or asleep at the chosen time; past this window the run stands down, deploys nothing and tells the teacher. **Absent means 7, and so does anything that is not one of the four offered values** — an older build's number, a value hand-edited in — because honouring a stored `0` would stand every scheduled deploy down. There is deliberately no "always". See [deployment](07-deployment.md) → "A scheduled deploy that outlived its course", and `contracts/shared-rules.json` → `scheduledDeployCancellation`. |
| `additional_deploy_targets` | array of `{type, path}` objects | app (Course Settings → Deploying, "Also deploy to, for redundancy"; "Also publish to" until v1.4.4, #443) | the app — currently config/UI only; nothing yet triggers a second deploy from it (see below) — and, since #668, `deploy.sh` itself reads it (with `plutil`) when no destination is typed at the command line | Extra destinations this course ALSO publishes to, beyond `deploy_target` (the primary), for redundancy against one host having a bad day. `type` uses the same spellings as `deploy_target`; `path` is only present for a `local_folder` entry. **Absent entirely** (never written as `[]`) for the overwhelming majority of courses that have not opted in, so an untouched course writes the exact same file it always has. At most one entry per known type, and never a type that is already the primary — `CourseConfiguration.deployTarget`'s own setter enforces this, dropping a type from this list the moment it becomes the primary. |

### Reference courses: kept, never deployed

> **Windows reads `kept_for_reference` strictly too** — a JSON `true` and nothing else (Newtonsoft gives an Integer for `1` and a String for `"true"`) — and since bundle 6b a settings file starting with a byte-order mark is read rather than skipped.

A reference course is last year's course — or a course full of example content
— sitting in this year's sidebar so the teacher can read it, and which Plantoir
never deploys. Two keys carry it, and the rules they obey are
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`referenceCourses`, run as cases by both test suites.

`reference_school_year` stays the RECORD of when a course was taught; which
group it sits in on the shelf is the shelf's, not the course's. A course the
teacher put in a group of their own is placed there by
`courses/.internal/reference-shelf.json` (#572's third piece, below), keyed on
its folder, and its `reference_school_year` is untouched: Set School Year…
changes the year it shows and leaves it in its group.

**Read STRICTLY: a real JSON `true` and nothing else.** Not through the
ordinary boolean accessor, and the reason is measured: `JSONSerialization`
hands back an `NSNumber` for `1`, and `NSNumber` conditionally bridges to
`Bool` for 0 and 1 — so `as? Bool` read `"kept_for_reference": 1` as TRUE
while all three launchers read the same file as an ordinary course and
DEPLOYED it. Both directions of the fault at once: the app froze and locked a
course, with no way back to live, that the launchers then published.
`CFBooleanGetTypeID` is the only reading that tells a JSON boolean from a
number. Every other spelling somebody plainly MEANT — `"true"`, `1`, `True`, a
key written with backslash-u escapes — makes the launchers refuse with "cannot
tell", which publishes nothing and freezes nothing, while this app treats the
course as ordinary. The four readers and the twenty-six inputs they are
asserted to agree on are `shared-rules.json` → `referenceCourses.markerAgreement`.

**The marker is not the defence on its own, and that is the part worth
knowing.** Whatever makes a course a reference course also writes
`deploy_target: "local_folder"` with an empty `deploy_folder_path`, removes
`additional_deploy_targets` and `custom_domains`, and renames the
`.netlify_sites/` and `.cloudflare_sites/` markers aside. The reason is a
teacher with their working folder in iCloud Drive and an OLDER Plantoir on a
second Mac: that copy has never heard of `kept_for_reference` and would show a
working Deploy button. A folder deploy with no folder is refused by every
shipped version, in sentences it already has —
`MultiDestinationDeployRunner.refusalReason` and `ScheduledDeploy.problem`.

**A course can begin life as a reference course** (#572): one made from the
New Course wizard with "Keep this course for reference" has `kept_for_reference`,
`reference_school_year` and the neutralised destination written into its file
BEFORE setup runs, inside the apps' hidden staging folder, and setup keeps
them because it keeps every key it does not own. So the file says reference
course for the whole of the run, not only once it is on the shelf. Its
`course_code` is the real code (`ICS3U`) while its folder carries the year
(`ICS3U-2026`), as for every other reference course. The keys and their values
are `shared-rules.json` → `referenceCourses.creating.settingsWritten`.

Measured on a real previous-generation working folder (four courses,
`/Users/…/Class Websites`, read-only): those configs carry **no
`deploy_target` at all**, and an absent `deploy_target` reads as `netlify`
([`CourseConfiguration.swift`](../mac-app/QuartzTeachers/Models/CourseConfiguration.swift),
`build_site.py:119`) — so a plain copy really would have arrived ready to
deploy over last year's live class site, whose id is sitting in
`.netlify_sites/`. That measurement is the whole justification for
neutralising rather than trusting the marker.

**The folder name and `course_code` are allowed to disagree here, and
nowhere else.** The folder is `ICS3U-2025`; `course_code` stays `ICS3U`. The
folder is IDENTITY — the launcher argument, the built-site folder, the preview
lease, the backup zip's name and the scheduled-deploy identifier are all built
from it, so two ICS3Us never collide — while `course_code` is what a teacher
reads, and what keeps the preview's site title, grade label and social card
right. `CourseConfiguration.setCourseCode`'s own warning about a disagreeing
pair still holds for every other course: its second half ("a deployed page
saying another") cannot happen here, because there is no deployed page.

**A class imported from the OLDER folder-per-class layout (#254) arrives with
no settings at all**, so the importer writes them, through the same
`CourseConfiguration.write` as everything else and with no key that is not
already documented above: `course_code` (from the folder's name),
`course_name` (the folder's own name, `ICS3U-S1-2023-24`), `num_sections` 1,
`section_numbers` `[1]`, the shared and per-section folder and file lists
(its `Thread N` folders are the per-section folders), `expandable` (every one
of those folders), `hidden` `["Media"]`, `include_curriculum_coverage` as a
plain `false` (the old class pages are not named the way a coverage map
counts; a per-section map was measured to read as ON in the app's own reader
and in `setup_course.py`), and `show_section_marker` false for `section1`
(every import is section 1, so "S1" would be wrong for an S2).

`hidden` is the set of names the site's sidebar leaves out — the Explorer's
`omit` set, written by `update_quartz_layout` with each name as stored
(`.md` kept, since #265); the pages are still built and still reachable by
link. The import writes only `Media`, because pictures are
not pages, and the build adds `Media` itself anyway. It deliberately does NOT
copy the wizard's own list (`WizardDefaults.hiddenItems`: Private Notes,
Scratch Page, Key Links, Learning Goals and so on), which would hide seven of
the ICS3U S1 entries: that list encodes how a MODERN course is organised,
Digital Garden kept no equivalent record of what Russell hid, and a reference
course is read to find material — every page in the sidebar is a page Copy a
Page can offer. A teacher who wants a tidier sidebar changes `hidden` in the
settings file like any other. Then the ordinary
reference-course keys are added exactly as for any other import. The exact
lists, as contract cases, are `shared-rules.json` →
`referenceCourses.importing.olderLayout.placement`; the reasoning is
[09 → "The older layout"](09-mac-app.md).

**A class imported from the 2024–25 website-folder-per-class layout (#256)** is
written the same way, with the same keys, and ONE more that this table already
documents: **`unit_word`**, when the class folder's pages agree on one word
(`Thread` in every real one, with placeholder pages like `Thread 2, Day x`, and
pages with no class-page shape at all like `Notes.md`, set aside). Without it the build's date post-pass takes no lesson for a class page
and restamps them all — measured on the real ICS3U S1 import, 313 pages
restamped without the key and 143 with it. `course_name` is `<CODE> S1`
(`ICS3U S1`), and the per-section lists are that section's own folder's
entries, read from the source rather than from a list of names. The cases are
`shared-rules.json` → `referenceCourses.importing.quartzCheckoutLayout.placement`;
the reasoning is [09 → "The 2024–25 layout"](09-mac-app.md).

*Rejected: a separate `display_code` key.* A third spelling of one fact, and
it would leave `build_site.py` writing `ICS3U-2025` into the site title of a
course whose preview a teacher is reading. *Rejected: a lower-case suffix
(`ICS3U-examples`).* `preview.sh:143` and `deploy.sh:376` put the course
argument through `tr '[:lower:]' '[:upper:]'`, so the folder would be looked
for as `ICS3U-EXAMPLES` and not found.

**The school year is stored as an integer and labelled by rule.** `2025` →
"2025–26", with an EN DASH (U+2013), so the dash never reaches the file format
and the two apps cannot render the same year two ways. A new school year
appears on **1 August** — inherited from Windows'
`Timetable.AcademicYearStarting`, which already ships that rule rather than
invented a second one here — and the list runs newest-first down to a floor of
2022–23, with the top end derived from today so it grows by itself. Anything
stored that is not a whole number within that range reads as "Other": a
hand-edited `2019`, a `2031` from a Mac with a wrong clock, a word, a `true`.
That errs toward a group the teacher can see and change, rather than a group
labelled "0000–01" built out of a value that coerced to zero.

**Keys the wizard does not own survive a re-run.** `setup_course.py` builds
the config it owns, then copies through every key already in the saved file
that it did not write — the app's publishing choice, and anything a future
version adds. Without that, re-running the wizard on an existing course would
silently drop settings made in the app. `graded_folders` is treated the same
way even though the wizard writes it: a saved pool goes back unchanged, because
a re-run never asks the marks question (`gradedFolders.rerunningSetup`, #192).
That is also why each app writes a NEW course's pool itself: setup runs over the
file the app has just written, reads it as answered, and leaves a key the app
left out absent — which is how every course made in the apps from ready-made
pages came to read as never asked (`gradedFolders.newCourse`, #292).

The Cloudflare **account ID** is deliberately *not* here: it identifies the
teacher rather than the course, so it lives in the app's own settings (and,
for direct launcher use, the OS credential store) and is entered once for
every course. On the mac it is EDITED in Plantoir ▸ Settings ▸ Deploying since
v1.5.0 (#457, the HIG sweep); a course's Deploying section and the new-course
wizard show it read-only with Open Settings… beside it. Before that it was
edited inside a course's settings — the same app-wide value, so changing it in
one course changed it for every course, which is why it moved. The stored key
did not change (`cloudflareAccountID` in the app's preferences), so nothing was
migrated. Windows stores it app-wide too (`AppSettings.CloudflareAccountId`)
and EDITS it in File ▸ Settings ▸ Deploying since the 1.7.1 catch-up (#491;
a Settings window of its own, `documentation/12-windows-app.md` → "The
Settings window, Plantoir Help and the Account ID's refusals"); a course's
Deploying section and the wizard show it read-only with Open Settings…, as on
the mac. Nothing was migrated there either. The API tokens for Netlify and Cloudflare never touch this
file — or any file in the working folder.

## Files that travel alongside it

| Path (under `courses/`) | Purpose |
|---|---|
| `<CODE>/course_config.backup.json` | Automatic backup written before build-time discovery updates the config. |
| `<CODE>/.merged_output` | **A shortcut, not a folder** (since 2026-09-05): it points at `~/Library/Application Support/Plantoir/builds/<folder id>/<CODE>` on macOS, `%LOCALAPPDATA%\Plantoir\builds\<folder id>\<CODE>` on Windows. Built sites are derived and were moved out so that copying, zipping, backing up or syncing a course no longer carries them. Safe to delete; rebuilt on demand. |
| `<CODE>/.merged_output/section<N>/` | The section's built site as every script names it — `public/` and a copy of `course_config.json`. NOT the Quartz scaffold or `node_modules`: those live on the container's own fast storage and are never mirrored out. |
| `<CODE>/.merged_output/.geogebra-cache/` (Windows: `%LOCALAPPDATA%\Plantoir\builds\<folder id>\<CODE>\.geogebra-cache\`) | The geogebra.org sketches the course's pages name with `material_id:` (#578), each copied ONCE and kept as `<key>.ggb` and `<key>.json` (id, title, author), where the key is the FENCE's own key (`figureRules.keyOf`), not the sketch's id — so changing the fence (`version: 2`) is how a teacher gets a changed sketch fetched again. Shared by the course's sections; a build whose fence has a copy asks geogebra.org nothing; `--full-rebuild` leaves it alone; a copy unused for 90 days is removed. It survives every clear of the course's builds folder (a course never linked, a missing link, a link from another Mac, the move out of the working folder, a whole course restored from a backup): the built sites go and the copies stay (#789, `buildOutputLocation.keptCopiesSurviveTheClear`). Deleting the folder is safe while online: the next build copies each sketch again — offline, a sketch with no copy becomes a folder problem. Not a course setting. `contracts/shared-rules.json` → `geogebraFences.cache`. (Not to be confused with plantoir.app's `site/mirror/`, the copy of GeoGebra's own download the website builder falls back to when download.geogebra.org does not answer: that is the website's, never in a working folder — RELEASING.md and 02 → `/opt/vendor/geogebra`.) |
| `~/Library/Application Support/Plantoir/builds/<folder id>/.downloaded/` (Windows: `%LOCALAPPDATA%\Plantoir\builds\<folder id>\.downloaded\`) | What the working folder's pages downloaded the first time they used it, kept for every later build (#674): `phet/<sim>/<version>/` for a PhET simulation (`simulation.html`, `screenshot.png` and `kept.json`, which names each file's SHA-256 and size, where it came from, when, and the simulation's titles by language); #679 adds `sounds/`. ONE copy for every course and section of the working folder, beside their built sites, not inside any course. Every file's hash is checked each time it is used; an entry is never removed for being unused, and a newer version is looked for only after the course is rolled over or restored from Archived (#1232; `.looks/` beside `phet/` remembers which). A build that needs something not here and cannot download it stops, saying which page uses what. The app's sweep for courses that are gone keeps it (`buildOutputLocation.keptDownloadsSurviveTheSweep`). Deleting it is safe while online: the next build downloads what its pages use again, offline it stops. Not a course setting. `contracts/shared-rules.json` → `keptDownloads`. |
| `<CODE>/.netlify_sites/section<N>.json` | Netlify site marker (site id/URL) so re-deploys target the same site. |
| `<CODE>/.netlify_sites/section<N>.previous-<stamp>.json`<br>`<CODE>/.cloudflare_sites/section<N>.previous-<stamp>.json`<br>the built output's `section<N>/.netlify_site.previous-<stamp>.json` — **and where that is differs by platform**: `<CODE>/.merged_output/section<N>/` on macOS, `%LOCALAPPDATA%\Plantoir\builds\<folder id>\<CODE>\section<N>\` on Windows, because `merged_output_root()` returns `PLANTOIR_BUILD_ROOT/<CODE>` with no `.merged_output` level whenever the launchers set that variable, which on Windows is always | A marker set aside when a section was **rolled over onto a new website** — the assistant renames it rather than deleting it, because it holds the site id and admin address and is the only way back to last year's site. Inert: the scripts build exact marker paths and never scan the folder. See `contracts/file-formats.json` → `firstDeployMarkers.releasedWhenASectionRollsOver`. |
| `<CODE>/.cloudflare_sites/section<N>.json` | Cloudflare Pages marker (project name/id, subdomain, account) so re-publishing reuses the same project instead of creating a second one, and `deploys`: what each upload of about the last month made and replaced, so that only versions Undo can no longer use are deleted (#1136, `07-deployment.md`). |
| `<CODE>/.cloudflare_sites/section<N>.address.json` | The name (`name`) Roll Over left for the section's next new Cloudflare website, and the short word in it (`word`), when the ordinary name is already an old website's (#915). `deploy.py` reads it only when the section has no marker; the marker it then saves carries `word` too. |
| `<CODE>/.publish_state/section<N>.links-checklist.json` | The links checklist offer (#379): the hidden pages publishing would bring back to life, their groups, ticks and dates, and which row each comes under when only other offered pages link it (`dependsOn`, #385). Written by EVERY build of the section, removed when there is nothing to offer, never written — and removed — for a course kept for reference. Read by the mac app's section window; Windows owes the reader (the `windows` issue #392; `contracts/README.md` → `linksChecklist.publishCases`, "owed by Windows"). `contracts/file-formats.json` → `linksChecklistOffer`. |
| `<CODE>/.publish_state/section<N>.links-checklist-answered.json` | What the teacher last answered in that checklist (Publish or Not Now): the app's own file, never the build's. `linksChecklistAnswered`. |
| `<CODE>/.publish_state/section<N>.later-classes-kept.json` | The classes the teacher left published when asked about classes dated after the next class (#475), each by its place and the date it had then, so it is not asked about again unless its date changes; also written for a class published by naming its date. The app's own file; removed on rollover. `laterClassesKept`. |
| `<CODE>/.publish_state/section<N>.front-page-not-today.json` | Not Today, answered to Preview's question about today's class on the front page (#397): the calendar day and the class offered, so that class is not asked about again that day. The app's own file; never removed, since a record for another day or class stops nothing. `frontPageNotToday`. |
| `<CODE>/.publish_state/section<N>.front-page-left-behind.json` | The class the section's front page still showed when a change could not be written to it and it was left so, by Done or by an assistant (#1175): at the section's next preview or deploy, a scheduled one included, the front page is changed first, only if it still shows that class. The app's own file, and its server's for assistants; removed once the front page has gone in, is right or shows another class, and when the change is undone. `frontPageLeftBehind`. |
| `<CODE>/.publish_state/section<N>.published-pages/` | A folder of fragments, one per destination a deploy reached, each naming the pages that site showed — what "published before" means when a page hidden again is published once more (#379). GitHub Pages' also says when the website was seen to be up (`servedAt`, #1233). On every rollover its fragments are moved into `section<N>.published-pages.previous-<stamp>/` beside it (the folder itself stays, so the rollover's undo can put them back). `publishedPagesRecord`. |
| the built output's `section<N>/.visible-pages.json` and `.build-id` | Beside `public/`, never inside it: the pages a build for publishing showed, and the id of the build that last started there; what a deploy records from (`visiblePagesList`). |
| the built output's `section<N>/.site-files.json` | Beside `public/`, never inside it: how many of the course's files the last build carried and left off, and the check's safety counts, counts only; read by the next build to tell whether it is the first to leave files off and whether the count changed (#901, `siteFilesRecord`). |
| the built output's `section<N>/.page-sources.json` | Beside `public/`, never inside it: which file in the course folder each page of the site came from, written by every build, preview or publish, just before Quartz runs; what a section's Open in Obsidian reads to open the page the preview shows (#518, `pageSourcesList`). |
| `<CODE>/Media/` | Shared binary assets; symlinked into every build, always hidden from the sidebar. |
| `<CODE>/.obsidian/` | Obsidian vault settings (seeded from `support/obsidian_defaults`). |
| `_backups/<CODE>/<timestamp>.zip` | Full course backups made by the setup wizard before re-runs. It shares this folder with the app's own archives (`<CODE>_<timestamp>.zip`) and backups (`<CODE>_backup_<timestamp>.zip`), which are told apart from it and from each other by NAME alone — `contracts/course-management.json` → `zipNames`. |
| The `<timestamp>` in all three | `yyyy-MM-dd_HHmmss`, in the **Gregorian** calendar and local time, on every machine whatever calendar it is set to. Python's `strftime` is Gregorian always and Windows pins `CultureInfo.InvariantCulture`; the mac pins `en_US_POSIX` (`ArchiveStamp`) and, since 2026-09-10, also reads the spellings an earlier build wrote on a machine whose calendar was not Gregorian — see [09-mac-app.md](09-mac-app.md#what-an-archive-or-a-backup-is-called-and-the-calendar-it-is-stamped-in). |
| `.internal/profile.json` | Teacher profile (last name for Netlify site naming). |
| `.internal/reference-shelf.json` | The Reference Courses shelf's arrangement (#572's third piece): the groups a teacher made, which reference course (by folder) is in which, and what the group for courses with no school year is called. Absent until the teacher makes a group or renames "Other", and then the shelf is the year layout. Read and written by the app only, under a lock on `.internal`, atomically, and never written over when it cannot be read or was written by a newer version. One that cannot be read is moved aside, by the teacher's Start the Groups Again, to `.internal/reference-shelf.unreadable-<stamp>.json`, never deleted. Not carried by a course's backup or archive. `contracts/file-formats.json` → `referenceShelf`; the rules are `shared-rules.json` → `referenceCourses.groups`, and the why is [09-mac-app.md](09-mac-app.md) → "Groups on the reference shelf (#572)". |
| `.gitignore` | Auto-maintained to exclude `.internal/` and `_backups/`. |

## Frontmatter conventions recognized in content

These are read from individual Markdown files rather than the config, but
belong in the same mental model:

| Frontmatter key | Where | Effect |
|---|---|---|
| `publishForSection<N>` / `createdSection<N>` | shared content | Per-section publication state; collapsed to `publish`/`created` when building section N ([mechanism](05-build-pipeline.md#frontmatter-processing)). Since 2026-09-25 the BUILD writes `createdSection<N>` too, for the section it is building only: a shared page a visible class links to DIRECTLY is given the date of the earliest such class ([dates](05-build-pipeline.md#dates-drive-everything), #276). **A date typed on such a page no longer decides it: that class's date wins on every build** — a typed `createdSection<N>` is rewritten, and a typed plain `created:` stays in the file untouched while the build adds (or updates) `createdSection<N>`, which the site uses in preference, so editing that `created:` later changes nothing; to date a shared page by hand, link it from the class whose date it should carry. A page reached only through another shared page keeps its own date; the class gives an undated one no date, and the build's copy takes the first class's (`datingNonClassPages` in `contracts/class-planning.json`). |
| `publish` | any page | `false` keeps the page out of the built site. Anything else — including no key at all — publishes it. **"`false`" is not the same as "looks false"**: see [Whether students see a page](#whether-students-see-a-page) below, which is the measured table and the one both apps are written against. |
| `created` | any page | The displayed and sort date ([C1-3](06-quartz-customizations.md#c1-applied-on-first-build--full-rebuild)). |
| `draft` / `draftSection<N>` | any page | **Legacy, still read.** The same idea with the opposite polarity (`draft: true` hides). Used only when no `publish` key is present. Editing such a page's visibility rewrites the key to `publish` / `publishForSection<N>` on the same line and removes the old one (decided 2026-09-07; `contracts/file-formats.json` → `pageVisibility.writingRules`). The build reads both spellings either way. |
| `renderFolderPages: false` | a folder's `index.md` | Suppresses the auto-generated file listing on that folder page ([A3](06-quartz-customizations.md#a3-foldercontenttsx-folder-listing-page)). |
| `excludeBacklinks: true` | any page | Hides the "When did we do this?" backlinks panel on that page ([D1](06-quartz-customizations.md#d1-patched-backlinkstsx-supportbacklinkstsx)). |
| `enableToc: false` | any page, folder pages included | Quartz's own key. The "Navigate this page" table of contents is shown by DEFAULT, on any page whose own text has two or more headings of depth 3 or less (`##`, `###`, or a single `#`); `enableToc: false` hides it, and `enableToc: true` changes nothing but says so. **Since #520 (v1.8.1) a folder's `index.md` follows the same rule** — a curriculum folder's index, with its strand headings, among them: Quartz renders folder pages with a layout whose right column was empty, so the table of contents was computed and never placed (the build now places it, [06 → C2-27](06-quartz-customizations.md#c2-applied-on-every-build)). Measured on the #520 plan: 49 of 1,009 folder index pages across `support/` gain one, 9 of them without asking (5 `Tasks`, 2 `Curriculum`, 1 `Concepts`, 1 `Data Sets`); add `enableToc: false` to keep one off. Listed in `file-formats.json` → `pageOptIns.keys`. |
| `transcludeTitleSize: h2` | a transcluded page | Heading level used for the page's title when embedded via `![[…]]` ([C1-10](06-quartz-customizations.md#c1-applied-on-first-build--full-rebuild)). |
| `printable: true` | any page | **#454 (v1.6.0); #499 (v1.6.0).** A Print button on the page's date line, trailing edge, that opens a menu — Portrait / Landscape, then Questions only, Answers only, Both — and prints nothing until a choice; the handout reads like a LaTeX worksheet (numbered questions, lettered parts, an answer key with the same numbers, Latin Modern, no boxes but a worked example's and code's). Answers (folded `success`/`solution`/`answer` callouts, or any folded callout titled Answer… or Solution…) gathered on a fresh page at the end, folded hints opened, folded `question` callouts keeping their title, the corners from the four `print_*` settings, and the questions and answers numbered separately. ⌘P prints questions only. Read as the build reads every page: `yes`/`on` opt in (YAML 1.1), `"true"` and `1` do not. A page without it prints exactly as before #454. Cases: `file-formats.json` → `pageOptIns.readingCases`; the site side is [06 → F](06-quartz-customizations.md#f-additions-installed-every-build-printable-pages-454-v200). |
| `printPdf: <file name>` | any page | **#454.** A PDF the teacher already has, in the course's **Media** folder, named by its FILE NAME only (`Worksheet 3.pdf`, or the link Obsidian writes, `"[[Worksheet 3.pdf]]"`; the unquoted `[[…]]` is accepted too). The Print button becomes a plain link to it — no menu, no script — and it wins over `printable`. Found by the Media folder's own listing without regard to capitals, and linked by the folder's spelling (Netlify and Cloudflare are case-sensitive). A name that is not there, is not a PDF (by name or by its first bytes `%PDF-`), or is a path is taken off the BUILD's copy of the page (never the teacher's), so the page falls back to the generated handout or to no button, and the teacher is told by the folder check `printPdfNotFound` — it never stops a build. Cases: `file-formats.json` → `pageOptIns.printPdfCases`. |
| `codeRunner: true` | any page | **#455 (v1.8.0).** Turns the page's ` ```python run ` blocks into programs a student edits and runs in the browser (an editor, an input box when the program reads input, Run / Stop / Reset, the output), from the site's own copy of Python, fetched on the first Run. Flags after `run`: `readonly`, `stdin`, `autorun`. Per page only — no course switch and no setting in either app. Read as the build reads every page: `yes` opts in (YAML 1.1), `"true"`, `1` and `false` do not; a page without it shows every block as ordinary code, and a page that opts in with no runnable block is left exactly as it was. The section's site carries the engine (13.5 MB) only while a page students can see opts in with a runnable block. Cases: `file-formats.json` → `pageOptIns.codeRunnerReadingCases`; the rules `shared-rules.json` → `codeRunnerBlocks`; the site side is [06 → I](06-quartz-customizations.md#i-runnable-code-455-v180), the build's [05 → Runnable code](05-build-pipeline.md#runnable-code-what-the-build-does-455-v180). |

Two FENCES (not frontmatter keys) are read from page content too, since #485
E1 (v1.7.0) — the fence is the opt-in, so there is no setting for them:

| Fence | Effect |
|---|---|
| ` ```tikz ` | A LaTeX TikZ picture, drawn when the site is built (the Obsidian TikZJax plugin's own engine) and placed in the page as an SVG that follows the site's theme. `% alt: …` as its first line is what a screen reader reads; `\usepackage`/`\usetikzlibrary` lines before `\begin{document}`; one picture per fence; never `\documentclass`. A site carries only the Computer Modern faces its drawings use. |
| ` ```functionplot ` | A graph of y = f(x) in obsidian-functionplot 1.2.1's syntax (settings between `---` lines first — `title`, `xLabel`, `yLabel`, `bounds: [xMin, xMax, yMin, yMax]`, `grid`, `disableZoom`, and Plantoir's `alt` — then one `y = …` per line), checked when the site is built and drawn in the reader's browser from the site's own copy of function-plot, which a site carries only while one of its visible pages has a graph. |

Either kind that cannot be drawn shows students a one-line sentence in its
place and is reported to the teacher as the folder problem
`figuresCouldNotBeDrawn`. The rules and every case are in
`contracts/shared-rules.json` → `figureFences`; the reasons are in
[05](05-build-pipeline.md#diagrams-and-graphs-what-the-build-does-485-e1-v170)
and [06 → G](06-quartz-customizations.md#g-diagrams-and-graphs-485-e1-v170).

One CALLOUT is read from page content too, since #563 (v1.8.0), and it is
likewise its own opt-in: `> [!quiz]` at the left edge of a page is a
self-check question (multiple choice, select all, short answer, fill in the
blank), with `> > [!answer]` and `> > [!explain]` inside it. One that cannot
be checked shows its question with a short note, and is reported as the
folder problem `quizzesNotReady`, beside `figuresCouldNotBeDrawn`; one the
website reads differently from the folder check is reported, from the
site's build, as `quizzesReadDifferently` (#644). The rules
and every case are in `contracts/shared-rules.json` → `quizCallouts`; the
reasons are in [05](05-build-pipeline.md#self-check-quizzes-what-the-build-does-563-v180)
and [06 → J](06-quartz-customizations.md#j-self-check-quizzes-563-v180).

## A page saved with a byte-order mark (#1247)

Many Windows programs put three bytes, EF BB BF, in front of a UTF-8 file, and
an outside assistant did it to a teacher's page. Python's `utf-8` keeps them as
a character, so the opening `---` was not the start of the page and the build
found no settings: it showed them as words on the page, and **published a page
marked `draft: true`**. Nothing said so.

The mark is no part of a page's text (`contracts/file-formats.json` →
`pageText`). The build reads a page as `page_visibility.PAGE_ENCODING`
(`utf-8-sig`) wherever the file may be the teacher's own: in
`process_frontmatter`, which writes the build's copy back without the mark, so
every later reader of the copy is right; in the passes that write to the
teacher's page (the dates, the front page's title, the excluded folder's note);
and where a source page is read beside its copy. Foundation's and .NET's
ordinary readers drop the mark by themselves. Code that decodes bytes does not
(`String(decoding:as:)`, `Encoding.GetString`): on the Mac, changing the word
for a unit gave such a class page a second settings block.

Plantoir writes a page without the mark, and never rewrites one only to take it
off. Changing the form of the curriculum connections, and replacing a How I
Teach page's words, promise the rest of the page back byte for byte, and keep a
mark that was there. Undo puts a page back as it was.

<a name="whether-students-see-a-page"></a>

## Whether students see a page

The single most consequential field in the product, and the one where reading
the line is not the same as knowing the answer. Settled 2026-09-18 (GitHub
issue #140, `decision`, Russell): **an app's answer must be the BUILT SITE's
answer.** The governing rule underneath that is narrower and matters more —
*Plantoir must never call a page hidden while students can read it.*

**One page is kept off the site by its LOCATION, not by any key: the
teacher's How I Teach page** (`How I Teach.md` at the top of the course folder,
or of a section folder; #209). The keys below cannot be its guarantee, for a
reason this table itself states: a later `publishForSection<N>: true` beats
`publish: false`, and that is exactly what `publish_pages` and a teacher's
publish toggle write on a course-level page — and a page typed in Obsidian has no
key at all. So the build refuses the name wherever it would land at the top of a
site, whatever its settings say, and the `publish: false` a new one is given
matters only if the page is later moved into a folder. The rule and its name
cases: `contracts/shared-rules.json` → `howITeachPage`; the build's four points:
[05 → "The teacher's How I Teach page never reaches a site"](05-build-pipeline.md#how-i-teach).

### Why a hand-rolled reader gets this wrong

**The build never shows Quartz what the teacher typed.** Every page copied into
a section's content goes through `build_site.py` → `process_frontmatter`, which
loads it with `frontmatter.load` (python-frontmatter → PyYAML, **YAML 1.1**),
resolves this section's per-section keys onto a plain `publish:`, and writes it
back with `frontmatter.dumps`. Quartz then parses THAT with `gray-matter` using
`js-yaml` on its **`JSON_SCHEMA`** (`quartz/plugins/transformers/frontmatter.ts`
in v4.5.0 — the schema matters: it resolves only lowercase `true`/`false`, so
everything PyYAML did not already turn into a boolean arrives as a string), and
`patches/publish.ts` drops the page only when the value it gets is **the
boolean false or the exact string `"false"`**.

Three things fall out of that round trip, each of them a page a line reader
gets wrong:

* **YAML 1.1's spellings are real booleans.** `publish: no` and `publish: off`
  HIDE the page; `publish: yes` and `publish: on` publish it. Nine spellings
  each, and exactly nine: all lower, Initial, ALL CAPS.
* **Comments are gone, and so is anything that is not a boolean.** An inline
  `# comment` is stripped by the round trip, so `publish: true # covered
  Tuesday` publishes. Anything PyYAML cannot resolve becomes a STRING, and a
  string that is not `"false"` is published — `maybe`, `y`, `n`, `0`, `oN`.
* **Case matters, in opposite directions on either side of the round trip.**
  `publish: FALSE` hides (PyYAML resolves it and writes lowercase `false`),
  while `publish: "False"` does NOT (the quotes keep it a string, and
  `publish.ts` compares strings exactly). Quoting cuts both ways: `publish:
  'no'` is published where the unquoted spelling hides.

### The rule, in two predicates

The build consults four keys **in one order on every page it copies**,
regardless of which folder the page came from:

```
publishForSection<N>  >  publish  >  draftSection<N>  >  draft
```

A key naming another section is deleted unread. When the same key appears
twice, the LAST one wins — that is what PyYAML keeps.

**PUBLISH family** (`publish`, `publishForSection<N>`). Hidden if and only if
the value is one of the nine spellings of false, *or* is the quoted string
`false` spelled exactly that way. Everything else — including null, an empty
value, `~`, and every other string — publishes.

**DRAFT family** (`draft`, `draftSection<N>`), the legacy spelling with the
opposite polarity. The build asks `build_site._as_bool`: a real boolean counts
as itself, and anything else is turned into text, trimmed, lowercased and
compared with `"true"`. So an unquoted `yes` HIDES the page and a quoted
`"yes"` does not, while `TrUe` hides it either way. That asymmetry is why there
are two predicates and not one.

### Three answers inside, two outside

Each app's reader — `PageVisibilityReader` on the mac, `PageVisibilityReader`
in `windows-app/Plantoir.Core/Models/` (which `PageFrontmatter.IsDraft`,
`StoredDraft` and `Visibility` are collapses of), and `page_visibility.py` in
the shared Python — answers **three ways**: `visible`, `hidden`, and
`cannotTell` for a handful of forms it will not guess at (a value on the line
BELOW the key — over a blank line as happily as not, and **whatever is on the
key's own line**; see "A writer must take a value's CONTINUATION lines with the
key" below for why the second half of that sentence is the dangerous one — a
tag such as
`!!str false`, a block scalar, an anchor or alias, a flow collection, an escape
inside double quotes, an indented key, a value that starts with a character
YAML reserves (`%`, `@`, a backtick, `- `) or carries its own `key: value`, and
frontmatter the build cannot parse at all — tab indentation or an unclosed
quote, which until #246 stopped the whole build and since #246 (2026-09-25)
the build HIDES and names in a folder-problem finding; so the site's verdict
is hidden, each app's reporting of visible is the mild direction, and the
finding tells the teacher — see `05-build-pipeline.md` → "A page whose
settings cannot be read is hidden (#246)").

Two shapes are NOT `cannotTell` and are worth naming, because both were read
the dangerous way round before they were measured:

* **`publish:false`, with no space after the colon, is not a key at all.** YAML
  needs a space, a tab or the end of the line after the colon to make a mapping
  — so that line is one plain scalar, the page reaches Quartz with no keys, and
  it is PUBLISHED. (With another key beside it the same line cannot be parsed
  at all: that stopped the build until #246, and since #246 the build hides
  the page and names it.)
  Reading everything after the first colon called this page hidden.
* **YAML's whitespace is a space and a tab, and nothing else.** The
  non-breaking space Option-Space types on a Mac is not whitespace to YAML, so
  `publish: false<NBSP>` is the STRING "false\u{00A0}" and the page is
  published. Swift's `trimmingCharacters(in: .whitespaces)` and Python's
  `str.strip()` both strip it; both readers trim space and tab by hand instead.

  **One exception, measured and accepted, and the trigger is not the obvious
  one.** python-frontmatter's `YAMLHandler.export` ends with
  `yaml.dump(...).strip()`, and `yaml.dump` SORTS the keys — so the trailing
  non-breaking space survives only while something else sorts after `publish`.
  `publish: false<NBSP>` on its own comes out as `publish: false` and the page
  is HIDDEN, where these readers say visible; `title: x` beside it (or `zzz:`,
  or anything sorting after `publish`) leaves the space in place and the page
  is published, which is what they say. Not "when it is last in the block" —
  when it sorts last in the RE-DUMPED block. It is the mild direction, it is
  the only place the readers knowingly differ from the site, and the alone-form
  is pinned in `scripts/check_visibility_against_the_site.py` so the day the
  library stops doing this, the difference fails rather than quietly becoming
  something else.

  It is deliberately NOT a shared reading case. An invisible character in a
  JSON file that two platforms must match character for character is a trap
  laid for whoever next edits the list.

What happens to `cannotTell` depends on who asked, and this is the part to get
right:

* **Anything REPORTING to a teacher collapses it to VISIBLE.** The section
  graph (`AssistSectionGraph`; `AssistWorkspace.Plan` on Windows), Windows'
  scheduled deploy's "classes students cannot see yet"
  (`ScheduledDeploy.UnpublishedClassesIn`, until it went with #400 on
  2026-09-30 — neither app has such a list since #396; what is left is the
  classes a caller NAMES, each said as published or not), the index pointer, the dangling-link check,
  the "N linked pages stay visible" sweep (`AssistWorkspace.cs:692`), and the
  re-date planner. (No VIEW reads a page's flag — a sentence here said "the
  sidebar" until 2026-09-18 and there is no such reader; the sidebar lists
  courses.) Never to hidden: listing a live page among the ones still to
  publish costs a second look, while calling a page hidden when students are
  already reading it is the failure that reports success.
* **Anything DECIDING WHETHER TO WRITE needs certainty, not a match.** A page
  whose flag cannot be read is not "already the way you asked" — it is a page
  to write. `AssistSectionPage.visibilityIsCertain` carries that on the mac and
  `PlannedPage.VisibilityIsCertain` on Windows, and every place that skips a
  page because it already matches requires it: the publish plan's "already
  right" list (both the NAMED pages and the LINKED ones on Windows), the
  nothing-to-do sentence, the whole-unit count of what would move, and the date
  a linked page inherits from the class that brought it. Without it, "publish
  this page" on such a page answered `AssistWording.alreadyPublishedOne` (in
  `contracts/assist-wording.json`) and wrote
  nothing while the build was holding the page back — reporting success about
  the exact failure this rule exists to remove. **The honest way to find these
  is to grep for every place a collapsed "visible" decides to SKIP a write**,
  rather than to trust a count: the number differs between the platforms
  because the plan layers are not the same shape.
* **Anything WRITING to a teacher's file never collapses it at all.**
  `AssistPageVisibility.setting` on the mac and `PageFrontmatter.SetDraft` on
  Windows: the "already right, change nothing" shortcut fires only on a
  CONFIDENT reading that already matches; on `cannotTell` it writes the flag
  out in full, in whichever direction was asked for. A writer that believed the
  reporting collapse would decline to publish a page on the strength of a
  guess, and tell the teacher it had published it.

  **The gate reads all four keys; the write goes to one.** Which key is written
  is decided by where the page lives, and that is the only thing a page's
  folder decides — so `SetDraft` takes a section NUMBER as well as a key, and
  it is required rather than optional. An optional one would make a second
  rule: omitted, the gate would judge the page on that key alone, while the
  build reads `publishForSection<N>` FIRST on every page, so a section-local
  page carrying a stray per-section key could have its write skipped in the
  dangerous direction. (The mac's `setting` has the same asymmetry, taking
  `forSection` and `isSectionLocal` separately.)

The forms that read `cannotTell` are pinned in each platform's OWN tests
(`PageVisibilityReadingTests` on the mac, `Plantoir.Tests/PageVisibilityReadingTests.cs`
on Windows), not in the shared contract. A shared case says what the SITE does;
writing `expectVisible: true` for a form the site HIDES would oblige the other
platform to be wrong in the same direction rather than merely allow it.

**With one deliberate exception, added 2026-09-19 with issue #176.** The test
is not "can the reader read it" but "does the REPORTING answer match the site",
and for two continuation forms it does: `publish: false` with an indented
`false` under it, with or without a blank line between them, is PUBLISHED by
the site — the fold is the string `"false false"`, which is not `"false"` —
and both readers answer `cannotTell`, which reporting collapses to visible.
Those two are in `readingCases`, and they earn the place because the reader
that got them wrong got them wrong CONFIDENTLY, which is what let a writer's
already-right gate turn "hide this page" into a no-op. The polarity siblings
(`no`, `off`, `FALSE`, `true`, `maybe` with a value below) are equally honest
and add nothing the two do not, so they stay in each platform's own tests.

### What a WRITER does with an odd value

Four rules, all deliberate. The first two are about the VALUE; the last two are
about finding the line, and are the ones a writer gets wrong by being written
separately from the reader:

* **A page that already SAYS what was asked is left alone**, however oddly it
  says it. `publish: maybe` publishes the page, so "publish this page" is
  answered `AssistWording.alreadyPublishedOne` and the file is not touched. Tidying
  the value to `true` would be an edit nobody asked for, in a file Obsidian very
  likely has open, and it would throw away whatever the word meant to the
  teacher. Asked to HIDE the same page, it changes and the odd value goes —
  the only way to say the opposite of what it says is to say it plainly.
* **A value being carried to another section is copied character for
  character.** `SectionAdder` (both apps') and
  `setup_course.per_section_frontmatter` copy a
  `publish`-family value exactly, comment and quotes and all: whatever the
  build makes of the original it makes of the copy, so no reader standing
  between the two can invert it. The exception is a value that runs onto the
  NEXT line (a block scalar, or a key with the value indented beneath it),
  which cannot be copied to another key's line at all; that, and a DRAFT value
  the reader cannot read, are written as HELD BACK — and the continuation
  lines are taken WITH the key, because an indented scalar left behind lands
  under whatever key follows and makes a block the build cannot parse — which
  stopped the build until #246, and since #246 hides the page and names it. A key with nothing after it
  is the one exception: that is a null, which PUBLISHES the page, so the copy
  keeps it a null rather than deciding for the teacher. A page wrongly held back is
  one a teacher notices and fixes; a page wrongly published is one nobody
  notices at all.

  **The carry asks the one reader, so correcting the reader moved it** (issue
  #176, 2026-09-19). `SectionAdder.publishValue` / `PublishValue` now reads a
  legacy `draftSection1: false` or `: no` with a line under it as `cannot tell`
  rather than off the key's own line, so both are carried HELD BACK where the
  mac used to carry them as published; Windows had already moved. Measured,
  **neither app reproduces the site here and neither is trying to.** The site
  PUBLISHES `draftSection1: false`, `: no`, `: true` and `: yes` each with an
  indented `x` under them — the fold is `"false x"`, `"no x"` and so on, which
  `_as_bool` cannot make a boolean of, so `process_frontmatter` writes
  `publish: true` — while `draftSection1:` over an indented `true` is the
  boolean and the page is HIDDEN. Both apps err HELD BACK on all five; the mac
  in four rows now, as Windows does. Uniformly held back is the documented
  preference and it is what `setup_course.per_section_frontmatter` writes.
* **A writer takes the LAST line naming a key, because the reader does and the
  build does.** PyYAML keeps the last of two identical keys. A writer that set
  the first left `publish: true` above a `publish: false` the build still
  obeys, and a carry that read the first took the value PyYAML throws away.
* **A writer finds the line with the READER's own matcher, never a prefix
  test.** `publish : false` and `"publish": false` are the same key to YAML and
  were invisible to `hasPrefix("publish:")` (and to C#'s `StartsWith(key)` plus
  a colon test) — so publishing such a page INSERTED a second `publish: true`
  above it, PyYAML kept the last, and the page stayed hidden while the teacher
  was told it had been published. `PageVisibilityReader.valuePart` is that
  matcher on the mac, `PageVisibilityReader.ValuePart` on Windows, and
  `page_visibility`'s key pattern in the Python. **Leaving the reader ahead of
  the writer is its own bug class**, and it is the one to check first in any
  new writer.

  The mac rebuilds the line in the plain spelling; Windows rewrites the value
  after the colon and keeps whatever the teacher wrote before it, including an
  inline `# comment`. Both end with the page really saying what was asked,
  which is what the contract pins — `pageVisibility.writingCases` stays inside
  the subset where the two agree and says so.

* **A writer must find the BLOCK the way the reader finds it, too.**
  python-frontmatter's fence is `^-{3,}\s*$` — three dashes OR MORE — and it
  tolerates blank lines before the opening one. A writer that insisted on
  exactly `---` at line 0 decided a page fenced with `----` had no frontmatter
  and PREPENDED a block of its own, leaving the teacher's real frontmatter
  behind it as body text, printed to their students. One fence finder serves
  the reader and the VISIBILITY writers on both platforms. (`...` is not a
  closing fence: python-frontmatter does not accept one, and Windows'
  `Block.Parse` did until 2026-09-19, which read a block as ending early.)

  **Other finders are still hand-rolled, and knowing which is which matters
  more than unifying them.** `SectionAdder`'s WAS one — strict on both
  platforms, the very first line exactly `---`, recorded here as parity — until
  it was measured to PUBLISH pages: a page it could not find the block of got
  no `publishForSection<N>` for the new section, and a page with no key is
  shown, so a page hidden in section 1 appeared in the new section (#175,
  2026-09-25; the build's own `process_frontmatter` read section 2 as
  `publish=None` for a `----` fence, a blank line before the fence, a space
  after it, and Windows line endings). The mac's `frontmatterLines` now asks
  `PageFrontmatter.block`, and its two writers splice by LINE inside the block
  rather than rebuilding `---` + block and cutting the old text by a character
  count — the old arithmetic, pointed at the lenient finder, left `…-0400e`
  on the new date and made a Windows-line-ending page lose its frontmatter
  entirely. The cases are `contracts/course-management.json` →
  `sectionNumbers.addingKeysToAPage`; Windows' `SectionAdder.FrontmatterLines`
  and `ExtendFrontmatter` made the same change on 2026-09-30 (#282, bundle 2:
  shared finder, splice by line index, each new line taking the ending of the
  line it follows, inserted after the last key's whole value), and
  `SectionAdderContractTests` runs the eight cases as bytes. `CourseRestorer`'s
  finder was strict on Windows and, since the mac's `PageFrontmatter.block` was
  loosened for the reason above, lenient on the mac — so a restore reached
  different pages on the two platforms, which is
  [issue #177](https://github.com/russellgordon/plantoir/issues/177). Russell
  decided it on 2026-09-19 (and again 2026-09-25): the restore uses the SHARED
  finder, on both platforms. The mac's has since #140; since #182 (2026-09-25)
  it also carries and drops each key WITH the lines it owns (below). Windows
  took both on 2026-09-30 (#177/#308, bundle 2): `CourseRestorer
  .FrontmatterBounds` is gone, `SettingPerSectionKeys` walks
  `PageVisibilityReader.LinesOwnedByKey`, and `SectionRestoreTests` runs
  `backups.restoringOneSectionsKeys`. Blank lines before the opening fence
  are DROPPED by both restores: the mac's `settingPerSectionKeys` starts its
  rebuilt page at the fence, and Windows' does the same since 2026-10-01
  (parity bundle 10). Windows had kept them from bundle 2 and asked the mac
  whether to keep them too; Russell chose one behaviour, the mac's, and the
  ask was withdrawn. Harmless to the build either way — the case is
  `restoringOneSectionsKeys` → "a blank line before the opening fence is
  dropped from the restored page". The trap to avoid
  is reading "one fence finder" and making the MAC strict, which puts the
  second-block bug straight back.

* **A writer must take a value's CONTINUATION lines with the key.**
  Replacing a key's line alone orphans the indented line below it onto the new
  value, so `publish: >-` with `  false` under it, asked to be HIDDEN, becomes
  the multi-line plain scalar `"false false"` — a string that is not
  `"false"`, so the page is PUBLISHED while the teacher is told it was hidden.
  When the orphan is a MAPPING it is a `ScannerError` and the whole build
  stops instead. Both measured, python-frontmatter 1.3.0 / PyYAML 6.0.3.

  The rule is `setup_course.per_section_frontmatter`'s, which has done this
  since 2026-09-18, and it is the same stepping the reader's
  `firstNonBlankLine` does: walk forward from the key, STEP OVER blank lines
  and `# note`s **at any indent** rather than stopping at them, stop at the
  first line that is not indented, and take everything up to the last indented
  line that was not a comment. So a complete value followed by an indented note
  keeps the note — nothing is taken, because no value line was found below it —
  while a note with a real value under it goes with the value, which is what
  the reader sees through it anyway. Do not try to PARSE the block scalar;
  only find where the value ends.

  **"At any indent" is the half that drifts, and it has drifted twice.**
  Windows' first `ContinuationLines` stepped over a comment only when it was
  indented, and `setup_course.per_section_frontmatter` did the same until
  2026-09-19 — so a note at COLUMN 0 between a key and its value ended the
  walk. Measured for the splitter: `publish:` / `# note` / `  false` is HIDDEN
  before the split and **VISIBLE in section 1** after it (section 2 gets the
  value and is hidden), and with a single section it happens to survive, which
  is why nothing noticed. On the mac the two halves now share one predicate,
  `PageVisibilityReader.isSteppedOverLookingForAValue`, used by
  `firstNonBlankLine` and by `continuationLineIndices`, precisely so a reader
  and a writer cannot step differently again.

  **A value below a key is a value below a key however complete the key's own
  line looks — and the READER has to be the one that says so.** Measured,
  `publish: false` with an indented `false` under it is the string
  `"false false"` and the page is PUBLISHED; so are `no`, `off` and `FALSE`
  (`'no false'`, `'off false'`, `'FALSE false'`). A reader that consults the
  next line only when the key's line is EMPTY calls all of those `hidden`, and
  calls it CONFIDENTLY — which is the part that bites, because the writer's
  "already right, change nothing" gate then returns before the writer or its
  continuation sweep ever run. Asking to hide such a page was a NO-OP: the
  file untouched, the teacher told it was already hidden, students still
  reading it. **The sweep cannot save a page the writer is never asked to
  write.**

  So the reader answers `cannot tell` whenever the first line that could be
  a value is indented, whatever is on the key's own line. Reporting then says
  visible — which is what the site does — and the writer writes the flag out
  in full and sweeps. Measured after that write: `False` → HIDDEN. It changes
  none of the 54 shared `readingCases` that existed before it.

  **"The first line that could be a value" had one exception until #188 (2026-09-25),
  and it reached this same fault.** A line of INDENTED DASHES — `publish: false`
  over `  ---` — never reached the rule above, because `isFence` trimmed leading
  whitespace before testing for dashes and so took `  ---` for the CLOSING
  fence. python-frontmatter's own boundary is `^-{3,}\s*$` matched line by line,
  which allows no leading whitespace at all, so the build reads that line as
  part of the value and the site PUBLISHES the page (`"false ---"`), while the
  reader said `hidden` — confidently — and "hide this page" was a no-op.
  `publish: no` over `  ---` behaved the same; `publish: >-` and `publish:` over
  `  ---` were written but the `  ---` was left behind, because the sweep is
  bounded by the block's close, which was the fake fence. On a course page the
  same early close let ADDING A SECTION split section 1's key from its value:
  measured, section 1 turned hidden and the new section read `"false ---"` and
  was published.

  **The fence rule is now asymmetric, on the mac and in the build's own
  splice.** The CLOSING fence is three or more dashes at column 0, trailing
  spaces and tabs only (`PageVisibilityReader.isFence`,
  `build_site._is_frontmatter_fence`); the OPENING fence may be indented
  (`isOpeningFence`, `_is_opening_frontmatter_fence`), because
  `frontmatter.parse` strips the whole document before it matches, so the
  indent of the first line is gone by the time the regex looks — measured,
  `  ---` / `publish: false` / `---` is HIDDEN on the site. Every mac writer
  finds its block through that one finder (`PageFrontmatter.block` →
  `fenceIndices`), and the page copier's builder-agreement guard asks the same
  `isFence` rather than keeping its own copy. Measured over 3,000 seeded pages
  against python-frontmatter's own `detect`/`split`: the old finder disagreed
  on **1,316**, the new one on **0**, and the build's Python copy the same
  (1,316 → 0) — `research/frontmatter-fences/`, which regenerates the corpus
  from its seed.

  **Rejected: a symmetric "never indented" rule.** It sees no block behind an
  indented OPENER, which python-frontmatter does read, and every writer then
  prepends a second block and turns the teacher's own into body text — #140's
  bug. `testAnIndentedOpeningFenceIsStillFrontmatter` and the contract's
  indented-opener writing case are the guard, and they pass on the old finder
  too, on purpose.

  **One shape's STRUCTURE changes, and the apps and the build answer it
  differently on purpose.** A page whose only closing-looking line is indented —
  `---` / `title: x` / `  ---` / body — has no closed block to python-frontmatter,
  so every line of it is body text and the page is PUBLISHED. Since #188 the
  apps agree it has no block, and the visibility writer PREPENDS one of its
  own, as it does for any fence that is never closed: measured, the page goes
  from published to HIDDEN. This is the move #140 teaches nobody to make, and
  it is right here because there was never a block for it to push into the
  body — those lines already were the body. The app's DATE writer
  (`PageFrontmatter.settingCreated`, re-date and make-room) does the same —
  measured `.written`, and the site reads the new date — and that was kept
  rather than refused: those are a teacher's requests, and the app reads the
  date back to order the section's classes, so a page it declined would drop
  out of that order. The build's date splice (`_setting_frontmatter_value`)
  REFUSES the same shape instead, as it refuses every block that is opened and
  never closed: it runs unattended on every build over the teacher's own
  files, and the site is dated anyway because the build dates its own copy.
  All three are contract cases (`pageVisibility.writingCases`,
  `datesAndTitles.writingCases`, `atBuildTime.writingCases`). (This paragraph
  said at first that a date is "not worth restructuring a teacher's file
  for" — true of the build, and contradicted by the app's own date writer, as
  the review found.)

  **What a teacher sees change on upgrade, with nothing written.** The reader
  answers differently on pages it used to close early, and it says so on
  screen the moment the app is updated — no file is touched and no trail line
  records it, because no trail event carries a visibility READING (all 75
  `mustRecord` events were checked; none does). Measured over the same 3,000
  pages, each judged on the site with #246's build (a page whose settings it
  cannot read is hidden): **99 that the app showed as hidden now show as
  published** — the site was publishing every one of them all along, so the
  app is catching up with what students could already read; 15 go from "says
  nothing" to hidden, all of them hidden on the site; and 12 that the app
  showed as hidden now show as published while the site HIDES them — every
  one a page the build cannot parse (a tab used as indentation, or an
  indented line below the value that YAML cannot fold into it), which since #246 the build hides and names in
  a folder-problem finding, so reporting visible there is the documented mild
  direction and the finding says what is wrong. Pages the app calls hidden
  while the site publishes them: 99 before, **0** after. A `cannot tell` guard
  for the pages that went the other way was considered by the plan's review
  and not needed on this base. Whitespace python's `\s` matches and the apps'
  trim does not — a non-breaking space, a FORM FEED or a vertical tab after
  the dashes — closes a block for the build and not for the apps, and a
  byte-order mark is its own case. The review's extended fuzz (seed 31337,
  3,000 pages with `---\f` among the fences) disagreed on 199 pages, every one
  a form feed after the dashes; without it, 0 of 2,663. None of these was
  measured on a real page; they are named here rather than coded for.
  [Issue #188](https://github.com/russellgordon/plantoir/issues/188).

  **Windows fixed all of this on 2026-09-19 — and the indented-dashes shape
  on 2026-09-30 (#308, bundle 2: `IsFence` for the close, `IsOpeningFence`
  for the open)** — `PageVisibilityReader
  .ReadScalar` for the reading, `PageFrontmatter.ContinuationLines` for the
  sweep, used by both of `SetDraft`'s branches; tests in
  `PageVisibilityReadingTests` →
  `AValuesContinuationLinesGoWithIt` (14 rows),
  `AValueBelowACompleteLookingOneIsStillAValueBelow` (6) and the two beside
  them. **The mac followed the same day**, issue
  [#176](https://github.com/russellgordon/plantoir/issues/176), implementing
  Windows' design unchanged:
  `PageVisibilityReader.reading(ofValue:followedBy:)` for the reading,
  `PageVisibilityReader.continuationLineIndices` for the sweep, called from
  both branches of `AssistPageVisibility.setting`, with the stepping shared
  through `isSteppedOverLookingForAValue`. Tests:
  `PageVisibilityReadingTests.testAValuesContinuationLinesGoWithIt` (16 rows —
  Windows' 14 plus two of the mac's own),
  `testAValueBelowACompleteLookingOneIsStillAValueBelow` (6),
  `testABlankLineDoesNotEndAValueEither`, the two guards and the CRLF test.
  The two apps agree at the three-way level again.

  Two continuations are not indented and are swept anyway, both measured, both
  a stopped build if left: a column-0 `# note` between a key and its value
  (the reader steps over a comment at any indent, so the sweeper must too),
  and a column-0 block SEQUENCE directly under a key with an empty value
  (`publish:` over `- a` is the list `['a']`). A sequence under a key that
  HAS a value is left alone — that page is a `ParserError` before anything is
  written, so there is nothing to rescue and sweeping a teacher's list on that
  guess would be the larger mistake. `keyValueWasEmpty` is therefore asked
  BEFORE the key's line is rewritten: the rewrite always puts a value there,
  so asking afterwards always answers false and the sequence is never swept.

  **What was REJECTED, with the reasons, so they are not proposed again.**

  * *Gating the sweep on `isCompleteOnItsOwnLine`* — the obvious shape, and
    it is wrong: it would leave `publish: false` / `  false` published after a
    hide, which is the dangerous row.
  * *Fixing the sweep and leaving the reader* — the fix the first Windows
    round made, and it buys nothing on the dangerous path, because `setting`'s
    "already right" gate returns BEFORE the writer runs. The generalisable
    lesson: when a reader and a writer are fixed in the same piece, check
    which of the two the early return lives in.
  * *Tidying `build_site._first_non_blank` to step over comments too* — it
    steps over blank lines but not comments, unlike every other stepping in
    this family. Measured consequence: `publish: false` / `# note` /
    `  false` is a page the build cannot parse, and `_is_draft` calls it
    hidden. **Left alone deliberately.** Since #246 it is unreachable from
    the build: `process_frontmatter` catches the reader's error and rewrites
    the build's copy to `publish: false` over the page's body, so `_is_draft`
    never meets the original block. (Before #246 it left the copy
    byte-identical after printing the reader's message, such a page reached
    the merged tree with its comments intact, and every page that could reach
    it stopped the Quartz build anyway — so the gap never had a teacher behind
    it); and `scripts/build_site.py` is inside
    `.githooks/pre-commit`'s publishing closure, which engages `RELEASING.md`'s
    rule that a release changing the publishing path needs a full
    `verify-deploy` run. Twenty minutes and three credentials for a two-line
    tidy in a function production never reaches. If it is ever changed, change
    it with something else in that file.
  * *Putting the sweeper in `PageFrontmatter`, where Windows keeps theirs* —
    on the mac `PageFrontmatter` is the date and title writer and
    `PageVisibilityReader` is "the one place that knows the rule". Finding
    where a value ENDS is reading, and it has to step identically to
    `firstNonBlankLine` two functions above it.

  **`verify-deploy.sh` is NOT owed for this change, and the argument is a
  measurement rather than a file list.** `scripts/page_visibility.py` is
  imported by `scripts/build_site.py`, which IS in the publishing closure, and
  the hook matches literal paths — so "nothing in the closure changed" is a
  fact about a list, not a reason. What was measured, over every shipped page
  in `support/example_content` and `support/skeletons`: **9,553 pages; 387
  hidden before the change and 387 after; 0 `publish` lines followed by an
  indented line; 0 coverage-map verdicts moved.** And over the same trees for
  the splitter change: **11,891 pages, 0 whose split output moves.** Nothing
  the build does changes.

  **Three of this app's own write paths orphaned a continuation** (all three
  fixed by 2026-09-25: #175's review, #182 and #186), and they are named here
  rather than left to be discovered:

  * ~~`SectionAdder.extendFrontmatter` inserts the new section's
    `createdSection<N>` / `publishForSection<N>` pair after the last
    per-section KEY LINE~~ — **fixed 2026-09-25 by the review of #175**: the
    pair now goes after the last key's continuation lines
    (`continuationLineIndices`, asked on the whole file's lines, bounded by the
    block), and a setting that runs onto the next line is carried as held back
    and counted on the trail (`section added`). Measured before the fix, a page
    HIDDEN in section 1 became VISIBLE in both sections (`None` and
    `'false false'`); after it, hidden in both. Case seven of
    `course-management.json` → `sectionNumbers.addingKeysToAPage`.
    [Issue #181](https://github.com/russellgordon/plantoir/issues/181) is
    all section adder: this is its mac half. Windows' half is
    `SectionAdder.cs:222-234`, which still inserts after the key line; the
    seventh `addingKeysToAPage` case is what closes it there (the `windows`
    issue from #175 carries it).
  * ~~`CourseRestorer.settingPerSectionKeys` swaps this section's key line for
    the backup's without either side's continuation lines~~ — **fixed
    2026-09-25 by #182.** Measured before the fix, on #246's build: a live
    `publishForSection1:` / `  a: 1` whose backup had no such key was left as
    `  a: 1` alone, a block the build cannot read, so the page went HIDDEN in
    every section; a backup's `publishForSection1: >-` / `  false` (hidden)
    came back as `publishForSection1: >-` alone — empty, PUBLISHED; and a
    live `draftSection1: >-` / `  # note` left its note to join a restored
    `|-` scalar (`"false\n# note"`, PUBLISHED). Both halves of the swap now
    walk `PageVisibilityReader.linesOwnedByKey` — `continuationLineIndices`
    with ONE clause changed: an indented line counts even when it is a
    `# note`, because a note under a key that is REMOVED attaches to whatever
    arrives in its place. Separate function, not a flag: the reason they
    differ is a sentence, and a flag on this family is how "step over comments
    only when indented" diverged three times. Restored lines now go after the
    last line any per-section key OWNS: placed after the last line that
    merely NAMED one, restoring section 1 onto a page whose last key was
    section 2's `publishForSection2: >-` / `  false` split section 2's key
    from its value and PUBLISHED section 2 (a finding of #182's plan, not of
    the issue). And when this section has no line on the live page and the
    block has no column-0 level for a new key (#186's shape — `---` /
    `  a: 1` / `---`), the page is left exactly as it is and COUNTED:
    `restoreSection` returns the count, the transcript adds
    `AssistWording.sharedPagesWhoseSettingsCouldNotBePutBack`, and the trail
    gets `page settings left as they were`. Six whole-file cases, byte-compared
    by the mac and judged on the site per section by
    `check_visibility_against_the_site.py`: `course-management.json` →
    `backups.restoringOneSectionsKeys`.
    [Issue #182](https://github.com/russellgordon/plantoir/issues/182).
  * ~~**`setting`'s own INSERT branch** CREATES an orphan~~ — **fixed
    2026-09-25 by #186.** A block whose first line is indented got the new
    key inserted above it at `openIndex + 1`, and that indented line became
    the new key's value. Measured on #246's build: `---` / `  a: 1` / `---` is
    VISIBLE, and after a hide it was a block the build cannot read (it stopped
    the build until #246; since, it is hidden and named — so the same write
    asked to SHOW the page hid it); `---` / `  false` / `---` after a hide was
    `"false false"` and stayed PUBLISHED while the teacher was told it was
    hidden. There is nothing to SWEEP there; the fix is WHERE a new key may
    go. `PageVisibilityReader.placeForANewTopLevelKey` answers the first line
    inside the block, as before — and nil when the block's own first line,
    blank lines and `# note`s aside, is indented or names no key (a flow
    collection, `- a`, a bare scalar, `a:1`; a quoted key and `? key` DO name
    one). Nil means nothing is written: `setting` and
    `PageFrontmatter.settingCreated` return `.noRoomForAKey` — a three-way
    `FrontmatterWriteOutcome` (`written` / `alreadyRight` / `noRoomForAKey`)
    replaced their `changed` flag, because `changed: false` could not tell
    "already hidden" from "declined", which is the lie this issue was about.
    Every caller says so: the publish/unpublish plan asks the real writer at
    plan time and names the page on the card and in the reply
    (`AssistWording.pagesWhoseSettingsCannotBeAddedTo`), a whole unit no
    longer answers "already hidden" about pages it declined, a re-date and a
    make-room name the pages they could not date, the section restore counts
    them (#182), the page copier's plain-key append declines too (its
    read-back then refuses the copy), and the trail records
    `page settings left as they were` with the act and the count. The build's
    date splice follows the same rule (`_place_for_a_new_top_level_key`).
    **Rejected** (measured by the first attempt, 2026-09-19, over 384 block
    shapes): inserting at the END of the block (fixes none and moves a shared
    case's bytes), writing the key at the block's own indent (the site hides
    the page and this app reads it visible for ever; a second write
    duplicates the key), refusing whenever ANY line is indented (refuses
    `tags:` over `  - a`, the commonest page there is), and re-indenting the
    teacher's block (rewriting their YAML is what `PageFrontmatter` exists not
    to do). The honest cost: on `---` / `  a: 1` / `---` a HIDE now leaves the
    page visible, where #246's build had been hiding it by accident, because
    the orphan made the block unreadable — the teacher is told instead, and
    told which page. Contract cases: four `pageVisibility.writingCases` (with
    `expectOutcome`), one `datesAndTitles.writingCases`, one
    `atBuildTime.writingCases`.
    [Issue #186](https://github.com/russellgordon/plantoir/issues/186).

  All three were pre-existing and all three were shared with Windows, which
  took #182, #186 and #188 together on 2026-09-30 (#308, bundle 2):
  `PageVisibilityReader.PlaceForANewTopLevelKey` / `NamesATopLevelKey`, and
  `SetDraft` / `SetCreated` answer `FrontmatterWriteOutcome.NoRoomForAKey`.
  **Windows' callers have NAMED the declined pages since 2026-10-01** (#308,
  bundle 9; the four `pagesWhose…` / `pageWhose…` keys left the ledger the
  same day): `PlanPublish` asks the real `SetDraft` at plan time and moves a
  declined page out of `Changes` into `PublishPlan.CannotBeAddedTo`, so the
  card names it and never says "No page would change." or
  "already hidden" about it; the publish/hide reply, a whole unit (plan and
  apply), a re-date (`PagesWhoseNewDatesCouldNotBeSet`, and the hide an
  overflowing class could not take) and a make-room (by the class's NEW name)
  name them too, a page declined only at the WRITE (edited since the plan)
  included; the undo label leaves plan-time declines out; and the trail
  records `page settings left as they were` with the act ("publishing
  pages", "hiding pages", "re-dating classes", "making room for a class")
  and the count. Pinned by `DeclinedPagesAreNamedTests`. The make-room
  reply's "moved N onto later class days" counts only classes actually
  written, as the mac's `ClassInsertionPlanner` does (a declined class, one
  already on its date and a failed write are not "moved"; review F1).
  **Since 2026-10-01 every count in that reply is of what was WRITTEN**
  (#422, bundle 10): "Renamed N" counts renames that happened (a rename
  whose new name is taken — a page the teacher made after the plan was
  shown — is not one, and the chain of renames below it fails with it,
  which is the "highest day first" rule refusing to land on a name in use);
  links are rewritten only for renames that happened and "updated N links"
  counts them on pages that were SAVED; a class whose rename did not happen
  is re-dated at its OLD path, never under the new name (which may be the
  teacher's own page); a blank class whose name is still taken is not
  written and not counted in "Made room for N" (the sentence is left out
  when none was); and every page a write did not finish — a rename, a
  date, a page of links, a blank class — is NAMED with Windows' own
  sentence `AssistWording.PagesAChangeCouldNotFinish` (since #425 on
  2026-10-03 the generated key `wording.pagesAChangeCouldNotFinish`, whose
  MAC words are now the source — "…before it goes on your website" rather
  than "before you publish"), and the trail records `making room did not
  finish every page` with counts by kind (no `appliesOn` since #425: the
  mac's `ClassInsertionPlanner.apply` records it too, carries past a failed
  write instead of throwing, and re-dates a class whose rename did not
  happen at its OLD path, as Windows does). The bare `catch { }`
  that swallowed a failed date write is gone. And `PlanPublish` now leaves a
  declined page out of the pages the front page and dates are worked out
  from by PATH (`AssistWorkspace.WithoutDeclined`), not by file name, so a
  second `index.md` is not taken out with it (fix review note 3). The test
  pins `WithoutDeclined` itself (`ADeclinedPageIsMatchedByPathNotByItsFileName`)
  because, when #422 was written, the planner kept one page per file name
  upstream and the collision was not reachable end to end. **That changed
  in the same bundle:** keying the WHOLE planner on paths — first set aside
  here as larger than #422 asked — was taken up by the bundle 10 review
  (R5), because once #420 made every publish follow links, a file-name key
  let publishing one of two same-named pages follow the OTHER one's links
  (more published than the plan showed). `PlanPublish` now keys pages,
  `chosen`, `linksFrom`, `referrers`, the walks and Key Links by path, asks
  about a name that fits two pages, and names same-named pages with their
  folder in the contract's `pageNameInFolder` shape; measured by
  `PublishFollowsLinksTests.TwoPagesWithOneNameEachBringOnlyTheirOwnLinks`
  and `.ThePlanSaysWhichOfTwoSameNamedPagesGoes`, both red against the old
  planner (it planned the other index page's "Answer Key"). Doc 10 → "And
  the walk is keyed by PATH". Left as the product question #422 records
  (Russell, 2026-10-01: leave it): a declined class's linked material is
  still published by the walk and keeps its own date — wider now that
  every publish follows links.
  **Getting a section ready for the start of the year and the links
  checklist's Publish name them too since 2026-10-01** (#421, bundle 10 —
  the two callers bundle 9 found still dropping the outcome). Start of year
  (`AssistWorkspace.StartOfYear.cs`) used to discard the `DraftEdit`, so the
  reply could say a class went into draft while students could still see it
  — the damaging direction; now a declined page is NOT saved (not even the
  half of a two-key write that succeeded: `publish: false` beside a stray
  `publishForSection<N>: true` still leaves the page up), is named with
  `pagesWhoseSettingsCannotBeAddedTo` after the `done` sentence (alone, when
  nothing at all went into draft), and the "Hidden: N" count and the
  trail line's class/page counts are what WAS put into draft; the declined
  page is one of the line's "N left as they were", as
  `activityTrail.mustRecord` says, never a second line. The links checklist
  (`PublishLinksChecklist`) used to count a declined ticked page as "left
  hidden" and remember it as if the teacher had left it; now it collects the
  ticked classes' plan-time `CannotBeAddedTo`, any write-time decline of a
  class's page or a ticked row (a declined row gets no date either), keeps
  them out of `Written`, the remembered-unticked list and the
  left-with-their-page list, names them at the end of the reply
  (`LinksChecklistPublished.Reply`, which the dialog now calls), and records
  `page settings left as they were` with the act "publishing pages that
  links lead to". Rejected: naming them on the start-of-year PLAN (the
  contract's `startOfYear` says nothing of declines, and probing the writer
  for every page at plan time changes no code the plan hashes — left for the
  mac to decide, not invented here). Pinned by
  `DeclinedPagesAreNamedTests.StartOfYearNamesAClassItCouldNotPutIntoDraft`
  and `.TheLinksChecklistNamesAPageItCouldNotPublish`.
  The first two are not reached by the fixed reader or writer at all
  — neither calls `setting`. The rule above is now kept by every one of them.

  **The same rule for the DATE and TITLE writers (#199, 2026-09-25, mac).**
  `PageFrontmatter.settingCreated` (every re-date, move, insert and the
  section index pointer) and `settingTitle` (renames, the unit-word rename)
  replaced a key's line alone, and so did `SectionAdder`'s copy of a section's
  landing page and its scaffold. Measured with python-frontmatter 1.3.0 /
  PyYAML 6.0.3: a date or title below its key, folded, or quoted over two
  lines read on the site as the new value and the old one JOINED
  (`2026-09-24T07:00:00.000-0400 2026-09-08T07:00:00.000-0400`,
  `Unit 1, Day 2 Unit 1, Day 1`, `Unit 1, Day 2 Day 1"`), and a `# note`
  between key and value STOPPED the build — while the app read the new value,
  so the two disagreed about a class's day in silence. None is a visibility
  key, so none could publish a hidden page; each needed a hand-typed shape.
  All four now go through `PageFrontmatter.replacingKeyLine`, which asks
  `continuationLineIndices` BEFORE replacing the line (with `keyValueWasEmpty`
  from the reader's matcher), removes bottom-up, and keeps the line's `\r`;
  `SectionAdder` walks its replacements from the bottom of the block so a
  removal never moves a key still to come. Cases: `file-formats.json` →
  `datesAndTitles.writingCases` (13, whole-file, with `expectSiteReads`),
  run as bytes by `FileFormatsContractTests` and re-checked against the real
  build in the image by `scripts/check_dates_and_titles_against_the_site.py`.
  **Two more shapes, from its review:** a quoted or flow value continued at
  COLUMN 0 (`title: "Unit 1,` / `Day 1"`, `title: [Unit 1,` / `Day 1]`) —
  PyYAML reads each as one value, the indentation rule stopped at the second
  line, and leaving `Day 1"` behind made the page unreadable to the build
  (ScannerError). `replacingKeyLine` now also takes lines until an open
  quote or bracket closes, at any indent (`linesUntilOpenValueCloses`: `"`
  honours a backslash escape and `'` a doubled quote; a quote that never
  closes inside the block takes nothing). Its limit, recorded rather than
  fixed: "never closes" means never closes LEXICALLY — on a page that ALREADY
  fails to build, a quote left open on one key can be closed by a quote on a
  later key, and every line up to that one goes with the value (probe:
  `title: "Unit 1,` then `description: say "hi"` — a ParserError before, a
  page that builds with the new title and no `description:` after, which is
  what YAML's own scanner makes of it). The scanner also ignores comments, so a
  `'` inside a `# note` within a multi-line flow value, or an apostrophe in a
  plain scalar in a flow list (`[teacher's day]`), opens a quote; every such
  shape the review tried fell back harmlessly (to `continuationLineIndices`,
  or to "never closes"). And a QUOTED date with a note after
  it (`created: "2026-09-08T09:30:00.000-0400" # moved`) was rewritten as
  `…-0400"` — `timeAndOffset` stripped quotes only from the two ends, so the
  closing quote stayed on the tail, and Quartz replaces a date it cannot read
  with today. It now reads a quoted value INSIDE its quotes and an unquoted one
  up to a ` #` comment (`scalarText(ofRawValue:)`); the quotes and the note go
  with the old value. Three more cases (13 in all).
  **Not in it, recorded:** an all-indented block — `settingTitle` declines it
  silently, and `settingCreated` INSERTED `created:` at `openIndex + 1`, above
  the indented line, which was #186's orphan shape; since #186 (2026-09-25) it
  declines too and says `.noRoomForAKey` (`rawValue` cannot read that page's
  date either, so nothing a teacher could see is lost); duplicate keys — the writer and `rawValue` take the
  FIRST `created:`, PyYAML keeps the LAST (measured) — is a separate
  disagreement; and the time of a folded or below-key date is not read, so the
  rewrite uses the fallback `T07:00:00.000-0400`, which is harmless. Windows
  matched it on 2026-09-30 (#284, bundle 2): one `PageFrontmatter.ReplaceKeyLine`
  for `SetTitle`, `SetCreated` and `SectionAdder`'s copy and scaffold, with
  `LinesUntilOpenValueCloses` (a port of the mac's `OpenValueScanner`) and
  `ScalarText`; `FileFormatContractTests.TheDateAndTitleWritingCasesAreFollowed`
  runs all 16 cases as bytes.

* **A `#` inside quotes is not a comment**, wherever a writer looks for one.
  Windows' `ReplaceValue` split the line at the first `#` on it, so hiding a
  `publish: "false # why"` page left an unbalanced quote — frontmatter the
  build cannot parse at all, written by an ordinary request. It uses the
  reader's quote-aware scan now.

### What this replaced, and what was rejected

Until 2026-09-18 the mac accepted only `true`/`yes` after stripping quotes and
lowercasing, and BRANCHED its reading on where the page lived — so a
course-level page carrying a plain `publish: false` was reported visible while
the build hid it. Windows read it differently again until 2026-09-19
(`Block.BoolValue` returned null for anything but `true`/`false`, and `IsDraft`
fell through to `?? false`), so `publish: no` read VISIBLE there while the site
HID it — the same class of bug pointing the other way. It also fell THROUGH an
unreadable key to the next one, which the build never does, and it branched on
where the page lived in the other direction: `StoredDraft` took a KEY, so a
course-level page's plain `publish: false` was never looked at. It takes a
section now. Three real inversions were fixed along the way:
`SectionAdder.publishValue` (mac), `SectionAdder.PublishValue` (Windows) and
`per_section_frontmatter` (Python) each compared a legacy draft value with the
literal string `"true"`, so `draftSection1: yes` was carried into a new section
as PUBLISHED while the build went on hiding the original.

Rejected, with reasons:

* **Option 1 — strip an inline comment and accept `on`/`off`, and leave the
  rest.** The smallest change that fixes every case a teacher plausibly types,
  and it was rejected because it leaves genuine junk (`publish: maybe`) reading
  as HIDDEN, which is the dangerous direction. Half a rule is a rule nobody can
  reason about.
* **Option 3 as a teacher-facing state — say "Plantoir cannot tell" in the
  sidebar and leave the page out of a publish plan.** The only option that
  surfaces the teacher's mistake rather than quietly picking a side, and the
  right long-term answer. Deferred past v1.2.0: it is new UI, in every surface
  that lists pages, on both platforms. The three-way answer now exists INSIDE
  the reader, so adopting it later is a presentation change rather than a
  re-derivation. **What it would ADD is a teacher being told**; what it is no
  longer needed for is correctness. The first version of this work left a
  residue — asked to publish a page whose value reads `cannotTell`, the
  assistant answered that it was already published and wrote nothing, because
  the plan layer took the reporting collapse at face value. That was found in
  review, and it is CLOSED: `visibilityIsCertain` makes such a page always a
  change, so the flag is written out in full and the page really is published.
  What a teacher still does not get is the SENTENCE — nothing says "the value
  on this page was one Plantoir could not read", it simply writes a plain one.
  That is what option 3 would add.
* **Erring VISIBLE everywhere, writers included.** It makes the reader one line
  shorter and silently publishes pages: a writer that trusts the collapse
  declines the edit and reports success.
* **Carrying a legacy `draftSection<N>` value across as a literal `true`.**
  This is what produced the inversion above. Inverting the ANSWER rather than
  the text is the fix; copying the text is only safe for the key that is not
  being inverted.
* **A Python test that SKIPS when python-frontmatter is missing.** The Windows
  machine has no python-frontmatter, and `PythonToolchainTests` judges by exit
  code — a loud skip there is green having run nothing. So the rule lives in
  `scripts/page_visibility.py`, stdlib only, and `scripts/test_page_visibility.py`
  runs everywhere; the round trip that genuinely needs the image is
  `scripts/check_visibility_against_the_site.py`, run by `verify.sh`.

### What was measured, and how to re-measure it

Everything above was run through the real image on 2026-09-18 —
**python-frontmatter 1.3.0, PyYAML 6.0.3**, then `gray-matter` with `js-yaml`
on `JSON_SCHEMA` out of `/opt/quartz/node_modules`, then `patches/publish.ts`'s
own expression. Not reasoned: this issue was once opened on a claim about
`publish: no` that was read off two plausible-looking files and never run, and
the claim was backwards.

`contracts/file-formats.json` → `pageVisibility.readingCases` carries **56** of
those measurements as the list both app suites run (54 until 2026-09-19, when
issue #176 added the two continuation forms the site publishes), and
`scripts/check_visibility_against_the_site.py` re-runs every one of them down
the real chain on each `verify.sh` — along with **25** more it carries
itself, the forms each reader REFUSES to answer about. Those cannot be shared
cases (a shared case states what the SITE does, and both readers report these
as visible whatever it does) but the refusals are only justified while the
measurement holds, so the measurement is pinned where it can fail. Since
2026-09-19 it also carries `CONTINUATIONS_A_WRITER_MUST_SWEEP` — **9** rows,
three pages each: the page before the write, the page it becomes if the value's
lines are LEFT, and the page it becomes when they go with the key. That list
pins the ARGUMENT for the sweep, not the sweep itself: nothing in `verify.sh`
runs Swift or C#, so deleting `continuationLineIndices` leaves every row green
and only the app suites go red. Its own comment says so. That check also asserts that Quartz still
parses with `JSON_SCHEMA` and that `publish.ts` still compares against `false`
and `"false"` — because if either moves, the whole table moves with it and
every suite would otherwise stay green.

**The Dockerfile pins python-frontmatter, PyYAML and Pillow** for the same
reason: `publish: no` hides a page ONLY because PyYAML reads YAML 1.1, and
PyYAML 7 is expected to move to YAML 1.2, where `no` is the string "no" and
that page would be published. An unpinned upgrade would flip real pages in a
teacher's course with nothing failing anywhere. The pins are the versions the
image already had, read off `pip freeze` rather than chosen, so they changed
nothing about what is installed — but they DO change the build-context hash, so
every working folder rebuilds its image once after updating.

**There are TWO fetch paths, and the second one is the one a Windows teacher's
site is really built by.** `windows-app/Vendor/fetch-runtime.ps1` builds the
native Windows runtime; nothing on that machine builds the Docker image at all.
It did an unpinned `pip install python-frontmatter Pillow` until 2026-09-19 —
PyYAML arriving as a dependency, unnamed. It carries the same three pins now —
and, since #503 (2026-10-15), the four page-feature pins too (Paged.js, Latin
Modern, function-plot, node-tikzjax), seven in all — and each pin in `contracts/toolchain.json` names both places it must appear
(`dockerfileContains`, `windowsRuntimeContains`), with a test on each side
holding its own file against them, so the two cannot drift apart again. Neither
test RUNS a fetch — the Windows one is ~600 MB — so both assert the recipe.

## `course_config.json` has two writers, and they can erase each other

Fixed on the mac 2026-09-05; **half of it is shared Python both platforms inherit,
and half is each app's own.**

`preflight_update_course_config` reads the configuration, spends a while
scanning the course's folders, and writes what it computed. The APP writes the
same file inside that window — a folder rename does, and it writes at ONCE
rather than at Save, because the folder has really moved and a Cancel could not
undo it. Whoever wrote second won, and said nothing. The state that leaves is
the dead end in the next section: folders moved, configuration naming the old
name.

- **The Python half is shared.** Preflight now re-reads the file
  immediately before writing and, if it changed, redoes the whole discovery
  against the new contents — bounded at three tries, then it carries on with
  what is there rather than spinning. Redoing is safe because discovery is a
  pure function of (what is on disk, what the config says). It is not add-only
  — an `excluded_items` name is dropped from the copy lists (row 377) — but
  that is a function of the same two inputs, so the argument is unaffected.
  Corrected 2026-09-07; it said "and is add-only" until then.
- **The other writer is the app's.** Whatever writes `course_config.json` from the
  Windows app must do the same read-compare-write, or the race is only half
  closed. The mac's is `CourseConfiguration.recordOnDisk`; Windows' is
`CourseConfiguration.RecordOnDisk`. One
  deliberate asymmetry to copy: preflight backs off, the APP ends by writing
  anyway after three tries — a folder that has MOVED with a configuration that
  does not say so is the worse of the two states, so the app finishes by
  recording the truth rather than by giving up on it.

`scripts/test_config_write_race.py` forces the race with a scan that mutates the
file mid-flight, and it runs on both platforms — Windows reaches it through
`PythonToolchainTests`.

## One build reads the settings once (#999)

Shared Python, so both platforms have it (`scripts/build_site.py`,
`scripts/reference_course.py`); no app code changed.

**Why.** One build used to open `course_config.json` at least five times:
the load in `build_section_site`, preflight (again on each retry), the
kept-for-reference question (`reference_course.is_reference` and
`cannot_tell`, three opens between them), the copy into
`<output>/quartz/course_config.json` that the site's components import, and
the copy to the output root that is mirrored beside `public/`. A Save landing
between two of those gave one build a site of mixed settings, for example a
sidebar from the new file and pages from the old. Course Settings saving as it
changes (#986) makes such a Save much likelier, so this landed first.

**What a build does now.** It reads the file once, as bytes, at its start
(`BuildSettings.read_from`, right after `.build-started.pending` is made), and
every later step asks that object: preflight starts from those bytes rather
than opening the file (`preflight_the_build_settings`), the frozen-course
question is asked of its text (`BuildSettings.is_frozen`, through
`reference_course.is_reference_in` and `cannot_tell_from`), and both copies
write its bytes (`_write_the_build_settings`, which leaves a copy alone when it
already holds them). A Save made after the build started reaches the next
build, never this one; `.build-started` already tells freshness that.

**The one second read, kept on purpose.** Preflight's compare-and-swap (the
section above) still re-reads when the file changed while it scanned AND it
has something to write: writing its older reading back would erase a rename.
That newer reading then becomes the build's one reading for every step after
preflight, so the site is still made from one set of settings. Before
preflight only the section check and the How I Teach "listed before" note have
looked at the first reading. When preflight writes, the reading's bytes are
exactly what it wrote (`_settings_file_bytes`, shared with the write-back), so
the copies in the site match the file it left.

**Rejected:** re-reading the file before each copy and comparing (it narrows
the window without closing it), and a lock on the file (both apps and the
launchers would have to take it, and a stuck lock would stop every Save).
`preflight_update_course_config` keeps its old signature for its tests and
callers outside the build.

**Not covered here:** the launchers' own section check before the build
(`preview.sh`, `preview.ps1`) and `deploy.py`'s reads of the settings
(`scripts/deploy.py`, for the destination and the deploy's rebuild) are
outside the build and unchanged.

`scripts/test_build_reads_settings_once.py` saves mid-build and checks each
step follows the build's reading; one case pins that `build_section_site`
uses the file's path only to check, read once, and hand preflight its target.

## A rename interrupted after the folders moved was a dead end

**This is an app-level problem, not a toolchain one** — it exists wherever a
rename moves folders before writing the configuration, which both apps do.

The state: the folders are under the new name, the configuration still says the
old one. The next build DISCOVERS the moved folder and appends it, so the list
holds BOTH names — and retrying the rename is then refused as a clash. If the
folder was the class folder it is unremovable as well, so there is no way out
of Settings at all; the teacher has to hand-edit `course_config.json`.

**The rule to copy is: RECORD the rename before moving.** The first version of
this on the mac decided from the disk alone — old folder gone, new one present
— and that was wrong in a way worth understanding, because it looks right. It
is also the state of a configuration entry whose folder was never created (or
was deleted in Obsidian) being renamed onto a genuine SECOND folder. Bypassing
there hands the real folder the phantom entry's attributes, `hidden` among
them, and takes its pages off the next publish with nobody told. The two cases
are indistinguishable on disk, so the disk cannot be the evidence.

So: write a small record before anything moves, delete it once the
configuration has been written, and relax the clash check only when BOTH the
record and the disk agree. The mac keeps it at
`courses/.internal/renames/<CODE>.json` — the `.internal` convention both apps
already share — and deliberately NOT as a `course_config.json` key, because the
failure being handled is that the configuration write did not happen. Carry the
TARGET in the record, not just a flag, so a teacher who opens the sheet and
types something else gets the ordinary refusal back; filling the field in with
it also makes finishing an interrupted rename one keypress.

Two more details that are not optional:

- **No section may still hold the old folder.** A per-section rename moves
  every section's copy, so a mixture means something other than an interrupted
  rename, and the ordinary refusal must stand.
- **De-duplicate the list when one finishes.** The starting state holds both
  names by definition, so a naive rename leaves the new name in twice — which
  on the mac renders two rows with one identity, and which no later rename can
  undo.

**One more thing a config writer must not do**, learned the same day:
when it loses the compare-and-swap race enough times to give up and write
anyway, it must recompute from the FRESHEST bytes. The mac's first version fell
through and wrote the computation derived from the read it had just proved
stale, clobbering the other writer's keys — the exact failure the loop exists
to stop. The build's own give-up path (`_dropping_excluded_items`, which
reconciles the copy lists against `excluded_items` for a config it will not
write) matches exactly since #152, as the preflight drop pass it stands in for
does — it used to lower-case both sides, so one file gave two answers.

## Config is the contract

`course_config.json` is shared between the app, the wizard, and the build.
The full key-by-key reference is above.
Keys the Windows settings UI must round-trip (per-section maps use
`{"sections": {"sectionN": value}}`):

- `course_code`, `course_name`, `locale`, `section_numbers`, `num_sections`
- `emojis.sections` — header emoji per section (system emoji panel: Win+.)
- `color_schemes` — flat map sectionN → scheme id (`support/colour_schemes.json`)
- `fonts.sections` — header/body/code display names (files in `support/fonts/`,
  name → file by stripping spaces; "Helvetica, Arial" means the reader's own
  system font — the build writes it as the system stack, system-ui first,
  and the label says "System fonts (each device's own)", #629)
- `show_section_marker.sections` — the "S1" in the site header
- `show_grade_in_title.sections` — grade prefix on the landing title
  (legacy: a single course-wide bool; honour it). LITERAL behaviour: the
  switch alone decides; the UI shows an orange warning when the course
  name already contains the grade label, and the teacher resolves it.
- `custom_domains.sections` — the app swaps published-site links' host to
  this domain (path kept, https); entries are normalized (scheme and path
  stripped) on the way in
- `shared_folders`, `shared_files`, `per_section_folders`,
  `per_section_files`, `hidden`, `expandable`, `expandOnFolderClick`,
  `show_reading_time`, `footer_html`
- `deploy_target` (absent = "netlify" | "cloudflare_pages", the new-course default since #668 | "github_pages" (#669) | "local_folder") and
  `deploy_folder_path` (entries 101–102) — folder deploys pass
  `--to-folder <path>` to the launcher, which robocopy-mirrors each
  section into `<path>\sectionN`; completion is announced by a
  `PUBLISHED_FOLDER=` line the app turns into a Show-in-Explorer button.
  The Publishing choice appears in BOTH the settings form and the
  new-course wizard (share the control); an empty, missing, or
  unwritable folder blocks save/create with an inline message and is
  checked the moment a folder is chosen; folder-mode progress labels
  never mention Netlify; and the completion adds a note that the pages
  only render properly once uploaded to a web host
- `prepopulate_example_content`, `include_curriculum_pages` (entries
  92–93) — written by the new-course wizard, read by the shared Python
  wizard as its defaults; both forced false when no example content
  exists for the course code. Since #251 they are no longer written
  together: a teacher who declines the payload and keeps the subject's
  skeleton gets `prepopulate_example_content: false` beside
  `include_curriculum_pages: true`, which is what fetches the
  expectations written for their code
- `use_lcs_terminology` (entry 94) — whether the factory structure
  defaults are Grove's (#891: removed on 2026-11-13, kept the next day under
  the label "Use Grove-specific terminology"); the two factory sets live as
  `DEFAULT_*` vs `LCS_*` constants in `scripts/setup_course.py` and the
  apps' `WizardDefaults`
- `custom_short_name` — the ≤12-character label shown beside the header
  emoji instead of the course code, in club mode. Already implemented on
  Windows (`CourseConfiguration.cs`); listed here because this table is the
  contract and it was missing from it
- `include_curriculum_coverage` and `include_coverage_notes` (entries 125,
  130) — whether the generated coverage map pages are produced (every map
  one per declared curriculum folder since #128 — one switch for all), and
  whether it carries its explanatory sections or the map alone. Read by
  `build_site.py`, both defaulting true. **Implemented on Windows** (verified
  2026-08-22): both keys are read and written in `CourseConfiguration.cs` and
  surfaced as toggles in `NewCourseDialog.cs` and `CourseSettingsView.xaml.cs` —
  this note used to say "not yet implemented" and was stale.
- **Edit keys in place and preserve unknown keys** — the macOS app keeps
  the decoded JSON as a dictionary precisely so future toolchain keys
  survive a settings round-trip. The shared Python wizard does the same in
  the other direction: it copies through every key it does not own, which is
  what lets an app-written setting survive a wizard re-run.

---

[◀ Previous: Deployment](07-deployment.md) · [Back to index](README.md) · [Next: The macOS App ▶](09-mac-app.md)
