using System.Collections;
using System.Reflection;
using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 근접 적(LabMob = TestMob Variant) 보강. 기존 Monster AI(감지/추적/공격 상태)는 그대로 두고 위에 얹는다.
    ///   1) 실제 피해: Monster 가 ATTACK 상태가 되면 짧은 예고(부채꼴) 후 할퀴기 → 사거리 안이면 피해 + 넉백.
    ///   2) 그림자 보호막: LabShadowShield 값을 Monster 의 private 쉴드 값에 반영 (리플렉션, Monster.cs 무수정).
    ///      → 손전등으로 벗기면 기존 WhenHit 경로로 총알 피해가 들어간다.
    ///   3) 연출: 걷기 흔들림/숨쉬기, 공격 예비동작+돌진, 피격 점멸/튕김, 보호막 튕김 불꽃, 사망 파열 + 시체.
    /// Monster.cs 구조가 바뀌어 필드를 못 찾으면 연출/피해만 동작하고 경고를 한 번 남긴다.
    /// </summary>
    [RequireComponent(typeof(Monster))]
    public class LabMobCombat : MonoBehaviour, ILabBulletReceiver
    {
        [Header("근접 공격")]
        [SerializeField] private float damage = 12f;
        [Tooltip("Monster 는 AttackRange(반경 1.6)+플레이어 히트박스 만큼 떨어져 멈춘다 → 약 2.1 거리에서 공격.")]
        [SerializeField] private float reach = 2.4f;
        [SerializeField] private float windup = 0.38f;
        [SerializeField] private float cooldown = 0.95f;
        [SerializeField] private float knockback = 6f;

        [Header("참조")]
        [SerializeField] private Transform visual;
        [SerializeField] private LabShadowShield shield;

        private static FieldInfo hpField;
        private static FieldInfo shieldField;
        private static bool reflectionWarned;

        private Monster monster;
        private SpriteRenderer visualRenderer;
        private Vector3 visualBasePos;
        private Vector3 visualBaseScale;
        private float nextAttack;
        private bool attacking;
        private Vector2 lungeOffset;
        private float hitPunch;
        private float hitFlash;
        private bool dead;
        private float animSeed;
        private static bool quitting;
        private int attackPhase;
        private LabCharacterAnimator pixelAnim;
        private LabMobVisual pixelVisual;

        private void Awake()
        {
            monster = GetComponent<Monster>();
            // 길찾기 이동 두뇌 (프리팹/씬 인스턴스/Debug 소환 모두 같은 경로로 붙는다)
            if (monster != null && Application.isPlaying && GetComponent<LabMobBrain>() == null)
            {
                gameObject.AddComponent<LabMobBrain>();
            }
            if (hpField == null)
            {
                BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                hpField = typeof(Monster).GetField("m_hp", f);
                shieldField = typeof(Monster).GetField("m_shiled", f);
                if ((hpField == null || shieldField == null) && !reflectionWarned)
                {
                    reflectionWarned = true;
                    Debug.LogWarning("[LabMobCombat] Monster 의 m_hp / m_shiled 필드를 찾지 못했습니다. 보호막/사망 연출 연동이 꺼집니다.");
                }
            }

            if (visual != null)
            {
                visualRenderer = visual.GetComponent<SpriteRenderer>();
                visualBasePos = visual.localPosition;
                visualBaseScale = visual.localScale;
                pixelAnim = visual.GetComponent<LabCharacterAnimator>();
                pixelVisual = visual.GetComponent<LabMobVisual>();
            }

            animSeed = Random.value * 10f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void HookQuit()
        {
            quitting = false;
            Application.quitting += () => quitting = true;
        }

        private void Update()
        {
            if (dead)
            {
                return;
            }

            if (hpField != null && monster.m_state != MONSTERSTATE.DEAD)
            {
                float hp = (float)hpField.GetValue(monster);
                if (hp > 0f)
                {
                    started = true; // Monster.Start 에서 m_hp = maxHp 가 된 뒤부터 사망 판정
                }
                else if (started)
                {
                    Die();
                    return;
                }
            }

            if (shieldField != null && shield != null)
            {
                shieldField.SetValue(monster, shield.IsUp ? Mathf.Max(0.01f, shield.Value) : 0f);
            }

            if (pendingKill)
            {
                // Debug Kill: 보호막을 깨둔 상태(위에서 쉴드 0 반영)에서 Monster 의 공개 피격 API 로 처리 → 원래 사망 경로를 탄다
                pendingKill = false;
                monster.WhenHit(99999f);
            }

            if (!attacking && !LabDebugFlags.FreezeAI && monster.m_state == MONSTERSTATE.ATTACK && Time.time >= nextAttack && LabCombat.PlayerTargetable)
            {
                StartCoroutine(Attack());
            }

            Animate();
        }

        private bool pendingKill;

        public bool IsDead { get { return dead; } }

        public LabShadowShield Shield { get { return shield; } }

        public float Reach { get { return reach; } }

        /// <summary>0 = 공격 아님, 1 = 예비동작, 2 = 타격 (외형 스크립트가 클립을 고를 때 사용).</summary>
        public int AttackPhase { get { return attackPhase; } }

        /// <summary>Debug: 즉시 처치 (보호막 파괴 → 다음 프레임에 Monster.WhenHit). 새 리플렉션 없음.</summary>
        public void DebugKill()
        {
            if (dead)
            {
                return;
            }

            if (shield != null)
            {
                shield.ForceBreak(10f);
            }

            pendingKill = true;
        }

        // Monster.Start 전에는 m_hp 가 0 이다 → 한 번이라도 0 보다 컸던 적이 있어야 사망으로 본다
        private bool started;

        private IEnumerator Attack()
        {
            attacking = true;
            attackPhase = 1;
            Vector2 dir = monster.m_direction;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = LabCombat.PlayerPos - (Vector2)transform.position;
            }

            dir.Normalize();
            LabTelegraph tele = LabTelegraph.Cone(transform.position, dir, reach, 110f, windup, LabTelegraph.Danger);

            // 예비 동작: 뒤로 움찔
            float t = 0f;
            while (t < windup)
            {
                t += Time.deltaTime;
                lungeOffset = -dir * 0.18f * (t / windup);
                if (dead)
                {
                    tele.Cancel();
                    attackPhase = 0;
                    yield break;
                }

                yield return null;
            }

            tele.Trigger();
            attackPhase = 2;
            lungeOffset = dir * 0.3f;
            Vector2 pos = transform.position;
            LabFx.SlashArc(pos + dir * 0.9f, dir, new Color(0.75f, 1f, 0.6f, 0.95f), 1.6f);
            LabSfx.Play("mob_swipe", pos, 0.12f);

            Vector2 toPlayer = LabCombat.PlayerPos - pos;
            if (toPlayer.magnitude <= reach + 0.25f && Vector2.Angle(dir, toPlayer) <= 70f)
            {
                LabCombat.DamagePlayer(damage, pos, knockback, "Melee Swipe");
            }

            yield return new WaitForSeconds(0.25f);
            lungeOffset = Vector2.zero;
            attackPhase = 0;
            nextAttack = Time.time + cooldown;
            attacking = false;
        }

        public void OnBulletHit(Bullet bullet, Vector2 point, Collider2D hitCollider)
        {
            if (dead)
            {
                return;
            }

            if (shield != null && shield.IsUp)
            {
                float uv = LabWeaponBullet.ShieldDamageOf(bullet);
                if (uv > 0f)
                {
                    // UV 방출기: 튕기지 않고 보호막을 직접 깎는다
                    shield.Damage(uv);
                    LabFx.Spark(point, LabWeaponBullet.HitColorOf(bullet, Color.white), 1f);
                    LabFx.Burst(point, new Color(0.55f, 0.3f, 1f, 0.9f), 3, 3f, 0.14f, 0.3f);
                    LabSfx.Play("uv_hit", point, 0.1f, 0.8f);
                    LabDamageLog.Record("Melee", "UV Bolt", uv, "SHIELD-BREAK");
                    return;
                }

                LabFx.Spark(point, new Color(0.75f, 0.55f, 1f), 0.8f);
                LabSfx.Play("deflect", point, 0.15f, 0.6f);
                LabDamageLog.Record("Melee", "Bullet", bullet.GetDamage(), "SHIELD");
                return;
            }

            LabDamageLog.Record("Melee", "Bullet", bullet.GetDamage());
            hitPunch = 1f;
            hitFlash = 1f;
            if (pixelVisual != null)
            {
                pixelVisual.OnHurt();
            }
            LabFx.Burst(point, new Color(0.55f, 0.05f, 0.08f, 1f), 4, 3f, 0.18f, 0.35f);
            LabSfx.Play("enemy_hit", point, 0.15f, 0.7f);
        }

        private void Animate()
        {
            if (visual == null)
            {
                return;
            }

            float time = Time.time + animSeed;
            Vector3 pos = visualBasePos;
            float sx = 1f, sy = 1f, rot = 0f;
            if (pixelAnim != null)
            {
                // 픽셀 캐릭터: 걷기/숨쉬기는 프레임 애니메이션이 담당 → 회전/찌그러짐 없이 피격 튕김과 돌진 이동만
                hitPunch = Mathf.MoveTowards(hitPunch, 0f, Time.deltaTime * 8f);
                hitFlash = Mathf.MoveTowards(hitFlash, 0f, Time.deltaTime * 7f);
                visual.localPosition = visualBasePos + (Vector3)lungeOffset + (Vector3)(Random.insideUnitCircle * 0.04f * hitPunch);
                visual.localScale = visualBaseScale;
                visual.localRotation = Quaternion.identity;
                Tint();
                return;
            }

            switch (monster.m_state)
            {
                case MONSTERSTATE.CHASE:
                    pos.y += Mathf.Abs(Mathf.Sin(time * 11f)) * 0.09f;
                    rot = Mathf.Sin(time * 11f) * 4f;
                    sy = 1f + Mathf.Sin(time * 22f) * 0.03f;
                    break;
                case MONSTERSTATE.IDLE:
                    sy = 1f + Mathf.Sin(time * 2.2f) * 0.035f;
                    sx = 1f - Mathf.Sin(time * 2.2f) * 0.02f;
                    break;
            }

            if (attacking)
            {
                sy *= 1f + lungeOffset.magnitude * 0.12f;
            }

            hitPunch = Mathf.MoveTowards(hitPunch, 0f, Time.deltaTime * 6f);
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, Time.deltaTime * 7f);
            float punch = 1f + hitPunch * 0.12f;
            pos += (Vector3)lungeOffset;
            visual.localPosition = pos;
            visual.localScale = new Vector3(visualBaseScale.x * sx * punch, visualBaseScale.y * sy * punch, visualBaseScale.z);
            visual.localRotation = Quaternion.Euler(0f, 0f, rot);
            Tint();
        }

        private void Tint()
        {
            if (visualRenderer == null)
            {
                return;
            }

            Color c = Color.white;
            if (shield != null && shield.IsUp)
            {
                c = new Color(0.82f, 0.78f, 0.95f);
            }

            c = Color.Lerp(c, new Color(1f, 0.25f, 0.25f), hitFlash);
            visualRenderer.color = c;
        }

        private void Die()
        {
            if (dead)
            {
                return;
            }

            dead = true;
            StopAllCoroutines();
            Vector2 pos = transform.position;
            LabFx.Burst(pos + Vector2.up * 0.4f, new Color(0.5f, 0.03f, 0.06f, 1f), 12, 5f, 0.32f, 0.55f);
            LabFx.Burst(pos + Vector2.up * 0.4f, new Color(0.45f, 1f, 0.3f, 1f), 5, 4f, 0.2f, 0.4f);
            LabFx.Splat(pos, new Color(0.32f, 0.02f, 0.05f, 0.85f), 1.8f, 20f);
            LabFx.LightPulse(pos, new Color(0.5f, 1f, 0.4f), 3f, 1.2f, 0.4f);
            LabSfx.Play("mob_die", pos, 0.12f);
            SpawnCorpse();
        }

        private void SpawnCorpse()
        {
            if (visualRenderer == null || visualRenderer.sprite == null)
            {
                return;
            }

            if (pixelAnim != null && pixelAnim.Skin != null && pixelAnim.Skin.Find("death") != null)
            {
                // 픽셀 캐릭터: 쓰러지는 애니메이션을 재생하는 시체 (찌그러뜨리지 않음)
                GameObject body = new GameObject("LabMob_Corpse");
                body.transform.position = visual.position;
                body.transform.localScale = visual.lossyScale;
                SpriteRenderer bsr = body.AddComponent<SpriteRenderer>();
                bsr.sharedMaterial = visualRenderer.sharedMaterial;
                bsr.sortingLayerName = visualRenderer.sortingLayerName;
                bsr.sortingOrder = visualRenderer.sortingOrder - 5;
                LabCharacterAnimator ca = body.AddComponent<LabCharacterAnimator>();
                ca.Setup(pixelAnim.Skin, bsr);
                ca.SetFacing(pixelAnim.Facing);
                ca.Play("death", true);
                bsr.color = new Color(0.62f, 0.55f, 0.58f);
                body.AddComponent<LabCorpse>().Init(16f, false);
                return;
            }

            GameObject corpse = new GameObject("LabMob_Corpse");
            corpse.transform.position = visual.position;
            SpriteRenderer sr = corpse.AddComponent<SpriteRenderer>();
            sr.sprite = visualRenderer.sprite;
            sr.flipX = visualRenderer.flipX;
            sr.sharedMaterial = visualRenderer.sharedMaterial;
            sr.sortingLayerName = visualRenderer.sortingLayerName;
            sr.sortingOrder = visualRenderer.sortingOrder - 5;
            sr.color = new Color(0.45f, 0.35f, 0.38f);
            corpse.transform.localScale = visual.lossyScale;
            corpse.AddComponent<LabCorpse>().Init(16f);
        }

        private void OnDestroy()
        {
            // 사망 판정 프레임을 놓친 경우(같은 프레임에 파괴)에도 연출이 나오도록
            if (!dead && !quitting && hpField != null && gameObject.scene.isLoaded && started)
            {
                float hp = (float)hpField.GetValue(monster);
                if (hp <= 0f)
                {
                    Die();
                }
            }
        }
    }

    /// <summary>쓰러지는 시체: 납작해지며 어두워지고, 한참 뒤 사라진다.</summary>
    public class LabCorpse : MonoBehaviour
    {
        private float life;
        private float age;
        private SpriteRenderer sr;
        private Vector3 baseScale;
        private Color baseColor;
        private bool squash = true;

        public void Init(float lifeTime, bool squashOnFall = true)
        {
            life = lifeTime;
            squash = squashOnFall;
            sr = GetComponent<SpriteRenderer>();
            baseScale = transform.localScale;
            baseColor = sr.color;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float fall = Mathf.Clamp01(age / 0.3f);
            if (squash)
            {
                transform.localScale = new Vector3(baseScale.x * (1f + 0.15f * fall), baseScale.y * Mathf.Lerp(1f, 0.38f, fall), baseScale.z);
            }

            Color c = baseColor;
            c.a = 1f - Mathf.Clamp01((age - life * 0.7f) / (life * 0.3f));
            sr.color = c;
            if (age >= life)
            {
                Destroy(gameObject);
            }
        }
    }
}
