using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 손전등 배터리 + "빛에 노출되었는가" 판정 (Flashlight 오브젝트에 런타임으로 붙는다).
    /// - 기존 Flashlight 스크립트(F 토글/회전)는 그대로. 배터리가 비면 여기서 강제로 끈다.
    /// - 켜져 있으면 소모(약 90초), 꺼져 있으면 충전(약 22초) → 소프트락 없음, 대신 큰 전투에서는 관리가 필요.
    /// - Exposure(): 적의 그림자 보호막(LabShadowShield)이 깎이는지 판정. 원뿔 각도 + 거리 + 벽 시야.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class LabFlashlightPower : MonoBehaviour
    {
        [SerializeField] private float drainPerSecond = 1f / 90f;
        [SerializeField] private float rechargePerSecond = 1f / 22f;
        [SerializeField] private float lockoutUntil = 0.2f;

        private static LabFlashlightPower instance;

        private Light2D flash;
        private Image batteryFill;
        private float charge = 1f;
        private bool lockedOut;
        private float forcedOffUntil;
        private float baseIntensity;

        public static float Charge { get { return instance != null ? instance.charge : 0f; } }

        public static bool IsOn { get { return instance != null && instance.flash != null && instance.flash.enabled; } }

        private void Awake()
        {
            instance = this;
            flash = GetComponent<Light2D>();
            baseIntensity = flash != null ? flash.intensity : 1f;

            Transform root = transform.root;
            Transform fill = FindDeep(root, "Battery_Filled");
            if (fill != null)
            {
                batteryFill = fill.GetComponent<Image>();
            }
        }

        private void LateUpdate()
        {
            if (flash == null)
            {
                return;
            }

            bool wantOn = flash.enabled;
            if (wantOn && (lockedOut || Time.time < forcedOffUntil))
            {
                flash.enabled = false;
                if (lockedOut && Time.time >= forcedOffUntil)
                {
                    LabHud.Toast("BATTERY EMPTY  -  RECHARGING", new Color(1f, 0.8f, 0.3f));
                }

                wantOn = false;
            }

            if (wantOn && LabDebugFlags.InfiniteBattery)
            {
                charge = 1f;
            }
            else if (wantOn)
            {
                charge -= drainPerSecond * Time.deltaTime;
                if (charge <= 0f)
                {
                    charge = 0f;
                    lockedOut = true;
                    flash.enabled = false;
                    LabSfx.Play("flash_off", transform.position);
                    LabHud.Toast("BATTERY EMPTY", new Color(1f, 0.6f, 0.2f));
                }
            }
            else
            {
                charge = Mathf.Min(1f, charge + rechargePerSecond * Time.deltaTime);
                if (lockedOut && charge >= lockoutUntil)
                {
                    lockedOut = false;
                }
            }

            // 배터리가 적으면 깜빡이며 경고
            float intensity = baseIntensity;
            if (charge < 0.2f)
            {
                intensity *= Mathf.PerlinNoise(Time.time * 18f, 0.3f) < 0.25f ? 0.25f : 1f;
            }

            flash.intensity = intensity;

            if (batteryFill != null)
            {
                batteryFill.fillAmount = charge;
                batteryFill.color = lockedOut ? new Color(1f, 0.35f, 0.2f) : Color.white;
            }
        }

        public static void AddCharge(float amount)
        {
            if (instance != null)
            {
                instance.charge = Mathf.Clamp01(instance.charge + amount);
                if (instance.charge >= instance.lockoutUntil)
                {
                    instance.lockedOut = false;
                }
            }
        }

        /// <summary>손전등을 직접 켜고 끈다 (Debug). 방전 잠금 중에는 켜지지 않는다.</summary>
        public static void SetOn(bool on)
        {
            if (instance != null && instance.flash != null)
            {
                instance.flash.enabled = on;
            }
        }

        public static bool IsLockedOut { get { return instance != null && instance.lockedOut; } }

        /// <summary>보스 비명 등으로 잠깐 손전등이 꺼진다 (배터리는 그대로).</summary>
        public static void ForceOff(float seconds)
        {
            if (instance != null && instance.flash != null)
            {
                instance.forcedOffUntil = Time.time + seconds;
                if (instance.flash.enabled)
                {
                    instance.flash.enabled = false;
                    LabSfx.Play("flash_off", instance.transform.position);
                }
            }
        }

        /// <summary>점 p 가 손전등 원뿔 안 + 벽에 가리지 않으면 0.5~1 (가까울수록 1), 아니면 0.</summary>
        public static float Exposure(Vector2 p)
        {
            if (!IsOn)
            {
                return 0f;
            }

            Light2D l = instance.flash;
            Vector2 origin = l.transform.position;
            Vector2 to = p - origin;
            float dist = to.magnitude;
            float range = l.pointLightOuterRadius * 0.95f;
            if (dist > range)
            {
                return 0f;
            }

            if (dist > 0.6f)
            {
                float angle = Vector2.Angle(l.transform.up, to);
                if (angle > l.pointLightOuterAngle * 0.5f + 4f)
                {
                    return 0f;
                }

                if (!LabCombat.HasLineOfSight(origin, p))
                {
                    return 0f;
                }
            }

            return Mathf.Lerp(1f, 0.5f, dist / range);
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
