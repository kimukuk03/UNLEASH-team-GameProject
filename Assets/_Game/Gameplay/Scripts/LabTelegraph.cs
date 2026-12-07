using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 바닥 공격 예고 표시. 테두리(위험 범위) + 안쪽 채움(남은 시간). 채움이 테두리에 닿는 순간 공격이 터진다.
    /// 조명과 무관하게 보이도록 Unlit 재질. 플레이어 사망 시 자동 정리(LabCombat.Transient).
    ///   Circle : 원 (내려찍기, 산성 착탄 지점)
    ///   Cone   : 부채꼴 (휘두르기)
    ///   Line   : 직선 (돌진)
    /// </summary>
    public class LabTelegraph : MonoBehaviour
    {
        public enum Kind { Circle, Cone, Line }

        public static readonly Color Danger = new Color(1f, 0.18f, 0.12f, 1f);
        public static readonly Color Acid = new Color(0.55f, 1f, 0.25f, 1f);
        public static readonly Color Scream = new Color(1f, 0.55f, 0.15f, 1f);

        private SpriteRenderer outline;
        private SpriteRenderer fill;
        private Kind kind;
        private float duration;
        private float age;
        private Color color;
        private Vector2 size;
        private Transform follow;
        private bool ended;

        public float Progress { get { return duration > 0f ? Mathf.Clamp01(age / duration) : 1f; } }

        private static LabTelegraph Create(string name, Vector2 pos, Color color, float duration, Kind kind)
        {
            GameObject go = new GameObject("Telegraph_" + name);
            go.transform.position = pos;
            LabTelegraph t = go.AddComponent<LabTelegraph>();
            t.kind = kind;
            t.color = color;
            t.duration = Mathf.Max(0.01f, duration);
            LabCombat.RegisterTransient(go);
            return t;
        }

        private SpriteRenderer Part(string name, Sprite s, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sharedMaterial = LabFxArt.Unlit;
            sr.sortingLayerName = "Default";
            sr.sortingOrder = order;
            return sr;
        }

        public static LabTelegraph Circle(Vector2 pos, float radius, float duration, Color color)
        {
            LabTelegraph t = Create("Circle", pos, color, duration, Kind.Circle);
            t.size = new Vector2(radius * 2f, radius * 2f);
            t.outline = t.Part("Outline", LabFxArt.Ring, -79);
            t.fill = t.Part("Fill", LabFxArt.Disc, -80);
            t.outline.transform.localScale = new Vector3(t.size.x, t.size.y, 1f);
            t.Apply();
            return t;
        }

        public static LabTelegraph Cone(Vector2 origin, Vector2 dir, float radius, float angle, float duration, Color color)
        {
            LabTelegraph t = Create("Cone", origin, color, duration, Kind.Cone);
            t.size = new Vector2(radius * 2f, radius * 2f);
            t.outline = t.Part("Outline", LabFxArt.Sector(angle, true), -79);
            t.fill = t.Part("Fill", LabFxArt.Sector(angle, false), -80);
            t.outline.transform.localScale = new Vector3(t.size.x, t.size.y, 1f);
            t.SetDirection(dir);
            t.Apply();
            return t;
        }

        public static LabTelegraph Line(Vector2 origin, Vector2 dir, float length, float width, float duration, Color color)
        {
            LabTelegraph t = Create("Line", origin, color, duration, Kind.Line);
            t.size = new Vector2(length, width);
            t.outline = t.Part("Outline", LabFxArt.Bar(true), -79);
            t.fill = t.Part("Fill", LabFxArt.Bar(false), -80);
            t.outline.transform.localScale = new Vector3(length, width, 1f);
            t.SetDirection(dir);
            t.Apply();
            return t;
        }

        public void SetDirection(Vector2 dir)
        {
            if (dir.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            }
        }

        /// <summary>대상이 움직이는 동안 따라다니게 (보스 2페이즈 내려찍기 등). null 이면 고정.</summary>
        public void Follow(Transform target)
        {
            follow = target;
        }

        /// <summary>예고 위치 이동. 이미 정리된(ClearTransients) 예고면 무시.</summary>
        public void MoveTo(Vector2 p)
        {
            if (this != null)
            {
                transform.position = new Vector3(p.x, p.y, transform.position.z);
            }
        }

        public void SetLength(float length)
        {
            if (kind == Kind.Line)
            {
                size.x = length;
                outline.transform.localScale = new Vector3(length, size.y, 1f);
            }
        }

        private void Update()
        {
            if (ended)
            {
                return;
            }

            age += Time.deltaTime;
            if (age > duration + 1.5f)
            {
                Destroy(gameObject); // 공격이 중간에 끊겨 Trigger/Cancel 이 안 불린 경우 안전장치
                return;
            }

            if (follow != null)
            {
                transform.position = follow.position;
            }

            Apply();
        }

        private void Apply()
        {
            float k = Progress;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * (10f + 14f * k));
            Color o = color;
            o.a = Mathf.Lerp(0.55f, 1f, k) * pulse;
            outline.color = o;
            Color f = color;
            f.a = Mathf.Lerp(0.12f, 0.38f, k);
            fill.color = f;

            switch (kind)
            {
                case Kind.Line:
                    fill.transform.localScale = new Vector3(size.x * k, size.y, 1f);
                    break;
                default:
                    fill.transform.localScale = new Vector3(size.x * k, size.y * k, 1f);
                    break;
            }
        }

        /// <summary>공격이 터진 순간: 밝게 번쩍이고 사라진다.</summary>
        public void Trigger()
        {
            if (ended || this == null)
            {
                return;
            }

            ended = true;
            fill.transform.localScale = kind == Kind.Line ? new Vector3(size.x, size.y, 1f) : new Vector3(size.x, size.y, 1f);
            Color f = color;
            f.a = 0.7f;
            fill.color = f;
            Destroy(gameObject, 0.08f);
        }

        /// <summary>공격 취소 (조용히 사라짐).</summary>
        public void Cancel()
        {
            if (this == null)
            {
                return; // 이미 정리됨 (텔레포트/사망 시 ClearTransients)
            }

            ended = true;
            Destroy(gameObject);
        }
    }
}
