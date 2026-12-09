
using System;
using System.Collections.Generic;
using UnityEngine;

public class CharacterEquipmentVisual : MonoBehaviour
{
    [Serializable]
    private class WeaponVisual
    {
        public int ItemId;
        public GameObject Model;
    }

    [SerializeField]
    private List<WeaponVisual> _weapons = new();

    private Animator dwarfAnimator;

    internal static bool IsMaleDwarf(string race, string gender) =>
        string.Equals(race, "Dwarf", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(gender, "Male", StringComparison.OrdinalIgnoreCase);

    internal static GameObject MaleDwarfPrefab => Resources.Load<GameObject>("Characters/Male Dwarf");

    internal void UseMaleDwarf()
    {
        if (dwarfAnimator) return;
        var original = GetComponentInChildren<Animator>();
        var prefab = MaleDwarfPrefab;
        if (!original || !prefab) throw new InvalidOperationException("Missing player or male dwarf visual.");
        var body = Instantiate(prefab, original.transform.parent, false);
        body.transform.SetLocalPositionAndRotation(original.transform.localPosition, original.transform.localRotation);
        body.transform.localScale = original.transform.localScale;
        dwarfAnimator = body.GetComponentInChildren<Animator>();
        var hand = dwarfAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        var grip = hand.Find("RightGrip");
        foreach (var weapon in _weapons)
        {
            if (!weapon.Model) continue;
            var model = weapon.Model.transform;
            // Keep each item's authored orientation and world size while moving its grip to the dwarf.
            Vector3 gripOffset = model.position - model.parent.position;
            model.SetParent(grip ? grip : hand, true);
            model.position = model.parent.position + gripOffset;
        }
        original.gameObject.SetActive(false);
        if (TryGetComponent<PlayerMovement>(out var movement)) movement.BindAnimator(dwarfAnimator);
        if (TryGetComponent<PlayerCombat>(out var combat)) combat.BindAnimator(dwarfAnimator);
        if (TryGetComponent<PlayerHealth>(out var health)) health.BindAnimator(dwarfAnimator);
        if (TryGetComponent<RemotePlayer>(out var remote)) remote.BindAnimator(dwarfAnimator);
    }

    public void Refresh()
    {
        foreach (ClientItemInstance item in ClientInventory.Items)
        {
            if (item.IsEquipped && FindWeapon(item.ItemId) is GameObject equipped)
            {
                ShowWeapon(equipped);
                return;
            }
        }
        ShowWeapon(null);
    }

    public void SetWeaponTemplate(int templateId) => ShowWeapon(FindWeapon(templateId));

    private GameObject FindWeapon(int templateId)
    {
        if (templateId == 0) return null;
        foreach (WeaponVisual weapon in _weapons)
            if (weapon.ItemId == templateId && weapon.Model != null)
                return weapon.Model;
        return null;
    }

    private void ShowWeapon(GameObject selected)
    {
        foreach (WeaponVisual weapon in _weapons)
            if (weapon.Model != null && weapon.Model != selected)
                weapon.Model.SetActive(false);
        if (selected != null) selected.SetActive(true);
    }
}
