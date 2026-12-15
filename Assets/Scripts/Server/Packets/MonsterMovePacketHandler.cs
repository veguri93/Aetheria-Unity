using System.Globalization;
using System.Text;
using UnityEngine;

public static class MonsterMovePacketHandler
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
                out int objectId) ||
            !float.TryParse(
                parts[1],
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out float x) ||
            !float.TryParse(
                parts[2],
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out float y) ||
            !float.TryParse(
                parts[3],
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out float z) ||
            !float.TryParse(
                parts[4],
                NumberStyles.Float, CultureInfo.InvariantCulture,
                out float rotation))
        {
            return;
        }

        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) || !float.IsFinite(rotation))
            return;

        if (MonsterManager.Instance == null)
            return;

        if (!MonsterManager.Instance.TryGetMonster(
                objectId,
                out Monster monster))
        {
            return;
        }

        monster.SetServerMovement(
            new Vector3(
                x,
                y,
                z),
            rotation);
    }
}