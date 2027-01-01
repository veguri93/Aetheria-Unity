using System;
using System.Globalization;
using UnityEngine;

// Packet 131 carries events for the receiving player, not a world status snapshot.
internal static class AdvancedEffects
{
    private static bool Read(string value, out int number, int min = 1, int max = int.MaxValue) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
        number >= min && number <= max;

    internal static string PlayerLabel(int session)
    {
        if (LocalPlayer.Instance && LocalPlayer.Instance.PlayerId == session) return "You";
        if (PlayerManager.Instance && PlayerManager.Instance.TryGetPlayer(session, out var actor) &&
            !string.IsNullOrEmpty(actor.Name)) return actor.Name;
        return "Player #" + session;
    }

    private static bool? Positive(string kind) => kind switch
    {
        "RestoreOverTime" or "Absorb" or "Buff" or "Resistance" or "Immunity" => true,
        "DamageOverTime" or "Debuff" or "Stun" or "Root" or "Silence" or "Sleep" or
        "Fear" or "Slow" or "Disarm" or "Taunt" => false,
        _ => null
    };

    private static void Notify(string text) =>
        ChatManager.Instance?.AddCombatMessage(GameMessageType.System, text);

    private static BuffBarUI Bar => UnityEngine.Object.FindAnyObjectByType<BuffBarUI>(FindObjectsInactive.Include);

    internal static void Handle(string[] f, double receivedAt, GameplayChannel channel)
    {
        if (f.Length < 3) return;
        if (f[1] == "offer")
        {
            if (f.Length == 6 && f[2].Length == 32 && Guid.TryParseExact(f[2], "N", out _) &&
                Read(f[3], out int caster) && Read(f[4], out int spell) && Read(f[5], out int ms, 100, 120000) &&
                RespawnWindow.Instance && LocalPlayer.Instance && caster != LocalPlayer.Instance.PlayerId)
                RespawnWindow.Instance.Offer(channel, f[2], caster, spell, receivedAt + ms / 1000d);
            return;
        }

        if (!Read(f[2], out int skill)) return;
        switch (f[1])
        {
            case "add" when f.Length == 8 && Read(f[3], out int index, 0, 7) &&
                 Positive(f[4]) is bool positive && Read(f[5], out int duration, 100, 86400000) &&
                 Read(f[6], out int stacks, 1, 10) && Read(f[7], out int source):
                Bar?.ApplyEffect(skill, index, f[4], positive, duration, stacks, source, receivedAt);
                break;
            case "end" when f.Length == 4 && Read(f[3], out int removed, 0, 7):
                Bar?.EndEffect(skill, removed);
                break;
            case "resist" when f.Length == 5 && Read(f[3], out int resisted, 0, 7) && Read(f[4], out int target):
                Notify($"Target #{target} resisted {SkillPresentation.Name(skill)} (effect #{resisted}).");
                break;
            case "interrupt" when f.Length == 3:
                Notify($"Your cast of {SkillPresentation.Name(skill)} was interrupted.");
                break;
            case "strip" when f.Length == 5 && Read(f[3], out int affected) && Read(f[4], out int count, 0, 64):
                // Neither the target namespace nor cleanse versus dispel is supplied.
                Notify($"{SkillPresentation.Name(skill)} removed {count} {(count == 1 ? "effect" : "effects")} from target #{affected}.");
                break;
        }
    }
}
