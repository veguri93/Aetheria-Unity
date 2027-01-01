using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

// Schemas 1 and 16. Keep the immutable JSON for later consumers, never deserialize gameplay objects.
internal sealed class PublicMetadata
{
    internal const int Limit = 4194304, Capacity = 4091;
    internal readonly JsonElement Root;
    readonly Dictionary<string,UnityEngine.Sprite> icons = new();
    readonly HashSet<List<ItemVisualAsset>> registered = new();
    internal void RegisterIcons(List<ItemVisualAsset> assets)
    {
        if (!registered.Add(assets)) return;
        foreach(var asset in assets)
            if(asset && asset.Definition is ItemVisualDefinition visual && visual.AuthoredIcon &&
                Items.TryGetValue(visual.ItemId,out var row) && row.Text("iconKey") is string key && key.Length>0)
                icons.TryAdd(key,visual.AuthoredIcon);
    }
    internal UnityEngine.Sprite Icon(int id) =>
        Items.TryGetValue(id,out var row) && row.Text("iconKey") is string key &&
        icons.TryGetValue(key,out var sprite) && sprite ? sprite : null;
    internal readonly string Revision, CharacterRevision;

    // CharacterView always hashes world.Metadata (schema 1), even after a schema 16
    // transfer. Mirror ServerMetadata.Build's ordered projection, retaining raw JSON
    // escapes, nulls and number spellings. Never use this hash for the 136 cache.
    static string BaseRevision(JsonElement root)
    {
        var json=new StringBuilder("{\"schema\":1");
        foreach(string field in new[]{"catalogs","potionGlobalCooldownMs","tiers","items","sets","skills"})
            json.Append(",\"").Append(field).Append("\":").Append(root.GetProperty(field).GetRawText());
        return Hex(Hash(Encoding.UTF8.GetBytes(json.Append('}').ToString())));
    }
    internal readonly CharacterCatalog Active;

    internal static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Invalid public metadata.");
    }

    static byte[] Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(bytes);
    }

    static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");
    internal static string CacheName(byte[] certificate, ushort world, byte schema=1) =>
        "catalog-permanent-v"+schema+"-" + Hex(Hash(certificate)) + "-" + world + ".bin";

    // Called once on the selection workflow, before its first roster request.
    internal static async Task<PublicMetadata> Fetch(Stream stream, string path, CancellationToken token, byte schema=1, bool requirePolicies=true)
    {
        PublicMetadata cached = null;
        byte[] request = new byte[37];
        request[0] = 35; request[2] = 136; Require(schema is 1 or 16);
        request[4] = schema;
        try
        {
            using var file = File.OpenRead(path);
            Require(file.Length > 0 && file.Length <= Limit);
            using var reader = new BinaryReader(file);
            var bytes = reader.ReadBytes((int)file.Length);
            var digest = Hash(bytes);
            var prior = new PublicMetadata(bytes, digest);
            Require(prior.Schema==schema && (!requirePolicies || prior.HasPolicies));
            cached=prior;
            digest.CopyTo(request, 5);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        { /* A missing, stale or damaged cache is a cold request. */ }

        await stream.WriteAsync(request, 0, request.Length, token).ConfigureAwait(false);
        var m = await SecureLoginClient.ReadFrame(stream, 137, token, schema).ConfigureAwait(false);
        Require(m.Length == 44 && m[3] <= 2);
        if (m[3] == 2)
        {
            Require(m.Skip(4).All(b => b == 0));
            return null;
        }
        var revision = m.Skip(4).Take(32).ToArray();
        int size = m[36] | m[37] << 8 | m[38] << 16 | m[39] << 24;
        int count = SecureLoginClient.ReadShort(m, 42);
        Require(size > 0 && size <= Limit && SecureLoginClient.ReadShort(m, 40) == Capacity);
        token.ThrowIfCancellationRequested();
        if (m[3] == 1)
        {
            Require(count == 0 && cached != null && cached.Length == size && cached.Revision == Hex(revision));
            return cached;
        }
        Require(count == (size + Capacity - 1) / Capacity);
        var data = new byte[size];
        for (int i = 0; i < count; ++i)
        {
            var chunk = await SecureLoginClient.ReadFrame(stream, 138, token, schema).ConfigureAwait(false);
            int offset = i * Capacity, length = Math.Min(Capacity, size - offset);
            Require(chunk.Length == length + 5 && SecureLoginClient.ReadShort(chunk, 3) == i);
            Buffer.BlockCopy(chunk, 5, data, offset, length);
        }
        Require(Hash(data).SequenceEqual(revision));
        var snapshot = new PublicMetadata(data, revision);
        Require(snapshot.Schema==schema);
        token.ThrowIfCancellationRequested();
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp, data);
            token.ThrowIfCancellationRequested();
            // Windows can briefly hold a just-replaced cache open. Retry only the
            // atomic publication, never remove the last verified file first.
            for (int attempt=0; ; attempt++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                    break;
                }
                catch (IOException) when (attempt < 2)
                {
                    await Task.Delay(40, token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
#if UNITY_EDITOR
            UnityEngine.Debug.LogWarning("Metadata cache could not be refreshed: "+e.Message);
#endif
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return snapshot;
    }

    internal readonly Dictionary<int,ItemPolicy> Policies=new();
    internal bool HasPolicies=>Policies.Count>0;
    internal readonly int Schema;
    internal readonly Dictionary<int,JsonElement> Entities=new();
    void ReadEntities()
    {
        int last=0;
        foreach(var e in Root.GetProperty("entities").EnumerateArray())
        {
            Fields(e,"iid ?name ?description skind imodel ?modelKey ?iconKey bmobile icommands");
            int id=e.GetProperty("id").GetInt32();
            string kind=e.Text("kind");
            bool mobile=e.GetProperty("mobile").GetBoolean();
            int mask=e.GetProperty("commands").GetInt32();
            Require(id>last && e.GetProperty("model").GetInt32()>0 &&
                (mobile ? OwnedFrame.MobileKind(kind) && mask is 255 or 251 :
                 (kind is "Turret" or "Ward" or "Healer" or "Rune" or "Device" or "Trap") && mask==128));
            last=id;
            var list=e.GetProperty("abilities");
            Require(list.GetArrayLength()<=16);
            foreach(var a in list.EnumerateArray())
            {
                Fields(a,"iid irootId starget bfriendly");
                Require(Skills.TryGetValue(a.GetProperty("id").GetInt32(),out var skill) &&
                    skill.GetProperty("rootId").GetInt32()==a.GetProperty("rootId").GetInt32() &&
                    a.Text("target") is "Auto" or "Owner" or "Self" or "LowestHealth" or "Nearest");
            }
            Entities.Add(id,e);
        }
    }

    readonly int Length;
    // Fields use s for text, ? for optional text, i for unsigned domain Int32,
    // n for finite numbers, b for booleans and a for lists of text.
    // Validate the v1 record shapes even for tables whose presentation belongs to later phases.
    static void Fields(JsonElement row, string fields)
    {
        foreach (string field in fields.Split(' '))
        {
            var v = row.GetProperty(field.Substring(1));
            switch (field[0])
            {
                case 's': Require(!string.IsNullOrWhiteSpace(v.GetString())); break;
                case '?': Require(v.ValueKind is JsonValueKind.Null or JsonValueKind.String); break;
                case 'i': Require(v.GetInt32() >= 0); break;
                case 'n': Require(v.ValueKind == JsonValueKind.Number); break;
                case 'b': Require(v.ValueKind is JsonValueKind.True or JsonValueKind.False); break;
                case 'a':
                    foreach (var item in v.EnumerateArray()) Require(!string.IsNullOrWhiteSpace(item.GetString()));
                    break;
                default: throw new InvalidDataException("Unknown schema field.");
            }
        }
    }

    static void Modifiers(JsonElement row)
    {
        foreach (var mod in row.GetProperty("modifiers").EnumerateArray())
        {
            Fields(mod, "sstat soperation nvalue");
            Require(mod.GetProperty("operation").GetString() is "Add" or "Multiply");
        }
    }

    internal static bool ValidSkillKey(string key)
    {
        if(string.IsNullOrEmpty(key) || key.Length>128) return false;
        for(int i=0;i<key.Length;i++)
        {
            char c=key[i];
            if(c>='a' && c<='z' || c>='A' && c<='Z' || c>='0' && c<='9' ||
                i>0 && (c=='_' || c=='-')) continue;
            return false;
        }
        return true;
    }

    void ValidateTables()
    {
        foreach (var row in Items.Values)
        {
            Fields(row, "?description ?iconKey ?modelKey scategory saction bstackable imaxStack sbodyPart aslots ablockedSlots sweaponType sarmorType bisShield irequiredLevel");
            Require(row.GetProperty("category").GetString() is "Weapon" or "Armor" or "EtcItem");
            Require(row.GetProperty("action").GetString() is "None" or "Use" or "Equip");
            Require(row.GetProperty("maxStack").GetInt32() > 0 && (Optional(row,"levelOverride") ?? 0) >= 0);
            Modifiers(row);
            var potion = row.GetProperty("potion");
            if (potion.ValueKind == JsonValueKind.Null) continue;
            Fields(potion,"ipower iactivationMs ireuseMs ?group iticks iintervalMs");
            Require(potion.GetProperty("resource").GetString() is "HP" or "MP");
            Require(potion.GetProperty("kind").GetString() is "Instant" or "OverTime");
        }
        foreach (var row in Sets.Values)
        {
            Fields(row,"sarmorType");
            Modifiers(row);
            foreach (var bonus in row.GetProperty("partial").EnumerateArray())
            {
                Fields(bonus,"ipieces");
                Modifiers(bonus);
            }
        }
        foreach (var row in Skills.Values)
        {
            foreach(string field in new[]{"iconKey","animationKey","vfxKey"})
                if(row.Text(field) is string key) Require(ValidSkillKey(key));
            if(row.Text("description") is string description)
                Require(!string.IsNullOrWhiteSpace(description) && !description.Any(char.IsControl) &&
                    Encoding.UTF8.GetByteCount(description)<=4096);
            Fields(row,"?description ?iconKey ?animationKey ?vfxKey soperateType sskillType stargetType ncastRange impInitialConsume impConsume impConsumeTimeMs ihitTimeMs ireuseDelayMs bcheckAccuracy bcanCrit bcanBlock ?abnormalName iabnormalLevel");
            Fields(row.GetProperty("requirements"),"sweaponType sarmorType iarmorPieces bshield");
            var area = row.GetProperty("area");
            if (area.ValueKind != JsonValueKind.Null)
                Fields(area,"sshape stargets nradius nangle imaxTargets bincludeOwned");
            Modifiers(row);
            foreach (var effect in row.GetProperty("effects").EnumerateArray())
            {
                Fields(effect,"sname");
                foreach (var pair in effect.GetProperty("parameters").EnumerateObject())
                    Require(!string.IsNullOrWhiteSpace(pair.Value.GetString()));
            }
        }
    }

    static void ValidateTree(JsonElement node)
    {
        switch (node.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in node.EnumerateObject())
                {
                    Require(names.Add(p.Name));
                    ValidateTree(p.Value);
                }
                break;
            case JsonValueKind.Array:
                foreach (var child in node.EnumerateArray()) ValidateTree(child);
                break;
            case JsonValueKind.Number: Require(double.IsFinite(node.GetDouble())); break;
            case JsonValueKind.String: Require(Encoding.UTF8.GetByteCount(node.GetString()) <= 4096); break;
        }
    }

    static Dictionary<int,JsonElement> Index(JsonElement root, string key)
    {
        var rows = root.GetProperty(key).EnumerateArray().ToDictionary(r => r.GetProperty("id").GetInt32());
        foreach (var pair in rows)
            Require(pair.Key > 0 && !string.IsNullOrWhiteSpace(pair.Value.GetProperty("name").GetString()));
        return rows;
    }

    internal readonly IReadOnlyDictionary<int,JsonElement> Items, Skills, Sets;
    static void References(JsonElement list, IReadOnlyDictionary<int,JsonElement> table)
    {
        foreach (var id in list.EnumerateArray()) Require(table.ContainsKey(id.GetInt32()));
    }

    PublicMetadata(byte[] bytes, byte[] hash)
    {
        Length = bytes.Length;
        Revision = Hex(hash);
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 24 });
        var root = document.RootElement;
        ValidateTree(root);
        Schema=root.GetProperty("schema").GetInt32();
        Require((Schema is 1 or 16) && root.GetProperty("potionGlobalCooldownMs").GetInt32() >= 0);
        Root = root.Clone();
        Items = Index(Root, "items");
        foreach(var entry in Items)
        {
            var row=entry.Value;
            if(row.TryGetProperty("itemCategory",out _) || row.TryGetProperty("permissions",out _) || row.TryGetProperty("isQuestItem",out _))
                Policies.Add(entry.Key,new ItemPolicy(row));
        }
        Require(!HasPolicies || Policies.Count==Items.Count);
        Skills = Index(Root, "skills");
        Sets = Index(Root, "sets");
        var tiers = Root.GetProperty("tiers").EnumerateArray().ToDictionary(t=>t.GetProperty("tier").GetString(), t=>t.GetProperty("level").GetInt32());
        Require(tiers.Count == 6 && tiers.All(t => t.Value >= 0 && t.Key is "None" or "T1" or "T2" or "T3" or "T4" or "T5"));
        foreach (var row in Items.Values)
        {
            var teaches = Optional(row,"teachesSkillId");
            Require((!teaches.HasValue || Skills.ContainsKey(teaches.Value)) && tiers.ContainsKey(row.GetProperty("tier").GetString()));
        }
        foreach (var row in Skills.Values)
        {
            int id = row.GetProperty("id").GetInt32();
            var required = Optional(row,"requiresSkillId");
            Require(!required.HasValue || Skills.ContainsKey(required.Value));
            int rank = row.GetProperty("skillLevel").GetInt32();
            Require(rank > 0 && rank <= Skills.Count);
            while (Optional(Skills[id],"previousSkillId") is int prior)
            {
                Require(--rank > 0 && Skills.ContainsKey(prior) && Skills[prior].GetProperty("skillLevel").GetInt32() == rank);
                id = prior;
            }
            Require(id == row.GetProperty("rootId").GetInt32());
            int i = 0;
            foreach (var effect in row.GetProperty("effects").EnumerateArray())
                Require(effect.GetProperty("index").GetInt32() == i++);
        }
        foreach (var row in Sets.Values)
        {
            References(row.GetProperty("itemIds"), Items);
            References(row.GetProperty("skillIds"), Skills);
            foreach (var bonus in row.GetProperty("partial").EnumerateArray()) References(bonus.GetProperty("skillIds"), Skills);
        }
        ValidateTables();
        if(Schema==16) ReadEntities();
        CharacterRevision=Schema==16?BaseRevision(Root):Revision;
        var catalogs = Root.GetProperty("catalogs");
        Require(catalogs.GetArrayLength() is 1 or 2);
        // Parse the transitional preview for consistency, never expose it to consumers.
        foreach (var row in catalogs.EnumerateArray())
        {
            var catalog = new CharacterCatalog(row, this);
            if (!catalog.Active) continue;
            Require(Active == null);
            Active = catalog;
        }
        Require(Active != null);
    }

    internal static int? Optional(JsonElement row, string field)
    {
        var value = row.GetProperty(field);
        return value.ValueKind == JsonValueKind.Null ? null : value.GetInt32();
    }
}
