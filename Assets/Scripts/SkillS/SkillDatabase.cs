using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnityEngine;

[CreateAssetMenu(
    fileName = "SkillDatabase",
    menuName = "Aetheria/Skills/Skill Database")]
public class SkillDatabase : ScriptableObject
{
    [SerializeField]
    private List<SkillClientData> skills =
        new();

    [Serializable] public sealed class IconBinding { public string key; public Sprite sprite; }
    [Serializable] public sealed class Motion
    {
        public string key, state;
        [Tooltip("Optional race/N/gender/N appearance key")] public string body;
        [Tooltip("Optional metadata weaponType")] public string weapon;
    }
    public enum Stage { Cast, Release, Impact, Persistent, Projectile }
    [Serializable] public sealed class Visual
    {
        public string key;
        public Stage stage;
        public GameObject prefab;
        [Range(.1f,15)] public float seconds=2;
    }
    [SerializeField] internal List<IconBinding> icons=new();
    [SerializeField] internal List<Motion> animations=new();
    [SerializeField] internal List<Visual> visuals=new();

    static SkillDatabase current;
    internal static SkillDatabase Current
    {
        get
        {
            if(!current) current=FindAnyObjectByType<SkillsWindowUI>(FindObjectsInactive.Include)?.Database;
            return current;
        }
    }

    Dictionary<string,Sprite> index;
    internal void OnValidate()=>index=null;
    internal Sprite ArtFor(string key)
    {
        if(string.IsNullOrEmpty(key)) return null;
        if(index==null)
        {
            index=new(StringComparer.Ordinal);
            foreach(var entry in icons)
                if(entry!=null && !string.IsNullOrEmpty(entry.key) && !index.TryAdd(entry.key,entry.sprite))
                    index[entry.key]=null;
        }
        return index.TryGetValue(key,out var sprite)?sprite:null;
    }

    internal string StateFor(string key,string body,string weapon)
    {
        if(string.IsNullOrEmpty(key)) return null;
        int best=-1;
        string state=null;
        foreach(var m in animations)
        {
            if(m==null || m.key!=key || !string.IsNullOrEmpty(m.body) && body!=m.body ||
                !string.IsNullOrEmpty(m.weapon) && weapon!=m.weapon) continue;
            int score=(string.IsNullOrEmpty(m.body)?0:2)+(string.IsNullOrEmpty(m.weapon)?0:1);
            if(score>best) { best=score; state=m.state; }
            else if(score==best) state=null;
        }
        return state;
    }

    internal Visual EffectFor(string key,Stage stage)
    {
        if(string.IsNullOrEmpty(key)) return null;
        Visual found=null;
        foreach(var v in visuals)
            if(v!=null && v.key==key && v.stage==stage)
            {
                if(found!=null) return null;
                found=v;
            }
        return found;
    }

    public IReadOnlyList<SkillClientData> Skills =>
        skills;

    public bool TryGetSkill(
        int skillId,
        out SkillClientData skill)
    {
        skill =
            skills.Find(
                entry =>
                    entry != null && !entry.Archived && entry.SkillId == skillId);

        var catalog=EquipmentDetails.Catalog;
        if(catalog!=null && catalog.Skills.TryGetValue(skillId,out var row))
        {
            skill=SkillClientData.FromMetadata(row,ArtFor(row.Text("iconKey")));
        }
        else if(TrainingSession.Current!=null && (catalog!=null || skill==null))
            skill=SkillClientData.Unresolved(skillId);
        return skill != null;
    }
}

[Serializable]
public class SkillClientData
{
    [SerializeField]
    private int skillId;

    [SerializeField]
    private string displayName;

    [TextArea(2, 5)]
    [SerializeField]
    private string description;

    [SerializeField]
    private Sprite icon;

    [SerializeField]
    private SkillClientTargetType targetType;
    [SerializeField]
    private SkillClientOperateType operateType;

    public SkillClientOperateType OperateType =>
        operateType;
    public int SkillId =>
        skillId;

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? "Unknown skill" : displayName;

    private JsonElement metadata;
    internal Sprite Art => icon;
    internal string IconKey => metadata.Text("iconKey");
    internal string AnimationKey => metadata.Text("animationKey");
    internal string VfxKey => metadata.Text("vfxKey");
    internal bool SelfAnchor => targetType is SkillClientTargetType.SELF or SkillClientTargetType.AREA or SkillClientTargetType.PARTY;
    private bool supportedArea, ownedEntity;
    internal bool Deployment { get; private set; }
    internal bool Supports(OwnedActor unit)
    {
        if(!unit || !unit.Alive || unit.Registry!=OwnedRegistry.Current || targetType!=SkillClientTargetType.ONE ||
            metadata.ValueKind!=JsonValueKind.Object) return false;
        var area=metadata.GetProperty("area");
        if(area.ValueKind!=JsonValueKind.Object || !area.GetProperty("includeOwned").GetBoolean() ||
            area.Text("targets")=="Monsters" ||
            metadata.GetProperty("effects").EnumerateArray().Any(e=>e.Text("name")=="Resurrection")) return false;
        bool friendly=unit.Registry.Friendly(unit.Owner);
        return area.Text("targets")=="Allies" ? friendly : !friendly && unit.Spawn.Destructible;
    }
    internal bool RequiresWeapon => metadata.ValueKind==JsonValueKind.Object &&
        metadata.GetProperty("requirements").Text("weaponType")!="None";
    internal bool Friendly => metadata.ValueKind==JsonValueKind.Object &&
        (metadata.Text("skillType") is "Heal" or "Buff" || metadata.GetProperty("area").Text("targets")=="Allies");
    public string Description => metadata.ValueKind==JsonValueKind.Object ? SkillPresentation.Details(metadata)
        : (SkillPresentation.Ownership(skillId) is string source && source.Length>0 ? source+"\n" : "")+description;

    internal static SkillClientData FromMetadata(JsonElement row,Sprite sprite)
    {
        var area=row.GetProperty("area");
        string shape=area.Text("shape");
        var result=new SkillClientData {
            metadata=row, skillId=row.GetProperty("id").GetInt32(), icon=sprite,
            displayName=row.Text("name")+"  Lv. "+row.GetProperty("skillLevel"),
            Deployment=row.GetProperty("effects").EnumerateArray().Any(e=>e.Text("name")=="Summon"),
            ownedEntity=row.GetProperty("effects").EnumerateArray().Any(effect=>
                effect.Text("name") is "Pet" or "Trap" or "Totem" or "Cubic" or "Servitor" or "Deploy"),
        };
        if(!Enum.TryParse(row.Text("operateType"),false,out result.operateType) ||
           !Enum.TryParse(row.Text("targetType"),true,out result.targetType))
            result.IsUnresolved=true;
        result.supportedArea=result.targetType==SkillClientTargetType.AREA && shape is "SelfCircle" or "Line" or "Cone"
            || result.targetType==SkillClientTargetType.PARTY && shape=="Party";
        return result;
    }

    public Sprite Icon => icon ? icon : RegistryDisplay.Neutral;
    [SerializeField] private bool archived;
    internal bool Archived => archived;
    public bool IsUnresolved { get; private set; }
    internal bool CanActivate => !IsUnresolved && !archived && !ownedEntity &&
        (!Deployment || OwnedRegistry.Current!=null && targetType==SkillClientTargetType.SELF) &&
        (operateType == SkillClientOperateType.A1 || operateType == SkillClientOperateType.A2 ||
         operateType == SkillClientOperateType.T || operateType == SkillClientOperateType.C) &&
        (targetType == SkillClientTargetType.SELF || targetType == SkillClientTargetType.ONE || supportedArea);
    internal static SkillClientData Unresolved(int id) => new SkillClientData
    {
        skillId = id, IsUnresolved = true, description = "Skill details unavailable. Activation disabled.",
        operateType = (SkillClientOperateType)(-1), targetType = (SkillClientTargetType)(-1)
    };

    public SkillClientTargetType TargetType =>
        targetType;
}
