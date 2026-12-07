using System.Collections;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 짧은 히트스톱 (보스 내려찍기 / 도약 착지 / 사망 전용). 실제 시간 기준으로 잠깐 시간을 거의 멈췄다가 원래 배율로 돌린다.
    /// 다른 코드가 바꾼 timeScale 은 덮어쓰지 않도록, 시작할 때 값을 저장해 두고 끝나면 그 값으로 되돌린다.
    /// </summary>
    public class LabHitStop : MonoBehaviour
    {
        private static LabHitStop instance;
        private float until;
        private float saved = 1f;
        private bool active;

        public static void Trigger(float realSeconds)
        {
            if (realSeconds <= 0f)
            {
                return;
            }

            if (instance == null)
            {
                GameObject go = new GameObject("LabHitStop");
                go.hideFlags = HideFlags.HideInHierarchy;
                instance = go.AddComponent<LabHitStop>();
            }

            instance.Begin(realSeconds);
        }

        private void Begin(float seconds)
        {
            until = Mathf.Max(until, Time.unscaledTime + Mathf.Min(seconds, 0.15f));
            if (!active)
            {
                active = true;
                saved = Time.timeScale;
                Time.timeScale = Mathf.Min(saved, 0.05f);
                StartCoroutine(Run());
            }
        }

        private IEnumerator Run()
        {
            while (Time.unscaledTime < until)
            {
                yield return null;
            }

            Time.timeScale = saved;
            active = false;
        }

        private void OnDestroy()
        {
            if (active)
            {
                Time.timeScale = saved;
            }
        }
    }
}
