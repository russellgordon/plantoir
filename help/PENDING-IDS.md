# Ids Help still waits for (v2.0.0)

For whoever integrates Help. The ids below name things that are not on
`int/69-tenth-window`, so the checker would refuse them today. Add each one to
its registry when its branch has merged, then delete its row. Until then a page
describes the thing in its own words, and `help/moving/` holds a line for it.

## `batch/win-3d-5` (#1129, #923 to #926; holds `batch/mac-3d-1-2` whole)

New ids for `controls.json`:

| Id | Label | `mac` source |
|---|---|---|
| `deployTokensAddToken` | Add Token… | `shared-rules#deployTokens.words.addButton` |
| `deployTokensTokenRow` | Token | `shared-rules#deployTokens.words.tokenLabel` |
| `deployTokensTryAgain` | Try Again | `shared-rules#deployTokens.words.tryAgainButton` |
| `deployingPartAccountRow` | Account | `shared-rules#deployTokens.accountRow.label` |
| `deployingPartAccountConnected` | Cloudflare, connected | `shared-rules#deployTokens.accountRow.connected` |
| `customAddressNotValidButton` | Course Settings | `shared-rules#deployTokens.customAddressNotValid.button` (its wording is proposed, not ruled) |

Where batch 7 typed these labels by hand (8 places to swap for tokens once the
ids are in; `help/moving/batch-7.md` lists them as HAND-TYPED):

| Label typed | Id to use | Pages |
|---|---|---|
| Token | `deployTokensTokenRow` | `deploy-tokens` |
| Add Token… | `deployTokensAddToken` | `deploy-tokens` (four places), `cloudflare`, `netlify` |
| Try Again | `deployTokensTryAgain` | `deploy-tokens` |
| Account | `deployingPartAccountRow` | `cloudflare`, `netlify`, `destinations` (four places) |

`connectToCloudflareSheetTitle` and `connectToNetlifySheetTitle` are used by no
page since batch 7. They are left in `controls.json` because that branch edits
the entries beside them: remove both after it has merged.

Labels that branch changes, with its own edits to `controls.json` (take them):

| Id | Label now | Label then |
|---|---|---|
| `deployTokensCheckAndSave` | Check and Save | Save |
| `deployingPartAccountIDNotSetYet` | Not set yet | Not set up |
| `plantoirSettingsCloudflareAccountID` | Cloudflare Account ID | Account ID |

`openSettings` was checked against the button in `SectionDetailView.swift`,
which that branch takes away; it is now checked against the contract sentence,
so it holds on both sides. The branch by itself still fails Help's check on it.

Sentences that branch removes, so no page may cite them:
`shared-rules#deployTokens.words.problemSitesNotChecked`,
`app-rules#publishingDestinations.sentences.accountIDCanWait`.

## `issue/915-a-new-address` (#915)

| Id | Label | `mac` source |
|---|---|---|
| `rollOverAddressWord` | A short word to tell the new website from the old one | `assist-wording#wording.menuRollOverWordLabel` |

Sentence that branch adds, citable with `{{say:}}` once merged:
`assist-wording#wording.menuRollOverWordUsed`. (`menuRollOverStudentsWillOpen`
holds a placeholder: describe it.) Sentence it removes, so no page may cite it:
`assist-wording#wording.menuRollOverANewWebsiteWouldReuseItsAddress`.

## `issue/1089-a-sidebar-row-marks` (#1089)

The marks are drawings with words beside them, and need no menu id. If a page
names one, add it to `controls.json` from `app-rules#sidebarRowMarks.words`:
`deploying`, `buildingThePreview`, `previewOpen`. (`deployedToday` and
`deployedOnAnotherDay` hold placeholders: describe them.)

## #1070 (curriculum connections; no branch on the remote yet)

Three labels are typed by hand on `coverage` and `course-settings`, because the
setting is ruled but not built. When #1070 lands, add an id for each to
`controls.json` and swap the typed words for the tokens:

| Label typed | Where |
|---|---|
| Curriculum connections (the setting's name) | `coverage`, `course-settings` |
| Listed in full | `coverage`, `course-settings` |
| Folded into a box | `coverage`, `course-settings` |

## `issue/209-p7-menus` (#1014)

New ids for `menu-paths.json`, which that branch adds itself with the golden's two new lines:

| Id | Path |
|---|---|
| `courseRenameGroup` | Course ▸ Rename Group… |
| `courseRemoveGroup` | Course ▸ Remove Group |

`reference-groups` names the two commands as "Open the Course menu and choose"
with the row menu's control ids, which carry the same labels. That branch edits
the same paragraphs of `reference-groups.md`: keep this branch's text and swap
in the two ids.

## `issue/209-p9-870` (#870) and the restore issue not yet opened (ruling 211.22)

Labels the pages describe in their own words until these land:

| Label | Pages | Waits on |
|---|---|---|
| Show in Finder (the sheet for a folder Plantoir could not open) | `deploy-failed` | `issue/209-p9-870` |
| Try Again (the sheet after tidying up fails; its other button is Done) | `backups` | new issue 3 of the ruling 211 work file |

