# The local assistant, and example content

The on-device assistant in brief, and the course payloads and skeletons. Moved from [`CLAUDE.md`](../../CLAUDE.md) word for word.

## The local assistant

Plantoir has an on-device assistant: the teacher types "publish tomorrow's
class" and the pages are published. It is on `main` in both apps and it has
SHIPPED: it is in v1.1.0 (2026-08-20), so a change to it is a change to
something teachers already use — not to a feature still waiting for its first
release. (This paragraph said "in no released version, because no release has
been tagged yet" until 2026-09-19, a month after that stopped being true.)

One sentence explains the architecture — **the model never does anything.** It
reads a sentence and answers with the name of a function and its arguments;
every rule, safety check and file written is ordinary code that would behave
identically if the model were replaced by a dropdown menu. The deep dive is
[`documentation/10-local-ai-assistant.md`](../10-local-ai-assistant.md).
Code: `mac-app/QuartzTeachers/Models/Assist/` (with `Views/Assist/`), and
`windows-app/Plantoir.Core/Assist/` (with `windows-app/Plantoir/Views/AssistWindow.xaml.cs`).

**Both macOS and Windows run the model natively on the host.** Colima on macOS
and WSL2 on Windows are Linux VMs with no access to host GPU acceleration, where
a 3,411-token prompt took **~175 seconds in a container vs a few seconds natively**.
The mac spawns the bundled `llama-server` from `Resources/llama/` with Metal.
Windows spawns the bundled `llama-server.exe` from `llama\` with Vulkan GPU
offload (`--n-gpu-layers 999`), falling back to multi-threaded CPU. Neither
runs the model in a container. Do not put the local model back in Colima or WSL2.

Four things that cost a day each if you do not know them:

- **Thinking must be off, and that takes two flags.** `--reasoning-budget 0`
  alone does NOT stop a Qwen3 chat template opening a `<think>` block; it only
  caps how long the thinking runs once opened. Same prompt, same server: budget
  alone 16.08 s and 512 completion tokens, `--reasoning off` 8.35 s and 44.
  Across the 29-probe suite the identical weights score **97% with thinking off
  and 39% with it on**. `AssistServerHost.serverArguments` passes both flags and
  `AssistModelTierTests.testThinkingIsTurnedOff` asserts both. This shipped wrong
  for days because llama.cpp parses the thinking OUT of `message.content`: the
  answer looks clean and is merely slow, so the honest check is the
  completion-token count and the clock, never the text.
- **The tier ladder was measured, and two candidates were vetoed.** There is no
  3B rung. Qwen2.5-3B inverted polarity on 9 of 10 trials of one hide request;
  Llama-3.2-3B on 10 of 10 — two unrelated families, the same sentence, both
  publishing a page the teacher asked to hide. Zero inversions is a veto rather
  than a tiebreaker, because an inversion is the one failure that reports
  success. Changing a model, quant or context size means re-running the suite.
- **Steer the model with code, not with tool descriptions.** Adding one
  clarifying sentence to `publish_pages`' description, to fix a single typo
  probe, took the promise-card score from 110/110 to 90/110 and broke three
  probes that had been perfect. A small model reads a sentence naming another
  tool as a recommendation, not a boundary. The rule went into Swift instead.
- **Adding a tool is a routing change.** On the mac the local model is shown
  13 of the 23 tools that exist (`AssistToolRunner.localTools`; #610's
  `open_in_obsidian` is hidden from it because the routing measurement
  regressed, and the window reaches it through fixed phrasings instead); an MCP client
  is shown 38 (`.mcpTools`, the 23 plus fifteen: six that ask for judgement
  about meaning — the three curriculum tools and #209's three for the How I
  Teach page — #96's start-of-year pair, and seven more: `list_courses`, `explain_publishing`, `back_up_course` and the
  `add_classes` and `make_room_for_classes` pairs). The local 13's full digest is pinned
  (`scripts/test_tool_surface_digest.py`, made by `research/ai-assist/toolhash.py`). More choices is the classic way a router degrades, and
  that is true of the MCP list as well as the local one. **Windows'
  `plantoir-mcp.exe` serves 43: the mac's 38 plus five of its own** (42 until
  #690 served `open_in_obsidian` there, refusing it as the mac's server does) — so the two MCP surfaces are still not the same
  product, five tools wider on the Windows side; which five, and why, is in
  `documentation/10-local-ai-assistant.md` → "The two MCP surfaces are not the
  same product" (issue #66, now closed, is where the count was first measured).

On the mac the MCP server IS the app: `Plantoir --mcp-stdio <working-folder>`
serves the same tools to Claude Code, so there is no second binary to sign or
forget. Windows ships `plantoir-mcp.exe` instead.

## Example content and skeletons

`support/example_content/<CODE>/` holds ready-made course content, one folder
per Ontario course code (ADA1O is the template to copy; **39 codes** have
payloads today — count the folders rather than trusting a number). Each payload
is `manifest.json` plus `shared/` and `per_section/` trees, and the manifest is
the course's ENTIRE structure when a teacher pre-populates: the wizard asks no
structure questions, so a payload must be complete. Conventions the installer
relies on are in
[`.claude/skills/example-content/SKILL.md`](../../.claude/skills/example-content/SKILL.md)
— use that skill for any payload work rather than reasoning from scratch.

Adding a course code is pure content: drop in a payload, no code changes. The
wizard discovers it by the manifest's existence, and the payload retires that
code's skeleton only for a teacher who TAKES it — decline it and the course
starts from the subject's skeleton (#248), with the payload's curriculum
expectations installed into it so the coverage map still works (#251).

Every other Ontario code (~1,900 of them) gets a **skeleton** from
`support/skeletons/<family>/`: `families.json` maps 499 three-letter prefixes to
50 families, with a generic fallback. The skeletons are **generated, never
hand-edited** — `.claude/skills/example-content/generate_skeletons.py` holds
eleven shapes and writes ~1,950 pages; `lint_skeletons.py` is the gate. A
mistake there is a mistake in nineteen hundred courses.
