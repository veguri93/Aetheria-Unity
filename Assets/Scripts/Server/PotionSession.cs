using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

// Owned by one admitted channel. The reader stages initialization before the
// connection becomes visible to UI. Subsequent mutations run on Unity's thread.
internal sealed class PotionSession
{
    internal static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    internal static string Seconds(int ms) => (ms / 1000m).ToString("0.###", CultureInfo.InvariantCulture) + "s";
    internal sealed class Definition
    {
        internal int Id, Power, Ticks, Interval, Total, Duration, Activation, Reuse;
        internal string Name, Resource, Group, Description;
        internal bool Gradual;
    }
    internal enum Phase { Received, Started, Applied, Rejected, Cancelled, Failed, Spent, Uncertain }
    internal enum Reason { None, FullHp, FullMp, Individual, Global, Shared, Active, Dead,
                           Busy, Unavailable, Cancelled, Restricted, Transaction, Unknown, NoEffect }
    internal sealed class Use
    {
        internal long Request;
        internal int ObjectId, Template;
        internal double Start;
        internal int Duration;
    }
    private struct Timer
    {
        internal int Remaining, Scale, GroupScale;
    }
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly Dictionary<long,Use> requests = new Dictionary<long,Use>();
    private Dictionary<int,Definition> catalog;
    private int[] ids;
    private Dictionary<int,Timer> timers = new Dictionary<int,Timer>();
    private int global, pendingObject, trigger;
    private long sequence, lastRequest, pendingRequest;
    private double sampled;
    private bool expectSnapshot;
    internal bool Uncertain { get; private set; }
    internal Use Activation { get; private set; }
    private string expectedLine, shortLine;

    // The server may throttle packet 25. Only shorten an exact match for the
    // current result. Never queue a second chat line or mask an unknown warning.
    internal string FormatMessage(string serverLine)
    {
        string result = serverLine == expectedLine ? shortLine : serverLine;
        expectedLine = shortLine = null;
        return result;
    }
    internal bool Ready => sequence > 0;
    internal Definition Find(int id) => catalog != null && catalog.TryGetValue(id, out var d) ? d : null;

    internal bool Reserve(int objectId, int template)
    {
        if (Uncertain) return false;
        if (Find(template) == null) return true;
        if (pendingObject != 0 || Activation != null || expectSnapshot) return false;
        pendingObject = objectId;
        return true;
    }

    internal int Countdown(int id, double now, out float fill)
    {
        fill = 0;
        if (!timers.TryGetValue(id, out var t) || t.Scale == 0) return 0;
        double left = t.Remaining - Math.Max(0, now - sampled) * 1000;
        if (left <= 0) return 0;
        fill = (float)Math.Min(1, left / t.Scale);
        return (int)Math.Ceiling(left / 1000);
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Invalid potion synchronization data.");
    }
    private static long Number(string value, int digits, long min, long max)
    {
        Require(value.Length > 0 && value.Length <= digits);
        foreach (char c in value) Require(c >= '0' && c <= '9');
        bool parsed = long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long n);
        Require(parsed && n >= min && n <= max);
        return n;
    }
    private static int Int(string s, int max = int.MaxValue, int min = 0) => (int)Number(s,10,min,max);
    private static int Code(string s, int max) => (int)Number(s,2,0,max);

    internal void Apply(ClientPacket packet)
    {
        Require(!Uncertain && packet.Data.Length >= 1 && packet.Data.Length <= 4094);
        string[] f = Utf8.GetString(packet.Data).Split('|');
        Require(f.Length >= 3 && f[0] == "1");
        if (packet.Type == 123)
        {
            Require(catalog == null);
            Configure(f);
            return;
        }
        Require(catalog != null && (packet.Type == 124 || packet.Type == 125));
        long next = Number(f[1],19,1,long.MaxValue);
        Require(next == sequence + 1);
        if (packet.Type == 124)
        {
            Require(!Ready || expectSnapshot);
            Snapshot(f, packet.ReceivedAt);
            expectSnapshot = false;
        }
        else
        {
            Require(Ready && !expectSnapshot);
            Event(f, packet.ReceivedAt);
        }
        sequence = next;
    }

    private void Configure(string[] f)
    {
        int g = Int(f[1],60000), count = Int(f[2],64);
        Require(f.Length == 3 + 12 * count);
        var definitions = new Dictionary<int,Definition>();
        var order = new int[count];
        for (int i=0, k=3; i<count; i++, k+=12)
        {
            var d = new Definition {
                Id = Int(f[k],int.MaxValue,1), Name = f[k+1],
                Resource = Code(f[k+2],1) == 0 ? "HP" : "MP", Gradual = Code(f[k+3],1) == 1,
                Power = Int(f[k+4],int.MaxValue,1), Ticks = Int(f[k+5],3600),
                Interval = Int(f[k+6],3600000), Total = Int(f[k+7]),
                Duration = Int(f[k+8],3600000), Activation = Int(f[k+9],60000),
                Reuse = Int(f[k+10],86400000,1), Group = f[k+11]
            };
            Require(i == 0 || order[i-1] < d.Id);
            Require(!string.IsNullOrWhiteSpace(d.Name) && Utf8.GetByteCount(d.Name) <= 128);
            foreach (char c in d.Name) Require(!char.IsControl(c));
            Require(d.Group.Length <= 48);
            foreach (char c in d.Group) Require(c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_');
            Require(d.Gradual ? d.Ticks > 0 && d.Interval >= 1000 && d.Interval % 1000 == 0
                              : d.Ticks == 0 && d.Interval == 0);
            Require(d.Total == (long)d.Power * Math.Max(1,d.Ticks) && d.Duration == (long)d.Ticks * d.Interval);
            d.Description = d.Gradual
                ? $"{d.Power} {d.Resource} every {Seconds(d.Interval)} for {Seconds(d.Duration)} ({d.Ticks} ticks)\nUp to {d.Total} {d.Resource} in total"
                : $"Instantly restores up to {d.Power} {d.Resource}";
            if (d.Activation > 0) d.Description += "\nActivation  " + Seconds(d.Activation);
            d.Description += $"\nReuse  {Seconds(d.Reuse)}   /   All potions  {Seconds(g)}";
            if (d.Group != "") d.Description += "\nShared cooldown  " + d.Group;
            order[i] = d.Id;
            definitions.Add(d.Id,d);
        }
        catalog = definitions;
        ids = order;
        global = g;
    }

    private void Snapshot(string[] f, double at)
    {
        Require(f.Length == 4 + 3 * ids.Length && Int(f[3],64) == ids.Length);
        int all = Int(f[2],global);
        var next = new Dictionary<int,Timer>();
        var source = Find(trigger);
        for (int i=0, k=4; i<ids.Length; i++, k+=3)
        {
            int id = ids[i];
            Require(Int(f[k]) == id);
            var d = catalog[id];
            int individual = Int(f[k+1],d.Reuse), group = Int(f[k+2],d.Group == "" ? 0 : 86400000);
            timers.TryGetValue(id,out var prior);
            int groupScale = group == 0 ? 0 : source?.Group == d.Group ? source.Reuse : Math.Max(group,prior.GroupScale);
            var t = new Timer { Remaining = individual, Scale = d.Reuse, GroupScale = groupScale };
            if (group > t.Remaining) { t.Remaining = group; t.Scale = groupScale; }
            if (all > t.Remaining) { t.Remaining = all; t.Scale = global; }
            next.Add(id,t);
        }
        timers = next;
        trigger = 0;
        sampled = at;
    }

    private void Event(string[] f, double at)
    {
        Require(f.Length == 9);
        long request = Number(f[2],19,1,long.MaxValue);
        int obj = Int(f[3],int.MaxValue,1), id = Int(f[4]);
        var phase = (Phase)Code(f[5],7);
        var reason = (Reason)Code(f[6],14);
        int duration = Int(f[7],60000), restored = Int(f[8]);
        var d = Find(id);
        Require(d != null || id == 0 && (phase == Phase.Received || phase == Phase.Rejected && reason == Reason.Unavailable));
        Require(phase == Phase.Started ? duration > 0 && duration == d.Activation : duration == 0);
        Require(phase == Phase.Applied && !d.Gradual ? restored > 0 && restored <= d.Power : restored == 0);
        Require(phase switch {
            Phase.Rejected or Phase.Cancelled => (int)reason >= 1 && (int)reason <= 11,
            Phase.Failed => reason == Reason.Transaction,
            Phase.Spent => reason == Reason.NoEffect,
            Phase.Uncertain => reason == Reason.Unknown,
            _ => reason == Reason.None
        });

        if (phase == Phase.Received)
        {
            Require(request == lastRequest + 1 && requests.Count < 64);
            lastRequest = request;
            requests.Add(request,new Use { Request=request, ObjectId=obj, Template=id });
            if (pendingObject == obj && pendingRequest == 0) pendingRequest = request;
            expectedLine = shortLine = null;
            return;
        }
        Require(requests.TryGetValue(request,out var use) && use.ObjectId == obj && use.Template == id);
        if (phase == Phase.Started)
        {
            Require(Activation == null);
            use.Start = at;
            use.Duration = duration;
            Activation = use;
            return;
        }
        if (phase == Phase.Applied || phase == Phase.Spent || phase == Phase.Uncertain)
            Require(d.Activation == 0 || Activation == use);
        requests.Remove(request);
        if (pendingRequest == request) { pendingRequest = 0; pendingObject = 0; }
        if (Activation == use) Activation = null;
        if (phase == Phase.Applied || phase == Phase.Spent) trigger = id;
        Uncertain = phase == Phase.Uncertain;
        if (Uncertain) Activation = null;
        expectSnapshot = !Uncertain;
        expectedLine = shortLine = null;
        if (phase == Phase.Applied)
        {
            expectedLine = d.Gradual
                ? $"You used {d.Name}. {d.Resource} regeneration started."
                : $"You used {d.Name} and restored {restored} {d.Resource}.";
            shortLine = $"{d.Name} used.";
        }
        else if (phase == Phase.Rejected && d != null)
        {
            expectedLine = reason switch {
                Reason.Individual => "This potion is still on cooldown.",
                Reason.Global => "Potion use is on cooldown.",
                Reason.Shared => "This potion group is on cooldown.",
                _ => null
            };
            if (expectedLine != null) shortLine = $"{d.Name} is not ready to use.";
        }
    }
}
