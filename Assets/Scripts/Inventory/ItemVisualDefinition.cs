
using System;
using UnityEngine;

[Serializable]
public class ItemVisualDefinition
{
    [SerializeField]
    private int itemId;

    [SerializeField]
    private string itemName;

    [SerializeField]
    private string type;

    [SerializeField] private string itemCategory;
    [SerializeField] private string iconKey;
    public string CategoryLabel=>EquipmentDetails.Item(itemId).Text("itemCategory")??itemCategory;
    public string IconKey=>EquipmentDetails.Item(itemId).Text("iconKey")??iconKey;

    [TextArea(2, 5)]
    [SerializeField]
    private string description;

    [SerializeField]
    private Sprite icon;

    [SerializeField]
    private GameObject prefab;

    [Tooltip("Reuse the local transform of this authored weapon when equipping the visual prefab.")]
    [SerializeField] private int gripReference;
    internal int GripReference => gripReference;

    [Header("Ground Drop Visual")]

    [SerializeField]
    private Vector3 groundPosition = Vector3.zero;

    [SerializeField]
    private Vector3 groundRotation = Vector3.zero;

    [SerializeField]
    private Vector3 groundScale = Vector3.one;

    public int ItemId => itemId;
    public string ItemName => EquipmentDetails.Item(itemId).Text("name") ??
        (string.IsNullOrWhiteSpace(itemName) ? "Item #" + itemId : itemName);
    public string Type => EquipmentDetails.Item(itemId).Text("category") ?? type;
    public string Description => EquipmentDetails.Item(itemId).Text("description") is string text &&
        !string.IsNullOrWhiteSpace(text) ? text : description;
    internal Sprite AuthoredIcon => icon;
    public Sprite Icon => icon ? icon : EquipmentDetails.Catalog?.Icon(itemId) ?? RegistryDisplay.Neutral;
    internal static ItemVisualDefinition Unresolved(int id) => new ItemVisualDefinition
    {
        itemId = id, type = string.Empty, description = "Item details unavailable."
    };
    public GameObject Prefab => prefab;

    public Vector3 GroundPosition => groundPosition;
    public Vector3 GroundRotation => groundRotation;
    public Vector3 GroundScale => groundScale;
}
