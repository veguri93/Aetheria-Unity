# Aetheia Unity Phase 4 — Item and skill visibility

20 December 2026

## Outcome

The active XML contains 255 distinct item templates and 33 distinct skill definitions. Unknown owned content now remains visible by ID. RegistryDisplay supplies one shared neutral sprite with numeric labels on compact slots. The fallback is presentation data only. It never enters either lookup database or supplies action metadata.

| Content | Matching Unity records | Fallback IDs | Active XML |
| --- | ---: | ---: | ---: |
| Items | 14 | 241 | 255 |
| Skills | 9 | 24 | 33 |

Registered items are 1001–1006, 2001–2003, 2005–2006 and 3240–3242. Item 2004 and armor 3000–3239 use fallback presentation. Registered skills are 10000–10007 and 10201. Skills 10100–10101, 10200, 10203–10205 and 10300–10317 use fallbacks. These include Heal. All matching active records have resolvable icons. Art accuracy was not visually graded.

The checker found three broken item references at zero-based indices 8–10. They were removed after Unity confirmed all three were unresolved. Four inactive Unity skills, 10008–10011, were retained with an archive flag. Lookups ignore these outdated definitions, including their obsolete casting metadata. Current XML names corrected Iron Sword, Aetherwell and Fireball. Active placeholder skill descriptions now use the XML skill type. Removed copied short-sword descriptions from 3240–3242.

## Runtime behavior

- Packet 24 retains distinct inventory objects even with the same template. The grid expands if necessary. Existing quest and equipped filters still apply. Packet 23 and full snapshots refresh equipment slots. Tooltips use the exact instance, including its received quantity, tier, display type and available statistics. Full fallback quantities are shown in the tooltip even when the existing compact stack badge caps at 999+.
- Missing definitions produce numbered icons in inventory and equipment. Warehouse and trade use neutral icons and numbered rows. Explicit unequip, transfers and drops retain their existing instance and server rules. Packet 21 use and equip requests require a registered template. Known items keep their existing server validation. Merchant display also falls back when local icons are missing.
- Packet 40 contains effective skill IDs only. No rank is transmitted. Unknowns appear on the general skills page with unavailable details and no guessed targeting or activation. Casting requires ownership, an active record and supported operation and targeting. Packet 36 shortcuts retain references independently of ownership refresh and clear on authoritative removal. S and I distinguish fallback skill and item shortcuts.
- Effects 52–55 use server IDs and supplied durations independently of learned skills. Secure disconnect clears effects, shortcuts and visible inventory/equipment in addition to the existing caches. No wire format, capability, catalog, progression or server changes.

## Reusable validation

In Unity select Tools → Aetheia → Validate item and skill registries. This Editor-only command reads the top-level item and skill XML files under C:\GameServer\GameServer\GameServer\Game\Data. It resolves Unity assets, serialized references and weapon bindings on both player prefabs. It writes Builds/Visibility/Registry.txt and does not update assets or connect to the server. Builds/Visibility/BeforeCleanup.txt records the three broken links before removal.

Checks cover duplicate IDs, registry coverage, names, comparable item types, skill targeting and operation, absent or broken icons, broken references and missing weapon bindings. No duplicate IDs, remaining broken registry links or checked active metadata conflicts were found. The tool does not judge artwork, infer categories for dissimilar schemas or verify free-form lore. The local and remote weapon maps cover 1001–1006. Weapons 3240–3242 lack held models on both prefabs. CharacterEquipmentVisual has no worn armor mapping for the 240 armor templates. This work does not create or attach models.

## Verification

Unity 6000.5.7f1 compiled the Editor and Windows development player scripts with Unity Roslyn and Bee response files. Both exited 0. Existing obsolete API warnings remain in OverheadChatBubble and the Editor-only BearContactRun. Unity refreshed after removing temporary runners. No executable build or authenticated gameplay was performed.

| Suite | Passed | Evidence under Builds/Visibility |
| --- | ---: | --- |
| Secure entry | 91/91 | entry.txt |
| Movement | 29/29 | movement.txt |
| Monster synchronization | 29/29 | monster.txt |
| Potion synchronization | 132/132 | potion.txt |
| Progression | 38/38 | progression.txt |
| Item and skill visibility | 38/38 | visibility.txt |
| Total | 357/357 | E.log and PDev.log for compilation |

Secure entry ran in Edit Mode. Other suites used separate Play Mode runs in Assets/_Recovery/0.unity with simulated packets. All original assertions were retained. Potion captures and capture waits were skipped. The temporary test runner encountered a transient sharing violation reading its start marker. The affected run proceeded on retry and all six logs end in PASS.

VisibilityChecks.cs under Builds/Visibility checks every unmapped ID through the resolver. Representative packets exercise inventory acquisition, two instances, merge, movement, removal, equipment, quest filtering, tooltips, skill refresh, effects, shortcuts, known and blocked requests on a memory stream and character isolation. Warehouse used a simulated 117. Trade exercised the picker and offer row builder. These are UI checks, not end-to-end trades or persisted transfers. Actual server awards, authentication, combat, UI appearance across resolutions and missing artwork remain outside this verification.

To replay this fixture, temporarily copy Builds/Visibility/VisibilityChecks.cs under Assets/Scripts, open the recovery scene in Edit Mode, set UnityEditor.SessionState.SetBool("VisibilityChecks", true) from an Editor script and call UnityEditor.EditorApplication.EnterPlaymode(). Remove the temporary copy and metadata after it exits. Its coverage counts reflect this XML baseline.

## Changed files

Paths are relative to C:\My project.

- Assets/Scripts — RegistryDisplay.cs and AetheiaRegistryCheck.cs with their new Unity metadata.
- Assets/Scripts/Character — BuffBarUI.cs, BuffSlotUI.cs, PlayerInteraction.cs.
- Assets/Scripts/Inventory — EquipmentSlotUI.cs, EquipmentUI.cs, InventorySlotUI.cs, InventoryUI.cs, ItemTooltipUI.cs, ItemVisualDefinition.cs, MerchantOffer.cs.
- Assets/Scripts/Server — GameServerConnection.cs.
- Assets/Scripts/Server/Packets — InventorySnapshotPacketHandler.cs, ShortcutSnapshotPacketHandler.cs, BuffAddedPacketHandler.cs, BuffRemovedPacketHandler.cs, NegativeEffectAddedPacketHandler.cs, NegativeEffectRemovedPacketHandler.cs.
- Assets/Scripts/SkillS — SkillDatabase.cs, SkillsWindowUI.cs, SkillCodexPresentation.cs, SkillEntryUI.cs, SkillShortcutBarUI.cs, SkillShortcutSlotUI.cs.
- Assets/Scripts/UI — WarehouseWindow.cs, TradeWindowUI.cs.
- Assets/Database — ItemVisualDatabase.asset and SkillDatabase.asset.
- Assets/Items — IronBlade/Ironblade.asset, Scarlet Requiem/ScarletRequiem.asset, SolarFire/Solar.asset and Blackthrone dagger/sunspire.asset.
- Builds/Visibility — isolated fixture, reports and compiler output.
