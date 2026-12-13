using System.Collections.Generic;
using UnityEngine;

namespace PoliceChase.Vehicles
{
    // Original, stylised low-poly models. No external assets required.
    public static class ExtraVehicleModels
    {
        static readonly Dictionary<Color, Material> palette = new Dictionary<Color, Material>();
        static Material Mat(Color c)
        {
            if (palette.TryGetValue(c, out var m) && m != null) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            m = new Material(shader); m.color = c; m.SetFloat("_Smoothness", .48f); palette[c] = m; return m;
        }
        static GameObject Part(Transform root, string name, PrimitiveType shape, Vector3 p, Vector3 s, Color c, float roll = 0)
        {
            var g = GameObject.CreatePrimitive(shape); g.name = name;
            var collider = g.GetComponent<Collider>();
            if (collider != null) { collider.enabled = false; Object.Destroy(collider); }
            g.transform.SetParent(root, false); g.transform.localPosition = p; g.transform.localScale = s;
            g.transform.localRotation = Quaternion.Euler(0,0,roll); g.GetComponent<Renderer>().sharedMaterial = Mat(c); return g;
        }
        static void Box(Transform t,string n, float x,float y,float z,float w,float h,float l,Color c) => Part(t,n,PrimitiveType.Cube,new Vector3(x,y,z),new Vector3(w,h,l),c);
        public static GameObject Create(int type)
        {
            var g = new GameObject("V6 Vehicle " + type); var t=g.transform;
            Color[] colors = {new Color(.87f,.12f,.14f),new Color(.16f,.40f,.83f),new Color(.18f,.55f,.26f),new Color(.93f,.59f,.13f),new Color(.16f,.18f,.23f),new Color(.85f,.85f,.79f),new Color(.40f,.17f,.69f),new Color(.1f,.72f,.73f)};
            Color body=colors[Mathf.Clamp(type-1,0,7)], dark=new Color(.08f,.10f,.14f), glass=new Color(.15f,.37f,.48f), silver=new Color(.66f,.72f,.77f);
            float length=4.5f, width=1.85f, wheel=.38f, lower=.54f, roof=1.44f, cabinLen=1.85f, cabinZ=-.14f;
            switch(type) {
                case 1: roof=1.08f; cabinLen=1.45f; cabinZ=-.15f; width=2.05f; break; // coupe
                case 2: roof=1.6f; cabinLen=2.0f; break; // sedan
                case 3: roof=2.0f; wheel=.52f; lower=.72f; width=2.05f; cabinLen=2.5f; break; // SUV
                case 4: roof=1.8f; wheel=.45f; lower=.65f; length=5f; cabinLen=1.6f; cabinZ=.58f; break; // pickup
                case 5: roof=1.18f; width=2.0f; cabinLen=1.45f; break; // race
                case 6: roof=2.28f; length=5.1f; width=2.03f; cabinLen=2.85f; cabinZ=-.2f; break; // camper
                case 7: roof=1.08f; width=2.08f; cabinLen=1.5f; break; // hypercar
                case 8: roof=1.52f; length=3.65f; cabinLen=1.8f; break; // compact
            }
            float axle=length*.32f;
            Box(t,"Chassis",0,lower,0,width*.92f,.30f,length*.94f,dark);
            Box(t,"Body",0,lower+.24f,0,width,.42f,length,body);
            Box(t,"Hood",0,lower+.48f,length*.29f,width*.95f,.17f,length*.35f,body);
            float baseY=lower+.40f, cabinH=Mathf.Max(.23f,roof-baseY);
            Box(t,"Cabin",0,baseY+cabinH*.48f,cabinZ,width*.80f,cabinH,cabinLen,glass);
            Box(t,"Roof",0,roof,cabinZ,width*.83f,.12f,cabinLen*.92f,body);
            foreach(float side in new[]{-1f,1f}) {
                foreach(float z in new[]{-axle,axle}) {
                    Part(t,"Tire",PrimitiveType.Cylinder,new Vector3(side*width*.48f,wheel,z),new Vector3(wheel*2,.16f,wheel*2),dark,90);
                    Part(t,"Rim",PrimitiveType.Cylinder,new Vector3(side*(width*.48f+.16f),wheel,z),new Vector3(wheel*1.15f,.025f,wheel*1.15f),silver,90);
                }
                Box(t,"Pillar",side*width*.40f,baseY+cabinH*.5f,cabinZ,width*.045f,cabinH,.095f,body);
                Box(t,"Mirror",side*width*.53f,baseY+.16f,cabinZ+cabinLen*.35f,.20f,.13f,.23f,body);
                Box(t,"Headlamp",side*width*.32f,lower+.26f,length*.503f,width*.22f,.14f,.04f,new Color(1,.95f,.70f));
                Box(t,"Taillamp",side*width*.34f,lower+.26f,-length*.503f,width*.20f,.15f,.04f,new Color(.95f,.07f,.04f));
            }
            Box(t,"Front grille",0,lower+.16f,length*.504f,width*.32f,.17f,.05f,dark);
            if(type==4) { Box(t,"Bed",0,lower+.46f,-length*.29f,width*.85f,.04f,length*.30f,dark); foreach(float s in new[]{-1f,1f}) Box(t,"Bed rail",s*width*.44f,lower+.63f,-length*.30f,.13f,.30f,length*.34f,body); }
            if(type==5 || type==7) { foreach(float s in new[]{-1f,1f}) Box(t,"Wing support",s*.52f,lower+.64f,-length*.39f,.10f,.42f,.18f,dark); Box(t,"Rear wing",0,lower+.88f,-length*.39f,width*.96f,.12f,.47f,dark); }
            if(type==3 || type==6) { foreach(float s in new[]{-1f,1f}) Box(t,"Roof rail",s*width*.31f,roof+.12f,cabinZ,.09f,.13f,cabinLen*.88f,dark); }
            if(type==6) { Box(t,"Camper box",0,1.43f,-.81f,width*.90f,1.35f,2.1f,body); foreach(float s in new[]{-1f,1f}) Box(t,"Camper window",s*width*.46f,1.68f,-.85f,.035f,.48f,1.05f,glass); }
            return g;
        }
    }
}
