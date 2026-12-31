# Aetheia Unity consolidation • Step 9B

## Runtime contract

Packets 136–138 keep schemas 1 and 16. The catalogs array must contain one active permanent catalog. A second entry may only be the inactive Step 9A legacy preview. Unity validates that entry and discards it. It accepts either ordering. Empty arrays, extra entries, legacy gameplay, duplicate identities, mixed archetypes, preview grants, active preview choices, invalid parents, mismatched starts and unready available classes fail validation.

The permanent roster has six races, Male and Female, twelve Fighter/Mage roots and 24 starts. All 88 class IDs, names, races, parents, archetypes, readiness flags and minimum levels were compared with Game/Data/Progression/Catalog.xml. The tiers contain 12, 38 and 38 classes at levels 1, 40 and 70. Level 99 is the ceiling. The catalog supplies names and paths. Character creation requires a validated available start at both the UI and packet 112 boundaries. No embedded creation list survives. Server grants, progression, SP, XP and stats remain authoritative.

Packet 140 requires permanent identity. With matching metadata, class, race and minimum level must agree. A changed owner digest detaches stale metadata. Replacement sessions start with fresh views. Appearance keys, preview camera, rotation and authored Human Male and Dwarf Male bindings remain intact. The other ten bodies retain the unavailable preview and Human Male world fallback without rewriting identity.

## Cache and retired skills

Cache filenames now begin with catalog-permanent-v and remain partitioned by schema, pinned certificate hash and world. Previous caches are ignored in place. The client reparses candidates, sends a cold digest for invalid data and requires the exact server-confirmed revision before accepting unchanged bytes. Atomic replacement, SHA-256, ordered schema 1 projection for character views, UTF-8 checks, 4 MiB cap and 4091-byte chunk limit remain intact. Removing the preview changes both revisions and forces a fresh transfer. No preferences or profiles are cleared.

Assets/Database/SkillDatabase.asset keeps its GUID and loses nine retired bindings (10000–10007 and 10201) and four archived rows (10008–10011). No artwork files were removed. Unmapped IDs stay unresolved without metadata. There is no permanent ID blacklist. The retained definitions cover 10100–10101, 10200, 10203–10205 and 10300–10317. No production skills were authored. Check post-activation ownership and shortcuts on the server before future ID reuse.

## Changes and cleanup

Paths below are relative to Assets/Scripts unless indicated.

- Runtime changes cover Server/CharacterCatalog.cs, Server/PublicMetadata.cs, Server/CharacterViews.cs, Server/SecureCharacterClient.cs, Server/GameplayChannel.cs, Server/GameServerConnection.cs, LoginManager.cs and Character/CharacterSelectionPreview.cs.
- Tests changed in AdminChecks, CatalogChecks, CombatChecks, EffectsChecks, EngineeringChecks, EntryChecks, GearChecks, OwnedChecks, PresentationChecks, ProgressionChecks, QuestInventoryChecks, TrainingChecks and VisibilityChecks (all .cs). Tests/PermanentMetadata.json and Tests/InactivePreview.json at the project root replace dependence on an ignored pre-activation build export. These are isolated fixtures with the historical 255-item sample and a synthetic book link. They are outside the player assets.
- PhaseNineRunner.cs and PotionSyncChecks.cs share one potion suite. Deleted ReplayPotion.cs and ReplayPotion.cs.meta after comparing implementations and checking the only runner, serialized GUIDs and name references. The standalone menu retains screenshots. The automated replay retains its report path and avoids end-of-frame captures.
- C# under Assets went from 259 files / 34,739 lines to 258 / 34,202. Assets/Scripts went from 241 / 32,582 to 240 / 32,045. Net reduction of 537 physical lines including tests.
- Retained packet compatibility for unrelated systems, editor utilities, prototype environments, recovery scenes, Resources, unfinished models and reusable art. Dynamic component creation, reflection, menu and load callbacks, serialized events, animations and build settings make textual non-use insufficient for deletion. No Addressables dependency was listed in the package manifest.

## Dependency findings

Scanned 24 scenes and 356 prefabs against asset and package metadata. There were 1,303,140 serialized GUID occurrences and no explicit null script slots. Eleven distinct GUIDs lacked a matching local meta file. These predate this change. The enabled Assets/_Recovery/0.unity has an audio resource reference (0d700283abc88d3409898e3275c8655f) and Assets/Prefabs/InventorySlot.prefab has a sprite reference (2356e7bbf89db6e45b1bc6ceb9f82dae). The rest concern backup or sample scenes. See Builds/Catalog/9B-audit.json. No missing reference points at the removed test script. No scene or prefab changed. This static check cannot establish every dynamic binding or subasset. The fresh importer audit found 374/374 registered, zero duplicates, invalid or unregistered entries and 240 missing icons using existing fallback behavior.

## Final server transition

1. Verify the outstanding Step 9A production startup separately. Roll out this Unity client to every supported installation before changing the server. Older clients require two catalogs.
2. In GameServer/Network/ServerMetadata.cs remove InactivePreview and emit only the result of Catalog for the active permanent source in the catalogs array of both schemas. Keep id permanent, active true, ordered races, genders, appearances, classes, starts and grants. Keep the existing composition, readiness, start, appearance and skill-reference checks. Preserve all other fields, schema versions and packet layouts.
3. Generate and record both new SHA-256 revisions from actual ordered server bytes. Schema 1 currently uses B9B8890A749A6EEAC3FD4AD272FF4E9397465C6E492FD62E25D0F591E1A7CB1C and schema 16 uses 24CFAAADAE9375BB7C3E7F2EAF95EF9DBE46986042713748AD9E7228E0B1FBF4. Packet 140 continues to use schema 1. Test old digest to complete transfer, then exact digest to unchanged, for both schemas. Never copy fixture hashes into production.
4. Review CatalogActivation.Compatible against the original sealed schema 16 receipt digest 56C2239C79EA19FD33C996BC54B1242B05B0051AB737381F31EB45B281669C7D. Explicitly allow that original seal to the newly reviewed exact schema 16 digest. A Step 9A to final pair alone cannot admit the original receipt. Keep exact equality and reviewed rollback compatibility. Reject arbitrary or mixed transitions. Preserve receipt, original image hash, operation, schema, instance, destination evidence and character eligibility checks before registration. Do not reseal, rerun migration or change recovery inputs.
5. Update server regression expectations, exercise positive and negative receipt admission on disposable data and verify startup, cache refresh, reconnect and character revision agreement before deployment. No new packets, database migration or legacy runtime are needed.

## Verification record

The prior 2,016-check expectation included the automated potion replay once. No unique assertions were dropped. Catalog coverage rose from 127 to 141. The 14 additions are the cache namespace, legacy-only denial, legacy cache rejection, obsolete activation preview rejection, duplicate active denial, preview readiness denial, invalid promotion level, duplicate class ID, transitional cache replacement, final schema 16 refresh, missing catalog creation rejection, owner race mismatch, under-level class and maximum level checks.

Legacy-active identity acceptance became rejection. Legacy parity, locked preview starts and unavailable future classes became single-catalog identity, 24 playable starts and ready permanent classes. The old hardcoded creation list, roster names, button selection, class changes, gear identities, admin class search and packet 140 examples now use permanent IDs. Both schema digest anchors, skill count, parent and skill corruption fixtures changed with the data. Trainer, engineering, owned, presentation, quest, combat, progression and effect replays use retained or synthetic IDs. Known and archived skill checks became authoritative display and full freed-range checks. Isolated skill and effect icon tests temporarily supply an existing sprite and remove the test row in finally. The 23 legacy class labels no longer apply to separate path verification. All 88 permanent paths passed separately.

Script compilation used Unity 6000.5.7f1 and the project compiler response files with the deleted replay source omitted. Editor scripts compiled with zero errors and four obsolete API warnings. Windows development scripts compiled with zero errors and one obsolete API warning. See Builds/Admin/9B-E.log and 9B-PDev.log. The open Editor also recompiled the project. All gameplay checks use isolated packets and fixtures. No live gameplay, production database access, server edits, production restart or content authoring took place.

### Fresh complete run

All 19 reports ended in PASS in the same run on December 31, 2026, from 23:40:06 to 23:43:00 local time. Total **2,030/2,030**. Earlier interrupted or failing runs are excluded. The 88 path checks are separate.

| Group | Passed |
| --- | ---: |
| Import / quest / tooltip / mouse | 17 / 45 / 40 / 49 |
| Administration / secure entry | 361 / 91 |
| Catalog / gear / training | 141 / 137 / 105 |
| Combat presentation / owned entities / engineering | 144 / 153 / 379 |
| Movement / monsters / potions | 29 / 29 / 132 |
| Progression / visibility / combat / effects | 38 / 38 / 39 / 63 |

Reports are in Builds/{Items,Tooltips,Mouse,Admin,Catalog,Phase10,Phase12,Phase14,Phase15,Phase17}. For a full rerun with the existing editor runner, temporarily set aside the Builds/Catalog/only marker and any subset markers, then create Builds/Catalog/start with the saved gameplay scene in Edit Mode. Wait for a fresh done marker and check every PASS and timestamp. Restore previous markers. For the separate path check run Builds/Admin/Paths.ps1 after compiling E.dll. This local ignored helper now reads Tests/PermanentMetadata.json directly. The adjusted 9B-E.rsp and 9B-PDev.rsp are in Builds/Admin.

### Windows development build

One StandaloneWindows64 development build succeeded after the complete run, with zero errors and one warning. The player compiler reported obsolete TMP_Text.enableWordWrapping in Character/OverheadChatBubble.cs. The Editor also logs obsolete API notices from existing editor tools outside the main script response file. No unrelated scripts were changed to suppress warnings.

Executable — C:\My project\Builds\Phase17\Client-20261231-234302\Aetheia.exe

Builds/Phase17/build.txt confirms Assets/_Recovery/0.unity and both item and skill databases were packed. The executable and managed Assembly-CSharp.dll were verified on disk. Restored the temporary build preload setting to its original empty value. The standalone player was not launched. Production startup after Step 9A and live client compatibility remain unverified.
