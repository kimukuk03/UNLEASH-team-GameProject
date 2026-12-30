using System;
using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 그림자 보호막 (게임 핵심 규칙: "빛으로 그림자를 벗겨야 총이 먹힌다").
    /// - 손전등 원뿔 안에 있으면 깎이고, 빛을 벗어나 regenDelay 가 지나면 다시 찬다.
    /// - 보호막이 있는 동안 총알은 튕긴다 (각 적 스크립트가 IsUp 을 확인).
    /// - 보라색 오라로 상태를 보여준다 (빛을 받는 중엔 지직거리며 줄어듦, 깨지면 파편).
    /// </summary>
    public class LabShadowShield : MonoBehaviour
    {
        [SerializeField] private float max = 100f;
        [SerializeField] private float drainPerSecond = 110f;
        [SerializeField] private float regenDelay = 3f;
        [SerializeField] private float regenPerSecond = 40f;
        [SerializeField] private Vector2 centerOffset = new Vector2(0f, 0.3f);
        [SerializeField] private SpriteRenderer aura;
        [SerializeField] private float auraSize = 2.2f;

        private float value;
        private float lastLit = -99f;
        private bool up = true;
        private bool litNow;

        public event Action Broken;
        public event Action Restored;

        public bool IsUp { get { return value > 0f; } }
        public float Value { get { return value; } }
        public float Ratio { get { return max > 0f ? value / max : 0f; } }
        public bool IsLit { get { return litNow; } }
        public Vector2 Center { get { return (Vector2)transform.position + centerOffset; } }

        private void Awake()
        {
            value = max;
        }

        public void Configure(float maxValue, float drain, float delay, float regen)
        {
            max = maxValue;
            drainPerSecond = drain;
            regenDelay = delay;
            regenPerSecond = regen;
            value = max;
        }

        /// <summary>죽었을 때: 오라를 끄고 갱신을 멈춘다.</summary>
        public void Shutdown()
        {
            if (aura != null)
            {
                aura.enabled = false;
            }

            enabled = false;
        }

        /// <summary>즉시 보호막 파괴 (Debug). holdSeconds 동안은 재생하지 않는다.</summary>
        public void ForceBreak(float holdSeconds = 4f)
        {
            if (!enabled)
            {
                return;
            }

            value = 0f;
            lastLit = Time.time + Mathf.Max(0f, holdSeconds - regenDelay);
        }

        public float Max { get { return max; } }

        /// <summary>무기가 직접 보호막을 깎는다 (UV 방출기). 재생 대기 시간도 새로 시작된다. 보스처럼 외부 구동 중이면 무시.</summary>
        public void Damage(float amount)
        {
            if (!enabled || driven || amount <= 0f)
            {
                return;
            }

            value = Mathf.Max(0f, value - amount);
            lastLit = Time.time;
        }

        // ── 외부 구동 (보스): 손전등으로 깎이지 않고, 주인이 매 프레임 값을 정한다 ──
        private bool driven;
        private bool drivenLit;

        /// <summary>
        /// 보스 전용: 보호막 비율과 "빛을 받는 중" 여부를 직접 정한다. 한 번 부르면 이후 손전등 자동 감소/재생은 꺼진다.
        /// (보스는 등명기 3대 동시 조사로만 벗겨지고, 손전등 하나로는 벗길 수 없다)
        /// </summary>
        public void Drive(float ratio, bool lit)
        {
            driven = true;
            drivenLit = lit;
            value = Mathf.Clamp01(ratio) * max;
        }

        public void ResetFull()
        {
            value = max;
            up = true;
            lastLit = -99f;
        }

        private void Update()
        {
            float exposure = driven ? 0f : LabFlashlightPower.Exposure(Center);
            litNow = driven ? drivenLit : exposure > 0f;
            if (driven)
            {
                // 값은 Drive() 가 정한다
            }
            else if (litNow)
            {
                value -= drainPerSecond * exposure * Time.deltaTime;
                lastLit = Time.time;
            }
            else if (Time.time - lastLit > regenDelay)
            {
                value += regenPerSecond * Time.deltaTime;
            }

            value = Mathf.Clamp(value, 0f, max);

            if (up && value <= 0f)
            {
                up = false;
                Vector2 c = Center;
                LabFx.Burst(c, new Color(0.55f, 0.25f, 1f, 0.9f), 10, 5f, 0.35f, 0.45f);
                LabFx.Shockwave(c, new Color(0.7f, 0.45f, 1f, 0.8f), 0.4f, auraSize * 0.7f, 0.3f);
                LabSfx.Play("shield_break", c, 0.1f);
                if (Broken != null)
                {
                    Broken();
                }
            }
            else if (!up && value >= max * 0.999f)
            {
                up = true;
                if (Restored != null)
                {
                    Restored();
                }
            }

            UpdateAura();
        }

        private void UpdateAura()
        {
            if (aura == null)
            {
                return;
            }

            float r = Ratio;
            bool visible = r > 0.01f;
            aura.enabled = visible;
            if (!visible)
            {
                return;
            }

            float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 3.1f + transform.position.x);
            float jitter = litNow ? UnityEngine.Random.Range(0.85f, 1.1f) : 1f;
            float s = auraSize * (0.55f + 0.45f * r) * pulse * jitter;
            aura.transform.localScale = new Vector3(s, s * 0.8f, 1f);
            Color c = litNow ? new Color(0.85f, 0.7f, 1f) : new Color(0.45f, 0.2f, 0.9f);
            c.a = (0.22f + 0.35f * r) * (litNow ? UnityEngine.Random.Range(0.6f, 1f) : 1f);
            aura.color = c;
        }
    }
}
