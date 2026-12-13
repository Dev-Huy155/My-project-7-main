using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using PoliceChase.UI;

namespace PoliceChase.Game
{
    // Rendering-only optimization; does not change physics, AI, map data or player upgrades.
    [DefaultExecutionOrder(10000)]
    public sealed class PerformanceV80 : MonoBehaviour
    {
        const string ModeKey = "PoliceChase.V80.Performance";
        const string CapKey = "PoliceChase.V80.FpsCap";
        static readonly int[] Caps = { 30, 60, 120, -1 };
        static readonly string[] Modes = { "Đẹp (gốc)", "Cân bằng", "Tiết kiệm" };
        readonly Dictionary<Terrain, float> originalErrors = new Dictionary<Terrain, float>();
        Minimap map;
        Camera throttledCamera;
        GameplayBootstrap game;
        int mode, capIndex, oldCap, oldVsync;
        bool show, wasBig, ownsSettings;
        float nextMap, nextFps, elapsed, fps, ms;
        int frames;
        string fpsLabel = "FPS: ...";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        static void OnSceneLoaded(Scene scene, LoadSceneMode loadMode)
        {
            if (scene.name != "ok1") return;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<PerformanceV80>(true) != null) return;
            }
            var go = new GameObject("Performance_V80");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<PerformanceV80>();
        }
        void Start()
        {
            game = FindFirstObjectByType<GameplayBootstrap>();
            map = FindFirstObjectByType<Minimap>();
            oldCap = Application.targetFrameRate;
            oldVsync = QualitySettings.vSyncCount;
            mode = Mathf.Clamp(PlayerPrefs.GetInt(ModeKey, 1), 0, 2);
            capIndex = Mathf.Clamp(PlayerPrefs.GetInt(CapKey, 1), 0, Caps.Length - 1);
            foreach (Terrain t in Terrain.activeTerrains)
                if (t != null && t.gameObject.scene == gameObject.scene) originalErrors[t] = t.heightmapPixelError;
            Apply();
        }
        void Apply()
        {
            foreach (var pair in originalErrors)
                if (pair.Key != null) pair.Key.heightmapPixelError = mode == 0 ? pair.Value : Mathf.Max(pair.Value, mode == 1 ? 5f : 9f);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Caps[capIndex];
            ownsSettings = true;
            nextMap = 0f;
        }
        void Save()
        {
            PlayerPrefs.SetInt(ModeKey, mode);
            PlayerPrefs.SetInt(CapKey, capIndex);
            PlayerPrefs.Save();
            Apply();
        }
        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame && !SceneLoader.IsLoading)
                show = !show;
            elapsed += Time.unscaledDeltaTime;
            frames++;
            if (Time.unscaledTime >= nextFps && elapsed > 0f)
            {
                fps = frames / elapsed;
                ms = 1000f / Mathf.Max(1f, fps);
                fpsLabel = $"FPS: {fps:F0}   |   Frame: {ms:F1} ms";
                elapsed = 0f; frames = 0; nextFps = Time.unscaledTime + .5f;
            }
        }
        void LateUpdate()
        {
            // Minimap.LateUpdate updates its transform and enables its camera first.
            if (map == null || !map.isActiveAndEnabled) return;
            Camera c = map.MapCamera;
            if (c == null || c.targetTexture == null || !c.targetTexture.IsCreated()) return;
            throttledCamera = c;
            bool big = map.Big;
            bool full = mode == 0 || big || SceneLoader.IsLoading;
            float now = Time.unscaledTime;
            if (full || wasBig != big || now >= nextMap)
            {
                c.enabled = true;
                nextMap = now + (mode == 2 ? 1f/15f : 1f/30f);
            }
            else c.enabled = false;
            wasBig = big;
        }
        void OnGUI()
        {
            if (!show || SceneLoader.IsLoading || (game != null && (game.IsPaused || game.IsEnded)) || (map != null && map.Big)) return;
            // Small modal-free panel, scaled to fit lower resolutions.
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1280f, Screen.height / 720f), .5f, 1.5f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = 340, h = 222;
            GUILayout.BeginArea(new Rect((Screen.width / scale - w) * .5f, 115, w, h), GUI.skin.box);
            GUILayout.Label("V8.0 - HIỆU NĂNG (F1)");
            GUILayout.Label(fpsLabel);
            GUILayout.Label("Chất lượng địa hình / minimap");
            int m = GUILayout.SelectionGrid(mode, Modes, 3, GUILayout.Height(31));
            GUILayout.Label("Giới hạn FPS (tắt VSync trong trận)");
            int ci = GUILayout.SelectionGrid(capIndex, new[] { "30", "60", "120", "Không giới hạn" }, 4, GUILayout.Height(31));
            if (m != mode || ci != capIndex) { mode = m; capIndex = ci; Save(); }
            GUILayout.Label("Minimap lớn luôn cập nhật đầy đủ.");
            if (GUILayout.Button("Đóng (F1)")) show = false;
            GUILayout.EndArea();
            GUI.matrix = previous;
        }
        void OnDestroy()
        {
            if (throttledCamera != null && map != null && map.isActiveAndEnabled && throttledCamera.targetTexture != null)
                throttledCamera.enabled = true;
            foreach (var pair in originalErrors) if (pair.Key != null) pair.Key.heightmapPixelError = pair.Value;
            if (ownsSettings)
            {
                if (Application.targetFrameRate == Caps[capIndex]) Application.targetFrameRate = oldCap;
                if (QualitySettings.vSyncCount == 0) QualitySettings.vSyncCount = oldVsync;
            }
        }
    }
}
