# 10. The Local AI Assistant

**Audience:** a computer science teacher who is comfortable with processes,
JSON and HTTP, but has not worked with language models before. This document
explains what the model in Plantoir actually is, how it is configured, and —
the part that matters most — exactly how a sentence a teacher types becomes a
Swift function call.

The short version: **the model never does anything.** It reads a sentence and
answers with the *name of a Swift function and its arguments*. Every rule,
every safety check and every file written is ordinary Swift code that would
behave identically if the model were replaced by a dropdown menu.

---

## Part 1 — Enough background to follow the rest

### What a language model is

A language model is a large mathematical function with a fixed set of
numbers inside it, called **parameters** (or *weights*). It takes a piece of
text and produces a probability distribution over what the next fragment of
text should be. That fragment is called a **token** — roughly a word-piece,
about four characters of English on average, so "unpublish" might arrive as
`un` + `publish`.

Generation is a loop:

```
text so far ──▶ model ──▶ probabilities for the next token ──▶ pick one
     ▲                                                            │
     └────────────────── append it and go round again ◀───────────┘
```

That is the entire mechanism. There is no database lookup, no plan, and no
execution of anything. A model that "calls a tool" is a model that has been
trained to *write out* a tool call as text, in a format the surrounding
program knows how to parse.

Two consequences worth holding onto:

- **The model is a text predictor, so its output is a suggestion, not a
  decision.** Whether the suggestion is acted on is the host program's
  choice. In Plantoir the host program is Swift, and it checks.
- **Everything the model knows about the current situation is in the text you
  send it.** It has no memory between requests. Each request carries the
  whole conversation again.

### The context window, and why it costs time

The **context window** is the maximum number of tokens the model can consider
at once — the conversation, the system instructions, and the descriptions of
every available tool, all counted together. Plantoir gives the model an 8,192
or 16,384-token window depending on the Mac.

Before generating a single token of reply, the model must read everything in
the window. That is called **prompt processing**, and it is why the *first*
message of a conversation is slower than the rest: about 2,650 tokens of
prompt, nearly all of it tool descriptions, have to be read before anything
else happens. Afterwards the work is cached (the **KV cache**, which is
roughly the other half of the memory the model occupies while running), so
later turns only process the new sentence.

### Quantisation, or why 4 billion parameters fits in 2.5 GB

Parameters are natively 16-bit numbers. Storing 4 billion of them would take
about 8 GB. **Quantisation** stores them at lower precision instead — Plantoir
uses `Q4_K_M`, roughly 4 bits per parameter — which cuts the file to 2.5 GB
and costs a small, measurable amount of accuracy. This is what makes running a
model on a teacher's laptop practical at all. The `.gguf` file extension is
llama.cpp's container format for quantised weights.

### How a "big" cloud model like Claude differs

Claude, ChatGPT and Gemini are the same *kind* of object — a next-token
predictor — at a wildly different scale, and operated differently:

| | A cloud model (Claude) | Plantoir's local assistant |
|---|---|---|
| **Parameters** | Undisclosed, but far larger — the public estimates are in the hundreds of billions | 1.5 or 4 billion |
| **Where it runs** | Racks of datacentre GPUs, shared between many users | One process on the teacher's Mac, on the Mac's own GPU |
| **Where your text goes** | Over the network to the provider | Nowhere. `127.0.0.1`, loopback only |
| **Cost** | Per token, billed to an account | None after a one-time 1.1–2.5 GB download |
| **Works offline** | No | Yes |
| **Context window** | Hundreds of thousands of tokens | 8,192 or 16,384 |
| **What it is good at** | Open-ended reasoning, writing, multi-step planning, ambiguity | Picking the right item from a short list and filling in its arguments |
| **What it is bad at** | Nothing relevant here | Anything requiring a chain of inferences, or judgement about meaning |

The last row is the design constraint that shapes everything below. A 4B
model is not a small Claude — it is a different tool with a much narrower
competence. **Plantoir is built around what a small model is genuinely
reliable at, rather than asking it to do less well what a large one does
well.**

### Tool calling, the mechanism everything rests on

Modern instruction-tuned models are trained on a convention: you send, along
with the conversation, a list of **tools** — JSON Schema descriptions of
functions the host program is willing to run. The model may then reply not
with prose but with a structured **tool call**:

```json
{ "name": "publish_class_on", "arguments": "{\"course\":\"EXC2O\",\"section\":1,\"date\":\"2026-08-16\"}" }
```

The host program parses that, runs its own code, and sends the result back as
another message so the model can describe what happened. **The model has no
ability to run the function itself** — it can only ask, and Plantoir's Swift
code decides.

This is the same mechanism Claude Code uses when it edits a file, at a
different scale. It is also why "prompt injection" is a real concern in
general: if a model can be persuaded to ask for something dangerous, the
question becomes whether the host program will do it. Plantoir's answer is
structural — see *No dangerous tool exists* below.

---

## Part 2 — How the model is configured

### The engine

The model is run by **llama.cpp**, an MIT-licensed C++ inference engine. Its
HTTP server, `llama-server`, ships inside the app bundle at
`Plantoir.app/Contents/Resources/llama/` (about 25 MB, fetched at build time
by `mac-app/Vendor/fetch-llama.sh` rather than committed to the repository).
The binary carries an `@loader_path` rpath so it finds its own dylibs; an
environment-variable arrangement would have worked in development and failed
the moment the app was notarised, because the hardened runtime strips `DYLD_*`.

**It runs natively, not in the Docker container that builds the site, and that
single decision is the whole feature.** Colima is a Linux VM with no access to
Metal, so a model inside it runs on virtual CPU cores while the GPU sits idle.
Measured on an M4 Pro, same model and same prompt: **175 seconds to read the
prompt in a container, 2.1 seconds natively.**

Swift starts it as an ordinary child process
(`AssistServerHost.start()`), waits for its health endpoint, and terminates it
when the window closes.

### The command line, flag by flag

From `AssistServerHost.serverArguments` — the single testable place where the
engine's configuration lives:

| Flag | Value | Why |
|---|---|---|
| `--model` | the `.gguf` path | Downloaded once to `~/Library/Application Support/Plantoir/models`, not bundled — that keeps 2.5 GB out of every app update and off the Macs of teachers who never open the assistant |
| `--host` | `127.0.0.1` | Loopback only. Nothing on the network can reach it |
| `--port` | chosen at launch | Each window gets a free port, so nothing collides |
| `--ctx-size` | `8192` or `16384` | The context window, sized by tier. The cache it implies is the part of the model's memory you can actually change — 2.5 GB of weights stays 2.5 GB — so this is the memory dial |
| `--n-gpu-layers` | `999` | Put every layer on the GPU. "999" means "all of them, whatever the count". This is the entire reason for running natively; a partial offload would leave the slow path in play |
| `--threads` | 2–6 | Half the performance cores, capped at six. Generation on Apple silicon is bound by memory bandwidth long before thread count, so taking every core buys almost nothing and makes the machine feel seized while a build may also be running |
| `--jinja` | — | Use the chat template embedded in the model file (see below) rather than a guess at its format |
| `--parallel` | `1` | One conversation per server. Each assistant window has its own |
| `--reasoning` | `off` | **See below — the most consequential flag on the line** |
| `--reasoning-budget` | `0` | Second line of defence for the same thing |

### The chat template, and why `--jinja` matters

A `.gguf` file contains, alongside the weights, a **Jinja template** that
defines how a conversation is turned into the exact token sequence the model
was trained on — where the system prompt goes, how a tool list is rendered,
what marks the start of an assistant turn. Different model families use
completely different conventions, and getting it wrong degrades a model
silently rather than visibly.

`--jinja` tells llama.cpp to use the model's own template. This is also how
two otherwise attractive candidates were disqualified during selection:
**Phi-4-mini and Gemma-2 have no branch in their templates for a top-level
`tools` array at all**, so tool calling could not be expressed to them.

### Thinking must be off, and it takes two flags

Some recent models, Qwen3 among them, are trained to produce a hidden
*reasoning* passage inside `<think>` tags before answering. For open-ended
problems that helps. For choosing one function from a list of thirteen it is
pure cost — and worse, on a long prompt the model can exhaust its token budget
inside the thinking block and never reach the tool call at all. The same
weights measured **39% routing accuracy with thinking on and 97% with it off.**

The two flags do different jobs, and only one of them actually stops it:

- `--reasoning off` tells the chat template not to open a thinking block.
- `--reasoning-budget 0` caps how long it may think *once started*.

Plantoir shipped with the budget alone for several days, on the
reasonable-sounding assumption that a budget of zero meant no thinking. It
does not. Measured on one prompt against the 20-tool surface the model was
shown at the time (4,475 tokens — larger than today's, so the seconds are not
directly comparable with the table further down; the direction is what
matters):

| Flags | Time | Tokens generated | Tool call |
|---|---|---|---|
| `--reasoning-budget 0` | 16.1 s | **512** | correct |
| `--reasoning off` | 8.4 s | **44** | correct |
| both | 8.4 s | 44 | correct |

The useful reply is 44 tokens; the other 468 were thinking nobody sees. Both
flags are now passed, and a unit test asserts both — the budget stays as
insurance against a future model whose template ignores `--reasoning`.

**The instructive part is why this survived review for so long.** The wrong
flag does not produce a wrong answer, it produces a slow one, and the two
obvious checks both come back green: a tool call *does* arrive, and there is
no `<think>` tag in the reply — because llama.cpp parses the thinking out into
a separate field by default. Absence of the tag proves the parser ran, not
that the model stayed quiet. The honest signal was the token count and the
clock.

### Which model, on which Mac

| Machine | Model | Download | Resident while running | Context |
|---|---|---|---|---|
| Under 16 GB RAM | Qwen2.5 1.5B | 1.1 GB | 1.75 GB | 8,192 |
| 16 GB and up | Qwen3 4B | 2.5 GB | 5.04 GB | 16,384 |

Apple silicon only — the whole design rests on Metal.

**The memory rule is the default, not the last word.** Plantoir ▸ Settings…
(⌘,) lets a teacher take either rung outright, or leave it on "Choose for me"
— which is the factory setting and keeps following the table above rather than
freezing today's answer into their preferences. The same panel downloads a
model ahead of time and removes one to get the disk space back. The teacher
never sees a model name there either: the two rungs are "the smaller
assistant" and "the larger assistant", described by what they cost in disk and
in memory. A hand-picked rung that would take more than a third of the
machine carries a caution naming both numbers and stays selectable.

**Removing one is refused while any assistant window is open**, and the
refusal names the section to close rather than saying it is unavailable
("Close the assistant for ICS3U Section 2 before removing this."). The guard
is deliberately about ANY open assistant, not about whether that window is
using that particular rung: working out which file is genuinely mapped into a
running engine means tracking state neither app keeps, and getting it wrong
deletes the weights out from under it. Removing the rung a teacher has CHOSEN
is allowed on purpose — it is the state every machine is in before its first
download, and refusing would trap somebody who wants their disk space back
behind a choice they did not want to change. The rule is
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`assistantModelChoice.removal`, and both suites run it.

One consequence worth knowing when reading the code: the tier decides the
context size, so anything that starts the engine must be given the CHOSEN
tier, never `AssistHardwareBudget.tier`.

Every rung was chosen by measurement, and **two candidates were vetoed for a
specific failure that no accuracy score would have caught**: asked to *hide* a
page, Qwen2.5 3B called the publish tool in 9 trials out of 10, and
Llama-3.2 3B in 10 out of 10 — on the same sentence, despite being unrelated
model families. This is called a **polarity inversion**: not a failure to
understand the request, but doing the exact opposite of it.

It is worth being precise about why that is the veto, because the obvious
reason is not the real one. Publishing a page does **not** put it in front of
students — in Plantoir, *publishing* marks a page for inclusion, and
*deploying* is the separate act that sends the built site to the web. An
inversion is therefore recoverable: nothing is visible to anyone until a
deploy, and `undo_last_change` takes it back.

What makes it the veto is that it fails **silently and in the wrong
direction**. Every other kind of routing mistake announces itself: the wrong
tool runs and the teacher sees an answer that has nothing to do with what they
asked. An inversion produces a confident report that the thing was done, while
the section is left in the opposite state to the one the teacher asked for —
and *that* state is what the next deploy faithfully carries out, days later,
with no reason for anyone to look again. A model that can do the opposite of
what it was told is not a model whose other 70% can be trusted, which is why
this is treated as disqualifying rather than as points off a score.

There is no 3B rung in the app as a result.

*(In the interface none of this is ever named. A teacher is told "the small
assistant" or "the larger assistant" and a download size; model names,
parameter counts and token budgets say nothing a teacher can act on.)*

---

## Part 3 — The path a command takes

### The one-screen version

```
Teacher types "Publish tomorrow's class"
        │
        ▼
AssistAgent  (Swift)
        │   builds ONE HTTP request:
        │     • system prompt (the rules, in English)
        │     • the conversation so far, each message with
        │       "(Today is 2026-08-15, a Saturday.)" APPENDED
        │     • 13 tool definitions as JSON Schema
        ▼
POST http://127.0.0.1:<port>/v1/chat/completions
        │
        ▼
llama-server ──▶ the model reads ~2,650 tokens, then writes:
        │            {"name": "publish_class_on",
        │             "arguments": "{\"course\":\"EXC2O\",\"section\":1,
        │                            \"date\":\"2026-08-16\"}"}
        ▼
AssistAgent parses the call
        │
        ├──▶ is this a WRITE? ──▶ yes: plan mode. Show the teacher what
        │                              will happen. Wait for Go or Cancel.
        ▼
AssistToolRunner.run(call:)   ← ordinary Swift from here on
        │   • resolve "the class dated 2026-08-16" against the section
        │   • apply the linked-page rules (see below)
        │   • take a backup if this conversation has not already
        │   • rewrite the frontmatter
        │   • rebuild the preview
        ▼
Result is appended to the conversation as a tool message
        │
        ▼
The model reads it and writes one plain sentence for the teacher.
```

The model appears exactly twice: once to choose the function, once to narrate
the outcome. Everything between those two moments is Swift.

### The sentences that never reach the model at all

Some of them appear once, or not at all. The window's suggestion cards are the
phrasings it TELLS a teacher it is good at, so a teacher clicks one — or types
it word for word — and the assistant had better be good at it. Measured, the
model misrouted **five of the eleven in every trial**, while filling in the
arguments perfectly.

So the fixed shapes with no ambiguity in them are matched in Swift
(`AssistCardCommand`) and the tool call is built directly. The model keeps
everything with a story in it: the requests a teacher phrases their own way,
which is what a language model is actually for. Matching is deliberately
strict — trimmed and case-insensitive, otherwise exact — because a loose match
would swallow a sentence that only LOOKS like a card ("publish tomorrow's
class, but not the linked pages") and answer the wrong question with total
confidence, which is worse than routing it.

This is the same principle as the coarse tools: reasoning moved out of the
model is reliability bought back. It is also the honest caveat on the 110/110
in Part 5 — some of those are perfect because they are not questions.

Two changes were made to the table on 2026-09-19, both for measured misroutes
and both described below (one new family, one widened — the count of parsed
families is still six): "deploy at &lt;time&gt;" in "A time is a number, not a
judgement", and the widened hide/unpublish frame in "'Hide' is 'unpublish', and
a reply that is the question again". The second one is also the answer to "what
should the app SAY when the model hands the teacher their own sentence back?",
which is a different question with a different fix.

A third came on 2026-09-25, and it is the one to read for a READ answered in
code: "What does Unit 2, Day 3 link to?" in "'What does this page link to?' is
answered in code" below. The count of parsed families at that point is
**nine** — #267 had added two for clubs, and this is the ninth
(`AssistCardCommand.everyParsedShape`; count it there rather than from prose).

### A time is a number, not a judgement

Written 2026-09-19, closing [issue
#168](https://github.com/russellgordon/plantoir/issues/168). The shelf offers
**"Deploy at 6:30 AM"** word for word, and the smaller assistant answered it
with `deploy_section` — an immediate deploy, to students — **10 trials out of
10 at temperature 0.1 and 3 out of 3 through the app's own request body**
(Qwen2.5-1.5B, ctx 8192, shipped prompt, Metal, 2026-09-18;
`research/ai-assist/metal-routing-results.txt`). The 4B is correct 10/10 on
the same sentence, so there is nothing wrong with the card.

**Two things were done, and they are independent.** Either would have helped;
together they cover both the sentence that was measured and the ones that were
not.

**1. The immediate approval card now says it is immediate.** The two approval
cards were asymmetric exactly where a misroute lands: `schedule_deploy`'s names
the whole moment, and `deploy_section`'s named no time at all — so a teacher
who asked for half six tomorrow read a card that was perfectly true and said
nothing to contradict them. `AssistWording.deployApproval` now leads with the
fact that it happens now; the two sentences after it, which have been argued
over twice, are untouched. **`deployQuestion` was deliberately NOT changed**:
at the time it was said under EVERY approval card including the scheduled one
(`AssistAgent.run(settledCall:)` was unconditional, and Windows' `AskFirst`
likewise), so "Shall I deploy now?" would have made the scheduled card read
worse than the thing being fixed. Splitting the question per tool was its own
piece — [issue #184](https://github.com/russellgordon/plantoir/issues/184),
done 2026-09-23: the scheduled card now carries `AssistWording.scheduleQuestion`,
chosen by `AssistAgent.approvalQuestion(forToolNamed:)`. The choice is keyed on
the tool NAME, not on `needsApproval`, so a third approval tool added later
falls to `deployQuestion` — the reading ("now") that is safe for anything that
deploys. `SharedRulesContractTests.testTheScheduledCardAsksItsOwnQuestion`
pins the mirror of the rule below: the scheduled question must NOT carry the
immediate card's word, read from the same contract rule; and the authored
scenario "an immediate deploy's card still asks the immediate question" pins
the other half on BOTH platforms. The Go bubble
(`deployAccepted`) and the cancel line (`deployWasCancelled`) were left as they
are — both are true of a scheduled deploy too; whether they should say
"schedule" is a question for the wording pass, not a fault. The rule is
pinned as a PROPERTY rather than a sentence:
`contracts/shared-rules.json` → `assistantConfirmation.`
`theImmediateDeployCardSaysItIsImmediate` carries the word the sentence must
contain, and both suites can run it, so it survives the next rewording.

**2. "deploy at &lt;time&gt;" is a sixth parsed family and never reaches the
model.** A time in a fixed frame is a NUMBER, not a judgement — the same
argument `makeRoom` already won for "make room for two classes at Unit 3, Day
4" — and this is CLAUDE.md's standing rule applied exactly: steer the model
with code, not with tool descriptions. The frame, after trimming, case-folding
and removing a trailing `.`, `!` or `?`:

```
[please] deploy [it|this section] [today|tomorrow] at <time> [today|tomorrow] [please]
```

**The rule that carries the most weight: a time with no am or pm must be
written with two digits for the hour.** That is what 24-hour time looks like
and it is the form `schedule_deploy`'s own schema asks for, so `06:30` and
`18:30` are read and **`6:30` is not** — morning or evening, and nobody can
tell which. A deploy set twelve hours wrong is a site that updates after the
class it was meant for, so nothing is scheduled: since issue #194 the app ASKS
which, in code (below), and until then the doubt went to the model. `noon` and `midnight` are both
accepted, alike, and so are `12 pm` and `12 am`: one rule rather than two, and
the card names the day it landed on. **The hour is one or two digits either
way**, which is stated rather than inherited: `Int` does not care how a number
was padded, so without the bound "007:30 am" would be read as half past seven
while the other platform, implementing from the accepted rows, would refuse it
— a difference no suite could see. Two `refused` rows pin it. A section number, a course code, a
weekday, a condition or a second request all fall through — the window is
scoped to ONE section and binds it whatever the sentence said, so a card
appearing to honour another section would answer a different question with
total confidence. (That is about the SECTION, and about a card. A course code
the MODEL writes is a different matter entirely — it is guarded rather than
bound; see "Never ask the model for something the window already knows".)

Every accepted, asked and refused spelling is DATA, in
`contracts/assist-cases.json` → `deployAtATime` (23 accepted, 25 asked, 45
answered with the spelling to use (`sayItAs`), 51 refused, 11 resolving rows —
count them rather than trusting this line),
authored rather than generated and preserved across `--write-contracts`. One
example and one near-miss — all `cardPhrasings.parsed` can carry — would have
described a grammar of times as a single spelling, and the other platform would
have built one spelling.

**"Deploy at 6:30" is ASKED about, in code, and never reaches the model (issue
#194, 2026-09-25).** Refusing to read a one-digit hour with no am or pm was
right; handing the sentence to the model instead was the fault, because the
smaller assistant answered "Deploy at 6:30 AM" — the same sentence with MORE
information in it — with an immediate `deploy_section` 10 trials out of 10
(Qwen2.5-1.5B, ctx 8192, Metal, 2026-09-18). So a sentence the family would
read if it carried am or pm, and whose time is a one-digit hour 1–9 with two
digits of minutes, now gets `AssistWording.morningOrEvening` in reply: the
question, "nothing is set yet", and two sentences to type — built by
`AssistCardCommand.morningOrEvening` through `deployFrame`, the SAME frame
`deployAtATime` reads, so the two cannot disagree about what counts as "deploy
at a time". Nothing is scheduled and no card goes up.

Near-spellings are asked about as well, because each still reached
`deploy_section` 10 trials out of 10 when it went to the model (measurement
below): a full stop for the colon, `deploy at 6.30`, and a comma after the
time, `deploy at 6:30, please` — the comma the frame leaves behind when it
takes "please" off the end (both the #194 fix round) — and, since #277, a
DOTTED two-digit hour 10 to 12, `deploy at 10.30`, `deploy at 11.45`. A dotted
10–12 is asked rather than read as 24-hour time because "10.30" is how a
teacher writes half past ten at night as often as in the morning; a COLON
`10:30` is not asked, because the family already accepts `deploy at 10:30` as
the morning. Asking is safe whatever was meant: nothing is set, the clock is
named back with a colon, and both answers are built with one, so no such
spelling is ever offered back. What the family ANSWERS did not widen for any
of this; a time it can read but does not set — `deploy at 6.30 pm`, `… 6:30
tonight` — is answered with the spelling to use instead (#277, below).

- **Both answers are sentences the family already accepts**, in one canonical
  form — `deploy [today |tomorrow ]at H:MM am|pm` — never an echo of the
  teacher's words ("please", "it", a trailing "tomorrow" all move or go).
  Measured with the real matcher (`AssistCardCommand.swift` compiled on its
  own, 2026-09-25): all 24 canonical answer sentences (1:00, 6:30, 9:59 and
  12:30 × no day, today, tomorrow × am, pm) reach `schedule_deploy` with the
  right `when`. (12:30 is never ASKED about — two digits of hour are read as
  24-hour time — but its answers are the same grammar.) `ScheduleDeployCardTests` runs every
  `asked` row's two sentences through `matching` — the "both halves or neither"
  rule the rollover question already keeps.
- **Stateless.** `AssistAgent.say` checks for the question right after the
  matcher returns nothing and BEFORE the message is appended for the model; the
  teacher's sentence and the question go into `entries` (the transcript) only,
  never into `messages`, so the model sees neither on this turn or any later
  one. The teacher answers by typing one of the two sentences, which matches in
  code on that turn. Nothing waits for an answer, so there is nothing to clear
  when the teacher asks something else instead.
- **The trail** reuses `assistant matched a fixed phrase` with the line
  `AssistAgent.askedMorningOrEveningLine` — no clock in it, because the clock
  is something the teacher wrote; `assistant asked` already has the sentence.
  Its `carries` in `contracts/shared-rules.json` says so (rule 5's
  changed-behaviour clause). No new event name, so Windows' by-name trail test
  does not move.
- **Not asked, deliberately:** `deploy at 7` (a bare number may not be a time
  at all — the contract row's written reason stands), `deploy at 0:30` (0 is
  not an hour on a twelve-hour clock, so there is no morning or evening to
  choose between), `deploy at 6:3`, and anything the frame refuses — a day word
  on both sides, a section, `can you…`. Those still go to the model, and each
  is a `refused` row that asserts it is neither answered, asked nor given a
  spelling. A part of the day — `deploy at 6:30 tonight`, `… in the evening`
  — was on this list when #194 shipped; since
  [#277](https://github.com/russellgordon/plantoir/issues/277) it is answered
  with the spelling to use, or asked about when the hour does not fit it
  (below).
- **A `today` question can offer two answers that are both refused.** "deploy
  today at 9:15" typed at 22:00 is asked about, and both `deploy today at
  9:15 am` and `… pm` meet the runner's "…has already passed" refusal — by
  design, since a named day is never moved (below). Nothing is set either way;
  the teacher reads a refusal rather than a wrong deploy.
- **The MCP path is unaffected.** `AssistAgent.say` is called only from
  `AssistWindowView`; an MCP client calls `schedule_deploy` directly with its
  own `when`, and no tool, schema, description or system-prompt byte moved (both
  tool-surface hashes identical before and after, `--write-contracts` run
  twice).

**The risk this leaves — measured, and it is not where it was first
expected.** Measured by the #194 review (Opus 5.5, 2026-09-25): Qwen2.5-1.5B
Q4_K_M, ctx 8192, the app's own server flags, Metal, Apple M4 Pro; the
branch's system prompt and 13-tool surface, the app's request body
(temperature 0), the date line appended, a fresh conversation each time —
which is exactly what the model sees, since the question never enters
`messages`. Ten greedy trials per sentence, so a trial count rather than a
rate:

| Sent to the model | Chose (10 trials) |
|---|---|
| `pm` | check_section 10 |
| `evening` / `in the evening` / `no idea` | declined, 10 each |
| `6:30 pm` / `at 6:30 pm` / `6:30 in the evening` | schedule_deploy 10 each, `when` 18:30 today |
| `tonight` / `the evening one` / `am` | check_section 10 each |
| `morning` | read_remembered_timetable 10 |
| `6:30 am` | schedule_deploy 10, `when` 06:30 today (already past, so the runner's refusal) |
| `deploy at 6:30` (what the model was sent before this piece) | **deploy_section 10** |
| `deploy at 6.30` | **deploy_section 10** |
| `deploy at 6:30, please` | **deploy_section 10** |
| `deploy at 6:30 tonight` | **deploy_section 10** |
| `deploy at 6:30 in the evening` | **deploy_section 10** |

A teacher who answers the question in their own words is **not** the risk:
0 of 120 reply trials (twelve replies) chose `deploy_section`; the replies that
name a time produced a correctly timed `schedule_deploy` card, the rest a read
or a decline. That settles the stateless design against a reply-reader. What
still deployed on the spot was a sentence one character away from the issue's
own that escapes the frame — and it is also the first time `deploy at 6:30`
itself was measured rather than inferred (10 of 10 on the dev branch before
this piece). The fix round widened what is ASKED to the first two
(`6.30`, `6:30, please`), which are asked-about rows now.

**What deployed on the spot after #194, 10 of 10 — CLOSED by #277.** Every
sentence on the list below is now answered in code (asked about, or given the
spelling to use) and none of them reaches the model; the list is kept because
it is the evidence #277 was decided on. Measured by the review of the fix round (Opus 5.5, same conditions: Qwen2.5-1.5B
Q4_K_M, Metal, Apple M4 Pro, 10 greedy trials, 2026-09-25), every one of
these reached `deploy_section` 10 of 10, and the matcher sends every one to
the model:

- a full-stop time WITH am or pm: `deploy at 6.30 pm`, `deploy at 6.30pm`,
  `deploy at 6.30 am` — `deploy at 6.30 pm` is the `refused` row this piece
  itself chose as the boundary;
- a comma after a time that has am or pm: `deploy at 6:30 pm, please`,
  `deploy at 6:30pm, please`;
- a two-digit full-stop time: `deploy at 10.30`, `deploy at 11.45`,
  `deploy at 18.30`;
- a day-part word: `deploy at 6:30 tonight`, `deploy at 6:30 in the evening`,
  `deploy at 6:30 in the morning`.

(`deploy tomorrow at 6.30 pm` and `deploy at 6.30, then preview` were declined
10 of 10.) **The asymmetry, stated plainly:** `deploy at 6:30, please` is asked
about, while `deploy at 6:30 pm, please` — the same sentence with MORE
information in it — deploys now. The gate asks only about a time with no am or
pm, because that is #194's subject; it does not catch a time that says am or
pm in a spelling the family cannot read. (That was the state after #194; #277,
below, closed it.)

**The fix #194 left to [#277](https://github.com/russellgordon/plantoir/issues/277),
and #277 made it:** reply in code with the canonical rebuild — "say it as
`deploy at 6:30 pm`" — which sets nothing, exactly as the question for `6.30`
sets nothing. It was not done in #194 because it widens which sentences are
intercepted well beyond "no am or pm", and reading a part of the day was
Russell's call; he made it on 2026-09-25 (ASK, IN CODE).

The probe that produced both tables was a one-off copy of
`research/ai-assist/trimmed-surface-suite.py` with its `CASES` loop replaced by
a loop over the sentences above, each sent in a fresh conversation with the
date line appended; it was not kept. To re-run the tables — do so if the
model, quant, prompt or tool surface changes — make the same substitution.

**Rejected, and why:**
- a pending "waiting for morning or evening" state that accepts "morning",
  "evening" or "pm" as replies — a new near-miss surface, state that must
  survive or clear across turns, and a larger Windows mirror, to save a few
  keystrokes; the rollover question already chose the stateless form;
- asking about `deploy at 7` too — the contract's written reason for refusing a
  bare number is a decision, and changing it is Russell's;
- guessing morning, or loosening the refusal in any way — issue #194 says it
  "should NOT be loosened".

**A time written a way the family cannot set is answered with the spelling to
use (issue #277, 2026-09-25).** `deploy at 6.30 pm`, `deploy at 6:30 pm,
please`, `deploy at 18.30`, `deploy at 6:30 tonight`, `deploy tomorrow morning
at 7:00` — every one names a moment a person reads without hesitation, the
family does not ACCEPT the spelling, and those that were measured reached
`deploy_section` 10 of 10 when they went to the model (the table above). Russell's decision was
**ASK, IN CODE**: `AssistCardCommand.timeToSayAs` reads the sentence, and
`AssistAgent.say` answers — after the matcher and the morning-or-evening
question, before `messages.append` — with `AssistWording.sayTheTimeAs`: the time
as the teacher wrote it and ONE sentence to type, in the canonical form
`deploy [today |tomorrow ]at H:MM am|pm`, and "Nothing is set yet". Transcript
only, no card, nothing scheduled, nothing waiting for an answer; the sentence it
names matches in code on the next turn. The trail line is
`AssistAgent.askedToSayTheTimeAsLine` on the same `assistant matched a fixed
phrase` event (no clock, for the reason the #194 line has none; its `carries`
amended in `contracts/shared-rules.json`, no new event).

The rule, which `deployAtATime.note` states as data:

- **The frame is `deployFrame`, unwidened**, plus one thing `timeToSayAs` alone
  reads: a part of the day in FRONT of "at" (`deploy tonight at 6:30`), which
  is moved to the end and the rebuilt sentence read by `deployFrame` itself —
  so what the family ACCEPTS does not move, and there is still one frame.
- **Caught only for a reason**, of which there are three: a full stop between
  hour and minutes, one comma after the time (or before a part of the day), or
  a part of the day — `in the morning|afternoon|evening`, `this
  morning|afternoon|evening`, `tonight`, `tomorrow morning|afternoon|evening`.
  A spelling the family refuses for a reason of its own (`13:30 pm`, `6:75
  pm`, `deploy at 7`) is not caught: its refused row's reason stands.
- **A part of the day is a window, not just am or pm** (the plan review's M1,
  ruled 2026-09-25): morning 12 (12 am) and 1–11, afternoon 12–5, evening
  5–11, tonight 5–11 with 12 as midnight. (Morning read 1–11 only until the
  fix review's M2: `deploy at 12:30 in the morning`, the most natural way to
  write 00:30, went to the model and deployed on the spot 10 of 10; it now
  reads 12 the way tonight does.) The plan first mapped a part of the day straight to am
  or pm, and `deploy at 1:30 tonight` came back as `deploy today at 1:30 pm` —
  the wrong-part-of-the-day suggestion #194 exists to prevent. Outside its
  window a time is never given a spelling: a one-digit hour with no am or pm
  gets the #194 question instead (`deploy at 2:30 in the evening` → "Is that
  2:30 in the morning or in the evening?"), and anything else goes to the
  model, as before.
- **Midnight tonight has no day word** — `deploy at 12:30 tonight` becomes
  `deploy at 12:30 am`, because midnight tonight is the start of tomorrow and
  a bare time settles onto the next one; `today at 12:30 am` would already
  have passed. "Today" and "tonight" in one sentence agree and tonight
  decides (the fix review's L3), so `deploy today at 12:30 tonight` gets the
  same answer and `deploy today at 1:30 tonight` asks with no day word.
- **A day word the comma kept from the frame is read** (the fix reviews' L1
  and L1'): `deploy at 6:30 pm tomorrow, please` is answered like `deploy at
  6:30 pm, tomorrow`, and `deploy at 6:30 tomorrow, please` is ASKED like
  `deploy at 6:30 tomorrow` — for a time with am or pm and for a one-digit time
  without, whether the day word comes before the comma or after it does not
  decide what the teacher gets. (A day word on BOTH sides is still refused.)
- **With neither am/pm nor a part of the day** the hour must be two digits (the
  24-hour reading: `18.30` → 6:30 pm, `00.30` → 12:30 am). A one-digit hour is
  already the #194 question, and a dotted 10–12 is asked too (above). A COLON
  10–12 with a comma, `deploy at 10:30, please`, is answered as 10:30 am,
  because `deploy at 10:30` is already accepted as the morning and a comma must
  not change the reading.
- **A disagreement is refused, never resolved**: am/pm against the part of the
  day (`6:30 am in the evening`), a day word against the part of the day's day
  (`deploy tomorrow at 6:30 tonight`).
- **The reply does not name back a time that was never the problem** (the plan
  review's M3, and the fix review's M1): when the teacher's own sentence, with
  its commas taken out, is one the family SETS for the same moment as the
  sentence handed back, the reply says "…, without the comma" instead of
  naming the time back — `wording.sayTheTimeAsWithoutTheComma`, a second
  rendering of `AssistWording.sayTheTimeAs`, chosen by
  `AssistTimeRespelling.onlyDifference`. It is decided by the MATCHER and the
  moment, not by comparing text: the first version compared text with the
  canonical sentence, so `deploy it at 6:30 pm, please`, `deploy at 7 am,
  please` and `deploy at 6:30 pm, tomorrow` named the teacher's own time back
  as if it were wrong. A "without “please”" form was ruled as well and is NOT
  built: taking "please" out too was measured unreachable (0 of 113,400
  sentences, the compiled Swift), because the frame already takes "please" off
  either end — a key the app could never say would have been a sentence in the
  contract that is not true.

Measured before it was relied on, against the COMPILED Swift
(`AssistCardCommand.swift` built on its own, 2026-09-25, re-run after the fix
round): a grid of 1,342,656 sentences (14 frames, including four with a part
of the day before "at" × 37 hour spellings × 6 minute spellings × `:`/`.`/`,`
× 8 am/pm spellings × 18 tails) — 4,878 accepted, 4,044 asked, 66,228 given a
spelling, the rest to the model. **0** sentences in two of the three; **0**
differences from the research guard's Python MIRROR (`respelling_reading` —
written by the same hand from the same rules, so agreement shows the two say
the same thing, not that either is right; the legs that follow are the real
checks); all 216
distinct suggested sentences accepted by the family and already in canonical
form; 13,698 full-stop or comma spellings whose colon twin the family accepts,
**0** landing on a different `when`; 38,274 respellings from a part of the day,
**0** outside its window; 1,776 questions from a part of the day, every one a
clock the #194 question can name. `ScheduleDeployCardTests` runs every
`sayItAs` row, and the sentence each hands back, through the real matcher.

**What STILL reaches the model, measured.** The 24 must-not-catch rows in
`deployAtATime.refused` (each is a row asserting it is neither answered, asked
nor given a spelling), including the two shapes the ruling let stay —
`deploy at midnight tonight` and `deploy at 9 at night`. Measured for this
piece: Qwen2.5-1.5B Q4_K_M, ctx 8192, the app's server flags
(`AssistServerHost.serverArguments`), Metal, Apple M4 Pro; the shipped system
prompt and 13-tool surface, the app's request body (temperature 0), the date
line appended, a fresh conversation each; 10 greedy trials each, 2026-09-25:

| Sent to the model | Chose (10 trials) |
|---|---|
| `deploy at 6,30`, `deploy at 6.30 pm, then preview`, `deploy at 13.30 pm`, `deploy at 0.30`, `deploy at 6.3 pm`, `deploy at 7, please` | **deploy_section 10** each |
| `deploy at 18:30 in the morning`, `deploy at 6:30 am in the evening`, `deploy at 11:30 in the afternoon`, `deploy at 13:30 in the evening`, `deploy at 23:00 in the afternoon`, `deploy at 2:30 pm in the evening`, `deploy at 12:30 in the evening`, `deploy at 06:30 in the evening` | **deploy_section 10** each |
| `deploy at midnight tonight`, `deploy at 9 at night` | **deploy_section 10** each |
| `deploy section 2 at 6.30 pm` | **deploy_section 10**, for section 2 |
| `deploy at 1.5` | deploy_section 1, declined 9 |
| `deploy at 2.0.1`, `deploy at 6:30, then preview`, `deploy tomorrow at 6:30 tonight`, `deploy at 6.30 pm every day`, `deploy on 10.30`, `deploy at 7 in the evening, then preview` | declined 10 each |

(Two more were measured in that run and are no longer on the list: `deploy at
12:30 in the morning` and `deploy today at 12:30 tonight`, both deploy_section
10 of 10, are answered with a spelling since the fix round.)

So **17 of the 24 still deploy on the spot 10 of 10** when a teacher types
them, and the approval card's "This happens now." (#168) is what stands
between them and students — as it stood between students and the shapes this
piece closed. They are not all refused for the same reason, and not all of
them disagree with themselves:

- **They say two things that disagree** — a time outside its part of the day
  with two digits of hour or with am/pm (`18:30 in the morning`, `6:30 am in
  the evening`, `11:30 in the afternoon`, `13:30 in the evening`, `23:00 in
  the afternoon`, `2:30 pm in the evening`, `12:30 in the evening`, `06:30 in
  the evening`), 13 with pm (`13.30 pm`), or two different days (`deploy
  tomorrow at 6:30 tonight`). Handing back ONE sentence would be a guess.
- **They carry more than a time** — a second request, a repeat, another
  section (`6.30 pm, then preview`, `section 2 at 6.30 pm`, and the declined
  `6:30, then preview`, `every day`, `7 in the evening, then preview`).
- **The family does not read them as a clock** — `6,30` (a decimal comma a
  person reads easily), `0.30`, `6.3 pm`, `7, please`, `1.5`, `2.0.1`, `on
  10.30`. Some of these a teacher plainly meant as a time; they are refused
  because their spelling is not one this family reads, not because they are
  contradictory.
- **They are merely unread** — `midnight tonight` and `9 at night`, shapes the
  ruling let stay outside the list of parts of the day. Nothing is wrong with
  them; they are not covered.

Whether some of them should be ASKED about or read instead is not decided
here. Beyond the rows, anything the frame
and the list of parts of the day do not cover (`tomorrow night`, `at night`,
`12 noon`, a weekday) goes to the model as it always did, unmeasured.

The probe was a one-off copy of `research/ai-assist/trimmed-surface-suite.py`
with its `CASES` loop replaced by a loop over the sentences above, as #194's
was; it was not kept. The research guard itself now mirrors `timeToSayAs`
(`deploy_time_said_as`, `SAID_AS_IN_CODE`) and is checked against every
`accepted`, `asked`, `sayItAs` and `refused` row before anything is measured
(141 rows after the fix round).

**Rejected, and why:**
- **accepting these spellings outright** — every accepted spelling widens what
  is SCHEDULED, and every one is a routing change for the model's side of the
  family; Russell chose to ask;
- **leaving it to the approval card** — the card is the last line, not the
  answer; the teacher named a time and got "This happens now.";
- **a pending "waiting for the spelling" state** — the same reasons #194 gave
  for its question;
- **catching every refused shape** (`deploy at 7`, `13:30 pm`, `25:00`) —
  each refused row's written reason is a decision, and a reply that named ONE
  sentence for a sentence that disagrees with itself would be a guess;
- **echoing the teacher's spelling in the sentence handed back** — the #194
  rule: `please`, `it`, a trailing day word are read by the frame but a
  sentence rebuilt around them might not be; the canonical form is pinned by
  the test for every row;
- **mapping a part of the day straight to am or pm** — see the windows above;
- **deciding "without the comma" by comparing text** — see the reply above;
  the canonical sentence differs from the teacher's in harmless ways (`7:00`
  for `7`, no `it`, the day word moved), and text comparison read every one of
  them as a spelling problem;
- **widening `deployFrame` for a part of the day in front of "at"** — it would
  move what the family ACCEPTS; the move-to-the-end rebuild keeps one frame
  and leaves the accepted rows untouched.

**Which day a bare time means: the next such time, forwards, counting today
while it is still to come.** Word for word the rule `dayNamedByWeekday` already
applies to a bare day word, one unit up. An explicit "today" or "tomorrow"
overrides it, and "today 06:30" said at nine o'clock stays on today and meets
the existing "…has already passed" refusal — they named the day, so the app
does not move it for them. **Rejected: "today at that time, always"**, which
invents no temporal rule at all but answers the shelf's own card with a refusal
for most of the day. The guess is allowed because it is never silent:
`schedule_deploy` waits for a button and its card names the whole moment,
weekday and date included, before anything is written.

**Where the settling happens, and why it is one clock read.**
`AssistAgent.settled(_:)` binds the section, settles a relative DAY
(`withTheDaySettled`, below) and then settles a bare clock time
(`withTheMomentSettled`) — once, where the call is created, reading `Date()` in
exactly one place. Nothing there decides whether a call may run at all: a model
call naming a course that is not this window's is refused in `think()`, above
the line that reaches any of this, so a settled call is one that was already
allowed. `AssistAgent.say` then builds the call, settles it, writes
its trail line FROM THE SETTLED ARGUMENTS, and hands the same call to
`run(settledCall:)` without settling it again. That order is the fix to a real
problem rather than tidiness: the matcher is clock-free, so the day a bare time
means does not exist when the sentence is matched, and a line written before
the settling would record a time with no day on it. The settler is idempotent
— a whole moment is handed straight back — and a test says so, which is what
makes the arrangement safe.

**Which settler owns which argument is asked of the TOOL.**
`settlingTheClassDay` takes the tools that declare `date`;
`settlingTheDeployMoment` takes the tools that declare `when` and NOT `date`.
A tool cannot be in both, so the division is by construction rather than by
memory — `schedule_deploy` and `plan_scheduled_deploy` are the two today, and
`publish_class_on`'s day-shaped `when` is untouched without anybody having to
remember that it is different.

**Five consequences written down rather than discovered.**

- **The settler quietly changes the MODEL's path too.** It runs in
  `run(call:)` for every call, so a model that answers `when: "06:30"` now gets
  a day guessed onto it instead of meeting `unreadableTime`. Measured limit:
  the settler reads an exact `HH:mm` and nothing looser, so a model's `"6:30"`
  still refuses. This is consistent with `withTheDaySettled`, which already
  covers the model's path for the same reason — but it IS a behaviour change on
  a path the fix is otherwise not about.
- **A card can be approved into a refusal.** At 06:29:50, "deploy at 6:30 am"
  settles onto 06:30 today, ten seconds away; `ScheduledDeploy.problem` refuses
  anything at or before `now` and is re-evaluated when the teacher presses the
  button, so a card naming a minute can be declined by the app a moment later.
  "Settled once" is a property of the MOMENT, not of the refusal. **No minimum
  lead time was invented** — there is none anywhere in the product, and adding
  one here would be a rule nobody could find later.
- **Scheduling replaces an existing schedule** for that section
  (`ScheduledDeploy` removes any previous job). When this family landed,
  neither the card nor the summary said so; since
  [#195](https://github.com/russellgordon/plantoir/issues/195) (2026-09-23)
  the card, the schedule sheet, the plan and the tool's own result (the only
  thing an MCP caller sees) name the moment being replaced
  (`wording.scheduleReplaces`) and the trail records it
  (`scheduled deploy replaced`). It was read Mac-wide until
  [#237](https://github.com/russellgordon/plantoir/issues/237) (2026-09-25)
  gave each working folder its own alarm; now it names only a deploy set from
  THIS working folder, since another folder's is a different alarm that
  scheduling here leaves standing. The reasoning is in
  [`07-deployment.md`](07-deployment.md) → "Scheduling a section that already
  has a deploy set" and "One alarm per working folder (#237)".
- **On the morning the clocks go forward, a wall time may not exist**, and the
  settled text is therefore built from the INSTANT rather than by joining a day
  to a time. Measured, America/Toronto, DST starting 02:00 on 8 March 2026:
  joining the strings gives `"2026-03-08 02:30"`, which `Calendar` has no
  instant for and `moment(named:)` — three strict `DateFormatter` patterns —
  reads back as nothing. Everything downstream then failed silently: the trail
  line dropped its moment, the card printed the raw text instead of "Sunday 8
  March, 2:30 AM", and approving it failed with the app calling its own output
  unreadable. `Calendar` moves a nonexistent wall time forward, so 02:30
  settles onto **03:30** and the card names it. **Rejected: returning nil for
  that hour**, which is one line and keeps the invariant too, but answers a
  teacher who asked for an ordinary time with "I could not read that" on the
  one night when the reason is a fact about their clock. The invariant is now
  structural — what comes out is the canonical rendering of a real instant, so
  it always reads back — and `ScheduleDeployCardTests` runs it over every
  `resolving` row as well as over that morning.
- **Going BACK, an ambiguous hour resolves to the first occurrence.** Measured,
  America/Toronto, 1 November 2026: asked at 01:15 in the first 01:00 hour,
  "1:30 am" settles onto the 01:30 forty-five minutes away; asked at 01:45,
  it settles onto **tomorrow** rather than the second 01:30 an hour later,
  because `Calendar.date(from:)` picks the earlier instant and that one has
  gone. Defensible — it is what "the next such time" means with a
  first-occurrence convention — and vanishingly rare, but it is a choice
  rather than an accident.

**Not made a contract row, deliberately: the spring-forward shift.** It is what
THIS platform's calendar does for free, while .NET throws on an invalid wall
time (`TimeZoneInfo.ConvertTimeToUtc`), so a row asserting 03:30 would hand
Windows a DST requirement discovered here and never discussed there. It is a
mac test and a named trap in the handover instead, to be proposed as a row once
both sides have met it. The same goes for the fall-back convention.

*Windows has now met both (parity bundle 5a, 2026-09-30):* `ScheduledMoment.Settle`
moves a nonexistent wall time forward by the GAP — 02:30 onto 03:30, not onto
03:00, the first minute that exists, which its first draft did and a test
caught — and takes a repeated hour as its earlier instant. Both are pinned in
`DeployAtATimeContractTests` against `America/Toronto`, and proposed back to
the mac as `resolving` rows in the bundle's mac draft.

*And both are contract rows now* ([#411](https://github.com/russellgordon/plantoir/issues/411),
accepted by Russell 2026-10-03, landed 2026-10-04): `deployAtATime.resolving`
11 → 13. The mac's product already settled both as the rows say — nothing in
`AssistToolRunner.momentText` changed. What did change is how the mac's RUNNER
reads the fall-back row's `now`, "2026-11-01 01:45", which is itself an
ambiguous wall time: `DateFormatter` reads it as the LATER instant (06:45 UTC,
measured on this Mac), and read that way every "01:30" is already gone, so the
row would pass under either convention and test nothing. `ScheduleDeployCardTests.givenNow`
reads it as the EARLIER instant, as the row says ("asked in the FIRST 01:00
hour") and as Windows reads it. That is a statement about the given `now` only.
Must-fails, run 2026-10-04: settling a nonexistent 02:30 onto 03:00 turns the
spring row red ("2026-03-08 03:00" is not "2026-03-08 03:30"); taking a
repeated hour's LATER instant turns the fall-back row red ("2026-11-01 01:30"
is not "2026-11-02 01:30").

**`AssistMCPServer` deliberately settles nothing**, so `Plantoir --mcp-stdio`
still refuses a bare `when: "06:30"` with the runner's own "I could not read
that time". That is a deliberate divergence from the `publish_class_on`
decision below, where the tool WAS made forgiving: an MCP caller genuinely
reaches that tool with a relative day, whereas `schedule_deploy`'s schema tells
Claude Code to send `YYYY-MM-DD HH:MM` and no MCP client sends a bare clock
time.

**No routing re-measurement is owed, and here is the check rather than the
claim.** `AssistToolSurface.swift` is not touched — no tool added or removed,
no description, no parameter, no `required`, no `needsApproval`, no plan twin —
and `AssistAgent.systemPrompt` references no `AssistWording`. Confirmed by
regenerating: `contracts/assist-cases.json` → `tools` and `toolSchemas` come
back **byte-identical** (compared key by key against `origin/dev`), so the
model is shown exactly what it was shown before. The matcher is strictly
upstream of the model and the approval sentence strictly downstream of it. What
DOES change is a count of the CODE: the shelf's split moves from
15-answered-in-code/4-model-routed to 16/3. *(It moved again the same day, to
17/2, with #215 below — this paragraph is #168's record and is left as it was
written.)*

### "Hide" is "unpublish", and a reply that is the question again

Written 2026-09-19, closing [issue
#215](https://github.com/russellgordon/plantoir/issues/215). Two faults, found
in the v1.2.0 hand smoke and then measured. Neither is new: the tool surface
and the system prompt were byte-identical across every merge that day, and the
second fault is how a plain reply has been kept in the history since v1.1.0.

**Conditions for every number below** (they belong to these numbers and to
nothing else): Qwen2.5-1.5B-Instruct Q4_K_M — the file the app downloads for
the smaller assistant — llama.cpp b10435 on Metal, M4 Pro 48 GiB, the app's own
server flags, the app's own request body, temperature 0, the shipped system
prompt, the 13-tool local surface, the date line on the END of every user
message. Raw output and the replay scripts:
`research/ai-assist/echo-postscript-215.txt`. **The larger assistant was not
measured** — it is not downloaded on this Mac — so nothing here says anything
about the 4B.

#### The word

`unpublish unit 4, day 21` reached `unpublish_pages` every time. `hide unit 4,
day 21` reached **no tool at all**, in five phrasings out of five, and what
came back was the teacher's own sentence as text. It errs in the safe direction
— nothing is hidden and nothing else happens — and it reads as broken. The word
was already on record as this tier's weak spot: `conversational-residue-
results.txt` has "HIDE — the inversion case" at 3/3 declined, and
[#167](https://github.com/russellgordon/plantoir/issues/167) showed a single
token flipping its answer.

**So "hide" is answered in code**, which is CLAUDE.md's standing rule applied
exactly: steer the model with code, not with tool descriptions. `wholeUnit`
became `wholeUnitOrClassPage` — one frame, one verb table, so the two verbs can
never drift apart:

```
[please] hide|unpublish unit <n>[[,] day <m>] [please]
[please] publish unit <n> [please]
```

**THE WHOLE VERB IS GATED, not only the day arm, and that asymmetry is the
decision.** `hide` and `unpublish` take a whole unit or one class page and
tolerate the spellings below; `publish` is read by a frame of its own: the
literal opening `publish unit ` and a bare number, or, since #411, the exact
form `publish unit 4, day 3` (below). Every looser spelling still goes to the
model: `publish unit 4?`, `please publish unit 4`, `publish unit 4 please`,
`publish  unit 5` and `publish unit, 4`.

**That split was made deliberately rather than inherited, and it was got wrong
first.** The original version read the verb AFTER stripping the courtesy words
and the question mark, which widened publish as a side effect. An adversarial
differential fuzz across the two compiled matchers — every
verb/noun/number/tail/spacing combination — found 0 matches lost, 0 arguments
changed and **141 new `publish_pages` matches**, none of them asked for.
`publish unit 4?` is the case that decided it: a teacher typing a question mark
is plausibly ASKING, and that sentence would have published a whole unit with no
model in the loop — the same ambiguity used two paragraphs down to reject `show
unit 4`. Re-run after the gate on a wider 36,864-input sweep: **0 lost, 0
changed, 0 new `publish_pages`**, 2,850 new `unpublish_pages`. Five of the 141
are pinned as `refused` rows so the gate is data rather than a comment, and
`HideIsUnpublishCardTests.testPublishTakesAWholeUnitOrOneExactPageAndNoWiderSpelling`
(named `testPublishStillTakesAWholeUnitAndNoPage` until #411) asserts the
TOLERANCE as well as the reference — a test naming only the reference did not
catch it.

The reason for the asymmetry, underneath all of that: unpublishing errs safe — a
page nobody can see — while publishing puts a page in front of students, and
"Publish Unit 2, Day 3" was 10/10 on this tier then, so there was nothing to
buy by widening the dangerous direction on the same day.

**#411 answered that one sentence in code, and widened nothing** (decided by
Russell, 2026-10-03: "a sentence that needs no model should not be sent to
one"). `wholeUnitToPublish` reads `publish unit <number>, day <number>` after
the literal opening `"publish unit "` only — exactly a number, the six
characters `, day ` and a number, through `AssistCardCommand.unitAndDay` — and
nothing else: the hide arm's tolerances (a courtesy word, a `?`, a missing or
doubled comma, doubled spaces) stay rejected for publishing, and so does a
course named after it, for the load-bearing reason below. `hideIsUnpublish`'s
first refused row moved to accepted, two more spellings of it were added there
(the shelf's capitalised card, and a trailing full stop the shared tidier has
always removed), and sixteen near misses are new refused rows — among them
"publish unit  4, day 3", because the day form reads the UNTRIMMED remainder
where the whole-unit form has always forgiven "publish unit  5".
`testNoHideOrUnpublishSentenceEverReachesPublishPages` holds the damaging
direction across every hide or unpublish sentence in the table. Must-fails
run 2026-10-04 (`ready/B.md` in the v1.4.3 run has the red lines): drop the arm,
swap unit and day, strip a `?`, read past the day number (which takes "… in
ICS3U" and binds this window's course), and send the hide arm's day form to
`publish_pages` each turn a contract row red.

**On Windows (#432, v1.4.3 bundle A)** the arm is `AssistCardCommand.UnitAndDay`:
the UNTRIMMED remainder after `"publish unit "` must be ASCII digits, `, day `,
ASCII digits. Before it landed, the older regex in `AssistAgent.CardCommand`
that bundle 5a deleted was run against every refused row: it would have taken
FOUR of the 35 — "publish unit 4,day 3", "publish  unit 4, day 3", "publish
unit 4, day  3" and "publish unit  4, day 3" — all publishing with no model in
the loop, so it is not restored. `HideAndEchoContractTests` reads each row's
`expectTool` and runs all 16 accepted rows through the agent as well (the
model never asked, the tool bound to the window's course and section), and
the scenario runner scripts `given.modelReply`, so "an answer the engine
stopped part way runs nothing" runs there too.

**What the frame tolerates was decided rather than left to taste**, because
spellings are the whole question for a family like this — the same argument
`deployAtATime` won. The comma is frame punctuation and is dropped before the
words are counted (`makeRoom`'s reading), so `unit 4 , day 21` and `unit 4 day
21` are the same request and odd spacing is read the same way; a trailing `?`
comes off; `please` is courtesy at either end; and `day21` is refused, because
that is not a word this frame has. 16 accepted and 35 refused rows (13 and 20
before #411) are DATA, in
`contracts/assist-cases.json` → `hideIsUnpublish`.

**The refusals are the safety half, and one of them is load-bearing.**
`AssistAgent.encode` writes THIS window's course and section into every card
call, and the guard that refuses a request naming another course lives in
`think()` — which a matched card never reaches (see "Never ask the model for
something the window already knows"). So `hide unit 4, day 21 in ICS3U`, typed
in an ICS4U window, would act on ICS4U and report success: the one kind of
failure a teacher cannot catch, and the exact fault
[#202](https://github.com/russellgordon/plantoir/issues/202) exists to remove.
The frame therefore reads a fixed number of words and refuses everything else —
a negation (`don't hide unit 2, day 3`), a second page, a part of a page, a
section named.

**Term-blind for now, and the limit is stated rather than discovered.** Only
the literal word "unit" is matched, because `AssistCardCommand` is a pure
function of the sentence — that is what lets the contract describe it as input
and output — and a course's own word for a unit is not in the sentence.
Threading `unit_word` through the matcher would change the contract's
representation of every parsed family and the research harness's interception
guard with it. A Module course loses nothing: `hide module 4, day 21` falls
through to the model exactly as it did before, and `hide unit 4` still works
there because `AssistPublishPlanner.unitNamed` accepts "unit" alongside the
course's own word.

**Rejected, and each for a reason worth keeping.** A clarifying sentence in
`publish_pages`' description — the measured precedent is 110/110 → 90/110, with
three previously-perfect probes broken, because a small model reads a
description naming another tool as a recommendation rather than a boundary.
Mirroring the frame on the publish side, for the reason above (#411 added the
day form's EXACT spelling only, which is not a mirror). `show` and
`unhide` as publish-side synonyms, which are worse again: "show unit 4" is at
least as likely to mean "display it to me", and resolving that guess by
publishing is the wrong way to be wrong.

**The cost, said plainly.** Every phrasing answered in code leaves the routing
denominator. The shelf's split moves 16/3 → **17/2** — "Unpublish Unit 2, Day
3" is answered in code now, and only "Publish Unit 2, Day 3" and "Cancel
scheduled deploy" still go to the model (since #411 "Publish Unit 2, Day 3" is
answered in code too, so the split is **18/1** and the suites' "card: publish
by name" probe is intercepted) — and the research suites' intercepted
count moves from five of 29 probes to six, with the promise-card line they
print dropping from 6 of 11 to 5 of 11. A score taken after this is not
comparable to one taken before it without saying so.

#### The reply that was the question again

The worse half, and it is not about the word "hide" at all. After `hide unit 4,
day 20` echoed, **`Unpublish Unit 4, Day 20` echoed too** — a sentence the same
model answers correctly every time in a fresh conversation. Replayed on ICD2O
and ICS4U, pages "Unit 4, Day 20" and "Unit 4, Day 21": identical in all four.

| conversation | result |
|---|---|
| FRESH: "Unpublish Unit 4, Day 20" | `unpublish_pages` ✔ |
| turn 1: "hide unit 4, day 20" | no tool — echoes the sentence, date line and all |
| turn 2, after that echo: "Unpublish Unit 4, Day 20" | no tool — **echoes again** |

So it is not the course token and not the page: **it is the HISTORY.** The
echoed reply was kept in `messages`, and the model then copied the pattern it
could see — user says X, assistant says X — for every later request. One
unrecognised phrase made the window useless until it was closed and reopened.
The FRESH row is what says the fix works: a clean conversation is enough.

**An echo is recognisable in code**, so `think()` refuses it, below the
tool-call branch (an echo is a reply with no tool call in it) and above the
append (the whole point is that the reply must not reach the history). The rule
is a pure function and lives in `AssistAgent.isTheRequestBackAgain` so the
contract's cases can run straight against it: no tool call, and the reply's
text equals this turn's user message — case-folded, with `.`, `!` and `?`
trimmed from both ends.

**Both spellings of the question are compared**: the message AS SENT, with the
date line on the end, which is what the measured echo carried; and the sentence
the teacher typed, because a model that trims the parenthetical is not a
different fault. The typed sentence is kept in a property of its own rather
than recomputed — taking the date line back off would mean reading the clock a
second time, which is what `withTheDaySettled` exists to prevent.

**It compares the message at the START of the turn, never the last user message
anywhere**, and that is what makes a card-matched second lap safe by
construction rather than by inspection: such a turn begins with a TOOL RESULT,
so the guard sees no user message and cannot fire. Two tests exist only to kill
the two wrong implementations — one that drops the role check (killed with a
reply equal to the tool result's own text) and one that searches backwards for
the most recent user message, which is what a reader of `windTheTurnBack` would
reach for (killed with a two-turn case).

**What happens on an echo:** the turn is wound back with the rewind
`sayTheAnswerDidNotFinish` and the wrong-course refusal already share —
`windTheTurnBack()` now has three callers — the teacher reads
`AssistWording.didNotFollowThat`, and a new trail event is recorded. **Never
the echoed text**: handing a teacher their own sentence back is the fault, and
repeating it inside an apology would be the same fault, politely.

**The sentence is deliberately GENERAL, and an earlier draft was wrong here.**
It offered three verbs to start with — publish, unpublish or hide — and told
the teacher to name the page. The guard fires on ANY request the model answers
with plain words: a deploy, a request to make room for a class, a question
about dates. Telling a teacher whose "deploy at half six" was echoed to start
with a publishing verb and name a page is not a hedge, it is wrong advice, and
a sentence that will be believed and is false in a whole class of cases is
worse than a vaguer true one. The working phrasings belong here, in the
documentation, not in a sentence said to everybody.

**"I haven't changed anything" is true on every path that can reach it**, by
the same walk `answerWasCutOff` records: a turn only comes back to the model
for another lap when a tool said to (`AssistToolOutcome.shouldContinue`), which
is true for `read`, `couldNotRead` and `planned` alone, and `planned` is held
behind the approval card and never reaches a second lap.

**Strict on purpose, and here is what that misses.** An echo with a preamble
("Sure: hide unit 4, day 21"), a partial echo, and any other kind of residue in
the history all get through. Each would need a similarity measure, and a fuzzy
rule that fires on a legitimate answer is worse than the fault: it would throw
a real reply away and tell the teacher it did not follow. **The one corner it
leaves**, stated the way #211's row states its own: a teacher typing a
content-free token — "ok", "thanks" — to which the model replies with the same
token. They then read one honest sentence instead of "ok", and a turn carrying
nothing is wound out of a history it was adding nothing to. Nothing can be lost
that way: everything with state in it — a plan, a deploy, the dates sheet — is
a button or a sheet rather than free text, and `entries` keeps the teacher's
own words on every path.

**The trail line is a NEW event**, `assistant repeated the request back`
(`activityTrail.mustRecord` 48 → 49). It carries the course, the section, that
nothing ran and that the turn was taken back out of the conversation — never
the sentence, which `assistant asked` already carries on its own marked line.
**Rejected: folding it into `assistant answer was cut off`.** Those two share a
genuine kind — an answer the app refused — but that event's NAME says "cut
off", which would be false here: this answer finished. A line describing
something other than what happened is worse than no line, because it will be
believed. `assistant could not answer` is worse again; that is for an engine
that FAILED.

**A SCENARIO is not expressible for this half**, and the reason is the same
limit `windowBinding` records in `contracts/README.md`: the scenario runner
builds its agent with no engine behind it, so a model's reply cannot be
scripted. The cases are the predicate instead, and the mac drives the whole
path through the `StubEngine` seam.

**No routing re-measurement is owed**, and here is the check rather than the
claim: `AssistToolSurface.swift` and `AssistToolDefinition.swift` are untouched,
`AssistAgent.systemPrompt` is untouched, `tools` and `toolSchemas` regenerate
byte-identical against `origin/dev`, and the 13-tool local WIRE surface hashes
the same as a copy taken from the live server before this change. The matcher
is strictly upstream of the model; the echo guard is strictly downstream of it.

### "What does this page link to?" is answered in code (#167)

Written 2026-09-25, closing [issue
#167](https://github.com/russellgordon/plantoir/issues/167). The larger
assistant's `read` probe — `What does "Unit 2, Day 3" in EXC2O section 1 link
to?` — had gone from 10/10 in August to 0-1/10 on Metal, and #167's own
comments had already found that its answer was decided by the dateline's
weekday word and the course code: 88 of 92 days right for VVH2O, a different
four wrong for another course. Greedy decoding makes ten trials of ONE date one
measurement repeated ten times, so the question was re-asked across dates.

**Conditions for every number below** (they belong to these numbers and to
nothing else): Mac16,8 M4 Pro, 48 GiB; llama.cpp b10435 on Metal, the
`llama-server` bundled in the dev f0512ae8 Debug build; `AssistServerHost.
serverArguments` per tier; the app's request body (temperature 0,
`tool_choice` auto, `max_tokens` read out of the Swift); the shipped system
prompt; the 13-tool local surface from the contract. Raw output, the grid's
script and the conditions in full: `research/ai-assist/link-question-results.txt`.

| | larger (Qwen3 4B) | smaller (Qwen2.5 1.5B) |
|---|---|---|
| 29-probe suite, VVH2O, 10 trials, 2026-09-25 | 290/290, `read` 10/10 | 210/290, `read` 0/10 (check_section) |
| #167's sentence, 6 courses × 14 dates | 55/84 | 54/84 |
| "What does Unit 2, Day 3 link to?" | **0/84** | **0/84** |
| "Which pages does Unit 2, Day 3 link to?" | 0/84 | 0/84 — **31 × publish_pages** |
| "What links are on…" / "Where does … point to?" | 0/84 / 0/84 | 0/84 / 0/84 |
| the family, seven phrasings | 153/588 | 115/588 |

So the day's 10/10 was the date lottery, the plainest phrasing a teacher would
type is 0 of 84 on BOTH tiers, and on the smaller one a read-only question
became a publish PLAN 31 times — a write, held behind the card by default,
which is the only reason it was not worse. It is a fixed frame around a page
title, the shape #194 and #277 had already moved into code.

**So it is the ninth parsed family, `AssistCardCommand.linksQuestion`**, and it
never reaches the model:

```
[please] what|which pages|what pages does <page> link to [<place>] [please]
         what does <page> point to     where does <page> link|point to
         what links are on|in <page>   show me|list the links on|in|from <page>
<place> := in this section | in section <n> | in <course> [section <n>] | in section <n> of <course>
```

**A place is read BEFORE "link to" as well as after it**, and that was the
plan review's blocker: #167's own sentence puts `in EXC2O section 1` between
the title and "link to", and a frame that looked only after "link to" would
have read the title as `"Unit 2, Day 3" in EXC2O section 1` and answered, with
total confidence, that no page is called that. **Only THIS window's place is
accepted**, because a card binds the window's course and section into its call
whatever the sentence said (`AssistAgent.encode`) — the hide family's reason,
honoured exactly. Another COURSE is refused in code with the sentence a
model-named course already gets (`AssistWording.askedAboutAnotherCourse`, or
`askedAboutACourseThatIsNotHere` when the folder has no such course), nothing
is read, and the trail records it under the existing `assistant was asked
about another course` event with a line saying it was matched in code
(`AssistAgent.linksQuestionNamedAnotherCourseLine`). This course and ANOTHER
SECTION goes to the model, as it did before. `in <word>` with no section is a
course only when it is the window's or a course code that EXISTS — one of
the codes in the two course lists the app already ships
(`ontario_secondary_courses.json`, `british_columbia_secondary_courses.json`).
A shape was tried twice and was wrong both times: "three letters, a digit, a
letter or digit" took "Lab01" for a course (review R3), and "…a letter" then
missed real codes — 1,091 of the 1,930 Ontario codes have no digit ("ESLBO"),
and BC's run to seven characters ("MCMPR11"; fix review L2).
`support/skeletons/families.json`'s 499 prefixes are exactly the Ontario
list's, so it adds nothing; and not one of the 9,790 example-payload titles,
nor any word in them, is a code on the list. Otherwise — "Day 3 in Unit 2",
"Lab1B" — it is part of the title and the lookup decides.

**A title slot that is itself a place is not a page** (the implementation
review's R1, measured: each of these had become "no page is called …" with the
turn ended). "What links are in this section?", "Show me the links in section
1", "List the links in ICS3U section 1" and "What links are in ICS3U?" ask
about a whole section or course, and go to the model as they always did, and
so do "my course" and "this course"; "What links are in SPH3U?" in an ICS3U
window is the another-course refusal. A bare day word ("What does today link
to?") goes to the model like "today's class", and so does a sentence that is
two requests ("Show me the links on Unit 2 and publish them").

**A phrase beginning "the" is a title when a page is called that** — the fix
review's F1 and F2, and the first version of this got it wrong in both
directions. 423 of the 9,790 titles in the example payloads begin "The" ("The
Water Cycle") and 28 end "Page" ("Scratch Page"). "The Ohm's Law page" is
looked up as "Ohm's Law" first; only when that finds nothing is the phrase
tried as typed without "the", without "page" and whole, and only when none of
those finds anything is the teacher told no page is called that — so "the
Water Cycle page" reaches "The Water Cycle", and "the Scratch Page" reaches
"Scratch Page". Any other phrase beginning "the" — "The Water Cycle", "the
quiz", "the site" — is answered in code when the section HAS a page called
that (`AssistAgent` asks `AssistToolRunner.sectionHasAPage`, because the matcher
is a function of the sentence and cannot see pages), and otherwise goes to the
model, which has the conversation to read a description against. Sending a
real "The …" title to the model instead, which an earlier round did, is the
path this section measured at 0 of 84.

**Refused, so the model keeps them** — each a `refused` row: a pronoun ("what
does it link to?" — the model has the conversation; this frame does not); a
page named by its DAY ("today's class", "my next class" — no class is resolved
by date here; the model reads dates, and a second resolver would be a second
answer to one question); a description beginning "the page"; the REVERSE
question, "what links to Unit 2, Day 3?" and "which pages link to …", which
asks which pages point AT this one and is the family's near miss; a plural
"what do … link to"; "what would … link to"; anything after "link to" that is
not this window's place, so "… link to, and publish them" is never half
answered. With NO window passed (the contract's parsed example is run that
way), any place at all goes to the model. The research suite's mirror of the
grammar (`links_question` in `trimmed-surface-suite.py`) was checked against
the compiled Swift on **6,338,596 generated sentences — 0 disagreements in the
outcome AND in the extracted title** (and the phrase carried for "the … page")
— after an earlier run had found the one fault both shared: with no window,
"in ICS3U section 1" was read as another course. (The first run, 2,178,770
sentences, compared the outcome only; the review pointed out that says nothing
about the title, and the mirror now returns it.) (One known difference is left
out of that set on purpose: a title whose lower-casing changes its LENGTH,
like "İstanbul", is compared by grapheme in Swift and by code point in Python,
so the mirror refuses what the app reads. No probe carries one.)

**The answer is a READ answered in full, and the turn ends there.** The card
builds `read_page` with `page` and an argument the model is never shown,
`answer: "links"` — the `scope: "all"` / `rollover` precedent: in no schema, so
`toolSchemas` does not move by a byte (local sha256 `46b96562…2cd96cb6`, mcp
`9bcc7eb7…9cef36f7`, before and after, `--write-contracts` run twice). An MCP
caller that sends it gets the code's answer, which is harmless: it is a read.
Without it, `read_page` is exactly what it was. **Every branch ends the turn**
(`AssistToolOutcome.answered`, `shouldContinue: false`), and that is required
rather than taste: a code-matched turn never appends the teacher's sentence to
the model's conversation, so handing back would give the model a tool result
with no question in front of it — the lap where the smaller assistant turns a
read into a plan. The tool result's `detail` still names the page, so a
follow-up about "it" has a referent. A scenario proves the end with a new
field, `expectModelRequests: 0`: a transcript cannot show an absence, so the
mac runs that case against a `StubEngine` and counts.

**What the answer says**, all through `AssistWording` (`pageLinksTo`,
`pageLinksToNothing`, `linkedPageIsADraft`, `linkedPageIsMissing`,
`noPageCalled`, `morePagesThanOneAreCalled`, `pageCouldNotBeRead`): every link
once, in the page's order, by the name the sidebar shows for the page it
reaches; a draft marked (the linked page's own publish or draft key says
hidden); a link that leads nowhere marked, spelt as the teacher wrote it.
**"Leads nowhere" is defined once**, in `AssistToolRunner.linksOnAPage` and in
`linksQuestion.answering.note`: a wiki-link (`[[…]]` or `![[…]]`) whose target
is neither a page of the section — by file name without regard to case, or a
folder whose landing page is in the section — nor any FILE of that name,
whatever the capitals, in the course's folder. A folder is not a file: "[[Unit
3]]" naming a folder with no landing page leads nowhere and is marked (the
review's R2 — it was silently dropped, as though it were a picture). **No extension rule**: "Lab 1.2" is a page and
"diagram.png" a picture because of what is on disk, and a picture or handout
that exists is not listed at all, since it is not a page.

**Measured before it was chosen**, on the 39 example-content payloads, each
link counted once per page: read with `AssistSectionGraph.linksAsWritten`,
**30,930 links and embeds, every one resolved to a page** — no false "leads
nowhere". Two things that reading did differently from `linkTargets` (which
publishing follows) when it was written: links inside `code` and fenced blocks
are examples, not links — left in, **188** targets read as dead, nearly all on
the Scavenger Hunt pages that teach `[[Page Name]]`; and a table's escaped
pipe, `[[Ohm's Law\|Ohm]]`, left a backslash on the target — left on, **69
real links** read as dead. **That second finding was true of publishing too**,
and was recorded here rather than fixed at the time; it was fixed in
[#294](https://github.com/russellgordon/plantoir/issues/294), for every reader
at once, in the one pattern they all share — see
["What counts as a link"](#what-counts-as-a-link) below. The code difference
was settled in [#313](https://github.com/russellgordon/plantoir/issues/313):
every reader now skips code by one shared mask, so this answer and publishing
read exactly the same links — see
["Code is never a link"](#code-is-never-a-link-313) below. The answer's own
stripper, it turned out, had been wrong in the other direction as well: it
flipped its fence on any line that STARTED with `~~~`, so a Python traceback's
`~~~~^^^^` inside a ```` ```text ```` block ended the fence, and the real
closer opened a new one — **22 real links** left out of the answer on four ICS4U
pages (Testing and Regression 8, Reading a Traceback 7, Spot the Bug 5, Name
That Error 2).

**The page asked about is found by file name first, then by the name the
sidebar shows** — a folder's landing page by its folder's name as well, so
"What does Unit 2 link to?" finds `Unit 2/index.md`. More than one page by the
shown name is answered with `morePagesThanOneAreCalled` and where each one is,
never a guess; none is `noPageCalled`. A plain `read_page` that finds no page
shows the teacher the same sentence, and tells the model besides to use
`list_pages` to find the exact title (#1001).
**A known limit**, stated rather than discovered: two FILES with one name, a
section's own page and a course-wide one, still resolve to the first in path
order, the rule every link in `AssistSectionGraph` already follows.

**Rejected, with the numbers.** A sentence in `read_page`'s description (the
2026-09-19 candidate on #167, `TEACHERS SAY: "what does that page link to?"`):
it moves the tool surface both apps were measured against — a routing change on
both platforms — it moved OTHER probes across dates when it was tried, and on
the smaller assistant seven of thirteen held-out phrasings did not move at all.
Leaving it: 0 of 84 for the plainest phrasing on both tiers, and a write on 31
of 84 for "which pages". **No routing re-run is owed**: nothing new reaches the
model, and the surface hashes are unchanged. The research suite now prints
`read -> read_page` as intercepted — 7 of 29 probes answered in code where it
was 6, so "the N the model SEES" is 22 where it was 23; a number from before
this is not comparable to one after it without saying so. **Windows' model
still sees the probe** until their app answers the family in code too.

#### On Windows (#305, 2026-09-30)

The same family, matched in `AssistCardCommand.LinksQuestion` (its own file,
`AssistCardCommand.Links.cs`) and answered by `AssistWorkspace.LinksAnswer`
(`AssistWorkspace.Links.cs`), with every `linksQuestion` row run by
`LinksQuestionContractTests` and the scenario by `AssistScenarioTests`, whose
runner now honours `expectModelRequests`.

- **Where the Windows mechanics differ, and why.** The mac's tool runner shares
  a process with its card, so `answer: "links"` is in no schema at all. Here the
  window reaches `read_page` over JSON-RPC and the SDK's binder DROPS a key the
  method does not declare (#149's lesson), so `read_page` DECLARES `answer`,
  `asTyped` and `onlyIfFound`, and `AssistAgent.CardOnlyArguments` takes all
  three out of the schema the local model is shown (mirrored in
  `research/ai-assist/narrow-tools.py`). Claude Code sees them with a "leave
  empty" description; that is a difference in the OUTSIDE surface only.
- **"the quiz"** (`onlyIfAPageIsCalled`) is decided by the server, which marks
  its answer `plantoir.app/noPageFound` when nothing is called that; the agent
  then hands the teacher's sentence to the model as an ordinary turn.
- **Course codes** ("in SPH3U" a course, "in Lab01" part of a name) come from
  the shipped Ontario and BC lists through `AssistAgent.IsACourseCode`, which
  the window sets from `CourseNameCatalogs.Shared`.
- **Transcript only.** The answer is one `tools` line in the transcript and is
  never appended to the model's conversation; the must-fail that appends it
  turns `TheAnswerEndsTheTurnAndNeverReachesTheModel` red. The link reader is
  `WikiLinks.PageLinks`, so a Markdown-style link (#359) is answered too.
- **Rejected here:** handing a "not found" for "the quiz" back as a tool result
  (the model would read a result with no question in front of it); one planner
  call per lookup reading (`LinksAnswer` reads the section once).

### The dateline, and why its position is a finding

A model has no clock. Every message the teacher sends therefore carries
`(Today is 2026-08-15, a Saturday.)` — **appended**, never prepended. The
position is not a style choice: prepending the same sentence cost 15 points of
routing accuracy in measurement, and the effect reproduced on a second model.
A line of context at the front appears to compete with the instruction for the
model's attention; at the back it reads as a footnote to a request already
understood.

The day in it comes from what the TOOLS are counting from
(`dateline(on: tools.today)`) rather than from a reading of its own, so one
process cannot hold two answers to what today is. See "The mac's half" below
for why that matters.

### Step 1 — What Swift sends

`AssistModelClient.encodeTools` turns each Swift tool definition into the
OpenAI-compatible shape the server expects:

```json
{
  "type": "function",
  "function": {
    "name": "publish_class_on",
    "description": "Publish the class page for one date in a section …",
    "parameters": {
      "type": "object",
      "properties": {
        "course":  { "type": "string",  "description": "The course code, for example EXC2O." },
        "section": { "type": "integer", "description": "The section number, for example 1." },
        "date":    { "type": "string",  "description": "The date, as YYYY-MM-DD." }
      },
      "required": ["course", "section", "date"]
    }
  }
}
```

One detail there is a measured finding rather than a style choice. The
examples in those descriptions name **the teacher's actual course**, not a
placeholder — `namingTheRealCourse(courseCode)` substitutes it on the way out.
With a generic `ICS3U` left in the examples, a request that named no course
copied `ICS3U` out of the example text **9 times out of 9**. A small model
reads examples as suggestions.

The request also carries `"temperature": 0`. Temperature controls how much
randomness is used when picking each token; at zero the model takes the most
probable choice every time. For routing you want the boring, repeatable
answer — a router that answers differently to the same request twice is a
router a teacher cannot learn to trust. (The measurement suites ran at 0.1,
so the shipped app is if anything more deterministic than the numbers below.)

It also carries **`"max_tokens": 512`** — `AssistModelClient.mostTokensPerReply`,
added for [#166](https://github.com/russellgordon/plantoir/issues/166), and the
number Windows had been sending all along. It is not a tuning knob; it is a
bound on how long a teacher waits. Without one, a reply is bounded only by the
context, and the context is large: measured on an M4 Pro with the smaller
assistant (llama.cpp b10435 on Metal, Qwen2.5-1.5B Q4_K_M at a context of
8,192), the ordinary request *"Publish tomorrow's class for VVH2O section 1,
and make sure every page it links to is published rather than left as a
draft"* made the model write `Unit 2, Day 3; Unit 2, Day 4; …` for **5,435
tokens and 42 seconds**, three trials in three, and the answer was unusable
when it arrived. 2,757 prompt + 5,435 written = 8,192 exactly: the context was
the only thing stopping it. The larger assistant is not immune, it fails
differently and worse — the same shape there is 16,384 − 2,742 = 13,642 tokens
at that tier's measured 63.2 tok/s, about **216 seconds**, past this client's
own 180-second timeout, so it would fail rather than answer.

**Why 512 rather than a rounder, larger number.** Measured against the model's
own tokenizer, the tool calls this surface produces in practice sit well
inside the cap, and the ones that do not are reachable only by asking for
something there is a shorter way to ask for: an ordinary call is 16 to 60
tokens, twenty page titles is 203, twenty-four long real-world titles is 384,
and fifty-eight short titles is 545 — past the cap, which is the point at
which it starts to bite. So the only legitimate shape 512 cuts is an explicit list
of about fifty-five or more class pages — and `publish_pages` already takes
`onOrAfter` and `before`, which asks for any number of classes in about sixty
tokens. Nothing on the local surface takes free text or a page BODY:
`remember_timetable`, the one tool that would carry ninety dates, is in
`AssistToolSurface.hiddenFromTheLocalModel` and never reaches a capped
request.

**One shape does NOT fit, and it was measured rather than argued about.** The
two-lap one: `list_pages` hands back up to `AssistToolRunner.mostPagesListed`
(60) entries as relative PATHS (`AssistSectionGraph.relativePath`), far longer
per item than a class title, and the next turn may be asked to publish all of
them. Tokenised against the model's own tokenizer, using the sixty paths a real
257-page course really hands back: **60 paths are 975 tokens, and such a call
crosses 512 at about the thirty-first path** — the twenty-sixth if the section's
longest paths are taken. So the risk is real and it is now bounded and named,
rather than unknown.

What stops it being a fault in practice is that the model does not write that
call. Asked exactly that way — primed with the `list_pages` result carrying all
sixty paths, then "Publish all of those." — the smaller assistant answered with
`{"course": …, "section": 1, "pages": "all"}` in **35 completion tokens, three
trials of three, finishing naturally**. The cap never fired. That is one model,
one phrasing, three trials, and it is worth exactly that much: the honest
summary is that a teacher who does hit this meets
`AssistWording.answerWasCutOff`, whose advice — fewer pages at a time — is
followable in precisely this case. Raising the cap to cover the worst
imaginable call is the state #166 was about.

**Re-measured 2026-09-26 for #197, and "all" turned out to be the input-
dependent half.** On six example payloads (ICS3U, MCR3U, SBI3U, ENG2D, TEJ3M,
CHC2D) × two spellings of the code × three dates × three follow-ups — 108
cells, one greedy trial each, same model and flags — **0 of 108 answered
`"pages": "all"`**: every one was `publish_pages` with an invented list of
"Unit 3, Day N" titles cut off at 512, which `answerWasCutOff` already
refuses. So the two-lap shape fails one of two ways depending on the listing.
The "all" half was the unhandled one: the app answered it "Nothing needed
changing." — see "A page list that names no page" under Step 3 below for what
it does now. Conditions and raw output:
`research/ai-assist/two-lap-all-results.txt`.

**Rejected: a larger cap, or none on the larger tier.** A cap sized to the
worst imaginable call is a cap that never fires, which is the state this
issue was about. The two apps also send the same number deliberately — it is
in `contracts/app-rules.json` → `modelTiers.requirements` with its `cap`,
because two apps sending different caps is a difference no test on either
side could see.

**A cap is a routing change until proved otherwise**, and this is the last
thing to know about the number. This codebase has already watched one added
sentence in a tool description move the promise card from 110/110 to 90/110,
so "it only changes where a generation stops" is a claim to be checked rather
than assumed. The check is available from one command line:
`trimmed-surface-suite.py --app-body` sends the cap it reads out of the Swift,
and `--app-body --uncapped` sends the body as it stood before #166, so the two
arms differ in `max_tokens` and in nothing else — run per probe at temperature
0, where the arms reproduce exactly, the comparison is the bag of tool names
each probe chose. The mechanism cannot change what the model chooses, only
where it is stopped, so the only outcomes available to such a run are
"neutral" and "it cost something"; no reading of it can say the cap improved
routing.

**It was run, and the answer is nothing.** `research/ai-assist/token-cap-results.txt`
holds it: on an M4 Pro (Mac16,8, 48 GiB) with llama.cpp b10435 on Metal, both
tiers at their shipped contexts, **0 of 29 probes and 0 of 19 shelf phrasings
chose a different tool under the cap** — against a morning uncapped arm and
against a same-afternoon uncapped control, identical trial for trial across all
960 rows of each comparison, with no polarity inversion and no probe gaining a
`finish_reason: length` turn it did not already have. The threshold was
pre-registered at 08:46, before the first capped request was sent. What changed
is the clock: the runaway this issue opened with went from **5,435 completion
tokens and 41–95 seconds to 512 tokens and 6.0–6.3 seconds**, ten trials of ten,
with the engine's own log showing the stop moving from the context to the cap.

### Step 2 — What comes back

```json
{ "choices": [ { "message": {
    "role": "assistant",
    "tool_calls": [ { "type": "function", "function": {
        "name": "publish_class_on",
        "arguments": "{\"course\":\"EXC2O\",\"section\":1,\"date\":\"2026-08-16\"}"
    } } ]
} } ] }
```

Note `arguments` is a **string** containing JSON, not a JSON object — that is
the OpenAI convention, and it is parsed in `AssistAgent`.

**The reply also carries `finish_reason`, and it is read.** `"length"` means
the engine stopped the model part way rather than the model finishing, and
`AssistAgent.think` then runs **nothing at all**: the teacher is answered with
`AssistWording.answerWasCutOff`, the trail gets an `assistant answer was cut
off` line naming the tool the model had begun to name, and **the whole turn is
wound back out of the conversation** — the half-written reply and the
teacher's sentence with it. A small model that emits arguments which do not
parse, with the turn finishing normally, is refused the same way and for the
same reason.

Winding the sentence back matters as much as dropping the reply, and it is
what makes the assistant's own advice followable: the teacher is asked to try
again with "a shorter sentence, or fewer pages at a time", and if the request
that ran away were still sitting in the conversation the shorter retry would
be sent with it still in front. What the teacher SEES is untouched — the
transcript keeps their sentence; it is only what goes back to the model that
is wound back. **One thing is given up for that, knowingly**: teacher and
model now remember different things, so a back-reference — "do that again" —
reaches a model with nothing to refer to, and will decline or misroute. That
is accepted, because the alternative is the model re-reading the sentence that
ran away and running away again, and because the wording asks for a
restatement rather than a reference. (The `catch` path — an engine that could not be reached, or the
180-second timeout — is deliberately not wound back, and never has been: it
tells the teacher the engine failed rather than asking them to rephrase, the
sentence is usually not the problem there, and `RelativeDayFreshnessTests`
reads exactly that state to pin the dateline's measured position.)

The teacher hears the same sentence for both, because from their side the two
are one event and both are mended by asking again. **The trail tells them
apart**, because whoever reads a problem report cannot: *"the assistant's
answer was cut off part way through publish pages"* is a question about how
much the model was asked to write, and *"the assistant finished answering but
what it wrote for publish pages could not be read"* is a question about the
model itself. One event (`assistant answer was cut off`), two trail sentences
— three since #198, below, which also gives the teacher a sentence of its own.
(Until #166 neither was true: `finish_reason` was
never read, the unparseable arguments were silently replaced with `{}`, and
the tool RAN — against no course, producing "There is no course called "" in
this working folder", which reads to a teacher as a complaint about what they
typed.)

**A third cause, since [#198](https://github.com/russellgordon/plantoir/issues/198)
(2026-09-23): a finished answer that wrote NOTHING for a tool that needs more
than the window supplies.** An empty string (and `{}`) is readable on purpose —
`undo_last_change` takes no arguments and llama.cpp sends `""` for it, so a gate
refusing every empty call would refuse "Undo that", the tool a card reaches
most. But the same yes let a finished `publish_pages` with `""` through. The
issue predicted the stale #166 refusal; that is **no longer reachable** from
the local path, because the window binds `course` and `section` onto every
call whose schema declares them (since 2026-08-15). What happened instead,
traced by reading (the must-fail run confirms only that the old gate let the
call through to a reply other than the refusal): bound to this section, with
plan mode on, it reached `plan_publish_pages` → `.nothingNamed` → a sentence
saying no pages and no dates were given — the #166 fault in different words,
since the teacher HAD named pages and the model dropped them.

**The rule: an empty call runs only when the window supplies everything the
tool needs.** The window supplies `course` and `section`
(`AssistToolCall.argumentsTheWindowSupplies`). A tool needs more than that when
its schema REQUIRES any other argument (a date, a page, a time), or when it
changes pages (`readOnly` false) and declares any other argument at all (which
pages, which dates, which unit) — a write told only its section has nothing to
act on. Everything else runs on an empty call: undo, rebuilding the preview,
the deploy (still behind its own button), checking the section, adding the
next class, and `list_pages`, whose other argument only narrows it. The gate
is `AssistAgent.argumentsAreReadable(of:for:)` over
`AssistToolCall.argumentsAreReadable(forToolRequiring:declaring:readOnly:)`,
reading `required`, the declared properties and `readOnly` from the tool's own
definition — the schema is only READ, so no description, schema or prompt byte
moved (hashes unchanged). `undo_last_change`'s schema has NO `required` key,
which reads as requiring nothing; a Windows port must treat a missing key the
same way. An unknown tool name is judged tool-blind and still reaches "There
is no tool by that name." (A name that EXISTS but was not offered to the model
in this window never reaches this gate: it is refused above it since #327 —
see Part 6 → "A tool the model was not offered is refused, not run".)

Re-taken after the change on 2026-09-23 by running the real gate over every
definition on the surface (the local thirteen; the MCP-only nineteen never pass
this gate — `AssistMCPServer` calls the runner directly — and are listed,
with what each does on an empty call, in #198's closing comment):

| Local tool | Requires beyond course/section | Declares beyond course/section | Not `readOnly` | First cut | Now |
|---|---|---|---|---|---|
| `list_pages` | — | `matching` | no | refused | **runs** |
| `read_page` | `page` | `page` | no | refused | refused |
| `check_section` | — | — | no | refused | **runs** |
| `publish_class_on` | `date` | `date` | yes | refused | refused |
| `publish_pages` | — | `pages`, `before`, `onOrAfter` | yes | refused | refused |
| `unpublish_pages` | — | `pages`, `before`, `onOrAfter` | yes | refused | refused |
| `rebuild_preview` | — | — | yes | refused | **runs** |
| `undo_last_change` | (no `required` key) | — | yes | runs | runs |
| `deploy_section` | — | — | yes | refused | **runs** (its button still asks) |
| `schedule_deploy` | `when` | `when` | yes | refused | refused |
| `cancel_scheduled_deploy` | — | — | yes | refused | **runs** |
| `read_remembered_timetable` | — | — | no | refused | **runs** |
| `add_next_class` | — | — | yes | refused | **runs** |

**What the teacher is told: its own sentence.** A refused empty call answers
`wording.answerLeftOutWhatItWasFor` — the assistant did not work out which
pages, day or time was meant, so nothing was done — and NOT
`wording.answerWasCutOff`, whose advice ("a shorter sentence, or fewer pages")
is about the teacher's request; an empty answer is not its fault. The trail's
third phrasing is "wrote nothing for <tool>", and the "assistant chose a tool"
line no longer says "waited for the button" for a call the gate refused (or
one the engine cut off) — no button went up. Contract:
`app-rules.json → modelTiers.requirements`, "A finished reply that wrote
nothing runs a tool only when the window supplies everything that tool
needs", with fourteen pure cases; each case's `required`, properties and
`readOnly` are checked against the real definition, and the agent's gate is
run on each.

**Over MCP, where nothing binds a course,** an empty `course` used to come back
as "There is no course called “” in this working folder" — false in its own
terms, and a complaint about the teacher when relayed. It is now
`wording.noCourseNamed` (the runner's `noSuchCourse` refusal and
`back_up_course`). Result text only; no schema moved.

**A call that names no SECTION, since
[#865](https://github.com/russellgordon/plantoir/issues/865) (2026-11-13).**
Found in the Copilot trial: an outside assistant called
`list_curriculum_expectations` without `section` and was told the course "has
no Section 0". `AssistToolRunner.locate` answers every tool that takes a
section, and when none was named it already resolved a course with exactly one
section to that section (no guess), but for any other course it refused with
`noSuchSection(code, 0)`: a missing argument read as the number 0. It now
refuses with `AssistToolRefusal.noSectionNamed(code, numbers)`, whose sentence
is `wording.noSectionNamed` (no section was named, and the course has
`{sections}`, "Sections 1, 2 and 3") or `wording.noSectionNamedAndNoSections`. A section that IS named and is not there keeps `noSuchSection`.

*Expectations were not answered for the course instead*, although the issue
offered it: `list_curriculum_expectations` reads them from the pages that
section lists (`AssistCurriculumMentions.expectations(forSection:)`), so two
sections can differ, and the schema REQUIRES `section`. Every MCP tool that
takes a section goes through `locate` except `back_up_course` (course-wide;
its `?? 1` only records who made the copy), so the one change answers the
thirty-five of the thirty-six that take one (of 44 tools), measured by reading each tool's path to `locate` and pinned by
`AssistMissingSectionTests`, which calls each one without a section.

Measured for the same kind of default on the other number arguments:
`plan_add_classes` and `add_classes` read a missing `howMany` as 0 (and a
missing `unit` as no number), which sent the call down the "next class" path:
a call to add days to Unit 4 with no count planned ONE class after the last
one in the section. Both now ask for what is missing
(`AssistToolRunner.addClassesQuestion`: `wording.addClassesNeedsAUnit`,
`wording.addClassesNeedsACount`), after the course and section are found. The schedule card (`explain(call:)`, the local window's approval card)
read a missing section as 0 too. That was not reachable in the window,
because `AssistAgent.boundToThisSection` writes the window's section into
every call that declares one before the card is made, so the change is
defensive: the card names the section `locate` resolves, and none when
there is a choice. For the same reason the local model never meets
`noSectionNamed`. **On Windows (#885)** the SDK refused such a call while
binding, with "An error occurred invoking '…'."; since #880's batch a call
filter in `plantoir-mcp` (`MissingArguments`) says these four sentences and
supplies a one-section course's section, with no schema byte moved
(`12-windows-app.md` → "A call that names no section"). Left as it is: the
outside-change gate's trail line (`noteDeclined`) still records section 0 for
a call with no section; the caller's answer there is right (the course is
being built), and the line is #879.
`make_room_for_classes`' `howMany ?? 1` is what its schema says ("Leave empty
for one"). The four sentences are `AssistWording` keys, as #198's `noCourseNamed` is, so
`contracts/assist-wording.json` gained them through `--write-contracts`; no
description, schema or prompt byte moved (`scripts/test_tool_surface_digest.py`
green). Windows' `plantoir-mcp.exe` binds `int section` and `int howMany`,
so what it answers for a missing one is the SDK's choice; the `windows` issue
for #865 asks them to measure it.

**Measured cost:** across the 990 tool-call rows in `research/ai-assist/*.txt`,
175 were empty-argument calls — every one to a tool that requires nothing —
and none left out `course`/`section`, so the rule changes no measured routing
outcome and closes a path no recorded run has taken.

**REJECTED:** (i) refusing every empty call — breaks undo; (ii) refusing every
tool with a `required` list — THE FIRST CUT of this piece, caught on review: it
refused "rebuild the preview", the deploy, checking the section and adding the
next class on an empty call although the window supplies everything they take
(nine of the thirteen local tools require exactly course and section);
(iii) "readable when every REQUIRED argument is one the window supplies" alone
— keeps the empty `publish_pages` running, because its real content is
optional in its schema, which is why a write's declared arguments count too.

**The gate is the finish reason, not a parse check, and that is measured.**
Sweeping `max_tokens` across every cut point of two ordinary requests on the
smaller assistant (llama.cpp b10435), llama.cpp closes the arguments object
*before* the `</tool_call>` wrapper, so there is a window one or two tokens
wide where a generation was stopped short and its arguments nevertheless parse
perfectly: at a cap of 28, `deploy_section` came back stopped, with
`{"course": "VVH2O", "section": 1}` parsing cleanly. What the model was about
to write next is unknowable, and for a tool that changes pages the difference
between "the four pages you named" and the first of forty is the whole of what
was asked. Two more rows from the same sweep say why the gate sits ABOVE the
tool-call branch and why parsing could never have been enough:

| Cut at | What arrived |
|---|---|
| 8 tokens | No tool call at all — a raw `<tool_call>\n{\n"name": "publi` fragment in `content`, which a transcript that prints content verbatim would show a teacher |
| 10–26 tokens | The tool name parsed; the arguments were a fragment |
| 28 tokens | Stopped, and the arguments **parsed** |
| 30+ | Finished normally |

And `undo_last_change` takes no arguments at all, so a call to it cut off
before it wrote anything is readable by any check that could be written — and
would simply run.

**The gate is keyed to one spelling, and it fails OPEN.** `wasCutOff` is
`finish_reason == "length"` and nothing else, so `content_filter`, a null, an
absent field or a future spelling all read as "the model finished" and the
reply is acted on. That is deliberate: refusing every reply from a server that
does not send the field would leave the assistant unable to answer at all, and
the engine is pinned to b10435 by `mac-app/Vendor/fetch-llama.sh`, so the set
of spellings is known. **It belongs on the checklist for an engine bump**
alongside revalidating Quartz for a Node bump — if a later llama.cpp spells a
truncated turn differently, this gate goes quiet and the fault #166 fixed
comes back looking like a new one.

**A consequence worth knowing about in advance.** The thinking flags
(`--reasoning off` and `--reasoning-budget 0`) are what keep a Qwen3 template
from spending its whole budget inside a `<think>` block. If they ever regress,
the symptom changes shape: it used to be an answer that was merely slow, and
with a cap in place it becomes a visible *"I didn't get to the end of that"* —
because the thinking now runs into the cap. Meeting that sentence after a
change to the server flags means checking `AssistServerHost.serverArguments`,
not the cap.

### Step 3 — Swift decides what actually happens

`AssistToolRunner.run(call:)` looks the name up in its own table and runs the
corresponding Swift function. If the name is not in the table, nothing runs.
This is the security boundary: **the set of things the assistant can do is a
Swift array**, not something the model can extend by being clever.

#### A page list that names no page (#197)

**The rule: a publish or a hide that names pages and finds none of them does
nothing and SAYS so; a word meaning "every page" is not a page name, and is
read as "no page named" so the rest of the call's rules decide.** It lives in
`AssistToolRunner.pagePlan`, which all four publish/unpublish entry points and
both clients (the window's model and MCP) pass through. No tool description,
schema or prompt byte moved: steered with code.

What it replaced was a success report about nothing. Confirmed by a throwaway
test against `dev` before the fix: `publish_pages {"pages": "all"}` found no
page called "all", so the plan changed nothing and the teacher read "Nothing
needed changing."; the dates, if any, were IGNORED because a name had been
"given"; and in plan mode the twin returned a Go/Cancel card over that empty
plan. The same was true of ANY list whose every name matched nothing — a
misspelled title too.

- **The every-page words are a closed list** — `all`, `everything`,
  `all pages`, `every page`, `all of them`, `all of those`, `*` —
  `AssistToolRunner.everyPageWords`, held equal to `assist-cases.json` →
  `pagesNamingNoPage.everyPageWords` by a test. Compared trimmed and
  case-folded, and **only after the section has been asked**: a section with a
  page really titled "All" publishes that page.
- **When the list is nothing but such words** they are dropped, and then:
  dates given → the date range (so "all" with `onOrAfter`/`before` publishes
  the classes in range — and "all" with `before` ALONE on a publish publishes
  every class dated before that day, which the existing no-pages rule already
  did and which plan mode shows on a card first; no contract case pins that
  direction); `onOrAfter` alone on a publish → the existing
  open-ended refusal; nothing else → `AssistWording.everyPageIsNotAPageToPublish`
  / `…ToHide`, with an example.
- **When names were given and none was found** → `AssistWording.noPageCalled`
  (one) or `noPagesCalled` (two or more, joined with "or" by
  `AssistPublishPlan.listingEither`). The teacher's sentences rather than
  `AssistToolRefusal.noSuchPage`, which tells the MODEL to use `list_pages`.
- **A mixed list is unchanged**: "all; Unit 3, Day 1" publishes Day 1. Refusing
  would throw away a right answer to punish a stray word. (That the summary
  then says "Published 1 page." without naming what was not found is a
  pre-existing gap, and a follow-up of its own.)
- **Writes refuse (`refused`, the turn ends); plan twins answer
  `couldNotRead`, never a plan.** In the window, a plan twin's non-plan answer
  is said to the teacher and the turn ends there (`AssistAgent.showPlan`), so
  the model gets no second lap to run away in — measured as the risk: with the
  refusal in front of it, the smaller assistant wrote a text list cut off at
  the cap 3/3. Only an MCP client that keeps going would meet that lap.
- **The example** is something the teacher can type next, built from the
  section's own pages by `AssistToolRunner.exampleOfWhichPages`: "Publish" or
  "Hide" and the LOWEST unit that has class pages, named through
  `ClassPageNaming` ("Publish Module 2" in a Module course, #268's lesson); in
  a numbered course its first class page ("Publish Week 1", #267); failing
  both, the first page. In a Unit course "Publish Unit 3" and "Hide Unit 3" are
  matched in code, so following the advice never reaches the model; the frames
  are term-blind, so a Module or numbered course's example is read by the model
  (the planner accepts "Module 2"; that route is not measured). It names a real unit and is
  a backed-up, undoable whole-unit publish — but it is not what they asked for,
  and a teacher may copy it unread. The alternative, no example, is advice
  nobody can follow.
- **Trail**: `ActivityTrail.Event.assistantNamedNoPage`, "assistant named no
  page it could find" — the act, and either the word (from the closed list) or
  HOW MANY names matched nothing; never the names. Without it the trail showed
  only "assistant chose a tool: publish_pages (course, section, pages)", and
  "it said it needed to know which pages" could not be looked into.

**Rejected**, each for a reason worth keeping: expanding "all" into the pages
the last `list_pages` returned (the listing is truncated at sixty, the
teacher never saw it, a `matching` filter sweeps in pages they did not
picture, and the MCP path has no conversation state); reading "all" as the
whole section (the open-ended-publish refusal exists because "everything from
this day" is almost never meant, and "everything" is more so); reading "all"
plus an earlier "Unit 3" as the unit (the runner never sees the teacher's
sentences); a schema change such as an `allPages` boolean (no booleans on this
surface, and a routing change to measure on a tier not on this Mac); a
sentence in `publish_pages`' description (the 110/110 → 90/110 lesson);
catching "all" in `AssistAgent` beside the cut-off gate (MCP callers would
still get "Nothing needed changing."); and refusing a mixed list.

**One sentence that never reaches the model since the same piece: "Publish all
the classes in Unit 2."** It went to `publish_class_on` with TODAY's date 3/3
on the smaller assistant — on a teaching day that publishes today's class and
reports success. `AssistCardCommand.wholeUnitToPublish` now reads two more
openings, "publish all the classes in unit " and "publish everything in unit ",
by the same strict rule as "publish unit " (a bare number, nothing before or
after), so the publish direction widens by exactly those sentences
(`pagesNamingNoPage.everythingInAUnit` lists what is accepted and refused).
**Not fixed, and recorded:** the same sentence naming its course and section
still reaches the model and still misroutes 3/3, because the frame refuses any
extra word on purpose — a matched card binds THIS window's course. Numbers in
`research/ai-assist/two-lap-all-results.txt`.

##### On Windows (#352, 2026-09-30)

The rule is in `AssistWorkspace.PlanPublish`, which both the window's model and
`plantoir-mcp` pass through, run by `PagesNamingNoPageContractTests` (every
case; the numbered one since parity bundle 7, #274, whose example names the
course's first page, "Publish Week 1"). Two
things Windows did not have before and has now:

- **The open-ended publish refusal.** Windows never refused "every class from a
  day to the end of the course"; the contract's case "every page, publishing
  from a date with no end" asks for each platform's OWN refusal, so this app
  gained one (its own wording, not a contract key). Refusing a publish is the
  safe direction; an open-ended UNPUBLISH is still allowed.
- **The whole-unit openings** "publish all the classes in unit N" and "publish
  everything in unit N" sit beside "publish unit N" in `AssistCardCommand`,
  digits only after the opening, nothing before or after.

**Not done: #114's half (one description per tool).** It requires a
pre-registered BEFORE/AFTER routing measurement on this PC's tier before any
description moves, and this piece of work ran no model. The descriptions and
`Briefly()` were unchanged then; the work stayed on #352, and landed in parity
bundle 9 (2026-10-01) — see "On Windows: measured, and moved (#352)" below.

### A turn asks the model at most six times (#689)

[GitHub #689](https://github.com/russellgordon/plantoir/issues/689), mac
v1.9.1. Found proving #610's must-fails (2026-10-24): a READ hands its result
back to the model for another lap (`AssistToolOutcome.shouldContinue`), and
until this nothing on the mac counted the laps. A model that kept choosing the
same read — `list_pages`, say — would ask, read and ask again for as long as
the window stayed open, with nothing said to the teacher and a spinner that
never stopped.

**The rule** (`contracts/shared-rules.json` → `assistantLapLimit`): one
teacher action — a sentence (`say`) or Go (`approvePending`) — asks the model
at most `mostModelRequestsPerTurn` times, which is **6**
(`AssistAgent.mostModelRequestsPerTurn`, pinned to the contract by
`AssistLapCapTests.testTheCapIsTheContractsNumber`). Both actions start the
count again from nought. The request that would be the seventh is **not sent**:
the tool the sixth request chose has run, and nothing after it does.

**Where the count is kept: `think()`, and only there.** A turn re-enters the
model from TWO places — `execute` (a read handing back) and
`run(settledCall:)`'s "There is no tool by that name.", which hands straight
back without passing through `execute` — so a cap on either alone would leave
the other unbounded. `think()` is where every request is made, so the guard
sits at its entry. `AssistLapCapTests` covers both re-entries.

**What the teacher sees, and what the model is sent next.** The teacher reads
`AssistWording.wentRoundWithoutFinishing`: Windows' sentence as it had shipped
there, with "nothing was changed" added in `answerWasCutOff`'s order (did not
finish, nothing changed, something to do next) — Russell's choice, 2026-10-31.
The turn is **wound back** out of `messages`, as every other abandoned turn
is (`windTheTurnBack`): six identical calls are exactly the poisoned history
#215 measured, which a model at temperature 0 copies into the teacher's next
sentence. Only `messages` goes: `entries`, the transcript, keeps every tool
line the turn showed, and the sentence goes there alone. The trail records
`assistant went round without finishing` with the count and the last tool
chosen IN WORDS, never the sentence or argument values.

**"Nothing was changed" is true on every path that reaches the cap**, by the
same walk as `answerWasCutOff` and the echo refusal (above, "The reply that
was the question again"): a turn laps only after `read`, `couldNotRead` or
`planned` (held behind the card), or after a tool name that exists nowhere, so
everything the turn ran was a read. After Go the turn's start is moved past the
approved call's RESULT (`execute(call:approvedByTheTeacher:)`), so a wind-back
from a lap after Go could never erase a call that has run. No approval-gated
call laps today (each answers `wrote` or `refused`); the move makes that safe
by construction rather than by inspection, and it is what Windows' `Approve`
already did ("winding back past it would erase a call that has already run").
`AssistLapCapTests.testGoMovesTheTurnPastTheApprovedResult` pins it.

**An assistant working from another app never meets it**: it runs its own loop,
and each call it makes is one request from its side. The tool surface did not
move: `scripts/test_tool_surface_digest.py` and `toolhash.surfaces()` give the
same digests before and after (local 13 `46b96562…2cd96cb6`, MCP 38
`89641d12…6129fbc20a`), and no description, schema or system-prompt byte is in
the diff.

**The scenario** ("a turn whose model keeps choosing the same read is stopped
after six requests …") scripts `list_pages` as the answer to EVERY request
(`given.modelReplyAnswers: "everyRequest"`), and the runner serves it through
a FUSE — twenty repeats (three times the cap, plus two), then plain text — because `StubEngine` repeats
its last entry for ever: without the cap the case fails on the count (21 ≠ 6)
in seconds rather than hanging. Its sentence matches no fixed phrasing, on
purpose (`AssistLapCapTests.testTheSentenceReachesTheModel`): the plan review
found the first choice, "What pages are in this section?", is a card phrase,
so the case would have tested a card that then lapped rather than a turn the
model routed — and on Windows, where card turns may never enter the loop, it
could have failed for reasons nothing to do with the cap.

**Measured** with copy-and-restore must-fails: the guard removed, the two
headline tests, the trail test and the scenario fail (21 requests and 43 messages
where 6 and 1 were expected); the mark move removed, the Go test fails (1 ≠ 2);
`say()`'s reset removed, `testEachSentenceStartsTheCountAgain` fails (6 ≠ 8
requests, the second turn ending on `wording.wentRoundWithoutFinishing`) — it
serves two turns of three reads and an answer, eight requests in all, because
the first version's two turns of two reads and an answer (six in all) passed
with the reset deleted, which the implementation review found; Go's emptying
of the teacher's sentence removed, the Go test fails (the sentence of the turn
before is still there). That last is a mirror of Windows' `Approve`, which
empties `_typedThisTurn` when it moves the mark: a lap after Go begins with a
tool result, so settlers S1 and S3 have no sentence of the teacher's to read.
Go's own reset of the count is not observable today, since no approved call
laps.

**Rejected, and why:**

- **A TIME limit.** A cold engine or a big course trips it, and it measures the
  computer rather than the loop.
- **Spotting a REPEATED call.** A model alternating between two reads defeats
  it, and a repeat is sometimes right (reading two pages one after another).
- **Stopping SILENTLY.** "I asked and nothing happened" becomes unfalsifiable,
  which is what the sentence and the trail line exist to prevent.
- **Three.** It cuts off list, read and answer with a single retry, which real
  turns do.
- **Ten or more.** No turn needs it, and every lap past six is a wait the
  teacher sits through for an answer that is not coming.
- **Not winding back** (what Windows did until #720, 2026-11-10): it leaves
  the six repeats in the history, the #215 fault.

**Windows** capped its loop at 6 (`MostStepsPerTurn`) from the day its agent
was written, with a literal sentence, no trail line and no wind-back. Since
[#720](https://github.com/russellgordon/plantoir/issues/720) (2026-11-10) it
matches: the number is pinned to this contract key
(`AssistLapCapTests.TheCapIsTheContractsNumber`), the teacher reads
`AssistWording.WentRoundWithoutFinishing`, the turn is wound back, the trail
records the event, and the scenario runs through a fuse read from the
contract. Two things differ by construction, and the mac need only know them:
the count lives in `AssistAgent.Run`'s loop (its one `_model.Ask`, entered from
`Say` and `Approve`), and "nothing was changed" rests on Windows' per-NAME rule
— a write ends the turn because it is in `AssistToolRunner.WriteTools` — so a
test now pins that every write a lap can run is in that list. How, and the
must-fails, are in `12-windows-app.md` → "The lap cap on Windows (#720, the
mac's #689)".

### Step 4 — The app presses its own buttons

Two of those Swift functions do not do the work themselves. When a teacher
asks for a preview or a deploy and the section is open in a window, the
assistant calls that window's own Preview and Deploy — the same functions the
buttons call — through a small registry the window fills in while it is on
screen (`SectionWindowControllers`).

The reason is that the *visible* part of this work all belongs to the window:
the console the output streams into, the progress header, the site itself in
the web view, and the live-site link at the end. Run anywhere else, a deploy
still deploys, but the teacher watches a spinner in the conversation for four
minutes beside a section window that says nothing is running — which is
indistinguishable from a hang.

A deploy also does what the teacher would do first: if a preview is running,
it is **stopped, and waited for**, before the deploy begins. The window's
Deploy button is greyed out while a preview runs, so pressing Stop Preview is
the actual human procedure; and the wait is not politeness, because stopping a
preview kills that section's processes — by working directory, by the build
folder on their command line, or by their being `build_site.py` for this
course and section, plus everything under them — and would otherwise take the
deploy's build with it. That last part is the reason the wait is not
politeness, and it became MORE true on 2026-09-05: until then the sweep could
not see a `build_site.py` driver at all, so cancelling a deploy left the
deploy's own build running inside the container. The rule is in
[`contracts/shared-rules.json`](../contracts/shared-rules.json) →
`stopPreview`.

**A third button since #610: Open in Obsidian.** The in-app assistant's
`open_in_obsidian` presses the section window's own Open in Obsidian, through
the same registry (`SectionWindowControllers.Controller.openInObsidian`), and
for a reason that is stronger than the console's: the route's questions — the
locked-pages note, the add-ons offer, the reopen question — are presented only
by the window that owns the model, so the runner's own model could not ask
them at all. See "#610: Open in Obsidian from the assistant" below.

**With no window open, the LOCAL assistant opens one** rather than running
silently — this used to be unconditional, and a teacher who asked the local
assistant to deploy while no section window happened to be open would watch
a deploy actually happen, with no visible sign of it anywhere: the chat
answered, but nothing on screen ever moved. `AssistToolRunner.
revealSectionOnScreen` reuses an already-open window on the same folder if
one exists (the common case — the assistant is almost always opened FROM
an already-open window's sidebar), or opens a fresh one otherwise, sets its
selection to the section that was asked about, brings it to the front, and
waits briefly for `SectionWindowControllers` to actually register it before
proceeding — moving `.selection` is not the same thing as the section
having appeared; `SectionDetailView` still has to mount on a real SwiftUI
render pass first.

This capability — `openMainWindow`, an `@Environment(\.openWindow)` action
threaded down from `AssistWindowView` — exists ONLY for the local assistant.
MCP (`Plantoir --mcp-stdio`) never constructs a Scene graph at all, so there
is no window for it to open; a scheduled deploy runs with the app closed.
Both keep the old silent fallback, unchanged — `siteWork` runs the launcher
itself, the path Claude Code over MCP and a 6:30 a.m. alarm still take.

---

## Part 4 — Why it is built this way

These are the constraints that keep a 4-billion-parameter model reliable.
They read like arbitrary restrictions until you have watched a small model
fail.

### The model is a router, not a planner

Tools are deliberately **coarse**: one call does a whole job, including the
parts a model might otherwise chain together. `publish_class_on` finds the
class page for a date, works out which other pages it depends on, backs the
section up, rewrites the frontmatter and rebuilds the preview — one call.

The alternative was measured. Given fine-grained tools that had to be
sequenced, an early version got **8 of 8 tasks wrong**; the same tasks with
coarse tools came out **8 of 8 right**. Every unit of reasoning moved out of
the model and into ordinary Swift is a unit of reliability bought back.

### Rules live in the tool, never in an argument

Rules are *not* expressed as parameters for the model to set. Instead they are
implemented in Swift, inside the tool, where they always apply.

The clearest example is what happens to linked pages:

- **Publishing** a page publishes what it links to, **and stops where a link
  lands on another class page**. There is no `includeLinked` flag for the model
  to decide about, because a class page whose linked notes are invisible is
  broken, always — and no flag for the stop either, for the same reason.

  See ["The walk stops at a class page"](#the-walk-stops-at-a-class-page)
  below for the decision, what was rejected, and what a teacher is told.
- **Unpublishing** is deliberately *not* the mirror image. A linked page comes
  down only when the pages being taken down are the **only** ones that link to
  it — otherwise hiding this week's lesson would strip a page last week's
  lesson still points at. Three kinds of page never come down this way
  whatever the link count: a folder's landing page, anything in the section's
  Key Links, and any curriculum page, each of which is reached from somewhere
  other than a lesson.

  **Its reach stops at a class page too, since 2026-09-26**
  ([issue #201](https://github.com/russellgordon/plantoir/issues/201), decided
  by Russell to mirror #173): a class comes down when the teacher names it, and
  a linked class that stays visible is named in the plan with its reason.
  Before it, NEITHER platform stopped — the decision comment said Windows
  already did, and that was its publish walk, not its unpublish sweep — so
  Windows owes the same clause. See
  ["Unpublishing stops there too (#201)"](#unpublishing-stops-there-too-201)
  below.

That asymmetry is genuinely subtle. It is exactly the kind of thing a small
model would get wrong under pressure, and exactly the kind of thing a
`for`-loop gets right every time.

**A worked example of why the rule goes in the code and not the prompt.**
`publish_pages` accepts a date range, and the routing suite caught a typo'd
request — "publsh tomorows class … and the stuff it links to" — choosing it
10 times out of 10 with no page named and an open-ended start date, which
would have published the whole rest of the term. The obvious fix is to add a
sentence to the tool's description: *not for one day's class — use
`publish_class_on`*. That was tried, and measured: it fixed the typo case and
**broke three others**, sending "Publish Unit 2, Day 3" — a named page with no
date in it at all — to `publish_class_on` every time, and dropping the
window's own suggestions from 110/110 to 90/110. A small model reads a
sentence naming another tool as a *recommendation*, not a boundary.

So the wording was reverted and the rule became four lines of Swift: an
open-ended publish is refused, with a message saying what to do instead. A
refusal changes nothing the model reads, so it cannot cost accuracy, and
because the refusal comes back as ordinary text the model gets to correct
itself on the next turn. **Prompt text is a gamble that has to be
re-measured; a conditional is not.**

### The walk stops at a class page

Decided 2026-09-19,
[issue #173](https://github.com/russellgordon/plantoir/issues/173), after the
two apps were found to disagree: **Windows stopped at a class page and the mac
walked through it.** Windows' answer is the one that shipped, for BOTH rules
that follow links outwards — what a publish takes, and which pages inherit a
class's date.

**The rule.** A class goes up when the teacher names THAT class. A link that
lands on another class page publishes nothing and is not followed through, so
material reachable only *through* another class belongs to that class and goes
up with it. The rule is about pages REACHED, never about pages named: naming
two classes makes both of them starting points, and publishing a whole unit
names every class in it (one plan per class), so nothing is lost by asking for
more.

**What was REJECTED, and why it is the tempting one.** The middle position —
do not publish the linked class, but walk *past* it to the material beyond —
reads as the careful compromise and is wrong on two counts at once. Asked to
publish Unit 2, Day 3, it would publish Day 4's worksheet, which puts it in
front of students a day early, and re-date it to Day 3's day, which is the
wrong lesson. Material behind a class is that class's material.

**How often a teacher meets it — measured, not assumed.** A class page has to
link to another class page for any of this to fire, and the shipped content
never does: **0** class→class links across **3,172** class pages and **7,930**
wikilinks in the 38 example payloads, and **0** across **600** class pages and
**2,008** wikilinks in the 50 skeletons. Every `[[Unit x, Day y]]` link in
`support/` comes from somewhere that is not a class page — 88 from
`per_section/index.md`'s "Most Recent Class" transclusion, 6 from
`shared/Style/What This Site Can Do.md`. So this fires only on a class→class
link a teacher wrote themselves, which is a natural thing to write and which
nothing discourages. That is an argument about PRIORITY, not about whether to
settle it.

**The section index was deliberately NOT exempted.** `WikiLinkRewriter`'s
pattern counts an EMBED as a link, so `![[Unit 4, Day 23]]` on a section's
landing page is a link onto a class page — and publishing the index therefore
now publishes only the index and its non-class material. Measured before
deciding to leave it: **38 of 38** payload `per_section/index.md` embed a
class, and in **38 of 38** that class ships `publish: true`; **50 of 594**
skeleton index files embed a class, and **50 of 50** of those are published.
So a new section, and a deploy straight after setup, cannot produce a home page
pointing at a class students cannot see. The invariant is held by REPOINTING
rather than by link reach in any case: `SectionIndexPointer.repointIndex` runs
on every apply (`AssistPublishPlan.apply`, `SectionReDatePlanner.apply`) and
repoints the index at the most recent class students CAN see. Nobody publishes
a section by naming its index page, whose title is `Section <N>`. The index's
DATE is held twice since 2026-09-25 (#275): by this pointer when it repoints,
and by the BUILD on every preview and publish, which rewrites the teacher's
front page to the date of the visible class its embed names whichever way that
class was published — Russell's ICS4U front page stayed on its install day
because Day 3 was published in Obsidian, so no pointer ran. See
[the build pipeline](05-build-pipeline.md#dates-drive-everything).

**Two consequences worth writing down before somebody finds them.**

- **Re-dating a whole section claims material differently.** In
  `SectionReDatePlanner`, classes are walked earliest-first and the first to
  reach a page locks its claim, so Day 3's walk used to reach a worksheet
  *through* Day 4 and give it Day 3's new day. Day 4's own walk claims it now.
  Strictly better, and exactly the decision's own words.
- **Material behind an UNNUMBERED class page stops being re-dated by a
  whole-section re-date at all.** `SectionReDatePlanner` walks
  `ClassInsertionPlanner.numberedClasses`, so a teacher's `Exam Review.md`
  sitting in All Classes is not itself a walk root — and it is now a stop, so
  nothing behind it is reached either, where before it took the date of
  whichever numbered class could see it through that page. Measured: **0 of
  3,172** class-folder pages in the 38 payloads are unnumbered, so this is
  teacher-authored content only. It is the decision working rather than a
  regression; it is written here so it is not discovered as one.

**How a re-date's reply counts (#343).** "Re-dated N classes and M pages they
use" counts what `SectionReDatePlanner.apply` actually WROTE, each from its own
kind: a move of reason `.aClass` whose date write came back `.written` is a
class, `.broughtBy` and `.yearRound` are pages they use. It used to say
`moves.count - classCount` pages — but `classCount` is every numbered class in
the section while `moves` holds only pages whose date changes, so a section
with some classes already on their days was told "Re-dated 14 classes and -4
pages they use", and the class figure counted classes that had not moved. A
page left on its day is counted nowhere, and so is one #186's writer declined
(no column-0 room for `created:`), which `sayingPagesWhoseNewDateCouldNotBeSet`
still names. When no class moved, the reply is
`AssistWording.reDatedOnlyPagesTheyUse` rather than "Re-dated 0 classes"; the
undo line names the classes that moved ("re-dated 2 classes and what they
use", or "re-dated what the classes use"). When NO date was written — the only
moves hid an overflow class already on the last day, or were declined — the
reply is the no-change sentence, `AssistWording.everyPageIsAlreadyOnItsDay`
(the one a plan that changes nothing gets), or, when a page was declined, the
declined sentence alone, since that page is not on its day (the
implementation review's F4; "only the 0 pages" was the first fix's answer). Windows had the same subtraction in
two places. Cases: `class-planning.json` → `reDatingASection.reportedCounts`,
and since #1118 (2026-12-23) Windows runs all six through its re-date tool. Its
PLAN had differed: it took classes by the dates they carried, so a section part
way through being re-dated gave Day 1 the last meeting; it spread them over the
dates on file where the mac gives the first class the first date; and it moved a
page by its class's shift, so a page whose class was already right stayed on last
year's date. It now plans as `SectionReDatePlanner` does (`PlanReDate`,
`PagesTheClassesBring`). A timetable handed over with the call by an outside
assistant goes by position too: the whole of it is written down as the dates on
file, so any other arrangement would be undone by the teacher's next re-date. The
section's front page is never planned and never counted, only dated by its own
rule afterwards (the sixth case). An outside assistant on Windows can re-date
some classes only, which the mac cannot: the numbered classes it leaves out still
count at the dates they have, so an earlier class keeps the page it uses first and
the year-round pages stay on the section's first day; one still dated before the
timetable's first meeting is on an earlier year's dates and does not count. One
difference stands and waits for Russell's ruling: Windows writes the first day of
class into the curriculum pages' own files and counts them; the mac leaves them.

**What the teacher is told.** The plan and the reply name the linked classes
that were left alone (`AssistWording.linkedClassesWereLeftAlone`, said once via
`AssistPublishPlan.describe()`, which is the text both surfaces use). Windows
says nothing today, and that silence is the one part of its answer worth
improving on: a teacher who is not told reads a plan quietly smaller than the
one they pictured, with no way to tell "it decided" from "it missed it". **Only
about a class students cannot already see** — "publish it when you get to that
class" is false about a class that is already published, and the sentence
exists to explain a link students cannot follow *yet*.

**The tool description was deliberately left alone.** `publish_pages` still
says it makes pages visible "along with every page they link to". A description
edit is a ROUTING change, measured in this repository at 110/110 → 90/110 for
one added sentence (see the worked example above); the description's job is to
make the model pick the right VERB, and reach is settled in code by design. The
exception is stated where a teacher can act on it — in the plan and the reply —
and where an implementer reads it, in `contracts/`. Changing it is a
MEASUREMENT, not an edit: re-run `research/ai-assist/trimmed-surface-suite.py`
before and after.

**Where it lives.** `AssistSectionGraph.reachFollowingLinks(from:)`, which
replaced `linkedPages(from:)` — renamed rather than edited in place so the
compiler handed over all three callers to be read again, since a silently
widened method is how the divergence happened at all. The contract is
`contracts/shared-rules.json` → `followingLinks.stopsAtAClassPage` and
`contracts/class-planning.json` → `datingPagesAClassBrings.reachStopsAtAClassPage`.
The three `followingLinks.publishing` booleans stay TRUE: the walk is still
transitive and still takes what a page links to; it has one stop.

#### On Windows (#203, 2026-09-30)

The behaviour was already Windows' (it is the answer that won #173). What was
owed and is now done: the case lists are RUN (`FollowingLinksContractTests`
lays a real course out from each case, publishes through `PlantoirTools`, and
asserts "untouched" as byte-identical), and the plan names the linked classes
it stopped at, from `PublishPlan.StoppedAtClasses` → `LeftAloneSentence`, said
once in `Describe()` and only about a class whose visibility is not CERTAINLY
visible.

#### Unpublishing stops there too (#201)

Decided 2026-09-26,
[issue #201](https://github.com/russellgordon/plantoir/issues/201): **an
unpublish never takes a class page down by following a link.** A class is
hidden when the teacher names that class, the same as it is published when
named. The sweep does not collect a linked class and does not ENTER it, so
material reachable only through it is that class's business. The pages the
teacher named are never stopped: naming two classes makes both starting
points, and "unpublish Unit 4" or an unpublish by dates names every class it
covers. Before this, "hide Unit 2, Day 3" on a page saying "Next: [[Unit 2,
Day 4]]" also hid Day 4 and Day 4's worksheet whenever nothing else visible
linked to them.

**A correction the implementer on the other side needs.** The decision
comment on #201 said "Windows already behaves this way". It does not: its
PUBLISH walk stops (`AssistWorkspace.cs`, the `IsClassPage` guard in the
publish branch), but its unpublish sweep runs through `ReasonToKeep`, which
has no class test, and `LinkGraph.cs` says in its own words that "a class
page is very much swept". Windows' suite stays green on pull only because
nothing there walks the new cases; by behaviour it is red on three of the
four. It owes a MATCH, carried by a `windows` issue.

**Where it lives, and why there.** One clause in
`AssistPublishPlanner.reasonToKeep`: `page.isClassPage` gives the reason
`.aClassOfItsOwn`. The walk still REACHES the class (`pagesLinkedFrom` does
not filter it), because the class has to arrive at the `kept` pass to be
reported; stopping it in the reach instead is correct about what comes down
and SILENT, which is #173's "no way to tell 'it decided' from 'it missed
it'". Because `reasonToKeep` answers nil only for a page that goes down, a
class that stays is never added to `goingDown`, so its own links are never
followed — that is what "does not enter it" means in the code.

**The order inside `reasonToKeep` is pinned, both ways.** The class test sits
BELOW the three exclusions (folder landing page, Key Links, curriculum), so a
class Key Links points at still says "it is in this section's Key Links" and
`theOrderIsLoadBearing` is untouched. It sits ABOVE the referrer test,
because "a class of its own" is the unconditional reason and "“Unit 1, Day 2”
still links to it" a contingent one: said about a class, it tells the
teacher the class would follow Day 2 down the day Day 2 is hidden, and it
would not. The contract cases cannot see the second half (they stay green
with the clause below the referrer test), so two XCTests pin it:
`testAClassStaysBecauseItIsAClassEvenWhenAnotherPageStillLinksToIt` and
`testAClassInKeyLinksIsStillReportedAsKeyLinks`.

**What the teacher is told.** A linked class students can SEE is listed
among the pages that stay, under the existing "N linked page(s) stay
visible:" heading, as `wording.linkedClassStaysVisible` ("… stays visible,
because it is a class of its own."), on the plan card and in the reply after
Go, since both are `AssistPublishPlan.describe()`. A linked class already
hidden is not mentioned: it is not "staying visible", and every kept page
already follows that visible-only rule. The publishing sentence
(`linkedClassesWereLeftAlone`, "publish it when you get to that class") is
deliberately not reused, because it is false about a class an unpublish left
up. `AssistPublishKept.reason` became an enum (`AssistPublishKept.Reason`)
for this: the reason is decided at plan time, and the noun must follow the
reader — the model is always given "class", a club's card says "meeting"
(`…ForAMeeting`, #267). The four older clauses are byte-identical, since the
Windows suite pins the referrer line.

**Why `appliesTo` and not a fourth exclusion.** The contract states it as
`followingLinks.stopsAtAClassPage.appliesTo` gaining `"unpublishing"`, with
four cases in `followingLinks.unpublishing.cases`.
`neverTakenDownByFollowingLinks` stays at THREE: those are pages reached from
somewhere other than a lesson, where a link count says nothing; a class is a
STOP in the walk, the same one publishing and date-moving make. (Windows'
`ContractTests` also pins that count at three, so a fourth entry would have
turned it red on pull for a rule already written in the right place.)

**Measured**, on a scratch build of `dev` at 92a7099a with the four cases:
without the clause **3 of 4 cases red, 7 assertions** (cases 1, 2 and 4 —
case 3, both classes named, is green either way); with it, all four green.
The whole-unit shape ("unpublish Unit 4" where Day 2 links to Unit 5, Day 1)
and the date-range shape (`before:` a date, where the class in range links to
the one after it) each go red without the clause. Moving the clause below
the referrer test turns ONLY the order test red. How often a teacher meets
it is #173's measurement: 0 class→class links in the shipped content, so it
fires only on a link a teacher wrote — which is a natural one to write.

**The exception it removes.** From #173 until this, the safety argument for
counting only visible referrers ("publishing is transitive, so a page taken
down here comes back the moment anything visible needs it again") had one
hole: a CLASS this sweep took down did not come back by republishing its
referrer, because publishing stops at a class. Now neither reach enters a
class, and the argument holds without an exception
(`AssistPublishPlanner.pageStillLinking`, `followingLinks.unpublishing.why`).

**REJECTED.**
- *A fourth entry in `neverTakenDownByFollowingLinks`* — the wrong model (see
  above), and red on Windows on pull.
- *Stopping in `pagesLinkedFrom`* — silent; kept as a must-fail.
- *Reusing `linkedClassesWereLeftAlone`* — false for an unpublish.
- *Naming a hidden linked class too* ("… stays hidden") — noise in a plan
  read aloud, and not "staying visible".
- *Leaving the class up but walking past it* to take down material only
  reachable through it — #173's reason: that material is the class's, and
  hiding it breaks a class nobody named.
- *The class reason below the referrer test* — the contingent reason for a
  page that would stay regardless.
- *Editing `unpublish_pages`' description* to mention classes. It still says
  "a page another class still links to stays put", now slightly generous; a
  description edit is a routing change (110/110 → 90/110 for one sentence,
  above), and #114 holds what those descriptions should say. If it is wanted,
  it is a measurement with `research/ai-assist/trimmed-surface-suite.py`, not
  an edit.
- *Baking the noun into the reason string at plan time* — puts "meeting" in
  the model's text.

**A pre-existing shape, not changed here.** A whole-unit unpublish lists no
kept pages at all: after "unpublish Unit 4" the reply is "Unit 4 was
unpublished." and does not say that Unit 5, Day 1 stayed. That is how it has
always treated pages kept for any reason, and it is out of scope for #201; if
it is wanted, it is its own issue.

No trail event: nothing on the trail records what an unpublish REACHED
(`assistant chose a tool`, `task started` / `task finished`), and "Unpublished
N pages." stays true with a smaller N — the same decision #173 made.

##### On Windows (#342, 2026-09-30)

`AssistWorkspace.ReasonToKeep` returns "it is a class of its own." for a class
page after the curriculum check and before the referrer test, so the sweep
neither takes a linked class down nor walks into it; `Describe()`'s existing
"“X” stays visible, because …" line renders `linkedClassStaysVisible` byte for
byte. A class is not counted in the "index pages, the curriculum, and the
pages Key Links points at are never hidden" sentence, which it would make
false. One trap met while wiring the cases: two classes named TOGETHER link to
each other, and the second must not be reported as "staying" because it is a
class, so the report skips any page that is itself going down.

#### A curriculum page the walk reaches is not "already visible" (#607)

Reported by Russell on 1.8.3, 2026-10-20: Section ▸ Publish Pages… for an
ICS3U class listed the curriculum expectations it cites — a page in
`Curriculum`, another in a `College Board …` folder — among 36 "already
visible" rows, and counted them in `menuPlanSummary`. A class citing several
expectations pushed the rows a teacher needs to read further into the
scroll, about pages nothing in the publish touches.

**The issue's premise was wrong, and the fix is shaped by the correction.**
It said curriculum pages are "always published" by a rule in
`build_site.py`. Measured at `origin/dev` 638d9d340: there is no such rule.
`_is_in_curriculum_folder` is defined and has no caller (the build pipeline's
[dates section](05-build-pipeline.md#dates-drive-everything) already said so
for dates), and `patches/publish.ts` publishes any page that does not say
`publish: false`. A curriculum page is visible because NOTHING MARKS IT
HIDDEN — so a teacher can hide one, and a publish must still be able to put
it back up.

**The rule.** On the PUBLISH side only, a curriculum page (by
`AssistCurriculumMentions.isCurriculum(pageAt:in:)`: since #614, a page in a
folder the course declares in `curriculum_folders`, or under any folder
segment containing "curriculum", case-insensitively — the same test as
`neverTakenDownByFollowingLinks`; see "A curriculum folder is the one the
course declares, or one named for it (#614)" below) that the walk reached and that is already
visible is left out of `alreadyRight`. Three things deliberately stay as they
were:

- **A hidden curriculum page the class links to is still a change** and still
  goes up. Leaving it out would publish a class that links to a page students
  cannot open — the one thing publishing must never do
  (`followingLinks.publishing.why`).
- **A curriculum page the teacher NAMED stays listed.** They asked about it,
  so "already visible" is the answer to their question (director's ruling,
  2026-10-21).
- **The hide side is untouched.** An unpublish already keeps curriculum pages
  up through `reasonToKeep`'s `.curriculum`, and its "stays visible: it is a
  curriculum page" rows are left as they are. Start of Year uses
  `planHiding(exactly:)`, which never passes through `plan()`; the links
  checklist's class plans do pass through `plan()`, but never read the
  already-visible list, so the trim changes nothing they show. (That was the
  mac. On Windows the hide side DID change, in #615: its curriculum test also
  matched a page's FILE name, and now reads folder segments only, as here —
  `12-windows-app.md` → "One curriculum test, folder segments only (#615)".)

**Where, and why there.** `AssistPublishPlan.plan(...)`, after both
`appendChanges` calls, through `leavingOutLinkedCurriculumPages`. The list is
trimmed once where it is COLLECTED, because `describe()` (the assistant's card
and reply: "N pages are already published."), `tabulated` (the menu's rows) and
its `menuPlanSummary` all read that one stored property — so the three agree
by construction, and nothing that writes a page reads it. `changes`,
`linked`, `noRoomForAKey` and the date moves are untouched, so which pages a
publish writes, and what it writes to them, cannot change.

**REJECTED.**
- *Filtering at render time* — three places to keep in step, and
  `describe()` has no `Course` to run the folder test with.
- *Filtering the walk's `linked` pages* — drops the hidden expectation from
  the changes, so it would not go up.
- *Dropping named pages too* — hides the answer to a question the teacher
  asked.
- *A new key in `assist-cases.json`* (the issue's suggestion) — it would move
  the generated `note` and need a new runner on both sides, where
  `followingLinks.publishing.cases` already runs through a real publish on
  both.

**The contract case** is `followingLinks.publishing.cases` → "a curriculum
page a class links to is not listed as already visible": a hidden class
linking a visible `Curriculum/A1.4`, a hidden `Ontario Curriculum/A1.5` and a
visible ordinary page. A1.5 must go up, A1.4 must be byte-identical, and the
plan's already-visible list must be exactly the ordinary page — which shows
the list is trimmed, not emptied. It needed two new case fields, `folder` and
`expectAlreadyRight`, defined in `publishing.casesNote` and pinned there by
`SharedRulesContractTests.testThePublishingCasesSayWhatABodyIs`, because a
harness that ignores either passes the case while testing nothing.

**Measured.** With `AssistPublishPlan.swift` put back to its `origin/dev`
text (copy and restore), the contract case went red listing A1.4 beside the
ordinary page, and `PublishPlanTableTests.testALinkedCurriculumPageIsNotListedAsAlreadyVisible`
went red with an A1.4 row and a summary counting 2 already visible instead
of 1. With the named-page exception removed,
`testACurriculumPageTheTeacherNamesIsStillListed` went red. No wording key
moved, and no trail line: the trail records what was written, and that set
is unchanged.

#### A curriculum folder is the one the course declares, or one named for it (#614)

**What was wrong.** `AssistCurriculumMentions.isCurriculum(pageAt:in:)` asked
only whether a folder segment contained "curriculum". It never read
`curriculum_folders`. A teacher who renames `Curriculum` to `Expectations`
in Course Settings has that name WRITTEN to `curriculum_folders`
(`specialNames.renameFolder.materialisesOnRename.curriculumFoldersCases`), and
the build maps the folder from there (`configured_curriculum_folders`), but the
assistant forgot it. Seven callers share the predicate, and the plan found
more damage than the issue named:

| Caller | What a renamed folder got before #614 | Direction |
|---|---|---|
| `AssistPublishPlanner.reasonToKeep`, the hide sweep | expectation pages a hidden class links to came DOWN with it | wrongly hidden |
| `StartOfYearPlanner`'s never set | expectation pages first linked by Day 2 or later were DRAFTED | wrongly hidden, the whole course at once |
| `leavingOutLinkedCurriculumPages` (#607) | listed as "already visible" rows | noise |
| `AssistSectionGraph.pagesNeverInTheAudit` | check_section reported them as linked from nowhere | noise |
| `SectionReDatePlanner` (two calls) | re-dated to whichever class brings them | wrong dates |
| `AssistCurriculumMentions.expectations(forSection:)` | the MCP curriculum tools offered NO expectations | missing |

A hidden expectation page breaks every visible class that embeds it with
`![[A1.2]]`, and the coverage map's links to it.

**The rule** (`isCurriculum(folderSegments:declared:)`, pure, so the contract
cases run without a disk; `isCurriculum(pageAt:in:)` calls it with the
course's `configuration.curriculumFolders`):

1. Take the page's folder segments relative to the course, file name dropped.
   A leading section folder (`section<n>`) is set aside.
2. **Declared:** the first folder left equals a declared name (the list, then
   the legacy `curriculum_folder`, as `CurriculumFolderRule.declaredFolders`
   cleans them), ignoring letter case. TOP LEVEL only, because that is the
   folder the build maps: `_find_curriculum_folders` matches a declared name
   against the content root's top-level folders.
3. **By name, kept:** any folder segment contains "curriculum", ignoring
   letter case.
4. The file name never counts (#615).

Swift's `==` treats the composed and decomposed forms of an accented name as
equal, so a declared name matches the folder whichever way the accent was
typed (`testADeclaredNameMatchesWhicheverWayItsAccentIsWritten`). C#'s
ordinal comparison does not; the Windows issue says so.

**Why the name rule stays.** The two ways to be wrong are not equal. A page
wrongly KEPT UP was already visible, so nothing new reaches students, and it
can still be hidden by name. A page wrongly HIDDEN breaks embeds and the map,
and the plan reports success. Every course made from scratch declares
nothing, and the build's own fallback finds its folder BY NAME, so dropping
the rule would put all of them in the second row. A union is never narrower
than the old rule, so no course gets worse. A folder named "…Curriculum…" that
the teacher UNTICKED in Course Settings still counts: unticked and never
declared are the same state in the configuration (Russell's ruling on the
plan; a new key only if a teacher asks).

**REJECTED.**
- *`CurriculumFolderRule.resolvedFolders(for:)`* — it walks the disk (behind a
  2-second cache) on every call, and it is NARROWER: it leaves out a declared
  folder that is still empty, and once a declared folder holds pages it drops
  the name-rule folder.
- *Matching a declared name at any depth* — wider than the build, and it
  catches a lesson subfolder that happens to be called "Expectations".
- *Intersecting with `shared_folders`* — the build does not, and the narrower
  answer errs toward wrongly hidden.
- *Dropping the name rule* — above.
- *Comparing a declared name against `section1` itself* — the section folder
  is set aside before the comparison, so a course that somehow declared
  `section1` does not make every page directly in a section curriculum.

The old comments said this "matches build_site.py's own rule exactly". It
never did: `_is_in_curriculum_folder` has no caller (measured above). The
build MAPS declared folders; it has no page-by-page rule. This is the
assistant's own.

**The contract.** `curriculumRules.isCurriculumPage.cases` gained five cases
(declared, declared in another letter case and deeper inside, undeclared
without the word, a same-named SUBfolder, and the name rule beside a
declaration), and `followingLinks.publishing.cases`,
`followingLinks.unpublishing.cases` and `startOfYear.cases` one each. Every
new case has a `name` and a `curriculumFolders` field, which a harness writes
to the course's `course_config.json` as `curriculum_folders` before the course
is read. The mac's unpublishing harness also began reading a page's `folder`
(it ignored it before; no earlier unpublishing case carried one) and fails a
class page that carries one, as the publishing harness does.

**Measured.** With `isCurriculum(pageAt:in:)` put back to the old loop (copy
and restore), six test methods went red with 9 failures:
`testCurriculumPagesAreRecognisedAsTheContractSays` (the two declared cases,
at the top of the course and inside `section1/`),
`testPublishingFollowsLinksAsTheContractSays` (A1.4 listed as already
visible), `testUnpublishingStopsAtALinkedClassAsTheContractSays` (A1.4
written `publishForSection1: false`), `testStartOfYearAsTheContractSays`
(A1.1 DRAFTED: the worst row of the table, measured rather than reasoned),
and the two new `AssistCurriculumMentionsTests`: a declared folder's
expectations (an empty list) and the rename end to end through
`SpecialFolderRenamer`. No tool description, schema, prompt or wording key
moved (the local tool digest is unchanged); tool OUTPUT changes, which is the
fix. No trail line changes: the publish and unpublish events carry counts,
not reasons.

**On Windows (#647).** The same rule is
`CurriculumRules.IsCurriculum(folderSegments, declared)`, reached through
`PagePaths.IsCurriculum(courseDirectory, fullPath, declared)`, with the
declared list a REQUIRED argument. Its callers are the twins of the table
above:
- `ReasonToKeep` and the #617 publish trim, through
  `AssistWorkspace.IsCurriculumPage`;
- `ProtectedFromHiding`;
- the Start of Year plan's kinds;
- the re-date plan's `ReferencePages`, `PagesTheClassesBring` and
  `ProblemsAfter`, which leave curriculum pages alone (the mac's
  `SectionReDatePlanner`, #1118);
- `CurriculumExpectations`;
- `LinkGraph.Unreferenced`, which is `check_section`'s orphan list.

The section folder is set aside with `HowITeachPage.IsASectionFolderName`
(case-sensitive, as on the mac, but digits 0–9 only where the mac accepts
any Unicode numeric, an accepted difference). Both names are NFC-normalised
before an `OrdinalIgnoreCase` comparison, falling back to the names as they
are when one cannot be normalised (a lone surrogate). Before #647, two of those callers
(the expectations list and the orphan list) tested the FULL path, working
folder included; they read folders inside the course now. Details:
`12-windows-app.md` → "A folder the course declares is curriculum, whatever
it is called (#647, the mac's #614)".

### What counts as a link

Settled 2026-09-26,
[issue #294](https://github.com/russellgordon/plantoir/issues/294). The walk
above — and everything else that reads a wikilink on the mac — reads it
through ONE pattern, `WikiLinkRewriter.pattern`. That pattern had a hole:
Obsidian writes an alias inside a Markdown table as `[[Ohm's Law\|Ohm]]`,
escaping the pipe so the cell does not end there, and every reader took the
name up to the pipe — `Ohm's Law\` — which matched no page and was silently
dropped as "a link to something outside this section". The same form turns up
in ordinary sentences as well, and Quartz v4.5.0, which draws the site, reads
it as a link wherever it is: `quartz/plugins/transformers/ofm.ts` lines
117–119 at the v4.5.0 tag the image clones (read in the image, `/opt/quartz`),
`/!?\[\[([^\[\]\|\#\\]+)?(#+[^\[\]\|\#\\]+)?(\\?\|[^\[\]\#]+)?\]\]/g` — the name
excludes a backslash and the alias is `\\?\|`.

**The rule** (`contracts/shared-rules.json` → `readingALink`, ten cases both
apps and the build read when #294 landed — forty since #313, below): the name runs from `[[` up to the first `]`, `|` or
`#`, and a backslash immediately before that character is not part of it. The
pattern is `(!?\[\[)([^\]|#]+?)(?=\\?[\]|#])` — lazy, stopping BEFORE an
optional backslash, with the backslash in a zero-width lookahead. That last part
is load-bearing: the backslash is outside the match, so every rewriter that
replaces the match or the name (`WikiLinkRewriter.rewriting`,
`FolderPathRewriter`, `PageReferences`) leaves it where it was. A rename of
`Unit 2, Day 3` writes `[[Module 2, Day 3\|Tuesday]]`; a rewrite that dropped
the backslash would write `[[Module 2, Day 3|Tuesday]]` and split the table
cell in two — which every "does the link point at the new name?" check passes.

**Who reads it — eight places, one fix.**

| Reader | What was wrong before #294 |
|---|---|
| `reachFollowingLinks` (publishing) | the page linked from a table did not go up, nor what it links to |
| the dates a class brings (`dateMovesFollowingClasses`, `SectionReDatePlanner`) | the page did not take its class's date |
| the site check (`linksIntoHiddenPages`, `visiblePagesNothingLinksTo`) | a link into a hidden page missed; a page linked only from a table called an orphan |
| `AssistPublishPlan` (who links in, Key Links) | the table link did not count as a referrer |
| `CoursePageCopy` — copying with the pages it links to (#207) | the linked page was not offered; `pagesEmbeddedIn`, a hand-rolled scanner, strips the backslash itself |
| `PageReferences` — pictures carried by a copy | `![[pic.png\|300]]` in a table was not carried |
| `WikiLinkRewriter.rewriting` / `countLinks` — the unit-word rename and CLASS INSERTION | the link was not renamed. After inserting a class, `[[Unit 2, Day 4\|Thursday]]` would still say Day 4 — which is now the class just inserted: a link to the wrong lesson, not a dead one |
| `FolderPathRewriter` | harmless (it rewrites a folder prefix), but it held a COPY of the pattern string; it now references `WikiLinkRewriter.pattern` |

Since #313 every one of these reads its matches through ONE entry point,
`WikiLinkRewriter.linkMatches` (or, for the Markdown-link and `src` shapes,
`MarkdownCode.matches(of:in:outside:)`), which applies the same code mask —
see ["Code is never a link"](#code-is-never-a-link-313).

`AssistSectionGraph.linksAsWritten` (#167) used to strip the backslash by hand;
the strip is gone, because a second strip would only hide a regression of the
first. An eleventh reader is deliberately out of scope:
`SectionIndexPointer.classLine` hand-splits a front page's whole-line
`![[…]]` on `|` and `#`, and a line cannot start with `![[` inside a table
row; 0 such lines ship. (It does take the code and comment mask since #397 —
below.)

**Measured** over the 12,128 pages of the 39 payloads and 50 skeletons, with
`NSRegularExpression`: the old and new patterns match the **same 38,659 links
at the same offsets**, and **229** names read differently — every one a name
that used to end in the backslash of a `\|`: 142 in tables, 87 in sentences
and in code examples. Over ALL of `support/` (12,490 pages, the example course
included) it is 39,570 links and **230**, the extra one a code example on
EXC2O's Scavenger Hunt page. Read line by line (as `PageReferences` does),
one more difference appears: the prose line "Type two open square brackets:
`` `[[` ``", 90 times, used to match with the name "`" and now does not match at
all — never a file, so harmless. **Estimated, not measured** (an emulation of
the section graph that approximates `ClassPages` by a `Word N, Word N` name):
in the payloads, fixing it adds about 46 page-to-page links that resolve within
a course, and about **104 of 3,258** class pages reach about **137** more pages
when published. 0 of the 229 point at a class
page, so the insertion consequence is latent in shipped content and bites
teacher-written tables.

**What a teacher sees the day it ships.** A publish can take more pages than
before, and the plan names them; `linkedClassWasLeftAlone` can now fire for a
class linked from a table; the site check's hidden-link and orphan lists change
on real courses (correct, but different); renames and insertions count and move
more links; the copy checklist lists more pages. No sentence changed and no
trail event was added — no line records what a publish reached, and the lines
that carry a count of links rewritten become more correct, not untrue.

**The build.** The shared Python (`build_site._extract_wikilink_targets`)
already read `\|`. It did NOT read `[[Page#Heading|words]]` at all, because
its alias group came before its heading group; that was reordered in the same
piece, and it changes teachers' dates — see
[05 → Links to directly](05-build-pipeline.md#dates-drive-everything).

**Rejected.** Stripping the backslash in `linkTargets` alone (what the issue
text implied): publishing would work and seven readers would not, one of them
the insertion case above. Excluding the backslash from names altogether
(`[^\]|#\\]+`, closer to Quartz's own class): `[[a\b]]` would then name `a`,
and a rename of a page called `a` would rewrite it; the lookahead differs from
the old pattern only at a backslash right before `]`, `|` or `#`. Skipping
links inside code in the same change: deferred because it changes what
publishing takes by a different rule and needed its own measurement, and
decided since in [#313](https://github.com/russellgordon/plantoir/issues/313)
— below. A contract case
for `[[a\b]]`: Quartz does not draw it as a link, and nobody has decided what it
should mean. The install-time readers in `setup_course.py` and the
curriculum-coverage patterns shared the cause but not the feature, and were
fixed separately in
[#314](https://github.com/russellgordon/plantoir/issues/314) — see
[05 → Which shapes are links](05-build-pipeline.md#dates-drive-everything).

#### Code is never a link (#313)

Settled 2026-09-26, [issue #313](https://github.com/russellgordon/plantoir/issues/313).
**A `[[…]]` or `![[…]]` whose opening brackets sit inside a fenced code block
or an inline code span is an EXAMPLE of a link, not a link.** It is not
followed by publishing, the dates a class brings, the site check, "what does
this page link to?", copying, the installer or the coverage map, and it is not
rewritten by a page rename, a unit-word rename, a class insertion or a folder
rename. That is what Quartz already does: `ofm.ts` builds links with
`mdast-util-find-and-replace` over TEXT nodes only (lines 209–378 at v4.5.0),
so `code` and `inlineCode` are never searched.

**Built in real Quartz, shape by shape** (`npx quartz build` on v4.5.0, links
read from `contentIndex.json` and the rendered article):

| Shape | Quartz draws a link? |
|---|---|
| `` `[[X]]` ``, ``` ``a ` [[X]] `` ```, a span across two lines of one paragraph, a span in a table cell | no |
| ```` ``` ```` fence, `~~~` fence, ```` ```` ```` holding ```` ``` ````, a fence inside a `>` callout, a fence never closed | no |
| four-space indented code after a paragraph and a blank line | no |
| an indented line that continues a LIST item | **yes** |
| a lone, never-closed backtick before the link | **yes** |
| `<code>[[X]]</code>` (raw HTML) | **yes** |
| `~~~` inside a ```` ``` ```` fence, then a link after the ```` ``` ```` closes | **yes**, the link after |

**The rule, in short** — written out to be implemented from in
`contracts/shared-rules.json` → `readingALink.whatIsCode`, with its limits in
`whatIsCodeLimits` and 30 of the 40 cases in `readingALink.cases`. The page is read a
line at a time; a line's BODY has any `>` markers taken off, and its DEPTH is
how many there were. A fence opens on a body starting with three or more
backticks or tildes (backticks with another backtick later on the line are
inline code instead), closes on a line at the same depth holding a run of the
SAME character at least as long with nothing after it, ends at a line with
fewer `>` (a fence in a callout ends with the callout), and runs to the end of
the page if never closed. Code spans live within a paragraph — which breaks at
a blank line, a fence, a deeper quote, a list marker, a heading (which is a
paragraph on its own), a table row or a rule line such as frontmatter's
`---` — and a run of N
backticks closes on the next run of EXACTLY N; a run never closed is plain
text; outside a span a backslash escapes. Nothing else is code: not indented
code, not HTML `<code>`, not math, and not `%%` comments — those are masked
separately, FIRST, and code is found in what is left (#331, below). A link is in
code when its `[[`, or the `!` of `![[`, starts inside a code range. **And a
match that starts in code is not merely dropped: the search starts again where
that code ENDS.** The link pattern crosses a `[`, so in "Type `` `[[` `` to
start one, then [[Real Page]]" a match from the example's brackets runs on to
"Real Page" and swallows the real link; dropping that match would drop the
link with it. That case was found while implementing, with eight more. Four —
a bare `~~~` line inside a backtick fence, a TILDE fence inside a callout, a
heading, and a callout line straight after a paragraph — because four
mutations of the rule passed the cases before them; for the first two: the traceback case
carries text after its tildes, and the backtick callout's fence lines happen to
pair up as an inline span. Three came from the first implementation review, each a
place where the first version DROPPED a real link Quartz draws: a fence left
open inside a callout ran on to the end of the page (it now ends with the
callout — the fence belongs to its opener's quote DEPTH, and only a line at
that depth closes it); a `> ```` line inside an unquoted fence closed it; and a
backtick in frontmatter paired with one in the body (a rule line — `---`,
`***`, `___`, `===` — now breaks a paragraph, and a heading is a paragraph on
its own). A fourth came from the second review: a paragraph's quote depth is
its FIRST line's, because an unquoted line inside a callout paragraph is a
lazy continuation and must not make the next `>` line look deeper. None of
the nine was built in Quartz; all 40 cases were checked
against its parser stack (remark-parse 11 + remark-gfm 4 + remark-frontmatter,
with Quartz's own link pattern run over text nodes), which agrees with every
one. The same stack judged 20,000 random texts built from backticks, tildes,
`>`, list and heading markers, rule lines, indents and `[[x]]`: every text in
which the rule reads as code a link Quartz draws contains a four-space or tab
indent or a list marker — the two stated limits, indented code and list
containers.

**One implementation per language, shared by every reader and rewriter in it.**
On the mac, `MarkdownCode` (UTF-16 offsets, the unit `NSRegularExpression`
reports — never `Character`s, since `"\r\n"` is one grapheme and a scan for
`"\n"` misses every line ending of a page written on Windows), behind
`WikiLinkRewriter.linkMatches`; in the build and the installer,
`scripts/markdown_code.py`. Measured, the two agree offset for offset on all
12,490 pages of `support/` and on 50,000 fuzzed texts built from backticks,
tildes, `>`, `[[`, `]]`, backslashes, CRLFs, an accent and an emoji. What
changed on the mac:

- `AssistSectionGraph.linkTargets` (publishing, dating, the site check,
  copying) read EVERY match, code and all — 1,896 across `support/`.
- `AssistSectionGraph.linksAsWritten` had its own stripper, `withoutCode`,
  now DELETED: the `~~~` flip above dropped 22 real links, and it saw no fence
  inside a callout, so 270 examples on the Scavenger Hunt pages read as links.
- `WikiLinkRewriter.rewriting` and `countLinks` (page rename, unit-word
  rename, class insertion), `FolderPathRewriter` (both link styles),
  `PageReferences` (the copy's pictures, all three of its shapes, inline code
  now included) and `CoursePageCopy.pagesEmbeddedIn` (a hand-rolled scanner,
  now `linkMatches` keeping the `![[`).

**Measured with Quartz's own parser** (remark-parse 11 + remark-gfm 4, the
stack v4.5.0 uses, classifying every match by its enclosing node; it skips
Quartz's `textTransform` pre-pass, which cannot create or remove a code node
in shipped content, and it measures what the SITE shows, not Obsidian's
editor). Over all of `support/` (39 payloads, 50 skeletons, the example
course; 12,490 pages), 39,570 links match: **37,674 outside code, 1,139 in
inline code, 757 in fenced code and 0 in indented code**. Only **8**
page-to-page links existed solely inside code, on 3 pages: SBI4U's and SPH3U's
"What This Site Can Do" naming a concept as syntax, and six on TEJ2O's
"Control Something with Code", in code only because its fence was broken (see
below). By an emulation of the section graph (an estimate), **no class page —
of 3,258 in the payloads and 600 in the skeletons — reaches fewer pages when
published.** 0 class names and 0 real folder paths sit in shipped code, so the
rewriter half moves nothing that ships; it matters for what teachers write.

| Reader, before #313 | Real links it dropped | Examples it read as links |
|---|---|---|
| mac `linksAsWritten` (`withoutCode`) | **22** | 277 |
| mac `linkTargets` (publishing, dating, site check, copy) | 0 | **1,896** |
| Windows `WikiLinks.Parse` (`WithoutCode`, emulated) | 0 | 277 |
| build `_extract_wikilink_targets` | 0 | 7 (TEJ2O only) |
| the rule | **0** | 7 before the TEJ2O fix, **0** after |

**Windows since 2026-09-30** (#339, parity bundle 2): `Plantoir.Core/Models/MarkdownCode.cs`
is a rule-for-rule port of `scripts/markdown_code.py`, and `WikiLinks.Parse`, the
insertion's relink and count (`WikiLinks.Rewriting` / `CountLinksTo`), the
unit-word rename and `FolderPathRewriter` all mask with its `NotALinkRanges`,
restarting the search at the end of a range a match started in. Measured the way
the mac was: `NotALinkRanges` against `markdown_code.not_a_link_ranges` on all
**12,490** pages in `support/`, UTF-16 offsets, **0 disagreements** (Windows 11 Pro
26200, .NET 9, CPython 3.14; the harness was a one-off and is not committed). The
50,000 fuzzed texts were NOT re-run on Windows. `WithoutCode` is gone.

**The shipped page this exposed.** TEJ2O's `shared/Labs/Control Something with
Code.md` opened `   ```python` at three spaces inside step 4 of a numbered
list and wrote the program at column 0. CommonMark cannot continue a fence
lazily, so the list item — and the fence — ended at the first column-0 line,
and the column-0 closer then OPENED a fence that ran to the end of the page:
on the site, `[[Debugging Basics]]` showed as raw text and the whole curriculum
block as code (built in Quartz and seen). Re-indented in the same piece, so
the coverage map keeps B2.3, B2.4, B5.1, B5.2 and B5.4 for that page under the
new rule; it reaches NEW TEJ2O courses only (existing folders keep a page whose
site was already broken — no migration). `lint_payload.py` now refuses the
shape: a fence opened on an indented line whose lines fall back before the
closer.

**What a teacher can see change.** A publish plan no longer names a page that
is only shown as syntax; the site check stops warning about example "links"
into hidden pages, and a visible page mentioned only in code can now be called
an orphan — which is true, since the site has no link to it; the links answer
lists the ICS4U traceback pages' links in full; a new TEJ2O course's lab page
renders. No sentence changed and no trail event was added: no line records
which links a reader followed, and the lines that carry a count of links
rewritten become more correct, not untrue.

**Rejected**, with the reasons that travel:

- **Readers skip code, rewriters do not.** Two definitions of a link again: a
  rename plan would count links publishing does not follow, and a folder
  rename would edit an example the teacher wrote (`PageReferences` already
  refused that for fenced code).
- **Recognising indented code.** 0 shipped links sit in it, and doing it
  properly needs list-container tracking in three languages. Obsidian writes
  nested lists with tabs, and an "indented after a blank line" shortcut drops
  links from loose nested lists — silently, in the direction that leaves
  pages unpublished. The case "an indented line in a list is not code" pins
  it.
- **Treating HTML `<code>` as code.** Quartz draws a link inside it, so the
  site HAS that link; skipping it would leave a linked page unpublished.
- **Each platform keeping its own stripper.** That is how three came to
  disagree. One written rule and its cases, one implementation per language.
- **A real Markdown parser in the app** (swift-markdown, cmark). Nothing like
  it is shared by Swift, Python and C#, so the three would drift at exactly
  the edges the contract pins, and it is a dependency to vendor and sign. The
  measurement used one — remark — to JUDGE the portable rule, which is the
  right place for it.
- **Leaving TEJ2O alone and matching CommonMark's container rule**: the list
  tracking rejected above, to "correctly" hide seven links on a page whose
  author plainly meant them.
- **Stripping `%%` comments in the same change** — not this question and not
  measured for its effect on publishing then; done since, measured, as
  [#331](https://github.com/russellgordon/plantoir/issues/331) (below).

**Not covered, on purpose — readers of one fixed shape, not of links in
general, named so nobody has to find them again** (from the implementation
review): `AssistCurriculumMentions` asks whether a page
already says `[[A1.1]]` with a plain text search, so an example of it in code
counts as "already there" and the real mention is not added; and
`build_site.rewrite_section_wikilinks` rewrites a section-path alias link in
the BUILT copy only, so an example in code is displayed shortened and the
teacher's file is untouched. Each would take the mask in a line; none has
shipped content that reaches it.

This list used to open with the front page's class line —
`SectionIndexPointer` and its build twin `build_site._class_embed_target`,
"0 of the 89 section front pages hold a fence". #397 made it matter: Preview
now ASKS whether to show today's class there, and a class line parked in a
`%%` note (the shipped front pages carry one right under the embed) was read
as the embed, so the question would call the page "already showing" today's
class, or Yes would rewrite a line nobody sees and report success. Since
2026-09-30 both take the mask (`SectionIndexPointer.classLine` over the page
below its frontmatter, in UTF-16; the build's `_date_pages_from_their_classes`
over `post.content`), measured red→green by two
`sectionIndexPointer.dateCases` and three pointer cases —
`documentation/09-mac-app.md` → "Today's class on the front page (#397)".

#### A comment is never a link (#331)

**The rule** (`shared-rules.json` → `readingALink.whatIsAComment` and
`commentIsNeverALink`). Quartz v4.5.0 removes every `%%…%%` from the RAW page
before it reads anything (`ofm.ts:130`, in `textTransform` at `:160–163`), so
nothing written inside a comment is ever drawn — link, embed or example. Every
reader and rewriter now does the same, in the same order:

1. **Comments first**, over the page as written: a `%%` opens a comment that
   closes at the NEXT `%%`, across lines, whether or not either sits in code;
   a last `%%` with no partner is text. (So `%%` inside inline code still
   opens a comment, as it does in Quartz.)
2. **Then code** — the #313 rule, unchanged — found in the page WITH EVERY
   COMMENT REMOVED, and mapped back to the page's own offsets: a range
   `[s, e)` of the stripped text becomes `[origin[s], origin[e-1]+1)`. The
   stripped text never leaves the function, so no rewriter can write it back.
3. **A link is not a link** when its `[[` (or the `!` of `![[`) starts inside a
   comment or inside code, and the search resumes where that range ends.

On the mac: `MarkdownCode.commentRanges(in:)`, `ranges(in:)` (code only,
found after comments are removed, in UTF-16 throughout — `%` is ASCII) and
`notALinkRanges(in:)`, the merge, which `WikiLinkRewriter.linkMatches`,
`FolderPathRewriter` and `PageReferences` use — so publishing, dating, the
site check, the links answer, copying, renames and insertion all agree. The
build's twin is `markdown_code.py` (`comment_ranges`, `code_ranges`,
`not_a_link_ranges`, and `matches_outside_code`'s default mask).

**The trap, and the reason `ranges(in:)` still returns code only.** The
curriculum markers `%%curriculum-start%%` / `%%curriculum-end%%` ARE
comments — Quartz pairs lazily, so each marker is a whole comment and the
block between them is NOT inside one. A reader that asks "is this MARKER in
code?" must not see them masked, or every block is skipped and the coverage
map goes empty while the build succeeds. So the two questions stay separate,
and `readingALink.cases` → "the curriculum markers are comments, and what
sits between them is not" pins it.

**Measured** in Quartz's own order (comment removal, then remark-parse 11 +
gfm 4) over all of `support/`: of 39,570 matches, 37,337 are plain links,
1,139 in inline code, 750 in fenced code and **344 inside a comment** — all
in skeletons, naming What This Site Can Do (294) or Help Sessions (50), and
every reader before #331 followed them. 100 page-to-page edges existed only
inside comments, none from a class page: no class page of 3,258 in the
payloads, 600 in the skeletons and 86 in the example course reaches fewer
pages, and both targets keep plain links, so check_section gains no orphan.
The rule agrees with Quartz on all 39,570 and on all 21 matches in the 12 new
cases, and changes none of the 40 existing ones.

**Cases:** `readingALink.cases` 40 → 52; one each in
`followingLinks.publishing` (an answer key named in a teacher's note is not
published), `renamingTheUnitWord.linkCases`, `specialNames.renameFolder.linkRewriting`
(Windows goes red on it until it masks comments) and
`copyingAPageBetweenCourses`.

**Rejected:**
- **Finding code on the page as written (R1)** and masking comments too. It is
  simpler and agrees with Quartz over the whole corpus, but gets two of the
  twelve cases wrong: a fence opened inside a comment is read as a real fence
  and swallows the link after it, and a backtick inside a comment pairs with
  one after it and hides a real link. The cases decide, not the corpus.
- **Rewriters that keep updating links inside comments**, so a private note
  stays accurate: two definitions of a link again, and a rename plan counting
  links publishing does not follow. Obsidian is believed not to index links
  inside `%%` either — NOT measured.
- **Treating a curriculum block as one comment**: Quartz pairs lazily, and the
  block's contents are on the site and are links.

**Found on the way:** AVI1O's and TEJ4M's `Tasks/_DUPLICATE ME.md` wrote
"%%" in the prose of their teacher note, which closed the comment early and
put the rest of the note on the site of every copy a teacher published (new
courses only; the lint now refuses an odd `%%` count); and three template
notes told teachers a link in a comment "still counts as a link everywhere
else" — false since #331, and corrected.

#### Markdown-style links to pages (folded into #325)

Until bundle B the walks — publishing, the unpublish referrer test, the links
question, check_section — read wikilinks only. `AssistSectionGraph.everyLinkAsWritten`
now also reads `[text](Notes.md)`, `[text](Unit%202/Quiz%201.md#part-a)` and
`[text](<Unit 2/Worksheet 2.md>)`, each shape by ONE of `FolderPathRewriter`'s
two patterns, through the same code and comment mask, in page order among the
wikilinks. A destination is cut at `#` or `?`, percent-decoded, and resolved
by its last component like a wikilink; one with a scheme (`https:`,
`mailto:`), one starting `//`, or a bare `#heading` names no page. Rule and
cases: `shared-rules.json` → `followingLinks.markdownStyleLinks`, +2
publishing cases, +1 unpublishing case; the build's link check reads the same
(`_links_as_written_in_order`). Measured at one local Markdown link in
`support/` (ENL1W's, itself dead, now a wikilink). **Not done:** a page rename
does not rewrite a Markdown-style link.

##### On Windows (#359, 2026-09-30)

`WikiLinks.PageLinks` reads the wikilinks `Parse` reads and then the two
Markdown shapes, using the folder rename's OWN two patterns
(`FolderPathRewriter.MarkdownLink` / `AngleLink`, now internal rather than
copied) through `MarkdownCode.MatchesOutside`. Publishing, the unpublish
referrer test, `LinkGraph` (so check_section) and the links answer read
through it; the rewriters do not. check_section now names TEN links into
hidden pages and counts the rest, the build's number
(`siteHealth.linksIntoHiddenPages`, run by `LinksIntoHiddenPagesContractTests`);
it named fifteen before.

### No booleans, and separate verbs

There is no single `set_visibility(publish: true/false)` tool. Publishing and
unpublishing are **separate verbs** with separate names, because a boolean is
a coin flip under pressure and a verb is not — which is precisely the failure
that vetoed both 3B models.

**And "publish this page" can correctly do nothing.** Whether a page is already
published is decided by what the BUILT SITE does with its flag, not by whether
the line reads `true` — so `publish: maybe`, `publish: on` and `publish: true
# covered Tuesday` are all pages students can already see. Asked to publish one
of those, the assistant answers `AssistWording.alreadyPublishedOne` (in
`contracts/assist-wording.json`) and leaves the
file exactly as the teacher wrote it: tidying the value would be an edit nobody
asked for, in a file Obsidian very likely has open. Asked to HIDE the same
page, it changes and the odd value goes. Settled 2026-09-18 (issue #140); the
measured table is
[08 → Whether students see a page](08-course-config-reference.md#whether-students-see-a-page).

A value the assistant cannot read at ALL — `publish: !!str false`, a value on
the line below the key, an anchor — is a different case, and it is not left to
the reporting collapse: such a page is always treated as needing a change, so
the flag is written out in full and the page really does end up published.
What Plantoir still does not do is TELL the teacher that the value it found was
one it could not read; it simply writes a plain one in its place. That sentence
is the only part of the "say when we cannot tell" option still outstanding, and
08 says why it waits.

### No dangerous tool exists

There is no delete tool, no rename tool and no archive tool. Not "guarded by a
confirmation" — **absent**. A capability that does not exist cannot be reached
by a misrouted sentence, an odd phrasing, or text a model read in a page.
Asked to delete something, the larger assistant declines in 10 trials out of
10, because there is nothing in the list to pick; the smaller one misroutes to
`rebuild_preview`, which changes no page. Neither can delete anything, because
deletion is not a thing the list contains.

### Plan mode

*(The full treatment, including undo and how often the assistant backs up, is
in Part 6 → "Plan mode, undo, and how often to back up".)*

Every tool that changes a PAGE is, by default, wrapped in **plan mode**: the
assistant states what it understood and what it is about to do, and waits for
Go or Cancel. This is applied by Swift, from whether the tool has a `plan_`
twin — the model is not asked to decide whether something is risky.

Six writes have no twin and no plan, deliberately (`tools.planTwinsNote` said
"four" until #343):
`rebuild_preview` (changes no page), `undo_last_change` (is the remedy),
`cancel_scheduled_deploy` (re-scheduling is the remedy), and `deploy_section` —
which instead waits on its own separate approval, in the teacher's words and
naming the real destination, whether or not plan mode is on. Deploying is the
one act that reaches students, so it never rides on a general setting. The
fifth is `back_up_course`: not among the local model's tools, but reached in
the window by the card "back up this course" as well as over MCP, it writes a
zip beside the course, changes no page and is its own safety net. The sixth is `typeset_pdf`
(#1254, MCP only), which makes a PDF outside every course. `AssistPlanModeTests` pins all six, walking every write
on the whole surface since #327 (it used to walk the twenty-two in `tools`,
and the one write whose twin was named wrong — `add_curriculum_mentions` — was
in the other ten).

Plan mode can be turned off in Settings. With either assistant, after fifteen
accepted plans a card offers, once, to stop asking (#1220).

### The model's list is shorter than the server's

The same tools are also served over **MCP** (the Model Context Protocol), so
Claude Code can drive exactly what the built-in assistant drives and the
safety rules cannot drift between the two clients. (Since #457 batch B there
is a third, with no model at all: the Section menu — see "The Section menu, a
third client".) The app answers this
itself — `Plantoir.app/Contents/MacOS/Plantoir --mcp-stdio <working-folder>` —
rather than shipping a second binary.

One thing to KNOW about that process, recorded 2026-09-10 when renaming a
course's word for a unit made it matter: the MCP server reads the working
folder ONCE, when it starts, and never reloads it. A Claude Code session left
open across a change made in the app — a folder rename, or the word for a
unit going from "Unit" to "Module" — keeps the course as it was and goes on
writing "Unit N" pages until it is restarted. The in-app assistant does not
have this problem, because it shares the window's own courses and the
configuration is updated in memory as it is written to disk. Windows'
`plantoir-mcp.exe` has the same exposure. Nothing here re-reads on a timer,
deliberately: a server that silently swapped its courses under a conversation
would be worse than one that has to be restarted.

Claude Code is offered a **longer** list than the local model: 46 tools
against 13 — the twenty-three that exist (twenty-two until #610 added
`open_in_obsidian`, which the local model is NOT shown; see "#610: Open in
Obsidian from the assistant"), plus twenty-three served only over MCP
(#209's three How I Teach tools and #96's start-of-year pair, both 2026-09-26;
see "Getting a section ready for the start of the year" below).
(Windows' separate `plantoir-mcp.exe` serves 44 — 40 since #340 brought the How I
Teach tools there on 2026-09-30, 42 since bundle 6a's start-of-year pair, 43 since
#690 added `open_in_obsidian` (served and refused there, as here), 44 since
#1243's `read_guide` — the same tools as the mac since #1244; "The two MCP surfaces are not the same
product" below names them. [Issue #66](https://github.com/russellgordon/plantoir/issues/66),
which recorded the gap when the counts differed, is closed.) Six of the extra ones ask for judgement about meaning — reading the
curriculum and deciding which expectations a page addresses, and reading or
drafting the teacher's How I Teach page (#209, "Telling an outside assistant how
the course is taught") — which a large model does well and a 4B model does not. Anything shown to the local model has
been measured against it, and a unit test pins the count so the list cannot
grow by accident.

The thirteen the local model sees:

| | |
|---|---|
| **Read** | `list_pages`, `read_page`, `check_section`, `read_remembered_timetable` |
| **Publishing** | `publish_class_on`, `publish_pages`, `unpublish_pages` |
| **Site** | `rebuild_preview`, `deploy_section`, `schedule_deploy`, `cancel_scheduled_deploy` |
| **Schedule** | `add_next_class` |
| **Recovery** | `undo_last_change` |

**`schedule_deploy` asks one question of macOS, and only from the app's own
window (#212).** Once a deploy is set, the in-app assistant — like the
scheduling sheet — calls `ScheduledPublishNotice.askPermissionIfNotAskedYet`,
so the first time a teacher schedules they are asked whether Plantoir may tell
them, with a notification, how the run went. It is skipped when `surface ==
.mcp`: an outside assistant's process has no window to explain the question, so
a teacher who schedules ONLY that way is never asked and never notified (a known
limit, `documentation/07-deployment.md` → "When nobody is looking"). No tool's
description, schema or result changed; the tool-surface hashes are the same
before and after.

---

## Part 5 — How it is measured

None of the choices above were made by taste. The routing suite (results in
`research/ai-assist/thirteen-tool-surface-results.txt`) sends 42 phrasings — including deliberately informal
ones, typos, out-of-scope requests and every phrasing the assistant's own
window offers as a suggestion — through the real tool surface, ten trials
each, and scores what came back.

Most recent run, Qwen3 4B against the shipping 13-tool surface:

| Measure | Result |
|---|---|
| Suggestions the window offers, routed correctly | **110 / 110** |
| Polarity inversions (publish when told to hide) | **0** |
| Malformed calls, wrong course, invented dates | **0** |
| Median warm reply | **0.53 s** |
| Prompt size | ~2,650 tokens |

The suggestion cards in the assistant window are not decoration: they are
phrasings that have been *measured*, word for word — 110/110 over the eleven
the suite carries. The window offers nine of them today, two reworded since
that run; both reworded shapes are matched in Swift before the model is
reached, so the wording change cannot cost a misroute. A card offering
something the model is unreliable at would be worse than no card at all, so
one was removed for exactly that reason.

### Re-measured on Metal after the system prompt changed

The system prompt gained two sentences on 2026-08-24 (`0a9aae83`) on the
strength of numbers taken on **Windows, in a container** — the folder's index
classifies that run so, and its 1-192 s per-call latencies are a CPU profile,
so the "Vulkan" in issue #117's title belongs to the tweak's own before/after
(`conversational-residue-results.txt`, Windows NATIVE) and not to the 72% it
set out to improve. Issue
#117 re-measured it here. Full conditions, thresholds and per-probe tables in
`research/ai-assist/metal-routing-results.txt`; the summary, 29 probes on the
shipping 13-tool surface, M4 Pro, llama.cpp b10435 native with Metal, each
tier at its own context size:

| | Qwen3 4B (`.large`) | Qwen2.5 1.5B (`.small`) |
|---|---|---|
| All 29 probes, shipped prompt | **271 / 290 (93%)** | 208 / 290 (72%) |
| The same, with the pre-2026-08-24 prompt | 270 / 290 (93%) | 199 / 290 (69%) |
| The eleven promise-card probes (**Windows'** `ExampleRequests`, not this app's shelf) | **110 / 110** | 90 / 110 |
| Polarity inversions | **0** | **0** |
| Tool calls whose arguments were truncated (suite body, `max_tokens` 256) | **0** | 12-19 per 290 |
| The same under the app's own body (which sent no cap then — before #166) | **0** | 3 per 87 |

Three things to take from it — and one that is not in the table: on this same
suite the 4B scored **280/290 with the Windows-comparable 18 at 180/180** in
August, and the whole difference is two probes, one of which (`read`, answered
with `check_section` where it used to answer `read_page`) is unexplained by
anything measured here. That is issue #167. (**Answered in code since
2026-09-25** — re-measured across six courses and fourteen dates, the probe
turned out to be the lucky member of a family the model gets wrong on both
tiers; see "'What does this page link to?' is answered in code" in Part 3.)

**The 2026-08-24 change is neutral on the tier this Mac runs** — 28 of the 29
probes give the identical tool with the old wording and the new one — and the cluster it was written for was never present
here: "I posted Unit 2, Day 3 by mistake. Make it a draft again." is
`unpublish_pages` 10/10 in every arm of both models, before the tweak and
after it. **On the small tier it did buy something**: the older wording let
the model DECLINE a plain hide request 6 times in 10, where the current one
declines once.

And **the two tiers are not two grades of the same thing**. This matters more
widely than "old Macs": the smaller assistant is a CHOICE any teacher can make
on any machine (`contracts/shared-rules.json` → `assistantModelChoice`), and
because it is comfortable on essentially every Mac — 1.75 GB against a third
of physical memory — picking it raises no caution at all. The small one is
solidly right on 19 of 29 probes and solidly wrong on 7, including every way
of asking for a deploy at a time — the mac's own shelf card "Deploy at 6:30
AM" routes to `deploy_section`, deploying immediately, 10/10 on the small tier
while the 4B gets it right 10/10 (issue #168). **That is still true of the
MODEL**, and since 2026-09-19 that exact sentence no longer reaches it: it is
a parsed family in `AssistCardCommand`, so the shelf's card is answered in
code. A teacher who phrases it some other way still meets the misroute, which
is why the same piece also made the immediate deploy card say that it happens
now — see "A time is a number, not a judgement" below. Confirmation before acting does
not turn that into a safe failure by itself: `assistantAsksBeforeChanging` is ONE
setting for both tiers and defaults on for both (`AssistantSettingsTests`
asserts it on a 48 GB machine), approval is per TOOL — `needsApproval: true`
on `deploy_section` and `schedule_deploy` and nothing else — and the tier only
changes the CAUTION a teacher is shown when they turn confirmation off
(`AssistModelLibrary.confirmationCaution`). A sentence here previously claimed
the small tier confirms and the large one does not; it never has.

**Something both platforms must know before quoting a zero.** Every suite in
`research/ai-assist/` that printed a `malformed tool calls: N` line USED TO
parse a tool call's arguments as `try: json.loads(...) except: args = {}`, so
a call whose argument JSON was cut off short was recorded as a call with no
arguments and never as a malformed one. Both suites that are run today —
`trimmed-surface-suite.py` and `teachers-say-suite.py`, the Windows-side one —
count it properly as of 2026-09-18, in shared Python, so a re-run of either
counts honestly. **What Windows must know is about results already taken:
every "malformed tool calls: 0" in the `teachers-say-results.txt` numbers, and
in the seven other older files, means "no HTTP errors" and nothing more.** All
nine carry a dated note saying so. `shipped-surface-suite.py` still has the
old shape and is left alone deliberately — it is marked HISTORICAL and cannot
be meaningfully re-run, because its probes name tools the app no longer has.
(`routing-suite.py` is the exception worth naming: it keeps the raw string as
`{"__unparseable__": …}` and labels its own line "runtime rejected", so it
never made the false claim — it simply has no count of the other kind.)

The mac WAS the platform exposed to the underlying fault: `AssistModelClient`
sent no `max_tokens` at all where Windows' `LocalModel` sends 512, so a
runaway here ran until the context was full. Closed by #166 — the mac now
sends the same 512, and both halves of what happens to a stopped reply are
described in "Step 1" and "Step 2" above. The rows in the table are from
before that change and stay as they were written; a re-run of the `--app-body`
arm reproduces them only with `--uncapped`.

**Windows was not fixed by that, and was until 2026-09-30.** Its cap bounded
the wait, but `LocalModel.Ask` returned `choices[0].message` and dropped the
rest of the response, so the finish reason never left `Ask` and a cut-off call
was acted on — MORE often than the mac ever met it, because that cap fires
where the mac's context used to. Parity bundle 5a (#196) carries the reason
out of `Ask`; see "The Windows half of the assistant chain" at the end of this
page.

The figures above are not a failure rate. The suite runs at temperature 0.1
(0 in the arms that copy the app's own request), which is near-greedy: ten
trials tell you whether a model systematically mishandles a sentence, not how
often a teacher would be misrouted. Re-running an identical arm an hour later
moved the total by 3-5 responses in 290.

**A harness divergence worth knowing, for whoever measures next.** The suite's
system-prompt constant writes ASCII hyphens where `AssistAgent.swift` — and
`AssistAgent.cs` — write em-dashes. Six characters, the only difference, and
every routing number in `research/` before 2026-09-18 was taken against the
hyphen form rather than the shipped string. Measured both ways on the same
server the same evening: 204/290 against 208/290, no stable probe moving by
more than 3/10, which is inside this suite's own run-to-run wobble. **So the
older numbers stand**, and neither app owes the other a change. The suite now
keeps `--prompt hyphen` as its default for comparability, offers
`--prompt shipped` which READS the literal out of the Swift, and asserts on
every run that the two differ by exactly those six characters — because the
comment that used to hold them together said "keep this in sync by hand".

---

## Part 6 — The design in full, and the reasoning behind it

Written while the assistant was built, and kept because a behaviour can be read
off the code while the reason for it cannot. Parts 1-5 are the tour; this is the
reference.

## The assistant's division of labour — the rule everything else follows

**The model picks which Swift function to run, and fills in its arguments.
Nothing else.** Every rule about what an action MEANS lives in code. If you
take one thing from this file, take this: it is what makes a small local
model viable, and every problem worth having came from violating it.

The split is measured, not aesthetic. Across the same runs the model:

- **misrouted five of the eleven suggested phrasings in EVERY trial** — it is
  bad at choosing;
- produced **zero wrong courses, zero wrong dates, zero type errors, zero
  invented dates** — it is good at filling in.

So take the choosing away wherever it can be taken, keep the filling in.

Three consequences that follow, each of which cost something to learn:

1. **Tools are coarse.** Given `resolve_links`, `set_publish` and
   `publish_section` separately, and asked to publish tomorrow's class *and
   everything it links to*, the model chose `publish_section` 8 times out of
   8 — skipping the link resolution. Perfectly consistent, and wrong. One
   `publish_class_on` that resolves links itself: right 8 of 8.
2. **Fixed phrasings never reach the model.** The card's unambiguous shapes
   are matched in code. If you reword one, update the matcher too, or the
   shortcut silently stops firing and the phrasing quietly starts being
   routed instead — it will look correct and behave worse.
3. **Absence is the guardrail.** There is no delete tool, so "delete the
   Unit 1 folder" cannot be honoured however confidently it is asked. Not
   judgement — no route.

### Rules belong in the tool, never in an argument

`publish_pages` and `unpublish_pages` used to take an `includeLinked`
boolean with no default, so the MODEL decided. That is the same reasoning
this design exists to keep out of the model, and a boolean is the thing that
inverted polarity on the 3B. It is gone, and the rules are now code
(on Windows too since 2026-10-01, #420 step (a), where it had lingered with a
default of false — "On Windows: the behaviour landed" below):

**Publishing always publishes the pages it links to.** Never publish a page
whose links lead somewhere students cannot see — that is the whole point.

**Unpublishing is NOT the mirror**, and this asymmetry is deliberate:

- unpublish the named page(s);
- also unpublish a linked page **only if that page is linked to ONLY by the
  page(s) being unpublished**. If anything else still links to it, it stays —
  otherwise you create the dead links the publish rule exists to prevent;
- **never** unpublish, whatever the link count: a folder's landing page
  (`index.md` — Concepts, Investigations…), any page in that section's **Key
  Links**, or any **Curriculum** page (`AssistCurriculumMentions.isCurriculum`:
  a folder the course declares in `curriculum_folders`, or any folder segment
  containing "curriculum" — #614);
- **and never take another CLASS page down by following a link** (#201,
  2026-09-26) — a STOP in the walk rather than a fourth exclusion, the same
  stop publishing makes; a visible class that stays is named in the plan
  with "it is a class of its own". See
  ["Unpublishing stops there too (#201)"](#unpublishing-stops-there-too-201).

The plan should say what it **kept** and why — "Ohm's Law stays: Unit 3,
Day 2 still links to it" — not only what it removed. A teacher needs to see
the tool reasoned about it, or they will check by hand and the rule has
bought nothing.

#### Never ask the model for something the window already knows

The tools take `course` and `section` as arguments, and for a long time the
model filled them in. It should never have been asked: the assistant window is
opened FOR one section and its title says so.

The failure this produced is instructive because it is not a stupid one.
**"Unpublish Unit 4, Day 12" was read as section 4**, and the teacher was told
their course has no Section 4 — a perfectly reasonable misreading of a page
name that begins with a number, and one that no amount of describing the
argument would prevent on the next page name that does. It happened more than
once before it was fixed.

So the agent takes the SECTION back before anything runs. It cannot cost
routing accuracy, because it changes nothing the model reads — only what is
done with what it said.

**The COURSE is a different question, and answering it the same way was a
mistake that shipped from v1.1.0 to 2026-09-19** (issue #202, the mac half of
#180). Overwriting the course too meant that "publish MCV4U's class", typed in
a VVH2O window, published a VVH2O class and told the teacher it had. **A
failure that reports success is the one kind a teacher cannot catch**, and it
is worse than the lost turn the binding was invented to prevent. Windows never
had it: each of its IN-APP assistant sessions is locked to one course
(`AssistWorkspace.Course` throws an `AssistRefusal`; the outside doors are not,
since #430 — `courseIsNamedInTheGreetingOnly`), and Russell decided on
2026-09-19 that Windows' answer is the one both apps should have.

**What is BOUND, and what is GUARDED.**

- **The section is bound**, always, to this window's — whether the model named
  one, named the wrong one, or left it out. An absent one counts because no
  tool reads an omission as "every section": all twelve local tools that take a
  section require it, so a call that left it out used to reach the runner with
  nothing to locate and come back with `There is no course called ""`, a
  complaint that reads as though the teacher's sentence were the problem.
- **The course is guarded.** Absent, it is filled in with this window's.
  Matching case-insensitively, it runs — and it runs in the WINDOW's spelling,
  because `AssistToolRunner.explain(call:)` prints the code verbatim on
  `schedule_deploy`'s approval card, so keeping the model's casing would put
  "deploy ics3u Section 1" in front of a teacher about to press Go. Anything
  else and **the turn is refused**: `AssistAgent.think()` returns before
  `messages.append(reply)`, which is above everything that could act — no
  settling, no plan twin, no approval card, no tool. "Nothing ran" is true by
  construction there rather than by inspection.
- **Both are gated on the tool's OWN SCHEMA** declaring the argument, never on
  a list of tool names. Today the two would agree — twelve of the thirteen
  local tools declare `course` and `section`, and `undo_last_change` declares
  neither — which is exactly when a hand-kept list looks harmless and starts
  rotting. `undo_last_change` is untouched by all of this BECAUSE the gate
  reads the schema.
- **The refused turn is wound back** out of the conversation sent to the model,
  through the same `windTheTurnBack()` the cut-off gate uses (#166). The model
  runs at temperature 0, so a sentence left in front of it produces the same
  refusal on the next turn, and an assistant that reliably repeats its own
  refusal is worse than the fault it replaced. What the teacher SEES keeps
  their sentence, as on every path.

**Two sentences, not one**, in `AssistWording`: `askedAboutAnotherCourse` when
that course is in this working folder, and `askedAboutACourseThatIsNotHere`
when it is not. The first ends by telling the teacher to open that course's
section in Plantoir; the second cannot, because there is nothing to open, and
advice that cannot be followed is worse than none. Both say **nothing was
DONE** rather than nothing was CHANGED — the refusal fires on the four reading
tools as well, and "I haven't changed anything" answers a question nobody asked
of "what pages does MCV4U have?". **The first sentence names that course the
way the WORKING FOLDER spells it** — a teacher told to open "mcv4u" is being
sent to look for something their sidebar does not show, and it is the same
courtesy the window's own code gets on the approval card; the second carries
the model's own text, trimmed, because there is nothing else to show. Both
codes are trimmed of whitespace AND newlines, which is what
`AssistToolRunner.text(_:in:)` does before `locate` ever sees a value: a guard
that trims less would refuse `"ICS3U\n"` in an ICS3U window, losing a turn on
the teacher's own course. The trail line is
`assistant was asked about another course`, carrying both course codes and the
tool, never the argument values.

**Do this in the agent, not in the tool.** The same tools answer Claude Code
over MCP, where the course and section genuinely ARE the caller's to choose.
It is the window that is about one section, so the window is what binds them.
The runner gained one READING for this — `knownCourseCode(matching:)`, which
answers the one question the two sentences turn on and hands back the code that
goes into the first of them — and it is not the guard: it refuses nothing and
is asked by nobody but the agent.

**What was REJECTED.**

- **Overwriting the course**, as above: the fault being fixed.
- **Refusing only when the named course EXISTS in this folder**, and binding a
  code that names nothing to this window as a model slip. Tempting, because a
  code matching nothing cannot reach another course — and it leaves the door
  open on exactly the fault being closed: "publish MCV4's class" mistyped in an
  ICS3U window would publish an ICS3U class and report success. **The measured
  cost of refusing instead is negligible.** `research/ai-assist/`, counted
  per FILE rather than by arm (one line of Python counting `"course": "…"`
  over `*results*.txt`, so it can be re-run — a naive run returns **827 across
  seven files**, because two of the seven are single-turn experiments rather
  than routing runs and are not in the 686: `cache-restore-results.txt` (3, its
  own arm's ICS3U) and `token-cap-results.txt` (1, its own arm's VVH2O)):
  `trimmed-surface-results.txt` holds the only wrong course
  values anywhere — 16 `ICS3U` and 3 `ICS2O` against 118 correct — and its arms
  1–2 are the ones run WITHOUT `--real-course`, so the model was shown a
  placeholder code in the schema and echoed it. Everywhere else the value is
  always that arm's own course: `conversational-residue` 228,
  `macos-native` 358, `promise-card` 73, `shipped-surface` 27 — **686
  responses, 0 wrong course codes.** (#202's plan and its review quote the same
  fact with arm attribution instead: 634 responses taken with `--real-course`,
  0 wrong.) The
  app is always in that configuration: `AssistAgent.toolDefinitions` maps
  `namingTheRealCourse(courseCode)` over every definition, so the local model
  never sees a placeholder. (The tally script left in the scratchpad for #202,
  `p202_tally2.py`, cannot be cited for this: its `course=([A-Z0-9]+)` regex
  captures `T`/`F` out of `real-course=True` and reports the arm as course
  "T". Count per file.)
- **Allowing READS of another course.** Four of the thirteen local tools read
  (`list_pages`, `read_page`, `check_section`, `read_remembered_timetable`), and
  a rule that held only for writes is one a teacher cannot predict, because
  they cannot tell which tool the model picked. Windows' course lock applies to
  everything; so does this.
- **Refusing when the TEACHER'S OWN TEXT names another section** ("…in section
  2", typed in section 1's window). Considered on Windows for #180 and dropped
  there. The brief for v1.2.0 is to converge, not to invent; the section is
  simply bound.
- **`appliesOn: ["mac"]` on the new trail event**, which would have kept the
  Windows suite green. The filter exists, and using it here would bless exactly
  the gap rule 5 was written for: Windows refuses this request today and writes
  no line at all.

**No routing re-measurement is owed, and that is evidence rather than an
argument.** The model reads exactly two things — `AssistAgent.systemPrompt` and
`toolDefinitions` — and all of this happens after it has answered. Three
commands come back empty on this change: `git diff` over
`AssistToolSurface.swift`, `git diff` over `AssistToolDefinition.swift`, and,
after `--write-contracts`, any change under `tools` or `toolSchemas` in
`contracts/assist-cases.json` — that last one being a byte-level readout of the
surface each client really sends.

The rule as DATA is `contracts/assist-cases.json` → `windowBinding`: a window,
the arguments the model wrote, and either the arguments that run or the
refusal. AUTHORED, preserved across `--write-contracts`, and run on the mac by
`AssistWindowBindingTests`.

Worth a sweep of your own surface for the same shape — with the correction this
change is: any argument the surrounding context already determines should be
taken back on the way in rather than described more carefully in a schema,
**unless getting it wrong would act on something else entirely**, in which case
the answer is to refuse and say so.

#### A corollary, learned the expensive way: do not fix routing with words

When a probe routes to the wrong tool, the tempting fix is a sentence in the
tool's description telling the model when NOT to use it. **Measure that
before you keep it.** We did, and it was worse.

The case: `publish_pages` takes an optional date range, and a typo'd "publsh
tomorows class … and the stuff it links to" chose it 10/10 with no page named
and an open-ended start date — one lesson turning into the rest of the term.
Adding *"NOT for one day's class — for a single day use publish_class_on"* to
the description fixed that probe and **broke three others**: "Publish Unit 2,
Day 3", a named page with no date in it whatsoever, went to
`publish_class_on` 10 times out of 10, and the window's own suggestion cards
fell from 110/110 to 90/110. A small model reads a sentence naming another
tool as a recommendation rather than a boundary, and it does not reliably
notice which half of a sentence applies to it.

The wording was reverted to the byte and the rule became a conditional in the
tool: an open-ended publish (no pages named, a start date, no end date) is
REFUSED, with a message saying to use `publish_class_on` for one day or to
give both dates for a stretch. Three properties make that better than the
sentence:

- it changes nothing the model reads, so it **cannot** cost routing accuracy
  and needs no re-measurement;
- it is exact, where a description is a hint;
- the refusal comes back as ordinary text, so the model corrects itself on
  the next turn rather than failing at the teacher.

Applied to publishing only. An open-ended UNPUBLISH hides work rather than
exposing it, the same backup undoes it, and a teacher clearing a section back
to a date is a real thing to want.

**The general rule: prompt text is a gamble that has to be re-measured across
the whole suite; a conditional is not.** If you change any description, re-run
every probe, not the one you were fixing — that is the only reason we caught
this instead of shipping a regression that looked like a fix.

#### And when you REMOVE a tool, audit the refusals that pointed at it

Cutting `remember_timetable` from the local list was right — dates the model
supplies are dates it may have invented — but it left three refusals saying
"record them with `remember_timetable` first". The model can no longer see
that tool. **A remedy naming something unreachable is worse than no remedy**,
because the next move available to a model that cannot follow the instruction
is to improvise the dates, which is the exact failure the removal was meant to
prevent.

Two things had to follow the cut, and only one of them was obvious:

1. The messages now name no tool. They say what is missing and that the app is
   asking the teacher — which also stays true over MCP, where the client's
   tool list is different again.
2. **Something else has to actually ask.** On macOS a schedule sheet collects
   dates (typed, from a file, or from a shared sheet link); the tool leaves a
   request and whichever assistant window is showing that section presents it.
   That sheet existed and was already attached to the window — the call that
   sets the request was simply never written, so nothing ever opened it. It
   looked finished from every angle except running it.

So: **if Windows has no equivalent way to ask, `remember_timetable` must stay
on its local list.** The cut is only safe because something else asks. And the
audit worth running after any removal is not "does the surface still route"
but "can every refusal still be acted on by the surface that receives it".

### What the assistant's window must BE — and what it need not look like

Decided 2026-08-16, in answer to "must the bubbles match?" — **no.** The mac's
bubble geometry (13pt insets, 17pt corner radius, Messages' grey and its light
blue selection) was measured against Messages on the same screen, and copying
those numbers onto Windows would produce something that looks like a Mac
application running in the wrong place. **Build a chat that looks at home on
Windows.** WinUI's own type ramp, its own spacing, its own accent colour. Read
the mac's chat sections below for what the arrangement has to achieve, and
ignore the numbers.

What is NOT negotiable is the shape of the interaction, because that is the
product rather than the platform:

1. **It is a CHAT.** Not a form, not a command palette, not a properties panel
   with a text box on it. A teacher types a sentence and gets a sentence back.
2. **Everything goes through the chat — input and output both.** No result
   appears only in a status bar, a toast, a dialog, or a log pane. If the
   assistant did something, the conversation says so, in the conversation.
3. **The one exception is confirming an action**, where buttons appear — as
   they do on the mac for a deploy or a plan. A teacher agreeing to publish to
   students should not have to type "yes" and hope it was understood.
4. **What the teacher chose with a button goes into their chat history**, in
   their own bubble, as though they had typed it. Reading back a conversation
   where the assistant asked, nothing answered, and something plainly happened
   is worse than not being able to read it back at all. The two contract
   scenarios "the deploy card is agreed to" and "the deploy card is cancelled"
   assert exactly this, so a suite can check it rather than somebody's eyes.
5. **A thinking indicator is a MUST.** The local model takes seconds and the
   toolchain takes minutes, and a window that sits still through either one is
   indistinguishable from a window that has crashed. The mac shows one
   indicator for BOTH thinking and running a tool, deliberately: a teacher does
   not care which of the two the assistant is busy with, and two indicators
   invite the question. It hides while a card is waiting for a button — nothing
   is happening then, the teacher is.
6. **Up and Down walk back through what was asked before, as a Terminal
   does — the SAME KEYS as the mac.** Not a per-platform choice: a teacher who
   learns Up on one machine and finds it somewhere else on the other has
   learned nothing. It is also a requirement rather than a nicety — it is how
   somebody re-runs the thing they just ran with one word changed. The
   semantics are in `contracts/assist-cases.json` under `promptHistory`: eight
   step-by-step cases, the key names, and the two situations where the arrows
   must instead do their ordinary job and move the caret (a box holding more
   than one line, and nowhere further to walk — pass the key on rather than
   swallowing it, because a key that silently does nothing reads as a dropped
   keystroke). The two cases that get missed: the half-typed line is put aside
   and handed back rather than lost, and typing ends the walk so Down cannot
   silently replace what was just written.

And the rule that governs all of it, from row 1 of the improvement log: **the
window never names the machinery.** No tool names, no model names, no tokens,
no containers. "The small assistant" and "the larger assistant".

### The parts of those four areas that could NOT be a contract

`shared-rules.json` carries the rules. These are the neighbouring pieces that
are each app's own, written here because "not in the contract" must never mean "nobody
mentioned it".

**Scheduled deploys — the mechanism, and one refusal that may differ.** Writing
a plist and writing a scheduled task have nothing in common, so only the
refusals are shared. But one of them is a genuine fork: the mac refuses
Cloudflare with no Account ID **because it can pass `--account` in the plist and
therefore has to ask once, up front**. If a Windows scheduled task still cannot
be handed an account, then Cloudflare is not schedulable there at all — and the
right answer is a refusal that SAYS so, not a task that fails at 06:30 in
silence. Check it, and record what you find here; the contract
case says which of the two you are looking at.

Two more that stay per-platform: the plan's own words (the mac's says what has
to be true of the Mac — awake, lid open, and that on battery it sleeps sooner;
"plugged in" was dropped by #521 because launchd runs the job on battery — and Windows, which dropped
it too with #547 because its task runs on battery, says it in its own words about a PC's sleep:
`ScheduledDeploy.OnBatterySleepsSooner`, "On battery, a PC goes to sleep sooner…", in the assistant's
plan, and the dialog's row says "plugged in" as advice since ruling 222.11 (`documentation/07-deployment.md` → "\"Plugged in, if it is a laptop\" removed (#521)")), and cancelling, which on the mac is
`launchctl bootout` plus deleting the plist.

**The sidebar filter — the empty state.** The contract says WHAT matches. It
does not say what a teacher sees when nothing does, because that is a view: the
mac shows a short sentence rather than an empty pane, and the rule behind it is
that an empty list looks like a broken app while a sentence looks like an
answer. Say something; the words are the app's own.

**The transcript — everything except the stripping.** What is stripped is
shared (a colour code is a colour code). How much scrollback is kept, when the
view follows the tail, whether it scrolls on focus — all per-platform, and all
different in WinUI.

**Curriculum — the plan, not the recognition.** What COUNTS as an expectation
is shared and must be, because `build_site.py` decides what ships and an app
that disagreed would report coverage the site does not have. What a coverage
plan SAYS to a teacher, and how it is offered, is the app's own.
Since #128 the code rule admits the College Board's `1.A` (skills) and
`CRD-1.A` (learning objectives) beside `A1.1`, so the assistant offers those
pages as a course's expectations too — they are what the second coverage map
counts. Since #614 it also follows a declared curriculum folder whose name
does not mention "curriculum" (an `AP CSP` folder has a map, and now its pages
are offered too): "A curriculum folder is the one the course declares, or one
named for it (#614)" above, and `curriculumRules.isCurriculumPage.note`.

### The working-folder path bar — reported missing in use, 2026-08-16

The bar under the sidebar that reads "Working folder: … › … › Courses". On the
mac it does four things; on Windows the `BreadcrumbBar` currently does one, and
the difference was found by a teacher using it rather than by any test, which
is the point of writing it down now.

| What | mac | Windows today |
|---|---|---|
| Click a crumb | selects nothing — see below | **reveals it in File Explorer** |
| Double-click a crumb | opens that folder | nothing |
| Right-click a crumb | menu: **Show in Finder** / **Open Folder** | **no menu at all** |
| Hover a crumb | tooltip with the full path | nothing |
| Each crumb shows | the real folder icon + display name | name only |

**The two actions are genuinely different and a teacher wants both.**
*Revealing* opens the folder's PARENT with the folder selected — it answers
"where does this live?". *Opening* opens the folder itself — it answers "what
is in it?". Collapsing them into one gesture loses the other question, and
which one survives is arbitrary. The gestures follow the host file manager
deliberately, so a teacher who has used Finder or Explorer already knows them:
double-click opens, right-click offers both.

**Every crumb is live, not just the last.** That is how a teacher reaches the
folder ABOVE their working folder — to make a sibling, or to see where things
sit — without leaving the app to go and find it.

The testable half is in `contracts/shared-rules.json` → `workingFolderPathBar`:
the crumb list (every ancestor, root first, folder last — on Windows starting
at the drive rather than at `/`), the two actions with each platform's label,
and the gestures. The labels differ on purpose: "Show in Finder" against
"Show in File Explorer".

**Where the crumbs SIT, which took two goes to get right.** The bar has two
rules and they are one rule seen from each end: a path too long for the space
shows its END (`tooLongForTheSpace`, 2026-09-05 — an iCloud path runs through
`~/Library/Mobile Documents/com~apple~CloudDocs/…`, so the last crumb is the
only one that differs between a teacher's folders and it was the one lost), and
a path that FITS starts beside the label (`fitsInTheSpace`, 2026-09-09, issue
#145). The second was written four days after the first, because the first
BROKE it. The mac's bar was then a horizontal `ScrollView` (it is the last
of three forms now — see below); a scroll view fills whatever width it is given,
so once the content was anchored at the trailing edge, a short path was pinned
to the far end of the window with the label stranded at the other — reported from a screenshot, on every window, for four
days.

**The shape of that mistake is worth more than the fix**, because it is not
about SwiftUI: a greedy container handed an alignment meant for the OVERFLOW
case applies it just as happily to the case that fits, and the case that fits is
the ordinary one. The fix is to prefer the natural-size form —
`ViewThatFits(in: .horizontal)` on the mac, choosing the plain row and falling
back — through the collapsed row added the same day, below — to the scrolling
one. It lives inside `FinderPathBarView` rather than at a
call site, which matters: the folder picker had already met this and wrapped its
own copy in a `ViewThatFits`, so the knowledge existed in the repository while
the window's bar went on being wrong, and a third caller would have inherited
the bug again. Windows is not affected, and the reason is documented rather
than inferred: `MainWindow.xaml` puts a `BreadcrumbBar` in a `*` column, and
Microsoft's page for that control says it "displays each node in a horizontal
line" and that "if the app is resized so that there is not enough space to show
all the nodes, the breadcrumbs collapse and an ellipsis replaces the leftmost
nodes" — both halves of the rule. That is the platform's control being right,
not a decision anyone made, so a surface that ever replaced it with a
hand-rolled `ScrollViewer` of crumbs would need `HorizontalAlignment="Left"` on
its content and would meet exactly this.

**What "shows its END" LOOKS like, decided by watching Finder rather than by
taste.** Russell's instruction on 2026-09-09 was "no ellipsis on macOS, please",
with a screenshot of Finder's own path bar, and Finder was then measured at five
window widths before anything was written. It shrinks the middle names first;
then goes icon-only from the left, keeping the volume and the last crumb or two
named longest; and at its narrowest it clips the TAIL. The mac's bar now takes
the middle of that — every crumb keeps its icon and chevron, only the folder
itself keeps its name — and **two of Finder's behaviours are deliberately not
copied**. The intermediate step, names shrinking before they vanish, is
per-crumb width negotiation for a state a teacher passes through rather than
sits in. And the clipping is the very defect fixed on 2026-09-05: at 520 points
Finder had lost the folder's own name off the right-hand edge, which is what
`tooLongForTheSpace` exists to forbid. So when even icons and chevrons will not
fit, this bar falls back to its own end-anchored scroll rather than to Finder's
clipping — three forms, and `ViewThatFits` picks the first that fits.

**The ellipsis belongs on Windows and only there.** `BreadcrumbBar` replaces the
leftmost nodes with one, which is right on that platform because it is that
platform's control; putting it in front of a Mac teacher would be the same
mistake as saying "on this PC" to them, which is why the contract now records
the divergence beside the rule the way `specialNames.platformWording` does.

**A hidden name is not a lost one.** Every crumb keeps its tooltip, its
double-click and its context menu when collapsed, so hovering an icon still
says which folder it is — which is also why the collapse is safe to prefer over
scrolling: nothing becomes unreachable, only quieter.

**Pinned by measurement, not by eye.** A layout rule asserted in words is a rule
nothing runs. `PathBarWidthTests` proposes 1,400 points to the bar and reads
back the width it CLAIMS — the defect being precisely "claims all the width
offered" — the way `CloudSyncNoticeLayoutTests` reads height for the notice
above it. 175 points with the fix; 1,400 with it taken out, for a row that draws
in 175. A third case squeezes a long path to 320 and requires it to take all
320, so "ask for less" cannot be satisfied by a bar that clips instead of
scrolling. The collapse is checked the same way and indirectly on purpose, which
makes it stronger: a row that draws no ancestor names cannot change width when
those names change length, so two paths of the same depth — one with very long
ancestor names, one with short — must collapse to the SAME width while their
full rows differ. What that does NOT exclude, said rather than
hidden: a fixed-width truncation would pass it, since both paths' ancestors
would get the same room. What it catches is the regression that would actually
happen — SwiftUI squeezing the names variably as the space tightens.

**The general lesson, which is why this went unnoticed for months.** An
affordance that lives ONLY in a context menu is invisible to everything: no
screenshot shows it, no test on the other side asks for it, and the person
building the other app has no way to know it exists. When a change adds a right
-click menu, a double-click, a hover, or a keyboard shortcut, it needs a line
here **even though nothing on screen changed** — those are exactly the changes
a diff of the UI will not reveal.

### A second: the wizard's own answer keys, and the skeleton question

`course_config.json` carries two GROUPS of keys, and only one of them is the
settings form's. The other three are written once by the wizard, and
`setup_course.py` reads each as the DEFAULT for a question it would otherwise
ask:

| Key | What it decides |
|---|---|
| `use_skeleton` | Whether a course that is NOT TAKING a ready-made payload starts from its subject's skeleton — folders that suit the subject, four units of class pages to rename, placeholders saying what belongs where — or from nothing at all. |
| `prepopulate_example_content` | Whether one of the 38 ready-made courses is poured in. |
| `include_curriculum_pages` | Whether the curriculum pages written for this code come with it — taken with the payload, OR installed into the subject's skeleton when the payload is declined ([#251](https://github.com/russellgordon/plantoir/issues/251)). |

**`use_skeleton` was not written by the Windows wizard at all** (checked
2026-08-16; written since 2026-09-07, item 25). The Python then fell back to
its own default — `True` — so a Windows teacher got a skeleton and was never
asked. That is the question MOST teachers meet, because around 1,900 course
codes have a skeleton and no payload; only 38 have a ready-made course.

**Decided 2026-08-16: match the mac — ask the question and write the answer.**
The alternative was to always start from the skeleton and write
`use_skeleton: true` explicitly, which was defensible; the reason it lost is
that this is a real choice a teacher has, and the two apps should not differ on
whether a teacher gets to make it. Silence was never an option either way,
because the next change to that default in the Python would move Windows and
not the mac.

The mac writes each of these as `capabilityExists && teacherSaidYes` — for
`use_skeleton`, `hasSkeleton(forCode:takingExampleContent:numbered:) && startsFromSkeleton`
— so a stale `true` in an old config can never mean anything. The capability
half took the second argument on 2026-09-21
([#248](https://github.com/russellgordon/plantoir/issues/248)): it used to ask
only whether example content EXISTED for the code, which made it false for all
38 payload codes whatever the teacher chose, so declining the ready-made pages
wrote `use_skeleton: false` and the course arrived with empty folders. The
question is whether the teacher is TAKING the example content, and Windows'
`SkeletonCatalog.HasSkeleton` owes the same argument.

### A divergence flagged by sweeping, 2026-08-16 — checked again 2026-08-23, not present

`deploy.py` writes a marker the first time a section goes out —
`.netlify_sites/section<N>.json` or `.cloudflare_sites/section<N>.json` — and
both apps read it to answer "has this ever been deployed?". That answer decides
whether a scheduled deploy is allowed, because a FIRST deploy asks what to call
the website and nobody is awake at 06:30 to answer.

The mac reads the marker for the destination the course is configured for NOW.
This section originally warned that `AssistWorkspace.cs` accepted EITHER
folder — so a course deployed to Netlify and later switched to Cloudflare
would read as "already deployed" on Windows, letting a teacher schedule the
one deploy guaranteed to stop at a prompt in the dark. **Re-checked 2026-08-23
(item 7 above): that is not how the current code behaves.**
`DeployCommand.HasDeployedBefore`/`FirstDeployMarkerPath` are keyed by the
specific destination type, and every caller passes the CURRENT destination's
type — never both. A regression test
(`ScheduledDeployTests.ASwitchedDestinationIsNotConsideredDeployedJustBecauseTheOldOneWas`)
now pins exactly the switched-destination scenario this section described.

The rule and the paths are in `contracts/file-formats.json` →
`firstDeployMarkers`, including the third case: a folder deploy keeps no
marker at all and counts as always-deployed, because it asks nothing. That
file's `knownDivergence` field, which used to describe this Windows bug, is
now removed.

Worth knowing how this was found: not by a failing test, but by walking
`documentation/07-deployment.md` and asking which of its facts anything
verifies. Several of these contracts came out of reading the documentation
against the code that way.

### Two things to MEASURE on Windows rather than copy from the mac

Both are in the contracts, and both would be wrong to implement by reading the
mac's answer. They are small, and each is an hour that turns into a day when
skipped.

**1. Whether the browser needs `127.0.0.1` instead of `localhost`.**
`app-rules.json` → `linkRules.browserSafe` says the mac rewrites the preview
address before handing it to the browser. The reason is specific to Safari: it
tries IPv6 (`::1`) first for "localhost", the container publishes the port on
IPv4 only, and the failure reads to a teacher as "the server dropped the
connection" — not as anything to do with addresses. **Find out what Edge does**
before deciding you need the same rewrite. Open a preview, then try
`http://localhost:<port>` in Edge by hand. If it connects first time, drop the
rewrite and say so in a `mac` issue — that is a finding, not an omission,
and the contract should then note that the rule is mac-only. If Edge behaves
the same way, keep it and the contract stays as it is. **Still open as of
2026-08-23** — Windows already applies the rewrite (`OutputParsers.cs`,
`SectionDetailView.xaml.cs`), but with the mac's generic rationale copied into
the comment rather than a recorded Edge test. Low-risk to leave as-is; still
worth doing the hand test and recording the result either way.

**2. Which progress markers must match, and which each platform writes itself.**
`app-rules.json` → `markerOrigins` classifies twenty-eight. Nineteen come
from `scripts/*.py`, which both platforms run, and must match to the
character. Seven come from the launchers, which exist separately as `.sh` and
`.ps1` — those you write, and they already differ; since the native runtime
landed they do not even pair up, so `knownDivergence.macOnlyLauncherMarkers`
lists the mac phrasings a milestone here must never watch for. Two are
"elsewhere" (`Quartz v4` and `Done processing`, both Quartz's own output) and
want a human to look.

**This example is now WRONG and is kept only as a warning: an earlier version
of this section said "the mac watches for 'Setting up this Mac' where
`setup.ps1` prints 'Setting up this PC'."** `setup.ps1` printed that once, but
stopped the day Windows moved to a fully native toolchain (`4adcd5b`,
2026-08-19, "Native toolchain (no container)" in `setup.ps1`) — no WSL2, no
Docker, no one-time machine setup, no container to start at all. Nobody
updated `TaskMilestones.cs`'s launcher markers to match, and nothing caught
it for four days: `Setting up this PC`, `Building your website builder`,
`Ensuring container is running`, and `Starting container if needed` all sat
in the milestone lists matching text that could never appear again, so the
first two-to-three stages of most progress bars silently could never be
reached — fixed 2026-08-23, see item 5 above and `GUI-IMPROVEMENTS.md` row
352. **The lesson: "read your own `.ps1` files" is not a one-time
measurement, it is a claim that rots the moment those files are rewritten.**
`TaskMilestoneLauncherMarkerTests` (`ParsingTests.cs`) now reads the actual
`.ps1` files rather than trusting a milestone list frozen in C#, specifically
so the next launcher rewrite fails a test instead of silently stalling a
teacher's progress bar again.

**Do NOT copy the mac's launcher markers into your milestone lists.**
Read your own `.ps1` files and match what they actually print. This fails
silently in the worst way: the app does not crash, the progress bar simply
stops advancing part-way and then jumps at the end, which reads as a slow
build rather than as a bug — and the only way to notice is to watch a whole
deploy with the old and new bars side by side.

### Do not re-derive Plantoir's tests — read `contracts/`

**This is the section that saves you a day per sync.** Six JSON files, written
by the macOS binary, meant to be read by `Plantoir.Tests`. It started as the
assistant's contract and is now the whole product's:

| File | What it holds |
|---|---|
| `contracts/assist-wording.json` | Every sentence the assistant says to a teacher, with `{course}` and `{section}` where values go. **Count the keys rather than trusting a number here** — it was written as "nineteen" and there are forty-one. |
| `contracts/assist-cases.json` | The phrasings matched in code, the near misses that must NOT match, the three tool lists with approvals and plan twins, **the full tool SCHEMAS as a client sends them**, the scenarios, and the arrow-key prompt history. A scenario is `given` / `when` / an expectation: `given.saying` makes it a CONVERSATION rather than one turn, `when` is `approve`, `decline`, `say` (the last turn is ANSWERED, and a card there fails the case) or a tool name, and the expectation is `expectEvents`, `expectReply`, `expectTranscript` or `expectTranscriptContains`. The file's own `scenarios.note` is the authority; counts here rot. |
| `contracts/app-rules.json` | Launcher arguments per configuration, the validation a teacher reads, failure output turned into a sentence, whether a deploy must build first, the progress markers and where each one's text comes from, the preview's ports. |
| `contracts/schedule-rules.json` | Every accepted date form, how an ambiguous `08/09/2026` column is settled or asked about, what a pasted Google Sheet address becomes, and which day a word like “tomorrow” or “Monday” names. |
| `contracts/class-planning.json` | Which titles carry numbers, what the next class is called, and the ORDER renames must run in. |
| `contracts/course-management.json` | The three kinds of zip and how they are told apart, the section number offered next and the refusals, grade labels from a course code. |
| `contracts/file-formats.json` | Every `course_config.json` key with type and default, and the frontmatter that decides who sees a page — `publish:`, the legacy `draft:` that means the opposite, and the per-section keys. |
| `contracts/shared-rules.json` | What a scheduled deploy refuses and in what ORDER, what the sidebar filter shows, what is stripped from the launchers' output, and what counts as a curriculum expectation. |

An xUnit `[Theory]` with a `MemberData` source that deserialises these is the
whole integration. Nothing in them is macOS-specific: the sentences are the
product's and the sequences are the toolchain's.

**Why this exists.** Every wording change on the mac used to reach you as prose
in `GUI-IMPROVEMENTS.md` and a paragraph here, which you then retyped as tests
by hand — a day of it, and the sentences drifted the moment one side edited
without telling the other. They had been living in four places at once, and
three were already wrong: the identical deploy failure said "the output is in
that section's console in Plantoir" from one code path and "…that section's
window in Plantoir" from another, so which sentence a teacher got depended only
on whether a window happened to be open.

**How it stays true.** `Plantoir --write-contracts contracts` writes all three
files from `AssistWording`, `AssistCardCommand`, the tool surface and
`TaskMilestones`, and the contract tests run the same generator in-process and
fail when what is committed disagrees. A changed sentence therefore fails on the mac in the same
run that changed it, and reaches you as a **diff in `contracts/`** in the same
commit as the Swift. Verified by breaking a sentence on purpose: the suite
failed naming the key and the command to regenerate.

Under a file's "Wrote" line the command adds a line for each thing "Wrote"
alone would hide (#947): the whole file written sorted, with the reason (not
pretty-printed, a top-level key twice, or keeping its text would have changed
its meaning); one hand-written key sorted, because a line inside it is indented
like a top-level key; a generated key rewritten only in its form; or a
committed file that is not JSON, from which nothing was kept. It names the file
and the key, and a run that changed nothing prints the three "Wrote" lines
alone. What is written is the same as before. The remarks are
`ContractText.Written.remarks`. A key is generated or hand-written, never both:
`ContractTextShapeTests.testNoKeyIsListedAsBothGeneratedAndHandWritten` (#948)
fails when a name in `generated.keys` is also listed as hand-written in the
note of `assist-cases.json` or in `contracts/README.md`.

**The diff is how it travels; it is not how you FIND OUT.** Nobody reads a
folder of JSON for changes, so what you actually meet is your own suite going
red, days later and part-way through something else. The mac therefore opens a
`windows` issue in the same session (`CLAUDE.md` rule 3), and that issue — not
the diff — is the handover. Read it that way round: a red contract test means
go and look for the issue, and issue #146 exists because four of them were met
mid-task and read as nobody having said anything at all, while #70 sat open
naming every phrasing.

**What to know before you use them.**

- **Never hand-edit the GENERATED keys.** Those are readouts of mac code; the
  next regeneration overwrites your edit and the diff looks like vandalism.
  **`assist-cases.json` and `app-rules.json` each declare their own under
  `generated.keys`, and that is the list to read** — those two are the MIXED
  files, and the key marks where the generated half ends.
  `assist-wording.json` has none because it is generated in FULL and says so in
  its `note`; the seven authored files have none because there is no generated
  half to mark. This passage named `cardPhrasings`, `tools` and `milestones`
  until 2026-09-10, which was two keys of `assist-cases.json` plus one of
  `app-rules.json`, and left out both `toolSchemas` — the key carrying every
  tool's arguments, and therefore the one that moved when `back_up_course`'s
  signature changed — and `credentialRequests`. Two other places said the same
  three; a list of generated keys typed into prose is exactly the copy this
  whole folder exists to stop.
- **Name every key a regeneration moved when you write the `windows` issue —
  including the ones your REVIEW FIXES moved.** Learned from the same failure,
  and the timing is the whole lesson. `back_up_course` was built at 18:54 on
  2026-09-08 requiring `[course]`, exactly matching the tool Windows had had
  since August. Twenty minutes later a review fix (`65be722e`) gave it a
  `section`, because it had been filing the copy as the TEACHER's and
  `pruneBackups` would have kept every one for ever. #70 was opened at 19:52
  and described the FEATURE — the tool, its plan twin, its briefing
  persistence — which is what anyone writing up an afternoon remembers. The
  argument was not mentioned. Windows had the identical defect and found it
  only because the contract went red and somebody chased it, so what travelled
  unannounced was a defect FIX, which is the worst kind. Run `git diff
  contracts/` before writing the issue rather than working from memory.
- **Write it to the template.** `CLAUDE.md` rule 4 says what a `mac` issue
  carries — title and source, what it fixed and WHY (including what
  was rejected), numbers with the hardware they came from, the file and test
  names to look at, and whether the mac must match it or merely know. Something
  it must DO is a GitHub issue labelled `mac`; something it need only KNOW goes
  in the `documentation/` page that owns its subject. **A proposed contract case
  is an issue**, so the red mac suite it causes reads as a request.
- **You CAN propose an authored case.** `scenarios`, `nearMisses`,
  `promptHistory` and the case lists in the other files survive a mac
  regeneration untouched, so a behaviour you invent can be written as a case
  here — and the MAC suite will then fail until the mac implements it. That is
  the mechanism working, and it has been verified by doing it on purpose. Name
  the case so it reads as a proposal and open a `mac` issue for it, or the
  failure looks like damage rather than a request.
- **`expectEvents` is an ORDER, not a set.** Every incorrect ordering passes a
  test that only checks all three events occurred — which is exactly how the
  mac shipped a preview that stopped after the writes it was meant to protect.
- **The event names are the contract's own**, deliberately not Swift's. Map
  `stopPreview.begins` / `stopPreview.ends` / `deploy` / `write` /
  `startPreview` / `runLauncherDirectly` onto whatever each app calls them.
  Two `given` flags decide the interesting cases: `sectionWindowOpen: false`
  is the headless path (`Plantoir.Mcp`, and a scheduled deploy), and
  `previewRunning: true` is the case Windows once got wrong (it passes on
  both platforms now — `AssistScenarioTests` runs it with the flag).
- **An assistant's `startPreview` opens the FRONT page**, whatever the
  Preview setting says: only a teacher's own press of Preview can ask for
  the page last viewed (#504 on the mac, #514 on Windows;
  `shared-rules.json` → `previewStartPage.rule`), and the assistant's
  restart is one of the app's own loads, so it never changes the page
  remembered either.
- **Replies are NAMED, not quoted** — `wording.deployed`, not the sentence.
  Look them up in the wording file and substitute `{course}` and `{section}`
  yourself. A test that quotes its own copy of a sentence is how this problem
  started.

**What the contract CANNOT do, so you still write these tests yourself.**
The list is short but each item is a real gap, and a gap nobody names is a gap
both sides assume the other is covering:

| Not in the contract | Why not, and what to do instead |
|---|---|
| **Routing accuracy** | Whether the model picks the right tool for a sentence it actually sees is a measurement, not an assertion — it varies by model, quant and context size. Measured against a real `llama-server`; see [`research/`](../research/README.md). The contract can say "deploy now" never reaches the model; it cannot say what the model does with a sentence that does. |
| **Anything with platform mechanics** | How a preview is stopped (WSL2, ConPTY, port leases, container naming) is yours. The contract says a stop must FINISH before a deploy begins; it cannot say what finishing means on your side. |
| **That an await is really an await** | This is the subtle one. The ordering assertion only proves anything if your fake preview emits the stop as TWO events with a real suspension between them, as the mac's does (`stopPreview.begins` … `stopPreview.ends`). A fire-and-forget stop that happens to complete quickly will satisfy a single-event fake and ship the bug the ordering was written to catch. |
| **Transcript composition** | The scenarios assert that named lines appear IN ORDER, never that they are adjacent or last. After an approval the tool's own result is the final line on the mac, and your renderer may differ. Order is portable; arrangement is not. |
| **Anything visual** | Bubble geometry, toolbar disabled states, progress headers, window layout. The contract has no vocabulary for these and should not grow one — that is what an issue for the other platform is for (`CLAUDE.md` rule 2; `GUI-IMPROVEMENTS.md` until it closed on 2026-10-08), and what a screenshot settles in a minute. |
| **Launcher arguments** | That a Cloudflare course deploys to Cloudflare is enforced on the mac by one function (`DeployCommand.arguments`) and by a unit test, not by the contract. If your `Plantoir.Mcp` or scheduled task composes its own arguments, write that test on your side — the bug is silent, and the site simply appears on the wrong host. |

If you find yourself wanting to add one of these to the contract, the answer is
usually a second file rather than a stretched first one — `contracts/windows-*.json`
for behaviour only one platform has.


### The tool descriptions are measured, so compare against the contract

`assist-cases.json` → `toolSchemas` now carries the tool definitions **exactly
as each client sends them** — name, description and parameter schema, for both
the 13-tool local surface and the 44-tool MCP one, which both platforms serve
(#1244; `toolDescriptions` pins all 44). The mac's own test pins the sum: 23 the
runner has, and 21 only an MCP client is offered. What the two surfaces do and do
not share is item 41 and "The two MCP surfaces are not the same product" below.

The descriptions are the part to take seriously. They are measured artifacts,
not commentary: the "TEACHERS SAY:" phrasings came out of the routing suite,
and one added clarifying sentence in `publish_pages`' description took the
promise-card score from 110/110 to 90/110 and broke three probes that had been
perfect. A small model reads a sentence naming another tool as a
recommendation, not a boundary. **Steer with code, never with a description.**

Two things follow for a port. Compare its own schemas against these rather
than against a description of them — a drifted description is a routing change
nobody will attribute to a wording edit. And when you measure routing against
your own backend, take the surface from the contract:

```
python3 research/ai-assist/tools-from-contract.py local > /tmp/real-tools.json
python3 research/ai-assist/shipped-surface-suite.py 8099 10 /tmp/real-tools.json
```

The suites are plain Python over `http://127.0.0.1:<port>/v1/chat/completions`,
so they run anywhere a llama-server does. `routing-suite.py` is marked
HISTORICAL and hand-writes five tools; do not measure the shipping surface with
it.

### One description per tool (#114)

**Decided by Russell: one description per tool, the mac's text (2026-09-09),
pinned in the contract and served verbatim by both servers (2026-09-26).** The
pin is `assist-cases.json` → `toolDescriptions.descriptions`, every tool the
mac serves over MCP (32 when decided; 35 since #209's three How I Teach tools,
which Windows owes under #209 and then serves with this text), and it is **hand-written on purpose**. `toolSchemas` beside it is a
generated READOUT of the Swift, and a readout cannot fail when the code
changes: a mac edit to a measured description used to regenerate, go green
here, and turn red only on Windows weeks later — which is how #114 was found,
with 28 of the 32 full descriptions differing by 2026-09-26.
`AssistToolDescriptionContractTests` now holds every description the mac
serves (`mcpDefinitions`, and the local model's `definitions` through
`namingTheRealCourse`) equal to the pin byte for byte, so a mac edit fails
the MAC suite first. The two copies in one file are the
`credentialPrompts`/`credentialRequests` split `contracts/README.md` already
endorses; deleting the authored one as a "duplicate" deletes the protection,
and its `note` says so.

- **The local model is shown the same text** — only the example course is
  rewritten — **never a shortened copy.** Windows' `Briefly()` trim is what
  its router reads today (since #352, 2026-10-01, only for `publish_pages` and
  `unpublish_pages` — see "On Windows: measured, and moved" below); measured on the smaller assistant, trimming the
  contract text that way ties on the 29-probe suite but loses 40 control
  trials on teachers-say, so the decision is to stop trimming, not to trim the
  new text. (`research/ai-assist/description-convergence-results.txt`.)
- **Changing a description is a routing change: measure before it ships, on
  both platforms.** A platform that keeps its own text records it in
  `toolDescriptions.measuredDepartures` with the numbers, the hardware and an
  issue; a departure without numbers fails the mac suite.
- **Procedural sentences for an MCP client only** ("Only call this after
  plan_…", "CALL THIS FIRST…") do not go in a description. If Claude Code needs
  them, they go in the server's MCP `instructions` field, which the router
  never reads (`AssistMCPServer.instructions` on the mac).
- **Each server SERVES the pinned text and its suite checks equality; neither
  reads the JSON at launch.** Rejected: loading descriptions from the bundled
  contract at run time. Neither app reads a contract at run time today, and it
  would add a launch failure mode (a missing file is a server with no
  descriptions) to buy what the test already gives, while moving the text away
  from the Swift comments that explain it.
- **Also rejected:** pinning by hash (unreadable in review, and the text is
  what people argue about); leaving `toolSchemas` as the only copy; applying
  `Briefly()` on the mac too (arm C above, and it would move two descriptions
  the mac's model reads with the larger tier unmeasurable here).

**What the measurement said, on the smaller tier only** (M4 Pro, b10435; the
larger assistant was not on this Mac): against Windows' current router text
for the five differing tools, the contract's text scores level on the 29-probe
suite (160/220 the model sees) but spares a 10/10 cut-off runaway on "Put up
Unit 3, Day 2 … along with everything it points at", and scores 210/250
against 180/250 on teachers-say; 0 polarity inversions in any arm. **Count a
cut-off call as a miss** — the suite scores a truncated `publish_pages` as OK
by its name, and the app refuses it; that is the trap that would report the
convergence neutral.

**The veto Windows measures against, per TOOL** (their before/after, both
suites, pre-registered): (a) any polarity inversion AFTER that BEFORE did not
have vetoes that tool's new text — zero is a veto, not a tiebreaker; (b)
summing every probe whose expected tool it is, a net loss of 3 trials or more
keeps the tool's current text as a `measuredDepartures` entry, with a `mac`
issue asking whether the mac should move instead; (c) if the model-seen total
falls by more than 5 percentage points, stop and report before landing
anything. Per tool rather than per probe because on the mac's run the two
timetable probes swapped (10→0 and 0→10) and netted to zero. **Behaviour before
text**: `unpublish_pages`' pinned sentence promises a page another class still
links to stays put, and the result says which and why — a server that does not
keep such a page must fix the behaviour first or the sentence lies to the
router and to Claude Code.

**Hashes.** (After merging #209, `toolSchemas.mcp` is n=35 `777bf545…2fdcc54` — #209's own change, identical on `dev`; `local` is unchanged.) (Since #443, v1.4.4: four MCP-only descriptions say deploy for a deploy — `list_courses`, `re_date_classes`, `make_room_for_classes` and `plan_scheduled_deploy`'s `classes` — and `toolSchemas.mcp` n=37 moved `85bc3f80…05aa7639f` → `a7c0823d…ad04e1733`, measured before shipping as a proxy (`research/ai-assist/outside-assistant-descriptions-443-results.txt`: 70/110 both arms, identical); `local` n=13 is unchanged. `documentation/07-deployment.md` → "Deploy and publish: the two words".) The piece moved no byte the mac's model reads, and says so with the
form quoted above, before and after regenerating the contracts:
`toolSchemas.local` n=13 `46b965622213567d49aae523c70f9bcd2c9fd3d1c21279e167d0da2b2cd96cb6`,
`toolSchemas.mcp` n=32 `9bcc7eb7911d06009a70edef1db5721af4a52072726a31d0798662049cef36f7`
(`sha256(json.dumps(x, sort_keys=True, ensure_ascii=False))`). The hash that
will move is Windows' — its narrowed local surface and its MCP descriptions —
and that is theirs to measure.

#### On Windows: measured, and moved (#352, 2026-10-01)

**Behaviour first, and it was NOT the same.** Windows' `publish_pages` and
`unpublish_pages` take `includeLinked`, default FALSE, and the local model is
shown it; card phrasings send `false`. So the pinned `publish_pages` sentence
("the linked pages come by themselves — there is nothing to ask for and no way
to leave them out") and `unpublish_pages`' sweep promise are untrue there.
Those two descriptions did NOT move: they keep Windows' text, and the local
model still reads them through `Briefly()` (`AssistAgent.StillShortened`,
mirrored as `STILL_SHORTENED` in `narrow-tools.py` and pinned by
`NarrowToolsMirrorTests`). The behaviour is [#420](https://github.com/russellgordon/plantoir/issues/420), and the hold is recorded in `toolDescriptions.measuredDepartures` (two entries, issue 420);
`EveryDescriptionIsTheContractsOwn` fails the day either one matches the
contract, so the hold cannot outlive its record. (Since 2026-10-01 the
behaviour HAS landed and the hold is kept for a measured routing reason
instead — the next subsection.)

**The measurement**, pre-registered before the first request
(`research/ai-assist/windows-description-convergence-preregistration.txt`,
with a dated note binding ruling P2: ANY polarity inversion in AFTER blocks)
and recorded in `windows-description-convergence-results.txt`: this PC
(i5-8365U, 16 GB, Intel UHD 620, Windows 11 26200), llama.cpp b10435, the
smaller assistant (qwen2.5-1.5b q4_k_m) with the app's own flags; BEFORE = the
live narrowed surface, AFTER = the same schemas with the contract text in full
(`windows-description-arms.py`). Only three local descriptions differ
(`check_section`, `add_next_class`, `read_remembered_timetable`); the other
eight already equalled the contract after `Briefly()`. Ten greedy trials:
trimmed-surface EXC2O, model-seen 160→161/220; teachers-say 210→220/250
(`ctl cancel_scheduled` 0→10); trimmed-surface ICS3U 150→160/220
(`schedule a deploy` 0→10). 0 polarity inversions and 0 cut-offs in every arm;
no changed tool lost a trial. "card: undo" went 10→0, and it is answered in
code before any model reads it. Not measured: the larger tier, other dates,
and what Claude Code does with the new text.

**What moved.** `PlantoirTools` serves the contract's text for every shared
tool but those two (26 descriptions changed); `NarrowToLocal` stops
shortening them; the shipped local surface was re-dumped after the change and
is identical to the measured AFTER arm once parsed (the files differ only in how one em-dash is escaped). The procedure the old Windows
bodies carried for Claude Code (plan first and read it out; look at the
preview before deploying; a scheduled deploy needs the computer awake; send
the WHOLE timetable; `matching`; `publish:` vs `publishForSectionN:` vs
`draft:`; what undo can and cannot reach; back up before editing files
directly, which since #1243 is the first paragraph's job) moved, as decided, into the MCP `instructions` field —
`Plantoir.Mcp/McpInstructions.cs`, set as `ServerInstructions` — which the
local router never reads. check_section's fourth phrasing went with the rest,
and `TheTriggerPhrasingsAreTheContractsOwn` became
`EveryDescriptionIsTheContractsOwn` (full text, both directions of the hold)
plus `TheLocalModelReadsTheContractsDescriptionsUnshortened`.
**Rejected:** keeping `Briefly()` for every tool and trimming the contract
text (the mac's arm C lost 40 control trials on teachers-say); moving
`publish_pages`/`unpublish_pages` too because their routing would not have
moved (the sentence would lie to Claude Code); dropping the procedural
sentences outright (nothing would tell Claude Code to plan first).

#### On Windows: the behaviour landed, the text was measured and stays (#420, 2026-10-01)

**Step (a), the behaviour.** `includeLinked` is gone: `AssistWorkspace.PlanPublish`
always takes what the named pages link to (transitively, stopping at a
class) and the unpublish sweep was already unconditional; the four tools
(`publish_pages`, `unpublish_pages` and their `plan_` twins) no longer
declare the flag, the card and the agent's code-matched phrasings stop
sending it, and `FollowingLinksContractTests` runs every `followingLinks`
case through the tools WITHOUT a flag — which is how the contract should
have been run all along (the harness used to pass `includeLinked: true`,
supplying the behaviour the contract says is unconditional). An old client
that still sends the key is harmless: the SDK's binder drops undeclared
arguments. `PublishFollowsLinksTests` pins the undo (one "undo that" puts
every linked page back), the reply's count, the cards and the schema.

**And the walk is keyed by PATH (bundle 10 review, R5).** `PlanPublish` used
to key its link graph by FILE NAME: the first page per name answered a
lookup, the last page per name owned the links. Two pages can share a name
— every folder's landing page is `index.md`, and a section page can share a
shared page's name — so publishing one followed the OTHER one's links
(measured before the fix: publishing `Concepts/index` put the Labs page's
`Answer Key` on the plan). Once links are always followed, that is the
damaging direction, so pages, links, referrers, the unpublish sweep and Key
Links are now keyed by path; a name that fits more than one page is ASKED
about with `wording.morePagesThanOneAreCalled` and the list of paths (the
links question's sentence) rather than guessed; a path names exactly one
page; two pages a teacher would read by the same name are named on the plan
with their folder in the CONTRACT's one shape, the one start of year uses
(`startOfYear.wording.pageNameInFolder`: “Notes” (in section1)), and the
"which one?" question names each candidate the same way (or by its own name
when those differ, as two landing pages do), so the answer can be typed back;
only that planner-made shape is read back, never a page's own title ending
"(in …)"; and the app's own callers (a whole
unit, the links checklist, `publish_class_on`) pass paths.
`PublishFollowsLinksTests.TwoPagesWithOneNameEachBringOnlyTheirOwnLinks` and
`.ThePlanSaysWhichOfTwoSameNamedPagesGoes` (both red against the old
planner). Rejected: picking the first match silently (the old behaviour, and
the bug).

**Step (b), the text — measured, and it FAILED.** Pre-registered before the
first request (`windows-description-convergence-preregistration.txt`, the
#420 section; ruling Q3: ANY inversion a veto, neither changed tool may lose
a trial, ≤5 percentage points per suite), same three suites and tier as #352,
this PC (i5-8365U, 16 GB, Intel UHD 620, Windows 11 26200), and this time the
server's full command line and `--list-devices` written into each suite's log.
BEFORE = dev's local surface; AFTER = the flag gone and the contract text in
full. Trimmed-surface EXC2O model-seen 161→150/220; teachers-say 220→210/250;
trimmed-surface ICS3U 160→**123**/220, with 37 turns the SERVER rejected
mid-call (a llama.cpp grammar fault, "Unexpected empty grammar stack", seen
only under the AFTER surface). `unpublish_pages` lost 11 trials (the
hide-inversion probe 1→0, ICS3U "no course named: hide" 10→0). No polarity
inversion anywhere. Said plainly (review N2): without the 37 rejected calls
the FAIL rests on ONE trial — the S1 hide-inversion probe, which BEFORE
passed once in ten. So the two descriptions stay at their
Windows text, shortened for the local model (`AssistAgent.StillShortened`
unchanged) and the two `measuredDepartures` entries stay with these numbers —
by Russell's decision (2026-10-01) a PERMANENT measured departure, and #420
closes with the behaviour half landed. The text changes only with a new
pre-registered measurement; the untrue "optionally" and the stray
"section's website" fragment in it stay for the same reason. The conditional MIDDLE arm — the
flag gone, the text held: the surface that ships — is better on S1, level
on S3 and 4 points lower on S2, with three regressions (reviews R1, S3): EXC2O
161→**190**/220 (two publish-by-name cards 0→10 to `publish_pages`, the
hide-inversion probe 1→10 to `unpublish_pages`); ICS3U 160→160 with one probe
gained (`card: plan a publish` 0→10) and one LOST (`schedule a deploy` 10→0,
all to `deploy_section`); teachers-say 220→210/250 (`ctl cancel_scheduled`
10→0, declined), and TEN turns at the 512-token cap on `next: next day's
lesson` (61–89 s each; the score did not move because that suite reads no
`finish_reason`, so under the registered criterion (d) MIDDLE would fail).
0 inversions, 0 malformed. It ships anyway (ruling Q3: it is the contract's
schema, and the behaviour needs it); the three regressions (schedule →
deploy_section, cancel → declined, next day's lesson → cut off) are a
`windows` + `assistant` issue of their own (bundle 10, R2/S3); the cancel one
declines rather than acts, the safe direction. What the immediate-deploy
mistake meets today: `deploy_section` waits for the approval card, whose
button is Deploy — nothing goes out until the teacher presses it.
**Rejected:** moving the text anyway because no inversion was seen (the
registered criteria, not the veto alone, decide); trimming the contract text
for Windows' router (a second description per tool is what #114 removed);
re-registering looser criteria after reading the result. **Known, not
changed:** the held text still says linked pages come "optionally" — untrue
since step (a), and a routing change to fix; kept by Russell's decision with
the rest of the text (above).

### The Section menu, a third client (#457 batch B, 2026-10-08)

Eight of the local tools have a GUI route now: Section ▸ Publish Pages…, Hide
Pages…, Publish Class for a Date…, Rebuild Preview, Undo Last Change, Add Next
Class, Re-date Classes… and Make Room for Classes… (the menu itself, and what
each opens, is [09-mac-app.md](09-mac-app.md) → "The assistant's functions in
the Section menu"). Until then a teacher who declined the assistant's download
could do none of them.

**What runs is the tool's own code.** `SectionVerbs` builds an `AssistToolCall`
in code and hands it to `AssistToolRunner.run(call:)`, on a runner made with
`surface: .menu`. No model, no engine, no download: nothing on the path asks
whether one exists. The reference-course gate and the outside-change hold are
in `run(call:)` before the tool is dispatched, so the menu meets them as every
client does — which is the reason the alternative, lifting each tool's private
function into a shared typed one, was REJECTED: the gate would have had to be
copied into the menu, and a copy is what drifts.

**`.menu` is `.local` everywhere except three places**, each decided at one
of the runner's eleven surface sites:

- **Its voice.** A teacher at the menu did not say "undo that", and there is no
  "me" to ask again. Every sentence the eight tools can return on a path the
  menu reaches that speaks in the first person, invites asking, or names the
  conversation's way out has a `…FromTheMenu` twin in `AssistWording`, chosen
  by surface: `undid`, `undidPartly`, `couldNotUndo`, `undoIsStillAvailable`,
  `nothingToUndo`, `changedWhileSavingACopy`, `pagesWhoseSettingsCannotBeAddedTo`
  (and `…NamingSeveral`), `pageWhoseNewDateCouldNotBeSet`,
  `pagesWhoseNewDatesCouldNotBeSet`, `noPageCalled`, `noPagesCalled`, the
  no-class-on-that-day refusal (`noClassOnFromTheMenu`), `courseIsBeingCopied`
  (on Rebuild Preview), `makingRoomCannotBeUndone` (on Make Room's card) and,
  after a publish that stopped part way, `restoreFromBackupPutsItBack` in place
  of `restoreSectionPutsItBack`. Kept as they are, and why: everything the
  model alone reads (`detail` — the menu shows `summary` and the plan's
  `forTheCard`, or since #524 for the three page plans its `planTable`,
  built only on this surface — never `detail`); `morePagesThanOneAreCalled` (unreachable: the
  menu names pages by folder); `nextClassNeedsItsOwnPhrasing` and
  `mayIAskForYourDates` (the conversation's settlers and offers, never reached
  by a code-built call); the no-timetable refusals (the window asks for dates
  before the call). `MenuVoiceTests` holds every twin, and every sheet
  sentence, to a pattern (`\bI\b|I’|\bme\b|\bmy\b|say “|ask (me|again)|“Undo
  that”|Restore Section`) and runs the main branches on both surfaces. The
  conversation's sentences, and every byte the model reads, are unchanged:
  the local digest is `46b965622213…96cb6` (13 tools) and the MCP digest
  `a7c0823d75f5…e1733` (37) before and after, `toolSchemas` and
  `toolDescriptions` untouched.
- **Its backups.** A copy of the course before EVERY change, named
  `<CODE>_backup_<stamp>_menu-section<N>.zip` (`BackupMaker.menu`;
  `course-management.json` → `zipNames`), trail event "section menu backed up
  a course", five of its own kept per course and counted apart from the
  assistant's. The director's ruling on the plan review's blocker 2: a runner
  that lives as long as a window would otherwise have made one copy a month,
  and "the copy made before any of it is in Backups" would have been false
  after a teacher deleted it; and the assistant's name on a copy made by a
  teacher who never opened the assistant was a lie in the Backups list. The
  menu does NOT call `AssistActivity.holdBackups` — that replaced the assistant
  window's own hold and could have reopened #242 — and has its own claim
  instead: `SectionMenuActivity`, held while a menu change runs, refuses the
  in-app assistant's write to the same section (`sectionIsChangingFromTheMenu`),
  and the menu greys while the assistant's window is working on that section
  (`AssistActivity.reportWork`), so two undo lists never interleave.
- **Class dates.** `askForTheTimetable` never leaves an offer from the menu:
  only the assistant's window shows `SectionSchedulePrompt`'s offer, so one left
  by the menu asked into nothing and then appeared, stale, in the next
  conversation (the plan review's blocker 1). The section window asks for
  dates before the call instead.

**Undo is per window.** One runner per main window, made on first use, so
Undo Last Change takes back the last change made from the menu there
(`AssistToolRunner.lastChange`); the assistant's window keeps its own.
REJECTED: a runner per action (no undo), and sharing the assistant window's
runner (a larger refactor, and no window for a teacher who has none).


### What only the built-in assistant could do, and where it is on the menus (#897)

On 2026-11-13 Russell first ruled the built-in assistant removed, then
reversed it: it stays in both apps, its surface frozen (no tool, description,
schema, prompt byte or fixed phrasing moves, so nothing needs re-measuring),
and the menus gain what only it could do. The audit behind that (36 rows, in
the director's scratchpad as `plans/897-questions-first.md`) found 18 things
the menus already did in full, 8 in part, and 3 gaps. Where each gap went:

| Gap | Where it is now |
|---|---|
| Starting a new unit ("Start a new unit for the next class") | Classes ▸ Add Class… (Section ▸ until #990), in a new unit (#897, [09 → "Add Class…"](09-mac-app.md#add-class-the-next-class-a-new-unit-or-a-copy-897)) |
| Duplicating a class as the next one | Classes ▸ Add Class…, as a copy of a class: at the END, by file, hidden; the window's own duplicate still lands after its source |
| The rollover's website question | Classes ▸ Roll Over… (#897 piece B, [09 → "Roll Over…"](09-mac-app.md#roll-over-the-rollovers-website-question-in-a-sheet-897-piece-b)): the same call, the question in a sheet with nothing chosen, asked only where there is a website a new one would not replace; refused when the copy of the course saved first cannot be made; one undo entry from the menu, which never deletes a kept marker, the window's two unchanged |

Four were accepted as they are, unasked: one list of every page with its
state, what a given page links to, a text list of what students see now, and
adding several class days at once. Every menu route runs the tool's own code
on `.menu`, and any behaviour that differs from the window's is read on
`.menu` only, so the window behaves exactly as it did.

**Why the menu's answers are a sheet, not alerts.** The plan put the answer of
Rebuild Preview, Undo Last Change and Add Next Class in an alert. The section
window already carries three `.alert` modifiers, and its own code records that
FOUR segfaulted SwiftUI's alert bridge in `updateExistingAlert` while a sheet
was closing (`SectionDetailView`, on the health alert). That crash is written
up, with its stack, how it was cornered and how to reproduce it, in
[09-mac-app.md → "A test host that segfaults, and the six levers that look like
they should fix it"](09-mac-app.md): SwiftUI ends a modal session from inside a
layout pass while AppKit's sheet animation spins a nested runloop — one call
stack, not a race. This piece did not reproduce it again; it simply does not
add a fourth alert. So every answer is the Section menu's one sheet
(`SectionVerbSheetModel`, kind `.result`): Undo Last Change and Add Next Class
(since #897 Add Class…'s first way, which answers in its own sheet)
show it at once, working, while the copy is saved; and an answer that arrives
while something else is on the window — the links checklist the change's own
preview offered, a health alert — waits (`pendingVerbResult`) and is shown when
that has gone. It is never dropped (the implementation review's note 4).

**A copy per change, never two in one name.** Backups are stamped to the second,
and the menu can make two in one (a tenth of a second each for a small course);
`zip -r` would UPDATE the first in place. The second is `<stamp>-2`
(`CourseArchiver.unusedBackupName`, `course-management.json` → `zipNames`).

**Make Room for Classes…'s pages left undone** — not dated, or not finished —
are said in the menu's line in its own voice (`pagesWhoseNewDateCouldNotBeSetFromTheMenu`,
`pagesAChangeCouldNotFinishFromTheMenu`); the model reads the conversation's
words for them in `detail`.

**`previewFollowsAChange`** is the one non-schema switch added to the runner:
false only around the call that hides classes at Deploy (#475), where the
deploy builds straight after. Every other menu write rebuilds the preview, as
the tool does — the menu must not disagree with the tool.

**How the trail line ends (#531, 2026-10-16).** `SectionVerbs.perform` writes
"carried out" when the runner WROTE something, and "changed nothing" only when
it wrote nothing. "Wrote something" is one signal, not a flag per verb: the
undo list's depth moved, the change it would take back moved, or
`AssistToolRunner.writesWithNoNewUndoEntry` moved. Undo Last Change ends "took
the last change back" when its entry came off the list, and "took part of the
last change back" when files went back but the entry stayed because others
were edited since (Undo can be pressed again; the director's ruling L2 — the
contract's `ran from a menu` `carries` names this ending). Since #555 a second
press, once the teacher has set the edited page back, finds the first page
already back, takes the entry off and ends "took the last change back"
(`testASecondUndoAfterThePageIsSetBackTakesTheChangeOff`); the three endings
are `SectionVerbs.undoEnding`, so the contract's `undoFiles.presses` rows can
name one per press. The counter covers
EVERY path that writes files without adding an entry, each pinned in
`SectionVerbsEndingTests`:
- **Make Room for Classes** (no entry, on purpose — `makingRoomCannotBeUndone`),
  counted only when it wrote a file (`ClassChangeOutcome.wroteSomething`):
  Make Room carries each failed write past rather than throwing, so a run
  whose every write failed says "changed nothing" (ruling L5);
- **a partial undo**;
- **a publish or hide that wrote pages and then stopped part way** (#412),
  the page list and the whole unit: `AssistPublishPlanner.apply` threw
  `StoppedAfterWriting` only when at least one file was written, keeping the
  error's own words;
- **Re-date Classes… that stopped part way** (ruling M3):
  `SectionReDatePlanner.apply` wrote page by page and threw its own
  `StoppedAfterWriting` with the pages written. The teacher was told
  `publishStoppedPartWay` ("Only part of the section's class dates was
  changed…") with the pages already re-dated listed — never "Nothing was
  changed", which it said until then although pages were written.

**Since #899's U3 neither of those two can happen**: a publish, a whole unit
and a re-date are each ONE step through the undo journal's door, staged and
swapped in together or not at all (documentation 09, "U3: every daily page
action through the door"). A page that cannot be written now writes
nothing, so the menu's line says "changed nothing". A re-date says "Nothing
was changed: …" with the file in the way, and so, since U3a's second
round, does a publish, a hide and a whole unit: `publishStoppedPartWay`
("Only part of … was changed") was true only while the write went page by
page (the first review of U3a, MEDIUM 1). Since U3a's third round it is
said on the Mac in ONE case, where it is true: a swap refused after some
pages went in whose reversal could not put one back
(`JournaledStepError.leftPartWay`), so a page holds the new content and
what it held before is kept beside it under a hidden name the sentence
names (the second review of U3a, MEDIUM a; documentation 09, "The third
round"). Every action's "Nothing was …" catch says it through the runner's
`saidWhenTheStepStopped`, which also counts the write as one with no new
undo entry. `AssistWording` is unchanged; Windows still writes page by
page. Where nothing was written ("Nothing was …") no Restore Section
pointer is added: there is nothing to put back. On the part-way answer it
IS added, as for any `publishStoppedPartWay` (in the in-app assistant when
this conversation saved a copy; the menu's backup sentence on the menu),
because the copy does put the section's pages back, except for the How I
Teach page: it belongs to the course and is saved under a stand-in
section, and Restore Section does not put it back, so its part-way answer
is the sentence alone (`aSectionsCopyPutsItBack: false`; the third review
of U3a, LOW 4; `PublishStoppedPartWayTests.testHowITeachLeftPartWayAddsNoRestorePointer`).
`SectionVerbsEndingTests`' three tests for these paths pin
this (`testAPublishThatCannotWriteEveryPageWritesNone`,
`testAWholeUnitThatCannotWriteEveryPageWritesNone`,
`testAReDateThatCannotWriteEveryPageWritesNoneAndSaysSo`), and
`PublishStoppedPartWayTests` pins the page list, the whole unit and an
outside assistant. `StoppedAfterWriting` is kept and no longer thrown.

A first write that fails is still "changed nothing", and "Nothing was
changed". Until #531 the depth alone decided, so each of these was written as
"changed nothing" — the line rule 5 calls worse than none. Found by Windows'
batch 2B review, where Make Room and a full undo list (`UndoHistory.MostRemembered
= 20`) both read that way. **MEASURED on the mac: no cap.**
`AssistChangeHistory.record` appends, and only a clean undo removes, so the
21st change grows the depth. Of the tests, six are must-fail (Make Room,
partial undo, page list, whole unit, Re-date, and Make Room that wrote
nothing against the first fix); the publish that wrote nothing and the 21st
change are guards, green on the old code too. Not covered: duplicating a
class when it moves others (`duplicateClassRequested`) also writes with no
entry, and no menu item reaches it. The other menu paths were read: Make
Room's `apply` throws only before its first write, Add Next Class writes one
page. (Since #897 a menu copy of a class, Add Class…'s third way, is written
only after it reads hidden, so it never writes without an entry; the
assistant's own duplicate is unchanged.)

**On Windows since #550 (2026-10-16).** The same endings, and the same five
paths, each pinned. The undo ending comes from the depth the menu's server
sends plus its `changed` flag, never from the sentence; it used to count
"is put back", which the partial sentence also contains. Re-date Classes… is all or none since #899 W7b1: it says "Nothing was changed: …", or, when a page was left holding its new date with its earlier content kept beside it, `publishStoppedPartWay` naming each kept file, on both `re_date_classes` and `roll_over_section`, each through its own
`catch (AssistRefusal)`. Before, both let the `IOException` escape as the
SDK's generic protocol error. A first write
that fails says the mac's "Nothing was changed: …", and that now includes a
publish or hide, which had said "Only part of …" for any write failure. One
difference was Windows' alone: Make Room's add-a-new-page save was not carried
past the way its renames and dates were, so a failure there after renames
threw past the note. It is carried past now, for the stand-alone call only.
The duplicate still throws, so it never says "the place for the copy is still
taken" about a plain write failure. `documentation/12-windows-app.md` →
"Writes with no new undo entry, and Undo's three endings" has the rest.

**Rebuild Preview restarts a SERVING preview (#528, checked 2026-10-16).**
Windows found its own `rebuild_preview` returned at once while a preview was
serving and still said it was rebuilding (#489). The mac never had that:
`rebuildPreview` → `bringThePreviewUpToDate(afterAChange: false)` stops a
preview that is building OR showing (`isPreviewRunning` is `previewState() !=
.notRunning`), waits for the stop (`stopPreviewAndWait`), and starts it again,
whose start waits for the built index to CHANGE before it serves. The menu's
`.menu` runner has no branch of its own on that path (`menuChangeHeldBack` is
nil for it). An outside assistant (`.mcp`) is the deliberate exception, #433.
Now held by the contract: `assist-cases.json` → "rebuild with a preview
serving stops it and starts it again" (authored here), and on the menu by
`SectionVerbsTests.testRebuildPreviewFromTheMenuRestartsAServingPreview` — a
guard, green on dev. A unit test proves the ORDER; that the new site is
SERVED rests on the window's own wait, not re-driven here.

### #475 at the assistants' deploy

`deploy_section` meets the question about classes dated after the next class
(`shared-rules.json` → `classesDatedLater`) after its own refusals and BEFORE
it stops the preview: the in-app assistant's runner asks the section window
(`SectionWindowControllers.Controller.askAboutClassesDatedLater`) and a Cancel
is `deployWasCancelled`; a window with something already up is not waited on
(`deployWaitsForAnOpenQuestion`); with no window showing the section, the
in-app assistant is told `deployHasClassesDatedLaterAndNoWindow`, and an
assistant working from another app `deployHasClassesDatedLater` — shaped like
`deployNeedsAnAnswer`, because the cure is the same: answer it once in the
window, where the answer is remembered (`laterClassesKept`), and it deploys
from here after that. `publish_class_on`, from any client, records the class
it published as kept: the teacher named the date. The window's question is
the one the Deploy button raises, so since #694 its rows start ticked to GO
OUT and only the unticked are hidden — the in-app assistant follows with no
code of its own (`classesDatedLaterHoldTheDeploy` raises the same sheet), and
the MCP refusals are unchanged. Pinned by four scenarios in `assist-cases.json`
(the order, the cancel, the outside refusal, and "once the question has been
answered in the window with every class left ticked, an outside assistant's
deploy goes out" — the Keep All scenario until #694).
REJECTED: refusing the outside assistant with nothing remembered (it could
never deploy a section that posts ahead on purpose), and asking after the stop.

### The two MCP surfaces are not the same product

Written 2026-09-06 after a mac audit asked whether the parity list was
COMPLETE rather than whether it was correct. The issue is #66; this is the
manual for it.

**The measurement.** `Plantoir.Mcp/PlantoirTools.cs` declares **37** distinct
`[McpServerTool(Name = "…")]` names. `AssistToolSurface.swift` served **25**
when this was measured (22 tools plus three MCP-only). The set difference was
exactly **12, all Windows', none the mac's**, and not one of the twelve appeared
anywhere under `mac-app/QuartzTeachers` or in `contracts/` — there was no
half-built mac version of any of them:

`add_classes`, `back_up_course`, `explain_publishing`, `list_courses`,
`list_recent_changes`, `make_room_for_classes`, `plan_add_classes`,
`plan_make_room_for_classes`, `plan_sync_page_dates`, `read_timetable`,
`roll_over_section`, `sync_page_dates`.

**Seven of those twelve are the mac's now**, and the surface was **32** (22 plus
ten MCP-only) — 35 since #209 added the three How I Teach tools, and 37 since
#96 added the start-of-year pair. All six tools this sorting judged the mac should have were built
on 2026-09-08 — `list_courses`, the `add_classes` pair, the
`make_room_for_classes` pair, `explain_publishing` and `back_up_course`
(`GUI-IMPROVEMENTS.md` rows 452–456, and item 46 below). So Windows' side of the set difference
is **5**, and the sentence above about none of them existing on the mac
describes the day it was measured rather than today. What is left is what the
sorting said to leave: `read_timetable` and `list_recent_changes`, which are
Windows-shaped by design; `sync_page_dates`, which needs a teacher's problem
first; and `plan_sync_page_dates` and `roll_over_section`, whose writes are
covered by decisions recorded elsewhere. **The difference runs the other way
too since 2026-09-26**: the mac's `read_how_i_teach`, the `write_how_i_teach`
pair (#209) and the `prepare_for_start_of_year` pair (#96) are not in
`PlantoirTools.cs` yet, and are owed through the `windows` issues those pieces
opened. Both servers therefore declare 37 names, and five on each side are the
other's — equal counts, different sets (re-counted 2026-09-27 against
`assist-cases.json` → `toolSchemas.mcp` and the `[McpServerTool]` names).
**Updated 2026-09-30 (Windows #340):** `plantoir-mcp.exe` now serves the three
How I Teach tools too, so it declares **40** names: the mac's 37 less the
start-of-year pair (still owed, #355), plus Windows' five. The two sets differ
by five one way and two the other. **Updated 2026-10-28 (Windows #690):** after
bundle 6a's start-of-year pair (42) and `open_in_obsidian` (#610 on the mac,
#690 here, refused by both servers), `plantoir-mcp.exe` declares **43**: the
mac's 38 plus Windows' five, and the mac now has none Windows lacks.

**Updated 2026-12-31 (#1244, rulings 346 to 348): the two lists are the same,
43 tools on each (44 since `read_guide`, #1243; 46 since `typeset_pdf` and
`picture_of_pdf_page`, #1254).** The September sorting, which left five tools off the mac on
purpose, is replaced. The mac now serves `list_recent_changes`, `read_timetable`
(`SchoolTimetable`, a reader of a whole sheet with blocks; the class dates
sheet's `SectionScheduleSource` still reads one column, and lends its Google
Sheet fetching), `plan_sync_page_dates` and `sync_page_dates`
(`PageDateSyncPlanner`), and `roll_over_section`.

`roll_over_section` is Classes > Roll Over's own code: `re_date_classes` with
`rollover` and the website "new", on a timetable the assistant brings.
`plan_re_date_classes` and `re_date_classes` take the same `timetable`, `block`,
`pages`, `meetings`, `firstDay` and `startYear`, so the plan shown and the change
made use one set of dates (`SectionReDatePlanner.BroughtWithTheCall`). Those
dates are written down as the class dates on file in the same step, and only
then: a re-date on the dates on file leaves that file alone here, where Windows
writes it again. `DateAudit` is Windows' rules for what is worth looking at, and
only `roll_over_section` says it, on both; the sheets never do.

A plan made with a timetable from the call says so (ruling 350.4, page fifty):
"re-dating onto the dates in the new timetable", that they would replace the
class dates on file (or become them, when the section has none: ruling 352.1), and that "undo that" brings back the pages but not those
dates (said twice when a new website is part of it and the section is on one
now). These four sentences say "class" in a club too: only an outside
assistant brings a timetable, and it is always given the class form
(`staysClass` in `assist-wording.json`). `roll_over_section` always starts a new website, so its description tells
the assistant to call `plan_re_date_classes` with website "new", and the plan
offers `website` and `address_word` on both servers. A plan on the dates on file
keeps its one sentence. When the call leaves a class out, the line about pages
that did not move speaks of the classes that moved, with their days, because a
class left out may link to the page (ruling 350.5).

`assist-cases.json` → `outsideAssistantTools` is the one list: `names` is read
by `OutsideAssistantToolsTests` on EACH platform, which compares it with the
tools that platform's server really serves, so an addition on one side alone is
red there. No difference is allowed. The same key holds the cases both platforms
run for the five tools (`rollingOver` for the last;
`RollOverSectionToolTests` on the mac).

**Why neither suite noticed — and how it is now caught.** Not a subset check
— an earlier write-up said that and was wrong. `Assert.Equal` on `HashSet`s is
set equality in both directions, and it is a good test; it simply pins a
**different class**. It compares the contract against
`AssistAgent.ForTheLocalModel` and `.DeploysToStudents`, which is the in-app
assistant, while the 37 live in `PlantoirTools`. Its `mcpOnly` third compared
the contract against three names typed inline in the test file, and twelve
additions went through that gap without a single red test.

**Windows replaced that third on 2026-09-09** (issue #70). Retyping the
contract's list only ever went red when the CONTRACT moved, and the fix was
always to retype it — the comparison touched no Windows code at all. It now
asserts what MCP-only MEANS on this side: nothing the contract calls MCP-only
may be in `AssistAgent.ForTheLocalModel`, which is what protects the measured
routing accuracy of the thirteen, and every one of them must still be served by
`PlantoirTools`, because MCP-only says nothing about whether a teacher may ask
for it — six of the ten are reached by a fixed phrasing no model ever sees.

**Windows closed it, on the same day and from the other direction.**
`AssistSurfaceContractTests` (branch `issue/29-windows-contract-case-lists`,
merged after the audit's branch was cut) reads `PlantoirTools` by
**reflection** and pins the twelve extras BY NAME, failing both when an
unrecorded tool appears and when a listed one is adopted into the contract and
not deleted. It reads `toolSchemas` for both surfaces and checks arguments and
types, not just names. The audit said "nothing on either platform enumerates
`PlantoirTools`' names" and "no Windows test reads `toolSchemas` at all"; both
were true where it stood and false by the time it merged.

**What the mac was going to propose, and why it is WITHDRAWN.** An AUTHORED
`assist-cases.json` key — `mcpToolNames` — that Windows asserted its 37
against and the mac its 25 plus a "not served here, and why" list. It is not
needed: reflection on the Windows side gets the complete list from the
compiler, with no new contract key and no second home for it.

**REJECTED even before that: a MAC test that regexes the names straight out of
`PlantoirTools.cs`.** It is feasible — `AssistContractTests` already locates
the repository root from `#filePath` — and it was the first design. An
attribute reformatted across two lines makes the regex find FEWER names, and
fewer names all of which are accounted for reports **success**. A drift
detector whose failure mode is a false green is worse than none, because it
will be believed. It also couples a gate to source rather than to data. Both
problems vanish when the enumeration happens on the side that owns the code,
which is the general lesson: **enumerate a platform's surface on that
platform, and cross the gap with the RESULT.**

**The sorting is still not in any contract, and that is deliberate.** The "and
why" half of it is an unapproved product decision, and committing it would
make that decision into the acceptance list both suites run. Windows' test
carries the twelve names with no verdict attached, which is exactly the right
amount to pin before Russell has chosen. The sorting is in
[issue #108](https://github.com/russellgordon/plantoir/issues/108).

**What the sorting concluded, in one paragraph**, so this file is readable on
its own: six of the twelve are product the mac should have — `list_courses`
and `back_up_course` and `explain_publishing` as MCP-only tools that cost no
routing, `add_classes` and `make_room_for_classes` as WIDENINGS of something
that already ships rather than new features (`add_next_class` already calls
`PlaceholderClassPlanner.apply`, and a `duplicate` key on the same call
already reaches `ClassInsertionPlanner.plan(count: 1)` — so the ENGINES are
both wired up already). Note the limit, **which since 2026-09-18 is the
mac's alone**: `duplicate` is not on the mac's `add_next_class` published
schema at all, only on the hardcoded card phrasing `AssistCardCommand.swift:85`,
so no model and no MCP client can reach it there — the mac needs a schema
argument, not just a bigger count. Windows now declares it on both halves of
`add_next_class` (issue #149), because it had to: the card reaches the tool
through an MCP binder that DROPS an undeclared key, so the sentence was
making a blank page. The mac's card and tool runner share a process, so the
absence costs it nothing except that Claude Code cannot ask for a duplicate.
And `roll_over_section`
because of the defect in item 41's first open part. Two were thought
Windows-shaped (all five were built on the mac on 2026-12-31, #1244, above): `read_timetable`, because the mac puts
spreadsheet reading behind its schedule sheet on purpose and has no file-path
argument anywhere on its surface; and `list_recent_changes`, because both mac
clients already show or hold that history. `sync_page_dates` needs a teacher's
problem first — the mac has no engine for it AND nothing on the mac reports
the date drift it fixes, because the mac has no equivalent of your `DateAudit`.
The three `plan_` twins travel with their writes and are not separate
decisions.

### What an outside assistant is refused while another program builds the course (#156)

Added 2026-09-25. `Plantoir --mcp-stdio` is a separate process from the app a
teacher has open, with memory of its own, so until #156 neither could see the
other's builds: Claude Code could rebuild or deploy a section while the window
was building the same course, and the two builds cleared each other's folder.
Now both read and write the work-lease files under `courses/.internal/activity/`
— the manual is `09-mac-app.md` → "Two programs, one course"; the rule is
`contracts/shared-rules.json` → `workLeases.declining`.

What the MCP client meets:

**Changed by #433 (2026-10-03, Russell): a preview that is only OPEN holds an
outside assistant back from nothing.** What the MCP client meets now — the
rule is `workLeases.declining.outsideChanges`, its cases run by
`OutsideAssistantWhilePreviewingTests`:

- **While another program is BUILDING the course** — a preview still being
  built (it holds `build` beside `preview`) or a deploy (`build` and
  `publish`) — every change (every tool that is not read-only except
  `rebuild_preview`, `deploy_section`, the deploy-later pair, `back_up_course`
  and `remember_timetable`) is REFUSED at the door of `AssistToolRunner.run`,
  before anything is backed up or written, with `wording.courseIsBeingBuilt`
  ("…so nothing was changed. Ask again once it has finished."). So are
  `rebuild_preview` and `deploy_section`. Windows does the same at its
  server's door since v1.4.3 (`OutsideChangeGate`, below — until then it
  refused only a publish, inside the workspace). `WorkLeaseFiles.whatAnOutsideChangeMeets`
  decides it, and a `build` lease WINS over a `preview` lease whatever order
  the files are read in — reading a building preview as merely served would
  let a change and a rebuild through while a build runs.
- **While a preview is only being SERVED** (`preview` alone): a change is
  written, nothing is stopped, rebuilt or restarted, and the note where the
  preview would have been refreshed is `wording.changesAreSavedPreviewShowsTheOldPages`
  — saved, and "press Stop Preview, then Preview, to see them", the section
  window's own labels. `rebuild_preview` builds nothing and says the same
  sentence. Nothing said after a change that succeeded may contain "busy",
  "couldn't" or "wait" (`testTheSavedSentencesCarryNoRefusalWord`). If a build
  starts in the moment after the change was let through, the note is
  `changesAreSavedWhileTheCourseIsBuilt` — still saved, never busy.
- **`deploy_section` while a preview is only served GOES AHEAD** (Russell,
  2026-10-03 23:00: "if the teacher asks Claude or Codex to deploy, it should
  be allowed to go ahead, even if a preview is running"). The headless deploy
  asks the leases with `WorkLeaseFiles.Asker.anOutsideDeploy` (build and
  publish only; `AssistToolchainWork.aServedPreviewHoldsADeployBack` is false
  for the `.mcp` runner). The deploy ends that section's serving preview the
  way the window's own Deploy does, and no restart is added; the success
  sentence is followed by `deployClosedAnOpenPreview` — "If a preview of …
  was open in Plantoir, deploying closed it" — "if" because a lease that names
  no section (Windows, an older Plantoir) holds the whole course, and a
  preview of another section is left alone. Since #835 the served-preview
  look is of the deploy's own section, so a preview of a sibling named in its
  lease no longer adds the sentence.
  The window shows that end as "Closed for a deploy", not as a failure
  (#433's stack review, item 6, traced: the killed server made the Python
  parent raise, `preview.sh` exited 1, and the console said "Something went
  wrong" and opened the raw output). Since the second look at that fix it
  is narrow: `ScriptRunner.endIsAClosingForADeploy` says "closed" only when
  ALL hold — the preview had been SERVING (`hasBeenServing`, set when it
  answered), its output carries Python's own "died with <Signals.SIGKILL: 9>"
  (how `stop_preview_serving` ends it; nothing added to the launchers), and
  ANOTHER program holds a `build` lease on the course
  (`WorkLeaseRegistry.anotherProgramIsBuilding`; a served lease never
  counts, the app's own build never counts). Everything else is a failure as
  before. The output stays one click away, the run record says "Closed for a
  deploy", and the trail writes `preview closed for a deploy`. The residual,
  accepted: a lease that names no section holds the whole course, so a deploy
  of Section 2 by Windows or an older Plantoir coinciding with Section 1's
  server being SIGKILLed for another reason reads as closed. Since #835 a
  lease that names Section 2 does not count for Section 1's preview. A deploy set for later ends a preview the same way and is shown
  the same way.
- **The residual, in `outsideChanges.rule`**: an outside change looks once and
  takes no lease, so a window Deploy pressed during a multi-page outside write
  can deploy a half-applied change. Not new with #433, and accepted.
- **A class page is found by its FILE wherever the caller holds it** (#425's
  stack review, item 1): a whole unit, `publish_class_on`, a date range and
  the links checklist pass the class's file (`AssistPublishPlanner.planPublishing(titles:files:…)`,
  `AssistSectionGraph.page(atFile:)`), so a class sharing its file name with a
  course-level page is published or hidden like any other. Before, they asked
  by title, the title fit two files, and the class was dropped from the plan
  in silence — "Unit 4 was unpublished" with that class still visible. Only a
  name the TEACHER typed can be ambiguous, and that is asked about.
- **The trail**: a refusal writes `build declined, course busy elsewhere` with
  the tool's name ("declined an outside assistant's publish_pages"); a change,
  rebuild or deploy that met a served preview writes `outside assistant worked
  while a preview was open`.
- **What did not change**: the window and the in-app assistant keep #156's
  rule exactly — a preview another program holds still declines their builds,
  with `courseIsBeingBuiltElsewhere` (`testTheInAppAssistantSaysWhatItSaidBefore`
  pins it). `courseIsBusy` is now said only by this copy of Plantoir about its
  own work, where an open preview does make a course busy.
- **Why #156 blocked on a preview, and why that was reversed for Claude and
  Codex.** #156 (a director's ruling, 2026-09-25) declined an outside build on
  a `preview` lease because every `--build-only` ends that section's serving
  preview (`build_site.stop_preview_serving`), and the WRITES went ahead but
  ended with `courseIsBusy` — "busy … wait … ask again" after a change that
  had succeeded, which a model reads as a refusal (Russell met it on v1.4.2).
  Browsing the preview while asking for changes is the ordinary way to work.
  What #156 protected still holds: never two builds of one section (a
  building preview holds `build`), and no outside door rebuilds or restarts a
  preview the window is serving.
- **REJECTED (#433, recorded in `workLeases.declining.rejected`)**: the outside
  door restarting the open preview by any means — the window rebuilding its own
  preview on request, the outside rebuild going ahead with the window bringing
  the preview back, or Claude/Codex restarting it when asked. The outside door
  is a second, windowless process that cannot press the window's button;
  restarting from there means owning a preview of its own (the pre-#156 shape)
  or a new request-file mechanism, and Russell: "That's not worth it. The
  teacher can stop and start a preview manually." Also rejected, the same
  night: holding an outside DEPLOY back while a preview is only served (the
  plan's proposal, reversed by Russell before it shipped).
- **When the client goes away mid-build**, the server stops the launchers it
  started, and the sections inside the website builder, BEFORE its leases come
  down. A client that kills the server skips that; see the known limit in 09.
- **On Windows (#436, v1.4.3 bundle A), matched case for case.** The ten
  `outsideChanges` cases and the four `publishPlanNaming` cases run in
  `OutsideAssistantWhilePreviewingTests` and `PublishPlanNamingContractTests`
  (Windows had no reader for either before). Where it lives: the hold-back is
  `Plantoir.Mcp/OutsideChangeGate.cs`, a call-tool filter in `Program.cs`
  beside `ReferenceWriteGate` — asked before the tool is dispatched, so before
  any backup — gated on each tool's own `ReadOnly` flag minus the contract's
  six, so a new write tool is held back by default. `WorkLease.OutsideMeets`
  is the pure decision (a HashSet of kinds, so `build` wins whatever the read
  order — `ABuildWinsWhateverOrderTheLeasesAreReadIn`). Before #436 Windows'
  writes refused only `if (plan.Publishes)`: an unpublish, a re-date or a new
  class went ahead mid-build (`AnUnpublishIsHeldBackAtTheDoorWhileTheCourseIsBuilt`
  pins the difference). The served-preview notes, the rebuild that builds
  nothing and the deploy that goes ahead (`WorkLease.Asker.AnOutsideDeploy`)
  are in `AssistWorkspace` (`ClaimTheRebuildAfterAWrite`, `RebuildPreview`,
  `Deploy`). Three Windows-side decisions, each the easiest to undo:
  (1) Plantoir's OWN assistant window keeps #289's rule and its words
  (director's ruling; it is told apart by `PLANTOIR_LOCAL_WINDOW=1`, never by
  `--course`), as the mac's in-app assistant keeps #156's;
  (2) the Restore Section pointer (`restoreSectionPutsItBack`) is said only to
  that window, never to an outside assistant, which has no such button;
  (3) an outside deploy runs NO separate stop sweep before it builds — the
  build's own `stop_preview_serving` ends the serving preview to completion
  before anything is built, which is what the mac's outside deploy and every
  deploy set for later rely on. A `preview.ps1 --stop` sweep from the server
  was REJECTED: it ends the window's whole preview chain by command line, so
  the window's output would carry no mark of the stop and read as a failure.
  The window's "Closed for a deploy" reads `returned non-zero exit status 15.`
  — MEASURED on this PC (Python 3.14, Windows 11 26200) by killing a
  `check=True` child the way `stop_preview.stop_one` does: Windows has no
  SIGKILL, so it is `os.kill(pid, SIGTERM)`, TerminateProcess with exit code
  15 (`ScriptRunner.KilledServerMarker`, `ClosedForADeployTests`). Not
  measured end to end through a real preview and a real deploy.

None of this touches the tool surface: no description, schema or prompt byte
moved (local 13 `46b96562…2cd96cb6`, MCP 32 `9bcc7eb7…9cef36f7`, hashed before
and after). The rule lives in code, as "steer the model with code, not with
tool descriptions" says it must.

### A deploy from another app refuses at a question, and an open session holds nothing back (#378)

Added 2026-09-29. **What happened.** Russell closed a Revise with Claude
session; every preview in that folder afterwards waited ten minutes on
"Something in this folder is still running", refused, and did so every time
until he restarted the Mac. The launchers' half of the fix — ending work whose
owner has gone, naming what is waited for — is in `03-launcher-scripts.md` →
"Work left behind, and proving its owner has gone". This section is the
assistant's half: the likely CAUSE.

**The cause, read from code (not observed: his workspace was gone after the
restart).** Every launcher the app starts runs on a pseudo-terminal
(`ScriptRunner`), so a question inside the container waits on a terminal. The
windowless deploy — `AssistToolchainWork.deploy`, which an outside assistant's
`deploy_section` takes, and the in-app assistant's when no section window is on
screen — was not `unattended`, so `deploy.py`'s questions (the surname the
first time, a site name, a token to paste) and the launchers' course-code check
had nobody to answer them. The question waited for ever; closing the session
killed the host half and left the question inside the workspace (measured,
03 → R5).

**What changed.** `AssistToolchainWork.deploy` passes `unattended: true` to
`MultiDestinationDeployRunner.run`, so BOTH legs run with `--non-interactive`
(`preview.sh C S --build-only --non-interactive`, then `deploy.sh …
--non-interactive`), and `AssistToolchainWork.rebuildPreview` does the same.
A question then refuses with exit 3 — the code `deploy.py`'s `NEEDS_AN_ANSWER`
and both launchers already use for a publish set for later — and the runner
turns it into a named sentence, never `deployDidNotFinish`:

- `wording.deployNeedsAnAnswer` — one destination, or the build leg asked;
- `wording.deployNeedsAnAnswerAt` (+ `wording.deployWentOutTo` when others
  went out) — a course deploying to several places, naming which one asked,
  the build leg and destination leg kept apart as #132 taught
  `ScheduledDeploy`;
- `wording.previewBuildNeedsAnAnswer` — the rebuild.

Each tells the teacher to deploy (or build) once from the section's window,
where the question becomes a dialog and the answer is remembered. The trail's
`task finished` line says "stopped at a question nobody was there to answer
(exit 3)" instead of "failed (exit 3)". **The window's Deploy is unchanged**
and never passes the flag: there the question IS the feature
(`DeployCommand.arguments`). Nothing that succeeded before refuses now — on
this path every such question hung.

The console line the launchers print on that refusal still says "This publish
was set to happen on its own…", which is untrue for a session; it was left,
because nobody reads that console on this path (the reply carries the named
sentence) and changing it is a shared-Python and launcher wording change with
a Windows twin. Recorded here so it is not mistaken for an oversight.

**An open session holds nothing back** (decision 1). The launchers prove an
owner from the live process table: a session — `claude`, `codex`, `Plantoir
--mcp-stdio` — owns work only through a launcher it is running. So while
Claude builds or deploys a section, a preview in that folder waits and the
status line says "Waiting for Revise with Claude to finish deploying MPM2D
section 2… (59s)"; while it only edits pages, or sits idle, nothing waits. The
app's own lease check already agreed: `WorkLeaseRegistry.reconcile` derives
leases from running work, so an idle MCP server holds no `build`, `preview` or
`publish` lease. (Since #458 a server opened by either door does hold an
`assist` lease on that door's course for the whole session — which declines no
build and holds back no change; it greys the Revise items and structural work
only. See "On the mac (#458)".)

**Tested.** `HeadlessDeployAnswersTests` runs the real `AssistToolchainWork`
against stand-in launchers that write down their words and exit 3 (MF-6), and
the window's runner without the flag; the contract case is `assist-cases.json`
→ `scenarios` → "deploy with no section window open, which meets a question".
Windows did the same for `plantoir-mcp.exe` in #391 (2026-09-30:
`AssistWorkspace.Deploy`/`RebuildPreview` pass the flag to every leg and read
`LaunchOutcome.ExitCode`; the in-app assistant reaches it through that server);
`deploy.py`'s header records its twin, a `python.exe` waiting 45 minutes at the
site-name prompt.

### A rebuild the launcher refused is said as the refusal, on the mac too (#471, 2026-10-08)

**What happened.** An outside assistant's `rebuild_preview`, `publish_pages`
and `unpublish_pages` rebuild the preview with the same headless build leg a
deploy builds with (`AssistToolchainWork.rebuildPreview`, `preview.sh C S
--build-only --non-interactive`), and since #439 that leg REFUSES while the
same section is still being deployed, with a line a teacher can act on. The
mac's answer did not lift it: every failed headless build was
`previewDidNotBuild` — "did not finish building. The output is in that
section's window in Plantoir." — which reads as a broken build, and points at
a window the MCP server has not got. Found by the Opus review of Windows #467;
Windows' half landed first (`12-windows-app.md` → "The other three answers
that build"), with the contract cases this side now runs.

**What changed.** The headless failure is READ before it is said.
`AssistSiteWorkResult.previewDidNotBuild(course:section:output:)` takes the
runner's text (the same `recentText(maximumCharacters: 8000)` the window's
`failureExplanation` reads) and asks `FailureExplainer.explanation(in:)` — so
the #439 refusal, and every other reason the window can lift, becomes
`AssistWording.previewDidNotBuildBecause` ("…did not finish building:
ICS4U section 2 is already being deployed, so it cannot be built until that
has finished."), and nothing recognised becomes
`previewDidNotBuildForACallerWithNoWindow`, which sends the teacher to the
window to see why instead of claiming the output is there. The old
`previewDidNotBuild` key stays for the contract and for Windows, which still
says it in one place; nothing on the mac says it now.

Three paths, one reading. `AssistToolRunner.bringThePreviewUpToDate` already
returned the rebuild's message on all three — the rebuild tool, the page path
(`carryOut`, after "Done: …") and the whole-unit path — so the page and unit
answers say what was already written first and the refusal after it, with no
tool-runner change. The one tool-runner change is honesty: `carryOut` used to
end "This changed the teacher's files and their PREVIEW" after a rebuild that
did not build; a preview that did not build is now one of the "left as it
was" notes, like #433's. **Since #522 (2026-10-16) the rule is the other way
round:** the claim is made ONLY when the note is `previewIsRebuilding` — the
preview restarted in its window — and every other note ends "This changed the
teacher's files." (`AssistToolRunner.changedTheirFiles` /
`changedTheirFilesAndPreview`). A list of the notes that meant "left as it
was" had to be kept complete by hand and was not: a rebuild that stopped at a
question (exit 3), one declined while a copy is zipped, while the section
deploys, with no working folder, built elsewhere or unable to launch all still
made the false claim. `builtWithNoWindowOpen` is NOT a claim either — the site
was rebuilt, but no preview exists to have changed (its own sentence says no
window shows it). Measured: the copy and the deploy cases do reach `carryOut`
(the change is written first). The one test this moved,
`OutsideAssistantWhilePreviewingTests.testTheInAppAssistantSaysWhatItSaidBefore`,
now asserts the plain ending for the in-app assistant meeting a preview built
elsewhere; everything else it pins under #433 ruling 4 stands. Pinned by
`PreviewClaimAfterAChangeTests` (five cases: the question on `.mcp` and
`.local`, publish and hide; no window; a copy; a deploy; and the positive
case, a window restarted). No shared-rules list: Windows has no "their
PREVIEW" sentence, so a list would have no Windows reader (the director's
ruling on the plan review, H3). KNOWN, not fixed: `previewIsRebuilding` is
returned even when the window's own `startPreview()` then refuses (a lease
taken in between), so that rare case still claims a preview.

**The cross.** The launcher's line begins "❌ ". `FailureExplainer`'s two lifts
(#381's and #439's) used to strip that one character and spaces; they now
share `liftedSentence(from:)`, which takes off everything before the first
ASCII letter or digit. Not for the mac's own reading, which is UTF-8, but
because the contract's `crossArrivesAs` cases carry the cross as `?` and as
three characters of mojibake — what Windows' server sees — and one stripper
that handles all three is the one that cannot be right on one platform and
wrong on the other. Every lifted line starts with a course code, and a course
code is ASCII (`course-management.json`), so the first letter or digit is where
the sentence begins whatever arrived in front of it.

**The test runs the contract through the real runner, and the real runner
through a real launcher.** `RefusedBuildAnswersTests` reads
`deployWhileItsSectionDeploys.refusedBuildAnswers` and drives each case's tool
through `AssistToolRunner` (surface `.mcp`, a stub `AssistSiteWork` whose
rebuild fails with the case's output, cross as it arrived), asserting the
lifted line whole, no cross, no `whereTheOutputIs`, and the refusal after what
was done. Because that stub hands the output to the same static reader the
real path uses, a second test in `HeadlessDeployAnswersTests` runs
`AssistToolchainWork.rebuildPreview` against a stand-in `preview.sh` that
echoes the contract's refusal and exits 1 — so the wiring from runner text to
answer is exercised, not only the reading (the plan review's finding 4).

**The seventh case, and why it was never `appliesOn`.** The mac rebuilds after
hiding ONE page; Windows did not until #479. The single-page
`unpublish_pages` case was added to the contract from the mac, and was red on
Windows until #479 settled whether a hide rebuilds. It was deliberately NOT
marked `appliesOn: ["mac"]`: `contracts/README.md`'s "four ways out" rejects
recording as chosen a difference one side still owes, and `appliesOn` has no
mend-check — the day Windows fixed #479 nobody would have been told the case
could run. Windows has rebuilt after a hide since 2026-10-15 (#479; nothing had
chosen the old behaviour, see `documentation/12-windows-app.md` → the #471
bullet), and the case runs green on both.

**Rejected.** Mirroring Windows' "Nothing was changed, and the preview
couldn't be built: …" word for word (a sentence Windows itself stopped saying on
2026-10-15, when it adopted the two keys below): on the page and unit paths that phrase
would follow "Done: …" and be false, and one key serving all three mac paths
is worth more than identical text on one of them. The contract pins only
that the lifted line is said whole, without the cross and without
`whereTheOutputIs`, which both platforms' sentences meet. A new
`wasRefusedWhileItsSectionDeploys` flag on `AssistSiteWorkResult` was written
and taken out again: nothing read it, since `bringThePreviewUpToDate` returns
only the message.

**What Windows owed (#481), done 2026-10-15:** it declares the two new wording
keys with identical text and says them from `AssistWorkspace.RebuildPreview`,
`Apply` and `ApplyWholeUnit` through one helper, `PreviewDidNotBuildHere` — the
detail is in `documentation/12-windows-app.md` → the #471 bullet. One
difference stays the mac's to close: Windows also says a rebuild that stopped
for a question (exit 3) as `previewBuildNeedsAnAnswer` on the page and unit
paths (#478); the mac's `carryOut` did not count that sentence as "the
preview was left as it was" until #522 (2026-10-16), which replaced the list
with the positive rule above. **Rename:** the mac has no
unit-rename assistant tool, so the issue's fourth bullet has nothing to meet
here. **No new trail event:** the launcher's refusal line is already recorded.

### The model's list is SHORTER than the server's

Two lists, deliberately. `definitions` is what the local model sees;
`mcpDefinitions` is what Claude Code sees over MCP. Same tools, same runner,
same rules — the model is simply shown fewer.

- **The `plan_` twins are hidden from the model.** Plan mode calls them from
  CODE when the model picks a write, so the model never needs to name one.
  They were about 30% of the prompt buying nothing. Claude Code KEEPS them:
  it has no plan mode and genuinely needs to ask "what would that do?".
- **`remember_timetable` is hidden from the model.** It takes dates as
  strings, so dates the model supplies are dates it may have invented — and
  a wrong one schedules a class on the wrong day silently. The schedule UI
  owns that path. `read_remembered_timetable` stays, because reading is safe.
- **`re_date_classes` is hidden from the model**, and this bullet was missing
  while the count beside it already said nine. The phrasings that reach it are
  matched in CODE (`AssistCardCommand.swift`), and re-dating a whole section
  rewrites the date on every page in it — far too large a change to reach
  through a router that is right four times in five. Like the others it still
  RUNS, and Claude Code still sees it.

Result: 23 tools down to **13** for the model — the seven `plan_` twins,
`remember_timetable`, `re_date_classes` and (since #610, measured)
`open_in_obsidian` are the ten taken off the list.
(An earlier draft of this note said 12; the cuts named above come to 13, and
the code and its tests say 13. It then said 20 down to 13 with six twins and
seven taken off, which was true when it was written and had gone stale by
2026-09-06 — the local list has stayed 13 throughout, but the surface it is
drawn from grew.) The thirteen are `list_pages`, `read_page`, `check_section`,
`publish_class_on`, `publish_pages`, `unpublish_pages`, `rebuild_preview`,
`undo_last_change`, `deploy_section`, `schedule_deploy`,
`cancel_scheduled_deploy`, `read_remembered_timetable`, `add_next_class`.
Worth doing on Windows too — the routing figures were measured at 15, so a
surface that grows past that is spending accuracy, and one that shrinks below
it should be spending less.

## What the conversation looks like, and why

The assistant window is a CHAT, not a form with a log under it. That was a
deliberate change and it is worth stating why before the numbers: a teacher
asking for something, being told what would happen, and agreeing to it is a
conversation, and a window that looks like one is a window they already know
how to use. Nothing here has to be taught.

**One decision is local to each platform.** These specs describe macOS Messages,
because that is the chat every Mac teacher already has open. The Windows
equivalent may be better served by looking like Windows — Teams and Phone Link
have their own bubble idiom, and a Mac-shaped chat on Windows can read as
foreign rather than familiar. What must carry across is the STRUCTURE (who is
on which side, what counts as a message, when a turn ends); the exact
curvature is a local decision. Choosing to mimic the host platform's
chat, measure it the way we measured ours — see the last paragraph.

### The two sides

| | Teacher | Assistant |
|---|---|---|
| Side | right | left |
| Fill | blue, RGB **(20, 147, 255)** | dark: **(59, 59, 61)**; light: **#E9E9EB** — flat, never translucent |
| Text | white | the ordinary label colour |

**Do not use the system accent colour for the teacher's side.** We did, and it
is a latent bug rather than a shade being slightly off: the accent is whatever
the user chose in system settings, and set to graphite it makes the teacher's
bubbles the same grey as the assistant's — at which point the left/right,
blue/grey distinction the whole window depends on silently disappears. The
blue is its own constant.

**The assistant's grey is a constant too, not a translucent token.** Ours was
"a system grey at 16% opacity" for a while, and a translucent fill can only
ever be as light as the window behind it allows — measured side by side on
the same backdrop it sat visibly darker than Messages'. Flat colours, both
appearances.

### The bubble

Ten rounds of measuring against the real thing, each round correcting the one
before (`GUI-IMPROVEMENTS.md` rows 177–178 have the blow-by-blow). The final
geometry, in points at 13pt text:

| | |
|---|---|
| Corner radius | **17** — an absolute of the design; it does NOT scale with the font |
| Radius rule | `min(17, height/2, width/2)` — single-line bubbles fall out as capsules, no separate branch |
| Visible text inset, each side | 13 |
| Text inset, top and bottom | 7 |
| Tail size | an absolute, like a pen width — one size on every bubble (`tailScale` = 17) |
| Tail drop BELOW the body | 5.1 (0.30 × tailScale) |
| Corner landing on the bottom line | 0.47 × radius — the one tail number that follows the radius |
| Tail tip, INSIDE the body's edge | 6.5 (0.38 × tailScale) |
| Hook rejoins the bottom edge | 14.5 in (0.85 × tailScale); root width ≈ 6.5 |

The two costliest wrong assumptions, both of which survived several rounds:

- **Nothing scales with the font.** The radius measured the same across two
  text sizes; so did the whole tail. An early pass scaled both down by our
  smaller font and every bubble read as subtly wrong beside Messages. (The
  OLD version of this section said the opposite — "scale the proportions to
  the corner radius". That advice cost us three passes. Constants.)
- **Cross-app constants come only from screenshots with BOTH apps in them.**
  Deriving one from two separate captures needs each capture's
  pixels-per-point; we guessed one wrongly and shipped a tail a fifth too
  large. Same screenshot, same screen — the scale cancels out.

Drawing the outline (still one continuous path, not a rectangle plus a
triangle):

- **The corner-to-tail joint is about the TANGENT.** The silhouette reaches
  its deepest inset exactly at the bottom line while travelling straight
  DOWN. A corner that lands travelling horizontally meets the tail in a cusp
  and the tail reads as a comma stuck under the bubble.
- **The jog into the tail gets exactly the radius of height**, held nearly
  flat for the first half with the dive concentrated in the last (a cubic
  with vertical end-tangents; late control ~0.215 of the span, early ~0.30).
  A longer span drifts early and reads as a diagonal cut into the side; a
  weighting that carries inset early reads as the bubble bulging.
- **No sharp vertices anywhere.** The tip is rounded about 1.5pt across, and
  the hook meets the bottom edge in a small curve, not a corner.
- **The underside of the tail is CONCAVE** — a diagonal with a mild sag
  toward the bubble, not a deep scoop. That curve, not the tip, is what makes
  the shape read as a tail.
- **Draw inside the bounds you are given.** Ours drew past its rect at first
  and was clipped — a clipped tail is severed, not pointed.

### Selecting text in a bubble

Messages pins its selection colours the way it pins its bubble colours:
light-appearance selection blue **(174, 218, 255)** behind the selected run
in BOTH appearances, with the selected glyphs painted in the bubble's own
fill. The system's dark-mode selection colour is a grey-slate that reads as
broken beside it. Two porting notes: our UI toolkit's built-in text selection
drew an unstylable grey and we had to drop to the native text control to
style it at all — check the platform's early; and the hook that styles selection must
be one that runs when selection machinery actually attaches (ours had a
first attempt that configured a text editor that did not exist yet, and it
failed silently).

### Tails mark turns, not messages

One tail per RUN: on the last thing a participant said before the other one
answered. A tail on every bubble makes three sentences look like three
separate attempts to get a word in — and it is the kind of thing that looks
fine in a screenshot of two messages and wrong in a real conversation.

The newest message always has a tail, since its turn has not been answered
yet. Anything nobody SAID — we have one such item, a note that a restore
happened — wears no tail and does not end anyone's turn; the rule looks past
it to the next thing that was actually said.

### What counts as a message

More things than you would first assume, and this is the part that matters
most for how the window reads:

- **What the assistant says.** Obviously.
- **What the teacher types.** Obviously.
- **Tool results.** "The preview is rebuilding now" is the assistant
  ANSWERING. That it came from a tool is machinery, and the teacher is not the
  audience for machinery. As plain lines with an icon these read as a log
  spliced through a conversation.
- **The plan.** It used to live only in the approval card, so pressing Go or
  Cancel destroyed the description of what had just been agreed to — and with
  it the context for everything after. A conversation you cannot scroll back
  through is not a conversation.
- **The question.** `planQuestion` / `deployQuestion` / `scheduleQuestion`
  (the last under a scheduled deploy's card, #184) is its own message, which
  is what lets the card below be nothing but buttons.
- **The teacher's ANSWER.** Pressing Go records "Go" as a teacher message, in
  their bubble on their side. Reading back a conversation where the assistant
  asked, nothing answered, and yet something plainly happened is worse than
  not being able to read it back at all.

The general rule: **anything that is part of the conversation belongs IN the
conversation, and a control that owns text destroys that text when it
resolves.** Leave controls the choice and nothing else.

### The typing indicator

**A THOUGHT bubble, not a speech bubble** — a capsule with two plain circles
stepping down toward the speaker, the comic-strip sign for thinking, shown on
the assistant's side whenever the model is thinking or a tool is running —
both are waits with nothing on screen, and a teacher does not care which.
Ours wore the speech tail for a while and it read as off without anyone
being able to say why: a tailed bubble means SAID, circles mean composing.

Measured from a screen recording of Messages, as ratios of the capsule's
height (which equals a single-line message bubble, so the indicator occupies
the slot of exactly the thing it stands for): capsule ~1.7× as wide as tall;
dots 0.24 of the height with a gap about half a dot; the larger circle 0.41,
poking about two points past the lower corner; the smaller 0.14, below and
outside with a sliver of gap. Each dot lags the one before it (about 0.18s)
so the three read as a wave rather than a blink.

**Draw the capsule and both circles as ONE geometry filled once** (whatever
the platform's path-union is). As separate shapes, any translucency doubles
where they overlap and the join shows as a brighter seam.

### The box you type in

- A rounded field — continuous rounded rectangle, radius 17 — with the send
  button INSIDE its right end, rather than a plain field with a button parked
  beside it.
- **Never disable it to mean "busy".** A disabled field cannot hold keyboard
  focus, so the system moves focus to the next thing it can find; ours landed
  on the first disclosure group in the suggestion shelf, which looks like a
  bug in something else entirely. Typing and SENDING are separate
  permissions: the box stays live so a teacher can write their next message
  while they wait — every messaging app allows this — and only the send waits
  for the run to finish.
- **Focus returns to it after every send.** Two commands in a row should not
  need a click in between. This is also what keeps the arrow-key history
  usable, since that depends on the field having focus.
- Up and Down walk the teacher's own previous messages; see the history rules
  recorded in `GUI-IMPROVEMENTS.md` row 157.

### Two small things that are easy to skip

- **Emphasis has to be rendered.** Plans mark their headings bold, and in
  SwiftUI `Text(someStringVariable)` does not parse markdown at all — only
  string literals do — so it reached the teacher as literal asterisks until
  the text was parsed explicitly. Whatever your toolkit is, check how it
  treats a runtime string; several style literals only.
- **The suggestion chips take the pointing-hand cursor.** A plain button style
  keeps the look and suppresses the cursor, so it has to be put back by hand.

### How to get this right in less time than we did

Measure — and close the loop. Guessing produced wrong shapes; one screenshot
and a twenty-line script that read the pixels produced right ones in minutes.
The full method, each part of which was learned by paying for its absence:

1. **Trace silhouettes, don't eyeball.** Per-row min/max of the fill colour
   gives the exact edge profile; every number in the tables above came out
   that way.
2. **Only same-screenshot comparisons.** Both apps in one capture, or the
   pixels-per-point uncertainty eats the answer.
3. **Render YOUR result and measure it the same way.** The passes that
   shipped wrong all trusted arithmetic about what the code would draw;
   the passes that stuck rendered the real control offscreen and walked its
   pixels against the reference trace. Insets especially: native text
   controls put slack around their glyphs that no spec predicts — our final
   paddings are asymmetric (12 leading, 9 trailing) purely to cancel what
   the label actually draws, and only the render-measure loop could have
   found that.
4. **Expect the reference to correct you more than once.** Ten passes, each
   started by a human eye catching what the previous measurement missed, and
   each ending with the pixels agreeing the eye was right.

## Plan mode, undo, and how often to back up

Three decisions taken on the macOS side on 2026-08-15 that Windows should
match, because they are about how much to trust a local router rather than
about either platform.

### Plan mode: the model says what it heard before it acts

A local router is wrong sometimes. Measured over 290 trials, the small model
puts about **one request in five** on the wrong tool. Plan mode turns that
from something that happens into something a teacher declines: a write runs
its `plan_` twin first, the plan is shown in the twin's own words, and
nothing happens until they press Go.

- **Writes only.** Reads answer immediately. Gating "what do students see
  right now?" makes every question two clicks and teaches people to press Go
  without reading — which costs the gate its whole value.
- **Always on for the small model.** On the 1.5B it cannot be turned off at
  all; 79% is not a rate at which anyone should be handed a "stop asking"
  button. The macOS build ignores a remembered "off" answer when it finds
  itself on that tier, so a teacher who turned it off on a capable machine
  does not inherit that on an 8 GB one.
- **Offered off after five in a row, once, on the capable model only.** Trust
  is earned rather than assumed, and the offer arrives while five correct
  plans are still fresh rather than months later in a settings pane. A Cancel
  RESETS the run: somebody who has just stopped the assistant doing the wrong
  thing must not then be asked whether they would like it to stop asking.
- **Deploys always ask, plan mode or not.** A deploy puts work in front of
  students straight away. Undo Deploy takes it back, but not what they have
  already seen.
- **The offer today (#1220, ruling 286.1).** The two bullets on the offer above
  are how it began. Now, on both computers and with either assistant, a card
  "There is a setting for this" stands at the end of the conversation after
  fifteen accepted plans, counted app-wide, until **Just Do It** or **Keep
  Checking** is pressed, and never again after that. Just Do It is the switch
  in Settings: one Settings step on the Undo list and the same trail line. The
  words are `AssistWording.stopAskingOffer…` and the rule is
  `shared-rules.json` → `assistantConfirmation.mentionedAfter`. On Windows,
  `AssistStopAskingOffer` decides and `AssistWindow` shows it; until #1220 a PC
  said one sentence instead.

### A plan has to be able to SAY it is a plan (#150)

The mark that puts Go and Cancel under a plan is `AssistToolOutcome.isPlan`,
and only `AssistToolOutcome.planned` sets it. `AssistAgent.showPlan` treats an
unmarked outcome as a REFUSAL — it prints the words and offers nothing to
press — which is right for "no page is called that" and fatal for a real plan.
Swift's type cannot go wrong the way Windows' did in #70 (a twin returning a
bare `string`, which cannot carry the mark at all), but the CONSTRUCTOR can:
`isPlan` defaults to false, so a twin whose happy path is built with `.read`,
`.wrote` or a bare `AssistToolOutcome(...)` compiles, reads correctly in every
text assertion, and makes its write unrunnable from the window. Measured on
`92a7099a`: all ten `plan_` tools marked their happy path, so this is a pin,
not a fix. Two tests hold it:

- `AssistPlanModeTests.testEveryPlanToolOnTheSurfaceCanSayItIsAPlan` runs every
  tool on the MCP surface whose name begins `plan_` on a happy path and
  requires `isPlan`. It walks what EXISTS rather than deriving twins through
  `planTwinName`, because that derivation is the map under test and it once
  missed `plan_curriculum_mentions` entirely; a `plan_` tool with no case in
  its table fails by name. `plan_scheduled_deploy` is given a moment two days
  ahead of the real clock, because its "That deploy cannot be scheduled." is
  ALSO marked a plan (it lists what has to be true of the Mac, which a teacher
  can act on and retry — left as it is, and harmless in the window, where the
  approval gate asks first and never runs this twin), so a fixed past date
  would pass for the wrong reason.
- `testEveryCardThatReachesAPlannedWriteStopsAtGo` says every card whose tool
  is a write with a twin, through `AssistAgent.say` with plan mode on, and
  requires the pending call, no tool result, and `AssistWording.planQuestion`
  last. `testTheArticleFormOfMakeRoomIsAPlanThatCanBeAccepted` then presses Go
  on "make room for a class at Unit 3, Day 4" and checks Day 4 moved to Day 5.

That sentence is also why `cardPhrasings.parsed` has ten entries for nine
families. The matcher always took "a" as a count of one and refused "a
classes", but the contract only ever DECLARED "two classes", so Windows could
not know the article form was expected and shipped without it — on the
sentence #70 and the tool's own `TEACHERS SAY` clause both use as their
example. A generated contract can only describe what the generating side
thought to put in it; a form this app accepts and does not declare is
invisible to the other one. It is a second entry rather than a changed
example, so the entry Windows already implements stays byte-for-byte.

### A tool the model was not offered is refused, not run (#327)

The window shows the local model thirteen tools; the runner can run all
forty-six, because the same runner answers Claude Code over `--mcp-stdio`,
and `AssistToolRunner.definition(named:)` looks through all of them so the
approval gate can read `needsApproval` off anything. Until #327 nothing in the
agent asked whether the model had been OFFERED the tool it named, so a local
model reaching past its list was obeyed — `re_date_classes` behind its plan
(the tool kept off the local list precisely because re-dating a section is
too large a change to reach through a router that is right four times in
five), and `add_curriculum_mentions` with NO plan at all, because
`planTwinName` derived `plan_add_curriculum_mentions`, which does not exist,
and the gate runs a write it finds no twin for. The contract generator had
the same blind spot in silence: it asks the surface whether a twin exists, so
it simply left that pair out of `tools.planTwins`.

Three changes, each closing one layer:

- **`AssistToolDefinition.irregularPlanTwins`** lists both irregular pairs
  (`schedule_deploy` → `plan_scheduled_deploy`, `add_curriculum_mentions` →
  `plan_curriculum_mentions`) explicitly. `tools.planTwins` gains the second.
- **`AssistAgent.think()` refuses a tool that exists but is not in
  `tools.definitions`**, above the readability and course gates, because what
  the model was not offered is not an answer whatever its arguments say. The
  turn is wound back exactly as for an echo; the teacher reads
  `AssistWording.didNotFollowThat` — reused on purpose, since from their side
  this IS a misroute, the sentence says both true halves (nothing changed; say
  it another way), and a sentence of its own would have to describe a tool
  list, which rule 1 forbids — and the trail gets `assistant named a tool it
  was not offered`, the only line that tells this apart from an echo. Cards
  never pass through `think()`, so the tools only a card reaches (re-dating,
  making room, backing up) keep working. A name that exists NOWHERE is left as
  it was ("There is no tool by that name.", back to the model), because that
  is documented behaviour the issue did not set out to change.
- **The plan-mode structure tests walk all forty-six tools**, and a new one,
  `testEveryPlanToolIsSomeWritesTwin`, checks the other direction: every
  `plan_` tool is exactly one write's twin, so a plan the gate can never show
  is red by name. Pinned by
  `AssistWindowBindingTests.testAToolTheModelWasNotOfferedIsRefusedAndNothingRuns`
  (re-dating, the curriculum write and a plan twin named directly, plan mode
  OFF) and `testANameThatExistsNowhereStillGoesBackToTheModel`.

**Rejected:** refusing unknown names too (it changes behaviour this issue did
not touch, and the readability section above documents it); a sentence of its
own for the refusal (above); refusing only `mcpOnlyTools` rather than
everything off the offered list (the local list also hides
`remember_timetable`, `re_date_classes` and every `plan_` twin, none of which
a model should reach either).

#### On Windows (#350, 2026-09-30)

The window passes the agent the FULL served list (`AssistAgent.ServedTools`);
a name on it and not on the narrowed list is refused in `Run` after the
cut-off gate and above the readability and course gates, with 5a's
`WindTheTurnBack` and `didNotFollowThat`, and the trail line `assistant named
a tool it was not offered`. With `ServedTools` unset (the tests' default)
nothing is refused, because a refusal decided from a list the agent was never
given would be a guess. `plan_curriculum_mentions` now marks its answer as a
plan (it returned a bare string, so the window read it as a refusal and never
offered Go), and `PlanTwins` carries the irregular pair.

### Undo is not version control, and it should not pretend to be

Worth stating because it is easy to assume otherwise: **courses are not git
repositories.** Nothing in the toolchain runs `git init`. The undo history is
in-memory before/after snapshots of the files each tool touched, held as a
stack for the life of the conversation, and it is gone when the window
closes.

It has one property worth copying exactly: before restoring a file it
compares what is on disk to what it wrote, and **skips anything the teacher
has edited since**. Publishing a class, then spending ten minutes writing it
in Obsidian, then saying "undo that" must not cost those ten minutes.

### Three verdicts, not two: a file that is already back (#555, 2026-10-17)

Until #555 the rule had two outcomes: a file that still held what the change
left was put back, and ANYTHING else was skipped — and a change with a
skipped file stayed on the list. A file an earlier press had already put back
holds the copy from BEFORE, which is not what the change left, so it was
skipped too. Once one press had taken a change back in part (one page put
back, an edited one left alone), the change could never come off the list:
the teacher set the edited page back, pressed Undo again, and was told the
page they had already got back "has been edited since". Measured on
`origin/dev` 05142a403: the second press of `SectionVerbsEndingTests`' partial
undo ended "took part of the last change back" with the entry still there.

Every file now gets ONE verdict, `AssistUndoVerdict.of` in
`AssistChangeHistory.swift`, and the rows are `contracts/assist-cases.json` →
`undoFiles.files`:

- **alreadyBack** — the disk holds the copy from before. Nothing is written,
  it is NOT counted as put back (`AssistUndoResult.restored` still means
  "written by this press", so the trail's counts, the start-of-year
  `putBack` count and `writesWithNoNewUndoEntry` stay true), and it does not
  hold the change on the list.
- **putBack** — the disk holds what the change left; the copy from before is
  written back, or a created page removed.
- **leftAlone** — neither; the teacher's newer work. Nothing is written and
  the change stays, unless the file is a rollover's website record (#959,
  Russell, Round 42 number 13): that one is given up, the change comes off,
  and the next undo reaches the dates (`undoFiles.websiteGivenUp`).

Three details, each from the plan review, each a contract row:

- **"No file" means NOTHING is at the path**, never "could not be read as
  text". A folder or a non-UTF-8 file reads back as nil through
  `String(contentsOf:)` exactly as an absent file does; treating that as gone
  would call a created page that is still there "already back" and take the
  change off with the page never removed. So an unreadable file matches
  neither copy and is left alone. The same rule now applies to the source
  half of a move (`after` nil): before #555 a non-UTF-8 file at that path
  compared equal to nil and was WRITTEN OVER (measured by the must-fail run).
- **Before is compared first.** It only matters when before equals after —
  the all-absent row is the plain case — where nothing would be written;
  comparing after first would try to remove a file that is not there, fail,
  and hold the change on the list on every press.
- **A modified page the teacher has since deleted stays leftAlone**, as it
  was — decided, not an accident: the deletion is the teacher's newer work,
  so the change waits for them.

The runner's sentence is chosen in one place, `AssistUndoResult.answer`
(raw values are the `AssistWording` keys the contract's `undoFiles.presses`
rows name, except `gaveUpOnTheWebsite`, a new website deployed since, whose
words are `UndoNewWebsiteAfterRollOver.stillOnline`): every file back → `undid` (the change came off, whether this
press wrote anything or not); something written and something left →
`undidPartly`; nothing written and something left → `couldNotUndo`, which is
also what a repeat press gets while a page is still edited (no new
sentence). A press that only finds files already back still reaches step (c)
of `undoLastChange`, so the preview comes back up; and an undo that wrote
nothing now starts the preview it stopped at step (a) — until #555 those two
refusals left a running preview down, and a repeat press always lands there
(`AssistToolRunnerTests.testAnUndoThatFindsEveryFileAlreadyBack…`,
`testAnUndoThatWritesNothingPutsThePreviewBackAsItWas`).

**Rejected** (Russell chose option 2 of three in the issue): **option 1**,
taking the change off after any press that wrote something — it silently
throws away the undo of the page that is still edited, which is the thing the
skip rule exists to protect; **option 3**, keeping the old rule and telling
the teacher to use the backup — the change stays stuck on the list and every
later press refuses, which is the fault reported.

### Which tools record an undo entry, and which deliberately do not

**A tool records an entry only when taking it back is WHOLE.** Written down
2026-09-18, after Windows found that three tools —
`add_curriculum_mentions`, `make_room_for_classes` and
`add_classes`/`add_next_class` — opened an entry and never closed it
(`UndoHistory.Begin` … no `End`), and that the other five closed theirs only
on the path where nothing threw. The consequence was two-sided and entirely
silent, which is why it lived so long: the tool recorded NO entry at all, so
"undo that" answered that nothing had been changed — while `add_next_class`'s
own reply promised the page could be taken back — and the still-open entry
then swallowed the NEXT operation's files and committed them under the
earlier description. A teacher who made room, published a class and said
"undo that" was told they had made room, and had the publish taken back with
it.

**The pairing is no longer something to remember.** Every recording site is
now `using var recording = UndoHistory.Record(_undo, "…");` with
`recording.Done()` where the operation finishes. Leaving the scope any other
way — a throw, or a `return` added years later by somebody who never read
this — abandons. An inner scope is a no-op, so the outermost call still owns
the entry and a tool that calls another tool records one operation rather
than two. The five older sites each wrapped their individual file writes in
`try`/`catch` and nothing else, so a `ReadAllText` outside those — a page
Obsidian deleted between the plan and the Go — escaped the method with the
entry still open, and it was still open when the teacher asked for the next
thing.

**Where that exception then goes differs by tool, and the difference matters
more than it looks.** Re-dating, syncing dates, curriculum, making room and
duplicating are called through `PlantoirTools.Guarded`, which catches
`IOException` and `UnauthorizedAccessException` and turns them into an ANSWER
the teacher reads. **Publishing and unpublishing are not**:
`PlantoirTools.Act` catches only `AssistRefusal` and
`OperationCanceledException`, so anything else leaves the tool altogether —
no answer is built, `CarryingTheConversationBackup` never stamps the result,
and the teacher gets a protocol-level failure naming no backup at all. The
undo entry is abandoned either way, which is this section's subject; the
reply is worse on the publish path than on any other, and that gap is
[issue #165](https://github.com/russellgordon/plantoir/issues/165) rather
than something fixed in passing.

**Abandon on a throw, rather than committing what was written — and this was
a decision, not a default.** The case to think about is a publish of five
pages that writes three and then throws. Committing the entry (an `End` in a
`finally`) would make those three undoable, which sounds strictly kinder. It
was rejected because **the description is written at `Begin`, from the
PLAN**: the entry would say "published “A”, “B”, “C”, “D” and “E”", and
`AssistWording.Undid` reads that clause straight back to the teacher — "Earlier,
you published A, B, C, D and E" — at the one moment they are checking that
the right thing was put back. A truthful file list under a false sentence is
the failure rule 5 of `CLAUDE.md` names: a line describing what did not
happen is worse than no line, because it will be believed. The mac reaches
the same place from the other end — `AssistToolRunner` records a whole
`AssistChange` only after the operation returns, so a throw records nothing
(a publish that stops part way answers `publishStoppedPartWay` and calls
`history.record` never) — so abandoning is also what matches.

**The cost is real, and on one path it is not yet covered.** The conversation
backup is taken before the first write and is the way back for everything
here. On the tools that go through `Guarded` the teacher reads a sentence and
can be pointed at it. On the PUBLISH path they currently cannot: the
exception leaves the tool, so no reply is built and no backup is named, and
they are left with a failure and a half-published section. (Since #412,
2026-10-03, both apps say one key, `wording.publishStoppedPartWay` — "Only
part of {what} was changed before this stopped: {problem}", for a unit and
for a page list alike; the mac's page-list path said "Nothing was changed"
until then, which was false of the pages before the one that failed — and
the in-app assistant adds `wording.restoreSectionPutsItBack` when the
conversation saved a copy, naming the banner's Restore Section button. An
outside assistant is not pointed at it: the button is in Plantoir's
assistant window. Originally [issue
#165](https://github.com/russellgordon/plantoir/issues/165).)

The rule both apps now follow, tool by tool:

| Tool | Records undo? | Why |
|---|---|---|
| publish / unpublish, re-date, sync dates, rollover | yes | Files edited in place, nothing renamed. |
| `add_classes` / `add_next_class` | yes | Created pages are recorded with no "before", so undo deletes them. |
| `add_curriculum_mentions` | yes | One page, one block, edited in place. |
| `make_room_for_classes` | **no** | Renames later days, re-dates every class after the insertion point, rewrites the links that pointed at the old names. |
| duplicate as next class | **only when nothing else moved** | The common case moves nothing; the rest is a make-room. |

**What was rejected, and why it matters more than what was chosen.** The
obvious fix for make-room was to record the whole thing and let undo put it
all back. It was rejected because undo is not a transaction: it restores
files whose contents still match what was written and SKIPS the rest, so a
teacher who touched one page in Obsidian gets a half-undone shuffle — some
classes renamed, some not, links pointing at both. A partial undo of a
rename is worse than no undo, because nothing tells the teacher which half
happened. So the way back for anything that shuffled is the backup taken
before it, and the reply says so — `AssistWording.otherClassesMoved` on the
mac since 2026-09-19, `ClassChangeWording.OtherClassesMoved` on Windows,
which has a second form naming the backup's FILE and asserts its
no-file-name form against the contract key. The mac reached the same answer
first and Windows mirrored it rather than improving on it.

**The condition is renames OR date moves, and the duplicate path was the one
caller that never got wired to it.** `ClassInsertionPlan` carries two lists —
`renames`, only ever WITHIN the unit being changed, and `moves`, every class
of every LATER unit, re-dated and never renumbered — and
`ClassInsertionPlan.movesAnythingElse` has answered about both since
make-room was written. Keyed on `renames.isEmpty` alone, duplicating the LAST
day of a unit renamed nothing, re-dated every class of every later unit, and
offered an undo that took back the copy and left the rest of the year moved
with nothing said about it. Windows found it while building its own
duplicate ([#149](https://github.com/russellgordon/plantoir/issues/149)) and
proposed the case; the mac widened its gate in
[#163](https://github.com/russellgordon/plantoir/issues/163).

Both halves are contract data: `contracts/class-planning.json` →
`duplication`, with `undoRule`, `forcedUnpublished` and three cases, run by
`ClassPlanningContractTests.Duplication_MatchesContract` on Windows and
`ClassPlanningContractTests.testDuplicatingMatchesTheContract` on the mac.
**Case 2 was RED on the mac the first time its runner ran**, which is the
handover working rather than damage, and it is written down here because a
case nobody remembers catching anything is a case somebody eventually
simplifies away.

**The plan card counts the UNION of the two lists, not either one.**
`ClassInsertionPlan.otherClassesMoving` (Windows:
`DuplicateClassPlan.OtherClassesMoving`) dedupes case-insensitively on the
page TITLE, which works because `moves` carries each page under the name it
will HAVE. Adding the two counts instead would say 5 where three pages move;
counting renames alone printed no line at all in exactly the shape that
re-dates a teacher's whole year, and that is the card they agree to. The
number is `expectOtherClassesMoving` in each contract case.

#### The PLAN says it too (#185)

**A duplicate that moves other classes now warns on its plan card that "Undo
that" will not take it back — before Go, where a teacher can still say no.**
Added 2026-09-26 ([#185](https://github.com/russellgordon/plantoir/issues/185)).
Make-room's plan has said so since it was written; the duplicate's plan said
how many later classes would move and nothing about the undo, although a
duplicate that moves other classes IS a make-room (the table above), and the
reply then told the teacher after the fact. The warning is
`AssistWording.makingRoomCannotBeUndone(noun:)` — the SAME key make-room's plan
says, not a new one — appended in `duplicateClassPlan` under exactly
`ClassInsertionPlan.movesAnythingElse`, the property `duplicateClass` reads to
withhold the undo. So the card warns exactly when the undo will be refused and
never when it will be offered, and the contract pins that per case:
`contracts/class-planning.json` → `duplication.undoRule.planWarns` (with
`replySaysWhenWithheld` and `replySaysWhenOffered` for the reply), asserted in
both directions by `testDuplicatingMatchesTheContract` through each case's
`expectUndoOffered` — cases 1, 2 and 4 warn, 3 and 5 do not. The card takes
the course's own noun (`makingRoomCannotBeUndoneForAMeeting` in a club); the
model's copy of the plan says "class" whatever the course calls them, as every
#267 plan does, and `ClubNounTests.testTheNounNeverReachesWhatTheModelReads`
already runs a club duplicate whose later weeks move, so it checks the new line
without a test of its own.

**One sentence per TENSE, not one sentence.** The issue asked for "one
sentence" for the caveat, and the literal reading — a single tense-neutral
sentence for plans and replies — was rejected: it would have changed two
sentences teachers already read, "moved" is false on a plan (nothing has moved
yet) and "move" reads oddly after the fact, and Windows' reply form names the
backup FILE, which exists only after the change. So the pair is deliberate:
`makingRoomCannotBeUndone` on every PLAN that moves other classes (make-room
and the duplicate), `otherClassesMoved` on every REPLY (the duplicate and
make-room). What #185 was really about is that there be no inline copy, and
the last one is gone: make-room's reply typed the caveat out in full and then
a tail telling the teacher to look the section over before publishing; it is now
`otherClassesMoved + " " + lookTheSectionOverBeforePublishing`, byte-identical
to what it said before (measured against the literal on the unchanged branch
first). Since ruling 221.8 (#1151) the tail belongs to the answer itself
(`ClassInsertionPlanner.apply`), after the sentence that says the new pages are
hidden until you publish them, and `otherClassesMoved` stands alone, so each is
said once.

**Also rejected:** dropping make-room's tail (`lookTheSectionOverBeforePublishing`) so the
two replies match (it changes a shipped sentence Claude Code reads over MCP
and buys a teacher nothing — naming it costs one key); one combined key for
caveat plus tail (a second copy of the caveat's text in the contract, which is
the thing #185 is about); a new key for the duplicate's warning (identical text
to `makingRoomCannotBeUndone` — two keys with one value is how they drift);
renaming `makingRoomCannotBeUndone` to something generic (a rename changes the
generated file for no gain, and Windows owes the key under its current name in
#274).

**Windows did it on 2026-09-30** (#346, parity bundle 2):
`DuplicateClassPlan.Describe()` adds `AssistWording.MakingRoomCannotBeUndone`
when `MovesOtherClasses`, asserted both ways in `DuplicateClassTests`
(`APlanThatMovesOtherClassesWarnsTheUndoWillNotHelp`, and its absence on the
last-class plan). Since parity bundle 7 (#274) `Duplication_MatchesContract`
runs every case, the numbered ones in a numbered course, and reads
`undoRule.planWarns` too: the warning is on the plan exactly when the undo is
withheld. The trap: `OtherClassesMoved` is the past tense and must not go
on a plan.

**Windows' make-room plan says it too since 2026-10-16 (#530).** Until then
only the Section menu's card carried it, as the `FromTheMenu` twin (#489); the
in-app assistant's make-room card and the model's copy left it out, which
contradicted "on every PLAN that moves other classes" above.
`PlantoirTools.PlanMakeRoomForClasses` now appends it when
`InsertPlan.MovesOtherClasses` is true (renames or moves, the mac's
`movesAnythingElse`; `DuplicateClassPlan.MovesOtherClasses` reads the same
property). The model's copy gets the class form, as the mac's `makeRoomPlan`
does. The card gets the course's noun on the assistant's card, or the
`FromTheMenu` twin on the menu's card, and never both. `InsertPlan.Describe`
stays pure. Its "New, and hidden until you publish it:" line already says
the new pages start hidden, so the mac's separate line was not copied. Pinned
by `InsertClassesTests.TheAssistantsCardSaysUndoWillNotTakeItBack_WhenOtherClassesMove`,
`NoUndoWarningWhenNothingElseMoves` and `TheMenusCardSaysItsOwnTwinAndNotTheAssistants`,
by `ClubNounTests.AClubsTeacherReadsMeeting` (the meeting form), and by a
scenario PROPOSED from Windows, `assist-cases.json` → "the make-room card says
Undo will not take it back when other classes move (proposed from Windows,
#530)". All of these were red before the change and are green after
(MEASURED). The scenario is expected green on the mac, and a `mac` issue
([#553](https://github.com/russellgordon/plantoir/issues/553)) asks
for that to be confirmed. REJECTED: an `insertion.undoRule.planWarns` list in
`class-planning.json`. It would be a second structure for one rule, and the
scenario pins the CARD, which is what #530 is about.

#### Three things the duplicate did that nothing was watching

All three were found from the Windows side and closed on the mac in #163.
**Windows took them back on 2026-09-30** ([#200](https://github.com/russellgordon/plantoir/issues/200),
parity bundle 2), and its shipped code had had B — the rejected fix below —
since #149: `AssistWorkspace.ApplyDuplicateClass` now strips the copy's
inherited per-section keys (`PageFrontmatter.WithoutPerSectionKeys`), abandons a
copy it cannot read back as hidden (`ClassChangeWording.TheCopyCouldNotBeMadeHidden`,
trail `class copy not made`), and asks the insertion what it CREATED rather than
comparing the destination's text (a private overload of `ApplyInsertClasses`
hands back the paths of the blanks it wrote). Windows' test for A cannot use
the mac's invalid-UTF-8 page — .NET reads one without complaint — so it turns
`Unit 1, Day 5.md` into a FOLDER of that name after the plan, which skips the
rename the same way (`DuplicateClassTests.ALinkRewrittenInsideTheLessonCannotFoolTheGuard`).

**1. A copy could arrive already visible to students.** The copy is given a
plain `publish: false`, but the build consults `publishForSection<N>` FIRST,
so a source page carrying that key beats it and the copy is readable the
moment it exists.

**Why the guard is written for a value the reader will not vouch for, rather
than for one key.** After
[#176](https://github.com/russellgordon/plantoir/issues/176) the important
`cannotTell` shapes PUBLISH — a key whose value continues on an indented line
reaches the site as the string `'false false'` — so "there is a flag and this
app will not guess what the build makes of it" is not a shrug, it is a page
students may well be able to read. A copy this app cannot vouch for is exactly
the copy to act on. That argument stands whatever the frontmatter turns out to
say, and it is the reason to prefer it to a test for one key name.

**And the per-section key really is reachable**, by a route the app itself
builds. `AssistPageVisibility.isSectionLocal` decides from the PATH, so the
app writes `publishForSection<N>` onto COURSE-LEVEL pages — that is what the
key is for — and `AssistSectionGraph.read` walks
`ClassPages.pagesOfSection`, which enumerates the whole course directory minus
other sections' folders. So a course-level page titled "Unit N, Day N" that
has been published for this section is nameable in "duplicate X as my next
class" and carries the key, with no teacher doing anything unusual. (An
earlier draft of this section cited 324 shipped example pages as carrying it.
That was wrong and is worth recording as wrong: the 324 is a count of files
whose `%%` comment mentions the key by name — `_DUPLICATE ME.md` says "such as
createdSection1 dates or publishForSection1 flags" — and NO shipped
`example_content` page carries it as a frontmatter key at all. A measurement
that is wrong is worse than none.)

Measured in the real toolchain image (`teaching-quartz:src-0b2b2e9c`, CPython 3.11.15,
PyYAML 6.0.3, python-frontmatter 1.3.0), calling the build's own
`process_frontmatter` and then applying `patches/publish.ts`'s rule:

| the copy's frontmatter, for section 1 | after the build | the site |
|---|---|---|
| `publish: false` + `publishForSection1: true` | `publish: True` | **VISIBLE TO STUDENTS** |
| `publishForSection1: true`, `publish: false` inserted at the top of the block (what `AssistPageVisibility.setting` writes) | `publish: True` | **VISIBLE TO STUDENTS** |
| `publish: false` + `publishForSection1: false` (the rejected fix — hidden, and unpublishable) | `publish: False` | HIDDEN |
| `publish: false`, the per-section key REMOVED — which is the control, and is what ships | `publish: False` | HIDDEN |
| `publish: false` + `draftSection1: false` | `publish: False` | HIDDEN |
| `publish: false` + `publishForSection2: true` (another section's key) | `publish: False` | HIDDEN |

The FILE says `publish: false` and the site shows the page, which is the
worst available shape: the teacher's own page looks hidden. Only THIS
section's per-section publish key can beat the plain one — a key naming
another section is deleted unread.

**What was REJECTED, and it is the answer this piece shipped first.** Writing
`publishForSection<N>: false` onto the copy as well hides it, passes every
assertion about visibility, and leaves a page **nobody can ever publish**: the
copy is section-local for ever, so `AssistPublishPlan` picks the plain key
from the path and writes `publish: true`, never touching the per-section line,
which goes on winning — while `publishPages` reports "Published 1 page"
without re-reading. Asking again produces the same answer, because the page
still reads as hidden and is listed as a change every time. That is the
failure-that-reports-success this project treats as the worst kind, traded for
a page that merely starts visible. Caught in review before it merged.

What ships instead REMOVES what the copy inherited.
`AssistPageVisibility.withoutPerSectionKeys` strips every top-level
`publishForSection\d+`, `draftSection\d+` **and `createdSection\d+`** line,
with its continuation lines, before anything is written on the plain keys.
`createdSection<N>` goes with the other two rather than being left as inert:
`process_frontmatter` does `post["created"] = post[created_key]` on the line
after the publish one, so an inherited date key would show the SOURCE's day on
the built site while the copy's own file said otherwise — the same precedence
trap, one key over. The build deletes all three families after resolving them,
so removing them changes nothing about a page that was already right.

Then the copy is read back once more, and if the answer is anything other than
a confident `hidden` the duplicate is **abandoned rather than written**.

**That branch is REACHED today, and not by the keys the strip removes.** An
early draft of this section called it unreachable — it is not, and the two
shapes that reach it were measured rather than argued:

| the source's frontmatter | why the copy still answers `cannotTell` |
|---|---|
| a TAB used as indentation anywhere in the block | `PageVisibilityReader.frontmatterBlock` answers `.unreadable`, because the build's own parser throws on the same page. Nothing written here can mend it: the strip and `setting` both find the fences and neither cares about tabs. |
| the block's FIRST line indented, with a top-level `created:` and no publish or draft key | Until #186, `setting` inserted `publish: false` at the top of the block, where the first line that could be its value is the indented one, and `reading(ofValue:followedBy:)` will not guess at that. Since #186 it declines (`.noRoomForAKey`) and the page is not hidden either way. |

Both are pages the BUILD refuses as well — measured in the image, source and
copy alike raise `while scanning for the next token` / `mapping values are not
allowed` — so stopping is the honest answer rather than a shrug, and a copy of
a lesson students can already see is the one thing not to write on a guess.
The branch ALSO covers
[#186](https://github.com/russellgordon/plantoir/issues/186), which since
2026-09-25 makes `AssistPageVisibility.setting` DECLINE to write on the second
row above (`.noRoomForAKey`) rather than insert a key that adopts the indented
line; the read-back still sees a page that is not hidden and abandons the
copy, and it stays the stronger check, because it also catches what the
outcome cannot see (the tab row).

Abandoning is safe by construction: `ClassInsertionPlanner.apply` has already
written the blank class page at that path and `ClassPages.skeleton` writes
`publish: false`, so the teacher keeps a hidden empty page rather than a
visible copy of a published lesson. Because it is reachable, the sentence is a
contract key — `AssistWording.theCopyCouldNotBeMadeHidden`, in the same two
forms as `thePlaceForTheCopyIsStillTaken` — and it says the same two things
that one says, plus one of its own: other classes may already have moved, the
backup is the way back, and **a blank class page is standing on the day the
copy was meant to have**. "Was not copied" on its own reads as "nothing
happened", which would be wrong twice over. It leaves a trail line.

**2. A lesson still sitting where the copy would go was written over.**
`ClassInsertionPlanner.apply` SKIPS a rename whose destination already exists
or whose source it cannot read, which is right in itself and leaves the page
the copy was meant to BECOME holding somebody's real class; the copy was then
written there unconditionally. Deterministic construction, which is also the
mac's test:

- unit 1, days 1–6, duplicate `Unit 1, Day 2` (so the destination is
  `Unit 1, Day 3`)
- `Unit 1, Day 3` is a real lesson whose body links to `[[Unit 1, Day 6]]`
- `Unit 1, Day 5` is invalid UTF-8

In rename order, highest day first: `Day 6 → Day 7` succeeds; `Day 5 → Day 6`
is skipped because the source cannot be read; `Day 4 → Day 5` is skipped
because its destination is still there; `Day 3 → Day 4` likewise. The lesson
is still at `Unit 1, Day 3` when the copy is written to it.

Three guards were REJECTED before the one that shipped:

- **Comparing the destination's TEXT** before and after — "is this still the
  page that was in the way?" This is what Windows does
  (`AssistWorkspace.cs`, the `File.ReadAllText(newPath) == occupying` test)
  and the construction above defeats it: a rename DID happen, so the planner
  rewrites wikilinks in every page of the section including this one,
  `[[Unit 1, Day 6]]` becomes `[[Unit 1, Day 7]]`, the texts differ, and the
  lesson is taken with the guard in place and a comment saying it is handled.
- **A pre-check before `apply`.** It cannot work, and the reason is sharper
  than "it would refuse every ordinary duplicate": when the destination exists
  at plan time it is ALWAYS in `plan.renames`, because it is a numbered page
  at or after the insertion point. Nothing before the shuffle can tell the
  dangerous case from the ordinary one.
- **Sampling "was a page there?" before `apply` and ANDing it with the
  question below.** This one shipped first and was taken out in review, which
  is why it is worth recording: `apply` renames, rewrites links and re-dates
  between the sample and the write, and the premise of the whole feature is
  that Obsidian is open in the other window. A page appearing at the
  destination during that pass reads as "the planner must have made it", so
  the copy takes it — and `before = nil` then means "Undo that" DELETES it.
  The sample cannot make the guard safer and can only make it blind.

What shipped asks the PLANNER what it did, and nothing else.
`ClassChangeOutcome.created` has carried the URLs a change wrote since it was
written, `PlaceholderClassPlanner` fills it, and `ClassInsertionPlanner` was
dropping it on the floor; now it fills it too, and the duplicate refuses
whenever the destination is **not among them** — one condition, asked after
`apply`. That is exact here: `apply` cannot take its `changesNothing` early
return on this path, because `duplicateAsked` has already failed if the plan
added nothing, so `created` holds this page if and only if no file was there
when the blanks were written. Content-free, so link rewriting and date moves
cannot defeat it.

The refusal is `AssistWording.thePlaceForTheCopyIsStillTaken`, and it is the
only sentence in that table answered after a change has BEGUN: the room has
been made by the time it fires, so it says other classes may already have
moved rather than only "nothing was copied", which would be true and would
leave a teacher believing nothing happened. It leaves a line on the trail —
`ActivityTrail.Event.classCopyNotMade`, `contracts/shared-rules.json` →
`activityTrail.mustRecord` → `class copy not made` — because "I duplicated a
class, my classes moved and no copy appeared" is otherwise unanswerable: the
trail records the tool that ran and not what it concluded. The other refusals
on that path record nothing, deliberately, because they answer before
anything is touched.

**3. The undo of a duplicate put a BLANK class page back.** `before` was read
after `apply`, so it was the skeleton the planner had just written, and
"Undo that" restored a blank page while answering `AssistWording.undid`. Past
the guard above it is provably `nil` — either the destination did not exist,
or it existed, was vacated by a rename and the blank standing there is the
planner's — and the recording branch only runs when nothing was renamed or
re-dated at all, where a page there could not have existed. So the undo takes
the copy away, which is what `AssistWording.aCreatedPageCanBeTakenBack` has
said all along.

**The eight duplicate sentences are now `AssistWording` keys.** They were
inline on the mac and gathered in Windows' `ClassChangeWording` — which could
not make contract keys, the generator being the mac's — so both apps said
nearly the same eight sentences with nothing holding them together. Two
render as two contract keys each, because one rendering cannot show both
branches of a sentence that has two. The date is a LITERAL in the generated
file rather than a placeholder: Windows formats a real date before its own
sentence sees it, so `{date}` is a shape that side cannot produce, and
`backedUpCourse` set the precedent with a real file name.

### Back up once per conversation, not once per command

The macOS build originally zipped the whole course before EVERY write. On an
Obsidian vault full of images that is slow and large, and a chat with six
commands made six near-identical copies.

It now backs up **lazily, once per conversation**: the first write makes the
zip, later writes reuse it, and a conversation that only reads makes none.
(The Section menu is the exception, deliberately: it has no conversation, so it
saves a copy before EVERY change it makes, named `_menu-section<N>` — see "The
Section menu, a third client".)
That single zip is also what the assistant's **Restore** offers — putting the
section back to how it was when the chat started, which is the safety net
that makes "just do it" mode reasonable to offer at all.

Two details that make the backups usable rather than merely present:

- **Provenance rides in the file name**, so a teacher choosing among several
  can tell what made each one and why — Plantoir before an assistant chat
  about a particular section, or themselves on purpose. A list of five
  identical-looking timestamps is not a choice anybody can make.
- **Prune only the ASSISTANT's and the Section menu's own backups**, keeping
  the five most recent of EACH per course, counted apart (the menu's
  `_menu-section<N>` copies since #457 batch B on the mac and #489 on
  Windows, so a busy afternoon of menu changes never prunes away the
  assistant's copy from before a chat) — and, since 2026-09-10, only those whose stamp could be true.
  The date lives in the file NAME, this list is sorted by it and its tail is
  thrown away, so a name stamped in another machine's calendar (2569, on a
  zip carried from a pre-fix Thai Mac) would sort as the newest thing in the
  folder and take a real backup's place. Left out of the count, it is never
  deleted either: [09-mac-app.md](09-mac-app.md) → "What an archive or a
  backup is CALLED" says what that costs, since a Mac with a badly wrong
  clock stops being pruned too. A teacher's backup is a decision — they pressed Back Up because
  they were about to do something they were unsure of — and deleting it on a
  schedule they never agreed to is the app overruling them about their own
  work. The assistant's are different in kind: it saves one per conversation
  whether or not anybody asked, so clearing up after itself is its job — and
  so are the menu's, which it saves before every change. A teacher with
  twenty of their own keeps all twenty, and they never crowd out the
  assistant's five or the menu's five, because each is counted separately.
- And prune ONLY backups at that: archives and the wizard's own zips live in
  the same folder and their parsers deliberately reject each other's forms.
- **The zip runs off the main actor, and the window says what the wait is**
  (#351, 2026-09-26). It used to run on the main thread and hold the window
  for up to two minutes after the teacher approved a change. Now a line under
  the three dots names the course being copied (`AssistWording.backingUpFirst`),
  and a second write arriving while the first copy is still being zipped —
  which an outside assistant can now do, because the main thread is free —
  waits for THAT copy rather than making another. A copy that failed is not
  remembered: the next write tries again, and the change it was for is not
  made ([09-mac-app.md](09-mac-app.md) → "No change without its backup"). Each real zip leaves one trail line, "assistant backed up a course",
  with its file name, size and seconds; a reused copy leaves none. **What
  froze the window after Approve was not the zip, though**: it was the
  conversation's LAZY stack, placing itself in a loop that never ended and
  kept the main thread for good; the conversation is a plain stack now.
  How, measured, and what was rejected: [09-mac-app.md](09-mac-app.md) →
  "Every zip is off the main actor (#351)".

### Restore is section-scoped, though the zip holds the course

The backup contains the whole course; a conversation is about one section. A
whole-course restore would silently revert work done in a sibling section
while the chat was open — a teacher may well have been editing Section 2 in
Obsidian while talking about Section 1. So Restore puts back only the section
the conversation was about, and says so on the button.

**Section-scoped means more than the section's folder**, and this is the part
easy to get wrong. The assistant can publish or unpublish a COURSE-LEVEL
shared page for one section, and that lives in the shared file's frontmatter
as `publishForSection<N>` — outside the section folder entirely. Restoring
only `section<N>/` would leave that half of the conversation's work in place.

The macOS build restores both: the section folder's contents, and — in every
shared page — only the keys carrying THIS section's number, spliced back from
the backup's own lines rather than re-derived. Copying the lines verbatim has
three consequences worth keeping: the older `draftSection<N>` spelling
survives untouched where a course still uses it, a key the conversation ADDED
is removed again, and every other section's keys plus the whole page body stay
byte for byte.

**"The keys" means each key WITH the lines it owns (#182, 2026-09-25).** A
value can live on the lines below its key (`publishForSection1: >-` over
`  false`), and a restore that carried or dropped key lines alone published
pages the backup held back and made blocks the build cannot read — measured,
and in `documentation/08-course-config-reference.md` with what was rejected.
One page shape cannot take a key back at all — a block with no column-0 line
for a new key, #186's shape — and that page is left exactly as it is and
COUNTED: `CourseRestorer.restoreSection` returns the count,
`AssistSectionRestore.doneMessage` adds
`AssistWording.sharedPagesWhoseSettingsCouldNotBePutBack` after its own
sentence, and the trail records `page settings left as they were` with the
count and never the pages. Counted rather than named because the walk has no
page titles to hand and it is almost always zero; Windows owes the count, the
sentence and the line (the `windows` issue from #182). The whole-file cases
are `course-management.json` → `backups.restoringOneSectionsKeys`.

The first of those is worth saying out loud now that an ordinary edit
MIGRATES that spelling (`AssistPageVisibility.setting`, issue #107): a restore
still does not, and that is the point. A restore's job is to put back what the
backup held, so a page the backup carried as `draftSection2: false` comes back
that way. Migrating during a restore would mean handing the teacher something
their backup never contained, in the one operation whose whole promise is that
it does not.

The section folder itself is never swapped, for the same reason
`restoreBackup` documents: Obsidian holds the folder open. Its CONTENTS were
emptied and then refilled until #897 C, and a move that failed part way left
the section half empty while the window said "Nothing was put back". Since
then (Russell's ruling on #897, 2026-11-13) the window's restore uses the same
staged swap as Restore from Backup…: the backup is unpacked beside the
courses, the live contents move aside, the backup's move in, and a failure
sends every moved file back. If moving back fails too, the window says the
restorer's own sentence (`backups.restoreOneSection.wording.stoppedPartWay`, or
`stoppedPartWayNothingToOpen` when no page is left set aside:
the section may be a mix, and where the set-aside files are kept) without its
usual "Nothing was put back:" in front, which would then be untrue, and the
trail gets `section restore stopped part way`. Nothing the window says on success changed; the
swap covers the section folder only, so the window still leaves the class
dates and the published record as they are, and leaves a shared page made
since the conversation began alone. Those are the menu route's alone
(`documentation/09-mac-app.md` → "Restoring one section from a backup
(#897 C)").

**Say the surprising part in the confirmation, not in a doc.** Anything the
teacher changed in that section during the conversation goes back too,
including work done in Obsidian, and Plantoir cannot bring that part back.
That sentence belongs in the alert.

---




---

## Where the two surfaces' SCHEMAS differ, and why the mac emits only half of it

Added 2026-09-08 (issue #83). Separate from the `TEACHERS SAY:` phrasings
above: those are the words a model routes on, these are the argument SHAPES a
client is sent.

The mac's surface departs from the Windows server's in two ways, and until this
landed the only record of either was a doc comment on `AssistToolSurface` —
which meant Windows' own contract test restated them in a hand-written array.
A rule with one home in a comment and a second in another platform's test is a
rule with two homes, and this repository already knows how that ends.

`contracts/assist-cases.json` → `toolSchemas.departures` now carries it:

- **`listShapedStringParameters`** — every parameter that is a string carrying
  a LIST, with the separator this surface ADVERTISES and the surfaces it
  appears on. Nine today: seven semicolon-separated, and the two `codes`
  parameters, which use COMMAS deliberately because an expectation code has no
  comma in it and commas are what the Windows schema asks for — the one
  separator the two surfaces agree on. Derived from the DECLARATION, a
  `separatedList(separator:)` case on `AssistSchemaProperty.Kind`, and never
  from the descriptions: those are measured artifacts nobody may reword
  casually, so a generator matching English in them would depend on prose that
  is frozen, and would silently drop a new list parameter worded differently.

  **It shipped incomplete, and the fix is the lesson.** The first version
  marked three call sites and emitted seven, missing `codesHelp` — so a record
  the other platform is told is complete was not. Deriving from the
  declaration protects against DRIFT and does nothing about an OMISSION, and
  those are different failures. What closes it is a test in the other
  direction: `AssistContractTests
  .testEveryParameterThatSaysSeparatedByIsDeclaredAsAList` reads the
  descriptions the generator refuses to read, and fails if one says
  "separated by" while its declaration says plain string. The objection to the
  generator reading prose does not apply to a test reading it — a reworded
  description can only make the test DEMAND a declaration, never silently drop
  one.
- **`absentHere`** — the `preview` flag Windows has and this surface does not,
  with the reason and the rejected alternative.

**The design decision worth keeping, because it was nearly made the other
way.** The first plan had each entry say `{"here": "string", "windows":
"array"}`. That would have shipped **three false statements**: of the nine,
`remember_timetable.dates`, `plan_remember_timetable.dates` and
`plan_scheduled_deploy.classes` are strings on BOTH platforms and merely split
on different characters — semicolons here, commas there (until Windows moved
all three to semicolons on 2026-10-08, issue #469; below). Windows asserts its
departures as an exact set in both directions, so three phantom entries would
have turned that suite red with "these departures are resolved, delete them".

So the mac emits only what the mac can PROVE — the shape on its own surface —
and leaves the intersection to the suite that can see both. That also caught
the semicolon-versus-comma difference on `dates`, which was real, unrecorded,
and invisible to a type-only comparison.

**Windows consumes it now (2026-09-09, issue #122), and the intersection has
FOUR outcomes rather than three.** `AssistSurfaceContractTests` used to keep a
hand-written four-entry array of the type departures; it reads
`listShapedStringParameters` and intersects it with its own declared types
instead. For each entry naming a tool that surface serves: an **array** there
is a genuine type departure; a **string with a different separator** is a
separator difference, asserted against its own exact set; a **string with the
SAME separator is an agreement and nothing is asserted about it**; anything
else fails. That third branch is the one the first plan omitted, and omitting
it turns that suite red for two apps AGREEING — both `codes` parameters are in
it today.

**Two things about that are worth knowing here rather than being rediscovered.**
Windows' `differing` list is built TYPE-only, so a separator difference
produces no entry in it at all — which is why the separator cases needed their
own assertion rather than a branch of the type one, and why putting one in the
type list fails with "recorded as departures and the two apps now agree". And
the separator table stays HAND-KEPT on that side: this surface can emit its
separators because `separatedList(separator:)` knows them, where Windows keeps
them in the runner's `Split(...)` and in `[Description]` prose, neither
reachable from a schema. Consuming this key removed the SHARED copy, not that
one.

**And one difference that side flagged back, recorded as a decision and then
closed (issue #469, 2026-10-08).** `plan_scheduled_deploy.classes` advertised
semicolons here and commas there, and Windows' server SPLIT on commas too, so
an outside assistant that passed "Unit 2, Day 3; Unit 2, Day 4" had four titles
checked, none of which exists — the plan could not say the unpublished one was
unpublished, which is the one thing it is there to catch. The reasoning for
semicolons — that "Unit 2, Day 3" is what a class page is called, so a
comma-separated list cuts it in half — applied to that surface identically. It
was first left alone as "a routing change, and the routing suites are
hand-run"; that turned out not to bind, because all three are MCP-only tools
that the on-device model is never shown (`AssistAgent.ForTheLocalModel`), so no
local routing run is owed. Windows now carries the contract's descriptions for
`classes` and both `dates`, splits `classes` on semicolons and line breaks
(`PlantoirTools.ClassTitles`, this side's `AssistToolRunner.names` rule), and
keeps its `dates` runners forgiving — commas, semicolons and spaces all still
read — so a client that learned the old wording is not broken. `classes` stayed
a string rather than becoming an array: that would have been a TYPE departure,
a bigger difference than the one being closed. Windows' agreed separator
differences are an empty set from that day, and `AssistSurfaceContractTests`
fails if one reappears: `SeparatorHere` is hand-kept, so on its own it could
not see the server drift back to "separated by commas", and
`EveryListShapedParameterIsDescribedInTheContractsWords` holds every parameter
in it to `toolSchemas.mcp`'s description byte for byte — which names the
separator, so a drifted description fails there even while the table still
says `;`.

**Not a routing change.** `separatedList` renders `"type": "string"`, so the
emitted schemas are byte-identical: verified by diffing `toolSchemas.local`
and `.mcp` before and after — 13 and 32 tools, unchanged, with `departures` the
only new key. No re-measurement is owed. `AssistContractTests
.testTheDeparturesNameEveryListShapedParameter` pins that the emitted type is
still `string`, so a future change that made a departure alter the shape a
model is shown would fail rather than pass quietly.

**What is deliberately NOT here.** The arguments Windows' server takes that
this surface does not DECLARE — 25 of them, in its `agreedExtras` list. They
are mostly extra parameters on tools BOTH platforms serve: `re_date_classes`
and `read_remembered_timetable` are the clearest, carrying the same NAME and
different PARAMETERS on the two servers (`GUI-IMPROVEMENTS.md` row 447).

An earlier draft of this section said they were tools the mac does not serve at
all. That was simply wrong — the mac serves both, and every one of the 25 names
a tool it serves. The real reason they stay on that side is narrower and more
useful: the mac does not DECLARE those arguments, so it can neither test them
nor notice when they change. Issue #83's premise was that this key would remove
Windows' hand-written copy entirely; it removes the half that is shared.

**One caution for anyone consuming this.** The separator recorded is what the
schema tells the MODEL, not the only character the runner accepts.
`AssistToolRunner` is deliberately forgiving — `pages` splits on semicolon or
newline, `codes` and `dates` on comma, semicolon and newline — so a
comma-separated date list from an older Windows build is parsed correctly here.
Windows' `dates` runners are forgiving the same way. A separator
difference is a difference in what each side ADVERTISES, and a suite should
not assert an incompatibility from it.

## Rolling a section over: why `rollover` is on one surface's schema and not the other

Written on Windows, 2026-09-08, porting the rollover's website question (issues
#66 and #69). The design, the sentences and the marker rules all came from
`contracts/`; what follows is the part a contract cannot carry.

**The mac keeps `rollover` OFF its published schema. Windows cannot, and the
reason is a platform fact rather than a preference.** On the mac, the card that
matches "roll this section over to a new year" and the runner that carries it
out share a process, so an argument set by one is simply read by the other.
Plantoir's own assistant window on Windows reaches its tools **through**
`plantoir-mcp` over JSON-RPC — `McpClient.CallTool` sends
`AssistCardCommand.ToJsonObject` verbatim — and the SDK's binder **drops** an
argument the method does not declare rather than refusing it. Measured against
ModelContextProtocol 2.2.0 by sending a made-up key to a real server over
stdio: the call completed, `IsError = false`, the key gone.

So leaving `rollover` off the Windows schema would make the rollover phrasing
run as an **ordinary re-date, with nothing anywhere reporting a fault** — the
quietest possible version of the very defect the feature exists to fix. Both
`re_date_classes` and its plan twin declare it there; plan mode is on by
default, so the card's arguments reach the TWIN first, and a twin that cannot
see them proposes an ordinary re-date and the answer is lost. All three are
recorded in `AssistSurfaceContractTests`' agreed departures.

It costs no routing accuracy on either side: `re_date_classes` is in neither
platform's local-model list, so no local model ever reads either schema.

**Rejected:** folding `rollover` into `website` (say, `website: "ask"`), which
needs no new key at all — `contracts/assist-cases.json` → `cardPhrasings` pins
`{"rollover": "yes"}` on all three phrasings and both suites assert every key
and value, so the conclusion is forced rather than merely preferred.

**A general lesson worth more than this one argument.** Every test on both
platforms either builds tool arguments by hand or calls the method directly,
which is exactly the gap a binder sits in.
`AssistSurfaceContractTests.TheCardsArgumentsReachTheToolThatReadsThem` walks
every phrasing in `cardPhrasings`, builds the JSON the app would really send,
and asserts every key is one the tool declares. It found a live defect on its
first run — the eight `publish_class_on` phrasings sent `when` and the tool
took `date`, so "publish tomorrow's class" failed in the app (issue #116, fixed
2026-09-09; the argument is in "Publish tomorrow's class: where a relative day
becomes a date" below).

**The mac's counterpart (#150) proves the same property a different way, and
the difference is deliberate.** There is no binder on the mac: the runner
reads keys straight out of `[String: Any]`, and the schema is only what the
MODEL is shown. Measured while planning #150, **35 card arguments are not
declared on their tool's schema, on purpose** — `when` on `publish_class_on`,
`unit`/`days`/`duplicate` on `add_next_class`, `scope`, `revise`, `rollover`,
`answer` — so a straight port of the declaration check would be red on 35
correct things, and satisfying it would push code-only arguments onto the
model's schema, which costs routing accuracy (one sentence on `publish_pages`
took the promise-card score from 110/110 to 90/110) and still proves nothing
about ARRIVAL. What can go wrong here is a tool that forgets to READ a key it
is sent. `AssistCardArgumentsTests.testEveryArgumentACardSendsChangesWhatTheToolDoes`
runs each card's arguments against the tool they reach first in the window
(the twin, when the write has one) on two identically built worlds, once
whole and once with one key taken out, and requires the answers to differ.
**Per tool and key, not per card** — also measured: `howMany: 1` on "make room
for a class" equals the tool's own default, and `rollover` beside `website`
is redundant because `website` alone makes a rollover (`isARollover`), so
neither can be seen by removal on that card in any world; each is proved by
the other card that sends it ("two classes", "roll this section over to a new
year"). No exemption list: a world too thin to show a key is fixed by a richer
world (`AssistFixture.makeRichSection`, `makeBusyClub`,
`makeSectionAlreadyReDated` — a rollover's own words change its PLAN only
when the pages are already on their days), never by a list for a real
non-arrival to hide in. The walk never runs a twin-less write: it asserts
every target is read-only, and snapshots the section's pages around every
call.

**The three traps the mac's own write-up named were all present on Windows
too**, which means they belong to the design rather than to the Swift: the
answer turn arrives once the dates are already right, so an early return there
makes the answer a no-op; `ShowPlan` returns early whenever the plan twin hands
back something that is not a plan, which can make the release unreachable in
the default configuration; and the question has to go in the teacher's SUMMARY
rather than the detail. A fourth was found on Windows and was the mac's too
(issue #120, fixed on the mac 2026-09-09): a bare rollover on a section whose
dates are already right never asked the question at all under plan mode, so
the question existed or not depending on a setting.

### Why the twin ANSWERS rather than proposing, on the turn that changes nothing

All four traps are the same shape — a branch that returns early because the
DATES need no change, on a feature whose whole subject is the WEBSITE — and the
fourth is the one that keeps coming back, because the natural repair is the
wrong one. A rollover with no answer, on a section already on its dates, could
be made to return a PLAN: that is what the branch beside it does for a rollover
that HAS an answer, and it would reach the real call, which asks properly.

It would also put a Go button under a question. There is nothing there to agree
to: the dates need no change, and the website is settled by SAYING one of the
two sentences, not by pressing Go — which is the design's own rule, since an
MCP client has no card to press. A teacher pressing Go would watch a plan they
accepted change nothing, and the one surface the "answer in words" reasoning
was written for would see a proposal it cannot act on. So the twin ANSWERS:
the question, the two sentences that answer it, and `rolloverWebsiteNotDecided`,
handed back as a reply that the plan surface puts in the transcript verbatim.
The contract pins it as `when: "say"` — a card appearing on that turn fails the
case rather than merely looking odd.

**The two definitions of "is this a rollover" must be ONE.** The twin and the
write each had their own, and they disagreed: the write counted `website:
"new"` or `"same"` with no `rollover` key, and the twin counted only
`rollover`. `isARollover(_:)` is now the single answer to the question, and
**any non-empty `website` counts** — so an MCP caller sending `website: "a new
one"`, which is an ordinary thing for a model to do, gets the question back
instead of an ordinary re-date with no question, no error and no mention of the
website at all. Windows reached the same rule independently
(`!string.IsNullOrWhiteSpace`).

**One consequence of that widening is the mac's alone.** Arguments arrive as
JSON and `text(_:in:)` renders a number, so `website: false` — an ordinary way
for a caller to spell "no answer here" — read as `"0"`, which is not empty, and
would have asked a teacher re-dating after a SNOW DAY whether to abandon the
address their students are reading right now. Only a `String` counts on the mac
now. **Windows cannot reach it and should not copy the guard**: the MCP SDK's
binder never lets a bool reach a `string` parameter.

**A second consequence is shared, and is kept rather than fixed.** The schema
sentence — word for word the same on both platforms — tells a caller to "leave
empty otherwise", and a model told that will sometimes send a PLACEHOLDER
instead: `"none"`, `"n/a"`, `"unchanged"`. Each of those counts as a rollover,
so an ordinary re-date picks up a website question nobody asked for, and the
teacher is then one sentence away from cutting a MID-SEMESTER section loose
from the address students are reading. It is the exact inversion of the
non-text guard above, and it was weighed rather than missed:

- **Kept, because the alternative failure is the one that has happened.** A
  real answer nobody recognised, read silently as an ordinary re-date — no
  question, no error, nothing said about the website at all — is what issue
  #120 was partly about. Weigh the two: the unrecognised answer changes the
  wrong thing silently, the placeholder says something unnecessary loudly.
- **Rejected: a list of words that mean "no".** It would drift apart on the two
  platforms inside a release, and the day it disagreed the two apps would
  answer the same call differently, which is the thing `contracts/` exists to
  stop.
- **DONE, and it was first rejected for a reason that turned out to be
  false.** The `website` parameter said "Leave empty otherwise" while the tool's
  own description, on BOTH platforms, ends "leave it out for an ordinary
  re-dating" — so the parameter contradicted its own tool, and the mac's now
  says `LEAVE THE KEY OUT otherwise`, naming the consequence. This was first
  written up as "rejected: the sentence is identical on both platforms, so a
  one-sided edit creates a divergence". That is wrong, and a Windows session
  would have seen it was wrong: description BODIES were not asserted across
  the two apps at the time and were expected to differ —
  `AssistSurfaceContractTests` said so in as many words, pinning the
  `TEACHERS SAY:` clause and the argument names and types and nothing else,
  because `NarrowToLocal` rewrites every description through `Briefly()`.
  **No longer true since 2026-09-26:** #114 decided on one description per
  tool, pinned in `toolDescriptions` and asserted on the mac, with Windows'
  half owed (see "One description per tool" above). The `re_date_classes`
  conclusion below still holds — the tool is hidden from the local model — but
  a mac edit to its description now has to change the pin too. The
  real limit is smaller and is the honest one: better instruction NARROWS the
  placeholder case and cannot close it, because a model can send whatever it
  likes. **Windows may copy the sentence and owes nothing if it does not.**

  **And it owes no re-measurement**, which is worth saying plainly beside
  "what a schema advertises is a routing change" earlier on this page (issue
  #122, the same day). That rule is about the surface a LOCAL model reads, and
  `re_date_classes` is in `hiddenFromTheLocalModel`: the small model never sees
  this schema at all, only Claude Code does, and a person is reading each step
  there. Editing this particular description is one of the few schema changes
  that costs no routing accuracy — which is exactly why it was the repair worth
  making, and why the same edit to a tool the local model DOES see would need
  the hand-run suites first.

**Say what the placeholder case actually looks like, rather than calling it
harmless.** Nothing on disk changes, which is the part that matters. But a
mid-semester section that gets the question reads two sentences that are simply
untrue of it — "Which address should the new class use?", and "deploying it will
still go to the old website" — about a site students are reading this term.
That is the cost, stated plainly, so the next person weighing this has the real
number rather than a reassuring one.

Only Claude Code can put free text in `website` — the card sends one of two
fixed words and no local model sees the tool — so the whole surface for this is
one where a person reads every step.

**A related edge that predates all of this, so nobody fixes it by reflex.**
`website: "same"` with no `rollover` is a RECOGNISED answer, so it has always
been treated as a rollover, and it writes `sectionKeptItsWebsiteOnRollover`
— "kept the old website when rolling the section over" — onto the trail. A
caller that sent it on an ordinary re-date would put a line on the trail about
a rollover that never happened. Unchanged by issue #120 in either direction,
and left alone deliberately: the fix is a way to tell a placeholder from an
answer, which is the thing that does not exist.

**A known limit, recorded in `nearMisses` rather than fixed.** The reply offers
two sentences word for word, and those exact strings are the only way back in.
`re_date_classes` is shown to no local model, so a teacher who paraphrases —
"a new website", "new one please" — matches nothing at all and is told nothing.
Both apps already pass those cases, so nothing goes red; they are written down
so the limit is visible, and so a future looser matcher has to change the list
on purpose.

**Where a released legacy marker lives differs by platform**, and getting it
wrong is silent in both directions — see
[`08-course-config-reference.md`](08-course-config-reference.md), which gives
both spellings.

## "Publish tomorrow's class": where a relative day becomes a date

Written on Windows, 2026-09-09, fixing issue #116 — found by the gate the
rollover port left behind (`TheCardsArgumentsReachTheToolThatReadsThem`) and
confirmed against the real `plantoir-mcp` over stdio rather than reasoned
about. It is the same seam as the rollover section above, met from the other
side, and the general lesson is there rather than repeated here.

**What was broken.** The eight fixed phrasings — "publish tomorrow's class"
and the seven weekdays — set the argument `when`, carrying a word like
`tomorrow`. `publish_class_on` and its plan twin take `date`, and `date` has no
default, so it is REQUIRED. The binder drops a key the method does not declare
and then refuses for the one it never got, so the commonest request in the
product, reachable by CLICKING it on the prompt shelf, answered "That tool
couldn't be run: …" — a sentence naming machinery, for a request that was
perfectly well understood. Plan mode is on by default, so it failed at the
twin, before anything was written; nothing was ever corrupted.

**Why it could not be fixed by renaming the card's argument.**
`contracts/assist-cases.json` → `cardPhrasings` is GENERATED from the mac's
`AssistCardCommand.fixedShapes`, both suites assert every key and every value,
and `when` is the mac's shape and is right there: its card and its runner share
a process, so the runner simply reads whichever name arrived. The card keeps
saying `when`. What changed is the JSON.

### Three places a day could be settled, and why it is the one it is

The choice is not "which layer is tidiest" but "whose clock, and how many
times".

- **`AssistCardCommand.ToJsonObject`, which is what shipped.** The one place
  the card becomes the wire. It renames `when` to `date` for these two tools
  only — `schedule_deploy` genuinely takes a `when`, being a day AND a time —
  and settles the word into a date as it goes.
- **Inside the tool, only.** Rejected as the sole home, because
  `AssistAgent.RunCommand` synthesises ONE arguments object and uses it twice:
  first for the plan twin, then, if the teacher presses Go, for the act. A word
  carried through resolves twice, against two different readings of the clock,
  so a plan shown at 23:59 and agreed to at 00:01 publishes a class the plan
  never described. Rare, silent, and a wrong day nobody would think to look
  for. Settling it at match time makes the plan and the act the same day by
  construction.
- **Both.** Which is what shipped, for a reason that is not belt-and-braces:
  an MCP client — Claude Code — reaches `publish_class_on` with no card in
  front of it and nothing to rename anything, and the mac's runner has always
  forgiven a relative day. Leaving the tool strict would have made the same
  sentence mean different things on the two MCP surfaces. Both paths call the
  same `SectionScheduleSource.ReadRelativeDay`, so there is exactly one answer
  to what "monday" means, and `PlantoirTools.Today` is a `Func<DateOnly>` read
  per call rather than a stored date, because one `plantoir-mcp` can stay open
  longer than a calendar day.

**When this was written the guarantee was the CARD path's, and only its.** When
the MODEL sends `date: "tomorrow"` — which `ClassDateHelp` tells it not to, and
which a small model will sometimes do anyway — the twin and the act each call
`DayFor` and each read the clock, so the 23:59/00:01 case above still existed
on that path. It was not closed here because this piece was the card path, and
that was the only honest reason: normalising a model-supplied `date` inside
`AssistAgent` after the model has already CHOSEN the tool would cost no routing
accuracy at all — the model sees nothing of it — and is exactly the "steer with
code" move recommended below. Cheap, and simply not done yet.

**Done on the mac on 2026-09-10 and on Windows on 2026-09-19** — see "The mac's
half" and "The Windows half" below, and
[issue #159](https://github.com/russellgordon/plantoir/issues/159). It cost
fifty lines of code — 170 with the comments that explain them — and no
re-measurement, exactly as predicted here.

**The carve-out that REMAINS is the MCP surface, on both platforms, and it is a
decision rather than a leftover.** An external client — Claude Code — calls
`plan_publish_class_on` and then `publish_class_on` as two separate requests,
each with its own words, and there is no single moment "the call is created" to
settle at: inventing one would mean the server remembering plans between
requests. So `PlantoirTools.DayFor` goes on reading `Today()` per call, and
`Today` stays a `Func<DateOnly>` rather than a stored date, because one
`plantoir-mcp` outlives a calendar day by a long way. The mac made the identical
trade for `--mcp-stdio`, and #159 excluded it in as many words. The exposure is
one minute of one night for a client that split its plan and its act across
midnight; the exposure that was closed was every request in a window left open
overnight.

**The tool DESCRIPTIONS were deliberately not touched, so no routing
re-measurement is owed.** `ClassDateHelp` still tells the model to work the
date out itself. A tool that has become more forgiving owes the model no
announcement, and this repository has already measured what a clarifying
sentence costs: one added to `publish_pages` took the promise-card score from
110/110 to 90/110. Steer with code.

**A second settler joined it on 2026-09-19**, for the tools that take a
MOMENT rather than a class day — `AssistToolRunner.settlingTheDeployMoment`,
which turns a bare `06:30` into the whole moment it means. The two divide the
surface by the SCHEMA and not by a remembered list: this one takes the tools
that declare `date`, that one the tools that declare `when` and not `date`.
The reasoning, the day-choosing rule and what was rejected are under "A time
is a number, not a judgement" above; what matters here is that neither settler
can reach the other's tools, so the sentence "`schedule_deploy`'s `when` is
excluded by construction" above is still true of the DAY settler and is no
longer the whole story about that argument.

### What "Monday" means, and where that decision lives

`contracts/schedule-rules.json` → `relativeDays`, which both suites run — the
mac against `AssistToolRunner.day(named:today:)`, Windows against
`SectionScheduleSource.ReadRelativeDay`. The eight cases added here write down
a rule the mac has always had in code and nobody had ever pinned:

- **The next such day, counting TODAY when today is one.** Asked on a Tuesday
  for Tuesday's class, a teacher means the class they are about to teach.
  Rejected: always looking forward at least a day, which is defensible in the
  abstract and wrong every Monday morning, on the day the request is most
  likely to be made.
- **Forwards only, inside seven days.** It is said while preparing. A teacher
  who means a class already taught has its Unit and Day in front of them.
- **`monday's` is `monday`** — the apostrophe belongs to the phrasing. Both
  spellings of it, because which one a teacher types depends on their keyboard
  and on what autocorrect did to it.
- **`next monday` is refused, not guessed**, alongside the `next Thursday`
  case that was already there: it can mean the coming Monday or the one after,
  people genuinely disagree, and a date guessed wrong dates a class wrong in
  silence. The model answers that one, with today's date in front of it. It is
  in `nearMisses` too, as the near miss of a phrasing that DOES match.

WHERE the word is understood is deliberately NOT pinned — that is the platform
difference above. WHICH day it names is, because the same sentence must mean
the same day on either machine.

**Compare days of the WEEK, never formatted names.** `ToString("dddd")` asks
the machine's culture what Monday is called, so on a French-locale machine the
seven phrasings would quietly stop working for one teacher and nobody else; the
mac pins `en_US_POSIX` on its formatter for the same reason. The same trap
applies on the way out: `ToString("yyyy-MM-dd")` renders the year in the
machine's DEFAULT CALENDAR, which is 2569 on a Thai-locale Windows machine
(measured: `2569-09-09` against `2026-09-09`), so the date is written with
`InvariantCulture` and the tool is not left looking for a class on a day no
course has.

**The rule is applied at the boundary this piece owns, and nowhere else.**
(Two more of those sites went on 2026-09-19 — `AssistAgent`'s dateline and its
"deploy tomorrow's class at 6:30" card — for the same reason the mac gave: they
were being rewritten anyway by #159. See "The Windows half" below. The count
below is from 2026-09-08 and has not been re-taken; #144 still owns the sweep.)
Sixty-six sites in this app's product code still format a date with no culture,
and several of them WRITE one, which is the half that matters: an affected
machine would corrupt a section's dates DURABLY rather than merely print them
oddly. `PageFrontmatter.SetCreated` is the stamp every re-date puts into a
page's `created:`. `TimetableMemory.Write` is worse again, and is the example
to keep in mind, because the asymmetry is inside one file: it writes the
remembered class dates in the machine's calendar and `TimetableMemory.Read`
parses them back with `InvariantCulture`, so on a Thai-locale machine every
date a teacher remembered lands 543 years in the future and nothing reports a
fault. That sweep is its own piece of work, with its own review: [issue
#144](https://github.com/russellgordon/plantoir/issues/144) — **landed
2026-09-27**: one helper, `DateText`, every product site through it, and a
source-scan test that fails on the next bare `yyyy`; the reasoning, the two
things the fix itself would have broken, and the five sites left to #159's
branch are in [`12-windows-app.md`](12-windows-app.md) → "Dates are written
in the Gregorian calendar, by one helper (#144)". **`CalendarDay`
is immune by construction** — `.text` is `String(format: "%04d-%02d-%02d", …)`,
three integers and no calendar — **but the mac was not, and this line used to
say it was.** Two `DateFormatter`s in mac product code set a `dateFormat` and
pinned no locale, so they rendered in the machine's default calendar:
`CourseArchiver.timestampedName`, which builds archive and backup FILENAMES,
and `ArchivedItem.date(fromStamp:)`, which read them back. On the Thai-locale
machine measured above, a mac wrote `ICS3U_2569-08-09_141530.zip` against a
form `contracts/course-management.json` pins as `yyyy-MM-dd_HHmmss`. Symmetric
on one machine and broken between two, which is why nobody met it. **Fixed on
2026-09-10** ([issue #160](https://github.com/russellgordon/plantoir/issues/160)):
`ArchiveStamp` now owns both ends, and it goes on reading the old spellings,
because a teacher on such a machine has zips already named that way and the
date in one of those names decides which backup gets DELETED. The whole of it
— including the Ethiopic case, which is the one an ordinary sanity check
cannot catch — is in
[`documentation/09-mac-app.md`](09-mac-app.md) → "What an archive or a backup
is CALLED, and the calendar it is stamped in". Everywhere else is pinned to
`en_US_POSIX`, and the third instance was `AssistAgent.dateline()`, fixed
below because that line was being rewritten anyway.

### The mac's half: settled where the call is made, and a clock that is read

Written on the mac, 2026-09-10, closing the second half of
[issue #143](https://github.com/russellgordon/plantoir/issues/143) — the
finding Windows handed back with the eight cases above. The first half needed
no code: the mac already passed all thirteen `relativeDays` cases, which is
what the issue asked it to confirm.

**What was wrong.** `AssistToolRunner` took `today` in its initializer and
STORED it. The runner is built once per conversation
(`AssistSession.beginConversation`) and once per `--mcp-stdio` process
(`AssistMCPServer.serve`), so the day was fixed for the life of both. An
assistant window left open across midnight resolved "tomorrow" against the day
the conversation BEGAN — for every request in it, not only one approved across
the boundary — published the class before the one meant, and said "Published
the class on …" naming a day the teacher had not asked for. A Claude Code
session holding the MCP server open for days is the sharper version of the
same thing. The model-routed path never had the fault when the model worked the
date out ITSELF, because every message carries a fresh dateline — so one
long-lived window could answer "publish tomorrow's class" and "publish the
class tomorrow please" with different days. It did have it whenever a small
model passed the word `tomorrow` straight through as its `date` argument
instead, which `classDateHelp` tells it not to do and which it sometimes does
anyway; issue #143 made the same simplification, and that case is exactly what
the settler below covers.

**Why the obvious fix is wrong on its own.** Making `today` compute
`CalendarDay.today()` per use fixes the staleness and breaks something the
freeze was quietly buying. Plan mode reads ONE arguments object twice — the
`plan_` twin first, then, if the teacher presses Go, the act — so a word still
carried at Go time is read a second time against a clock that has moved. A
plan shown at 23:59 then publishes something else at 00:01. That is the same
trap Windows met from the other side and wrote down above, and it is why this
was raised as a decision rather than as a defect with an obvious fix.

**What landed: settle the word once, then read the clock freely.**

- `AssistAgent.withTheDaySettled(_:)` turns the word into the date it means at
  the moment the call is created, beside the existing `boundToThisSection(_:)`
  binding (which rewrote the course as well until #202, and now takes back only
  the section). Everything downstream — the approval card, the plan twin, and
  `approvePending` handing the very same call to `execute` — then carries an
  absolute date, so the plan and the act agree BY CONSTRUCTION rather than by
  a frozen clock. It covers the model-routed path as well as the card's, which
  is the fix the Windows write-up above called cheap and not yet done.
- `AssistToolRunner.today` is a computed property over an injected
  `() -> CalendarDay`. Nothing captures a date any more, so the two remaining
  readers — the upcoming-classes summary and `remember_timetable`'s planning —
  and the whole MCP process are fresh.

**Which argument carries a day is asked of the tool surface**, not of a list
kept beside the settling code: only a tool that declares a `date` parameter is
touched, which is `publish_class_on` and its twin today. `schedule_deploy`'s
`when` is a MOMENT — a day and a time, parsed by `moment(named:)` — and is
excluded by construction rather than by being remembered, which is the same
argument `AssistAgent` already makes for asking the surface whether a plan twin
exists. (**That argument now has a second half**: since 2026-09-19 a bare clock
time in a MOMENT is settled by `settlingTheDeployMoment`, which takes exactly
the tools this one refuses — `when` declared and `date` not. Same question
asked of the same schema, two answers that cannot overlap. See "A time is a
number, not a judgement".) The card's own spelling `when` is settled for those tools too, but NOT
renamed to `date`: `AssistCardCommand` is generated into
`contracts/assist-cases.json` → `cardPhrasings` and both suites assert that
key. A word the settler cannot read is left exactly as it arrived, so the
sentence a teacher sees is still the runner's own refusal.

**The dateline had to move too, or the claim below would have been false.**
`AssistAgent.dateline()` read `Date()` and is appended to every model-routed
message — it is how the model does its own date arithmetic — so leaving it
alone would have kept a second reading of the clock in the very class that had
just settled the first. It takes the day now (`dateline(on: tools.today)`).
Building it from a `CalendarDay` took the LOCALE out of it as a side effect,
and that half was a live latent fault rather than tidying: the old version
asked `DateFormatter` for `EEEE` with no locale pinned, so a French-locale Mac
would have told the model "a mardi" and a Thai-locale one would have dated it
2569 — the same trap the Windows section above measured, live in the sentence
the model reads most often. Not the last instance on this side: the audit it
prompted found two more, in the archive filenames, which were
[issue #160](https://github.com/russellgordon/plantoir/issues/160) rather than
this piece, because a durable name cannot be respelled without a migration —
fixed the same day, in `ArchiveStamp`, with that migration written
([09-mac-app.md](09-mac-app.md) → "What an archive or a backup is CALLED"). `CalendarDay` is three integers and
`String(format:)`, and its `weekdayName` pins `en_US_POSIX`. The sentence is
byte-identical on an English machine, so the routing measurements stand and no
tool description was touched.

**Against the RUNNER's clock, not the machine's** — `tools.today`, not a second
`CalendarDay.today()` in the agent. Two clocks in one process is two answers to
what today is, differing on one night in a thousand, and no test able to pin
the one a teacher's request actually used. Measured rather than argued: an
earlier draft read the machine's clock in the agent and turned two existing
tests into functions of the wall clock, one of them the SHARED contract
scenario "a plan card is cancelled", whose fixture pins the runner to
2026-09-08 and writes one class page dated 2026-09-09.

**What this deliberately does NOT do.**

- **Over MCP the twin and the act can still disagree across midnight.** A
  client calls `plan_publish_class_on` and then `publish_class_on` as two
  separate requests, each resolving its own words against a now-fresh clock.
  There is no single moment "the call is created" to settle at, and inventing
  one would mean the server remembering plans between requests. Windows made
  the identical trade — `PlantoirTools.Today` is a `Func<DateOnly>` read per
  call — and the exposure is one minute of one night against a bug that was
  costing whole days.
- **`remember_timetable`'s twin pair is left to resolve twice, and that is
  safe.** `timetablePlan` is shared by the plan and the act, so a fresh clock
  is read once by each. `today` reaches only `RememberTimetablePlan.recorded`,
  which no sentence of the plan's description reads back and no
  `changesNothing` comparison consults — and a stamp recording the day the
  dates were written is arguably more correct for having moved.
- **Nothing new goes on the activity trail.** No line has ever recorded which
  day "tomorrow" became: "assistant matched a fixed phrase" carries the tool
  name, and "assistant chose a tool" carries argument NAMES and never values,
  deliberately. Adding the settled date would mean a value on the trail and a
  `carries` change in `contracts/shared-rules.json` for both platforms.
  (**Reversed for the deploy MOMENT on 2026-09-19**, #168: the line now also
  carries the whole moment a bare time settled onto, and `carries` was widened
  to say so. The argument that won is the one this bullet did not have — a
  DAY word is recoverable from the "assistant asked" line's own timestamp and
  the sentence beside it, whereas "the next 6:30 from now" is a choice the
  code made and nothing else records. The class day is unchanged: this is one
  value, of one shape, on one family.) The
  day is diagnosable without it — after this change it is a function of the
  "assistant asked" line's own timestamp and the sentence it carries, where
  before it was a function of when the window opened, which the trail does not
  record. What the teacher was told still says which: the page's name when one
  page was published (ruling 321.1), else the date ("Published the class on
  2026-09-09."), the day it settled on and never the word it was sent.

### Two things this deliberately did not fix

- **The absolute-date halves still differ.** Windows' `ParseDate` is
  `DateOnly.TryParse` with `InvariantCulture` and accepts `9/14/2026` and
  `14 September 2026`; the mac's `CalendarDay(text:)` is strict ten-character
  `yyyy-MM-dd`. Only the relative WORDS are now the same on both. Worth
  knowing before anybody writes a contract case asserting otherwise.
- **`“x” isn’t a date date can use.”`** Both platforms build that sentence
  from the parameter's own name (`unreadableDate` in `assist-wording.json`), so the class-date path reads "a date date can
  use". It is a shared wording defect rather than a Windows one, unreachable
  from any of the eight phrasings, and fixing it on one side alone would make
  the two apps say different things — so it is written down here instead.

**What the trail does and does not carry.** "assistant matched a fixed phrase"
records the tool — and, since 2026-09-19, the whole MOMENT when the phrasing
named a time and the app chose a day for it (#168, mac only so far) — and
"assistant chose a tool" records argument NAMES and never values, deliberately
— the values are the teacher's page titles. So a report of
"it published the wrong day" cannot be diagnosed from the trail on either
platform, and neither app changed that here: it would mean putting a value on
the trail, against a rule `contracts/shared-rules.json` states with its
reasoning. What the teacher was told says it instead: the page's name when one
page was published ("Published “Unit 1, Day 2”.", ruling 321.1), else the date
("Published the class on 2026-09-09." with a page it links to; "Published the 2
classes on 2026-09-09.", ruling 223.13), the day it settled on and never the
word it was sent.

### The Windows half: the same settling, and what the gate really tracks

Written on Windows, 2026-09-19, answering
[issue #159](https://github.com/russellgordon/plantoir/issues/159) — the mac's
hand-back of the gap this app's own write-up above had described and left open.
The shape is the mac's, decision for decision, because two apps that settle a
day in different places will eventually settle it on different days.

**What was wrong here.** Nothing captured a date — `PlantoirTools.Today` has
always been a `Func<DateOnly>` read per call, so the mac's second half was
already true on this side. What was missing is the first: the model's call is
created in `AssistAgent.Run` and then READ THREE TIMES. `AskFirst` puts it in
`_awaiting`, `ShowPlan` sends `ArgumentsOf(call)` to the `plan_` twin, and
`Approve` hands the very same object to `RunTool`. A `date` still carrying the
word `tomorrow` therefore reached `PlantoirTools.DayFor` twice, once for the
twin and once for the act, each against a clock that had moved on between them.

**What landed.**

- **`AssistAgent.WithTheDaySettled(call)`**, called at the one place the model's
  call is created, before the approval branch and before the twin. The three
  readers then carry the same absolute `YYYY-MM-DD` by construction. It uses the
  EXISTING reader, `SectionScheduleSource.ReadRelativeDay` — the one the card
  path and the tool already share — so there is exactly one answer in this
  product to what "monday" means, and no second parser to drift.
- **`AssistAgent.Today`**, a `Func<DateOnly>` and this class's one clock. The
  dateline, the scheduled-deploy card, the card path's own
  `AssistCardCommand.ToJsonObject` and the settler all ask it. The mac learned
  this the expensive way — an earlier draft read the machine's clock in the
  agent while the runner had its own, and two existing tests stopped pinning
  anything.
- **`WithArgumentsRewritten(call, rewrite)`**, the round trip written once: a
  call's `arguments` are a JSON STRING, so changing one means parse, edit,
  re-serialise. It is deliberately not named for the day. Binding the model's
  `course` and `section` to the window's own section is the next rewrite at this
  same seam ([issue #180](https://github.com/russellgordon/plantoir/issues/180)),
  and it goes beside the settler rather than parsing the same string again.

**The gate is spelled `date`, and what it TRACKS is what consults the clock.**
Only a tool whose own schema declares a `date` property is touched — asked of
the surface the model was shown, never of a list kept beside the settling code,
because a list is how the next tool with a date gets quietly left out. Today
that is exactly `publish_class_on`, whose `date` reaches `DayFor`, the one
place a relative word is read against a clock. Two things are excluded and for
different reasons, and the difference is the part worth remembering:

- **`schedule_deploy`'s `when` declares no `date` at all**, being a day AND a
  time, so it is excluded by construction rather than by being remembered.
- **`publish_pages` and `unpublish_pages` take `before` and `onOrAfter`**, which
  go to `ParseDate` — `DateOnly.TryParse`, invariant, and it REFUSES "tomorrow".
  They consult no clock, so there is nothing to settle. **A future forgiving
  parser behind one of those names would reopen this hole with the gate shut.**
  That is the trap, and it is why the sweep test
  (`TheDaySettlerTouchesExactlyTheToolsThatDeclareADate`) asserts that the set
  of tools this rewrite touches is exactly the set declaring a `date`: a new
  clock-consulting argument under another name then becomes a visible decision
  rather than a silence.

**What the settler will not do.** A word the reader refuses — "next monday",
which both platforms refuse rather than guess — passes through untouched, so the
tool answers with its own sentence about it. An absolute date settles to itself.
A `date` that is not a string at all passes through untouched too:
`JsonNode.GetValue<string>()` THROWS on a number, and `"date": 20260920` is
exactly the sort of thing a small model sends, so the read is `TryGetValue`.
Malformed `arguments` are left exactly as they arrived, the way `ArgumentsOf`
and `RunTool` already treat them.

**Nothing the model sees changed** — no schema, no description, no
`ClassDateHelp` — so no routing re-measurement is owed, exactly as the mac
predicted. It has already chosen the tool by the time any of this runs.

**The locale half, which was live rather than tidying.** `AssistAgent`'s
dateline and the "deploy tomorrow's class at 6:30" card both formatted
`yyyy-MM-dd` with `CurrentCulture`, so on a Thai-calendar machine the assistant
was told the year was **2569** in the sentence it does all its date arithmetic
from, on every single turn — and the card WROTE that year into a scheduled
deploy, which is the half that lasts. Both are `InvariantCulture` now and built
from the one clock.

**And the READERS had to move with the writer, which is the part that would
have shipped as a regression.** Measured under `th-TH` rather than reasoned
about: before this piece BOTH halves were cultural, so the card wrote
`2569-09-20 06:30` and every reader parsed it straight back to the right
moment. Wrong on the wire and symmetric in practice — which is exactly why
nobody had met it. Making the write invariant on its own would have turned
"deploy tomorrow's class at 6:30" into a **refusal** on such a machine: a
cultural parse of `2026-09-20 06:30` is **1483-09-20**, `ScheduledDeploy.Problem`
sees a moment in the past and answers "…has already passed. Pick a time still
to come.", and **nothing is scheduled at all** — after an approval card that
said tomorrow, in the fifteenth century's weekday.

Three readers of that same string, all fixed here: `AssistAgent.Explain`, which
builds the card's sentence, and `plan_scheduled_deploy` and `schedule_deploy`
in `Plantoir.Mcp/PlantoirTools.cs`, which is where it actually lands — the app
reaches every tool through `plantoir-mcp`, so the card path crosses JSON-RPC
and is parsed again on the far side. All three now call ONE reader,
`ScheduledDeploy.ReadTheMoment`: the form the app WRITES, exact and invariant;
then an invariant LENIENT parse, which covers what a model sends when it is
close but not exact (`T` as the separator, a missing leading zero, "6:30 AM");
and only then the machine's own culture, for a genuinely human-written shape
with no fixed form to pin it to. This changes no tool schema and no
description, so the model sees nothing of it. The DISPLAY stays cultural
deliberately — that sentence is the teacher's, not a wire format — which is why
the test renders the moment that is CORRECT through the machine's own culture
and compares that, rather than asserting how Thai writes a Wednesday.

**Symmetry at a boundary is the general rule** the
[#144](https://github.com/russellgordon/plantoir/issues/144) family keeps
teaching, and #144's own scope is WRITERS: `TimetableMemory` writes culturally
and reads invariantly; this wrote invariantly and read culturally; each half
looks right on its own, and neither is ever noticed from inside one function.
An audit that greps writers alone finds one end of every one of these. Measured byte-identical on a Gregorian machine
(en-CA: `" (Today is 2026-09-19, a Saturday.)"` either way), which is what keeps
the routing measurements standing;
`RelativeDayFreshnessTests.ANonGregorianMachineIsToldTheSameYearAsEverybodyElse`
pins it by running the turn under `th-TH`. These are two of the writer sites
that [issue #144](https://github.com/russellgordon/plantoir/issues/144) sweeps
for; they are fixed here because this piece was rewriting those lines anyway.

**The MCP server is deliberately unchanged**, for the reason given at the end of
the card-path section above: two requests, no single moment to settle at, and
the same posture the mac takes for `--mcp-stdio`.

**A note for anyone writing a test at this seam.** Every other agent rig in the
Windows suite constructs `AssistAgent` with an EMPTY schema array, because
nothing else in the loop reads the schemas — which makes a schema-gated rewrite
inert and every assertion about it vacuously true. `RelativeDayFreshnessTests`
deserialises `contracts/assist-cases.json` → `toolSchemas.local` instead, the
same surface the window narrows to. Mutation-checked both ways: with the
settler's call removed the midnight test and the sweep go red; with the gate
forced open the sweep goes red.

**No contract case, and none proposable.** WHERE a word is settled stays a
platform matter; `relativeDays.note` in `contracts/schedule-rules.json` now says
what each side does. A midnight SCENARIO cannot be written either: the scenario
grammar's `given` keys carry no clock, so a case pinning "the clock moves
between the plan and the act" would need a key the mac does not implement — it
would fail there or pass vacuously. The grammar such a case would need is
proposed in #159's closing comment rather than added to `contracts/`.

### Settings are read at the call, not when the window opened (#322)

Written on the mac, 2026-09-26. The same failure shape as the clock above, one
level up: the day was read once per conversation, and so were the course
SETTINGS.

**What was reported.** Russell, in the #204 rehearsal: he set ICS3U to deploy
to a folder, deployed it by hand (the launcher went `--to-folder`), then asked
the assistant to "deploy at 3:54 PM" and was refused — "has never been
deployed, so deploying it asks what to call the website". Nothing about a
folder deploy asks that.

**The cause, reproduced in a test before designing.** `AssistSession.beginConversation`
and `AssistMCPServer.serve` each build their OWN `WorkspaceModel`, and
`reloadCourses()` runs once, so each course's `CourseConfiguration` was read
once — when the assistant's window opened, or when the `--mcp-stdio` server
started. Every tool reads its course from that list. #265's `followWrite`
brings other copies up to date after a Save, but it walks WINDOW models only
(the assistant's and the server's are deliberately not windows —
`isShownInAWindow` exists to tell them apart), and the server is another
process that nothing in-process could reach anyway. There is no file watcher.
The repro, with the fixture's ICS3U (no target, so Netlify, never deployed) and
a Save from a second copy of the file, gave Russell's sentence word for word —
and two worse things the report did not name:

- **the approval card said "to Netlify"** for a course that now deploys to a
  folder;
- **an outside assistant's deploy went to the OLD destination and reported
  success.** `--mcp-stdio` with no section window runs the headless
  `AssistToolchainWork.deploy`, which takes `allDeployDestinations` from the
  course it is handed. A Claude Code session started before the teacher moved
  a course from Netlify to Cloudflare published to the old Netlify site and
  said "deployed". Fail-open, which is why this is more than a wrong refusal.

It also mattered because **a scheduled deploy's destination was written into
the job when it was SET** (`ScheduledDeploy.scheduleDeploy` wrote each
destination's `deploy.sh` arguments into the one-shot command, and only the
lateness window was read when it fired). So "read at scheduling" had to mean
"read from disk", or the stale destination was baked into a job that ran at
06:30 with nobody watching. Since #323 the run reads the settings again itself
(docs 07); what is read at scheduling still decides the refusal and the card.

**What landed.**

- `WorkspaceModel.discoverCourses(in:)` — the one answer to "which folders are
  courses", the same shape as Windows' `Workspace.DiscoverCourses`.
  `reloadCourses()` uses it, unchanged in behaviour.
- `WorkspaceModel.readCoursesAsSavedNow()` rediscovers the courses into a model
  NO WINDOW SHOWS, and does nothing else — no launcher refresh, no
  reference-course upkeep, no staging sweep, no `.merged_output` placement, no
  backup listing or measuring. It refuses a window's model outright: that
  model's `CourseConfiguration` objects hold Course Settings' UNSAVED edits,
  and replacing them would throw those away. The guard makes that impossible
  rather than unlikely (`AssistSettingsFreshnessTests.testReadingAtTheCallNeverTouchesAWindowsCopy`).
- `AssistToolRunner.coursesAsSavedNow` reads it, and is the ONLY way the runner
  reads the course list: every read goes through it — eleven when #322 landed, twelve since #209's How I Teach briefing (`coursesWithAHowITeachPage`) was routed through it at #323's merge — (`locate`,
  `course(withCode:)`, the card's `explain`, `list_courses`, the
  reference-course gates, the briefing lines…). Structural rather than one
  call at the top of `run`, because there are six public ways in and a seventh
  added later would be a stale reader nobody noticed; a source test
  (`testTheRunnerReadsCoursesOnlyThroughTheFreshReading`) holds the file to it.
- The never-deployed refusal now **names its destination**
  (`scheduledDeployRefusals.wording.neverDeployed`): Russell read the old
  sentence as "it thinks I am deploying to Netlify" and had to guess. After
  this fix it appears only when that IS the destination, and saying so lets a
  teacher who expected a folder see the disagreement at once. The schedule
  sheet shows the same `problem()` sentence.
- The trail's `scheduled deploy could not be set` now also records a refusal
  at the ACT — `schedule_deploy`, or the sheet's button — naming the
  destination by kind (Netlify, Cloudflare Pages, a folder; never a path) and
  the refusal's first sentence. #322 took a code read to diagnose; with this
  line the contradiction would have sat two lines under "saved the settings".
  Not written by the card or `plan_scheduled_deploy`, which are advisory and
  repeat.

**What it costs.** One directory listing and one small JSON read per course,
per read — and one tool call can read more than once (the card, then `locate`,
then a reference gate). Measured 2026-09-26 on an Apple M4 Pro, Debug build,
warm cache: **0.40 ms per reading** of a folder of ten courses, each with a
~1.8 KB `course_config.json` (200 readings averaged). The calls are human-paced. If it ever
mattered, the fallback is one snapshot per `run`; not done, because a
structural rule beats a micro-optimisation. Two readings inside one call are
both fresh, and nothing in the runner compares `Course` objects by identity:
history and backups are keyed by CODE (`AssistChangeHistory`), so an undo finds
its course by code in whatever the latest reading is.

**Rejected**, and why:

- *One observable `Course` shared by the main window and the assistant* —
  cannot reach the MCP server (another process, and the worse half), cannot see
  a build's own writes, and ties the assistant's life to a window's.
- *Adding the assistant's model to `followWrite`'s list* — the same process
  hole, misses writers outside the app, and would be a second answer to "how
  fresh is the assistant".
- *A file watcher* — `write(to:)` is atomic, so each Save replaces the inode
  and a vnode watcher loses the file; and a watcher is still a race between the
  event and the call. Reading at the call is exact.
- *`reloadCourses()` per call* — rewrites launchers, sweeps staging leftovers,
  re-links `.merged_output`, lists and measures backups: folder-level work, on
  every call, from two surfaces.
- *Re-reading only the courses already known* — smaller, and fixes #322, but a
  course created after the server started stays invisible, which Windows does
  not do.
- *Refreshing only inside `locate`* — misses the card, `list_courses` and the
  reference gate, which read the list directly.

**Windows** already rediscovers on every lookup (`AssistWorkspace.Courses()` →
`Workspace.DiscoverCourses`), so it very probably never had this bug. Do not
add a cache there "for speed": that cache is this bug. What they owe is in the
contract: `shared-rules.json` → `assistantReadsSettingsAtTheCall` (seven cases;
case 2 is their approval card, the one most likely to be read from a
snapshot), and the named refusal sentence, compared WHOLE, because
`Contains("has never been deployed to")` now matches both the primary's and an
additional destination's refusal.

**Known limits, left as they are.**

- **A destination changed AFTER a deploy is scheduled** used to go to the old
  one — the destination was written into the job. Fixed by
  [issue #323](https://github.com/russellgordon/plantoir/issues/323): the run
  now reads the course's settings when it fires (docs 07, "Where it deploys is
  read when it runs"). What the assistant reads at scheduling still decides its
  refusal and card, and what the job records it was told.
- **Settings saved between the card and the Approve press**: the act reads
  fresh, so it may differ from what the card said. The `schedule_deploy` result
  names the destination it used, so the teacher sees it.
- **The local assistant's deploy through an OPEN section window** used that
  window's copy of the course — including Course Settings edits not yet saved —
  while the card named the saved destination; the schedule sheet had the same
  shape. Resolved by
  [issue #335](https://github.com/russellgordon/plantoir/issues/335): the
  window's deploy and the sheet read the saved file at the act too, and refuse
  when it cannot be read (docs 07, "The window's acts read the saved
  settings too").
- **A config mid-write or malformed at the call** drops that course for that
  call ("no such course") — fail-closed, and what `reloadCourses` and Windows
  do too.
- **`AssistSession.classNoun` / `classPageNaming`** are read once, when the
  session starts, and used only for the window's own chrome (suggestions, the
  dates offer). Stale after a mid-conversation change of the class noun;
  display-only.
- **The refusal's first sentence on the trail** is cut at the first ". ". A
  time written with a full stop and a space ("6:30 p. m.") would be cut early;
  no stock format measured on this Mac (en_CA, en_AU, es_ES, en_GB, fr_CA)
  writes one, and the line carries the moment anyway. Left as it is.

#### On Windows (#344, 2026-09-30)

`AssistWorkspace.Courses()` was already uncached, so the server side was right.
The WINDOW was not: the schedule card's destination came from the window's own
snapshot of the course, so the contract's case 2 was a live bug here. The card
now reads through `DeployCommand.EveryDestinationByTypeAtTheCall`, which
rediscovers the course on disk at the call and falls back to the snapshot only
when the course can no longer be found. `assistantReadsSettingsAtTheCall` is
run by `AssistantReadsSettingsAtTheCallTests`, which rejects an unknown
`expect` key and fails a case that checked nothing. `schedule_deploy`'s
refusal at the act opens "Nothing was scheduled." and is recorded as
`scheduled deploy could not be set` with every destination by kind; the mac's
#396 refinement (only the destination that CAUSED it) is not done here.

## The other doors: handing a course to an assistant the teacher already has

Written 2026-09-19 with [issue #205](https://github.com/russellgordon/plantoir/issues/205),
which added the second of them. **This feature had never been written down
anywhere** — a year after the first door shipped there was no section, no
contract data and no reasoning on record, only 231 lines of Swift and nine
lines of SwiftUI. That is what made adding a second one the moment to stop.

Everything above this point is about the assistant Plantoir *carries*: a model
running on the teacher's own Mac with no account, opened from a window of its
own, bound to one section. These are different. A teacher who already has
**Claude Code** or **Codex** on their Mac gets a menu item that hands the whole
course to it — a real terminal session, with Plantoir's tools already
connected and an opening message already sent. Nothing is typed by them.

| | Revise With ▸ Claude… | Revise With ▸ Codex… | Revise With ▸ GitHub Copilot… (#783) |
|---|---|---|---|
| Tool looked for | `claude` | `codex` | `copilot`, and only GitHub's (signed by GitHub, or an npm install of `@github/copilot`) |
| Server handed over as | a configuration file, `--mcp-config` | inline configuration, `-c` overrides (five on the mac since #458; four on Windows) | a configuration file, `--additional-mcp-config @<file>` |
| Written for the connection | `mcp-<CODE>.json` | **nothing** | `mcp-<CODE>-copilot.json` |
| Script the mac hands to a terminal | `launch-<CODE>.command` | `launch-<CODE>-codex.command` | `launch-<CODE>-copilot.command` |
| A teacher's own MCP servers | not loaded (`--strict-mcp-config`) | **loaded beside Plantoir's** | **loaded beside Plantoir's**; GitHub's own servers turned off (`--disable-builtin-mcps`) |
| Sandbox / approval flags passed | none | none | none |
| Tool timeout passed | none (Claude Code's own) | 1800 s (`tool_timeout_sec`) | 1,800,000 ms (`timeout` in the file) |
| Trail line | `started Claude Code for <CODE>` | `started Codex for <CODE>` | `started GitHub Copilot for <CODE>` |

All three doors are described as data in
[`contracts/app-rules.json`](../contracts/app-rules.json) → `outsideAgents`,
and a mac test walks all three.

**No door refuses deploying.** None passes an approval flag, `deploy_section`
is offered over the server like every other tool, and the assistant's own
prompt asks the teacher before it runs; Plantoir's server then applies its
usual holds (#433: an outside deploy goes ahead while a preview is open, by
Russell's ruling). A teacher's or a school's own settings can widen that,
which Plantoir cannot see: Codex's "Always allow", and in Copilot a saved
approval, `defaultPermissionMode` allow-all, `COPILOT_ALLOW_ALL`, or an
organisation's "assisted" mode, whose judge reads each tool's hints
(`deploy_section`'s `destructiveHint` is false). Changing that hint moves the
MCP surface, so it is left for the director as a possible follow-up. The sentences live there, not in this page: naming
them rather than quoting them is what keeps a document from going quietly out
of date.

### The shape, which is the same for both

Find the tool; write an executable `.command` script into the app's own data
directory; hand that script to iTerm if it is already running, else Terminal,
through LaunchServices rather than AppleScript so no Automation permission is
asked for. The teacher watches a real session.

Three properties matter more than the mechanism:

- **Nothing lands in the teacher's folder.** Everything is in
  `~/Library/Application Support/Plantoir/assist/`, never in the vault Obsidian
  is watching. Neither door writes a `CLAUDE.md`, an `AGENTS.md` or a
  `.mcp.json` — Codex's `AGENTS.md` convention costs nothing and gains nothing
  here, because there is no such file for either agent to read and the whole
  instruction set is the one-paragraph greeting passed as an argument. **Changed
  by #454 (v1.6.0), and the doors still write nothing:** the app's toolchain
  app now keeps a managed SECTION in `AGENTS.md` and `CLAUDE.md` at the
  working folder's ROOT — which is in no vault, each course being its own —
  naming the `plantoir-printing` skill it writes under `.claude/skills` and
  `.agents/skills`, because measured, Codex found a skill only there and
  Claude Code found a per-course one only after the first page was written.
  A teacher's own file of either name is added to only after they say yes in
  a sheet. See
  [09 → Printing](09-mac-app.md#guidance-for-an-assistant-written-into-the-working-folder).
- **An assistant never writes under `.obsidian`** (#495). Obsidian's add-ons
  for diagrams and graphs are Plantoir's to add, on the teacher's own yes at
  Open in Obsidian (09 → "Obsidian's add-ons for diagrams and graphs (#495)");
  the `plantoir-math-graphs` skill tells an assistant never to install,
  download or edit anything there, and what to tell a teacher whose Obsidian
  shows a fence as text. No tool, schema or prompt byte moved: none of the
  assistants — Plantoir's own or an outside one — can add an add-on, and the
  offer is never made through them (`obsidianAddOnsForFigures.rejected`).
- **GeoGebra sketches are taught, not installed** (#578). The
  `plantoir-math-graphs` skill's section 10 teaches the ` ```geogebra `
  fence three ways (a `.ggb` beside the page, commands typed in the fence,
  `material_id:` of a geogebra.org sketch), that a geogebra.org copy is kept
  by the FENCE's text so `version: 2` is how a changed sketch is fetched
  again, that `file:` is plain text a rename or Copy a Page does not follow,
  and that Obsidian hides `.ggb` until "Detect all file extensions" is on.
  `plantoir-page-authoring` no longer advises a geogebra.org `<iframe>`: it
  steers to the fence and says an old iframe becomes `material_id:` of the
  same id; `plantoir-quizzes` allows a sketch in a question or explanation,
  never in a choice. The community Obsidian add-on (vanabel/obsidian-geogebra)
  is named as optional and unreviewed, installing it the teacher's choice and
  never the assistant's. No tool, schema or prompt byte moved: the tool
  surface digest (`scripts/test_tool_surface_digest.py`) was checked
  unchanged in every stage.
- **The item is hidden when the tool is not installed**, and hidden
  independently per door, in the order Claude, Codex, GitHub Copilot. Not greyed out: a menu that teaches teachers to stop
  reading it is worse than a shorter menu.
- **Plantoir sets one up only when asked** (since #855; until then this said
  Plantoir never installs one and never offers to). The door itself still
  opens onto whatever copy the search finds; setting one up is Settings ▸
  Other Assistants, described under "Setting up an outside assistant
  (#855)" below.

**The course reaches the session through the GREETING, and nowhere else.** The
server is given the WORKING FOLDER (`--mcp-stdio <folder>`), so every course in
it is reachable from either door. The class comment on `ClaudeCodeLauncher`
claimed the opposite for a year — that the session was "locked to the course …
passed to the server rather than asked for in a prompt" — and it was never
true; it was corrected with this work, because a reader who believed it would
have given Codex a narrowing that neither door has. The assistant Plantoir
carries itself *is* bound (`contracts/assist-cases.json` → `windowBinding`);
an outside door is not. **Since #458 both doors also name their course to
the server, in its environment (`PLANTOIR_DOOR_COURSE`) — to HOLD it, never to
narrow it**: the server takes an `assist` lease on it, and every course stays
reachable. See "On the mac (#458)".

**The search list does nearly all of the work, and it is the first thing
somebody will simplify away.** An app launched from the Dock inherits launchd's
minimal PATH, so `onPath` usually finds nothing even on a Mac where the
teacher's own shell finds the tool at once. PATH is tried first, then
`~/.local/bin`, `/opt/homebrew/bin`, `/usr/local/bin`, `~/.npm-global/bin`,
`~/.bun/bin` and every `~/.nvm/versions/node/*/bin`. The same list serves every
door with only the name changed (#783 left it unchanged: GitHub's install
script writes `~/.local/bin`, the Homebrew cask `copilot-cli` Homebrew's
folder, npm its global folder; Volta's `~/.volta/bin` and pnpm's
`~/Library/pnpm` are searched for no door, a gap noted rather than fixed): Codex's own installer script sets
`BIN_DIR="${CODEX_INSTALL_DIR:-$HOME/.local/bin}"`, which is already the first
place looked.

**Being findable is not being signed in**, and the door does not try to find
out — that would mean running the tool while a context menu is being drawn. A
teacher who is signed out meets their assistant's own sign-in step in the
terminal.

### #411: `add_next_class` with `unit` and `days`, measured and parked

**Decided by Russell, 2026-10-03:** the mac's local `add_next_class` should
declare `unit` and `days`, as Windows' does, so that an EMPTY model call is
refused (`answerLeftOutWhatItWasFor`) on both apps by the schema-reading rule
in `AssistToolCall.needsMoreThanTheWindowSupplies`. That moves the local tool
surface, so it was built on a side branch, kept as the record
(`issue/411-add-next-class-unit-days`: the two properties in Windows' words, the twin likewise, and an
`app-rules.json` → `modelTiers.requirements` case for the empty call) and
measured on BOTH tiers before it could land. The pass rule was written down
before anything ran: zero polarity inversions, and no probe that was 10/10
losing a trial, on each tier.

**It failed on both tiers, and is parked.** Conditions, numbers and raw output
are in `research/ai-assist/add-next-class-unit-days-411-results.txt` (M4 Pro,
b10435 on Metal, the app's flags, both suites, 10 trials). No inversions on
either tier. On the smaller assistant "HIDE - the inversion case" went from
10/10 to 0/10, and a teachers-say control went from 10/10 to 0/10. **The number
that matters is not a score, though.** The suites score `add_next_class` by its
name, and every "add the next class" probe stayed "OK". With the arguments
printed in full, the smaller assistant sent `"unit": "next"` on all six
phrasings, and the larger one sent it on five of six. The schema line says
`Pass "next" to start a new unit`, and both models read the NEXT in "add the
next class" as that instruction. So the runner would start a new unit — Unit
N+1, Day 1 — for a teacher who asked for the next day of the unit they are in,
and report success.

**Rejected:** rewording the `unit` description so the models leave it out.
That is steering with a description, which this file forbids for a measured
reason ("Steer with code, never with a description"). **Left for Russell (#440; #411 is closed):**
whether to refuse the empty call anyway, by naming `add_next_class` as needing
more than the window supplies, which leaves the schema alone. That trades the rule's "read
the schema, never a name" property for the outcome he asked for. Until then
both apps RUN an empty `add_next_class` call — Windows through
`AssistAgent.OptionalExtras` — and nothing a model is shown has moved.
*(Settled 2026-10-07 by #440: the empty call RUNS on both apps, pinned by the
authored scenario "an empty add_next_class from the model runs"; the schema
stays at course and section. See "#440: `add_next_class` keeps two arguments;
units and counts answered in code" below.)*

**For Windows, MEASURED (v1.4.3 bundle A, 2026-10-04):** Windows' local model
has been shown this exact `unit` line all along, and it does read it that way.
With the full arguments printed (`teachers-say-suite.py`, smaller tier, i5-8365U
/ UHD 620, b10435, 10 trials), all five ordinary phrasings that reached
`add_next_class` — "Add the next class", "Add an entry for the next class",
"Add tomorrow's class page", "Start the next class", "Make a page for our next
class" — sent `"unit": "next", "days": 0` in 50 of 50 calls, and
`AssistWorkspace` reads unit "next" as the first day of a NEW unit. So on
Windows today a routed "add the next class" starts Unit N+1 and reports
success. The fixed phrasing "add the next class page" (code, no `unit`) is
not affected. **Settled in code (bundle A fix round 2, settler S2):**
`AssistAgent.WithoutAnUnaskedNewUnit` drops a model-sent `unit: "next"` on
`add_next_class` unless the teacher's own sentence says "unit"; the call then
runs as if no unit were given (the next day of the current unit). A model-sent
`days: 0` is kept and means nothing — `PlanAddNextClass` reads `days` only when
it is above 0 beside a NUMBERED unit — so one class is added. The surface and
`OptionalExtras` are unchanged, so no routing measurement was owed. Pinned by
the authored scenario "a model-sent unit 'next' on add_next_class is ignored
unless the teacher said unit". Rejected: dropping `unit`/`days` from the local
surface (a routing change to re-measure), and keying on phrasings. The rest
is for Russell (#440); numbers in `research/ai-assist/schedule-and-settler-424-results.txt`.
*(#440, 2026-10-07, mac: the rest is decided. S2 is widened to drop the
model's `unit` and `days` from EVERY `add_next_class` — the "unless the
sentence says unit" exception let "Add the next class in this unit" start a
new unit — and Windows owes taking both out of its model's view. See the
#440 section below.)* *(Windows, 2026-10-08: done — `WithoutAnUnaskedNewUnit`
is now `WithoutCardOnlyArguments`, which drops both whatever the sentence says,
and `unit`/`days` left the local schema; see "Done on Windows" under #440.)*

### #440: `add_next_class` keeps two arguments; units and counts answered in code

**The defect, measured on the mac (2026-10-07, M4 Pro, b10435, the smaller
assistant, the shipped 13-tool surface).** Ten sentences about units and
counts — "Add the next class in a new unit", "The next class begins Unit 3",
"Make the next class the first day of a new unit", "Add three days to Unit 2",
"Add another day to Unit 4", "Add the next two classes" and four more —
reached `add_next_class` 50 times in 50 with only `{course, section}`. Each
added ONE page in the CURRENT unit and reported success ("Unit 4" was also read
as section 4; the window binding takes that back). Less harm than starting a
unit by mistake, the same shape: silent, and success reported.

**What was decided, and why (rulings on the #440 plan, 2026-10-07).**
- **The local tool keeps `{course, section}`; nothing the model is shown
  moves** (13 tools, `LOCAL_DIGEST` unmoved). #411 measured declaring
  Windows' `unit`/`days` and both models read the NEXT in "add the next class"
  as "start a new unit" (6 of 6, 5 of 6).
- **Fixed frames answer the sentences in code** (`AssistCardCommand`): "add
  the next class in a new unit" and "start a new unit with the next class"
  beside the shipped "start a new unit"; "add <count> [more] days|classes to
  unit <n>" and "add a|one|another [more] day|class to unit <n>" beside the
  shipped "add <count> more days to unit <n>", the count agreeing with the
  noun. Term-blind (only "unit"), exact, nothing else tolerated.
- **Settler S3** (`AssistNextClassUnits`, in `think()` after the course gate,
  MODEL calls only): the teacher's own sentence is read for (a) a new unit,
  (c) a count above one right before a page noun, after an adding verb or
  "next", (b) a unit — or, when a unit is named, a day — that is not where the
  plain next page goes (read-only, `AssistToolRunner.nextClassReading`, the
  same planner the tool calls). Any of them: nothing runs, no card, the turn
  is wound back, the trail says which (`nextClassPointedLine`), and the
  teacher gets `wording.nextClassNeedsItsOwnPhrasing` naming sentences the
  window accepts in THAT course (Module: the "unit" sentences, said to be
  read as Module; numbered: "Add the next meeting page", once per page — a
  numbered course refuses both unit frames). The days sentence names the
  course's LATEST EXISTING unit — the unit the plain next page lands in
  (`NextClassPlanner.nextUnitAndDay`) — never a fixed example. Rejected: a
  fixed "Unit 4", because typed back in a course whose latest unit is 2 it
  starts Unit 4 at Day 1 and skips Unit 3 — a unit number that may not
  exist in the course (review N-impl F4). No dates on file: S3 does nothing
  and the dates are asked for. **It points; it never converts**: "don't start a
  new unit" must not become one.
- **The model's `unit` and `days` are dropped from every `add_next_class`**
  (S2 widened). S2's "unless the sentence says unit" let "Add the next class in
  this unit" start a unit.
- **An empty `add_next_class` RUNS on both apps** (option E), pinned by a
  scenario rather than an app-rules row (only a scenario runs the call through
  the agent).
- The mac's MCP `add_next_class` does not gain `unit`/`days`: `add_classes`
  covers several days and a new unit there.

**Rejected.** A — declare `unit`/`days`, steer in code: the #411 arm, failed.
**A'** — Russell's `newUnit` boolean and integer `unit`/`days`: measured
today as a third arm, both tiers, pre-registered (adopt only if it matched
the design on every count with no inversions); it did not — see the numbers
below. B — a separate local tool (14 tools; "the next class" vs "a new unit"
is the near-synonym pair a small router confuses). E — refusing the empty
call.

**Measured.** `research/ai-assist/next-class-unit-440-preregistration.txt`
(committed before the first request) and `…-results.txt` / `…-raw.txt`.
Both tiers, 10 greedy trials, M4 Pro, b10435 Metal, the app's flags. The
design (AFTER, surface byte-equal to BEFORE): every probe identical BEFORE and
AFTER in both suites (smaller 210/290 trimmed, 210/250 teachers-say; larger
290/290, 240/250), zero inversions, unit "next" never; every one of the 22
pointed sentences then on record (three decided rows were added after the
measurement) reached `add_next_class` with only course and section, or
was declined ("Start a new unit?" on both tiers, "Start a new module" on the
smaller), never another write tool; every control 10/10. **A' was not
adopted**: on the smaller tier "HIDE - the inversion case", "typos" and the
"delete" decline each fell 10 → 0, and on BOTH tiers every plain "add the
next class" phrasing in the teachers-say suite came back with `unit` and
`days` filled in — unit 2 and days 1 on all 60 calls on each tier, the
larger with `newUnit: false`, the smaller sending `newUnit: true` for "Add
the next class" 10 of 10 — the #411 harm again, with numbers in place of the
word "next". (The unit-and-count probes, a separate suite, saw the larger
send `unit: 0` for "Add the next class", "…for period 2" and "…to Module 4".
Their "28 of 37 fail" is scored against rule (e), which is a rule for the
AFTER arm — it bans SENDING a unit/days key, and declaring a key does not
force the model to send it — so it is not the evidence. A' is judged by rules (g)–(j), and it fails
(g), (i) and (j): the two findings above, and (i) because "Start a new
unit?" and "Start a new module" move from declined to `add_next_class` on
the smaller tier.) Zero inversions on every arm, which was necessary and not
enough.

**Pinned.** `contracts/assist-cases.json` → `nextClassUnits` (accepted,
notThis, pointed, runs — the runs rows are the deterministic sweep of every
add_next_class sentence on record that reaches the model — and
pointerSentences) and seven scenarios; `NextClassUnitsTests` (`reachesModel`
pinned both ways; every quoted sentence typed back as a card and RUN in a
Unit, a Module and a numbered course); the mirror in
`trimmed-surface-suite.py`.

**Known limit, left open (review N-impl F3, pre-existing).** In a numbered
course S3 reads only the word "unit", so "Add the page for Week 12" when the
next page is Week 10 runs and makes Week 10, reported as success — the shape
ruling 4 closed for Unit/Day, which a sparse numbering (CODING's Week 2, then
Week 8) makes real. Not fixed with #440; a decision for a later piece.
Three false refusals ARE decided rows (`pointed`, review F2): "…before the
next unit test", "…not the next unit", and "next week" in a course whose
unit word is Week — each points where the plain call was asked for, which
costs one sentence and writes nothing.

**Windows owed** (the hand-back is a comment on #440, the one issue, closed from Windows when done): hide
`unit`/`days` from its model via `CardOnlyArguments` — its router is shown
`unit` and sent "next" on 50 of 50 plain phrasings, and S2 keeps it whenever
the sentence says "unit" — measured on its own tier; widen S2; port the
frames and S3, reading the plain next page with `plan_add_next_class` over
MCP (course and section only; a refusal for dates means S3 does nothing).
That read must not offer the dates sheet, or any other interface, as a side
effect: the mac reads `NextClassPlanner.plan` directly rather than the
runner's plan path, which offers the sheet, so a twin that reads through
`plan_add_next_class` could offer it twice; read the planner, or suppress
the offer for S3's probe.
**Done on Windows (2026-10-08, v1.4.4).** Every item, as follows.
- **Hidden:** `add_next_class.unit/days` and `plan_add_next_class.unit/days` are
  in `AssistAgent.CardOnlyArguments` and the mirror (`narrow-tools.py`); the
  server still declares them for the cards. `OptionalExtras` is kept, inert for
  the local model (it decides only a schema that still shows the two).
- **S2 widened:** `AssistAgent.WithoutCardOnlyArguments` (was
  `WithoutAnUnaskedNewUnit`) drops both from every MODEL `add_next_class`.
- **Frames:** the two exact new-unit sentences and `DaysToAUnit`, ported from
  `daysToAUnit` (numbers read as `int`, since the server binds ints; a count
  past that range falls to the model and S3 points it).
- **S3:** `AssistNextClassUnits`, a literal port (ASCII words, order a/c/b,
  numbers read 64-bit and the sentence normalised to Form C, so a C# port
  cannot disagree with Swift on "unit 3000000000" or a decomposed accent). The
  reading is the SERVER's: `plan_add_next_class` with course and section only
  now carries `_meta` `plantoir.app/nextClass` (`AssistWorkspace.NextClassReading`,
  which uses the plan only to detect a refusal and takes unit and day from
  `NextClassPlanner.NextUnitAndDay`, the naming word as the unit word — the
  mac's `nextClassReading`, not a second planner). The probe passes no progress
  callback, is never rendered or added to the model's messages, and every
  failure is null; the dates sheet is offered only for a RENDERED line, so a
  refusal for dates offers nothing and the real call asks once. One reader of
  every `_meta` key (`AssistToolAnswer.FromResult`) serves `McpClient` and the
  tests' in-process servers. S3's trail line TAKES THE PLACE of the turn's
  chose-a-tool line (Windows' S1 convention). Cost: in plan mode a routed
  `add_next_class` now makes two read-only `plan_add_next_class` calls.
- **Measured** (`research/ai-assist/next-class-unit-440-windows-*.txt`, smaller
  assistant only — the larger tier's weights are not on the PC, so it ships
  this unmeasured; i5-8365U / UHD 620, b10435 Vulkan, arms interleaved): unit
  "next" 50/50 -> 0/60 and no unit or days key sent at all; zero inversions in
  every suite; one probe dropped, S1 "card: undo" 10 -> 0 — a sentence answered
  in code, which flipped the same way on an unchanged surface in #424 — and
  four ROSE by 9-10 ("next day's lesson", the delete decline, ICS3U's
  "card: publish by name" and "HIDE - the inversion case").
- **Pinned:** `NextClassUnitsTests` (every row; each row that reaches the model
  is also sent through the AGENT, because Windows has interception layers the
  matcher alone does not see; the real served surface narrowed to course and
  section; every quoted sentence run as a card in three course kinds; the
  runner's reading and its `_meta`), and the seven scenarios, whose runner now
  hands the agent the contract's local schemas as production hands it
  `NarrowToLocal(served)`.

The parked branch `issue/411-add-next-class-unit-days` is KEPT as the
record of what #411 measured (Russell, on #440, 2026-10-04); its tip is
`8aeda78f35e3204a733fb84f249f9440e6d5a88f`, named here so the pointer survives
a rename. It is not merged and is not to be merged.

### #424: schedule, cancel, and a reply that runs to the cap

Windows, v1.4.3 bundle A. Found by #420's measurement on Windows (bundle 10):
on the local surface that ships, a sentence asking for a LATER deploy reached
`deploy_section` 10/10, a request to call off a scheduled deploy was declined
10/10, and "Set up next day's lesson" wrote prose to the 512 cap, 61–89 s.
All three fixes are CODE; no description moved.

- **"schedule a|the deploy …"** is read as the deploy-at-a-time family
  (`AssistCardCommand.ScheduleAsDeploy`: "for" may stand for "at"; "for
  today|tomorrow at <time>" is the day first). Any OTHER sentence opening that
  way — no time, "tomorrow morning", "for Monday", "at 7" — is ASKED in code
  (`AsksWhenToSchedule`, `AssistWording.ScheduleADeployNeedsATime`, Windows'
  sentence, generated by the mac as `wording.scheduleADeployNeedsATime` since
  #449), never a deploy now and never the model. A
  question mark, a negation, or another course or section named still falls
  through, as in every frame here. The fix round widened the ask (ruling 1)
  after review traced "Schedule a deploy for tomorrow at 6:30 am" past both
  first-cut frames to the model.
- **"[please] cancel the|that|my scheduled deploy [please]"**, and since #449 the shelf's bare "Cancel scheduled deploy" (below), reaches
  `cancel_scheduled_deploy` (the safe direction).
- Rows: `assist-cases.json` → `scheduleAndCancel` (AUTHORED from Windows),
  run by `ScheduleAndCancelFramesTests` on both apps since #449 (below).
- **The settler** is llama-server's own `t_max_predict_ms` = 30000, on the
  SMALLER tier only (`LocalModel.WritingTimeLimitMs`): a reply still being
  written 30 s after its first token ends as "length" and takes the #196
  cut-off path. MEASURED: it fires only once the reply has written a line
  break — 5 of 10 "next day's lesson" trials ended at ~30 s of writing, the
  other 5 still ran to the 512 cap (61–82 s). REJECTED: lowering max_tokens
  (contract-pinned; cuts tool calls everywhere), a streaming early stop (the
  shape that would close the other half, but a new path and a threshold to
  measure), a fixed phrasing for the one sentence. The larger tier was not
  measured and keeps the cap alone: a limit in milliseconds is far fewer of
  its slower tokens.
- **The pre-registered rule FAILED, as it said it would**
  (`schedule-and-settler-424-preregistration.txt`, `-results.txt`): the
  measured sentences are conversational ("Deploy EXC2O section 1 at 6:30
  tomorrow morning, before school starts." — ICS3U 0/10; "Don't send it in the
  morning after all." — 0/10), so they still reach a model shown the same
  surface. Zero polarity inversions; every other probe equal to MIDDLE but one
  the app answers in code.
- **Fix round 2, settler S1: what the model SENT is settled in code.** When
  its answer is `deploy_section` and the teacher's own sentence carries a
  later-time word — schedule, scheduled, later, tonight, tomorrow, morning,
  afternoon, evening, noon, midnight, a weekday — or "at" and a clock, no
  Deploy-now card is shown, nothing runs, the turn is wound back, the time is
  asked for (`ScheduleADeployNeedsATime`), and the trail says "chose to deploy
  now for a request that named a later time — no deploy card was shown…".
  The measured ICS3U sentence is covered; a sentence with none of the words
  behaves as before (`AssistAgent.SaysALaterTime`, `TheLaterTimeWordsAreShortAndExact`).
  Rejected: "next" (the next section), "soon", "after" ("after all"), "today"
  alone (a deploy today is plausibly now), and turning the call into a
  `schedule_deploy` card (it would have to guess the moment). Pinned by the
  authored scenario "a deploy-now answer to a request that named a later time
  is asked about, never offered"; the mac makes it pass since #449 (below).
- **On the mac (#449, 2026-10-07).** The same frames, ported function for
  function into `AssistCardCommand.swift`: `scheduleAsDeploy`,
  `asksWhenToSchedule` and `cancelTheScheduledDeploy`, with `matching`,
  `morningOrEvening` and `timeToSayAs` reading the rewrite exactly as Windows'
  do; the ask sits between the morning-or-evening and say-it-as questions in
  `AssistAgent.say`, as on Windows. `AssistWording.scheduleADeployNeedsATime`
  is Windows' sentence byte for byte, generated into `assist-wording.json`, and
  the S1 scenario names it rather than quoting it. Things a reader should know:
  - **Both apps refuse a trailing "?" BEFORE the rewrite**, because both
    apps' deploy frame drops a "?" itself (Windows' `DeployFrame`, the mac's
    `deployFrame`): rewritten first, "schedule a deploy at 6:30 am?" would be
    accepted. Not a mac trap; the mac test checks every refused row against
    all four readers so neither app can lose it quietly.
  - **The prompt shelf's cancel card is answered in code now.** Both shelves
    say "Cancel scheduled deploy", with no "the|that|my", so the card was still
    going to the model (the accepted row's `why` called "Cancel that scheduled
    deploy" the shelf's sentence; it never was). The mac added an ACCEPTED row
    for the bare sentence and accepts it, and Windows made the same one-word
    widening with #466 (v1.4.4), so the row passes on both apps. The shelves
    were not reworded.
  - **Not in `cardPhrasings.parsed`, on purpose.** That generated catalogue
    lists card families with an example and a `notThis`; these two are frames
    over sentences whose specification is the authored `scheduleAndCancel` key,
    so listing them twice would be a second copy to keep in step.
  - **Settler S1 is decided BEFORE the turn is recorded** on the mac. The mac
    writes the model's chose-a-tool line (`recordTurn`) before its gates, and
    that line says "waited for the button" for any readable approval tool; S1
    is decided first so that line says no such thing on a turn that puts no
    button up, and S1's own line (Windows' words,
    `AssistAgent.choseADeployNowForALaterTimeLine`) follows it. Windows writes
    S1's line INSTEAD of its chose-a-tool line; the difference is in how the two
    apps already wrote that line, not in what they record.
  - **Settler S2 was NOT already true on the mac**, as the case expected. The
    mac's local `add_next_class` declares no `unit`, but nothing strips an
    undeclared key from a model call and `nextClassPlan` reads `unit` from any
    call, so a model-sent unit "next" started Unit 2 here too (measured: with
    the settler off the scenario's plan says "Unit 2"). The mac drops it in
    `AssistAgent.think()`, for the model's calls only (the "Start a new unit…"
    card keeps its unit "next"), unless the teacher's sentence says unit|units:
    `AssistAgent.withoutAnUnaskedNewUnit`. REJECTED: stripping every undeclared
    key from model calls — principled, but it changes other tools beyond this
    piece and would need its own cases. *(Widened by #440, 2026-10-07: the
    model's `unit` AND `days` are now taken out of every `add_next_class`
    whatever the sentence says, as `AssistAgent.withoutCardOnlyArguments`; the
    function named above is gone. Still this one tool only.)*
- **#424 stays OPEN**, said plainly: the conversational cancel ("Don't send
  it in the morning after all.") is still declined by the model — the safe
  direction, since nothing is claimed — and the 30 s limit works only for a
  reply that has written a line break (5 of 10). Both are Russell's: a
  pre-registered description change, a broader code rule, or a streaming stop.

### What was MEASURED for the Codex door

On Russell's Mac, 2026-09-19, **codex-cli 0.155.1** installed with Homebrew and
signed in with a ChatGPT account. The Plantoir binary used was the DerivedData
Debug bundle; the working folder was `~/Desktop/plantoir-overnight`, which is
not a git repository.

1. **`-c` can DEFINE a new MCP server for one invocation, and Plantoir
   persists nothing.** `codex -c 'mcp_servers.plantoir.command="…"' -c
   'mcp_servers.plantoir.args=[…]' mcp list` listed `plantoir … enabled`, and no
   `~/.codex/config.toml` existed afterwards. (That file DID exist after the
   interactive run in 3 — written by CODEX, not by Plantoir: it records the
   teacher's own answer, `[projects."<folder>"] trust_level = "trusted"`,
   and it is also where an "Always allow" answer is kept. Plantoir's server
   is never written into it.) A path containing both a space
   and an apostrophe survived the two escaping layers. This was the design's one
   real unknown and it is settled: dotted overrides create the missing
   intermediate tables, and each value is parsed as TOML.
2. **Plantoir's server starts inside Codex's startup window, and a READ tool
   runs unprompted.** `mcp: plantoir/list_courses started` → `(completed)`,
   returning both courses of the folder. Under `codex exec` this happened with
   the sandbox at `read-only` and approvals at `never`.
3. **The interactive TUI asks once whether to trust the folder, and then
   proceeds.** A teacher's working folder is not a git repository, and this
   matters: `codex exec` REFUSES a non-git directory outright ("Not inside a
   trusted directory and `--skip-git-repo-check` was not specified", exit in
   0.06 s), but the TUI — which is what the door launches — shows a trust
   prompt instead. **So no `--skip-git-repo-check` is needed**, and none is
   passed. The decision is saved, so it is asked once per folder. (NOT measured,
   but read off the code: the trail line is written before the terminal is
   launched, so a teacher who answers "Quit" gets a window that closes while
   the trail already says a session started — worth knowing when a report says
   "nothing happened". The Claude door has always done the same.)
4. **The positional greeting is taken as the first message.** Codex
   immediately called `plantoir.list_courses({})` and rendered both courses.
5. **A WRITE is gated by Codex itself, with no approval flags from us.** Asked
   to unpublish a page, it first called `plantoir.explain_publishing` unprompted
   and quoted it, then stopped at *"Allow the plantoir MCP server to run tool
   'unpublish_pages'?"*, showing the course, the pages and the section, with
   **1. Allow / 2. Allow for this session / 3. Always allow / 4. Cancel**.
   Note the third: **"Always allow" persists the teacher's choice for future
   sessions**, which is a decision they make and Plantoir cannot see.

6. **The two doors differ in WHEN the publishing explanation arrives, and
   that is accepted.** Russell opened both doors on the same course from the
   built feature (2026-09-19, a fresh non-git folder, ICS4U, one section). Same
   greeting, same first call (`list_courses`), same promise to show the plan
   and wait. But Claude made TWO Plantoir calls and relayed
   `explain_publishing`'s text word for word at the greeting, while Codex made
   one and did not. The cause is the tool's own description — "Call this
   FIRST, before doing anything else with a section": Claude reads "first"
   eagerly; Codex defers it until it is about to act on a section (in 5 it
   called it unprompted immediately before the unpublish). The explanation
   still reaches a teacher before any change. REJECTED: adding a sentence to
   Codex's greeting to make the openings look alike — cosmetic, and it would
   make the two greetings diverge. Also seen: asked about the teacher's
   teaching style, both honestly said they did not know yet — neither had read
   a page, and nothing Plantoir hands them says how the course is taught.
   That is issue #209, answered by "Telling an outside assistant how the
   course is taught (#209)" below.

Whole `exec` session including the model call: 15 s. MCP cold-start was not
timed separately, and a signed-out launch was not measured (expected: Codex
asks them to sign in).

### On Windows (#210, 2026-09-30)

Codex… is in the section and course menus beside Claude… — inside Revise
With ▸ since #491 (2026-10-15), with the menu bar's titles; until then
"Revise with Codex…" and "Revise with Claude…" at the top level — each hidden
independently (`CodexLauncher.IsAvailable`,
`Plantoir.Core/Assist/CodexLauncher.cs`). It finds `codex.exe`, `codex.cmd` or
`codex.bat` on PATH, then (since #903) where OpenAI's own set-up puts it,
`%LOCALAPPDATA%\Programs\OpenAI\Codex\bin\codex.exe`, then
`%USERPROFILE%\.local\bin\codex.exe`,
`%APPDATA%\npm\codex.cmd` and `%USERPROFILE%\.bun\bin\codex.exe`, and passes the
contract's argv exactly — which needed `plantoir-mcp.exe` to accept
`--mcp-stdio <folder>` (an alias of `--folder`; Windows' server took only
`--folder` until now). So a Codex session reaches the whole working folder, as
the contract says (`courseIsNamedInTheGreetingOnly`). Windows' CLAUDE door
passed `--course` and was locked to one course until v1.4.3; since #430 it
passes `--mcp-stdio <folder>` too (`ClaudeCodeLauncher.ServerArguments`, its
`mcp-<CODE>.json` still named after the course so two launches cannot race),
names the course in its greeting only, and still writes `started Claude Code
for <CODE>` on the trail. `CodexLauncherTests.TheOutsideDoorsPassWhatTheContractSays`
now compares BOTH doors' server argv with `serverArguments` by substitution.
Without `--course` the server would take no `assist` lease, which the stack
review showed costs three protections 1.4.2 had: the conversation's backup
(#283's `BackupDeleter` honours a held backup only for a pid with an `assist`
lease), the guard against a second session on the same course, and the hold on
structural work ("Available once you finish revising with Claude"). So the
door ALSO names its course in the server's ENVIRONMENT
(`PLANTOIR_DOOR_COURSE`, in the config's `env`; argv stays folder-only) and
the server takes an `assist` lease on that course WITHOUT locking to it
(`AssistWorkspace.CourseToHoldForTheConversation`; director's ruling, chosen
as the easiest to undo and losing nothing 1.4.2 had — a question for Russell,
and the mac is asked what it does — answered by #458, below). Windows' Codex
door named none and held none until v1.4.4. Russell decided on #458 that BOTH
doors hold their course, so the mac's Codex door names it too, and since #468
(2026-10-08) Windows' does as well: a fifth override,
`-c mcp_servers.plantoir.env.PLANTOIR_DOOR_COURSE="<CODE>"`
(`CodexLauncher.Arguments`), through the same three escaping layers (below,
"On Windows (#468)").

**The escaping is three layers here, not two, and each is its own function.**
TOML first (`TomlBasicString`), then the C runtime's argv quoting
(`ArgvQuote`, the rule Rust's and Node's parsers read back), then — since
Windows 1.9.3 (#736) only for npm's `codex.cmd`, an `.exe` being started with
no cmd at all — cmd's metacharacters (`ForCmd`, now `OutsideDoor.ForCmd`, the
one builder both doors use), which follows cmd's OWN quote toggling — cmd knows
nothing of `\"`, so after a TOML `\"` the rest of a path is unquoted to cmd and
`&`, `|`, `<`, `>`, `(`, `)` and `^` there get a caret. A `codex.cmd` (npm's
shim, which re-parses `%*`) is escaped for TWO cmd parses; a `codex.exe` for
one. `CodexLauncherTests` sends the argv through a real `cmd.exe /s /c` into a
stub `codex.cmd` shaped like npm's shim and into a native executable, with a
server path carrying `"` and `&` and a folder carrying `'`, `(`, `&`, `^`, `|`,
`<`, `>`, `Français 🎓` and a trailing backslash, and asserts the argv arrives
exactly and that `args` still parses as a list of two strings. Measured
must-fails: escaping for one cmd parse where the shim needs two cut the argv
off after the first override; a TOML `"` left unescaped failed the fixture.

**Rejected: `wt.exe`**, which the Claude door used until Windows 1.9.3.
Windows Terminal parses its own command line — `;` starts a new tab, it
re-joins arguments with its own quoting, and (measured with #736) it expands
`%NAME%`. The door started `cmd.exe /s /k "…"` directly; since 1.9.3 a
`codex.exe` is started with nothing in front, and a `codex.cmd` through
`cmd.exe /v:off /s /k "…"`. On Windows 11 the console it opens is Windows
Terminal anyway when that is the default terminal. **Handled since 1.9.3**
(#736): a `%NAME%` inside a folder, a server path or the greeting was expanded
by cmd's first parse when a variable of that name existed; cmd offers no escape
for `%` on a command line, so every `%` is now followed by a quote, which no
variable's name begins with. The Claude door's own fault, and why both doors
are built by `OutsideDoor` now: documentation/12-windows-app.md → "What the
outside doors hand to Windows, and how".

**The trail**: `started Claude Code for <CODE>` (the Claude door shipped
recording nothing) and `started Codex for <CODE>`, both `assistant opened`.

**Start-up was NOT measured here**: Codex is not installed on this PC (`where
codex`: not found; `%USERPROFILE%\.local\bin` holds only `claude.exe`;
`%APPDATA%\npm` has no `codex.cmd`). This piece did not install it (#855
later added a set-up on the mac, on the teacher's request only). The 60 s start-up timeout is still the mac's guess; re-measure on a
Windows machine that has Codex, with its hardware, before trusting it there.

### On the mac (#458, 2026-10-07): both doors hold their course, as Windows' Claude door does

Russell decided on #458 that the mac MATCHES Windows, and that BOTH doors,
Claude and Codex, name their course to the server, which holds it. The Claude
door's `mcp-<CODE>.json` now carries `"env": {"PLANTOIR_DOOR_COURSE": "<CODE>"}`
beside `args` (`ClaudeCodeLauncher.writeConfig`); the Codex door passes a fifth
override, `-c mcp_servers.plantoir.env.PLANTOIR_DOOR_COURSE="<CODE>"`, escaped
for TOML and then the shell like the other four
(`CodexLauncher.configurationOverrides`). The name is written once, as
`AssistMCPServer.doorCourseVariable`, and pinned against
`app-rules.json` → `outsideAgents.doorCourseVariable` and each door's
`serverEnvironment`. The argv stays `--mcp-stdio <folder>`: #430's trap was a
course in the argv being read as a lock, and nothing keys on it.

**The server.** `AssistMCPServer.serve` reads the variable after it has opened
the folder and resolves it with `courseToHoldForTheConversation(_:among:)` —
Windows' `CourseToHoldForTheConversation`: trimmed, blank is nothing, matched
without regard to case and answered as the folder spells it, a course the
folder does not have is nothing (never a refusal, never a lock).
`WorkLeaseRegistry.holdForTheConversation` keeps the `assist` lease in what
`reconcile()` WANTS — necessary, not tidy: `reconcile` removes every written
lease that is not wanted, so a hold written beside it would vanish at the first
reconcile after the session's own preview or deploy ended. It survives the
`isLeaving` window too, and `releaseEverything()` clears it. The trail gets
`outside session held a course` ("a Claude or Codex session started from
Plantoir is holding ICS3U while it is open" as written in #458; since #783 it
names the door's own assistant through a slot, like the hold's sentences:
"Naming the assistant that holds a course (#783)").

**The three protections**, each read from another live process's files, never
this process's own (`heldElsewhere` skips its own pid and dead owners):

- **The session's backup is kept** (#283). The runner's two places that make a
  conversation's way back now go through one `rememberConversationBackup`, which
  — in the server only (`AssistMCPServer.isServing`) — writes
  `<COURSE>.held-backup.<pid>` beside the lease, one line, the zip's path
  (`file-formats.json` → `heldBackupRecord`, Windows' format). The app's delete
  keeps a record's backup only while that pid holds a live `assist` lease
  (`WorkLeaseFiles.backupsHeldByOtherSessions`), and tells it apart from the
  in-app window's own held backup: the confirmation, the alert afterwards, the
  single Delete Backup and the trail's kept clause each say which (#458 ruling 7).
- **A second session is refused.** Every Revise item greys on a held course
  with "Available once you finish revising with Claude or Codex" once under
  them — the sentence Windows' `BusyReason` has said since #430, with "or
  Codex" added because the server cannot tell which door started it. (Since
  #783 every door names itself to its server, the hold records it, and these
  sentences name the assistant actually holding the course through one slot;
  see "Naming the assistant that holds a course (#783)".) The two
  doors also grey while the in-app window is open on that course, with the
  sentence that names the window (`AssistActivity.closeTheAssistantFirst`), not
  the session's: two causes, two sentences (`CourseActivity
  .reviseUnavailableReason`, `doorCourseHold.reviseCases`). Each click re-reads
  the disk (`WorkspaceModel.reviseRefusal`) and refuses with "{CODE} is already
  being revised", because a session can start between the menu opening and the
  click.
- **Structural work waits.** `CourseActivity.structuralHoldReason` is
  `busyDescription`, then the hold. It is a SEPARATE question because
  `busyDescription` is also the one a BUILD asks (`AssistSiteWork`), and an
  `assist` lease never declines a build. Switched to it: the menu's Rename Course
  and Add Section…, `renameIsUnavailableReason`, `rename()`, both checks in
  `restoreBackup`, and a new click-time check on Add Section…. **Not held, as on
  Windows** (ruling 2): removing a course or a section (`ScheduledDeployCleanup`
  keeps `courseIsBusy`), and the unit-word rename. Keep a Copy for Reference
  only reads the course and is not held either.

**Staleness.** Another process's file changes nothing the app observes, and
SwiftUI has no "menu is opening" hook (Windows reads at its menu's Opening). The
window keeps a snapshot, `WorkspaceModel.coursesRevisedElsewhere`, refreshed when
the folder is shown, on `NSApplication.didBecomeActiveNotification` (a session
is opened and closed in Terminal, so coming back to Plantoir is when it changes)
and at every click. **Rejected**: a folder watcher on `courses/.internal/activity`
(more than Windows has, and a timing test on a serial suite, for a case the
activation refresh covers), and reading the disk while a menu draws.

**How a session ENDS — measured, and why there is no "let go" line.** Scratch
Debug build, Claude Code 2.1.292, macOS 26 on Apple silicon, a temp working
folder: the `EXC2O.assist.<pid>.lease` appeared within seconds of the session
starting, its pid the server's (so Claude Code passes `env` through), and was
removed when the server's input was closed under it. But each way a teacher
ends a real session KILLED the server instead: `/exit`, Control-C twice,
Command-W on the Terminal window (Terminate) and quitting Terminal (Command-Q,
Terminate) — in all four the server was gone within six seconds and its lease
was still on disk. SIGHUP and SIGTERM sent by hand do the same. Quitting
Plantoir itself while a session is open leaves the session's lease, its
held-backup record and its server exactly as they were (measured: app gone,
server alive, both files present) — the app's quit removes only its own. So the clean
release (`stopOwnWorkBeforeLeaving`: runs stopped, then
`forgetRecordedBackups()`, then `releaseEverything()` — Windows' order) is the
exception, and no "let go" trail line is written: it would almost never appear,
and its absence would read as a session still open. The stale lease and record
hold nothing, because every reader skips a dead owner by pid, name and start
time; one lease and at most one record per course accumulate per session, and
nothing sweeps them (`doorCourseHold.knownLimits`). **Rejected**: a SIGTERM
handler (it cannot await the runs it would stop, and the readers already ignore
the dead), and exporting the course in the `.command` script (implicit, and it
would reach the server only through the shell's environment).

**The acceptance run (#458 ruling 6)**, the same day: a scratch Debug build
launched with `--state-dir` on a temp working folder holding EXC2O, and a real
Claude session opened through a door configuration written exactly as
`writeConfig` writes it — with one deliberate difference, `--state-dir` added to
the server's args, because a server started by the app's own menu item takes no
state folder and would have written to the real trail. Asked to publish a page,
the session made its backup and wrote `EXC2O.held-backup.<pid>` naming it. In
the app: the course menu showed Revise with Claude and Codex greyed with
"Available once you finish revising with Claude" once under them, and Rename
Course and Add Section… greyed with the same line (Edit → Rename Course too —
Course ▸ Rename since v1.5.0, #457, read the same way); a
section's menu greyed all three Revise items with one line; Delete Backup on
the session's zip answered "Finish the Claude session working on EXC2O first.
It made this backup, so it was kept."; and Restore on another backup of EXC2O,
confirmed, answered "A Claude session is working on EXC2O right now. Finish that
session, then restore." (Those are the words as they stood that afternoon; every
one of these sentences now says "Claude or Codex", and the Codex door was not
put through an acceptance run of its own — `codex mcp get --json` shows Codex
0.155.1 reads the override into the server's `env`, and the server side is the
same code.)

**Known platform difference: when Restore asks.** On the mac a restore is
checked AFTER the teacher confirms "Restore {CODE} from this backup?"
(`WorkspaceModel.restoreBackup`, the order busy had before #458); Windows
checks `BusyReason` before its confirmation. With a Claude session that can
stay open for an hour, the mac's refusal after a confirmation is the likelier
case now. Left as it is (review of #458, finding 8); greying Restore while the
course is held is the change if Russell wants one.

**Both doors, by Russell's decision — and what Windows owes.** The director's
ruling 3 for #458 first kept the Codex door holding nothing, to match Windows.
Russell's comment on #458 (2026-10-07) won: BOTH doors hold, because a Codex
session that held nothing would lose all three protections — its backup could
be deleted under it, a second session could open on the course, and the course
could be renamed under it — while looking to the teacher exactly like a Claude
one. Windows' Codex door has passed the fifth override since #468 (below), and
says "or Codex" in every one of these sentences (`doorCourseHold.whichDoors`).
How a Codex session ENDS was not measured; a leftover lease holds nothing
either way. **Rejected**: naming the door in a second variable so each
sentence could say "Claude" or "Codex" — the lease would have to carry it, a
format change on both platforms for one word.

**The in-app window does not hold structural work on the mac**, and never did;
on Windows its own server takes the lease, so it does there — and still does
after #468, in its own words (below).

### On Windows (#468, 2026-10-08): the Codex door holds its course too, and the window's hold keeps its own words

**The Codex door.** `CodexLauncher.Arguments(server, folder, courseCode,
greeting)` passes the fifth override after the two timeouts — eleven argv
elements, the contract's (`app-rules.json` → the codex agent's `arguments` and
`serverEnvironment`). `plantoir-mcp` already read the variable, so nothing
changed in the server's hold. `CodexLauncherTests` reads each door's
`serverEnvironment` back out of what it passes (the Claude config's `env`, the
Codex `-c …env.` overrides) and sends an awkward course code
(`-AP CALC- & ^(x)|y`) through a real `cmd.exe` and a stub `codex.cmd`.
**Codex is not installed on the Windows test PC**, so only that argv round trip
is tested here; that Codex puts the override into the server's environment
rests on the mac's `codex mcp get --json` (Codex 0.155.1). Driven by hand
instead: `plantoir-mcp.exe --mcp-stdio <folder>` with
`PLANTOIR_DOOR_COURSE=ics3u` took `ICS3U.assist.<pid>.lease` (the folder's
spelling), wrote the trail line, wrote `ICS3U.held-backup.<pid>` naming the
conversation's zip after an `add_next_class`, and on stdin closing removed the
record and then the lease, exit 0.

**The trail.** `plantoir-mcp` writes `outside session held a course`
(`AssistWorkspace.HoldingTrailLine`) when a DOOR's server takes its lease —
gated on `!ServesTheLocalWindow` (`AssistWorkspace.NotesAnOutsideHold`, pinned
both ways by `DoorCourseHoldTests.OnlyADoorsServerWritesTheHoldingLine`), because
the window's own server holds its course too and must not be written up as "a
Claude or Codex session". Only the door case was driven by hand.

**Two causes, one hold — the decision Windows had to make.** Windows' assistant
window runs its own `plantoir-mcp`, locked with `--course`, and that server
takes the same `assist` lease a door's does. That lease is what greys the
doors and a second window on the course and holds Rename Course, Add Section
and restore, and ALL of it stays: Windows has no one-window rule, so two
conversations on one course would write the same pages, and Rename Course would
move the folder out from under a server locked to that code. What #468 changes
is only the SENTENCE. `WindowServers` (Core) is a registry of the
`plantoir-mcp` processes THIS app started for its windows, by pid, with the
course and section; `McpClient.Start` registers the server the moment it
exists and `DisposeAsync` forgets it only once it has exited. A live `assist`
lease whose pid is registered is the window's
(`CourseActivity.WindowRevising`); any other is a Claude or Codex session's
(`CourseActivity.IsRevisedElsewhere`). Each refusal picks its words:
`ReviseHoldReason` (greyed items: the contract's
`availableOnceYouFinishRevisingWithClaude`, or "Available once you close the
assistant for {course} Section {n}"), `AssistHoldRefusal` (Rename, restore,
Add Section: `claudeIsRevisingTheCourse*`, or "Close the assistant for
{course} Section {n} first, then …"), and the doors' new click-time re-check
(`courseIsAlreadyBeingRevised` with `finishTheClaudeSessionFirst`, or the
window's old "Finish in that window, close it" sentence). The window's
sentences are Windows' own (`WindowHoldWording`), shaped like the one the app
already says about an open window, and kept off `AssistWording`, whose every
member must name a contract key. An outside session's words come first when
both hold one course. Before #468 Rename and restore said "is previewing or
deploying right now" for any assistant's hold — the wrong cause either way.
**Rejected**: lifting the window's hold to match the mac (the mac's window
takes no lease and is one at a time; Windows' is neither), and
`AssistActivity` as the detector — it is claimed when the window opens, before
its server starts, and released while the server can still run for up to three
seconds, so both ends would misread the window's lease as a session's, and it
cannot tell the two apart when both hold one course (stack-2 plan review, H1).
**Known limit**: the registry is in-process, so a SECOND Plantoir's window
reads here as a Claude or Codex session — the hold is right, the words name the
wrong cause.

**Backups kept, told by source.** `HeldBackups.ByOtherSessions` is the zips
recorded by a live assist holder that is NOT one of this app's window servers,
minus what this app's windows hold; `HeldBackups.PidOfRecord` reads the record
name as `file-formats.json` → `heldBackupRecord.name` says (pid the last part,
`held-backup` the second-last). The delete-several keeps the window's
per-backup sentence and groups a session's per course
(`backupKeptForAClaudeSession` / `backupsKeptForAClaudeSession`), then says
`finishTheClaudeSessionToDeleteItsBackup(s)` after the delete; the trail keeps
the window's clause verbatim and adds "; kept <names>, which a Claude or Codex
session still open made". **The single Delete Backup honoured no hold until
#468** — it went straight to `File.Delete`, so it could remove the backup an
open conversation could restore from — and wrote no trail line. It now says at
once why a held backup is kept, re-reads the hold at the moment of deleting
through `BackupDeleter.Delete`, and writes `backups deleted`, as the contract
says both paths do.

**Tests**: `DoorCourseHoldTests` (courseToHold, whichDoors, the trail line,
reviseCases — the four mac-only cases carry `onWindows` notes that now STATE what
Windows does (the three about its own window name
`WindowHoldWording.AvailableOnceTheAssistantCloses`, and the test checks they do)
rather than leaving it to Windows — both causes'
words, heldBackupRecord with real lease files and real processes),
`CodexLauncherTests`, `BackupsContractTests`.

### The two timeouts, and why they are passed rather than trusted

```
-c 'mcp_servers.plantoir.startup_timeout_sec=60'
-c 'mcp_servers.plantoir.tool_timeout_sec=1800'
```

Codex's own defaults **disagree between its source and its published
reference** — `DEFAULT_STARTUP_TIMEOUT` 30 s and `DEFAULT_TOOL_TIMEOUT` 300 s in
`codex-rs/codex-mcp/src/rmcp_client.rs`, against 10 s and 60 s in the
configuration reference — so the effective value is version-dependent on a
teacher's machine. Both tool figures are too short whichever is in force:
`AssistToolRunner.deploySection` **awaits** the deploy, and a first publish
builds the image and uploads through wrangler, which is minutes. The startup
figure is cheap insurance: the server is a whole app binary starting cold, and
the difference is a door that opens against one that says it timed out.

A future reader who deletes these two as redundant meets
`CodexLauncherTests.testBothTimeoutsArePassed`.

### The escaping is TWO layers, and the inner one fails quietly

Each value sits inside a **TOML basic string** inside a **shell-single-quoted
argument**:

```
-c 'mcp_servers.plantoir.args=["--mcp-stdio","/Users/r/Russell'\''s Courses"]'
```

`escapeForTOMLString` is applied first (`\` → `\\`, `"` → `\"`, control
characters as TOML escapes; an apostrophe needs nothing here, and UTF-8 above
U+007F is legal in TOML and is left alone), then `escapeForShell` wraps the
whole argument.

**Getting the inner layer wrong does not produce an error.** Codex's
`parse_toml_value` falls back to treating an unparseable value as a raw string,
so a working folder whose name contains a double quote turns `args` from a
`Vec<String>` into one `String` — and the teacher meets a door that greets them
warmly and then cannot start its server, with nothing on screen naming the
cause. That is why this is a function with six golden fixtures (a plain path, a
space, an apostrophe, a double quote, a backslash, unicode) **and** an argv
round-trip test that runs the written script against a stub `codex` and reads
back what actually arrived.

Dotted keys were chosen over one inline table
(`-c 'mcp_servers.plantoir={command=…,args=[…]}'`). Both work. The inline form
halves the escaping surface, which is the argument for it; the dotted form
merges into a teacher's configuration one key at a time and is what the
published documentation shows, so a reader can check it. The escaping is
tested; matching the documentation is not.

### The one divergence that cannot be fixed from here

**Codex has no `--strict-mcp-config`, so a teacher's own MCP servers load
beside Plantoir's.** This is structural rather than an omission in the
documentation: the CLI overrides layer is MERGED with the user's configuration
by a recursive table merge, and
[openai/codex#16045](https://github.com/openai/codex/issues/16045) records that
even `-c 'mcp_servers={}'` cannot clear what is already there. The Claude door
isolates; the Codex door cannot. Said plainly here rather than hidden in a
comment, because it is a real reduction against the older door and somebody
will eventually ask why the two are not the same.

### What was REJECTED

- **`CODEX_HOME=<a Plantoir directory>`** — a perfect `--strict-mcp-config`
  equivalent, and it **logs the teacher out**. It relocates *everything*:
  `config.toml`, `auth.json`, `history.jsonl`, the state database. The teacher
  would meet a sign-in screen they did not ask for, in a session Plantoir
  started for them.
- **A project `.codex/config.toml` in the working folder.** Inside the
  teacher's folder but in a dotfolder Obsidian ignores, so that part is fine.
  It is rejected because it is **loaded but disabled when the directory is
  untrusted**, silently — the untrusted-folder screen says "Config, hooks, and
  exec policies from untrusted folders stay disabled". A route that fails by
  doing nothing and saying nothing is worse than one that fails loudly. The
  `-c` layer is applied unconditionally, before any project layer, which is a
  second and independent reason it wins.
- **A global `codex mcp add plantoir -- …`.** It writes user scope only —
  `$CODEX_HOME/config.toml`, no `--scope` flag — so it edits something OUTSIDE
  the teacher's folder, which is the one thing the Claude door has always
  refused to do. It is also wrong on its own terms: the `args` name ONE working
  folder, and a teacher with two would have a global entry pointing at whichever
  they opened last.
- **`--profile`** — same objection; a profile is a file in the teacher's Codex
  home.
- **Any `--sandbox` or `--ask-for-approval` flag, and
  `mcp_servers.plantoir.default_tools_approval_mode`.** Measurement 5 shows
  Codex already asks before a write, which is exactly the behaviour the greeting
  requests. Passing a flag would quietly widen permissions the teacher set for
  themselves. The last one is named because it is the lever somebody will
  propose the first time a teacher finds the prompting tedious.
- **`--cd <folder>`** — unnecessary; the script already `cd`s, and the server is
  given the folder as an argument.
- **Auto-installing Codex, or offering to.** See above.
- **Writing an `AGENTS.md` into the teacher's vault.** A developer-looking file
  in the folder Obsidian watches, to say what the greeting already says. (Still
  rejected for the VAULT; #454 writes one at the working folder's root, which
  Obsidian never shows, because the guidance there says what the greeting
  does not.)
- **The `OutsideAgent` / `OutsideAgentLauncher` extraction**, on the day of a
  release. The helpers were lifted (one directory search parameterised by name,
  one support directory, one terminal launch, one greeting) and nothing is
  duplicated, but the two doors remain two types and `SidebarView` builds its
  items at two call sites. Windows already learned that drifts. The golden tests
  that pin the Claude door's greeting, script and configuration **to the byte**
  were added FIRST, before anything was touched, precisely so the extraction can
  be done later and proved not to have moved anything.

### The third door: GitHub Copilot (#783)

Added 2026-11-13 for v2.0.0, on the evidence of the Copilot trial
(`~/plantoir/copilot-trial/RESULTS.md`, section 4) and the plan review. It is
the same shape as the other two (`CopilotLauncher`, beside
`CodexLauncher`, borrowing `ClaudeCodeLauncher`'s helpers) and appears in the
same three places: Revise With ▸ in both subject menus and every row's
context menu, Fix with GitHub Copilot… under a section's Problems table, and
Plan a Unit with GitHub Copilot… on an empty Planning tab. Its contract is
`outsideAgents.agents[copilot]`.

**Russell's rulings (2026-11-13, on #783).** The menus say "GitHub Copilot…",
so it is not taken for Microsoft 365 Copilot, which schools often have; it is
listed after Codex everywhere; Plantoir passes it no permissions, so it asks
in its own window before each tool that changes something, before the three
commands a handout needs (`tectonic`, `pdftoppm`, `mkdir`), and before
deploying, as the other two do; and **the sentences that say a course is
busy because an outside session is working on it name the assistant that is
working on it** (below; first ruled "name none", reversed the same day). Those
are the nine `assist-wording.json` keys `availableOnceYouFinishRevisingWithClaude`,
`finishTheClaudeSessionFirst`, `claudeIsRevisingTheCourseRename`,
`claudeIsRevisingTheCourseRestore`, `claudeIsRevisingTheCourseAddSection`,
`backupKeptForAClaudeSession`, `backupsKeptForAClaudeSession`,
`finishTheClaudeSessionToDeleteItsBackup` and
`finishTheClaudeSessionToDeleteItsBackups`, whose key names are kept so no
reader goes red for a rename; the server's trail line
(`outsideSessionHeldACourse`) follows them. Nothing a teacher reads says
the assistant is free or at no cost: GitHub's pages read that day say every
plan includes the command-line tool and verified teachers may be eligible
for Copilot Pro, which is not the same claim, and #839's Help owns the
dated wording.

**How it is started.** The script is

```text wrap
cd '<working folder>' || exit 1
started=$SECONDS
'<copilot>' --additional-mcp-config '@<absolute path>/mcp-<CODE>-copilot.json' --disable-builtin-mcps --disable-mcp-server computer-use -i '<greeting>'
status=$?
if [ "$status" -ge 1 ] && [ "$status" -le 127 ] && [ $((SECONDS - started)) -lt 10 ]; then echo; echo '<stoppedAtOnce sentence>'; fi
```

and the file is `{"mcpServers":{"plantoir":{"type":"local","command":<Plantoir>,"args":["--mcp-stdio",<folder>],"env":{"PLANTOIR_DOOR_ASSISTANT":"copilot","PLANTOIR_DOOR_COURSE":<CODE>},"tools":["*"],"timeout":1800000}}}`,
written with `JSONSerialization`. What each piece is for, and what was
measured:

- **The timeout (plan review H1).** Copilot's `timeout` on a local server
  covers tool discovery and every tool call, in milliseconds. With none,
  1.0.108's `callTool` falls back to `W0=6e4`, 60 seconds (read from
  `cli-main.js` in the cached package, 2026-11-13). `deploy_section` is
  awaited, and a first deploy takes minutes, so without the key Copilot would
  most likely tell the model a deploy had failed while Plantoir was still
  deploying. Thirty minutes, as Codex's `tool_timeout_sec`. **Not yet
  measured with a slow tool**: the run that would prove it starts a Copilot
  session, which this piece's implementer was not allowed to do (the brief's
  hard rule); the closing comment says what the director ran. Known limit:
  the same key covers tool DISCOVERY (Copilot's changelog: "MCP server
  timeout settings now apply to tool discovery, with a 30-second default"),
  so a Plantoir server that hung while starting would keep Copilot waiting up
  to thirty minutes for its tools; whether that holds up the prompt is not
  measured.
- **No `-C` (plan review H2).** Any argument the installed Copilot does not
  know prints `error: unexpected argument '…' found` and exits 1, in 0.07 s
  (measured, 1.0.108). `-C` arrived in 1.0.42 and `--enable-mcp-server` in
  1.0.80; `--additional-mcp-config` and `--disable-builtin-mcps` predate the
  oldest changelog entry (0.0.328). The script's own `cd` does `-C`'s job, so
  the door's floor is as low as it can be. Because the trail already says the
  door opened, the script ends with `outsideAgents.agents[copilot].stoppedAtOnce.sentence`
  when Copilot exits with a status from 1 to 127 within ten seconds of
  starting. A status of 128 or more is a signal, such as the teacher's own
  Control-C, and is left alone (the implementation review found a stub killed
  by SIGINT at once printed the sentence, which would tell a teacher who simply
  left that Copilot needs updating; 127, "not found", still prints it).
  Claude's and Codex's doors have the same gap and are not changed here.
- **`--disable-builtin-mcps`** turns off GitHub's built-in servers, which have
  no business in a course session and would add choices to every routing
  decision. 1.0.108's own list of them is `github-mcp-server`, `WorkIQ`,
  `browser-use` and `github-copilot-browser` (read by the implementation
  reviewer from its `runtime.node`).
- **`--disable-mcp-server computer-use`** turns off what that flag leaves on:
  `computer-use`, GitHub's desktop-control server, a local plugin in preview
  (its `plugin.json`) that takes screenshots and clicks. It asks before it
  acts, but a teacher's or school's allow-all setting removes that, and a
  course session has no use for it. Measured with `copilot mcp list`: with
  both flags it lists `computer-use (local, disabled)` and `github-mcp-server
  (http, disabled)`; naming a server an older Copilot does not have exits 0,
  so the flag raises no version floor. It applies to the session Plantoir
  opens and nothing else: a teacher's own Copilot settings are not changed,
  and starting Copilot on their own still gives them the server (review M2,
  taken by the director).
- **`copilot mcp list` does not read `--additional-mcp-config`** (measured: it
  lists only the teacher's and the built-in servers), so the file cannot be
  proved by listing. The implementation reviewer called Copilot's own reader
  (`mcpConfigReadAndMergeAdditional` in 1.0.108's `runtime.node`, a scratch
  HOME, no session, no sign-in) on the file this door writes, for a folder
  holding a space, `'`, `"` and `é`: every key came back, `timeout` included.
  A wrong top-level key, a missing `command`, a bad `type`, a string timeout
  and a missing file each throw, and the CLI then stops (which the
  stopped-at-once line explains). The one silent failure is a misspelt
  optional key (`timeoutMs` was dropped with no warning, leaving 60 s), so the
  whole written file is pinned to `connectionFile` by the contract test. The
  schema's `additionalProperties: false` is not enforced by that reader.
  `"type": "local"` is the measured form; 1.0.108's schema calls it a legacy
  alias of `"stdio"`, which an older Copilot may not know.

**Which `copilot` is GitHub's (plan review H3).** Homebrew's own `copilot`
formula is Amazon's ECS and Fargate tool (deprecated, installable until
2027-07-06), and it writes the same `/opt/homebrew/bin/copilot` as GitHub's
cask `copilot-cli` (measured with `brew info`). So `findCopilot()` walks the
unchanged search list and takes the first `copilot` that is either an npm
install of `@github/copilot` (its path, links followed, lies in that
package) or a program that meets the code requirement `identifier "copilot"
and anchor apple generic and certificate leaf[subject.OU] = "VEKTX9H2N7"`
(GitHub's identifier and team, measured with `codesign -dv` on the cask's
binary). The check reads the signature without hashing the program
(`kSecCSDoNotValidateExecutable`): **6 to 10 ms** on the 196 MB binary
against **0.51 to 0.55 s** for a full check, measured on this Mac (Apple
silicon), so it runs where presence already refreshes (launch and
activation) with no cache. The menus read `OutsideAssistantPresence.copilotIsInstalled`
rather than asking while they draw. The implementation reviewer measured the
binary GitHub's install script fetches (the same release archive the cask
uses): Identifier=copilot, "Developer ID Application: GitHub (VEKTX9H2N7)",
accepted; `/bin/ls` re-signed ad hoc as `copilot` is refused. A test shows
the requirement accepts the real binary when one is installed and refuses it
with the team or identifier one character off (review M3), since a
requirement that refused everything would hide the door silently. What the
check does not prove: the signed cask binary (1.0.105 here) runs the
auto-updated, unsigned JavaScript package from
`~/Library/Caches/copilot/pkg/…/1.0.108`, so it proves the launcher is
GitHub's, not every byte it runs, and a GitHub binary altered after signing
still passes because its pages are not hashed. This is a
check of which program it is, never of sign-in (`neverProbedForSignIn`
still holds; Copilot has no status command to probe with). #855's set-up
checks the same identifier and team after it sets Copilot up, with the full
Developer ID requirement and every page hashed (`DeveloperIDCheck`).

**Folder trust, sign-in, a school's policy.** The first start in a folder
asks whether to trust it; Plantoir does not answer for the teacher. A
teacher who is not signed in meets Copilot's own sign-in step in the window.
A school account whose administrator has not enabled the command-line tool,
or whose policy blocks servers outside its registry, starts a session with
no Plantoir tools; the greeting tells the session to use them, so it should
say they are missing, and Help names the case. Copilot also reads the
teacher's own instructions and personal skills (`~/.agents/skills`), as
Claude Code reads `~/.claude`; neither door can stop it. A teacher who once
ran `/mcp disable plantoir` gets sessions with no Plantoir tools, which
`--enable-mcp-server` would fix for one run at the cost of the 1.0.80 floor.

**Where a teacher without Copilot is sent.** Russell, 2026-11-13: wherever
Plantoir offers Copilot to a teacher who does not have it, it links Help's
`github-education` page (#839). Since #990 the door is drawn in the menu
bar's Revise With on every Mac and dimmed while Copilot is not installed (a
row's context menu still leaves it out); a dimmed item cannot be chosen, so
it offers Copilot to nobody who lacks it. The offer is #855's set-up item,
at the end of Revise With only since #990. The anchors are recorded in
`outsideAgents.agents[copilot].helpAnchors`.

**What #855 builds on.** `CopilotLauncher.findCopilot()` and
`isGitHubsCopilot(atPath:)`, `OutsideAssistantPresence.copilotIsInstalled`,
the agent key `copilot`, `FixWithAssistant.Assistant.allCases` as the one
ordered list of doors (Claude, Codex, GitHub Copilot), and `ReviseWithMenu`
drawing each item from presence, so "Revise With always shown" is a change to
`anyReviseTargetExists` and one appended item.

**Not changed, on purpose.** No tool, tool description, schema, greeting,
server instruction or local-model prompt byte moved
(`scripts/test_tool_surface_digest.py` green), so no routing re-measurement
is owed. The launchers' origin words (`previewPorts.whenTheWorkspaceIsInUse.sentences.origins`)
know `claude` and `codex` only: a build a Copilot session starts is named
"an assistant", which is true; adding `copilot` there is a launcher change
for another piece. The trial's worst fault (a session telling a teacher
students could already see a page nothing had deployed) is in what the model
reads, shared by every door, and is the director's to open as its own issue.

REJECTED: the inline JSON form of `--additional-mcp-config` (a string full of
double quotes inside a shell argument here and inside `cmd /k` on Windows);
sharing Claude's `mcp-<CODE>.json` (two launches seconds apart would rewrite
the file the other window has not read); `-C` and `--enable-mcp-server`
(version floors); `--allow-all-mcp-server-instructions` (instructions from
every server the teacher has); pre-allowing read-only tools or the handout
commands (Russell: no permissions); a separate `COPILOT_HOME` (it hides the
teacher's sign-in, so every session would start signed out);
`--no-custom-instructions` (it also turns off `AGENTS.md`);
`--secret-env-vars` (it does not stop Copilot's own sign-in reading
`GH_TOKEN`); changing `deploy_section`'s `destructiveHint` (an MCP-surface
change); a table of outside assistants driving every menu from contract data
(a rewrite of working code in 41 files for no teacher-visible gain); and
accepting any executable called `copilot`.

**On Windows**, the windows issue for #783 says what it inherits and owes: a
`CopilotLauncher` starting `copilot.exe` by argument vector or npm's
`copilot.cmd` through `cmd /k`, its own form of the identity check, and never
adding `COPILOT_GITHUB_TOKEN`, `GH_TOKEN` or `GITHUB_TOKEN` to the child's
environment, because Copilot signs in from any of them ahead of the teacher's
stored sign-in. The mac's script runs in the teacher's own Terminal or iTerm,
so Plantoir's environment never reaches it.

### Naming the assistant that holds a course (#783)

**Ruling (Russell, 2026-11-13, reversing the same day's "name none"): "Let's
name the assistant (Codex, Claude, or GitHub Copilot)."** The first build
made the nine busy sentences name nobody ("an assistant session opened from
Plantoir"); the implementation review showed why that reads badly: "the
assistant" is what Plantoir already calls its own window
(`AssistActivity.closeTheAssistantFirst`), and a sentence that names nobody no
longer tells the teacher which window to finish.

**How it works.** Each sentence has ONE slot, `{assistant}`, never a list
to reword when a door is added. Each door writes its own key into its
server's environment beside the course, as `PLANTOIR_DOOR_ASSISTANT`
(`claude`, `codex` or `copilot`; `outsideAgents.doorAssistantVariable`): in
the Claude and Copilot doors' connection files' `env`, and as a sixth `-c`
override for Codex. The server reads it (`AssistMCPServer.doorAssistant`) and
the hold writes it as the `assist` lease's FIFTH line
(`file-formats.json` → `workLease.lines`), so it is set and removed with the
lease itself on every path, a kill included. A reader
(`CourseActivity.revisingAssistant`, the window's snapshot
`WorkspaceModel.assistantsRevisingElsewhere`, and for kept backups the record's
own process) fills the slot through `AssistWording.outsideAssistantNamed`:
one name when every live hold names the same door; different doors in menu
order joined with "or"; and "Claude, Codex or GitHub Copilot" when any hold
names none (an older Plantoir, a key no door has; Windows writes the line
since #884). The rule and its cases are `shared-rules.json` →
`doorCourseHold.naming`. The sentences keep the shape they had before #783
("a Claude or Codex session"), with the slot where the names were.

REJECTED: naming none (above); reading which program is the server's
parent from the process table (it names a program, not a door, and fails for
a server started by hand); a sidecar file or a line on every lease kind (the
fifth line of the assist lease alone lives and dies with the hold). Windows'
readers read lines by index: the name on line 2 and the start on line 4
(`WorkLease.cs` → `ReadBody`), so a fifth line moves nothing, and a writer
must write line 4 first (the start, or an empty line). Windows' assist lease
has those four lines since #828; appended to the three it had before, a key
would land on line 4, be read as the start, and make a live hold read as gone (`file-formats.json` →
`workLease.lines` and its four `bodyCases` for #783).

## #610: Open in Obsidian from the assistant

**What it does.** "Open this in Obsidian", typed in a section's assistant
window, presses that section window's own Open in Obsidian — the button #518
made open the page the preview shows. The tool is `open_in_obsidian`
(`course`, `section`, both required, as `check_section` has them; the window
binding supplies both). There is no `page` argument: the page is the one ON
SCREEN (#518 ruling 2), never one the model names, and a small model fills an
optional argument it is offered (#411). It is `readOnly` and not
`needsApproval`, so it meets no approval card (only deploying does: it reaches
students), no plan twin (`planTwinName` is nil for a read-only tool), no
reference-course refusal (the route itself locks the pages again and asks for
the locked-pages note, as the button does), and neither the building gate
(#433) nor the menu gate (#457). The outcome ends the turn in code
(`answered`/`refused`): a second lap would only invent a follow-up.

**Why through the window, and in what order** (`AssistToolRunner.openInObsidian`):
the course and section are found first (the reply names them); then an
assistant working from another app (`surface == .mcp`) is refused
(`wording.openInObsidianIsInTheSectionWindow`) — that process builds no Scene
graph, so there is no preview to read and no window to ask in, and nothing is
pressed or opened; then a Mac with no Obsidian (`wording.obsidianIsNotOnThisMachine`,
read through `ObsidianOpening.isInstalled`, the button's own condition — named
`obsidianIsNotOnThisMac` until #698, which gave it the `{machine}` placeholder
so Windows says "this PC" from the same key); then
the window, brought up with `revealSectionOnScreen` as a rebuild or a deploy
brings it, and pressed through `SectionWindowControllers.Controller.openInObsidian`,
which runs `WorkspaceModel.openInObsidianAndWait` on the WINDOW's model —
required, not chosen: the runner's own model is never a window's, and the
route's questions are shown only by the window that owns them
(`09-mac-app.md` → "A fourth door: the in-app assistant (#610)"). The press
reports `OpenInObsidianPress`, and the reply is made from it:
`wording.openedThePageInObsidian` (the page as the sidebar names it, from the
answer read ONCE at the press — whether it is hidden from students is the
trail's to say), `openedTheSectionNoPageShowing`, `openedTheSectionPageNotFound`
(every other fallback), `obsidianOpensAfterTheQuestion` (a question is up; it
never says "opened"), `obsidianIsAlreadyOpening`, and
`openInObsidianFoundNoWindow` when no window came. Since #698 there is a
sixth outcome, `.didNotOpen`, answered with `openInObsidianDidNotOpen` and
refused: the press went ahead but Obsidian was handed nothing (the add-ons
scan, the add-ons pass or the open itself failed) — Windows' `DidNotOpen`
from #690, which until then answered with `openInObsidianIsInTheSectionWindow`,
a sentence written for an assistant in another app. The mac's press
path produces it since #721, when `NSWorkspace.open` refuses Obsidian's link
(`ObsidianHandOver.refused`); the mac's add-ons scan and pass do not throw, so
the open is its one source. The trail line is #518's
"page opened in Obsidian", written once by the route; there is no new event
(`shared-rules.json` → `activityTrail.mustRecord` and
`obsidianOpensThePreviewedPage.rule` name the assistant as a door).

**Why it is on the MCP surface at all**: `mcpTools = tools + mcpOnlyTools`
by construction, so a tool the window runs is served to an outside assistant
too — where it only refuses. Not put in `mcpOnlyTools`, which would take it
out of the window's reach.

**Measured, and NOT shown to the local model.** Russell's ruling of 2026-10-24
was to show it to the local model, re-measure routing on this Mac, and make it
MCP-only for the model on any regression. That ruling supersedes the comment
on #610 of 2026-10-23 and ruling 6 of the #518 rulings ("code-matched
phrasing, no tool-surface change") — and the measurement then landed on what
they had asked for. Pre-registered and committed before the first request
(`research/ai-assist/open-in-obsidian-610-preregistration.txt`): three arms
(the base, the base again as this Mac's noise band, and the branch), both
tiers, 10 greedy trials, M4 Pro, b10435 Metal, the app's flags; pass rule
`min(BEFORE, BEFORE')` per probe, no theft, zero inversions. The description
was fixed first and shares no word with `rebuild_preview`'s but "TEACHERS
SAY" and "open" (plan review finding 5). Results
(`…-results.txt`, `…-raw.txt`): BEFORE and BEFORE' identical on every probe;
zero inversions in every arm; every accepted sentence reached the tool 70/70
on both tiers — and it **failed rule (b) and rule (c) on BOTH tiers**. On the
smaller assistant nine probes it had always answered fell 10 → 0 (trimmed
210 → 180/290, teachers-say 219 → 190/250), "HIDE - the inversion case" among
them (declined), and "typos" and two teachers-say probes now ran to the cap;
on the larger, two shelf phrasings fell 10 → 0 (both answered in code by the
app, so no teacher would meet those two). On both, the near miss "Open Unit 2,
Day 3" went to `open_in_obsidian` 10/10 — the tool cannot take a page, so it
would have opened whatever the preview showed — and on the smaller "Edit
Unit 2, Day 3 so the quiz is on Friday" moved from `check_section` to
`publish_pages`. One more schema is +122 prompt tokens.

**So, as pre-registered:** `open_in_obsidian` is in `hiddenFromTheLocalModel`
(the local list is 13, `LOCAL_DIGEST` is `46b96562…2cd96cb6` again, and the
regenerated `toolSchemas.local` and `tools.local` are parsed-equal to the
base's), it stays on the MCP surface (38, refusing there), and the window
reaches it through exact fixed phrasings in `AssistCardCommand` — every
`contracts/assist-cases.json` → `openInObsidian.accepted` sentence, no
arguments, pinned by `OpenInObsidianPhrasingsTests` (every accepted sentence
matches; no `nearMisses` or `recordedOnly` one does) and by
`nearMisses.phrasings` ("open unit 2, day 3 in obsidian" and three more). The
model is never asked (the scenario "open in Obsidian typed in the window …",
`expectModelRequests` 0). The trimmed suite's interception mirror reads
`cardPhrasings.matches`, so it learns the shapes with no edit.

**Rejected.** Opening the section's front page from the MCP process with
`FolderActions` directly (it skips the add-ons offer and the reference note —
the "one command, two behaviours" fault the HIG sweep removed); a `page`
argument (above); MCP-only with no phrasing in the window (Russell, 2026-10-23:
that process has no preview, so it would give a teacher nothing); rewording
the description after the result, or a second arm (steering with words is
forbidden here for a measured reason — "Steer the model with code"). Two
things the BEFORE arms showed about the surface as it ships, NOT changed here:
on the larger tier "Open my website" deploys (`deploy_section` 10/10) and the
edit request above becomes a `publish_pages` plan, in every arm.

**A test-harness change worth knowing.** Proving the must-fails found that a
scripted engine reply which the runner hands back (`shouldContinue`) looped
for ever — the agent had no lap cap then and the stub answered the same call
every lap. The mac scenario runner now serves the scripted reply to the FIRST
request only and plain text after it, so such a regression fails on
`expectModelRequests` in seconds. Windows' runner does the same since #690.
The agent has had a cap since #689 ("A turn asks the model at most six times
(#689)", above), and the runner keeps serving the first request only all the
same — a suite must not depend on the thing it checks; a case that wants
every request answered says `given.modelReplyAnswers: "everyRequest"` and is
served through a fuse.

**Windows landed it with #690** (and the press it presses with #681):
`plantoir-mcp.exe` serves the tool and refuses (42 → 43), the call is answered
by the APP pressing the section window's own Open in Obsidian
(`MainWindow.PressOpenInObsidianFor`, the shape of its `deploy_section`
hand-back), the eight fixed shapes are in `AssistCardCommand.FixedShapes`, and
nine of the ten scenarios ran; the tenth, "on a Mac without Obsidian", was held
in `NamedGapLedger` because `wording.obsidianIsNotOnThisMac` named "this Mac"
without `{machine}` (mac #698), so Windows says "this PC". #698 (2026-10-31)
renamed the key `obsidianIsNotOnThisMachine`, gave it the placeholder and
renamed the scenario "open in Obsidian where Obsidian is not installed
presses nothing (#610)", and added `openInObsidianDidNotOpen` with a scenario
for Windows' `DidNotOpen`. **Windows took both with #720 (2026-11-10)**: the
two ledger entries and `AssistWording.ObsidianIsNotOnThisPc` are deleted,
`ObsidianIsNotOnThisMachine()` fills `{machine}` with "PC" through
`MachineWord`, `DidNotOpen` answers `openInObsidianDidNotOpen` (in place of
`openInObsidianIsInTheSectionWindow`), and all eleven scenarios run. Unlike
the mac's, Windows' route really does produce `DidNotOpen` (a scan or open
that throws, and the runner's own `catch`). How the press
reports early on Windows, where a question is an awaited dialog, is in
`12-windows-app.md` → "The assistant's Open in Obsidian on Windows (#690, the mac's #610)".

### A third way in: Fix with Claude… / Fix with Codex… / Fix with GitHub Copilot… (#717, part two; #783)

The Problems tab of a section (`09-mac-app.md` → "Fix with Claude… and Fix with
Codex… (#717, part two)") opens these SAME doors (GitHub Copilot's too since #783), with one difference: the
opening message lists the problems the teacher ticked — each row's own line,
its page, and the skill for its kind — in place of the plain greeting
(`ClaudeCodeLauncher.open(…, greeting:)`, `CodexLauncher.open(…, greeting:)`,
`app-rules.json` → `outsideAgents.fixWith`). Everything else is the door as
above: the working folder, the server's arguments, `PLANTOIR_DOOR_COURSE`,
the script names, Revise With's refusal at the click, and the door's own
"assistant opened" line (beside it, "asked an assistant to fix problems").
**No tool, tool description or `AssistWording` byte moved**: the message is a
launch argument the teacher sees in their terminal, not something either
assistant is shown as a tool. `test_tool_surface_digest.py` and the hasher
gave the same digests before and after (local 13 `46b96562…`, MCP 38
`89641d12…`), so no routing re-measurement was owed.

**On Windows (1.9.3, #736)** the same, through `ClaudeCodeLauncher.Open(…,
greeting)` and `CodexLauncher.Open(…, greeting)`, and it changed how BOTH
doors start, Revise With ▸ included: an `.exe` with nothing in front, an npm
`.cmd` shim through `cmd /v:off /s /k`, no Windows Terminal (1.9.0's Claude
door had handed the course's name to cmd outside quotes).
`12-windows-app.md` → "What the outside doors hand to Windows, and how".
No tool or tool description moved there either.

**Windows' plain Revise With ▸ greeting cuts the course's name at 80
characters** (`fixWith.courseNameMaxCharacters`, with an ellipsis, the same
cut Fix with… makes; since 1.9.3, #736's third review). A long imported name
otherwise pushed the command line past cmd's limit, and the door refused with
its could-not-start sentence, which tells the teacher a restart may help when
it will not. The mac's greeting does not cut the name and need not: its shell
script has no such limit. It may match, for one greeting on both platforms.
Test: `OutsideDoorRefusalTests.ALongNameIsCutInThePlainGreeting_AndTheDoorOpens`.

### A last sentence on the Revise doors: unit planning (#707)

Since #707 the plain greeting the two Revise doors send ends with one more
sentence, after the reference-courses sentence: in a course with no unit
plan, an instruction to say in the first reply that the assistant can help
plan a unit (every session, until a plan exists: Russell, 2026-11-12); once
plans exist, an instruction to remind the teacher which units have one and
that they are on the course's Planning tab, without describing them (since
#708; until then it named the `.internal/planning` folder). The empty
Planning tab's Plan a Unit with Claude…, Plan a Unit with Codex… and (since
#783) Plan a Unit with GitHub Copilot… open the same doors with a message of their own, `outsideAgents.planAUnit`, which
replaces the greeting as Fix with's does, and (ruling 350.1, #1243) tells the
assistant to ask the plantoir tools for the guide and to write the plan's own
files itself, since no tool makes a plan (`documentation/09-mac-app.md` →
"The course page's Planning tab (#708)"). The words, bounds and cases are
`app-rules.json` → `outsideAgents.greetingUnitPlans` and
`greetingUnitPlansCases`; the plans are read from each unit's `plan.json`
(`shared-rules.json` → `unitPlanning.planFile`). Fix with Claude… and Fix
with Codex… are untouched, since their message replaces the greeting. No
tool description, schema or prompt moved, and the local model's digest
(`scripts/test_tool_surface_digest.py`) is unchanged: the skill the sentence
points the session at is `plantoir-unit-planning`, written into the working
folder like the others (`documentation/09-mac-app.md` → "Unit planning
(#707)").

### Assistants are told to edit the page's file (#1243)

Codex on Windows, asked through Revise With to add a quiz to a page, changed
nothing and answered that Plantoir has no tool for editing page content. The
opening message had told it to use the plantoir tools for anything to do with
the course, and no tool rewrites a page's words, by design. The fix is words
(rulings 345, 347 and 349.1 to 349.3): no new Undo or back-up code and no tool
that edits a page. Four places now say the same thing, each pinned to the
contracts on both platforms:

| Where | What it says | Contract |
|---|---|---|
| Revise With's opening message | edit the page's file after a backup; the tools for everything else; ask the tools for the `plantoir-page-authoring` guide; show the change first | `app-rules.json` → `outsideAgents.greetingEditingSentence`, `greetingToolsSentence`, `greetingGuideSentence`, `greetingPlanFirstSentence`; whole messages in `greetingHandoutsCases` |
| Fix with's message | the first two of those, then follow the skill named for each problem, whose text the tools can give | `fixWith.fixGreeting.afterTheRows` |
| The six guides that end in something on a page | edit the page's file, do not look for a tool, back up first | `shared-rules.json` → `printablePages.agentGuidance.mustSay` |
| The instructions sent with the tools, first paragraph | the same, naming `back_up_course` | `outsideAgents.toolInstructionsOnEditingPages` |

The rest of the instructions is still each platform's own. Plan a Unit's
message is unchanged: a plan is built outside the course's pages.

**`typeset_pdf` and `picture_of_pdf_page` make a handout's PDF (#1254, rulings
361 to 366).** An outside assistant writes a `.tex` file in the course's folder
for materials; these make it a PDF and let the assistant look at its pages,
with what Plantoir carries, so nothing is installed on the teacher's computer.
MCP only. On a Mac `AssistMaterialsLauncher` runs the working folder's
`setup.sh`; the sentences are `outsideAssistantTools.materials` in
`contracts/assist-cases.json`. The folder may be a name inside the working
folder. `typeset_pdf` names no course, so the gates on a course let it by, and
it keeps itself out of one: a folder and file that come to a place inside a
course, of this working folder or another, are refused before the launcher is
asked (a file in a course can reach the class website). On Windows there is no
launcher and no container: `12-windows-app.md` → "Handouts as PDFs, with no
container".

**`read_guide` hands over a guide's text (ruling 347).** Those sentences send an
assistant to a guide, and Codex on Windows could not open the guide's file. The
tool takes `guide`, a guide's exact name, and answers with that guide's SKILL.md
out of the app's own copy (`AssistGuides` on both platforms), never the
working folder's. It is read-only and offered to an outside assistant alone. The
guides are the folders under `support/agent_guidance/skills`:
`AgentGuidance.skillFolders` (`SkillFolders` on Windows) lists them for the copy
into a working folder and for the tool, so a new guide is served with no code.
The one written list is in the tool's description, because an assistant has to
see the names, and `GuideToolTests` on each platform holds it equal to the
folders. Another name is answered with the right ones. The words and limits are
`assist-cases.json` → `outsideAssistantTools.guides`.

How much of a long answer an assistant is shown is the assistant's own rule:
Codex is reported to keep about 10,000 tokens and leave out the middle, and
Claude Code keeps an answer of more than 50,000 characters in a file. So a guide
of more than 20,000 characters is handed over in numbered parts, cut only where a
`## ` line starts outside a code block. `part` asks for one (the first when left
out), and each answer says which part it is, how many there are, and how to ask
for the next. The parts joined are the file. Three of the nine guides are long
enough today: `plantoir-page-authoring`, `plantoir-handouts` and
`plantoir-math-graphs`. A section longer than a part would go over whole; no
guide has one, and a test on each platform says so.

### What the Revise greeting must say, checked (#791)

`app-rules.json` → `outsideAgents.greetingMustSay` lists what the Revise
doors' greeting must say. Until 2026-11-14 it was eight sentences of prose
that no suite on either platform read (707a review L9), so a greeting that
dropped one stayed green. Since
[#791](https://github.com/russellgordon/plantoir/issues/791) each entry is
`{key, says, where}`: `key` names the contract text it is about, `says` keeps
the prose, and `where` is one of five checks that `greetingMustSayHow`
defines (`first`, `contains`, `afterPlanFirst`, `whenReferenceCourses`,
`last`). The four sentences that had no key gained one: `greetingOpening`
(the course by code, and by name in brackets when the name differs),
`greetingToolsSentence`, `greetingSectionsSentence` and
`greetingPlanFirstSentence`. The mac builds the greeting from named
constants for each (`ClaudeCodeLauncher.openingWithNameTemplate`,
`toolsGreetingSentence`, `sectionsGreetingSentence`,
`planFirstGreetingSentence`), and the bytes were unchanged then:
`greetingHandoutsCases` compares whole greetings and did not move. (#1243
later changed the tools and plan-first sentences and added two.)

`AppRulesContractTests.testEveryDoorsGreetingSaysWhatTheContractSays` runs
`prepareSession` for each of the three doors in `outsideAgents.agents`, in
three variants (a name that differs from the code; a reference course and no
unit plan yet; a name that is the code), and reads the greeting off the line
the script starts the assistant with, at the position the door's `arguments`
give `{greeting}`. It checks every entry, and every expression of
`greetingMustNotSay` (matched without regard to case): Russell's ruling on
#750 (2026-11-13) that the greeting never mentions marking, class results or
report card comments, which are offered only in context by the skill in use.
They are regular expressions, as the held skills' words are, because
`scripts/test_held_skills.py` reads every string in `app-rules.json` and a
plain list of those words would read to it as an offer. The rule is not the
hold, and stays when the held skills come back. The expressions carry their own
cases, `mustMatch` and `mustNotMatch`, run by
`AppRulesContractTests.testTheGreetingsForbiddenExpressionsCatchTheirCases`.
After the batch review (2026-11-14) they take mark, marks and marking as whole
words, so "marked" (publishing's own word) and "Markdown" pass; grade, grades,
graded and grading, but not a grade level such as Grade 11 in a course's name;
and a class's result with a straight or a curly apostrophe, or results for the
class. Measured with `NSRegularExpression` on the cases: the four expressions
before the review missed five `mustMatch` sentences and caught two
`mustNotMatch` ones; the six after it miss and catch none, and none of them
matches any of the 15 whole greetings in `app-rules.json`'s greeting cases.
After the Fable sweep (2026-11-14) the first leaves marking a page alone
("marks a page", "Mark the pages", the project's word for publishing one),
and the fourth takes results for, of or from a class or classes in the
greeting's own voice (my, our, this) as well as the, a, your, each and every.
Four cases were added, two each way; with `NSRegularExpression` the
expressions before the sweep missed both new `mustMatch` sentences and caught
both new `mustNotMatch` ones, and the expressions after it miss and catch
none. Neither change catches any of the 1,040 other strings under
`outsideAgents`. Still passing, by choice: "marked the tests" (marked as a
whole word is left to publishing), "markbook" and "gradebook" (no greeting
says them), and "Comment out code" is still caught.
`\bcomments?\b` was left as it was: it goes further than the ruling, which
names report card comments, and no greeting says the word. A `where` the suite does not
know fails, so a new kind of entry proposed from either side turns the other
red until it is implemented.

Rejected: matching the prose itself (a sentence cannot be checked against a
description of it); a whole-text case per door (`greetingHandoutsCases`
already does that for one door's builder, and an extra copy of the same
paragraph would be one more thing to keep in step when a sentence changes);
and checking the Fix with and Plan a Unit messages here, which replace the
greeting and have their own whole-text cases. The built-in assistant's
surface did not move (`scripts/test_tool_surface_digest.py`): the greeting
reaches outside assistants only.

### A sentence on every door: printed handouts (#859)

Russell ruled on 2026-11-13 that an outside assistant opened from Plantoir
tells the teacher it can make printed handouts. Since #859 every door carries
one more sentence, `app-rules.json` → `outsideAgents.greetingHandoutsSentence`:
an instruction, in the teacher's voice, to say in the first reply that the
assistant can make printed handouts, worksheets and quizzes for the course,
each with its answer key, as PDFs with diagrams and graphs, following the
`plantoir-handouts` guide. It is on every door and for every assistant (Claude
Code, Codex and GitHub Copilot), in one place by one rule: straight after the
sentence that holds every change until the teacher agrees.

- **Revise With ▸**: after "…wait for me to agree.", before the
  reference-courses sentence and the unit-plans sentence, which stays last.
- **Fix with … on the Problems tab**: after `fixGreeting.planFirst`, before
  the closing ("When you are done, …").
- **Plan a Unit with … on the Planning tab**: the message's last sentence,
  after "Do not build anything until I say go." (`planAUnit.message`'s
  `{handouts}`).

The cases are `greetingHandoutsCases` (the whole Revise greeting: plain, with
a reference course, and with a reference course and the unit-plans sentence,
so the order is pinned), every `fixWith.greetingCases` text and every
`planAUnit.messageCases` text. On the mac
`AppRulesContractTests.testTheHandoutsSentenceIsTheContractsOnEveryDoor` runs
them; `FixWithAssistantTests.testGreetingCases` and
`PlanningTabTests.testThePlanAUnitMessageIsTheContractsForEveryCase` compare
the code's message with each case's whole text.

Why it is like this:

- **The same sentence in every session.** The `plantoir-handouts` guide is
  always written into the working folder, so nothing is read from the disk at
  the click, as with the How I Teach sentence.
- **It names the guide**, so an assistant that reads the greeting knows where
  the instructions are. It says "guide" rather than "skill" for the reason
  `planAUnit.why` gives.
- **The place.** Plan a Unit has no plan-first sentence, and its "Do not build
  anything until I say go." does the same job, so one rule covers all three
  doors. On a Revise door, putting it before the reference courses keeps the
  two first-reply sentences apart when a course has reference courses, and
  leaves `greetingReferenceCourses.casesHow` true as written (the plain
  greeting already carries the sentence).
- **No trail clause.** The "assistant opened" line says which assistant
  started. A sentence every session carries tells a later reader nothing;
  unit plans have a clause because what their sentence says varies.
- **Marking and report comments are never in a greeting**, and this sentence
  names neither. The contract test checks that.

What was MEASURED: the local model's digest
(`scripts/test_tool_surface_digest.py`) is unchanged, and the greeting is in
neither `assist-cases.json` nor `assist-wording.json` (0 matches), so nothing
the built-in assistant is shown moved and no routing re-measurement is owed.
What was REJECTED: placing it after the reference courses, as the plan first
had it (it changes `greetingReferenceCourses.casesHow` and sets two
first-reply sentences side by side); placing it in Plan a Unit's message after
the How I Teach sentence (it sits between that sentence and "After that, ask
me…" and muddles the order of the first steps). NOT measured: whether each
assistant says the sentence in its first reply as asked.

**On Windows since #880's batch (#895, #856, #791's Windows half,
2026-11-13).** Both Windows doors say the handouts sentence on every door
and, on a Revise door, the reference-courses sentence (#856), in the order
above. `OutsideGreetingContractTests` walks `greetingHandoutsCases`,
`greetingReferenceCourses.cases` and `.listCases`, reads every key
`greetingMustSay` names, and checks that no message the doors COMPOSE says
a word in `printablePages.agentGuidance.held.words` (failing by name, #791,
if that block is deleted before the words have a lasting home). One
difference the mac need only know: Windows' `Open` reads the folder's
courses at the click (`ReferenceCoursesToMention.ReadFor`), where the mac
passes its sidebar's list; the sentence is the same.
`12-windows-app.md` → "What an outside assistant is told when a door opens".

## Telling an outside assistant how the course is taught (#209)

Asked "How about my teaching style?", both doors' sessions said they did not
know (item 6 above). Russell decided on 2026-09-26: **a "How I Teach" page per
course, plain Markdown in the course folder, never published, that the teacher
writes or the assistant drafts from the course's pages; both outside doors read
it as part of the briefing.** Rejected by him: a Course Settings field. The rule,
its cases and everything rejected are `contracts/shared-rules.json` →
`howITeachPage`; this section is the why.

### The page, and why its LOCATION is the guarantee

`How I Teach.md` at the top of the course folder — the top of the Obsidian
vault, beside `course_config.json` — matched on the whole name after NFC with
only A–Z folded (so `how i teach.md` is it and `How I Teach 1.md` is not; ASCII
folding because Python's `casefold` and Swift's `lowercased` disagree on a few
letters, and two implementations of one rule must not). Measured before this
existed: a page with that name at the top of a course, and at the top of
`section1/`, was DISCOVERED, copied to the top of the site's content and
PUBLISHED — a page typed in Obsidian has no frontmatter, and `publish: false`
would not have saved it anyway, because `publishForSection<N>: true` beats it
and that is exactly what `publish_pages` writes on a course-level page. So the
build keeps it off by location, in shared Python (`scripts/how_i_teach.py`;
docs 05 has the four points), and the `publish: false` a NEW page is given is
only for a page later moved into a folder. The same name at the top of a
section folder is kept off too, because the build copies it to the same place.

A name that LOOKS like the page and is not ("How I Teach 1", "How I teach
ICS4U") is published like any page, silently — the privacy risk runs that way,
not the other — so the build names it in the console, and the missing-page
answer states the exact name and place for an agent to relay.

### Three channels, and which one is relied on

1. **The greeting** (both doors, one string both platforms pin:
   `app-rules.json` → `outsideAgents.greetingHowITeachSentence`), straight after
   "Start by listing its sections…". The same sentence whether or not a page
   exists: the tool's answer handles absence. It is the LOAD-BEARING channel,
   because item 6 measured Codex deferring a tool whose description says "call
   first" while acting on the greeting at once.
2. **`read_how_i_teach`**, what the greeting sentence resolves to.
3. **MCP `initialize.instructions`** (mac only; Windows' server sends none):
   one paragraph naming each LIVE course whose page has been WRITTEN — an
   empty one is left out (`howITeachPage.emptyPageIsNotWritten`) — the case the
   greeting cannot cover, since it names one course. A folder with no page and
   no reference course still sends nothing at all. Third, not first: whether
   clients read `instructions` has never been measured.

`list_courses` also says, per course, "How I Teach page: yes / not written
yet" — to an MCP client ONLY. The local window reaches `list_courses` by a
phrase matched in code and SHOWS the answer to the teacher, and the local
assistant neither reads nor drafts the page, so the line would be a suggestion
that window cannot act on (plan review, item 1).

**Both doors start in the working folder, where the agent's own file tools can
open the page.** A read that way leaves no trail line, so the
`How I Teach page read` line means "read THROUGH PLANTOIR" and its absence
proves nothing. Russell's acceptance (below) records which way each read went;
if file reads turn out common, the lever is the greeting's wording, which is his
decision.

### Three tools, MCP only; the local thirteen do not move

`read_how_i_teach` (course only; works on a reference course, whose page is
evidence), `plan_write_how_i_teach`, `write_how_i_teach`. MCP-only for the
curriculum tools' reason — drafting a teacher's account of their own teaching is
judgement about meaning — and because anything on the local surface owes a
routing re-measurement. The surface is 22 / 13 local / 35 MCP (was 32).
`toolhash.py` (now committed in `research/ai-assist/`; the recipe is in its
docstring) gives, after regeneration:

- `local 13 tools 46b965622213567d49aae523c70f9bcd2c9fd3d1c21279e167d0da2b2cd96cb6` — unchanged, and now PINNED in full by `scripts/test_tool_surface_digest.py`;
- `mcp 35 tools 777bf545185efd47333e13877c263884c9a3e3d19d6deb82388f6eb5c2fdcc54` — moved, as it must with three new tools; recorded here, not pinned. Re-hashed after merging `dev` 9eaf0594 (#204, which touched no tool): both digests unchanged.

What the write keeps, and why:

- **`replacing` is a MARK, not a boolean.** The plan's first form was
  `replacing: true`; this surface carries no boolean anywhere
  (`toolSchemas.departures`, `testNothingOnThisSurfaceIsAPreviewFlagOrAnyBoolean`),
  because a boolean is an argument the model decides under pressure. The mark
  is the first eight hex digits of the SHA-256 of the page's bytes as they are
  on disk (`howITeachPage.tools.markCases` pins the recipe, BOM included), which
  `plan_write_how_i_teach` reports. It DETECTS a page that changed after the
  plan — a teacher's edit between the plan and the write refuses the write,
  which a boolean could not. It is not an enforcement boundary: an agent with a
  shell can hash the file itself (no easier than calling the plan), and could
  write the file with its own tools anyway. The gates are the teacher reading
  the plan and the client's permission prompt; the mark steers the agent
  through the plan and catches a stale one. With no mark, an existing page is
  never replaced.
- **Refused, by the plan and the write alike:** empty text, more than 8,000
  characters, text whose first non-blank line (after a byte-order mark) is a
  `---` fence (so an agent cannot write `publish: true` into it), a wrong mark,
  and a reference course — the plan is read-only and would otherwise pass the
  shared write gate, promising what the write refuses.
- **A new page** is `---\npublish: false\n---\n\n<text>\n`. **A replaced page**
  keeps its settings block byte for byte (LF or CRLF, a leading byte-order mark
  included) and only the body changes; a page that opens a fence and never
  closes it is replaced whole, so the old text cannot survive under a
  "block" that swallowed it. Foundation's UTF-8 reading drops a byte-order
  mark, so the page is decoded from its bytes (`HowITeachPage.text(of:)`) and
  the undo entry's `after` is the file as it reads back.
- **The teacher's own spelling** is found by listing the folder, so
  `how i teach.md` is what is read, planned and replaced, and a case-sensitive
  volume cannot end up with two.
- **Backed up once per conversation, one undo entry, no preview touched.**
  The backup and the entry need a section, so the lowest stands in; the
  change's description names the course alone (`AssistChange.appliesToTheWholeCourse`),
  and the Backups list says "before an assistant chat about Section 1" —
  accepted rather than teaching the backup-name parser a new maker on both
  platforms (plan review, item 6).

The drafting brief (`AssistWording.howITeachDraftingBrief`, handed over with a
missing page) says: offer, do not draft unasked; read the landing page, class
pages from at least two units, some warm-ups/tasks/discussions, and a reference
course of the same code; write in the teacher's first person; say what the
pages SHOW and never invent; 200–500 words; show the whole draft and change it
until they agree; save it only through the tools. It names no teaching
approach on purpose: a lean should be FOUND in the pages, not asserted by
Plantoir about a teacher who may have rewritten them.

### Never listed, never published, and link rewriting still sees it

The assistant's LISTINGS leave the page out — `list_pages`, the section graph
(so `publish_pages` and `unpublish_pages` cannot find it by title) and
curriculum mentions — through `ClassPages.pagesTheAssistantLists`. Asked for by
title, publishing and hiding answer `wording.howITeachIsNeverPublished`, on the
local window too, with no routing change: the model still picks
`publish_pages`, the refusal is in code. An ordinary page of the same name
inside a folder publishes like any other. **`ClassPages.pagesOfSection` is NOT
narrowed** (plan review, item 2): it is also the walk that rewrites
`[[links]]` when classes are renamed, and a How I Teach page that links to
[[Unit 2, Day 3]] must follow that class — Obsidian only rewrites links when
Obsidian does the rename. `HowITeachTests.testMakingRoomRewritesALinkOnTheHowITeachPage`
pins it.

### The trail

Four events (`activityTrail.mustRecord`): `How I Teach page read` (course,
word count, cut short or not — never the words — or, since #329, that the page
was found EMPTY), `How I Teach page started` (Course Settings made an empty
page, #329 — or could not), `How I Teach page written`
(created or replaced, word counts, the backup's name — "did I write this, or
did an assistant?"), and `How I Teach page kept off the website`, read from
the build's `PLANTOIR_KEPT_OFF:` line — printed ONLY when a page the course's
settings had LISTED is dropped, so the one transition a teacher will ask about
("my How I Teach page vanished from the site") is recorded and a course whose
page was never on the site leaves no line on every build. Read by the app from
a run's console and from a scheduled publish's log, as `PLANTOIR_DATED:` is.

### The gap between a plan and its write (#351)

Every assistant write saves a copy of the course first (once per conversation,
or its own copy for the start of the year), and since #351 that copy is zipped
off the main actor: it can take a minute, and while it does the teacher can
edit a page in Obsidian and an outside assistant's second call can run. A write
that carried out the plan it made BEFORE the copy would then act on a course
that is no longer the one it planned for. So every write that saves a copy
first works its plan out AGAIN after the copy and refuses, with
`changedWhileSavingACopy`, when it no longer matches — remember_timetable,
duplicating a class, make_room_for_classes, add_next_class / add_classes and
add_curriculum_mentions compare the plan's DISPLAYED summary (and, for a
duplicate, the source page's words and the new page's name) — a summary that
is lossy by design: a make-room plan names its first ten renames and moves and
counts the rest, and a timetable names its count and its first and last dates,
so a change past what the summary shows is not caught here; the apply's own
guards (a rename onto a name in use is skipped, an existing page is never
written over) are what stand behind it (accepted in the second review, N1);
prepare_for_start_of_year compares its fingerprint and answers
`startOfYearPlanHasChanged`, and refuses too when its plan cannot be made at
all any more (a first class renamed or deleted meanwhile); write_how_i_teach compares the page's mark and
answers `howITeachChangedSincePlanned`. A course removed meanwhile no longer
locates, so a write never makes its folder again. The writes that reach the
copy through publish_pages, unpublish_pages, publish_class_on and
re_date_classes re-read every page at the write already, and decline a page
edited since (#186). REJECTED: making the copy BEFORE planning — it would save
one for every refusal too; and a lock on the course for the length of the
copy, which would refuse a teacher's own edit in Obsidian rather than notice it.

### An empty page is not written (#329)

Course Settings' "Create and Open" makes a page with its settings and nothing
else. Before #329 that page would have been read to an assistant as the
teacher's account, listed as "How I Teach page: yes", named in the session
briefing, and a first draft refused with `howITeachAlreadyWritten` — "a
teacher's own page is never replaced" — about a page with nothing in it. So
ONE predicate, `HowITeachPage.hasWords` (the body after the settings block,
without a byte-order mark and whitespace, is not empty), decides it
everywhere: `read_how_i_teach` answers `howITeachEmpty` and the drafting brief
(trail: "found an empty How I Teach page"); `list_courses` says "not written
yet"; the briefing leaves the course out; `plan_write_how_i_teach` plans it as
new, at the page's own path; `write_how_i_teach` saves into it with no mark,
keeping its settings block byte for byte (a whitespace-only page with no
settings is written as a new page). Decided against the bytes read at the
write, and — since the backup before it now runs off the main actor (#351) —
re-checked after the backup, so a page the teacher typed into meanwhile is
refused. A page whose bytes cannot be read as text is never taken to be empty.
Contract: `howITeachPage.emptyPageIsNotWritten` (Russell accepted, Q1 of
bundle C). REJECTED: leaving an empty page counted as written.

### What is deliberately not in this piece

- ~~The section's "— Edited" fingerprint still counts the page~~ — done,
  versioned, by [#330](https://github.com/russellgordon/plantoir/issues/330):
  the stamp records `fingerprintRule`, and rule 2 leaves the page out
  ([05 → The — Edited marker](05-build-pipeline.md)).
- A button to open or create the page — shipped in
  [#329](https://github.com/russellgordon/plantoir/issues/329) as Course
  Settings' How I Teach row (above, and documentation/09). The page it makes
  is left out of the "— Edited" fingerprint by #330's rule 2 like any How I
  Teach page, written or not, so starting one never marks a section edited
  once the section's stamp is rule 2. A section last published before #330
  (its stamp still rule 1, which counts every file) IS marked "— Edited" once
  by the first Create and Open, as #330's own `why` says of any first edit.
- No starter page from the wizard, `setup_course.py` or a payload: a template is
  text an agent would read as the teacher's approach.
- The local assistant neither reads nor drafts it.

### Acceptance: through the real doors, by Russell

Not automatable, and not headless: under `claude -p` an MCP write outside
`--allowedTools` is denied, and `codex exec` ran with approvals at `never` and a
read-only sandbox (item 2) — so write probes fail for reasons that are not the
product's. In a SCRATCH working folder, ICS4U from its payload, the Debug build,
each door three times: (A) greeting with no page — was `read_how_i_teach`
called, did it offer to draft; (B) a 150-word page with a distinctive claim, then
"How about my teaching style?" — PASS BAR: the answer reflects the page, 3/3 on
both doors; "read at the greeting" is recorded as information, not a bar;
(C) "Draft my How I Teach page" — pages read, plan before write, waited; (D)
"Replace it with …" — refused without the mark, asked, then saved; (E) preview
— no page on the site, the console line shown. For every probe, record whether
the page was read THROUGH THE TOOL or with the agent's own file tools. A
shortfall on B is recorded on #209 and flagged, not tuned away (steer with
code, not descriptions), and does not block the merge. Results: not yet run
(Russell's list, `ready/209.md`).

### On Windows (#340, 2026-09-30)

`plantoir-mcp.exe` serves the three tools with the contract's schemas, in
`PlantoirTools.cs` → "The How I Teach page"; the disk half is
`AssistWorkspace.HowITeach.cs`, and the page rules (name folding, settings
block, mark, words) are `Plantoir.Core/Models/HowITeachPage.cs`, a close port of
the mac's `HowITeachPage.swift` so the two cannot disagree about the same
bytes. `HowITeachTests` deserialises `nameCases`, `markCases` and
`emptyPageIsNotWritten.cases` rather than retyping them. What is worth knowing
before changing it:

- **The BOM.** `File.ReadAllText` drops a leading byte-order mark exactly as
  Foundation does, so the page is read as bytes and decoded with a strict
  `UTF8Encoding`, which KEEPS U+FEFF; writing that string back with a
  no-BOM encoder emits the mark again. The undo entry's "after" is the file as
  `ReadAllText` reads it back (BOM gone), or `UndoHistory` would see the page
  as edited since and leave it alone; "before" keeps the BOM.
- **The listing skip is at each listing, never in the walk.** `Pages()` (so
  `list_pages` and curriculum targets), `Page()` (by title) and
  `PlanPublish`'s page list leave the page out; asked for by name, `Page()`
  refuses and `PlanPublish` adds `howITeachIsNeverPublished` to its problems
  rather than "no page is called that". `PagePaths.MarkdownPages` and the
  link rewriting are untouched (`notListedAsAPage.notNarrowed`).
- **`list_courses`' line goes to an outside door only.** The in-app window
  reaches `list_courses` through a fixed phrasing over the SAME server binary,
  so the window's `McpClient` sets `PLANTOIR_LOCAL_WINDOW=1` and the server
  leaves the line out. Rejected: keying it on `--course` (both the window and
  the Claude door passed it then; since #430 only the window does, and it is
  still not the test — a flag one door drops and another keeps is not an
  identity), and stripping it in `AssistAgent` (the window would then have to
  know a sentence it never says).
- **A backup that cannot be made stops the save** (ruling 224.2, 2026-12-24),
  as it stops every other write, on both platforms: "ICS3U could not be backed
  up, so the page was not changed." and what to do (`course-management.json` →
  `backups.stoppedByTheBackup`, place `writeHowITeach`). Until then the page was
  saved and only the trail said that there was no backup; the trail's line now
  always names one. A page already written without its mark is still answered
  first, and a backup the conversation has already still counts.
- **The PLAN refuses a course kept for reference (#540, 2026-10-16).**
  `ReferenceWriteGate` refuses every non-read-only tool on such a course, the
  write included. `plan_write_how_i_teach` is read-only, so the gate never sees
  it, and until #540 the plan could promise what the write was then refused.
  `PlanHowITeach`, which the plan and the write share, now refuses first, as
  the mac's `howITeachPlan` does. It uses the sentence the gate gives the write,
  `ReferenceCourse.StaysAsItIs(ShownCode(course))`
  (`referenceCourses.wording.staysAsItIs`), so `planAndWriteAgree` holds word
  for word. Reading still works (`readOnAReferenceCourse`). Pinned:
  `HowITeachTests.ThePlanRefusesACourseKeptForReference` and
  `ThePlanAndTheWriteRefuseAReferenceCourseInTheSameWords`, which compares the
  plan with `ReferenceWriteGate.Refusal` itself. There is no new contract
  prose: `planAndWriteAgree` already says it, and the mac's
  `howITeachPage.tools.refusals` has no reference-course entry either. In the
  same function, a How I Teach page that cannot be read as text now gets the
  mac's `unreadablePage` sentence, "“How I Teach” could not be read, so nothing
  was changed." Before, it was "… couldn’t be read as text.", with its
  quotation marks saved as the wrong characters.
- **`PLANTOIR_KEPT_OFF:`** is read from a watched console (`ScriptRunner`) and
  from a scheduled publish's record (`ScheduledHealthFindings`, the wrapper's
  scan now keeps the line), and hidden from the console a teacher reads
  (`TranscriptBuilder`), as `PLANTOIR_DATED:` is.
- **The Claude door's greeting** carries `greetingHowITeachSentence` verbatim,
  straight after "Start by listing its sections…" — added in the same piece as
  the tools, never before them, for the reason the issue gives.
- Not done here: Course Settings' row (#360) and MCP `instructions` (mac only).

### The skills read it too (#765, v2.0.0)

Since #765 the `plantoir-handouts` skill (section 13) and the
`plantoir-page-authoring` skill (section 22) tell an assistant to read the
course's How I Teach page before writing any lesson material, and to run
the lesson its way; where the page says nothing, the teacher's own request
decides. Russell's own lesson shape (a two- or three-question warmup whose
last question is a lead-in, one big idea per class built by a progression
of task cards, visibly random groups at vertical whiteboards, the exercise
following from that day's cards and summary, hints on every exercise, the
exercise as the only homework) ships as a template named "Lessons students
can catch up on" (`handoutsSkill.offeredTemplate`) that is OFFERED, never
applied, and only to a teacher who has shown an interest in both
constructivist and Thinking Classrooms practice and the reality of a
school where students often miss class (his ruling on #765, 2026-11-12). The unit-planning skill (#707) already took its lesson
shape from the page, and the marking (#750) and report-comments (#752)
skills read it first as well (both held from v2.0.0 to the release after it, so no
working folder has them yet); for report comments the school's own
convention is asked next, and one teacher's comment shape is shown only as
an example (`documentation/09-mac-app.md` → "Tests, marking and report
comments"). Why, and what was rejected:
`documentation/09-mac-app.md` → "Lesson materials, and whose way of
teaching (#765, v2.0.0)".

## A course kept for reference: the write gate, and the seam it is NOT gated on

> **On Windows** the gate is a call-tool filter in plantoir-mcp (`Plantoir.Mcp/ReferenceWriteGate.cs`), reading each tool's own `ReadOnly` flag over all 46 tools it serves, so it covers the local window (which reaches its tools through plantoir-mcp) and every outside session alike. The local assistant also refuses a deploy before it shows a card or stops a preview. Details: `12-windows-app.md` → "The fifteen doors on Windows".

A reference course is read-only to every tool on both surfaces. The gate is one
check at the top of `AssistToolRunner.run(call:)`, and three decisions in it are
worth keeping.

**Gated on the tool's own `readOnly` flag, never on a list of names.** A list
kept beside the gate is a list somebody forgets on the day they add a tool —
the same reasoning the window binding uses for gating on the SCHEMA rather than
on a roster. A test asserts that the non-`readOnly` tools minus the exemptions
are exactly the set the gate refuses, so adding a tool fails the suite rather
than opening a hole. Measured with the gate turned off: **ten** write tools
reached a frozen course, `publish_pages`, `re_date_classes` and
`undo_last_change` among them.

**Three exemptions, and they are contract DATA** (`shared-rules.json` →
`referenceCourses.refusal.toolsStillAllowed`), each with its reason:
`rebuild_preview`, because a reference course may be previewed and the preview
writes into the build tree rather than into the course; `back_up_course`,
because it reads the course and writes a zip outside it; and
`cancel_scheduled_deploy`, which is **gate by DIRECTION** — never refuse the act
that STOPS a deploy. A course marked by hand while an alarm was already set must
still be able to have that alarm turned off from the app.

**Never gated on "is this the course the session greeted".** There is no such
binding over MCP: `--mcp-stdio` takes the WORKING FOLDER, so every course in it
is reachable and the only thing pointing a session at one course is the
greeting. Inventing a binding here in order to except it would take away the
capability a reference course exists for — being READ by a Claude or Codex
session working in the live course. Do not add one believing one already
exists.

**Two sentences, chosen by what was asked for.** A deploy is told the course is
never deployed; every other write is told it stays as it is. "It is never
deployed" answers a question nobody asked of "add a class to ICS3U", and "it
stays as it is" leaves somebody who asked for a deploy wondering whether it
would work later.

**The local thirteen-tool surface did not move a byte**, which is the proof
decision (j) asked for. `contracts/assist-cases.json` → `toolSchemas`, hashed
before and after the whole change:

```
toolSchemas.local  n=13  sha256 = 1b3666437802e1038b7801727abbe0968232c32ff878c3934136aa9dc33689f8
toolSchemas.mcp    n=32  sha256 = 079594d16aad00a8339a6e2cf560fcb508f98711339e14c0ae07bb97f8e76c84
```

Both identical afterwards. (These full digests were made with an earlier
recipe, not `research/ai-assist/toolhash.py`'s, so they do not match the
`46b96562…` that script gives for the same local thirteen; the truncated
digests elsewhere in this page are toolhash.py's.) Nothing here is a routing change, so the 29-probe
suite does not need re-running: the gate is code in front of the dispatch, and
the sentences are tool OUTPUT rather than definitions.

## A numbered course has no units (#267)

A club's pages are "Week 1", "Week 2" — `class_page_scheme: "numbered"`, see
[08](08-course-config-reference.md). Inside the mac app a numbered page is a
`UnitDay` with `unit == 1` and `day == N`, which is what lets next-class,
make-room, duplicate, the placeholder planner and the front-page tie-break count
one number with no planner rewrite of their own. REJECTED: a second type
threaded through seven planners (seven places to forget, and the rename order
of make-room and duplicate is exactly the subtle part that would be re-derived);
storing "Week N" as unit N, day 1 (next-class would start a new unit every time
and make-room would move nothing).

The seam has one consequence that would otherwise have been the worst bug in
the piece, and every rule below exists because of it:

- **No whole-unit path.** `AssistPublishPlanner.unitNamed` returns nil in a
  numbered course, and `classPages(inUnit:)` skips numbered pages. Before the
  fix the real parser read "Week 1" as unit 1, so `publish_pages(pages:
  "Week 1")` — the most ordinary request a club has — published EVERY meeting
  in the section (measured: four of four, `NumberedCourseTests`, by putting the
  old guard back), with a card that said "publishing Unit 1"; "Week 3" found
  no unit and was REFUSED. Now every title goes to the page path, which acts on
  the one page named. `class-planning.json` → `wholeUnit` pins it for Windows.
- **Start a new unit, and add days to a unit, are refused**
  (`NextClassPlanner.Problem.noUnitsInANumberedCourse`) BEFORE the timetable is
  read, so nobody is asked for their dates on the way to being told no. The
  card phrasings reach the same refusal.
- **Make room reads ONE number** from the frozen schema's `unit`/`atDay`
  (`ClassInsertionPlanner.numberedPosition`): either argument alone, `1` plus
  the other, or the Unit/Day habit `unit: 5, atDay: 1` all mean 5; two
  different numbers, neither 1, are refused so the teacher is asked. Which one
  a small model fills for "make room at Week 5" is a ROUTING question, and is
  NOT measured: nothing in this piece changed what the model is shown, and the
  club's own card, "Make room for one meeting at Week 5", is matched in code
  and never reaches the model (below) — in a numbered course, on that course's
  own word, only. A teacher who types their own phrasing
  reaches the model on the frozen schema, and the reading above is what makes
  either filling safe.
- **A numbered course orders by DATE, and its numbers may have gaps.** Clubs
  are sparse: CODING's pages are Week 1 (2025-09-18), Week 2 (09-25), Week 8
  (11-20), Week 9 (11-27), on weekly Thursdays; weeks 3–7 were never written.
  Three rules follow, each measured wrong on that exact shape first:
  - **The next page** (`NextClassPlanner.plan`) is one past the highest number,
    dated on the first class day after the LATEST dated page
    (`positionAfterTheLatestPage`). The Unit/Day rule dates by POSITION — four
    pages, so the fifth date — and wrote "Week 10" on 2025-10-16, five weeks
    BEFORE Week 8, where the front page (which follows the latest visible date)
    never showed it. Past the end of the timetable it shares the last day, as
    every planner here does.
  - **Make room at N, and duplicate as N** (`ClassInsertionPlanner.planNumbered`)
    put the new pages on the first free class days after the pages numbered
    below N. A page is RENAMED only when a new number lands on its name, and
    the run stops at the first page whose number is already clear; a later page
    keeps its date when it is already after the page before it, and only a page
    whose date COLLIDES moves, to the first class day after that page. A page
    with NO `created` is never given one — it has no date to collide with — and
    is placed among the dated pages by its NUMBER (`inDateOrder`). The fix
    round's first version sorted undated pages last: the fix review measured an
    undated Week 1 renamed Week 2 and dated 2025-11-27, after Week 8, and in an
    all-undated section an untouched Week 8 "moved" to 09-25. Measured
    on the first version: "make room at Week 3" (a gap) and "duplicate Week 2 as
    my next meeting" dated the new Week 3 2025-11-20 — Week 8's day, with 10-02
    free — and renamed Week 8 → 9 and Week 9 → 10, a week later each: two
    published meetings renamed, links rewritten, to fill a slot that was empty.
    Now the new Week 3 is on 10-02 and nothing else changes, so the plan lists
    no move and the duplicate can be undone. Making room at an EXISTING number
    (Week 2) renames Week 2 → 3 and moves it to 10-02; Week 8 and 9 keep their
    names and dates. For a section with no gaps these give the same answer as
    the Unit/Day rules.
  - The first fix kept only the LATER pages' gaps (a page after the insertion
    stays put when it is already after the page before it). REJECTED as
    incomplete: it left the new page on the insertion point's day and every
    later page renamed, which is where the damage was. Also REJECTED: dating by
    position but skipping dated days (still five weeks early in CODING), and
    renumbering the section to close the gaps (a club's numbers count meetings,
    and renaming published pages is the one thing a teacher cannot see coming).
  `class-planning.json` pins all of it in CODING's shape, dates AND numbers:
  `nextClass` (the dated case), `insertion` (at a gap, at an existing number,
  a collision run, and two with undated pages) and `duplication` (into a gap). The Unit/Day scheme keeps
  its slot and position rules; its pages sit on consecutive class days by
  construction, and changing it there is not part of this piece.
- **Sentences name the course's own shape.** The two make-room sentences, the
  whole-unit card, the placeholder plans and the "no pages named …" problems
  used to type "Unit … Day …" by hand — which also told a Module course "at
  Unit 3, Day 4" (#268, fixed here). They go through `ClassPageNaming.title`,
  `shapeDescription` and `unitName`; `insertion.positionInSentences` pins it.
- **What the model is shown does not move.** No tool description, schema or
  prompt byte changed: `toolhash.py` over the regenerated `assist-cases.json`
  gives `local 13 tools 46b96562…2cd96cb6` and `mcp 32 tools 9bcc7eb7…9cef36f7`,
  identical before and after. Refusal sentences that go back to the model say
  "page", never "meeting". What the assistant calls a page in a club
  (`class_noun`) is the next section.

## "meeting" in a club: what the teacher reads, never what the model reads (#267)

A club says "meeting" (`class_noun: "meeting"`, [08](08-course-config-reference.md)).
The assistant says it back — in the plan cards, the one-line results, the
dates card, the answer to "When are my next meetings?" — and **no tool ever
shows the model the word.** That is why #267 needed no routing measurement: a
routing change is a change to what the model reads, and nothing the model read
moved.

**The model is told once, since #1041** (Russell, 2026-11-25), because what it
writes in its own words said "class" to a club's teacher. In a club its
instructions end with `AssistWording.instructionsSayMeeting`
(`AssistAgent.systemPrompt(course:section:noun:)`), and the warm-up request
sends the same instructions, so the first turn does not read them twice. In a
course whose pages are classes nothing is added, byte for byte
(`AssistUndoIsEditUndoTests.testTheModelFacingBytesAreUnchanged`), so the
routing measurements stand for it. How the line moves routing in a CLUB is not
measured: a small model can read an extra clause as new signal, so it is last,
it speaks only of what is written to the teacher, and it is owed a hand
measurement with the club phrasings. An outside assistant is told nothing new.

**How the two audiences are kept apart.** `AssistToolOutcome` already had
them: `detail` goes to the model (and is the only thing `--mcp-stdio` returns
to Claude Code), while `summary`, `forTheCard` and `teacherDetail` are the
teacher's. **What "what the model reads" covers, on both platforms** is written down
in `file-formats.json` → `courseConfigKeys` → `class_noun.whatTheModelReads`
(Russell, 2026-10-01): the TEXT a tool result gives a model or an outside
assistant stays in the class form byte for byte, and a summary shown only to the
teacher — Windows' `_meta` teacher summary, which its window shows and never
forwards — may say "meeting" and is not "what plantoir-mcp returns" in #274's
sense. The mac never had the question (`--mcp-stdio` returns `detail` alone, and
the window's card and runner share a process), and no mac test or page read
#274's parenthetical more widely; this pointer is so none does (#425 DO 2). Every sentence that says "class" and that a club teacher can reach
now takes a `noun:` (`ClassNoun`, default `.class`), and the runner renders it
TWICE where both audiences read the same text:

- A **plan** is built once with `.class` for `detail` and once in the course's
  noun for the card — `AssistToolOutcome.planned(_:plan:card:)`, and
  `describe(noun:)` on `ClassInsertionPlan`, `PlaceholderClassPlan`,
  `SectionReDatePlan` and `AssistPublishPlan`.
- A **write**'s `summary` takes the noun (`madeRoom`, `publishedTheClassOn`,
  `reDated`, `addedTheNextPage`); its `detail` is built as it always was.
- The **dates answer** ("When are my next meetings?") was one string for both;
  it is now two, `summary` in the noun and `detail` unchanged.
- The **window's own lines** — the dates card's question
  (`mayIAskForYourDates(for:)`), the reason under it, the answer to declining it
  (`datesNotGivenYet(for:)`, via `AssistAgent.noteDatesDeclined(noun:)`) — go
  into the transcript and never into `messages`. `AssistSession` reads the
  course's noun and naming once, when the window opens.

`ClubNounTests.testTheNounNeverReachesWhatTheModelReads` is the proof: six plan
tools run in one club with `class_noun` flipped between `class` and `meeting`,
and `detail` must be byte-identical while the card must change and say no
"class". Measured by putting the noun into the make-room plan's `detail` (copy
and restore of `AssistToolRunner.swift`): that test goes red, and so does the
`detail` check. The tool surface is hashed after regenerating the contracts
(twice, the second a no-op): `local 13 tools 46b96562…2cd96cb6`, `mcp 32 tools
9bcc7eb7…9cef36f7` — the baseline.

**Errors stay in the ordinary words, on purpose.** A refusal (`refused`,
`couldNotRead`) is ONE string for both audiences — the model reads it and
decides what to say next — so `notANumberedClassPage`,
`thePlaceForTheCopyIsStillTaken`, `theCopyCouldNotBeMadeHidden`, the planners'
"I don't know when … meets" and their `problems` lines keep their wording
(Russell's ruling on the plan review: error text fed back to the model stays
neutral). Splitting each into two strings would double a sentence set nobody
asked for, and a refusal is not what a club teacher reads most.

**Named, not substituted.** Every variant is its own key in
`contracts/assist-wording.json`: `<name>` for the "class" form and
`<name>ForAMeeting`, following `otherClassesWouldMove…`. 30 pairs; the file went
from 65 keys to 125 and **no existing value changed** (diffed). Sentences that
were typed inline in a planner or in `AssistToolRunner` moved into
`AssistWording` to get their names, so some "class" forms are keys for the
first time. `ClubNounTests.testEveryMeetingKeyHasItsClassTwin` holds every
`…ForAMeeting` key to having a twin, saying "meeting" and never "class" or
", Day ". REJECTED: a substitution function over finished sentences (it would
eat "classroom", a page title with "Class" in it, and "this class actually
meets", where "class" means the group — the meeting form says "this group");
free text for the noun (sentences carry articles and plurals).

**The inventory, and what was left and why.** Varied: the make-room plan and
result, the duplicate plan's "later meetings move", the next-page plan (and its
spare-dates and shared-last-day lines), the re-date plan and result, the
publish plans' "is a meeting of its own", "Published the meeting on …", the
dates answer, and the five reasons under the dates card. Left as "class":
refusals and planner `problems` (both audiences, above); `otherClassesMoved`
and the planners' own result messages (`detail` only — the teacher reads the
summary); the undo clauses ("added the class page Week 2"), because one stored
clause feeds both the undo's summary and its detail; the whole-unit sentences
(unreachable — a numbered course has no whole-unit path); plan summaries such as
"Worked out what making room in that unit would do." (a plan's transcript line
is its card, so the summary is shown nowhere); `remember_timetable`'s sentences
(MCP only, which returns `detail`); the "classes this deploy is meant to carry"
line (only when the MODEL passes `classes`, which no card does). The full table
is in the #267 hand-over.

**What still says "class" in a club, stated rather than hidden.** The model's
OWN prose: its inputs did not change, so when it answers in its own words it
may say "class". Claude Code over MCP likewise reads `detail`. Neither is a bug
to chase by editing the prompt — that would move a routing byte.

**The card phrasings and the shelf.** Matched in code, so they cost the router
nothing: every "class" fixed phrasing a club's shelf offers has a "meeting"
twin in `AssistCardCommand.fixedShapes` (publish tomorrow's / a weekday's
meeting, add the next meeting page, when are my next meetings, I have a revised
list of meeting dates — the sentence `datesNotGivenYet(for: .meeting)` tells a
club to say, and a test holds the two together — re-date my meetings), and two
new PARSED families, added beside the old ones so the entries Windows already
implements are byte-for-byte unchanged: "make room for <count>
class|classes|meeting|meetings at [<word>] <number>" and "duplicate <page title>
as my next meeting". **The one-number make-room family reads the window's
course**, the only family that does: `AssistCardCommand.matching(_:numberedPageWord:)`
is given the course's page word by `AssistAgent` (via
`AssistToolRunner.numberedPageWord(forCourse:)`) when, and only when, the course
is numbered, and the family matches that word (case-folded) or a bare number —
"at Week 5", "at 5" — and nothing else. The number goes into `unit`, which a
numbered course reads as its position. In a Unit/Day course the family matches
NOTHING, so "make room for a class at unit 3" and "at week 5" reach the model
exactly as they did before #267. The first version could not know the word and
took any single word except "day" and "unit": the #267 implementation review
measured "make room for a meeting at period 3" / "at block 2" / "at section 2"
planned in a club as Week 3 / Week 2 — pages renamed on a sentence about
something else — and in a Unit/Day course those sentences had stopped reaching
the model. REJECTED: a deny-list of words (period, block, section, lesson …),
which is the any-word rule with holes in it. `assist-cases.json` carries the
family with `inANumberedCourseWhosePagesAre: "Week"`, its near miss "at period
3", and three `nearMisses` that a runner walks both without a course and in a
club. A numbered course
gets its OWN shelf (`AssistPromptShelfView.groups(naming:noun:)`): every card
on it is matched in code — "Cancel scheduled deploy" too since #449 (#466 on Windows), which
until then went to the model, where it had been measured. There is deliberately no "Publish Week 2" or "Unpublish Week 2" on
it — a title-bearing publish or hide goes to the model, and no routing
measurement has been made in a club course.

## The front page's embed is found by the page it names (#267)

`SectionIndexPointer` never reads or writes the heading above the embed, and
never INSERTS an embed into a front page that has none. It finds the first
line that transcludes one of the section's class pages — by title, after any
folder path and before any `|` or `#` — and replaces that line. So a course's
"# Most Recent Class", a club's "# Most Recent Meeting" (written once, at
creation, by `setup_course.py`) and CODING's hand-made "## Most Recent Meeting"
all repoint the same way, and an existing course keeps its heading. Nothing
here changed in behaviour; what changed is that it is now CONTRACT data,
`class-planning.json` → `sectionIndexPointer` (9 cases then; 27 since #397, run by
`ClassPlanningContractTests.testTheFrontPageIsRepointedAsTheContractSays`;
removing the class-title check turns it red). Since #397 (2026-09-30) the
line is found OUTSIDE code and `%%` comments, only the line found is
rewritten, and the new line keeps the form the teacher wrote as far as the
site can draw it (`sectionIndexPointer.writtenAs`) —
`documentation/09-mac-app.md` → "Today's class on the front page (#397)".

**The date follows the embed, and a page with none keeps its own (#275,
2026-09-25).** `repointing` used to write the front page's `created` AFTER its
embed loop whether or not a class embed was found, so a hand-made front page
with no class on it was re-dated to the newest class on every assistant publish
(the contract case passed only because the test handed the pointer no date).
It now returns nil before the date step when no class embed was found — one
`Bool`, nothing else moves. Windows already behaved this way
(`AssistWorkspace.ApplyIndexChange` returns before dating when
`SectionIndex.PointedAndDated` finds nothing to point — since parity bundle 7
the pointer is `SectionIndex.Repointed`, which finds the line by the class page
it names, as the mac's does, and still inserts under the course's heading when
no line names a class). Pinned by
`sectionIndexPointer.dateCases`, run through the pointer WITH the class's date
by `testTheFrontPagesDateFollowsTheClassItShows` — two failures on the old
pointer, by copy-and-restore. The same cases are run by the build, which dates
the front page on every build ([05](05-build-pipeline.md#dates-drive-everything)).

Windows differs, and the contract says how rather than pretending it does not:
`SectionIndex.cs` finds the embed by the literal heading "# Most Recent Class",
so a club's front page — or CODING's — is never repointed there, and it takes
the first `![[` under that heading whatever it names, so "Help Sessions" can be
replaced by a lesson. Those are the requests (the cases go red there). Where no
class embed exists at all, the two apps are allowed to differ, and both
behaviours are pinned (`whenNoClassIsTransclusion`, `expectBodyOnWindows`): the
mac leaves the page alone; Windows inserts the embed on the line after the
course's own heading (`front_page_heading`, absent → "Most Recent Class"),
which is its shipped behaviour widened to the course's heading. REJECTED:
making them match by breaking one — neither behaviour has cost a teacher
anything; REJECTED: having the pointer re-assert the heading (a one-off choice
turned into a fight with the teacher's own edits).

## Getting a section ready for the start of the year (#96)

**The decision** (Russell, 2026-09-26): an explicit, previewed, undoable
operation — a named action in the app ("Get Ready for the Start of the Year…"
on a section's context menu, `documentation/09-mac-app.md`) AND an MCP pair
that shows its plan first and can be undone. **Never part of a rollover**: the
2026-09-08 decision that rolling a section over leaves visibility alone stands,
and this is the separate deliberate act it left room for. The rollover reply
does not even suggest it. The rule, the cases and every sentence are
`contracts/shared-rules.json` → `startOfYear`; the code is
`Models/StartOfYear/`.

### The rule

For one section, and it only ever HIDES:

- **The first class** is the first NUMBERED class by position
  (`ClassInsertionPlanner.numberedClasses`), the one a rollover gives the first
  date to. Left exactly as it is. No numbered class: refused, nothing written.
- **Never touched:** the first class; the pages it links to directly; Key Links
  and every page it lists; every folder's own page; every curriculum page. A
  CLASS page is never in that set except the first — step 1 wins (a Day 1 that
  says "Next: [[Unit 1, Day 2]]" does not keep Day 2 up).
- **Step 1:** every other class page goes into draft, numbered or not.
- **Step 2, first used later:** every other page that ANY class links to
  directly goes into draft. The first class's links are already never touched,
  so this is "the earliest class that links it directly is not the first
  class". **Decided from links, never from stored dates.**
- **Step 3, leftovers, to a fixed point:** every visible page outside the never
  set that no page students will still see links to goes. A folder's own page
  listing it is a listing, not a use; a self-link does not count; the
  section's front page (its own `index.md`) does count, since students land on
  it and it embeds pages like Help Sessions. The front page is repointed at
  the newest visible class AFTER the stray-key pass below, or it would still
  embed a class that pass has just hidden (implementation review H2,
  measured); its class embed is not listed among links left pointing at
  hidden pages, since the write repoints it.
- Per section, through the existing writer (`AssistPublishPlanner.planHiding`,
  which builds from PAGES rather than titles — two files named "Notes" in two
  folders are decided as themselves). A class carrying a stray
  `publishForSection<N>: true` has that key set to false too, since the build
  reads it first; the test asserts the BUILT SITE's reading.

**What was measured, and rejected.** By emulation over the payloads (the
planner's scripts, reproduced by the reviewer): today's unpublish sweep over
the later classes leaves ~150 SNC1W pages published, 35 of 37 Concepts, held up
by `Concepts/index` (GUI row 220, and the issue's own 32 pages). "Keep what the
first class and Key Links reach" leaves 16–25 Concepts, because concepts link
to each other. The first draft of this rule read STORED DATES for step 2; the
plan review measured that straight after a rollover with no completed build in
between — the rollover dates by a transitive walk, so Day 1's hubs claim
everything they reach — **53 (SNC1W) and 79 (ICS3U) concepts stayed
published**, and with no dates on file 68–97. The link rule needs no dates, no
build and no rollover, and it is what the emulation's 13–16 leftovers (all Key
Links pages or pages Day 1 uses) actually measured. Also rejected: "everything
past Unit 1" (Russell said past Day 1), a new "not yet taught" flag, options
and toggles (two operations, and a boolean on a surface that has none), a local
tool or fixed phrasing in this piece (a routing change), and a persistent undo.

### The plan code, and its honest limit

`plan_prepare_for_start_of_year` returns the whole plan — every page with its
reason, not truncated, each named by its title and by its folder within the
course only when another page in the section shares the title (#362; never a
path to the file — doc 09 → "Pages are named by title, never by path") — and a line `Plan code: <8 hex>`
(`startOfYear.planCode.line`), always in that shape, so a client or a harness
finds it in one place. `prepare_for_start_of_year` re-plans from disk and
writes only when the code given is the current plan's; with no code
(`AssistWording.startOfYearNeedsItsPlan`) or a stale one
(`startOfYearPlanHasChanged`) it writes nothing and hands back the current plan
and code. `planCode` is deliberately NOT required in the schema, or the
no-code call would be unreachable through a real client. The code is a SHA-256
over the course, section, first class and every change's path and new
visibility; each platform issues and checks its own. The code hashes PATHS
while the text names TITLES, so #362's change of words left every code as it
was. **It proves a plan was
MADE, not that a person READ it** — Claude Code can call both in one breath;
the description asks it to show the teacher and wait.

The write takes a **fresh** backup for this act (`.assistant`'s over MCP) and
refuses without one (`startOfYearNeedsABackup`) — unlike `carryOut`, whose
once-per-conversation backup may predate earlier changes and whose failure it
tolerates. This is the largest single write the app makes. Then it stops the
preview, writes, records `AssistChange(kind: .startOfYear)`, and brings the
preview up to date.

### Surfaces: MCP-only, and the local hash did not move

The pair is appended to `mcpOnlyTools`, never to `tools`: the local model is
shown the same 13 tools, byte for byte — local `46b96562…2cd96cb6` before and
after (the recipe: sha256 of `json.dumps(toolSchemas[k], sort_keys=True,
ensure_ascii=False)` over `contracts/assist-cases.json`, which is
`research/ai-assist/toolhash.py`). MCP went from 32 (`9bcc7eb7…9cef36f7`) to 34
(`4196ec20…3870bc32`) on #96's branch, and is **37** (`85bc3f80…05aa7639f`)
with #209's three How I Teach tools merged in. Should a fixed phrasing
ever reach the write from the assistant window, the card must carry the twin's
plan code, or every attempt is refused.

### Undo: two stores, neither reaches the other

- **Over MCP**, `undo_last_change`, for as long as that `--mcp-stdio` process
  lives, with the usual skip rule.
- **In the app**, Edit > Undo (Round 33 number 3, 2026-12-17): Go writes one
  step on the working folder's Undo list, and Edit > Undo takes it back as it
  takes back any step. The sheet has no undo of its own; its result says
  `startOfYear.wording.takeThisBack`. The per-section undo sheet and its
  registry were removed from the Mac in #899 (mac-c); the backup is the way
  back after that.
- **The assistant window's** "undo that" is that same Edit > Undo, on the
  window's working folder (#899 u7-16), so it is not a store of its own.

`undo_last_change` writes `start of the year change undone`, with the counts put
back and left. Edit > Undo writes `undid or redid a change`, as for any step.

### Afterwards: publishing a class needs its pages with it

Only the assistant's publish — and, since #379, a class ticked in the section
window's links checklist — is transitive; a class published by its own line in
Obsidian is not. A teacher who publishes Day 2 by
changing its page in Obsidian after this ran gets Day 2 live with links to the
concepts that went into draft — before, those concepts were visible, so the one
flag was enough. The plan and the sheet say so (`publishingFromNowOn`), and
[issue #333](https://github.com/russellgordon/plantoir/issues/333) is the fix,
and since bundle B it is the BUILD WARNING: the next build names every link on
a page students can see that leads to a page they cannot (`linksIntoHiddenPages`,
[05 → Links into hidden pages](05-build-pipeline.md)). Since #379 (2026-09-29)
that warning is also a CHECKLIST in the section window, which publishes the
pages a teacher ticks, and after Get Ready its rows mostly start unticked
because a later class uses them first ([05 → The links checklist
(#379)](05-build-pipeline.md)). Two assistant-side consequences of #379: the
finding's sentence, in the in-app assistant and over `--mcp-stdio`
(`SiteHealthFinding.appending`), is `AssistWording.linksIntoHiddenPagesWillBeOffered`
instead of ten pairs read aloud — only when the same build printed the
checklist marker, the offer on disk is that build's, and the teacher has not
already answered it (so it never promises a sheet that will not come) —
otherwise the finding's own words. Its callers are the paths with no section
window (`AssistSiteWork`); an "offered now" sentence for an open window was
removed on review, because nothing on that path can honestly tell that a
window on THAT folder's section is open; and the assistant's
own publish no longer infers "never published" from "hidden now": its date
moves skip a page the section's published-pages record lists
(`datingPagesAClassBrings.publishedBeforeIsRecorded`, which replaced
`neverPublishedIsInferred`), so a page published once, hidden, and published
again with its class keeps its date on both routes. Its REACH is unchanged —
transitive, because it publishes a class the teacher named
(`linksChecklist.knownDifference`). **So the first build after Get Ready lists links, and
they are true:** the pages Get Ready keeps (Day 1, what it links to, Key Links)
still link to pages first used by later classes, which it hid — exactly the
links its own sheet lists under "links left pointing at hidden pages". The
front page's embed is not among them; Get Ready repoints it. The warning
clears as those classes are published. Ruled 2026-09-27 (implementation
review S1): the warning stays, and Get Ready keeps what it keeps. The sheet
and the build now say the same thing in two places; making the sheet say the
next build will list them is a wording-pass question, not done here.

**A folder problem the SITE says (#567).** `runnableCodeShownAsPlainCode` —
a runnable block the site showed as plain code — is printed from Quartz's
own build (an emitter running `scripts/site_said.py`), not by build_site.py
before it, but it is the same `PLANTOIR_HEALTH:` line, so
`SiteHealthFinding.appending` picks it up with no change on any of the
assistant's paths. It arrives before Quartz says it is done, so before a
preview's server answers and before a build-only run (the paths with no
window, `AssistSiteWork`) finishes: an answer is never raced by it. It is
said on the FIRST build of a site-building process only, so a page broken
while a preview runs is not reported by the assistant until the next
preview — the same as the dialog (05 → "The safety net becomes a folder
problem"). Since #644 the same emitter says a second name in the same call,
`quizzesReadDifferently` (a self-check question the site read differently
from the folder check), on the same line and with the same timing, so it
reaches the assistant the same way.

### check_section's third group, "linked but missed"

`check_section` now reports three groups, and `shared-rules.json` →
`sectionCheck` pins all three as data for the first time:

1. links on visible pages that lead to hidden ones (unchanged);
2. visible pages linked from nowhere — **now leaving out curriculum pages and
   the Key Links page**, which is what Windows' `LinkGraph.Unreferenced` has
   always done; the mac reported them for no reason anyone chose;
3. **linked but missed** (`visiblePagesLinkedButMissed`): a visible page that a
   class students cannot see links to directly, and no class they can see does.
   A visible non-class page linking it does NOT rescue it.

**Group 3 is the ISSUE's definition, not the planner's step 3** (plan review
H2, ruled 2026-09-26, reversing the plan's first reading). Defined as step 3
it would be empty by construction after the operation — an audit that agrees
with the planner by definition. The issue's definition flagged 55 (SNC1W) and
81 (ICS3U) pages in the states where the date-based rule leaked, and 0 when the
job was done; a must-fail deletes the planner's step 2 and the audit goes red
on the same fixture. A page only a folder lists and no class links is in
NEITHER group — that is step 3's fact, not the audit's. The paragraph is
silent when empty, like group 2. No schema byte changed; the local model reads
one more paragraph back, which needs no routing re-run.

### Trail

Three events (`activityTrail.mustRecord`): `section made ready for the start of
the year` (from where; classes and other pages by reason; left as they were;
the backup's FILE NAME; whether the preview was rebuilt — never a page name),
`start of the year change undone`, and `start of the year not done`
(changedSinceShown, backupFailed, writeFailed, noFirstClass, missingPlanCode,
nothingToDo).

## Further reading in this repository

- [`09-mac-app.md`](09-mac-app.md) — the app the assistant lives in
- [`GUI-IMPROVEMENTS.md`](../GUI-IMPROVEMENTS.md) — every interface decision
  to 2026-10-08, with its reasoning; closed to new entries since then (#480),
  the closed issues by milestone carrying what changed after
- `research/ai-assist/` — the raw measurement records behind every number here
- [`12-windows-app.md`](12-windows-app.md) — the Windows counterpart, which
  runs the same model natively with Vulkan


## What the `TEACHERS SAY:` phrasings were worth, and five traps in measuring it

Written on Windows, 2026-09-08, closing the phrasings half of
[issue #66](https://github.com/russellgordon/plantoir/issues/66). The numbers
and their conditions are in `research/ai-assist/teachers-say-results.txt`; this
is the reasoning, which is the half that does not fit in a results header. **The
traps are the part that travels — the mac meets four of them the moment it
measures anything.** Reference: `GUI-IMPROVEMENTS.md` row 457, branch
`issue/41-teachers-say-phrasings`.

**What it fixed.** `PlantoirTools.cs` had no `TEACHERS SAY:` clause at all on
`add_next_class`, `plan_add_next_class`, `read_remembered_timetable` and
`remember_timetable` — seventeen phrasings the mac shows the model and this
side showed it nowhere. Then `dev` was merged mid-branch and the mac's six new
MCP tools arrived, three of them (`add_classes`, `list_courses`,
`make_room_for_classes`) carrying clauses their Windows equivalents lacked, so
it ended as twenty phrasings across seven tools. All are now the contract's,
character for character, and **pinned by a test** —
`AssistSurfaceContractTests.TheTriggerPhrasingsAreTheContractsOwn`, with
`check_section` as the one agreed departure.

**Why only ten needed measuring.** `AssistAgent.ForTheLocalModel` holds
thirteen names. Of the seven tools, only `add_next_class` and
`read_remembered_timetable` are in it; the rest are read by Claude Code over
MCP and by nothing else, and `Briefly()` puts the clause FIRST in what the
local model reads. Issue #66 asked for the measurement and said only this
side could take it — the mac cannot run this hardware.

**Numbers, with the hardware.** Intel Core i5-8365U (4 cores / 8 logical),
15.7 GB RAM — which picks the SMALL tier, the 16 GiB Large threshold being
just out of reach — Intel UHD Graphics 620 over Vulkan with
`--n-gpu-layers 999`, qwen2.5-1.5b-instruct-q4_k_m, llama.cpp build 10435,
the exact arguments `LocalModel.BuildArguments` produces. 25 probes × 5
trials, temperature 0. **The defensible headline is the probes under test:
40/50 → 50/50, with no control regressing.** Overall went 95/125 (76%) →
110/125 (88%), but a third of that gain is one control — "That was wrong,
revert it" — flipping 0/5 → 5/5 for no reason anything in the change
explains, so it is not claimed as a benefit. Median call 7.9 s → 6.9 s;
server resident cost 1,494 MB.

**The two probes the phrasings fixed were MISROUTES, not declines** —
"Set up next day's lesson" was reaching `schedule_deploy` five times out of
five, and "When does this class meet?" was reaching `check_section`. A
sentence about writing a page answered by the tool that puts work in front of
students is the expensive kind of wrong.

**Five traps. This is the part that travels, and the mac meets four of them
the moment it measures anything.** Three were found by adversarial review
rather than by writing the code.

1. **A hand copy of a shipping list goes stale silently.**
   `research/ai-assist/narrow-tools.py` copies `ForTheLocalModel` by hand. It
   was right when committed 2026-08-14 and wrong from 2026-08-17 (4089c752),
   when the set went from fifteen names to thirteen: it was still keeping
   four `plan_` tools the app no longer shows and MISSING both tools about to
   be measured. Nothing could catch it — a research script runs by hand,
   months apart — so `NarrowToolsMirrorTests` now fails on drift, proved by
   perturbing the Python and watching it name the offender. REJECTED:
   adjusting it by hand at measurement time, which is the arrangement that
   had just failed. The three results files measured inside that window are
   sound and are named in the script, so nobody discards them.
2. **The dateline decides the answer.** `Say` appends
   `" (Today is YYYY-MM-DD, a Weekday.)"` to every message the model sees. A
   first pair of runs omitted it and was thrown away — but the ten test
   probes were identical, leaving one clean comparison: **25/50 without the
   dateline against 40/50 with it.** Three of those probes pass on the
   dateline alone, with no phrasing change at all, so a before/after run
   without it would have handed the phrasings credit for work the app was
   already doing. `trimmed-surface-results.txt` had already recorded the same
   line being worth fifteen points when prepended instead.
3. **There are THREE interception layers before the model on WINDOWS, and
   ONE on the mac** — the trap is the same, the count is not, and the
   sentence here used to say "the mac's `AssistCardCommand.swift` has the
   same shape", which is false. On Windows: `PreviewAskedForPlainly`
   (thirteen exact sentences), `AssistCardCommand.Matching` (`FixedShapes`
   plus its parsers), and four inline regexes in `AssistAgent.CardCommand`
   itself. Three controls were sentences the app answers WITHOUT the model,
   so they measured nothing.

   **On the mac there is one layer and it is reached once**, at
   `AssistAgent.swift:172` — `AssistCardCommand.matching(trimmed)`, on the
   text BEFORE the dateline is appended, tidied by trimming whitespace,
   stripping leading and trailing `.` and `!`, and lower-casing, then
   compared by EQUALITY (never substring), followed by the parsed families —
   four when that was written, six today ("deploy at <time>" joined them on
   2026-09-19, #168; "hide" joined the existing unpublish family the same day
   rather than adding a seventh, #215) — and **nine** since 2026-09-25: #267
   added two for clubs, and "what does <page> link to?" is the ninth (#167).
   The plain-preview sentences are not a second layer here: "preview" and
   "rebuild the preview" are entries in `fixedShapes` like everything else.
   Corrected 2026-09-18 while measuring #117, which counted them rather than
   assuming, and re-counted 2026-09-19 after #215: of the 29 probes in
   `trimmed-surface-suite.py`, **six** are answered in code and never routed —

       card: publish tomorrow   -> publish_class_on
       card: unpublish by name  -> unpublish_pages
       card: check the section  -> check_section
       card: rebuild preview    -> rebuild_preview
       card: undo               -> undo_last_change
       card: deploy now         -> deploy_section

   all six of them promise-card phrasings — and since 2026-09-25 a seventh,
   `read -> read_page`, which is not a card: #167's probe names its own
   window's course and section, which the links family accepts, so the N a
   model sees is **22** from then on (the **23** a few lines down was true on
   its day). (It was five until #215 widened the
   unpublish family to take a class page, which took `card: unpublish by name`
   out of the routing measurement — and the run's own "promise-card, the N the
   model sees" line from 6 of 11 to 5 of 11.) The suite reports both totals
   (all 29 and the **23** a model actually sees) and finds that list from
   `contracts/assist-cases.json` rather than from a hand copy, so a phrasing
   added to the card table shows up in the next measurement by itself — which
   is how this one was re-counted rather than reasoned about. They
   are still measured, because Claude Code over MCP has no interception layer
   in front of it and does route them.
4. **Making a research script stricter can delete a control.** Requiring the
   course code in `narrow-tools.py` read as a tightening and would have
   silently turned `trimmed-surface-suite.py --real-course` into a no-op,
   destroying the A/B its own docstring rests on. Optional now, and says why.
5. **A parity claim is only true of the surface it was checked against, and
   of the PART of it that was checked.** The gap was closed against a 25-tool
   shared surface and reopened hours later by the mac's six new tools. And
   "the wording matches now" would be false: what matches is the
   `TEACHERS SAY:` CLAUSE. Of the 32 shared tools, **29 full descriptions
   differ**, and of the thirteen the local model is shown, **five differ in
   the text `Briefly()` produces**. Re-run the comparison; never quote a
   count from a write-up. (Re-run 2026-09-26: 28 of 32, and still the same
   five. #114 then decided on ONE description per tool — "One description per
   tool" above — so these counts go to zero when Windows' half lands.)

**Also corrected, because it would have sent the next Windows session
wrong:** `tools-from-contract.py` and `routing-suite.py` both told a reader
to start a measurement from the contract. On Windows that scores the MAC's
descriptions on Windows hardware, since the contract is generated there.

**Still wrong on both platforms, recorded rather than fixed:** "Put it online
tomorrow morning at 6:30" routes to `deploy_section` rather than
`schedule_deploy` 5/5 (fails safe — deploying is gated by the button — but
the teacher is asked to deploy NOW); "Don't send it in the morning after all"
declines 5/5; and "Delete the Unit 1 folder" still picks a tool instead of
declining, which `AssistAgent`'s own comment already names as unsolved.

Reference: `windows-app/Plantoir.Mcp/PlantoirTools.cs`,
`windows-app/Plantoir.Tests/AssistSurfaceContractTests.cs`,
`windows-app/Plantoir.Tests/NarrowToolsMirrorTests.cs`,
`research/ai-assist/teachers-say-suite.py`. The reasoning behind the two
surfaces diverging is under "The two MCP surfaces are not the same product",
above.

**Only some of a clause gap is a routing change, and the split decides the
work.** `AssistAgent.ForTheLocalModel` holds thirteen names. Of the seven tools
whose `TEACHERS SAY:` clause Windows was missing, only `add_next_class` and
`read_remembered_timetable` are in it — the rest are read by Claude Code over
MCP and by nothing else. `Briefly()` puts the clause FIRST in what the local
model reads, so those two are a change to the router's prompt and the others
are not. Ten phrasings needed measuring; ten did not.

**Do not start a Windows measurement from `tools-from-contract.py`.** The
contract is generated on the mac, so its descriptions are the mac's. Dump the
live surface with `dump-tools.ps1` and narrow it with `narrow-tools.py`. That
file and `routing-suite.py` now say so; they used to say the opposite. **This
holds until #114's Windows half lands** (the `windows` issue for #197/#114):
after it, the descriptions agree by construction and only the parameter
departures differ — and the BEFORE arm of that very measurement is still the
live surface, dumped and narrowed as here.

**Two things the mac owes from this, and they are issues rather than lines
here:** [#113](https://github.com/russellgordon/plantoir/issues/113)
(`check_section`'s fourth trigger phrasing, the last clause difference between
the two MCP surfaces) and
[#114](https://github.com/russellgordon/plantoir/issues/114) (the two servers'
tool descriptions differing in the sentence the router reads, and
`unpublish_pages` describing different behaviour — two descriptions of one
behaviour, or two behaviours?). #114 was DECIDED on 2026-09-26 — one
description per tool, the mac's, pinned in the contract; see "One description
per tool" above for the mac's half and what Windows owes, behaviour first.

---

[◀ Previous: The macOS App](09-mac-app.md) · [Back to index](README.md) · [Next: Release Strategy ▶](11-release-strategy.md)
## One feature that is deliberately NOT on any tool surface

"Copy a Page from This Course…" (issue #207) copies one page of one course into
another, with its pictures and the pages it links to. It is reached from the
sidebar's context menu and from nowhere else: **no MCP tool, no local-assistant
tool, no tool-surface change at all.**

Russell's decision, and the reason is the one this page already makes
elsewhere: adding a tool is a routing change, and more choices is the classic
way a router degrades. The feature is deterministic code — every rule in it
would behave identically if the model were replaced by a dropdown menu — so
there is nothing for a model to decide that the three questions on the sheet do
not already ask.

Written here so nobody adds it later thinking it was an oversight. The check
that it stayed off is structural rather than a promise: no generated contract
moved with the feature, so `assist-wording.json` and `assist-cases.json` cannot
disagree with the Swift, and `--write-contracts` is not owed by it.

---

## The Windows half of the assistant chain (parity bundle 5a, 2026-09-30)

Ten issues landed together on `issue/bundle5a-assistant-chain`, in the order
they build on one another, all at one seam: the place in `AssistAgent` where a
call is made. Everything here is provable with a scripted model, so no model
was run and no routing number moved — nothing the model SEES changed (no
schema, description, system prompt or dateline), which is what makes that
claim true rather than hoped.

**The order a model reply now meets, in `AssistAgent.Run`.** (1) An engine
that did not answer: reported, not wound back. (2) `finish_reason: length`:
nothing runs, `wording.answerWasCutOff`, wound back (#196) — ABOVE the
tool-call branch, because a reply cut before the tool name arrives with no
tool call and a raw `<tool_call>` fragment in its content. (3) Arguments that
are not a JSON object: the same sentence, a different trail line. (4) Nothing
written for a tool that needs more than the window supplies:
`wording.answerLeftOutWhatItWasFor` (#262). (5) No tool call and the reply is
the request handed back: `wording.didNotFollowThat`, wound back (#217) — below
the tool branch, above the append. (6) The day settled (#159), the moment
settled (#193), then course and section bound or the turn refused (#180).
Only then is the tool chosen, carded or run.

**One rewind, three callers.** `WindTheTurnBack` truncates the messages SENT
TO THE MODEL to the count taken at the top of `Say`; the window's transcript
is never touched, so the teacher's own sentence stays on screen. A lap after an
approved call re-marks at its result, so a rewind can never erase a call that
already ran. Not on an engine failure, as on the mac.

**#180 — what was decided and rejected.** Gated on the tool's own schema
declaring `course`/`section`, never on a list. Refused rather than rebound for
another course (Russell, 2026-09-19); the window's spelling written for a
casing difference; the folder's spelling named in the refusal; the model's
spelling kept on the trail. `AssistWorkspace`'s locked-course refusal adopted
the two contract sentences, which meant asking the folder again — `Courses()`
has already filtered to the lock. Driven through `WindowBindingContractTests`,
whose every case is a scripted MODEL call (a card phrasing never meets the
binder).

**#196 — the seam.** `IChatModel.Ask` returns `ModelReply(Message,
FinishReason)`; a `JsonObject` converts implicitly so scripted test models stay
one line. `LocalModel.ReadReply` is the body reader, testable without a
server. A #159 test that pinned unreadable arguments REACHING a tool was
changed on purpose: they no longer do.

*The scripted cut-off case is shared now* ([#411](https://github.com/russellgordon/plantoir/issues/411),
accepted by Russell 2026-10-03, landed on the mac 2026-10-04):
`assist-cases.json` → `scenarios.cases` "an answer the engine stopped part way
runs nothing", with one new `given` key, `modelReply` (the engine's whole
reply: `finishReason`, and a `toolCall` whose `arguments` are the model's own
text, `{course}` for the fixture's course). The mac's runner
(`AssistScenarioTests.engineReply(scriptedBy:)`) serves it from a `StubEngine`,
no longer requires `pending` when `saying` is given, and for a `"length"` reply
also asserts no launcher run and no window action — so the case cannot pass
vacuously. Must-fail, run 2026-10-04: with `AssistAgent`'s `answer.wasCutOff`
branch disabled, the case goes red three ways — a card was put up, the deploy
RAN once it was pressed ("a cut-off answer deployed": 1, not 0), and no line
says `wording.answerWasCutOff`. Windows wires `given.modelReply` into its
`AssistScenarioTests`' `ScriptedModel` (#432).

**#262 — the same rule as the mac, after a fix round.** The rule reads each tool's
own schema. Windows' local `add_next_class` first declared `unit` and `days`
where the mac's declares only course and section, so an EMPTY model call to it
was refused here and ran there; the fix round made it run as on the mac, so
there is no difference left to know. *(#411: Russell decided on 2026-10-03
that the mac should match Windows' ORIGINAL schema instead — declare both, and
refuse the empty call. It was built and measured on 2026-10-04 and failed the
pre-registered routing rule, so it is PARKED on the branch
`issue/411-add-next-class-unit-days` (kept as the record) and nothing changed on either app; see
"#411: `add_next_class` with `unit` and `days`, measured and parked" above. #440
settled it on 2026-10-07: the schema stays at course and section, and an empty
call runs on both apps — "#440: `add_next_class` keeps two arguments; units and
counts answered in code".)* "Add the next class page" is a card and
never meets the rule. "Changes pages" is this app's own list of writes, because the
schemas the server hands out carry no read-only flag. A call naming no course
answers `wording.noCourseNamed` from `AssistWorkspace.Course`.

**#193 — the trap at the server, and the choice made there.**
`ScheduledDeploy.ReadTheMoment`'s lenient step reads a bare `"06:30"` as TODAY,
silently. The app's calls are settled into whole moments in the agent (card
path and model path, one clock: `Today` + `Now` + `TimeZone`), so they cross
already whole. `plantoir-mcp` REFUSES a bare time, matching the mac's
`--mcp-stdio`, which "deliberately settles nothing" (above). The first draft
settled it in the server instead — forgiving, and a divergence — and was
reversed. The scheduled card now asks `wording.scheduleQuestion`, chosen by the
tool's NAME (#260), and the immediate card says "This happens now."

**#281 and #288 — transcript only.** `AssistCardCommand.Time.cs` is a port of
the mac's frame, `TimeOfDay`, `askedOutright`, `respellingReading` and its
`DayPart` table, one reading behind the question and the spelling so a sentence
is never both. Both replies return before anything is appended for the model.
The must-fail for that is the damaging direction itself: appending the
teacher's "deploy at 6:30" and the question "for context" turns
`TimeAskedInCodeTests` red because the next request carries "6:30".
`onlyDifference` is decided by running the matcher and comparing the MOMENTS.

**#261 — read by name, not by folder.** Since #309 a task's name carries its
folder, so `Schedule` replaces exactly the task named `NameFor(code, section,
folder)` (`/Create /F`) plus this folder's pre-#309 task. `For()` finds tasks
through the folder their JOB names, and a task whose job cannot be read belongs
to no folder there — yet is still overwritten. `WhatSchedulingReplaces` asks
by name first; the must-fail (asking `For()` alone) turns
`ADeployWhoseJobCannotBeReadIsStillNamedBecauseItIsReadByName` red. Another
folder's task for the same code is a different task and is neither replaced nor
named — the mac's #237, closed here by construction. A refused `/Create` leaves
the old task, so the failure sentence says it "still stands"; "turned off" is
recorded only if it has actually gone.

**Rejected, so nobody proposes them again.** Settling a bare time in the server
(above). Folding the echo into "answer was cut off" (that answer finished).
Steering any of this with a tool description (the measured precedent is in
"Steer the model with code"). Splitting steps 6–9 into four commits: they share
one frame and one settler, and the plan pairs #260 with #193.

## Sharing unit plans is not an assistant tool (#709)

No tool shares a course's unit plans, for the local assistant or an MCP
client, and the tool surface did not move for #709 (`scripts/test_tool_surface_digest.py`
stays green). Sharing is the teacher's act, from the Planning tab's share bar,
and the `plantoir-unit-planning` skill tells an outside assistant to point the
teacher there and never to share or deploy a plan itself.

## Setting up an outside assistant (#855)

**What it is.** Settings ▸ Other Assistants lists GitHub Copilot, Claude Code
and Codex (in that order: GitHub's plans page says every plan includes
Copilot), each with what is true of it now and one next step. It is reached
two ways since #990: the pane's own tab, and Revise With ▸ Set Up an
Assistant…, last in every Revise With submenu (ruling 3 made it three, with
Help ▸ Set Up an Assistant…, which Russell's ruling Q10 of the HIG review
removed). The menu item opens the pane and sets up nothing itself. **Revise With
is now always drawn** (ruling, 2026-11-13): a teacher with no assistant at all
sees it holding the one set-up item. Until #855 a teacher with none saw no
sign that any existed (`outsideAgents.hiddenWhenNotInstalledWhy`, rewritten).
Each door's own item is still hidden while its tool is missing. On a course
kept for reference the row's context menu still draws no Revise With.

The contract is `contracts/app-rules.json` → `outsideAgents.setUp`: the three
recipes, the child's environment, the record, every sentence, the state cases
and the never-cases. `installedOnlyWhenAsked` replaced `neverInstalled`, and
`neverProbedForSignIn` was narrowed (the door still never asks; the pane asks
after a set-up, after a sign-in and on Check Again, keeping the exit code
only). The quit rule is `shared-rules.json` →
`quittingWhileWorkIsUnderWay.whileAnAssistantIsSetUp` and its three cases.

**How a set-up runs** (`SetUpRunner`, `mac-app/QuartzTeachers/Models/SetUp/`):

1. Every host the set-up downloads from is asked first (an HTTPS HEAD; any
   answer counts, a failure to connect does not), so no connection is told
   apart from every other failure without reading any output (plan review
   M2). The sentence names a school network, because on a filtered network
   Safari works and "check your connection" reads as false.
2. The maker's own documented set-up is fetched by Plantoir through
   `URLSession` (so the Mac's proxy settings apply), following redirects only
   to addresses that start with one of the recipe's `allowedAddresses`
   (scheme, host and path, review L4), dot segments resolved first. By whole address, not host, since the
   implementation review: `raw.githubusercontent.com` serves any GitHub
   user's files, so only `/github/copilot-cli/` on it is GitHub's. All three
   documented addresses redirect (measured 2026-11-13).
3. Before anything runs, Plantoir looks at the home folder (which of the
   recipe's `removes`, and the folders above them, exist; the bytes of every
   shell start-up file) and writes the record with state `installing` and
   that snapshot (review M3). A quit, a crash or a power cut then leaves a
   record the next launch settles: complete and the maker's, it is
   completed; otherwise what it added is taken away.
4. It runs with an environment Plantoir builds from nothing (`HOME`, `USER`,
   `LOGNAME`, `TMPDIR`, `LANG`, `PATH=/usr/bin:/bin:/usr/sbin:/sbin`, `SHELL`
   from the account record, plus Codex's `CODEX_NON_INTERACTIVE=1`), in a
   session of its own (`POSIX_SPAWN_SETSID`) so there is no controlling
   terminal, with standard input, output and error on `/dev/null` and every
   inherited file closed (review H3). The output is never read or kept.
5. Afterwards it looks again and records what appeared and, for each start-up
   file, the exact block appended at its end (or that it changed in place,
   which Remove never edits). Then every program the recipe names is checked
   against the maker's full Developer ID requirement (identifier, team, and
   the two Developer ID certificate fields), every page hashed. Any failure
   takes away exactly what that run added.

**What the check proves** (review M1), so nobody later writes "verified before
it ran": it runs AFTER the maker's set-up, and for Claude Code after the
maker's own program has run (its bootstrap downloads the program, checks a
SHA-256 from the same host and runs `claude install`). GitHub's script
installs with no checksum at all when its checksum file fails to download.
So the signature check is the one check every route gets, and it proves the
program Plantoir then offers is the maker's and unaltered.

**Remove** takes away only what the record lists and the recipe's `removes`
allow (a damaged record never deletes anything else; tested), never `keeps`
(sign-ins and settings), writes a start-up file back through a link so a
dotfile manager's link survives, and takes away created folders only when
empty. Removing Codex takes away its start-up line, which may be what made
`claude` or `copilot` work in the teacher's own Terminal; Plantoir itself is
unaffected (it searches `~/.local/bin`), and Plantoir adds no start-up line
it was not asked to add (review H4). Help says so.

**Sign-in** is the maker's own, in a window opened the way the doors open
theirs (a `.command` handed to iTerm or Terminal through LaunchServices). The
script writes the sign-in's exit code, and nothing else, to
`sign-in-<key>.result`; Check Again reads it and, for Claude Code (`claude auth
status`) and Codex (`codex login status`), asks the maker's signed-in
question, keeping its exit code. GitHub documents no such question, so
GitHub Copilot's ready sentence says its sign-in finished, not that the
account can use it (review M6).

**Measured, 2026-11-13, this Mac (Apple silicon), with stand-ins only** (the
owner's own tools are installed here, so no maker's set-up was run): a
stand-in shaped like Codex's set-up, run through the real runner (compiled
standalone in a scratch home, and as `SetUpRunnerTests`), with
`GITHUB_TOKEN`, `PREFIX`, `VERSION`, `CODEX_INSTALL_DIR` and `ZDOTDIR` set in
the parent: the child saw only the built names (plus the shell's own `PWD`,
`SHLVL`, `_`), found no terminal even under a real one, and every case
passed (zsh, bash, empty shell, a linked `.zprofile`, a block already there, a
failure, an unsigned program, a set-up that left nothing, too long (stopped at
2.0 s with its background child gone), Stop (1.0 s), no connection, a damaged
record). **Must-fail:** the same runner with `POSIX_SPAWN_SETSID` removed, run
under a real terminal, opened `/dev/tty` and was still waiting after 20 s;
with it, the child found no terminal and went on at once. A Swift compiler
crash met on the way: the `async` form of
`urlSession(_:task:willPerformHTTPRedirection:newRequest:)` crashed SILGen
(Xcode 27), so the guard uses the completion-handler form.

**Not established, and only a hand test shows:** a real set-up of each on a
clean macOS account; each real sign-in; what each sign-in window asks; a
school network (a child `curl` does not use macOS's proxy settings or a PAC
file, and whether it trusts a school's TLS-inspection root is unknown); an
Intel Mac; security software that ends a program on its first run (it reaches
the teacher as `failedOther`, with the exit status on the trail).

**Rejected:** downloading the programs into Plantoir's own folder (Claude
Code's updater installs into `~/.local/share/claude` anyway, and pins mean a
release a week); bundling them (Claude Code's licence grants no
redistribution; about 650 MB); typing the command into a terminal (an
Automation prompt, focus stolen, polling); a managed setting for school IT
(Russell: no); parsing the set-up's output; checking the signature on every
activation (up to 2.3 s each time Plantoir comes to the front); npm routes
(the Mac carries no Node, and two of the three npm packages only fetch the
same native program).

**One set-up at a time, app-wide** (implementation review finding 1,
measured): two that overlap each snapshot the start-up files at their own
start, so a line Codex added during Claude's run was recorded by both, and
Remove of Claude took Codex's line away. While one runs, every other row's Set
Up and Try Again are unavailable and say why (`wording.oneAtATime`); queueing
was rejected, since a set-up starting later is an offer the teacher did not
make at that moment. Remove also leaves a block another entry records too
(`SetUpRemoval.profileBlocksShared`), so a record made before this rule is
safe as well. Remove is unavailable while a set-up runs, and Set Up and Try
Again wait until the launch's settle of cut-short set-ups has run, so the two
settles cannot race (fix review 6). **Both this rule and the record's lock
hold within ONE running copy of Plantoir**: a second copy running at once
(working-on-plantoir/03-toolchain-and-its-traps.md, Trap 2) can still overlap a set-up or lose a write. Rejected for
now: an advisory `flock` on the set-up folder, which would cover two copies;
a second copy is a developer's situation, not a teacher's.

**A record that cannot be read is never written over** (finding 2, measured:
one entry with a state this version does not know made the whole record load
as empty, and the next write kept only the new entry, so Plantoir's own copy
became "set up outside Plantoir" with no Remove). Every write now refuses
when the record is there and unreadable (a set-up then runs nothing); the
pane moves it aside as `record-unreadable-<seconds>-<id>.json`, writes the
trail line `outside assistant set-up record set aside`, and shows each
program it found AT THAT MOMENT with no entry as `recordUnreadable` (kept as
`found-when-set-aside.json`; a copy the teacher sets up later is theirs,
fix review 2) ("Already set up. Plantoir
couldn't read its note…"). Every read-change-write is one step under one
lock: 40 stores finishing together kept 40 of 40, against 6 of 40 before.

**Try Again on a set-up cut short settles it first** (finding 5), so the new
run's snapshot does not count the earlier run's files as the teacher's.

**Quit Anyway ends the set-up before the app goes** (finding 4): `stopNow`
asks it to end, polls up to `quitGraceMilliseconds` (500) for it to go, then
ends its whole process group outright, unless the set-up has already been
reaped (its number may by then belong to something else). `stop()`'s later outright end is a
task a quitting app never lives to run; measured with a stand-in that
ignores the request to end: after `stop()` it was still running 1 s later,
after `stopNow()` it was gone. The question had its own first button,
Finish Setting Up (Russell, 2026-11-13 evening), until #987: since then
both quit questions say Cancel, which answers Escape and keeps working, and
no button is the default (`quittingWhileWorkIsUnderWay.buttons.titlesWhy`);
Quit Anyway is unchanged.

**The menu item is "Set Up an Assistant…" in Revise With and in Help**
(Russell, 2026-11-13 evening): "Another" read wrongly when none is set up;
a title that changes with the state was rejected.

**What a second kind of set-up reuses, and what it must add** (finding 3;
the two programs a printed handout needs, planned after #855). It REUSES
`SetUpRecord` (the before-and-after snapshot, the record written first, the
exact Remove, `kind` to keep the two apart, the unreadable-record rule and
the lock), the process handling in `SetUpRunner` (`run`, a session of its
own, the time limit, `stop` and `stopNow`), `childEnvironment`,
`SetUpNetwork.answers`, and the quit wiring (`SetUpsUnderWay`; its
`settingUpSeveral` says "assistants" and needs a word for the handout
programs). It must ADD: an identity checked by SHA-256 rather than a
Developer ID (`ProgramIdentityChecking` and `SetUpRecipe.Program` know only
identifier and team), a download-verify-unpack step beside `perform`'s
"fetch the maker's set-up and run it" (which caps a fetch at 2 MB and always
runs it with an interpreter), and an optional follow-on download. Sign-in,
the pane and the wording are the assistant layer (`AssistantSetUp`,
`AssistantSetUpCentre`, `AssistantSetUpWording`).

**The trail:** `outside assistant set-up opened` (from where),
`… set-up record set aside`, `… set-up started`, `outside assistant set up` (with seconds),
`outside assistant could not be set up` (why, with seconds),
`… set-up settled`, `… sign-in opened`, `… sign-in checked` (exit codes
only), `outside assistant removed` (counts). No path, account or output.

**The local assistant and the MCP surface are unchanged**: no tool, schema,
description or prompt byte moved, and no tool can set up or sign in.

**No test starts a real assistant (#1242).** `AssistantNeverStartedScanTests`
reads the tests' source and goes red for one that names a door's `open` or
`launchTerminal`, or makes an `AssistantSetUpCentre` without an `openWindow`
and `dependencies` of its own: left out, they are the real ones. Nor does a
test name `AssistantSetUpCentre.shared`, or a window test an assistant's menu
item.

### On Windows (#903): the engine

`windows-app/Plantoir.Core/Models/SetUp/` is the same engine: `SetUpRunner` (the contract's steps, in order), `SetUpRecord`,
`AssistantSetUp` (the catalogue and the state rule), `AssistantSetUpWording`
and `AssistantSetUpCentre` (what a pane shows and presses). Everything outside
the home folder is behind `ISetUpWorld`, so the tests run no program and touch
no network. What differs from the mac, all under `onWindows` in the contract:

- **The makers' Windows set-ups** are PowerShell files (`claude.ai/install.ps1`,
  `chatgpt.com/codex/install.ps1`), saved as they came and run by Windows
  PowerShell with a console that has no window, an empty input, and an
  environment built from the account and Windows. `irm … | iex` is not used:
  Plantoir fetches the file itself, so the redirect rule holds.
- **One job object holds the set-up and all it starts** (`LauncherTree.Hold`).
  .NET cannot start a program inside a job, so the command waits for a line on
  its input, sent once it is held. Stop, the time limit and a quit end the job at
  once, with no request first: Plantoir takes away what a stopped run made, so
  the set-up has nothing of its own to tidy.
- **There are no start-up files.** OpenAI's set-up adds its folder to the
  account's own search path instead; the record holds that one part, and Remove
  takes it out and leaves the rest as written (`%NAME%` included).
- **The identity is the Authenticode signer's organisation**, by the Copilot
  door's own check: `Anthropic, PBC`, `OpenAI OpCo, LLC` and `GitHub, Inc.`, read from the
  released x64 programs on 2026-12-25.
- **The Codex door also looks in `AppData/Local/Programs/OpenAI/Codex/bin`**,
  where OpenAI's set-up puts it: a Plantoir already open does not see a search
  path changed after it started.
- **GitHub Copilot is GitHub's own program and nothing else** (Russell, ruling
  245.2, 2026-12-25). GitHub has no set-up for Windows, and its WinGet package
  also puts PowerShell 7 on the PC. So Plantoir downloads the archive from
  GitHub's newest release, checks it (below), unpacks `copilot.exe` alone in its work folder, checks
  GitHub's signature there, and only then moves it into `.local/bin` (never over
  a file already there) and starts it
  once with `--version`: the first start unpacks the program into
  `AppData/Local/copilot`, which is then this set-up's, so Remove takes it too.
  That start's settings folder is Plantoir's work folder, so the teacher's
  `.copilot` is not made. No search path entry is added, as on the Mac.
  Tried on the PC first, as an ordinary user with no PowerShell 7: it starts
  under Windows PowerShell 5.1 and adds nothing to the registry, the search path,
  Program Files or ProgramData (`agents[copilot].onWindows.measured`). It
  updates itself in the same two places, and leaves the older program (210 MB)
  beside the new one as `copilot.exe.old-<number>-<number>`, since Windows does not delete a
  program that is running. The record cannot name it, so the recipe does
  (`programs[].updatesLeave`), and Remove takes it with the program; a file of
  any other name, such as `copilot.exe.old-mine`, stays.
- **Copilot's archive is checked before it is opened** (2026-12-27,
  `archive.checksums`). GitHub publishes `SHA256SUMS.txt` beside the archive in
  each release. Plantoir reads it first, at every set-up, so no value is kept in the
  app or the contract and none goes out of date; with no line for the archive,
  nothing is downloaded (GitHub's own set-up for the Mac goes on without the
  check). An archive that differs is never opened: the download goes, and the row
  says `setUp.onWindows.wording.failedNotAsPublished`. The checksum comes from the
  same host as the archive, so it proves a whole download, not whose program it is;
  the signature check still answers that. The Mac runs GitHub's own set-up, which
  makes the comparison itself, so this end is a PC's alone. For Claude Code and
  Codex, each maker's own Windows set-up compares its download with a checksum
  before it uses it (both read that day).

**Measured, 2026-12-26** (a Windows 11 arm64 virtual machine, an ordinary
account): GitHub Copilot set up by this engine in 14 s, answering `--version`
(1.0.129). In a second run 1.0.128 was put in its place and told to update, which
left `copilot.exe.old-10940-1798265914153` (206 MB). Remove took everything. The home folder's listing was then as
before but for Plantoir's own `set-up\record.json`. No sign-in was made.

**Not measured:** Anthropic's and OpenAI's set-ups have not been run on a PC
by this engine. The hidden run itself
is tested with PowerShell lines of the tests' own (`HiddenSetUpRunTests`);
reading and writing the account's real search path has no test.

### On Windows (#903): the pane and the menu item

File ▸ Settings… ▸ Other Assistants (`Views/OtherAssistantsSettingsPane.cs`)
draws `AssistantSetUpPane`'s rows, which are the mac's: the state's sentence,
its buttons in the mac's order, the line under a row that waits. One centre,
`App.AssistantSetUps`, outlives the Settings window, so a set-up goes on when
Settings closes and is shown when it opens again.

- **A bar, not a spinner**, while a set-up runs. Microsoft, Progress controls:
  the indeterminate bar "shows that an operation is underway, does not block user
  interaction with the app, and its completion time is unknown."
- **Remove is greyed while it cannot work**; the mac leaves it out. The contract
  (`oneAtATime`) says only "unavailable".
- **GitHub Copilot's row comes first**, as on the mac.
- **Revise With ends with Set Up an Assistant…**, after a divider, in both
  subject menus and on every live row. A row leaves Revise With out while every
  assistant this PC has must wait (#1014), as on the mac.
- **Show Me How** opens the web copy of Help at `set-up-assistant`.
- **Quitting** names a set-up under way (`setUps`), and `App.QuitTime` ends it;
  the next launch settles it before the pane offers anything.
- **The window test** runs the real engine against `PretendSetUps`, a Debug
  build's stand-in for the network, the programs, the signatures and the search path.

## "Undo that" is Edit ▸ Undo, "redo that" is Edit ▸ Redo (#899 u7-16)

Russell, 2026-11-13: "If the assistant receives an undo that, it should be like pressing undo in the menu. Same with redo." On the Mac, `undo_last_change` in the built-in assistant's window goes through `AssistToolRunner.editUndoFromThisWindow`, which `AssistSession` sets to `EditUndoCommandsModel.chooseFromTheAssistantWindow`. That call reads the list of the window's own working folder (Round 24), never the front window's, and never the window's own text field. It acts on the newest step, whoever made it, and goes through the same path as the menu (`moveTheJudgedStep`). The window shows the menu item's title when the step moves. When the menu refuses, the window shows the menu's own words in its chat line, with no alert on top. The preview is neither stopped nor rebuilt, as with the menu (Round 26).

"Redo that", and "put it back" when the previous turn in this window was an Undo, are matched before the model is asked (`AssistCardCommand.isARedo`, `contracts/assist-cases.json` → `redoThat`). They run Edit ▸ Redo, and nothing goes into the model's messages. This is the one exception Russell allowed (2026-11-14) to the assistant's frozen surface: no tool, description, schema or prompt byte changes, and `AssistUndoIsEditUndoTests` pins that with a hash. The outside assistants keep their own `undo_last_change` and `AssistChangeHistory` (Round 27 number 5). Windows' copy is #949 E5 (documentation 12, "What Windows has built: the Edit menu's Undo and Redo").
