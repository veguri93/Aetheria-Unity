using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Owns only the visual FBX and its off-screen stage. No Player prefab or gameplay components.
public sealed class CharacterSelectionPreview : MonoBehaviour, IDragHandler
{
    private const int StageLayer = 30; // Reserved for the off-world portrait stage.
    private RawImage portrait;
    private TMP_Text notice;
    private GameObject humanMale;
    [Serializable]
    public sealed class Variant
    {
        public string race, gender;
        public int classId = -1; // -1 applies to every class of this race and gender.
        public GameObject visualPrefab;
    }

    private Variant[] variants;
    private GameObject shownPrefab;
    private Scene stageScene;
    private GameObject stage;
    private Transform pivot;
    private Camera portraitCamera;
    private GameObject model;
    private RenderTexture target;
    private float radius, halfHeight, yaw, desiredYaw;


    internal void Initialize(TMP_Text message, Variant[] models)
    {
        humanMale = Resources.Load<GameObject>("Prelude/HumanMalePortrait");
        variants = models;
        notice = message;
        portrait = gameObject.AddComponent<RawImage>();
        portrait.enabled = false;
    }

    private GameObject Resolve(string race, string gender, int classId)
    {
        GameObject fallback = Matches(race, "Human") && Matches(gender, "Male") ? humanMale : null;
        if (CharacterEquipmentVisual.IsMaleDwarf(race, gender)) fallback = CharacterEquipmentVisual.MaleDwarfPrefab;
        if (variants != null)
            foreach (var entry in variants)
            {
                if (entry == null || !entry.visualPrefab || !Matches(race, entry.race) || !Matches(gender, entry.gender)) continue;
                if (entry.classId == classId) return entry.visualPrefab;
                if (entry.classId == -1) fallback = entry.visualPrefab;
            }
        return fallback;
    }

    internal void Show(string race, string gender, int classId)
    {
        var prefab = Resolve(race, gender, classId);
        if (model && shownPrefab == prefab) return;
        ClearModel();
        if (!prefab)
        {
            notice.text = $"Preview unavailable for {race} {gender}.";
            return;
        }

        if (!stage) CreateStage();
        shownPrefab = prefab;
        yaw = desiredYaw = -12f;
        pivot.localRotation = Quaternion.identity;
        pivot.localScale = Vector3.one;
        model = Instantiate(prefab, pivot, false);
        foreach (var node in model.GetComponentsInChildren<Transform>(true))
            node.gameObject.layer = StageLayer;
        var animator = model.GetComponentInChildren<Animator>();
        if (animator && animator.runtimeAnimatorController)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Update(0);
        }

        if (!TryMeasure(out var bounds) || bounds.size.y < .001f)
        {
            ClearModel();
            notice.text = "Character preview unavailable.";
            return;
        }
        // Normalize the posed mesh around its visual center, including off-center FBX origins.
        float scale = 2f / bounds.size.y;
        model.transform.localPosition -= bounds.center;
        pivot.localScale = Vector3.one * scale;
        halfHeight = bounds.extents.y * scale;
        radius = new Vector2(bounds.extents.x, bounds.extents.z).magnitude * scale;
        pivot.localRotation = Quaternion.Euler(0, yaw, 0);
        notice.text = "";
        UpdateTarget();
        portrait.enabled = true;
        portraitCamera.enabled = target != null;
    }

    private static bool Matches(string value, string expected) =>
        string.Equals(value?.Trim(), expected, StringComparison.OrdinalIgnoreCase);

    internal void Hide()
    {
        ClearModel();
        notice.text = "";
    }

    private void CreateStage()
    {
        stageScene = SceneManager.CreateScene("Character portrait " + Guid.NewGuid().ToString("N"));
        stage = new GameObject("Portrait stage");
        SceneManager.MoveGameObjectToScene(stage, stageScene);
        // Runtime additive scenes share a renderer. Keep this small isolated set outside
        // the gameplay camera's far plane; local spotlights cannot reach the playable map.
        stage.transform.position = new Vector3(0, -8192, 0);
        pivot = StageChild("Turntable");
        portraitCamera = StageChild("Portrait camera").gameObject.AddComponent<Camera>();
        portraitCamera.enabled = false;
        portraitCamera.cullingMask = 1 << StageLayer;
        portraitCamera.clearFlags = CameraClearFlags.SolidColor;
        portraitCamera.backgroundColor = Color.clear;
        portraitCamera.allowHDR = false;
        portraitCamera.allowMSAA = false;
        portraitCamera.useOcclusionCulling = false;
        portraitCamera.fieldOfView = 26;
        portraitCamera.nearClipPlane = .05f;
        portraitCamera.transform.localRotation = Quaternion.Euler(0, 180, 0);
        var data = portraitCamera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;
        data.requiresColorTexture = false;
        data.requiresDepthTexture = false;
        data.volumeLayerMask = 0;
        AddLight("Torch key", new Vector3(2.1f, 2.6f, 3), new Color(1, .79f, .60f), 13, true);
        AddLight("Sky fill", new Vector3(-2, .8f, 2), new Color(.65f, .80f, 1), 6, false);
        AddLight("Edge light", new Vector3(-1, 2, -2), new Color(.73f, .84f, 1), 7, false);
    }

    private Transform StageChild(string objectName)
    {
        var child = new GameObject(objectName).transform;
        child.SetParent(stage.transform, false);
        return child;
    }

    private void AddLight(string lightName, Vector3 position, Color color, float intensity, bool shadows)
    {
        var light = StageChild(lightName).gameObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.transform.localPosition = position;
        light.transform.localRotation = Quaternion.LookRotation(-position);
        light.color = color;
        light.intensity = intensity;
        light.range = 9;
        light.spotAngle = 75;
        light.innerSpotAngle = 55;
        light.cullingMask = 1 << StageLayer;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
    }

    private bool TryMeasure(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        var baked = new Mesh();
        try
        {
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                Bounds local = renderer.localBounds;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                {
                    skin.BakeMesh(baked);
                    baked.RecalculateBounds();
                    local = baked.bounds;
                }
                var matrix = pivot.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var point = matrix.MultiplyPoint3x4(new Vector3(
                        (i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z));
                    if (!found) bounds = new Bounds(point, Vector3.zero);
                    else bounds.Encapsulate(point);
                    found = true;
                }
            }
        }
        finally { Destroy(baked); }
        return found;
    }

    private void LateUpdate()
    {
        if (!model) return;
        UpdateTarget();
        yaw = Mathf.LerpAngle(yaw, desiredYaw, 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime));
        pivot.localRotation = Quaternion.Euler(0, yaw, 0);
    }

    private void UpdateTarget()
    {
        var size = portrait.rectTransform.rect.size * portrait.canvas.scaleFactor;
        if (size.x < 1 || size.y < 1) return;
        float factor = Mathf.Min(1, 1200f / Mathf.Max(size.x, size.y));
        int width = Mathf.Max(1, Mathf.RoundToInt(size.x * factor));
        int height = Mathf.Max(1, Mathf.RoundToInt(size.y * factor));
        if (target && target.width == width && target.height == height && portraitCamera.targetTexture == target) return;
        ReleaseTarget();
        target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
        {
            name = "Character portrait RGBA", filterMode = FilterMode.Bilinear
        };
        target.Create();
        portrait.texture = portraitCamera.targetTexture = target;
        portraitCamera.enabled = true;
        float aspect = (float)width / height;
        portraitCamera.aspect = aspect;
        float tangent = Mathf.Tan(portraitCamera.fieldOfView * .5f * Mathf.Deg2Rad);
        float distance = radius + 1.10f * Mathf.Max(halfHeight, radius / aspect) / tangent;
        portraitCamera.transform.localPosition = Vector3.forward * distance;
        portraitCamera.farClipPlane = distance + radius + 2;
    }

    public void OnDrag(PointerEventData pointer)
    {
        if (model && pointer.button == PointerEventData.InputButton.Left)
            desiredYaw -= pointer.delta.x * 260f / Mathf.Max(1, portrait.rectTransform.rect.width * portrait.canvas.scaleFactor);
    }

    private void ReleaseTarget()
    {
        if (!target) return;
        portraitCamera.targetTexture = null;
        portrait.texture = null;
        target.Release();
        Destroy(target);
        target = null;
    }

    private void ClearModel()
    {
        if (portraitCamera) portraitCamera.enabled = false;
        if (portrait) portrait.enabled = false;
        ReleaseTarget();
        if (model) { model.SetActive(false); Destroy(model); }
        model = null;
    }

    private void OnDisable()
    {
        ClearModel();
        if (stage) stage.SetActive(false);
        if (stageScene.IsValid() && stageScene.isLoaded && SceneManager.sceneCount > 1)
            SceneManager.UnloadSceneAsync(stageScene);
        stage = null;
    }
}
