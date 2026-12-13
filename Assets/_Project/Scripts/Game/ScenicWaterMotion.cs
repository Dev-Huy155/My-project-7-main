using UnityEngine;
namespace PoliceChase.Game
{
    // Per-renderer UV scroll; does not modify shared assets or physics.
    [DisallowMultipleComponent]
    public sealed class ScenicWaterMotion : MonoBehaviour
    {
        public Vector2 speed = new Vector2(.045f,.02f);
        public Vector2 tiling = new Vector2(5f,5f);
        Renderer target; MaterialPropertyBlock block;
        static readonly int BaseMapST=Shader.PropertyToID("_BaseMap_ST");
        static readonly int MainTexST=Shader.PropertyToID("_MainTex_ST");
        void Awake(){target=GetComponent<Renderer>();block=new MaterialPropertyBlock();}
        void Update(){if(target==null)return;float t=Time.time;var st=new Vector4(tiling.x,tiling.y,Mathf.Repeat(t*speed.x,1),Mathf.Repeat(t*speed.y,1));target.GetPropertyBlock(block);block.SetVector(BaseMapST,st);block.SetVector(MainTexST,st);target.SetPropertyBlock(block);}
    }
}
