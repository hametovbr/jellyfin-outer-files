# Jellyfin Outer Files

A Jellyfin 12.4+ plugin for libraries filled straight from torrents.

![Outer Files](thumb.png)

| Mode | When | What it does |
|---|---|---|
| **Link** | automatically, after every library scan | Audio and subtitle files stored in sub folders of a release show up as regular external tracks, with language, studio as track title and a signs (forced) flag. Media folders are not touched. |
| **Episode recognition** | always on (can be switched off) | Release names Jellyfin misreads get correct season/episode numbers. |
| **Organize** | on demand, per release | Pick a release, check how files map to episodes, review the plan, apply. Folder, videos and every related file are renamed to one Sonarr-style scheme. Every change is journaled and can be undone. |

## Link mode

Jellyfin only finds external tracks next to the video, named like the video. Releases keep them elsewhere:

```
Show [2023][BDRip]/
├── [VCB-Studio] Show [01][Ma10p_1080p][x265_flac].mkv
├── EN Subs/[VCB-Studio] Show [01][Ma10p_1080p][x265_flac].en_CR.ass
├── RU Sound [Anilibria]/[VCB-Studio] Show [01][Ma10p_1080p][x265_flac].ru_Anilibria.mka
├── RU Sound [Anilibria]/надписи/[VCB-Studio] Show [01][Ma10p_1080p][x265_flac].ru_signs_CR.ass
├── RUS Sound/ForceMedia/…mka          ├── Sounds/Wakanim/…mka          ├── Rus Sub by A-D Team/…ass
```

The plugin matches a track to a video **by name, the way Jellyfin does for adjacent files**, but across the
whole series or movie folder: the track name equals the video name or continues it with a dot. Language,
studio and signs come from the folder chain and the name suffix (`RU Sound [Anilibria]` → rus/Anilibria,
`Rus Sub by A-D Team` → rus/A-D Team, `надписи`/`signs` → forced, `.en_signs_CR` → eng/CR/forced).
Subtitles with no language in any name are recognised from their text; audio without one gets the default
language from the settings.

For every video the plugin keeps symlinks with Jellyfin-readable names
(`<video>.Anilibria.rus.mka`, `<video>.CR.forced.eng.ass`) in the item's **internal metadata folder**
(`<config>/metadata/library/xx/<id>/`), a folder Jellyfin itself scans for external tracks. Jellyfin probes
them like any adjacent file. The links are reconciled after each scan: new tracks get links, removed tracks
lose them, nothing else is touched. Media folders stay exactly as they are.

**Fonts** (off by default): `.ass` subtitles often come with a `fonts/` folder. Jellyfin has no per-item
fonts, only a global fallback font folder (Dashboard → Playback → Transcoding). With *Collect fonts* on, the
plugin links every .ttf/.otf/.woff/.woff2 from release font folders into its own folder and registers it
there, if that setting is empty or already the plugin's. The web player then renders styled subtitles with
the intended fonts. Jellyfin loads at most 20 MiB of fallback fonts.

## Episode recognition

Jellyfin parses episode numbers from the full path, so folder names leak into numbers. The plugin confines
Jellyfin's path-unaware expressions to the file name and adds rules for common release names:

| Name | Jellyfin alone | With the plugin |
|---|---|---|
| `Show [2023][BDRip]/[VCB-Studio] Show [07][…].mkv` | E2023 | E7 |
| `Show (Сезоны 1-3)/JN.16.Title.avi` | S1E3 | unnumbered (fix with organize) |
| `[Henshin]_K-ON!_07_(BD_x264_1920x1080_FLAC).mkv` | — | E7 |
| `Hunter_X_Hunter_[61_of_62]_[ru_jp].mkv` | — | E61 |
| `Show 08 [BDRip 1920x1080 x264 FLAC].mkv` | — | E8 |
| `Show TV-2 - 10 (WEB-DL 1920x1080).mkv` | E2 | S2E10 |

The rules are installed into Jellyfin's naming options at start-up **only after a self-test on the
server's own parser**; switching the setting off restores Jellyfin's rules immediately. Measured on a real
library of 4365 videos: only the intended 197 files change. After each scan, episodes still carrying a
number that is known to be wrong are refreshed so Jellyfin re-reads them; numbers no rule can replace
(`JN.16`, `NCOP1`) are cleared. A per-episode `.nfo` next to the video wins over the file name whenever
Jellyfin re-reads a changed file: if the library does not save metadata into media folders, the status lists
such nfo files (delete them, organize the release, or turn that library option on and Jellyfin rewrites them).

## Organize mode

Dashboard → **Outer Files: Organize**:

1. **Releases that need attention** lists folders off the templates, with unnumbered or duplicate episodes,
   videos outside season folders or tracks in sub folders — and movies whose file lies directly in a library
   folder, without a folder of their own (analyzed per file stem, so the other movies of that folder are left alone).
2. **Organize** opens the analysis: one row per video with the proposed action (episode, special, extra,
   movie, skip), season, episode and the reason. Search the metadata providers to pick the right series;
   episode titles are fetched with its ids. The **episode source** is one provider per release (TMDb by default);
   pick another on the page and it is saved in a hidden `.outer-files.json` in the release folder, so the
   episode list does not mix the numberings of different sources. Absolute numbering (`136. Title`) can be converted with the
   season sizes from the metadata source. **Match by episode titles** numbers the files by the titles in their names instead
   (`JN.02a.Обычный мальчик` → S01E02 "Normal Boy"), specials included, for releases that count episodes
   their own way. Duplicate releases of the same episode are proposed as *skip*; the copy with more dubs and
   subtitles is kept.
   Split episodes (`JN.02a`, `JN.02b`) become parts Jellyfin stacks into one episode.
3. **Build plan** shows every move. Nothing is overwritten. Every new episode name is checked to read back
   as the intended season/episode with the server's parser.
4. **Apply** runs the plan through a journal written before each step and queues a library scan.
5. **Journal → Undo** puts everything back. Folders Jellyfin saved its own metadata into after organizing
   are kept and listed; an interrupted run can simply be undone or applied again.

Jellyfin's "Save artwork and metadata into media folders" writes `.nfo`/artwork into old folders too, so an
organize run can leave a folder that no longer has video. The **Stale folders** tab finds top-level library
folders that hold no media — only metadata (or nothing) — and moves the selected ones to
`<library>/.outer-files-trash/<timestamp>/` with a journaled, undoable plan. Unknown files keep a folder out
of the list; nothing is deleted.

What moves with a video: adjacent subtitles/audio (renamed to the same normalized suffixes) and
`-thumb.jpg`; tracks from sub folders (next to the
video, under Jellyfin-readable names, so the organized folder needs no links); specials to `Season 00`;
NCOP/NCED/menus to `extras/`; fonts to `fonts/` (one copy per file name); `tvshow.nfo` and artwork with the series folder.
Per-episode `.nfo` files carry the old numbers, so they go to a hidden `.outer-files-trash` folder in the
library instead (Jellyfin ignores dot folders and writes fresh ones if its nfo saver is on). Files the plan
does not understand stay where they are.

Default templates (settings page):

```
{Series Title} ({Year})/Season {season:00}/{Series Title} ({Year}) - S{season:00}E{episode:00}{-Eend:00} - {Episode Title} {Quality}
{Movie Title} ({Year})/{Movie Title} ({Year}) {Quality}
```

## Install

Dashboard → Plugins → Repositories → add
`https://raw.githubusercontent.com/hametovbr/jellyfin-outer-files/main/manifest.json`, then install
**Outer Files** from the catalog and restart Jellyfin. Built and tested against Jellyfin 12.4.

In Docker the plugin creates symlinks inside the container (`/config/metadata/…` → `/mnt/…`). They work for
Jellyfin; on the host they look dangling, which is expected. Back up `/config` with a tool that copies
symlinks as symlinks (`rsync -a` does), otherwise the backup would contain the media they point to.

## API

All endpoints require an administrator.

| Endpoint | |
|---|---|
| `GET /OuterFiles/Status` | running operation, recognition rules state, last link run |
| `GET /OuterFiles/Links/Preview/{itemId}` | desired vs existing links of one video, with reasons |
| `POST /OuterFiles/Links/Reconcile` | queue a link run |
| `GET /OuterFiles/Journal` | applied operations |
| `GET /OuterFiles/Organize/Candidates` | releases off the templates |
| `POST /OuterFiles/Organize/Analyze` `{Root, Stem}` | analysis and proposals (`Stem` only for a movie lying loose in a library folder) |
| `GET /OuterFiles/Organize/Search?name=&isMovie=&year=` | metadata search |
| `POST /OuterFiles/Organize/Absolute` `{SessionId, ProviderIds}` | re-propose absolute numbers by season sizes |
| `POST /OuterFiles/Organize/Source` `{Root, Provider}` | store/clear the episode source choice for a release |
| `POST /OuterFiles/Organize/Plan` | build and validate the plan |
| `POST /OuterFiles/Organize/Apply` `{SessionId, Hash}` | apply the reviewed plan |
| `POST /OuterFiles/Organize/Undo/{journalId}` | undo an organize or cleanup run |
| `GET /OuterFiles/Cleanup/Stale` | top-level library folders that contain no media |
| `POST /OuterFiles/Cleanup/Plan` `{Paths}` | build a quarantine plan for all or selected stale folders |
| `POST /OuterFiles/Cleanup/Apply` `{SessionId, Hash}` | move the reviewed stale folders to `.outer-files-trash` |

## Development

Requires the .NET 10 SDK. `make test` runs the unit, contract and file-system tests; `make package` builds
the plugin zip with jprm. The design, the Jellyfin behaviour it relies on (with file and line references)
and the rules it follows are in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

Opt-in tests against a whole library listing:
`OUTER_FILES_CORPUS=listing.tsv OUTER_FILES_CORPUS_DEPTH=4 dotnet test` (track matching) and
`OUTER_FILES_VIDEOS=videos.txt dotnet test` (prints every episode number the recognition rules change).

## License

MIT
