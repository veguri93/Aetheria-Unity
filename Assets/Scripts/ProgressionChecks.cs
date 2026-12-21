#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using TMPro;

[InitializeOnLoad]
static class ProgressionChecks
{
    const string Log = "Builds/Catalog/progression.txt";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static int count;
    static ProgressionChecks() => EditorApplication.update += Tick;
    static void Tick()
    {
        if (!SessionState.GetBool("ProgressionChecks",false) || !EditorApplication.isPlaying ||
            Time.frameCount < 12 || !GameServerConnection.Instance) return;
        SessionState.EraseBool("ProgressionChecks");
        File.WriteAllText(Log,"Simulated secure entry and progression in Unity\n");
        try { Run(); File.AppendAllText(Log,"PASS\n"); }
        catch(Exception ex){ File.AppendAllText(Log,ex.ToString()); }
        EditorApplication.ExitPlaymode();
    }
    static void Check(bool ok,string label)
    {
        if(!ok) throw new Exception("FAIL "+label);
        File.AppendAllText(Log,++count+" "+label+"\n");
    }
    static void Reject<T>(Action a,string label) where T:Exception
    {
        try { a(); } catch(T){ Check(true,label); return; }
        throw new Exception("accepted "+label);
    }
    sealed class Wire:MemoryStream
    {
        internal Wire(params ClientPacket[] frames)
        {
            using(var w = new BinaryWriter(this,Encoding.UTF8,true))
                foreach(var p in frames){w.Write((ushort)(2+p.Data.Length));w.Write(p.Type);w.Write(p.Data);}
            Position=0;
        }
        public override Task<int> ReadAsync(byte[] b,int o,int n,CancellationToken t)=>Task.FromResult(Read(b,o,Math.Min(n,1)));
        public override Task WriteAsync(byte[] b,int o,int n,CancellationToken t)=>Task.CompletedTask;
    }
    static ClientPacket P(ushort id,string s)=>new ClientPacket(id,Encoding.UTF8.GetBytes(s));
    static GameplayChannel Channel(params ClientPacket[] frames){var w=new Wire(frames);return new GameplayChannel(w,w);}
    static void Run()
    {
        var conn=GameServerConnection.Instance;
        var ui=PlayerProgressUI.Instance;
        var caps=new EntryCapabilities(true,true,true);
        var frames=caps.EntryFrames();
        Check(frames.Select(f=>(int)f[2]).SequenceEqual(new[]{126,130,122,128,110}),"order and summons off");
        Check(frames[3].SequenceEqual(new byte[]{3,0,128,0,1}),"128 exact bytes");
        var b=new SelectionBudget(caps);
        for(int i=0;i<24;i++)b.Spend(106);
        Check(b.CanCreate,"last create allowed");
        b.Spend(112); b.Spend(106);
        Check(!b.CanCreate&&b.CanSelect,"reserve selection and 5 frames");
        b.Spend(108);Check(!b.CanSelect,"budget exhausted");
        var opts=new EntryCapabilities(false,false,true);
        var ok=new ClientPacket(111,new byte[]{1,0});
        var pose=P(115,"1|0|42|1|0|500|4|0");
        var balance=P(129,"1|balance|9223372036854775807|0|0");
        var reject=Channel(balance,new ClientPacket(111,new byte[]{1,1}));
        Reject<LoginRejectedException>(()=>reject.EnterAsync(reject.Reader.ReadPacketAsync(),default,opts).GetAwaiter().GetResult(),"rejected entry");
        Check(!reject.Open&&reject.Points==null&&ui.SkillPoints==null,"rejected snapshot discarded");
        var missing=Channel(ok,pose);
        Reject<InvalidDataException>(()=>missing.EnterAsync(missing.Reader.ReadPacketAsync(),default,opts).GetAwaiter().GetResult(),"missing snapshot");
        var early=Channel(balance,ok,P(129,"1|learn|43|-5|123"),pose);
        early.EnterAsync(early.Reader.ReadPacketAsync(),default,opts).GetAwaiter().GetResult();
        Check(early.Points.Balance==43&&ui.SkillPoints==null,"event between 111 and baseline stays staged");
        early.Dispose();
        var ch=Channel(P(7,"42|Drama||0|500|4|0"),balance,P(26,"98|9223372036854775806|9223372036854775805|9223372036854775807"),ok,pose);
        var list=ch.EnterAsync(ch.Reader.ReadPacketAsync(),default,opts).GetAwaiter().GetResult();
        Check(ch.Points.Balance==long.MaxValue&&ui.SkillPoints==null,"early fragmented Int64 balance before install");
        conn.InstallSecure(ch,list,new CharacterSummary{Name="Drama",Race="Human",Gender="Male"});
        Check(ui.SkillPoints==long.MaxValue&&ui.PlayerName=="Drama","installed SP");
        Check(ui.Level==98&&ui.ExperienceFraction==.5m,"near Int64 XP ceiling");
        var info=UnityEngine.Object.FindAnyObjectByType<CharacterInfoUI>(FindObjectsInactive.Include);
        info.gameObject.SetActive(true);
        var label=(TMP_Text)typeof(CharacterInfoUI).GetField("levelValue",Private).GetValue(info);
        label.ForceMeshUpdate();
        Check(label.text.Contains("50.00%")&&label.text.Contains(long.MaxValue.ToString())&&!label.isTextOverflowing&&label.textInfo.lineCount==1,"late open and single-line Int64 layout");
        var fill=(RectTransform)typeof(CharacterInfoUI).GetField("experienceFill",Private).GetValue(info);
        Check(fill.anchorMax.x==.5f,"half XP bar");
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",Private);
        void Send(ushort id,string s)=>dispatch.Invoke(conn,new object[]{P(id,s)});
        void Event(string s,long value){Send(129,"1|"+s);Check(ui.SkillPoints==value&&label.text.EndsWith("SP "+value),s);}
        Event("learn|42|-3|98102",42);
        Event("upgrade|42|0|98102",42);
        Event("monster|57|15|0",57);
        Event("quest|89|32|0",89);
        Event("insufficient|89|100|10001",89);
        foreach(var s in new[]{"1|quest|5|-1|0","1|learn|8|5|2","1|monster|9223372036854775808|2|0","1|bad|7|0|0","2|balance|12|0|0","1|learn|1|-2|0","1|balance|8|0|0"})
            Reject<InvalidDataException>(()=>ch.Points.Apply(P(129,s)),"reject "+s);
        Check(ch.Points.Balance==89,"no mutation on invalid events");
        Send(26,"99|9223372036854775807|9223372036854775807|0");
        Check(ui.Level==99&&label.text.Contains("100.00%")&&fill.anchorMax.x==1,"terminal level");
        label.ForceMeshUpdate();
        Check(!label.isTextOverflowing,"terminal display");
        Send(26,"2|150|100|100");Check(ui.ExperienceFraction==null&&!fill.parent.gameObject.activeSelf,"zero span");
        Send(26,"2|150|100|0");Check(ui.ExperienceFraction==null,"reversed span");
        Send(26,"2|150|100|300");Check(ui.ExperienceFraction==.25m,"new interval without multiplier");
        Send(26,"3|300|300|600");Check(ui.ExperienceFraction==0&&ui.Level==3,"level up");
        Send(20,"500|30|40|50|60|70|80|5|10|-|44|—|45|300|140|200|2|500|14.5|7.5");
        var stats=UnityEngine.Object.FindAnyObjectByType<PlayerStatsUI>(FindObjectsInactive.Include);
        Check(stats.Might==null&&stats.Aether==null&&stats.Grace==44&&stats.Resolve==45,"both unavailable tokens");
        Check(stats.CurrentHp==300&&stats.CurrentMp==140&&stats.CurrentCp==5&&stats.PhysicalAttack==30&&stats.Accuracy==14.5&&stats.Evasion==7.5,"vitals and combat");
        conn.enabled=false;
        Check(!ch.Open&&ch.Points==null&&ui.SkillPoints==null&&ui.Level==null&&!label.text.Contains("89"),"disconnect clears view");
        conn.enabled=true;
        var next=Channel(P(7,"73|Luna||0|500|4|0"),P(129,"1|disabled|77|0|0"),ok,P(115,"1|0|73|1|0|500|4|0"));
        conn.InstallSecure(next,next.EnterAsync(next.Reader.ReadPacketAsync(),default,opts).GetAwaiter().GetResult(),new CharacterSummary{Name="Luna",Race="Human",Gender="Male"});
        Check(ui.PlayerName=="Luna"&&ui.SkillPoints==null&&ui.PointsDisabled&&label.text.Contains("Disabled"),"disabled on different character");
        conn.enabled=false;
        Check(!ui.PointsDisabled&&ui.SkillPoints==null,"disabled state cleared");
    }
}
#endif

