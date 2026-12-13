using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PoliceChase.Game;

namespace PoliceChase.Vehicles
{
    // Visual only: never changes vehicle physics, catalog, shared prefab or terrain.
    public static class CarAppearanceVisualV79
    {
        public static readonly string[] PaintNames={"Gốc","Trắng","Đen","Đỏ","Xanh dương","Vàng","Cam","Xanh lá","Tím","Xanh ngọc"};
        public static readonly Color[] PaintColors={Color.gray,new Color(.93f,.95f,.98f),new Color(.07f,.09f,.12f),new Color(.86f,.06f,.09f),new Color(.035f,.28f,.86f),new Color(.97f,.72f,.06f),new Color(.98f,.30f,.045f),new Color(.10f,.65f,.23f),new Color(.48f,.14f,.76f),new Color(.04f,.72f,.70f)};
        public static readonly string[] RimStyles={"Gốc","5 chấu","10 chấu","Đĩa đặc"};
        public static readonly string[] RimNames={"Bạc","Đen","Vàng","Trắng"};
        public static readonly Color[] RimColors={new Color(.68f,.72f,.78f),new Color(.13f,.15f,.18f),new Color(.82f,.57f,.13f),new Color(.90f,.92f,.95f)};
        public static readonly string[] NeonNames={"Tắt","Xanh dương","Xanh ngọc","Tím","Đỏ","Xanh lá"};
        public static readonly Color[] NeonColors={Color.black,new Color(.08f,.32f,1),new Color(.05f,1,.87f),new Color(.75f,.12f,1),new Color(1,.08f,.12f),new Color(.16f,1,.22f)};
        static readonly Dictionary<int,Material> Materials=new Dictionary<int,Material>();
        static readonly HashSet<string> ProceduralPaint=new HashSet<string>{"Body","Hood","Roof","Pillar","Mirror","Bed rail","Camper box"};

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHook(){SceneManager.sceneLoaded-=Loaded;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
        static void Loaded(Scene scene,LoadSceneMode mode)
        {
            // sceneLoaded runs after Awake (where GameplayBootstrap attaches the selected model).
            foreach(var root in scene.GetRootGameObjects())
            foreach(var game in root.GetComponentsInChildren<GameplayBootstrap>(false))
            {
                if(game.Player==null) continue;
                var player=game.Player.transform;
                var visual=player.Find("Visual");
                if(visual==null) continue;
                var catalog=CarCatalog.Load();
                var car=catalog!=null?catalog.Find(SaveSystem.Data.selectedCar):null;
                if(car!=null && SaveSystem.Owns(car.id))
                    Apply(player,visual.gameObject,car,SaveSystem.GetAppearanceV79(car.id));
                return;
            }
        }

        static Material Mat(int key,Color c,float metallic,float smooth,bool glow=false)
        {
            if(Materials.TryGetValue(key,out var m)&&m!=null) return m;
            var sh=Shader.Find("Universal Render Pipeline/Lit");if(sh==null) sh=Shader.Find("Standard");
            if(sh==null) return null;
            m=new Material(sh){name="V79 appearance "+key,color=c};
            if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",c);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metallic);
            if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smooth);
            if(glow&&m.HasProperty("_EmissionColor")){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",c*2.5f);}
            Materials[key]=m;return m;
        }
        public static void Apply(Transform reference,GameObject model,CarDef car,CarAppearanceV79 a)
        {
            if(reference==null||model==null||car==null||a==null)return;
            int paint=Mathf.Clamp(a.paint,0,PaintColors.Length-1),style=Mathf.Clamp(a.rimStyle,0,RimStyles.Length-1),rim=Mathf.Clamp(a.rimColor,0,RimColors.Length-1),neon=Mathf.Clamp(a.neon,0,NeonColors.Length-1);
            if(paint==0&&style==0&&rim==0&&neon==0)return;
            // Use original local mesh bounds, not world AABBs (which change with car rotation).
            if(!CarModelFitter.TryLocalBounds(reference,model,out var b))return;
            if(paint>0)
            {
                var material=Mat(100+paint,PaintColors[paint],.28f,.68f);
                if(material!=null)
                foreach(var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    var mats=r.sharedMaterials;bool changed=false;
                    for(int i=0;i<mats.Length;i++)
                    {
                        if(mats[i]==null)continue;
                        bool body=car.proceduralModel>0?ProceduralPaint.Contains(r.gameObject.name):mats[i].name.IndexOf("Car_Color",StringComparison.OrdinalIgnoreCase)>=0;
                        if(!body)continue;
                        mats[i]=material;changed=true;
                        // Per-slot override ignores any original paint atlas tint without touching other slots.
                        var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",PaintColors[paint]);block.SetColor("_Color",PaintColors[paint]);block.SetTexture("_BaseMap",Texture2D.whiteTexture);block.SetTexture("_MainTex",Texture2D.whiteTexture);
                        r.SetPropertyBlock(block,i);
                    }
                    if(changed)r.sharedMaterials=mats;
                }
            }
            if(style==0&&rim==0&&neon==0)return;
            var decor=new GameObject("V79 Cosmetic Visuals").transform;decor.SetParent(reference,false);
            if(style!=0||rim!=0)
            {
                var wheels=new List<Bounds>();
                foreach(var t in model.GetComponentsInChildren<Transform>(true))
                {
                    bool wheel=car.proceduralModel>0?t.name=="Tire":t.name.IndexOf("_Wheel_",StringComparison.OrdinalIgnoreCase)>=0;
                    if(!wheel||!CarModelFitter.TryLocalBounds(reference,t.gameObject,out var wb))continue;
                    if(wb.size.y<.15f||wb.size.z<.15f||wb.size.z>b.size.z*.45f||wb.size.x>b.size.x*.55f)continue;
                    if(wheels.Exists(x=>(x.center-wb.center).sqrMagnitude<.04f))continue;
                    wheels.Add(wb);
                }
                var metal=Mat(200+rim,RimColors[rim],.65f,.60f);var dark=Mat(220,new Color(.055f,.06f,.075f),.15f,.25f);
                if(metal!=null&&dark!=null)
                foreach(var w in wheels)
                {
                    float side=w.center.x>=b.center.x?1:-1;
                    float rr=Mathf.Min(w.size.y,w.size.z)*.36f;
                    float x=(side>0?w.max.x:w.min.x)+side*.045f;
                    var p=new Vector3(x,w.center.y,w.center.z);
                    // Rim discs lie on the outer wheel face and never have colliders.
                    Part(decor,"Rim backing",PrimitiveType.Cylinder,p,new Vector3(rr*2,.014f,rr*2),Quaternion.Euler(0,0,90),style==3?metal:dark);
                    if(style!=3)
                    {
                        int n=style==2?10:5;float face=x+side*.021f;
                        for(int i=0;i<n;i++)
                        {
                            float angle=360f*i/n;var rot=Quaternion.AngleAxis(angle,Vector3.right);
                            var pos=new Vector3(face,p.y,p.z)+rot*(Vector3.up*rr*.48f);
                            Part(decor,"Alloy spoke",PrimitiveType.Cube,pos,new Vector3(.025f,rr*.90f,rr*(n==5?.25f:.12f)),rot,metal);
                        }
                        Part(decor,"Center cap",PrimitiveType.Cylinder,new Vector3(face,p.y,p.z),new Vector3(rr*.65f,.017f,rr*.65f),Quaternion.Euler(0,0,90),metal);
                    }
                }
            }
            if(neon>0)
            {
                var c=NeonColors[neon];var m=Mat(300+neon,c,.05f,.4f,true);
                if(m!=null)
                {
                    float y=b.min.y+Mathf.Min(.28f,b.size.y*.20f);
                    foreach(int side in new[]{-1,1})
                        Part(decor,"Neon strip",PrimitiveType.Cube,new Vector3(b.center.x+side*b.size.x*.38f,y,b.center.z),new Vector3(.09f,.06f,b.size.z*.64f),Quaternion.identity,m);
                    var light=new GameObject("Underglow light").AddComponent<Light>();light.transform.SetParent(decor,false);
                    light.transform.localPosition=new Vector3(b.center.x,y+.14f,b.center.z);light.transform.localRotation=Quaternion.Euler(90,0,0);
                    light.type=LightType.Spot;light.color=c;light.range=3.2f;light.spotAngle=150f;light.intensity=3.0f;light.shadows=LightShadows.None;
                }
            }
            // Tie decoration lifetime to model. Player/preview roots remain unchanged.
            decor.SetParent(model.transform,true);
        }
        static void Part(Transform parent,string name,PrimitiveType type,Vector3 p,Vector3 scale,Quaternion rot,Material m)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;
            var col=go.GetComponent<Collider>();if(col!=null){col.enabled=false;UnityEngine.Object.Destroy(col);}
            go.transform.SetParent(parent,false);go.transform.localPosition=p;go.transform.localRotation=rot;go.transform.localScale=scale;
            go.GetComponent<Renderer>().sharedMaterial=m;
        }
    }
}
