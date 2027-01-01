using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;

internal static class SkillPresentation
{
    internal static string Name(int id) => EquipmentDetails.Catalog is PublicMetadata data && data.Skills.TryGetValue(id,out var row)
        ? row.Text("name")+"  Lv. "+row.GetProperty("skillLevel") : "Unknown skill";
    internal static string Seconds(int ms) => (ms/1000m).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture)+" sec";
    internal static string Book(int id) => id==0 ? "None" : (EquipmentDetails.Item(id).Text("name") ?? "Item")+" #"+id;
    internal static string Operation(string value) => value switch {
        "P"=>"Passive","T"=>"Toggle","A1"=>"Active / Physical","A2"=>"Active / Magical","C"=>"Continuous",_=>value
    };
    internal static string Ownership(int id)
    {
        var session=TrainingSession.Current;
        if(session==null || !session.Skills.TryGetValue(id,out var row)) return "";
        string text=$"{row.Sources}  |  Rank {row.Rank}"+(row.Effective?" (effective)":"");
        if(row.Effective && (row.Flags&4)!=0)
            foreach(var held in session.Skills.Values.Where(x=>x.Root==row.Root && !x.Effective && (x.Flags&3)!=0))
                text+=$"\nRetained: {held.Sources}, rank {held.Rank}";
        return text;
    }

    internal static string Details(JsonElement row)
    {
        int id=row.GetProperty("id").GetInt32();
        var lines=new List<string>();
        void Add(string text) { if(!string.IsNullOrWhiteSpace(text)) lines.Add(text); }
        Add(Ownership(id));
        Add(row.Text("description"));
        Add($"{Operation(row.Text("operateType"))} / {row.Text("skillType")} / {row.Text("targetType")}");
        var area=row.GetProperty("area");
        if(area.ValueKind==JsonValueKind.Object)
            Add($"{area.Text("shape")} - {area.Text("targets")}, radius {area.GetProperty("radius")}, angle {area.GetProperty("angle")}, max {area.GetProperty("maxTargets")}");
        if(row.Text("operateType")!="P")
        {
            Add($"Range {row.GetProperty("castRange")} / Base cast {Seconds(row.GetProperty("hitTimeMs").GetInt32())}");
            Add("Base cooldown "+Seconds(row.GetProperty("reuseDelayMs").GetInt32()));
            if(row.GetProperty("mpInitialConsume").GetInt32()>0) Add("Initial MP "+row.GetProperty("mpInitialConsume"));
            Add("MP cost "+row.GetProperty("mpConsume"));
            int interval=row.GetProperty("mpConsumeTimeMs").GetInt32();
            if(interval>0) Add("MP interval "+Seconds(interval));
        }
        var req=row.GetProperty("requirements");
        if(req.Text("weaponType")!="None") Add("Weapon: "+req.Text("weaponType"));
        if(req.Text("armorType")!="None") Add("Armor: "+req.Text("armorType")+
            (req.GetProperty("armorPieces").GetInt32()>0 ? " x"+req.GetProperty("armorPieces") : " full set"));
        if(req.GetProperty("shield").GetBoolean()) Add("Shield required");
        foreach(var mod in row.GetProperty("modifiers").EnumerateArray())
            Add($"{mod.Text("stat")} {mod.Text("operation")} {mod.GetProperty("value")}");
        foreach(var effect in row.GetProperty("effects").EnumerateArray())
        {
            var parts=effect.GetProperty("parameters").EnumerateObject()
                .Where(p=>p.Name is "duration" or "tickInterval")
                .Select(p=>int.TryParse(p.Value.ToString(),out var ms) && ms>=0 ?
                    (p.Name=="duration"?"duration ":"every ")+Seconds(ms):"");
            Add((effect.Text("name")+"  "+string.Join(", ",parts)).Trim());
        }
        if(PublicMetadata.Optional(row,"previousSkillId") is int prev) Add("Previous: "+Name(prev));
        if(PublicMetadata.Optional(row,"requiresSkillId") is int required) Add("Requires: "+Name(required));
        return string.Join("\n",lines);
    }

    internal static string OfferText(TrainingSession.Offer o)
    {
        string label=o.Current==0?"Learn":"Upgrade";
        string rank=o.Current==0?$"Rank {o.Rank}":$"Rank {o.Current} > {o.Rank}";
        string text=$"{label} {Name(o.Id)}   {rank}\nCharacter level {o.Level}   /   {o.Cost} SP";
        if(o.Book>0) text+="\nBook: "+Book(o.Book);
        if(o.Previous>0) text+="\nPrevious: "+Name(o.Previous);
        if(o.Prerequisite>0) text+="\nRequires: "+Name(o.Prerequisite);
        return text+"\n"+TrainingSession.Reasons[o.Reason];
    }
}
