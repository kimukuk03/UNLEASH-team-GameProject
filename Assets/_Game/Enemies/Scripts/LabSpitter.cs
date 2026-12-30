using System.Collections;
using Unleash.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Enemies
{
    /// <summary>
    /// 원거리 적 "스피터" — 목에 산성 주머니가 부푼 감염 연구원 (이족 보행).
    ///
    /// 행동
    ///   - 감지 9.5 (벽 시야 필요) → 거리 4.5~7.5 를 유지하며 옆걸음. 3 이내로 붙으면 뒷걸음질.
    ///   - 침뱉기: 0.75초 예비동작(목 주머니가 부풀며 빛남) → 포물선 산성 덩어리 (0.85초 비행, 착탄 지점 초록 원 예고)
    ///     → 착탄 지점에 4.5초짜리 산성 웅덩이 (초당 9 피해 + 감속). 2.4~3.2초 간격.
    ///   - 조준: 플레이어 이동 방향으로 약간 앞을 노린다 → 직선으로 달리면 맞고, 방향을 틀면 피한다.
    ///   - 체력 35 (총 5발) + 그림자 보호막(손전등으로 0.5초). 죽으면 목 주머니가 터져 작은 웅덩이를 남긴다.
    /// 설계 의도: 피해량보다 "자리를 옮기게 만드는" 압박. 근접 적이 몰려올 때 바닥을 막아 동선을 좁힌다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class LabSpitter : MonoBehaviour, ILabBulletReceiver, ILabAggro
    {
        private enum State { Idle, Alert, Windup, Recover, Dead }

        [Header("체력")]
        [SerializeField] private float maxHp = 35f;

        [Header("감지")]
        [SerializeField] private float detectRadius = 9.5f;
        [SerializeField] private float loseRadius = 15f;
        [SerializeField] private bool startAlerted = false;

        [Header("이동")]
        [SerializeField] private float moveSpeed = 2.1f;
        [SerializeField] private float preferredMin = 4.5f;
        [SerializeField] private float preferredMax = 7.5f;
        [SerializeField] private float fleeRadius = 3f;

        [Header("침뱉기")]
        [SerializeField] private float spitRange = 10.5f;
        [SerializeField] private float windup = 0.75f;
        [SerializeField] private float cooldownMin = 2.4f;
        [SerializeField] private float cooldownMax = 3.2f;
        [SerializeField] private float firstShotDelay = 0.9f;
        [SerializeField] private float leadFactor = 0.45f;
        [SerializeField] private float maxLead = 2.6f;
        [SerializeField] private LabAcidSettings acid = LabAcidSettings.Default;

        [Header("연출")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private SpriteRenderer glow;
        [SerializeField] private Light2D throatLight;
        [SerializeField] private Transform mouth;
        [Tooltip("0-1 idle, 2-5 walk, 6-7 charge, 8 spit, 9-11 dead")]
        [SerializeField] private Sprite[] frames;
        [SerializeField] private Sprite[] glowFrames;
        [SerializeField] private LabShadowShield shield;

        private Rigidbody2D rb;
        private State state = State.Idle;
        private float hp;
        private float nextSpit;
        private float strafeSign = 1f;
        private float strafeSwitchAt;
        private Vector2 desiredVel;
        private float windupT;
        private float animTime;
        private int deadFrame;
        private float hitFlash;
        private Vector2 idleAnchor;
        private Vector2 wanderTarget;
        private float wanderAt;
        private Vector2 lastPos;
        private float stuckTime;
        private LabCharacterAnimator pixel; // 4방향 픽셀 스킨 (있으면 frames 대신 사용)
        private LabNavAgent agent;          // 길찾기/분리 (격자가 없으면 예전 직선 이동)
        private Vector2 retreatPoint;
        private bool hasRetreat;
        private float retreatUntil;
        private State lastAnimState;

        public bool IsDead { get { return state == State.Dead; } }

        // ── Debug 조회/조작 (게임 로직에는 영향 없음) ──
        public LabShadowShield Shield { get { return shield; } }
        public float DetectRadius { get { return detectRadius; } }
        public float PreferredMin { get { return preferredMin; } }
        public float PreferredMax { get { return preferredMax; } }
        public float FleeRadius { get { return fleeRadius; } }
        public float SpitRange { get { return spitRange; } }
        public string StateName { get { return state.ToString(); } }

        public void DebugKill()
        {
            if (state != State.Dead)
            {
                Die();
            }
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            pixel = body != null ? body.GetComponent<LabCharacterAnimator>() : null;
            agent = GetComponent<LabNavAgent>();
            if (agent == null)
            {
                agent = gameObject.AddComponent<LabNavAgent>();
            }

            agent.SeparationRadius = 1.8f; // 스피터끼리 겹쳐 서지 않게
            hp = maxHp;
            idleAnchor = transform.position;
            wanderTarget = idleAnchor;
        }

        private void OnEnable()
        {
            if (startAlerted && state == State.Idle)
            {
                Alert();
            }
        }

        public void SetAggroRadius(float radius)
        {
            detectRadius = Mathf.Max(detectRadius, Mathf.Min(radius, 18f));
            loseRadius = Mathf.Max(loseRadius, detectRadius + 5f);
            if (radius >= 10f)
            {
                startAlerted = true;
                if (isActiveAndEnabled && state == State.Idle)
                {
                    Alert();
                }
            }
        }

        private void Alert()
        {
            state = State.Alert;
            nextSpit = Mathf.Max(nextSpit, Time.time + firstShotDelay);
            strafeSwitchAt = Time.time + Random.Range(1.2f, 2.2f);
        }

        private void Update()
        {
            if (state == State.Dead)
            {
                AnimateDead();
                return;
            }

            Vector2 pos = transform.position;
            Vector2 player = LabCombat.PlayerPos;
            float dist = Vector2.Distance(pos, player);
            bool alive = LabCombat.PlayerTargetable;
            if (LabDebugFlags.FreezeAI)
            {
                desiredVel = Vector2.zero;
                if (agent != null)
                {
                    agent.StateLabel = "FROZEN";
                }

                Animate();
                return;
            }
            bool los = alive && dist <= loseRadius && ClearShot(player);

            switch (state)
            {
                case State.Idle:
                    Wander();
                    if (agent != null)
                    {
                        agent.Stop();
                        agent.StateLabel = "IDLE";
                    }

                    if (alive && dist <= detectRadius && los)
                    {
                        Alert();
                        LabSfx.Play("spitter_alert", pos, 0.1f);
                    }

                    break;

                case State.Alert:
                    if (!alive || dist > loseRadius)
                    {
                        state = State.Idle;
                        idleAnchor = pos;
                        break;
                    }

                    Reposition(pos, player, dist, los);
                    if (los && dist <= spitRange && Time.time >= nextSpit)
                    {
                        StartCoroutine(Spit());
                    }

                    break;

                case State.Windup:
                case State.Recover:
                    desiredVel = Vector2.zero;
                    if (agent != null)
                    {
                        agent.Stop();
                        agent.StateLabel = state == State.Windup ? "SPIT (windup)" : "SPIT";
                    }

                    break;
            }

            if (body != null)
            {
                body.flipX = player.x < pos.x;
                if (glow != null)
                {
                    glow.flipX = body.flipX;
                }
            }

            Animate();
        }

        private void FixedUpdate()
        {
            if (state == State.Dead)
            {
                rb.velocity = Vector2.zero;
                return;
            }

            rb.velocity = Vector2.MoveTowards(rb.velocity, desiredVel, 20f * Time.fixedDeltaTime);

            // 벽에 막혀 제자리면 옆걸음 방향을 바꾼다
            Vector2 p = rb.position;
            if (desiredVel.sqrMagnitude > 0.5f && (p - lastPos).sqrMagnitude < 0.0004f)
            {
                stuckTime += Time.fixedDeltaTime;
                if (stuckTime > 0.35f)
                {
                    strafeSign = -strafeSign;
                    stuckTime = 0f;
                    wanderAt = 0f;
                }
            }
            else
            {
                stuckTime = 0f;
            }

            lastPos = p;
        }

        private void Wander()
        {
            if (Time.time >= wanderAt)
            {
                wanderAt = Time.time + Random.Range(2f, 4f);
                wanderTarget = idleAnchor + Random.insideUnitCircle * 1.5f;
            }

            Vector2 to = wanderTarget - (Vector2)transform.position;
            desiredVel = to.magnitude > 0.2f ? to.normalized * moveSpeed * 0.35f : Vector2.zero;
        }

        private Vector2 Eye { get { return mouth != null ? (Vector2)mouth.position : (Vector2)transform.position + Vector2.up * 0.8f; } }

        /// <summary>
        /// 시야 = 몸통 높이 선과 입 높이 선이 둘 다 열려 있을 때만.
        /// 입(위쪽) 한 점만 보면 탑다운 시점에서 벽 모서리 너머를 "보는" 경우가 생겨 벽 뒤로 산성을 쏜다.
        /// </summary>
        private bool ClearShot(Vector2 player)
        {
            Vector2 body = (Vector2)transform.position + Vector2.up * 0.4f;
            return LabCombat.HasLineOfSight(body, player) && LabCombat.HasLineOfSight(Eye, player);
        }

        private void Reposition(Vector2 pos, Vector2 player, float dist, bool los)
        {
            if (agent != null && LabNavGrid.Ready)
            {
                NavReposition(pos, player, dist, los);
                return;
            }

            Vector2 to = (player - pos).normalized;
            Vector2 side = new Vector2(-to.y, to.x) * strafeSign;
            if (Time.time >= strafeSwitchAt)
            {
                strafeSign = Random.value < 0.6f ? -strafeSign : strafeSign;
                strafeSwitchAt = Time.time + Random.Range(1.4f, 2.6f);
            }

            Vector2 v;
            if (dist < fleeRadius)
            {
                v = (-to * 1.0f + side * 0.35f).normalized * moveSpeed * 1.1f;
            }
            else if (!los || dist > preferredMax)
            {
                v = (to + side * 0.25f).normalized * moveSpeed;
            }
            else if (dist < preferredMin)
            {
                v = (-to * 0.7f + side * 0.6f).normalized * moveSpeed * 0.85f;
            }
            else
            {
                v = side * moveSpeed * 0.7f;
            }

            desiredVel = v;
        }

        /// <summary>
        /// 길찾기 버전 위치 선정 (역할: 거리 유지 + 산성으로 공간 제한, 달려들지 않음)
        ///   너무 가까움 → 열린 쪽으로 후퇴 (벽/구석으로 도망가지 않게 후보 중 선택)
        ///   시야 없음   → 경로로 이동해서 시야 확보 (그동안 발사 안 함)
        ///   너무 멂     → 경로로 접근
        ///   적정 거리   → 옆걸음 (앞이 막히면 방향 전환), 벽에 붙지 않게 살짝 밀어냄
        /// </summary>
        private void NavReposition(Vector2 pos, Vector2 player, float dist, bool los)
        {
            Vector2 to = (player - pos).normalized;
            if (Time.time >= strafeSwitchAt)
            {
                strafeSign = Random.value < 0.6f ? -strafeSign : strafeSign;
                strafeSwitchAt = Time.time + Random.Range(1.4f, 2.6f);
            }

            Vector2 side = new Vector2(-to.y, to.x) * strafeSign;
            Vector2 dir;
            float speed = moveSpeed;

            if (dist < fleeRadius || (los && dist < preferredMin))
            {
                if (!hasRetreat || Time.time >= retreatUntil || (retreatPoint - player).sqrMagnitude < fleeRadius * fleeRadius)
                {
                    hasRetreat = PickRetreat(pos, player, out retreatPoint);
                    retreatUntil = Time.time + 0.6f;
                }

                if (hasRetreat)
                {
                    dir = agent.Steer(retreatPoint, 0.3f);
                    agent.StateLabel = "RETREAT";
                }
                else
                {
                    // 구석에 몰림: 옆으로 빠져나가기
                    dir = agent.Steer(pos + side * 1.5f, 0.1f);
                    agent.StateLabel = "CORNERED";
                }

                speed *= dist < fleeRadius ? 1.1f : 0.85f;
                dir += LabNavGrid.WallRepulsion(pos, 0.8f) * 0.2f;
            }
            else if (!los)
            {
                hasRetreat = false;
                dir = agent.Steer(player, 0.5f);
                agent.StateLabel = "SEEK LOS";
            }
            else if (dist > preferredMax)
            {
                hasRetreat = false;
                dir = agent.Steer(player, 0.5f);
                agent.StateLabel = "APPROACH";
            }
            else
            {
                hasRetreat = false;
                if (!LabNavGrid.LineClear(pos, pos + side * 1.2f))
                {
                    strafeSign = -strafeSign;
                    side = -side;
                    strafeSwitchAt = Time.time + Random.Range(1.4f, 2.6f);
                }

                dir = LabNavGrid.LineClear(pos, pos + side * 1.2f) ? agent.Steer(pos + side * 1.5f, 0.1f, false) * 0.7f : agent.Steer(pos, 1f, false);
                dir += LabNavGrid.WallRepulsion(pos, 0.8f) * 0.25f;
                speed *= 0.7f;
                agent.StateLabel = "HOLD";
            }

            desiredVel = Vector2.ClampMagnitude(dir, 1f) * speed;
        }

        /// <summary>플레이어 반대쪽 후보 중 걸을 수 있고, 직선으로 갈 수 있고, 벽에 붙지 않은 곳.</summary>
        private bool PickRetreat(Vector2 pos, Vector2 player, out Vector2 result)
        {
            Vector2 away = pos - player;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : Random.insideUnitCircle.normalized;
            float[] angles = { 0f, 35f * strafeSign, -35f * strafeSign, 70f * strafeSign, -70f * strafeSign, 110f * strafeSign, -110f * strafeSign };
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < angles.Length; i++)
                {
                    Vector2 d = Quaternion.Euler(0f, 0f, angles[i]) * away;
                    Vector2 c = pos + d * 3f;
                    if ((c - player).magnitude < fleeRadius + 0.5f || !LabNavGrid.Walkable(c) || !LabNavGrid.LineClear(pos, c))
                    {
                        continue;
                    }

                    if (pass == 0 && LabNavGrid.WallRepulsion(c, 0.9f).sqrMagnitude > 0.01f)
                    {
                        continue;
                    }

                    result = c;
                    return true;
                }
            }

            result = pos;
            return false;
        }

        private IEnumerator Spit()
        {
            state = State.Windup;
            windupT = 0f;
            LabSfx.Play("spitter_charge", transform.position, 0.1f);
            while (windupT < windup)
            {
                if (!LabDebugFlags.FreezeAI)
                {
                    windupT += Time.deltaTime;
                }
                if (state == State.Dead)
                {
                    yield break;
                }

                yield return null;
            }

            // 발사 직전 시야 재확인: 예비동작 중에 플레이어가 벽 뒤로 숨었으면 쏘지 않는다
            Vector2 player = LabCombat.PlayerPos;
            if (!LabCombat.PlayerTargetable || !ClearShot(player))
            {
                state = State.Alert;
                windupT = -1f;
                nextSpit = Time.time + 0.6f;
                yield break;
            }

            // 발사: 플레이어 이동 방향으로 약간 앞을 노림, 벽 너머로 떨어지지 않게 보정
            Vector2 lead = Vector2.ClampMagnitude(LabCombat.PlayerVelocity * acid.flightTime * leadFactor, maxLead);
            Vector2 target = LabCombat.ClampToOpen(player, player + lead);
            Vector2 from = mouth != null ? (Vector2)mouth.position : (Vector2)transform.position + Vector2.up * 1.3f;
            LabAcidProjectile.Launch(from, target, acid);
            LabSfx.Play("spit", from, 0.1f);
            LabFx.Burst(from, LabAcidProjectile.AcidColor, 4, 2.5f, 0.18f, 0.25f);

            state = State.Recover;
            windupT = -1f;
            yield return new WaitForSeconds(0.35f);
            if (state == State.Dead)
            {
                yield break;
            }

            nextSpit = Time.time + Random.Range(cooldownMin, cooldownMax);
            state = State.Alert;
        }

        public void OnBulletHit(Bullet bullet, Vector2 point, Collider2D hitCollider)
        {
            if (state == State.Dead)
            {
                return;
            }

            if (state == State.Idle)
            {
                Alert();
            }

            if (shield != null && shield.IsUp)
            {
                float uv = LabWeaponBullet.ShieldDamageOf(bullet);
                if (uv > 0f)
                {
                    shield.Damage(uv);
                    LabFx.Spark(point, LabWeaponBullet.HitColorOf(bullet, Color.white), 1f);
                    LabFx.Burst(point, new Color(0.55f, 0.3f, 1f, 0.9f), 3, 3f, 0.14f, 0.3f);
                    LabSfx.Play("uv_hit", point, 0.1f, 0.8f);
                    LabDamageLog.Record("Spitter", "UV Bolt", uv, "SHIELD-BREAK");
                    return;
                }

                LabFx.Spark(point, new Color(0.75f, 0.55f, 1f), 0.8f);
                LabSfx.Play("deflect", point, 0.15f, 0.6f);
                LabDamageLog.Record("Spitter", "Bullet", bullet.GetDamage(), "SHIELD");
                return;
            }

            LabDamageLog.Record("Spitter", "Bullet", bullet.GetDamage());
            hp -= bullet.GetDamage();
            hitFlash = 1f;
            LabFx.Burst(point, new Color(0.55f, 0.05f, 0.08f, 1f), 4, 3f, 0.18f, 0.35f);
            LabSfx.Play("enemy_hit", point, 0.15f, 0.7f);
            if (hp <= 0f)
            {
                Die();
            }
        }

        private void Die()
        {
            state = State.Dead;
            StopAllCoroutines();
            desiredVel = Vector2.zero;
            rb.velocity = Vector2.zero;
            rb.isKinematic = true;
            foreach (Collider2D c in GetComponentsInChildren<Collider2D>())
            {
                c.enabled = false;
            }

            if (shield != null)
            {
                shield.Shutdown();
            }

            animTime = 0f;
            deadFrame = 0;
            Vector2 pos = transform.position;
            Vector2 throat = mouth != null ? (Vector2)mouth.position : pos + Vector2.up * 1.1f;
            LabFx.Burst(throat, LabAcidProjectile.AcidColor, 12, 5f, 0.3f, 0.5f);
            LabFx.Burst(throat, new Color(0.5f, 0.03f, 0.06f, 1f), 6, 3.5f, 0.25f, 0.45f);
            LabFx.LightPulse(throat, new Color(0.5f, 1f, 0.3f), 3.5f, 1.5f, 0.45f);
            LabSfx.Play("spitter_die", pos, 0.1f);
            // 목 주머니가 터져 작은 웅덩이 (붙어서 죽이면 위험)
            LabAcidPool.Spawn(pos + Vector2.up * 0.2f, 0.9f, 2.2f, 6f, 0.8f);
            Destroy(gameObject, 14f);
        }

        // ── 연출 ──

        private void Animate()
        {
            if (body == null)
            {
                return;
            }

            if (pixel != null)
            {
                animTime += Time.deltaTime;
                AnimatePixel();
            }
            else if (frames == null || frames.Length < 12)
            {
                return;
            }
            else
            {
                AnimateFrames();
            }

            AnimateCommon();
        }

        private void AnimatePixel()
        {
            Vector2 v = rb != null ? rb.velocity : Vector2.zero;
            Vector2 toPlayer = LabCombat.PlayerPos - (Vector2)transform.position;
            bool engaged = state == State.Windup || state == State.Recover || (state == State.Alert && v.sqrMagnitude < 0.3f);
            pixel.SetFacing(engaged || v.sqrMagnitude < 0.05f ? (state == State.Idle ? v : toPlayer) : v);

            if (state == State.Recover)
            {
                pixel.Play("spit", lastAnimState != State.Recover);
            }
            else if (state == State.Windup)
            {
                pixel.Play("idle");
            }
            else if (v.sqrMagnitude > 0.2f)
            {
                pixel.Play("walk");
            }
            else
            {
                pixel.Play("idle");
            }

            lastAnimState = state;
        }

        private void AnimateFrames()
        {
            animTime += Time.deltaTime;
            int idx;
            if (state == State.Windup)
            {
                idx = windupT < windup * 0.5f ? 6 : 7;
            }
            else if (state == State.Recover)
            {
                idx = 8;
            }
            else if (rb.velocity.sqrMagnitude > 0.2f)
            {
                idx = 2 + (int)(animTime * 9f) % 4;
            }
            else
            {
                idx = (int)(animTime * 2.5f) % 2;
            }

            SetFrame(idx);
        }

        private void AnimateCommon()
        {
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, Time.deltaTime * 7f);
            Color c = (shield != null && shield.IsUp) ? new Color(0.85f, 0.8f, 0.95f) : Color.white;
            body.color = Color.Lerp(c, new Color(1f, 0.3f, 0.3f), hitFlash);

            float charge = state == State.Windup ? windupT / windup : 0f;
            if (throatLight != null)
            {
                throatLight.intensity = 0.35f + 0.25f * Mathf.Sin(animTime * 3f) + charge * 1.6f;
                throatLight.pointLightOuterRadius = 1.6f + charge * 1.6f;
            }

            if (glow != null)
            {
                Color g = Color.white;
                g.a = 0.75f + 0.25f * Mathf.Sin(animTime * 4f) + charge;
                glow.color = g;
            }

            // 예비동작 중 몸을 부르르 떤다
            if (state == State.Windup)
            {
                body.transform.localPosition = new Vector3(Random.Range(-0.03f, 0.03f) * (1f + charge * 2f), 0f, 0f);
            }
            else
            {
                body.transform.localPosition = Vector3.zero;
            }
        }

        private void AnimateDead()
        {
            if (body == null)
            {
                return;
            }

            if (pixel != null)
            {
                animTime += Time.deltaTime;
                pixel.Play("death");
            }
            else if (frames == null || frames.Length < 12)
            {
                return;
            }
            else
            {
                animTime += Time.deltaTime;
                int f = Mathf.Min(2, (int)(animTime * 7f));
                if (f != deadFrame || animTime < 0.02f)
                {
                    deadFrame = f;
                    SetFrame(9 + f);
                }
            }

            body.transform.localPosition = Vector3.zero;
            Color c = new Color(0.65f, 0.6f, 0.62f);
            c.a = 1f - Mathf.Clamp01((animTime - 10f) / 4f);
            body.color = c;
            if (glow != null)
            {
                Color g = glow.color;
                g.a = Mathf.Max(0f, 1f - animTime * 0.4f);
                glow.color = g;
            }

            if (throatLight != null)
            {
                throatLight.intensity = Mathf.Max(0f, 0.8f - animTime);
            }
        }

        private void SetFrame(int i)
        {
            body.sprite = frames[i];
            if (glow != null && glowFrames != null && i < glowFrames.Length)
            {
                glow.sprite = glowFrames[i];
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 1f, 0.3f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, detectRadius);
            Gizmos.color = new Color(1f, 1f, 0.3f, 0.4f);
            Gizmos.DrawWireSphere(transform.position, preferredMin);
            Gizmos.DrawWireSphere(transform.position, preferredMax);
        }
    }
}
