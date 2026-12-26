#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using Object=UnityEngine.Object;

[InitializeOnLoad]
static class CatalogChecks
{
    const string D="Builds/Catalog/", Key="CatalogChecks", Log=D+"catalog.txt";
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.NonPublic;
    static int count;
    static T Field<T>(object x,string name)=>(T)x.GetType().GetField(name,Flags).GetValue(x);
    static T Find<T>() where T:Component => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
    static ClientPacket P(ushort id,string text)=>new ClientPacket(id,Encoding.UTF8.GetBytes(text));
    static void Feed(ushort id,string text)=>ClientPacketHandler.Handle(P(id,text));
    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception("FAIL "+label);
        File.AppendAllText(Log,++count+" "+label+"\n");
    }
    static CatalogChecks()=>EditorApplication.update+=Tick;
    static void Tick()
    {
        if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount<12||!GameServerConnection.Instance)return;
        SessionState.EraseBool(Key);
        GameServerConnection.Instance.StartCoroutine(Run());
    }
    static IEnumerator Run()
    {
        File.WriteAllText(Log,"Recovery scene with isolated packets\n");
        var tests=Tests();
        while(true)
        {
            try{if(!tests.MoveNext()){File.AppendAllText(Log,"PASS\n");break;}}
            catch(Exception e){File.AppendAllText(Log,e.ToString());break;}
            yield return tests.Current;
        }
        EditorApplication.ExitPlaymode();
    }
    sealed class Duplex:MemoryStream{
        internal MemoryStream sent=new MemoryStream();
        internal Duplex(params ClientPacket[] packets){
            using(var w=new BinaryWriter(this,Encoding.UTF8,true))
                foreach(var p in packets){w.Write((ushort)(p.Data.Length+2));w.Write(p.Type);w.Write(p.Data);}
            Position=0;
        }
        public override Task WriteAsync(byte[] b,int i,int n,CancellationToken ct)=>sent.WriteAsync(b,i,n,ct);
        public override Task<int> ReadAsync(byte[] b,int i,int n,CancellationToken ct)=>base.ReadAsync(b,i,Math.Min(97,n),ct);
    }

    static ClientPacket[] Frames(byte[] data,byte status=0)
    {
        using var sha=System.Security.Cryptography.SHA256.Create();
        var digest=sha.ComputeHash(data);
        int count=(data.Length+4090)/4091;
        var m=new byte[42];
        m[0]=1;m[1]=status;
        if(status!=2)
        {
            digest.CopyTo(m,2);
            BitConverter.GetBytes(data.Length).CopyTo(m,34);
            m[38]=251;m[39]=15;
            if(status==0)BitConverter.GetBytes((ushort)count).CopyTo(m,40);
        }
        var frames=new System.Collections.Generic.List<ClientPacket>{new ClientPacket(137,m)};
        if(status==0)for(int i=0;i<count;i++)
        {
            var b=new byte[Math.Min(data.Length-i*4091,4091)+3];
            b[0]=1;BitConverter.GetBytes((ushort)i).CopyTo(b,1);
            Buffer.BlockCopy(data,i*4091,b,3,b.Length-3);
            frames.Add(new ClientPacket(138,b));
        }
        return frames.ToArray();
    }
    static void Reject(Action a,string msg)
    {
        try{a();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or OperationCanceledException or System.Text.Json.JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or FormatException)
        {Check(true,msg);return;}
        throw new Exception("Accepted "+msg);
    }
    static IEnumerator Tests()
    {
        var data=File.ReadAllBytes(D+"public.json");
        string path=D+"fixture.bin";
        File.Delete(path);
        PublicMetadata Load(Duplex stream)=>PublicMetadata.Fetch(stream,path,default,requirePolicies:false).GetAwaiter().GetResult();
        var cold=new Duplex(Frames(data));
        var snapshot=Load(cold);
        var sent=cold.sent.ToArray();
        Check(sent.Length==37&&BitConverter.ToString(sent,0,5)=="23-00-88-00-01"&&sent.Skip(5).All(x=>x==0),"cold 136 exact");
        Check(snapshot.Revision=="610BAD924CDE8D64AE39AA35E64EF6A25CBDFBC1DEF1F0270A0E13998C538B11","fragmented 42 chunks SHA-256");
        Check(snapshot.Items.Count==255&&snapshot.Skills.Count==33,"reusable indexes");
        Check(File.ReadAllBytes(path).SequenceEqual(data),"complete cache");
        var warm=new Duplex(Frames(data,1));
        Check(Load(warm).Revision==snapshot.Revision&&BitConverter.ToString(warm.sent.ToArray(),5).Replace("-","")==snapshot.Revision,"unchanged revision");
        Check(Load(new Duplex(Frames(data,2)))==null,"unsupported response legacy");
        void Bad(Action<ClientPacket[]> change,string label)
        {
            var packets=Frames(data);change(packets);Reject(()=>Load(new Duplex(packets)),label);
        }
        Bad(p=>p[0].Data[2]^=1,"digest mismatch");
        Bad(p=>p[0].Data[0]=2,"unsupported manifest schema");
        Bad(p=>p[1].Data[0]=2,"unsupported chunk schema");
        Bad(p=>p[2]=p[1],"duplicate");
        Bad(p=>p[1].Data[1]=2,"out of order");
        Bad(p=>p[1]=new ClientPacket(138,new byte[]{1,0,0}),"short chunk");
        Bad(p=>p[0].Data[39]=0,"capacity");
        Bad(p=>p[0].Data[37]=1,"oversize");
        Bad(p=>p[0].Data[40]=1,"count");
        Reject(()=>Load(new Duplex(Frames(data).Take(3).ToArray())),"disconnect midstream");
        Reject(()=>Load(new Duplex(Frames(new byte[]{255}))),"invalid UTF8");
        string json=Encoding.UTF8.GetString(data);
        Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"schema\":1","\"schema\":2"))))),"unsupported document");
        Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"active\":false","\"active\":true"))))),"mixed catalog");
                Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"maxStack\":1,","\"maxStack\":false,"))))),"invalid item field with valid digest");
        Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"rootId\":10000","\"rootId\":99999"))))),"invalid skill reference");
        Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"parentClassId\":0,","\"parentClassId\":99999,"))))),"missing parent");
        Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"schema\":1","\"schema\":1,\"schema\":1"))))),"duplicate property");
        Reject(()=>Load(new Duplex(Frames(Encoding.UTF8.GetBytes(json.Replace("\"appearanceKey\":\"race/0/gender/0\"","\"appearanceKey\":\"race/1/gender/1\""))))),"wrong body key");
        Reject(()=>PublicMetadata.Fetch(new Duplex(Frames(data)),path,new CancellationToken(true)).GetAwaiter().GetResult(),"canceled selection");
        Check(PublicMetadata.CacheName(new byte[]{1},1)!=PublicMetadata.CacheName(new byte[]{1},2)&&PublicMetadata.CacheName(new byte[]{1},1)!=PublicMetadata.CacheName(new byte[]{2},1),"cache partition");
        Check(File.ReadAllBytes(path).SequenceEqual(data),"failed transfers preserve valid cache");
        File.WriteAllText(path,"bad");
        Reject(()=>Load(new Duplex(Frames(data,1))),"corrupt cache fails unchanged");
        Check(Load(new Duplex(Frames(data))).Revision==snapshot.Revision,"atomic recovery");
        var active=snapshot.Active;var future=snapshot.Preview;
        Check(active.Choices.Count==6&&active.Choices.All(x=>CharacterCatalog.Legacy.Allows(x.Race,x.Gender,x.ClassId)),"legacy parity");
        Check(future.Classes.Count==88&&future.Classes.Values.Count(x=>x.Parent!=null)==76,"88 careers 76 links");
        Check(!future.Active&&future.Choices.Count==0&&future.Classes.Values.All(x=>!x.Available),"inactive gating");
        Check(snapshot.Root.GetProperty("catalogs")[1].GetProperty("starts").GetArrayLength()==24,"24 locked starts");
        foreach(var r in future.Races)
        {
            Check(future.Classes.Values.Where(c=>c.Race==r.Key&&c.Parent==null).Select(c=>c.Archetype).OrderBy(x=>x).SequenceEqual(new[]{"Fighter","Mage"}),r.Value+" archetypes");
            for(byte g=0;g<2;g++)
            {
                var key=future.Body(r.Value,future.Genders[g]);
                Check(key==BodyRegistry.Key(r.Key,g)&& (BodyRegistry.Preview(key)!=null)==(g==0&&r.Key<=1),key+" availability");
            }
        }
        var caps=new EntryCapabilities(true,true,true,true);
        var budget=new SelectionBudget(caps,active);
        budget.Spend(106);
        for(int i=0;i<12;i++){budget.Spend(112);budget.Spend(106);}
        Check(!budget.CanCreate&&budget.CanSelect,"32 boundary with 12 creations");
        budget.Spend(108);
        Check(!budget.CanSelect&&caps.EntryFrames().Select(b=>b[2]).SequenceEqual(new byte[]{126,130,122,128,139,110}),"all 32 slots and summons disabled");
        Check(!new EntryCapabilities(true,true,true).EntryFrames().Any(x=>x[2]==139),"legacy entry");
        Reject(()=>default(EntryCapabilities).Classify(140,EntryCapabilities.Stage.Playing),"unnegotiated view");
        Reject(()=>caps.Classify(138,EntryCapabilities.Stage.Playing),"no gameplay metadata");
        var wire=new MemoryStream();
        SecureCharacterClient.SendCreationAsync(wire,new CharacterDraft(1,0,16,"Test"),default,active).Wait();
        Check(wire.ToArray()[2]==112,"active dwarf 112");
        Reject(()=>SecureCharacterClient.SendCreationAsync(wire,new CharacterDraft(0,0,1000,"Test"),default,active),"inactive 112");
        var lm=LoginManager.Instance;
        void Set(string name,object value)=>typeof(LoginManager).GetField(name,Flags).SetValue(lm,value);
        Set("metadata",snapshot);
        Set("listPanel",new GameObject("Test"));
        Set("admittedSession",Activator.CreateInstance(typeof(SecureTlsConnection),Flags,null,new object[]{null,null},null));
        var choice=new TaskCompletionSource<(CharacterSummary,CharacterDraft)>();
        Set("characterChoice",choice);
        typeof(LoginManager).GetMethod("ShowCharacters",Flags).Invoke(lm,new object[]{new[]{new CharacterSummary{Name="Test",Level=41,ClassId=17,Race="Dwarf",Gender="Male"}},null});
        GameObject Panel()=>Field<GameObject>(lm,"listPanel");
        Check(Panel().GetComponentsInChildren<TMP_Text>().Any(x=>x.text.Contains("Ironhand")),"roster class name");
        void Click(string caption)=>Panel().GetComponentsInChildren<Button>().First(x=>x.GetComponentInChildren<TMP_Text>().text==caption).onClick.Invoke();
        Field<Button>(lm,"createCharacterButton").onClick.Invoke();
        Click("Dwarf");Click("Female");
        Check(Field<CharacterSelectionPreview>(lm,"preview").GetComponentsInChildren<TMP_Text>(true).Any(x=>x.text.Contains("unavailable")),"missing preview notice");
        Click("Back");
        Check(!choice.Task.IsCompleted,"cancel creation");
        Field<Button>(lm,"createCharacterButton").onClick.Invoke();
        Click("Human Mage");
        Panel().GetComponentInChildren<TMP_InputField>().text="Mira";
        Click("Create");
        Check(choice.Task.IsCompleted&&choice.Task.Result.Item2.ClassId==9,"metadata creation UI");
        Set("admittedSession",null);Set("characterChoice",null);
        lm.OnLoginSuccessful();
        var c=GameServerConnection.Instance;
        var dispatch=typeof(GameServerConnection).GetMethod("DispatchGameplay",Flags);
        void Send(ushort id,string text)=>dispatch.Invoke(c,new object[]{P(id,text)});
        const string empty="0,0,0,0,0,0,0,0,0,0,0,0,0,0";
        string Owner(long v,int job)=>$"1|owner|41|{v}|legacy|0|0|{job}|42|race/0/gender/0|0|{empty}|{empty}|{snapshot.Revision}";
        string Other(int id)=>$"1|observer|{id}|1|legacy|1|0|16|1|race/1/gender/0|0|{empty}";
        const string rating="1|41|4|623|479|600|22|9|15|10|102|102|21.8|21.6|0|1.5|0|1.5|0|0|0|2|0.9|2|5|1.5|4902|1|26|22|14|-|0|1|0|1|0|1|0|1";
        GameplayChannel Login()
        {
            var io=new Duplex(P(140,Owner(1,0)),P(141,rating),P(7,"41|Drama||0|500|4|0"),new ClientPacket(111,new byte[]{1,0}),P(115,"1|0|41|1|0|500|4|0"));
            var channel=new GameplayChannel(io,io);
            var list=channel.EnterAsync(channel.Reader.ReadPacketAsync(),default,new EntryCapabilities(false,false,false,true)).GetAwaiter().GetResult();
            c.InstallSecure(channel,list,new CharacterSummary{Name="Drama",Race="Human",Gender="Male"},snapshot);
            return channel;
        }
        var first=Login();
        var views=c.Views;
        Check(views.Find(41).ClassId==0&&views.Metadata==snapshot&&views.Find(41).Objects.Count==14,"early owner identity and objects");
        Check(views.RatingsRevision==4&&views.Ratings[31]==null&&views.Ratings[24]==5,"private ratings");
        Send(141,rating.Replace("|4|623","|3|600"));
        Check(views.Ratings[3]==623,"stale ratings");
        Send(140,Owner(2,1));Send(140,Owner(1,0));
        Check(views.Find(41).ClassId==1,"career change and stale view");
        Reject(()=>views.Receive(P(140,Owner(3,1).Replace("owner|41","owner|42"))),"wrong owner");
        Reject(()=>views.Receive(P(140,Other(72).Replace("|0|"+empty,"|64|"+empty))),"invalid blocked layout");
        Reject(()=>views.Receive(P(141,rating.Replace("|4|623","|5|NaN"))),"nonfinite rating");
        Send(140,Other(72).Replace(empty,"0,0,0,0,0,1001,0,0,0,0,0,0,0,0"));Send(116,"72|1001");Send(4,"72|Luna||1|500|4");
        bool Dwarf(int id)=>PlayerManager.Instance.TryGetPlayer(id,out var remote)&&Field<Animator>(remote.GetComponent<CharacterEquipmentVisual>(),"dwarfAnimator");
        Check(Dwarf(72),"remote body before spawn");
        Send(4,"73|Mira||2|500|4");Send(140,Other(73));
        Check(Dwarf(73),"late observer body after spawn");
        PlayerManager.Instance.TryGetPlayer(72,out var dwarf);
        var visual=dwarf.GetComponent<CharacterEquipmentVisual>();
        var weapon=(GameObject)typeof(CharacterEquipmentVisual).GetMethod("FindWeapon",Flags).Invoke(visual,new object[]{1001});
        Check(weapon.activeInHierarchy,"deferred numeric weapon");
        Send(140,Other(72).Replace("|72|1|","|72|2|"));
        Send(116,"72|0");Check(!weapon.activeSelf,"numeric unequip");
        GearChecks.Run(snapshot,views,Send,rating,visual);
        Send(5,"72");Check(views.Find(72)==null,"forget on despawn");
        Send(140,Owner(12,1).Replace(snapshot.Revision,"-"));Check(views.Metadata==null,"digest mismatch detaches metadata");
        c.enabled=false;Check(c.Views==null&&!first.Open,"disconnect");
        PlayerManager.Instance.TryGetPlayer(73,out var legacy);
        GearChecks.Legacy(Feed,legacy.GetComponent<CharacterEquipmentVisual>());
        c.enabled=true;Login();Check(c.Views.Find(41).Version==1&&c.Views.Find(73)==null,"fresh revisions on reconnect");
        BodyRegistry.Apply(LocalPlayer.Instance.gameObject,BodyRegistry.Key(1,0),"Local");
        Check(Field<Animator>(LocalPlayer.Instance.GetComponent<CharacterEquipmentVisual>(),"dwarfAnimator"),"local dwarf binding");
        yield return null;
    }
}
#endif


