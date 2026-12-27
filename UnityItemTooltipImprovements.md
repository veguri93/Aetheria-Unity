# Unity item tooltip improvements

## Synchronization

On 27 December 2026 the existing Item Importer updated 374 of 374 registered fallback descriptions from the server XML. No assets were recreated. A second synchronization wrote zero changes. The before/after comparison preserved GUIDs, categories, prefabs, weapon grips and ground transforms. Only Thick Fur (5023) changed sprite, from the Veyr coin to the approved 32×32 thick_fur.png. Its bytes matched the artwork source and the binding survived a repeat scan.

For future changes use **Tools → Aetheia → Item Importer → Scan and Preview → Synchronize Existing Items → Validate Registry**. Verified nonblank runtime metadata overrides local text. The existing 136–138 digest and chunk checks are unchanged. Cache publication retries transient I/O failures twice while retaining the previously verified file until atomic replacement. An unwritable cache still allows a verified download to be used in memory.

## Shared presentation

ItemTooltipUI measures the title, category, optional tier and each body section before placing dividers. It keeps the existing shared panel, uses a gold border and warm text, wraps plain text and places the panel relative to the hovered control within the root canvas. Open tooltips follow resizing and scaling without intercepting input. Empty sections collapse. Equipment includes level, slots, modifiers, applicable sets and conditional mastery information. Potions retain restoration and reuse details. Quest protection and template restrictions are informational.

The same component serves Inventory, Quest Items, equipment, warehouse, trade, merchant and multisell offers, purchase icons and costs, and item shortcuts. Template-only hovers do not borrow another instance's stats. All 12 category labels come from one display mapping. No category identifiers, item permissions, protocols or gameplay rules were changed.

## Files

- 374 existing item assets under Assets/Database and Assets/Items, including Assets/Database/thick fur.asset. No new icon files were needed.
- Assets/Scripts/Inventory — ItemTooltipUI.cs, ItemVisualDefinition.cs, ItemPolicy.cs, EquipmentDetails.cs, MultiSellEntryUI.cs, PurchaseDetailsWindow.cs, PurchaseCostRowUI.cs
- Assets/Scripts/UI — TradeWindowUI.cs and WarehouseItemHover.cs
- Assets/Scripts/SkillS/SkillShortcutSlotUI.cs and Assets/Scripts/Server/PublicMetadata.cs
- Assets/Scripts/TooltipChecks.cs and its Unity metadata, plus Assets/Scripts/QuestInventoryChecks.cs

## Limitations

The 240 armor templates still use the neutral icon. No separate authoritative rarity field is available. Existing icon backgrounds remain intact. Very large future content may scale down to stay inside the canvas. Isolated captures use simulated metadata and local fallback assets. The active catalog has no dedicated quest template. No authenticated gameplay, server changes, database work or full executable build was performed.

## Verification

Fresh baseline **1,549/1,549**. All 1,509 previous checks passed in the full run. The finalized 40 tooltip checks passed in the focused replay. Repeated cases count once. Separate class paths passed 111/111 (23 active and 88 preview). Editor and Windows development player scripts compiled with zero errors and existing warnings. Unity had unsaved scene state, so the tests used the open Recovery scene without saving or reopening it. The standard runner was restored afterward.

The tests cover all descriptions and labels, a description-only revision and subsequent cache hit, local fallback, long text, all four edges, separators, transparent pointer handling, shared hover clearing, protected items, potions, armor, weapons and Thick Fur. One early replay left a stale disk cache. The cause was not confirmed. Subsequent verified replacements passed. Visual inspection used one Unity Game view size, without a physical multi-resolution sweep.

### Captures from the isolated Unity fixture

![Greater Weapon Empowerment Scroll](Builds/Tooltips/Scroll.png)
![Thick Fur](Builds/Tooltips/ThickFur.png)
![Charcoal](Builds/Tooltips/Charcoal.png)
![Ironbound Helmet](Builds/Tooltips/Armor.png)
![Health Potion](Builds/Tooltips/Potion.png)
