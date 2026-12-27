using System;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
using System.Globalization;

// Read-only projection of the verified document. Never mutates an inventory object.
internal static class EquipmentDetails
{
    internal static PublicMetadata Catalog => GameServerConnection.Instance ? GameServerConnection.Instance.ItemCatalog : null;
    internal static JsonElement Item(int id) =>
        Catalog != null && Catalog.Items.TryGetValue(id,out var row) ? row : default;
    internal static string Text(this JsonElement row,string field) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(field,out var value) ? value.GetString() : null;

    static string Armor(string name) => name switch {
        "Fortified" => "Heavy", "Flexible" => "Light", "Mystic" => "Robe", _ => name
    };
    static string Slots(JsonElement row,string key) =>
        string.Join(" / ", row.GetProperty(key).EnumerateArray().Select(x=>x.GetString()));
    static string Mods(JsonElement row) => string.Join(", ", row.GetProperty("modifiers").EnumerateArray().Select(m=>{
        double n = m.GetProperty("value").GetDouble();
        string prefix = m.Text("operation") == "Multiply" ? "x" : n >= 0 ? "+" : "";
        string stat=m.Text("stat");
        string unit=m.Text("operation")=="Add" && stat is "CriticalRate" or "MagicCriticalRate" or "ShieldBlockChance" ? " pp" : "";
        return stat+" "+prefix+n.ToString("G", CultureInfo.InvariantCulture)+unit;
    }));

    internal static string Describe(PublicMetadata data, JsonElement item, int? level, bool includeDescription=true)
    {
        var lines = new List<string>();
        void Add(string line) { if (!string.IsNullOrWhiteSpace(line)) lines.Add(line); }
        if(includeDescription) Add(item.Text("description"));
        string weapon = item.Text("weaponType"), armor = item.Text("armorType");
        bool shield = item.GetProperty("isShield").GetBoolean();
        string slots = Slots(item,"slots"), blocked = Slots(item,"blockedSlots");
        if (slots.Length > 0)
        {
            int required = item.GetProperty("requiredLevel").GetInt32();
            string kind = shield ? "Shield" : weapon != "None" ? weapon : armor != "None" ? Armor(armor) : item.Text("bodyPart");
            Add(kind+" · "+slots);
            if (blocked.Length>0) Add("Blocks "+blocked);
            Add("Level "+required+(PublicMetadata.Optional(item,"levelOverride").HasValue ? " (override)" : "")+
                (level.HasValue ? level < required ? " · Too low to equip" : " · Level met" : ""));
        }
        Add(item.GetProperty("stackable").GetBoolean() ? "Stack limit "+item.GetProperty("maxStack") : "Non-stackable");
        Add(Mods(item));
        var p = item.GetProperty("potion");
        if (p.ValueKind == JsonValueKind.Object)
        {
            string Time(string key) => includeDescription ? p.GetProperty(key)+" ms" :
                (p.GetProperty(key).GetDouble()/1000).ToString("0.###",CultureInfo.InvariantCulture)+"s";
            Add($"{p.GetProperty("power")} {p.Text("resource")} "+(p.Text("kind")=="Instant" ? "instant" :
                $"per tick · {p.GetProperty("ticks")} ticks every {Time("intervalMs")}"));
            Add($"Activation {Time("activationMs")} · Reuse {Time("reuseMs")}");
            if (p.Text("group") is string group) Add("Group "+group);
        }
        if (PublicMetadata.Optional(item,"teachesSkillId") is int teaches) Add("Teaches "+data.Skills[teaches].Text("name"));
        int id=item.GetProperty("id").GetInt32();
        foreach(var set in data.Sets.Values)
        {
            var ids=set.GetProperty("itemIds");
            if(!ids.EnumerateArray().Any(x=>x.GetInt32()==id)) continue;
            Add(set.Text("name")+" · "+ids.GetArrayLength()+" pieces");
            void Bonus(string label, JsonElement bonus)
            {
                var parts = bonus.GetProperty("skillIds").EnumerateArray().Select(x=>data.Skills[x.GetInt32()].Text("name"))
                    .Prepend(Mods(bonus)).Where(x=>!string.IsNullOrEmpty(x));
                string value = string.Join(", ",parts);
                if(value.Length>0) Add(label+" · "+value);
            }
            foreach(var part in set.GetProperty("partial").EnumerateArray()) Bonus(part.GetProperty("pieces")+" pieces",part);
            Bonus("Full set",set);
        }
        if(slots.Length==0) return string.Join("\n",lines);
        foreach(var skill in data.Skills.Values)
        {
            if(skill.Text("operateType")!="P") continue;
            var req=skill.GetProperty("requirements");
            string w=req.Text("weaponType"), a=req.Text("armorType");
            bool block=req.GetProperty("shield").GetBoolean();
            if(!(w!="None" && w==weapon || a!="None" && a==armor || block && shield)) continue;
            var conditions=new List<string>();
            if(w!="None") conditions.Add(w);
            if(block) conditions.Add("shield");
            int pieces=req.GetProperty("armorPieces").GetInt32();
            if(a!="None") conditions.Add(Armor(a)+(pieces>0 ? " x"+pieces : " full set"));
            Add("If learned · "+skill.Text("name")+" ("+string.Join(", ",conditions)+")");
            Add(Mods(skill));
        }
        return string.Join("\n",lines);
    }
}
