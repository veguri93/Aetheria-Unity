using System.Collections.Generic;
using UnityEngine;

public class GroundItemManager : MonoBehaviour
{
    public static GroundItemManager Instance { get; private set; }

    [SerializeField]
    private WorldItemDrop worldItemDropPrefab;

    private readonly Dictionary<int, WorldItemDrop> groundItems =
        new();

    private void Awake()
    {
        Instance = this;
    }

    internal WorldItemDrop Find(int id) => groundItems.TryGetValue(id,out var drop) ? drop : null;
    internal bool Contains(WorldItemDrop drop) => drop && drop.isActiveAndEnabled && Find(drop.ObjectId)==drop;

    internal void ClearSession()
    {
        WorldPointer.Reset();
        foreach (var drop in groundItems.Values)
            if (drop) Destroy(drop.gameObject);
        groundItems.Clear();
    }

    internal bool CanPickup(int id)=>groundItems.TryGetValue(id,out var drop) && drop && drop.isActiveAndEnabled &&
        ItemPolicy.Allowed(drop.ItemId,ItemRight.Drop);

    public void Spawn(
        int objectId,
        int itemId,
        int quantity,
        Vector3 position)
    {
        if (objectId<=0 || itemId<=0 || quantity<=0 || ItemPolicy.Protected(itemId) || Find(objectId))
            return;

        WorldItemDrop drop =
            Instantiate(
                worldItemDropPrefab,
                position,
                Quaternion.identity);

        drop.Initialize(
            objectId,
            itemId,
            quantity);

        groundItems[objectId] = drop;

    }

    public void Despawn(int objectId)
    {
        if (!groundItems.TryGetValue(
                objectId,
                out WorldItemDrop drop))
        {
            Debug.LogWarning(
                $"[GROUND ITEM] Cannot despawn. " +
                $"ObjectId={objectId} was not found.");

            return;
        }

        groundItems.Remove(
            objectId);

        if (WorldPointer.Hovered == drop) WorldPointer.Reset();
        if (drop) Destroy(drop.gameObject);

    }
}