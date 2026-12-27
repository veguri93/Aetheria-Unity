using System;
using System.Linq;
using System.Text.Json;

// Only verified wire data can grant a permission. The editor category is for display.
internal enum ItemCategory
{
    Weapon, Armor, Accessory, Currency, Consumable, CraftingMaterial, EmpowermentScroll,
    QuestItem, Spellbook, Recipe, SpecialItem, Miscellaneous
}
internal static class ItemLabels
{
    internal static string Category(string key) => key switch
    {
        "Weapon" => "Weapon", "Armor" => "Armor", "Accessory" => "Accessory",
        "Currency" => "Currency", "Consumable" => "Consumable",
        "CraftingMaterial" => "Crafting Material", "EmpowermentScroll" => "Empowerment Scroll",
        "QuestItem" => "Quest Item", "Spellbook" => "Spellbook", "Recipe" => "Recipe",
        "SpecialItem" => "Special Item", "Miscellaneous" => "Miscellaneous",
        "Potion" => "Potion", _ => "Item"
    };
}

internal enum ItemRight { Trade, Drop, Sell, Destroy, Warehouse, Multisell, Use, Equip }

internal sealed class ItemPolicy
{
    static readonly string[] Names={"trade","drop","sell","destroy","warehouse","multisell","use","equip"};
    internal readonly ItemCategory Category;
    internal readonly bool Quest,Consistent;
    readonly int mask;
    internal bool Allows(ItemRight right)=>Consistent && !Quest && (mask & (1<<(int)right))!=0;

    internal ItemPolicy(JsonElement row)
    {
        string value=row.Text("itemCategory");
        PublicMetadata.Require(Enum.TryParse(value,out Category) && Enum.IsDefined(typeof(ItemCategory),Category) && Category.ToString()==value);
        bool flag=row.GetProperty("isQuestItem").GetBoolean();
        Quest=flag || Category==ItemCategory.QuestItem;
        var permissions=row.GetProperty("permissions");
        for(int i=0;i<Names.Length;i++)
            if(permissions.GetProperty(Names[i]).GetBoolean()) mask|=1<<i;
        Consistent=flag==(Category==ItemCategory.QuestItem) && row.Text("category")==Primary(Category);
    }
    internal static string Primary(ItemCategory value)=>value switch {
        ItemCategory.Weapon=>"Weapon",ItemCategory.Armor or ItemCategory.Accessory=>"Armor",_=>"EtcItem"};
    internal static ItemPolicy Lookup(int id)=>EquipmentDetails.Catalog is PublicMetadata data &&
        data.Policies.TryGetValue(id,out var p)?p:null;
    internal static bool Protected(int id)=>Lookup(id)?.Quest==true ||
        ClientInventory.Items.Any(i=>i.ItemId==id && i.SnapshotQuest);
    internal static bool Allowed(int id,ItemRight right)
    {
        if(Protected(id)) return false;
        var data=EquipmentDetails.Catalog;
        if(data!=null && data.HasPolicies) return Lookup(id)?.Allows(right)==true;
        // Explicit legacy sessions have no policy table. Retain their original action paths.
        return !GameServerConnection.Instance || !GameServerConnection.Instance.PolicyRequired;
    }
    internal static bool Actionable(int id)=>Allowed(id,ItemRight.Use)||Allowed(id,ItemRight.Equip);
    internal static bool CanExchange(MerchantOffer offer)=>offer!=null && Allowed(offer.ItemId,ItemRight.Multisell) &&
        offer.Products.Concat(offer.Costs).All(p=>Allowed(p.ItemId,ItemRight.Multisell));
}
