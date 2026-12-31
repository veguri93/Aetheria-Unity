#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEditor;
using Stage = EntryCapabilities.Stage;
using Route = EntryCapabilities.Route;

internal static class EntryChecks
{
    const string Log = "Builds/Catalog/entry.txt";
    static int count;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        File.AppendAllText(Log, ++count+" "+label+"\n");
    }
    static void Reject<T>(Action run, string label) where T:Exception
    {
        try { run(); }
        catch (T) { Check(true,label); return; }
        throw new Exception("Accepted "+label);
    }

    // Single-byte reads. The reply on each selection turn is released by its write.
    sealed class Wire : MemoryStream
    {
        internal readonly List<int> Sent = new List<int>();
        internal readonly TaskCompletionSource<bool> Release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool waitForWrite, stallWrite, holdAtEnd;
        internal int peak, pending;
        internal Wire(params ClientPacket[] frames)
        {
            using(var b=new BinaryWriter(this,Encoding.UTF8,true))
                foreach(var f in frames){ b.Write((ushort)(2+f.Data.Length)); b.Write(f.Type); b.Write(f.Data); }
            Position=0;
        }
        public override async Task<int> ReadAsync(byte[] b,int offset,int length,CancellationToken token)
        {
            int n=Interlocked.Increment(ref pending);
            peak=Math.Max(peak,n);
            try
            {
                if(waitForWrite || (holdAtEnd && Position == Length)) await Release.Task.ConfigureAwait(false);
                return Read(b,offset,Math.Min(length,1));
            }
            finally { Interlocked.Decrement(ref pending); }
        }
        public override Task WriteAsync(byte[] b,int offset,int length,CancellationToken token)
        {
            if(BitConverter.ToUInt16(b,offset)!=length-2) throw new Exception("bad frame");
            Sent.Add(BitConverter.ToUInt16(b,offset+2));
            if(stallWrite) return Release.Task;
            if(waitForWrite) Release.TrySetResult(true);
            return Task.CompletedTask;
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Release.TrySetCanceled();
        }
    }
    static ClientPacket P(ushort id,string body="1")=>new ClientPacket(id,Encoding.UTF8.GetBytes(body));
    static ClientPacket Binary(ushort id,byte status=0)=>new ClientPacket(id,new byte[]{1,status});
    static readonly EntryCapabilities Both=new EntryCapabilities(true,true);
    static readonly ClientPacket Config=P(123,"1|3000|0"), Cooldown=P(124,"1|1|0|0"),
        Pose=P(115,"1|0|42|1|0|0|0|0"), Ok=Binary(111), Aggro=P(131,"1|aggro|901|42"),
        Combat=P(127,"1|M|901|P|42|0|1|0|0|3|0");
    [MenuItem("Tools/Aetheia/Run secure entry checks")]
    public static void Run()
    {
        Directory.CreateDirectory("Builds/Catalog");
        File.WriteAllText(Log,"Isolated secure entry frames\n");
        count=0;
        try { Tests(); File.AppendAllText(Log,"PASS\n"); }
        catch(Exception e){ File.AppendAllText(Log,e.ToString()); throw; }
    }
    static void Tests()
    {
        foreach(bool p in new[]{false,true})
        foreach(bool m in new[]{false,true})
        {
            var options=new EntryCapabilities(p,m);
            var ids=options.EntryFrames().Select(f=>(int)f[2]).ToList();
            Check(ids.SequenceEqual(new[]{126,130,122,110}.Where(id=>id==110||(id==122?p:m))),"opt-in order p="+p+" m="+m);
            var budget=new SelectionBudget(options);
            budget.Spend(106);
            for(int i=1;i<32-ids.Count-3;i++) budget.Spend(108);
            Check(budget.CanCreate,"exact creation reserve "+ids.Count);
            budget.Spend(112);
            Reject<LoginRejectedException>(()=>budget.Spend(112),"cannot spend refresh reserve "+ids.Count);
            budget.Spend(106);
            Check(!budget.CanCreate&&budget.CanSelect,"last selection available "+ids.Count);
            budget.Spend(108);
            Reject<LoginRejectedException>(()=>budget.Spend(108),"entry budget protected "+ids.Count);
        }
        var raw=File.ReadAllText("Tests/PermanentMetadata.json").Replace("\"schema\":1","\"schema\":16,\"entities\":[]");
        var metadata=PublicMetadata.Fetch(EngineeringChecks.Transfer(raw),"Builds/Catalog/entry.bin",default,16,requirePolicies:false).GetAwaiter().GetResult();
        var plan=new SelectionBudget(Both,metadata.Active);
        using(var roster=new Wire(Binary(107)))
            Check(SecureCharacterClient.ListAsync(roster,default,plan).GetAwaiter().GetResult().Length==0&&roster.Sent.SequenceEqual(new[]{106}),"first roster");
        using(var deadline=new CancellationTokenSource())
        {
            var draft=new CharacterDraft(0,0,1000,"Drama");
            using var create=new Wire(Binary(113),Binary(107)){waitForWrite=true};
            var delayed=new TaskCompletionSource<(CharacterSummary,CharacterDraft)>();
            var result=SecureCharacterClient.RunTurnAsync(create,delayed.Task,deadline,create.Dispose,plan);
            Check(create.pending==1&&create.Sent.Count==0&&!result.IsCompleted,"one idle selection read before UI choice");
            delayed.SetResult((null,draft));
            Check(result.GetAwaiter().GetResult().roster.Length==0&&create.peak==1&&create.Sent.SequenceEqual(new[]{112,106}),"creation plus mandatory refresh");
            using var fail=new Wire(Binary(113,2)){waitForWrite=true};
            var failed=SecureCharacterClient.RunTurnAsync(fail,Task.FromResult(((CharacterSummary)null,draft)),deadline,fail.Dispose,plan);
            Check(failed.GetAwaiter().GetResult().result==2&&fail.Sent.SequenceEqual(new[]{112}),"failed creation does not refresh");
            using var select=new Wire(Binary(109)){waitForWrite=true};
            var selected=SecureCharacterClient.RunTurnAsync(select,Task.FromResult((new CharacterSummary{Id=12},(CharacterDraft)null)),deadline,select.Dispose,plan);
            Check(selected.GetAwaiter().GetResult().result==0&&select.Sent.SequenceEqual(new[]{108}),"109 consumed before entry");
        }
        var io=new Wire(Config,Cooldown,P(7,"42|Drama||0|0|0|0"),Combat,Aggro,Ok,Combat,Pose,Aggro){waitForWrite=true};
        using var channel=new GameplayChannel(io,io);
        var first=channel.Reader.ReadPacketAsync();
        Check(io.pending==1&&!first.IsCompleted&&io.Sent.Count==0,"delayed Enter World click");
        Reject<InvalidOperationException>(()=>channel.Reader.ReadPacketAsync().GetAwaiter().GetResult(),"overlapping frame read");
        var frames=channel.EnterAsync(first,default,Both).GetAwaiter().GetResult();
        Check(io.peak==1&&io.Sent.SequenceEqual(new[]{126,130,122,110,114}),"one fragmented reader through baseline");
        Check(frames.Select(f=>(int)f.Type).SequenceEqual(new[]{7,127,131,127,115})&&channel.Potions.Ready,"early combat and aggro staged in order");
        Check(channel.Reader.ReadPacketAsync().GetAwaiter().GetResult().Type==131,"first live packet retained");
        Reject<InvalidOperationException>(()=>channel.EnterAsync(first,default,Both).GetAwaiter().GetResult(),"no second negotiation");
        foreach(ushort id in new ushort[]{127,131})
            foreach(Stage stage in Enum.GetValues(typeof(Stage)))
            {
                Check(Both.Classify(id,stage)==Route.Monster,"negotiated "+id+" "+stage);
                Reject<InvalidDataException>(()=>default(EntryCapabilities).Classify(id,stage),"unnegotiated "+id+" "+stage);
            }
        foreach(ushort id in new ushort[]{0,3,7,9,10,11,21,104,109,110,111,114,122,123,126,128,129,130,132,133,134,135,136,65535})
            Reject<InvalidDataException>(()=>Both.Classify(id,Stage.Playing),"unexpected live "+id);
        void Bad<T>(string name,params ClientPacket[] packets) where T:Exception
        {
            var wire=new Wire(packets);
            using var ch=new GameplayChannel(wire,wire);
            Reject<T>(()=>ch.EnterAsync(ch.Reader.ReadPacketAsync(),default,Both).GetAwaiter().GetResult(),name);
            Check(!ch.Open&&ch.Potions==null&&!ch.MonsterSync,"discard "+name);
        }
        Bad<LoginRejectedException>("rejected entry",Config,Cooldown,Aggro,Binary(111,1));
        Bad<EndOfStreamException>("snapshot disconnect",Config,Cooldown,Combat);
        Bad<InvalidDataException>("early skill points",P(129));
        Bad<InvalidDataException>("early summon",P(134));
        Bad<InvalidDataException>("premature pose",Pose);
        Bad<InvalidDataException>("duplicate 111",Config,Cooldown,Ok,Ok);
        Bad<InvalidDataException>("late catalog",Config,Cooldown,Ok,Config);
        Bad<InvalidDataException>("nonbaseline 115",Config,Cooldown,Ok,P(115,"1|3|42|2|0|0|0|0"));
        using(var cancel=new CancellationTokenSource())
        {
            var wait=new Wire(Config,Cooldown,Ok){waitForWrite=true,stallWrite=true};
            using var ch=new GameplayChannel(wait,wait);
            var task=ch.EnterAsync(ch.Reader.ReadPacketAsync(),cancel.Token,Both);
            cancel.Cancel();
            Reject<OperationCanceledException>(()=>task.GetAwaiter().GetResult(),"cancel pending handshake");
            Check(!ch.Open&&ch.Potions==null&&!ch.MonsterSync,"cancel discards capabilities");
        }
        using(var cancel=new CancellationTokenSource())
        {
            var wait=new Wire(Config,Cooldown,Combat,Aggro,Ok){holdAtEnd=true};
            using var ch=new GameplayChannel(wait,wait);
            var task=ch.EnterAsync(ch.Reader.ReadPacketAsync(),cancel.Token,Both);
            Check(!task.IsCompleted && wait.Sent.Last()==114 && !ch.MonsterSync && ch.Potions==null,"staged state private while waiting for baseline");
            cancel.Cancel();
            Reject<OperationCanceledException>(()=>task.GetAwaiter().GetResult(),"cancel after 111 before 115");
            Check(!ch.Open && ch.Potions==null && !ch.MonsterSync,"cancelled baseline discards early state");
        }
        var serial=new Wire{stallWrite=true};
        using(var ch=new GameplayChannel(serial,serial))
        {
            byte[] a={3,0,47,0,1}, b={3,0,90,0,1};
            var batch=ch.WriteAsync(default,a,b);
            var next=ch.WriteAsync(default,a);
            Check(serial.Sent.Count==1&&!ch.TryWriteMovement(b),"pending write excludes movement");
            serial.Release.SetResult(true);
            Task.WaitAll(batch,next);
            Check(serial.Sent.SequenceEqual(new[]{47,90,47}),"batch stays contiguous");
        }
        channel.Dispose();
        var fresh=new Wire(Ok,Pose);
        using var reconnect=new GameplayChannel(fresh,fresh);
        reconnect.EnterAsync(reconnect.Reader.ReadPacketAsync(),default,false).GetAwaiter().GetResult();
        channel.Dispose();
        Check(channel.Potions==null&&!channel.MonsterSync&&reconnect.Open&&reconnect.Potions==null&&!reconnect.MonsterSync,"reconnect has independent options and lifetime");
    }
}
#endif

