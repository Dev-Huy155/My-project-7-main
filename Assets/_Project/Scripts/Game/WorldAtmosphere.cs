using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using PoliceChase.Vehicles;

namespace PoliceChase.Game
{
    // Scene-local visual effects. Never edits TerrainData, shared materials, navigation or car physics.
    public class WorldAtmosphere : MonoBehaviour
    {
        public const int EffectLayer = 30;
        const float DayLength = 360f;
        enum Weather { Clear, Rain, Snow, Dust, Mist }
        GameplayBootstrap game;
        Light sun; Quaternion sunRotation; Color sunColor; float sunIntensity;
        bool initialized, oldFog, effects = true;
        Color oldFogColor; float oldFogDensity; FogMode oldFogMode;
        Material oldSky, skyCopy, particleMat;
        Texture2D particleTexture;
        float skyExposure, hours = 9f, scanTimer, lampTimer;
        float rainRate, snowRate, dustRate;
        int region = -1;
        Weather weather;
        ParticleSystem rain, snow, dust;
        Transform fxRoot;
        readonly List<Terrain> terrains = new List<Terrain>();
        readonly List<Transform> lamps = new List<Transform>();
        readonly Light[] streetLights = new Light[4];
        readonly Light[] headlights = new Light[2];
        public string Status { get; private set; } = "09:00 · Trời quang";

        void Start()
        {
            game = GetComponent<GameplayBootstrap>();
            if (game == null || game.Player == null) { enabled = false; return; }
            sun = RenderSettings.sun;
            if (sun == null || sun.gameObject.scene != gameObject.scene)
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.type == LightType.Directional && l.enabled && l.gameObject.scene == gameObject.scene) { sun = l; break; }
            if (sun != null) { sunRotation = sun.transform.rotation; sunColor = sun.color; sunIntensity = sun.intensity; }
            oldFog = RenderSettings.fog; oldFogColor = RenderSettings.fogColor;
            oldFogDensity = RenderSettings.fogDensity; oldFogMode = RenderSettings.fogMode;
            oldSky = RenderSettings.skybox;
            initialized = true;
            if (oldSky != null && oldSky.HasProperty("_Exposure"))
            {
                skyCopy = new Material(oldSky); skyExposure = oldSky.GetFloat("_Exposure"); RenderSettings.skybox = skyCopy;
            }
            foreach (var t in Terrain.activeTerrains)
                if (t.gameObject.scene == gameObject.scene) terrains.Add(t);
            foreach (var r in gameObject.scene.GetRootGameObjects())
                if (r.activeInHierarchy && r.name.StartsWith("RegionalWorld_V", System.StringComparison.Ordinal))
                    foreach (var t in r.GetComponentsInChildren<Transform>())
                        if (t.name == "Lamp head") lamps.Add(t);
            fxRoot = new GameObject("V71 Weather FX").transform;
            fxRoot.SetParent(transform, false);
            var shader = Resources.Load<Shader>("Weather/WeatherParticle");
            if (shader != null && shader.isSupported)
            {
                particleTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false) { name = "V71 soft particle", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                var pixels = new Color[1024];
                for (int y=0;y<32;y++) for (int x=0;x<32;x++)
                {
                    float d = new Vector2((x-15.5f)/15.5f,(y-15.5f)/15.5f).magnitude;
                    pixels[y*32+x] = new Color(1,1,1,Mathf.Clamp01(1-d)*Mathf.Clamp01(1-d));
                }
                particleTexture.SetPixels(pixels); particleTexture.Apply(false,true);
                particleMat = new Material(shader); particleMat.SetTexture("_MainTex",particleTexture);
                rain = MakeParticles("Rain", 700, new Color(.72f,.85f,1f,.75f), .14f, .85f, 23f, new Vector3(44,44,2), new Vector3(0,15,0), true);
                snow = MakeParticles("Snow", 600, new Color(1,1,1,.95f), .32f, 4.0f, 3.5f, new Vector3(44,44,3), new Vector3(0,13,0), false);
                dust = MakeParticles("Dust", 180, new Color(.96f,.72f,.40f,.27f), 2.5f, 3f, 4f, new Vector3(40,7,40), new Vector3(0,4,0), false);
            }
            else Debug.LogWarning("[V7.1] Weather shader unavailable; lighting and fog still work.", this);
            for(int i=0;i<streetLights.Length;i++) streetLights[i]=NewLight("Nearby street light",fxRoot,LightType.Point,19f,new Color(1f,.77f,.44f));
            for(int i=0;i<2;i++)
            {
                var l=NewLight("Player headlight",fxRoot,LightType.Spot,32f,new Color(.88f,.94f,1f));
                l.spotAngle=55; l.innerSpotAngle=30; headlights[i]=l;
            }
            ScanRegion(); UpdateEnvironment(0f, true);
        }
        Light NewLight(string label,Transform parent,LightType type,float range,Color color)
        {
            var go=new GameObject(label);go.transform.SetParent(parent,false);
            var l=go.AddComponent<Light>();l.type=type;l.range=range;l.color=color;l.shadows=LightShadows.None;l.enabled=false;l.intensity=0;return l;
        }
        ParticleSystem MakeParticles(string label,int max,Color color,float size,float life,float speed,Vector3 box,Vector3 offset,bool stretched)
        {
            var go=new GameObject(label);go.layer=EffectLayer;go.transform.SetParent(fxRoot,false);go.transform.localPosition=offset;
            go.transform.localRotation=label=="Dust"?Quaternion.LookRotation(new Vector3(1,-.06f,.25f)):Quaternion.Euler(90,0,0);
            var p=go.AddComponent<ParticleSystem>();p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=p.main;main.loop=true;main.playOnAwake=false;main.maxParticles=max;main.startLifetime=new ParticleSystem.MinMaxCurve(life*.75f,life);main.startSpeed=new ParticleSystem.MinMaxCurve(speed*.75f,speed);main.startSize=new ParticleSystem.MinMaxCurve(size*.65f,size*1.3f);main.startColor=color;main.simulationSpace=ParticleSystemSimulationSpace.Local;main.gravityModifier=0;
            var shape=p.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=box;
            // Local +Z points downward for rain/snow, so the wide emitter lies horizontally.
            if(label=="Snow"){var noise=p.noise;noise.enabled=true;noise.strength=.65f;noise.frequency=.35f;noise.scrollSpeed=.3f;noise.octaveCount=1;}
            var emission=p.emission;emission.rateOverTime=0f;
            var renderer=p.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=particleMat;
            renderer.renderMode=stretched?ParticleSystemRenderMode.Stretch:ParticleSystemRenderMode.Billboard;
            if(stretched){renderer.lengthScale=5f;renderer.velocityScale=.12f;}
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            p.Play();return p;
        }
        void ScanRegion()
        {
            var p=game.Player.transform.position;region=-1;
            foreach(var t in terrains)
            {
                if(t==null || !t.isActiveAndEnabled || t.terrainData==null)continue;
                var o=t.GetPosition();var s=t.terrainData.size;
                if(p.x<o.x||p.x>o.x+s.x||p.z<o.z||p.z>o.z+s.z)continue;
                if(t.name=="City_foundation")return;
                for(int i=0;i<CityExpansion.DistrictNames.Length;i++)
                    if(t.name.EndsWith("_"+CityExpansion.DistrictNames[i],System.StringComparison.Ordinal)){region=i;return;}
            }
            var expansion=GetComponent<CityExpansion>();
            if(expansion!=null) for(int i=0;i<CityExpansion.DistrictNames.Length;i++) if(expansion.CurrentDistrict==CityExpansion.DistrictNames[i]){region=i;break;}
        }
        void Update()
        {
            if(!initialized||game==null||game.Player==null||game.IsPaused||game.IsEnded||PoliceChase.UI.SceneLoader.IsLoading)return;
            var kb=Keyboard.current;
            if(kb!=null&&kb.f2Key.wasPressedThisFrame){effects=!effects;game.Toast(effects?"Bật thời tiết vùng":"Tắt hiệu ứng thời tiết");}
            if(kb!=null&&kb.f3Key.wasPressedThisFrame&&GameSession.Mode==GameMode.FreeRoam){hours=Mathf.Repeat(hours+6f,24);game.Toast("Đổi thời gian trong Lái tự do");}
            hours=Mathf.Repeat(hours+Time.deltaTime*24f/DayLength,24f);
            scanTimer-=Time.deltaTime;if(scanTimer<=0){scanTimer=.35f;ScanRegion();}
            UpdateEnvironment(Time.deltaTime,false);
        }
        void UpdateEnvironment(float dt,bool instant)
        {
            float daylight=Mathf.Clamp01(Mathf.Sin((hours-6)*Mathf.PI/12f));
            float night=1-Mathf.SmoothStep(0,1,daylight*3.5f);
            float dusk=Mathf.Clamp01(1-Mathf.Abs(daylight-.19f)/.25f)*(1-night);
            weather=!effects?Weather.Clear:region==3?Weather.Snow:region==7?Weather.Dust:region==4?Weather.Mist:region==6?Weather.Rain:region==1||region==5?Weather.Mist:Weather.Clear;
            float fog=weather==Weather.Rain?.012f:weather==Weather.Snow?.009f:weather==Weather.Dust?.013f:weather==Weather.Mist?.006f:.0023f;
            Color fogDay=weather==Weather.Dust?new Color(.78f,.61f,.39f):weather==Weather.Snow?new Color(.82f,.89f,.96f):weather==Weather.Rain?new Color(.52f,.61f,.68f):new Color(.73f,.82f,.87f);
            float k=instant?1f:1-Mathf.Exp(-dt*1.7f);
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;
            RenderSettings.fogDensity=Mathf.Lerp(RenderSettings.fogDensity,fog,k);
            RenderSettings.fogColor=Color.Lerp(RenderSettings.fogColor,Color.Lerp(fogDay,new Color(.12f,.17f,.25f),night*.85f),k);
            if(sun!=null)
            {
                float cloud=weather==Weather.Rain?.68f:weather==Weather.Snow||weather==Weather.Dust?.8f:1f;
                sun.intensity=Mathf.Lerp(sun.intensity,sunIntensity*Mathf.Lerp(.19f,1f,daylight)*cloud,k);
                sun.color=Color.Lerp(sun.color,Color.Lerp(Color.Lerp(sunColor,new Color(1f,.69f,.43f),dusk),new Color(.48f,.62f,.92f),night),k);
                // Preserve original yaw and avoid horizontal shadows across the whole map.
                sun.transform.rotation=Quaternion.Slerp(sun.transform.rotation,Quaternion.Euler(Mathf.Lerp(25,67,daylight),sunRotation.eulerAngles.y,0),k);
            }
            if(skyCopy!=null)skyCopy.SetFloat("_Exposure",skyExposure*Mathf.Lerp(.24f,1f,daylight));
            rainRate=SetRate(rain,rainRate,weather==Weather.Rain?420:0,k);snowRate=SetRate(snow,snowRate,weather==Weather.Snow?115:0,k);dustRate=SetRate(dust,dustRate,weather==Weather.Dust?36:0,k);
            var player=game.Player.transform;
            if(rain!=null){rain.transform.position=player.position+Vector3.up*15;snow.transform.position=player.position+Vector3.up*13;dust.transform.position=player.position+Vector3.up*4;}
            for(int i=0;i<2;i++)if(headlights[i]!=null)
            {
                var l=headlights[i];l.transform.position=player.position+player.forward*1.9f+player.right*(i==0?-.65f:.65f)+player.up*.35f;
                l.transform.rotation=Quaternion.LookRotation(player.forward-player.up*.13f,player.up);l.enabled=night>.15f;l.intensity=night*2.6f;
            }
            lampTimer-=dt;if(lampTimer<=0||instant){lampTimer=.7f;UpdateStreetLights(player.position,night);}
            int h=Mathf.FloorToInt(hours),m=Mathf.FloorToInt((hours-h)*60);
            string label=weather==Weather.Rain?"Mưa":weather==Weather.Snow?"Tuyết rơi":weather==Weather.Dust?"Bụi cát":weather==Weather.Mist?"Sương mù":"Trời quang";
            Status=$"{h:00}:{m:00} · {label}";
        }
        float SetRate(ParticleSystem p,float old,float target,float k)
        {float rate=Mathf.Lerp(old,target,k);if(rate<.05f)rate=0;if(p!=null){var e=p.emission;e.rateOverTime=rate;}return rate;}
        void UpdateStreetLights(Vector3 p,float night)
        {
            // A small reusable pool, no thousands of real-time lights across the world.
            var used=new HashSet<Transform>();
            for(int i=0;i<streetLights.Length;i++)
            {
                var l=streetLights[i];if(l==null)continue;Transform best=null;float d=65*65;
                if(night>.15f)foreach(var t in lamps){if(t==null||used.Contains(t))continue;float q=(t.position-p).sqrMagnitude;if(q<d){best=t;d=q;}}
                l.enabled=best!=null;if(best!=null){used.Add(best);l.transform.position=best.position+Vector3.down*.22f;l.intensity=night*2.1f;}
            }
        }
        void OnDestroy()
        {
            if(!initialized)return;
            // RenderSettings belongs to the active scene; never restore gameplay fog over a newly loaded menu.
            if(SceneManager.GetActiveScene()==gameObject.scene)
            {
                RenderSettings.fog=oldFog;RenderSettings.fogColor=oldFogColor;RenderSettings.fogDensity=oldFogDensity;RenderSettings.fogMode=oldFogMode;
                if(skyCopy!=null&&RenderSettings.skybox==skyCopy)RenderSettings.skybox=oldSky;
            }
            if(sun!=null){sun.transform.rotation=sunRotation;sun.color=sunColor;sun.intensity=sunIntensity;}
            if(fxRoot!=null){fxRoot.gameObject.SetActive(false);Destroy(fxRoot.gameObject);}
            if(skyCopy!=null)Destroy(skyCopy);if(particleMat!=null)Destroy(particleMat);if(particleTexture!=null)Destroy(particleTexture);
        }
    }
}
