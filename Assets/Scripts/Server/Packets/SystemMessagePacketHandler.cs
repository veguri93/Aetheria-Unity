
using System.Text;
using UnityEngine;

public static class SystemMessagePacketHandler
{
    public static void Handle(
        ClientPacket packet, bool combatFeedback = false)
    {
        string data =
            Encoding.UTF8.GetString(
                packet.Data);

        string[] parts =
            data.Split('|');

        if (!int.TryParse(
                parts[0],
                out int messageId))
        {
            return;
        }

        // Private, already formatted text. Do not substitute tokens or reformat it as potion feedback.
        if(messageId==61 && parts.Length==2 && parts[1].StartsWith("[Suspicious] ",System.StringComparison.Ordinal))
        {
            if(ChatManager.Instance)ChatManager.Instance.AddCombatMessage(GameMessageType.System,parts[1],61);
            return;
        }

        // The heal handler sends 18 after the same applied gain in 147.
        if (messageId==18 && CombatSession.Current!=null) return;
        // Current server duplicates PvP losses (3, 19) and basic misses (56).
        if (combatFeedback && (messageId == 3 || messageId == 19 || messageId == 56)) return;

        SystemMessage message =
            SystemMessageTable.Get(
                messageId);

        if (message == null)
        {
            Debug.LogWarning(
                $"Unknown system message ID: {messageId}");

            return;
        }

        string text =
            message.Text;

        for (int i = 1;
             i < parts.Length;
             i++)
        {
            text =
                text.Replace(
                    $"${i}",
                    parts[i]);
        }

        // Only the committed recipient gets 9. Party observers get 47, failure is 10.
        if (messageId == 9)
        {
            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[1])) return;
            string name = parts[1];
            int split = name.IndexOf(' ');
            if (split>0 && split+1<name.Length &&
                int.TryParse(name.Substring(0,split),System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,out var count) && count>1)
                name = ItemTooltipUI.StackLabel(name.Substring(split+1),count);
            text = "You picked up "+name+".";
        }

        if (messageId == 61 && GameServerConnection.Potions is PotionSession potions)
            text = potions.FormatMessage(text);

        // Pass the original message ID so ChatManager
        // can select the appropriate category color.
        ChatManager.Instance?.AddCombatMessage(
            GameMessageType.System,
            text,
            messageId);
    }
}
