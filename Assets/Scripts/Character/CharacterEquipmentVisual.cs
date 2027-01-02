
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
        [NonSerialized] public Transform Parent;
        [NonSerialized] public Vector3 Position, Scale;
        [NonSerialized] public Quaternion Rotation;
    }

    [SerializeField]
    private List<WeaponVisual> _weapons = new();

    private Animator dwarfAnimator;
    private Animator humanAnimator;
    private GameObject dwarfBody;
    private readonly GameObject[] attached = new GameObject[14];
    private readonly GameObject[] secondary = new GameObject[14];
    private readonly string[] appliedKeys = new string[14];
    private bool fromView;
    private static ItemVisualDatabase visuals;

    // Only explicitly grip-bound art may be reused. Most drops have no wearable mesh.
    private GameObject GripModel(int template)
    {
        if (!visuals) visuals = FindAnyObjectByType<InventoryUI>(FindObjectsInactive.Include)?.ItemVisuals;
        if (!visuals || !visuals.TryGet(template,out var item) || !item.Prefab ||
            FindWeapon(item.GripReference) is not GameObject mounted) return null;
        var basis = mounted.transform;
        var model = Instantiate(item.Prefab,basis.parent,false);
        model.SetActive(false);
        model.transform.SetLocalPositionAndRotation(basis.localPosition,basis.localRotation);
        model.transform.localScale = basis.localScale;
        // The Recovery scene overrides the local prefab with three fitted T5 models.
        // Transfer their offsets relative to the corresponding grip on this body.
        var source = LocalPlayer.Instance ? LocalPlayer.Instance.GetComponent<CharacterEquipmentVisual>() : null;
        if (source && source.FindWeapon(template) is GameObject fitted &&
            source.FindWeapon(item.GripReference) is GameObject reference)
        {
            var anchor = reference.transform;
            var target = fitted.transform;
            model.transform.SetPositionAndRotation(basis.TransformPoint(anchor.InverseTransformPoint(target.position)),
                basis.rotation * Quaternion.Inverse(anchor.rotation) * target.rotation);
            var scale = basis.localScale;
            for (int axis=0;axis<3;axis++)
                if (Mathf.Abs(anchor.localScale[axis])>1e-6f)
                    scale[axis] *= target.localScale[axis] / anchor.localScale[axis];
            model.transform.localScale=scale;
        }
        return model;
    }
    private static readonly HumanBodyBones[] Bones = {
        HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips, HumanBodyBones.LeftHand,
        HumanBodyBones.LeftFoot, HumanBodyBones.RightHand, HumanBodyBones.LeftHand, HumanBodyBones.Neck,
        HumanBodyBones.Head, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
        HumanBodyBones.Head, HumanBodyBones.Chest
    };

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
        humanAnimator = original;
        var body = Instantiate(prefab, original.transform.parent, false);
        dwarfBody = body;
        body.transform.SetLocalPositionAndRotation(original.transform.localPosition, original.transform.localRotation);
        body.transform.localScale = original.transform.localScale;
        dwarfAnimator = body.GetComponentInChildren<Animator>();
        var hand = dwarfAnimator.GetBoneTransform(HumanBodyBones.RightHand);
        var grip = hand.Find("RightGrip");
        foreach (var weapon in _weapons)
        {
            if (!weapon.Model) continue;
            var model = weapon.Model.transform;
            weapon.Parent = model.parent;
            weapon.Position = model.localPosition;
            weapon.Rotation = model.localRotation;
            weapon.Scale = model.localScale;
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
        if (fromView) return;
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

    public void SetWeaponTemplate(int templateId)
    {
        if (!fromView) ShowWeapon(FindWeapon(templateId));
    }

    // Body-specific prefabs are authored at their socket origin. Optional partner
    // meshes share the primary slot and key and are never independent items.
    internal void ApplyAppearance(CharacterViews.Identity view, PublicMetadata data)
    {
        fromView = true;
        var animator = dwarfAnimator ? dwarfAnimator : GetComponentInChildren<Animator>();
        var weapon = FindWeapon(view.Templates[5]);
        var next = new GameObject[14];
        var partners = new GameObject[14];
        var keys = new string[14];
        for (int i=0; i<14; i++)
        {
            int id = view.Templates[i];
            if (id == 0 || i == 5 && weapon) continue;
            var row = data != null && data.Items.TryGetValue(id,out var item) ? item : default;
            string key = row.Text("modelKey");
            bool keyed = !string.IsNullOrEmpty(key) && !key.Contains("..") && !key.Contains("/") && !key.Contains("\\");
            if (!keyed && i!=5) continue;
            string path = keyed ? $"Equipment/{view.Key}/{(EquipmentSlot)(i+1)}/{key}" : null;
            string binding = $"{id}|{path}";
            keys[i] = binding;
            if (binding == appliedKeys[i]) { next[i] = attached[i]; partners[i] = secondary[i]; continue; }
            var prefab = keyed ? Resources.Load<GameObject>(path) : null;
            if (!prefab && i==5) { next[i] = GripModel(id); continue; }
            if (!prefab || !animator || !animator.isHuman) continue;
            var socket = animator.GetBoneTransform(Bones[i]);
            if (!socket) continue;
            var grip = socket.Find(((EquipmentSlot)(i+1)).ToString());
            if (i==5 && !grip) grip = socket.Find("RightGrip");
            if (i==6 && !grip) grip = socket.Find("LeftGrip");
            next[i] = Instantiate(prefab, grip ? grip : socket, false);
            next[i].SetActive(false);
            HumanBodyBones partner = (EquipmentSlot)(i+1) switch {
                EquipmentSlot.Weapon when row.Text("weaponType") is "DualSword" or "Fist" => HumanBodyBones.LeftHand,
                EquipmentSlot.Gloves => HumanBodyBones.RightHand,
                EquipmentSlot.Feet => HumanBodyBones.RightFoot,
                _ => HumanBodyBones.LastBone
            };
            if (partner == HumanBodyBones.LastBone) continue;
            var other = animator.GetBoneTransform(partner);
            var part = next[i].transform.Find(partner.ToString());
            if (!other || !part) continue;
            part.gameObject.SetActive(false);
            var leftGrip = i==5 ? other.Find("LeftGrip") : null;
            part.SetParent(leftGrip ? leftGrip : other,false);
            partners[i] = part.gameObject;
        }
        // Resolve the complete layout before replacing visible objects in this frame.
        for (int i=0; i<14; i++)
        {
            if (attached[i] && attached[i]!=next[i]) { attached[i].SetActive(false); Destroy(attached[i]); }
            attached[i] = next[i];
            if (secondary[i] && secondary[i]!=partners[i]) { secondary[i].SetActive(false); Destroy(secondary[i]); }
            secondary[i] = partners[i];
            appliedKeys[i] = keys[i];
        }
        ShowWeapon(weapon);
        foreach (var model in attached) if (model) model.SetActive(true);
        foreach (var model in secondary) if (model) model.SetActive(true);
    }

    internal void ClearAppearance()
    {
        fromView = false;
        ShowWeapon(null);
        for (int i=0;i<attached.Length;i++)
        {
            if (attached[i]) { attached[i].SetActive(false); Destroy(attached[i]); }
            attached[i]=null;
            if (secondary[i]) { secondary[i].SetActive(false); Destroy(secondary[i]); }
            secondary[i]=null;
            appliedKeys[i]=null;
        }
        if (!dwarfAnimator || !humanAnimator) return;
        foreach (var weapon in _weapons)
        {
            if (!weapon.Model || !weapon.Parent) continue;
            var model=weapon.Model.transform;
            model.SetParent(weapon.Parent,false);
            model.SetLocalPositionAndRotation(weapon.Position,weapon.Rotation);
            model.localScale=weapon.Scale;
        }
        dwarfBody.SetActive(false);
        Destroy(dwarfBody);
        dwarfAnimator=null;
        humanAnimator.gameObject.SetActive(true);
        if (TryGetComponent<PlayerMovement>(out var movement)) movement.BindAnimator(humanAnimator);
        if (TryGetComponent<PlayerCombat>(out var combat)) combat.BindAnimator(humanAnimator);
        if (TryGetComponent<PlayerHealth>(out var health)) health.BindAnimator(humanAnimator);
        if (TryGetComponent<RemotePlayer>(out var remote)) remote.BindAnimator(humanAnimator);
    }

    internal bool IsMountedVisual(Transform part)
    {
        foreach(var model in attached) if(model && part.IsChildOf(model.transform)) return true;
        foreach(var model in secondary) if(model && part.IsChildOf(model.transform)) return true;
        foreach(var weapon in _weapons)
            if(weapon?.Model && part.IsChildOf(weapon.Model.transform)) return true;
        return false;
    }

    internal Transform WeaponGrip
    {
        get
        {
            if(attached[5] && attached[5].activeInHierarchy) return attached[5].transform;
            foreach(var weapon in _weapons)
                if(weapon.Model && weapon.Model.activeInHierarchy) return weapon.Model.transform;
            return null;
        }
    }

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
        if (selected != null && !selected.activeSelf) selected.SetActive(true);
    }
}
