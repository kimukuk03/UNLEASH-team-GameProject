using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 가벼운 스프라이트 이펙트 (파티클 시스템 없이): 수명, 이동, 크기/알파 변화, 회전.
    /// </summary>
    public class LabFxSprite : MonoBehaviour
    {
        public float life = 0.5f;
        public Vector2 velocity;
        public float drag = 0f;
        public float gravity = 0f;
        public float startScale = 1f;
        public float endScale = 1f;
        public float startAlpha = 1f;
        public float endAlpha = 0f;
        public float spin = 0f;
        /// <summary>0..1 구간 중 이 시점부터 알파가 줄어든다 (데칼은 오래 보이다가 사라지게).</summary>
        public float fadeStart = 0f;
        public Light2D light2D;
        public float lightIntensity;

        private SpriteRenderer sr;
        private float age;
        private Color baseColor;

        private void Awake()
        {
            sr = GetComponent<SpriteRenderer>();
            baseColor = sr != null ? sr.color : Color.white;
        }

        public void SetColor(Color c)
        {
            baseColor = c;
            if (sr != null)
            {
                sr.color = c;
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / life);
            velocity *= 1f / (1f + drag * Time.deltaTime);
            velocity.y -= gravity * Time.deltaTime;
            transform.position += (Vector3)(velocity * Time.deltaTime);
            float s = Mathf.Lerp(startScale, endScale, 1f - (1f - k) * (1f - k));
            transform.localScale = new Vector3(s, s, 1f);
            if (spin != 0f)
            {
                transform.Rotate(0f, 0f, spin * Time.deltaTime);
            }

            float fk = fadeStart >= 1f ? 0f : Mathf.Clamp01((k - fadeStart) / (1f - fadeStart));
            float a = Mathf.Lerp(startAlpha, endAlpha, fk);
            if (sr != null)
            {
                Color c = baseColor;
                c.a = baseColor.a * a;
                sr.color = c;
            }

            if (light2D != null)
            {
                light2D.intensity = lightIntensity * (1f - k);
            }

            if (age >= life)
            {
                Destroy(gameObject);
            }
        }
    }

    /// <summary>자주 쓰는 이펙트 생성 함수 모음.</summary>
    public static class LabFx
    {
        public const string FxLayer = "Player";
        public const string FloorLayer = "Default";

        public static LabFxSprite Spawn(Sprite sprite, Vector2 pos, Color color, float size, float life, string layer = FxLayer, int order = 60, bool unlit = true)
        {
            GameObject go = new GameObject("FX_" + (sprite != null ? sprite.name : "sprite"));
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sharedMaterial = unlit ? LabFxArt.Unlit : LabFxArt.Lit;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            sr.color = color;
            LabFxSprite fx = go.AddComponent<LabFxSprite>();
            fx.SetColor(color);
            fx.life = life;
            fx.startScale = size;
            fx.endScale = size;
            go.transform.localScale = new Vector3(size, size, 1f);
            return fx;
        }

        /// <summary>방울이 사방으로 튀는 효과 (피, 산성액, 그림자 파편).</summary>
        public static void Burst(Vector2 pos, Color color, int count, float speed, float size, float life, float gravity = 0f)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                LabFxSprite fx = Spawn(LabFxArt.Blob, pos + dir * 0.15f, color, size * Random.Range(0.6f, 1.3f), life * Random.Range(0.7f, 1.2f));
                fx.velocity = dir * speed * Random.Range(0.5f, 1.2f) + Vector2.up * gravity * 0.25f;
                fx.drag = 4f;
                fx.gravity = gravity;
                fx.endScale = fx.startScale * 0.4f;
            }
        }

        public static void Flash(Vector2 pos, Color color, float size, float life)
        {
            LabFxSprite fx = Spawn(LabFxArt.SoftDisc, pos, color, size * 0.6f, life);
            fx.endScale = size;
        }

        public static void Shockwave(Vector2 pos, Color color, float fromRadius, float toRadius, float life, int order = 55)
        {
            LabFxSprite fx = Spawn(LabFxArt.ThickRing, pos, color, fromRadius * 2f, life, FxLayer, order);
            fx.endScale = toRadius * 2f;
        }

        public static void Spark(Vector2 pos, Color color, float size = 0.7f)
        {
            LabFxSprite fx = Spawn(LabFxArt.Spark, pos, color, size, 0.18f);
            fx.endScale = size * 0.3f;
            fx.spin = Random.Range(-400f, 400f);
            fx.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 90f));
        }

        public static void SlashArc(Vector2 pos, Vector2 dir, Color color, float size)
        {
            LabFxSprite fx = Spawn(LabFxArt.Slash, pos, color, size, 0.2f);
            fx.endScale = size * 1.15f;
            float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            fx.transform.rotation = Quaternion.Euler(0f, 0f, ang);
            fx.velocity = dir.normalized * 1.5f;
        }

        /// <summary>바닥 얼룩 (피/점액). 오래 남았다가 사라진다.</summary>
        public static void Splat(Vector2 pos, Color color, float size, float life = 12f)
        {
            LabFxSprite fx = Spawn(LabFxArt.AcidPuddle(Random.Range(0, 4)), pos, color, size, life, FloorLayer, -83, false);
            fx.fadeStart = 0.75f;
            fx.startAlpha = 1f;
            fx.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        }

        public static void LightPulse(Vector2 pos, Color color, float radius, float intensity, float life)
        {
            GameObject go = new GameObject("FX_LightPulse");
            go.transform.position = pos;
            Light2D l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.pointLightOuterRadius = radius;
            l.pointLightInnerRadius = radius * 0.2f;
            l.falloffIntensity = 0.6f;
            LabFxSprite fx = go.AddComponent<LabFxSprite>();
            fx.life = life;
            fx.light2D = l;
            fx.lightIntensity = intensity;
        }

        public static void Text(Vector2 pos, string text, Color color, float size = 2.2f, float life = 0.7f)
        {
            GameObject go = new GameObject("FX_Text");
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            TMPro.TextMeshPro t = go.AddComponent<TMPro.TextMeshPro>();
            t.text = text;
            t.fontSize = size;
            t.fontStyle = TMPro.FontStyles.Bold;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.color = color;
            t.rectTransform.sizeDelta = new Vector2(6f, 1.5f);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sortingLayerName = FxLayer;
            mr.sortingOrder = 120;
            go.AddComponent<LabFloatText>().Init(t, life);
        }
    }

    public class LabFloatText : MonoBehaviour
    {
        private TMPro.TextMeshPro text;
        private float life;
        private float age;
        private Color baseColor;

        public void Init(TMPro.TextMeshPro t, float lifeTime)
        {
            text = t;
            life = lifeTime;
            baseColor = t.color;
        }

        private void Update()
        {
            age += Time.deltaTime;
            transform.position += Vector3.up * Time.deltaTime * 0.9f;
            if (text != null)
            {
                Color c = baseColor;
                c.a = 1f - Mathf.Clamp01((age / life - 0.5f) * 2f);
                text.color = c;
            }

            if (age >= life)
            {
                Destroy(gameObject);
            }
        }
    }
}
