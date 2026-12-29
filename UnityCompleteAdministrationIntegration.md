# Administration Phase 6 · Unity integration

For current behavior, see [Phase 7 usability and synchronization](UnityAdministrationUsabilityAndSynchronization.md). The results below describe the Phase 6 baseline.

The existing gameplay connection creates the compact GM panel in Assets/_Recovery/0.unity. No scene setup, server change, migration or new client is needed. The [operator guide](UnityAdministrationPanel.md) links twelve isolated Play Mode captures.

## Controls and secondary forms

| Tab | Windows and behavior |
|---|---|
| Main | Self powers and recovery, world inspection and kill review, online players, Go To, Summon, coordinates and a two-mode teleport form. Power indicators change on authoritative snapshots only. |
| Character | Database, Self, general inspection, inventory, equipment, warehouse, quests, effects and skills. Separate Go To, Summon, Kill, Heal, Revive, Level, Class, Sex, Rename, XP, SP, Give Item, instance removal, Give Skill, permanent removal, Moderation and Access Level forms. |
| NPC | Spawn and template browser, runtime inspector, returned spawn IDs, Kill, Respawn and Delete reviews. No persistent editing. |
| Server | Announcement review, online players and personal, lower-rank or full audit history. Account moderation and access remain under Character. Reserved operations are hidden. |

A single draggable detail window switches views and provides confirmation. Closing it invalidates the UI callback. The main panel never grows to fit the detail content.

## Identity and synchronization

- Directory requests use presence, sort, direction, page and optional ID, substring or !exact name. Server counts are visibility-filtered. The client reads ten records at most per directory or inspection page. It never assumes a last-login time.
- The secure roster supplies the owner's character ID. World and online names resolve through inspect before reading character ID general. Database selection pins a character independently of world objects. A deferred action resumes its form without submitting it. Idle rechecks run after 20 seconds while open, outside pending requests, focused text entry and confirmation. Recheck identity, account, access and presence before submitting character edits. A change requires another review.
- Level 3 can edit its own account's characters under server rules. Peer accounts do not inherit that exception. Moderation remains distinct. Online rename requires fresh authentication and selection. Offline profiles explicitly lack live stats and temporary effects.
- Set XP/SP sends setxp/setsp. Modify sends signed xp/sp. Class options use only the active hierarchy and compatible starts, ancestry and minimum levels. Server equipment, progression and learned-skill checks remain final. Sex changes reuse existing body fallbacks.
- Grants search verified metadata. Inventory and equipment use object IDs for removal, including explicit unequip. Warehouse is inspection only. Skills show source flags and filter within the inspected page. Only permanent rows offer removal. Refresh general and the affected item or skill list after success. Equipment is a fresh read when opened. No client debit, grant or stat calculation.
- The target continues to receive existing resource, progression, inventory (24), shortcut and skill (36, 40, 143), identity, equipment and rating updates (139–141). Appearance, movement and camera use existing gameplay synchronization. An admin reply never substitutes for those packets.

## Travel and NPCs

Territories and category counts come from teleport territories and categories. Use returned territory keys, populated categories, explicit search, five-result pages and info by ID. Registered relocation sends self D or character C D reason under teleport. Manual XYZ is self-only. No client relocation. The shipped XML has only Test Location. Multiword territory and category scenarios use fixtures.

NPC List and Spawn fetch npcs list on open. Filters include groups and template types, with name/ID search, sort, direction and paging. Spawn accepts 1–10, at the actor or explicit coordinates with optional rotation. Only world packets instantiate actors. Inspection binds the runtime ID and positive Int64 administration generation, distinct from combat life. Require the corresponding operation flag and explicit review. Reinspect after kill or respawn, clear after delete or stale rejection and never retry a destructive command automatically.

## Transport and safety

Packet 155 uses v1 sequence and command, one pending request per session, 240 command characters, 256 payload bytes, 30 local sends per ten seconds and a 14-second timeout. Packet 156 reads bounded v1 JSON up to 16 KiB. Match sequence, action, audit UUID and current form, then validate the requested ID, section and page as applicable. A permissions/changed update with sequence zero and empty UUID replaces power state without acknowledging a pending edit. Capability changes invalidate the view. Revocation or disconnect clears authority. Unknown or uncertain outcomes require checking history. The 51 command-to-permission mappings match AdminPolicy. The server retains both aliases and all 50 permission definitions.

## Modified files

- Assets/Scripts/Server/GameServerConnection.cs and AdminSession.cs bind roster identity, transport and capability updates.
- Assets/Scripts/UI/AdminPanel.cs, AdminCharacter.cs and AdminWorld.cs implement the shared panel and detail views.
- Assets/Scripts/AdminChecks.cs exercises the isolated connection and captures the UI.
- UnityAdministrationPanel.md, this report and Documentation/Administration/Phase6/*.png document the workflow.

## Verification · 29 December 2026

All 19 Unity suites ran in the existing project. The full pass recorded 1,829 checks. After adding inspected-skill filtering and direct class-selection coverage, the affected fixture group ran again. Counting the latest result once per suite gives **1,836/1,836**, including **238/238 administration** and 1,598 other checks. The old administration fixture was adapted for current request and response contracts. No historical run was added.

| Group | Passed |
|---|---:|
| Entry, catalog, movement, monsters | 91 + 78 + 29 + 29 |
| Potions, progression, visibility, combat, effects | 132 + 38 + 38 + 39 + 63 |
| Equipment, training, presentation, owned entities, engineering | 136 + 98 + 144 + 153 + 379 |
| Quest inventory, importer, tooltips, mouse | 45 + 17 + 40 + 49 |
| Administration | 238 |

Separate class paths passed 111/111 (23 active, 88 preview). Unity Editor and Windows development player C# compilation passed with zero errors and respectively five and one pre-existing warnings outside the changed scripts. No standalone executable or server build was required.

The tests use simulated replies and a local Play Mode scene. They cover correlation, revocation, power changes, identity preflight, offline and online operations, all inspection sections, class changes, item and skill transactions, directory continuation, catalog navigation and stale NPC lives. Existing gameplay fixtures and source tracing cover target UI synchronization separately. They do not establish live cross-client delivery, persistence or end-to-end rename reconnect. No authenticated gameplay, server edits, live MySQL access or permanent catalog activation took place.

## Limits and Phase 7 follow-up

No blocking server contract gap was found. Presence changes can remain visible until the next refresh. Last login, offline temporary effects and live offline ratings are unavailable. Skill removal search filters the current page. Existing art and model fallbacks still apply. Phase 7 should refine large-list navigation, long text and small-screen layout, preserve useful filters and scroll context after refresh, and make audit and rejection messages easier to scan. Live verification remains separate.
