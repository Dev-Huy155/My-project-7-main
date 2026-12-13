using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace PoliceChase.Vehicles
{
    /// <summary>
    /// Cài đặt chung cho xe giao thông (tuỳ chọn – không có thì dùng giá trị mặc định).
    /// Tạo tự động bởi menu Tools > Police Chase > Giao thông.
    /// </summary>
    public class TrafficManager : MonoBehaviour
    {
        public static TrafficManager Instance { get; private set; }

        [Header("Tốc độ (m/s – 10 m/s = 36 km/h)")]
        public float minSpeed = 8f;
        public float maxSpeed = 13f;

        [Header("Vùng chạy")]
        [Tooltip("Để trống = tự lấy theo NavMesh đã bake. Muốn giới hạn: tạo 1 object có BoxCollider (Is Trigger) bao thành phố và kéo vào đây.")]
        public BoxCollider trafficArea;
        [Tooltip("Xe vào sát mép bản đồ trong khoảng này (mét) thì biến mất và chạy lại từ đầu")]
        public float edgeMargin = 25f;
        [Tooltip("Xe phải chạy ít nhất từng này mét rồi mới được biến mất (tránh xe đỗ sẵn gần mép biến mất ngay)")]
        public float minTravelBeforeRespawn = 40f;

        [Header("Khác")]
        [Tooltip("Tên Agent Type trong Navigation (đã dùng để bake NavMesh)")]
        public string agentTypeName = "Car";
        [Tooltip("Không cho xe xuất hiện lại ngay trước mặt camera")]
        public bool hideRespawnFromCamera = true;
        [Tooltip("Hiện khung vùng chạy trong Scene view")]
        public bool drawArea = true;

        Bounds? navBounds;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Vùng chạy (theo BoxCollider hoặc theo NavMesh).</summary>
        public static Bounds Area
        {
            get
            {
                var m = Instance;
                if (m != null && m.trafficArea != null) return m.trafficArea.bounds;
                if (m != null && m.navBounds.HasValue) return m.navBounds.Value;
                var b = ComputeNavBounds();
                if (m != null) m.navBounds = b;
                else cachedStatic = b;
                return b;
            }
        }
        static Bounds? cachedStatic;

        static Bounds ComputeNavBounds()
        {
            if (cachedStatic.HasValue) return cachedStatic.Value;
            var tri = NavMesh.CalculateTriangulation();
            if (tri.vertices == null || tri.vertices.Length == 0) return new Bounds(Vector3.zero, Vector3.one * 2000f);
            var b = new Bounds(tri.vertices[0], Vector3.zero);
            foreach (var v in tri.vertices) b.Encapsulate(v);
            return b;
        }

        public static float MinSpeed => Instance != null ? Instance.minSpeed : 8f;
        public static float MaxSpeed => Instance != null ? Instance.maxSpeed : 13f;
        public static float EdgeMargin => Instance != null ? Instance.edgeMargin : 25f;
        public static float MinTravel => Instance != null ? Instance.minTravelBeforeRespawn : 40f;
        public static string AgentTypeName => Instance != null ? Instance.agentTypeName : "Car";
        public static bool HideFromCamera => Instance == null || Instance.hideRespawnFromCamera;

        void OnDrawGizmosSelected()
        {
            if (!drawArea) return;
            var b = trafficArea != null ? trafficArea.bounds : (Application.isPlaying ? Area : new Bounds());
            if (b.size == Vector3.zero) return;
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.8f);
            Gizmos.DrawWireCube(b.center, b.size);
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.8f);
            Gizmos.DrawWireCube(b.center, new Vector3(Mathf.Max(0f, b.size.x - edgeMargin * 2f), b.size.y, Mathf.Max(0f, b.size.z - edgeMargin * 2f)));
        }
    }

    /// <summary>Traffic V6.9: follow actual road colliders, never choose random NavMesh destinations.</summary>
    [DisallowMultipleComponent]
    public class TrafficCar : MonoBehaviour
    {
        public bool reverseModel = false;
        public float brakeDistance = 9f;
        const int MaxMoving = 64; // fewer cars competing for original city junctions
        const int MaxHighway = 28;
        static int cityVarietyIndex, highwayVarietyIndex;
        bool largeVehicle;
        // Authored lane loop from the V6.9 editor builder. Empty = original city traffic.
        public Vector3[] laneRoute;
        public int laneStart;
        bool Highway => laneRoute != null && laneRoute.Length > 3;
        int laneIndex;

        static readonly HashSet<TrafficCar> moving = new HashSet<TrafficCar>();
        struct CitySlot { public Vector3 position; public Quaternion rotation; }
        static readonly List<CitySlot> citySlots = new List<CitySlot>();
        static int slotsScene = int.MinValue;
        static readonly RaycastHit[] rayHits = new RaycastHit[24];
        static readonly RaycastHit[] obstacleHits = new RaycastHit[32];
        static readonly Collider[] occupancyHits = new Collider[32];
        static readonly float[] turns = { 0, 15, -15, 30, -30, 45, -45, 60, -60, 85, -85 };
        Transform body;
        Rigidbody rb;
        Renderer[] renderers;
        Collider[] colliders;
        Vector3 start, heading, target;
        Quaternion initialRotation;
        float halfWidth, halfLength, cruise, speed, planAt, stopped, retry, waitTime, recoveryAt;
        int priority;
        bool hidden, registered, hasTarget;

        void Start()
        {
            if (GetComponentInParent<CarController>() != null || GetComponentInChildren<CarController>() != null) { enabled = false; return; }
            renderers = GetComponentsInChildren<Renderer>();
            colliders = GetComponentsInChildren<Collider>();
            if (renderers.Length == 0) { enabled = false; return; }
            Bounds b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            halfWidth = Mathf.Clamp(Mathf.Min(b.size.x,b.size.z)*.5f,.65f,2f);
            halfLength = Mathf.Clamp(Mathf.Max(b.size.x,b.size.z)*.5f,1.2f,5f);
            Vector3 axis = b.size.x > b.size.z ? Vector3.right : Vector3.forward;
            if (Vector3.Dot(axis, transform.forward) < 0) axis = -axis;
            if (reverseModel) axis = -axis;
            if (Highway) { laneStart = ((laneStart % laneRoute.Length) + laneRoute.Length) % laneRoute.Length; laneIndex=(laneStart+1)%laneRoute.Length; axis=Vector3.ProjectOnPlane(laneRoute[laneIndex]-laneRoute[laneStart],Vector3.up).normalized; }
            Vector3 bottom = new Vector3(b.center.x,b.min.y,b.center.z);
            // Park off-road models. Never pull them across sidewalks onto a random surface.
            if (!RoadPoint(bottom, out var p))
            {
                // Keep genuine parked cars; remove models straddling the traffic lane.
                if(RoadPoint(bottom+axis*halfLength,out _) || RoadPoint(bottom-axis*halfLength,out _) || RoadPoint(bottom+Vector3.Cross(Vector3.up,axis)*halfWidth,out _) || RoadPoint(bottom-Vector3.Cross(Vector3.up,axis)*halfWidth,out _)) Visible(false);
                enabled = false; return;
            }
            moving.RemoveWhere(c => c == null);
            heading = axis;
            // Start only where the whole vehicle can fit. Save all viable city slots, even unused ones.
            if (!Footprint(p,heading,out p)) { Visible(false); enabled = false; return; }
            if(slotsScene!=gameObject.scene.handle){slotsScene=gameObject.scene.handle;citySlots.Clear();cityVarietyIndex=highwayVarietyIndex=0;}
            if(!Highway)citySlots.Add(new CitySlot{position=p,rotation=Quaternion.LookRotation(axis)});
            int sameKind=0; foreach(var car in moving) if(car!=null && car.Highway==Highway) sameKind++;
            if (sameKind >= (Highway ? MaxHighway : MaxMoving)) { Visible(false); enabled = false; return; }
            foreach(var other in moving) if(other!=null && !other.hidden && other.body!=null && (other.body.position-p).sqrMagnitude<Mathf.Pow(halfLength+other.halfLength+1.5f,2)) { Visible(false);enabled=false;return; }
            var holder = new GameObject("Traffic_" + name).transform;
            holder.SetPositionAndRotation(bottom,Quaternion.LookRotation(axis));
            // Root-level holder: do not inherit CityRoot's 1.5x scale during physics motion.
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder.gameObject,gameObject.scene);
            transform.SetParent(holder,true);
            body = holder;
            body.position = p + Vector3.up*.035f;
            // A single stable collider instead of multiple imported non-convex mesh colliders on a moving body.
            foreach (var c in colliders) if(c != null) c.enabled = false;
            var box=holder.gameObject.AddComponent<BoxCollider>();
            box.size=new Vector3(halfWidth*1.8f,Mathf.Max(.65f,b.size.y*.82f),halfLength*1.85f);
            box.center=new Vector3(0,Mathf.Max(.5f,b.size.y*.52f),0);
            colliders=new Collider[]{box};
            rb=holder.gameObject.AddComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;rb.interpolation=RigidbodyInterpolation.Interpolate;
            start=body.position;initialRotation=body.rotation;
            cruise=Highway?Random.Range(12f,16f):Random.Range(5.5f,8.5f);
            priority=GetInstanceID();
            moving.Add(this); registered=true; planAt=Time.time+Random.Range(0f,.25f);
            RegionalTrafficSignals.Ensure(gameObject.scene);
            TryCivilianVariant(box);
        }

        void TryCivilianVariant(BoxCollider box)
        {
            int slot=(Highway?highwayVarietyIndex++:cityVarietyIndex++)%8;
            int kind=slot==0||slot==4?1:Highway&&slot==2?2:Highway&&slot==6?3:0;
            if(kind==0)return;
            float w=kind==1?Mathf.Clamp(halfWidth*1.8f,1.6f,2.1f):2.25f;
            float l=kind==1?Mathf.Clamp(halfLength*1.85f,3.5f,4.7f):kind==2?7.2f:6.2f;
            float oldW=halfWidth,oldL=halfLength;
            halfWidth=Mathf.Max(oldW,w*.5f+.12f);halfLength=Mathf.Max(oldL,l*.5f+.12f);
            Vector3 p=body.position;
            // Larger vehicles only replace an existing model when their longer footprint is clear.
            bool fit=Footprint(p,heading,out _)&&Footprint(p+heading*halfLength,heading,out _)&&Footprint(p-heading*halfLength,heading,out _);
            if(fit)foreach(var c in Physics.OverlapBox(p+Vector3.up*1.3f,new Vector3(halfWidth+.2f,1.15f,halfLength+.7f),body.rotation,~0,QueryTriggerInteraction.Ignore))
                if(c!=null&&!c.transform.IsChildOf(body)&&!IsRoad(c)&&!(c is TerrainCollider)){fit=false;break;}
            if(!fit){halfWidth=oldW;halfLength=oldL;return;}
            var model=CivilianVehicleModels.Create(body,kind,w,l);
            foreach(var r in renderers)if(r!=null)r.enabled=false;
            renderers=model.GetComponentsInChildren<Renderer>();
            float h=kind==1?1.8f:kind==2?2.92f:2.8f;
            box.size=new Vector3(w,h,l);box.center=new Vector3(0,h*.5f,0);
            if(kind>1){largeVehicle=true;cruise=Mathf.Min(cruise,kind==2?11f:12f);}
        }

        static bool IsRoad(Collider c)
        {
            if (c == null || c.attachedRigidbody != null) return false;
            for(var t=c.transform;t!=null;t=t.parent)
            {
                string n=t.name;
                if(n.StartsWith("road_",System.StringComparison.OrdinalIgnoreCase) || n.StartsWith("ConnectedRoads_",System.StringComparison.Ordinal) || n=="CityExitRoad_Collider")return true;
            }
            var mc=c as MeshCollider;
            return mc!=null && mc.sharedMesh!=null && mc.sharedMesh.name.StartsWith("road_",System.StringComparison.OrdinalIgnoreCase);
        }
        static bool IsLegacyRoad(Collider c)
        {
            if(c is MeshCollider mc && mc.sharedMesh!=null && mc.sharedMesh.name.StartsWith("road_",System.StringComparison.OrdinalIgnoreCase))return true;
            for(var t=c.transform;t!=null;t=t.parent)
                if(t.name.StartsWith("road_",System.StringComparison.OrdinalIgnoreCase))return true;
            return false;
        }
        internal static bool RoadPoint(Vector3 p,out Vector3 result)
        {
            result=p; float best=float.PositiveInfinity;
            int n=Physics.RaycastNonAlloc(p+Vector3.up*2f,Vector3.down,rayHits,4.5f,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var h=rayHits[i];
                if(!IsRoad(h.collider)||h.normal.y<.85f||Mathf.Abs(h.point.y-p.y)>1.4f)continue;
                // Original Cartoon City road meshes combine asphalt, pavement and raised kerbs.
                // All seven supplied road FBXs have asphalt at their lowest horizontal level.
                // Do not apply this test to long generated highway meshes (which slope).
                if(IsLegacyRoad(h.collider))
                {
                    Bounds b=h.collider.bounds;
                    if(b.size.y>.025f && h.point.y>b.min.y+b.size.y*.24f+.008f)continue;
                }
                float d=Mathf.Abs(h.point.y-p.y);if(d>=best)continue;best=d;result=h.point;
            }
            return !float.IsPositiveInfinity(best);
        }
        bool Footprint(Vector3 p,Vector3 dir,out Vector3 center)
        {
            if(!RoadPoint(p,out center))return false;
            Vector3 right=Vector3.Cross(Vector3.up,dir);
            float w=halfWidth+.08f, l=halfLength*.83f;
            // Full footprint: both axles and both sides must stay on asphalt.
            for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                if(!RoadPoint(center+right*(w*i)+dir*(l*j),out var edge)||Mathf.Abs(edge.y-center.y)>1.2f)return false;
            return true;
        }
        bool Occupied(Vector3 p,Vector3 dir,float extra=.12f)
        {
            var rot=Quaternion.LookRotation(dir);
            int n=Physics.OverlapBoxNonAlloc(p+Vector3.up*.90f,new Vector3(halfWidth*.94f+extra,.62f,halfLength*.94f+extra),occupancyHits,rot,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var c=occupancyHits[i];
                if(c==null||c.transform.IsChildOf(body)||IsRoad(c)||c is TerrainCollider)continue;
                return true;
            }
            return n==occupancyHits.Length; // fail closed when buffer saturates
        }
        bool Corridor(Vector3 from,Vector3 to,Vector3 dir)
        {
            for(int i=1;i<=4;i++)if(!Footprint(Vector3.Lerp(from,to,i*.25f),dir,out _))return false;
            return true;
        }
        bool Plan()
        {
            Vector3 p=body.position;
            // Straight continuation first, then legal turns. Never steer around a queue onto a sidewalk.
            for(int ti=0;ti<turns.Length;ti++)
            {
                float a=turns[ti];
                Vector3 dir=Quaternion.Euler(0,a,0)*heading;
                Vector3 q=p+dir*5.5f;
                if(!Footprint(q,dir,out q)||!Corridor(p,q,dir))continue;
                if(stopped>1.5f && HasObstacle(p,dir,3f))continue;
                Vector3 right=Vector3.Cross(Vector3.up,dir);
                float edge=0;
                for(float d=.5f;d<=7.5f;d+=.5f){if(!RoadPoint(q+right*d,out _))break;edge=d;}
                // Gentle correction toward the right lane, never a sudden lane switch.
                if(edge>=halfWidth && edge<7.5f)
                {
                    float correction=Mathf.Clamp(edge-(halfWidth+1.1f),-.45f,.45f);
                    Vector3 candidate=q+right*correction;
                    if(Footprint(candidate,dir,out candidate)&&Corridor(p,candidate,dir))q=candidate;
                }
                target=q;return true;
            }
            return false;
        }
        void FixedUpdate()
        {
            if(!registered||body==null||rb==null)return;
            if(hidden){if(Time.time>=retry)Respawn();return;}
            Vector3 p=rb.position;
            if(Highway)
            {
                if((new Vector2(laneRoute[laneIndex].x-p.x,laneRoute[laneIndex].z-p.z)).sqrMagnitude<.20f) laneIndex=(laneIndex+1)%laneRoute.Length;
                target=laneRoute[laneIndex]; hasTarget=true;
            }
            else if(!hasTarget || (target-p).sqrMagnitude<2.25f)
            {
                if(Time.time>=planAt){planAt=Time.time+.3f;hasTarget=Plan();}
            }
            Vector3 dir=target-p;dir.y=0;
            if(dir.sqrMagnitude>.001f)dir.Normalize();else dir=heading;
            float angle=Vector3.Angle(heading,dir);
            float want=hasTarget?cruise*Mathf.Lerp(1f,.38f,Mathf.Clamp01(angle/65f)):0;
            if(Highway)
            {
                Vector3 upcoming=laneRoute[(laneIndex+1)%laneRoute.Length]-target;upcoming.y=0;
                if(Vector3.Angle(dir,upcoming)>8f && (target-p).sqrMagnitude<100f)want=Mathf.Min(want,6.5f);
            }
            bool signalStop=RegionalTrafficSignals.Query(p,heading,halfLength,speed,out bool signalQueue);
            bool blocked=HasObstacle(p,heading,Mathf.Max(2.2f,speed*.70f+1.2f));
            if(signalStop || blocked || JunctionYield(p,dir))want=0;
            // Do not reverse or change lanes in a queue. Only replan a blocked non-signal city car.
            if(!Highway&&!signalQueue&&stopped>2.5f&&Time.time>=recoveryAt)
            { recoveryAt=Time.time+2f; hasTarget=false;planAt=0; }
            speed=Mathf.MoveTowards(speed,want,(want<speed?16f:3f)*Time.fixedDeltaTime);
            if(speed>.03f&&hasTarget)
            {
                Vector3 nextHeading=Highway?dir:Vector3.RotateTowards(heading,dir,Mathf.Deg2Rad*95f*Time.fixedDeltaTime,0);
                Vector3 next=Highway?Vector3.MoveTowards(p,new Vector3(target.x,p.y,target.z),speed*Time.fixedDeltaTime):p+nextHeading*(speed*Time.fixedDeltaTime);
                if(Footprint(next,nextHeading,out var ground) && !Occupied(ground,nextHeading) && !HasObstacle(p,nextHeading,Mathf.Max(.45f,speed*Time.fixedDeltaTime+.25f)))
                {heading=nextHeading;rb.MovePosition(ground+Vector3.up*.035f);rb.MoveRotation(Quaternion.LookRotation(heading));}
                else{speed=0;hasTarget=false;planAt=0;}
            }
            bool stationary=speed<.1f;
            stopped=!signalQueue&&stationary?stopped+Time.fixedDeltaTime:0;
            waitTime=stationary?waitTime+Time.fixedDeltaTime:0;
            // Red-light queues can wait a full signal cycle. A persistent deadlock must clear
            // even if visible to the player; never remove a car in direct contact with the player.
            if((!signalQueue&&stopped>11f)||waitTime>42f)
            {
                var player=GameObject.FindWithTag("Player");
                float guard=halfLength+4.5f;
                if(player==null || (player.transform.position-p).sqrMagnitude>guard*guard)
                {hidden=true;Visible(false);retry=Time.time+Random.Range(2f,4f);speed=0;}
            }
        }
        bool JunctionYield(Vector3 p,Vector3 dir)
        {
            foreach(var other in moving)
            {
                if(other==null||other==this||other.hidden||other.body==null||other.priority>=priority||other.speed<1f)continue;
                Vector3 delta=other.body.position-p;delta.y=0;
                if(delta.sqrMagnitude>100f || Mathf.Abs(Vector3.Dot(dir,other.heading))>.75f)continue;
                float ahead=Vector3.Dot(delta,dir), lateral=Vector3.Dot(delta,Vector3.Cross(Vector3.up,dir));
                float otherAhead=Vector3.Dot(-delta,other.heading);
                if(ahead>0&&ahead<8f&&Mathf.Abs(lateral)<7f&&otherAhead>-1f&&otherAhead<8f&&other.hasTarget)return true;
            }
            return false;
        }
        bool HasObstacle(Vector3 p,Vector3 dir,float distance)
        {
            Vector3 origin=p+Vector3.up*.65f+dir*(halfLength*.85f);
            int n=Physics.SphereCastNonAlloc(origin,halfWidth*.80f,dir,obstacleHits,distance,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var h=obstacleHits[i];if(h.collider==null||h.collider.transform.IsChildOf(body)||IsRoad(h.collider)||h.collider is TerrainCollider)continue;
                if(h.rigidbody!=null||Mathf.Abs(h.normal.y)<.55f)return true;
            }
            return false;
        }
        static bool OnScreen(Vector3 p)
        {
            var cam=Camera.main;if(cam==null)return false;
            var v=cam.WorldToViewportPoint(p);return v.z>0&&v.z<120f&&v.x>-.15f&&v.x<1.15f&&v.y>-.15f&&v.y<1.15f;
        }
        bool SpawnClear(Vector3 p,Quaternion rot,GameObject player)
        {
            if(TrafficManager.HideFromCamera && OnScreen(p))return false;
            if(player!=null&&(player.transform.position-p).sqrMagnitude<22f*22f)return false;
            foreach(var c in Physics.OverlapBox(p+Vector3.up*.9f,new Vector3(halfWidth+.25f,.65f,halfLength+.8f),rot,~0,QueryTriggerInteraction.Ignore))
                if(c!=null&&!c.transform.IsChildOf(body)&&!IsRoad(c)&&!(c is TerrainCollider))return false;
            foreach(var other in moving)if(other!=null&&other!=this&&!other.hidden&&other.body!=null&&(other.body.position-p).sqrMagnitude<Mathf.Pow(halfLength+other.halfLength+1f,2))return false;
            return true;
        }
        void Respawn()
        {
            retry=Time.time+Random.Range(1.5f,3f);
            var player=GameObject.FindWithTag("Player");
            Vector3 candidate=start;Quaternion rot=initialRotation;
            int newLane=laneStart;
            // Reuse a clear slot in the city, preferably within driving distance of the player.
            if(!Highway)
            {
                float best=float.PositiveInfinity;bool found=false;
                foreach(var slot in citySlots)
                {
                    float score=player!=null?Mathf.Abs(Vector3.Distance(slot.position,player.transform.position)-95f)+Random.Range(0f,45f):Random.value;
                    if(score>=best||!SpawnClear(slot.position,slot.rotation,player))continue;
                    if(!Footprint(slot.position,slot.rotation*Vector3.forward,out _))continue;
                    candidate=slot.position;rot=slot.rotation;best=score;found=true;
                }
                if(!found)return;
            }
            else
            {
                bool found=false;
                for(int i=0;i<12;i++)
                {
                    int at=i==0?laneStart:Random.Range(0,laneRoute.Length);
                    Vector3 q=laneRoute[at],dir=Vector3.ProjectOnPlane(laneRoute[(at+1)%laneRoute.Length]-q,Vector3.up).normalized;
                    if(dir.sqrMagnitude<.5f||Vector3.Angle(dir,Vector3.ProjectOnPlane(q-laneRoute[(at+laneRoute.Length-1)%laneRoute.Length],Vector3.up))>12f)continue;
                    Quaternion r=Quaternion.LookRotation(dir);
                    if(!SpawnClear(q,r,player)||!Footprint(q,dir,out _))continue;
                    candidate=q;rot=r;newLane=at;found=true;break;
                }
                if(!found)return;
            }
            heading=rot*Vector3.forward;
            if(!Footprint(candidate,heading,out var p))return;
            if(largeVehicle&&(!Footprint(p+heading*halfLength,heading,out _)||!Footprint(p-heading*halfLength,heading,out _)))return;
            if(Highway)laneIndex=(newLane+1)%laneRoute.Length;
            rb.position=p+Vector3.up*.035f;rb.rotation=rot;
            speed=0;stopped=0;waitTime=0;recoveryAt=0;hasTarget=false;planAt=0;hidden=false;Visible(true);
        }
        void Visible(bool v)
        {foreach(var r in renderers)if(r!=null)r.enabled=v;foreach(var c in colliders)if(c!=null)c.enabled=v;}
        void OnDestroy(){if(registered)moving.Remove(this);}
    }
}
