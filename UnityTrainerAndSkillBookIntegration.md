# Aetheia Unity Phase 12 — Trainer and skill book

The Unity client consumes the Phase 11 training contract on the existing secure gameplay connection. The server selects effective ranks, authorizes training and commits all changes to skills, SP, books and shortcuts. Phase 12 adds no client gameplay definitions, database updates, class content or art.

## Files

Paths below are relative to `Assets/Scripts`. New Unity scripts include their generated .meta files.

| Files | Responsibility |
|---|---|
| LoginManager.cs, Server/GameplayChannel.cs | Deployment switch, selection budget, entry validation, stage and capability checks |
| Server/GameServerConnection.cs, Server/TrainingSession.cs (new) | Session lifetime, packet dispatch, snapshot assembly, eligibility and purchase correlation |
| SkillS/SkillPresentation.cs (new), SkillS/SkillDatabase.cs | Read the existing public metadata and join it with private ownership and existing sprites |
| SkillS/SkillCodexPresentation.cs, SkillS/SkillEntryUI.cs, Inventory/ItemTooltipUI.cs | Skill categories, details, hover and activation |
| Monsters/NpcHtmlWindow.cs | Existing themed dialogue, offers, pagination, confirmation and results |
| Character/PlayerInteraction.cs, SkillS/SkillShortcutSlotUI.cs, SkillReuseTracker.cs | Target anchors, binding checks, disabled slots, drag protection and reuse |
| TrainingChecks.cs (new), PhaseNineRunner.cs | Editor-only simulated connection and scene regression checks |

## Entry and owner state

Enable the serialized LoginManager setting `requestTraining` only for compatible servers. It defaults on for this deployment. When metadata is requested, a missing snapshot suppresses training negotiation. Metadata availability alone does not identify server support. Disable the setting before connecting to a pre-Phase 11 server. Legacy sessions retain 40, 36, 37 and HTML learning through 49. No speculative retry or protocol downgrade occurs on a rejected entry.

After accepted 109 and before 110, send 142 once with byte 1 (complete frame `03 00 8E 00 01`). This uses one of 32 selection requests. No reply is expected. The existing reader buffers 40, 36 and the complete initial 143 before accepted 111. Validation during entry has no UI side effects. The admitted session replays the buffered frames on the normal gameplay path. Trainer responses require gameplay stage. The existing serialized writer handles all actions. Unit negotiation stays disabled.

| Packet | Version 1 response payload |
|---|---|
| 143 | `1\|revision\|balance\|pageIndex\|pageCount\|rows` |
| 144 | `1\|npcObjectId\|pageToken\|balance\|pageIndex\|pageCount\|rows` |
| 145 | `1\|npcObjectId\|consumedPageToken\|concrete\|reason\|balance` |

Responses use ASCII within UTF-8. Each payload is under 4,096 bytes. Tokens are 32 hexadecimal characters. Pages start at zero, with up to 20 semicolon-separated rows per page and 128 contiguous pages per snapshot. An empty snapshot uses one page and an empty final field. Parsing validates numeric ranges, version, shape, shared headers and row consistency before publishing. Malformed frames follow connection error handling. Older or repeated complete revisions cannot replace newer state. Disconnect releases partial assemblies, pending requests, trainer page, bindings, cooldowns and ownership. A replacement session starts its own revision history.

143 skill rows use `S,root,concrete,skillLevel,flags,remainingReuseMs`. Learned (1), automatic (2) and temporary (4) sources can overlap. Only effective (8) entries populate the usable book. Lower ranks remain in private state. A temporary effective rank can show retained permanent ranks. An unresolved zero-level row has no effective flag. Inherited skills use the source and rank supplied by the server. Version 1 has no independent inheritance flag or originating class.

143 binding rows use `B,page,slot,savedConcrete,root,effectiveConcrete`. Unity stages 40 and any changed complete 36 until the matching 143 finishes. A bar edit can supply 36 and 143 alone. The client validates the projected bar against skill ownership and retains item entries. Current coordinates are page 0, slots 1 through 36. Only explicit edits send 35. An unavailable grant keeps its saved reference in 36 and has effective ID zero in 143. Its dimmed OFF slot cannot cast or be dragged as an active skill. A later positive resolution restores use.

For example, `B,0,4,96002,96002,96003` keeps the original 96002 binding while slot 4 casts 96003. No rank traversal or automatic save occurs. Both the book and bar use the same reuse tracker. Packet 37 starts the server duration in milliseconds. Packet 143 samples the remaining time on the root, preserving the known duration for the progress display. Zero clears the sampled deadline. Without training, reuse retains concrete IDs. No cooldown is inferred from static base reuse or persisted across sessions.

## Metadata and activation

The skill database projects validated metadata by concrete ID. Entries show name, level, operation, target, area, cast range, base cast and reuse in milliseconds, MP values, requirements, modifiers, effects, durations and available descriptions. Skill prerequisites reference metadata names. Existing sprites resolve through concrete ID, shared icon key and root artwork. Missing art uses the existing neutral numbered tile. Unknown definitions use safe ID text and cannot activate. Without a metadata catalog, existing legacy definitions remain a fallback. Animation and VFX keys are available for later presentation.

Passives are display-only. Toggles keep packet 39 state. Self and supported self-anchored area and party skills use Self with object ID zero. Single targets use the existing target selection and validation. Weapon, shield and armor conditions are displayed. The server continues checking equipment, range, costs, cooldown and effects. No owned-unit controls, damage estimates or new animation timing were added.

## Trainer

Packet 43 supplies the current NPC, page token and allowed actions. Packet 144 supplies ordered rows of `root,concrete,currentRank,offeredRank,requiredCharacterLevel,spCost,spellbookId,previousSkillId,prerequisiteSkillId,reason`. Zero optional IDs mean absent. Current progression excludes temporary ownership. Five options appear per UI page. The server determines whether an offer is ready. The client additionally requires the issued action and matching live page. Confirmation rechecks the NPC, range, page, connection and pending state. Cancel sends no purchase. Legacy HTML learning also requires confirmation.

The only purchase route is packet 49 with `npcObjectId|pageToken|base64(UTF8("learnskill concreteId"))`. Each confirmed page is consumed once. After ten seconds without a reply, reopen the dialogue to refresh. Never automatically replay an uncertain purchase. Packet 145 matches NPC, consumed token and concrete ID. Results use system chat and update the matching dialogue. A newer page is left alone.

The reason vocabulary includes ready, learned, upgraded, owned, level, previous, prerequisite, book, unconfigured, disabled, insufficient, busy, ineligible, page, stale and unconfirmed. Missing and incorrect books share the server's book reason. Options reflect eligibility at page opening. Packet 129 updates SP and packet 24 updates inventory. Ownership can arrive before 145. A result alone never changes the skill book, spends SP or removes an item.

## Verification

Fresh run on 22 December 2026 with Unity 6000.5.7f1. Both Editor and Windows development player scripts compiled with Unity's Roslyn compiler using the project response files updated for the new sources. Zero errors, five Editor warnings and one player warning from existing code. This was script compilation only. No standalone player was packaged.

| Fresh regression group | Passed |
|---|---:|
| Entry | 91/91 |
| Catalog | 78/78 |
| Movement | 29/29 |
| Monsters | 29/29 |
| Potions | 132/132 |
| Progression | 38/38 |
| Visibility | 38/38 |
| Combat | 39/39 |
| Effects | 63/63 |
| Equipment and ratings | 136/136 |
| Previous checks | **673/673** |
| Phase 12 training | **98/98** |
| Combined Unity checks | **771/771** |

Separate class path verification passed **111/111** against the newly compiled assembly, comprising 23 active and 88 preview paths. The permanent catalog stayed inactive.

Prior run logs were moved aside before triggering the Editor runner. Every suite produced a new contiguous numbered log with a final PASS. See Builds/Catalog/*.txt, Builds/Phase10/gear.txt and Builds/Phase12/training.txt. Compiler logs and paths.txt are in Builds/Phase12. The runner uses the existing public.json fixture and Recovery scene. The training fixture inserts the 96002 and 96003 definitions in memory only. It exercises fragmented entry, budget, malformed and stale responses, pages, source flags, learning, upgrade, temporary removal and restoration, balance and inventory messages, all reason codes, token, range, double confirmation, cooldown, class updates, disconnect, reconnect and legacy behavior. Book and prerequisite failures are simulated server decisions.

## Limits and later combat integration

No authenticated gameplay, server builds, database operations or live purchases were performed. Real network timing, visual fit across resolutions and physical drag/drop with a live character remain unverified. The identity reference available in the project was UnityCharacterCatalog.md. The requested UnityCharacterCatalogAndIdentity.md was absent.

Later combat work should consume the same session, effective concrete IDs and root reuse tracker. Keep base metadata timings separate from server cast and impact events. Validate available animation and VFX keys against existing assets before playback. Additional target types and owned entities need their own supported contracts. No subsequent phase was started.
