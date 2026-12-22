using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class BuffBarUI : MonoBehaviour
{
    [SerializeField]
    private SkillDatabase _skillDatabase;

    [SerializeField]
    private BuffSlotUI _buffSlotPrefab;

    [SerializeField]
    private Transform _buffContainer;

    [SerializeField]
    private Transform _negativeContainer;

    private readonly Dictionary<int, BuffSlotUI>
        _activeBuffSlots =
            new();

    private readonly Dictionary<int, BuffSlotUI>
        _activeNegativeSlots =
            new();

    // Aggregate 52-55 icons are kept separate from the indexed 131 stream.
    private readonly Dictionary<(int skill, int index), BuffSlotUI> indexed = new();

    private bool HasIndexed(int skill)
    {
        foreach (var key in indexed.Keys) if (key.skill == skill) return true;
        return false;
    }

    internal void ApplyEffect(int skill, int index, string kind, bool positive,
        int duration, int stacks, int source, double receivedAt)
    {
        var key = (skill, index);
        var container = positive ? _buffContainer : _negativeContainer;
        if (!indexed.TryGetValue(key, out var slot))
        {
            slot = CreateSlot(skill, duration, container);
            if (!slot) return;
            indexed.Add(key, slot);
            RemoveBuff(skill);
            RemoveNegativeEffect(skill);
        }
        else if (slot.transform.parent != container) slot.transform.SetParent(container, false);

        slot.BindEffect(_skillDatabase.DisplaySkill(skill), index, kind, duration, stacks, source, receivedAt);
        UpdateLayoutHeights();
    }

    internal void EndEffect(int skill, int index)
    {
        if (!indexed.Remove((skill, index), out var slot)) return;
        RemoveSlot(slot);
        UpdateLayoutHeights();
    }

    private static void RemoveSlot(BuffSlotUI slot)
    {
        if (!slot) return;
        slot.gameObject.SetActive(false);
        Destroy(slot.gameObject);
    }

    private LayoutElement _buffLayoutElement;
    private LayoutElement _negativeLayoutElement;

    private const int SlotsPerRow =
        10;

    private const float SlotSize =
        32f;

    private const float RowSpacing =
        3f;

    private void Awake()
    {
        if (_buffContainer != null)
        {
            _buffLayoutElement =
                _buffContainer.GetComponent<LayoutElement>();
        }

        if (_negativeContainer != null)
        {
            _negativeLayoutElement =
                _negativeContainer.GetComponent<LayoutElement>();
        }

        UpdateLayoutHeights();
    }

    public void AddOrRefreshBuff(
        int skillId,
        int durationMilliseconds)
    {
        if (HasIndexed(skillId)) return;
        if (_activeBuffSlots.TryGetValue(
                skillId,
                out BuffSlotUI existingSlot))
        {
            existingSlot.Refresh(
                durationMilliseconds);

            return;
        }

        BuffSlotUI newSlot =
            CreateSlot(
                skillId,
                durationMilliseconds,
                _buffContainer);

        if (newSlot == null)
            return;

        _activeBuffSlots.Add(
            skillId,
            newSlot);

        UpdateLayoutHeights();
    }

    public void RemoveBuff(
        int skillId)
    {
        if (!_activeBuffSlots.TryGetValue(
                skillId,
                out BuffSlotUI slot))
        {
            return;
        }

        _activeBuffSlots.Remove(
            skillId);
        RemoveSlot(slot);

        UpdateLayoutHeights();
    }

    public void AddOrRefreshNegativeEffect(
        int skillId,
        int durationMilliseconds)
    {
        if (HasIndexed(skillId)) return;
        if (_activeNegativeSlots.TryGetValue(
                skillId,
                out BuffSlotUI existingSlot))
        {
            existingSlot.Refresh(
                durationMilliseconds);

            return;
        }

        BuffSlotUI newSlot =
            CreateSlot(
                skillId,
                durationMilliseconds,
                _negativeContainer);

        if (newSlot == null)
            return;

        _activeNegativeSlots.Add(
            skillId,
            newSlot);

        UpdateLayoutHeights();
    }

    public void RemoveNegativeEffect(
        int skillId)
    {
        if (!_activeNegativeSlots.TryGetValue(
                skillId,
                out BuffSlotUI slot))
        {
            return;
        }

        _activeNegativeSlots.Remove(
            skillId);
        RemoveSlot(slot);

        UpdateLayoutHeights();
    }

    private BuffSlotUI CreateSlot(
        int skillId,
        int durationMilliseconds,
        Transform container)
    {
        if (_buffSlotPrefab == null ||
            container == null)
        {
            return null;
        }

        var skill = _skillDatabase.DisplaySkill(skillId);

        BuffSlotUI newSlot =
            Instantiate(
                _buffSlotPrefab,
                container);

        newSlot.Initialize(
            skillId,
            skill.Icon,
            durationMilliseconds);

        return newSlot;
    }

    internal void ReplaceCombat(List<CombatWire.Effect> effects)
    {
        var remaining=new HashSet<(int,int)>();
        foreach(var effect in effects)
            if(effect.Until>PotionSession.Now) remaining.Add((effect.Skill,effect.Index));
        foreach(var key in new List<(int skill,int index)>(indexed.Keys))
            if(!remaining.Contains(key)) EndEffect(key.skill,key.index);
        foreach(var e in effects)
        {
            if(e.Until<=PotionSession.Now) continue;
            bool positive=e.Kind is "Buff" or "RestoreOverTime" or "HealOverTime" or "Absorb" or "Resistance" or "Immunity" or "Heal";
            int milliseconds=(int)System.Math.Min(e.Remaining,int.MaxValue);
            ApplyEffect(e.Skill,e.Index,e.Kind,positive,milliseconds,e.Stacks,e.Source.Id,e.Until-milliseconds/1000d);
            if(indexed.TryGetValue((e.Skill,e.Index),out var slot)) slot.BindSource(e);
        }
    }

    internal void ClearEffects()
    {
        foreach (var slot in _activeBuffSlots.Values) RemoveSlot(slot);
        foreach (var slot in _activeNegativeSlots.Values) RemoveSlot(slot);
        foreach (var slot in indexed.Values) RemoveSlot(slot);
        indexed.Clear();
        _activeBuffSlots.Clear();
        _activeNegativeSlots.Clear();
        UpdateLayoutHeights();
    }

    private void UpdateLayoutHeights()
    {
        int positive = _activeBuffSlots.Count, negative = _activeNegativeSlots.Count;
        foreach (var slot in indexed.Values)
            if (slot.transform.parent == _buffContainer) positive++;
            else negative++;
        UpdateLayoutHeight(_buffLayoutElement, positive);
        UpdateLayoutHeight(_negativeLayoutElement, negative);
    }

    private static void UpdateLayoutHeight(
        LayoutElement layoutElement,
        int slotCount)
    {
        if (layoutElement == null)
            return;

        if (slotCount <= 0)
        {
            layoutElement.preferredHeight =
                0f;

            return;
        }

        int rows =
            Mathf.CeilToInt(
                slotCount /
                (float)SlotsPerRow);

        layoutElement.preferredHeight =
            (rows * SlotSize) +
            ((rows - 1) * RowSpacing);
    }
}
