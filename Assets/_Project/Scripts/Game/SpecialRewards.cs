using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PoliceChase.UI;

namespace PoliceChase.Game
{
    // Optional runtime module, does not edit scene assets or player tuning.
    public sealed class SpecialRewards : MonoBehaviour
    {
        enum Kind { Repair, Nitro, Shield }
        sealed class Pickup { public Kind kind; public Transform root, icon; public Vector3 ground; public float phase; }
        static readonly string[] Names = { "Thợ sửa xe", "Thợ săn vật phẩm", "Truy nã cực hạn", "Sống sót 3 phút", "Tốc độ ánh sáng", "Thoát truy nã 6 sao" };
        static readonly string[] Goals = { "Hồi máu bằng vật phẩm", "Nhặt 5 vật phẩm đặc biệt trong 1 ván", "Đạt 6 sao", "Sống sót 180 giây ở chế độ truy đuổi", "Giữ 120 km/h trong 3 giây", "Cắt đuôi thành công sau khi đạt 6 sao" };
        static readonly int[] Rewards = { 50, 100, 150, 150, 100, 250 };
        static readonly Color[] Colors = { new Color(.15f,.95f,.35f), new Color(.15f,.65f,1f), new Color(.9f,.3f,1f) };
        const int MaxPickups = 9;
        readonly List<Pickup> pickups = new List<Pickup>();
        readonly Material[] materials = new Material[3];
        Material white;
        GameplayBootstrap game;
        Minimap map;
        RectTransform status, panel;
        Text statusText, detailText;
        bool ready, expanded, reachedSix;
        int collected, previousWanted;
        float nextSpawn, nextUI, speedHold;
        Vector3 previousPosition;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHook() { SceneManager.sceneLoaded -= Attach; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallHook() { SceneManager.sceneLoaded -= Attach; SceneManager.sceneLoaded += Attach; }
        static void Attach(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "ok1") return;
            foreach(var root in scene.GetRootGameObjects())
            foreach(var g in root.GetComponentsInChildren<GameplayBootstrap>(false))
                if(g.isActiveAndEnabled && g.GetComponent<SpecialRewards>() == null) { g.gameObject.AddComponent<SpecialRewards>(); return; }
        }
        IEnumerator Start()
        {
            game = GetComponent<GameplayBootstrap>();
            while(SceneLoader.IsLoading) yield return null;
            if(game == null || game.Player == null || game.Health == null || game.IsEnded) yield break;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if(shader == null) shader = Shader.Find("Unlit/Color");
            if(shader == null) shader = Shader.Find("Standard");
            if(shader == null) yield break;
            for(int i=0;i<3;i++) materials[i] = MakeMaterial(shader,Colors[i]);
            white=MakeMaterial(shader,Color.white);
            map=FindFirstObjectByType<Minimap>();
            previousPosition=game.Player.transform.position;
            previousWanted=game.Dispatcher==null?0:game.Dispatcher.WantedLevel;
            reachedSix=previousWanted>=6;
            ready=true;
        }
        static Material MakeMaterial(Shader shader, Color color)
        {
            var m=new Material(shader);
            if(m.HasProperty("_BaseColor")) m.SetColor("_BaseColor",color);
            if(m.HasProperty("_Color")) m.SetColor("_Color",color);
            return m;
        }
        void LateUpdate()
        {
            if(!ready || game == null || game.Player == null) return;
            bool playing=!game.IsEnded && !game.IsPaused && !SceneLoader.IsLoading;
            if(status==null) BuildHUD();
            bool show=playing && (map==null || !map.Big);
            if(status!=null) status.gameObject.SetActive(show);
            if(panel!=null) panel.gameObject.SetActive(show && expanded);
            var pos=game.Player.transform.position;
            if(!playing){ previousPosition=pos; if(game.IsEnded) ClearPickups(); return; }
            var kb=Keyboard.current;
            if(show && kb!=null && kb.kKey.wasPressedThisFrame) expanded=!expanded;
            if(panel!=null) panel.gameObject.SetActive(show && expanded);
            float dt=Time.deltaTime;
            bool continuous=(pos-previousPosition).sqrMagnitude < Mathf.Pow(Mathf.Max(3f,game.Player.SpeedKmh/3.6f*dt*2f+2f),2f) && dt<=.25f;
            previousPosition=pos;
            for(int i=pickups.Count-1;i>=0;i--)
            {
                var p=pickups[i];
                if(p.root==null){pickups.RemoveAt(i);continue;}
                Vector3 delta=pos-p.ground;
                if(delta.sqrMagnitude>180f*180f){Destroy(p.root.gameObject);pickups.RemoveAt(i);continue;}
                p.icon.localPosition=Vector3.up*(1.8f+.22f*Mathf.Sin(Time.time*3f+p.phase));
                p.icon.Rotate(0,95f*dt,0,Space.World);
                if(continuous && Mathf.Abs(delta.y)<3.5f && delta.x*delta.x+delta.z*delta.z<9f && Apply(p.kind))
                { Destroy(p.root.gameObject); pickups.RemoveAt(i); collected++; if(collected>=5) Unlock(1); }
            }
            if(Time.time>=nextSpawn){nextSpawn=Time.time+1.15f; if(pickups.Count<MaxPickups) TrySpawn(pos);}
            int wanted=game.Dispatcher==null?0:game.Dispatcher.WantedLevel;
            if(GameSession.Mode==GameMode.Chase)
            {
                if(wanted>=6){reachedSix=true;Unlock(2);}
                if(game.Elapsed>=180f) Unlock(3);
                if(previousWanted>0 && wanted==0){if(reachedSix && game.Dispatcher.CurrentMessage=="ĐÃ CẮT ĐUÔI!") Unlock(5);reachedSix=false;}
            }
            previousWanted=wanted;
            speedHold=continuous && game.Player.IsGrounded && game.Player.SpeedKmh>=120f ? speedHold+dt : 0f;
            if(speedHold>=3f) Unlock(4);
            if(Time.unscaledTime>=nextUI){nextUI=Time.unscaledTime+.15f; RefreshHUD();}
        }
        bool Apply(Kind k)
        {
            switch(k)
            {
                case Kind.Repair:
                    float healed=game.Health.Heal(game.Health.Max*.30f);
                    if(healed<=.01f)return false;
                    game.Toast("HỒI MÁU +"+Mathf.CeilToInt(healed)+" HP"); Unlock(0); return true;
                case Kind.Nitro:
                    if(game.Nitro==null || !game.Nitro.enabled || game.Nitro.Charge01>=.99f)return false;
                    game.Nitro.Refill();game.Toast("NITRO ĐẦY BÌNH!");return true;
                default:
                    if(!game.Health.ActivateShield(10f))return false;
                    game.Toast("KHIÊN VA CHẠM · 10 GIÂY");return true;
            }
        }
        void Unlock(int i)
        {
            if(!SaveSystem.TryUnlockAchievementV77(i,Rewards[i]))return;
            GameSession.RunCoins+=Rewards[i];
            game.Toast("THÀNH TÍCH: "+Names[i]+" · +"+Rewards[i]+" xu");
        }
        static bool IsRoad(Collider c)
        {
            if(c==null || c.attachedRigidbody!=null)return false;
            for(var t=c.transform;t!=null;t=t.parent)
            {
                string n=t.name;
                if(n.StartsWith("road_",System.StringComparison.OrdinalIgnoreCase) || n.StartsWith("ConnectedRoads",System.StringComparison.Ordinal) || n=="CityExitRoad_Collider")return true;
            }
            var mc=c as MeshCollider;
            return mc!=null && mc.sharedMesh!=null && mc.sharedMesh.name.StartsWith("road_",System.StringComparison.OrdinalIgnoreCase);
        }
        void TrySpawn(Vector3 pos)
        {
            for(int j=0;j<24;j++)
            {
                var dir=Random.insideUnitCircle.normalized; float d=Random.Range(22f,100f);
                Vector3 probe=pos+new Vector3(dir.x*d,70f,dir.y*d);
                if(!Physics.Raycast(probe,Vector3.down,out var hit,140f,~0,QueryTriggerInteraction.Ignore) || !IsRoad(hit.collider) || hit.normal.y<.85f || Mathf.Abs(hit.point.y-pos.y)>12f) continue;
                Vector3 p=hit.point;
                if(pickups.Exists(x=>(x.ground-p).sqrMagnitude<18f*18f))continue;
                bool roadClear=true;
                foreach(var off in new[]{Vector3.right,Vector3.left,Vector3.forward,Vector3.back})
                    if(!Physics.Raycast(p+off*1.4f+Vector3.up*2f,Vector3.down,out var edge,4f,~0,QueryTriggerInteraction.Ignore) || !IsRoad(edge.collider) || Mathf.Abs(edge.point.y-p.y)>.4f){roadClear=false;break;}
                if(!roadClear || Physics.CheckSphere(p+Vector3.up*1.8f,1.1f,~0,QueryTriggerInteraction.Ignore))continue;
                int[] counts=new int[3]; foreach(var x in pickups)counts[(int)x.kind]++;
                int kind=Random.Range(0,3); for(int i=0;i<3;i++)if(counts[i]<counts[kind])kind=i;
                Create((Kind)kind,p); return;
            }
        }
        void Create(Kind kind,Vector3 ground)
        {
            int k=(int)kind;
            var root=new GameObject("SpecialPickup_"+kind).transform;
            root.SetParent(transform,false);root.position=ground;
            var icon=new GameObject("FloatingIcon").transform;icon.SetParent(root,false);icon.localPosition=Vector3.up*1.8f;
            Prim(icon,PrimitiveType.Sphere,materials[k],Vector3.zero,new Vector3(1.6f,1.6f,1.6f));
            if(kind==Kind.Repair)
            {
                Prim(icon,PrimitiveType.Cube,white,new Vector3(0,0,.76f),new Vector3(1.05f,.3f,.24f));
                Prim(icon,PrimitiveType.Cube,white,new Vector3(0,0,.76f),new Vector3(.3f,1.05f,.24f));
                Prim(icon,PrimitiveType.Cube,white,new Vector3(0,0,-.76f),new Vector3(1.05f,.3f,.24f));
                Prim(icon,PrimitiveType.Cube,white,new Vector3(0,0,-.76f),new Vector3(.3f,1.05f,.24f));
            }
            else if(kind==Kind.Nitro)
            {
                Prim(icon,PrimitiveType.Cube,white,Vector3.zero,new Vector3(.52f,1.85f,.52f)).localRotation=Quaternion.Euler(0,0,-25);
                Prim(icon,PrimitiveType.Cube,white,new Vector3(.15f,-.12f,0),new Vector3(.9f,.35f,1.7f));
            }
            else
            {
                Prim(icon,PrimitiveType.Cube,white,Vector3.zero,new Vector3(1.2f,1.2f,1.2f)).localRotation=Quaternion.Euler(45,45,45);
            }
            Prim(root,PrimitiveType.Cylinder,materials[k],new Vector3(0,.06f,0),new Vector3(2.5f,.025f,2.5f));
            pickups.Add(new Pickup{kind=kind,root=root,icon=icon,ground=ground,phase=Random.value*6f});
        }
        static Transform Prim(Transform parent,PrimitiveType type,Material mat,Vector3 pos,Vector3 scale)
        {
            var go=GameObject.CreatePrimitive(type);go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localScale=scale;
            var collider=go.GetComponent<Collider>();if(collider!=null){collider.enabled=false;Destroy(collider);}
            var r=go.GetComponent<Renderer>();r.sharedMaterial=mat;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }
        void BuildHUD()
        {
            foreach(var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if(canvas.name!="HUD" || canvas.gameObject.scene!=gameObject.scene)continue;
                var safe=canvas.transform.Find("SafeArea");if(safe==null)continue;
                var bg=UIKit.Box(safe,"SpecialStatus_V77",new Color(.025f,.05f,.12f,.86f));bg.raycastTarget=false;status=bg.rectTransform;
                UIKit.Place(status,new Vector2(0,1),new Vector2(28,-362),new Vector2(350,54));
                statusText=UIKit.Label(status,"",20,UIKit.TextColor);UIKit.Place(statusText.rectTransform,new Vector2(.5f,.5f),Vector2.zero,new Vector2(330,50));
                var box=UIKit.Box(safe,"Achievements_V77",new Color(.025f,.05f,.12f,.96f));box.raycastTarget=false;panel=box.rectTransform;
                UIKit.Place(panel,new Vector2(.5f,.5f),Vector2.zero,new Vector2(710,510));
                var title=UIKit.Label(panel,"THÀNH TÍCH · K để đóng",32,UIKit.Gold);UIKit.Place(title.rectTransform,new Vector2(.5f,1),new Vector2(0,-12),new Vector2(680,52));
                detailText=UIKit.Label(panel,"",22,UIKit.TextColor,TextAnchor.UpperLeft,false);UIKit.Place(detailText.rectTransform,new Vector2(0,1),new Vector2(22,-74),new Vector2(666,418));
                detailText.verticalOverflow=VerticalWrapMode.Truncate;detailText.lineSpacing=1.12f;
                panel.gameObject.SetActive(false);RefreshHUD();return;
            }
        }
        void RefreshHUD()
        {
            if(statusText==null)return;
            int done=0; for(int i=0;i<6;i++)if(SaveSystem.HasAchievementV77(i))done++;
            statusText.text=game.Health.ShieldActive ? $"KHIÊN: {game.Health.ShieldSecondsLeft:0.0}s · K: {done}/6" : $"Vật phẩm: {collected}/5 · K: {done}/6";
            if(expanded && detailText!=null)
            {
                var b=new System.Text.StringBuilder();
                for(int i=0;i<6;i++)b.Append(SaveSystem.HasAchievementV77(i)?"[X] ":"[ ] ").Append(Names[i]).Append(" · +").Append(Rewards[i]).Append(" xu\n    ").Append(Goals[i]).Append('\n');
                detailText.text=b.ToString();
            }
        }
        void ClearPickups(){foreach(var p in pickups)if(p.root!=null)Destroy(p.root.gameObject);pickups.Clear();}
        void OnDestroy(){ClearPickups();foreach(var m in materials)if(m!=null)Destroy(m);if(white!=null)Destroy(white);if(status!=null)Destroy(status.gameObject);if(panel!=null)Destroy(panel.gameObject);}
    }
}
