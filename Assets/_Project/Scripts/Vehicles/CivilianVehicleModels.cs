using UnityEngine;
using System.Collections.Generic;

namespace PoliceChase.Vehicles
{
    // Original low-poly taxi, bus and delivery truck. +Z forward, bottom Y=0.
    public sealed class CivilianVehicleModels : MonoBehaviour
    {
        readonly List<Material> mats=new List<Material>();
        Material Paint(Color c){var sh=Shader.Find("Universal Render Pipeline/Lit");if(sh==null)sh=Shader.Find("Standard");var m=new Material(sh);m.color=c;mats.Add(m);return m;}
        void Part(string n,Vector3 p,Vector3 size,Material m,bool wheel=false)
        {
            var g=GameObject.CreatePrimitive(wheel?PrimitiveType.Cylinder:PrimitiveType.Cube);g.name=n;g.transform.SetParent(transform,false);g.transform.localPosition=p;g.transform.localScale=size;
            if(wheel)g.transform.localRotation=Quaternion.Euler(0,0,90);g.GetComponent<Renderer>().sharedMaterial=m;var c=g.GetComponent<Collider>();c.enabled=false;Destroy(c);
        }
        void Box(string n,float x,float y,float z,float w,float h,float l,Material m)=>Part(n,new Vector3(x,y,z),new Vector3(w,h,l),m);
        public static CivilianVehicleModels Create(Transform parent,int kind,float width,float length)
        {
            var g=new GameObject(kind==1?"Taxi":kind==2?"City Bus":"Delivery Truck");g.transform.SetParent(parent,false);var v=g.AddComponent<CivilianVehicleModels>();v.Build(kind,width,length);return v;
        }
        void Build(int k,float w,float l)
        {
            var black=Paint(new Color(.07f,.08f,.10f));var glass=Paint(new Color(.16f,.33f,.45f));var white=Paint(new Color(.92f,.94f,.96f));var tail=Paint(new Color(.94f,.09f,.06f));
            var color=Paint(k==1?new Color(.98f,.72f,.06f):k==2?new Color(.08f,.65f,.47f):new Color(.17f,.40f,.72f));
            float wheel=k==1?.35f:.48f;
            Box("Chassis",0,wheel+.17f,0,w*.90f,.35f,l*.94f,black);
            if(k==1){Box("Taxi body",0,.71f,0,w,.63f,l,color);Box("Cabin",0,1.20f,-.10f,w*.82f,.55f,l*.44f,glass);Box("Roof",0,1.49f,-.10f,w*.84f,.11f,l*.42f,color);Box("Taxi roof sign",0,1.64f,0,.74f,.23f,.38f,white);}
            if(k==2){Box("Bus body",0,1.65f,0,w,2.15f,l,color);Box("White roof",0,2.80f,0,w,.16f,l*.99f,white);Box("Front glass",0,2.10f,l*.503f,w*.80f,.90f,.05f,glass);Box("Rear glass",0,2.10f,-l*.503f,w*.80f,.75f,.05f,glass);}
            if(k==3){Box("Cab",0,1.52f,l*.30f,w,1.95f,l*.38f,color);Box("Windscreen",0,2.04f,l*.503f,w*.78f,.68f,.05f,glass);Box("Cargo box",0,1.65f,-l*.19f,w*.99f,2.16f,l*.57f,white);Box("Rear door",0,1.61f,-l*.48f,w*.82f,1.85f,.06f,glass);}
            foreach(float side in new[]{-1f,1f})
            {
                foreach(float z in k==3?new[]{-l*.34f,-l*.17f,l*.34f}:new[]{-l*.34f,l*.34f})
                    Part("Wheel",new Vector3(side*(w*.5f-.10f),wheel,z),new Vector3(wheel*2,.14f,wheel*2),black,true);
                Box("Headlamp",side*w*.32f,.88f,l*.504f,w*.22f,.18f,.04f,white);
                Box("Tail lamp",side*w*.32f,.88f,-l*.504f,w*.22f,.18f,.04f,tail);
                if(k==1){for(int i=0;i<6;i++)Box("Taxi checker",side*w*.505f,.73f,-l*.24f+i*l*.085f,.018f,.14f,l*.085f,i%2==0?black:white);}
                if(k==2){for(int i=0;i<5;i++)Box("Bus window",side*w*.504f,2.10f,-l*.36f+i*l*.18f,.04f,.75f,l*.145f,glass);Box("Bus stripe",side*w*.505f,1.41f,0,.035f,.18f,l*.97f,white);}
                if(k==3)Box("Cab window",side*w*.504f,2.05f,l*.30f,.035f,.62f,l*.24f,glass);
            }
            // Roof label visible from chase camera; default font supports ASCII.
            var label=new GameObject("Roof label");label.transform.SetParent(transform,false);label.transform.localPosition=new Vector3(0,k==1?1.78f:k==2?2.9f:2.77f,k==3?-l*.19f:0);label.transform.localRotation=Quaternion.Euler(90,0,0);
            var text=label.AddComponent<TextMesh>();text.text=k==1?"TAXI":k==2?"BUS":"CARGO";text.fontSize=40;text.characterSize=.09f;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.color=Color.black;
        }
        void OnDestroy(){foreach(var m in mats)if(m!=null)Destroy(m);}
    }
}
