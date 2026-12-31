using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using static PublicMetadata;

internal sealed class CharacterCatalog
{
    internal sealed class Career
    {
        internal readonly int Id, Minimum;
        internal readonly int? Parent;
        internal readonly string Name, Archetype;
        internal readonly byte Race;
        internal readonly bool Ready, Available;
        internal Career(JsonElement row)
        {
            Id = row.GetProperty("id").GetInt32();
            Name = row.GetProperty("name").GetString();
            Race = row.GetProperty("raceId").GetByte();
            Minimum = row.GetProperty("minimumLevel").GetInt32();
            Parent = Optional(row,"parentClassId");
            Archetype = row.GetProperty("archetype").GetString();
            Ready = row.GetProperty("ready").GetBoolean();
            Available = row.GetProperty("available").GetBoolean();
        }
    }

    internal readonly struct Start
    {
        internal readonly byte Race, Gender;
        internal readonly int ClassId;
        internal readonly string RaceName, GenderName, ClassName, Key;
        internal Start(byte race, byte gender, int id, string name, string sex, string title, string key)
        {
            Race = race; Gender = gender; ClassId = id;
            RaceName = name; GenderName = sex; ClassName = title; Key = key;
        }
    }

    internal readonly Dictionary<int,Career> Classes = new();
    internal readonly Dictionary<byte,string> Races = new();
    internal readonly Dictionary<(byte,byte),string> Keys = new();
    internal readonly List<Start> Choices = new();
    internal readonly string Id;
    internal readonly bool Active;
    internal readonly string[] Genders;
    internal bool Allows(byte race, byte gender, int id) =>
        Choices.Any(s => s.Race == race && s.Gender == gender && s.ClassId == id);
    internal string Title(int id) => Classes.TryGetValue(id, out var career) ? career.Name : "Class " + id;

    internal string PathLabel(int id)
    {
        if (!Classes.TryGetValue(id, out var current)) return "";
        var path = new Stack<string>();
        // Parent levels strictly decrease during validation.
        for (var step = current; ; )
        {
            path.Push(step.Name);
            if (step.Parent is not int parent) break;
            step = Classes[parent];
        }
        var next = Classes.Values.Where(c => c.Parent == id && c.Ready && c.Available)
            .OrderBy(c => c.Id).Select(c => $"{c.Name} (Lv. {c.Minimum})").ToArray();
        return string.Join(" > ", path) + (next.Length == 0 ? "" : "\nNext  " + string.Join("  /  ", next));
    }

    internal string Body(string race, string gender)
    {
        foreach (var pair in Keys)
            if (string.Equals(Races[pair.Key.Item1],race,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Genders[pair.Key.Item2],gender,StringComparison.OrdinalIgnoreCase)) return pair.Value;
        return null;
    }

    internal CharacterCatalog(JsonElement catalog, PublicMetadata metadata)
    {
        Active = catalog.GetProperty("active").GetBoolean();
        Id = catalog.GetProperty("id").GetString();
        Require(Id == (Active ? "permanent" : "legacy"));
        Genders = catalog.GetProperty("genders").EnumerateArray().Select(g=>g.GetString()).ToArray();
        Require(Genders.SequenceEqual(new[]{"Male","Female"}));
        foreach (var race in catalog.GetProperty("races").EnumerateArray())
        {
            string name = race.GetProperty("name").GetString();
            Require(!string.IsNullOrWhiteSpace(name) && !Races.Values.Contains(name,StringComparer.OrdinalIgnoreCase));
            Races.Add(race.GetProperty("id").GetByte(), name);
        }
        foreach (var body in catalog.GetProperty("appearances").EnumerateArray())
        {
            byte race = body.GetProperty("raceId").GetByte(), gender = body.GetProperty("genderId").GetByte();
            var key = body.GetProperty("appearanceKey").GetString();
            Require(body.GetProperty("modelKey").ValueKind is JsonValueKind.String or JsonValueKind.Null);
            Require(Races.ContainsKey(race) && gender < 2 && key == BodyRegistry.Key(race,gender));
            Keys.Add((race,gender),key);
        }
        Require(Races.Count == (Active ? 6 : 2) && Races.Keys.All(id=>id<Races.Count) && Keys.Count == Races.Count * 2);
        foreach (var row in catalog.GetProperty("classes").EnumerateArray())
        {
            var c = new Career(row);
            Require((Active ? c.Id >= 1000 : c.Id >= 0 && c.Id < 1000 && !c.Ready && !c.Parent.HasValue) && Races.ContainsKey(c.Race) && !string.IsNullOrWhiteSpace(c.Name) &&
                c.Minimum >= 1 && c.Minimum <= 99 && (!c.Available || Active && c.Ready) &&
                (!Active ? c.Archetype == null : c.Archetype is "Fighter" or "Mage"));
            Classes.Add(c.Id,c);
        }
        foreach (var c in Classes.Values)
        {
            if (c.Parent is int parent)
                Require(Classes.TryGetValue(parent,out var p) && p.Race == c.Race && (p.Minimum == 1 && c.Minimum == 40 || p.Minimum == 40 && c.Minimum == 70) && p.Archetype == c.Archetype);
            else Require(c.Minimum == 1);
        }
        Require(Classes.Count == (Active ? 88 : 3));
        if (Active)
        {
            var roots = Classes.Values.Where(c=>!c.Parent.HasValue).ToArray();
            Require(roots.Length == 12 && roots.Select(c=>(c.Race,c.Archetype)).Distinct().Count() == 12);
        }
        var seen = new HashSet<(int,byte)>();
        foreach (var row in catalog.GetProperty("starts").EnumerateArray())
        {
            byte race = row.GetProperty("raceId").GetByte(), gender = row.GetProperty("genderId").GetByte();
            var c = Classes[row.GetProperty("classId").GetInt32()];
            bool allowed = row.GetProperty("available").GetBoolean();
            Require(seen.Add((c.Id,gender)) && race == c.Race && gender < 2 && c.Parent == null && (!allowed || c.Available));
            if (allowed) Choices.Add(new Start(race,gender,c.Id,Races[race],Genders[gender],c.Name,Keys[(race,gender)]));
        }
        Require(seen.Count > 0 && seen.Count == Classes.Values.Count(c=>c.Parent==null)*2);
        var grants = new HashSet<(int,int)>();
        foreach (var grant in catalog.GetProperty("grants").EnumerateArray())
        {
            Require(Active);
            var book = Optional(grant,"spellbookId");
            Require(grants.Add((grant.GetProperty("classId").GetInt32(),grant.GetProperty("skillId").GetInt32())) &&
                grant.GetProperty("getLevel").GetInt32() >= 0 &&
                grant.GetProperty("learnedByNpc").ValueKind is JsonValueKind.True or JsonValueKind.False);
            Require(Classes.ContainsKey(grant.GetProperty("classId").GetInt32()) &&
                metadata.Skills.ContainsKey(grant.GetProperty("skillId").GetInt32()) &&
                (!book.HasValue || metadata.Items.ContainsKey(book.Value)) &&
                long.TryParse(grant.GetProperty("spCost").GetString(),NumberStyles.None,CultureInfo.InvariantCulture,out _));
        }
    }
}
