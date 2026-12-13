using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;
using PoliceChase.Game;
using Object = UnityEngine.Object;

namespace PoliceChase.Vehicles.EditorTools
{
    // Creates persistent terrain, materials, colliders and scene objects in Edit Mode only.
    public sealed class RegionalWorldBuilder
    {
        const string ScenePath = "Assets/_Project/Scripts/Scenes/ok1.unity";
        const string Output = "Assets/_Project/Generated/RegionalWorld";
        const string RootName = "RegionalWorld_V70";
        // Nearby biome centers and sufficient terrain buffer for all landmarks.
        const float RingOffset = 65f, RegionOffset = 190f, BiomeExtent = 255f, EdgeBuffer = 30f;
        const float Margin = RingOffset + RegionOffset + BiomeExtent + EdgeBuffer, RoadHalf = 9f;
        Bounds city; float baseY, minX, minZ, width, depth, cityUnderY;
        readonly Terrain[,] tiles = new Terrain[3,3];
        readonly List<Collider> cityRoads = new List<Collider>();
        struct CityFloor { public Bounds bounds; public float y; }
        readonly List<CityFloor> cityFloors = new List<CityFloor>();
        MeshCollider regionalRoadCollider;
        const float RoadLift = .09f;
        // Road surface near each original city block, rather than the lowest road in the entire scene.
        void MeasureBlock(Transform block)
        {
            bool found=false; Bounds b=default; float y=float.PositiveInfinity;
            foreach(var c in block.GetComponentsInChildren<Collider>())
            {
                if(!c.enabled||c.isTrigger||!RoadObject(c))continue;
                var cb=c.bounds;
                if(!found){b=cb;found=true;}else b.Encapsulate(cb);
                foreach(float u in new[]{.25f,.5f,.75f})foreach(float v in new[]{.25f,.5f,.75f})
                    if(TryRoadHit(c,Mathf.Lerp(cb.min.x,cb.max.x,u),Mathf.Lerp(cb.min.z,cb.max.z,v),out var h))y=Mathf.Min(y,h.point.y);
            }
            if(found&&!float.IsInfinity(y)){cityFloors.Add(new CityFloor{bounds=b,y=y-.20f});Debug.Log($"[V7.0] Block {block.name} road={y:F2}, foundation={y-.20f:F2}");}
        }
        float LocalCityFloor(float x,float z)
        {
            float inside=float.PositiveInfinity,weighted=0,total=0;
            foreach(var f in cityFloors)
            {
                float dx=Mathf.Max(f.bounds.min.x-x,0,x-f.bounds.max.x), dz=Mathf.Max(f.bounds.min.z-z,0,z-f.bounds.max.z);
                float d=dx*dx+dz*dz;
                if(d<.0001f)inside=Mathf.Min(inside,f.y);
                float w=1f/Mathf.Pow(1+d/9f,2);weighted+=w*f.y;total+=w;
            }
            return !float.IsInfinity(inside)?inside:(total>0?weighted/total:cityUnderY);
        }
        readonly List<GameObject> oldWorlds = new List<GameObject>();
        readonly List<bool> oldStates = new List<bool>();
        Vector3 exitStart, exitEnd; int exitSide;
        float[] xs,zs;
        TerrainLayer[] layers; Material terrainMat;
        float west, east, south, north;
        Transform root; System.Random rnd = new System.Random(6319);
        readonly List<Vector4> roads = new List<Vector4>(); // x1,z1,x2,z2
        readonly List<Vector2> centers = new List<Vector2>();
        readonly List<Vector4> highwayLinks = new List<Vector4>();
        readonly List<Material> mats = new List<Material>();
        string folder;
        Material asphalt, paint, pavement, glass, stone, roof, metal, trunk, leaf, fir, ice, rock, sand, red, water;
        Mesh cone; Material leafLight, leafDark, blossom, warmLight, fieldGold;

        [MenuItem("Tools/Police Chase/Quản lý bản đồ/Tao map da vung (ok1)")]
        static void GenerateMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("V7.0", "Dừng Play trước khi tạo địa hình.", "OK"); return; }
            if (!EditorUtility.DisplayDialog("Tạo bản đồ V7.0", "Mở rộng 8 vùng, tăng chi tiết cảnh quan và giữ mạng quốc lộ hai chiều. Sao lưu scene trước khi thay đổi. NavMesh bake riêng. Tiếp tục?", "Tạo bản đồ", "Hủy")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            // Backup stays outside the build scene list; original GUID and scene path are retained.
            string backup = AssetDatabase.GenerateUniqueAssetPath("Assets/_Project/Scripts/Scenes/ok1_before_V70.unity");
            if (!AssetDatabase.CopyAsset(ScenePath, backup)) { Debug.LogError("Không sao lưu được ok1; dừng tạo map."); return; }
            var b = new RegionalWorldBuilder();
            try { b.Generate(); }
            catch (Exception e) { Debug.LogException(e); EditorUtility.DisplayDialog("V7.0", "Không tạo được bản đồ. Scene chưa được lưu tự động nếu lỗi xảy ra trước khi hoàn tất. Xem Console; mở lại ok1 để bỏ thay đổi chưa lưu.", "OK"); }
            finally { EditorUtility.ClearProgressBar(); }
        }

        [MenuItem("Tools/Police Chase/Quản lý bản đồ/Bake NavMesh va luu")]
        static void BakeMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ScenePath || (GameObject.Find(RootName) == null && GameObject.Find("RegionalWorld_V69") == null && GameObject.Find("RegionalWorld_V67") == null))
            { EditorUtility.DisplayDialog("V7.0", "Mở scene ok1 đã tạo địa hình, dừng Play trước.", "OK"); return; }
            var surface = Object.FindFirstObjectByType<NavMeshSurface>();
            if (surface == null) { Debug.LogError("[V7.0] Không có NavMeshSurface gốc."); return; }
            if (!EditorUtility.DisplayDialog("Bake NavMesh", "Bake ngoại tuyến cho thành phố và các vùng mới. Có thể cần nhiều RAM; lưu scene trước khi chạy. Tiếp tục?", "Bake", "Hủy")) return;
            EditorSceneManager.SaveOpenScenes();
            var previous = surface.navMeshData;
            bool oldOverride = surface.overrideVoxelSize; float oldVoxel = surface.voxelSize;
            bool oldTileOverride = surface.overrideTileSize; int oldTile = surface.tileSize;
            try
            {
                EditorUtility.DisplayProgressBar("V7.0", "Đang bake NavMesh trong Editor", .5f);
                surface.overrideVoxelSize = true; surface.voxelSize = .85f; surface.overrideTileSize = true; surface.tileSize = 128;
                surface.BuildNavMesh();
                if (surface.navMeshData == null) throw new InvalidOperationException("NavMesh không được tạo.");
                if (!AssetDatabase.Contains(surface.navMeshData)) AssetDatabase.CreateAsset(surface.navMeshData, AssetDatabase.GenerateUniqueAssetPath(Output + "/World_NavMesh.asset"));
                AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(surface.gameObject.scene); EditorSceneManager.SaveOpenScenes();
                Debug.Log("[V7.0] Đã lưu NavMesh mới.");
            }
            catch (Exception e) { surface.RemoveData(); surface.navMeshData = previous; surface.overrideVoxelSize=oldOverride; surface.voxelSize=oldVoxel; surface.overrideTileSize=oldTileOverride; surface.tileSize=oldTile; surface.AddData(); Debug.LogException(e); }
            finally { EditorUtility.ClearProgressBar(); }
        }

        [MenuItem("Tools/Police Chase/Quản lý bản đồ/Xem toan bo map")]
        static void ViewWorld()
        {
            var go=GameObject.Find(RootName) ?? GameObject.Find("RegionalWorld_V69") ?? GameObject.Find("RegionalWorld_V67");
            if(go==null){EditorUtility.DisplayDialog("V7.0","Chưa tạo map V7.0 trong ok1.","OK");return;}
            Selection.activeGameObject=go;if(SceneView.lastActiveSceneView!=null)SceneView.lastActiveSceneView.FrameSelected();
        }
        static bool IsCityRoot(GameObject go) => go.name=="CityRoot" || go.name=="Overview" || go.name.StartsWith("Demonstration",StringComparison.Ordinal);
        static bool RoadObject(Component c)
        {
            for(Transform t=c.transform;t!=null;t=t.parent)
                if(t.name.StartsWith("road_",StringComparison.OrdinalIgnoreCase)) return true;
            var mf=c.GetComponent<MeshFilter>();
            if(mf!=null && mf.sharedMesh!=null && (mf.sharedMesh.name.IndexOf("road_",StringComparison.OrdinalIgnoreCase)>=0 || AssetDatabase.GetAssetPath(mf.sharedMesh).Contains("/Roads/"))) return true;
            var mc=c as MeshCollider;
            return mc!=null && mc.sharedMesh!=null && (mc.sharedMesh.name.IndexOf("road_",StringComparison.OrdinalIgnoreCase)>=0 || AssetDatabase.GetAssetPath(mc.sharedMesh).Contains("/Roads/"));
        }
        static float SideGap(Bounds b, Vector3 p, int side) => side==0?p.x-b.min.x:side==1?b.max.x-p.x:side==2?p.z-b.min.z:b.max.z-p.z;
        static Vector3 Dir(int side) => side==0?Vector3.left:side==1?Vector3.right:side==2?Vector3.back:Vector3.forward;
        bool TryRoadHit(Collider col, float x, float z, out RaycastHit hit)
        {
            return col.Raycast(new Ray(new Vector3(x,col.bounds.max.y+5,z),Vector3.down),out hit,col.bounds.size.y+12) && hit.normal.y>.82f;
        }
        void MeasureCity(UnityEngine.SceneManagement.Scene scene)
        {
            bool found=false;
            foreach(var go in scene.GetRootGameObjects())
            {
                if(!IsCityRoot(go)||!go.activeInHierarchy) continue;
                foreach(var r in go.GetComponentsInChildren<Renderer>())
                {
                    if(!r.enabled||!r.gameObject.activeInHierarchy) continue;
                    var b=r.bounds; if(b.size.x*b.size.z<.25f)continue;
                    if(!found){city=b;found=true;}else city.Encapsulate(b);
                }
                foreach(var c in go.GetComponentsInChildren<Collider>()) if(c.enabled&&!c.isTrigger&&RoadObject(c))cityRoads.Add(c);
            }
            foreach(var go in scene.GetRootGameObjects())
            {
                if(!IsCityRoot(go)||!go.activeInHierarchy)continue;
                if(go.name=="CityRoot") { foreach(Transform child in go.transform)if(child.gameObject.activeInHierarchy)MeasureBlock(child); }
                else MeasureBlock(go.transform);
            }
            if(cityFloors.Count==0)throw new InvalidOperationException("Không đo được cao độ các khối phố.");
            if(!found||city.size.x<50||city.size.z<50||cityRoads.Count==0)throw new InvalidOperationException("Không đo được đường phố có collider trong CityRoot/Demonstration. Không thay đổi scene.");
            // Full world-space bounds include scaled/nested city blocks and their overhangs.
            // No new terrain tile may overlap this rectangle (except a buried safety underlay).
            city.Expand(new Vector3(4,0,4));
            cityUnderY=float.PositiveInfinity;
            foreach(var f in cityFloors)cityUnderY=Mathf.Min(cityUnderY,f.y);
            float best=float.PositiveInfinity; bool hitAny=false; Vector3 bestStart=Vector3.zero; int bestSide=0;
            foreach(var c in cityRoads)
            {
                Bounds b=c.bounds;
                if(b.size.x<5||b.size.z<5)continue;
                for(int side=0;side<4;side++)
                {
                    // Probe several lanes just inside a real road collider edge, not a guessed marker Y.
                    for(int lane=-1;lane<=1;lane++)
                    {
                        Vector3 p=b.center; float d=lane*2.5f;
                        if(side==0||side==1){p.x=side==0?b.min.x+2:b.max.x-2;p.z+=d;}
                        else{p.z=side==2?b.min.z+2:b.max.z-2;p.x+=d;}
                        if(!TryRoadHit(c,p.x,p.z,out var hit))continue;
                        p=hit.point; float gap=SideGap(city,p,side); if(gap<0)continue;
                        float score=gap+(c.transform.root.name=="CityRoot"?0:250);
                        // Prefer an unobstructed exit; avoid routing through buildings.
                        Vector3 lateral=Vector3.Cross(Vector3.up,Dir(side));
                        for(int probe=-1;probe<=1;probe++)
                            if(Physics.Raycast(p+Vector3.up*1.6f+lateral*(probe*4f),Dir(side),out var block,gap+2,~0,QueryTriggerInteraction.Ignore)&&block.collider!=c)score+=10000;
                        if(score<best){best=score;bestStart=p;bestSide=side;hitAny=true;}
                    }
                }
            }
            if(!hitAny)throw new InvalidOperationException("Không tìm được điểm nối đường có va chạm thật.");
            if(best>=10000)throw new InvalidOperationException("Không tìm được lối ra không vướng công trình. Hãy gửi Console để chọn lối ra thủ công.");
            exitStart=bestStart;exitSide=bestSide;baseY=bestStart.y;
            Debug.Log($"[V7.0] City {city.min} .. {city.max}, road colliders={cityRoads.Count}, exit={exitStart}, underlay={cityUnderY:F2}");
        }
        void Generate()
        {
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            foreach(var go in scene.GetRootGameObjects())
            {
                if(go.name=="DesertArea"||go.name.StartsWith("RegionalWorld_V",StringComparison.Ordinal)||go.name.StartsWith("TerrainTiles_V",StringComparison.Ordinal))
                {
                    oldWorlds.Add(go);oldStates.Add(go.activeSelf);
                    go.SetActive(false);
                }
            }
            try
            {
                Physics.SyncTransforms(); MeasureCity(scene);
                minX=city.min.x-Margin;minZ=city.min.z-Margin;width=city.size.x+Margin*2;depth=city.size.z+Margin*2;
                if(width>2800||depth>2800)throw new InvalidOperationException("Ranh giới thành phố quá lớn; dừng để tránh tạo terrain quá nặng.");
                xs=new[]{minX,city.min.x,city.max.x,minX+width};zs=new[]{minZ,city.min.z,city.max.z,minZ+depth};
                west=city.min.x-RingOffset;east=city.max.x+RingOffset;south=city.min.z-RingOffset;north=city.max.z+RingOffset;
                centers.Add(new Vector2(city.center.x,north+RegionOffset)); centers.Add(new Vector2(west-RegionOffset,city.center.z)); centers.Add(new Vector2(east+RegionOffset,city.center.z));
                centers.Add(new Vector2(west-RegionOffset,north+RegionOffset)); centers.Add(new Vector2(east+RegionOffset,north+RegionOffset)); centers.Add(new Vector2(east+RegionOffset,south-RegionOffset));
                centers.Add(new Vector2(city.center.x,south-RegionOffset)); centers.Add(new Vector2(west-RegionOffset,south-RegionOffset));
                // Validate the full region footprint BEFORE creating assets.
                for(int k=0;k<centers.Count;k++)
                {
                    var c=centers[k];
                    if(c.x-BiomeExtent<minX || c.x+BiomeExtent>minX+width || c.y-BiomeExtent<minZ || c.y+BiomeExtent>minZ+depth)
                        throw new InvalidOperationException("Vùng "+k+" vượt phạm vi Terrain: "+c);
                }
                AddRoad(west,south,east,south);AddRoad(west,north,east,north);AddRoad(west,south,west,north);AddRoad(east,south,east,north);
                exitEnd=exitStart;
                if(exitSide==0)exitEnd.x=west;else if(exitSide==1)exitEnd.x=east;else if(exitSide==2)exitEnd.z=south;else exitEnd.z=north;
                AddRoad(exitStart.x,exitStart.z,exitEnd.x,exitEnd.z);
                // Connect every region to the same ring, with short local streets at each center.
                for(int i=0;i<centers.Count;i++)
                {
                    var c=centers[i];float rx=Mathf.Clamp(c.x,west,east),rz=Mathf.Clamp(c.y,south,north);
                    if(Mathf.Abs(c.x-rx)>1)AddRoad(rx,rz,c.x,rz);
                    if(Mathf.Abs(c.y-rz)>1)AddRoad(c.x,rz,c.x,c.y);
                    AddRoad(c.x-165,c.y,c.x+165,c.y);AddRoad(c.x,c.y-165,c.x,c.y+165);
                }
                // Second, outer national highway loop linking all eight region centers directly.
                // The local streets already cover 165m on each side; fill only uncovered intervals.
                int[] perimeter={3,0,4,2,5,6,7,1};
                for(int i=0;i<perimeter.Length;i++)
                {
                    Vector2 a=centers[perimeter[i]],b=centers[perimeter[(i+1)%perimeter.Length]];
                    float length=Vector2.Distance(a,b);
                    if(length>329f){Vector2 d=(b-a).normalized;var u=a+d*164f;var v=b-d*164f;AddRoad(u.x,u.y,v.x,v.y);highwayLinks.Add(new Vector4(u.x,u.y,v.x,v.y));}
                }
                for(int i=0;i<3;i++)
                {
                    var c=centers[i];
                    foreach(float o in new[]{-100f,100f})
                    {
                        AddRoad(c.x+o,c.y-100,c.x+o,c.y+100);
                        AddRoad(c.x-100,c.y+o,c.x+100,c.y+o);
                    }
                }
                foreach(var road in roads)
                {
                    if(Mathf.Min(road.x,road.z)-RoadHalf<minX||Mathf.Max(road.x,road.z)+RoadHalf>minX+width||Mathf.Min(road.y,road.w)-RoadHalf<minZ||Mathf.Max(road.y,road.w)+RoadHalf>minZ+depth)
                        throw new InvalidOperationException("Tuyến đường vượt ranh giới Terrain: "+road);
                }
                if(!AssetDatabase.IsValidFolder(Output))AssetDatabase.CreateFolder("Assets/_Project/Generated","RegionalWorld");
                folder=AssetDatabase.GenerateUniqueAssetPath(Output+"/World_V70");AssetDatabase.CreateFolder(Output,System.IO.Path.GetFileName(folder));
                root=new GameObject(RootName).transform;
                EditorUtility.DisplayProgressBar("V7.0","Tạo 9 ô Terrain có collider",.1f);
                BuildTerrain(); Palette(); BuildExit(); BuildRoadNetwork();
                EditorUtility.DisplayProgressBar("V7.0","Tạo đô thị và 5 vùng tự nhiên",.7f);
                BuildRegions();BuildHighwayDetails();Physics.SyncTransforms();ValidateWorld();BuildHighwayTraffic();
                var mm=Object.FindFirstObjectByType<PoliceChase.UI.Minimap>();if(mm!=null)mm.bigMapRadius=Mathf.Max(width,depth)*.65f;
                // Keep initial spawn on existing city road instead of a stale desert NavMesh.
                var player=GameObject.FindWithTag("Player");
                if(player!=null)
                {
                    var spawn=player.GetComponent<RandomSpawn>();
                    if(spawn!=null)
                    {
                        var pos=player.transform.position; float best=10000; Vector3 safe=exitStart;
                        foreach(var road in cityRoads)
                        {
                            var b=road.bounds;if(b.size.x<4||b.size.z<4)continue;float x=Mathf.Clamp(pos.x,b.min.x+2,b.max.x-2),z=Mathf.Clamp(pos.z,b.min.z+2,b.max.z-2);
                            if(TryRoadHit(road,x,z,out var h)) {float d=(h.point-pos).sqrMagnitude;if(d<best){best=d;safe=h.point;}}
                        }
                        var sp=new GameObject("CitySpawn_V70").transform;sp.SetParent(root,false);sp.SetPositionAndRotation(safe,player.transform.rotation);spawn.spawnPoints=new[]{sp};
                    }
                }
                // Old generated roots stay inactive for recovery; not included in active terrain or bake.
                AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Không lưu được scene ok1.");
                Selection.activeGameObject=root.gameObject;
                if(SceneView.lastActiveSceneView!=null)SceneView.lastActiveSceneView.FrameSelected();
                Debug.Log($"[V7.0] 8 vùng + nền dưới thành phố, {width:0} x {depth:0} m; collider checks OK. Đã lưu scene ok1.");
                EditorUtility.DisplayDialog("V7.0","Đã tạo và kiểm tra collider của 8 vùng, lưu ok1. Hãy kiểm tra Lái tự do trước, rồi bake NavMesh bằng menu riêng.","OK");
            }
            catch
            {
                if(root!=null)Object.DestroyImmediate(root.gameObject);
                for(int i=0;i<oldWorlds.Count;i++)if(oldWorlds[i]!=null)oldWorlds[i].SetActive(oldStates[i]);
                throw;
            }
        }

        void AddRoad(float x,float z,float x2,float z2) { if(Vector2.Distance(new Vector2(x,z),new Vector2(x2,z2))>.1f) roads.Add(new Vector4(x,z,x2,z2)); }
        float RoadDist(float x,float z)
        {
            float d=1e9f; Vector2 p=new Vector2(x,z);
            foreach(var r in roads) { Vector2 a=new Vector2(r.x,r.y),b=new Vector2(r.z,r.w),v=b-a; float t=Mathf.Clamp01(Vector2.Dot(p-a,v)/v.sqrMagnitude); d=Mathf.Min(d,(p-a-v*t).sqrMagnitude); }
            return Mathf.Sqrt(d);
        }
        float CityDist(float x,float z)
        {
            float dx=Mathf.Max(city.min.x-x,0,x-city.max.x), dz=Mathf.Max(city.min.z-z,0,z-city.max.z);
            if(dx>0||dz>0)return Mathf.Sqrt(dx*dx+dz*dz);
            return -Mathf.Min(x-city.min.x,city.max.x-x,z-city.min.z,city.max.z-z);
        }
        int Region(float x,float z)
        {
            // nearest region by world coordinates; the desert is confined to one southwest patch.
            float best=1e20f; int k=0; for(int i=0;i<centers.Count;i++){float d=(centers[i]-new Vector2(x,z)).sqrMagnitude;if(d<best){best=d;k=i;}} return k;
        }
        float PadDist(float x,float z)
        {
            float d=1e9f;
            for(int i=0;i<3;i++) {var p=centers[i]; float dx=Mathf.Max(Mathf.Abs(x-p.x)-160,0),dz=Mathf.Max(Mathf.Abs(z-p.y)-160,0);d=Mathf.Min(d,Mathf.Sqrt(dx*dx+dz*dz));}
            return d;
        }
        static readonly float[] Amplitudes={3,5,3,38,85,5,19,15};
        float Height(float x,float z)
        {
            float cd=CityDist(x,z);
            if(cd<=0) return LocalCityFloor(x,z);
            var p=new Vector2(x,z);
            float sum=0,amp=0;
            for(int i=0;i<centers.Count;i++)
            {
                float d=(p-centers[i]).sqrMagnitude;float w=1f/(1f+d/18000f);w=w*w*w;
                sum+=w;amp+=w*Amplitudes[i];
            }
            amp/=Mathf.Max(.0001f,sum);
            float n=Mathf.PerlinNoise(x*.006f+42,z*.006f+69), detail=Mathf.PerlinNoise(x*.019f+16,z*.019f+27);
            float h=(n*n*.82f+detail*.18f)*amp;
            float rd=RoadDist(x,z);
            float clear=Mathf.Min(Mathf.SmoothStep(0,1,(rd-RoadHalf-6)/38),Mathf.SmoothStep(0,1,PadDist(x,z)/38));
            // Keep terrain lower near the city so it never looks like the city is floating.
            float outerBlend=Mathf.SmoothStep(0,1,(cd-10f)/65f);
            float floor=cd>=48f?baseY-.03f:Mathf.Lerp(LocalCityFloor(x,z),baseY-.03f,Mathf.SmoothStep(0,1,cd/48f));
            // Keep the measured exit surface clear; other routes share a level grade at intersections.
            if(rd<RoadHalf+6)floor=Mathf.Lerp(floor,baseY-.03f,Mathf.SmoothStep(0,1,cd/40f));
            // Biome-specific macro shapes.
            float mountainCore=Mathf.Clamp01(1-Vector2.Distance(p,centers[4]+new Vector2(105,105))/195f);
            float snowCore=Mathf.Clamp01(1-Vector2.Distance(p,centers[3]+new Vector2(-100,100))/195f);
            float jungleCore=Mathf.Clamp01(1-Vector2.Distance(p,centers[6])/245f);
            float desertCore=Mathf.Clamp01(1-Vector2.Distance(p,centers[7])/165f);
            h += 55f*mountainCore*mountainCore + 22f*snowCore*snowCore + 6f*jungleCore + 10f*desertCore;
            // Gentle basin around city edges.
            float edge=Mathf.Min(x-minX,minX+width-x,z-minZ,minZ+depth-z);
            float height=floor+h*clear*outerBlend+Mathf.SmoothStep(0,1,(34-edge)/34)*14f*outerBlend*clear;
            var exitA=new Vector2(exitStart.x,exitStart.z);var exitV=new Vector2(exitEnd.x,exitEnd.z)-exitA;
            float f=Mathf.Clamp01(Vector2.Dot(p-exitA,exitV)/Mathf.Max(.01f,exitV.sqrMagnitude));
            float exitDist=Vector2.Distance(p,exitA+exitV*f);
            if(exitDist<18)height=Mathf.Lerp(Mathf.Min(height,baseY-.03f),height,Mathf.SmoothStep(0,1,(exitDist-7)/11));
            return height;
        }
        static readonly int[,] TileRegion={{7,1,3},{6,-1,0},{5,2,4}};
        int TileGround(int ix,int iz)
        {
            int k=TileRegion[ix,iz]; return k==7?4:k==3?2:k==4?3:k==6||k==1?1:k==0||k==2?6:k==5?7:0;
        }
        int GroundLayer(float x,float z,int ix,int iz)
        {
            int k=TileRegion[ix,iz];
            if(k<0)return 6; // neutral foundation, never a large green surface below the city
            float d=Vector2.Distance(new Vector2(x,z),centers[k]);
            if(k==7)return d<155?4:0; // only one limited sand area
            if(k==4)return Height(x,z)>baseY+29?2:3;
            if(k==5)return Mathf.FloorToInt((x-centers[5].x+200)/14)%2==0?7:0;
            return TileGround(ix,iz);
        }
        void BuildTerrain()
        {
            const int res=513, ar=256;float origin=cityUnderY-4,maxH=Mathf.Max(160f,baseY-origin+145);
            layers=new[]{Layer("Grass",new Color(.32f,.51f,.24f),new Color(.48f,.65f,.32f)),Layer("Forest",new Color(.10f,.27f,.12f),new Color(.27f,.43f,.20f)),Layer("Snow",new Color(.75f,.85f,.93f),Color.white),Layer("Mountain",new Color(.33f,.35f,.38f),new Color(.56f,.55f,.51f)),Layer("Sand",new Color(.77f,.55f,.31f),new Color(.95f,.80f,.53f)),Layer("Road",new Color(.13f,.15f,.18f),new Color(.24f,.25f,.27f)),Layer("City",new Color(.45f,.48f,.48f),new Color(.55f,.58f,.57f)),Layer("Crops",new Color(.66f,.62f,.28f),new Color(.80f,.75f,.41f))};
            var sh=Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if(sh==null)throw new InvalidOperationException("Không tìm thấy shader URP Terrain/Lit.");
            terrainMat=new Material(sh){name="V70 Terrain Lit"};AssetDatabase.CreateAsset(terrainMat,folder+"/TerrainLit.mat");
            var holder=new GameObject("TerrainTiles_V70").transform;holder.SetParent(root,false);
            for(int iz=0;iz<3;iz++)for(int ix=0;ix<3;ix++)
            {
                float x0=xs[ix],z0=zs[iz],w=xs[ix+1]-x0,d=zs[iz+1]-z0;
                var data=new TerrainData{heightmapResolution=res,alphamapResolution=ar};data.size=new Vector3(w,maxH,d);
                var hs=new float[res,res];
                for(int z=0;z<res;z++)for(int x=0;x<res;x++)hs[z,x]=Mathf.Clamp01((Height(x0+x*w/(res-1),z0+z*d/(res-1))-origin)/maxH);
                data.SetHeights(0,0,hs);
                // Each tile has its own dominant first layer. Do not rely on a second splat pass for snow/sand/rock.
                int primary=TileGround(ix,iz), secondary=primary==0?7:0;
                if(TileRegion[ix,iz]==4)secondary=2;
                data.terrainLayers=new[]{layers[primary],layers[secondary],layers[5]};
                var a=new float[ar,ar,3];
                for(int z=0;z<ar;z++)for(int x=0;x<ar;x++)
                {
                    float wx=x0+(x+.5f)*w/ar,wz=z0+(z+.5f)*d/ar;
                    int layer=GroundLayer(wx,wz,ix,iz);float road=CityDist(wx,wz)<0?0:1-Mathf.SmoothStep(0,1,(RoadDist(wx,wz)-RoadHalf+1)/2.5f);
                    a[z,x,layer==secondary?1:0]=1-road;a[z,x,2]=road;
                }
                data.SetAlphamaps(0,0,a);AssetDatabase.CreateAsset(data,folder+$"/Terrain_{ix}_{iz}.asset");
                var go=Terrain.CreateTerrainGameObject(data);go.name=ix==1&&iz==1?"City_foundation":$"Terrain_{ix}_{iz}_"+CityExpansion.DistrictNames[TileRegion[ix,iz]];
                go.transform.SetParent(holder,false);go.transform.position=new Vector3(x0,origin,z0);go.layer=0;
                var t=go.GetComponent<Terrain>();t.materialTemplate=terrainMat;t.heightmapPixelError=2;t.basemapDistance=Mathf.Max(width,depth);t.drawInstanced=false;t.allowAutoConnect=false;
                var col=go.GetComponent<TerrainCollider>();if(col==null)col=go.AddComponent<TerrainCollider>();col.terrainData=data;col.enabled=true;
                tiles[ix,iz]=t;go.isStatic=true;
                EditorUtility.DisplayProgressBar("V7.0",$"Địa hình {iz*3+ix+1}/9",.1f+.5f*(iz*3+ix+1)/9);
            }
            for(int z=0;z<3;z++)for(int x=0;x<3;x++)tiles[x,z].SetNeighbors(x>0?tiles[x-1,z]:null,z<2?tiles[x,z+1]:null,x<2?tiles[x+1,z]:null,z>0?tiles[x,z-1]:null);
            foreach(var t in tiles)t.Flush();
        }
        Terrain TileAt(float x,float z)
        {
            int ix=x<xs[1]?0:x>xs[2]?2:1,iz=z<zs[1]?0:z>zs[2]?2:1;return tiles[ix,iz];
        }
        void BuildExit()
        {
            // A continuous collidable road from a measured existing road to the ring.
            Vector3 d=Dir(exitSide),side=Vector3.Cross(Vector3.up,d);float len=Vector3.Distance(exitStart,exitEnd);
            int n=Mathf.Max(2,Mathf.CeilToInt(len/2f));var v=new Vector3[(n+1)*2];var uv=new Vector2[v.Length];var tri=new int[n*6];
            for(int i=0;i<=n;i++)
            {
                float along=len*i/n;Vector3 c=exitStart+d*along;c.y=Mathf.Lerp(baseY+.045f,Y(exitEnd.x,exitEnd.z)+RoadLift,Mathf.SmoothStep(0,1,along/Mathf.Max(1,len)));
                v[2*i]=c-side*6f;v[2*i+1]=c+side*6f;uv[2*i]=new Vector2(0,along/6);uv[2*i+1]=new Vector2(1,along/6);
                if(i<n){int a=2*i,k=6*i;tri[k]=a;tri[k+1]=a+2;tri[k+2]=a+1;tri[k+3]=a+1;tri[k+4]=a+2;tri[k+5]=a+3;}
            }
            var mesh=new Mesh{name="CityExitRoad"};mesh.vertices=v;mesh.triangles=tri;mesh.uv=uv;mesh.RecalculateNormals();mesh.RecalculateBounds();
            // Ensure top faces are upward for one-sided mesh collider raycasts.
            if(mesh.normals[0].y<0){for(int i=0;i<tri.Length;i+=3){int tmp=tri[i+1];tri[i+1]=tri[i+2];tri[i+2]=tmp;}mesh.triangles=tri;mesh.RecalculateNormals();}
            AssetDatabase.CreateAsset(mesh,folder+"/CityExitRoad.asset");var go=new GameObject("CityExitRoad_Collider");go.transform.SetParent(root,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=asphalt;go.AddComponent<MeshCollider>().sharedMesh=mesh;go.isStatic=true;
            for(float a=8;a<len-5;a+=12){var p=exitStart+d*a;var dash=Prim(go.transform,"Exit dash",PrimitiveType.Cube,paint,new Vector3(p.x,Mathf.Lerp(baseY+.045f,Y(exitEnd.x,exitEnd.z)+RoadLift,Mathf.SmoothStep(0,1,a/len))+.035f,p.z),new Vector3(.22f,.035f,4),false);dash.transform.rotation=Quaternion.LookRotation(d);}
        }
        void BuildRoadNetwork()
        {
            var rects=new List<Rect>();var xx=new SortedSet<float>();var zz=new SortedSet<float>();
            for(int i=0;i<roads.Count;i++)
            {
                if(i==4)continue; // city exit has its own measured ramp
                var r=roads[i];bool horizontal=Mathf.Abs(r.x-r.z)>Mathf.Abs(r.y-r.w);
                var rect=Rect.MinMaxRect(Mathf.Min(r.x,r.z)-(horizontal?0:RoadHalf),Mathf.Min(r.y,r.w)-(horizontal?RoadHalf:0),Mathf.Max(r.x,r.z)+(horizontal?0:RoadHalf),Mathf.Max(r.y,r.w)+(horizontal?RoadHalf:0));
                rects.Add(rect);xx.Add(rect.xMin);xx.Add(rect.xMax);zz.Add(rect.yMin);zz.Add(rect.yMax);
            }
            var xsRoad=new List<float>(xx);var zsRoad=new List<float>(zz);
            var verts=new List<Vector3>();var tri=new List<int>();var uv=new List<Vector2>();
            for(int iz=0;iz<zsRoad.Count-1;iz++)for(int ix=0;ix<xsRoad.Count-1;ix++)
            {
                float x0=xsRoad[ix],x1=xsRoad[ix+1],z0=zsRoad[iz],z1=zsRoad[iz+1];
                if(x1-x0<.001f||z1-z0<.001f)continue;
                var center=new Vector2((x0+x1)*.5f,(z0+z1)*.5f);
                if(!rects.Exists(r=>r.Contains(center)))continue;
                int nx=Mathf.Max(1,Mathf.CeilToInt((x1-x0)/3)),nz=Mathf.Max(1,Mathf.CeilToInt((z1-z0)/3)),first=verts.Count;
                for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)
                {
                    float wx=Mathf.Lerp(x0,x1,x/(float)nx),wz=Mathf.Lerp(z0,z1,z/(float)nz);
                    verts.Add(new Vector3(wx,Y(wx,wz)+RoadLift,wz));uv.Add(new Vector2(wx*.1f,wz*.1f));
                }
                for(int z=0;z<nz;z++)for(int x=0;x<nx;x++){int a=first+z*(nx+1)+x,b=a+nx+1;tri.Add(a);tri.Add(b);tri.Add(a+1);tri.Add(a+1);tri.Add(b);tri.Add(b+1);}
            }
            var mesh=new Mesh{name="Connected asphalt network",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};mesh.SetVertices(verts);mesh.SetTriangles(tri,0);mesh.SetUVs(0,uv);mesh.RecalculateNormals();mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,folder+"/ConnectedRoads.asset");var go=new GameObject("ConnectedRoads_V70");go.transform.SetParent(root,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=asphalt;asphalt.mainTexture=layers[5].diffuseTexture;asphalt.color=Color.white;EditorUtility.SetDirty(asphalt);regionalRoadCollider=go.AddComponent<MeshCollider>();regionalRoadCollider.sharedMesh=mesh;go.isStatic=true;
        }
        void BuildHighwayDetails()
        {
            var par=new GameObject("NationalHighway_V70_Details").transform;par.SetParent(root,false);
            foreach(var r in highwayLinks)
            {
                Vector2 a=new Vector2(r.x,r.y),b=new Vector2(r.z,r.w),dir=(b-a).normalized,side=Vector2.Perpendicular(dir);
                float len=Vector2.Distance(a,b);
                for(float d=8;d<len-7;d+=13)
                {
                    Vector2 p=a+dir*d;if(AtJunction(p,r))continue;
                    foreach(float sign in new[]{-1f,1f})
                    {
                        Vector2 e=p+side*(RoadHalf-.8f)*sign;
                        var dash=Prim(par,"Highway edge line",PrimitiveType.Cube,paint,new Vector3(e.x,Y(e.x,e.y)+RoadLift+.04f,e.y),new Vector3(.16f,.03f,9f),false);
                        dash.transform.rotation=Quaternion.LookRotation(new Vector3(dir.x,0,dir.y));
                        if(((int)d)%3==0){Vector2 q=p+side*(RoadHalf+2.3f)*sign;if(RoadDist(q.x,q.y)>RoadHalf+1f)GroundBox(par,"Reflector post",stone,q.x,q.y,.22f,1.1f,.22f,false);}
                    }
                }
                if(len>38f)
                {
                    var q=(a+b)*.5f+side*(RoadHalf+4f);
                    if(RoadDist(q.x,q.y)>RoadHalf+2f)
                    {
                        float y=Y(q.x,q.y);Box(par,"Highway sign post",metal,q.x,y+1.8f,q.y,.23f,3.6f,.23f,false);
                        var board=Prim(par,"National highway sign",PrimitiveType.Cube,roof,new Vector3(q.x,y+3.9f,q.y),new Vector3(4.7f,1.5f,.18f),false);
                        board.transform.rotation=Quaternion.LookRotation(new Vector3(dir.x,0,dir.y));
                        var text=new GameObject("QL 01");text.transform.SetParent(board.transform,false);text.transform.localPosition=new Vector3(0,0,-.61f);text.transform.localRotation=Quaternion.identity;text.transform.localScale=new Vector3(1f/4.7f,1f/1.5f,1f/.18f);
                        var label=text.AddComponent<TextMesh>();label.text="QUOC LO 01";label.fontSize=44;label.characterSize=.14f;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;label.color=Color.white;
                    }
                }
            }
        }
        Vector3[] MakeHighwayLane(bool clockwise)
        {
            // Right-hand lanes, rounded corners. Same outer rectangle as the road centerlines.
            Vector2[] corners={centers[7],centers[3],centers[4],centers[5]};
            if(!clockwise)Array.Reverse(corners);
            var route=new List<Vector2>();const float laneOffset=3.5f, radius=5.5f;
            var entry=new Vector2[4];var exit=new Vector2[4];var mid=new Vector2[4];
            for(int i=0;i<4;i++)
            {
                Vector2 cur=corners[i],prev=corners[(i+3)%4],next=corners[(i+1)%4];
                Vector2 incoming=(cur-prev).normalized,outgoing=(next-cur).normalized;
                Vector2 rightIn=new Vector2(incoming.y,-incoming.x),rightOut=new Vector2(outgoing.y,-outgoing.x);
                mid[i]=cur+(rightIn+rightOut)*laneOffset;
                entry[i]=mid[i]-incoming*radius;exit[i]=mid[i]+outgoing*radius;
            }
            for(int i=0;i<4;i++)
            {
                for(int j=0;j<=6;j++){float t=j/6f;route.Add((1-t)*(1-t)*entry[i]+2*(1-t)*t*mid[i]+t*t*exit[i]);}
                Vector2 a=exit[i],b=entry[(i+1)%4];int n=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)/7f));
                for(int j=1;j<n;j++)route.Add(Vector2.Lerp(a,b,j/(float)n));
            }
            var pts=new Vector3[route.Count];for(int i=0;i<pts.Length;i++){var p=route[i];pts[i]=new Vector3(p.x,Y(p.x,p.y)+RoadLift,p.y);}
            return pts;
        }
        void BuildHighwayTraffic()
        {
            var par=new GameObject("NationalHighway_Traffic_V70").transform;par.SetParent(root,false);
            string[] models={"Car_06","Car_13","Car_16","Car_19","Van","Futuristic_Car_1"};
            int created=0;
            for(int side=0;side<2;side++)
            {
                var route=MakeHighwayLane(side==0);
                bool routeValid=true;
                foreach(var q in route)
                    if(!regionalRoadCollider.Raycast(new Ray(q+Vector3.up*3,Vector3.down),out var hit,6)||Mathf.Abs(hit.point.y-q.y)>.35f){routeValid=false;break;}
                if(!routeValid){Debug.LogWarning("[V7.0] Lane validation failed; skipping traffic for one direction, road remains available.");continue;}
                // Even distance along the circuit rather than one car per waypoint (curves have more points).
                var lengths=new float[route.Length+1];for(int i=0;i<route.Length;i++)lengths[i+1]=lengths[i]+Vector3.Distance(route[i],route[(i+1)%route.Length]);
                int count=Mathf.Clamp(Mathf.FloorToInt(lengths[route.Length]/55f),4,14);
                for(int i=0;i<count;i++)
                {
                    float dist=(i+.5f+side*.19f)*lengths[route.Length]/count;int at=0;
                    while(at+1<route.Length && lengths[at+1]<dist)at++;
                    Vector3 pos=route[at],dir=Vector3.ProjectOnPlane(route[(at+1)%route.Length]-pos,Vector3.up).normalized;
                    if(dir.sqrMagnitude<.5f)continue;
                    if(Vector3.Angle(dir,Vector3.ProjectOnPlane(pos-route[(at+route.Length-1)%route.Length],Vector3.up))>15f)continue;
                    bool valid=true;foreach(float o in new[]{-1.3f,0f,1.3f}){
                        Vector3 q=pos+Vector3.Cross(Vector3.up,dir)*o;
                        if(!regionalRoadCollider.Raycast(new Ray(q+Vector3.up*3,Vector3.down),out var h,6)||Mathf.Abs(h.point.y-q.y)>.35f){valid=false;break;}
                    }
                    if(!valid)continue;
                    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Cartoon_City_Free/Prefabs/Cars/"+models[(i+side)%models.Length]+".prefab");
                    if(prefab==null)continue;var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,par);if(go==null)continue;
                    go.name="HighwayCar_"+created;go.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(dir));
                    var rr=go.GetComponentsInChildren<Renderer>();if(rr.Length==0){Object.DestroyImmediate(go);continue;}
                    Bounds b=rr[0].bounds;foreach(var ren in rr)b.Encapsulate(ren.bounds);
                    go.transform.position+=new Vector3(pos.x-b.center.x,pos.y+.035f-b.min.y,pos.z-b.center.z);
                    foreach(var t in go.GetComponentsInChildren<Transform>(true))GameObjectUtility.SetStaticEditorFlags(t.gameObject,0);
                    var traffic=go.GetComponent<TrafficCar>();if(traffic==null)traffic=go.AddComponent<TrafficCar>();traffic.laneRoute=route;traffic.laneStart=at;
                    var modifier=go.GetComponent<NavMeshModifier>();if(modifier==null)modifier=go.AddComponent<NavMeshModifier>();modifier.ignoreFromBuild=true;
                    created++;
                }
            }
            Debug.Log("[V7.0] Highway links added: "+highwayLinks.Count+"; route traffic models: "+created);
        }
        void ValidateRoadNetwork()
        {
            int count=0;
            for(int i=0;i<roads.Count;i++)
            {
                if(i==4)continue;
                var r=roads[i];var a=new Vector2(r.x,r.y);var b=new Vector2(r.z,r.w);var side=Vector2.Perpendicular((b-a).normalized);
                int n=Mathf.Max(2,Mathf.CeilToInt(Vector2.Distance(a,b)/12));
                for(int j=1;j<n;j++)foreach(float offset in new[]{-5f,0f,5f})
                {
                    var p=Vector2.Lerp(a,b,j/(float)n)+side*offset;float y=Y(p.x,p.y);
                    if(!regionalRoadCollider.Raycast(new Ray(new Vector3(p.x,y+3,p.y),Vector3.down),out var hit,6)||hit.point.y<y-.03f||hit.point.y>y+.40f)
                        throw new InvalidOperationException("Đường nối không khớp Terrain tại "+p);
                    count++;
                }
            }
            Debug.Log("[V7.0] Road collider samples: "+count);
        }
        void ValidateWorld()
        {
            int checks=0;
            for(int iz=0;iz<3;iz++)for(int ix=0;ix<3;ix++)
            {
                var data=tiles[ix,iz].terrainData;
                if(data.terrainLayers.Length!=3||data.terrainLayers[0]!=layers[TileGround(ix,iz)])throw new InvalidOperationException("Sai vật liệu vùng "+ix+","+iz);
                if(data.terrainLayers[0].diffuseTexture==null)throw new InvalidOperationException("Thiếu texture vùng "+ix+","+iz);
            }
            foreach(var t in tiles)
            {
                var col=t.GetComponent<TerrainCollider>();if(col==null||!col.enabled||col.terrainData!=t.terrainData)throw new InvalidOperationException("TerrainCollider thiếu hoặc sai dữ liệu: "+t.name);
                var p=t.GetPosition();var sz=t.terrainData.size;
                foreach(float u in new[]{.15f,.5f,.85f})foreach(float v in new[]{.15f,.5f,.85f})
                {
                    float x=p.x+sz.x*u,z=p.z+sz.z*v,y=Y(x,z);
                    if(!col.Raycast(new Ray(new Vector3(x,y+5,z),Vector3.down),out var h,10)||Mathf.Abs(h.point.y-y)>.3f)throw new InvalidOperationException("Collider không khớp mặt đất: "+t.name);
                    checks++;
                }
            }
            var exitCollider=root.Find("CityExitRoad_Collider").GetComponent<MeshCollider>();
            var middle=(exitStart+exitEnd)*.5f;
            if(!exitCollider.Raycast(new Ray(middle+Vector3.up*5,Vector3.down),out var exitHit,10)||Mathf.Abs(exitHit.point.y-baseY)>.35f)throw new InvalidOperationException("Đường nối thành phố không có mặt va chạm đúng cao độ.");
            foreach(var c in cityRoads)
            {
                var b=c.bounds;
                if(TryRoadHit(c,b.center.x,b.center.z,out var h)&&Y(b.center.x,b.center.z)>h.point.y+.04f)
                    throw new InvalidOperationException("Nền lấn lên mặt đường gốc: "+c.name);
            }
            ValidateRoadNetwork();
            for(int i=0;i<centers.Count;i++)
            {
                var marker=root.Find(CityExpansion.DistrictNames[i]+"/RegionArrival_"+i);
                if(marker==null)throw new InvalidOperationException("Thiếu điểm đến vùng "+i);
                var p=marker.position;var c=TileAt(p.x,p.z).GetComponent<TerrainCollider>();
                if(!c.Raycast(new Ray(p+Vector3.up*4,Vector3.down),out var h,8)||Mathf.Abs(h.point.y-p.y)>.3f)throw new InvalidOperationException("Điểm đến không trên terrain vùng "+i);
            }
            Debug.Log($"[V7.0] {checks} kiểm tra raycast collider + 8 điểm đến thành công.");
        }
        // Periodic noise produces seamless textures even at tile borders.
        static float TileNoise(float x,float y,int freq,float seed)
        {
            float a=Mathf.PerlinNoise(x*freq+seed,y*freq+seed);
            float b=Mathf.PerlinNoise((x-1)*freq+seed,y*freq+seed);
            float c=Mathf.PerlinNoise(x*freq+seed,(y-1)*freq+seed);
            float d=Mathf.PerlinNoise((x-1)*freq+seed,(y-1)*freq+seed);
            return Mathf.Lerp(Mathf.Lerp(a,b,x),Mathf.Lerp(c,d,x),y);
        }
        TerrainLayer Layer(string name,Color lo,Color hi)
        {
            const int n=128;
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,true){name=name,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};
            var pixels=new Color[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float u=x/(float)n,v=y/(float)n;
                float broad=TileNoise(u,v,5,17),fine=TileNoise(u,v,37,79);
                float f=Mathf.Clamp01(broad*.65f+fine*.35f);
                if(name=="Sand")f=Mathf.Clamp01(f*.65f+.35f*(.5f+.5f*Mathf.Sin((u*7+v*2+TileNoise(u,v,3,29)*.45f)*Mathf.PI*2)));
                if(name=="Mountain")f=Mathf.Pow(Mathf.Clamp01(f*1.45f),2f);
                if(name=="Crops")f=Mathf.Lerp(.12f,.93f,Mathf.SmoothStep(0,1,(Mathf.Sin(u*12*Mathf.PI*2)+.25f)*1.3f))*.8f+fine*.2f;
                if(name=="Snow")f=Mathf.Clamp01(.38f+broad*.5f+fine*.12f);
                if(name=="Road")f=.45f+fine*.4f;
                if(name=="City") {float a=Mathf.Repeat(u*4,1),b=Mathf.Repeat(v*4,1);f=(a<.025f||b<.025f)?.15f:.45f+fine*.25f;}
                pixels[y*n+x]=Color.Lerp(lo,hi,f);
            }
            tex.SetPixels(pixels);tex.Apply(true);AssetDatabase.CreateAsset(tex,folder+"/Tex_"+name+".asset");
            var layer=new TerrainLayer{diffuseTexture=tex,tileSize=new Vector2(name=="Crops"?16:8,name=="Crops"?16:8),name=name};AssetDatabase.CreateAsset(layer,folder+"/"+name+".terrainlayer");return layer;
        }
        float Y(float x,float z){var t=TileAt(x,z);return t.SampleHeight(new Vector3(x,0,z))+t.GetPosition().y;}
        Material Mat(string n,Color c,float smooth=.15f){var sh=Shader.Find("Universal Render Pipeline/Lit");if(sh==null)sh=Shader.Find("Standard");var m=new Material(sh){name=n,color=c,enableInstancing=true};if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smooth);AssetDatabase.CreateAsset(m,folder+"/"+n+".mat");mats.Add(m);return m;}
        void Palette(){asphalt=Mat("Asphalt",new Color(.17f,.19f,.22f));paint=Mat("Paint",new Color(.96f,.91f,.74f));pavement=Mat("Pavement",new Color(.62f,.65f,.65f));glass=Mat("Glass",new Color(.19f,.46f,.67f),.75f);stone=Mat("Stone",new Color(.81f,.78f,.68f));roof=Mat("Roof",new Color(.24f,.31f,.38f));metal=Mat("Metal",new Color(.53f,.59f,.62f),.5f);trunk=Mat("Trunk",new Color(.35f,.22f,.13f));leaf=Mat("Leaf",new Color(.29f,.56f,.22f));fir=Mat("Fir",new Color(.14f,.34f,.21f));ice=Mat("Ice",new Color(.92f,.96f,1));rock=Mat("Rock",new Color(.47f,.46f,.44f));sand=Mat("Sandstone",new Color(.80f,.59f,.33f));red=Mat("Red",new Color(.67f,.29f,.19f));water=Mat("Water",new Color(.18f,.58f,.75f),.8f); leafLight=Mat("Leaf sunlight",new Color(.38f,.64f,.20f));leafDark=Mat("Deep forest",new Color(.10f,.30f,.14f));blossom=Mat("Flower accent",new Color(.85f,.30f,.22f));fieldGold=Mat("Harvest",new Color(.79f,.63f,.27f));warmLight=Mat("Street lamp warm",new Color(1f,.86f,.55f));if(warmLight.HasProperty("_EmissionColor")){warmLight.EnableKeyword("_EMISSION");warmLight.SetColor("_EmissionColor",new Color(1f,.76f,.33f)*.9f);} cone=MakeCone();}
        Mesh MakeCone(){const int n=9;var v=new Vector3[n+2];v[n]=Vector3.up;v[n+1]=Vector3.zero;var t=new int[n*6];for(int i=0;i<n;i++){float a=i*2*Mathf.PI/n;v[i]=new Vector3(Mathf.Cos(a)*.5f,0,Mathf.Sin(a)*.5f);int j=(i+1)%n;t[i*6]=i;t[i*6+1]=n;t[i*6+2]=j;t[i*6+3]=i;t[i*6+4]=j;t[i*6+5]=n+1;}var m=new Mesh{name="FirCone"};m.vertices=v;m.triangles=t;m.RecalculateNormals();m.RecalculateBounds();AssetDatabase.CreateAsset(m,folder+"/FirCone.asset");return m;}
        GameObject Prim(Transform par,string name,PrimitiveType type,Material mat,Vector3 pos,Vector3 scale,bool col){var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(par,false);go.transform.position=pos;go.transform.localScale=scale;go.GetComponent<Renderer>().sharedMaterial=mat;if(!col)Object.DestroyImmediate(go.GetComponent<Collider>());go.isStatic=true;return go;}
        void Box(Transform par,string name,Material mat,float x,float y,float z,float w,float h,float d,bool col=false)=>Prim(par,name,PrimitiveType.Cube,mat,new Vector3(x,y,z),new Vector3(w,h,d),col);
        float FootprintTop(float x,float z,float w,float d,out float bottom)
        {
            float top=Y(x,z);bottom=top;
            for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++) {float y=Y(x+a*w*.5f,z+b*d*.5f);top=Mathf.Max(top,y);bottom=Mathf.Min(bottom,y);}
            return top;
        }
        void GroundBox(Transform par,string name,Material mat,float x,float z,float w,float h,float d,bool col=true)
        {
            float y=FootprintTop(x,z,w,d,out float low);
            if(y-low>.08f)Box(par,"Slope foundation",pavement,x,(y+low)*.5f-.1f,z,w+.1f,y-low+.2f,d+.1f,col);
            Box(par,name,mat,x,y+h*.5f,z,w,h,d,col);
        }
        void Tree(Transform par,float x,float z,bool snowy,bool tropical)
        {
            float y=Y(x,z),h=(snowy?5:tropical?7:4)+(float)rnd.NextDouble()*3;
            float spread=snowy?3.8f:tropical?5.8f:4.4f;
            Box(par,"Trunk",trunk,x,y+h*.42f,z,.55f,h*.84f,.55f,true);
            if(snowy)
            {
                for(int i=0;i<3;i++)
                {
                    var go=new GameObject("Fir canopy");go.transform.SetParent(par,false);go.transform.position=new Vector3(x,y+h*.35f+i*h*.2f,z);
                    float w=spread*(1-i*.22f);go.transform.localScale=new Vector3(w,h*.58f,w);go.AddComponent<MeshFilter>().sharedMesh=cone;go.AddComponent<MeshRenderer>().sharedMaterial=fir;go.isStatic=true;
                    var cap=new GameObject("Snow on fir");cap.transform.SetParent(par,false);cap.transform.position=go.transform.position+Vector3.up*h*.24f;cap.transform.localScale=new Vector3(w*.58f,h*.34f,w*.58f);cap.AddComponent<MeshFilter>().sharedMesh=cone;cap.AddComponent<MeshRenderer>().sharedMaterial=ice;cap.isStatic=true;
                }
            }
            else
            {
                Prim(par,"Canopy",PrimitiveType.Sphere,tropical?leafDark:leaf,new Vector3(x,y+h*.87f,z),new Vector3(spread,h*.70f,spread),false);
                Prim(par,"Sunlit canopy",PrimitiveType.Sphere,leafLight,new Vector3(x+spread*.21f,y+h,z+spread*.12f),new Vector3(spread*.67f,h*.48f,spread*.67f),false);
                if(tropical)Prim(par,"Forest crown",PrimitiveType.Sphere,leaf,new Vector3(x-spread*.24f,y+h*.78f,z-spread*.15f),new Vector3(spread*.72f,h*.46f,spread*.72f),false);
            }
        }
        void Tower(Transform par,float x,float z,int k,int ix){float w=24,d=22;float h=k==0?28+rnd.Next(0,27):k==1?10+rnd.Next(0,9):12;float y=FootprintTop(x,z,w+2,d+2,out float low);Box(par,"Foundation",pavement,x,(y+low)*.5f-.16f,z,w+2,y-low+.5f,d+2,true);Box(par,"Building",k==2?metal:stone,x,y+h*.5f+.08f,z,w,h,d,true);Box(par,"Roof",k==1?leaf:roof,x,y+h+.4f,z,w+.5f,.7f,d+.5f);for(float a=3;a<h-1;a+=3.8f){Box(par,"Windows",glass,x,y+a,z-d*.5f-.08f,w*.84f,1.6f,.18f);Box(par,"Windows",glass,x,y+a,z+d*.5f+.08f,w*.84f,1.6f,.18f);Box(par,"Windows",glass,x-w*.5f-.08f,y+a,z,.18f,1.6f,d*.84f);Box(par,"Windows",glass,x+w*.5f+.08f,y+a,z,.18f,1.6f,d*.84f);}Box(par,"Entrance",roof,x,y+1.5f,z-d*.5f-.12f,4,3,.22f);}

        void GroundedPrefab(Transform par,string prefabName,float x,float z,float footprint,int k)
        {
            string path="Assets/ithappy/Cartoon_City_Free/Prefabs/Buildings/"+prefabName+".prefab";
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(prefab==null){Tower(par,x,z,k,0);return;}
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,par);
            if(go==null){Tower(par,x,z,k,0);return;}
            go.transform.position=new Vector3(x,Y(x,z),z);go.transform.rotation=Quaternion.identity;
            Bounds BoundsOf(){var rr=go.GetComponentsInChildren<Renderer>();if(rr.Length==0)return new Bounds(go.transform.position,Vector3.one);var b=rr[0].bounds;foreach(var r in rr)b.Encapsulate(r.bounds);return b;}
            var bounds=BoundsOf();float scale=footprint/Mathf.Max(1,Mathf.Max(bounds.size.x,bounds.size.z));go.transform.localScale*=scale;
            bounds=BoundsOf();float y=FootprintTop(x,z,bounds.size.x,bounds.size.z,out float low);go.transform.position+=new Vector3(x-bounds.center.x,y+.12f-bounds.min.y,z-bounds.center.z);bounds=BoundsOf();
            Box(par,"Level foundation",pavement,x,(y+low)*.5f-.13f,z,bounds.size.x+1,y-low+.5f,bounds.size.z+1,true);
            bool hasSolid=false;foreach(var existing in go.GetComponentsInChildren<Collider>())if(existing.enabled&&!existing.isTrigger)hasSolid=true;
            if(!hasSolid){var col=go.AddComponent<BoxCollider>();col.center=go.transform.InverseTransformPoint(bounds.center);var ls=go.transform.lossyScale;col.size=new Vector3(bounds.size.x/Mathf.Abs(ls.x),bounds.size.y/Mathf.Abs(ls.y),bounds.size.z/Mathf.Abs(ls.z));}
            go.isStatic=true;
        }
        void Cabin(Transform par,float x,float z,Material wall,bool snowy)
        {
            float y=FootprintTop(x,z,10,8,out _);GroundBox(par,"Cabin",wall,x,z,10,5,8);
            Box(par,"Roof",snowy?ice:roof,x,y+5.3f,z,11,.6f,9);Box(par,"Door",trunk,x,y+1.2f,z-4.03f,1.6f,2.4f,.12f);Box(par,"Window",glass,x+3,y+2.8f,z-4.05f,1.8f,1.4f,.12f);
        }
        bool AtJunction(Vector2 p,Vector4 r)
        {
            var dir=new Vector2(r.z-r.x,r.w-r.y).normalized;
            foreach(var other in roads)
            {
                var a=new Vector2(other.x,other.y);var v=new Vector2(other.z-other.x,other.w-other.y);
                if(v.sqrMagnitude<.01f||Mathf.Abs(Vector2.Dot(dir,v.normalized))>.5f)continue;
                float t=Mathf.Clamp01(Vector2.Dot(p-a,v)/v.sqrMagnitude);
                if(Vector2.Distance(p,a+v*t)<RoadHalf+3)return true;
            }
            return false;
        }
        bool SafeLot(float x,float z,int k,float clearance)
        {
            if(x<minX+clearance||x>minX+width-clearance||z<minZ+clearance||z>minZ+depth-clearance)return false;
            if(TileRegion[x<xs[1]?0:x>xs[2]?2:1,z<zs[1]?0:z>zs[2]?2:1]!=k)return false;
            return RoadDist(x,z)>RoadHalf+clearance && CityDist(x,z)>clearance+8;
        }
        void DetailDistrict(Transform par,Vector2 c,int k)
        {
            // Larger outer neighborhoods, kept clear of the original 100m street grid.
            foreach(int a in new[]{-1,1})foreach(int b in new[]{-1,1})
            {
                float x=c.x+a*140,z=c.y+b*140;
                if(!SafeLot(x,z,k,24))continue;
                if(k==0)GroundedPrefab(par,a==b?"Regular_Building_TwistedTower_Large":"Eco_Building_Grid",x,z,34,k);
                else if(k==1)
                {
                    GroundBox(par,"Park paths",pavement,x,z,32,.12f,32,false);
                    for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)Tree(par,x+i*11,z+j*11,false,false);
                    GroundBox(par,"Park flower bed",blossom,x,z,8,.35f,8,false);
                    GroundBox(par,"Park fountain basin",stone,x,z,5,.65f,5,true);
                    float y=FootprintTop(x,z,5,5,out _);Box(par,"Fountain water",water,x,y+.68f,z,4,.06f,4);
                }
                else
                {
                    GroundBox(par,"Logistics warehouse",metal,x,z,34,11,25);
                    float y=FootprintTop(x,z,34,25,out _);Box(par,"Warehouse roof",roof,x,y+11.3f,z,35,.6f,26);
                    for(int i=-1;i<=1;i++)GroundBox(par,"Freight container",i==0?roof:red,x+i*10,z+20,8,3,4);
                }
            }
            for(int i=-2;i<=2;i++)foreach(int side in new[]{-1,1})
            {
                float x=c.x+side*13,z=c.y+i*38;
                if(!SafeLot(x,z,k,1.5f))continue;
                float y=Y(x,z);Box(par,"Street lamp",metal,x,y+2.8f,z,.24f,5.6f,.24f);
                Box(par,"Lamp arm",metal,x-side*1.25f,y+5.45f,z,2.5f,.18f,.18f);
                Box(par,"Lamp head",warmLight,x-side*2.2f,y+5.35f,z,1,.20f,.5f);
            }
        }
        void DetailNature(Transform par,Vector2 c,int k)
        {
            // Small fixed landmarks away from main lanes. Natural ground remains the actual TerrainCollider.
            foreach(int a in new[]{-1,1})foreach(int b in new[]{-1,1})
            {
                float x=c.x+a*100,z=c.y+b*100;
                if(!SafeLot(x,z,k,18))continue;
                if(k==3){Cabin(par,x,z,a==b?stone:red,true);Tree(par,x+10,z+9,true,false);}
                if(k==5)
                {
                    for(int i=-2;i<=2;i++)
                    {
                        float fx=x+i*5;
                        if(SafeLot(fx,z,k,7))for(int j=-2;j<=2;j++)GroundBox(par,"Crop rows",fieldGold,fx,z+j*4,3,.22f,3,false);
                    }
                    Cabin(par,x,z+17,red,false);
                }
                if(k==6){Tree(par,x,z,false,true);Tree(par,x+9,z+8,false,true);Tree(par,x-8,z-9,false,true);}
                if(k==7 && Vector2.Distance(new Vector2(x,z),c)<155)Cabin(par,x,z,sand,false);
            }
        }
        void BuildRegions()
        {
            var labels=CityExpansion.DistrictNames;
            for(int k=0;k<centers.Count;k++)
            {
                var c=centers[k];var par=new GameObject(labels[k]).transform;par.SetParent(root,false);
                var mark=new GameObject("RegionArrival_"+k).transform;mark.SetParent(par,false);mark.position=new Vector3(c.x,Y(c.x,c.y-35),c.y-35);
                if(k<3)
                {
                    for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                    {
                        if(k==0){GroundedPrefab(par,(i==j?"Regular_Building_TwistedTower_Large":"Eco_Building_Grid"),c.x+i*34,c.y+j*34,31,k);Tower(par,c.x+i*66,c.y+j*61,k,j);}
                        else if(k==1){GroundedPrefab(par,(i==j?"Eco_Building_Terrace":"Eco_Building_Slope"),c.x+i*35,c.y+j*35,29,k);Tower(par,c.x+i*66,c.y+j*62,k,j);}
                        else {Tower(par,c.x+i*36,c.y+j*34,k,i);GroundBox(par,"Warehouse",metal,c.x+i*67,c.y+j*63,22,10,26);}
                    }
                    for(int j=-3;j<=3;j++)if(j!=0){Tree(par,c.x+j*24,c.y+14,false,false);Tree(par,c.x+j*24,c.y-14,false,false);}
                    DetailDistrict(par,c,k);
                }
                else
                {
                    int count=k==6?380:k==3?220:k==4?135:k==5?110:75;
                    var positions=new List<Vector2>();
                    for(int i=0;i<count*2 && positions.Count<count;i++)
                    {
                        float radius=k==7?135:225;
                        float x=c.x+(float)(rnd.NextDouble()-.5)*radius*2,z=c.y+(float)(rnd.NextDouble()-.5)*radius*2;
                        if(!SafeLot(x,z,k,12)||(Mathf.Abs(x-c.x)<58&&Mathf.Abs(z-c.y)<58)||(Mathf.Abs(Mathf.Abs(x-c.x)-100)<23&&Mathf.Abs(Mathf.Abs(z-c.y)-100)<30))continue;
                        var v=new Vector2(x,z);if(positions.Exists(a=>(a-v).sqrMagnitude<25))continue;
                        var t=TileAt(x,z);var pos=t.GetPosition();var size=t.terrainData.size;
                        if(t.terrainData.GetSteepness((x-pos.x)/size.x,(z-pos.z)/size.z)>33)continue;
                        positions.Add(v);
                        if(k==7){float h=2+(float)rnd.NextDouble()*2.8f;GroundBox(par,"Cactus",fir,x,z,.8f,h,.8f); if(i%9==0) GroundBox(par,"DuneRock",sand,x+2,z+2,5,2.2f,4);} 
                        else if(k==4){float sz=4+(float)rnd.NextDouble()*10;Prim(par,"Boulder",PrimitiveType.Sphere,rock,new Vector3(x,Y(x,z)+sz*.32f,z),new Vector3(sz,sz*.8f,sz),true); if(i%8==0) Tree(par,x+3,z+2,true,false);} 
                        else if(k==5){if(i%4==0)Tree(par,x,z,false,false);else if(i%4==1) GroundBox(par,"Hay bale",sand,x,z,3,1.5f,2); else GroundBox(par,"CropPlot",leaf,x,z,6,.25f,5);} 
                        else Tree(par,x,z,k==3,k==6);
                    }
                    if(k==5){Cabin(par,c.x+32,c.y+32,red,false); GroundBox(par,"Barn",red,c.x-28,c.y+28,18,8,14);} 
                    if(k==3){Cabin(par,c.x+28,c.y-30,stone,true);Cabin(par,c.x-28,c.y-30,red,true); GroundBox(par,"FrozenLake",water,c.x-42,c.y+36,28,.3f,18,false);} 
                    if(k==4){Cabin(par,c.x-30,c.y-32,stone,false); GroundBox(par,"Cliff lodge",stone,c.x+40,c.y+34,16,8,14);} 
                    if(k==6){Cabin(par,c.x-30,c.y-32,trunk,false); GroundBox(par,"JungleLake",water,c.x+40,c.y+40,24,.3f,16,false); GroundBox(par,"JungleHut",red,c.x+20,c.y-24,12,6,10);} 
                    if(k==7){Cabin(par,c.x+28,c.y+32,sand,false); GroundBox(par,"Oasis",water,c.x-35,c.y+36,18,.25f,12,false);}
                    DetailNature(par,c,k);
                }
                // Landmark signs visible from the road. Keep outside the driving corridor.
                float sx=c.x+13,sz0=c.y-28,sy=Y(sx,sz0);
                Box(par,"Sign post",metal,sx,sy+1.8f,sz0,.22f,3.6f,.22f,true);
                Box(par,"Region sign",roof,sx,sy+3.7f,sz0,5.5f,1.8f,.18f);
                var sign=new GameObject("Region label");sign.transform.SetParent(par,false);sign.transform.position=new Vector3(sx,sy+3.7f,sz0-.11f);
                var label=sign.AddComponent<TextMesh>();label.text=labels[k];label.fontSize=44;label.characterSize=.14f;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;label.color=Color.white;
            }
            var roadRoot=new GameObject("Road markings").transform;roadRoot.SetParent(root,false);
            foreach(var r in roads){Vector2 a=new Vector2(r.x,r.y),b=new Vector2(r.z,r.w);float len=Vector2.Distance(a,b);Vector2 dir=(b-a).normalized;
                for(float s=9;s<len-9;s+=14){var p=a+dir*s;if(CityDist(p.x,p.y)<3 || r==roads[4] || AtJunction(p,r))continue;float y=Y(p.x,p.y)+RoadLift;var go=Prim(roadRoot,"Lane dash",PrimitiveType.Cube,paint,new Vector3(p.x,y+.045f,p.y),new Vector3(.22f,.035f,5),false);go.transform.rotation=Quaternion.LookRotation(new Vector3(dir.x,0,dir.y));}}
        }
    }
}
