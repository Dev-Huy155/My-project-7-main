using UnityEngine;
using UnityEngine.InputSystem;
using PoliceChase.Vehicles;
using PoliceChase.UI;
using System.Collections;

namespace PoliceChase.Game
{
    // V6.7: only handles region labels/optional travel. No runtime terrain generation or NavMesh bake.
    public sealed class CityExpansion : MonoBehaviour
    {
        public static readonly string[] DistrictNames={"Trung tâm cao tầng","Đô thị sinh thái","Khu công nghiệp","Vùng tuyết","Vùng núi","Đồng bằng","Rừng rậm","Sa mạc"};
        public string CurrentDistrict {get;private set;}="Thành phố gốc";
        Terrain[] outerTiles;
        GameplayBootstrap game; readonly Transform[] points=new Transform[8]; Vector3 start; Quaternion startRot; bool ready;
        public void Initialize(GameplayBootstrap owner){game=owner;}
        IEnumerator Start(){while(SceneLoader.IsLoading)yield return null;yield return null;if(game==null||game.Player==null)yield break;start=game.Player.transform.position;startRot=game.Player.transform.rotation;for(int i=0;i<points.Length;i++){var go=GameObject.Find("RegionArrival_"+i);if(go!=null)points[i]=go.transform;}ready=points[0]!=null;outerTiles=Terrain.activeTerrains;}
        void Update(){if(game==null||game.Player==null)return;
            if(!ready){var keys=Keyboard.current;if(keys!=null&&(keys.f4Key.wasPressedThisFrame||keys.f6Key.wasPressedThisFrame||keys.f7Key.wasPressedThisFrame||keys.f8Key.wasPressedThisFrame||keys.f9Key.wasPressedThisFrame||keys.f10Key.wasPressedThisFrame||keys.f11Key.wasPressedThisFrame||keys.f12Key.wasPressedThisFrame))game.Toast("Chưa tạo map: dừng Play, dùng Tools > Police Chase > V7.0.");return;}var p=game.Player.transform.position;float best=255f;CurrentDistrict="Thành phố / đường nối";for(int i=0;i<points.Length;i++){if(points[i]==null)continue;var v=points[i].position;v.z+=35;float d=Vector2.Distance(new Vector2(p.x,p.z),new Vector2(v.x,v.z));if(d<best){best=d;CurrentDistrict=DistrictNames[i];}}
            // Keep all original shortcuts; use new tile footprint only on the added V8.1 perimeter.
            if(outerTiles!=null)foreach(var t in outerTiles){if(t==null||!t.isActiveAndEnabled||t.terrainData==null||!t.name.StartsWith("Outer_",System.StringComparison.Ordinal))continue;var o=t.GetPosition();var size=t.terrainData.size;if(p.x<o.x||p.x>=o.x+size.x||p.z<o.z||p.z>=o.z+size.z)continue;for(int i=0;i<DistrictNames.Length;i++)if(t.name.EndsWith("_"+DistrictNames[i],System.StringComparison.Ordinal)){CurrentDistrict=DistrictNames[i];break;}break;}
            if(game.IsPaused||game.IsEnded||GameSession.Mode!=GameMode.FreeRoam)return;var kb=Keyboard.current;if(kb==null)return;int k=-1;if(kb.f6Key.wasPressedThisFrame)k=0;else if(kb.f7Key.wasPressedThisFrame)k=1;else if(kb.f8Key.wasPressedThisFrame)k=2;else if(kb.f9Key.wasPressedThisFrame)k=3;else if(kb.f10Key.wasPressedThisFrame)k=4;else if(kb.f11Key.wasPressedThisFrame)k=5;else if(kb.f12Key.wasPressedThisFrame)k=6;else if(kb.f4Key.wasPressedThisFrame)k=7;else if(kb.f5Key.wasPressedThisFrame)k=8;if(k<0)return;if(k!=8&&points[k]==null)return;
            game.Player.Teleport(k==8?start+Vector3.up*.3f:points[k].position+Vector3.up*1.2f,k==8?startRot:Quaternion.identity);foreach(var cam in FindObjectsByType<CarCameraFollow>(FindObjectsSortMode.None))if(cam.target==game.Player.transform)cam.SnapToTarget();game.Toast(k==8?"Về điểm xuất phát":DistrictNames[k]);}
    }
}
