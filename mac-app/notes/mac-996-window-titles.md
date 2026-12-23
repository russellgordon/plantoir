# Mac #996 a: window titles in plain words

Started 02:35 on 2026-12-23; hard stop 03:35. Base `origin/dev` a7b41b4c2. Full account: `documentation/05-build-pipeline.md`, "What is shown".

HIG, read live 2026-12-23:
- The menu bar, Window menu: "List the currently open windows in alphabetical order for easy scanning." The title is what that list shows, so two windows on two folders now read apart.
- Windows: read; it says nothing about the words of a title. The Finder's own way (a window is named by its folder) and the rulings decided.

- The rules are in `MainWindowTitle.swift`; the contract is `publishedFreshness.windowTitle`.
- With no folder open the title is still "Plantoir". It is now set on the picker too: in the test's window, a page with no title of its own left the last title standing.
- A selected course keeps its title (its code). A selection whose course is gone ("Course Not Found") shows the folder's name.
- Nothing in the app, the tests or `vm-tools` finds the main window by its title; the windows are found by identifier or window number.
