using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// One interaction belongs to one authenticated connection. Only the NPC action
// can start it. A refresh has no sequence field, so accept it only in the
// ordered inventory -> warehouse -> result exchange for the current token.
internal sealed class WarehouseSession
{
    internal const int Deposit = 1;
    internal const int Withdraw = 2;
    internal const int Capacity = 100;

    internal readonly struct Entry
    {
        internal readonly ClientItemInstance Item;
        internal readonly int Enchant;

        internal Entry(ClientItemInstance item, int enchant)
        {
            Item = item;
            Enchant = enchant;
        }
    }

    private readonly Action<ushort, string> send;
    private readonly HashSet<string> retired = new HashSet<string>(StringComparer.Ordinal);
    private int npc;
    private string token;
    private long sequence;
    private bool inventoryReceived, storageReceived;
    private double deadline, expires;
    internal int Mode { get; private set; }
    internal bool Opening => npc != 0 && token == null;
    internal bool Active => token != null;
    internal bool Pending { get; private set; }
    internal string Message { get; private set; }
    internal IReadOnlyDictionary<int, Entry> Items => items;
    private Dictionary<int, Entry> items = new Dictionary<int, Entry>();

    internal WarehouseSession(Action<ushort, string> sender) => send = sender;

    internal bool Begin(int objectId, int mode, double now)
    {
        if (Pending || Opening || objectId <= 0 || (mode != Deposit && mode != Withdraw)) return false;
        Close();
        npc = objectId;
        Mode = mode;
        deadline = now + 10;
        Message = "Opening your warehouse…";
        return true;
    }

    internal void Close(string message = null)
    {
        string closing = token;
        if (closing != null) retired.Add(closing);
        token = null;
        npc = Mode = 0;
        sequence = 0;
        Pending = false;
        items.Clear();
        Message = message;
        if (closing != null) send(121, closing);
    }

    internal void Disconnect()
    {
        token = null;
        Close();
        retired.Clear();
    }

    internal bool Tick(double now)
    {
        if ((Opening || Pending) && now >= deadline)
        {
            Close(Pending
                ? "Transfer unconfirmed. Check both balances with the keeper before retrying."
                : "No response. Speak to the warehouse keeper again.");
            return true;
        }
        if (Active && !Pending && now >= expires)
        {
            Close("Warehouse access expired. Speak to the keeper again.");
            return true;
        }
        return false;
    }

    private static bool Number(string value, out int number) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    internal void InventoryReceived()
    {
        if (Pending) inventoryReceived = true;
    }

    internal bool Snapshot(string payload, double now)
    {
        if (!Opening && !Pending) return false;
        string[] fields = payload.Split('|');
        if (fields.Length != 5 || fields[0].Length != 32 || !Guid.TryParseExact(fields[0], "N", out _) ||
            retired.Contains(fields[0]) || !Number(fields[1], out int source) || source != npc ||
            !Number(fields[2], out int mode) || mode != Mode ||
            !Number(fields[3], out int capacity) || capacity != Capacity) return false;
        if (Pending && (fields[0] != token || !inventoryReceived || storageReceived)) return false;

        var parsed = new Dictionary<int, Entry>();
        if (fields[4].Length != 0)
        {
            foreach (string row in fields[4].Split(';'))
            {
                string[] p = row.Split(',');
                if (parsed.Count >= Capacity || p.Length != 4 ||
                    !Number(p[0], out int id) || id <= 0 || parsed.ContainsKey(id) ||
                    !Number(p[1], out int template) || template <= 0 ||
                    !Number(p[2], out int count) || count <= 0 ||
                    !Number(p[3], out int enchant)) return false;
                parsed.Add(id, new Entry(new ClientItemInstance(id, template, count, "None"), enchant));
            }
        }
        items = parsed;
        if (Opening)
        {
            token = fields[0];
            expires = now + 600;
            Message = Mode == Deposit ? "Select an inventory item to deposit." : "Select a stored item to withdraw.";
        }
        else storageReceived = true;
        return true;
    }

    internal ClientItemInstance Source(int id)
    {
        if (!Active) return null;
        if (Mode == Withdraw) return items.TryGetValue(id, out var entry) && ItemPolicy.Allowed(entry.Item.ItemId,ItemRight.Warehouse) ? entry.Item : null;
        return ClientInventory.TryGetItem(id, out var item) && ItemPolicy.Allowed(item.ItemId,ItemRight.Warehouse) && !item.IsEquipped ? item : null;
    }

    internal bool Submit(int objectId, int template, int quantity, double now)
    {
        if (Tick(now) || !Active || Pending) return false;
        var item = Source(objectId);
        if (item == null || item.ItemId != template || quantity < 1 || quantity > item.Quantity ||
            (item.HasDropRules && !item.Stackable && quantity != 1))
        {
            Message = "Check the item and available quantity.";
            return false;
        }
        // A full warehouse can still accept a merge. Only the server knows
        // the enchant level of the inventory stack and its maximum size.
        if (Mode == Deposit && items.Count >= Capacity &&
            ((item.HasDropRules && !item.Stackable) || !items.Values.Any(x => x.Item.ItemId == template)))
        {
            Message = "Warehouse full. Withdraw an item to free a slot.";
            return false;
        }
        Pending = true;
        inventoryReceived = storageReceived = false;
        deadline = now + 30;
        Message = "Waiting for transfer confirmation…";
        sequence++;
        send(Mode == Deposit ? (ushort)118 : (ushort)119,
            FormattableString.Invariant($"{token}|{sequence}|{objectId}|{quantity}"));
        return true;
    }

    internal bool Result(string payload)
    {
        if (Opening && payload == "|0|Unavailable")
        {
            Close("Warehouse unavailable. Check your distance and finish any trade.");
            return true;
        }
        if (!Pending) return false;
        string[] p = payload.Split('|');
        if (p.Length != 3 || p[0] != token ||
            !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out long id) ||
            id != sequence) return false;

        switch (p[2])
        {
            case "Committed":
            case "RolledBack":
                if (!storageReceived)
                {
                    Close("Incomplete refresh. Sign in again to verify your items.");
                    break;
                }
                Pending = false;
                Message = p[2] == "RolledBack" ? "Transfer rolled back. Balances refreshed." :
                    Mode == Deposit ? "Deposit complete." : "Withdrawal complete.";
                break;
            case "Busy":
                Pending = false;
                Message = "Inventory busy. Wait a moment and try again.";
                break;
            case "Rejected":
                Close("Transfer rejected. Check range, capacity and quantity, then reopen with the keeper.");
                break;
            case "Unavailable":
                Close("Storage unavailable. Verify your items before trying again.");
                break;
            case "CommittedRefreshRequired":
                Close("Transfer completed. Sign in again to refresh your items.");
                break;
            case "RolledBackRefreshRequired":
                Close("Transfer rolled back. Sign in again to refresh your items.");
                break;
            default:
                return false;
        }
        return true;
    }
}
