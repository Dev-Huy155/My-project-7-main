using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using PoliceChase.Vehicles;

namespace PoliceChase.Police
{
    /// <summary>
    /// Bộ chỉ huy cảnh sát + hệ thống truy nã:
    /// - Sau vài giây bị truy nã 1 sao; bị nhìn thấy lâu thì tăng sao, mỗi sao thêm xe cảnh sát.
    /// - Sinh xe cảnh sát trên đường, xa người chơi và ngoài khung hình camera.
    /// - Bộ đàm: 1 xe thấy bạn → mọi xe đều biết vị trí.
    /// - Cắt đuôi: không xe nào thấy bạn trong X giây → hết truy nã, cảnh sát rút đi.
    /// - Bị bắt: xe cảnh sát ở sát mà bạn gần như đứng yên trong vài giây → BỊ BẮT, hồi sinh chỗ khác.
    /// Gắn vào 1 GameObject rỗng trong scene.
    /// </summary>
    public class PoliceDispatcher : MonoBehaviour
    {
        [Header("Người chơi (để trống = tự tìm object có tag Player)")]
        public CarController player;
        [Tooltip("Tuỳ chọn: prefab xe cảnh sát (có CarController). Để trống = tự dựng xe khối hộp")]
        public GameObject policeCarPrefab;
        [Tooltip("Tuỳ chọn: model xe bất kỳ (vd. xe trong bộ Cartoon City) – script tự gắn AI + đèn còi. Để trống = xe khối hộp")]
        public GameObject policeCarModel;

        [Header("Mức truy nã")]
        public float startDelay = 3f;
        public int startWantedLevel = 1;
        public const int MaximumWantedStars = 6;
        public int maxWantedLevel = MaximumWantedStars;
        [Tooltip("Số xe cảnh sát theo mức truy nã từ 0 đến 6 sao")]
        public int[] policePerLevel = { 0, 2, 4, 6, 8, 10, 12 };
        [Tooltip("Bị nhìn thấy cộng dồn bấy nhiêu giây thì tăng 1 sao")]
        public float escalateAfter = 30f;
        [Tooltip("Không xe nào thấy bạn trong bấy nhiêu giây = cắt đuôi thành công")]
        public float escapeTime = 10f;
        [Tooltip("Sau khi cắt đuôi bao lâu thì bị truy nã lại (0 = không) – tiện để thử nghiệm")]
        public float reheatDelay = 20f;

        [Header("Bắt giữ")]
        public float arrestDistance = 7f;
        public float arrestMaxSpeedKmh = 10f;
        public float arrestTime = 3f;
        [Tooltip("Bị bắt xong thì tự hồi sinh chỗ khác chơi tiếp. GameplayBootstrap tắt ô này để bị bắt = kết thúc ván")]
        public bool respawnOnBusted = true;

        /// <summary>Phát ra ngay khi người chơi bị bắt.</summary>
        public event System.Action PlayerBusted;

        [Header("Sinh / xoá xe cảnh sát")]
        public float spawnMinDistance = 60f;
        public float spawnMaxDistance = 220f;
        public float despawnDistance = 320f;
        public float spawnInterval = 2f;

        public int WantedLevel { get; private set; }
        public bool MaximumAlert => WantedLevel >= MaximumWantedStars;
        public float EffectiveEscapeTime => Mathf.Max(1f, escapeTime) * (MaximumAlert ? 1.8f : 1f);
        float EffectiveArrestTime => Mathf.Max(.2f, arrestTime) * (MaximumAlert ? .75f : 1f);
        public bool PlayerSeen { get; private set; }
        public float ArrestProgress => arrestProgress;
        public IReadOnlyList<PoliceAI> Police => police;

        readonly List<PoliceAI> police = new List<PoliceAI>();
        RandomSpawn playerSpawner;
        PoliceSupport support;
        public bool HelicopterActive => support != null && support.HelicopterActive;
        public Transform HelicopterTransform => support == null ? null : support.HelicopterTransform;
        public int HelicopterCount => support == null ? 0 : support.AirCount;
        public Transform HelicopterAt(int i) => support == null ? null : support.AirAt(i);
        public Transform RoadblockAt(int i) => support == null ? null : support.BlockAt(i);
        public int ActiveRoadblocks => support == null ? 0 : support.ActiveRoadblocks;
        float unseenTimer, heatTimer, arrestProgress, spawnTimer, reheatTimer = -1f;
        bool seenSinceWanted, busted;
        string message;
        float messageUntil;
        [System.NonSerialized] GUIStyle bigStyle, smallStyle;

        IEnumerator Start()
        {
            if (player == null)
            {
                var go = GameObject.FindWithTag("Player");
                if (go != null) player = go.GetComponent<CarController>();
            }
            if (player == null)
            {
                Debug.LogError("[PoliceDispatcher] Không tìm thấy xe người chơi (object có tag Player + CarController).", this);
                enabled = false;
                yield break;
            }
            playerSpawner = player.GetComponent<RandomSpawn>();
            support = new PoliceSupport(transform, player.transform);

            yield return new WaitForSeconds(startDelay);
            if (!busted) SetWanted(startWantedLevel, "BỊ TRUY NÃ!");
        }

        void Update()
        {
            if (player == null || busted) return;
            float dt = Time.deltaTime;
            police.RemoveAll(p => p == null);
            Vector3 playerPos = player.transform.position;

            // Ai đang thấy người chơi?
            PlayerSeen = false;
            float nearest = float.MaxValue;
            int chasing = 0;
            foreach (var p in police)
            {
                if (p.state != PoliceAI.State.Chase) continue;
                chasing++;
                if (p.CanSeeTarget) PlayerSeen = true;
                nearest = Mathf.Min(nearest, p.DistanceToTarget);
            }
            if (support != null)
            {
                bool airSeen = support.Tick(WantedLevel, PlayerSeen, police, dt);
                PlayerSeen |= airSeen;
            }
            if (PlayerSeen) seenSinceWanted = true;

            // Bộ đàm: khi có xe thấy (hoặc vừa bắt đầu truy nã) → báo vị trí cho tất cả.
            if (WantedLevel > 0 && (PlayerSeen || !seenSinceWanted))
                foreach (var p in police)
                    if (p.state == PoliceAI.State.Chase) p.ReportTargetPosition(playerPos);

            // Truy nã / cắt đuôi
            if (WantedLevel > 0)
            {
                if (PlayerSeen)
                {
                    unseenTimer = 0f;
                    heatTimer += dt;
                    if (heatTimer >= escalateAfter && WantedLevel < maxWantedLevel)
                        SetWanted(WantedLevel + 1, $"TRUY NÃ {WantedLevel + 1} SAO!");
                }
                else if (seenSinceWanted)
                {
                    unseenTimer += dt;
                    if (unseenTimer >= EffectiveEscapeTime) Escape();
                }
            }
            else if (reheatTimer > 0f)
            {
                reheatTimer -= dt;
                if (reheatTimer <= 0f) SetWanted(startWantedLevel, "BỊ TRUY NÃ LẠI!");
            }

            // Sinh thêm xe nếu thiếu
            int wanted = policePerLevel != null && policePerLevel.Length > 0
                ? policePerLevel[Mathf.Clamp(WantedLevel, 0, policePerLevel.Length - 1)] : 0;
            spawnTimer -= dt;
            if (chasing < wanted && policePerLevel != null && policePerLevel.Length > 0 && police.Count < policePerLevel[policePerLevel.Length - 1] && spawnTimer <= 0f)
            {
                spawnTimer = Mathf.Max(.65f, spawnInterval * (MaximumAlert ? .55f : 1f));
                TrySpawnPolice(playerPos);
            }

            // Xoá xe đã rút đi / ở quá xa (khi camera không nhìn thấy)
            for (int i = police.Count - 1; i >= 0; i--)
            {
                var p = police[i];
                bool visible = IsVisible(p.transform.position);
                bool gone = (p.state == PoliceAI.State.Leave && p.DistanceToTarget > 120f) || p.DistanceToTarget > despawnDistance;
                if (gone && !visible)
                {
                    Destroy(p.gameObject);
                    police.RemoveAt(i);
                }
            }

            // Bắt giữ
            if (WantedLevel > 0 && nearest < arrestDistance && player.SpeedKmh < arrestMaxSpeedKmh)
                arrestProgress += dt / EffectiveArrestTime;
            else
                arrestProgress = Mathf.Max(0f, arrestProgress - dt / EffectiveArrestTime);
            if (arrestProgress >= 1f) StartCoroutine(Busted());
        }

        // ───────────────────────── Trạng thái ─────────────────────────

        public void SetWanted(int level, string msg)
        {
            int old = WantedLevel;
            WantedLevel = Mathf.Clamp(level, 0, Mathf.Clamp(maxWantedLevel, 1, MaximumWantedStars));
            if (WantedLevel == 0) support?.Clear();
            heatTimer = 0f;
            unseenTimer = 0f;
            reheatTimer = -1f;
            if (old == 0 && WantedLevel > 0) seenSinceWanted = false;
            foreach (var p in police) if (p != null)
            {
                p.PursuitSpeedMultiplier = MaximumAlert ? 1.15f : 1f;
                if (WantedLevel > 0) p.Chase(); else p.Leave();
            }
            if (MaximumAlert) spawnTimer = 0f;
            ShowMessage(MaximumAlert ? "TRUY NÃ 6 SAO - CỰC HẠN!" : msg, MaximumAlert ? 4f : 2.5f);
        }

        void Escape()
        {
            WantedLevel = 0;
            support?.Clear();
            arrestProgress = 0f;
            foreach (var p in police) if (p != null) { p.PursuitSpeedMultiplier = 1f; p.Leave(); }
            reheatTimer = reheatDelay;
            ShowMessage("ĐÃ CẮT ĐUÔI!", 3f);
        }

        IEnumerator Busted()
        {
            busted = true;
            support?.Clear();
            arrestProgress = 0f;
            ShowMessage("BỊ BẮT!", 3f);

            var input = player.GetComponent<PlayerCarInput>();
            if (input != null) input.enabled = false;
            player.SetInput(0f, 0f, true);
            foreach (var p in police)
                if (p != null) { p.enabled = false; p.Car.SetInput(0f, 0f, true); }

            PlayerBusted?.Invoke();
            if (!respawnOnBusted) yield break; // ván kết thúc – màn kết quả do GameplayBootstrap lo

            yield return new WaitForSeconds(3f);

            foreach (var p in police) if (p != null) Destroy(p.gameObject);
            police.Clear();
            WantedLevel = 0;
            reheatTimer = -1f;
            if (playerSpawner != null) playerSpawner.SpawnRandom();
            if (input != null) input.enabled = true;
            busted = false;

            yield return new WaitForSeconds(startDelay);
            if (!busted && WantedLevel == 0) SetWanted(startWantedLevel, "BỊ TRUY NÃ!");
        }

        // ───────────────────────── Sinh xe ─────────────────────────

        void TrySpawnPolice(Vector3 playerPos)
        {
            int agent = NavMesh.GetSettingsCount() > 0 ? NavMesh.GetSettingsByIndex(0).agentTypeID : 0;
            string agentName = playerSpawner != null ? playerSpawner.agentTypeName : "Car";
            for (int i = 0; i < NavMesh.GetSettingsCount(); i++)
            {
                var setting = NavMesh.GetSettingsByIndex(i);
                if (NavMesh.GetSettingsNameFromID(setting.agentTypeID) == agentName) { agent = setting.agentTypeID; break; }
            }
            var filter = new NavMeshQueryFilter { agentTypeID = agent, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(playerPos, out var targetHit, 20f, filter)) return;
            var path = new NavMeshPath();
            for (int i = 0; i < 18; i++)
            {
                float minD = i < 12 ? spawnMinDistance : spawnMinDistance * .5f;
                Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(minD, spawnMaxDistance);
                if (!NavMesh.SamplePosition(playerPos + new Vector3(offset.x, 0, offset.y), out var h, 15f, filter)) continue;
                Vector3 pos = h.position + Vector3.up * 1.2f;
                float dist = Vector3.Distance(pos, playerPos);
                if (dist < minD || dist > spawnMaxDistance || (i < 12 && IsVisible(pos))) continue;
                if (Physics.CheckBox(pos + Vector3.up * .4f, new Vector3(1.3f,.65f,2.6f), Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (!NavMesh.CalculatePath(h.position, targetHit.position, filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                Vector3 direction = Vector3.ProjectOnPlane(playerPos - pos, Vector3.up);
                if (path.corners.Length > 1) direction = Vector3.ProjectOnPlane(path.corners[1] - h.position, Vector3.up);
                Spawn(pos, direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : Quaternion.identity);
                return;
            }
        }

        void Spawn(Vector3 pos, Quaternion rot)
        {
            PoliceAI ai;
            int tactical = 0, armored = 0;
            foreach (var unit in police)
            {
                if (unit == null || unit.state != PoliceAI.State.Chase) continue;
                if (unit.UnitKind == PoliceUnitKind.Tactical) tactical++;
                if (unit.UnitKind == PoliceUnitKind.Armored) armored++;
            }
            PoliceUnitKind kind = PoliceUnitKind.Patrol;
            if (WantedLevel >= 5 && armored < (MaximumAlert ? 3 : 1)) kind = PoliceUnitKind.Armored;
            else if (WantedLevel >= 4 && tactical < (MaximumAlert ? 4 : WantedLevel == 5 ? 3 : 2)) kind = PoliceUnitKind.Tactical;
            if (policeCarPrefab != null && kind == PoliceUnitKind.Patrol)
            {
                var go = Instantiate(policeCarPrefab, pos, rot);
                ai = go.GetComponent<PoliceAI>();
                if (ai == null) ai = go.AddComponent<PoliceAI>();
                ai.target = player.transform;
            }
            else ai = PoliceCarFactory.Build(pos, rot, player.transform, policeCarModel, kind);

            ai.PursuitSpeedMultiplier = MaximumAlert ? 1.15f : 1f;
            ai.ReportTargetPosition(player.transform.position);
            police.Add(ai);
        }

        void OnDisable() { support?.Clear(); }
        void OnDestroy() { support?.Dispose(); support = null; }

        static bool IsVisible(Vector3 worldPos)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            Vector3 v = cam.WorldToViewportPoint(worldPos);
            return v.z > 0f && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }

        // ───────────────────────── Giao diện ─────────────────────────

        void ShowMessage(string msg, float seconds)
        {
            message = msg;
            messageUntil = Time.time + seconds;
            MessageStartTime = Time.unscaledTime;
        }

        // ───────────── Thông tin cho giao diện (GameHUD) ─────────────

        [Tooltip("Tự vẽ giao diện kiểu cũ (OnGUI). GameHUD tắt ô này và tự vẽ giao diện mới")]
        public bool drawHud = true;

        /// <summary>Thông báo lớn đang hiển thị (null nếu không có).</summary>
        public string CurrentMessage => Time.time < messageUntil ? message : null;
        public float MessageStartTime { get; private set; }

        public string StatusText
        {
            get
            {
                if (busted) return "Bị bắt";
                if (WantedLevel == 0) return reheatTimer > 0f ? $"An toàn · {reheatTimer:0}s nữa bị truy nã lại" : "Không bị truy nã";
                if (PlayerSeen) return HelicopterActive ? (MaximumAlert ? "CỰC HẠN · TRỰC THĂNG" : "Trực thăng hỗ trợ truy đuổi") : (MaximumAlert ? "CỰC HẠN · Cảnh sát đang áp sát!" : "Cảnh sát đang thấy bạn!");
                if (seenSinceWanted) return $"Đang trốn · còn {Mathf.Max(0f, EffectiveEscapeTime - unseenTimer):0.0}s";
                return "Cảnh sát đang tới...";
            }
        }

        /// <summary>0..1 tiến độ trốn thoát khi không bị nhìn thấy (để vẽ thanh).</summary>
        public float EscapeProgress => WantedLevel > 0 && seenSinceWanted && !PlayerSeen ? Mathf.Clamp01(unseenTimer / EffectiveEscapeTime) : 0f;

        void OnGUI()
        {
            if (player == null || !drawHud) return;
            if (bigStyle == null)
            {
                bigStyle = new GUIStyle(GUI.skin.label) { fontSize = 48, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
            }

            float w = Screen.width;

            // Ô sao truy nã (góc trên bên phải)
            const float box = 26f, gap = 6f;
            float startX = w - 20f - maxWantedLevel * (box + gap);
            for (int i = 0; i < maxWantedLevel; i++)
            {
                var r = new Rect(startX + i * (box + gap), 14f, box, box);
                DrawRect(r, new Color(0f, 0f, 0f, 0.6f));
                DrawRect(new Rect(r.x + 3f, r.y + 3f, box - 6f, box - 6f),
                         i < WantedLevel ? (MaximumAlert ? new Color(1f,.25f,.24f) : new Color(1f, 0.82f, 0.1f)) : new Color(0.35f, 0.35f, 0.35f));
            }

            string status;
            if (busted) status = "Bị bắt";
            else if (WantedLevel == 0) status = reheatTimer > 0f ? $"An toàn ({reheatTimer:0}s nữa bị truy nã lại)" : "Không bị truy nã";
            else if (PlayerSeen) status = "CẢNH SÁT ĐANG THẤY BẠN!";
            else if (seenSinceWanted) status = $"Đang trốn... còn {Mathf.Max(0f, EffectiveEscapeTime - unseenTimer):0.0}s";
            else status = "Cảnh sát đang tới...";
            Shadowed(new Rect(w - 420f, 46f, 400f, 24f), status, smallStyle);
            Shadowed(new Rect(w - 420f, 68f, 400f, 24f), $"Xe cảnh sát: {police.Count}", smallStyle);

            // Thanh bắt giữ
            if (arrestProgress > 0.01f)
            {
                var bar = new Rect(w / 2f - 150f, Screen.height - 70f, 300f, 22f);
                DrawRect(bar, new Color(0f, 0f, 0f, 0.7f));
                DrawRect(new Rect(bar.x + 3f, bar.y + 3f, (bar.width - 6f) * Mathf.Clamp01(arrestProgress), bar.height - 6f), new Color(0.9f, 0.15f, 0.15f));
                var c = new GUIStyle(smallStyle) { alignment = TextAnchor.MiddleCenter };
                Shadowed(new Rect(bar.x, bar.y - 24f, bar.width, 22f), "ĐANG BỊ BẮT – CHẠY ĐI!", c);
            }

            // Thông báo lớn giữa màn hình
            if (Time.time < messageUntil && !string.IsNullOrEmpty(message))
                Shadowed(new Rect(0f, Screen.height * 0.3f, w, 80f), message, bigStyle);
        }

        static void Shadowed(Rect r, string text, GUIStyle style)
        {
            var old = style.normal.textColor;
            style.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
            style.normal.textColor = Color.white;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        static void DrawRect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
