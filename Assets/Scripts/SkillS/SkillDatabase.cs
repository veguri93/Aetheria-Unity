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
            Sprite sprite=skill?.Art;
            string key=row.Text("iconKey");
            if(!sprite && !string.IsNullOrWhiteSpace(key))
                sprite=skills.Find(s=>s!=null && !s.Archived && s.Art &&
                    catalog.Skills.TryGetValue(s.SkillId,out var other) && other.Text("iconKey")==key)?.Art;
            if(!sprite)
            {
                int root=row.GetProperty("rootId").GetInt32();
                sprite=skills.Find(s=>s!=null && !s.Archived && s.SkillId==root)?.Art;
            }
            skill=SkillClientData.FromMetadata(row,sprite);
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

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? "Skill #" + skillId : displayName;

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
