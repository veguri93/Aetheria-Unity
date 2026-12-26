
public class ClientItemInstance
{
    public int ObjectId { get; }
    public int ItemId { get; }

    public int Quantity { get; private set; }

    public string EquippedSlot { get; private set; }

    internal bool SnapshotQuest { get; }
    public bool IsQuestItem => SnapshotQuest || ItemPolicy.Lookup(ItemId)?.Quest==true;
    public bool HasDropRules { get; }
    public bool Stackable { get; }
    public bool Droppable { get; }

    public bool IsEquipped =>
        EquippedSlot != "None";

    public string Tier { get; }
    public string DisplayType { get; }

    public double? PhysicalAttack { get; }
    public double? MagicAttack { get; }
    public double? CastingSpeed { get; }
    public double? AttackSpeed { get; }

    public ClientItemInstance(
        int objectId,
        int itemId,
        int quantity,
        string equippedSlot,
        bool isQuestItem = false,
        string tier = "None",
        string displayType = "",
        double? physicalAttack = null,
        double? magicAttack = null,
        double? castingSpeed = null,
        double? attackSpeed = null,
        bool? stackable = null,
        bool? droppable = null)
    {
        ObjectId = objectId;
        ItemId = itemId;
        Quantity = quantity;
        EquippedSlot = equippedSlot;
        SnapshotQuest = isQuestItem;
        HasDropRules = stackable.HasValue && droppable.HasValue;
        Stackable = stackable ?? false;
        Droppable = droppable ?? false;

        Tier = tier;
        DisplayType = displayType;

        PhysicalAttack = physicalAttack;
        MagicAttack = magicAttack;
        CastingSpeed = castingSpeed;
        AttackSpeed = attackSpeed;
    }

    public void SetQuantity(int quantity)
    {
        if (Quantity == quantity) return;
        Quantity = quantity;
        ClientInventory.NotifyChanged();
    }

    public void SetEquippedSlot(
        string equippedSlot)
    {
        if(EquippedSlot==equippedSlot)return;
        EquippedSlot = equippedSlot;
        ClientInventory.NotifyChanged();
    }
}

