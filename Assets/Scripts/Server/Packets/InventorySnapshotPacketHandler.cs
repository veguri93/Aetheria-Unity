
using System.Globalization;
using System.Text;
using UnityEngine;

public static class InventorySnapshotPacketHandler
{
    public static void Handle(
        ClientPacket packet)
    {
        string data =
            Encoding.UTF8.GetString(packet.Data);

        var snapshot=new System.Collections.Generic.Dictionary<int,ClientItemInstance>();

        if (!string.IsNullOrWhiteSpace(data))
        {
            string[] entries =
                data.Split(
                    ';',
                    System.StringSplitOptions
                        .RemoveEmptyEntries);

            foreach (string entry in entries)
            {
                string[] parts = entry.Split(',');

                if (parts.Length < 4 || parts.Length>13) throw new System.IO.InvalidDataException("Invalid inventory row.");

                if (!int.TryParse(
                        parts[0], out int objectId) ||
                    !int.TryParse(
                        parts[1], out int itemId) ||
                    !int.TryParse(
                        parts[2], out int quantity))
                {
                    throw new System.IO.InvalidDataException("Invalid inventory identity.");
                }

                if(objectId<=0 || itemId<=0 || quantity<0 || snapshot.ContainsKey(objectId))
                    throw new System.IO.InvalidDataException("Invalid inventory instance.");
                if(quantity==0) continue;
                string equippedSlot = parts[3].Length==0?"None":parts[3];

                bool isQuestItem = false;

                if (parts.Length >= 5)
                {
                    if(!bool.TryParse(parts[4],out isQuestItem)) throw new System.IO.InvalidDataException("Invalid quest marker.");
                }

                string tier =
                    parts.Length >= 6
                        ? parts[5]
                        : "None";

                string displayType =
                    parts.Length >= 7
                        ? parts[6]
                        : string.Empty;

                ClientItemInstance item = new(
                    objectId,
                    itemId,
                    quantity,
                    equippedSlot,
                    isQuestItem,
                    tier,
                    displayType,
                    ReadStat(parts, 7),
                    ReadStat(parts, 8),
                    ReadStat(parts, 9),
                    ReadStat(parts, 10),
                    ReadFlag(parts, 11),
                    ReadFlag(parts, 12));

                snapshot.Add(objectId,item);
            }
        }

        ClientInventory.Replace(snapshot);
        InventoryUI inventoryUI =
            Object.FindAnyObjectByType<InventoryUI>();

        inventoryUI?.Refresh();
        EquipmentUI.Instance?.RefreshFromInventory();
        LocalPlayer.Instance?.GetComponent<CharacterEquipmentVisual>()?.Refresh();
    }

    private static bool? ReadFlag(string[] parts, int index) =>
        index < parts.Length && bool.TryParse(parts[index], out bool value) ? value : null;

    private static double? ReadStat(
        string[] parts,
        int index)
    {
        if (index >= parts.Length)
            return null;

        if (double.TryParse(
                parts[index],
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double value))
        {
            return value;
        }

        return null;
    }
}
