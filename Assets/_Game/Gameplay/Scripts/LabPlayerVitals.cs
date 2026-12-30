using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 플레이어 생존 처리 (Player 루트에 런타임으로 붙는다 → Player.prefab 수정 없음).
    /// - 기존 PlayerHealth 를 그대로 사용 (없으면 추가) + 기존 HP 바(HP_Bar_Filled) 연결.
    /// - 피격 무적(0.6s), 대시 중 무적, 넉백, 피격 점멸, 화면 흔들림.
    /// - 사망 → "YOU DIED" → 마지막 체크포인트에서 리스폰 (적/맵 상태는 유지).
    /// - 감속(산성 웅덩이) : PlayerMover.speed 를 배율로 조정.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class LabPlayerVitals : MonoBehaviour
    {
        [SerializeField] private float invulnTime = 0.6f;
        [SerializeField] private float respawnDelay = 2.6f;
        [SerializeField] private float respawnInvuln = 1.5f;

        private PlayerHealth health;
        private PlayerMover mover;
        private GunController gun;
        private Rigidbody2D rb;
        private SpriteRenderer body;

        private float invulnUntil;
        private Vector2 knock;
        private float baseSpeed = 5f;
        private float slowMul = 1f;
        private float slowUntil;
        private float flashT;
        private Color flashColor = Color.red;
        private bool dead;
        private Vector3 respawnPoint;
        private Vector2 lastPos;
        private Vector2 velocity;

        public event Action Died;
        public event Action Respawned;

        public bool IsAlive { get { return !dead; } }
        public Vector2 Velocity { get { return velocity; } }
        public float Hp { get { return health != null ? health.currentHealth : 0f; } }
        public float MaxHp { get { return health != null ? health.maxHealth : 100f; } }
        public float HpRatio { get { return MaxHp > 0f ? Hp / MaxHp : 0f; } }
        public Vector3 RespawnPoint { get { return respawnPoint; } }

        /// <summary>지금 피해를 받지 않는 상태인가 (피격/리스폰 무적, 대시, Debug God Mode).</summary>
        public bool IsInvulnerable { get { return dead || Time.time < invulnUntil || IsDashing || LabDebugFlags.GodMode; } }

        /// <summary>Debug 의 Kill Player 등 "확실한 사망" 용. 무적을 무시한다.</summary>
        public void Kill()
        {
            if (!dead)
            {
                health.TakeDamage(health.currentHealth);
                CheckDeath();
            }
        }

        /// <summary>대시 중이면 true (PlayerMover 의 대시 속도는 걷기 속도의 3배 → 속도로 판별).</summary>
        public bool IsDashing { get { return rb != null && !dead && rb.velocity.magnitude > baseSpeed * LabDebugFlags.SpeedMultiplier * 1.7f; } }

        private void Awake()
        {
            health = GetComponent<PlayerHealth>();
            if (health == null)
            {
                health = gameObject.AddComponent<PlayerHealth>();
            }

            if (health.healthBarFill == null)
            {
                Transform fill = FindDeep(transform, "HP_Bar_Filled");
                if (fill != null)
                {
                    health.healthBarFill = fill.GetComponent<Image>();
                }
            }

            mover = GetComponent<PlayerMover>();
            gun = GetComponent<GunController>();
            rb = GetComponent<Rigidbody2D>();
            Transform b = transform.Find("Body");
            body = b != null ? b.GetComponent<SpriteRenderer>() : null;
            if (mover != null)
            {
                baseSpeed = mover.speed;
            }

            respawnPoint = transform.position;
            lastPos = transform.position;
        }

        private void Start()
        {
            // PlayerHealth.Start 보다 늦게 실행될 수 있으므로 한 번 더 동기화
            if (health.currentHealth <= 0f)
            {
                health.currentHealth = health.maxHealth;
            }
        }

        public void SetRespawnPoint(Vector3 p)
        {
            respawnPoint = p;
        }

        public bool TryDamage(float damage, Vector2 source, float knockback, string label = null)
        {
            if (dead || damage <= 0f)
            {
                return false;
            }

            if (Time.time < invulnUntil || IsDashing)
            {
                return false;
            }

            if (LabDebugFlags.GodMode)
            {
                LabDamageLog.Record("Player", label, damage, "GOD");
                return false;
            }

            LabDamageLog.Record("Player", label, damage);
            health.TakeDamage(damage);
            invulnUntil = Time.time + invulnTime;
            Vector2 dir = (Vector2)transform.position - source;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = UnityEngine.Random.insideUnitCircle;
            }

            knock = dir.normalized * knockback;
            Flash(new Color(1f, 0.25f, 0.25f));
            // 맞은 방향 표시: 공격이 온 쪽에 짧은 붉은 호 (화면 가장자리 표시 + 흔들림 + 넉백과 함께)
            Vector2 fromDir = -dir.normalized;
            LabFx.SlashArc((Vector2)transform.position + Vector2.up * 0.5f + fromDir * 0.75f, fromDir, new Color(1f, 0.3f, 0.25f, 0.85f), 1.1f);
            LabCameraRig.Shake(0.12f + damage * 0.008f, 0.22f);
            LabHud.DamagePulse(Mathf.Clamp01(damage / 30f));
            LabSfx.Play("player_hurt", transform.position, 0.08f);
            CheckDeath();
            return true;
        }

        public void ApplyDot(float damage, string label = "DoT")
        {
            if (dead || IsDashing)
            {
                return;
            }

            if (LabDebugFlags.GodMode)
            {
                LabDamageLog.Record("Player", label, damage, "GOD");
                return;
            }

            LabDamageLog.Record("Player", label, damage);
            health.TakeDamage(damage);
            Flash(new Color(0.55f, 1f, 0.35f));
            LabHud.DamagePulse(0.25f);
            CheckDeath();
        }

        public void ApplySlow(float multiplier, float duration)
        {
            slowMul = Mathf.Min(slowMul, multiplier);
            slowUntil = Mathf.Max(slowUntil, Time.time + duration);
        }

        public void Heal(float amount)
        {
            if (!dead)
            {
                health.Heal(amount);
                Flash(new Color(0.4f, 1f, 0.55f));
            }
        }

        public void HealFull()
        {
            health.Heal(health.maxHealth);
        }

        private void Flash(Color c)
        {
            flashColor = c;
            flashT = 1f;
        }

        private void CheckDeath()
        {
            if (!dead && health.currentHealth <= 0f)
            {
                StartCoroutine(Die());
            }
        }

        private void Update()
        {
            // 디버그 키(PlayerHealth 의 K) 등 다른 경로로 HP 가 0 이 된 경우도 처리
            CheckDeath();

            if (mover != null && !dead)
            {
                if (Time.time > slowUntil)
                {
                    slowMul = 1f;
                }

                mover.speed = baseSpeed * slowMul * LabDebugFlags.SpeedMultiplier;
            }

            if (body != null)
            {
                flashT = Mathf.MoveTowards(flashT, 0f, Time.deltaTime * 5f);
                Color c = Color.Lerp(Color.white, flashColor, flashT);
                if (dead)
                {
                    c = new Color(0.35f, 0.2f, 0.2f, 1f);
                }
                else if (Time.time < invulnUntil)
                {
                    c.a = Mathf.Repeat(Time.time * 14f, 1f) < 0.5f ? 0.45f : 1f;
                }

                body.color = c;
            }
        }

        private void FixedUpdate()
        {
            Vector2 p = rb != null ? rb.position : (Vector2)transform.position;
            velocity = (p - lastPos) / Time.fixedDeltaTime;
            lastPos = p;

            // PlayerMover.FixedUpdate(순서 0) 가 velocity 를 덮어쓴 뒤에 넉백을 더한다.
            if (rb != null && knock.sqrMagnitude > 0.01f)
            {
                rb.velocity += knock;
                knock = Vector2.MoveTowards(knock, Vector2.zero, 55f * Time.fixedDeltaTime);
            }
        }

        private IEnumerator Die()
        {
            dead = true;
            knock = Vector2.zero;
            SetControl(false);
            if (rb != null)
            {
                rb.velocity = Vector2.zero;
            }

            LabSfx.Play("player_die", transform.position);
            LabCameraRig.Shake(0.4f, 0.5f);
            LabHud.ShowDeath(true);
            if (Died != null)
            {
                Died();
            }

            yield return new WaitForSeconds(respawnDelay);

            LabCombat.ClearTransients();
            transform.position = respawnPoint;
            if (rb != null)
            {
                rb.position = respawnPoint;
                rb.velocity = Vector2.zero;
            }

            lastPos = respawnPoint;
            health.Heal(health.maxHealth);
            LabCameraRig.Snap(respawnPoint);
            LabCameraRig.ResetZoom();
            LabHud.ShowDeath(false);
            dead = false;
            invulnUntil = Time.time + respawnInvuln;
            SetControl(true);
            if (Respawned != null)
            {
                Respawned();
            }
        }

        private void SetControl(bool on)
        {
            if (mover != null)
            {
                mover.enabled = on;
                mover.input = Vector2.zero;
            }

            // 무기 시스템이 있으면 원본 GunController 는 계속 꺼 두고 무기 시스템만 켜고 끈다
            LabWeaponSystem weapons = GetComponent<LabWeaponSystem>();
            if (weapons != null)
            {
                weapons.enabled = on;
            }
            else if (gun != null)
            {
                gun.enabled = on;
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform t = FindDeep(root.GetChild(i), name);
                if (t != null)
                {
                    return t;
                }
            }

            return null;
        }
    }
}
