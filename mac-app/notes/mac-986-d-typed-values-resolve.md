# Mac #986 d: an emptied name and an impossible web address put themselves right

Started 02:02 on 2026-12-23; hard stop 04:02. Base `issue/986-b-save-and-revert-go` e9b1562ca. Contract commit baefd9986, pushed first.

## HIG, read live 2026-12-23
- Text fields, whole: "Validate fields when it makes sense. For example, if the only legitimate value for a field is a string of digits, your app needs to alert people if they've entered characters other than digits. The appropriate time to check the data depends on the context: when entering an email address, it's best to validate when people switch to another field; when creating a user name or password, validation needs to happen before people switch to another field."
- So Apple's page supports the MOMENT (leaving the field), not the silence: it speaks of alerting people. Going back with nothing said is Russell's ruling (Round 42, items 29 and 42), made on a page that told him no Apple app was known to do it for web addresses.
- Entering data: "You can also prefill fields with reasonable default values, which can minimize decision making and speed data entry."

## How it works
- `SettingsAutosave.putRight` runs as an edit ends (Return, leaving the field, the field leaving the window, Try Again in a field with the keyboard), BEFORE it looks at what changed. So the file never holds the wrong value and the edit is one step or none.
- `CourseConfiguration.putRightAtTheEndOfAnEdit` holds the rules. The last good value is the autosave's own `lastSeen`: the settings as the last finished edit left them, even when that write failed. When that value cannot be an address either (released versions saved one with only a warning), the last good one is empty, and the edit is one step.
- A domain that goes back gives `custom_domains` back exactly as it was stored (absent, or the older bare string), so nothing is written.
- The orange sentence under the domain is gone; the caption stays. `help/pages/destinations.md` says what happens instead.

## Tests
`TypedValuesResolveTests` (7): all seen red by an assertion first (`runs/986d-red.mac-classes.log`), with the rules as empty functions. Two use the real form in a window: the name with Return, an Undo that reads the course again, then leaving the field; the domain with Return and by leaving. Must-fail rows: `vm-tools/guest/mac-986-d-typed-values-resolve-mustfail.json` (10), not run.

## Left as they are today
- H4, a club's short label (no stop at 12 characters). H5, the sentence for a Cloudflare account ID that cannot be one. The deploy folder's field (986-e).

## After the review (contract commit 845dd4f3b)
- A stored value that cannot be an address is shown as it is and not rewritten on opening, on going through the field, or by an edit of another domain field. Retyping exactly the same value counts as no change.
- An emptied domain: the Mac stores "", Windows removes the entry; both read as none, and the contract's cases pass in either shape.
- A scheme in capitals is dropped like one in lower case.

## Set aside
- What a deploy, a link and the shared Python do with a stored domain that cannot be an address: parked for Russell; they use it as before.
- `https://` typed by hand, not pasted, is cut at its first slash on every keystroke and can end as `https:cs.school.ca`. By reading; older than this piece (65aabe1f1).
