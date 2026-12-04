using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Aetheia.EnvironmentArt
{
    [DisallowMultipleComponent]
    public sealed class ValleyAtmosphere : MonoBehaviour
    {
        public enum Weather { Original, Clear, Rain }
        public Weather weather = Weather.Clear;
        [Tooltip("Show weather behind pre-game screens for art review in Play Mode.")]
        public bool previewBeforeLogin;
        [Range(1, 30)] public float transitionSeconds = 7;
        public Vector3 sunlightAngles = new Vector3(32, -78, 0);
        [Range(.3f, 3)] public float clearSun = 1.8f;
        [Range(.1f, 1)] public float rainySun = .48f;
        public Color afternoonLight = new Color(1, .87f, .69f);
        public Color clearHaze = new Color(.66f, .75f, .8f);
        public Color rainHaze = new Color(.46f, .53f, .58f);
        public Vector2 clearVisibility = new Vector2(48, 440);
        public Vector2 rainVisibility = new Vector2(20, 215);
        [Range(0, 1)] public float groundDetail = 1;
        [Range(0, 1400)] public int dropsPerSecond = 780;
        public Material weatherSky, rainMaterial;

        Light sun;
        Camera eye;
        Material originalSky, sky;
        Volume grade;
        VolumeProfile profile;
        ColorAdjustments colors;
        ParticleSystem drops;
        float wetness, nextRoofCheck;
        bool activeLook, sheltered, settingsDirty = true;
        Quaternion oldRotation;
        Color oldSun, oldFog, oldSky, oldEquator, oldGround;
        float oldIntensity, oldShadow, oldStart, oldEnd;
        FogMode oldMode;
        bool oldFogEnabled;
        static readonly int Wet = Shader.PropertyToID("_ValleyWetness");
        static readonly int Detail = Shader.PropertyToID("_ValleySurfaceDetail");

        public void SetRain() => weather = Weather.Rain;
        public void SetClear() => weather = Weather.Clear;

        void LateUpdate()
        {
            bool inWorld = !LoginManager.Instance || !LoginManager.Instance.gameObject.activeInHierarchy;
            if (weather == Weather.Original || (!inWorld && !previewBeforeLogin))
            {
                Restore();
                return;
            }
            if (!activeLook)
            {
                sun = RenderSettings.sun;
                eye = Camera.main;
                if (!sun || !eye) return;
                BeginLook();
            }
            float next = Mathf.MoveTowards(wetness, weather == Weather.Rain ? 1 : 0,
                Time.unscaledDeltaTime / Mathf.Max(1,transitionSeconds));
            bool changed = settingsDirty || next != wetness;
            wetness = next;
            float t = Mathf.SmoothStep(0, 1, wetness);
            if (changed)
            {
                ApplyLighting(t);
                settingsDirty = false;
            }
            if (t > 0 || (drops && drops.isPlaying)) UpdateRain(t);
        }

        void OnValidate() => settingsDirty = true;

        void ApplyLighting(float t)
        {
            sun.transform.rotation = Quaternion.Euler(sunlightAngles);
            sun.color = Color.Lerp(afternoonLight, new Color(.84f,.89f,.96f),t);
            sun.intensity = Mathf.Lerp(clearSun,rainySun,t);
            sun.shadowStrength = Mathf.Lerp(.86f,.42f,t);
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(.66f,.77f,.89f),new Color(.50f,.55f,.61f),t);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(.49f,.52f,.48f),new Color(.36f,.40f,.41f),t);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(.30f,.27f,.21f),new Color(.25f,.25f,.24f),t);
            RenderSettings.fogColor = Color.Lerp(clearHaze,rainHaze,t);
            var visibility = Vector2.Lerp(clearVisibility,rainVisibility,t);
            RenderSettings.fogStartDistance = visibility.x;
            RenderSettings.fogEndDistance = Mathf.Max(visibility.x+1, visibility.y);
            Shader.SetGlobalFloat(Wet,t);
            Shader.SetGlobalFloat(Detail,groundDetail);
            colors.postExposure.value = Mathf.Lerp(.06f,-.03f,t);
            colors.contrast.value = Mathf.Lerp(6,2,t);
            colors.saturation.value = Mathf.Lerp(-3,-12,t);
            if(sky)
            {
                sky.SetFloat("_Overcast",t);
                sky.SetColor("_Horizon",RenderSettings.fogColor);
                sky.SetVector("_SunDirection",-sun.transform.forward);
            }

        }

        void BeginLook()
        {
            oldIntensity=sun.intensity; oldSun=sun.color; oldRotation=sun.transform.rotation;
            oldShadow=sun.shadowStrength; oldFog=RenderSettings.fogColor; oldMode=RenderSettings.fogMode;
            oldStart=RenderSettings.fogStartDistance; oldEnd=RenderSettings.fogEndDistance;
            oldFogEnabled=RenderSettings.fog; oldSky=RenderSettings.ambientSkyColor;
            oldEquator=RenderSettings.ambientEquatorColor; oldGround=RenderSettings.ambientGroundColor;
            originalSky=RenderSettings.skybox;
            if(weatherSky){sky=new Material(weatherSky);RenderSettings.skybox=sky;}
            RenderSettings.fog=true; RenderSettings.fogMode=FogMode.Linear;
            var obj=new GameObject("Valley weather grading");obj.transform.SetParent(transform,false);
            grade=obj.AddComponent<Volume>();grade.isGlobal=true; grade.priority=50;
            profile=ScriptableObject.CreateInstance<VolumeProfile>();grade.sharedProfile=profile;
            colors=profile.Add<ColorAdjustments>();colors.postExposure.overrideState=true;
            colors.contrast.overrideState=true;colors.saturation.overrideState=true;
            activeLook=true; settingsDirty=true;
        }

        void UpdateRain(float amount)
        {
            if (!eye || !rainMaterial) return;
            if (!drops)
            {
                if(amount<=0 || dropsPerSecond==0)return;
                var obj=new GameObject("Camera rain");obj.transform.SetParent(transform,false);obj.SetActive(false);
                drops=obj.AddComponent<ParticleSystem>();
                var main=drops.main;main.playOnAwake=false;main.loop=true;main.startLifetime=1.2f;
                main.startSpeed=0;main.startSize=new ParticleSystem.MinMaxCurve(.014f,.028f);
                main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=1800;
                var shape=drops.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(18,1,18);
                var velocity=drops.velocityOverLifetime;velocity.enabled=true;
                velocity.space=ParticleSystemSimulationSpace.World;velocity.x=1.8f;velocity.y=-16f;velocity.z=.6f;
                var renderer=drops.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode=ParticleSystemRenderMode.Stretch;renderer.velocityScale=.017f;renderer.lengthScale=1;
                renderer.sharedMaterial=rainMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                obj.SetActive(true);
            }
            drops.transform.position=eye.transform.position+Vector3.up*8;
            if(Time.unscaledTime>=nextRoofCheck)
            {
                nextRoofCheck=Time.unscaledTime+.25f;
                sheltered=Physics.Raycast(eye.transform.position,Vector3.up,24,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(sheltered)drops.Clear();
            }
            var emission=drops.emission;
            emission.rateOverTime=sheltered?0:amount*dropsPerSecond;
            if(amount>0 && !drops.isPlaying)drops.Play();
            if(amount==0 && drops.isPlaying)drops.Stop(true,ParticleSystemStopBehavior.StopEmitting);
        }

        void OnDisable() => Restore();
        void Restore()
        {
            if(!activeLook)return;
            activeLook=false;wetness=0;
            if(sun){sun.transform.rotation=oldRotation;sun.color=oldSun;sun.intensity=oldIntensity;sun.shadowStrength=oldShadow;}
            RenderSettings.fog=oldFogEnabled;RenderSettings.fogMode=oldMode;RenderSettings.fogColor=oldFog;
            RenderSettings.fogStartDistance=oldStart;RenderSettings.fogEndDistance=oldEnd;
            RenderSettings.ambientSkyColor=oldSky;RenderSettings.ambientEquatorColor=oldEquator;
            RenderSettings.ambientGroundColor=oldGround;RenderSettings.skybox=originalSky;
            Shader.SetGlobalFloat(Wet,0);Shader.SetGlobalFloat(Detail,0);
            if(drops){drops.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);Destroy(drops.gameObject);drops=null;}
            if(grade){grade.enabled=false;Destroy(grade.gameObject);}
            if(profile){Destroy(colors);Destroy(profile);}
            if(sky)Destroy(sky);
        }
    }
}
