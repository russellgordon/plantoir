# #1019: the website address asked at Deploy (Mac)

- `Models/WebsiteAddressAtDeploy.swift`: which sheet a deploy opens (`sheet(for:section:workingFolder:)`), the answers and who they go to (`AnswersAtDeploy.hold`), what the boxes hold (`WebsiteAddressEntry`), and one showing of the sheet (`WebsiteAddressQuestionAtDeploy`).
- `Views/Section/WebsiteAddressAtDeploySheet.swift`: both sheets, on the shared address box.
- `SectionDetailVerbs.askForTheWebsiteAddress` asks it for the Deploy button, the menu and the in-app assistant (`SectionWindowControllers.Controller.askForTheWebsiteAddress`).
- **Two events, not one.** The deploy goes on when the sheet is dismissed AND the window has heard that its sheet ended. With the first alone the question about classes dated later finds the window busy, and the deploy ends with nothing said.
- **The assistant with no window open for the section** puts the section on screen before it asks, only when there is something to ask. The question about later classes is then asked in that window too, where before it was refused.
- A deploy with no window asks nothing and is refused by the launcher, as before (`deployNeedsAnAnswer`).
