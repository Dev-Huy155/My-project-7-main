using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PoliceChase.UI;

namespace PoliceChase.Game
{
    // V7.6: optional per-round regional missions, attached after the original bootstrap Awake.
    // Does not change scene assets, car tuning, NavMesh or the existing mission system.
    public sealed class RegionalMissions : MonoBehaviour
    {
        static readonly string[] Tasks = {
            "Giữ tốc độ từ 70 km/h", "Nhặt 3 vật phẩm xu", "Dùng Nitro khi xe đang chạy",
            "Lái xe trên mặt đất", "Thực hiện 3 lần nhảy Space", "Lái xe khám phá đồng bằng",
            "Nhặt 3 vật phẩm xu", "Giữ tốc độ từ 95 km/h"
        };
        static readonly float[] Goals = {8, 3, 3, 300, 3, 550, 3, 6};
        static readonly int[] Rewards = {100, 80, 90, 100, 120, 110, 100, 140};
        static readonly string[] ShortTasks = {"70 km/h", "Nhặt xu", "Nitro", "Quãng đường", "Nhảy", "Quãng đường", "Nhặt xu", "95 km/h"};
        const int CompletionBonus = 250;
        readonly float[] progress = new float[8];
        readonly bool[] completed = new bool[8];
        readonly Transform[] arrivals = new Transform[8];
        readonly List<RegionTile> tiles = new List<RegionTile>();
        GameplayBootstrap game;
        Minimap minimap;
        RectTransform panel, details;
        Text header, task, count, list;
        Image fill;
        bool initialized, expanded, paidBonus;
        float nextRefresh;
        int activeRegion = -1, previousRegion = -1, doneCount;
        Vector3 previousPosition;
        float previousJump;
        struct RegionTile { public Bounds bounds; public int region; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHook() { SceneManager.sceneLoaded -= Attach; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void InstallHook() { SceneManager.sceneLoaded -= Attach; SceneManager.sceneLoaded += Attach; }
        static void Attach(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "ok1") return;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var owner in root.GetComponentsInChildren<GameplayBootstrap>(false))
            {
                if (!owner.isActiveAndEnabled || owner.GetComponent<RegionalMissions>() != null) continue;
                owner.gameObject.AddComponent<RegionalMissions>();
                return;
            }
        }
        IEnumerator Start()
        {
            game = GetComponent<GameplayBootstrap>();
            if (game == null) yield break;
            while (SceneLoader.IsLoading) yield return null;
            if (game.Player == null || game.IsEnded) yield break;
            CacheRegions();
            bool hasRegion = tiles.Exists(t => t.region >= 0);
            foreach (var a in arrivals) if (a != null) hasRegion = true;
            if (!hasRegion) yield break; // Original map without regional expansion.
            minimap = FindFirstObjectByType<Minimap>();
            previousPosition = game.Player.transform.position;
            previousJump = game.Player.JumpCooldownLeft;
            activeRegion = previousRegion = RegionAt(previousPosition);
            Coin.Collected += OnCoin;
            initialized = true;
            BuildHUD();
            RefreshHUD();
        }
        void CacheRegions()
        {
            for (int i = 0; i < 8; i++)
            {
                var o = GameObject.Find("RegionArrival_" + i);
                if (o != null && o.scene == gameObject.scene) arrivals[i] = o.transform;
            }
            // Use actual tile footprint, not the root object's versioned name.
            foreach (var t in Terrain.activeTerrains)
            {
                if (t == null || t.gameObject.scene != gameObject.scene || t.terrainData == null) continue;
                int k = -2;
                if (t.name.StartsWith("City_foundation", System.StringComparison.Ordinal)) k = -1;
                else for (int i = 0; i < 8; i++)
                    if (t.name.EndsWith(CityExpansion.DistrictNames[i], System.StringComparison.Ordinal)) { k = i; break; }
                var p = t.GetPosition(); var s = t.terrainData.size;
                var bounds = new Bounds(p + s * .5f, s);
                // If terrain was renamed, identify it by a real arrival marker inside its footprint.
                if (k == -2)
                {
                    for (int i = 0; i < arrivals.Length; i++)
                    {
                        if (arrivals[i] == null) continue;
                        var a = arrivals[i].position;
                        if (a.x >= bounds.min.x && a.x < bounds.max.x && a.z >= bounds.min.z && a.z < bounds.max.z) { k = i; break; }
                    }
                }
                if (k != -2) tiles.Add(new RegionTile { region = k, bounds = bounds });
            }
        }
        int RegionAt(Vector3 p)
        {
            foreach (var t in tiles)
            {
                var b = t.bounds;
                if (p.x >= b.min.x && p.x < b.max.x && p.z >= b.min.z && p.z < b.max.z) return t.region;
            }
            if (tiles.Count > 0) return -1; // Outside known map, or city.
            // Compatibility for older maps / renamed terrain objects.
            int k = -1; float best = 200f * 200f;
            for (int i = 0; i < arrivals.Length; i++)
            {
                if (arrivals[i] == null) continue;
                var c = arrivals[i].position + Vector3.forward * 35f;
                float dx = p.x - c.x, dz = p.z - c.z, d = dx * dx + dz * dz;
                if (d < best) { best = d; k = i; }
            }
            return k;
        }
        void OnCoin(Coin coin, int value)
        {
            if (!initialized || !isActiveAndEnabled || game == null || game.Player == null || game.IsEnded || game.IsPaused || SceneLoader.IsLoading || coin == null) return;
            int k = RegionAt(game.Player.transform.position);
            if ((k == 1 || k == 6) && RegionAt(coin.transform.position) == k) AddProgress(k, 1f);
        }
        void AddProgress(int k, float amount)
        {
            if (k < 0 || k >= 8 || completed[k] || amount <= 0f) return;
            progress[k] = Mathf.Min(Goals[k], progress[k] + amount);
            if (progress[k] < Goals[k]) return;
            completed[k] = true;
            doneCount++;
            int reward = Rewards[k];
            bool all = doneCount == 8 && !paidBonus;
            if (all) { paidBonus = true; reward += CompletionBonus; }
            GameSession.RunCoins += reward;
            SaveSystem.AddCoins(reward);
            game.Toast(all ? "Hoàn thành 8 vùng! +" + reward + " xu" : "Nhiệm vụ vùng: +" + reward + " xu");
        }
        void LateUpdate()
        {
            if (!initialized || game == null || game.Player == null) return;
            var car = game.Player;
            Vector3 position = car.transform.position;
            float jump = car.JumpCooldownLeft;
            int k = RegionAt(position);
            float dt = Time.deltaTime;
            bool playing = !game.IsPaused && !game.IsEnded && !SceneLoader.IsLoading;
            if (panel != null) panel.gameObject.SetActive(playing && (minimap == null || !minimap.Big));
            if (!playing || dt <= 0f)
            {
                previousPosition = position; previousJump = jump; previousRegion = k; return;
            }
            var kb = Keyboard.current;
            if (kb != null && kb.jKey.wasPressedThisFrame) expanded = !expanded;
            activeRegion = k;
            Vector3 delta = position - previousPosition; delta.y = 0;
            float distance = delta.magnitude;
            var velocity = car.Body != null ? car.Body.linearVelocity : Vector3.zero;
            velocity.y = 0;
            // Reject F4-F12 travel, resets and large frame jumps. Count actual physical motion only.
            bool continuous = k == previousRegion && dt <= .25f && distance <= Mathf.Max(2f, velocity.magnitude * dt * 2f + 1f);
            if (previousRegion >= 0 && (previousRegion == 0 || previousRegion == 7) && !completed[previousRegion] && (k != previousRegion || !continuous)) progress[previousRegion] = 0f;
            if (k >= 0 && !completed[k])
            {
                bool driving = continuous && car.IsGrounded && car.ForwardSpeed > 2f && velocity.magnitude > 2f;
                switch (k)
                {
                    case 0: case 7:
                        if (driving && car.SpeedKmh >= (k == 0 ? 70f : 95f)) AddProgress(k, dt);
                        else progress[k] = 0f;
                        break;
                    case 2:
                        if (driving && game.Nitro != null && game.Nitro.Active) AddProgress(k, dt);
                        break;
                    case 3: case 5:
                        if (continuous && car.IsGrounded && velocity.magnitude > 2f) AddProgress(k, Mathf.Min(distance, velocity.magnitude * dt * 1.5f));
                        break;
                    case 4:
                        // A successful physics jump starts the existing cooldown; key presses alone do not count.
                        if (continuous && jump > previousJump + .2f) AddProgress(k, 1f);
                        break;
                }
            }
            previousPosition = position; previousJump = jump; previousRegion = k;
            if (panel == null) BuildHUD();
            if (Time.unscaledTime >= nextRefresh || (kb != null && kb.jKey.wasPressedThisFrame))
            { nextRefresh = Time.unscaledTime + .12f; RefreshHUD(); }
        }
        void BuildHUD()
        {
            if (panel != null) return;
            Canvas hud = null;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.name == "HUD" && c.gameObject.scene == gameObject.scene) { hud = c; break; }
            if (hud == null) return;
            var safe = hud.transform.Find("SafeArea");
            if (safe == null) return;
            var bg = UIKit.Box(safe, "RegionalMissionHUD_V76", new Color(.025f,.05f,.12f,.9f)); bg.raycastTarget = false;
            panel = bg.rectTransform;
            UIKit.Place(panel, new Vector2(1,1), new Vector2(-28,-145), new Vector2(430,142));
            header = MakeLabel(panel, "", 24, UIKit.Gold, 12, 8, 406, 34);
            task = MakeLabel(panel, "", 22, UIKit.TextColor, 12, 44, 406, 34);
            count = MakeLabel(panel, "", 19, UIKit.TextMuted, 12, 81, 406, 28);
            var track = UIKit.Box(panel,"ProgressTrack",new Color(.22f,.28f,.36f)); track.raycastTarget = false;
            UIKit.Place(track.rectTransform,new Vector2(0,1),new Vector2(12,-116),new Vector2(406,12));
            fill = UIKit.Box(track.transform,"Fill",UIKit.Success); fill.raycastTarget=false;
            UIKit.Place(fill.rectTransform,new Vector2(0,.5f),Vector2.zero,new Vector2(0,12));
            var d = UIKit.Box(panel,"MissionDetails",new Color(.025f,.05f,.12f,.95f)); d.raycastTarget=false; details=d.rectTransform;
            UIKit.Place(details,new Vector2(0,1),new Vector2(0,-150),new Vector2(430,365));
            list=MakeLabel(details,"",18,UIKit.TextColor,12,8,406,347);
            list.alignment = TextAnchor.UpperLeft;
            list.lineSpacing = 1.15f;
            details.gameObject.SetActive(false);
        }
        static Text MakeLabel(Transform p,string text,int size,Color color,float x,float y,float w,float h)
        {
            var label=UIKit.Label(p,text,size,color,TextAnchor.MiddleLeft,false);
            UIKit.Place(label.rectTransform,new Vector2(0,1),new Vector2(x,-y),new Vector2(w,h));
            label.resizeTextForBestFit=true; label.resizeTextMinSize=15; label.resizeTextMaxSize=size;
            label.verticalOverflow=VerticalWrapMode.Truncate;
            return label;
        }
        string ProgressText(int k)
        {
            if (completed[k]) return "Đã xong";
            if (k == 0 || k == 2 || k == 7) return $"{progress[k]:0.0}/{Goals[k]:0} s";
            if (k == 3 || k == 5) return $"{Mathf.FloorToInt(progress[k])}/{Goals[k]:0} m";
            return $"{Mathf.FloorToInt(progress[k])}/{Goals[k]:0}";
        }
        void RefreshHUD()
        {
            if (panel == null) return;
            int k = activeRegion;
            header.text = k >= 0 ? CityExpansion.DistrictNames[k].ToUpperInvariant() : "NHIỆM VỤ KHÁM PHÁ";
            task.text = k < 0 ? "Lái tới một trong 8 vùng" : completed[k] ? "Đã hoàn thành nhiệm vụ vùng" : Tasks[k];
            count.text = k < 0 ? $"{doneCount}/8 vùng · J: danh sách" : $"{ProgressText(k)} · +{Rewards[k]} xu · J: danh sách";
            float fraction = k < 0 ? doneCount/8f : progress[k]/Goals[k];
            fill.rectTransform.sizeDelta = new Vector2(406f * Mathf.Clamp01(fraction),12);
            details.gameObject.SetActive(expanded);
            if (expanded)
            {
                var sb=new System.Text.StringBuilder($"KHÁM PHÁ {doneCount}/8 · J để đóng\n");
                for(int i=0;i<8;i++) sb.Append(CityExpansion.DistrictNames[i]).Append(" · ").Append(ShortTasks[i]).Append(": ").Append(ProgressText(i)).Append('\n');
                sb.Append(paidBonus ? "Đã nhận thưởng đủ 8 vùng" : "Hoàn thành 8 vùng: +250 xu");
                list.text=sb.ToString();
            }
        }
        void OnDestroy()
        {
            Coin.Collected -= OnCoin;
            if (panel != null) Destroy(panel.gameObject);
        }
    }
}
