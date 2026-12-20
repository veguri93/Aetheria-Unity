using System.Globalization;
using System.IO;
using System.Text;

// Owned by one channel. Only the server's absolute balance changes the view.
internal sealed class SkillPointSession
{
    internal bool Ready { get; private set; }
    internal bool Disabled { get; private set; }
    internal long Balance { get; private set; }

    internal void Apply(ClientPacket packet)
    {
        var fields = Encoding.UTF8.GetString(packet.Data).Split('|');
        var culture = CultureInfo.InvariantCulture;
        if (packet.Type != 129 || fields.Length != 5 || fields[0] != "1" ||
            !long.TryParse(fields[2], NumberStyles.None, culture, out long balance) ||
            !long.TryParse(fields[3], NumberStyles.AllowLeadingSign, culture, out long amount) ||
            !int.TryParse(fields[4], NumberStyles.None, culture, out int skill) ||
            System.Array.Exists(fields, field => field.Contains('\0')))
            throw new InvalidDataException("Invalid SP event.");

        bool valid = fields[1] switch
        {
            "balance" or "disabled" => !Ready && amount == 0 && skill == 0,
            "monster" or "quest" => Ready && !Disabled && amount > 0 && skill == 0,
            "learn" or "upgrade" => Ready && amount <= 0 && skill > 0 && (!Disabled || amount == 0),
            "insufficient" => Ready && !Disabled && amount > 0 && skill > 0,
            _ => false
        };
        if (!valid) throw new InvalidDataException("Unexpected SP event.");

        if (!Ready) Disabled = fields[1] == "disabled";
        Ready = true;
        Balance = balance;
    }
}
