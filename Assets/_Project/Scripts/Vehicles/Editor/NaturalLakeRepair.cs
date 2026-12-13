using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PoliceChase.Game;
using Object = UnityEngine.Object;

namespace PoliceChase.Vehicles.EditorTools
{
    // Additive V7.4.2 repair. Keep existing rivers, roads, gameplay and original terrain assets.
    public sealed class NaturalLakeRepair
    {
        const string ScenePath = "Assets/_Project/Scripts/Scenes/ok1.unity";
        const string RootName = "NaturalLakes_V742";
        const string Generated = "Assets/_Project/Generated";
        Transform root, world, scenic74, scenic741;
        Terrain[] terrains;
        MeshCollider roads;
        string folder;
        Material water, ice, oasis, stone;
        int serial;
        readonly List<GameObject> hidden = new List<GameObject>();
        readonly List<bool> states = new List<bool>();
        readonly Dictionary<Terrain,TerrainData> initialData = new Dictionary<Terrain,TerrainData>();
        readonly List<string> reports = new List<string>();

        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Công cụ cũ/V7.4.2/Sua ho tu nhien")]
        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog("V7.4.2", "Dung Play truoc.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            if (GameObject.Find(RootName) != null) { EditorUtility.DisplayDialog("V7.4.2", "Da co ho tu nhien. Dung menu Xem ho.", "OK"); return; }
            if (!EditorUtility.DisplayDialog("V7.4.2", "Thay 3 ho hop bang ho dao tren BAN SAO TerrainData. Giu nguyen song, cau, duong va gameplay. Sao luu ok1 truoc khi sua. Tiep tuc?", "Sua ho", "Huy")) return;
            if (!EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene())) return;
            string backup = AssetDatabase.GenerateUniqueAssetPath("Assets/_Project/Scripts/Scenes/ok1_before_V742.unity");
            if (!AssetDatabase.CopyAsset(ScenePath, backup)) { Debug.LogError("[V7.4.2] Backup failed."); return; }
            var tool = new NaturalLakeRepair();
            try { tool.Build(backup); }
            catch (Exception e) { tool.Rollback(); Debug.LogException(e); EditorUtility.DisplayDialog("V7.4.2", "Khong luu duoc ho. Da thu khoi phuc thay doi; xem Console. Ban sao: " + backup, "OK"); }
            finally { EditorUtility.ClearProgressBar(); }
        }

        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Công cụ cũ/V7.4.2/Xem ho tuyet")]
        static void ViewSnow() => FocusLake("FrozenLake");
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Công cụ cũ/V7.4.2/Xem ho rung")]
        static void ViewForest() => FocusLake("JungleLake");
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Công cụ cũ/V7.4.2/Xem oc dao")]
        static void ViewOasis() => FocusLake("Oasis");
        static void FocusLake(string name)
        {
            var g = GameObject.Find(RootName);
            var t = g == null ? null : g.transform.Find(name);
            if (t == null) { EditorUtility.DisplayDialog("V7.4.2", "Ho nay chua duoc tao. Xem bao cao Console.", "OK"); return; }
            Selection.activeGameObject = t.gameObject; SceneView.lastActiveSceneView?.FrameSelected();
        }

        void Build(string backup)
        {
            var w = GameObject.Find("RegionalWorld_V70");
            var a = GameObject.Find("ScenicWorld_V74");
            var b = GameObject.Find("ScenicWorld_V741");
            if (w == null || a == null || b == null) throw new InvalidOperationException("Need V7.0 and V7.4.1 scenery in ok1.");
            world=w.transform; scenic74=a.transform; scenic741=b.transform;
            terrains=world.GetComponentsInChildren<Terrain>();
            var r=world.Find("ConnectedRoads_V70"); roads=r==null?null:r.GetComponent<MeshCollider>();
            if (roads==null || !roads.enabled || terrains.Length==0) throw new InvalidOperationException("Missing V7.0 road or terrain.");
            if (!AssetDatabase.IsValidFolder(Generated)) throw new InvalidOperationException("Missing Generated folder.");
            folder=AssetDatabase.GenerateUniqueAssetPath(Generated+"/NaturalLakes_V742");
            AssetDatabase.CreateFolder(Generated,System.IO.Path.GetFileName(folder));
            root=new GameObject(RootName).transform;
            Palette(); Physics.SyncTransforms();
            string[] names={"FrozenLake","JungleLake","Oasis"}; int success=0;
            for(int i=0;i<names.Length;i++)
            {
                EditorUtility.DisplayProgressBar("V7.4.2",names[i],(i+.2f)/3f);
                if(Repair(names[i],i)) success++;
            }
            if(success==0) throw new InvalidOperationException("No safe lake location. " + string.Join("; ",reports));
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            if(!EditorSceneManager.SaveScene(root.gameObject.scene)) throw new InvalidOperationException("Scene save failed.");
            // No throwing operations after save.
            string msg="Ho tu nhien: "+success+"/3\n"+string.Join("\n",reports)+"\nBackup: "+backup+"\nKiem tra ho va duong, sau do bake NavMesh neu can.";
            Debug.Log("[V7.4.2] "+msg); EditorUtility.DisplayDialog("V7.4.2",msg,"OK");
        }

        void Rollback()
        {
            foreach(var kv in initialData) if(kv.Key!=null) Assign(kv.Key,kv.Value);
            for(int i=0;i<hidden.Count;i++) if(hidden[i]!=null) hidden[i].SetActive(states[i]);
            if(root!=null) Object.DestroyImmediate(root.gameObject);
            if(!string.IsNullOrEmpty(folder)&&AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            Physics.SyncTransforms();
        }
        static void Assign(Terrain t,TerrainData data)
        {
            t.terrainData=data; t.GetComponent<TerrainCollider>().terrainData=data; t.Flush();
            EditorUtility.SetDirty(t); EditorUtility.SetDirty(t.GetComponent<TerrainCollider>());
        }
        void Hide(GameObject g) { hidden.Add(g); states.Add(g.activeSelf); g.SetActive(false); }
        static bool Inside(Transform t,Transform p) => p!=null && (t==p || t.IsChildOf(p));
        static bool Overlap(Bounds a,Bounds b) => a.min.x<b.max.x && a.max.x>b.min.x && a.min.z<b.max.z && a.max.z>b.min.z;
        static float Height(Terrain t,float x,float z) => t.SampleHeight(new Vector3(x,0,z))+t.GetPosition().y;
        static bool Contains(Terrain t,Bounds b,float margin)
        {
            var p=t.GetPosition(); var s=t.terrainData.size;
            return b.min.x>p.x+margin && b.max.x<p.x+s.x-margin && b.min.z>p.z+margin && b.max.z<p.z+s.z-margin;
        }
        bool OnRoad(float x,float z)
        {
            return roads.Raycast(new Ray(new Vector3(x,roads.bounds.max.y+10,z),Vector3.down),out _,roads.bounds.size.y+30);
        }
        // Matches only the foundation created by GroundBox for this exact water slab.
        Transform Foundation(Transform src,Bounds b)
        {
            foreach(Transform ch in src.parent)
            {
                if(ch.name!="Slope foundation") continue;
                var r=ch.GetComponent<Renderer>(); if(r==null) continue;
                var q=r.bounds;
                if(Mathf.Abs(q.center.x-b.center.x)<.12f && Mathf.Abs(q.center.z-b.center.z)<.12f &&
                   Mathf.Abs(q.size.x-b.size.x-.1f)<.15f && Mathf.Abs(q.size.z-b.size.z-.1f)<.15f &&
                   Mathf.Abs(q.max.y-b.min.y)<.25f) return ch;
            }
            return null;
        }
        struct Plan { public Terrain tile; public float x,z,rx,rz,waterY,margin; public Bounds bounds; public int kind; }
        static float Edge(float angle,int kind) => 1f+.065f*Mathf.Sin(3*angle+.9f*kind)+.045f*Mathf.Cos(5*angle+kind);
        static float Radius(Plan p,float x,float z)
        {
            float u=(x-p.x)/p.rx,v=(z-p.z)/p.rz; return Mathf.Sqrt(u*u+v*v)/Edge(Mathf.Atan2(v,u),p.kind);
        }
        bool Repair(string name,int kind)
        {
            Renderer slab=null;
            foreach(var r in world.GetComponentsInChildren<MeshRenderer>()) if(r.name==name && r.enabled) { slab=r; break; }
            var old=scenic74.Find(name+"_V74"); var overlay=scenic741.Find("Lake_"+name+"_V74");
            if(slab==null||old==null||overlay==null) { reports.Add(name+": missing source, skipped"); return false; }
            Bounds b=slab.bounds; Transform foundation=Foundation(slab.transform,b);
            var obstacles=new List<Bounds>();
            foreach(var r in world.GetComponentsInChildren<Renderer>())
            {
                if(!r.enabled) continue;
                if(Inside(r.transform,slab.transform)||Inside(r.transform,foundation)) continue;
                // Combined road mesh bounds cover much of map; check actual road triangles separately.
                if(r.transform==roads.transform) continue;
                obstacles.Add(r.bounds);
            }
            foreach(var r in scenic74.GetComponentsInChildren<Renderer>()) if(r.enabled&&!Inside(r.transform,old)) obstacles.Add(r.bounds);
            foreach(var r in scenic741.GetComponentsInChildren<Renderer>()) if(r.enabled&&!Inside(r.transform,overlay)) obstacles.Add(r.bounds);
            foreach(var r in root.GetComponentsInChildren<Renderer>()) if(r.enabled) obstacles.Add(r.bounds);
            if(!FindPlan(b,kind,obstacles,out Plan p)) { reports.Add(name+": no clear basin, original kept"); return false; }
            Terrain t=p.tile; TerrainData previous=t.terrainData;
            if(!initialData.ContainsKey(t)) initialData.Add(t,previous);
            var data=Object.Instantiate(previous); data.name=previous.name+"_Lake742";
            string asset=AssetDatabase.GenerateUniqueAssetPath(folder+"/Terrain_"+name+".asset");
            AssetDatabase.CreateAsset(data,asset);
            var group=new GameObject(name).transform; group.SetParent(root,false);
            group.position=new Vector3(p.x,p.waterY,p.z);
            int startHidden=hidden.Count, startMesh=serial;
            try
            {
                Carve(p,data); Assign(t,data); Physics.SyncTransforms();
                Validate(p);
                BuildWater(group,p,kind==0?ice:kind==2?oasis:water);
                BuildShore(group,p,obstacles);
                Hide(slab.gameObject); if(foundation!=null) Hide(foundation.gameObject); Hide(old.gameObject); Hide(overlay.gameObject);
                reports.Add(name+": OK, ~"+(2*p.rx).ToString("0.0")+" x "+(2*p.rz).ToString("0.0")+" m");
                return true;
            }
            catch(Exception e)
            {
                Assign(t,previous); Object.DestroyImmediate(group.gameObject);
                for(int i=hidden.Count-1;i>=startHidden;i--){hidden[i].SetActive(states[i]);hidden.RemoveAt(i);states.RemoveAt(i);}
                AssetDatabase.DeleteAsset(asset);
                for(int m=startMesh;m<serial;m++) AssetDatabase.DeleteAsset(folder+"/LakeMesh_"+m+".asset");
                Physics.SyncTransforms();
                reports.Add(name+": skipped ("+e.Message+")"); Debug.LogWarning("[V7.4.2] "+name+": "+e.Message);return false;
            }
        }
        bool FindPlan(Bounds old,int kind,List<Bounds> obstacles,out Plan result)
        {
            result=default;
            // Try original footprint first, then smaller basins. Only alter terrain within an obstacle-free area.
            foreach(float scale in new[]{1.08f,1f,.9f,.8f,.7f})
            foreach(Vector2 shift in new[]{Vector2.zero,new Vector2(-3,0),new Vector2(3,0),new Vector2(0,-3),new Vector2(0,3),new Vector2(-6,0),new Vector2(6,0),new Vector2(0,-6),new Vector2(0,6)})
            {
                float rx=old.size.x*.5f*scale,rz=old.size.z*.5f*scale;
                if(rx<5||rz<3.5f) continue;
                float x=old.center.x+shift.x,z=old.center.z+shift.y;
                var center=new Vector3(x,0,z);
                Terrain tile=null; float margin=0; Bounds bounds=default;
                foreach(var t in terrains)
                {
                    if(t.GetComponent<TerrainCollider>()==null) continue;
                    var s=t.terrainData.size; int res=t.terrainData.heightmapResolution;
                    margin=Mathf.Max(s.x,s.z)/(res-1)*2f+.5f;
                    bounds=new Bounds(center,new Vector3(2*(rx*1.11f+margin),1,2*(rz*1.11f+margin)));
                    if(Contains(t,bounds,margin)){tile=t;break;}
                }
                if(tile==null)continue;
                bool bad=false;
                // Ignore geometries entirely outside the irregular footprint, with grid safety margin.
                foreach(var ob in obstacles)
                {
                    if(!Overlap(bounds,ob))continue;
                    float dx=Mathf.Max(ob.min.x-x,0,x-ob.max.x)/(rx*1.11f+margin);
                    float dz=Mathf.Max(ob.min.z-z,0,z-ob.max.z)/(rz*1.11f+margin);
                    if(dx*dx+dz*dz<=1){bad=true;break;}
                }
                if(bad)continue;
                var p=new Plan{tile=tile,x=x,z=z,rx=rx,rz=rz,margin=margin,bounds=bounds,kind=kind};
                float step=Mathf.Min(1f,margin*.4f),min=float.PositiveInfinity,max=float.NegativeInfinity;
                for(float xx=bounds.min.x;xx<=bounds.max.x&&!bad;xx+=step)
                for(float zz=bounds.min.z;zz<=bounds.max.z;zz+=step)
                {
                    float u=(xx-x)/(rx*1.11f+margin),v=(zz-z)/(rz*1.11f+margin);
                    if(u*u+v*v>1)continue;
                    if(OnRoad(xx,zz)){bad=true;break;}
                    if(Radius(p,xx,zz)<=1.03f){float h=Height(tile,xx,zz);min=Mathf.Min(min,h);max=Mathf.Max(max,h);}
                }
                if(bad||float.IsInfinity(min)||max-min>8f)continue;
                p.waterY=min-.4f;
                if(p.waterY-1.6f<tile.GetPosition().y+.1f)continue;
                result=p;return true;
            }
            return false;
        }
        void Carve(Plan p,TerrainData data)
        {
            Vector3 pos=p.tile.GetPosition(),s=data.size;int res=data.heightmapResolution;
            float dx=s.x/(res-1),dz=s.z/(res-1);
            int x0=Mathf.Max(0,Mathf.FloorToInt((p.bounds.min.x-pos.x)/dx)),x1=Mathf.Min(res-1,Mathf.CeilToInt((p.bounds.max.x-pos.x)/dx));
            int z0=Mathf.Max(0,Mathf.FloorToInt((p.bounds.min.z-pos.z)/dz)),z1=Mathf.Min(res-1,Mathf.CeilToInt((p.bounds.max.z-pos.z)/dz));
            var h=data.GetHeights(x0,z0,x1-x0+1,z1-z0+1);
            for(int j=0;j<h.GetLength(0);j++)for(int i=0;i<h.GetLength(1);i++)
            {
                float x=pos.x+(x0+i)*dx,z=pos.z+(z0+j)*dz,r=Radius(p,x,z);if(r>=1)continue;
                float current=pos.y+h[j,i]*s.y;
                float bed=p.waterY-1.5f+.25f*Mathf.Clamp01(r);
                float shelf=Mathf.Lerp(bed,p.waterY+.2f,Mathf.SmoothStep(0,1,(r-.54f)/.30f));
                float target=Mathf.Lerp(shelf,current,Mathf.SmoothStep(0,1,(r-.84f)/.16f));
                h[j,i]=Mathf.Clamp01((Mathf.Min(current,target)-pos.y)/s.y);
            }
            data.SetHeights(x0,z0,h);EditorUtility.SetDirty(data);
        }
        void Validate(Plan p)
        {
            var t=p.tile; var c=t.GetComponent<TerrainCollider>();
            // Require a submerged centre and intact dry bank in every direction.
            if(Height(t,p.x,p.z)>p.waterY-.6f)throw new InvalidOperationException("centre not submerged");
            for(int i=0;i<32;i++)
            {
                float a=i*2*Mathf.PI/32,e=Edge(a,p.kind);
                float x=p.x+Mathf.Cos(a)*p.rx*e*1.10f,z=p.z+Mathf.Sin(a)*p.rz*e*1.10f;
                if(Height(t,x,z)<p.waterY+.08f)throw new InvalidOperationException("bank too low");
                if(!c.Raycast(new Ray(new Vector3(x,Height(t,x,z)+3,z),Vector3.down),out var hit,6)||Mathf.Abs(hit.point.y-Height(t,x,z))>.3f)throw new InvalidOperationException("terrain collider mismatch");
            }
            if(!c.Raycast(new Ray(new Vector3(p.x,p.waterY+4,p.z),Vector3.down),out var h,10)||h.point.y>=p.waterY-.5f)throw new InvalidOperationException("lake bed collider missing");
        }
        void BuildWater(Transform par,Plan p,Material mat)
        {
            const int n=96; var vertices=new List<Vector3>{Vector3.zero};var uv=new List<Vector2>{new Vector2(.5f,.5f)};var tris=new List<int>();
            for(int i=0;i<n;i++)
            {
                float a=i*2*Mathf.PI/n,e=Edge(a,p.kind);
                float x=Mathf.Cos(a)*p.rx*e,z=Mathf.Sin(a)*p.rz*e;
                vertices.Add(new Vector3(x,0,z));uv.Add(new Vector2(.5f+x/(2*p.rx),.5f+z/(2*p.rz)));
                tris.Add(0);tris.Add(1+(i+1)%n);tris.Add(1+i);
            }
            var m=new Mesh{name="Natural lake surface"};m.SetVertices(vertices);m.SetUVs(0,uv);m.SetTriangles(tris,0);m.RecalculateNormals();m.RecalculateBounds();
            AssetDatabase.CreateAsset(m,folder+"/LakeMesh_"+(serial++)+".asset");
            var g=new GameObject(p.kind==0?"Ice surface":"Water surface");g.transform.SetParent(par,false);g.AddComponent<MeshFilter>().sharedMesh=m;g.AddComponent<MeshRenderer>().sharedMaterial=mat;
            // No solid water collider: wheels contact the lake bed. Frozen lake is visual ice only.
            if(p.kind!=0){var motion=g.AddComponent<ScenicWaterMotion>();motion.speed=new Vector2(.018f,.03f);motion.tiling=new Vector2(3,3);}
        }
        void BuildShore(Transform par,Plan p,List<Bounds> obstacles)
        {
            var rnd=new System.Random(742+p.kind);
            for(int i=0;i<15;i++)
            {
                float a=(i+.2f*(float)rnd.NextDouble())*2*Mathf.PI/15,e=Edge(a,p.kind);float r=.97f+.07f*(float)rnd.NextDouble();
                float x=p.x+Mathf.Cos(a)*p.rx*e*r,z=p.z+Mathf.Sin(a)*p.rz*e*r;
                float y=Height(p.tile,x,z);if(y<p.waterY-.1f||OnRoad(x,z))continue;
                float sz=.5f+.6f*(float)rnd.NextDouble();var b=new Bounds(new Vector3(x,y,z),Vector3.one*(sz+1));bool clear=true;
                foreach(var ob in obstacles)if(Overlap(b,ob)){clear=false;break;}if(!clear)continue;
                var g=GameObject.CreatePrimitive(PrimitiveType.Sphere);g.name="Natural shore rock";g.transform.SetParent(par,false);g.transform.position=new Vector3(x,y+.15f,z);g.transform.localScale=new Vector3(sz*1.3f,sz*.6f,sz);g.transform.rotation=Quaternion.Euler(0,i*47,0);g.GetComponent<Renderer>().sharedMaterial=stone;Object.DestroyImmediate(g.GetComponent<Collider>());
            }
        }
        void Palette()
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new InvalidOperationException("URP Lit not found");
            water=MakeMat(shader,"Forest water",new Color(.05f,.38f,.55f),new Color(.24f,.68f,.71f),false);
            oasis=MakeMat(shader,"Oasis water",new Color(.035f,.46f,.55f),new Color(.3f,.8f,.72f),false);
            ice=MakeMat(shader,"Frozen lake ice",new Color(.42f,.68f,.8f),new Color(.84f,.94f,.98f),true);
            stone=new Material(shader){name="Lake rocks"};stone.SetColor("_BaseColor",new Color(.39f,.44f,.46f));AssetDatabase.CreateAsset(stone,folder+"/Rock.mat");
        }
        Material MakeMat(Shader shader,string name,Color lo,Color hi,bool frozen)
        {
            const int n=128;var tex=new Texture2D(n,n,TextureFormat.RGBA32,true){name=name,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            var pixels=new Color[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float u=x/(float)n*2*Mathf.PI,v=y/(float)n*2*Mathf.PI;
                float f=.5f+.5f*Mathf.Sin(5*v+1.2f*Mathf.Sin(3*u)+.55f*Mathf.Sin(2*u+v));
                float detail=.5f+.5f*Mathf.Cos(3*u-2*v+.6f*Mathf.Sin(v));
                float value=frozen?.28f+.5f*detail+.19f*Mathf.Pow(f,12):.16f+.19f*detail+.50f*Mathf.Pow(f,8);
                pixels[y*n+x]=Color.Lerp(lo,hi,Mathf.Clamp01(value));
            }
            tex.SetPixels(pixels);tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/"+name+".asset");
            var m=new Material(shader){name=name};m.SetColor("_BaseColor",Color.white);m.SetTexture("_BaseMap",tex);m.SetFloat("_Smoothness",frozen?.65f:.8f);AssetDatabase.CreateAsset(m,folder+"/"+name+".mat");return m;
        }
    }
}
