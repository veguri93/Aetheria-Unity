using System.Text;
using UnityEngine;

public static class PlayerMovePacketHandler
{
    public static void Handle(
        ClientPacket packet)
    {
        string data =
            Encoding.UTF8.GetString(
                packet.Data);

        string[] parts =
            data.Split('|');

        if (parts.Length != 5)
            return;

        if (!int.TryParse(
                parts[0],
                out int playerId) ||
            !PlayerPose.LegacyNumber(
                parts[1],
                out float x) ||
            !PlayerPose.LegacyNumber(
                parts[2],
                out float y) ||
            !PlayerPose.LegacyNumber(
                parts[3],
                out float z) ||
            !PlayerPose.LegacyNumber(
                parts[4],
                out float rotationY))
        {
            return;
        }

        Vector3 position =
            new Vector3(
                x,
                y,
                z);

        PlayerManager.Instance?
            .UpdatePlayerPosition(
                playerId,
                position,
                rotationY);
    }
}