#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Duplex=OwnedChecks.Duplex;

[InitializeOnLoad]
static class EngineeringChecks
{
    const string Folder="Builds/Phase17/", Log=Folder+"engineering.txt";
    static EngineeringChecks()=>EditorApplication.update+=Start;
    static void Start()
    {
        if(!SessionState.GetBool("EngineeringChecks",false) || !EditorApplication.isPlaying ||
           Time.frameCount<12 || !GameServerConnection.Instance) return;
        SessionState.EraseBool("EngineeringChecks");
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Log,"Phase 17 simulated sessions\n");
        try { Test();File.AppendAllText(Log,"PASS\n"); }
        catch(Exception e){File.AppendAllText(Log,e.ToString());}
        yield return null;
        EditorApplication.ExitPlaymode();
    }
    static int n;
    static void Check(bool pass,string label)
    {
        if(!pass) throw new Exception(label);
        File.AppendAllText(Log,++n+" "+label+"\n");
    }
    static void Bad(Action a,string label)
    {
        try {a();}catch(InvalidDataException){Check(true,label);return;}
        throw new Exception("Accepted "+label);
    }
    static ClientPacket P(ushort type,string text)=>new ClientPacket(type,Encoding.UTF8.GetBytes(text));
    internal static Duplex Transfer(string json,byte status=0)
    {
        byte[] data=Encoding.UTF8.GetBytes(json);
        using var sha=System.Security.Cryptography.SHA256.Create();
        int count=status==0?(data.Length+4090)/4091:0;
        var header=new byte[42];header[0]=16;header[1]=status;
        if(status!=2)
        {
            sha.ComputeHash(data).CopyTo(header,2);
            BitConverter.GetBytes(data.Length).CopyTo(header,34);
            BitConverter.GetBytes((ushort)4091).CopyTo(header,38);
            BitConverter.GetBytes((ushort)count).CopyTo(header,40);
        }
        var list=new List<ClientPacket>{new ClientPacket(137,header)};
        for(int i=0;i<count;i++)
        {
            var part=new byte[Math.Min(4091,data.Length-i*4091)+3];
            part[0]=16;BitConverter.GetBytes((ushort)i).CopyTo(part,1);
            Buffer.BlockCopy(data,i*4091,part,3,part.Length-3);
            list.Add(new ClientPacket(138,part));
        }
        return new Duplex(list.ToArray());
    }
    static PublicMetadata Metadata()
    {
        var raw=File.ReadAllText("Tests/PermanentMetadata.json");
        string entity=@"{""id"":11,""name"":""Scout"",""description"":""Fixture"",""kind"":""Creature"",""model"":80001,""modelKey"":""missing"",""iconKey"":null,""mobile"":true,""commands"":255,""abilities"":[{""id"":10204,""rootId"":10204,""target"":""Owner"",""friendly"":true},{""id"":10205,""rootId"":10205,""target"":""Nearest"",""friendly"":false}]}";
        string doc=raw.Replace("\"schema\":1","\"schema\":16,\"entities\":["+entity+"]");
        var file=Folder+"fixture.bin";
        File.WriteAllText(file,raw);
        PublicMetadata Load(Duplex stream)=>PublicMetadata.Fetch(stream,file,default,16,requirePolicies:false).GetAwaiter().GetResult();
        var io=Transfer(doc);
        var meta=Load(io);
        Check(meta.Schema==16 && meta.Entities.Count==1 && io.sent.ToArray()[4]==16 && io.sent.ToArray().Skip(5).All(b=>b==0),"cold v16 after v1 cache");
        Check(PublicMetadata.CacheName(new byte[1],1)!=PublicMetadata.CacheName(new byte[1],1,16),"schema scoped key");
        io=Transfer(doc,1);
        Check(Load(io).Revision==meta.Revision && io.sent.ToArray().Skip(5).Any(b=>b!=0),"verified cache hit");
        Check(Load(Transfer(doc,2))==null,"unsupported manifest");
        Bad(()=>Load(Transfer(doc.Replace("Nearest","Invalid"))),"invalid target metadata");
        Bad(()=>Load(Transfer(doc.Replace("\"commands\":255","\"commands\":256"))),"mask bounds");
        Bad(()=>Load(Transfer(doc.Replace("\"rootId\":10204","\"rootId\":99999"))),"skill reference");
        Bad(()=>Load(Transfer(raw)),"wrong schema payload");
        io=Transfer(doc);io.GetBuffer()[6]^=1;
        Bad(()=>Load(io),"bad digest");
        Check(File.ReadAllText(file)==doc,"preserve valid cache");
        Check(Load(Transfer(doc.Replace(entity,""))).Entities.Count==0,"empty catalog");
        Check(Load(Transfer(doc)).Entities[11].Text("name")=="Scout","refresh revision");
        var support=Load(Transfer(doc.Replace("\"commands\":255","\"commands\":251").Replace("\"friendly\":false","\"friendly\":true")));
        Check(support.Entities[11].GetProperty("commands").GetInt32()==251,"support mask");
        return meta;
    }
    static void Test()
    {
        var meta=Metadata();
        const string baseHash="AEAE2F012C319D45BF94FEDC54D294A59E469127D37529AB4EE06B5F7F80BDB6";
        Check(meta.CharacterRevision==baseHash && meta.Revision!=baseHash,"140 schema 1 projection verified independently");
        Bad(()=>new ClientPacketReader(new Duplex(new ClientPacket(8,new byte[]{0xc1,0xff}))).ReadPacketAsync().GetAwaiter().GetResult(),"legacy invalid UTF8");
        bool Bit(int i,int b)=>(i & (1<<b))!=0;
        for(int i=0;i<256;i++)
        {
            var f=new EntryCapabilities(Bit(i,0),Bit(i,1),Bit(i,2),Bit(i,3),Bit(i,4),Bit(i,5),Bit(i,6),Bit(i,7)).EntryFrames();
            var ids=f.Select(b=>b[2]).ToList();
            bool extended=(i&224)==224;
            Check(ids.Distinct().Count()==ids.Count && ids.Last()==110 && ids.Contains(150)==extended &&
                (!extended || ids[ids.Count-2]==150 && ids.Contains(133) && ids.Contains(146)) &&
                f.All(b=>b.SequenceEqual(new byte[]{3,0,b[2],0,1})),"capability combination "+i);
        }
        var budget=new SelectionBudget(new EntryCapabilities(true,true,true,true,true,true,true,true));
        for(int i=0;i<21;i++) budget.Spend(106);
        Check(budget.CanSelect && !budget.CanCreate,"32 request limit");
        var caps=new EntryCapabilities(false,false,views:true,presentation:true,units:true,engineering:true);
        foreach(ushort id in new ushort[]{150,151,152,153,154})
            Bad(()=>default(EntryCapabilities).Classify(id,EntryCapabilities.Stage.Playing),"legacy rejects "+id);
        Bad(()=>caps.Classify(152,EntryCapabilities.Stage.Snapshot),"pre-entry command result");
        foreach(string value in new[]{"1|0|7|8|Stay|accepted","1|1|7|8|Stay|unknown","1|1|0|8|Stay|target","1|1|7|0|Attack|accepted","1|1|7|8|fly|accepted"})
            Bad(()=>EngineeringFrame.Decode(P(152,value)),"invalid result "+value);
        const string availability="1|700|101|9|20|200|77|10204|350|10204,10204,5,9000,7;10205,10205,12,0,14";
        const string pending="1|pending|77|U,700,101,41|U,701,102,72|10204|10204|900|350";
        foreach(string value in new[]{availability.Replace(",7;",",128;"),availability.Replace("|9|","|21|"),availability.Replace("|77|","|0|"),"1|2|3|4"})
            Bad(()=>EngineeringFrame.Decode(P(153,value)),"invalid availability");
        foreach(string value in new[]{pending.Replace("|350","|901"),pending.Replace(",101,",",0,"),"1|clear|0","2|clear|1",pending+" "})
            Bad(()=>EngineeringFrame.Decode(P(154,value)),"invalid recovery");
        Bad(()=>EngineeringFrame.Decode(new ClientPacket(154,new byte[]{255})),"invalid utf8");
        var c=GameServerConnection.Instance;
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",BindingFlags.NonPublic|BindingFlags.Instance);
        void Send(ushort id,string text)=>dispatch.Invoke(c,new object[]{P(id,text)});
        string Spawn(int id,long gen,int owner=41,string kind="Creature")=>
            $"1|spawn|{id}|{gen}|{owner}|{(kind=="Trap"?13:11)}|{kind}|80001|4|500|6|350|80|100|10|20|24000|Assist|1";
        Duplex Login()
        {
            const string slots="0,0,0,0,0,0,0,0,0,0,0,0,0,0";
            var io=new Duplex(P(140,$"1|owner|41|1|permanent|0|0|1000|42|race/0/gender/0|0|{slots}|{slots}|{baseHash}"),
                P(141,"1|41|4|623|479|600|22|9|15|10|102|102|21.8|21.6|0|1.5|0|1.5|0|0|0|2|0.9|2|5|1.5|4902|1|26|22|14|-|0|1|0|1|0|1|0|1"),
                P(7,"41|Drama||0|500|4|0"),P(134,Spawn(700,101)),P(134,Spawn(701,102,72)),
                P(148,"1|1|P,41,0,0|0|0|1|"),P(153,availability),P(154,pending),
                new ClientPacket(111,new byte[]{1,0}),P(115,"1|0|41|1|0|500|4|0"));
            var ch=new GameplayChannel(io,io);
            var frames=ch.EnterAsync(ch.Reader.ReadPacketAsync(),default,caps).GetAwaiter().GetResult();
            c.InstallSecure(ch,frames,new CharacterSummary{Name="Drama",Race="Human",Gender="Male"},meta);
            return io;
        }
        var stream=Login();
        LoginManager.Instance.OnLoginSuccessful();
        var reg=c.Units;var combat=c.Combat;var mine=reg.Find(700);var other=reg.Find(701);
        Check(c.Views.Metadata==meta && c.Views.RatingsRevision==4,"combined views and schema 16");
        Check(mine.Fallback && mine.Name.Contains("Scout") && reg.Mine.Count==1,"metadata name missing model and private UI");
        reg.Panel.Refresh();
        Check(mine.Availability.Rows.Length==2 && mine.Availability.Rows[0].Ms==9000 &&
            mine.Availability.Rows[1].Ms==0 && mine.Availability.Mp==9 && mine.Availability.Next==200,"independent timers");
        Send(153,availability.Replace("700|101","701|102"));
        Check(other.Availability==null,"no foreign readiness");
        Send(153,"1|700|101|4|20|0|0|0|0|10205,10205,12,0,8");
        Send(153,availability.Replace("|101|","|100|"));
        Check(mine.Availability.Rows.Single().Flags==EngineeringFrame.Block.MP,"replace, reject stale generation");
        var cast=combat.Cast("U",700);
        Check(cast?.Elapsed==550 && cast.Duration==900,"late observer seek");
        int events=0;combat.Cues.Published+=cue=>events++;
        Send(154,pending);
        Check(events==0 && cast==combat.Cast("U",700),"no replay");
        Send(154,"1|clear|77");
        Check(combat.Cast("U",700)==null,"exit");
        Send(154,pending);
        Check(combat.Cast("U",700)?.Id==77 && events==0,"re-enter");
        Send(147,"1|2|77|900|U,700,101,41|U,701,102,72|10204|10204|complete|-1|0|0|0|-|-|-|-|-");
        Send(154,pending);
        Check(combat.Cast("U",700)==null && events==1,"terminal suppresses stale replay");
        Send(4,"72|Luna||1|500|4");
        Send(13,"901|20000|5|2|6|90|Goblin||Monster|20000");Send(32,"901|100|100");
        PlayerManager.Instance.TryGetPlayer(72,out var player);
        MonsterManager.Instance.TryGetMonster(901,out var monster);
        Check(player && monster && !reg.CanOrder(mine,"Attack",player,out _,out _) &&
            !reg.CanOrder(mine,"Attack",monster,out _,out _),"unknown life fails closed");
        Send(154,"1|pending|78|P,72,0,0|M,901,5,0|10204|10204|800|450");
        Check(combat.Cast("P",72)?.Elapsed==350 && !combat.TargetLife(1,901,out _),"player seek does not authorize unknown monster");
        Send(154,"1|clear|78");
        Send(154,"1|pending|79|M,901,5,0|P,72,0,0|10204|10204|800|300");
        Check(combat.Cast("M",901)?.Elapsed==500 && !combat.TargetLife(0,72,out _),"monster seek does not authorize unknown player");
        Send(154,"1|clear|79");
        Send(154,pending.Replace("|77|","|80|").Replace(",101,",",100,"));
        Check(combat.Cast("U",700)==null,"retired unit windup ignored");
        foreach(int mask in new[]{0,1,2,4,8,16,32,64,127})
            Check((int)EngineeringFrame.Decode(P(153,availability.Replace(",7;",","+mask+";"))).Rows[0].Flags==mask,"restriction bits "+mask);
        Bad(()=>reg.Receive(P(134,Spawn(998,9).Replace("80001","80002"))),"conflicting template");
        Check(!reg.Find(998),"no incomplete actor");
        string effect="4000,9,P,41,0,0,10204,10204,0,Root,2,0,All,0,0";
        foreach(var actor in new[]{"P,72,0,0","M,901,5,0","U,701,102,72"})
        {
            var k=actor.Split(','); int id=int.Parse(k[1]);
            void Scope(int rev,bool enter)=>Send(148,$"1|{rev}|{actor}|{(enter?1:0)}|0|1|"+(enter?effect:""));
            Scope(10,true);
            Check(combat.Status(k[0],id)?.Effects.Single().Stacks==2,"entry "+actor);
            Scope(11,false);Scope(10,true);
            Check(combat.Status(k[0],id)?.Effects.Count==0 && combat.Status(k[0],id).Mask==0,"exit stale "+actor);
            Scope(12,true);
            Check(combat.Status(k[0],id)?.Effects.Count==1,"restore "+actor);
        }
        Check(combat.TargetLife(0,72,out var first) && first==0 && combat.TargetLife(1,901,out var life) && life==5,"observed lives");
        int seq=0;
        void Submit(string order,string status,ITargetable target=null,string suffix="0|0|0")
        {
            stream.sent.SetLength(0);seq++;
            Check(reg.Submit(mine,order,target) && reg.Waiting && !reg.Submit(mine,"Return"),"single pending "+order);
            var b=stream.sent.ToArray();
            Check(b[2]==151 && BitConverter.ToUInt16(b,0)==b.Length-2 &&
                Encoding.UTF8.GetString(b,4,b.Length-4)==$"1|{seq}|700|101|{order}|{suffix}","wire "+order);
            Send(152,$"1|{seq}|700|100|{order}|accepted");
            Check(reg.Waiting,"stale echo");
            if(order=="Dismiss") Send(134,"1|end|700|101|Dismiss");
            Send(152,$"1|{seq}|700|101|{order}|{status}");
            Check(!reg.Waiting && reg.Feedback.EndsWith(status),"reply "+status);
        }
        Submit("Follow","ownership");Submit("Stay","unavailable");Submit("Attack","target",other,"3|701|102");
        Submit("Assist","generation");Submit("Defend","unsupported");Submit("Passive","restricted");Submit("Return","replay");
        Submit("Attack","accepted",player,"0|72|0");Submit("Attack","accepted",monster,"1|901|5");
        Check(mine.State.Mode=="Assist","no optimistic execution");
        combat.Removed("M",901);
        Send(148,"1|20|M,901,5,0|0|0|1|");
        Check(!combat.TargetLife(1,901,out _),"old generation blocked after removal");
        Send(148,"1|21|M,901,6,0|0|0|1|");
        Check(combat.TargetLife(1,901,out var current) && current==6,"new life");
        Check(!reg.Find(900),"no hidden unit");
        Send(134,Spawn(900,201,72,"Trap"));
        Send(134,"1|trigger|900|201|10204|0|41|0");
        Check(reg.Find(900).LastAttempt!=null && events==1,"authorized reveal and trigger");
        Send(134,"1|end|900|201|Spent");Send(134,Spawn(900,201,72,"Trap"));
        Check(!reg.Find(900),"spent trap stays gone");
        for(int i=0;i<32;i++) Send(134,Spawn(1000+i,500+i,72));
        var watch=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<1024;i++)
        {
            int j=i%32;
            reg.Receive(P(134,$"1|state|{1000+j}|{500+j}|10|500|6|10|62|110|5|21|Assist"));
        }
        watch.Stop();
        File.WriteAllText(Folder+"timing.txt",$"32 actors, 1024 state frames including string encoding, parsing and registry dispatch: {watch.Elapsed.TotalMilliseconds:F3} ms");
        Check(reg.Count==34 && reg.Find(1031).State.Hp==62,"multi actor workload");
        Submit("Dismiss","accepted");
        Check(!reg.Find(700) && mine.Availability==null,"end before result");
        c.enabled=false;c.enabled=true;
        Check(reg.Count==0 && combat.Cast("U",700)==null && reg.Feedback==null,"teardown");
        Login();
        reg.Receive(P(134,Spawn(991,9)));
        Check(c.Units!=reg && !c.Units.Find(991) && c.Combat.Cast("U",700)?.Id==77,"reconnect and stale session");
        c.Views.Receive(P(140,"1|owner|41|2|permanent|0|0|1000|42|race/0/gender/0|0|0,0,0,0,0,0,0,0,0,0,0,0,0,0|0,0,0,0,0,0,0,0,0,0,0,0,0,0|-"));
        Check(c.Views.Metadata==null,"wrong base revision still detaches");
        c.enabled=false;
    }
}
#endif
