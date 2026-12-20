using System;
using System.Collections.Generic;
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

    public string Description =>
        description;

    public Sprite Icon => icon ? icon : RegistryDisplay.Neutral;
    [SerializeField] private bool archived;
    internal bool Archived => archived;
    public bool IsUnresolved { get; private set; }
    internal bool CanActivate => !IsUnresolved && !archived &&
        (operateType == SkillClientOperateType.A1 || operateType == SkillClientOperateType.A2 ||
         operateType == SkillClientOperateType.T || operateType == SkillClientOperateType.C) &&
        (targetType == SkillClientTargetType.SELF || targetType == SkillClientTargetType.ONE);
    internal static SkillClientData Unresolved(int id) => new SkillClientData
    {
        skillId = id, IsUnresolved = true, description = "Skill details unavailable. Activation disabled.",
        operateType = (SkillClientOperateType)(-1), targetType = (SkillClientTargetType)(-1)
    };

    public SkillClientTargetType TargetType =>
        targetType;
}