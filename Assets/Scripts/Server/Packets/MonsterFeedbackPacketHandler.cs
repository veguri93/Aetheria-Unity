using System.Globalization;
using System.Text;

// Called only by a channel that negotiated combat and effect feedback.
internal static class MonsterFeedbackPacketHandler
{
    private static bool Number(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool Flag(string value) => value == "0" || value == "1";

    internal static void Handle(ClientPacket packet, GameplayChannel channel)
    {
        // All current v1 forms are ASCII subsets of UTF-8.
        if (packet.Data.Length == 0 || packet.Data.Length > 128) return;
        foreach (byte b in packet.Data)
            if (b < 32 || b > 126) return;
        string[] f = Encoding.ASCII.GetString(packet.Data).Split('|');
        if (f[0] != "1") return;

        if (packet.Type == 127)
        {
            ShowImpact(f);
            return;
        }

        if (packet.Type != 131 || f.Length < 2) return;
        if (f[1] != "aggro")
        {
            if (!channel.Capabilities.Presentation || f[1] is "offer" or "strip")
                AdvancedEffects.Handle(f, packet.ReceivedAt, channel);
            return;
        }
        if (!MonsterManager.Instance || f.Length != 4 ||
            !Number(f[2], out int id) || id <= 0 || !Number(f[3], out int target)) return;
        // Acquisition goes to the new owner, release (0) to the previous one.
        // Neither implies a strike or authorizes turning toward this client.
        if (target != 0 && (!LocalPlayer.Instance || target != LocalPlayer.Instance.PlayerId)) return;
        if (MonsterManager.Instance.TryGetMonster(id, out var actor) && actor)
            actor.SetLocalAggro(target != 0);
    }
    internal static ITargetable Resolve(string kind, int id)
    {
        if (kind == "P")
        {
            var local = LocalPlayer.Instance;
            if (local && local.PlayerId == id) return local;
            if (PlayerManager.Instance && PlayerManager.Instance.TryGetPlayer(id, out var remote))
                return remote;
        }
        else if (kind == "M" && MonsterManager.Instance &&
                 MonsterManager.Instance.TryGetMonster(id, out var mob) && mob && mob.isActiveAndEnabled)
            return mob;
        return null;
    }

    private static void ShowImpact(string[] f)
    {
        if (f.Length != 11 || !Number(f[2], out int sourceId) || sourceId <= 0 ||
            !Number(f[4], out int targetId) || targetId <= 0 || !Number(f[5], out int skill) ||
            !Flag(f[6]) || !Flag(f[7]) || !Flag(f[8]) ||
            !Number(f[9], out int hp) || !Number(f[10], out int cp)) return;

        bool hit = f[6] == "1", critical = f[7] == "1", blocked = f[8] == "1";
        if (!hit && (hp != 0 || cp != 0)) return;
        if (f[1] == "M" && (skill != 0 || f[3] != "P")) return;
        if (f[3] == "M" && cp != 0) return;

        var source = Resolve(f[1], sourceId);
        if (source == null) return;
        if (source is Monster attacker)
        {
            if (attacker.IsDead) return;
            // The swing is authoritative even if the observer has no victim model.
            // Packet 38 owns facing and 131 owns aggression.
            attacker.ShowServerAttack();
        }

        var target = Resolve(f[3], targetId);
        if (target == null) return;
        // Skills and ticks can deliver lethal 12 BEFORE 127. Keep their final
        // text on the registered corpse without restarting any animation.
        if (target is Monster victim && victim.IsDead && (skill == 0 || hp == 0)) return;
        if (skill == 0 && source is RemotePlayer remote && target is Monster)
            remote.ShowBasicAttack();

        if (!ChatManager.Instance) return;
        string from = Label(source);
        string to = Label(target);
        string action = skill == 0 ? string.Empty : $" ({SkillPresentation.Name(skill)})";
        string result = hit ? (critical ? "Critical hit" : "Hit") : "Miss";
        if (blocked) result += " · Shield block";
        if (hit) result += cp > 0 ? $" · {hp} HP / {cp} CP" : $" · {hp} HP";
        var color = hit && critical ? GameMessageType.Critical :
            target is LocalPlayer ? GameMessageType.DamageTaken :
            source is LocalPlayer ? GameMessageType.DamageDealt : GameMessageType.Normal;
        ChatManager.Instance.AddImpact(color, $"{from} -> {to}{action}  {result}");
    }

    private static string Label(ITargetable actor)
    {
        if (actor is LocalPlayer) return "You";
        if (!string.IsNullOrWhiteSpace(actor.Name)) return actor.Name;
        return (actor is Monster ? "Monster #" : "Player #") + actor.ObjectId;
    }
}
