using UnityEngine;

// The Bear clips animate these two offsets in model space. The Animator blends them
// with the pose during transitions. The gameplay root and hips are never moved.
[RequireComponent(typeof(Animator))]
[DisallowMultipleComponent]
public sealed class IronhidePawContact : MonoBehaviour
{
    public float leftClearance;
    public float rightClearance;
    [SerializeField] private int[] leftPadVertices, rightPadVertices;
    private Pad leftPad, rightPad;
    private Leg left, right;
    private bool evaluated;

    private void BindLegs()
    {
        var animator = GetComponent<Animator>();
        var renderer = GetComponentInChildren<SkinnedMeshRenderer>();
        var mesh = renderer.sharedMesh;
        var bones = renderer.bones;
        var vertices = mesh.vertices;
        var weights = mesh.boneWeights;
        var bind = mesh.bindposes;
        leftPad = new Pad(leftPadVertices, vertices, weights, bind, bones);
        rightPad = new Pad(rightPadVertices, vertices, weights, bind, bones);
        left = new Leg(animator, true);
        right = new Leg(animator, false);
    }

    private void OnAnimatorIK(int layer)
    {
        evaluated = true;
    }

    private void LateUpdate()
    {
        if (!evaluated) return;
        evaluated = false;
        if (left == null) BindLegs();
        Vector3 up = transform.up;
        float scale = transform.TransformVector(Vector3.up).magnitude;
        Place(left, leftPad, up, leftClearance * scale);
        Place(right, rightPad, up, rightClearance * scale);
    }

    private void Place(Leg leg, Pad pad, Vector3 up, float clearance)
    {
        leg.Apply(up, 0f);
        float target = Vector3.Dot(up, transform.position) + clearance;
        for (int i = 0; i < 2; i++)
        {
            float lift = target - pad.Height(up);
            if (Mathf.Abs(lift) < .0002f) break;
            leg.Apply(up, lift);
        }
    }

    // Cache bind-space points once. Only the tiny subset of sole vertices that
    // approached the floor during calibration needs to be skinned at runtime.
    private sealed class Pad
    {
        private readonly BoneWeight[] weights;
        private readonly Vector3[] points;
        private readonly Transform[] bones;
        public Pad(int[] indices, Vector3[] verts, BoneWeight[] skin, Matrix4x4[] bind, Transform[] bones)
        {
            this.bones = bones;
            weights = new BoneWeight[indices.Length];
            points = new Vector3[4 * indices.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                int index = indices[i];
                var w = weights[i] = skin[index];
                var p = verts[index];
                points[4*i] = bind[w.boneIndex0].MultiplyPoint3x4(p);
                points[4*i+1] = bind[w.boneIndex1].MultiplyPoint3x4(p);
                points[4*i+2] = bind[w.boneIndex2].MultiplyPoint3x4(p);
                points[4*i+3] = bind[w.boneIndex3].MultiplyPoint3x4(p);
            }
        }
        public float Height(Vector3 up)
        {
            float lowest = float.PositiveInfinity;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                var p = bones[w.boneIndex0].TransformPoint(points[4*i]) * w.weight0;
                if (w.weight1 > 0) p += bones[w.boneIndex1].TransformPoint(points[4*i+1]) * w.weight1;
                if (w.weight2 > 0) p += bones[w.boneIndex2].TransformPoint(points[4*i+2]) * w.weight2;
                if (w.weight3 > 0) p += bones[w.boneIndex3].TransformPoint(points[4*i+3]) * w.weight3;
                lowest = Mathf.Min(lowest, Vector3.Dot(up,p));
            }
            return lowest;
        }
    }

    public sealed class Leg
    {
        private readonly Transform thigh, shin, foot, toe;

        public Leg(Animator animator, bool left)
        {
            thigh = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            shin = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            toe = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
        }

        public void Apply(Vector3 up, float lift)
        {
            Vector3 aim = (toe.position - foot.position).normalized;
            Vector3 horizontal = Vector3.ProjectOnPlane(aim, up);
            if (horizontal.sqrMagnitude < .0001f) return;
            float pitch = Vector3.Angle(up, aim);
            Quaternion padRotation = Quaternion.AngleAxis(pitch - Mathf.Clamp(pitch, 74f, 99f),
                Vector3.Cross(horizontal, up).normalized) * foot.rotation;

            Vector3 hip = thigh.position, knee = shin.position;
            Vector3 target = foot.position + lift * up, reach = target - hip;
            float upper = Vector3.Distance(hip, knee), lower = Vector3.Distance(knee, foot.position);
            Vector3 axis = reach.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(knee - hip, axis).normalized;
            if (bend.sqrMagnitude < .5f) return;
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upper - lower) + .00001f, upper + lower - .00001f);
            float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
            float across = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Vector3 newKnee = hip + along * axis + across * bend;
            thigh.rotation = Quaternion.FromToRotation(knee - hip, newKnee - hip) * thigh.rotation;
            shin.rotation = Quaternion.FromToRotation(foot.position - shin.position, hip + distance * axis - shin.position) * shin.rotation;
            foot.rotation = padRotation;
        }
    }
}
