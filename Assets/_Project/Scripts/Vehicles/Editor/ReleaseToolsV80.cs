using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PoliceChase.Game;
using PoliceChase.UI;
using PoliceChase.Vehicles;

namespace PoliceChase.Vehicles.EditorTools
{
    public static class ReleaseToolsV80
    {
        const string Menu = "Tools/Police Chase/Hoan thien V8.0/";
        const string Main = "Assets/_Project/Scripts/Scenes/MainMenu.unity";
        const string Game = "Assets/_Project/Scripts/Scenes/ok1.unity";
        static readonly string[] Scenes = { Main, Game };
        sealed class Report
        {
            public readonly List<string> Errors = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public readonly List<string> Info = new List<string>();
            public string Format()
            {
                var b = new StringBuilder("POLICE CHASE V8.0 - KIỂM TRA RELEASE\n");
                b.AppendLine($"Unity {Application.unityVersion} | Lỗi: {Errors.Count} | Cảnh báo: {Warnings.Count}");
                foreach (string s in Errors) b.AppendLine("[ERROR] " + s);
                foreach (string s in Warnings) b.AppendLine("[WARN] " + s);
                foreach (string s in Info) b.AppendLine("[OK/INFO] " + s);
                return b.ToString();
            }
        }
        static bool Ready()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            { EditorUtility.DisplayDialog("V8.0", "Dừng Play và chờ Unity import / compile xong.", "OK"); return false; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                { EditorUtility.DisplayDialog("V8.0", "Còn Scene chưa lưu. Hãy Ctrl+S rồi thử lại.", "OK"); return false; }
            return true;
        }
        [MenuItem(Menu + "Kiem tra project", false, 100)]
        public static void ValidateMenu()
        {
            if (!Ready()) return;
            var r = Validate();
            Publish(r);
            EditorUtility.DisplayDialog("V8.0 - Kiểm tra", $"Lỗi: {r.Errors.Count}\nCảnh báo: {r.Warnings.Count}\nXem Console để biết chi tiết. Không có Scene hoặc asset nào bị sửa.", "OK");
        }
        static void Publish(Report r)
        {
            string msg = r.Format();
            if (r.Errors.Count > 0) Debug.LogError(msg);
            else if (r.Warnings.Count > 0) Debug.LogWarning(msg);
            else Debug.Log(msg);
        }
        static Report Validate()
        {
            var r = new Report();
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                r.Warnings.Add("Windows Build Support chưa sẵn sàng. Kiểm tra Unity Hub > Add modules.");
            var enabled = new List<string>();
            foreach (var s in EditorBuildSettings.scenes) if (s.enabled) enabled.Add(s.path);
            if (enabled.Count < 2 || enabled[0] != Main || !enabled.Contains(Game))
                r.Warnings.Add("Scene List thông thường chưa đúng. Công cụ Build V8.0 dùng danh sách MainMenu, ok1 riêng, không sửa Project Settings.");
            foreach (string path in Scenes)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) { r.Errors.Add("Thiếu scene: " + path); continue; }
                Scene scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.IsValid() || !scene.isLoaded;
                Scene previous = SceneManager.GetActiveScene();
                try
                {
                    if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    Scan(scene, path == Game, r);
                }
                catch (Exception ex) { r.Errors.Add(path + ": " + ex.Message); }
                finally
                {
                    if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                    if (previous.IsValid() && previous.isLoaded && SceneManager.GetActiveScene() != previous) SceneManager.SetActiveScene(previous);
                }
            }
            return r;
        }
        static void Scan(Scene scene, bool gameplay, Report r)
        {
            int missing = 0, cameras = 0, players = 0, boots = 0, menus = 0, maps = 0, terrains = 0, invalid = 0;
            var regions = new HashSet<string>();
            var examples = new List<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject g = t.gameObject;
                if (!g.activeInHierarchy) continue;
                int n = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(g);
                missing += n;
                if (n > 0 && examples.Count < 5) examples.Add(g.name);
                if (g.GetComponent<Camera>() != null) cameras++;
                if (g.CompareTag("Player") && g.GetComponent<CarController>() != null) players++;
                if (g.GetComponent<GameplayBootstrap>() != null) boots++;
                if (g.GetComponent<MainMenuUI>() != null) menus++;
                if (g.GetComponent<Minimap>() != null) maps++;
                if (g.name.StartsWith("RegionArrival_", StringComparison.Ordinal)) regions.Add(g.name);
                Terrain terrain = g.GetComponent<Terrain>();
                if (terrain != null)
                {
                    terrains++;
                    TerrainCollider collider = g.GetComponent<TerrainCollider>();
                    if (terrain.terrainData == null || collider == null || !collider.enabled || collider.terrainData != terrain.terrainData) invalid++;
                }
            }
            if (missing > 0) r.Warnings.Add($"{scene.name}: {missing} Missing Script trên object đang hoạt động. Ví dụ: {string.Join(", ", examples)}. Không tự xóa.");
            if (!gameplay)
            {
                if (menus == 0) r.Warnings.Add("MainMenu: không tìm thấy MainMenuUI đang hoạt động.");
                r.Info.Add($"MainMenu: {menus} MainMenuUI, {cameras} Camera.");
                return;
            }
            if (players != 1) r.Errors.Add($"ok1: cần đúng 1 Player có CarController; tìm thấy {players}.");
            if (boots != 1) r.Errors.Add($"ok1: cần đúng 1 GameplayBootstrap; tìm thấy {boots}.");
            if (cameras == 0) r.Errors.Add("ok1: thiếu Camera đang hoạt động.");
            if (invalid > 0) r.Errors.Add($"ok1: {invalid} Terrain thiếu dữ liệu hoặc TerrainCollider không khớp.");
            if (terrains == 0) r.Warnings.Add("ok1: không tìm thấy Terrain đang hoạt động.");
            if (maps == 0) r.Warnings.Add("ok1: không tìm thấy Minimap.");
            int found = 0;
            for (int i = 0; i < 8; i++) if (regions.Contains("RegionArrival_" + i)) found++;
            if (found < 8) r.Warnings.Add($"ok1: chỉ có {found}/8 điểm đến vùng. Kiểm tra map đã tạo trước khi build.");
            r.Info.Add($"ok1: {terrains} Terrain, {found}/8 vùng, {players} Player, {maps} Minimap. NavMesh và gameplay cần test Play Mode riêng.");
        }
        [MenuItem(Menu + "Build Windows 64-bit", false, 110)]
        public static void BuildWindows()
        {
            if (!Ready()) return;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
            { EditorUtility.DisplayDialog("V8.0", "Chưa cài Windows Build Support cho Unity này.", "OK"); return; }
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            { EditorUtility.DisplayDialog("V8.0", "Vào File > Build Profiles, chọn Windows x86_64 và Switch Profile trước khi build.", "OK"); return; }
            var r = Validate(); Publish(r);
            if (r.Errors.Count > 0) { EditorUtility.DisplayDialog("V8.0", "Có lỗi kiểm tra. Xem Console và sửa trước khi Build.", "OK"); return; }
            if (!EditorUtility.DisplayDialog("V8.0 - Build Release", $"Kiểm tra: 0 lỗi, {r.Warnings.Count} cảnh báo.\nBuild MainMenu và ok1 đã lưu (không ghi đè Scene). Chọn thư mục TRỐNG nằm ngoài Assets/Packages/ProjectSettings.", "Build", "Hủy")) return;
            string folder = EditorUtility.OpenFolderPanel("Chọn thư mục trống cho bản Windows", Path.GetDirectoryName(Application.dataPath), "");
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                string project = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath));
                string output = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string root = project.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(output.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Không build vào thư mục gốc project.");
                foreach (string name in new[] {"Assets", "Packages", "ProjectSettings", "Library", "Temp", "Logs", "UserSettings"})
                {
                    string bad = Path.Combine(root, name);
                    if (string.Equals(output, bad, StringComparison.OrdinalIgnoreCase) || output.StartsWith(bad + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Không build vào " + name);
                }
                if (Directory.GetFileSystemEntries(output).Length > 0) throw new InvalidOperationException("Thư mục không trống. Chọn thư mục mới để tránh ghi đè build cũ.");
                string exe = Path.Combine(output, "Police Chase.exe");
                var options = new BuildPlayerOptions { scenes = Scenes, locationPathName = exe, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                Debug.Log($"[V8.0] Build: {summary.result}, errors={summary.totalErrors}, warnings={summary.totalWarnings}, bytes={summary.totalSize}, time={summary.totalTime}.");
                if (summary.result != BuildResult.Succeeded || !File.Exists(exe))
                { EditorUtility.DisplayDialog("V8.0", "Build chưa thành công. Xem Console.", "OK"); return; }
                File.WriteAllText(Path.Combine(output, "Build-Report.txt"), r.Format() + "\nBuild: " + summary.result + "\nSize: " + summary.totalSize + " bytes\nTime: " + summary.totalTime, Encoding.UTF8);
                EditorUtility.DisplayDialog("V8.0", "Build thành công. Giữ toàn bộ thư mục khi sao chép sang máy khác; không chỉ file exe.", "OK");
                EditorUtility.RevealInFinder(exe);
            }
            catch (Exception ex) { Debug.LogException(ex); EditorUtility.DisplayDialog("V8.0", ex.Message, "OK"); }
        }
    }
}
