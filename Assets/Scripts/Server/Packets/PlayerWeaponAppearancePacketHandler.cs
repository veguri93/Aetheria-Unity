using System.Globalization;
using System.Text;

internal static class PlayerWeaponAppearancePacketHandler
{
    internal static void Handle(ClientPacket packet)
    {
        // Two nonnegative decimal Int32 values and one separator, with no terminator.
        byte[] bytes = packet.Data;
        if (bytes == null || bytes.Length < 3 || bytes.Length > 26) return;
        string payload = Encoding.UTF8.GetString(bytes);
        int separator = payload.IndexOf('|');
        if (separator <= 0 || payload.IndexOf('\0') >= 0) return;
        if (!int.TryParse(payload.Substring(0, separator), NumberStyles.None,
                CultureInfo.InvariantCulture, out int sessionId) || sessionId == 0) return;
        string appearance = payload.Substring(separator + 1);
        var views = GameServerConnection.Instance?.Views;
        if (views == null && appearance == "body:Dwarf:Male")
        {
            PlayerManager.Instance?.ShowMaleDwarf(sessionId);
            return;
        }
        if (!int.TryParse(appearance, NumberStyles.None,
                CultureInfo.InvariantCulture, out int weaponTemplateId)) return;

        // Extended sessions always receive complete views. A revisionless echo cannot override one.
        if (views == null) PlayerManager.Instance?.UpdatePlayerWeapon(sessionId, weaponTemplateId);
    }
}
