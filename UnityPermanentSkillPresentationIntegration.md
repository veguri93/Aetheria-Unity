# Aetheia • Permanent Unity skill presentation

## Identity and authority

The playable scene remains Assets/_Recovery/0.unity. It already references Assets/Database/SkillDatabase.asset. The existing database now also holds three Inspector lists, Icons, Animations and Visuals. These are optional presentation bindings. They neither assign abilities nor determine eligibility, hits, cost or cooldown.

The client indexes the exact 32-bit concrete id. It reads rootId, previousSkillId and skillLevel from the metadata row. It does not reconstruct IDs from the XML numbering convention. Generated chains through rank 100 and concrete 9,999,999 and explicit 96002 → 96003 chains are covered by separate fixtures. Character level, effective rank, retained ownership and offered rank are separate fields.

TrainingSession still stages 40/36 and reconciles with 143. Only effective ownership populates the skill window and usable shortcuts. The server resolves saved references. Rebinding refreshes the shortcut icon and any open shortcut tooltip. Removed equipment grants stay disabled until restored. Packet 37 and root samples in 143 feed the existing SkillReuseTracker. No second timer authority exists. Training uses the issued NPC page, packet 144 eligibility and existing confirmation route. Rank labels, level requirements, SP, books, prerequisites, denial text, icon and tooltip come from that offer and the offered concrete row. Packet 145 reports an outcome. Inventory, ownership and SP still require their own server updates.

## Presentation

The codex, skill entries, shortcut slots and structured trainer options share SkillClientData and SkillPresentation. Hover uses ItemTooltipUI with its existing wrapping, screen fit and nonblocking layout. Labels use the actual rank. Details include classification, ownership, description, area or target, base cast and cooldown in seconds, MP, requirements, modifiers and available durations. Effective cast progress and reuse remain live server-driven displays. Unknown skills use neutral artwork and an unavailable label. Numeric skill IDs are kept out of ordinary fallback labels. Administration and protocol diagnostics retain technical identities.

Schemas 1 and 16 retain the four optional fields directly in each concrete row, including nulls. Keys are case-sensitive ASCII, 1–128 characters, starting with a letter or digit, followed by letters, digits, underscore or hyphen. Descriptions are nonblank when supplied, without controls, up to 4096 UTF-8 bytes. Malformed metadata cannot replace a verified cache. The existing transfer size, digest, schema, cache partition and character revision protections remain in force.

## Import approved icons

1. In Edit Mode open **Tools → Aetheia → Skill Importer**. Choose the intended approved skill XML directory and an approved PNG directory. The initial XML path points at the Release output, not the private managed bundle. For a later publication select an authorized XML export of the intended version. The importer never publishes XML. Keep drafts outside the selected directory.
2. Match each iconKey exactly to the PNG filename stem. The scanner reads literal keys and referenced rank tables. XML files are scanned at directory level, artwork recursively. Multiple ranks or skills can share a key. A key with different casing or conflicting source files is flagged.
3. Select **Scan and preview / Validate registry**. Review missing files, conflicts, preserved sprites and unused keys. Import new icons to add absent rows. Synchronize missing bindings to repair existing empty rows. Both actions require confirmation. Valid bindings are retained. Imported copies under Assets/Database/SkillIcons are single sprites, uncompressed, with alpha and no mipmaps. Existing files are never overwritten. No unused art is deleted.
4. Use **Open registry** to inspect the same SkillDatabase asset. For intentional replacement assign the approved Sprite manually. Keep one row per key. Save assets, validate again and distribute the updated player when local art or bindings change.

## Assign animation and effect assets

- In the existing character Animator controller, assign the approved clip to an appropriate Base Layer state with a return transition. In **Open registry → Animations**, enter the exact animationKey and state name without the Base Layer prefix. Optional Body is the appearance key, for example race/0/gender/0. Optional Weapon is the equipped metadata weaponType, for example Sword. Body plus weapon takes priority over body, weapon, then generic. Avoid duplicate matches. The completion cue plays a supported state, otherwise uses the existing Skill or physical Attacking fallback where available. Generic Casting, late seek, interruption, hit and basic attack behavior remain separate. PlayerAnimator has Attacking and Idle. Missing states on other controllers are skipped. No retargeting or new clips were created.
- In **Open registry → Visuals**, add one row per vfxKey and stage. Assign an approved visual-only project prefab, with no gameplay scripts, hitboxes or targeting behavior. Its local transform sets the offset. Cast follows the caster until completion, interruption, cancellation or timeout. Release attaches to the caster on completion. Impact attaches to the affected actor on confirmed hits, revival or observed nonzero restoration/drain/transfer. Set Seconds for transient Release and Impact, clamped to 0.1–15 seconds. Persistent follows indexed packet 148 state on the affected actor. Replacements reconcile by source, target, action, skill and index. Expiration, removal, death, accepted relocation, actor removal and disconnect clear applicable instances. A session permits at most 128 live cosmetics. Excess or missing visuals are skipped.
- The shared CombatCues path handles local, remote and owned actors. Only correlated combat events, resumed casts and indexed states drive these prefabs. There is no second trigger from legacy feedback. No projected travel, ground coordinates, hit delay or affected targets are invented. Target impacts are actor-relative, including individual area victims. The wire does not provide independent arbitrary ground centers, projectile trajectories or private observer restoration amounts. Such visuals are omitted. After relocation a persistent visual can return on the next authoritative snapshot.

## Example and delivery

Suppose a future approved XML ability supplies description, iconKey **frost_mark**, animationKey **staff_cast** and vfxKey **frost_flash**. Register frost_mark.png once, map staff_cast to an existing compatible controller state, and assign an approved impact prefab to frost_flash. A second rank can share those keys and change its description, MP and timing. An already equipped client receives the revised row on metadata negotiation and shows the effective rank after ownership synchronization. Reusing installed keys does not require a client code change. A new image, clip, prefab or Inspector binding still requires importing and distributing client assets. There is no runtime patcher.

## Files

Under Assets/Scripts the changes cover SkillS/{SkillDatabase,SkillPresentation,SkillImporter,SkillEntryUI,SkillShortcutSlotUI}, Inventory/ItemTooltipUI, Monsters/NpcHtmlWindow, Character/{BuffSlotUI,RemotePlayer,RespawnWindow}, Server/{PublicMetadata,CombatCues,CombatSession,SkillVisuals,GameServerConnection}, Server/Packets/{AdvancedEffects,MonsterFeedbackPacketHandler} and {PhaseNineRunner,TrainingChecks,VisibilityChecks,CombatChecks,EffectsChecks}. All are C# files. SkillImporter and SkillVisuals have new Unity meta files. The existing registry and scene need no manual installation.

## Verification • January 1, 2027

An isolated projection helper in Builds/Catalog/SkillProjection invoked only the read-only XML loaders and public serializer from the existing Release assembly. The two Build snapshots in Builds/Catalog/published1.json and published16.json matched the published public revisions below. The compiled Unity PublicMetadata parser accepted both, with the same schema 1 character digest. The owner-supplied production catalog identifier 636748EBA5FEAC698B0644423BCDF2E526A0D7EFA4B9A55FAA49EC17EE567648 is distinct from these public hashes. Private publishing records and live server state were not queried.

- Schema 1 — 75CB67E0EF8ADD4E87D61A32CCD0ABF01E6A008CB9F5AB05630B6F810727A102
- Schema 16 — 60E2D42384B2A0FE55995243D228C64F113A715069BAE5D89992285B48D0ED75

All 24 deployed skills omit the four optional presentation fields. No approved mappings were inferred from numbered artwork. The new checks use synthetic metadata, existing PNGs copied to a temporary test directory and a UI prefab as an isolated lifecycle stand-in. They verify routing and cleanup, not the visual quality of future art. No permanent asset bindings or production skills were created.

| Fresh isolated reports | Passed |
| --- | ---: |
| Training and new presentation checks | 142 |
| Catalog and equipment | 141 + 137 |
| Extended presentation, owned entities and engineering | 144 + 153 + 379 |
| Progression, visibility, combat and effects | 38 + 38 + 39 + 63 |
| Total | **1,274** |

Visibility was rerun after replacing a raw source directory enumeration that counted an unpublished draft with the existing public fixture. The 37 additions in TrainingChecks include synthetic schema changes, grant and cache refresh, rank 100, passive replacement, shared and distinct keys, duplicate and repeated import, root cooldown and shortcut hover continuity, visual fallback, deduplication and cleanup. The expected complete suite is 2,067 (2,030 + 37). The other 793 checks were deferred. Separate class paths passed 88/88 against both schemas, counted once. For focused Play Mode replays create the skills marker under Builds/Catalog, set aside the only marker, trigger start, wait for done and restore the original marker state.

Editor and Windows development scripts compiled with zero errors, four and one existing obsolete API warnings respectively. See Builds/Admin/Skills-E.log and Skills-PDev.log. No standalone build was needed for these script changes and existing serialized database references. No live multiplayer test was conducted. Server repositories, XML, production approvals and MySQL were left unchanged. The unpublished draft remains inactive.
