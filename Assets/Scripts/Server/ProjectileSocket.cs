using UnityEngine;
using Aetheria.Weapons;

// Optional socket for cast, muzzle and contact prefabs. Forward is local +Z.
public sealed class ProjectileSocket : MonoBehaviour
{
    internal static Quaternion Facing(Vector3 d) => d.sqrMagnitude<1e-7f ? Quaternion.identity :
        Quaternion.LookRotation(d,Mathf.Abs(d.normalized.y)>.99f ? Vector3.forward : Vector3.up);

    internal static float Height(Transform target)
    {
        var capsule=target.GetComponent<CapsuleCollider>();
        return capsule ? Mathf.Clamp(capsule.center.y*target.lossyScale.y,.35f,3f) : 1f;
    }
    static Transform Mount(Transform actor,out float reach)
    {
        var bow=actor.GetComponentInChildren<AetheriaBowStringDriver>();
        if(bow && bow.DrawControl) { reach=.78f;return bow.DrawControl; }
        var gear=actor.GetComponentInChildren<CharacterEquipmentVisual>();
        if(gear && gear.WeaponGrip is Transform grip)
        { reach=.42f;return grip; }
        reach=.65f;
        return null;
    }
    static Vector3 Tip(Transform actor,Vector3 direction,Transform mount,float reach)
    {
        var axis=direction.sqrMagnitude>.001f?direction.normalized:actor.forward;
        var origin=mount ? mount.position : actor.position+Vector3.up*1.23f+actor.right*.19f;
        return origin+axis*reach;
    }
    internal static Vector3 Origin(Transform actor,Vector3 direction)
    {
        var mount=Mount(actor,out float reach);
        return Tip(actor,direction,mount,reach);
    }
    Transform owner, target, socket;
    float length;
    void LateUpdate()
    {
        if(!owner) return;
        var dir=target ? target.position-owner.position : owner.forward;
        transform.SetPositionAndRotation(Tip(owner,dir,socket,length),Facing(dir));
    }
    internal void Place(Transform anchor,Transform other,bool impact,bool channel)
    {
        if(channel)
        {
            owner=anchor;
            target=other;
            socket=Mount(owner,out length);
            LateUpdate();
            return;
        }
        enabled=false;
        var dir=other ? other.position-anchor.position : anchor.forward;
        if(impact) dir=-dir;
        transform.SetPositionAndRotation(impact ? anchor.position+Vector3.up*Height(anchor)-dir.normalized*.29f :
            Origin(anchor,dir),Facing(dir));
    }
}
