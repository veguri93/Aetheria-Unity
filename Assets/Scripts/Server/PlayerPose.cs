using System;
using System.Globalization;
using System.IO;
using System.Text;

internal enum PoseKind { Baseline, Teleport, Respawn, Correction }

internal sealed class OwnerPoseState
{
    internal ulong? Revision { get; private set; }
    private ushort pendingRelocation;
    internal bool CanPublish => Revision.HasValue && pendingRelocation == 0;

    internal void BeginRelocation(ushort packet)
    {
        // An untagged relocation may already be in flight when 114 is enabled.
        if (Revision.HasValue) pendingRelocation = packet;
    }

    internal bool Accept(PlayerPose pose)
    {
        if (Revision.HasValue && pose.Revision <= Revision.Value) return false;
        bool expected = pose.Kind switch
        {
            PoseKind.Baseline => !Revision.HasValue,
            PoseKind.Teleport => pendingRelocation == 51,
            // Forced steps arrive alone. A rejected walk sends 51 first.
            PoseKind.Correction => Revision.HasValue && (pendingRelocation == 0 || pendingRelocation == 51),
            PoseKind.Respawn => pendingRelocation == 19,
            _ => false
        };
        if (!expected) throw new InvalidDataException("Unexpected owner pose sequence.");
        Revision = pose.Revision;
        pendingRelocation = 0;
        return true;
    }
}

internal readonly struct PlayerPose
{
    internal readonly PoseKind Kind;
    internal readonly int SessionId;
    internal readonly ulong Revision;
    internal readonly float X, Y, Z, Yaw;

    private PlayerPose(PoseKind kind, int id, ulong revision, float x, float y, float z, float yaw)
    {
        Kind = kind;
        SessionId = id;
        Revision = revision;
        X = x;
        Y = y;
        Z = z;
        Yaw = yaw;
    }

    private const NumberStyles Decimal = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
    private static bool Number(string field, out float value) =>
        float.TryParse(field, Decimal, CultureInfo.InvariantCulture, out value) &&
        field.IndexOf('\0') < 0 && !float.IsNaN(value) && !float.IsInfinity(value);

    // Older text packets are formatted using the server's current decimal separator.
    internal static bool LegacyNumber(string field, out float value) => Number(field.Replace(',', '.'), out value);

    internal static PlayerPose Decode(byte[] bytes)
    {
        var f = Encoding.ASCII.GetString(bytes).Split('|');
        if (f.Length != 8 || f[0] != "1" || f[1].Length != 1 || f[1][0] < '0' || f[1][0] > '3' ||
            !int.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0 ||
            !ulong.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out ulong revision) ||
            f[2].IndexOf('\0') >= 0 || f[3].IndexOf('\0') >= 0 ||
            !Number(f[4], out float x) || !Number(f[5], out float y) || !Number(f[6], out float z) || !Number(f[7], out float yaw))
            throw new InvalidDataException("Invalid authoritative player pose.");
        return new PlayerPose((PoseKind)(f[1][0] - '0'), id, revision, x, y, z, yaw);
    }

    internal static string Movement(ulong? revision, float x, float y, float z, float yaw)
    {
        string coordinates = FormattableString.Invariant($"{x:R}|{y:R}|{z:R}|{yaw:R}");
        return revision.HasValue ? FormattableString.Invariant($"1|{revision.Value}|{coordinates}") : coordinates;
    }
}
