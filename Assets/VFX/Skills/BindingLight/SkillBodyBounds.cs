using UnityEngine;

// Shared initial pose measurement. Never include skill cosmetics in a subsequent fit.
internal static class SkillBodyBounds
{
    // Bake only at initial fit. Animated skin bounds can include an entire clip's excursions.
    internal static Bounds Measure(Transform root,Quaternion frame,Animator rig)
    {
        var equipment=root.GetComponentInChildren<CharacterEquipmentVisual>();
        var worldToFrame=Matrix4x4.TRS(root.position,frame,Vector3.one).inverse;
        Bounds b=default;
        bool found=false;
        Mesh scratch=null;
        var left=Bone(rig,HumanBodyBones.LeftHand);
        var right=Bone(rig,HumanBodyBones.RightHand);
        foreach(var r in root.GetComponentsInChildren<Renderer>())
        {
            if(!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer) ||
                r.GetComponentInParent<Canvas>() || r.GetComponentInParent<TMPro.TMP_Text>() ||
                r.GetComponentInParent<SkillVfxClock>() || r.GetComponentInParent<AdaptiveChains>() || r.GetComponentInParent<RadiantSignal>() ||
                r.GetComponentInParent<FantasyTargetArrow>() || (r.GetComponentInParent<WorldNameplate>() is WorldNameplate plate && plate.transform!=root) ||
                (equipment && equipment.IsMountedVisual(r.transform)) ||
                (left && r.transform.IsChildOf(left)) || (right && r.transform.IsChildOf(right)))continue;
            var box=r.localBounds;
            if(r is SkinnedMeshRenderer skin && skin.sharedMesh)
            {
                if(!scratch)scratch=new Mesh{hideFlags=HideFlags.HideAndDontSave};
                skin.BakeMesh(scratch,false);
                scratch.RecalculateBounds();
                box=scratch.bounds;
            }
            // BakeMesh(false) already returns scaled vertices in renderer axes.
            var m=worldToFrame*(r is SkinnedMeshRenderer sk && sk.sharedMesh
                ? Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one)
                : r.transform.localToWorldMatrix);
            for(int j=0;j<8;j++)
            {
                var p=m.MultiplyPoint3x4(box.center+Vector3.Scale(box.extents,new Vector3((j&1)==0?-1:1,(j&2)==0?-1:1,(j&4)==0?-1:1)));
                if(!found){b=new Bounds(p,Vector3.zero);found=true;}else b.Encapsulate(p);
            }
        }
        if(scratch){if(Application.isPlaying)Object.Destroy(scratch);else Object.DestroyImmediate(scratch);}
        if(found && b.size.y>.1f)return b;
        if(root.TryGetComponent<Collider>(out var collider) && collider.bounds.size.y>.1f)
            return new Bounds(collider.bounds.center-root.position,collider.bounds.size);
        return new Bounds(Vector3.up*.9f,new Vector3(.65f,1.8f,.48f));
    }

    internal static Transform Bone(Animator a,HumanBodyBones bone)=>a && a.avatar && a.avatar.isValid && a.isHuman?a.GetBoneTransform(bone):null;


}