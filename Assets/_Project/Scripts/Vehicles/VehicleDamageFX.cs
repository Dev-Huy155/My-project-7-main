using UnityEngine;
using PoliceChase.Game;

namespace PoliceChase.Vehicles
{
    // Visual/audio only: no impulses, extra damage or changes to the round rules.
    [DisallowMultipleComponent]
    public sealed class VehicleDamageFX : MonoBehaviour
    {
        [Header("V7.8 - Damage effects")]
        [Range(.16f,.9f)] public float smokeThreshold = .50f;
        [Range(.01f,.15f)] public float fireThreshold = .15f;
        [Range(0f,1f)] public float impactVolume = .65f;
        public bool flashLight = true;
        VehicleHealth health;
        GameplayBootstrap game;
        Transform holder;
        ParticleSystem smoke, fire, sparks, burst, blastSmoke;
        Material material;
        Texture2D texture;
        AudioSource audioSource;
        AudioClip hitClip, blastClip;
        Light glow;
        float flashUntil, fireLevel;
        bool initialized, exploded;

        public void Initialize(VehicleHealth target, GameplayBootstrap owner)
        {
            health=target; game=owner;
            if (initialized) { exploded=false; RefreshDamage(); return; }
            initialized=true;
            holder=new GameObject("V78 Damage Effects").transform;
            holder.SetParent(transform,false); holder.gameObject.layer=WorldAtmosphere.EffectLayer;
            var shader=Shader.Find("Sprites/Default");
            if(shader!=null)
            {
                texture=new Texture2D(32,32,TextureFormat.RGBA32,false) {wrapMode=TextureWrapMode.Clamp, name="V78 Soft Particle"};
                var pixels=new Color[32*32];
                for(int y=0;y<32;y++)for(int x=0;x<32;x++)
                {float r=new Vector2((x-15.5f)/15.5f,(y-15.5f)/15.5f).magnitude; float a=Mathf.Clamp01(1-r); pixels[y*32+x]=new Color(1,1,1,a*a);}
                texture.SetPixels(pixels);texture.Apply(); material=new Material(shader){mainTexture=texture,name="V78 Damage Particle"};
            }
            var box=GetComponent<BoxCollider>();
            Vector3 nose=box!=null?box.center+new Vector3(0,box.size.y*.45f,box.size.z*.28f):new Vector3(0,.8f,.9f);
            smoke=Create("Engine smoke",nose,true,36,1.9f,1.7f,.65f,new Color(.35f,.35f,.36f,.8f),new Color(.08f,.08f,.09f,0),120,3f,false);
            fire=Create("Engine fire",nose,true,35,.65f,2.8f,.7f,new Color(1,.87f,.25f,1),new Color(1,.15f,.02f,0),80,.25f,false);
            sparks=Create("Impact sparks",Vector3.zero,false,0,.35f,8f,.22f,new Color(1,.86f,.35f,1),new Color(1,.22f,.03f,0),96,.12f,false);
            burst=Create("Wreck flash",Vector3.up,false,0,.65f,6f,1.5f,new Color(1,.9f,.35f,1),new Color(1,.2f,.02f,0),70,1.8f,true);
            blastSmoke=Create("Wreck smoke",Vector3.up,false,0,2.5f,3.2f,1.3f,new Color(.28f,.28f,.29f,.95f),new Color(.12f,.12f,.13f,0),90,3.2f,true);
            var lightObject=new GameObject("Damage glow");lightObject.layer=WorldAtmosphere.EffectLayer;lightObject.transform.SetParent(holder,false);lightObject.transform.localPosition=nose;
            glow=lightObject.AddComponent<Light>(); glow.type=LightType.Point;glow.color=new Color(1,.35f,.08f);glow.range=7;glow.shadows=LightShadows.None;glow.enabled=false;
            audioSource=holder.gameObject.AddComponent<AudioSource>();audioSource.playOnAwake=false;audioSource.spatialBlend=0;audioSource.dopplerLevel=0;
            hitClip=MakeSound(false);blastClip=MakeSound(true);
            RefreshDamage();
        }
        ParticleSystem Create(string n,Vector3 pos,bool loop,float rate,float lifetime,float speed,float size,Color from,Color to,int max,float endSize,bool unscaled)
        {
            var go=new GameObject(n);go.layer=WorldAtmosphere.EffectLayer;go.transform.SetParent(holder,false);go.transform.localPosition=pos;go.transform.localRotation=Quaternion.Euler(-90,0,0);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.playOnAwake=false;main.loop=loop;main.duration=3f;main.useUnscaledTime=unscaled;main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=max;
            main.startLifetime=new ParticleSystem.MinMaxCurve(lifetime*.65f,lifetime);main.startSpeed=new ParticleSystem.MinMaxCurve(speed*.45f,speed);main.startSize=new ParticleSystem.MinMaxCurve(size*.6f,size); main.startColor=Color.white;
            var emission=ps.emission;emission.rateOverTime=rate;
            var shape=ps.shape;shape.shapeType=loop?ParticleSystemShapeType.Cone:ParticleSystemShapeType.Hemisphere;shape.angle=22;shape.radius=loop ? .24f : .12f;
            var col=ps.colorOverLifetime;col.enabled=true;var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(from,0),new GradientColorKey(to,1)},new[]{new GradientAlphaKey(from.a,0),new GradientAlphaKey(from.a*.8f,.3f),new GradientAlphaKey(to.a,1)});col.color=gradient;
            var sol=ps.sizeOverLifetime;sol.enabled=true;sol.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,endSize));
            var rend=go.GetComponent<ParticleSystemRenderer>();if(material!=null)rend.sharedMaterial=material;rend.renderMode=ParticleSystemRenderMode.Billboard;rend.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }
        void SetLoop(ParticleSystem ps,bool on)
        {if(ps==null)return;if(on&&!ps.isPlaying)ps.Play();else if(!on&&ps.isPlaying)ps.Stop(true,ParticleSystemStopBehavior.StopEmitting);}
        public void RefreshDamage()
        {
            if(!initialized||health==null)return;
            float f=health.Fraction;
            if(health.Current<=0f){Explode();return;}
            bool active=game!=null&&!game.IsEnded;
            SetLoop(smoke,active&&f<smokeThreshold);SetLoop(fire,active&&f<fireThreshold);
            if(smoke!=null){var em=smoke.emission;em.rateOverTime=Mathf.Lerp(12,36,1-Mathf.Clamp01(f/Mathf.Max(.01f,smokeThreshold)));}
            fireLevel=active&&f<fireThreshold?1f:0f;
        }
        public void Impact(Vector3 point,Vector3 normal,float speed,bool shield)
        {
            if(!initialized||exploded||sparks==null)return;
            sparks.transform.position=point+normal*.08f; if(normal.sqrMagnitude>.1f)sparks.transform.rotation=Quaternion.LookRotation(normal);
            var main=sparks.main;main.startColor=shield?new Color(.4f,.75f,1f):Color.white;
            sparks.Emit(Mathf.Clamp(Mathf.RoundToInt(speed*1.5f),8,36));
            if(audioSource!=null&&hitClip!=null){audioSource.pitch=shield?1.4f:Mathf.Lerp(1.15f,.78f,Mathf.Clamp01(speed/25f));audioSource.PlayOneShot(hitClip,impactVolume*Mathf.Clamp01(speed/18f));}
        }
        void Explode()
        {
            if(exploded)return;exploded=true;fireLevel=0;
            SetLoop(smoke,false);SetLoop(fire,false);
            burst.Emit(55);blastSmoke.Emit(65);flashUntil=Time.unscaledTime+.45f;
            if(audioSource!=null&&blastClip!=null){audioSource.pitch=1;audioSource.PlayOneShot(blastClip,impactVolume);}
        }
        void Update()
        {
            if(!initialized||game==null)return;
            if(game.IsEnded&&!exploded){SetLoop(smoke,false);SetLoop(fire,false);fireLevel=0;}
            if(glow!=null){float flash=exploded?Mathf.Clamp01((flashUntil-Time.unscaledTime)/.45f):0;glow.enabled=flashLight&&!game.IsPaused&&(flash>0||fireLevel>0);glow.intensity=flash*5f+fireLevel*(1.5f+.5f*Mathf.Sin(Time.time*18f));}
            if(audioSource!=null && game.IsPaused && audioSource.isPlaying) audioSource.Stop();
        }
        static AudioClip MakeSound(bool explosion)
        {
            const int rate=22050;int count=(int)(rate*(explosion?1.1f:.27f));var data=new float[count];var random=new System.Random(explosion?91:78);float low=0;
            for(int i=0;i<count;i++){float t=i/(float)rate;float white=(float)random.NextDouble()*2-1;low+=(white-low)*(explosion ? .075f : .28f);float env=Mathf.Clamp01(t/.004f)*Mathf.Exp(-t*(explosion?5:17));float tone=Mathf.Sin(2*Mathf.PI*(explosion?57:115)*t)*Mathf.Exp(-t*10);data[i]=Mathf.Clamp((low*1.7f+white*.14f+tone*.55f)*env,-.9f,.9f);}
            var clip=AudioClip.Create(explosion?"V78 Wreck":"V78 Collision",count,1,rate,false);clip.SetData(data,0);return clip;
        }
        void OnDestroy(){if(holder!=null)Destroy(holder.gameObject);if(material!=null)Destroy(material);if(texture!=null)Destroy(texture);if(hitClip!=null)Destroy(hitClip);if(blastClip!=null)Destroy(blastClip);}
    }
}
