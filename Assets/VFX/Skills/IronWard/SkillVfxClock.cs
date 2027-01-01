using UnityEngine;

// Visual time only. Combat events own completion and instance lifetime.
public sealed class SkillVfxClock : MonoBehaviour
{
    static readonly int Age = Shader.PropertyToID("_Age");
    static readonly int Phase = Shader.PropertyToID("_Phase");
    MaterialPropertyBlock properties;
    Renderer[] surfaces;
    double origin;
    float length;

    internal void Begin(float duration, float elapsed)
    {
        length = duration;
        origin = PotionSession.Now - elapsed;
        Sample(elapsed, length);
    }

    void Update() => Sample((float)(PotionSession.Now - origin), length);

    public void Sample(float seconds, float duration)
    {
        surfaces ??= GetComponentsInChildren<Renderer>(true);
        properties ??= new MaterialPropertyBlock();
        foreach (var surface in surfaces)
        {
            surface.GetPropertyBlock(properties);
            properties.SetFloat(Age, Mathf.Max(0, seconds));
            properties.SetFloat(Phase, duration > 0 ? Mathf.Clamp01(seconds / duration) : 1);
            surface.SetPropertyBlock(properties);
        }
    }
}
