using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PoliceChase.Game;
using Object=UnityEngine.Object;

namespace PoliceChase.Vehicles.EditorTools
{
    // Additive upgrade for the already-generated V7.0 world. No terrain or existing road edits.
    public sealed class ScenicWorldUpgrade
    {
        const string ScenePath="Assets/_Project/Scripts/Scenes/ok1.unity";
        const string Name="ScenicWorld_V74";
        const string ParentFolder="Assets/_Project/Generated";
        Transform root,world; Terrain[] terrains; MeshCollider road;
        string folder; Material water,ice,foam,stone,asphalt,rail,paint;
        readonly List<Bounds> obstacles=new List<Bounds>();
        readonly List<Bounds> occupied=new List<Bounds>();
        int meshIndex;
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Công cụ cũ/V7.4/Them song ho thac va cau")]
        static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=ScenePath)EditorSceneManager.OpenScene(ScenePath);
            if(GameObject.Find(Name)!=null){EditorUtility.DisplayDialog("V7.4","Cảnh quan V7.4 đã được tạo. Không tạo trùng.","OK");return;}
            var w=GameObject.Find("RegionalWorld_V70");
            if(w==null){EditorUtility.DisplayDialog("V7.4","Cần map V7.0 đã tạo và lưu trong ok1. Không thay đổi scene.","OK");return;}
            if(!EditorUtility.DisplayDialog("V7.4","Thêm cảnh quan nước và cầu tại các vị trí trống. Giữ nguyên Terrain, quốc lộ và NavMesh. Sao lưu ok1 trước khi tạo.","Thêm cảnh quan","Hủy"))return;
            if(!AssetDatabase.CopyAsset(ScenePath,AssetDatabase.GenerateUniqueAssetPath("Assets/_Project/Scripts/Scenes/ok1_before_V74.unity"))){Debug.LogError("[V7.4] Không sao lưu được scene.");return;}
            var b=new ScenicWorldUpgrade();
            try{b.Build(w.transform);}
            catch(Exception e){if(b.root!=null)Object.DestroyImmediate(b.root.gameObject);if(!string.IsNullOrEmpty(b.folder)&&AssetDatabase.IsValidFolder(b.folder))AssetDatabase.DeleteAsset(b.folder);Debug.LogException(e);EditorUtility.DisplayDialog("V7.4","Tạo cảnh quan thất bại. Mở lại ok1 đã lưu; xem Console.","OK");}
            finally{EditorUtility.ClearProgressBar();}
        }
        [MenuItem("Tools/Police Chase/Sông, hồ, thác nước/Công cụ cũ/V7.4/Xem canh quan moi")]
        static void View(){var go=GameObject.Find(Name);if(go==null)return;Selection.activeGameObject=go;SceneView.lastActiveSceneView?.FrameSelected();}
        void Build(Transform w)
        {
            world=w;terrains=w.GetComponentsInChildren<Terrain>();var r=w.Find("ConnectedRoads_V70");road=r==null?null:r.GetComponent<MeshCollider>();
            if(terrains.Length==0||road==null||!road.enabled)throw new InvalidOperationException("Thiếu terrain hoặc collider đường V7.0.");
            if(!AssetDatabase.IsValidFolder(ParentFolder))throw new InvalidOperationException("Thiếu thư mục Generated.");
            folder=AssetDatabase.GenerateUniqueAssetPath(ParentFolder+"/Scenic_V74");AssetDatabase.CreateFolder(ParentFolder,System.IO.Path.GetFileName(folder));
            root=new GameObject(Name).transform;Palette();Physics.SyncTransforms();
            // Collect region geometry, including tree canopies without colliders. Road markings are outside region roots.
            foreach(string label in CityExpansion.DistrictNames){var region=w.Find(label);if(region==null)continue;foreach(var rr in region.GetComponentsInChildren<Renderer>())if(rr.enabled&&rr.gameObject.activeInHierarchy)obstacles.Add(rr.bounds);}
            int lakes=0,bridges=0;
            foreach(var rr in w.GetComponentsInChildren<MeshRenderer>())
            {
                string n=rr.gameObject.name;if(n!="FrozenLake"&&n!="JungleLake"&&n!="Oasis"&&n!="Fountain water")continue;
                var b=rr.bounds;if(b.size.x<1||b.size.z<1)continue;
                var p=Group(root,n+"_V74",new Vector3(b.center.x,b.max.y+.018f,b.center.z),Quaternion.identity);
                var surface=Box(p,"Water surface",n=="FrozenLake"?ice:water,Vector3.zero,new Vector3(b.size.x*.98f,.025f,b.size.z*.98f),false);
                if(n!="FrozenLake")Motion(surface,new Vector2(.025f,.015f),new Vector2(4,4));
                // Low decorative shoreline bands stay inside the old water footprint.
                foreach(int s in new[]{-1,1}){Box(p,"Shore edge",n=="FrozenLake"?ice:stone,new Vector3(s*b.size.x*.475f,.055f,0),new Vector3(b.size.x*.05f,.11f,b.size.z*.97f),false);Box(p,"Shore edge",n=="FrozenLake"?ice:stone,new Vector3(0,.055f,s*b.size.z*.475f),new Vector3(b.size.x*.97f,.11f,b.size.z*.05f),false);}
                lakes++;
            }
            // Try two or more different regions; never force a structure into trees, buildings or existing roads.
            foreach(int k in new[]{5,1,6,7,3,2,0,4})
            {
                if(bridges>=3)break;EditorUtility.DisplayProgressBar("V7.4","Tìm vị trí an toàn cho cầu và kênh",.25f+bridges*.2f);
                var marker=world.Find(CityExpansion.DistrictNames[k]+"/RegionArrival_"+k);if(marker==null)continue;
                if(TryFindLot(marker.position+Vector3.forward*35f,out Lot lot))
                {
                    try{BuildCanal(lot,k);occupied.Add(lot.bounds);bridges++;}
                    catch(Exception e){var failed=root.Find("Canal_Bridge_"+CityExpansion.DistrictNames[k]);if(failed!=null)Object.DestroyImmediate(failed.gameObject);Debug.LogWarning("[V7.4] Bỏ qua cầu vùng "+k+": "+e.Message);}
                }
            }
            if(lakes==0&&bridges==0)throw new InvalidOperationException("Không tìm được hồ cũ hoặc khoảng đất trống cạnh đường.");
            Physics.SyncTransforms();AssetDatabase.SaveAssets();var scene=root.gameObject.scene;EditorSceneManager.MarkSceneDirty(scene);
            if(!EditorSceneManager.SaveScene(scene))throw new InvalidOperationException("Không lưu được ok1.");
            Selection.activeGameObject=root.gameObject;Debug.Log($"[V7.4] {lakes} mặt nước, {bridges} cầu/kênh/thác. Không sửa Terrain hay đường cũ.");
            EditorUtility.DisplayDialog("V7.4",$"Đã nâng cấp {lakes} mặt nước và tạo {bridges} khu kênh - thác - cầu. Các khu không đủ chỗ được bỏ qua. Xem Console và Hierarchy ScenicWorld_V74. Không cần tạo lại map.","OK");
        }
        struct Lot {public Vector3 origin,dir,tangent;public Bounds bounds;public float maxY,minY;}
        bool Ground(Vector3 p,out float y)
        {
            foreach(var t in terrains){var a=t.GetPosition();var s=t.terrainData.size;if(p.x<a.x+1||p.x>a.x+s.x-1||p.z<a.z+1||p.z>a.z+s.z-1)continue;y=t.SampleHeight(p)+a.y;return true;}y=0;return false;
        }
        bool RoadAt(Vector3 p,out float y){if(road.Raycast(new Ray(new Vector3(p.x,road.bounds.max.y+5,p.z),Vector3.down),out var h,road.bounds.size.y+20)&&h.normal.y>.85f){y=h.point.y;return true;}y=0;return false;}
        static bool OverlapXZ(Bounds a,Bounds b)=>a.min.x<b.max.x&&a.max.x>b.min.x&&a.min.z<b.max.z&&a.max.z>b.min.z;
        bool TryFindLot(Vector3 c,out Lot lot)
        {
            lot=default;
            foreach(float offset in new[]{45f,-45f,55f,-55f,65f,-65f,75f,-75f,85f,-85f,95f,-95f,105f,-105f,115f,-115f,125f,-125f,135f,-135f,145f,-145f,155f,-155f,175f,-175f,195f,-195f,215f,-215f,235f,-235f})
            foreach(Vector3 axis in new[]{Vector3.right,Vector3.forward})foreach(int sign in new[]{1,-1})
            {
                Vector3 dir=Vector3.Cross(Vector3.up,axis)*sign;Vector3 tangent=Vector3.Cross(dir,Vector3.up);Vector3 p=c+axis*offset;
                if(!RoadAt(p+dir*8f,out float ry)||!RoadAt(p+dir*8f+tangent*3,out _)||!RoadAt(p+dir*8f-tangent*3,out _))continue;p.y=ry;
                // The access begins on the existing road edge; everything beyond it must be off-road.
                var a=p+dir*10.5f+tangent*15;var b=p+dir*64f-tangent*15;
                var bounds=new Bounds((a+b)*.5f,new Vector3(Mathf.Abs(a.x-b.x),2,Mathf.Abs(a.z-b.z)));bounds.Expand(new Vector3(1,0,1));
                bool blocked=false;foreach(var o in obstacles)if(OverlapXZ(bounds,o)){blocked=true;break;}if(blocked)continue;foreach(var o in occupied)if(OverlapXZ(bounds,o)){blocked=true;break;}if(blocked)continue;
                float low=ry,high=ry;
                for(float x=12;x<=64&&!blocked;x+=4)for(float z=-15;z<=15;z+=3){var q=p+dir*x+tangent*z;if(!Ground(q,out float gy)||RoadAt(q,out _)){blocked=true;break;}low=Mathf.Min(low,gy);high=Mathf.Max(high,gy);}
                if(blocked||high-low>2.5f)continue;
                var candidate=new Lot{origin=p,dir=dir,tangent=tangent,bounds=bounds,minY=low-ry,maxY=high-ry};
                // Reject any ramp whose planned surface would be underground or too steep.
                bool safe=true;float prev=0;
                for(float x=9;x<=59&&safe;x+=1f){float y=DeckY(candidate,x,0);if(x>9&&Mathf.Abs(y-prev)>.38f){safe=false;break;}prev=y;
                    foreach(float z in new[]{-3.5f,0f,3.5f}){var q=p+dir*x+tangent*z;if(!Ground(q,out var gy)||p.y+DeckY(candidate,x,z)+.015f<gy-.015f){safe=false;break;}}}
                if(!safe)continue;lot=candidate;return true;
            }
            return false;
        }
        void Palette()
        {
            var sh=Shader.Find("Universal Render Pipeline/Lit");if(sh==null)throw new InvalidOperationException("Thiếu shader URP Lit.");
            var tex=new Texture2D(128,128,TextureFormat.RGBA32,true){name="Scenic water ripples",wrapMode=TextureWrapMode.Repeat};
            var pixels=new Color[128*128];for(int z=0;z<128;z++)for(int x=0;x<128;x++){float f=.5f+.5f*Mathf.Sin(z*.2945243f+Mathf.Sin(x*.0981748f)*1.7f);pixels[z*128+x]=Color.Lerp(new Color(.10f,.43f,.62f),new Color(.38f,.78f,.86f),Mathf.Pow(f,7)*.65f);}
            tex.SetPixels(pixels);tex.Apply();AssetDatabase.CreateAsset(tex,folder+"/WaterRipples.asset");
            water=Mat(sh,"Water",Color.white,.82f);water.SetTexture("_BaseMap",tex);water.SetTextureScale("_BaseMap",new Vector2(4,4));EditorUtility.SetDirty(water);
            ice=Mat(sh,"Ice",new Color(.65f,.84f,.93f),.8f);foam=Mat(sh,"Foam",new Color(.85f,.98f,1),.4f);stone=Mat(sh,"Stone",new Color(.48f,.52f,.52f),.16f);asphalt=Mat(sh,"Bridge asphalt",new Color(.14f,.17f,.20f),.15f);rail=Mat(sh,"Bridge steel",new Color(.68f,.75f,.78f),.4f);paint=Mat(sh,"Road line",new Color(.97f,.90f,.65f),.1f);
        }
        Material Mat(Shader sh,string n,Color c,float smooth){var m=new Material(sh){name=n,color=c};if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smooth);AssetDatabase.CreateAsset(m,folder+"/"+n+".mat");return m;}
        static Transform Group(Transform parent,string n,Vector3 pos,Quaternion rot){var g=new GameObject(n).transform;g.SetParent(parent,false);g.SetPositionAndRotation(pos,rot);return g;}
        static GameObject Box(Transform p,string n,Material m,Vector3 pos,Vector3 scale,bool solid){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=n;g.transform.SetParent(p,false);g.transform.localPosition=pos;g.transform.localScale=scale;g.GetComponent<Renderer>().sharedMaterial=m;if(!solid)Object.DestroyImmediate(g.GetComponent<Collider>());return g;}
        static void Motion(GameObject g,Vector2 speed,Vector2 tiling){var fx=g.AddComponent<ScenicWaterMotion>();fx.speed=speed;fx.tiling=tiling;}
        float GroundLocal(Lot l,float x,float z){if(!Ground(l.origin+l.dir*x+l.tangent*z,out var y))throw new InvalidOperationException("Cầu vượt ra ngoài Terrain.");return y-l.origin.y;}
        float DeckY(Lot l,float x,float z)
        {
            float peak=l.maxY+2.4f;
            if(x<=10)return 0;
            if(x<=28)return Mathf.Lerp(0,peak,Mathf.SmoothStep(0,1,(x-10)/18));
            if(x<=41)return peak;
            float end=GroundLocal(l,60,z)+.12f;
            return Mathf.Lerp(peak,end,Mathf.SmoothStep(0,1,(x-41)/19));
        }
        void BuildCanal(Lot l,int k)
        {
            var p=Group(root,"Canal_Bridge_"+CityExpansion.DistrictNames[k],l.origin,Quaternion.LookRotation(l.tangent));
            float top=l.maxY+.55f,deck=l.maxY+2.4f,bottom=l.minY-.3f;
            // Raised lined channel; no Terrain excavation, no overlap with the existing highway.
            Box(p,"Canal foundation",stone,new Vector3(34.5f,(top+bottom)*.5f,0),new Vector3(10,top-bottom,26),true);
            var w=Box(p,"Canal flowing water",water,new Vector3(34.5f,top+.025f,0),new Vector3(8.6f,.06f,24),false);Motion(w,new Vector2(.0f,.12f),new Vector2(2,7));
            foreach(float x in new[]{29.6f,39.4f})Box(p,"Canal bank",stone,new Vector3(x,top+.23f,0),new Vector3(.65f,.5f,26),true);
            Box(p,"Upper pool support",stone,new Vector3(34.5f,(top+2.1f+bottom)*.5f,12.5f),new Vector3(9,top+2.1f-bottom,3),true);
            var upper=Box(p,"Upper pool",water,new Vector3(34.5f,top+2.13f,12.6f),new Vector3(8.6f,.06f,2.6f),false);Motion(upper,new Vector2(0,.12f),new Vector2(2,1));
            var fall=Box(p,"Waterfall",water,new Vector3(34.5f,top+1.07f,10.95f),new Vector3(8.3f,2.14f,.12f),false);Motion(fall,new Vector2(0,-.8f),new Vector2(3,2));
            Box(p,"Waterfall foam",foam,new Vector3(34.5f,top+.08f,10.2f),new Vector3(8.2f,.08f,1.25f),false);
            // Mesh deck and ramps use shared samples. The first row overlaps the road edge by .7m.
            const int n=52;var v=new Vector3[(n+1)*2];var uv=new Vector2[v.Length];var tris=new int[n*6];
            for(int i=0;i<=n;i++){float x=Mathf.Lerp(8.3f,60f,i/(float)n);for(int s=0;s<2;s++){float z=s==0?-3.5f:3.5f;v[i*2+s]=new Vector3(x,DeckY(l,x,z)+.015f,z);uv[i*2+s]=new Vector2(x/5,s);}
                if(i<n){int a=i*2,t=i*6;tris[t]=a;tris[t+1]=a+1;tris[t+2]=a+2;tris[t+3]=a+1;tris[t+4]=a+3;tris[t+5]=a+2;}}
            var mesh=new Mesh{name="Bridge deck"};mesh.vertices=v;mesh.uv=uv;mesh.triangles=tris;mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,folder+"/Bridge_"+(meshIndex++)+".asset");
            var g=new GameObject("Driveable bridge and ramps");g.transform.SetParent(p,false);g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=asphalt;var col=g.AddComponent<MeshCollider>();col.sharedMesh=mesh;
            for(float x=13;x<=58;x+=3){float y=DeckY(l,x,0);var line=Box(p,"Center line",paint,new Vector3(x,y+.04f,0),new Vector3(1.5f,.025f,.12f),false);line.transform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(DeckY(l,x+.75f,0)-DeckY(l,x-.75f,0),1.5f)*Mathf.Rad2Deg);}
            foreach(int sign in new[]{-1,1}){Box(p,"Bridge guardrail",rail,new Vector3(34.5f,deck+.55f,sign*3.45f),new Vector3(13,.9f,.18f),true);for(float x=28;x<=41;x+=3.25f)Box(p,"Guardrail post",rail,new Vector3(x,deck+.48f,sign*3.45f),new Vector3(.18f,1,.25f),false);}
            // Support posts under the ramp and deck, outside the driving surface.
            foreach(float x in new[]{24f,27f,42f,46f})foreach(int sign in new[]{-1,1}){float z=sign*2.9f,lo=GroundLocal(l,x,z)-.15f,hi=DeckY(l,x,z)-.08f;if(hi>lo)Box(p,"Bridge pier",stone,new Vector3(x,(lo+hi)*.5f,z),new Vector3(.7f,hi-lo,.7f),false);}
            Physics.SyncTransforms();
            // Check actual mesh hits and clearance above existing terrain along both lanes.
            for(float x=9;x<=59;x+=2)foreach(float z in new[]{-2f,2f}){var q=p.TransformPoint(new Vector3(x,DeckY(l,x,z),z));if(!col.Raycast(new Ray(q+Vector3.up*4,Vector3.down),out var h,8)||h.normal.y<.85f||!Ground(q,out var gy)||h.point.y<gy-.04f)throw new InvalidOperationException("Cầu không đạt kiểm tra độ dốc/collider tại "+q);}
        }
    }
}
