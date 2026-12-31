# #1019 E on Windows: the address asked for at Deploy

- Written, not built. On top of pieces B and D joined.
- **What is asked:** `WebsiteAddressAtDeploy.For(folder, saved course, section)`, in Core: the address (with the last name when none is saved), the last name alone, or null. A Netlify record is whatever `NetlifyRecords.RecordADeployReads` reads, the older one in the built output included (`AssistWorkspace.LegacyRecords`, now internal).
- **Where:** `SectionDetailView.AskForTheWebsiteAddressAsync`, from `DeployAsync` after `RefusalReason` and before the question about classes dated later, and from the in-app assistant's question. It looks again at the folder and at another deploy afterwards.
- **The assistant** asks in one call and deploys in the next, so the answers wait on `SectionDeployRun.GivenAtDeploy`; the deploy takes them once. When its first call had no window to ask in, `DeployAsync` finds nothing held and asks. `AssistWindow` brings the window forward for an address even when no class is flagged.
- **To the script:** `MultiDestinationDeployRunner.MakeLegs` gives each leg its own `HeldAnswers.Copy()`; the address is taken out of every copy but Netlify's.
- **The dialog:** `WebsiteAddressAtDeployDialog`, with piece D's `WebsiteAddressField`. The box's own change is told back by `TextChanged` later, so `OfferedAddress` compares what the box holds with what was offered, and needs no flag for "this change is mine".
- `WebsiteAddressAtDeployUiTests` puts a stand-in `deploy.ps1` in place before the app opens, which says that a Netlify token is saved: with the real one Deploy is grey on a machine with no token.
