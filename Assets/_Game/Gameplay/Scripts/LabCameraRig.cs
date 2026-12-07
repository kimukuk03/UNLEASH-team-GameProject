using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 메인 카메라 흔들림 + 줌 (기존 CameraFollow 는 그대로 두고 그 위에 얹는다).
    /// 오프셋(흔들림 + 초점 보정)은 항상 카메라에 적용된 채로 둔다 → Update 에서 마우스 조준(ScreenToWorldPoint)을 해도 화면과 일치.
    /// LateUpdate(실행 순서 1000)에서: CameraFollow 가 "오프셋이 섞인 위치"에서 보간한 몫을 계산해 빼고(base 복원), 새 오프셋을 더한다
    /// → 추적 보간이 흔들림/초점에 오염되지 않는다. (CameraFollow.speed 는 읽기만 한다)
    /// 초점(Focus): 보스방처럼 플레이어가 아닌 지점을 보여줘야 할 때, 같은 방식으로 "추적 위치 + 부드러운 보정"을 얹는다.
    ///   CameraFollow 는 계속 플레이어를 따라가고(원본 그대로), 보정만 SmoothDamp 로 천천히 바뀐다 → 멀미 없음.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class LabCameraRig : MonoBehaviour
    {
        private static LabCameraRig instance;

        private Camera cam;
        private Vector3 offset;
        private float trauma;
        private float traumaDecay = 1f;
        private float amplitude;
        private float baseSize;
        private float targetSize;
        private float zoomVel;
        private float zoomSmooth = 0.35f;

        // 초점 보정 (보스 카메라)
        private Vector3 bias;
        private Vector2 biasVel;
        private bool hasFocus;
        private Vector2 focus;
        private float focusSmooth = 0.45f;

        private CameraFollow follow;
        private Vector3 applied;   // 지난 프레임에 더해 둔 오프셋 (흔들림 + 초점)

        private void Awake()
        {
            instance = this;
            cam = GetComponent<Camera>();
            follow = GetComponent<CameraFollow>();
            baseSize = cam != null ? cam.orthographicSize : 6f;
            targetSize = baseSize;
        }

        private void LateUpdate()
        {
            // CameraFollow: p1 = Lerp(p0, player, a), p0 = base0 + applied → base1 = p1 - applied * (1 - a)
            float a = follow != null && follow.enabled && follow.target != null ? Mathf.Clamp01(Time.deltaTime * follow.speed) : 0f;
            transform.position -= applied * (1f - a);
            offset = Vector3.zero;

            if (cam != null && !Mathf.Approximately(cam.orthographicSize, targetSize))
            {
                cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, targetSize, ref zoomVel, zoomSmooth, 6f, Time.unscaledDeltaTime);
            }

            // 초점 보정: 추적 위치(플레이어) → 초점까지의 차이를 천천히 따라간다
            Vector2 want = hasFocus ? focus - (Vector2)transform.position : Vector2.zero;
            Vector2 b = Vector2.SmoothDamp(bias, want, ref biasVel, focusSmooth, 25f, Time.unscaledDeltaTime);
            bias = new Vector3(b.x, b.y, 0f);

            if (trauma > 0f)
            {
                trauma = Mathf.Max(0f, trauma - Time.deltaTime * traumaDecay);
                float k = trauma * trauma;
                offset = new Vector3((Mathf.PerlinNoise(Time.time * 30f, 0.1f) - 0.5f) * 2f, (Mathf.PerlinNoise(0.7f, Time.time * 30f) - 0.5f) * 2f, 0f) * amplitude * k;
            }

            applied = bias + offset;
            transform.position += applied;
        }

        public static void Shake(float amp, float duration)
        {
            if (instance == null)
            {
                return;
            }

            if (amp >= instance.amplitude * instance.trauma * instance.trauma)
            {
                instance.amplitude = amp;
                instance.trauma = 1f;
                instance.traumaDecay = 1f / Mathf.Max(0.05f, duration);
            }
        }

        public static void SetZoom(float size)
        {
            if (instance != null)
            {
                instance.targetSize = size;
            }
        }

        public static void ResetZoom()
        {
            if (instance != null)
            {
                instance.targetSize = instance.baseSize;
            }
        }

        /// <summary>줌 목표 + 부드러움(초). 보스 카메라가 상황별로 조금씩 바꾼다.</summary>
        public static void SetZoom(float size, float smoothSeconds)
        {
            if (instance != null)
            {
                instance.targetSize = size;
                instance.zoomSmooth = Mathf.Max(0.05f, smoothSeconds);
            }
        }

        public static float BaseSize { get { return instance != null ? instance.baseSize : 6f; } }
        public static float CurrentSize { get { return instance != null && instance.cam != null ? instance.cam.orthographicSize : 6f; } }
        public static float Aspect { get { return instance != null && instance.cam != null ? instance.cam.aspect : 16f / 9f; } }

        /// <summary>카메라 중심을 world 지점으로 (플레이어 추적 위에 부드럽게 얹음). smoothSeconds 가 클수록 느리게.</summary>
        public static void SetFocus(Vector2 world, float smoothSeconds)
        {
            if (instance != null)
            {
                instance.hasFocus = true;
                instance.focus = world;
                instance.focusSmooth = Mathf.Max(0.05f, smoothSeconds);
            }
        }

        /// <summary>초점 해제 → 다시 플레이어 중심으로 부드럽게 돌아간다.</summary>
        public static void ClearFocus()
        {
            if (instance != null)
            {
                instance.hasFocus = false;
                instance.focusSmooth = 0.6f;
            }
        }

        public static void Snap(Vector3 pos)
        {
            if (instance != null)
            {
                instance.offset = Vector3.zero;
                instance.applied = Vector3.zero;
                instance.bias = Vector3.zero;
                instance.biasVel = Vector2.zero;
                instance.transform.position = new Vector3(pos.x, pos.y, instance.transform.position.z);
            }
        }
    }
}
