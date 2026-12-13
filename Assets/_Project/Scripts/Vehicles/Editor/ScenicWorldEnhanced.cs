using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PoliceChase.Game;
using Object=UnityEngine.Object;

namespace PoliceChase.Vehicles.EditorTools
{
    // V7.4.1: additive scenery; optional local river beds on COPY of TerrainData.
    public sealed class ScenicWorldEnhanced
    {
        const string ScenePath="Assets/_Project/Scripts/Scenes/ok1.unity";
        const string RootName="ScenicWorld_V741";
        Transform root,world,old; Terrain[] terrains; MeshCollider road;
        string folder; Material blue,ice,fall,foam,rock,bank,steel,deck;
        Material sprayMaterial; int serial;
        readonly List<Bounds> obstacles=new List<Bounds>();
        readonly Dictionary<Terrain,TerrainData> originals=new Dictionary<Terrain,TerrainData>();
        readonly List<Bounds> used=new List<Bounds>();
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Nâng cấp V7.4.1/Nang cap song ho thac cau")]
        static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=ScenePath)EditorSceneManager.OpenScene(ScenePath);
            if(GameObject.Find(RootName)!=null){EditorUtility.DisplayDialog("V7.4.1","Cảnh quan đã có. Dùng menu Xem cảnh quan để tìm.","OK");return;}
            var w=GameObject.Find("RegionalWorld_V70");var o=GameObject.Find("ScenicWorld_V74");
            if(w==null||o==null){EditorUtility.DisplayDialog("V7.4.1","Cần map V7.0 và ScenicWorld_V74 đã tạo trong ok1. Hãy chạy V7.4 trước.","OK");return;}
            if(!EditorUtility.DisplayDialog("V7.4.1","Nâng cấp hồ, thác và cầu cũ. Thử tạo tối đa 2 đoạn sông dưới quốc lộ trên bản sao TerrainData; không đổi đường cũ. Sao lưu scene trước. Tiếp tục?","Tạo","Hủy"))return;
            string backup=AssetDatabase.GenerateUniqueAssetPath("Assets/_Project/Scripts/Scenes/ok1_before_V741.unity");
            if(!AssetDatabase.CopyAsset(ScenePath,backup)){Debug.LogError("[V7.4.1] Không sao lưu được scene.");return;}
            var b=new ScenicWorldEnhanced();
            try{b.Build(w.transform,o.transform,backup);}
            catch(Exception e){b.Rollback();Debug.LogException(e);EditorUtility.DisplayDialog("V7.4.1","Tạo cảnh quan thất bại. Đã thử khôi phục TerrainData gốc. Mở lại ok1 đã lưu nếu cần; xem Console.","OK");}
            finally{EditorUtility.ClearProgressBar();}
        }
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Nâng cấp V7.4.1/Xem tat ca canh quan")]
        static void View(){Focus(GameObject.Find(RootName));}
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Nâng cấp V7.4.1/Xem song va cau")]
        static void ViewRiver(){var r=GameObject.Find(RootName);if(r!=null){foreach(Transform c in r.transform)if(c.name.StartsWith("River_")){Focus(c.gameObject);return;}}EditorUtility.DisplayDialog("V7.4.1","Chưa có đoạn sông mới; xem báo cáo tạo map.","OK");}
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Nâng cấp V7.4.1/Xem thac nuoc")]
        static void ViewFalls(){var r=GameObject.Find(RootName);if(r!=null){foreach(Transform c in r.transform)if(c.name.StartsWith("Waterfall_")){Focus(c.gameObject);return;}}EditorUtility.DisplayDialog("V7.4.1","Chưa có thác nâng cấp.","OK");}
        static void Focus(GameObject g){if(g==null)return;Selection.activeGameObject=g;SceneView.lastActiveSceneView?.FrameSelected();}
        void Rollback()
        {
            foreach(var kv in originals)if(kv.Key!=null){kv.Key.terrainData=kv.Value;var tc=kv.Key.GetComponent<TerrainCollider>();if(tc!=null)tc.terrainData=kv.Value;kv.Key.Flush();}
            if(root!=null)Object.DestroyImmediate(root.gameObject);
            if(!string.IsNullOrEmpty(folder)&&AssetDatabase.IsValidFolder(folder))AssetDatabase.DeleteAsset(folder);
            Physics.SyncTransforms();
        }
        void Build(Transform w,Transform o,string backup)
        {
            world=w;old=o;terrains=w.GetComponentsInChildren<Terrain>();var r=w.Find("ConnectedRoads_V70");road=r==null?null:r.GetComponent<MeshCollider>();
            if(terrains.Length==0||road==null||!road.enabled)throw new InvalidOperationException("Thiếu Terrain/ConnectedRoads_V70.");
            const string parent="Assets/_Project/Generated";if(!AssetDatabase.IsValidFolder(parent))throw new InvalidOperationException("Thiếu Generated.");
            folder=AssetDatabase.GenerateUniqueAssetPath(parent+"/Scenic_V741");AssetDatabase.CreateFolder(parent,System.IO.Path.GetFileName(folder));
            root=new GameObject(RootName).transform;Palette();Physics.SyncTransforms();
            foreach(string label in CityExpansion.DistrictNames){var region=w.Find(label);if(region==null)continue;foreach(var rr in region.GetComponentsInChildren<Renderer>())if(rr.enabled)obstacles.Add(rr.bounds);}
            foreach(var rr in old.GetComponentsInChildren<Renderer>())if(rr.enabled)obstacles.Add(rr.bounds);
            int lakes=0,falls=0,rivers=0;
            foreach(Transform g in old)
            {
                if(g.name.StartsWith("Canal_Bridge_")){if(EnhanceCanal(g,falls))falls++;continue;}
                if(g.name=="FrozenLake_V74"||g.name=="JungleLake_V74"||g.name=="Oasis_V74")if(EnhanceLake(g))lakes++;
            }
            // Try plains first, then mountain and forest, then other outer areas. Each accepted river crosses one straight existing road.
            foreach(int k in new[]{5,4,6,1,7,3,2,0})
            {
                if(rivers>=2)break;
                EditorUtility.DisplayProgressBar("V7.4.1","Tìm đoạn quốc lộ đủ trống cho sông và cầu",.45f+rivers*.2f);
                var mark=w.Find(CityExpansion.DistrictNames[k]+"/RegionArrival_"+k);if(mark==null)continue;
                if(TryRiver(mark.position+Vector3.forward*35,k,out RiverPlan p))
                {
                    int firstMesh=serial;
                    try{BuildRiver(p,k);used.Add(p.bounds);rivers++;}
                    catch(Exception e)
                    {
                        var failed=root.Find("River_"+CityExpansion.DistrictNames[k]);if(failed!=null)Object.DestroyImmediate(failed.gameObject);
                        if(originals.TryGetValue(p.tile,out var original))
                        {
                            var copy=p.tile.terrainData;string path=AssetDatabase.GetAssetPath(copy);p.tile.terrainData=original;p.tile.GetComponent<TerrainCollider>().terrainData=original;p.tile.Flush();originals.Remove(p.tile);
                            if(copy!=original&&!string.IsNullOrEmpty(path)&&path.StartsWith(folder+"/"))AssetDatabase.DeleteAsset(path);
                        }
                        for(int m=firstMesh;m<serial;m++)AssetDatabase.DeleteAsset(folder+"/Mesh_"+m+".asset");
                        Physics.SyncTransforms();Debug.LogWarning("[V7.4.1] Bỏ qua đoạn sông "+k+": "+e.Message);
                    }
                }
            }
            if(lakes+falls+rivers==0)throw new InvalidOperationException("Không tìm được cảnh quan hoặc vị trí sông phù hợp.");
            Physics.SyncTransforms();AssetDatabase.SaveAssets();var scene=root.gameObject.scene;EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Không lưu được ok1.");
            Focus(root.gameObject);
            string msg=$"Hồ được nâng cấp: {lakes}\nThác/cầu cũ được nâng cấp: {falls}\nĐoạn sông/cầu quốc lộ mới: {rivers}/2\nTerrain sao chép: {originals.Count}\nSao lưu: {backup}\nVị trí sông không đủ an toàn sẽ bỏ qua. Hãy kiểm tra Lái tự do; nếu có đào sông, bake NavMesh sau khi kiểm tra.";
            Debug.Log("[V7.4.1] "+msg);EditorUtility.DisplayDialog("V7.4.1",msg,"OK");
        }
        void Palette()
        {
            var lit=Shader.Find("Universal Render Pipeline/Lit");var unlit=Shader.Find("Universal Render Pipeline/Unlit");if(lit==null||unlit==null)throw new InvalidOperationException("Thiếu shader URP.");
            blue=Mat(unlit,"Deep turquoise water",Color.white,.8f);fall=Mat(unlit,"Bright waterfall",Color.white,.5f);
            Texture2D tex=Tex("RiverRipples",false),ftex=Tex("VerticalWater",true);blue.SetTexture("_BaseMap",tex);fall.SetTexture("_BaseMap",ftex);if(fall.HasProperty("_Cull"))fall.SetFloat("_Cull",0);
            ice=Mat(lit,"Ice blue",new Color(.35f,.76f,.93f),.78f);foam=Mat(unlit,"White foam",new Color(.92f,1,1),.2f);rock=Mat(lit,"Basalt rock",new Color(.29f,.33f,.36f),.2f);bank=Mat(lit,"Shore stone",new Color(.65f,.58f,.43f),.15f);steel=Mat(lit,"Bridge white steel",new Color(.87f,.90f,.94f),.4f);deck=Mat(lit,"Bridge concrete",new Color(.48f,.52f,.55f),.15f);
            var ps=Shader.Find("Universal Render Pipeline/Particles/Unlit");if(ps!=null)sprayMaterial=Mat(ps,"Water spray",new Color(.88f,.98f,1),0);
            EditorUtility.SetDirty(blue);EditorUtility.SetDirty(fall);
        }
        Material Mat(Shader sh,string n,Color c,float s){var m=new Material(sh){name=n};if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",c);else m.color=c;if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",s);AssetDatabase.CreateAsset(m,folder+"/"+n+".mat");return m;}
        Texture2D Tex(string name,bool vertical)
        {
            const int n=128;var t=new Texture2D(n,n,TextureFormat.RGBA32,true){name=name,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};var pix=new Color[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){float u=x/(float)n*2*Mathf.PI,v=y/(float)n*2*Mathf.PI;float f=vertical?Mathf.Pow(.5f+.5f*Mathf.Sin(11*u+1.3f*Mathf.Sin(2*v+u)),3):Mathf.Pow(.5f+.5f*Mathf.Sin(6*v+1.2f*Mathf.Sin(3*u)+.4f*Mathf.Sin(5*u+v)),7);float g=.5f+.5f*Mathf.Sin(2*u+2*v);pix[y*n+x]=Color.Lerp(vertical?new Color(.12f,.65f,.86f):new Color(.015f,.34f,.65f),vertical?new Color(.95f,1,1):new Color(.37f,.85f,.93f),Mathf.Clamp01(f*.78f+g*.15f));}
            t.SetPixels(pix);t.Apply();AssetDatabase.CreateAsset(t,folder+"/"+name+".asset");return t;
        }
        static Transform Group(Transform p,string name,Vector3 pos,Quaternion rot){var g=new GameObject(name).transform;g.SetParent(p,false);g.SetPositionAndRotation(pos,rot);return g;}
        static GameObject Shape(Transform p,string name,PrimitiveType type,Material m,Vector3 local,Vector3 size){var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(p,false);g.transform.localPosition=local;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=m;Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
        static GameObject Box(Transform p,string n,Material m,Vector3 l,Vector3 s)=>Shape(p,n,PrimitiveType.Cube,m,l,s);
        static void Scroll(GameObject g,Vector2 speed,Vector2 tiling){var a=g.AddComponent<ScenicWaterMotion>();a.speed=speed;a.tiling=tiling;}
        GameObject MeshObject(Transform p,string n,Material m,List<Vector3> vs,List<int> ts,List<Vector2> uv)
        {var mesh=new Mesh{name=n};mesh.SetVertices(vs);mesh.SetTriangles(ts,0);mesh.SetUVs(0,uv);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,folder+"/Mesh_"+(serial++)+".asset");var g=new GameObject(n);g.transform.SetParent(p,false);g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=m;return g;}
        bool EnhanceLake(Transform oldLake)
        {
            var surface=oldLake.Find("Water surface");if(surface==null)return false;var rr=surface.GetComponent<Renderer>();if(rr==null)return false;
            var b=rr.bounds;bool frozen=oldLake.name.StartsWith("Frozen");var p=Group(root,"Lake_"+oldLake.name,new Vector3(b.center.x,b.max.y+.075f,b.center.z),Quaternion.identity);
            // Respect original lake footprint and neighbouring trees/roads. Add strong water color and a visible contrasting rim.
            float w=b.size.x,d=b.size.z;
            // Expand up to 35% only if the surrounding ground and structures allow it.
            float foundationLow=b.min.y;
            foreach(float scale in new[]{1.35f,1.18f})
            {
                float ww=w*scale,dd=d*scale;var candidate=new Bounds(b.center,new Vector3(ww+1,1,dd+1));bool clear=true;
                var allowed=new Bounds(b.center,new Vector3(w+2.5f,1,d+2.5f));
                foreach(var ob in obstacles)if(Overlap(candidate,ob)&&!(ob.min.x>=allowed.min.x&&ob.max.x<=allowed.max.x&&ob.min.z>=allowed.min.z&&ob.max.z<=allowed.max.z)){clear=false;break;}
                if(!clear)continue;
                Terrain tile=null;foreach(var t in terrains)if(InTile(t,candidate)){tile=t;break;}if(tile==null)continue;
                float min=b.min.y;for(float x=-ww*.5f;x<=ww*.5f&&clear;x+=1.5f)for(float z=-dd*.5f;z<=dd*.5f;z+=1.5f){var q=b.center+new Vector3(x,0,z);float gy=Ground(tile,q);if(RoadAt(q,out _)||gy>b.max.y+.025f||gy<b.min.y-1.4f){clear=false;break;}min=Mathf.Min(min,gy);}
                if(!clear)continue;w=ww;d=dd;foundationLow=min;break;
            }
            if(w>b.size.x+.1f){float lo=foundationLow-p.position.y-.08f;Box(p,"Expanded lake basin",bank,new Vector3(0,(lo-.025f)*.5f,0),new Vector3(w,Mathf.Max(.05f,-.025f-lo),d));}
            var s=Box(p,"Bright water",frozen?ice:blue,Vector3.zero,new Vector3(w*.99f,.045f,d*.99f));if(!frozen)Scroll(s,new Vector2(.02f,.06f),new Vector2(2.5f,3f));
            foreach(int sign in new[]{-1,1}){Box(p,"Contrasting shore",bank,new Vector3(sign*w*.47f,.13f,0),new Vector3(w*.055f,.25f,d));Box(p,"Contrasting shore",bank,new Vector3(0,.13f,sign*d*.47f),new Vector3(w,.25f,d*.055f));}
            for(int i=0;i<12;i++){float a=i*2*Mathf.PI/12;Shape(p,"Shore rock",PrimitiveType.Sphere,rock,new Vector3(Mathf.Cos(a)*w*.44f,.25f,Mathf.Sin(a)*d*.44f),new Vector3(1.5f,.7f,1.2f));}
            if(!frozen)for(int i=0;i<6;i++)Shape(p,"Wave crest",PrimitiveType.Sphere,foam,new Vector3(Mathf.Sin(i*3.1f)*w*.28f,.04f,(i-2.5f)*d*.13f),new Vector3(w*.12f,.035f,.18f));
            return true;
        }
        bool EnhanceCanal(Transform canal,int index)
        {
            var oldWater=canal.Find("Canal flowing water");var oldFall=canal.Find("Waterfall");var oldDeck=canal.Find("Driveable bridge and ramps");if(oldWater==null||oldFall==null||oldDeck==null)return false;
            // Original V74 reserved lot: local x 10.5..64; z -15..15. Keep all additions inside it.
            var p=Group(root,"Waterfall_"+canal.name,canal.position,canal.rotation);
            float top=oldWater.localPosition.y+.53f;float low=oldWater.localPosition.y-.9f;
            for(float x=26.1f;x<=42.9f;x+=2f)for(float z=-13.25f;z<=13.25f;z+=2f)
            {var q=p.TransformPoint(new Vector3(x,0,z));foreach(var t in terrains){var a=t.GetPosition();var sz=t.terrainData.size;if(q.x>=a.x&&q.x<=a.x+sz.x&&q.z>=a.z&&q.z<=a.z+sz.z){low=Mathf.Min(low,Ground(t,q)-p.position.y-.1f);break;}}}
            Box(p,"Wider lined river basin",bank,new Vector3(34.5f,(top+low)*.5f,0),new Vector3(16.8f,top-low,26.5f));
            var water=Box(p,"Wide river water",blue,new Vector3(34.5f,top+.025f,0),new Vector3(16.1f,.055f,25.4f));Scroll(water,new Vector2(.01f,.11f),new Vector2(2,4));
            foreach(int sign in new[]{-1,1})Box(p,"Stone river bank",bank,new Vector3(34.5f+sign*8.25f,top+.10f,0),new Vector3(.5f,.26f,26.5f));
            // Tall cliff stands behind the existing bridge (z>=10), not on its driveable deck.
            float height=index==0?8.5f:6.5f;float bottom=top+.06f;float cap=bottom+height;
            Box(p,"Waterfall cliff core",rock,new Vector3(34.5f,(low+cap)*.5f,13f),new Vector3(12.5f,cap-low,3.4f));
            for(int i=0;i<4;i++){float h=height*(.55f+i*.08f);foreach(int sign in new[]{-1,1}){var a=Shape(p,"Cliff side rock",PrimitiveType.Sphere,rock,new Vector3(34.5f+sign*(5.3f+.12f*i),top+h*.5f,12f+i*.35f),new Vector3(2.6f,h,3.2f));a.transform.localRotation=Quaternion.Euler(0,sign*12,sign*8);}}
            var upper=Box(p,"Upper pool",blue,new Vector3(34.5f,cap+.03f,13.2f),new Vector3(9.4f,.06f,2.7f));Scroll(upper,new Vector2(.02f,.13f),new Vector2(2,1));
            Box(p,"Water spill lip",blue,new Vector3(34.5f,cap+.025f,11.55f),new Vector3(9.4f,.055f,1f));
            var v=new List<Vector3>{new Vector3(29.8f,bottom,10.95f),new Vector3(39.2f,bottom,10.95f),new Vector3(29.8f,cap,11.18f),new Vector3(39.2f,cap,11.18f)};
            var uv=new List<Vector2>{new Vector2(0,0),new Vector2(1,0),new Vector2(0,1),new Vector2(1,1)};
            var f=MeshObject(p,"High flowing waterfall",fall,v,new List<int>{0,2,1,1,2,3},uv);Scroll(f,new Vector2(0,.8f),new Vector2(1.7f,2.5f));
            // White upper rails make the existing bridge easier to distinguish from asphalt.
            foreach(Transform child in canal)if(child.name=="Bridge guardrail")
            {var pos=child.localPosition;var size=child.localScale;Box(p,"Bright bridge rail cap",steel,pos+Vector3.up*(size.y*.5f+.04f),new Vector3(size.x,.12f,.23f));}
            for(int i=0;i<14;i++){float x=30+i*.68f;Shape(p,"Waterfall foam",PrimitiveType.Sphere,foam,new Vector3(x,top+.11f,9.8f+Mathf.Sin(i*1.8f)*.55f),new Vector3(1.25f,.25f,1.6f));}
            if(sprayMaterial!=null){var g=new GameObject("Water spray particles");g.transform.SetParent(p,false);g.transform.localPosition=new Vector3(34.5f,top+.3f,10f);var ps=g.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=ps.main;main.loop=true;main.startLifetime=new ParticleSystem.MinMaxCurve(.7f,1.4f);main.startSpeed=new ParticleSystem.MinMaxCurve(.7f,2f);main.startSize=new ParticleSystem.MinMaxCurve(.15f,.45f);main.startColor=new Color(.9f,.99f,1);main.gravityModifier=.35f;main.maxParticles=120;main.simulationSpace=ParticleSystemSimulationSpace.World;main.playOnAwake=true;var em=ps.emission;em.rateOverTime=35;var sh=ps.shape;sh.shapeType=ParticleSystemShapeType.Box;sh.scale=new Vector3(8.5f,.3f,.8f);g.transform.localRotation=Quaternion.Euler(-90,0,0);g.GetComponent<ParticleSystemRenderer>().sharedMaterial=sprayMaterial;}
            return true;
        }
        struct RiverPlan{public Vector3 center,along,cross;public float length,half,y;public Terrain tile;public Bounds bounds;}
        bool RoadAt(Vector3 p,out float y){if(road.Raycast(new Ray(new Vector3(p.x,road.bounds.max.y+5,p.z),Vector3.down),out var h,road.bounds.size.y+20)&&h.normal.y>.85f){y=h.point.y;return true;}y=0;return false;}
        static bool Overlap(Bounds a,Bounds b)=>a.min.x<b.max.x&&a.max.x>b.min.x&&a.min.z<b.max.z&&a.max.z>b.min.z;
        static bool InTile(Terrain t,Bounds b){var a=t.GetPosition();var s=t.terrainData.size;return b.min.x>a.x+5&&b.max.x<a.x+s.x-5&&b.min.z>a.z+5&&b.max.z<a.z+s.z-5;}
        static float Ground(Terrain t,Vector3 p)=>t.SampleHeight(p)+t.GetPosition().y;
        static float Bend(RiverPlan p,float z)=>Mathf.Sin(z/p.length*2*Mathf.PI)*7f*Mathf.SmoothStep(0,1,(Mathf.Abs(z)-12)/20);
        static float HalfWidth(RiverPlan p,float z)=>p.half*Mathf.SmoothStep(.12f,1,Mathf.Clamp01((p.length*.5f-Mathf.Abs(z))/12f));
        bool TryRiver(Vector3 c,int k,out RiverPlan result)
        {
            result=default;
            foreach(float len in new[]{116f,92f,72f})foreach(Vector3 axis in new[]{Vector3.forward,Vector3.right})foreach(float offset in new[]{72f,-72f,92f,-92f,115f,-115f,135f,-135f,150f,-150f,175f,-175f,195f,-195f})
            {
                Vector3 p=c+axis*offset,perp=Vector3.Cross(Vector3.up,axis);if(!RoadAt(p,out float ry))continue;
                // All lanes must be on one level road, with no parallel road or intersection in the river footprint.
                bool bad=false;for(float a=-16;a<=16&&!bad;a+=8)foreach(float b in new[]{-7f,0f,7f})if(!RoadAt(p+axis*a+perp*b,out float y)||Mathf.Abs(y-ry)>.35f){bad=true;break;}if(bad)continue;
                float half=8.5f;Vector3 extent= new Vector3(Mathf.Abs(axis.x)*(half+14)+Mathf.Abs(perp.x)*(len*.5f+6),2,Mathf.Abs(axis.z)*(half+14)+Mathf.Abs(perp.z)*(len*.5f+6));var bounds=new Bounds(p,extent*2);Terrain tile=null;foreach(var t in terrains)if(!originals.ContainsKey(t)&&InTile(t,bounds)){tile=t;break;}if(tile==null)continue;
                foreach(var ob in obstacles)if(Overlap(bounds,ob)){bad=true;break;}if(bad)continue;foreach(var ob in used)if(Overlap(bounds,ob)){bad=true;break;}if(bad)continue;
                float waterY=ry-1.05f;if(waterY-1.2f<tile.GetPosition().y+.05f)continue;
                // Conservative rectangular sampling: no additional roads; no hanging water or extreme cuts.
                for(float z=-len*.5f-5;z<=len*.5f+5&&!bad;z+=3f)for(float x=-half-13;x<=half+13;x+=3f){Vector3 q=p+axis*x+perp*z;float gy=Ground(tile,q);if(gy<waterY+.16f||gy>waterY+7.5f||(Mathf.Abs(z)>11f&&RoadAt(q,out _))){bad=true;break;}}
                if(bad)continue;result=new RiverPlan{center=new Vector3(p.x,ry,p.z),along=axis,cross=perp,length=len,half=half,y=waterY,tile=tile,bounds=bounds};return true;
            }
            return false;
        }
        void BuildRiver(RiverPlan p,int k)
        {
            Terrain t=p.tile;var tc=t.GetComponent<TerrainCollider>();if(tc==null)throw new InvalidOperationException("Thiếu TerrainCollider cho sông.");
            if(!originals.ContainsKey(t)){var original=t.terrainData;originals.Add(t,original);var copy=Object.Instantiate(original);copy.name=original.name+"_V741";AssetDatabase.CreateAsset(copy,AssetDatabase.GenerateUniqueAssetPath(folder+"/TerrainCopy_"+originals.Count+".asset"));t.terrainData=copy;tc.terrainData=copy;}
            TerrainData d=t.terrainData;Vector3 pos=t.GetPosition(),s=d.size;int res=d.heightmapResolution;float dx=s.x/(res-1),dz=s.z/(res-1);
            int x0=Mathf.Clamp(Mathf.FloorToInt((p.bounds.min.x-pos.x)/dx),0,res-1),x1=Mathf.Clamp(Mathf.CeilToInt((p.bounds.max.x-pos.x)/dx),0,res-1),z0=Mathf.Clamp(Mathf.FloorToInt((p.bounds.min.z-pos.z)/dz),0,res-1),z1=Mathf.Clamp(Mathf.CeilToInt((p.bounds.max.z-pos.z)/dz),0,res-1);
            var heights=d.GetHeights(x0,z0,x1-x0+1,z1-z0+1);int changed=0;
            for(int iz=0;iz<heights.GetLength(0);iz++)for(int ix=0;ix<heights.GetLength(1);ix++)
            {
                Vector3 q=new Vector3(pos.x+(ix+x0)*dx,0,pos.z+(iz+z0)*dz);Vector3 rel=q-p.center;float z=Vector3.Dot(rel,p.cross);if(Mathf.Abs(z)>p.length*.5f+4)continue;
                float h=HalfWidth(p,z);float lateral=Mathf.Abs(Vector3.Dot(rel,p.along)-Bend(p,z));if(lateral>h+5)continue;
                float original=pos.y+heights[iz,ix]*s.y;float target=p.y-.95f;
                if(lateral>h)target=Mathf.Lerp(target,p.y+.18f,Mathf.SmoothStep(0,1,(lateral-h)/2f));
                float fade=Mathf.Max(Mathf.SmoothStep(0,1,(lateral-h-2)/3),Mathf.SmoothStep(0,1,(Mathf.Abs(z)-p.length*.5f)/4));
                float carved=Mathf.Min(original,Mathf.Lerp(target,original,fade));if(original-carved>.005f)changed++;heights[iz,ix]=Mathf.Clamp01((carved-pos.y)/s.y);
            }
            if(changed<20)throw new InvalidOperationException("Không đủ mẫu địa hình để đào sông.");
            d.SetHeights(x0,z0,heights);t.Flush();EditorUtility.SetDirty(d);Physics.SyncTransforms();
            var group=Group(root,"River_"+CityExpansion.DistrictNames[k],p.center,Quaternion.LookRotation(p.cross));
            // Local Z follows the river, local X is along the existing highway (may be reversed).
            var vs=new List<Vector3>();var uv=new List<Vector2>();var tri=new List<int>();const int n=80;
            for(int i=0;i<=n;i++){float z=Mathf.Lerp(-p.length*.5f,p.length*.5f,i/(float)n);float half=HalfWidth(p,z);for(int a=0;a<2;a++){Vector3 worldP=p.center+p.cross*z+p.along*(Bend(p,z)+(a==0?-1:1)*(half+.7f));worldP.y=p.y;vs.Add(group.InverseTransformPoint(worldP));uv.Add(new Vector2(a,z/12));}if(i<n){int a=i*2;tri.Add(a);tri.Add(a+2);tri.Add(a+1);tri.Add(a+1);tri.Add(a+2);tri.Add(a+3);}}
            // Fix upward winding independently of the selected road axis.
            if(Vector3.Cross(vs[tri[1]]-vs[tri[0]],vs[tri[2]]-vs[tri[0]]).y<0)for(int i=0;i<tri.Count;i+=3){int a=tri[i+1];tri[i+1]=tri[i+2];tri[i+2]=a;}
            var water=MeshObject(group,"Curving river water",blue,vs,tri,uv);Scroll(water,new Vector2(0,.13f),new Vector2(2,1));
            float bridgeLen=(p.half+5)*2;
            Box(group,"Bridge concrete underside",deck,new Vector3(0,-.31f,0),new Vector3(bridgeLen,.48f,17.7f));
            foreach(int sign in new[]{-1,1})
            {
                Box(group,"Bridge upper rail",steel,new Vector3(0,.85f,sign*8.65f),new Vector3(bridgeLen,.18f,.18f));Box(group,"Bridge lower rail",steel,new Vector3(0,.38f,sign*8.65f),new Vector3(bridgeLen,.16f,.18f));
                for(float x=-bridgeLen*.5f+.8f;x<bridgeLen*.5f;x+=3)Box(group,"Bridge rail post",steel,new Vector3(x,.45f,sign*8.65f),new Vector3(.22f,.94f,.25f));
                float gx=sign*(p.half-1);float ground=Ground(t,group.TransformPoint(new Vector3(gx,0,0)))-p.center.y;float pierTop=-.42f;if(pierTop>ground)Box(group,"Bridge pier",deck,new Vector3(gx,(pierTop+ground)*.5f,0),new Vector3(1.3f,pierTop-ground,13f));
            }
            // White foam streaks and bank rocks outside the existing driving corridor.
            for(int i=0;i<14;i++){float z=-p.length*.43f+i*p.length*.86f/13;if(Mathf.Abs(z)<13)continue;float a=Bend(p,z);Vector3 q=p.center+p.cross*z+p.along*a;q.y=p.y+.025f;var l=group.InverseTransformPoint(q);Shape(group,"River foam crest",PrimitiveType.Sphere,foam,l,new Vector3(3.2f,.035f,.22f));}
            Physics.SyncTransforms();
            // Existing road surface and lane colliders must remain at the same height after the carve.
            for(float x=-p.half-3;x<=p.half+3;x+=3)foreach(float z in new[]{-5f,0f,5f}){var q=p.center+p.along*x+p.cross*z;if(!RoadAt(q,out var y)||Mathf.Abs(y-p.center.y)>.4f||Ground(t,q)>y+.025f)throw new InvalidOperationException("Kiểm tra đường qua sông thất bại.");}
            // Sample the center of the water bed, ensuring the water is not hidden by Terrain.
            for(float z=-p.length*.35f;z<=p.length*.35f;z+=6){var q=p.center+p.cross*z+p.along*Bend(p,z);if(Ground(t,q)>p.y-.2f)throw new InvalidOperationException("Lòng sông chưa đủ sâu.");}
            Debug.Log($"[V7.4.1] River {CityExpansion.DistrictNames[k]}: length={p.length:F0}m, width~{p.half*2:F0}m, {changed} samples, original road collider retained.");
        }
    }
}
