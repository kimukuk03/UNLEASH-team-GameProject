using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Unleash.Enemies;
using Unleash.Gameplay;
using Unleash.Laboratory;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Unleash.DebugTools
{
    /// <summary>
    /// 개발자용 Debug Mode (에디터 / Development Build 에서만 생성된다).
    ///
    ///  F1  : Debug Mode ON/OFF  (OFF 로 바꾸면 모든 치트/시각화가 꺼지고 원래 게임과 같아진다)
    ///  F2  : 패널 숨기기/보이기 (치트는 유지)
    ///  1~9 : 주요 구역 순간이동 (Debug ON 일 때만)
    ///  F3 God / F4 Infinite Battery / F5 Heal / F6 Freeze AI / F7 Kill All Enemies / F8 Overlay
    ///
    /// 게임 코드와는 공개 API + LabDebugFlags 로만 연결한다 (새 리플렉션 없음).
    /// 새 기능 추가: LabDebugMode.RegisterTab("이름", () => { GUILayout... }) 한 줄.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    public class LabDebugMode : MonoBehaviour
    {
        // ── 확장 지점 ──
        private static readonly List<KeyValuePair<string, Action>> extraTabs = new List<KeyValuePair<string, Action>>();

        /// <summary>다른 시스템(새 적, UI, 카메라 등)이 자기 디버그 탭을 붙일 때 사용.</summary>
        public static void RegisterTab(string name, Action drawGui)
        {
            extraTabs.RemoveAll(t => t.Key == name);
            extraTabs.Add(new KeyValuePair<string, Action>(name, drawGui));
        }

        public static LabDebugMode Instance { get; private set; }

        public static bool IsOn { get { return Instance != null && Instance.on; } }

        public static bool OverlayOn { get { return IsOn && Instance.overlay; } }
        /// <summary>적 AI 경로/목적지/상태 표시 (Enemy 탭에서 켜고 끔).</summary>
        public static bool AIPathsOn { get { return IsOn && Instance.aiPaths; } }

        // ── 순간이동 목록: (표시 이름, 씬 오브젝트 이름) — 빌더 좌표를 복제하지 않고 씬의 마커/트리거를 찾는다 ──
        private static readonly string[,] TeleportTable =
        {
            { "Start / Lobby", "PlayerStart" },
            { "First Encounter", "Encounter_Z2_Assault" },
            { "Large Hall", "LightSwitch_MainPower" },
            { "Sector C", "Encounter_C0_Roam" },
            { "Containment Lockdown", "Encounter_C4_Lockdown" },
            { "Alley Pincer", "Encounter_Z8_Alley" },
            { "Defense", "DefenseConsole" },
            { "Boss Anteroom", "Checkpoint_Z10_BossAnte" },
            { "Boss Arena", "BossArena_Trigger" },
        };

        private static readonly string[] TabNames = { "Player", "Enemy", "Boss", "Encounter", "Teleport" };

        private bool on;
        private bool panelVisible = true;
        private bool overlay = true;
        private bool aiPaths = true;
        private int tab;
        private Vector2 scroll;
        private Rect window = new Rect(12f, 60f, 380f, 560f);
        private float nextRefresh;
        private string statusText = "";
        private string latestEncounter = "-";
        private readonly HashSet<LabEncounter> firedSeen = new HashSet<LabEncounter>();
        private Transform debugMobRoot;
        private string toast;
        private float toastUntil;
        private GUIStyle box;
        private GUIStyle small;
        private GUIStyle badge;
        private GUIStyle logStyle;
        private readonly Dictionary<Rigidbody2D, RigidbodyConstraints2D> frozenBodies = new Dictionary<Rigidbody2D, RigidbodyConstraints2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (!Application.isEditor && !Debug.isDebugBuild)
            {
                return; // 정식 빌드에는 존재하지 않는다
            }

            if (Instance != null)
            {
                return;
            }

            GameObject go = new GameObject("[LabDebugMode]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LabDebugMode>();
            go.AddComponent<LabDebugOverlay>();
        }

        private void Awake()
        {
            Instance = this;
            LabDebugFlags.Reset();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            LabDebugFlags.Reset();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnSceneLoaded(Scene s, LoadSceneMode mode)
        {
            firedSeen.Clear();
            latestEncounter = "-";
            frozenBodies.Clear();
            LabDamageLog.Clear();
        }

        // ═══════════════ 토글 ═══════════════

        public void SetOn(bool value)
        {
            if (on == value)
            {
                return;
            }

            on = value;
            if (!on)
            {
                // OFF = 원래 게임. 치트/정지/어그로 해제까지 전부 되돌린다.
                LabDebugFlags.Reset();
                ApplyEnemyFlags();
                RestoreBossTuning();
            }

            Toast(on ? "DEBUG MODE ON  (F2 panel)" : "DEBUG MODE OFF");
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1))
            {
                SetOn(!on);
            }

            if (!on)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.F2))
            {
                panelVisible = !panelVisible;
            }

            if (Input.GetKeyDown(KeyCode.F3))
            {
                LabDebugFlags.GodMode = !LabDebugFlags.GodMode;
                Toast("GOD MODE " + OnOff(LabDebugFlags.GodMode));
            }

            if (Input.GetKeyDown(KeyCode.F4))
            {
                LabDebugFlags.InfiniteBattery = !LabDebugFlags.InfiniteBattery;
                Toast("INFINITE BATTERY " + OnOff(LabDebugFlags.InfiniteBattery));
            }

            if (Input.GetKeyDown(KeyCode.F5))
            {
                Heal();
            }

            if (Input.GetKeyDown(KeyCode.F6))
            {
                SetFreeze(!LabDebugFlags.FreezeAI);
            }

            if (Input.GetKeyDown(KeyCode.F7))
            {
                KillAllEnemies();
            }

            if (Input.GetKeyDown(KeyCode.F8))
            {
                overlay = !overlay;
            }

            for (int i = 0; i < 9; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    Teleport(i);
                }
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.25f;
                ApplyEnemyFlags();
                RefreshStatus();
            }
        }

        // ═══════════════ Player ═══════════════

        public void Heal()
        {
            if (LabCombat.Vitals != null)
            {
                LabCombat.Vitals.HealFull();
                Toast("HP FULL");
            }
        }

        public void KillPlayer()
        {
            if (LabCombat.Vitals != null)
            {
                LabCombat.Vitals.Kill();
            }
        }

        public void SetSpeed(float mul)
        {
            LabDebugFlags.SpeedMultiplier = mul;
            Toast("SPEED x" + mul);
        }

        // ═══════════════ Teleport ═══════════════

        public int TeleportCount { get { return TeleportTable.GetLength(0); } }

        public string TeleportName(int i)
        {
            return TeleportTable[i, 0];
        }

        public bool Teleport(int index)
        {
            if (index < 0 || index >= TeleportCount || LabCombat.Vitals == null || !LabCombat.Vitals.IsAlive)
            {
                return false;
            }

            Vector2? target = ResolveTeleport(TeleportTable[index, 1]);
            if (!target.HasValue)
            {
                Toast("TELEPORT TARGET MISSING: " + TeleportTable[index, 1]);
                return false;
            }

            TeleportPlayer(target.Value);
            Toast("TELEPORT  ->  " + TeleportTable[index, 0]);
            return true;
        }

        public void TeleportPlayer(Vector2 desired)
        {
            Transform p = LabCombat.Player;
            if (p == null)
            {
                return;
            }

            Vector2 safe = FindOpenSpot(desired, 0.45f, 6f, false);
            Rigidbody2D rb = p.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = safe;
                rb.velocity = Vector2.zero;
            }

            p.position = new Vector3(safe.x, safe.y, p.position.z);
            LabCombat.ClearTransients();
            LabCameraRig.Snap(safe);
        }

        private static Vector2? ResolveTeleport(string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            if (go == null)
            {
                return null;
            }

            // 체크포인트는 리스폰 위치, 나머지는 오브젝트 위치
            LabCheckpoint cp = go.GetComponent<LabCheckpoint>();
            if (cp != null)
            {
                return cp.RespawnPosition;
            }

            return go.transform.position;
        }

        /// <summary>벽(Wall 레이어, 트리거 아님)과 겹치지 않는 가장 가까운 지점. needLos 면 플레이어에서 보이는 곳만.</summary>
        public static Vector2 FindOpenSpot(Vector2 desired, float radius, float maxSearch, bool needLos)
        {
            int mask = LabCombat.WallMask;
            if (mask == 0)
            {
                return desired;
            }

            Vector2 from = LabCombat.PlayerPos;
            for (float r = 0f; r <= maxSearch; r += 0.5f)
            {
                int steps = r <= 0f ? 1 : Mathf.Max(8, Mathf.RoundToInt(r * 8f));
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    Vector2 p = desired + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    if (IsOpen(p, radius, mask) && (!needLos || LabCombat.HasLineOfSight(from, p)))
                    {
                        return p;
                    }
                }
            }

            return desired;
        }

        private static readonly Collider2D[] overlapBuf = new Collider2D[8];

        private static bool IsOpen(Vector2 p, float radius, int mask)
        {
            int n = Physics2D.OverlapCircleNonAlloc(p, radius, overlapBuf, mask);
            for (int i = 0; i < n; i++)
            {
                if (!overlapBuf[i].isTrigger)
                {
                    return false;
                }
            }

            return true;
        }

        // ═══════════════ Enemy ═══════════════

        private GameObject FindEnemyPrefab(bool ranged)
        {
            LabDefenseEvent ev = FindObjectOfType<LabDefenseEvent>(true);
            if (ev != null)
            {
                GameObject p = ranged ? ev.RangedPrefab : ev.EnemyPrefab;
                if (p != null)
                {
                    return p;
                }
            }

            return null;
        }

        private Vector2 SpawnSpot()
        {
            Vector2 player = LabCombat.PlayerPos;
            Vector2 aim = Vector2.right;
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector2 mouse = cam.ScreenToWorldPoint(Input.mousePosition);
                if ((mouse - player).sqrMagnitude > 0.25f)
                {
                    aim = (mouse - player).normalized;
                }
            }

            // 여러 마리를 연속 소환해도 겹치지 않게 조금씩 흩뿌린다
            Vector2 desired = player + aim * 4f + UnityEngine.Random.insideUnitCircle * 1.3f;
            return FindOpenSpot(desired, 0.5f, 4f, true);
        }

        public GameObject SpawnMelee()
        {
            GameObject prefab = FindEnemyPrefab(false);
            if (prefab == null)
            {
                Toast("NO MELEE PREFAB IN SCENE (LabDefenseEvent.enemyPrefab)");
                return null;
            }

            if (debugMobRoot == null)
            {
                // Monster.Start 가 부모 MobController 에 등록되므로 전용 컨트롤러를 만든다
                GameObject root = new GameObject("Debug_SpawnedMobs");
                root.AddComponent<MobController>();
                debugMobRoot = root.transform;
            }

            GameObject mob = Instantiate(prefab, SpawnSpot(), Quaternion.identity, debugMobRoot);
            mob.name = prefab.name + "_Debug";
            LabMobUtil.SetAggroRadius(mob, 14f);
            LabFx.Burst(mob.transform.position, new Color(0.6f, 0.4f, 1f), 8, 3f, 0.25f, 0.4f);
            return mob;
        }

        public GameObject SpawnSpitter()
        {
            GameObject prefab = FindEnemyPrefab(true);
            if (prefab == null)
            {
                Toast("NO SPITTER PREFAB IN SCENE (LabDefenseEvent.rangedPrefab)");
                return null;
            }

            GameObject sp = Instantiate(prefab, SpawnSpot(), Quaternion.identity);
            sp.name = prefab.name + "_Debug";
            LabMobUtil.SetAggroRadius(sp, 14f);
            LabFx.Burst(sp.transform.position, new Color(0.6f, 0.4f, 1f), 8, 3f, 0.25f, 0.4f);
            return sp;
        }

        public int KillAllEnemies()
        {
            int n = 0;
            foreach (LabMobCombat m in FindObjectsOfType<LabMobCombat>())
            {
                if (!m.IsDead)
                {
                    m.DebugKill();
                    n++;
                }
            }

            foreach (LabSpitter s in FindObjectsOfType<LabSpitter>())
            {
                if (!s.IsDead)
                {
                    s.DebugKill();
                    n++;
                }
            }

            Toast("KILLED " + n + " ENEMIES (boss excluded)");
            return n;
        }

        public void SetFreeze(bool value)
        {
            LabDebugFlags.FreezeAI = value;
            ApplyEnemyFlags();
            Toast("ENEMY AI " + (value ? "FROZEN" : "RESUMED"));
        }

        public void SetAggro(bool value)
        {
            LabDebugFlags.NoAggro = !value;
            ApplyEnemyFlags();
            Toast("ENEMY AGGRO " + OnOff(value));
        }

        /// <summary>
        /// 기존 Monster(팀 코드)는 스크립트를 건드리지 않고 "감지/공격 범위 트리거"를 꺼서 대기 상태로 만들고,
        /// 정지 시에는 Rigidbody 를 고정한다. 플래그가 꺼지면 원래대로 되돌린다.
        /// </summary>
        private void ApplyEnemyFlags()
        {
            bool sensorsOff = LabDebugFlags.FreezeAI || LabDebugFlags.NoAggro;
            foreach (Monster m in FindObjectsOfType<Monster>())
            {
                foreach (DetectRange d in m.GetComponentsInChildren<DetectRange>(true))
                {
                    SetTriggers(d.gameObject, !sensorsOff);
                }

                foreach (Script_Testmob_AttackRange a in m.GetComponentsInChildren<Script_Testmob_AttackRange>(true))
                {
                    SetTriggers(a.gameObject, !sensorsOff);
                }

                Rigidbody2D rb = m.GetComponent<Rigidbody2D>();
                if (rb == null)
                {
                    continue;
                }

                if (LabDebugFlags.FreezeAI && !frozenBodies.ContainsKey(rb))
                {
                    frozenBodies[rb] = rb.constraints;
                    rb.velocity = Vector2.zero;
                    rb.constraints = RigidbodyConstraints2D.FreezeAll;
                }
            }

            if (!LabDebugFlags.FreezeAI && frozenBodies.Count > 0)
            {
                foreach (KeyValuePair<Rigidbody2D, RigidbodyConstraints2D> kv in frozenBodies)
                {
                    if (kv.Key != null)
                    {
                        kv.Key.constraints = kv.Value;
                    }
                }

                frozenBodies.Clear();
            }
        }

        private static void SetTriggers(GameObject go, bool enable)
        {
            foreach (Collider2D c in go.GetComponents<Collider2D>())
            {
                if (c.isTrigger && c.enabled != enable)
                {
                    c.enabled = enable;
                }
            }
        }

        /// <summary>그림자 보호막 일괄: full=true 면 가득, false 면 파괴(8초 유지). nearestOnly 면 커서에 가장 가까운 적 하나.</summary>
        public int SetShields(bool full, bool nearestOnly)
        {
            List<LabShadowShield> targets = new List<LabShadowShield>();
            foreach (LabShadowShield s in FindObjectsOfType<LabShadowShield>())
            {
                if (s.enabled)
                {
                    targets.Add(s);
                }
            }

            if (nearestOnly && targets.Count > 0)
            {
                Vector2 c = Camera.main != null ? (Vector2)Camera.main.ScreenToWorldPoint(Input.mousePosition) : LabCombat.PlayerPos;
                targets.Sort((a, b) => ((Vector2)a.transform.position - c).sqrMagnitude.CompareTo(((Vector2)b.transform.position - c).sqrMagnitude));
                targets.RemoveRange(1, targets.Count - 1);
            }

            foreach (LabShadowShield s in targets)
            {
                if (full)
                {
                    s.ResetFull();
                }
                else
                {
                    s.ForceBreak(8f);
                }
            }

            Toast("SHIELD " + (full ? "FULL" : "BROKEN") + " x" + targets.Count);
            return targets.Count;
        }

        // ═══════════════ Boss ═══════════════

        public LabBossArena Arena { get { return FindObjectOfType<LabBossArena>(); } }

        public LabBoss Boss { get { LabBossArena a = Arena; return a != null ? a.Boss : FindObjectOfType<LabBoss>(); } }

        /// <summary>보스방으로 이동 + 보스전 시작 (트리거와 같은 경로).</summary>
        public void StartBoss()
        {
            LabBossArena a = Arena;
            if (a == null)
            {
                Toast("NO BOSS ARENA IN SCENE");
                return;
            }

            if (a.IsWon)
            {
                a.DebugReset();
            }

            TeleportPlayer((Vector2)a.transform.position + Vector2.up * 1.5f);
            a.DebugBegin();
        }

        public void ResetBoss()
        {
            LabBossArena a = Arena;
            if (a != null)
            {
                a.DebugReset();
                Toast("BOSS RESET");
            }
        }

        /// <summary>보스를 처음부터(1페이즈) 다시 시작.</summary>
        public void RestartBossPhase1()
        {
            StartCoroutine(RestartRoutine(false));
        }

        /// <summary>보스를 깨우고 인트로가 끝나면 바로 2페이즈 상태로 만든다.</summary>
        public void StartBossPhase2()
        {
            LabBoss b = Boss;
            if (b != null && (b.State == LabBoss.BossState.Chase || b.State == LabBoss.BossState.Attack || b.State == LabBoss.BossState.Recover))
            {
                b.DebugJumpToPhase2();
                return;
            }

            StartCoroutine(RestartRoutine(true));
        }

        private IEnumerator RestartRoutine(bool phase2)
        {
            LabBossArena a = Arena;
            if (a == null)
            {
                yield break;
            }

            a.DebugReset();
            yield return null;
            yield return null;
            StartBoss();
            LabBoss b = a.Boss;
            float wait = 0f;
            while (b != null && (b.State == LabBoss.BossState.Dormant || b.State == LabBoss.BossState.Intro) && wait < 6f)
            {
                wait += Time.deltaTime;
                yield return null;
            }

            if (phase2 && b != null)
            {
                b.DebugJumpToPhase2();
            }
        }

        public void BossHp(float ratio)
        {
            LabBoss b = Boss;
            if (b != null)
            {
                if (ratio <= 0f)
                {
                    b.DebugSetHp(1f);
                }
                else
                {
                    b.DebugSetHpRatio(ratio);
                }
            }
        }

        public void BossAttack(string id)
        {
            LabBoss b = Boss;
            if (b == null)
            {
                return;
            }

            bool ok = b.DebugQueueAttack(id);
            Toast(ok ? "BOSS NEXT: " + id.ToUpperInvariant() : id.ToUpperInvariant() + " NOT AVAILABLE (state/phase)");
        }

        /// <summary>페이즈 지정 패턴 테스트: 보스가 잠들어 있거나 페이즈가 다르면 먼저 그 페이즈로 만든 뒤 예약한다.</summary>
        public void BossPattern(int phase, string id)
        {
            StartCoroutine(PatternRoutine(phase, id));
        }

        private IEnumerator PatternRoutine(int phase, string id)
        {
            LabBoss b = Boss;
            bool awake = b != null && (b.State == LabBoss.BossState.Chase || b.State == LabBoss.BossState.Attack || b.State == LabBoss.BossState.Recover);
            if (b == null || !awake || b.Phase != phase)
            {
                if (b != null && awake && phase == 2)
                {
                    b.DebugJumpToPhase2();
                }
                else
                {
                    yield return RestartRoutine(phase == 2);
                }

                yield return null;
            }

            BossAttack(id);
        }

        /// <summary>
        /// 손 플레이 반복용: 일반 적 제거 → 보스/등명기/소환 적 초기화 → 체력·배터리 가득 → 보스방 이동 → 1페이즈 시작.
        /// </summary>
        public void BossPractice()
        {
            StartCoroutine(PracticeRoutine());
        }

        private IEnumerator PracticeRoutine()
        {
            LabBossArena a = Arena;
            if (a == null)
            {
                Toast("NO BOSS ARENA IN SCENE");
                yield break;
            }

            foreach (LabMobCombat m in FindObjectsOfType<LabMobCombat>())
            {
                if (!m.IsDead)
                {
                    m.DebugKill();
                }
            }

            foreach (LabSpitter s in FindObjectsOfType<LabSpitter>())
            {
                if (!s.IsDead)
                {
                    s.DebugKill();
                }
            }

            a.DebugReset();
            yield return null;
            yield return null;
            LabSearchlight.ResetAll();
            if (LabCombat.Vitals != null)
            {
                LabCombat.Vitals.HealFull();
            }

            LabFlashlightPower.AddCharge(1f);
            StartBoss();
            Toast("BOSS PRACTICE - PHASE 1");
        }

        /// <summary>등명기 전부 켜기(보스를 겨눔) / 끄기.</summary>
        public void BossSearchlights(bool on)
        {
            LabBoss b = Boss;
            Vector2? aim = null;
            if (b != null)
            {
                aim = b.DebugCenter;
            }

            LabSearchlight.SetAll(on, aim);
            Toast(on ? "SEARCHLIGHTS ALL ON (" + LabSearchlight.All.Count + ")" : "SEARCHLIGHTS ALL OFF");
        }

        // ═══════════════ Encounter ═══════════════

        public LabDefenseEvent Defense { get { return FindObjectOfType<LabDefenseEvent>(true); } }

        public void ReloadScene()
        {
            LabDebugFlags.Reset();
            Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // 에디터에서는 Build Settings 에 없는 씬도 다시 불러올 수 있게
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene.buildIndex);
#endif
        }

        // ═══════════════ 상태 표시 ═══════════════

        private void RefreshStatus()
        {
            StringBuilder sb = new StringBuilder(512);
            LabPlayerVitals v = LabCombat.Vitals;
            sb.Append("<b>PLAYER</b>\n");
            if (v != null)
            {
                Vector2 p = v.transform.position;
                sb.AppendFormat("  HP {0:0}/{1:0}   {2}{3}\n", v.Hp, v.MaxHp, v.IsAlive ? "" : "<color=#ff6060>DEAD</color> ", v.IsInvulnerable ? "<color=#ffd060>INVULN</color>" : "");
                sb.AppendFormat("  Pos ({0:0.0}, {1:0.0})   Speed x{2}\n", p.x, p.y, LabDebugFlags.SpeedMultiplier);
                sb.AppendFormat("  Battery {0:0}%  {1}{2}\n", LabFlashlightPower.Charge * 100f, LabFlashlightPower.IsOn ? "ON" : "off", LabFlashlightPower.IsLockedOut ? " LOCKED" : "");
                sb.AppendFormat("  Checkpoint {0}\n", LabCheckpoint.CurrentLabel ?? "START");
            }
            else
            {
                sb.Append("  (no LabPlayerVitals in scene)\n");
            }

            int melee = 0, spit = 0;
            foreach (LabMobCombat m in FindObjectsOfType<LabMobCombat>())
            {
                if (!m.IsDead)
                {
                    melee++;
                }
            }

            foreach (LabSpitter s in FindObjectsOfType<LabSpitter>())
            {
                if (!s.IsDead)
                {
                    spit++;
                }
            }

            sb.Append("<b>ENEMY</b>\n");
            sb.AppendFormat("  Active {0}   Melee {1}   Spitter {2}   Acid pools {3}\n", melee + spit, melee, spit, LabAcidPool.ActiveCount);

            LabBoss b = Boss;
            sb.Append("<b>BOSS</b>\n");
            if (b != null)
            {
                LabShadowShield sh = b.Shield;
                bool active = b.State != LabBoss.BossState.Dormant && b.State != LabBoss.BossState.Dead;
                sb.AppendFormat("  {0}  P{1}  {2}\n", active ? "<color=#ff8060>ACTIVE</color>" : "inactive", b.Phase, b.State);
                sb.AppendFormat("  HP {0:0}/{1:0} ({2:0}%)   Shield {3}\n", b.Hp, b.MaxHp, b.HpRatio * 100f, sh == null ? "-" : (sh.IsUp ? sh.Value.ToString("0") : "BROKEN"));
                sb.AppendFormat("  Lights on {0}/{1}  on boss {2}/3   Exposure {3:0}%   Groggy x{4}{5}\n", LabSearchlight.CountOn(), LabSearchlight.All.Count, b.LitCount, b.Exposure * 100f, b.GroggyCount,
                    b.State == LabBoss.BossState.Groggy ? " (" + b.GroggyLeft.ToString("0.0") + "s)" : "");
                if (b.IsInvulnerable || b.IsGuarding || !string.IsNullOrEmpty(b.PendingAttack) || !string.IsNullOrEmpty(b.CurrentAttack))
                {
                    sb.AppendFormat("  {0}{1}{2}{3}\n", b.IsInvulnerable ? "INVULN " : "", b.IsGuarding ? "ARMS-COVER " : "",
                        string.IsNullOrEmpty(b.CurrentAttack) ? "" : "last=" + b.CurrentAttack + " ", string.IsNullOrEmpty(b.PendingAttack) ? "" : "next=" + b.PendingAttack);
                }
            }
            else
            {
                sb.Append("  (none)\n");
            }

            int fired = 0, total = 0;
            foreach (LabEncounter e in FindObjectsOfType<LabEncounter>(true))
            {
                total++;
                if (e.Fired)
                {
                    fired++;
                    if (firedSeen.Add(e))
                    {
                        latestEncounter = e.name.Replace("Encounter_", "");
                    }
                }
            }

            sb.Append("<b>ENCOUNTER</b>\n");
            sb.AppendFormat("  Fired {0}/{1}   Latest {2}\n", fired, total, latestEncounter);
            LabDefenseEvent d = Defense;
            if (d != null)
            {
                string ds = d.IsComplete ? "COMPLETE" : d.IsRunning
                    ? string.Format("RUNNING {0:0}/{1:0}s  wave {2}/{3}  alive {4}", d.Elapsed, d.Duration, d.NextWaveIndex, d.WaveCount, d.AliveCount)
                    : "idle";
                sb.AppendFormat("  Defense {0}\n", ds);
            }

            LabBossArena a = Arena;
            if (a != null)
            {
                sb.AppendFormat("  Boss arena {0}\n", a.IsWon ? "WON" : a.IsRunning ? "FIGHTING" : "idle");
            }

            statusText = sb.ToString();
        }

        // ═══════════════ GUI ═══════════════

        private void EnsureStyles()
        {
            if (box != null)
            {
                return;
            }

            box = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 12, wordWrap = false };
            box.normal.textColor = new Color(0.9f, 0.95f, 0.9f);
            small = new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true };
            small.normal.textColor = new Color(0.75f, 0.8f, 0.8f);
            badge = new GUIStyle(GUI.skin.box) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            badge.normal.textColor = new Color(1f, 0.85f, 0.3f);
            logStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false };
        }

        private void OnGUI()
        {
            if (!on)
            {
                return;
            }

            EnsureStyles();
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            float h = Screen.height / scale;

            // 배지
            string flags = LabDebugFlags.GodMode ? " GOD" : "";
            flags += LabDebugFlags.InfiniteBattery ? " BAT" : "";
            flags += LabDebugFlags.FreezeAI ? " FROZEN" : "";
            flags += LabDebugFlags.NoAggro ? " NOAGGRO" : "";
            flags += !Mathf.Approximately(LabDebugFlags.SpeedMultiplier, 1f) ? " x" + LabDebugFlags.SpeedMultiplier : "";
            GUI.Box(new Rect(w - 250f, 8f, 242f, 26f), "DEBUG MODE" + flags, badge);

            // 피해 로그 (오른쪽 아래)
            IList<LabDamageLog.Entry> log = LabDamageLog.Entries;
            float ly = h - 24f;
            for (int i = log.Count - 1; i >= 0; i--)
            {
                LabDamageLog.Entry e = log[i];
                float age = Time.time - e.time;
                Color c = e.color;
                c.a = Mathf.Clamp01(1.2f - age / 12f) * 0.95f + 0.05f;
                logStyle.normal.textColor = new Color(0f, 0f, 0f, c.a * 0.8f);
                GUI.Label(new Rect(w - 359f, ly + 1f, 350f, 20f), e.text, logStyle);
                logStyle.normal.textColor = c;
                GUI.Label(new Rect(w - 360f, ly, 350f, 20f), e.text, logStyle);
                ly -= 18f;
            }

            if (Time.unscaledTime < toastUntil && !string.IsNullOrEmpty(toast))
            {
                GUI.Box(new Rect(w * 0.5f - 220f, 46f, 440f, 24f), toast, badge);
            }

            if (panelVisible)
            {
                window.height = Mathf.Min(window.height, h - window.y - 8f);
                window = GUI.Window(0x1AB0, window, DrawWindow, "UNLEASH DEBUG   (F1 off / F2 hide)");
            }

            GUI.matrix = old;
        }

        private void DrawWindow(int id)
        {
            GUILayout.Label(statusText, box);

            int tabCount = TabNames.Length + extraTabs.Count;
            string[] names = new string[tabCount];
            for (int i = 0; i < tabCount; i++)
            {
                names[i] = i < TabNames.Length ? TabNames[i] : extraTabs[i - TabNames.Length].Key;
            }

            tab = Mathf.Clamp(GUILayout.Toolbar(tab, names), 0, tabCount - 1);
            scroll = GUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case 0: DrawPlayerTab(); break;
                case 1: DrawEnemyTab(); break;
                case 2: DrawBossTab(); break;
                case 3: DrawEncounterTab(); break;
                case 4: DrawTeleportTab(); break;
                default:
                    Action extra = extraTabs[tab - TabNames.Length].Value;
                    if (extra != null)
                    {
                        extra();
                    }

                    break;
            }

            GUILayout.EndScrollView();
            GUILayout.Label("F3 God  F4 Battery  F5 Heal  F6 Freeze  F7 KillAll  F8 Overlay  1-9 Teleport", small);
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        private void DrawPlayerTab()
        {
            LabDebugFlags.GodMode = GUILayout.Toggle(LabDebugFlags.GodMode, " God Mode (F3)");
            LabDebugFlags.InfiniteBattery = GUILayout.Toggle(LabDebugFlags.InfiniteBattery, " Infinite Battery (F4)");
            LabDebugFlags.InfiniteAmmo = GUILayout.Toggle(LabDebugFlags.InfiniteAmmo, " Infinite Ammo");
            if (GUILayout.Button("Give All Weapons + Full Ammo") && LabWeaponSystem.Exists)
            {
                LabWeaponSystem.Instance.GiveAll();
                Toast("ALL WEAPONS");
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Heal Full (F5)"))
            {
                Heal();
            }

            if (GUILayout.Button("Kill Player"))
            {
                KillPlayer();
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Speed", GUILayout.Width(50f));
            foreach (float m in new[] { 1f, 2f, 4f })
            {
                GUI.color = Mathf.Approximately(LabDebugFlags.SpeedMultiplier, m) ? Color.yellow : Color.white;
                if (GUILayout.Button("x" + m))
                {
                    SetSpeed(m);
                }
            }

            GUI.color = Color.white;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Flashlight", GUILayout.Width(70f));
            if (GUILayout.Button("Force ON"))
            {
                LabFlashlightPower.SetOn(true);
            }

            if (GUILayout.Button("Force OFF"))
            {
                LabFlashlightPower.SetOn(false);
            }

            if (GUILayout.Button("Refill"))
            {
                LabFlashlightPower.AddCharge(1f);
            }

            GUILayout.EndHorizontal();
            overlay = GUILayout.Toggle(overlay, " Collider / range overlay (F8)");
            GUILayout.Label("Dash cooldown reset: not available (PlayerMover keeps it private).", small);
        }

        private void DrawEnemyTab()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Spawn Melee"))
            {
                SpawnMelee();
            }

            if (GUILayout.Button("Spawn Spitter"))
            {
                SpawnSpitter();
            }

            GUILayout.EndHorizontal();
            GUILayout.Label("Spawns ~4 units toward the cursor, in view.", small);
            if (GUILayout.Button("Kill All Enemies (F7)"))
            {
                KillAllEnemies();
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(LabDebugFlags.FreezeAI ? "Resume AI (F6)" : "Freeze AI (F6)"))
            {
                SetFreeze(!LabDebugFlags.FreezeAI);
            }

            if (GUILayout.Button(LabDebugFlags.NoAggro ? "Aggro ON" : "Aggro OFF"))
            {
                SetAggro(LabDebugFlags.NoAggro);
            }

            GUILayout.EndHorizontal();
            aiPaths = GUILayout.Toggle(aiPaths, " AI path / destination / state");
            GUILayout.Label("Nav grid " + (LabNavGrid.Ready ? LabNavGrid.Width + "x" + LabNavGrid.Height + " (0.5u)" : "N/A")
                + "  agents " + LabNavAgent.All.Count + "  A* " + LabNavGrid.PathsThisSecond + "/s", small);
            GUILayout.Label("cyan path  green direct  white ring = repath  red ring = unstuck", small);
            GUILayout.Label("Shadow shield", small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All Full"))
            {
                SetShields(true, false);
            }

            if (GUILayout.Button("All Broken"))
            {
                SetShields(false, false);
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Nearest-to-cursor Full"))
            {
                SetShields(true, true);
            }

            if (GUILayout.Button("Nearest Broken"))
            {
                SetShields(false, true);
            }

            GUILayout.EndHorizontal();
        }

        private void DrawBossTab()
        {
            if (GUILayout.Button("BOSS PRACTICE  (arena + full HP/battery + reset + P1)"))
            {
                BossPractice();
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Start Boss"))
            {
                StartBoss();
            }

            if (GUILayout.Button("Reset Boss"))
            {
                ResetBoss();
            }

            if (GUILayout.Button("Kill Boss"))
            {
                LabBoss b = Boss;
                if (b != null)
                {
                    b.DebugKill();
                }
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Shadow Shield Full"))
            {
                LabBoss b = Boss;
                Toast(b != null && b.DebugShieldFull() ? "SHADOW SHIELD FULL" : "BOSS NOT AWAKE");
            }

            if (GUILayout.Button("Force Groggy"))
            {
                LabBoss b = Boss;
                Toast(b != null && b.DebugForceGroggy() ? "BOSS GROGGY" : "GROGGY NEEDS AN AWAKE BOSS");
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Searchlights All ON"))
            {
                BossSearchlights(true);
            }

            if (GUILayout.Button("Searchlights All OFF"))
            {
                BossSearchlights(false);
            }

            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Phase 1"))
            {
                RestartBossPhase1();
            }

            if (GUILayout.Button("Transition"))
            {
                LabBoss b = Boss;
                Toast(b != null && b.DebugTriggerTransition() ? "PHASE TRANSITION" : "TRANSITION NEEDS AN AWAKE PHASE-1 BOSS");
            }

            if (GUILayout.Button("Phase 2"))
            {
                StartBossPhase2();
            }

            GUILayout.EndHorizontal();
            GUILayout.Label("HP", small);
            GUILayout.BeginHorizontal();
            float[] presets = { 1f, 0.75f, 0.51f, 0.5f, 0.49f, 0.25f, 0.1f };
            foreach (float r in presets)
            {
                if (GUILayout.Button((r * 100f).ToString("0") + "%"))
                {
                    BossHp(r);
                }
            }

            if (GUILayout.Button("1HP"))
            {
                BossHp(0f);
            }

            GUILayout.EndHorizontal();
            DrawBossTuning();
            GUILayout.Label("Phase 1 patterns (switches to P1 first if needed)", small);
            DrawPatternButtons(1, new[] { "Slam", "Sweep", "Stab", "Projectile", "Summon", "Smash", "Blackout" }, LabBoss.AttackIdsP1);
            GUILayout.Label("Phase 2 patterns (switches to P2 first if needed)", small);
            DrawPatternButtons(2, new[] { "Charge", "Leap Slam", "Projectile", "Summon", "Scream", "Swat", "Blackout" }, LabBoss.AttackIdsP2);
        }

        /// <summary>손 플레이 밸런스 조정 (플레이 중 즉시 반영, 저장은 안 됨 → 좋은 값은 인스펙터 LabBoss "밸런스" 항목에 옮겨 적기).</summary>
        // 보스 튜닝 원래 값 (Debug OFF 시 복원)
        private LabBoss tunedBoss;
        private float tE1, tE2, tG1, tG2, tSpeed, tCool;
        private bool tSummon;

        private void RestoreBossTuning()
        {
            if (tunedBoss == null)
            {
                return;
            }

            tunedBoss.ExposeTimeP1 = tE1;
            tunedBoss.ExposeTimeP2 = tE2;
            tunedBoss.GroggyTimeP1 = tG1;
            tunedBoss.GroggyTimeP2 = tG2;
            tunedBoss.SpeedMul = tSpeed;
            tunedBoss.CooldownMul = tCool;
            tunedBoss.SummonEnabled = tSummon;
            tunedBoss = null;
        }

        private void DrawBossTuning()
        {
            LabBoss b = Boss;
            if (b == null)
            {
                return;
            }

            if (tunedBoss != b)
            {
                tunedBoss = b;
                tE1 = b.ExposeTimeP1; tE2 = b.ExposeTimeP2;
                tG1 = b.GroggyTimeP1; tG2 = b.GroggyTimeP2;
                tSpeed = b.SpeedMul; tCool = b.CooldownMul; tSummon = b.SummonEnabled;
            }

            GUILayout.Label("Tuning (live, not saved, restored on Debug OFF)", small);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Expose " + b.ExposeTimeP1.ToString("0.0") + "/" + b.ExposeTimeP2.ToString("0.0") + "s", GUILayout.Width(120));
            if (GUILayout.Button("-")) { b.ExposeTimeP1 -= 0.2f; b.ExposeTimeP2 -= 0.2f; }
            if (GUILayout.Button("+")) { b.ExposeTimeP1 += 0.2f; b.ExposeTimeP2 += 0.2f; }
            GUILayout.Label("Groggy " + b.GroggyTimeP1.ToString("0.0") + "/" + b.GroggyTimeP2.ToString("0.0") + "s", GUILayout.Width(120));
            if (GUILayout.Button("-")) { b.GroggyTimeP1 -= 0.5f; b.GroggyTimeP2 -= 0.5f; }
            if (GUILayout.Button("+")) { b.GroggyTimeP1 += 0.5f; b.GroggyTimeP2 += 0.5f; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Speed x" + b.SpeedMul.ToString("0.00"), GUILayout.Width(120));
            if (GUILayout.Button("-")) { b.SpeedMul -= 0.1f; }
            if (GUILayout.Button("+")) { b.SpeedMul += 0.1f; }
            GUILayout.Label("Cooldown x" + b.CooldownMul.ToString("0.00"), GUILayout.Width(120));
            if (GUILayout.Button("-")) { b.CooldownMul -= 0.1f; }
            if (GUILayout.Button("+")) { b.CooldownMul += 0.1f; }
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Minion summon: " + (b.SummonEnabled ? "ON" : "OFF")))
            {
                b.SummonEnabled = !b.SummonEnabled;
            }
        }

        private void DrawPatternButtons(int phase, string[] labels, string[] ids)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < labels.Length; i++)
            {
                if (i == 4)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                }

                if (GUILayout.Button(labels[i]))
                {
                    BossPattern(phase, ids[i]);
                }
            }

            GUILayout.EndHorizontal();
        }

        private void DrawEncounterTab()
        {
            LabDefenseEvent d = Defense;
            GUILayout.Label("Defense", small);
            GUILayout.BeginHorizontal();
            GUI.enabled = d != null;
            if (GUILayout.Button("Start"))
            {
                d.DebugStart();
            }

            if (GUILayout.Button("Next Wave"))
            {
                d.DebugNextWave();
            }

            if (GUILayout.Button("Skip Timer"))
            {
                d.DebugSkipTimer();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("Encounters (Fire = same as walking in)", small);
            foreach (LabEncounter e in FindObjectsOfType<LabEncounter>(true))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label((e.Fired ? "<color=#80ff90>■</color> " : "□ ") + e.name.Replace("Encounter_", ""), box, GUILayout.Width(200f));
                GUI.enabled = !e.Fired;
                if (GUILayout.Button("Fire", GUILayout.Width(50f)))
                {
                    e.Fire();
                }

                GUI.enabled = true;
                if (GUILayout.Button("Go", GUILayout.Width(40f)))
                {
                    TeleportPlayer(e.transform.position);
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.Space(4f);
            if (GUILayout.Button("Reset everything (reload scene)"))
            {
                ReloadScene();
            }

            GUILayout.Label("Per-encounter reset is not supported (encounters are one-shot).", small);
        }

        private void DrawTeleportTab()
        {
            for (int i = 0; i < TeleportCount; i++)
            {
                if (GUILayout.Button((i + 1) + "   " + TeleportName(i)))
                {
                    Teleport(i);
                }
            }

            GUILayout.Label("Checkpoints", small);
            foreach (LabCheckpoint cp in FindObjectsOfType<LabCheckpoint>())
            {
                if (GUILayout.Button(cp.Label))
                {
                    TeleportPlayer(cp.RespawnPosition);
                }
            }
        }

        // ═══════════════ 유틸 ═══════════════

        private void Toast(string text)
        {
            toast = text;
            toastUntil = Time.unscaledTime + 2f;
        }

        private static string OnOff(bool b)
        {
            return b ? "ON" : "OFF";
        }
    }
}
