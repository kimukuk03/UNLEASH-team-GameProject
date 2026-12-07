using System.Collections.Generic;
using Unleash.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Enemies
{
    /// <summary>산성 투사체/웅덩이 설정값 묶음 (원거리 적, 보스 얼굴 침뱉기가 같이 사용).</summary>
    [System.Serializable]
    public struct LabAcidSettings
    {
        public float flightTime;
        public float arcHeight;
        public float splashDamage;
        public float splashRadius;
        public float poolRadius;
        public float poolDuration;
        public float poolDps;
        public float poolSlow;

        public static LabAcidSettings Default
        {
            get
            {
                LabAcidSettings s;
                s.flightTime = 0.85f;
                s.arcHeight = 2.2f;
                s.splashDamage = 7f;
                s.splashRadius = 1.1f;
                s.poolRadius = 1.25f;
                s.poolDuration = 4.5f;
                s.poolDps = 9f;
                s.poolSlow = 0.7f;
                return s;
            }
        }
    }

    /// <summary>
    /// 포물선으로 날아가는 산성 덩어리. 날아가는 동안 착탄 지점에 원형 예고(초록)가 표시된다.
    /// 벽과 충돌하지 않는다(던지는 공격). 착탄 시 소량 피해 + 산성 웅덩이 생성.
    /// </summary>
    public class LabAcidProjectile : MonoBehaviour
    {
        private Vector2 start;
        private Vector2 target;
        private LabAcidSettings settings;
        private float age;
        private Transform glob;
        private SpriteRenderer shadow;
        private LabTelegraph reticle;
        private float trailTimer;

        public static readonly Color AcidColor = new Color(0.55f, 1f, 0.22f, 1f);

        public static LabAcidProjectile Launch(Vector2 from, Vector2 to, LabAcidSettings s)
        {
            GameObject go = new GameObject("AcidGlob");
            go.transform.position = from;
            LabAcidProjectile p = go.AddComponent<LabAcidProjectile>();
            p.start = from;
            p.target = to;
            p.settings = s;
            p.Build();
            LabCombat.RegisterTransient(go);
            return p;
        }

        private void Build()
        {
            GameObject sh = new GameObject("Shadow");
            sh.transform.SetParent(transform, false);
            shadow = sh.AddComponent<SpriteRenderer>();
            shadow.sprite = LabFxArt.SoftDisc;
            shadow.sharedMaterial = LabFxArt.Unlit;
            shadow.color = new Color(0.1f, 0.25f, 0.05f, 0.55f);
            shadow.sortingLayerName = "Default";
            shadow.sortingOrder = -78;
            sh.transform.localScale = new Vector3(0.6f, 0.35f, 1f);

            GameObject g = new GameObject("Glob");
            g.transform.SetParent(transform, false);
            glob = g.transform;
            SpriteRenderer core = g.AddComponent<SpriteRenderer>();
            core.sprite = LabFxArt.Blob;
            core.sharedMaterial = LabFxArt.Unlit;
            core.color = AcidColor;
            core.sortingLayerName = "Player";
            core.sortingOrder = 40;
            g.transform.localScale = new Vector3(0.55f, 0.55f, 1f);

            GameObject halo = new GameObject("Halo");
            halo.transform.SetParent(glob, false);
            SpriteRenderer hs = halo.AddComponent<SpriteRenderer>();
            hs.sprite = LabFxArt.SoftDisc;
            hs.sharedMaterial = LabFxArt.Unlit;
            hs.color = new Color(0.6f, 1f, 0.3f, 0.45f);
            hs.sortingLayerName = "Player";
            hs.sortingOrder = 39;
            halo.transform.localScale = new Vector3(2.4f, 2.4f, 1f);

            Light2D l = g.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = new Color(0.55f, 1f, 0.3f);
            l.intensity = 0.9f;
            l.pointLightOuterRadius = 2.2f;
            l.pointLightInnerRadius = 0.2f;

            reticle = LabTelegraph.Circle(target, settings.poolRadius, settings.flightTime, LabTelegraph.Acid);
        }

        private void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / settings.flightTime);
            Vector2 p = Vector2.Lerp(start, target, k);
            float h = 4f * settings.arcHeight * k * (1f - k);
            transform.position = p;
            glob.localPosition = new Vector3(0f, h + 0.6f * (1f - k), 0f);
            glob.Rotate(0f, 0f, 540f * Time.deltaTime);
            float ss = Mathf.Lerp(0.9f, 0.45f, h / Mathf.Max(0.01f, settings.arcHeight));
            shadow.transform.localScale = new Vector3(ss, ss * 0.55f, 1f);

            trailTimer -= Time.deltaTime;
            if (trailTimer <= 0f)
            {
                trailTimer = 0.05f;
                LabFxSprite d = LabFx.Spawn(LabFxArt.Blob, glob.position, new Color(0.5f, 0.95f, 0.2f, 0.8f), 0.22f, 0.3f);
                d.endScale = 0.05f;
                d.gravity = 3f;
            }

            if (k >= 1f)
            {
                Land();
            }
        }

        private void Land()
        {
            if (reticle != null)
            {
                reticle.Trigger();
            }

            Vector2 p = target;
            if (LabCombat.Player != null && Vector2.Distance(LabCombat.PlayerPos, p) <= settings.splashRadius)
            {
                LabCombat.DamagePlayer(settings.splashDamage, p, 3f, "Acid Splash");
            }

            LabAcidPool.Spawn(p, settings.poolRadius, settings.poolDuration, settings.poolDps, settings.poolSlow);
            LabFx.Burst(p, AcidColor, 9, 4.5f, 0.28f, 0.4f);
            LabFx.Shockwave(p, new Color(0.6f, 1f, 0.3f, 0.7f), 0.3f, settings.poolRadius * 1.1f, 0.25f);
            LabFx.LightPulse(p, new Color(0.5f, 1f, 0.3f), 3.5f, 1.4f, 0.35f);
            LabSfx.Play("acid_splat", p, 0.12f);
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// 바닥 산성 웅덩이. 짧게 남아 위에 서 있으면 0.5초마다 피해 + 감속. 대시로 건너면 피해 없음.
    /// 이동을 강요하는 장치 (원거리 적 + 근접 적 조합의 핵심).
    /// </summary>
    public class LabAcidPool : MonoBehaviour
    {
        private const float Tick = 0.5f;
        private static readonly List<LabAcidPool> active = new List<LabAcidPool>();

        private float radius;
        private float duration;
        private float dps;
        private float slow;
        private float age;
        private float tickTimer;
        private SpriteRenderer body;
        private Light2D glow;
        private float bubbleTimer;

        public static int ActiveCount { get { return active.Count; } }

        /// <summary>현재 바닥에 있는 웅덩이 (Debug 시각화용, 읽기 전용).</summary>
        public static IList<LabAcidPool> Active { get { return active; } }

        public float Radius { get { return radius; } }

        public static LabAcidPool Spawn(Vector2 pos, float radius, float duration, float dps, float slow)
        {
            GameObject go = new GameObject("AcidPool");
            go.transform.position = pos;
            LabAcidPool p = go.AddComponent<LabAcidPool>();
            p.radius = radius;
            p.duration = duration;
            p.dps = dps;
            p.slow = slow;
            p.tickTimer = 0.15f;

            p.body = go.AddComponent<SpriteRenderer>();
            p.body.sprite = LabFxArt.AcidPuddle(Random.Range(0, 4));
            p.body.sharedMaterial = LabFxArt.Unlit;
            p.body.sortingLayerName = "Default";
            p.body.sortingOrder = -81;
            p.body.color = new Color(0.45f, 0.95f, 0.15f, 0f);
            go.transform.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

            p.glow = go.AddComponent<Light2D>();
            p.glow.lightType = Light2D.LightType.Point;
            p.glow.color = new Color(0.45f, 1f, 0.25f);
            p.glow.intensity = 0f;
            p.glow.pointLightOuterRadius = radius * 1.8f;
            p.glow.pointLightInnerRadius = radius * 0.3f;

            LabCombat.RegisterTransient(go);
            return p;
        }

        private void OnEnable()
        {
            active.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
        }

        private void Update()
        {
            age += Time.deltaTime;
            float fadeIn = Mathf.Clamp01(age / 0.15f);
            float fadeOut = Mathf.Clamp01((duration - age) / 0.7f);
            float a = fadeIn * fadeOut;
            body.color = new Color(0.45f, 0.95f, 0.15f, 0.78f * a * (0.9f + 0.1f * Mathf.Sin(age * 9f)));
            glow.intensity = 0.7f * a;

            bubbleTimer -= Time.deltaTime;
            if (bubbleTimer <= 0f && fadeOut > 0.3f)
            {
                bubbleTimer = Random.Range(0.12f, 0.3f);
                Vector2 bp = (Vector2)transform.position + Random.insideUnitCircle * radius * 0.8f;
                LabFxSprite b = LabFx.Spawn(LabFxArt.Ring, bp, new Color(0.75f, 1f, 0.45f, 0.9f), 0.1f, 0.4f, "Default", -79);
                b.endScale = 0.35f;
            }

            // 사라지기 직전에는 해가 없게 (보이는 것과 판정 일치)
            if (fadeOut > 0.35f && LabCombat.PlayerAlive)
            {
                Vector2 pp = LabCombat.PlayerPos;
                if (((Vector2)transform.position - pp).sqrMagnitude <= radius * radius * 0.9f)
                {
                    LabCombat.Vitals.ApplySlow(slow, 0.15f);
                    tickTimer -= Time.deltaTime;
                    if (tickTimer <= 0f)
                    {
                        tickTimer = Tick;
                        LabCombat.DotPlayer(dps * Tick, "Acid Tick");
                        LabSfx.Play("acid_burn", pp, 0.1f, 0.6f);
                    }
                }
                else
                {
                    tickTimer = Mathf.Min(tickTimer, 0.15f);
                }
            }

            if (age >= duration)
            {
                Destroy(gameObject);
            }
        }
    }
}
