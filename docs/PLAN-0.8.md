# Outer Files 0.8 plan

Status: agreed before implementation (2026-12-28). Target server: Jellyfin 12.4, .NET 10 (`net10.0`).

## Goals

1. Remove the metadata-only folders that organize leaves behind, without deleting anything: move them
   to the existing `<library>/.outer-files-trash/<timestamp>/` quarantine with a journal and Undo.
2. Make the embedded UI usable for routine management: one admin page with tabs, search-first metadata
   selection, an explicit numbering mode, responsive file rows, plan summary with inline confirmation,
   stale-folder cleanup, and journal actions without browser `alert`/`confirm` dialogs.
3. Fix the provider-id carry-over between loose movies that share one library folder.

## Functional changes

### Stale-folder cleanup

A folder is **stale** when it is a direct child of a library root (not a dot-folder, not a symlink) and
inside it there is no video, audio or subtitle file — only Jellyfin/plugin metadata (`.nfo`, images,
`.json`, `.svg`) or nothing at all. Unknown files make a folder non-stale: the plugin never moves anything
it does not recognize as metadata.

- Domain rule (`Domain/Cleanup/StaleFolderRule.cs`): pure classification of a file list by extension;
  covered by unit tests.
- New plan operation `MoveDirectory(Source, Target, Reason)` in `Domain/Plans` (inverse is a directory
  move back, validated like `MoveFile`, executed by `PlanExecutor` only when the target is free).
- `StaleFolderService` in the plugin:
  - `Find()` walks library roots top level, returns `StaleFolder(Root, LibraryRoot, Name, Files, Bytes)`.
  - `PlanAsync(paths?)` re-scans, selects all stale folders or the requested paths, builds one plan per
    run: `CreateDirectory <library>/.outer-files-trash/<yyyyMMddTHHmmss>` + `MoveDirectory` for every
    selected folder, validates it with `PlanValidator`, stores the plan in a session and returns a
    `StalePlanView` (hash, moves, conflicts, totals).
  - `ApplyAsync(sessionId, hash)` applies the reviewed plan through `PlanExecutor` under the
    `OperationGate` with journal kind `cleanup`, queues a library scan and drops the session.
  - Undo reuses the existing journal undo path; cleanup journals are shown in the Journal with Undo.
- API (`CleanupController`, admin only):
  - `GET /OuterFiles/Cleanup/Stale` → stale folders.
  - `POST /OuterFiles/Cleanup/Plan` `{ Paths? }` → `StalePlanView`.
  - `POST /OuterFiles/Cleanup/Apply` `{ SessionId, Hash }` → `ExecutionResult`.

### UI bug fix

- In the organize page the provider-id field is re-filled from the new analysis whenever the release
  key (`Root` + `Stem`) changes, not only when `Root` changes; two loose movies in one library folder
  can no longer inherit the previous movie's ids.

## UI/UX direction (Material 3 base, Jellyfin tokens)

The plugin lives inside the Jellyfin 12 web client, which itself uses Material 3 layout conventions and
`--jf-palette-*` CSS variables. Base system: **Material 3** for spacing, breakpoints, panel count and
state layers; identity/colours come from Jellyfin theme tokens with light/dark-safe fallbacks, and the
native `emby-*` controls stay in use.

Tokens used in `Configuration/appPage.html`:

- spacing: 4, 8, 12, 16, 24, 32, 48 px (`--space-1` … `--space-7`), 8dp scale;
- breakpoints: compact `< 600px`, medium `600–839px`, expanded `>= 840px`; content max width `1168px`;
- touch targets at least 44px; line length at most 60–80ch;
- colours: `--jf-palette-background-paper`, `--jf-palette-text-primary`, `--jf-palette-text-secondary`,
  `--jf-palette-divider`, `--jf-palette-primary-main`, `--jf-palette-error-main` with fallbacks;
- cards, buttons and inputs use Jellyfin's own classes (`emby-button`, `emby-input`, `emby-select`,
  `emby-checkbox`) plus local layout classes only.

Structure:

- One page (`OuterFiles`, also served under the old `OuterFilesOrganize` page name) with a header
  (title, plugin status summary, Refresh) and a tab bar: **Organize**, **Stale folders**, **Settings**,
  **Journal**. The separate main-menu entry for Organize is removed; the single admin page keeps one
  menu entry.
- Organize is a list-detail workspace: candidates on the left/top, analysis and plan on the right/below;
  at compact width it becomes one column.
- Analysis: metadata search first (title/year → hit cards → selection fills ids), provider ids in a
  collapsible "Advanced ids" field, numbering mode as three explicit choices (As named / Absolute
  numbers / Match by titles) with one Recalculate action, source provider picked in the same panel and
  saved automatically on change.
- Files: responsive rows (grid on desktop, stacked cards on compact) with labels, no horizontal page
  scroll; problem rows carry text + colour, not colour only.
- Plan: summary counts (moves, trash, left in place, conflicts), grouped list, inline confirmation
  panel with the trash-folder option and Kept-folder warning; Apply/Plan/Undo disable while busy.
- Journal: cards/rows with state, kind, steps, Undo with inline confirmation and result text.
- Stale folders: list with checkboxes, select all, size/file counts, "Plan move" → inline plan summary
  → "Move to trash", empty state, and a link to the Journal for Undo.
- Settings: grouped cards for Link mode, Episode recognition, Organize templates and Last link run;
  inline saved/error status, no separate alert for routine success.
- No `window.alert`/`window.confirm`; inline status regions with `role="status"` / `role="alert"`.
- Keyboard/labels: every input has a label, tables/lists use semantic rows, focus stays on the
  triggering section after updates.

## Tests and acceptance

- Domain tests: stale-folder rule (metadata-only, empty, video/audio/subtitle/unknown files).
- Executor tests: `MoveDirectory` apply/undo/retry/no-overwrite/outside-root.
- Service tests: find, plan hash, apply + undo to the identical tree, library scan queued, stale list
  after apply is empty.
- Existing test suite stays green; `VersionConsistencyTests` must see 0.8.0.0 in both places.
- Live: release `v0.8.0` → manifest has `0.8.0.0` with matching MD5; Jellyfin shows Outer Files
  `0.8.0.0` Active; `/OuterFiles/Cleanup/Stale` returns the current stale list (empty after cleanup);
  a reversible test folder is planned, moved to `.outer-files-trash`, verified and undone.
- Workspace docs updated (AGENTS.md, pitfalls/runbook/report).

## Out of scope

- Localisation of plugin strings (the repo and UI stay English in 0.8).
- Automatic scheduled stale cleanup (cleanup stays an explicit admin action).
- Changing Jellyfin's `SaveLocalMetadata` setting (documented cause of recreated `.nfo` folders).
