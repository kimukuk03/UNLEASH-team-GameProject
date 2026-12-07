using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 보스방 등명기 (Searchlight). 보스전 핵심 기믹: 3대 이상이 동시에 보스를 비추면 그림자가 벗겨져 Groggy.
    ///
    /// 조작 (팀의 SearchLightController 와 같은 "E + 마우스 조준" 방식을 단순화해서 재구성)
    ///   - 가까이(InteractRange) 가서 E : 꺼져 있으면 켜진다. 빛은 마우스를 움직이기 전까지 원래 방향 그대로
    ///                                     → 블랙아웃에 조금만 틀어진 등명기는 켜기만 하고 떠나면 된다 (멀어지면 자동 고정)
    ///   - 조준 중 E          : 그 방향으로 고정. 고정된 등명기에서 다시 E → 다시 조준
    ///   - 조준 보조: 커서 위치 표시(조준 링), 커서가 보스 몸 근처(SnapAngle 이내)면 빛이 보스 쪽으로 살짝 끌림 (자동 조준 아님)
    ///   - 보스에 닿는 순간 확인음 + "ON TARGET"
    /// 보스가 치면(KnockOff) : 꺼지고 방향이 틀어지며 잠깐 재부팅(다시 켤 수 없음). 파괴되지는 않는다.
    /// 빛줄기(beam): 판정 원뿔과 같은 크기의 옅은 픽셀 광선. 보스를 맞추는 중이면 더 밝고 따뜻한 색 + 맞은 자리에 빛 입자.
    /// 수치(재부팅/조작 거리/스냅 각도)는 보스(LabBoss 밸런스 항목)가 정적 값으로 넣어 준다.
    /// </summary>
    public class LabSearchlight : MonoBehaviour
    {
        public static readonly List<LabSearchlight> All = new List<LabSearchlight>();

        // ── 공용 튜닝 (보스 인스펙터 → 매 프레임 전달) ──
        public static float RebootTime = 1.4f;
        public static float InteractRange = 2.3f;
        public static float SnapAngle = 7f;
        /// <summary>조준 보조 대상 (보스 몸 중심). 보스가 깨어 있을 때만 값이 있다.</summary>
        public static Vector2? SnapTarget;
        public static float SnapRadius = 1.5f;

        [SerializeField] private Transform pivot;
        [SerializeField] private Light2D beam;
        [SerializeField] private SpriteRenderer lens;
        [SerializeField] private SpriteRenderer status;
        [SerializeField] private TextMeshPro prompt;
        [SerializeField] private float aimTurnSpeed = 300f;
        [SerializeField] private float beamIntensity = 1.5f;

        private bool on;
        private bool aiming;
        private bool aimFollow;       // 마우스를 움직이기 시작해야 빛이 따라간다
        private Vector3 aimMouseStart;
        private float rebootUntil;
        private Quaternion startRotation;
        private bool started;
        private Camera cam;
        private SpriteRenderer beamSprite;
        private SpriteRenderer reticle;
        private bool wasHitting;
        private float moteT;

        private static Sprite beamWedge;

        public bool IsOn { get { return on; } }
        public bool IsAiming { get { return aiming; } }
        public bool IsRebooting { get { return Time.time < rebootUntil; } }
        public Vector2 Origin { get { return beam != null ? (Vector2)beam.transform.position : (Vector2)transform.position; } }
        public Vector2 Direction { get { return pivot != null ? (Vector2)pivot.up : Vector2.up; } }
        public float Range { get { return beam != null ? beam.pointLightOuterRadius * 0.95f : 15f; } }
        public float HalfAngle { get { return beam != null ? beam.pointLightOuterAngle * 0.5f : 15f; } }
        /// <summary>판정에 쓰는 실제 반각 (빛줄기 그림도 이 각도로 그린다).</summary>
        public float JudgeHalfAngle { get { return HalfAngle * 0.85f; } }
        /// <summary>이번 프레임에 보스를 비추고 있었는가 (보스가 채운다).</summary>
        public bool HittingBoss { get; set; }
        /// <summary>보스 몸에서 빛이 닿은 지점 (HittingBoss 일 때 보스가 채운다).</summary>
        public Vector2 HitPoint { get; set; }

        private void OnEnable()
        {
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
        }

        private void Start()
        {
            cam = Camera.main;
            if (pivot != null && !started)
            {
                startRotation = pivot.localRotation;
            }

            started = true;
            BuildVisuals();
            Apply();
        }

        // ═══════════════ 판정 ═══════════════

        /// <summary>p(반경 radius 의 몸)가 이 등명기 빛 안에 있는가. 켜져 있어야 하고, 벽에 가리면 안 된다.</summary>
        public bool Illuminates(Vector2 p, float radius)
        {
            if (!on || beam == null)
            {
                return false;
            }

            Vector2 o = Origin;
            Vector2 to = p - o;
            float d = to.magnitude;
            if (d > Range + radius || d < 0.01f)
            {
                return d < 0.01f;
            }

            float slack = Mathf.Atan2(radius, d) * Mathf.Rad2Deg;
            if (Vector2.Angle(Direction, to) > JudgeHalfAngle + slack)
            {
                return false;
            }

            return LabCombat.HasLineOfSight(o, p);
        }

        // ═══════════════ 조작 ═══════════════

        public void SetOn(bool value)
        {
            if (value && IsRebooting)
            {
                return;
            }

            if (on != value)
            {
                on = value;
                LabSfx.Play(value ? "checkpoint" : "flash_off", transform.position, 0.1f, 0.6f);
            }

            if (!value)
            {
                aiming = false;
            }

            Apply();
        }

        public void AimAt(Vector2 p)
        {
            if (pivot == null)
            {
                return;
            }

            Vector2 d = p - (Vector2)pivot.position;
            if (d.sqrMagnitude > 0.0001f)
            {
                pivot.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
        }

        /// <summary>보스 타격: 꺼지고, from 에서 멀어지는 쪽으로 twist 도만큼 틀어지고, 잠깐 재부팅.</summary>
        public void KnockOff(Vector2 from, float twist)
        {
            bool wasOn = on;
            on = false;
            aiming = false;
            rebootUntil = Time.time + RebootTime;
            if (pivot != null && twist != 0f)
            {
                Vector2 away = (Vector2)transform.position - from;
                float sign = Vector3.Cross(Direction, away).z >= 0f ? 1f : -1f;
                pivot.rotation *= Quaternion.Euler(0f, 0f, sign * twist);
            }

            Vector2 p = Origin;
            LabFx.Burst(p, new Color(1f, 0.85f, 0.4f, 1f), wasOn ? 10 : 5, 6f, 0.18f, 0.35f);
            LabFx.Spark(p, new Color(1f, 0.95f, 0.7f), 1.1f);
            LabSfx.Play("ricochet", p, 0.15f);
            if (wasOn)
            {
                LabSfx.Play("flash_off", p, 0.1f);
                LabFx.Text(p + Vector2.up * 1.2f, "LIGHT DOWN", new Color(1f, 0.8f, 0.4f), 1.6f, 0.9f);
            }

            LabCameraRig.Shake(0.15f, 0.15f); // 중간 흔들림 (등명기 타격)
            Apply();
        }

        /// <summary>꺼진 등명기에 파동이 스쳐 지나갈 때: 방향은 그대로, 잠깐 지직거림만.</summary>
        public void Flicker()
        {
            LabFx.Spark(Origin, new Color(0.8f, 0.7f, 1f), 0.6f);
        }

        public void ResetLight()
        {
            on = false;
            aiming = false;
            rebootUntil = 0f;
            wasHitting = false;
            if (pivot != null && started)
            {
                pivot.localRotation = startRotation;
            }

            Apply();
        }

        // ═══════════════ 전체 (보스/디버그) ═══════════════

        public static void ResetAll()
        {
            for (int i = 0; i < All.Count; i++)
            {
                All[i].ResetLight();
            }
        }

        /// <summary>전부 켜기/끄기. aim 이 주어지면 그쪽을 겨눈다 (Debug: Searchlights All ON).</summary>
        public static void SetAll(bool value, Vector2? aim)
        {
            for (int i = 0; i < All.Count; i++)
            {
                LabSearchlight s = All[i];
                if (value)
                {
                    s.rebootUntil = 0f;
                    if (aim.HasValue)
                    {
                        s.AimAt(aim.Value);
                    }
                }

                s.SetOn(value);
            }
        }

        public static int CountOn()
        {
            int n = 0;
            for (int i = 0; i < All.Count; i++)
            {
                if (All[i].on)
                {
                    n++;
                }
            }

            return n;
        }

        // ═══════════════ 매 프레임 ═══════════════

        private void Update()
        {
            Vector2 player = LabCombat.PlayerPos;
            bool near = LabCombat.PlayerAlive && Vector2.Distance(player, transform.position) <= InteractRange;
            if (!near && aiming)
            {
                aiming = false; // 멀어지면 그 방향으로 고정
                LabSfx.Play("pickup", transform.position, 0.1f, 0.3f);
            }

            if (near && Input.GetKeyDown(KeyCode.E))
            {
                if (IsRebooting)
                {
                    LabFx.Text((Vector2)transform.position + Vector2.up * 1.4f, "REBOOTING", new Color(1f, 0.6f, 0.3f), 1.4f, 0.6f);
                }
                else if (!on)
                {
                    SetOn(true);
                    BeginAim();
                }
                else if (aiming)
                {
                    aiming = false;
                    LabSfx.Play("pickup", transform.position, 0.1f, 0.4f);
                }
                else
                {
                    BeginAim();
                    LabSfx.Play("pickup", transform.position, 0.1f, 0.4f);
                }
            }

            if (cam == null)
            {
                cam = Camera.main;
            }

            Vector2 mouse = cam != null ? (Vector2)cam.ScreenToWorldPoint(Input.mousePosition) : player;
            if (aiming && pivot != null)
            {
                if (!aimFollow && (Input.mousePosition - aimMouseStart).sqrMagnitude > 12f * 12f)
                {
                    aimFollow = true;
                }

                Vector2 d = mouse - (Vector2)pivot.position;
                if (aimFollow && d.sqrMagnitude > 0.04f)
                {
                    float want = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                    // 약한 스냅: 커서가 보스 몸 근처를 가리키면 보스 중심 쪽으로 끌린다 (커서는 직접 맞춰야 함)
                    if (SnapTarget.HasValue)
                    {
                        Vector2 tb = SnapTarget.Value - (Vector2)pivot.position;
                        float slack = Mathf.Atan2(SnapRadius, Mathf.Max(0.5f, tb.magnitude)) * Mathf.Rad2Deg;
                        float toBoss = Mathf.Atan2(tb.y, tb.x) * Mathf.Rad2Deg;
                        if (tb.magnitude <= Range && Mathf.Abs(Mathf.DeltaAngle(want, toBoss)) <= SnapAngle + slack)
                        {
                            want = toBoss;
                        }
                    }

                    Quaternion target = Quaternion.Euler(0f, 0f, want - 90f);
                    pivot.rotation = Quaternion.RotateTowards(pivot.rotation, target, aimTurnSpeed * Time.deltaTime);
                }
            }

            // 보스에 닿는 순간 확인
            if (HittingBoss && !wasHitting && on)
            {
                LabSfx.Play("pickup", Origin, 0.05f, 0.7f);
                if (aiming || Vector2.Distance(player, transform.position) < 4f)
                {
                    LabFx.Text(Origin + Vector2.up * 1.3f, "ON TARGET", new Color(1f, 0.9f, 0.4f), 1.5f, 0.7f);
                }
            }

            wasHitting = HittingBoss && on;
            UpdateVisuals(mouse);
            UpdatePrompt(near);
            Apply();
        }

        private void BeginAim()
        {
            aiming = true;
            aimFollow = false;
            aimMouseStart = Input.mousePosition;
        }

        private void UpdatePrompt(bool near)
        {
            if (prompt == null)
            {
                return;
            }

            bool show = near || aiming;
            if (prompt.gameObject.activeSelf != show)
            {
                prompt.gameObject.SetActive(show);
            }

            if (!show)
            {
                return;
            }

            string t = IsRebooting ? "REBOOTING..." : !on ? "[E] SEARCHLIGHT ON" : aiming ? "AIM WITH MOUSE   [E] LOCK" : "[E] RE-AIM";
            if (prompt.text != t)
            {
                prompt.text = t;
            }
        }

        // ═══════════════ 그림 ═══════════════

        private void BuildVisuals()
        {
            if (pivot == null || beam == null)
            {
                return;
            }

            GameObject g = new GameObject("BeamShaft");
            g.transform.SetParent(beam.transform, false);
            beamSprite = g.AddComponent<SpriteRenderer>();
            beamSprite.sprite = BeamWedge();
            beamSprite.sharedMaterial = LabFxArt.Unlit;
            beamSprite.sortingLayerName = "Environment";
            beamSprite.sortingOrder = 4;
            float len = Range;
            float halfW = len * Mathf.Tan(JudgeHalfAngle * Mathf.Deg2Rad);
            float spriteHalfW = 32.5f / 128f;
            g.transform.localScale = new Vector3(halfW / spriteHalfW, len, 1f);

            GameObject r = new GameObject("AimReticle");
            r.transform.SetParent(transform, false);
            reticle = r.AddComponent<SpriteRenderer>();
            reticle.sprite = LabFxArt.Ring;
            reticle.sharedMaterial = LabFxArt.Unlit;
            reticle.sortingLayerName = LabFx.FxLayer;
            reticle.sortingOrder = 90;
            r.transform.localScale = new Vector3(0.55f, 0.55f, 1f);
            reticle.enabled = false;
        }

        /// <summary>33x64 픽셀 쐐기 (아래 = 렌즈). 4단계로 끊긴 알파 → 저해상도 탐조등 느낌.</summary>
        private static Sprite BeamWedge()
        {
            if (beamWedge != null)
            {
                return beamWedge;
            }

            const int w = 65, h = 128;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < h; y++)
            {
                float k = y / (float)(h - 1);
                float hw = 1.2f + k * 31.3f;
                float along = Mathf.Pow(1f - k, 0.7f);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x - 32f);
                    float a = 0f;
                    if (dx <= hw)
                    {
                        float edge = dx / hw;
                        a = along * (edge < 0.3f ? 1f : edge < 0.7f ? 0.6f : 0.3f);
                        a = Mathf.Round(a * 4f) / 4f; // 계단식
                        if (((x + y) & 1) == 0 && edge > 0.85f)
                        {
                            a *= 0.5f; // 가장자리 디더
                        }
                    }

                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            t.Apply();
            beamWedge = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), 128f, 0, SpriteMeshType.FullRect);
            beamWedge.name = "SearchlightBeam";
            return beamWedge;
        }

        private void UpdateVisuals(Vector2 mouse)
        {
            bool hitting = HittingBoss && on;
            if (beamSprite != null)
            {
                bool rebootSpark = IsRebooting && Random.value < 0.06f;
                beamSprite.enabled = on || rebootSpark;
                float flick = 0.92f + 0.08f * Mathf.Sin(Time.time * 23f + transform.position.x);
                Color c = hitting ? new Color(1f, 0.86f, 0.5f, 0.17f * flick)
                    : aiming ? new Color(1f, 0.96f, 0.85f, 0.09f)
                    : new Color(0.9f, 0.92f, 0.95f, 0.055f);
                if (rebootSpark)
                {
                    c.a = 0.05f;
                }

                beamSprite.color = c;
            }

            if (reticle != null)
            {
                reticle.enabled = aiming;
                if (aiming)
                {
                    reticle.transform.position = new Vector3(mouse.x, mouse.y, 0f);
                    float pulse = 0.5f + 0.08f * Mathf.Sin(Time.time * 10f);
                    reticle.transform.localScale = new Vector3(pulse, pulse, 1f);
                    reticle.color = hitting ? new Color(1f, 0.9f, 0.35f, 0.9f) : new Color(1f, 1f, 1f, 0.55f);
                }
            }

            // 보스 몸에 닿은 자리: 작은 빛 입자 (노출 효과)
            if (hitting)
            {
                moteT -= Time.deltaTime;
                if (moteT <= 0f)
                {
                    moteT = 0.07f;
                    Vector2 hp = HitPoint + Random.insideUnitCircle * 0.35f;
                    LabFx.Spawn(LabFxArt.SoftDisc, hp, new Color(1f, 0.92f, 0.6f, 0.55f), 0.55f, 0.22f).endScale = 0.1f;
                    if (Random.value < 0.25f)
                    {
                        LabFx.Spawn(LabFxArt.Spark, hp, new Color(1f, 0.97f, 0.8f, 0.9f), 0.25f, 0.15f);
                    }
                }
            }
        }

        private void Apply()
        {
            if (beam != null)
            {
                bool rebootSpark = IsRebooting && Random.value < 0.06f;
                beam.enabled = on || rebootSpark;
                float k = HittingBoss && on ? 1.15f : 1f;
                beam.intensity = on ? beamIntensity * k * (0.94f + 0.06f * Mathf.Sin(Time.time * 23f)) : beamIntensity * 0.3f;
            }

            if (lens != null)
            {
                lens.color = on ? (HittingBoss ? new Color(1f, 0.9f, 0.5f, 1f) : new Color(1f, 0.96f, 0.8f, 1f)) : new Color(0.3f, 0.3f, 0.32f, 1f);
            }

            if (status != null)
            {
                status.color = IsRebooting ? (Mathf.Repeat(Time.time * 6f, 1f) < 0.5f ? new Color(1f, 0.45f, 0.1f) : new Color(0.3f, 0.1f, 0.05f))
                    : on ? (HittingBoss ? new Color(1f, 0.9f, 0.3f) : new Color(0.4f, 1f, 0.5f))
                    : new Color(0.35f, 0.12f, 0.1f);
            }
        }
    }
}
