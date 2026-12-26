# Automatic item importer and Quest Items

## Future imports

1. In Edit Mode open **Tools → Aetheia → Item Importer**. Set XML to `C:\GameServer\GameServer\GameServer\Game\Data\Items` and artwork to `C:\Users\Vesha\Desktop\Aetheria Icons\32x32`. Browse to the actual directories if they move. Place approved 32×32 PNGs directly in that folder, removing the icon. prefix from keys. For example, `icon.greater_weapon_empowerment_t1` uses `greater_weapon_empowerment_t1.png`. Leave full-size originals outside Unity.
2. Keep the default destinations `Assets/Database/Icons` and `Assets/Database/Imported` or select folders within Assets. Choose **Scan and Preview**. Review categories, existing assignments, missing icons and errors. Filters affect the preview only. Resolve duplicate IDs, broken or repeated references and invalid XML before applying.
3. Confirm **Import New Items** to create and register missing assets and register known unlisted ones. Confirm **Synchronize Existing Items** to refresh existing labels, categories, keys, available descriptions and empty icon fields. The importer never replaces assigned artwork. To deliberately replace one assignment, clear its icon in the Inspector before rescanning and synchronizing.
4. Choose **Validate Registry**. Check for zero new, changed, unregistered, invalid and duplicate entries. Unity-only assets are reported and retained. **Tools → Aetheia → Validate imported catalog** writes the default-path audit to `Builds/Items/registry.txt`.

## Initial import

374 registered out of 374 templates. Created 328, updated 46 in place, zero duplicates, invalid definitions, Unity-only or unregistered assets. Existing GUIDs, icons, prefabs, grips, transforms and local descriptions were compared before and after. Repeat import recorded zero additions and zero updates. The 88 newly copied sprites matched the 32×32 originals byte for byte. No full-size artwork was imported.

134 assignments cover nine weapons, four potions, Veyr, 100 crafting materials and 20 scrolls. All 240 armor entries (3000–3239) lack authored icons and retain neutral fallback. **Review icon** flags Thick Fur (5023), which retains Icon_veyr.png despite available thick_fur.png. Existing weapon model gaps for 3240–3242 and absent worn armor mappings remain unchanged. No ground models or cursors changed.

## Runtime

Packets 136–138 retain schema and digest verification. Policy-free cache entries send a zero digest. Runtime policies join by template ID and check itemCategory against primary category and isQuestItem. Packet 24 replaces object instances atomically. Any quest marker protects the item, even if flags disagree. Quest Items scroll separately and do not consume ordinary slots. Steelpoint 1002 stays a weapon. Reconnect rebuilds from new snapshots. Missing or inconsistent authority disables actions on metadata-enabled sessions. Explicit legacy sessions retain existing behavior and honor packet quest markers. Packet 28 is unchanged.

Trade, drop (including pickup), sell, destroy, warehouse, multisell, use and equip are independent template permissions. Warehouse checks both directions and multisell checks costs and products. Sell and destroy have no generic endpoints. No new actions, quest content or empowerment behavior were added. The server retains final validation.

## Verification

Fresh Unity run on 26 December 2026 passed 1,509/1,509 checks. The 1,447 existing checks comprise entry 91, catalog 78, movement 29, monster 29, potion 132, progression 38, visibility 38, combat 39, effects 63, gear 136, training 98, presentation 144, owned entities 153 and engineering 379. The old visibility test uses an isolated 14-binding registry and unmapped fixture IDs. Historical metadata fixtures explicitly replay the former policy-free cache contract. Production cache checks remain enabled.

The additional 17 importer and 45 inventory checks cover the real registry, fallback, invalid XML, duplicates, verified cache replacement and reuse, permissions, conflicting markers, interaction gates, acquisition, partial consumption, removal, scrolling through 120 rows, disconnect and reconnect. Quest snapshots used isolated simulated data because no dedicated quest items exist in the active catalog. The 374-item audit is a snapshot-specific regression fixture. Update its expected counts when the server catalog expands. The importer itself has no such limit.

Class paths separately passed 111/111 (23 active and 88 preview). Editor and Windows development player script compilations passed with warnings. No packaged player build, authenticated gameplay or server/database changes. Logs are under Builds/Items, Builds/Catalog and the corresponding phase folders. The initial import and binding comparison are recorded in Builds/Items/applied.txt.

## Changed files

The registry is Assets/Database/ItemVisualDatabase.asset. Existing visual assets were updated under Assets/Database and Assets/Items. New assets are in Assets/Database/Imported and new sprites in Assets/Database/Icons, with Unity metadata. Three weapon files contain Unity-generated empty description fields with trailing spaces.

- `Assets/Scripts/CatalogChecks.cs`
- `Assets/Scripts/Character/PlayerInteraction.cs`
- `Assets/Scripts/EngineeringChecks.cs`
- `Assets/Scripts/GroundItemManager.cs`
- `Assets/Scripts/Inventory/EquipmentSlotUI.cs`
- `Assets/Scripts/Inventory/EquipmentUI.cs`
- `Assets/Scripts/Inventory/InventorySlotUI.cs`
- `Assets/Scripts/Inventory/InventoryUI.cs`
- `Assets/Scripts/Inventory/InventoryWindowPresentation.cs`
- `Assets/Scripts/Inventory/ItemTooltipUI.cs`
- `Assets/Scripts/Inventory/ItemVisualDefinition.cs`
- `Assets/Scripts/Inventory/MerchantOffer.cs`
- `Assets/Scripts/Inventory/MultiSellWindow.cs`
- `Assets/Scripts/Inventory/PurchaseDetailsWindow.cs`
- `Assets/Scripts/LoginManager.cs`
- `Assets/Scripts/PhaseNineRunner.cs`
- `Assets/Scripts/Server/ClientInventory.cs`
- `Assets/Scripts/Server/ClientItemInstance.cs`
- `Assets/Scripts/Server/GameServerConnection.cs`
- `Assets/Scripts/Server/Packets/InventorySnapshotPacketHandler.cs`
- `Assets/Scripts/Server/PublicMetadata.cs`
- `Assets/Scripts/Server/TrainingSession.cs`
- `Assets/Scripts/Server/WarehouseSession.cs`
- `Assets/Scripts/SkillS/SkillShortcutSlotUI.cs`
- `Assets/Scripts/UI/TradeWindowUI.cs`
- `Assets/Scripts/UI/WarehouseWindow.cs`
- `Assets/Scripts/VisibilityChecks.cs`
- `Assets/Scripts/WorldItemDrop.cs`
- `Assets/Scripts/Inventory/ItemPolicy.cs`
- `Assets/Scripts/ItemImportChecks.cs`
- `Assets/Scripts/ItemImporterWindow.cs`
- `Assets/Scripts/QuestInventoryChecks.cs`
