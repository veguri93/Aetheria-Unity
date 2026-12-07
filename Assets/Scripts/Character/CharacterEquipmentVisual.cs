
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
