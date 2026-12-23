# A share of unit plans that is stopped part way: can it be all or nothing? (#992, piece 3j-0)

Measured 2026-12-23. Nothing a teacher uses was changed. No real account was touched and no token was read.

## The answer

**All or nothing is not what happens today, but it can be reached: nothing in the design rules it out.** It was made to work against a stand-in, and the steps it rests on were then seen on the real Cloudflare ("Real account, 2026-12-23", below).

**What happens today is worse than "partly shared".** The Mac's Cancel does not stop a share once the teacher has answered the lists. The window says it stopped, and the share carries on, unseen, to the end. In the plainest case: plans with a password, the teacher chooses Remove Password, thinks again and presses Cancel during the upload. A moment later the plans are open to anyone with the address.

**What it takes to reach it:** a second step after a stop, which ends what is left of the share and puts the website and the marker back. It cannot be left to the share itself to tidy up on its way out, because a share can be ended with no chance to do anything.

**Two limits that no design removes:**
1. If the new version had already gone live when Cancel was pressed, a colleague could open it for a few seconds, and now and then for up to about half a minute after that, while Cloudflare's own servers catch up (measured). If the Mac is offline, asleep or without power just then, it stays live until Plantoir reaches Cloudflare again.
2. There is a point of no return: once the address has been proved and the older copies are being deleted, the earlier version is going or gone. From there the share is finished, not taken back.

## The evidence

What was real: `deploy.sh` (only the Keychain and the starting of the builder replaced), the app's pseudo-terminal and `Process`, `docker exec -it`, `share_plan.py` unedited, and wrangler 4.171.1. What was not: Cloudflare, played by a stand-in inside a throwaway builder with **no network**. `share_plan.py` and `deploy.sh` are those of `batch/1g-web-hosts` at 8f92d1d96. The Cancel during the upload was repeated with `origin/dev`'s (7eb114a4c): same result.

84 runs, one per line in `992-0-probe/results.jsonl`: 14 situations, six ways. A **first** share is open, with nothing shared before. A **later** one is Remove Password over plans that had one.

### Does the stop reach the builder?

| How it is stopped | Launcher ends | In the builder 3 s later | In the end |
|---|---|---|---|
| **The Mac's Cancel today** (`stopByUser`: SIGTERM to `deploy.sh`'s bash alone) | within 0.1 s | `share_plan.py`, and wrangler if it had started, still running | **the share completes** |
| Plantoir quits (its process ends) | not looked at | the same | **the share completes** |
| A typed ^C, as the deploy's Cancel sends (`cancelByUser`) | within 0.1 s | nothing | stopped where it was |
| Everything killed at once (what Windows' Cancel does) | within 0.3 s | nothing | stopped where it was |

So `share_plan.py`'s own SIGTERM handler is never reached by the app's Cancel. `documentation/07-deployment.md` ("SIGTERM (the app's Cancel) … leave through the same clean-up") and the comment in `share_plan.py`'s `main()` say otherwise, and are wrong on the Mac.

### What a colleague can open afterwards, by moment

"Before" means as it was before the share began.

| Stopped | Mac's Cancel or Quit today | ^C, or everything killed, with no taking back | With the taking back tried here |
|---|---|---|---|
| at the lists, before the answer | before; `share_plan.py` was still waiting in the builder 45 s later | before | before |
| after "y", before the upload | **the new version, open** | site as before (a first share leaves an empty project); the marker says `sending`, or there is none if the project had only just been made | before |
| during the upload | **the new version, open** | site as before; the marker says `sending` | before |
| the last request has arrived | **the new version, open** | **the new version, open**; the marker says `sending` | before |
| it is live, not yet proved | **the new version, open** | **the new version, open**; the marker says `sending` | before |
| the older copies are being deleted | the new version | the new version | the new version (past the point of no return) |

Where the marker says `sending` it also says `protected: false`, so it never claims more than the site does. Today's "in the end" marker says `shared` and not protected, which is true, and is not what the teacher was told.

The upload is not the risky part. wrangler sends the files first and nothing changes for a colleague; the site changes only with its one last request (read in wrangler's source, and seen in the runs).

### The taking back

`992-0-probe/take_back.py`, a second program. Before the share asks Cloudflare for anything, it writes down the marker's exact text, which copy is live, which copies exist, and the name of any project it is about to make. That record goes the moment the address is proved. After a stop, the second program:

1. ends what is left of the share in the builder;
2. for a first share, deletes the project; for a later one, makes the earlier copy live again (Cloudflare's roll-back) and deletes the new one, looking again until the list has held still for 6 s;
3. puts the marker back byte for byte, and removes the record.

**26 of 26 runs before the point of no return ended with the site and the marker exactly as before**: 13 after the Mac's Cancel, 13 after everything was killed. Six of the 26 needed the roll-back. In the runs held at the last request, that request landed about 2 s after the taking back began, and was caught. In the other 2 runs (during the deletes) there was rightly nothing to take back.

This relies on the order `share_plan.py` already keeps: the older copy is not deleted until the new one is proved.

### By reading only, not measured

- After today's Cancel, `deploy.sh` never reaches its Keychain steps. After a Remove Password the saved password stays; after a share with a newly typed password (`PLAN_CRED_TO_SAVE`), the plans can go out with a password that was never saved.
- The app gives the course back as soon as the launcher ends, while the share is still running in the builder, so a second share could start beside it.
- Any other path that uses `stopByUser` for work in the builder has the same shape. That is outside #992: `AssistMCPServer.swift` 278 and `SectionDetailView.swift` 2779 use it, and I did not look into either.

## Real account, 2026-12-23

Taken with Russell's leave (ruling 175) on `ics3u-s1-2026-testing` alone, from this Mac, with wrangler 4.171.1 in a throwaway builder. `992-0-probe/real_account.py` did it; every line it printed is in `real-account.jsonl`. It rolls back from and deletes only copies carrying its own message, and stops if any other appears. None did. The sign-in went from the Keychain to the builder in memory and was never printed or written to a file.

Each upload was a small page with a worker, as every share has one. wrangler's process group was killed (SIGKILL) a set time after it said it was sending its last request. Left alone, that request was answered after 0.59 s. Times are seconds after the kill.

| Killed after sending for | Copy appeared | Became live | Earlier copy live again (Cloudflare's record) | Main address last gave the new version | Main address last gave an error (500) | New copy's own address last opened, after its delete |
|---|---|---|---|---|---|---|
| 0 s | never, in 179 s | no | not needed | never | never | |
| 0.15 s | never, in 179 s | no | not needed | never | never | |
| 0.3 s | 1.5 s | 3.5 s | 4.2 s | about 36 s | about 40 s | already closed at the first look |
| 0.45 s | 0.4 s | 2.6 s | 3.7 s | never seen | about 14 s | already closed at the first look |
| 0.6 s | 0.5 s | 2.3 s | 2.9 s | about 3 s | never | under 2 s |
| not killed (from the send) | 5.1 s, at the first look | 5.9 s, when checked | 7.5 s | 18 s, and the watch ended soon after | never | under 1 s |

The main address was asked about twice a second for three minutes, two ways: with `curl`, and as `share_plan.py` asks.

**What it says**
- **A killed upload either never appears or appears at once.** Killed early in the last request, nothing came in three minutes; killed later, the copy was listed within 1.5 s and live within 3.5 s. Five kills cannot rule out a rarer, later one.
- **The stand-in's assumption holds:** once the request has arrived, the copy is made and goes live although wrangler is dead.
- **The roll-back and the delete both work** on a copy that had been live. Its own address was closed within 2 s, and did not open again while watched. In two runs it gave a 500 now and then before settling on 404.
- **Cloudflare's record changes at once; its servers do not.** For up to about 36 s after the roll-back, the main address mostly gave the earlier version, but now and then the new one, or a 500. Between two bad answers there were up to 24 s of good ones.

**How long the putting back must keep looking**
- **For a late copy: 10 s after everything is stopped** is over six times the longest seen. Look once more when Plantoir next opens, for the rare later one.
- **For the main address: a full minute.** The last bad answer came about 40 s after the kill, in one run of four. A few good answers in a row prove nothing here, because the bad ones come in between.
- The teacher need not wait for all of it. The site is put back, by Cloudflare's own record, about 4 s after the kill. Whether the sheet closes then or after the minute is a choice for 3j-2.

**Is "some seconds" true?** For the most part, not fully. The new version is what everyone gets for a second or two; after that a colleague could still be given it now and then for up to about half a minute, or be given an error page. The honest words are "for up to a minute".

**The 500s** may come from deleting the new copy while some of Cloudflare's servers still point to it. Deleting it a minute after the roll-back might avoid them, but its own address would stay open for that minute. Not tried.

**This touches #1087 as well.** `batch/1g-web-hosts` takes three agreeing answers, 2 s apart, as proof that an address has closed. On the main address, right after a change, that can be too few. Not measured for a share or for Stop Sharing.

**The site is as it was found.** Read again on its own afterwards: the same live copy (`0149875c`), the same 129 copies, the same 30 projects (none of them unit plans), and the main address and the live copy's own address giving the same bytes. All four copies made were deleted. Nothing is left behind.

## Does the released 1.9.x have this fault?

No: v1.9.3 has no sharing of unit plans at all (no `share_plan.py`, no `--plans` in its `deploy.sh`). Its deploy window's Cancel types ^C first (`cancelByUser`), which ends the work in the builder; only `AssistMCPServer.swift` 248, `SectionDetailView.swift` 2345 and the console's Stop button use the plain stop there, and I did not look into those.

## What it means for the pieces that follow

**His ruling was that he sees this before anything else is built.** What follows is the shape to build if he says go on.

### 3j-1, all or nothing
- **The record and the taking back belong in the shared Python**, as a mode of `share_plan.py` that the launcher starts after a stop. Both platforms then have one. `take_back.py` shows the steps; it is not the code to ship (no token, no words, no errors handled).
- **The Mac's Cancel must end the share in the builder, then run the taking back.** ^C alone ends it promptly, but is not enough: from the last request on, the new version is live. The signal handler is not enough either, since it is never reached.
- **The record is written before the first request and removed only when the address is proved.** It holds the project's name before the project is made: today a stop at that instant leaves a project no marker names.
- **A record found with no share running means an unfinished stop:** a quit, a crash, a power cut, or no network. The taking back runs then, before the bar says anything and before the next share.
- **A share that fails can use the same taking back** (`notProtectedYet`, an upload that breaks). His invariant names failed shares too. This was not tried.
- **1g's wait of up to a minute for deleted copies to close comes after the deletes**, so it is past the point of no return.
- Contract: most rows of `interruptionCases` change to "as before"; `duringTheDeletes` stays. Stop Sharing is not covered here: a deleted project cannot be brought back, so its `stopping` state stays.
- Fix the two sentences named above that say SIGTERM reaches `share_plan.py`.

### 3j-2, the one sheet
- **Cancel is greyed from the moment the address is proved** (the standing rule: grey out what cannot work). `share_plan.py` must print a line at that moment for the sheet to go by; there is none today.
- After Cancel the sheet has a short step of its own while the taking back runs: about 10 s at least, a minute if it waits for the address to settle. **It needs words he has not seen.**
- "The unit plans stay as they were before this share began." is true once the taking back has finished. It is not true while it runs, nor when Cloudflare cannot be reached. That second case needs words too.

### Windows' 4b-2
- Killing the whole tree does stop the share, so Windows would not have the Mac's worst fault. From the last request on it still leaves the new version live.
- The same record and the same second program work after a kill: 13 of 13 here. These runs killed the processes in the Mac's builder; Windows itself was not run.
- `deploy.ps1` starts the taking back after the kill, and again when a record is found at the next start. It must be its own process, outside the tree that was killed.

## Questions for Russell

1. Go on with this? A cancelled share is put back as it was; if its new version was already live, it can be opened for up to a minute first, mostly in the first few seconds.
2. Once a share has gone through and Plantoir is only clearing away older copies, Cancel is greyed. Recommended: yes.
3. Words for the moment after Cancel ("putting back"), and for when Cloudflare cannot be reached to put it back. For the prototype page.

## Running it again

`992-0-probe/measure.py` says how; it needs `app_stop.swift` compiled with the product's `PseudoTerminal.swift`, and the `quartz-teacher:dev-test` image. It makes and removes one container and one image, both named `wt-992-0-probe`.
