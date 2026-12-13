using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PoliceChase.Vehicles
{
    // Runtime-only signals at verified regional crossings. Never changes scene assets.
    public sealed class RegionalTrafficSignals : MonoBehaviour
    {
        static RegionalTrafficSignals current;
        sealed class Junction
        {
            public Vector3 center;
            public float offset;
            public readonly List<Renderer[]> lamps = new List<Renderer[]>();
        }
        readonly List<Junction> junctions = new List<Junction>();
        readonly List<Material> materials = new List<Material>();
        Material dark, pole, red, amber, green, off, stripe;
        int lastSecond = -1;
        public static void Ensure(Scene scene)
        {
            if (scene.name != "ok1" || current != null) return;
            var go = new GameObject("TrafficSignals_V75");
            SceneManager.MoveGameObjectToScene(go, scene);
            current = go.AddComponent<RegionalTrafficSignals>();
        }
        Material Make(Color c, bool glow = false)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader); m.color = c;
            if (glow && m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * 1.8f); }
            materials.Add(m); return m;
        }
        void Start()
        {
            dark=Make(new Color(.07f,.09f,.11f)); pole=Make(new Color(.42f,.47f,.51f));
            red=Make(new Color(1,.04f,.03f),true); amber=Make(new Color(1,.62f,.03f),true);
            green=Make(new Color(.05f,1,.20f),true); off=Make(new Color(.12f,.14f,.14f));stripe=Make(new Color(.95f,.95f,.91f));
            for(int i=0;i<8;i++)
            {
                var mark=GameObject.Find("RegionArrival_"+i); if(mark==null)continue;
                Vector3 c=mark.transform.position+Vector3.forward*35f;
                TryAdd(c);
                // Three urban regions have extra intersections at +/-100 m (V7.0).
                if(i<3) foreach(float x in new[]{-100f,100f}) foreach(float z in new[]{-100f,100f}) TryAdd(c+new Vector3(x,0,z));
            }
            Debug.Log("[V7.5] Verified signal junctions: "+junctions.Count);
            Refresh();
        }
        bool TryAdd(Vector3 c)
        {
            if(!TrafficCar.RoadPoint(c,out c))return false;
            foreach(var j in junctions)if((j.center-c).sqrMagnitude<55f*55f)return false;
            // Require four through arms and actual width, not just a terrain texture.
            foreach(var d in new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right})
                foreach(float dist in new[]{12f,20f,28f})
                    foreach(float side in new[]{-3.5f,0f,3.5f})
                        if(!TrafficCar.RoadPoint(c+d*dist+Vector3.Cross(Vector3.up,d)*side,out _))return false;
            var jn=new Junction{center=c,offset=junctions.Count*5f};
            var bases=new Vector3[4];
            for(int i=0;i<4;i++)
            {
                Vector3 d=i==0?Vector3.forward:i==1?Vector3.back:i==2?Vector3.right:Vector3.left;
                Vector3 right=Vector3.Cross(Vector3.up,d);
                bool found=false;
                // Try several shoulder locations, so a tree on one corner need not cancel the crossing.
                foreach(float lateral in new[]{10.5f,12.0f,14.0f})
                {
                    foreach(float back in new[]{11.5f,14f,17f})
                    {
                        Vector3 pos=c-d*back+right*lateral;
                        if(!Physics.Raycast(pos+Vector3.up*4,Vector3.down,out var hit,9f,~0,QueryTriggerInteraction.Ignore)|| !(hit.collider is TerrainCollider))continue;
                        if(Physics.CheckBox(hit.point+Vector3.up*2.1f,new Vector3(.40f,1.8f,.40f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))continue;
                        bases[i]=hit.point;found=true;break;
                    }
                    if(found)break;
                }
                if(!found)return false;
            }
            for(int i=0;i<4;i++)
            {
                Vector3 d=i==0?Vector3.forward:i==1?Vector3.back:i==2?Vector3.right:Vector3.left;
                var t=new GameObject("Signal approach "+i).transform;t.SetParent(transform,false);t.SetPositionAndRotation(bases[i],Quaternion.LookRotation(d));
                Part(t,"Pole",new Vector3(0,2.25f,0),new Vector3(.22f,4.5f,.22f),pole);
                Part(t,"Housing",new Vector3(0,4.05f,-.15f),new Vector3(.65f,1.65f,.42f),dark);
                var lamps=new Renderer[3];
                for(int k=0;k<3;k++)lamps[k]=Part(t,"Lamp "+k,new Vector3(0,4.55f-k*.50f,-.40f),new Vector3(.44f,.44f,.15f),off).GetComponent<Renderer>();
                jn.lamps.Add(lamps);
                // A visible stop line for the right-hand approach, placed on existing asphalt.
                for(int k=0;k<4;k++)
                {
                    Vector3 q=c-d*12f+Vector3.Cross(Vector3.up,d)*(1.1f+k*1.8f);
                    if(!TrafficCar.RoadPoint(q,out q))continue;
                    var line=Part(transform,"Stop line",q+Vector3.up*.065f,new Vector3(1.82f,.025f,.35f),stripe);
                    line.transform.rotation=Quaternion.LookRotation(d);
                }
            }
            junctions.Add(jn);return true;
        }
        static GameObject Part(Transform parent,string name,Vector3 p,Vector3 size,Material m)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);
            go.transform.localPosition=p;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=m;
            var col=go.GetComponent<Collider>();col.enabled=false;Destroy(col);return go;
        }
        // 12 s green, 3 s amber, 2 s all red in each axis. Amber also stops new arrivals.
        static int State(Junction j,bool northSouth)
        {
            float t=Mathf.Repeat(Time.time+j.offset+(northSouth?0f:17f),34f);
            return t<12f?2:t<15f?1:0;
        }
        void Update(){int second=Mathf.FloorToInt(Time.time);if(second!=lastSecond){lastSecond=second;Refresh();}}
        void Refresh(){foreach(var j in junctions)for(int i=0;i<j.lamps.Count;i++){int state=State(j,i<2);for(int k=0;k<3;k++)j.lamps[i][k].sharedMaterial=k==state?(k==0?red:k==1?amber:green):off;}}
        // Do not stop vehicles already inside the intersection, or vehicles on crossing/parallel roads.
        public static bool Query(Vector3 p, Vector3 heading, float halfLength, float speed, out bool queue)
        {
            queue=false;if(current==null)return false;bool ns=Mathf.Abs(heading.z)>=Mathf.Abs(heading.x);
            foreach(var j in current.junctions)
            {
                Vector3 delta=j.center-p;if(Mathf.Abs(delta.y)>2.5f)continue;delta.y=0;
                if(delta.sqrMagnitude>50f*50f)continue;
                float longitudinal=ns?delta.z*Mathf.Sign(heading.z):delta.x*Mathf.Sign(heading.x);
                float lateral=ns?Mathf.Abs(delta.x):Mathf.Abs(delta.z);
                if(lateral>8.8f||longitudinal<12f+halfLength-.25f||longitudinal>44f||State(j,ns)==2)continue;
                queue=true;
                // Begin braking before the line. A car that entered on green may finish crossing.
                if(longitudinal<=12f+halfLength+Mathf.Max(1.2f,speed*speed/28f+1.2f))return true;
            }
            return false;
        }
        void OnDestroy(){if(current==this)current=null;foreach(var m in materials)if(m!=null)Destroy(m);}
    }
}
