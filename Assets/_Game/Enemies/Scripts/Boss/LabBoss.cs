using System;
using System.Collections;
using Unleash.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Enemies
{
    /// <summary>
    /// 보스 "M-0 : THE FACULTY" — 연구원 여럿이 하나로 융합된 괴물.
    /// 다리 여러 개, 거대한 주 팔 하나, 몸통에 박힌 얼굴들, 배의 큰 입, 작은 팔 군집.
    ///
    /// ■ 핵심 기믹 (LabBoss.Light.cs) : 그림자 보호막 + 등명기(Searchlight) 6대
    ///   - 평소에는 총알이 튕긴다. 손전등 하나로는 못 벗긴다 (약한 불편함/감속만).
    ///   - 등명기 3대 이상이 동시에 비추면 노출 게이지 상승 → 가득 차면 GROGGY (보호막 해제, 경직, 공격 중지 = 딜 타임)
    ///   - Groggy 가 끝나면 BLACKOUT(그림자 파동): 켜진 등명기 전부 OFF + 방향 틀어짐, 플레이어는 대시로 피한다
    ///   - 빛을 맞기 시작하면 등명기 타격(1페이즈 Smash / 2페이즈 Swat) 우선순위가 오른다
    /// ■ 1 페이즈 (웅크린 고정형, 제자리 근처만): Slam / Sweep / Stab / 얼굴 투사체 / 소환 / Smash
    ///   작은 팔은 무적이 아니라 연출: 빛을 맞거나 총알이 튕길 때 얼굴·몸통을 가리고, Groggy 때 힘없이 풀린다.
    /// ■ 전환 (HP 50%, 약 2.8초): 작은 팔이 다리로 재배치되며 기립, 경보, 마지막에 충격파 + 등명기 OFF
    /// ■ 2 페이즈 (일어선 이동형): 추격(빛 맞으면 감속) / Charge(가끔 2연속) / Leap Slam / 배 입 Scream / 투사체(방사형·점액) / 소환 / Swat
    /// ■ 후반 가속 (Rage): Groggy 횟수 + 남은 HP 에 따라 회복 시간 감소, 투사체 +1, 연속 돌진 확률 증가 (페이즈 3 없음)
    /// 플레이어가 죽으면 ResetBoss() 로 처음 상태로 돌아간다 (LabBossArena 가 호출).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public partial class LabBoss : MonoBehaviour, ILabBulletReceiver
    {
        public enum BossState { Dormant, Intro, Chase, Attack, Recover, Transition, Groggy, Dead }

        [Header("체력")]
        [SerializeField] private string displayName = "SUBJECT M-0  :  THE FACULTY";
        [SerializeField] private float maxHp = 700f;
        [SerializeField, Range(0.1f, 0.9f)] private float phaseTwoAt = 0.5f;

        [Header("이동")]
        [SerializeField] private float speedP1 = 1.15f;
        [SerializeField] private float speedP2 = 2.5f;
        [SerializeField] private Rect arenaBounds = new Rect(60f, 156f, 29f, 22f);

        [Header("피해")]
        [SerializeField] private float contactDamage = 12f;
        [SerializeField] private float swipeDamage = 18f;
        [SerializeField] private float slamDamage = 26f;
        [SerializeField] private float screamDamage = 22f;
        [SerializeField] private float lungeDamage = 22f;

        [Header("공격 범위")]
        [SerializeField] private float swipeRadius = 4.8f;
        [SerializeField] private float swipeAngle = 150f;
        [SerializeField] private float slamRadius = 2.2f;
        [SerializeField] private float slamReach = 7.5f;
        [SerializeField] private float screamRadius = 6f;
        [SerializeField] private LabAcidSettings spitAcid = LabAcidSettings.Default;

        [Header("1 페이즈 위치 고정")]
        [Tooltip("1페이즈에서 시작 위치로부터 벗어날 수 있는 거리 (웅크린 고정형)")]
        [SerializeField] private float p1Leash = 2.5f;

        [Header("리그")]
        [SerializeField] private Transform rig;
        [SerializeField] private Transform bigArm;
        [SerializeField] private Transform[] smallArms;
        [SerializeField] private Transform[] legs;
        [SerializeField] private SpriteRenderer belly;
        [SerializeField] private SpriteRenderer bellyGlow;
        [SerializeField] private Sprite[] bellyFrames;
        [SerializeField] private Sprite[] bellyGlowFrames;
        [SerializeField] private SpriteRenderer faceGlow;
        [SerializeField] private SpriteRenderer shadow;
        [SerializeField] private Transform faceMuzzle;
        [SerializeField] private Transform bellyMuzzle;
        [SerializeField] private Collider2D hurtbox;
        [SerializeField] private Light2D eyeLight;
        [SerializeField] private LabShadowShield shield;
        [SerializeField] private float armLength = 5f;
        [Tooltip("몸 크기 배율: 몸 중심 높이/접촉 반경/그림자 등 '몸에 붙은' 값에 곱한다 (공격 사거리는 위 필드로 따로).")]
        [SerializeField] private float bodyScale = 1f;

        public event Action<int> PhaseChanged;
        public event Action Defeated;

        private Rigidbody2D rb;
        private SpriteRenderer[] litRenderers;
        private Color[] baseColors;
        private Vector3 home;
        private float hp;
        private int phase = 1;
        private BossState state = BossState.Dormant;
        private bool invulnerable = true;
        private bool moving;
        private float moveSpeedMul = 1f;
        private float facing = 1f; // rig.localScale.x
        private bool lockFacing;

        // 포즈 (LateUpdate 에서 부드럽게 적용)
        private float armAngle = -20f;
        private float armAngleTarget = -20f;
        private float armAngleSpeed = 220f;
        private float armStretch = 1f;
        private float armStretchTarget = 1f;
        private float rise;          // 0 = 웅크림(1페이즈), 1 = 일어섬(2페이즈)
        private float smallArmLegBlend; // 0 = 팔, 1 = 다리
        private bool guarding;          // 작은 팔 가리기 자세 (연출만, 무적 아님)
        private float guardPoseUntil;
        private float bellyOpen;     // 0..1
        private float faceCharge;    // 0..1
        private float shake;
        private float hitFlash;
        private float gaitPhase;
        private float dormantCrouch = 1f;

        private Coroutine brainRoutine;
        private string lastAttack = "";
        private int repeatCount;
        private float nextScream;

        private Vector3[] legBase;
        private float[] legBaseAngle;
        private Vector3[] smallArmBase;
        private Vector3 hurtboxBase;
        private Vector3 rigBase;

        public BossState State { get { return state; } }
        public int Phase { get { return phase; } }
        public float HpRatio { get { return hp / maxHp; } }
        public bool IsDead { get { return state == BossState.Dead; } }
        public string DisplayName { get { return displayName; } }

        // ═══════════════ Debug (LabDebugMode 전용 진입점. 상태 머신과 같은 경로를 탄다) ═══════════════

        private string forcedAttack;

        /// <summary>Debug 패널용 공격 목록.</summary>
        public static readonly string[] AttackIdsP1 = { "slam", "sweep", "stab", "projectile", "summon", "smash", "blackout" };
        public static readonly string[] AttackIdsP2 = { "charge", "leap", "projectile", "summon", "scream", "swat", "blackout" };

        public LabShadowShield Shield { get { return shield; } }
        public float Hp { get { return hp; } }
        public float MaxHp { get { return maxHp; } }
        public bool IsInvulnerable { get { return invulnerable; } }
        public bool IsGuarding { get { return guarding; } }
        public string PendingAttack { get { return forcedAttack; } }
        public float SwipeRadius { get { return swipeRadius; } }
        public float SlamReach { get { return slamReach; } }
        public float SlamRadius { get { return slamRadius; } }
        public float ScreamRadius { get { return screamRadius; } }
        public float ContactRadius { get { return (1.9f + rise * 0.2f) * bodyScale; } }
        public Vector2 DebugCenter { get { return Center; } }
        public float BodyScale { get { return bodyScale; } }
        public Rect ArenaBounds { get { return arenaBounds; } }
        public string CurrentAttack { get { return currentAttack; } }

        /// <summary>HP 를 비율로 설정 (전환/사망은 원래 루프가 판단: 1페이즈에서 50% 이하면 다음 판단 때 전환).</summary>
        public void DebugSetHpRatio(float ratio)
        {
            if (state == BossState.Dead)
            {
                return;
            }

            hp = Mathf.Clamp(maxHp * ratio, 1f, maxHp);
        }

        public void DebugSetHp(float value)
        {
            if (state != BossState.Dead)
            {
                hp = Mathf.Clamp(value, 1f, maxHp);
            }
        }

        /// <summary>다음 공격을 지정한다 (현재 공격/회복이 끝나면 실행). 페이즈에 맞지 않는 공격은 거절.</summary>
        public bool DebugQueueAttack(string id)
        {
            if (state == BossState.Dead || state == BossState.Dormant)
            {
                return false;
            }

            id = Canonical(id);
            if (System.Array.IndexOf(phase == 1 ? AttackIdsP1 : AttackIdsP2, id) < 0)
            {
                return false;
            }

            if (id == "scream")
            {
                nextScream = 0f;
            }

            if (id == "summon")
            {
                nextSummon = 0f;
            }

            forcedAttack = id;
            return true;
        }

        /// <summary>예전 이름도 받아준다 (swipe → sweep, spit → projectile, lunge → charge).</summary>
        private static string Canonical(string id)
        {
            switch (id)
            {
                case "swipe": return "sweep";
                case "spit": return "projectile";
                case "lunge": return "charge";
                default: return id;
            }
        }

        /// <summary>1페이즈에서 바로 전환 연출을 시작한다 (HP 는 50% 로 맞춤). 진행 중인 공격은 취소.</summary>
        public bool DebugTriggerTransition()
        {
            if (phase != 1 || state == BossState.Dead || state == BossState.Dormant || state == BossState.Intro || state == BossState.Transition)
            {
                return false;
            }

            hp = Mathf.Min(hp, maxHp * phaseTwoAt);
            RestartLoop();
            return true;
        }

        /// <summary>전환 연출 없이 즉시 2페이즈 상태로 만든다 (깨어 있어야 함). 증원/경보는 PhaseChanged 로 똑같이 발생.</summary>
        public bool DebugJumpToPhase2()
        {
            if (state == BossState.Dead || state == BossState.Dormant || state == BossState.Intro)
            {
                return false;
            }

            if (phase == 2)
            {
                return true;
            }

            hp = Mathf.Min(hp, maxHp * phaseTwoAt);
            phase = 2;
            rise = 1f;
            smallArmLegBlend = 1f;
            bellyOpen = 0f;
            shake = 0f;
            guarding = false;
            dormantCrouch = 0f;
            invulnerable = false;
            nextScream = Time.time + 2.5f;
            if (eyeLight != null)
            {
                eyeLight.color = new Color(1f, 0.25f, 0.15f);
            }

            if (PhaseChanged != null)
            {
                PhaseChanged(2);
            }

            RestartLoop();
            return true;
        }

        public void DebugKill()
        {
            if (state == BossState.Dead || state == BossState.Dormant)
            {
                return;
            }

            hp = 0f;
            StartCoroutine(Die());
        }

        /// <summary>진행 중인 공격 코루틴을 끊고 전투 루프를 다시 시작한다 (예고/투사체 정리 포함).</summary>
        private void RestartLoop()
        {
            if (brainRoutine != null)
            {
                StopCoroutine(brainRoutine);
            }

            LabCombat.ClearTransients();
            rb.velocity = Vector2.zero;
            moving = false;
            lockFacing = false;
            armAngleTarget = -20f;
            armStretchTarget = 1f;
            armAngleSpeed = 220f;
            faceCharge = 0f;
            bellyOpen = 0f;
            invulnerable = false;
            ClearMoveFlags();
            state = BossState.Chase;
            brainRoutine = StartCoroutine(Loop());
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            home = transform.position;
            hp = maxHp;
            litRenderers = rig != null ? rig.GetComponentsInChildren<SpriteRenderer>(true) : new SpriteRenderer[0];
            baseColors = new Color[litRenderers.Length];
            for (int i = 0; i < litRenderers.Length; i++)
            {
                baseColors[i] = litRenderers[i].color;
            }

            legBase = new Vector3[legs.Length];
            legBaseAngle = new float[legs.Length];
            for (int i = 0; i < legs.Length; i++)
            {
                legBase[i] = legs[i].localPosition;
                legBaseAngle[i] = legs[i].localEulerAngles.z > 180f ? legs[i].localEulerAngles.z - 360f : legs[i].localEulerAngles.z;
            }

            smallArmBase = new Vector3[smallArms.Length];
            for (int i = 0; i < smallArms.Length; i++)
            {
                smallArmBase[i] = smallArms[i].localPosition;
            }

            if (hurtbox != null)
            {
                hurtboxBase = hurtbox.transform.localPosition;
            }

            rigBase = rig.localPosition;
        }

        // ═══════════════ 외부 제어 (LabBossArena) ═══════════════

        public void Awaken()
        {
            if (state != BossState.Dormant)
            {
                return;
            }

            StopAllCoroutines();
            brainRoutine = StartCoroutine(Brain());
        }

        public void ResetBoss()
        {
            StopAllCoroutines();
            hp = maxHp;
            phase = 1;
            state = BossState.Dormant;
            invulnerable = true;
            moving = false;
            guarding = false;
            guardPoseUntil = 0f;
            ResetLightState();
            ClearMoveFlags();
            groggyCount = 0;
            nextSummon = 0f;
            rise = 0f;
            smallArmLegBlend = 0f;
            bellyOpen = 0f;
            faceCharge = 0f;
            armAngleTarget = -20f;
            armStretchTarget = 1f;
            dormantCrouch = 1f;
            lockFacing = false;
            rb.isKinematic = false;
            rb.velocity = Vector2.zero;
            transform.position = home;
            rb.position = home;
            foreach (Collider2D c in GetComponentsInChildren<Collider2D>(true))
            {
                c.enabled = true;
            }

            if (shield != null)
            {
                shield.enabled = true;
                shield.ResetFull();
            }

            for (int i = 0; i < litRenderers.Length; i++)
            {
                litRenderers[i].color = baseColors[i];
            }

            rig.localScale = new Vector3(1f, 1f, 1f);
            if (eyeLight != null)
            {
                eyeLight.enabled = true; // 사망 연출에서 꺼진 것 복구
                eyeLight.color = new Color(0.5f, 1f, 0.4f);
            }

            if (faceGlow != null)
            {
                faceGlow.enabled = true;
            }
        }

        // ═══════════════ 두뇌 ═══════════════

        private IEnumerator Brain()
        {
            // 등장: 웅크린 채 깨어남 → 포효
            state = BossState.Intro;
            float t = 0f;
            LabSfx.Play("boss_roar", transform.position, 0f);
            while (t < 2.2f)
            {
                t += Time.deltaTime;
                dormantCrouch = Mathf.Clamp01(1f - t / 1.2f);
                bellyOpen = t > 0.8f ? Mathf.Clamp01((t - 0.8f) / 0.3f) * (t < 1.9f ? 1f : Mathf.Clamp01((2.2f - t) / 0.3f)) : 0f;
                shake = bellyOpen * 0.06f;
                if (t > 0.8f && t - Time.deltaTime <= 0.8f)
                {
                    LabCameraRig.Shake(0.35f, 1.1f);
                    LabFx.Shockwave(BellyPos, new Color(1f, 0.4f, 0.2f, 0.6f), 1f, 7f, 0.6f);
                }

                yield return null;
            }

            dormantCrouch = 0f;
            invulnerable = false;
            yield return Loop();
        }

        /// <summary>전투 루프: (50% 이하면 전환) → 공격 선택 → 공격 → 회복 반복.</summary>
        private IEnumerator Loop()
        {
            while (state != BossState.Dead)
            {
                if (phase == 1 && hp <= maxHp * phaseTwoAt)
                {
                    yield return Transition();
                }

                if (!LabCombat.PlayerTargetable || LabDebugFlags.FreezeAI)
                {
                    moving = false;
                    if (state != BossState.Transition)
                    {
                        state = BossState.Chase;
                    }

                    yield return null;
                    continue;
                }

                string next = Choose();
                state = BossState.Attack;
                yield return RunAttack(next);
                if (state == BossState.Dead)
                {
                    yield break;
                }

                float rest = phase == 1 ? UnityEngine.Random.Range(0.9f, 1.4f) : UnityEngine.Random.Range(0.45f, 0.8f);
                CamHint(null, 0f);
                yield return Recover(rest * (1f - Rage * 0.5f) * cooldownMul);
            }
        }

        /// <summary>
        /// 거리/상황 기반 공격 선택 (완전 랜덤 아님).
        ///  1페이즈  가까움: Slam·Sweep / 중거리: Stab·Projectile / 멂: Projectile·Summon
        ///  2페이즈  멂: Charge·Projectile / 중거리: Leap·Projectile / 가까움: Scream·Sweep(짧은 압박)
        ///  등명기가 나를 비추면 Smash(1)/Swat(2) 가중치가 비추는 대수만큼 오른다. 같은 공격 3연속 금지.
        /// </summary>
        private string Choose()
        {
            if (!string.IsNullOrEmpty(forcedAttack))
            {
                string f = forcedAttack;
                forcedAttack = null;
                lastAttack = f;
                repeatCount = 0;
                return f;
            }

            float d = Vector2.Distance(Center, LabCombat.PlayerPos);
            bool summonOk = CanSummon();
            float lightW = PickLightTarget() != null ? 0.12f + 0.45f * litCount : 0f;
            string pick;
            if (phase == 1)
            {
                if (d < swipeRadius - 0.3f)
                {
                    pick = Weighted("slam", 0.45f, "sweep", 0.45f, "stab", 0.1f, "smash", lightW);
                }
                else if (d < 9f)
                {
                    pick = Weighted("stab", 0.45f, "projectile", 0.4f, "slam", 0.15f, "smash", lightW, "summon", summonOk ? 0.08f : 0f);
                }
                else
                {
                    pick = Weighted("projectile", 0.6f, "summon", summonOk ? 0.35f : 0f, "stab", 0.1f, "smash", lightW);
                }
            }
            else
            {
                bool screamReady = Time.time >= nextScream;
                if (d < swipeRadius - 0.3f)
                {
                    pick = Weighted("scream", screamReady ? 0.5f : 0f, "sweep", 0.35f, "leap", 0.15f, "swat", lightW);
                }
                else if (d < 9f)
                {
                    pick = Weighted("leap", 0.4f, "projectile", 0.3f, "charge", 0.2f, "swat", lightW, "summon", summonOk ? 0.08f : 0f, "scream", screamReady ? 0.08f : 0f);
                }
                else
                {
                    pick = Weighted("charge", 0.5f, "projectile", 0.35f, "summon", summonOk ? 0.2f : 0f, "swat", lightW);
                }
            }

            // 같은 공격 3연속 금지
            if (pick == lastAttack)
            {
                repeatCount++;
                if (repeatCount >= 2)
                {
                    pick = phase == 1 ? (pick == "projectile" ? "slam" : "projectile") : (pick == "charge" ? "projectile" : "charge");
                    repeatCount = 0;
                }
            }
            else
            {
                repeatCount = 0;
            }

            lastAttack = pick;
            return pick;
        }

        private static string Weighted(params object[] pairs)
        {
            float total = 0f;
            for (int i = 1; i < pairs.Length; i += 2)
            {
                total += (float)pairs[i];
            }

            float r = UnityEngine.Random.value * total;
            for (int i = 0; i < pairs.Length; i += 2)
            {
                r -= (float)pairs[i + 1];
                if (r <= 0f)
                {
                    return (string)pairs[i];
                }
            }

            return (string)pairs[0];
        }

        private IEnumerator RunAttack(string name)
        {
            currentAttack = name;
            CamHint(null, 0f);
            switch (name)
            {
                case "sweep": return Swipe(null);
                case "slam": return Slam(null);
                case "stab": return Stab();
                case "projectile": return FaceProjectiles();
                case "summon": return Summon();
                case "smash":
                case "swat": return LightAttack();
                case "blackout": return Blackout();
                case "scream": return Scream();
                case "charge": return Charge();
                case "leap": return Leap();
                default: return Walk(1.6f);
            }
        }

        private IEnumerator Recover(float duration)
        {
            state = BossState.Recover;
            moving = true;
            moveSpeedMul = 1f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                yield return null;
            }

            moving = false;
        }

        private IEnumerator Walk(float duration)
        {
            state = BossState.Chase;
            moving = true;
            moveSpeedMul = 1.25f;
            yield return new WaitForSeconds(duration);
            moving = false;
        }

        // ── 거대 팔 휘두르기 (Sweep) : 넓은 부채꼴. 경로의 등명기도 밀려 돈다 ──
        private IEnumerator Swipe(Vector2? aimAt, float windupOverride = -1f)
        {
            moving = false;
            float windup = windupOverride > 0f ? windupOverride : (phase == 1 ? 0.8f : 0.55f);
            Vector2 aimPoint = aimAt.HasValue ? aimAt.Value : LabCombat.PlayerPos;
            FaceToward(aimPoint);
            lockFacing = true;
            Vector2 origin = Center + Vector2.down * 0.8f * bodyScale;
            Vector2 dir = (aimPoint - origin).normalized;
            LabTelegraph tele = LabTelegraph.Cone(origin, dir, swipeRadius, swipeAngle, windup, LabTelegraph.Danger);
            armAngleSpeed = 260f;
            armAngleTarget = -150f;
            LabSfx.Play("boss_windup", transform.position, 0.1f);
            yield return Hold(windup);

            tele.Trigger();
            armAngleSpeed = 1400f;
            armAngleTarget = 20f;
            LabSfx.Play("boss_swipe", transform.position, 0.08f);
            LabFx.SlashArc(origin + dir * swipeRadius * 0.46f, dir, new Color(1f, 0.8f, 0.7f, 0.9f), swipeRadius * 0.94f);
            LabCameraRig.Shake(0.25f, 0.3f);
            Vector2 to = LabCombat.PlayerPos - origin;
            if (to.magnitude <= swipeRadius + 0.2f && Vector2.Angle(dir, to) <= swipeAngle * 0.5f + 6f)
            {
                LabCombat.DamagePlayer(swipeDamage, origin, 9f, "Boss Sweep");
            }

            KnockLightsInCone(origin, dir, swipeRadius + 0.6f, swipeAngle * 0.5f + 8f, 55f);

            yield return Hold(0.35f);
            armAngleSpeed = 200f;
            armAngleTarget = -20f;
            lockFacing = false;
        }

        // ── 거대 팔 내려찍기 (Slam) : 원 예고 → 팔을 높이 듦 → 거의 끝까지 살짝 추적 → 위치 고정 → 강타 + 충격파 → 팔이 박힘 ──
        private IEnumerator Slam(Vector2? fixedTarget, float reachOverride = -1f)
        {
            moving = false;
            float windup = phase == 1 ? 1.05f : 0.85f;
            // 등명기를 노릴 때는 이동 범위 밖(벽 쪽) 등명기에도 팔이 닿게 아레나 제한을 두지 않는다
            Vector2 target = fixedTarget.HasValue ? ClampReach(fixedTarget.Value, reachOverride, false) : ClampReach(LabCombat.PlayerPos);
            FaceToward(target);
            lockFacing = true;
            CamHint(target, 0f);
            LabTelegraph tele = LabTelegraph.Circle(target, slamRadius, windup, LabTelegraph.Danger);
            armAngleSpeed = 220f;
            armAngleTarget = -175f;
            armStretchTarget = 1.1f;
            LabSfx.Play("boss_windup", transform.position, 0.1f);

            float t = 0f;
            // 예고 끝 0.3초 전까지 느리게 따라오다가 고정 (등명기를 노릴 때는 처음부터 고정)
            float trackTime = fixedTarget.HasValue ? 0f : windup - 0.3f;
            float trackSpeed = phase == 1 ? 2.6f : 4f;
            while (t < windup)
            {
                t += Time.deltaTime;
                if (t < trackTime)
                {
                    target = ClampReach(Vector2.MoveTowards(target, LabCombat.PlayerPos, trackSpeed * Time.deltaTime));
                    tele.MoveTo(target);
                }

                if (state == BossState.Dead)
                {
                    tele.Cancel();
                    yield break;
                }

                yield return null;
            }

            // 팔을 목표 방향으로 쭉 뻗어 내려친다
            Vector2 shoulder = bigArm.position;
            Vector2 d = target - shoulder;
            float localX = d.x * facing;
            armAngleSpeed = 2000f;
            armAngleTarget = Mathf.Atan2(localX, -d.y) * Mathf.Rad2Deg;
            armStretchTarget = Mathf.Clamp(d.magnitude / armLength, 0.7f, 1.6f);
            yield return Hold(0.06f);

            tele.Trigger();
            LabSfx.Play("boss_slam", target, 0.05f);
            LabCameraRig.Shake(0.55f, 0.5f);
            LabHitStop.Trigger(0.06f);
            LabFx.Shockwave(target, new Color(1f, 0.85f, 0.7f, 0.85f), 0.4f, slamRadius * 1.5f, 0.35f);
            LabFx.Shockwave(target, new Color(0.7f, 0.65f, 0.6f, 0.5f), slamRadius, slamRadius * 2.4f, 0.5f);
            LabFx.Burst(target, new Color(0.45f, 0.4f, 0.4f, 1f), 14, 7f, 0.3f, 0.5f);
            LabFx.Burst(target, new Color(0.25f, 0.22f, 0.22f, 1f), 8, 3f, 0.45f, 0.8f);
            LabFx.Splat(target, new Color(0.12f, 0.1f, 0.1f, 0.7f), slamRadius * 1.6f, 10f);
            float pd = Vector2.Distance(LabCombat.PlayerPos, target);
            if (pd <= slamRadius + 0.15f)
            {
                LabCombat.DamagePlayer(slamDamage, target, 8f, "Boss Slam");
            }
            else if (pd <= slamRadius * 2.2f)
            {
                LabCombat.DamagePlayer(slamDamage * 0.3f, target, 7f, "Slam Shockwave");
            }

            KnockLightsNear(target, slamRadius + 1.2f, 40f);
            if (phase == 2)
            {
                LabAcidPool.Spawn(target, 1.6f, 3.5f, 9f, 0.7f);
            }

            yield return Hold(phase == 1 ? 0.7f : 0.4f); // 팔이 박힌 채 잠깐 (반격 기회)
            armAngleSpeed = 160f;
            armAngleTarget = -20f;
            armStretchTarget = 1f;
            lockFacing = false;
        }

        // ── 배 입 비명 (2 페이즈) ──
        private IEnumerator Scream()
        {
            moving = false;
            nextScream = Time.time + 8f;
            float windup = 1.45f;
            Vector2 c = BellyPos;
            CamHint(null, 0.5f);
            LabTelegraph tele = LabTelegraph.Circle(c, screamRadius, windup, LabTelegraph.Scream);
            tele.Follow(bellyMuzzle != null ? bellyMuzzle : transform);
            LabSfx.Play("boss_inhale", c, 0.05f);
            float t = 0f;
            while (t < windup)
            {
                t += Time.deltaTime;
                bellyOpen = Mathf.Clamp01(t / windup) * 0.75f;
                faceCharge = t / windup * 0.6f;
                shake = 0.02f + 0.06f * (t / windup);
                yield return null;
            }

            tele.Trigger();
            bellyOpen = 1f;
            c = BellyPos;
            LabSfx.Play("boss_scream", c, 0f);
            LabCameraRig.Shake(0.65f, 0.9f);
            LabHud.DamagePulse(0.45f);
            faceCharge = 0f;
            LabFlashlightPower.ForceOff(1.2f);
            for (int i = 0; i < 3; i++)
            {
                LabFx.Shockwave(c, new Color(1f, 0.6f, 0.25f, 0.75f - i * 0.2f), 0.8f, screamRadius * (1f + i * 0.25f), 0.45f + i * 0.12f);
            }

            LabFx.LightPulse(c, new Color(1f, 0.45f, 0.2f), screamRadius * 1.5f, 2f, 0.5f);
            if (Vector2.Distance(LabCombat.PlayerPos, c) <= screamRadius)
            {
                LabCombat.DamagePlayer(screamDamage, c, 13f, "Boss Scream");
            }

            float hold = 0.7f;
            while (hold > 0f)
            {
                hold -= Time.deltaTime;
                shake = 0.08f;
                yield return null;
            }

            shake = 0f;
            float close = 0f;
            while (close < 0.3f)
            {
                close += Time.deltaTime;
                bellyOpen = 1f - close / 0.3f;
                yield return null;
            }

            bellyOpen = 0f;
        }

        // ── 돌진 (Charge, 2 페이즈) : 직선 예고 → 고속 돌진 → 끝나면 경직. 후반에는 가끔 재조준해서 2연속 ──
        private IEnumerator Charge()
        {
            bool combo = UnityEngine.Random.value < 0.12f + Rage * 0.6f || forceCombo;
            forceCombo = false;
            yield return Lunge(0.7f, false);
            if (combo && state != BossState.Dead && LabCombat.PlayerTargetable)
            {
                LabFx.Text(Center + Vector2.up * 2.6f * bodyScale, "!!", new Color(1f, 0.4f, 0.3f), 3f, 0.5f);
                yield return Lunge(0.45f, true);
            }

            // 돌진 후 경직 (반격/등명기 재정비 기회)
            yield return Hold(0.9f);
            lockFacing = false;
        }

        private IEnumerator Lunge(float windup, bool second)
        {
            moving = false;
            FacePlayer();
            lockFacing = true;
            Vector2 start = transform.position;
            Vector2 to = LabCombat.PlayerPos - start;
            Vector2 dir = to.sqrMagnitude > 0.01f ? to.normalized : Vector2.down;
            float length = Mathf.Clamp(to.magnitude + 2f, 4f, 11f);
            Vector2 end = ClampArena(start + dir * length);
            length = Vector2.Distance(start, end);
            LabTelegraph tele = LabTelegraph.Line(start, dir, length, 3f, windup, LabTelegraph.Danger);
            CamHint(start + dir * length, 0.7f); // 돌진 경로 전체가 보이게
            armAngleSpeed = 300f;
            armAngleTarget = -100f;
            LabSfx.Play("boss_windup", transform.position, 0.1f, second ? 1.2f : 1f);
            yield return Hold(windup);
            tele.Trigger();

            LabSfx.Play("boss_lunge", transform.position, 0.05f);
            float speed = 16f;
            float t = 0f;
            bool hit = false;
            selfDriven = true;
            while (t < length / speed + 0.05f)
            {
                t += Time.fixedDeltaTime;
                rb.velocity = dir * speed;
                Vector2 body = (Vector2)transform.position + Vector2.up * 0.8f * bodyScale;
                if (!hit && Vector2.Distance(LabCombat.PlayerPos, body) < 2.3f * bodyScale + 0.4f)
                {
                    hit = LabCombat.DamagePlayer(lungeDamage, transform.position, 12f, "Boss Charge");
                }

                KnockLightsNear(body, 2.4f, 35f);
                yield return new WaitForFixedUpdate();
            }

            selfDriven = false;
            rb.velocity = Vector2.zero;
            LabCameraRig.Shake(0.35f, 0.3f);
            LabFx.Burst(transform.position, new Color(0.4f, 0.38f, 0.38f, 1f), 8, 5f, 0.3f, 0.4f);
            armAngleSpeed = 200f;
            armAngleTarget = -20f;
        }

        // ── 페이즈 전환 (약 2.8초) : 작은 팔이 바닥을 짚고 다리로 재배치 → 기립 → 얼굴/배 입 활성 → 충격파 + 등명기 OFF ──
        private IEnumerator Transition()
        {
            state = BossState.Transition;
            invulnerable = true;
            moving = false;
            guarding = false;
            lockFacing = false;
            ClearMoveFlags();
            exposure = 0f;
            armAngleTarget = -20f;
            armStretchTarget = 1f;
            LabSfx.Play("boss_roar", transform.position, 0f);
            LabCameraRig.Shake(0.3f, 0.6f); // 시작 진동은 짧게 (계속 흔들면 기립 동작이 안 읽힌다)
            camBossFocus = true;             // 카메라가 잠깐 보스 쪽으로
            CamHint(null, 0.2f);
            LabHud.Banner("IT'S GETTING UP", "THE SMALL ARMS ARE BECOMING LEGS", new Color(1f, 0.35f, 0.2f), 2.8f);
            bool planted = false, stood = false;
            if (PhaseChanged != null)
            {
                PhaseChanged(2); // 경보등은 전환 시작과 함께 켠다
            }

            float t = 0f;
            const float dur = 2.8f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / (dur - 0.6f)));
                // 앞부분: 작은 팔이 먼저 바닥을 짚음 → 그다음 몸이 일어선다
                smallArmLegBlend = Mathf.Clamp01(k * 1.4f);
                rise = Mathf.Clamp01((k - 0.2f) / 0.8f);
                shake = 0.07f * (1f - k * 0.4f);
                bellyOpen = Mathf.Clamp01((t - 1.6f) / 0.8f);
                faceCharge = Mathf.Clamp01(t / dur);
                armAngleTarget = -20f - 60f * Mathf.Sin(k * Mathf.PI);
                if (!planted && smallArmLegBlend >= 0.75f)
                {
                    // 작은 팔 4개가 바닥을 "쾅" 짚는 순간 → 팔이 다리가 됐다는 걸 보여준다
                    planted = true;
                    for (int i = 0; i < smallArms.Length; i++)
                    {
                        Vector2 foot = new Vector2(smallArms[i].position.x, transform.position.y + 0.15f);
                        LabFx.Burst(foot, new Color(0.42f, 0.38f, 0.38f, 1f), 5, 3f, 0.3f, 0.45f);
                        LabFx.Shockwave(foot, new Color(0.8f, 0.75f, 0.7f, 0.6f), 0.2f, 1.1f, 0.3f);
                    }

                    LabSfx.Play("boss_slam", transform.position, 0.05f, 0.6f);
                    LabCameraRig.Shake(0.3f, 0.3f);
                }

                if (!stood && rise >= 0.95f)
                {
                    stood = true;
                    LabFx.LightPulse(Center, new Color(1f, 0.25f, 0.15f), 7f, 2f, 0.8f); // 붉게 깨어난 얼굴들
                    LabSfx.Play("boss_roar", transform.position, 0.05f, 0.7f);
                }

                if (UnityEngine.Random.value < Time.deltaTime * 10f)
                {
                    LabFx.Burst(Center + UnityEngine.Random.insideUnitCircle * 2f, new Color(0.5f, 0.03f, 0.06f, 1f), 3, 3f, 0.25f, 0.4f);
                }

                yield return null;
            }

            // 마지막 포효 충격파: 피할 수 있는 피해 + 넉백, 등명기 전부 OFF
            Vector2 c = Center;
            LabSfx.Play("boss_scream", c, 0f, 0.8f);
            LabCameraRig.Shake(0.7f, 0.7f);
            LabFx.Shockwave(c, new Color(1f, 0.4f, 0.2f, 0.8f), 1f, 7f, 0.5f);
            LabFx.Shockwave(c, new Color(1f, 0.6f, 0.3f, 0.5f), 2f, 9f, 0.7f);
            if (Vector2.Distance(LabCombat.PlayerPos, c) <= 6f)
            {
                LabCombat.DamagePlayer(12f, c, 14f, "Transition Roar");
            }

            KnockLightsNear(c, 99f, 30f);
            camBossFocus = false;
            CamHint(null, 0f);
            shake = 0f;
            bellyOpen = 0f;
            faceCharge = 0f;
            armAngleTarget = -20f;
            phase = 2;
            rise = 1f;
            smallArmLegBlend = 1f;
            if (eyeLight != null)
            {
                eyeLight.color = new Color(1f, 0.25f, 0.15f);
            }

            invulnerable = false;
            nextScream = Time.time + 2.5f;
            state = BossState.Chase;
        }

        private IEnumerator Hold(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                yield return null;
            }
        }

        // ═══════════════ 피격 ═══════════════

        public void OnBulletHit(Bullet bullet, Vector2 point, Collider2D hitCollider)
        {
            if (state == BossState.Dead || state == BossState.Dormant)
            {
                return;
            }

            if (invulnerable)
            {
                LabDamageLog.Record("Boss", "Bullet", bullet.GetDamage(), "INVULN");
                LabFx.Spark(point, new Color(0.9f, 0.9f, 1f), 0.9f);
                LabSfx.Play("deflect", point, 0.15f, 0.6f);
                return;
            }

            if (shield != null && shield.IsUp)
            {
                // 그림자가 튕겨낸다. 1페이즈에서는 작은 팔이 쳐내는 시늉 (연출만)
                LabDamageLog.Record("Boss", "Bullet", bullet.GetDamage(), "SHADOW");
                LabFx.Spark(point, new Color(0.75f, 0.55f, 1f), 0.9f);
                LabSfx.Play("deflect", point, 0.15f, 0.6f);
                guardPoseUntil = Time.time + 0.45f;
                return;
            }

            float dmg = bullet.GetDamage() * (state == BossState.Groggy ? groggyDamageMul : 1f);
            LabDamageLog.Record("Boss", "Bullet", dmg, state == BossState.Groggy ? "EXPOSED" : null);
            float floor = phase == 1 ? maxHp * phaseTwoAt : 0f; // 1페이즈에서는 50% 아래로 내려가지 않는다 (전환이 먼저)
            hp = Mathf.Max(floor, hp - dmg);
            hitFlash = 1f;
            LabFx.Burst(point, new Color(0.55f, 0.05f, 0.08f, 1f), 3, 3f, 0.2f, 0.35f);
            LabSfx.Play("enemy_hit", point, 0.15f, 0.6f);
            if (state == BossState.Groggy)
            {
                // 노출 중 명중: 평소보다 확실한 타격감 (흔들림은 작게)
                LabFx.Burst(point, new Color(1f, 0.85f, 0.5f, 1f), 6, 5f, 0.18f, 0.3f);
                LabFx.Spark(point, new Color(1f, 0.95f, 0.7f), 1.2f);
                LabFx.Text(point + Vector2.up * 0.6f + UnityEngine.Random.insideUnitCircle * 0.3f, dmg.ToString("0.#"), new Color(1f, 0.9f, 0.4f), 1.6f, 0.45f);
                LabSfx.Play("enemy_hit", point, 0.1f, 0.9f);
                LabCameraRig.Shake(0.05f, 0.08f);
            }

            if (hp <= 0f)
            {
                StartCoroutine(Die());
            }
        }

        private IEnumerator Die()
        {
            if (state == BossState.Dead)
            {
                yield break;
            }

            if (brainRoutine != null)
            {
                StopCoroutine(brainRoutine); // 진행 중인 공격(중첩 코루틴 포함)도 같이 멈춘다
                brainRoutine = null;
            }

            LabCombat.ClearTransients(); // 남은 예고/산성 정리
            state = BossState.Dead;
            invulnerable = true;
            moving = false;
            rb.velocity = Vector2.zero;
            rb.isKinematic = true;
            if (hurtbox != null)
            {
                hurtbox.enabled = false;
            }

            if (shield != null)
            {
                shield.Shutdown();
            }

            LabSfx.Play("boss_die", transform.position, 0f);
            LabCameraRig.Shake(0.6f, 2.5f);
            LabHitStop.Trigger(0.12f);
            LabHud.SetBossStatus("", Color.white);
            ResetLightState();
            float t = 0f;
            while (t < 2.4f)
            {
                t += Time.deltaTime;
                shake = 0.1f;
                armAngleSpeed = 600f;
                armAngleTarget = Mathf.Sin(t * 13f) * 70f - 40f;
                bellyOpen = 0.5f + 0.5f * Mathf.Sin(t * 9f);
                faceCharge = Mathf.Repeat(t * 5f, 1f) < 0.5f ? 1f : 0f;
                if (UnityEngine.Random.value < Time.deltaTime * 12f)
                {
                    Vector2 p = Center + UnityEngine.Random.insideUnitCircle * 2.4f * bodyScale;
                    LabFx.Burst(p, new Color(0.5f, 0.03f, 0.06f, 1f), 6, 5f, 0.32f, 0.5f);
                    LabFx.Burst(p, LabAcidProjectile.AcidColor, 3, 4f, 0.25f, 0.4f);
                }

                yield return null;
            }

            // 무너짐
            shake = 0f;
            faceCharge = 0f;
            LabFx.Splat(transform.position, new Color(0.3f, 0.02f, 0.05f, 0.9f), 7f * bodyScale, 120f);
            LabFx.Shockwave(Center, new Color(1f, 0.5f, 0.4f, 0.8f), 1f, 9f, 0.7f);
            LabCameraRig.Shake(0.7f, 0.6f);
            t = 0f;
            while (t < 1.2f)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / 1.2f);
                rise = Mathf.Lerp(rise, -0.6f, k);
                bellyOpen = Mathf.Lerp(bellyOpen, 0.3f, k);
                armAngleTarget = 60f;
                for (int i = 0; i < litRenderers.Length; i++)
                {
                    litRenderers[i].color = Color.Lerp(baseColors[i], new Color(0.35f, 0.3f, 0.32f), k);
                }

                yield return null;
            }

            if (eyeLight != null)
            {
                eyeLight.enabled = false;
            }

            if (faceGlow != null)
            {
                faceGlow.enabled = false;
            }

            if (Defeated != null)
            {
                Defeated();
            }
        }

        // ═══════════════ 매 프레임 ═══════════════

        private Vector2 Center { get { return (Vector2)transform.position + Vector2.up * (2.4f + rise * 1.0f) * bodyScale; } }

        private Vector2 BellyPos { get { return bellyMuzzle != null ? (Vector2)bellyMuzzle.position : Center + Vector2.down * 0.8f; } }

        private Vector2 ClampArena(Vector2 p)
        {
            return new Vector2(Mathf.Clamp(p.x, arenaBounds.xMin + 0.8f, arenaBounds.xMax - 0.8f), Mathf.Clamp(p.y, arenaBounds.yMin + 0.8f, arenaBounds.yMax - 0.8f));
        }

        private Vector2 ClampReach(Vector2 p, float reach = -1f, bool arena = true)
        {
            Vector2 c = transform.position;
            Vector2 d = Vector2.ClampMagnitude(p - c, reach > 0f ? reach : slamReach);
            return arena ? ClampArena(c + d) : c + d;
        }

        private void FaceToward(Vector2 p)
        {
            float dx = p.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.6f)
            {
                facing = dx < 0f ? 1f : -1f;
            }
        }

        private void FacePlayer()
        {
            if (LabCombat.Player == null)
            {
                return;
            }

            float dx = LabCombat.PlayerPos.x - transform.position.x;
            if (Mathf.Abs(dx) > 0.6f)
            {
                facing = dx < 0f ? 1f : -1f; // 거대 팔(리그의 -x 쪽)이 플레이어 쪽을 향하게
            }
        }

        private void Update()
        {
            if (state == BossState.Dead || state == BossState.Dormant)
            {
                if (state == BossState.Dormant)
                {
                    LabHudSync();
                }

                return;
            }

            UpdateLight();
            guarding = phase == 1 && state != BossState.Groggy && state != BossState.Transition && (litCount > 0 || Time.time < guardPoseUntil);

            if (!lockFacing && state != BossState.Groggy)
            {
                FacePlayer();
            }

            // 몸 접촉 피해
            if (state != BossState.Intro && state != BossState.Transition && state != BossState.Groggy && !airborne && LabCombat.PlayerTargetable && !LabDebugFlags.FreezeAI)
            {
                float r = ContactRadius;
                if (Vector2.Distance(LabCombat.PlayerPos, (Vector2)transform.position + Vector2.up * 0.9f * bodyScale) < r)
                {
                    LabCombat.DamagePlayer(contactDamage, transform.position, 9f, "Boss Contact");
                }
            }

            LabHudSync();
        }

        private void LabHudSync()
        {
            if (state != BossState.Dormant)
            {
                LabHud.SetBoss(HpRatio, shield != null ? shield.Ratio : 0f, invulnerable || (shield != null && shield.IsUp));
                SyncStatus();
            }
        }

        private void FixedUpdate()
        {
            if (state == BossState.Dead || state == BossState.Dormant || rb.isKinematic)
            {
                return;
            }

            if (selfDriven || airborne)
            {
                return; // 돌진/도약 코루틴이 직접 움직인다
            }

            if (moveTarget.HasValue && !LabDebugFlags.FreezeAI)
            {
                // 등명기 쪽으로 끌고 가기 (Smash/Swat): 1페이즈 고정 범위를 무시
                Vector2 tv = moveTarget.Value - rb.position;
                Vector2 mv = tv.magnitude > 0.2f ? tv.normalized * moveTargetSpeed : Vector2.zero;
                rb.velocity = Vector2.MoveTowards(rb.velocity, mv, 20f * Time.fixedDeltaTime);
                rb.position = ClampArena(rb.position);
                return;
            }

            if ((state == BossState.Attack && !moving) || state == BossState.Groggy || state == BossState.Transition)
            {
                rb.velocity = Vector2.MoveTowards(rb.velocity, Vector2.zero, 30f * Time.fixedDeltaTime);
                return;
            }

            Vector2 v = Vector2.zero;
            if (LabDebugFlags.FreezeAI)
            {
                rb.velocity = Vector2.zero;
                return;
            }

            if (moving && LabCombat.PlayerTargetable)
            {
                Vector2 to = LabCombat.PlayerPos - (Vector2)transform.position;
                float stop = phase == 1 ? 2.6f : 2.2f;
                if (to.magnitude > stop)
                {
                    v = to.normalized * (phase == 1 ? speedP1 : speedP2) * moveSpeedMul * LightSlow * speedMul;
                }
            }

            // 1페이즈: 웅크린 고정형 → 시작 위치 근처(p1Leash)만. 밖에 있으면 천천히 제자리로
            if (phase == 1)
            {
                Vector2 off = rb.position - (Vector2)home;
                if (off.magnitude > p1Leash + 0.3f)
                {
                    v = -off.normalized * speedP1;
                }
                else if ((off + v * 0.25f).magnitude > p1Leash)
                {
                    v = Vector2.zero;
                }
            }

            rb.velocity = Vector2.MoveTowards(rb.velocity, v, 12f * Time.fixedDeltaTime);
            Vector2 p = rb.position;
            Vector2 cp = ClampArena(p);
            if (cp != p)
            {
                rb.position = cp;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            float time = Time.time;

            // 방향 (스케일 뒤집기)
            Vector3 s = rig.localScale;
            s.x = Mathf.MoveTowards(s.x, facing, dt * 8f);
            if (Mathf.Abs(s.x) < 0.15f)
            {
                s.x = 0.15f * Mathf.Sign(facing);
            }

            rig.localScale = s;

            // 몸 높이: 웅크림/일어섬 + 숨쉬기 + 떨림
            float speed = rb != null ? rb.velocity.magnitude : 0f;
            gaitPhase += dt * (2f + speed * 2.2f);
            float breath = Mathf.Sin(time * 1.8f) * 0.06f;
            float bob = Mathf.Abs(Mathf.Sin(gaitPhase)) * Mathf.Clamp01(speed) * 0.12f;
            groggyBlend = Mathf.MoveTowards(groggyBlend, state == BossState.Groggy ? 1f : 0f, dt * (state == BossState.Groggy ? 4f : 1.5f));
            Vector3 rp = rigBase + new Vector3(0f, (rise * 1.0f - dormantCrouch * 0.6f - groggyBlend * 0.55f - leapCrouch * 0.45f + breath + bob) * bodyScale + jumpHeight, 0f);
            if (shake > 0f)
            {
                rp += (Vector3)(UnityEngine.Random.insideUnitCircle * shake);
            }

            rig.localPosition = rp;

            // 다리: 몸이 높아질수록 수직에 가깝게 + 길게 → 발이 바닥에 닿아 보이게
            float moveAmp = Mathf.Clamp01(speed / 2f);
            for (int i = 0; i < legs.Length; i++)
            {
                float side = Mathf.Sign(legBase[i].x);
                float baseAng = legBaseAngle[i] * Mathf.Lerp(1f, 0.55f, rise) * (1f + 0.5f * legPlant);
                float g = Mathf.Sin(gaitPhase * 2f + i * 1.7f) * (8f + 14f * moveAmp);
                legs[i].localRotation = Quaternion.Euler(0f, 0f, baseAng + g * side);
                float len = Mathf.Lerp(1f, 1.18f, rise) - dormantCrouch * 0.08f;
                legs[i].localScale = new Vector3(1f, len, 1f);
            }

            // 작은 팔: 평소/방어/다리로 변환
            for (int i = 0; i < smallArms.Length; i++)
            {
                float side = Mathf.Sign(smallArmBase[i].x);
                float armPose = side * (12f + Mathf.Sin(time * 2.4f + i) * 10f);
                if (guarding)
                {
                    // 얼굴/몸통 가리기 (빛을 맞거나 총알을 쳐낼 때)
                    armPose = side * (150f + Mathf.Sin(time * 20f + i) * 4f);
                }

                if (spreadArms > 0f)
                {
                    armPose = Mathf.Lerp(armPose, side * (95f + Mathf.Sin(time * 30f + i) * 6f), spreadArms); // 블랙아웃 예고: 활짝 펼침
                }

                if (groggyBlend > 0f)
                {
                    armPose = Mathf.Lerp(armPose, side * (-25f + Mathf.Sin(time * 1.5f + i) * 3f), groggyBlend); // 힘없이 축 늘어짐
                }

                float legPose = side * (32f + i * 4f + 22f * legPlant) + Mathf.Sin(gaitPhase * 2f + i * 2.3f + 1f) * (6f + 12f * moveAmp) * (1f - legPlant);
                if (groggyBlend > 0f && phase == 2)
                {
                    legPose = Mathf.Lerp(legPose, side * (70f + i * 6f), groggyBlend * 0.8f); // 2페이즈 Groggy: 다리가 풀려 벌어짐
                }
                float ang = Mathf.Lerp(armPose, legPose, smallArmLegBlend);
                Quaternion target = Quaternion.Euler(0f, 0f, ang);
                smallArms[i].localRotation = Quaternion.RotateTowards(smallArms[i].localRotation, target, dt * (guarding ? 900f : 400f));
                float sy = Mathf.Lerp(1f, 1.55f, smallArmLegBlend);
                smallArms[i].localScale = new Vector3(1f, sy, 1f);
            }

            // 거대 팔
            float idleSway = (state == BossState.Chase || state == BossState.Recover) ? Mathf.Sin(gaitPhase) * 8f : Mathf.Sin(time * 1.3f) * 4f;
            if (state == BossState.Groggy)
            {
                armAngleTarget = 55f; // 거대 팔이 바닥에 축 늘어짐
                armAngleSpeed = 120f;
            }
            armAngle = Mathf.MoveTowardsAngle(armAngle, armAngleTarget + ((Mathf.Abs(armAngleTarget + 20f) < 0.5f) ? idleSway : 0f), armAngleSpeed * dt);
            armStretch = Mathf.MoveTowards(armStretch, armStretchTarget, dt * armStretchSpeed);
            bigArm.localRotation = Quaternion.Euler(0f, 0f, armAngle);
            bigArm.localScale = new Vector3(1f, armStretch, 1f);

            // 배 입
            if (belly != null && bellyFrames != null && bellyFrames.Length >= 3)
            {
                int f = bellyOpen < 0.2f ? 0 : bellyOpen < 0.65f ? 1 : 2;
                belly.sprite = bellyFrames[f];
                if (bellyGlow != null && bellyGlowFrames != null && bellyGlowFrames.Length >= 3)
                {
                    bellyGlow.sprite = bellyGlowFrames[f];
                    Color bg = phase == 2 ? new Color(1f, 0.55f, 0.35f) : Color.white;
                    bg.a = bellyOpen;
                    bellyGlow.color = bg;
                }
            }

            // 얼굴 빛
            float faceA = state == BossState.Dormant ? 0.15f + 0.1f * Mathf.Sin(time * 1.5f) : 0.45f + 0.15f * Mathf.Sin(time * 3f) + faceCharge * 0.6f;
            faceA *= 1f - Mathf.Max(faceDim, groggyBlend * 0.75f); // Groggy / 2페이즈 블랙아웃 예고: 얼굴 빛이 꺼져 간다
            if (faceGlow != null && faceGlow.enabled)
            {
                Color fc = phase == 2 ? new Color(1f, 0.45f, 0.35f) : Color.white;
                fc.a = Mathf.Clamp01(faceA);
                faceGlow.color = fc;
            }

            if (eyeLight != null)
            {
                eyeLight.intensity = 0.4f + faceA * 1.2f;
            }

            // 피격 점멸 / 방어 하이라이트
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, dt * 6f);
            if (state != BossState.Dead)
            {
                for (int i = 0; i < litRenderers.Length; i++)
                {
                    SpriteRenderer r = litRenderers[i];
                    if (r == faceGlow || r == bellyGlow || r == shadow)
                    {
                        continue;
                    }

                    Color c = baseColors[i];
                    if (shield != null && shield.IsUp)
                    {
                        c *= new Color(0.85f, 0.8f, 0.95f, 1f);
                    }

                    if (litCount > 0 && state != BossState.Groggy)
                    {
                        // 빛을 맞는 중: 하얗게 지글거림 (괴로움)
                        c = Color.Lerp(c, new Color(1f, 0.97f, 0.85f), (0.12f + 0.08f * litCount) * (0.6f + 0.4f * Mathf.Sin(time * 25f)));
                    }

                    if (state == BossState.Groggy)
                    {
                        c = Color.Lerp(c, new Color(1f, 0.9f, 0.6f), 0.25f + 0.1f * Mathf.Sin(time * 6f)); // 노출: 밝게 드러남
                    }

                    r.color = Color.Lerp(c, new Color(1f, 0.25f, 0.25f, c.a), hitFlash * 0.8f);
                }
            }

            if (hurtbox != null)
            {
                hurtbox.transform.localPosition = hurtboxBase + new Vector3(0f, (rise * 1.0f - dormantCrouch * 0.6f - groggyBlend * 0.55f) * bodyScale, 0f);
            }

            if (shadow != null)
            {
                shadow.transform.localScale = new Vector3(7.5f - rise * 1.2f, 2.4f - rise * 0.4f, 1f) * bodyScale;
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(arenaBounds.center, arenaBounds.size);
            Gizmos.color = new Color(1f, 0.6f, 0.2f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 2f, screamRadius);
        }
    }
}
