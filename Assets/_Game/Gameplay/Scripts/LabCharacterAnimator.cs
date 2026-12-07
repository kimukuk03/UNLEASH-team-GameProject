using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 4방향 프레임 애니메이터 (Animator 없이 가볍게). 몸 렌더러 + 선택적 발광 오버레이 렌더러(같은 프레임 인덱스).
    /// 방향은 SetFacing(벡터)로, 클립은 Play(이름)으로 바꾼다. 위치/크기/색은 건드리지 않는다
    /// (넉백·흔들림·피격 점멸은 각 캐릭터 스크립트가 따로 처리).
    /// </summary>
    public class LabCharacterAnimator : MonoBehaviour
    {
        [SerializeField] private LabCharacterSkin skin;
        [SerializeField] private SpriteRenderer body;
        [Tooltip("발광/오버레이 (같은 클립 이름을 가진 다른 스킨). 비워도 된다.")]
        [SerializeField] private LabCharacterSkin overlaySkin;
        [SerializeField] private SpriteRenderer overlay;
        [SerializeField] private string defaultClip = "idle";

        private LabCharacterSkin.Clip clip;
        private LabCharacterSkin.Clip overlayClip;
        private float time;
        private LabFacing facing = LabFacing.Down;
        private int lastIndex = -1;

        public string Current { get { return clip != null ? clip.name : ""; } }
        public LabFacing Facing { get { return facing; } }
        public float ClipTime { get { return time; } }
        public SpriteRenderer Body { get { return body; } }
        public LabCharacterSkin Skin { get { return skin; } }
        public LabCharacterSkin OverlaySkin { get { return overlaySkin; } }
        public SpriteRenderer Overlay { get { return overlay; } }
        public int FrameIndex { get { return lastIndex; } }

        /// <summary>현재 클립에 해당 이름이 있는가 (스킨마다 클립 구성이 다를 수 있다).</summary>
        public bool Has(string clipName)
        {
            return skin != null && skin.Find(clipName) != null;
        }

        /// <summary>반복하지 않는 클립이 마지막 프레임에 도달했는가.</summary>
        public bool Finished
        {
            get { return clip != null && !clip.loop && time * clip.fps >= FrameCount(clip) - 0.001f; }
        }

        public void Setup(LabCharacterSkin newSkin, SpriteRenderer renderer, LabCharacterSkin glowSkin = null, SpriteRenderer glowRenderer = null)
        {
            skin = newSkin;
            body = renderer;
            overlaySkin = glowSkin;
            overlay = glowRenderer;
            clip = null;
            Play(defaultClip, true);
        }

        private void Awake()
        {
            if (body == null)
            {
                body = GetComponent<SpriteRenderer>();
            }

            Play(defaultClip, true);
        }

        public void Play(string clipName, bool restart = false)
        {
            if (skin == null)
            {
                return;
            }

            if (!restart && clip != null && clip.name == clipName)
            {
                return;
            }

            LabCharacterSkin.Clip c = skin.Find(clipName);
            if (c == null)
            {
                return;
            }

            clip = c;
            overlayClip = overlaySkin != null ? overlaySkin.Find(clipName) : null;
            time = 0f;
            lastIndex = -1;
            Apply();
        }

        public void SetFacing(LabFacing f)
        {
            facing = f;
        }

        /// <summary>방향 벡터 → 4방향 (대각선 근처에서 깜빡이지 않도록 현재 방향 우대).</summary>
        public void SetFacing(Vector2 dir)
        {
            facing = FacingFrom(dir, facing);
        }

        public static LabFacing FacingFrom(Vector2 dir, LabFacing current, float hysteresis = 0.2f)
        {
            float ax = Mathf.Abs(dir.x);
            float ay = Mathf.Abs(dir.y);
            if (ax < 0.0001f && ay < 0.0001f)
            {
                return current;
            }

            bool curHorizontal = current == LabFacing.Left || current == LabFacing.Right;
            bool horizontal = curHorizontal ? ax * (1f + hysteresis) >= ay : ax > ay * (1f + hysteresis);
            if (horizontal)
            {
                return dir.x < 0f ? LabFacing.Left : LabFacing.Right;
            }

            return dir.y < 0f ? LabFacing.Down : LabFacing.Up;
        }

        private void LateUpdate()
        {
            if (clip == null)
            {
                return;
            }

            time += Time.deltaTime;
            Apply();
        }

        private void Apply()
        {
            if (clip == null || body == null)
            {
                return;
            }

            bool flip;
            Sprite[] frames = clip.Get(facing, out flip);
            if (frames == null || frames.Length == 0)
            {
                return;
            }

            int n = frames.Length;
            int idx = (int)(time * clip.fps);
            idx = clip.loop ? idx % n : Mathf.Min(idx, n - 1);
            // 다른 스크립트(PlayerMover 의 flipX 등)가 같은 렌더러를 건드려도 매 프레임 덮어쓴다
            lastIndex = idx;
            body.sprite = frames[idx];
            body.flipX = flip;
            if (overlay != null)
            {
                Sprite[] o = overlayClip != null ? overlayClip.Get(facing, out flip) : null;
                overlay.sprite = o != null && o.Length > 0 ? o[Mathf.Min(idx, o.Length - 1)] : null;
                overlay.flipX = flip;
            }
        }

        private int FrameCount(LabCharacterSkin.Clip c)
        {
            bool f;
            Sprite[] s = c.Get(facing, out f);
            return s != null ? s.Length : 1;
        }
    }
}
