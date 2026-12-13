using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PoliceChase.Vehicles;

namespace PoliceChase.Police
{
    /// <summary>
    /// Dựng xe cảnh sát bằng khối hộp lúc đang chơi (không cần prefab):
    /// thân xanh đậm + sọc trắng, đèn còi đỏ/xanh nhấp nháy, 4 bánh, CarController + PoliceAI.
    /// </summary>
    public enum PoliceUnitKind { Patrol, Tactical, Armored }

    public static class PoliceCarFactory
    {
        static Material bodyMat, whiteMat, glassMat, wheelMat, redMat, blueMat, liveryMat, tacticalMat, armorMat, steelMat, amberMat;
        static readonly Dictionary<Mesh, Mesh> paintedMeshes = new Dictionary<Mesh, Mesh>();

        /// <param name="model">Tuỳ chọn: model xe (vd. từ bộ Cartoon City). Null = dựng xe khối hộp.</param>
        public static PoliceAI Build(Vector3 position, Quaternion rotation, Transform target, GameObject model = null, PoliceUnitKind kind = PoliceUnitKind.Patrol)
        {
            if (model != null && kind == PoliceUnitKind.Patrol) return BuildFromModel(position, rotation, target, model);

            EnsureMaterials();

            bool tactical = kind == PoliceUnitKind.Tactical, armored = kind == PoliceUnitKind.Armored;
            var root = new GameObject(armored ? "Police_Armored" : tactical ? "Police_Tactical" : "PoliceCar");
            root.SetActive(false); // gắn xong hết rồi mới bật, để Awake của các script chạy đúng
            root.transform.SetPositionAndRotation(position, rotation);

            root.AddComponent<Rigidbody>();
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.35f, 0f);
            col.size = new Vector3(1.9f, 0.9f, 4.4f);
            if (armored) { col.center = new Vector3(0f,.98f,0f); col.size = new Vector3(2.42f,2.28f,4.8f); }
            if (tactical) { col.center = new Vector3(0f,.45f,0f); col.size = new Vector3(2.04f,1.12f,4.5f); }
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            if(armored)
            {
                // Tall, angular armored transport: broad cab, heavy box body, dark panels.
                Part(PrimitiveType.Cube,"Armor chassis",visual,new Vector3(0,.38f,0),new Vector3(2.4f,.76f,4.8f),Quaternion.identity,armorMat);
                Part(PrimitiveType.Cube,"Armored troop cabin",visual,new Vector3(0,1.25f,-.65f),new Vector3(2.36f,1.68f,3.25f),Quaternion.identity,armorMat);
                Part(PrimitiveType.Cube,"Angular hood",visual,new Vector3(0,.78f,1.64f),new Vector3(2.18f,.7f,1.45f),Quaternion.Euler(-7f,0,0),steelMat);
                Part(PrimitiveType.Cube,"Armored windshield",visual,new Vector3(0,1.45f,1.02f),new Vector3(1.8f,.45f,.12f),Quaternion.Euler(13f,0,0),glassMat);
                Part(PrimitiveType.Cube,"Roof armor",visual,new Vector3(0,2.1f,-.65f),new Vector3(2.42f,.16f,3.32f),Quaternion.identity,steelMat);
                Part(PrimitiveType.Cube,"Grille",visual,new Vector3(0,.62f,2.41f),new Vector3(1.5f,.37f,.08f),Quaternion.identity,wheelMat);
                for(int side=-1;side<=1;side+=2)
                {
                    Part(PrimitiveType.Cube,"White armor stripe",visual,new Vector3(side*1.195f,1.03f,-.65f),new Vector3(.05f,.35f,3.12f),Quaternion.identity,whiteMat);
                    Part(PrimitiveType.Cube,"Armored window",visual,new Vector3(side*1.19f,1.57f,.47f),new Vector3(.08f,.40f,.60f),Quaternion.identity,glassMat);
                    Part(PrimitiveType.Cube,"Side armor",visual,new Vector3(side*1.21f,1.48f,-.90f),new Vector3(.12f,.62f,1.5f),Quaternion.identity,steelMat);
                    Part(PrimitiveType.Cube,"Headlamp",visual,new Vector3(side*.90f,.62f,2.43f),new Vector3(.32f,.22f,.08f),Quaternion.identity,whiteMat);
                    Part(PrimitiveType.Cube,"Rear lamp",visual,new Vector3(side*.88f,.82f,-2.42f),new Vector3(.24f,.22f,.08f),Quaternion.identity,redMat);
                }
                Part(PrimitiveType.Cube,"Heavy front bumper",visual,new Vector3(0,.35f,2.46f),new Vector3(2.45f,.35f,.27f),Quaternion.identity,wheelMat);
                Part(PrimitiveType.Cube,"Rear bumper",visual,new Vector3(0,.35f,-2.46f),new Vector3(2.45f,.35f,.27f),Quaternion.identity,wheelMat);
                RoofLabel(visual,"ARMORED",new Vector3(0,2.20f,-.95f),.17f);
            }
            else if(tactical)
            {
                // Low, wide navy interceptor, prominent white hood and roof lettering.
                Part(PrimitiveType.Cube,"Interceptor body",visual,new Vector3(0,.34f,0),new Vector3(2.04f,.68f,4.5f),Quaternion.identity,tacticalMat);
                Part(PrimitiveType.Cube,"Cabin",visual,new Vector3(0,.88f,-.28f),new Vector3(1.72f,.5f,2.08f),Quaternion.identity,glassMat);
                Part(PrimitiveType.Cube,"White roof",visual,new Vector3(0,1.15f,-.28f),new Vector3(1.78f,.10f,2.12f),Quaternion.identity,whiteMat);
                Part(PrimitiveType.Cube,"White hood",visual,new Vector3(0,.69f,1.41f),new Vector3(1.52f,.04f,1.43f),Quaternion.identity,whiteMat);
                Part(PrimitiveType.Cube,"Bumper",visual,new Vector3(0,.30f,2.25f),new Vector3(2.09f,.27f,.18f),Quaternion.identity,wheelMat);
                Part(PrimitiveType.Cube,"Spoiler",visual,new Vector3(0,.95f,-2.03f),new Vector3(1.84f,.13f,.38f),Quaternion.identity,tacticalMat);
                foreach(int side in new[]{-1,1})
                {
                    Part(PrimitiveType.Cube,"White side marking",visual,new Vector3(side*1.03f,.42f,0),new Vector3(.045f,.3f,3.5f),Quaternion.identity,whiteMat);
                    Part(PrimitiveType.Cube,"Headlamp",visual,new Vector3(side*.71f,.50f,2.26f),new Vector3(.46f,.15f,.05f),Quaternion.identity,whiteMat);
                    Part(PrimitiveType.Cube,"Rear lamp",visual,new Vector3(side*.71f,.49f,-2.26f),new Vector3(.46f,.15f,.05f),Quaternion.identity,redMat);
                    Part(PrimitiveType.Cube,"Spoiler mount",visual,new Vector3(side*.62f,.80f,-2.03f),new Vector3(.12f,.24f,.13f),Quaternion.identity,tacticalMat);
                }
                RoofLabel(visual,"SWAT",new Vector3(0,1.215f,-.53f),.23f,tacticalMat.color);
            }
            else
            {
                Part(PrimitiveType.Cube,"Body",visual,new Vector3(0,.35f,0),new Vector3(1.9f,.7f,4.4f),Quaternion.identity,whiteMat);
                Part(PrimitiveType.Cube,"DoorStripe",visual,new Vector3(0,.4f,0),new Vector3(1.94f,.26f,3.2f),Quaternion.identity,bodyMat);
                Part(PrimitiveType.Cube,"Cabin",visual,new Vector3(0,.95f,-.3f),new Vector3(1.7f,.55f,2.2f),Quaternion.identity,glassMat);
            }
            float lightHeight = armored ? 2.36f : 1.36f;
            float lightZ=armored?.45f:.42f;
            var red = Part(PrimitiveType.Cube,"LightRed",visual,new Vector3(-.43f,lightHeight,lightZ),new Vector3(.72f,.20f,.34f),Quaternion.identity,redMat);
            var blue = Part(PrimitiveType.Cube,"LightBlue",visual,new Vector3(.43f,lightHeight,lightZ),new Vector3(.72f,.20f,.34f),Quaternion.identity,blueMat);

            var car = root.AddComponent<CarController>();
            car.maxSpeed = 33f;
            car.acceleration = 15f;
            car.showDebugHud = false;
            if (tactical) { car.maxSpeed = 37f; car.acceleration = 18f; car.grip = 12f; car.mass = 1400f; }
            if (armored) { car.maxSpeed = 27f; car.acceleration = 12f; car.mass = 2250f; car.springStrength = 65000f; car.springDamper = 6500f; car.turnRate = 82f; car.wheelOffset = new Vector2(1.01f,1.53f); car.wheelRadius=.45f; }

            string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            float x = car.wheelOffset.x, z = car.wheelOffset.y, y = car.wheelAnchorHeight - car.suspensionLength * 0.8f;
            Vector3[] positions = { new Vector3(-x, y, z), new Vector3(x, y, z), new Vector3(-x, y, -z), new Vector3(x, y, -z) };
            car.wheelVisuals = new Transform[4];
            float d = car.wheelRadius * 2f;
            for (int i = 0; i < 4; i++)
            {
                var pivot = new GameObject(names[i]).transform;
                pivot.SetParent(root.transform, false);
                pivot.localPosition = positions[i];
                Part(PrimitiveType.Cylinder, "Mesh", pivot, Vector3.zero, new Vector3(d, armored ? .23f : .15f, d), Quaternion.Euler(0f, 0f, 90f), wheelMat);
                car.wheelVisuals[i] = pivot;
            }

            var ai = root.AddComponent<PoliceAI>();
            ai.target = target;
            ai.UnitKind = kind;
            if (tactical) { ai.visionRange = 140f; ai.cornerSpeed = 14f; }
            if (armored) { ai.cornerSpeed = 9f; ai.ramDistance = 12f; }
            ai.lightRed = red.GetComponent<Renderer>();
            ai.lightBlue = blue.GetComponent<Renderer>();

            root.SetActive(true);
            return ai;
        }

        static void RoofLabel(Transform parent,string value,Vector3 pos,float size,Color? color=null)
        {
            var go=new GameObject(value+" roof label");go.transform.SetParent(parent,false);go.transform.localPosition=pos;go.transform.localRotation=Quaternion.Euler(90f,0,0);
            var label=go.AddComponent<TextMesh>();label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.text=value;label.fontSize=48;label.characterSize=size;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;label.color=color??Color.white;
            if(label.font!=null)go.GetComponent<MeshRenderer>().sharedMaterial=label.font.material;
        }
        static PoliceAI BuildFromModel(Vector3 position, Quaternion rotation, Transform target, GameObject model)
        {
            EnsureMaterials();
            var root = new GameObject("PoliceCar");
            root.SetActive(false);
            root.transform.SetPositionAndRotation(position, rotation);
            root.AddComponent<Rigidbody>();
            var col = root.AddComponent<BoxCollider>();
            var car = root.AddComponent<CarController>();
            car.maxSpeed = 33f;
            car.acceleration = 15f;
            car.showDebugHud = false;

            // The original scene references a civilian Car_16 instance, not a clean prefab.
            // Never clone its active traffic controller into a police car.
            var inst = Object.Instantiate(model, root.transform, false);
            foreach (var traffic in inst.GetComponentsInChildren<TrafficCar>(true)) Object.DestroyImmediate(traffic);
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            inst.SetActive(true);
            Bounds b = CarModelFitter.Attach(root.transform, inst, col, car);
            ApplyLivery(inst);

            // Đèn còi trên nóc xe
            var lights = new GameObject("SirenLights").transform;
            lights.SetParent(root.transform, false);
            float topY = b.max.y + 0.09f;
            Part(PrimitiveType.Cube, "LightbarBase", lights, new Vector3(0f, topY-.08f, b.center.z-.2f), new Vector3(1.35f,.10f,.40f), Quaternion.identity, bodyMat);
            var red = Part(PrimitiveType.Cube, "LightRed", lights, new Vector3(-0.35f, topY, b.center.z - 0.2f), new Vector3(0.6f, 0.18f, 0.3f), Quaternion.identity, redMat);
            var blue = Part(PrimitiveType.Cube, "LightBlue", lights, new Vector3(0.35f, topY, b.center.z - 0.2f), new Vector3(0.6f, 0.18f, 0.3f), Quaternion.identity, blueMat);

            var ai = root.AddComponent<PoliceAI>();
            ai.target = target;
            ai.lightRed = red.GetComponent<Renderer>();
            ai.lightBlue = blue.GetComponent<Renderer>();

            root.SetActive(true);
            return ai;
        }

        static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Quaternion rot, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var partCollider = go.GetComponent<Collider>();
            if (partCollider != null) { partCollider.enabled = false; Object.Destroy(partCollider); }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static void EnsureMaterials()
        {
            if (bodyMat != null) return;
            bodyMat = Mat(new Color(0.025f, 0.22f, 0.65f));
            whiteMat = Mat(new Color(0.95f, 0.95f, 0.95f));
            glassMat = Mat(new Color(0.1f, 0.12f, 0.15f));
            wheelMat = Mat(new Color(0.08f, 0.08f, 0.08f));
            redMat = Mat(new Color(1f, 0.1f, 0.1f));
            blueMat = Mat(new Color(0.1f, 0.35f, 1f));
            tacticalMat=Mat(new Color(.025f,.10f,.28f)); armorMat=Mat(new Color(.14f,.19f,.25f)); steelMat=Mat(new Color(.29f,.35f,.43f)); amberMat=Mat(new Color(1f,.65f,.08f));
            liveryMat = Mat(Color.white);
            liveryMat.name = "Police white and blue paint";
            var tex = new Texture2D(2, 128, TextureFormat.RGBA32, false) { name = "Police blue stripe", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[256];
            for (int y=0; y<128; y++)
            {
                float t=y/127f;
                Color c = t>=.26f && t<=.53f ? new Color(.035f,.25f,.78f) : new Color(.95f,.97f,1f);
                pixels[2*y]=pixels[2*y+1]=c;
            }
            tex.SetPixels(pixels); tex.Apply(false,true);
            if(liveryMat.HasProperty("_BaseMap"))liveryMat.SetTexture("_BaseMap",tex);
            if(liveryMat.HasProperty("_MainTex"))liveryMat.SetTexture("_MainTex",tex);
            if(liveryMat.HasProperty("_Smoothness"))liveryMat.SetFloat("_Smoothness",.45f);
        }

        // Only replace the body paint slot. Glass, wheels, headlights and metal retain original materials.
        // Remap the paint UVs on a cached mesh copy: never edit the civilian shared mesh or material.
        static void ApplyLivery(GameObject model)
        {
            foreach(var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf=r.GetComponent<MeshFilter>(); if(mf==null||mf.sharedMesh==null)continue;
                var mats=r.sharedMaterials;var mesh=mf.sharedMesh;
                var slots=new List<int>();
                for(int i=0;i<mats.Length&&i<mesh.subMeshCount;i++)
                    if(mats[i]!=null&&mats[i].name.IndexOf("Car_Color",System.StringComparison.OrdinalIgnoreCase)>=0)slots.Add(i);
                if(slots.Count==0)continue;
                bool striped=false;
                if(mesh.isReadable)
                {
                    if(!paintedMeshes.TryGetValue(mesh,out var copy)||copy==null)
                    {
                        var vertices=mesh.vertices;var uv=mesh.uv;
                        if(uv.Length!=vertices.Length)uv=new Vector2[vertices.Length];
                        var paint=new HashSet<int>();
                        foreach(int slot in slots)foreach(int index in mesh.GetIndices(slot))paint.Add(index);
                        var nonPaint=new HashSet<int>();
                        for(int i=0;i<mesh.subMeshCount;i++)if(!slots.Contains(i))foreach(int index in mesh.GetIndices(i))nonPaint.Add(index);
                        float min=float.PositiveInfinity,max=float.NegativeInfinity;
                        foreach(int i in paint){min=Mathf.Min(min,vertices[i].y);max=Mathf.Max(max,vertices[i].y);}
                        if(paint.Count>0&&max-min>.001f)
                        {
                            foreach(int i in paint)if(!nonPaint.Contains(i))uv[i]=new Vector2(.5f,Mathf.InverseLerp(min,max,vertices[i].y));
                            copy=Object.Instantiate(mesh);copy.name=mesh.name+" Police paint UV";copy.uv=uv;paintedMeshes[mesh]=copy;
                        }
                    }
                    if(copy!=null){mf.sharedMesh=copy;striped=true;}
                }
                foreach(int slot in slots){mats[slot]=striped?liveryMat:whiteMat;r.SetPropertyBlock(null,slot);}
                r.SetPropertyBlock(null);r.sharedMaterials=mats;
            }
        }

        static Material Mat(Color c)
        {
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            var shader = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
            if (shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }
    }
}
