using System;
using System.Collections.Generic;
using UnityEngine;
using PoliceChase.Vehicles;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace PoliceChase.Police
{
    // Scene-local arcade reinforcements. No scene edits or runtime NavMesh bake.
    internal sealed class PoliceSupport
    {
        readonly Transform owner, target;
        readonly List<Material> materials = new List<Material>();
        readonly List<Vector3[]> routes = new List<Vector3[]>();
        readonly List<Block> blocks = new List<Block>();
        readonly AudioSource[] sirens = new AudioSource[2];
        readonly PoliceAI[] nearest = new PoliceAI[2];
        sealed class AirUnit { public GameObject root; public Transform rotor, tailRotor; public Light light; public Vector3 desired; public float nextPlan; }
        readonly List<AirUnit> air = new List<AirUnit>();
        readonly List<Collider> roadSurfaces = new List<Collider>();
        Material blue, white, dark, glass, red, amber, beaconRed, beaconBlue;
        AudioClip sirenClip;
        Vector3 lastKnown;
        float airUntil, nextAir, nextBlock, nextRouteScan, nextAudio;
        bool hasKnown;
        public bool HelicopterActive => air.Count > 0;
        public Transform HelicopterTransform => AirAt(0);
        public int AirCount => air.Count;
        public Transform AirAt(int i) => i >= 0 && i < air.Count && air[i].root != null ? air[i].root.transform : null;
        public Transform BlockAt(int i) => i >= 0 && i < blocks.Count && blocks[i].root != null ? blocks[i].root.transform : null;
        public int ActiveRoadblocks => blocks.Count;
        sealed class Block { public GameObject root; public float until; public Renderer lamp, lamp2; }
        public PoliceSupport(Transform owner, Transform target) { this.owner = owner; this.target = target; }

        public bool Tick(int level, bool groundSeen, IReadOnlyList<PoliceAI> police, float dt)
        {
            if (target == null || owner == null) return false;
            if (dt <= 0f) { foreach (var s in sirens) if (s != null) s.Pause(); return false; }
            UpdateAudio(police, level);
            if (level <= 0) { Clear(); return false; }
            if (groundSeen || !hasKnown) { lastKnown = target.position; hasKnown = true; }
            bool seen = UpdateAir(level, dt);
            if (seen) lastKnown = target.position;
            UpdateBlocks(level);
            return seen;
        }
        void EnsurePalette()
        {
            if (blue != null) return;
            blue = Mat("Support blue", new Color(.035f,.20f,.62f)); white = Mat("Support white", new Color(.94f,.96f,.99f));
            dark = Mat("Support dark", new Color(.10f,.13f,.18f)); glass = Mat("Support glass", new Color(.14f,.37f,.52f));
            red = Mat("Support red", new Color(1f,.12f,.10f)); amber = Mat("Support amber", new Color(1f,.68f,.12f));
            beaconRed=Mat("Roadblock red beacon",new Color(1f,.12f,.09f));beaconBlue=Mat("Roadblock blue beacon",new Color(.12f,.42f,1f));
            foreach(var m in new[]{beaconRed,beaconBlue})if(m.HasProperty("_EmissionColor")){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",m.color*2f);}
        }
        Material Mat(string name, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit"); if (shader == null) shader = Shader.Find("Standard");
            var mat = new Material(shader) { name = name, color = color }; materials.Add(mat); return mat;
        }
        static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material mat, bool solid = false)
        {
            var go = GameObject.CreatePrimitive(type); go.name = name;
            go.transform.SetParent(parent,false); go.transform.localPosition = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!solid) { var c = go.GetComponent<Collider>(); c.enabled = false; Object.Destroy(c); }
            return go;
        }
        void SpawnAir(int index)
        {
            EnsurePalette(); var unit = new AirUnit(); unit.root = new GameObject("Police Helicopter V732 " + (index+1)); unit.root.transform.SetParent(owner,false);
            var t = unit.root.transform; t.position = AirDestination(index, Time.time*.35f); t.localScale = Vector3.one * 1.18f;
            Part(t,"Fuselage",PrimitiveType.Sphere,new Vector3(0,0,0),new Vector3(2.5f,2.1f,5f),white);
            Part(t,"Cockpit",PrimitiveType.Sphere,new Vector3(0,.2f,1.35f),new Vector3(2.2f,1.6f,2.7f),glass);
            Part(t,"Blue trim",PrimitiveType.Sphere,new Vector3(0,-.45f,-.25f),new Vector3(2.52f,1.1f,4.7f),blue);
            Part(t,"Tail boom",PrimitiveType.Cube,new Vector3(0,.15f,-3.3f),new Vector3(.65f,.6f,4.1f),blue);
            Part(t,"Tail fin",PrimitiveType.Cube,new Vector3(0,.7f,-5.1f),new Vector3(.18f,1.45f,1.1f),white);
            Part(t,"Mast",PrimitiveType.Cylinder,new Vector3(0,1.2f,0),new Vector3(.25f,.4f,.25f),dark);
            var rotor = new GameObject("Main rotor").transform; rotor.SetParent(t,false); rotor.localPosition = new Vector3(0,1.65f,0);
            Part(rotor,"Blade A",PrimitiveType.Cube,Vector3.zero,new Vector3(10f,.07f,.30f),dark);
            Part(rotor,"Blade B",PrimitiveType.Cube,Vector3.zero,new Vector3(.30f,.07f,10f),dark);
            var tailRotor = new GameObject("Tail rotor").transform; tailRotor.SetParent(t,false); tailRotor.localPosition=new Vector3(.25f,.7f,-5.1f);
            Part(tailRotor,"Blade A",PrimitiveType.Cube,Vector3.zero,new Vector3(.07f,1.65f,.15f),dark);
            Part(tailRotor,"Blade B",PrimitiveType.Cube,Vector3.zero,new Vector3(.07f,.15f,1.65f),dark);
            for(int side=-1;side<=1;side+=2)
            {
                Part(t,"Skid",PrimitiveType.Cube,new Vector3(side*.95f,-1.35f,0),new Vector3(.13f,.13f,4.1f),dark);
                for(int end=-1;end<=1;end+=2) Part(t,"Skid support",PrimitiveType.Cube,new Vector3(side*.95f,-.93f,end*1.15f),new Vector3(.13f,.85f,.13f),dark);
            }
            var lamp = Part(t,"Searchlight",PrimitiveType.Sphere,new Vector3(0,-.92f,1.4f),new Vector3(.42f,.42f,.42f),amber);
            var searchlight=lamp.AddComponent<Light>();searchlight.type=LightType.Spot;searchlight.range=85f;searchlight.spotAngle=35f;searchlight.intensity=2.4f;searchlight.shadows=LightShadows.None;
            searchlight.color=new Color(1f,.94f,.76f);
            unit.rotor=rotor; unit.tailRotor=tailRotor; unit.light=searchlight;
            unit.desired=t.position;unit.nextPlan=0f;air.Add(unit);
        }
        Vector3 AirDestination(int index, float phase)
        {
            // V7.3.2: restore the original elevated orbit, keeping aircraft separated.
            float angle=phase+index*(2f*Mathf.PI/3f);
            Vector3 forward=new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle));
            Vector3 chosen=lastKnown+forward*24f;
            float nominal=lastKnown.y+42f;
            float best=float.PositiveInfinity; Vector3 result=chosen;
            for(int j=0;j<7;j++)
            {
                Vector3 p=chosen+(j==0?Vector3.zero:Quaternion.AngleAxis((j-1)*60f,Vector3.up)*forward*7f);
                float y=nominal;
                // Multiple roof probes for rotor clearance, including both sides of the model.
                foreach(var offset in new[]{Vector3.zero,Vector3.right*4f,Vector3.left*4f,Vector3.forward*4f,Vector3.back*4f})
                    if(Physics.Raycast(p+offset+Vector3.up*190f,Vector3.down,out var hit,280f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        y=Mathf.Max(y,hit.point.y+13f);
                float score=y-nominal+(j==0?0f:2f);
                for(int other=0;other<air.Count;other++)if(other!=index&&air[other].root!=null)
                {Vector3 diff=air[other].root.transform.position-new Vector3(p.x,y,p.z);if(diff.sqrMagnitude<90f)score+=18f; }
                if(score<best){best=score;result=new Vector3(p.x,y,p.z);}
            }
            return result;
        }
        bool UpdateAir(int level,float dt)
        {
            if(level<5){RemoveAir();return false;}
            if(air.Count>0 && Time.time>=airUntil){RemoveAir();nextAir=Time.time+(level==6?13f:18f);}
            int cap=level==6?3:2;
            if(air.Count==0)
            {
                if(Time.time<nextAir||!hasKnown)return false;
                airUntil=Time.time+(level==6?30f:23f);
            }
            while(air.Count<cap)SpawnAir(air.Count);
            while(air.Count>cap){var u=air[air.Count-1];u.root.SetActive(false);Object.Destroy(u.root);air.RemoveAt(air.Count-1);}
            bool anySeen=false;
            for(int i=0;i<air.Count;i++)
            {
                var u=air[i];var t=u.root.transform;
                if(Time.time>=u.nextPlan){u.desired=AirDestination(i,Time.time*.35f);u.nextPlan=Time.time+.18f;}
                Vector3 desired=u.desired;
                // Climb immediately over roofs, descend smoothly. Flight model has no collider.
                Vector3 pos=Vector3.MoveTowards(t.position,desired,(level==6?42f:34f)*dt);
                if(desired.y>pos.y)pos.y=Mathf.MoveTowards(pos.y,desired.y,55f*dt);
                t.position=pos;
                Vector3 facing=Vector3.ProjectOnPlane(lastKnown-t.position,Vector3.up);
                if(facing.sqrMagnitude>.1f)t.rotation=Quaternion.Slerp(t.rotation,Quaternion.LookRotation(facing),Mathf.Clamp01(dt*4f));
                u.rotor.Rotate(0,1000f*dt,0,Space.Self);u.tailRotor.Rotate(1300f*dt,0,0,Space.Self);
                Vector3 eye=t.position+Vector3.down*1.5f,d=target.position+Vector3.up*.7f-eye;
                bool see=d.sqrMagnitude<100f*100f;
                if(see&&Physics.Raycast(eye,d.normalized,out var h,d.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))see=h.transform==target||h.transform.IsChildOf(target);
                if(u.light!=null){u.light.transform.rotation=Quaternion.LookRotation(lastKnown+Vector3.up*.5f-u.light.transform.position);u.light.enabled=see&&i<2;}
                anySeen|=see;
            }
            return anySeen;
        }
        void RemoveAir()
        {
            foreach(var u in air)if(u.root!=null){u.root.SetActive(false);Object.Destroy(u.root);}air.Clear();
        }
        void ScanRoutes()
        {
            routes.Clear();roadSurfaces.Clear();
            foreach(var c in Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
                if(c.enabled&&c.name.StartsWith("ConnectedRoads",StringComparison.Ordinal))roadSurfaces.Add(c);
            foreach(var traffic in Object.FindObjectsByType<TrafficCar>(FindObjectsSortMode.None))
            {
                var route=traffic.laneRoute;if(route==null||route.Length<4)continue;
                bool duplicate=false;foreach(var r in routes)if(r.Length==route.Length&&(r[0]-route[0]).sqrMagnitude<.25f){duplicate=true;break;}
                if(!duplicate)routes.Add(route);
            }
            nextRouteScan=Time.time+10f;
        }
        void UpdateBlocks(int level)
        {
            int cap=level>=6?3:level>=5?2:level>=4?1:0;
            for(int i=blocks.Count-1;i>=0;i--)
            {
                var b=blocks[i];
                if(b.root==null||cap==0||Time.time>=b.until||(b.root.transform.position-target.position).sqrMagnitude>350f*350f||i>=cap){RemoveBlock(i);continue;}
                bool blink=Mathf.Repeat(Time.time*3f,1f)<.5f;
                if(b.lamp!=null)b.lamp.enabled=blink;if(b.lamp2!=null)b.lamp2.enabled=!blink;
            }
            if(cap==0||blocks.Count>=cap||Time.time<nextBlock)return;
            nextBlock=Time.time+3f;
            if(Time.time>=nextRouteScan)ScanRoutes();
            if(roadSurfaces.Count==0)return;
            Vector3 forward=Vector3.ProjectOnPlane(target.forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
            Vector3 bestPoint=Vector3.zero,bestDir=Vector3.forward;float best=float.PositiveInfinity;
            // Prefer deterministic points in front of the player instead of random distant waypoints.
            foreach(var route in routes)
                for(int i=0;i<route.Length;i++)
                {
                    Vector3 p=route[i];Vector3 dir=Vector3.ProjectOnPlane(route[(i+1)%route.Length]-p,Vector3.up).normalized;
                    Vector3 prev=Vector3.ProjectOnPlane(p-route[(i+route.Length-1)%route.Length],Vector3.up).normalized;
                    if(dir.sqrMagnitude<.5f||Vector3.Angle(dir,prev)>12f)continue;
                    ConsiderBlock(p,dir,forward,ref best,ref bestPoint,ref bestDir);
                }
            // Also scan local generated road mesh: works when highway traffic routes were not spawned.
            // Restrict to actual road surfaces and clear straight corridors, never grass or city props.
            for(int distance=28;distance<=110;distance+=12)
                for(int angle=-75;angle<=75;angle+=25)
                {
                    Vector3 p=target.position+Quaternion.AngleAxis(angle,Vector3.up)*forward*distance;
                    ConsiderBlock(p,Vector3.forward,forward,ref best,ref bestPoint,ref bestDir);
                    ConsiderBlock(p,Vector3.right,forward,ref best,ref bestPoint,ref bestDir);
                }
            if(best<float.PositiveInfinity)SpawnBlock(bestPoint,Quaternion.LookRotation(bestDir),level);
        }
        bool RoadHit(Vector3 p,out RaycastHit hit)
        {
            hit=default;
            foreach(var c in roadSurfaces)
                if(c!=null&&c.Raycast(new Ray(p+Vector3.up*18f,Vector3.down),out hit,36f)&&hit.normal.y>.89f)return true;
            return false;
        }
        void ConsiderBlock(Vector3 p,Vector3 dir,Vector3 forward,ref float best,ref Vector3 bestPoint,ref Vector3 bestDir)
        {
            Vector3 delta=Vector3.ProjectOnPlane(p-target.position,Vector3.up);float distance=delta.magnitude;
            if(distance<28||distance>230||Vector3.Dot(forward,delta.normalized)<-.15f)return;
            if(Vector3.Dot(dir,forward)<0)dir=-dir;
            float score=Mathf.Abs(distance-60)+(1-Vector3.Dot(forward,delta.normalized))*55;
            if(score>=best)return;
            foreach(var b in blocks)if(b.root!=null&&(b.root.transform.position-p).sqrMagnitude<40f*40f)return;
            if(!RoadHit(p,out var h))return;
            p=h.point;var rot=Quaternion.LookRotation(dir);Vector3 side=rot*Vector3.right;
            // A 4.8 m barrier with a verified 3.2 m bypass corridor on either side.
            foreach(float z in new[]{-5f,0f,5f})foreach(float x in new[]{-2.55f,0f,2.55f})
                if(!RoadHit(p+side*x+dir*z,out var q)||Mathf.Abs(q.point.y-p.y)>.65f)return;
            bool bypass=false;
            foreach(int sign in new[]{-1,1})
            {
                bool clear=true;
                foreach(float x in new[]{2.9f,5.9f})foreach(float z in new[]{-5f,0f,5f})
                    if(!RoadHit(p+side*x*sign+dir*z,out var bypassHit)||Mathf.Abs(bypassHit.point.y-p.y)>.65f)clear=false;
                if(clear&&!Physics.CheckBox(p+side*4.4f*sign+Vector3.up*1.3f,new Vector3(1.45f,.9f,4f),rot,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))bypass=true;
            }
            if(!bypass||Physics.CheckBox(p+Vector3.up*.8f,new Vector3(2.5f,.55f,.8f),rot,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return;
            best=score;bestPoint=p;bestDir=dir;
        }
        void SpawnBlock(Vector3 position,Quaternion rotation,int level)
        {
            EnsurePalette();var go=new GameObject("Police Roadblock V731");go.transform.SetParent(owner,false);go.transform.SetPositionAndRotation(position,rotation);
            var t=go.transform;
            Part(t,"Barrier",PrimitiveType.Cube,new Vector3(0,.52f,0),new Vector3(4.8f,1.04f,.8f),white,true);
            foreach(int side in new[]{-1,1})
            {
                Part(t,"End stand",PrimitiveType.Cube,new Vector3(side*2.12f,.68f,0),new Vector3(.48f,1.36f,.9f),blue,true);
                for(int i=-3;i<=3;i++)
                    Part(t,"Reflective stripe",PrimitiveType.Cube,new Vector3(i*.61f,.53f,side*.411f),new Vector3(.32f,.83f,.035f),i%2==0?red:blue);
            }
            var l=Part(t,"Red beacon",PrimitiveType.Sphere,new Vector3(-2.12f,1.55f,0),new Vector3(.55f,.38f,.55f),beaconRed).GetComponent<Renderer>();
            var r=Part(t,"Blue beacon",PrimitiveType.Sphere,new Vector3(2.12f,1.55f,0),new Vector3(.55f,.38f,.55f),beaconBlue).GetComponent<Renderer>();
            blocks.Add(new Block{root=go,until=Time.time+(level==6?38f:30f),lamp=l,lamp2=r});
        }
        void RemoveBlock(int i)
        {var b=blocks[i];if(b.root!=null){b.root.SetActive(false);Object.Destroy(b.root);}blocks.RemoveAt(i);}
        void UpdateAudio(IReadOnlyList<PoliceAI> police,int level)
        {
            if(level==0 || AudioListener.volume<=.001f){foreach(var s in sirens)if(s!=null)s.Stop();return;}
            if(Time.time>=nextAudio)
            {
                nextAudio=Time.time+.25f;nearest[0]=nearest[1]=null;float a=120f*120f,b=a;
                foreach(var unit in police)
                {if(unit==null||!unit.isActiveAndEnabled||unit.state!=PoliceAI.State.Chase)continue;float dist=(unit.transform.position-target.position).sqrMagnitude;if(dist<a){b=a;nearest[1]=nearest[0];a=dist;nearest[0]=unit;}else if(dist<b){b=dist;nearest[1]=unit;}}
            }
            for(int i=0;i<sirens.Length;i++)
            {
                if(nearest[i]==null || !nearest[i].isActiveAndEnabled || nearest[i].state!=PoliceAI.State.Chase){if(sirens[i]!=null)sirens[i].Stop();continue;}
                if(sirens[i]==null)
                {
                    if(sirenClip==null)sirenClip=CreateSiren();var go=new GameObject("Spatial siren "+i);go.transform.SetParent(owner,false);var s=go.AddComponent<AudioSource>();s.clip=sirenClip;s.loop=true;s.playOnAwake=false;s.spatialBlend=1f;s.minDistance=8f;s.maxDistance=120f;s.rolloffMode=AudioRolloffMode.Linear;s.dopplerLevel=.15f;s.volume=i==0?.28f:.16f;sirens[i]=s;
                }
                var src=sirens[i];src.transform.position=nearest[i].transform.position+Vector3.up;src.UnPause();if(!src.isPlaying)src.Play();
            }
        }
        static AudioClip CreateSiren()
        {
            const int rate=22050,n=rate*2;var data=new float[n];double phase=0;
            for(int i=0;i<n;i++){double t=i/(double)n,frequency=650+350*(.5-.5*Math.Cos(2*Math.PI*t));phase+=2*Math.PI*frequency/rate;data[i]=(float)(.56*Math.Sin(phase)+.13*Math.Sin(phase*2));}
            var clip=AudioClip.Create("V73 arcade siren",n,1,rate,false);clip.SetData(data,0);return clip;
        }
        public void Clear()
        {
            RemoveAir();while(blocks.Count>0)RemoveBlock(blocks.Count-1);foreach(var s in sirens)if(s!=null)s.Stop();
            nearest[0]=nearest[1]=null;hasKnown=false;nextAudio=0;nextAir=0;nextBlock=0;
        }
        public void Dispose()
        {Clear();foreach(var s in sirens)if(s!=null){s.Stop();Object.Destroy(s.gameObject);}if(sirenClip!=null)Object.Destroy(sirenClip);foreach(var m in materials)if(m!=null)Object.Destroy(m);}
    }
}
