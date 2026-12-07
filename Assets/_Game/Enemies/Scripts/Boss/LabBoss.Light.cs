using System.Collections;
using System.Collections.Generic;
using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 보스 핵심 기믹: 그림자 보호막 / 등명기(Searchlight) 노출 / Groggy / Blackout / 등명기 타격.
    ///   - 등명기 3대 이상이 동시에 몸을 비추면 노출 게이지가 오른다 (1페이즈 1.6초, 2페이즈 1.3초에 가득).
    ///     1~2대는 게이지가 오르지 않는다 (괴로워하는 반응 + 2페이즈 감속만). 빛이 빠지면 게이지는 천천히 줄어든다.
    ///   - 플레이어 손전등: 3대 조건이 이미 충족됐을 때만 게이지 속도 +25%, 2페이즈 감속 보조. 혼자서는 아무것도 못 벗긴다.
    ///   - 게이지 가득 → GROGGY: 보호막 0, 경직, 공격 중지, 총알 피해 x1.3 → 끝나면 BLACKOUT(그림자 파동)으로 등명기를 전부 끈다.
    /// </summary>
    public partial class LabBoss
    {
        // ═══════════════ 밸런스 (손 플레이 조정용 — 인스펙터의 이 묶음만 보면 된다. 체력은 위쪽 "스탯"의 maxHp) ═══════════════
        [Header("밸런스: 등명기 / 노출")]
        [Tooltip("등명기 3대 이상이 비출 때 노출 게이지가 가득 차는 시간 (1페이즈)")]
        [SerializeField] private float exposeTimeP1 = 1.6f;
        [Tooltip("같은 값 (2페이즈)")]
        [SerializeField] private float exposeTimeP2 = 1.3f;
        [Tooltip("등명기 재부팅 시간 (보스에게 맞거나 블랙아웃 후 다시 켤 수 없는 시간)")]
        [SerializeField] private float searchlightReboot = 1.4f;
        [Tooltip("등명기 E 조작 거리")]
        [SerializeField] private float searchlightRange = 2.3f;
        [Tooltip("조준 보조: 커서가 보스 몸에서 이 각도 이내면 빛이 보스 쪽으로 끌린다 (0 = 끔)")]
        [SerializeField] private float searchlightSnapAngle = 7f;

        [Header("밸런스: Groggy / Blackout")]
        [SerializeField] private float groggyTimeP1 = 5.5f;
        [SerializeField] private float groggyTimeP2 = 4.5f;
        [SerializeField] private float groggyDamageMul = 1.3f;
        [Tooltip("Groggy 후 그림자 파동 예고 시간")]
        [SerializeField] private float blackoutWindup = 1.6f;
        [SerializeField] private float blackoutDamage = 14f;
        [Tooltip("블랙아웃 때 크게(35~55°) 틀어지는 등명기 수. 나머지 켜진 등명기는 6~12°만 어긋난다 (첫 번째 / 두 번째 이후)")]
        [SerializeField] private int blackoutBigTwistFirst = 2;
        [SerializeField] private int blackoutBigTwistLater = 3;

        [Header("밸런스: 공격 템포 / 소환")]
        [Tooltip("공격 사이 휴식 시간 배율 (작을수록 공격이 잦다)")]
        [SerializeField] private float cooldownMul = 1f;
        [Tooltip("이동 속도 배율 (1·2페이즈 공통)")]
        [SerializeField] private float speedMul = 1f;
        [SerializeField] private float summonCooldown = 16f;
        [SerializeField] private int minionCapP1 = 3;
        [SerializeField] private int minionCapP2 = 4;
        [SerializeField] private bool summonEnabled = true;

        private int litCount;
        private bool flashLit;
        private float exposure;     // 0..1
        private int groggyCount;
        private float groggyBlend;  // 자세 (0..1)
        private float groggyLeft;
        private float spreadArms;   // 블랙아웃 예고 자세 (0..1)
        private float painShake;
        private bool exposeLocked;  // Groggy ~ Blackout 끝까지 노출 게이지 정지 (블랙아웃 예고 중 재-Groggy 방지)
        private float faceDim;      // 얼굴 발광 약화 (0..1)
        private float legPlant;     // 2페이즈 블랙아웃 예고: 다리를 넓게 짚음 (0..1)
        private SpriteRenderer[] litPips;

        // ── 카메라 힌트 (LabBossArena 의 보스 카메라가 읽는다) ──
        private Vector2? camPoint;
        private float camZoom;
        private bool camBossFocus;
        /// <summary>카메라가 함께 보여줘야 할 예고 지점 (도약 착지점, 돌진 끝 등).</summary>
        public Vector2? CamPoint { get { return camPoint; } }
        /// <summary>기본 보스 줌에 더할 값 (+ 줌아웃 / - 줌인).</summary>
        public float CamZoom { get { return camZoom; } }
        /// <summary>true 면 카메라가 보스 쪽으로 크게 이동 (전환 연출).</summary>
        public bool CamBossFocus { get { return camBossFocus; } }

        private void CamHint(Vector2? point, float zoom)
        {
            camPoint = point;
            camZoom = zoom;
        }

        // ── Debug / 손 플레이 튜닝 ──
        public float ExposeTimeP1 { get { return exposeTimeP1; } set { exposeTimeP1 = Mathf.Clamp(value, 0.3f, 6f); } }
        public float ExposeTimeP2 { get { return exposeTimeP2; } set { exposeTimeP2 = Mathf.Clamp(value, 0.3f, 6f); } }
        public float GroggyTimeP1 { get { return groggyTimeP1; } set { groggyTimeP1 = Mathf.Clamp(value, 1f, 15f); } }
        public float GroggyTimeP2 { get { return groggyTimeP2; } set { groggyTimeP2 = Mathf.Clamp(value, 1f, 15f); } }
        public float SpeedMul { get { return speedMul; } set { speedMul = Mathf.Clamp(value, 0.25f, 3f); } }
        public float CooldownMul { get { return cooldownMul; } set { cooldownMul = Mathf.Clamp(value, 0.2f, 4f); } }
        public bool SummonEnabled { get { return summonEnabled; } set { summonEnabled = value; } }

        public int LitCount { get { return litCount; } }
        public float Exposure { get { return exposure; } }
        public int GroggyCount { get { return groggyCount; } }
        public float GroggyLeft { get { return state == BossState.Groggy ? groggyLeft : 0f; } }
        /// <summary>Debug/테스트: 현재 빛 감속 배율, 기립 정도(0 웅크림 ~ 1 기립), 작은 팔→다리 정도.</summary>
        public float DebugLightSlow { get { return LightSlow; } }
        public float DebugRise { get { return rise; } }
        public float DebugArmsToLegs { get { return smallArmLegBlend; } }

        /// <summary>후반 가속 0..1 (Groggy 횟수 + 깎인 체력). 회복 시간 감소, 투사체 +1, 연속 돌진 확률.</summary>
        private float Rage { get { return Mathf.Clamp01(groggyCount * 0.12f + (1f - HpRatio) * 0.35f); } }

        /// <summary>2페이즈 이동 속도 배율: 빛을 맞을수록 느려진다 (3대면 45%), 손전등이면 추가 15% 감속.</summary>
        private float LightSlow
        {
            get
            {
                if (phase != 2)
                {
                    return 1f;
                }

                return Mathf.Lerp(1f, 0.45f, Mathf.Min(litCount, 3) / 3f) * (flashLit ? 0.85f : 1f);
            }
        }

        private void Start()
        {
            ResetLightState(); // 보호막을 처음부터 보스가 구동 (손전등 자동 감소 끔)
        }

        private void ResetLightState()
        {
            exposure = 0f;
            litCount = 0;
            flashLit = false;
            groggyBlend = 0f;
            spreadArms = 0f;
            painShake = 0f;
            exposeLocked = false;
            faceDim = 0f;
            legPlant = 0f;
            camPoint = null;
            camZoom = 0f;
            camBossFocus = false;
            if (shield != null)
            {
                shield.Drive(1f, false);
            }

            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight.All[i].HittingBoss = false;
            }
        }

        // ═══════════════ 매 프레임 ═══════════════

        private void UpdateLight()
        {
            float dt = Time.deltaTime;
            Vector2 c = Center;
            float r = 1.7f * bodyScale + 0.4f;
            LabSearchlight.RebootTime = searchlightReboot;
            LabSearchlight.InteractRange = searchlightRange;
            LabSearchlight.SnapAngle = searchlightSnapAngle;
            bool awakeNow = state != BossState.Dormant && state != BossState.Dead;
            LabSearchlight.SnapTarget = awakeNow && searchlightSnapAngle > 0f ? (Vector2?)c : null;
            LabSearchlight.SnapRadius = r * 0.8f;
            litCount = 0;
            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight s = LabSearchlight.All[i];
                bool hit = awakeNow && s.Illuminates(c, r);
                s.HittingBoss = hit;
                if (hit)
                {
                    litCount++;
                    s.HitPoint = c + (s.Origin - c).normalized * r * 0.65f;
                }
            }

            UpdatePips(c);

            flashLit = LabFlashlightPower.Exposure(c) > 0f;
            bool canExpose = !exposeLocked && (state == BossState.Chase || state == BossState.Attack || state == BossState.Recover);
            if (canExpose && !LabDebugFlags.FreezeAI)
            {
                if (litCount >= 3)
                {
                    exposure += dt / (phase == 1 ? exposeTimeP1 : exposeTimeP2) * (flashLit ? 1.25f : 1f);
                }
                else
                {
                    exposure = Mathf.MoveTowards(exposure, 0f, dt * 0.3f);
                }

                if (exposure >= 1f)
                {
                    BeginGroggy();
                }
            }

            painShake = state == BossState.Groggy || state == BossState.Transition ? 0f : 0.012f * Mathf.Min(litCount, 3) + (flashLit ? 0.006f : 0f);
            if (shield != null && shield.enabled)
            {
                float ratio = state == BossState.Groggy ? 0f : 1f - exposure * 0.8f;
                shield.Drive(ratio, litCount > 0 || flashLit);
            }
        }

        /// <summary>보스 머리 위 작은 표시 3개: 지금 몇 대가 비추는지 (UI 를 보지 않아도 3대 조건을 읽을 수 있게).</summary>
        private void UpdatePips(Vector2 c)
        {
            if (litPips == null)
            {
                litPips = new SpriteRenderer[3];
                for (int i = 0; i < 3; i++)
                {
                    GameObject g = new GameObject("LitPip" + i);
                    g.transform.SetParent(transform, false);
                    SpriteRenderer sr = g.AddComponent<SpriteRenderer>();
                    sr.sprite = LabFxArt.Disc;
                    sr.sharedMaterial = LabFxArt.Unlit;
                    sr.sortingLayerName = LabFx.FxLayer;
                    sr.sortingOrder = 95;
                    litPips[i] = sr;
                }
            }

            bool show = (state == BossState.Chase || state == BossState.Attack || state == BossState.Recover) && (litCount > 0 || exposure > 0.01f);
            float y = c.y + 2.3f + rise * 0.5f + jumpHeight; // 머리·치켜든 팔보다 위
            for (int i = 0; i < 3; i++)
            {
                SpriteRenderer sr = litPips[i];
                sr.enabled = show;
                if (!show)
                {
                    continue;
                }

                bool lit = i < litCount;
                float pulse = litCount >= 3 ? 1f + 0.25f * Mathf.Sin(Time.time * 14f) : 1f;
                float size = (lit ? 0.34f : 0.24f) * pulse;
                sr.transform.position = new Vector3(c.x + (i - 1) * 0.5f, y, 0f);
                sr.transform.localScale = new Vector3(size, size, 1f);
                sr.color = lit ? (litCount >= 3 ? new Color(1f, 0.85f, 0.3f, 1f) : new Color(1f, 0.95f, 0.75f, 0.95f)) : new Color(0.25f, 0.22f, 0.3f, 0.7f);
            }
        }

        private void SyncStatus()
        {
            if (state == BossState.Groggy)
            {
                LabHud.SetBossStatus("EXPOSED!   SHOOT THE BODY   " + groggyLeft.ToString("0.0") + "s", new Color(1f, 0.9f, 0.35f));
            }
            else if (state == BossState.Transition || state == BossState.Intro)
            {
                LabHud.SetBossStatus("", Color.white);
            }
            else
            {
                string t = "SEARCHLIGHTS ON TARGET  " + litCount + " / 3";
                if (exposure > 0.01f)
                {
                    t += "     EXPOSURE " + Mathf.RoundToInt(exposure * 100f) + "%";
                }

                Color col = litCount >= 3 ? new Color(1f, 0.9f, 0.35f) : litCount > 0 ? new Color(1f, 0.95f, 0.75f) : new Color(0.65f, 0.6f, 0.75f);
                LabHud.SetBossStatus(t, col);
            }
        }

        // ═══════════════ Groggy ═══════════════

        private void BeginGroggy()
        {
            if (state == BossState.Groggy || state == BossState.Dead || state == BossState.Transition)
            {
                return;
            }

            if (brainRoutine != null)
            {
                StopCoroutine(brainRoutine); // 진행 중인 공격(중첩 코루틴 포함) 취소
            }

            LabCombat.ClearTransients(); // 예고/투사체 정리
            ClearMoveFlags();
            rb.velocity = Vector2.zero;
            brainRoutine = StartCoroutine(GroggyRoutine());
        }

        private IEnumerator GroggyRoutine()
        {
            state = BossState.Groggy;
            exposeLocked = true;
            groggyCount++;
            exposure = 1f;
            moving = false;
            lockFacing = false;
            invulnerable = false;
            faceCharge = 0f;
            bellyOpen = 0.35f;
            armStretchTarget = 1f;
            Vector2 c = Center;
            LabSfx.Play("shield_break", c, 0f, 1f);
            LabSfx.Play("boss_guard", c, 0.05f);
            LabSfx.Play("boss_roar", c, 0.1f, 0.5f);
            LabCameraRig.Shake(0.35f, 0.45f); // 중간~큼: 보상 순간이지만 화면을 오래 흔들지 않는다
            // 그림자가 산산이 흩어진다: 보라 파편 + 검은 연기가 바깥으로
            LabFx.Burst(c, new Color(0.55f, 0.25f, 1f, 0.95f), 22, 8f, 0.3f, 0.6f);
            LabFx.Burst(c, new Color(0.12f, 0.04f, 0.2f, 0.85f), 10, 3f, 0.6f, 0.8f);
            LabFx.Shockwave(c, new Color(0.7f, 0.45f, 1f, 0.8f), 0.6f, 4.5f, 0.35f);
            LabFx.Shockwave(c, new Color(1f, 0.95f, 0.6f, 0.9f), 1f, 6f, 0.45f);
            CamHint(null, -0.6f); // 몸통이 잘 보이게 살짝 줌인
            LabFx.LightPulse(c, new Color(1f, 0.9f, 0.6f), 9f, 2.5f, 0.7f);
            LabFx.Text(c + Vector2.up * 2.8f * bodyScale, "EXPOSED!", new Color(1f, 0.9f, 0.35f), 4f, 1.2f);
            LabHud.Toast("EXPOSED - SHOOT THE BODY!", new Color(1f, 0.9f, 0.35f), 2f);

            float dur = phase == 1 ? groggyTimeP1 : groggyTimeP2;
            float t = 0f;
            while (t < dur)
            {
                if (!LabDebugFlags.FreezeAI)
                {
                    t += Time.deltaTime;
                }

                groggyLeft = dur - t;
                shake = 0.015f + 0.015f * Mathf.Sin(t * 9f);
                if (phase == 1 && hp <= maxHp * phaseTwoAt + 0.01f)
                {
                    break; // 50% 도달 → 바로 전환
                }

                yield return null;
            }

            shake = 0f;
            bellyOpen = 0f;
            exposure = 0f;
            CamHint(null, 0f);
            state = BossState.Attack;
            if (phase == 1 && hp <= maxHp * phaseTwoAt + 0.01f)
            {
                yield return Transition(); // 전환 충격파가 등명기도 끈다
            }
            else
            {
                currentAttack = "blackout";
                yield return Blackout();
            }

            yield return Recover(0.6f);
            yield return Loop();
        }

        // ═══════════════ Blackout (그림자 파동) ═══════════════

        /// <summary>
        /// Groggy 종료 후(또는 Debug) : 다시 그림자를 뒤집어쓰고 거대 팔을 치켜들고 작은 팔을 활짝 펼친 뒤(1.6초 예고)
        /// 방 전체로 퍼지는 그림자 파동. 파동이 지나간 등명기는 꺼지고 방향이 틀어진다. 플레이어는 파동이 지나갈 때 대시로 피한다.
        /// </summary>
        private IEnumerator Blackout()
        {
            moving = false;
            lockFacing = true;
            exposure = 0f;
            exposeLocked = true;
            float windup = blackoutWindup;
            Color shadowCol = new Color(0.55f, 0.25f, 1f, 1f);
            CamHint(null, 0.8f); // 파동이 방 전체로 퍼지는 걸 보이게
            LabHud.Toast("SHADOW SURGE - DASH THROUGH THE WAVE", new Color(0.8f, 0.6f, 1f), 1.8f);
            LabSfx.Play("boss_inhale", transform.position, 0.05f);
            LabTelegraph tele = LabTelegraph.Circle(Center, 4f, windup, shadowCol);
            tele.Follow(transform);
            float t = 0f;
            float puff = 0f;
            bool planted = false;
            while (t < windup)
            {
                t += Time.deltaTime;
                float k = t / windup;
                shake = 0.02f + 0.06f * k;
                puff -= Time.deltaTime;
                Vector2 c0 = Center;
                if (phase == 1)
                {
                    // 1페이즈: 작은 팔을 활짝 펼치고 거대 팔을 치켜든다
                    spreadArms = Mathf.Clamp01(k * 1.5f);
                    armAngleSpeed = 220f;
                    armAngleTarget = -170f;
                    armStretchTarget = 1.15f;
                    if (puff <= 0f)
                    {
                        puff = 0.07f;
                        LabFx.Spawn(LabFxArt.SoftDisc, c0, new Color(0.12f, 0.03f, 0.2f, 0.55f), 2f + k * 7f, 0.25f);
                        LabFx.Burst(c0 + Random.insideUnitCircle * 3f, new Color(0.35f, 0.15f, 0.6f, 0.9f), 2, 2f, 0.2f, 0.3f);
                    }
                }
                else
                {
                    // 2페이즈: 다리로 바닥을 단단히 짚음 → 얼굴들이 어두워짐 → 배 입이 열림 → 그림자가 안으로 빨려 들어감 → 마지막에 거대 팔을 치켜듦
                    legPlant = Mathf.Clamp01(k / 0.25f);
                    leapCrouch = 0.4f * legPlant;
                    if (!planted && k > 0.2f)
                    {
                        planted = true;
                        for (int i = 0; i < legs.Length; i++)
                        {
                            LabFx.Burst(new Vector2(legs[i].position.x, transform.position.y + 0.1f), new Color(0.4f, 0.37f, 0.37f, 1f), 3, 2.5f, 0.25f, 0.35f);
                        }

                        LabSfx.Play("boss_slam", transform.position, 0.1f, 0.45f);
                        LabCameraRig.Shake(0.2f, 0.2f);
                    }

                    faceDim = k < 0.7f ? Mathf.Clamp01((k - 0.1f) / 0.3f) : 0f;
                    faceCharge = k >= 0.7f ? 1f : 0f;
                    bellyOpen = Mathf.Clamp01((k - 0.3f) / 0.35f) * 0.95f;
                    if (puff <= 0f)
                    {
                        puff = 0.16f;
                        // 그림자가 몸 안쪽으로 빨려 들어가는 고리 (바깥 → 안)
                        LabFx.Shockwave(c0, new Color(0.18f, 0.05f, 0.3f, 0.75f), 6.5f - k * 2f, 1f, 0.3f, 54);
                        Vector2 rp = c0 + Random.insideUnitCircle.normalized * Random.Range(4f, 6f);
                        LabFx.Spawn(LabFxArt.SoftDisc, rp, new Color(0.1f, 0.02f, 0.18f, 0.6f), 1.4f, 0.3f).endScale = 0.2f;
                    }

                    armAngleSpeed = k > 0.55f ? 260f : 120f;
                    armAngleTarget = k > 0.55f ? -170f : -40f;
                    armStretchTarget = k > 0.55f ? 1.15f : 1f;
                }

                yield return null;
            }

            faceDim = 0f;
            faceCharge = 0f;

            // 등명기마다 얼마나 틀어질지 미리 정한다: 켜진 것 중 일부만 크게, 나머지는 살짝 → 숙련되면 빨리 복구
            int big = groggyCount <= 1 ? blackoutBigTwistFirst : blackoutBigTwistLater;
            float[] twist = new float[LabSearchlight.All.Count];
            List<int> onIdx = new List<int>();
            for (int i = 0; i < twist.Length; i++)
            {
                if (LabSearchlight.All[i].IsOn)
                {
                    onIdx.Add(i);
                }
            }

            for (int i = 0; i < onIdx.Count; i++)
            {
                int j = Random.Range(i, onIdx.Count);
                int tmp = onIdx[i];
                onIdx[i] = onIdx[j];
                onIdx[j] = tmp;
                twist[onIdx[i]] = i < big ? Random.Range(35f, 55f) : Random.Range(6f, 12f);
            }

            // 휘두름 + 파동
            tele.Trigger();
            Vector2 c = Center;
            armAngleSpeed = 1600f;
            armAngleTarget = 35f;
            shake = 0.06f;
            LabSfx.Play("boss_roar", c, 0.05f);
            LabSfx.Play("boss_swipe", c, 0.05f);
            LabCameraRig.Shake(0.6f, 0.7f);
            // 파동은 가장 먼 등명기까지 닿는다 (보스가 Smash 로 한쪽에 치우쳐 있어도 전부 끈다)
            float maxR = 18f;
            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                maxR = Mathf.Max(maxR, Vector2.Distance(LabSearchlight.All[i].transform.position, c) + 0.5f);
            }

            const float speed = 13f;
            LabFx.Shockwave(c, new Color(0.55f, 0.25f, 1f, 0.9f), 0.5f, maxR, maxR / speed, 70);
            LabFx.Shockwave(c, new Color(0.15f, 0.05f, 0.25f, 0.8f), 0.3f, maxR * 0.9f, maxR / speed * 1.1f, 69);
            LabFx.Splat(transform.position, new Color(0.1f, 0.02f, 0.15f, 0.8f), 6f, 8f);
            float r = 0.5f;
            bool playerDone = false;
            while (r < maxR)
            {
                float prev = r;
                r += speed * Time.deltaTime;
                float d = Vector2.Distance(LabCombat.PlayerPos, c);
                if (!playerDone && d > prev - 0.6f && d <= r + 0.3f)
                {
                    playerDone = true;
                    if (LabCombat.PlayerTargetable)
                    {
                        if (LabCombat.DamagePlayer(blackoutDamage, c, 10f, "Shadow Wave"))
                        {
                            LabFlashlightPower.ForceOff(0.8f);
                        }
                        else if (LabCombat.PlayerAlive)
                        {
                            LabFx.Text(LabCombat.PlayerPos + Vector2.up * 1.6f, "DODGED", new Color(0.8f, 0.9f, 1f), 1.8f, 0.6f);
                        }
                    }
                }

                for (int i = 0; i < LabSearchlight.All.Count; i++)
                {
                    LabSearchlight s = LabSearchlight.All[i];
                    float ds = Vector2.Distance(s.transform.position, c);
                    if (ds > prev && ds <= r)
                    {
                        if (s.IsOn)
                        {
                            s.KnockOff(c, i < twist.Length ? twist[i] : 30f);
                        }
                        else
                        {
                            s.Flicker(); // 꺼져 있던 등명기는 방향 그대로
                        }
                    }
                }

                yield return null;
            }

            shake = 0f;
            spreadArms = 0f;
            legPlant = 0f;
            leapCrouch = 0f;
            bellyOpen = 0f;
            CamHint(null, 0f);
            exposeLocked = false;
            armAngleSpeed = 200f;
            armAngleTarget = -20f;
            armStretchTarget = 1f;
            yield return Hold(0.5f);
            lockFacing = false;
        }

        // ═══════════════ 등명기 타격 (Smash / Swat) ═══════════════

        /// <summary>나를 비추는 등명기 우선(가까운 순), 없으면 켜진 등명기 중 가까운 것.</summary>
        private LabSearchlight PickLightTarget()
        {
            LabSearchlight best = null;
            float bestScore = float.MaxValue;
            Vector2 p = transform.position;
            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight s = LabSearchlight.All[i];
                if (!s.IsOn)
                {
                    continue;
                }

                float d = Vector2.Distance(p, s.transform.position);
                float score = d - (s.HittingBoss ? 100f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = s;
                }
            }

            return best;
        }

        /// <summary>
        /// 1페이즈 Smash : 웅크린 채 등명기 쪽으로 몸을 끌고 가서(고정 범위 무시, 최대 2.4초) 거대 팔로 내려찍는다.
        /// 2페이즈 Swat  : 등명기로 빠르게 달려가 짧은 예고로 휘둘러 쳐낸다.
        /// 맞은 등명기는 꺼지고 방향이 틀어진다 (파괴는 아님).
        /// </summary>
        private IEnumerator LightAttack()
        {
            LabSearchlight target = PickLightTarget();
            if (target == null)
            {
                yield return phase == 1 ? Slam(null) : Swipe(null);
                yield break;
            }

            Vector2 lp = target.transform.position;
            CamHint(lp, 0.3f);
            LabFx.Text(lp + Vector2.up * 1.6f, "!", new Color(1f, 0.3f, 0.2f), 4f, 0.8f);
            LabTelegraph warn = LabTelegraph.Circle(lp, 1.3f, phase == 1 ? 2.2f : 1.2f, LabTelegraph.Danger);
            warn.Follow(target.transform);
            LabSfx.Play("boss_windup", transform.position, 0.1f);
            FaceToward(lp);
            lockFacing = true;
            float reach = phase == 1 ? slamReach + 1.5f : 3.4f;
            float speed = phase == 1 ? 2.6f : 7f;
            // 1페이즈는 웅크린 채 조금만 끌고 간다. 2페이즈는 방 반대편 등명기까지 달려간다
            float limit = phase == 1 ? 2.4f : Mathf.Clamp(Vector2.Distance(transform.position, lp) / speed + 0.3f, 0.8f, 3.2f);
            moveTarget = lp;
            moveTargetSpeed = speed;
            armAngleSpeed = 200f;
            armAngleTarget = phase == 1 ? -120f : -60f;
            float t = 0f;
            while (t < limit && Vector2.Distance(transform.position, lp) > reach - 0.5f)
            {
                t += Time.deltaTime;
                yield return null;
            }

            moveTarget = null;
            rb.velocity = Vector2.zero;
            warn.Cancel();
            if (phase == 1)
            {
                yield return Slam(lp, reach);
            }
            else
            {
                yield return Swipe(lp, 0.35f);
            }

            // 노린 등명기까지 팔이 닿았는데 판정 범위 가장자리라 빗나간 경우 보정 (벽에 붙은 등명기)
            if (target != null && target.IsOn && !target.IsRebooting && Vector2.Distance(transform.position, lp) <= reach + 2.5f)
            {
                target.KnockOff(transform.position, 45f);
            }
        }

        private void KnockLightsNear(Vector2 p, float radius, float twist)
        {
            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight s = LabSearchlight.All[i];
                if (Vector2.Distance(s.transform.position, p) <= radius && (s.IsOn || radius < 50f) && !s.IsRebooting)
                {
                    s.KnockOff(p, Random.Range(twist * 0.6f, twist * 1.2f));
                }
            }
        }

        private void KnockLightsInCone(Vector2 origin, Vector2 dir, float radius, float halfAngle, float twist)
        {
            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight s = LabSearchlight.All[i];
                Vector2 to = (Vector2)s.transform.position - origin;
                if (to.magnitude <= radius && Vector2.Angle(dir, to) <= halfAngle && !s.IsRebooting)
                {
                    s.KnockOff(origin, Random.Range(twist * 0.6f, twist * 1.2f));
                }
            }
        }

        // ═══════════════ Debug ═══════════════

        /// <summary>즉시 Groggy (깨어 있고 전환/사망 중이 아닐 때).</summary>
        public bool DebugForceGroggy()
        {
            if (state != BossState.Chase && state != BossState.Attack && state != BossState.Recover)
            {
                return false;
            }

            exposure = 1f;
            BeginGroggy();
            return true;
        }

        /// <summary>그림자 보호막 가득: 노출 0, Groggy 중이면 블랙아웃 없이 바로 전투로 복귀.</summary>
        public bool DebugShieldFull()
        {
            if (state == BossState.Dead || state == BossState.Dormant)
            {
                return false;
            }

            exposure = 0f;
            if (state == BossState.Groggy)
            {
                RestartLoop();
            }

            return true;
        }
    }
}
