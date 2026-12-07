using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 안전 구역(휴게실/보안실/보스 전실) 체크포인트.
    /// 처음 들어오면 리스폰 지점으로 저장하고 체력을 회복한다 (휴식 공간의 기계적 의미).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class LabCheckpoint : MonoBehaviour
    {
        [SerializeField] private Transform respawnPoint;
        [SerializeField] private bool healOnFirstVisit = true;
        [SerializeField] private string label = "SAFE ROOM";
        [SerializeField] private Light2D indicator;

        private bool visited;

        /// <summary>마지막으로 저장된 체크포인트 이름 (Debug 표시용).</summary>
        public static string CurrentLabel { get; private set; }

        public Vector3 RespawnPosition { get { return respawnPoint != null ? respawnPoint.position : transform.position; } }

        public string Label { get { return label; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            CurrentLabel = "START";
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!other.CompareTag("Player"))
            {
                return;
            }

            LabPlayerVitals v = LabCombat.Vitals;
            if (v == null || !v.IsAlive)
            {
                return;
            }

            Vector3 p = respawnPoint != null ? respawnPoint.position : transform.position;
            bool newPoint = (v.RespawnPoint - p).sqrMagnitude > 0.01f;
            v.SetRespawnPoint(p);
            CurrentLabel = label;

            if (!visited)
            {
                visited = true;
                if (healOnFirstVisit)
                {
                    v.HealFull();
                }

                LabHud.Toast(label + "  -  CHECKPOINT" + (healOnFirstVisit ? "  (HP RESTORED)" : ""), new Color(0.55f, 1f, 0.7f), 2.8f);
                LabSfx.Play("checkpoint", transform.position, 0f);
                if (indicator != null)
                {
                    indicator.color = new Color(0.45f, 1f, 0.6f);
                }
            }
            else if (newPoint)
            {
                LabHud.Toast("CHECKPOINT", new Color(0.55f, 1f, 0.7f), 1.5f);
            }
        }
    }
}
