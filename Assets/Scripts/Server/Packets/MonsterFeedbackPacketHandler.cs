using System.Globalization;
using System.Text;

// Called only by a channel that negotiated combat and effect feedback.
internal static class MonsterFeedbackPacketHandler
{
    private static bool Number(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool Flag(string value) => value == "0" || value == "1";

    internal static void Handle(ClientPacket packet)
    {
        // Both relevant v1 forms are ASCII subsets of UTF-8. Other effect
        // subtypes belong to the skill UI and have no monster presentation.
        if (packet.Data.Length == 0 || packet.Data.Length > 128) return;
        foreach (byte b in packet.Data)
            if (b < 32 || b > 126) return;
        string[] f = Encoding.ASCII.GetString(packet.Data).Split('|');
        if (f[0] != "1" || !MonsterManager.Instance) return;

        if (packet.Type == 127)
        {
            // Only M -> P basic attacks. P -> M (including DoT) cannot
            // identify a monster's target. A miss is still a swing.
            if (f.Length != 11 || f[1] != "M" || f[3] != "P" || f[5] != "0" ||
                !Number(f[2], out int source) || source <= 0 ||
                !Number(f[4], out int victim) || victim <= 0 ||
                !Flag(f[6]) || !Flag(f[7]) || !Flag(f[8]) ||
                !Number(f[9], out _) || !Number(f[10], out _)) return;

            if (MonsterManager.Instance.TryGetMonster(source, out var monster) && monster)
                monster.ShowServerAttack();
            return;
        }

        if (packet.Type != 131 || f.Length != 4 || f[1] != "aggro" ||
            !Number(f[2], out int id) || id <= 0 || !Number(f[3], out int target)) return;
        // Acquisition goes to the new owner, release (0) to the previous one.
        // Neither implies a strike or authorizes turning toward this client.
        if (target != 0 && (!LocalPlayer.Instance || target != LocalPlayer.Instance.PlayerId)) return;
        if (MonsterManager.Instance.TryGetMonster(id, out var actor) && actor)
            actor.SetLocalAggro(target != 0);
    }
}
