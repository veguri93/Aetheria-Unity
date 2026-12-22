# Aetheia Unity Phase 10

## Scope and sources

Unity client only. The roadmap's Task 10 and the server metadata, equipment and character view documents define the contract. The Phase 9 handoff present in this checkout is UnityCharacterCatalog.md. No file named UnityCharacterCatalogAndIdentity.md was present. The server remained read-only. No authenticated play, database access, content migration, new art, enchantment, skill upgrades or summon negotiation.

## Changed files

Paths below are relative to Assets/Scripts unless indicated.

| Area | Files |
| --- | --- |
| Catalog and connection lifetime | Server/PublicMetadata.cs, Server/GameServerConnection.cs, Server/CharacterViews.cs |
| Inventory and tooltips | Inventory/EquipmentDetails.cs, Inventory/ItemVisualDatabase.cs, Inventory/ItemVisualDefinition.cs, Inventory/ItemTooltipUI.cs |
| Equipment | Inventory/EquipmentUI.cs, Inventory/EquipmentSlotUI.cs, Character/CharacterEquipmentVisual.cs, Server/Packets/EquipmentChangedPacketHandler.cs, Server/Packets/PlayerWeaponAppearancePacketHandler.cs |
| Existing visual asset references | Assets/Items/Scarlet Requiem/ScarletRequiem.asset, Assets/Items/SolarFire/Solar.asset, Assets/Items/Blackthrone dagger/sunspire.asset |
| Character information and movement | Character/CharacterInfoUI.cs, Character/PlayerMovement.cs |
| Replay and editor validation | GearChecks.cs, CatalogChecks.cs, PhaseNineRunner.cs, Character/TargetInfoUI.cs |

New C# files include their Unity meta files. LoginManager.cs, Server/CharacterCatalog.cs and UnityCharacterCatalog.md were present as Phase 9 changes before this task.

## Item details

The verified schema 1 document supplies static fields by template ID. Packet 140's owner digest must agree with the cached revision for an extended session. Metadata alone also works when character views are disabled. Disconnect drops the session reference. Authoritative object IDs, quantities, drop rules, equip actions and potion cooldowns retain their existing packet paths.

Names, descriptions, category, stacking, slot alternatives, blocked positions, weapon type, armor, shield status, tier and resolved minimum level come from the server. An explicit override replaces the tier minimum. The level hint does not disable actions or prevent removal. Heavy, Light and Robe correspond to Fortified, Flexible and Mystic. The client adds no checks on race, gender or profession.

Tooltips display additions and multipliers as authored. Rate additions use percentage points. Set membership uses template IDs and each threshold lists its modifiers and skill names. Full bonuses are shown separately. Related passive skills show conditions, including shield, weapon, armor coverage or named set, without asserting ownership or applying a bonus. Consumables show activation and reuse times, instant power or per-tick amounts, intervals and groups when present.

Item-specific sprites take precedence because the fixture uses one common icon key for nine different weapons. Missing sprites can reuse a registered sprite by key, then fall back to the neutral icon and template ID. Legacy sessions retain the original item and potion paths.

## Appearance and equipment state

139 enables whole 140 snapshots. Each actor has one revision per session. Repeated and older views are discarded before presentation. Identity can arrive before or after spawn. Changed equipment, object IDs or class information replace the prior view. The local window uses owner object IDs and templates together, even when inventory packets arrive separately. Packet 23 updates instance state. Without views it also drives the legacy equipment window. A negotiated view takes precedence over revisionless 116 echoes. Legacy numeric 116 and legacy Dwarf appearance handling remain available.

| Slot numbers | Layout |
| --- | --- |
| 1–5 | Head, chest, legs, gloves, feet |
| 6–7 | Weapon and off-hand |
| 8–12 | Necklace, left and right earrings, left and right rings |
| 13–14 | Hair and cape |

A full suit blocks slot 3 and a two-handed or paired item blocks slot 7. The UI marks blocked slots separately from the primary item and labels an empty weapon slot Unarmed. Equal accessory templates can retain different object IDs. Neither occupied nor blocked slots impose client-side action restrictions.

CharacterEquipmentVisual resolves attachments before swapping the visible layout on the main thread. It retains the six authored T1 grips (1001–1006). The Recovery scene adds local Scarlet Requiem, Solar Fire and Sunspire (3240–3242). These use existing models on remote characters, with their local fitted offsets transferred relative to the dagger, staff and bow grips. Only explicitly grip-bound visual assets can be reused as held drop models. A body swap reuses the authored Human and male Dwarf handling. Removal and disconnect clear attachments and restore original weapon parents and local transforms.

The optional Resources convention is Equipment/{appearanceKey}/{slotName}/{modelKey}. Author each rigid model at its humanoid bone or named socket. A paired weapon can include a LeftHand child, gloves a RightHand child and boots a RightFoot child. These children are managed under the primary item. The supplied document has no non-null item model keys. No matching wearable armor, full suit, shield, accessory or paired models were supplied. Missing models clear previous meshes and retain item icons or numeric fallback. No new art was created.

## Character Information

Use Ratings, More and Overview to cycle within the existing window. The extended view appears only after a valid owner 141. Revisions are independent of 140 and reset per connection. Display uses the complete final snapshot. No modifiers are multiplied or added again. A dash means unavailable and zero is displayed as zero. Current resources come from existing packets. Packet 20 and legacy fields remain available without the extension. XP, SP and the progress bar stay on the overview.

| 141 indexes | Display |
| --- | --- |
| 3–5 | Maximum HP, MP and CP in points |
| 6–11 | Physical and magical attack and defense, attack and casting speed ratings |
| 12–13 | Accuracy and evasion in points |
| 14–17 | Physical and magical critical chances as percentages, each followed by its damage factor |
| 18–20 | Shield block chance as a percentage, defense points and block reduction as a percentage |
| 21–23 | HP, MP, CP regeneration in points per second |
| 24–27 | Speed in world units per second, range in world units, attack interval in milliseconds, reuse duration factor |
| 28–31 | Effective Might, Grace, Aether, Resolve |
| 32–39 | Outgoing damage, incoming damage, healing done and received, each as flat points then factor |

## Prediction

The server's CharacterView.Ratings reads final movement speed times the active speed control factor, or zero when immobilized. PlayerMovement uses field 24 directly on each local prediction step, capped at the remaining distance. Zero prevents translation. Missing speed uses the original serialized setting. Remote interpolation, camera, yaw, movement revisions, forced poses, teleport and respawn continue through their existing paths. No action gates or animation timing were added.

## Verification

The run on 22 December 2026 from 13:58:44 to 14:00:05 local time used the Recovery scene, in-memory packet streams and the local Phase 9 server fixture. Historical files were moved out of the replay directory before testing. The results below come from the new runs.

| Check | Passed |
| --- | ---: |
| Secure entry | 91 |
| Character catalog and identity | 78 |
| Movement, forced steps, teleport, respawn and reconnect | 29 |
| Monster synchronization | 29 |
| Potion actions and feedback | 132 |
| Progression and SP | 38 |
| Item and skill visibility | 38 |
| Combat | 39 |
| Advanced effects | 63 |
| **Regression total** | **537/537** |
| Phase 10 equipment, ratings and speed, separate | 136/136 |
| Class paths, separate | 111/111 |

The original catalog test stopped at the deferred weapon check because it sent an empty 140 followed by an inconsistent 116. The two weapon checks now include matching 140 snapshots before the numeric echoes. Separate tests exercise 116 alone in legacy mode and a conflicting 116 in extended mode. The 537 count therefore represents the current regression suite, not a claim that the old conflicting fixture passed unchanged.

During the first attempt a target panel validation callback touched an unavailable Canvas during script reload. TargetInfoUI now skips layout validation in Play Mode. The runner also waits for the previous Play Mode scene to exit before starting another fixture. These changes prevent overlapping simulated connections. An initial icon assertion was corrected after confirming the shared server key and distinct authored icons. An attachment assertion was corrected to inspect scene-authored local models as well as dynamic remote models.

The focused checks render descriptions for 255 templates. Synthetic rows cover missing weapon categories, shield, blocked layouts, partial bonuses and level requirements. The 24 starting combinations are tested as isolated identity and display inputs. Ratings checks cover all 37 values, unavailable fields, zero, percentages, the two detail pages and sequential snapshots simulating equipment, passive, buff, slow and immobilization changes. Prediction checks inspect the actual speed property consumed by movement. Forced corrections and relocation use the separate movement suite. Tests do not simulate server-side stat calculations.

The class path replay invokes the compiled PathLabel against the server document and compares ancestry and available child labels for 23 active and 88 inactive classes. The permanent catalog remains inactive. The Editor and Windows development player script compilations exited 0. There were five Editor warnings and one player warning from existing deprecated APIs and an unused replay helper. No standalone executable was built.

For replay, create Builds/Phase10 if absent and use the Phase 9 scene runner with the local public.json fixture in Builds/Catalog. Clear previous result files and the only marker, then create Builds/Catalog/start with the saved Recovery scene open in Edit Mode. Inspect each suite's PASS footer as well as Builds/Phase10/gear.txt. Build response files, compiler logs, Paths.ps1 and paths.txt are local verification artifacts under Builds/Phase10. The paths script loads UnityEngine.CoreModule from the local Unity 6000.5.7f1 installation.

## Remaining verification

No authenticated session or live multiplayer test was performed. The automated attachment check verifies active objects, grip parentage for dynamic meshes, nonempty renderer bounds and removal. It does not prove hand alignment, clipping, animation quality or UI readability on every display. Additional wearable artwork needs its own review. The packet schema has no mid-session race or gender editor. A changed identity key within one subject session continues to be rejected under the Phase 9 contract.
