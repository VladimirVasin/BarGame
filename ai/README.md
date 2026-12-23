# AI memory index

[`AI.md`](../AI.md) owns source order.
[`tools/docs-budget.json`](../tools/docs-budget.json) defines budgets;
`python tools/check-docs.py` checks them and this table.

| File | Type | Budget | Purpose |
| --- | --- | --- | --- |
| `development-tools.md` | state | 6000 | CLI, silent Play, captures and profiling |
| `performance-standard.md` | canon | 10000 | First use, frame cost and measurement |
| `graphics-tasks.md` | note | 13000 | Graphics queue |
| `windows-build-optimization-plan.md` | note | 16000 | Desktop build/cache/package workflow |
| `player-collision-audit.md` | note | 24000 | Player mesh/collision contracts |
| `prompt-templates.md` | entry | 6000 | Workflows, FAST default |
| `project-overview.md` | entry | 9000 | Baseline, owners and scope |
| `current-world.md` | state | 208000 | Detailed current gameplay/MVP catalogue and deferred scope |
| `project-audit-2026-10-28.md` | note | 24000 | Audit findings and focused evidence |
| `audit-remediation-plan.md` | note | 16000 | Twelve accepted repair packages and measured outcomes |
| `world-location-update-plan.md` | note | 30000 | Location audit/update queue and acceptance |
| `city-arch-shelter-plan.md` | note | 18000 | Seven days under the arch |
| `city-multilevel-plan.md` | note | 16000 | Four-stage coastal terraces/navigation/map plan |
| `village-life-plan.md` | state | 12000 | The accepted four-part village household update; all four parts are implemented |
| `village-narrative-plan.md` | note | 40000 | Place inspections/families, shared camera/text, acceptance |
| `city-lighting-plan.md` | note | 8000 | Nine City lighting stages and acceptance |
| `city-texture-plan.md` | note | 8000 | Nine City material stages and acceptance |
| `world-joint-plan.md` | note | 12000 | Fourteen world joint stages and City inventory |
| `location-integrity-standard.md` | canon | 9000 | Location acceptance |
| `bar-dialogue-plan.md` | note | 64000 | Bar speech contract, paired conversations and Russian phrase bank |
| `karaoke-plan.md` | note | 6000 | Free live voice, hall attention, camera shots, drunken pitch drift and focused acceptance |
| `systems-map.md` | index | 44000 | System index: guarantee, key files and status |
| `architecture-notes.md` | canon | 570000 | Accepted technical decisions and the exceptions the bibles allow |
| `debug-log.md` | state | 8000 | Structured diagnostics format, events and support workflow |
| `player-art-spec.md` | canon | 32000 | Locked player design for the 3D production hero; the 2D atlas contract it once held is retired |
| `contextual-animation-standard.md` | canon | 8000 | Hero rig, contextual actions, handoffs and tests |
| `speech-authoring-standard.md` | canon | 8000 | RU lines, cast, Qwen takes and checks |
| `speech-presentation-standard.md` | canon | 4000 | Bubbles, subtitles, playback and cleanup |
| `item-interaction-standard.md` | canon | 6000 | Mandatory keyed prompts, shared 3D pickup/receipt screen, single credit, input and cleanup |
| `visual-effects-standard.md` | canon | 6000 | Scene effects and post |
| `surface-texturing-standard.md` | canon | 7000 | Scale, joints and finish |
| `bartender-spec.md` | canon | 13000 | Default NPC bartender, shared service rig and contacts |
| `city-zones-art-bible.md` | canon | 473000 | Binding form/material/light/sound; §16 holds nine acceptance checks |
| `city-story-bible.md` | canon | 305000 | Binding meaning; §6 exception registry, §16 laws, §21 text register |
| `work-log.md` | ledger | 563000 | Implementation ledger, one entry per date |
| `tutorial-scenario.md` | state | 5000 | Vertical-slice walkthrough; covers three of the nine gameplay roots |
| `release-notes.md` | ledger | 211000 | Player-visible milestone notes, one entry per date |
| `archive/` | — | — | Retired snapshots, outside budget checks |

## Status terms

These four terms are the only statuses used anywhere under `ai/`.

- `Current`: verified in the repository.
- `Partial`: implemented, but a named part of that item's own intent is
  missing; the gap must be stated where the status appears.
- `Planned`: intended but not implemented.
- `Deferred`: explicitly outside the present milestone.

`systems-map.md` restates this table because it is the heaviest user of it.
Do not introduce a fifth term.

## Retention

Retention follows byte budgets rather than a calendar window;
`python tools/check-docs.py` enforces it.

**Everything is bounded by bytes, and the type says how you write.**

- **`ledger`** — `work-log.md`, `release-notes.md`. Append-only, newest first.
  **One entry per date.** A second session on the same day extends that day's
  entry rather than adding another; a later correction rewrites the day it
  corrects. An entry states what changed, why it was not obvious, and the name
  of the check that proved it — not durations, pass counts, sample sizes, paths
  under `TestResults/` or `Captures/`, or which suites were skipped. Caps:
  `3000 B` per work-log entry, `2000 B` per release note.
  Archiving is triggered by **size, not the calendar**: once the file passes its
  budget, move whole dates — never split a date — into
  `archive/<file>-<YYYY-MM>.md`, verbatim, until the file is back under its
  floor. Keep the archive pointer at the top and bottom. Never rewrite or
  summarize an archived entry.
- **`state`** — `current-world.md`, `README.md`, `tools/README.md`,
  `debug-log.md`, `tutorial-scenario.md`, `village-life-plan.md`. These describe
  the world **as it is now**. A change to reality is a rewrite of the affected
  paragraph, never a paragraph placed beside it. The budget is what makes this
  real: to add, you must delete.
- **`canon`** — both bibles, `architecture-notes.md`, `player-art-spec.md`,
  `bartender-spec.md`, `contextual-animation-standard.md`. Grows only by
  decision. **Superseded text is deleted, not marked** — git holds the history,
  and a decision kept beside the one that replaced it is how one fact came to
  have four different values at once. Section numbers, cited `###` titles and
  the story bible's §6 registry dates are frozen: code cites them, so the
  checker refuses to let them move.
  **One entry is one decision.** Writing a later decision inside an earlier
  entry is an error: it produces a thread in which a reader cannot tell which
  clauses still stand — one entry had grown to eleven decisions and 16 KB that
  way. Promote it to its own entry and delete whatever it supersedes.
  Entry *length* is only a warning, and deliberately so: these entries are
  dense measured contracts other code depends on, and a measurement found just
  7% of the long ones to be narration. There is nothing to squeeze, so the file
  budget is what bounds the register, not a per-entry cap.
- **`index`** — `systems-map.md`. One row per system, cells to one or two
  rendered lines, only the four statuses above.
- **`entry`** — `AI.md`, `AGENTS.md`, this file, `project-overview.md`,
  `prompt-templates.md`. Read every session, so small by definition.

A document that only grows has the wrong type or the wrong budget. Fix that,
rather than raising the number.

## Workspace retention

Everything gitignored is declared in
[`tools/workspace-budget.json`](../tools/workspace-budget.json) and enforced by
`python tools/check-workspace.py`. A path is `never`, a `retain` window in days,
an `idle` window for a regenerable cache, `declared`, or `allowed`. Missing rows
fail. The sweep checks active processes and refuses busy worktrees.

`Captures/` is temporary (`never`): generate what the current task needs, review
it, then delete all frames, videos, reports and staging at task completion.
Recapture when needed; do not keep evidence sets or cite them as durable
references. Reusable tools belong in `tools/`; record named checks in the log.

`TestResults/` and `Art/` remain `declared`; document references protect them
from the sweep. Art contains authored, non-reproducible assets.
