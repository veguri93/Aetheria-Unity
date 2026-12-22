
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
