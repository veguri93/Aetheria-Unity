using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

internal static class BodyRegistry
{
    internal static string Key(int race, int gender) => FormattableString.Invariant($"race/{race}/gender/{gender}");
    const string Human = "race/0/gender/0", Dwarf = "race/1/gender/0";
    internal static GameObject Preview(string key) => key switch
    {
        Human => Resources.Load<GameObject>("Prelude/HumanMalePortrait"),
        Dwarf => CharacterEquipmentVisual.MaleDwarfPrefab,
        _ => null
    };

    internal static void Apply(GameObject actor, string key, string name)
    {
        if (key == Human) return; // Authored local and remote player shells.
        if (key == Dwarf && CharacterEquipmentVisual.MaleDwarfPrefab &&
            actor.TryGetComponent<CharacterEquipmentVisual>(out var visual))
        {
            visual.UseMaleDwarf();
            return;
        }
        string message = $"{name}: body {key ?? "unknown"} unavailable. Showing Human Male fallback.";
        if (ChatManager.Instance) ChatManager.Instance.AddCombatMessage(GameMessageType.System, message);
        else Debug.LogWarning(message);
    }
}

// Owned by one installed channel. Only the Unity dispatch thread touches this state.
internal sealed class CharacterViews
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Invalid character view.");
    }

    static int Number(string value, int min = 0, int max = int.MaxValue)
    {
        if (min == -1 && value == "-1") return -1;
        Require(int.TryParse(value,NumberStyles.None,Inv,out var n) && n >= min && n <= max);
        return n;
    }

    static long Revision(string text)
    {
        Require(long.TryParse(text,NumberStyles.None,Inv,out var n) && n > 0);
        return n;
    }

    static string[] Fields(ClientPacket packet)
    {
        Require(packet.Data.Length > 0 && packet.Data.Length <= (packet.Type == 140 ? 512 : 1024));
        foreach (byte b in packet.Data) Require(b > 32 && b < 127);
        var f = Encoding.ASCII.GetString(packet.Data).Split('|');
        Require(f[0] == "1");
        return f;
    }

    internal sealed class Identity
    {
        internal readonly int Session, Race, Gender, ClassId, Level, Blocked;
        internal readonly long Version;
        internal readonly string Catalog, Key, Digest;
        internal readonly IReadOnlyList<int> Templates, Objects;
        static IReadOnlyList<int> Slots(string value)
        {
            var slots = value.Split(',');
            Require(slots.Length == 14);
            return Array.AsReadOnly(slots.Select(s=>Number(s)).ToArray());
        }
        internal Identity(string[] f, int owner)
        {
            Require(f.Length is 12 or 14);
            Session = Number(f[2],1);
            bool local = Session == owner;
            Require(f.Length == (local ? 14 : 12) && f[1] == (local ? "owner" : "observer"));
            Version = Revision(f[3]);
            Catalog = f[4];
            Require(Catalog == "permanent");
            Race = Number(f[5],-1,255);
            Gender = Number(f[6],-1,1);
            ClassId = Number(f[7]);
            Require(ClassId >= 1000);
            Level = Number(f[8],1,99);
            Key = f[9];
            Require(Key == (Race < 0 || Gender < 0 ? "-" : BodyRegistry.Key(Race,Gender)));
            Blocked = Number(f[10],0,16383);
            Templates = Slots(f[11]);
            Require((Blocked & ~68) == 0 && ((Blocked & 4)==0 || Templates[1]!=0) &&
                ((Blocked & 64)==0 || Templates[5]!=0));
            if (local)
            {
                Objects = Slots(f[12]);
                Digest = f[13];
                Require(Digest == "-" || Digest.Length == 64 && Digest.All(c=>"0123456789ABCDEF".Contains(c)));
                var occupied = Objects.Where(id=>id!=0);
                Require(occupied.Distinct().Count() == occupied.Count());
            }
            for (int i=0;i<14;i++)
            {
                Require((Blocked & (1<<i)) == 0 || Templates[i]==0);
                if (local) Require((Templates[i]==0) == (Objects[i]==0));
            }
        }
    }

    readonly int owner;
    readonly Dictionary<int,Identity> actors = new();
    readonly Dictionary<int,CharacterEquipmentVisual> bound = new();
    internal Identity Owner => Find(owner);
    internal static event Action RatingsChanged;
    internal PublicMetadata Metadata { get; private set; }
    internal long RatingsRevision { get; private set; }
    internal IReadOnlyList<double?> Ratings { get; private set; }
    internal Identity Find(int id) => actors.TryGetValue(id,out var actor) ? actor : null;

    internal CharacterViews(int session, PublicMetadata metadata)
    {
        Require(session > 0);
        owner = session;
        Metadata = metadata;
    }

    internal void Receive(ClientPacket packet)
    {
        var f = Fields(packet);
        if (packet.Type == 141)
        {
            Require(f.Length == 40 && Number(f[1],1) == owner && Find(owner) != null);
            long rev = Revision(f[2]);
            if (rev <= RatingsRevision) return;
            var values = new double?[40];
            for (int i=3;i<40;i++)
            {
                if (i >= 12 && i != 26 && f[i]=="-") continue;
                if (i <= 11 || i == 26 || i >= 28 && i <= 31)
                {
                    Require(int.TryParse(f[i],NumberStyles.AllowLeadingSign,Inv,out int n));
                    values[i] = n;
                }
                else
                {
                    Require(double.TryParse(f[i],NumberStyles.Float,Inv,out var value) && double.IsFinite(value));
                    values[i] = value;
                }
            }
            Require(!values[24].HasValue || values[24] >= 0 && values[24] <= float.MaxValue);
            foreach (int i in new[]{14,16,18,20})
                Require(!values[i].HasValue || values[i] >= 0 && values[i] <= 1);
            Ratings = Array.AsReadOnly(values);
            RatingsRevision = rev;
            RatingsChanged?.Invoke();
            return;
        }

        Require(packet.Type == 140);
        var next = new Identity(f,owner);
        var prior = Find(next.Session);
        if (prior != null)
        {
            if (next.Version <= prior.Version) return;
            // No in-session body editor exists in v1. Careers and equipment can change.
            Require(next.Key == prior.Key && next.Catalog == prior.Catalog);
        }
        bool invalidate = next.Session == owner && Metadata != null &&
            (Metadata.CharacterRevision != next.Digest || next.Catalog != Metadata.Active.Id);
        if (!invalidate && Metadata != null)
            Require(Metadata.Active.Classes.TryGetValue(next.ClassId, out var job) &&
                job.Race == next.Race && job.Minimum <= next.Level);
        if (invalidate) Metadata = null;
        actors[next.Session] = next;
        if (next.Session == owner)
        {
            if (LocalPlayer.Instance) Bind(LocalPlayer.Instance.gameObject, next, "Your character");
            if (EquipmentUI.Instance && EquipmentUI.Instance.isActiveAndEnabled)
                EquipmentUI.Instance.RefreshFromInventory();
            if (invalidate)
                foreach (var id in actors.Keys) BindRemote(id);
        }
        else BindRemote(next.Session);
    }

    internal void BindRemote(int session)
    {
        if (session == owner || Find(session) is not Identity view || !PlayerManager.Instance ||
            !PlayerManager.Instance.TryGetPlayer(session,out var actor)) return;
        Bind(actor.gameObject,view,actor.Name);
    }

    void Bind(GameObject actor,Identity view,string name)
    {
        if (!actor.TryGetComponent<CharacterEquipmentVisual>(out var visual)) return;
        if (!bound.TryGetValue(view.Session,out var prior) || prior != visual)
        {
            if (prior) prior.ClearAppearance();
            BodyRegistry.Apply(actor,view.Key,name);
            bound[view.Session] = visual;
        }
        visual.ApplyAppearance(view,Metadata);
    }

    internal void Clear()
    {
        foreach(var visual in bound.Values) if(visual) visual.ClearAppearance();
        actors.Clear();
        bound.Clear();
        Ratings = null;
        RatingsRevision = 0;
        Metadata = null;
        RatingsChanged?.Invoke();
    }

    internal void Forget(int id)
    {
        if (id == owner) return;
        actors.Remove(id);
        if (bound.Remove(id,out var visual) && visual) visual.ClearAppearance();
    }
}
