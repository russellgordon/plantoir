# A share of unit plans that is stopped part way: can it be all or nothing? (#992, piece 3j-0)

Measured 2026-12-23. Nothing a teacher uses was changed. No real account was touched and no token was read.

## The answer

**All or nothing is not what happens today, but it can be reached: nothing in the design rules it out.** One fact about the real Cloudflare is still owed (below); the rest was made to work against a stand-in.

**What happens today is worse than "partly shared".** The Mac's Cancel does not stop a share once the teacher has answered the lists. The window says it stopped, and the share carries on, unseen, to the end. In the plainest case: plans with a password, the teacher chooses Remove Password, thinks again and presses Cancel during the upload. A moment later the plans are open to anyone with the address.

**What it takes to reach it:** a second step after a stop, which ends what is left of the share and puts the website and the marker back. It cannot be left to the share itself to tidy up on its way out, because a share can be ended with no chance to do anything.

**Two limits that no design removes:**
1. If the new version had already gone live when Cancel was pressed, a colleague could open it for the seconds the taking back needs. If the Mac is offline, asleep or without power just then, it stays live until Plantoir reaches Cloudflare again.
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

## Still owed: one observation on the real Cloudflare

**When wrangler is killed just as it sends its last request, does the deployment still appear, and how long after? And once the earlier copy is live again, does the new one delete, and does its own address close?**

The stand-in assumes the worse case, that it appears; how late is not known, and that number sets how long the taking back must look. Known already: the roll-back itself works on a real site (2026-12-13, `windows-app/notes/1071-d1-deploy-says-what-it-replaced.md`), and a copy that is not live can be deleted and answers 404 within 10 s (2026-11-12). Not seen: deleting a copy that had been live and was rolled back from.

How the director would take it, in one sitting, on `ics3u-s1-2026-testing` (Cloudflare Pages), with no scheduled deploy due:

1. Note `canonical_deployment.id` and the list of deployments.
2. Deploy a one-page folder with `wrangler pages deploy`, `WRANGLER_LOG=debug`. Kill wrangler's whole process tree (SIGKILL) when the log shows the POST to `/deployments` going out.
3. Read the deployments list every second for two minutes. Write down whether a new one appears, and when. Do it five times, since the kill can fall on either side.
4. If none appeared, deploy once without killing it, so that there is one to take back.
5. Roll back to the noted id, delete the new deployment with `?force=true`, and fetch its own address and the main address with `curl` until they settle.
6. Check that the live id is the one from step 1.

If a deployment can appear minutes later, the taking back must also look again the next time Plantoir opens. A first share is safe either way: its project is gone, so there is nothing for a late deployment to land in.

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
- After Cancel the sheet has a short step of its own while the taking back runs: about 6 s in these runs, longer if the owed observation says so. **It needs words he has not seen.**
- "The unit plans stay as they were before this share began." is true once the taking back has finished. It is not true while it runs, nor when Cloudflare cannot be reached. That second case needs words too.

### Windows' 4b-2
- Killing the whole tree does stop the share, so Windows would not have the Mac's worst fault. From the last request on it still leaves the new version live.
- The same record and the same second program work after a kill: 13 of 13 here. These runs killed the processes in the Mac's builder; Windows itself was not run.
- `deploy.ps1` starts the taking back after the kill, and again when a record is found at the next start. It must be its own process, outside the tree that was killed.

## Questions for Russell

1. Go on with this? A cancelled share is put back as it was; if its new version was already live, it can be opened for some seconds first.
2. Once a share has gone through and Plantoir is only clearing away older copies, Cancel is greyed. Recommended: yes.
3. Words for the moment after Cancel ("putting back"), and for when Cloudflare cannot be reached to put it back. For the prototype page.

## Running it again

`992-0-probe/measure.py` says how; it needs `app_stop.swift` compiled with the product's `PseudoTerminal.swift`, and the `quartz-teacher:dev-test` image. It makes and removes one container and one image, both named `wt-992-0-probe`.
