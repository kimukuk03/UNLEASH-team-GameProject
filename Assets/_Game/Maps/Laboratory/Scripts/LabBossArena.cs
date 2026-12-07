using System.Collections;
using System.Collections.Generic;
using Unleash.Enemies;
using Unleash.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Laboratory
{
    /// <summary>
    /// 보스방 진행 관리.
    ///   진입 트리거 → 입구 잠김, 카메라 줌아웃, 보스 이름 배너, 보스 각성
    ///   2 페이즈   → 경보등 + 조명 어둡게
    ///   보스 소환   → 보스의 Summon 패턴이 요청하면 환풍구에서 기존 적 프리팹(허스크/스피터)을 꺼낸다 (동시 상한은 보스가 판단)
    ///   보스 처치   → 문 해제, 조명 정상화, 소환 적 정리, "PROTOTYPE COMPLETE"
    ///   플레이어 사망 → 보스/소환 적/등명기/문 초기화, 트리거 재장전 (체크포인트 = 보스 전실)
    ///   보스 카메라  → 전투 중에만: 플레이어·보스·주요 예고 지점이 한 화면에 들어오게 초점/줌을 부드럽게 조절 (UpdateCamera)
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class LabBossArena : MonoBehaviour
    {
        [SerializeField] private LabBoss boss;
        [SerializeField] private LabDoor entryDoor;
        [SerializeField] private float arenaZoom = 7.5f;
        [Tooltip("보스 카메라 최대 줌아웃 (arenaZoom 에 더하는 값)")]
        [SerializeField] private float maxExtraZoom = 2.5f;
        [Tooltip("화면 위쪽에서 보스 HP UI 가 차지하는 비율 (그 아래로 보스가 보이게)")]
        [SerializeField] private float topUiFraction = 0.12f;

        [Header("보스 소환 (Summon 패턴)")]
        [SerializeField] private GameObject addPrefab;
        [Tooltip("비어 있으면 씬의 LabDefenseEvent 원거리 프리팹(스피터)을 쓴다")]
        [SerializeField] private GameObject rangedAddPrefab;
        [SerializeField] private Transform addGroup;
        [SerializeField] private Transform[] addPoints;
        [SerializeField] private GameObject spawnEffectPrefab;

        [Header("연출")]
        [SerializeField] private Light2D[] alarmLights;
        [SerializeField] private Light2D[] ambientLights;
        [SerializeField] private GameObject[] activateOnVictory;
        [SerializeField] private LabHint victoryHint;

        private bool running;
        private bool won;
        private readonly List<GameObject> adds = new List<GameObject>();
        private float[] ambientBase;

        private void Start()
        {
            if (boss != null)
            {
                boss.PhaseChanged += OnPhase;
                boss.Defeated += OnDefeated;
                boss.SummonHandler = SpawnAdds;
                boss.AddsAlive = CountAdds;
            }

            if (rangedAddPrefab == null)
            {
                LabDefenseEvent def = FindObjectOfType<LabDefenseEvent>(true);
                if (def != null)
                {
                    rangedAddPrefab = def.RangedPrefab;
                }
            }

            if (LabCombat.Vitals != null)
            {
                LabCombat.Vitals.Died += OnPlayerDied;
            }

            ambientBase = new float[ambientLights != null ? ambientLights.Length : 0];
            for (int i = 0; i < ambientBase.Length; i++)
            {
                ambientBase[i] = ambientLights[i] != null ? ambientLights[i].intensity : 0f;
            }

            SetAlarm(false);
        }

        private void OnDestroy()
        {
            if (LabCombat.Vitals != null)
            {
                LabCombat.Vitals.Died -= OnPlayerDied;
            }
        }

        // ── Debug 진입점 ──
        public LabBoss Boss { get { return boss; } }
        public bool IsRunning { get { return running; } }
        public bool IsWon { get { return won; } }

        /// <summary>트리거에 들어온 것과 같은 보스전 시작 (문 잠금/줌/배너/체력바 포함).</summary>
        public void DebugBegin()
        {
            if (running || won || boss == null)
            {
                return;
            }

            StartCoroutine(Begin());
        }

        /// <summary>보스/증원/경보/문을 처음 상태로 되돌린다 (플레이어 사망 리셋과 같은 정리, 대기 없음).</summary>
        public void DebugReset()
        {
            StopAllCoroutines();
            won = false;
            StartCoroutine(ResetNow());
        }

        private IEnumerator ResetNow()
        {
            if (activateOnVictory != null)
            {
                foreach (GameObject go in activateOnVictory)
                {
                    if (go != null)
                    {
                        go.SetActive(false);
                    }
                }
            }

            running = true; // ResetAfterDeath 의 정리 루틴 재사용
            yield return ResetRoutine(0f);
            LabCameraRig.ResetZoom();
        }

        // ═══════════════ 보스 카메라 ═══════════════

        private bool camActive;

        private void LateUpdate()
        {
            bool want = running && !won && boss != null && boss.State != LabBoss.BossState.Dormant && LabCombat.PlayerAlive;
            if (!want)
            {
                if (camActive)
                {
                    camActive = false;
                    LabCameraRig.ClearFocus();
                }

                return;
            }

            camActive = true;
            UpdateCamera();
        }

        /// <summary>
        /// 초점 = 플레이어·보스 몸·예고 지점을 감싸는 상자의 중심 (플레이어 쪽으로 15% 더). 위쪽은 보스 HP UI 만큼 비워 둔다.
        /// 줌   = 상자가 들어가는 크기와 (기본 보스 줌 + 공격별 보정) 중 큰 값, 최대 arenaZoom + maxExtraZoom. 모두 SmoothDamp.
        /// 전환 연출 중에는 보스 쪽으로 크게 이동.
        /// </summary>
        private void UpdateCamera()
        {
            Vector2 p = LabCombat.PlayerPos;
            Vector2 bc = boss.DebugCenter;
            float bs = boss.BodyScale;
            float minX = Mathf.Min(p.x - 1.2f, bc.x - 2.6f * bs), maxX = Mathf.Max(p.x + 1.2f, bc.x + 2.6f * bs);
            // 보스 위쪽은 치켜든 거대 팔 + 머리 위 표시(등명기 수)까지 → 넉넉히
            float minY = Mathf.Min(p.y - 1.2f, boss.transform.position.y - 0.6f), maxY = Mathf.Max(p.y + 1.6f, bc.y + 3.6f);
            if (boss.CamPoint.HasValue)
            {
                Vector2 c = boss.CamPoint.Value;
                minX = Mathf.Min(minX, c.x - 1.5f);
                maxX = Mathf.Max(maxX, c.x + 1.5f);
                minY = Mathf.Min(minY, c.y - 1.5f);
                maxY = Mathf.Max(maxY, c.y + 1.5f);
            }

            float top = 1f - topUiFraction * 2f;   // 위쪽 보이는 비율 (orthographicSize 기준)
            const float bottom = 0.95f;
            float aspect = LabCameraRig.Aspect;
            float needV = (maxY - minY) / (top + bottom);
            float needH = ((maxX - minX) * 0.5f + 0.3f) / aspect;
            float size = Mathf.Max(arenaZoom + boss.CamZoom, needV, needH);
            size = Mathf.Clamp(size, arenaZoom - 1f, arenaZoom + maxExtraZoom);

            Vector2 mid = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            Vector2 focus = Vector2.Lerp(mid, p, 0.15f);
            focus.y += (bottom - top) * 0.5f * size; // 보이는 창의 중심 = 상자 중심
            if (boss.CamBossFocus)
            {
                focus = Vector2.Lerp(p, bc, 0.7f);
                focus.y += (bottom - top) * 0.5f * size;
            }

            // 상자가 다 안 들어가면 플레이어를 우선 화면 안에 둔다
            float halfW = size * aspect - 1f;
            focus.x = Mathf.Clamp(focus.x, p.x - halfW, p.x + halfW);
            focus.y = Mathf.Clamp(focus.y, p.y - size * top + 1.6f, p.y + size * bottom - 1.2f);

            LabCameraRig.SetFocus(focus, boss.CamBossFocus ? 0.6f : 0.45f);
            LabCameraRig.SetZoom(size, 0.7f);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (running || won || boss == null || !other.CompareTag("Player") || !LabCombat.PlayerAlive)
            {
                return;
            }

            StartCoroutine(Begin());
        }

        private IEnumerator Begin()
        {
            running = true;
            if (entryDoor != null)
            {
                entryDoor.Close();
                entryDoor.Lock();
            }

            LabCameraRig.SetZoom(arenaZoom);
            LabHud.Banner(boss.DisplayName, "THE RESEARCH TEAM.  ALL OF THEM.", new Color(0.9f, 0.15f, 0.12f), 3.2f);
            yield return new WaitForSeconds(0.6f);
            boss.Awaken();
            LabHud.ShowBoss(boss.DisplayName);
        }

        private void OnPhase(int phase)
        {
            if (phase != 2)
            {
                return;
            }

            SetAlarm(true);
            for (int i = 0; i < ambientBase.Length; i++)
            {
                if (ambientLights[i] != null)
                {
                    ambientLights[i].intensity = ambientBase[i] * 0.55f;
                }
            }
        }

        // ── 보스 소환 ──

        private int SpawnAdds(int melee, int ranged)
        {
            if (addGroup == null || addPoints == null || addPoints.Length == 0)
            {
                return 0;
            }

            int made = 0;
            for (int i = 0; i < melee + ranged; i++)
            {
                GameObject prefab = i < melee ? addPrefab : rangedAddPrefab;
                Transform p = addPoints[i % addPoints.Length];
                if (prefab == null || p == null)
                {
                    continue;
                }

                Vector3 pos = p.position + (Vector3)(Random.insideUnitCircle * 0.6f);
                GameObject mob = Instantiate(prefab, pos, Quaternion.identity, addGroup);
                mob.name = prefab.name + "_BossAdd";
                LabMobUtil.SetAggroRadius(mob, 30f);
                adds.Add(mob);
                made++;
                if (spawnEffectPrefab != null)
                {
                    GameObject fx = Instantiate(spawnEffectPrefab, p.position, Quaternion.identity);
                    fx.SetActive(true);
                }
            }

            if (made > 0)
            {
                LabSfx.Play("boss_roar", addPoints[0].position, 0.1f, 0.4f);
                LabHud.Toast("THE VENTS ARE OPENING", new Color(1f, 0.5f, 0.4f), 1.6f);
            }

            return made;
        }

        private int CountAdds()
        {
            int n = 0;
            for (int i = adds.Count - 1; i >= 0; i--)
            {
                GameObject a = adds[i];
                if (a == null)
                {
                    adds.RemoveAt(i);
                    continue;
                }

                LabMobCombat mc = a.GetComponent<LabMobCombat>();
                LabSpitter sp = a.GetComponent<LabSpitter>();
                bool dead = (mc != null && mc.IsDead) || (sp != null && sp.IsDead);
                if (!dead)
                {
                    n++;
                }
            }

            return n;
        }

        private void OnDefeated()
        {
            won = true;
            running = false;
            SetAlarm(false);
            for (int i = 0; i < ambientBase.Length; i++)
            {
                if (ambientLights[i] != null)
                {
                    ambientLights[i].intensity = ambientBase[i] * 1.6f;
                }
            }

            if (entryDoor != null)
            {
                entryDoor.Unlock();
                entryDoor.ForceOpen();
            }

            if (activateOnVictory != null)
            {
                foreach (GameObject go in activateOnVictory)
                {
                    if (go != null)
                    {
                        go.SetActive(true);
                    }
                }
            }

            // 보스와 연결된 소환 적도 함께 쓰러진다 (각 적의 자체 사망 경로 사용, 리플렉션 없음)
            foreach (GameObject a in adds)
            {
                if (a == null)
                {
                    continue;
                }

                LabMobCombat mc = a.GetComponent<LabMobCombat>();
                if (mc != null)
                {
                    mc.DebugKill();
                }

                LabSpitter sp = a.GetComponent<LabSpitter>();
                if (sp != null)
                {
                    sp.DebugKill();
                }
            }

            adds.Clear();
            LabSearchlight.SetAll(false, null);
            LabHud.HideBoss();
            LabCameraRig.ClearFocus();
            LabHud.Banner("SUBJECT M-0 NEUTRALIZED", "PROTOTYPE COMPLETE  -  THANK YOU FOR PLAYING", new Color(0.55f, 1f, 0.65f), 7f);
            LabCameraRig.ResetZoom();
            if (victoryHint != null)
            {
                victoryHint.Show();
            }

            Debug.Log("[Laboratory] 보스 처치 - 프로토타입 완료");
        }

        private void OnPlayerDied()
        {
            if (!running || won)
            {
                return;
            }

            StartCoroutine(ResetAfterDeath());
        }

        private IEnumerator ResetAfterDeath()
        {
            // 사망 화면이 덮인 뒤 정리
            yield return ResetRoutine(1.2f);
        }

        private IEnumerator ResetRoutine(float wait)
        {
            if (wait > 0f)
            {
                yield return new WaitForSeconds(wait);
            }

            running = false;
            boss.ResetBoss();
            LabSearchlight.ResetAll();
            LabHud.HideBoss();
            SetAlarm(false);
            for (int i = 0; i < ambientBase.Length; i++)
            {
                if (ambientLights[i] != null)
                {
                    ambientLights[i].intensity = ambientBase[i];
                }
            }

            foreach (GameObject a in adds)
            {
                if (a != null)
                {
                    // MobController 목록에서 먼저 빼야 파괴된 적을 계속 조종하려다 예외가 나지 않는다
                    Monster m = a.GetComponent<Monster>();
                    MobController mc = a.GetComponentInParent<MobController>();
                    if (m != null && mc != null)
                    {
                        mc.RemoveMonster(m);
                    }

                    LabCombat.ClearTransients();

                    Destroy(a);
                }
            }

            adds.Clear();
            if (entryDoor != null)
            {
                entryDoor.Unlock();
            }
        }

        private void SetAlarm(bool on)
        {
            if (alarmLights == null)
            {
                return;
            }

            foreach (Light2D l in alarmLights)
            {
                if (l != null)
                {
                    l.enabled = on;
                }
            }
        }
    }
}
