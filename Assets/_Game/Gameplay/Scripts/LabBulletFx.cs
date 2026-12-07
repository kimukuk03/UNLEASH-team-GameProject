using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 총알 연출 (LabBullet.prefab = Bullet.prefab 의 Variant 에 붙는다. Bullet.cs 는 그대로).
    ///   - 벽/문(Wall 레이어, 트리거 아님)에 맞으면: 하얀 섬광 + 주황 불똥 + 회색 먼지 + 작은 그을음
    ///   - 적(태그 Monster)에 맞으면: 각 적 스크립트(ILabBulletReceiver)가 피/산성/보호막 연출을 한다 → 여기서는 짧은 섬광만
    /// 맞은 판정은 Bullet.cs 와 같은 규칙을 쓴다 (같은 프레임에 Bullet 이 자신을 Destroy).
    /// </summary>
    public class LabBulletFx : MonoBehaviour
    {
        private static int wallLayer = -2;
        private bool done;

        private void OnTriggerEnter2D(Collider2D col)
        {
            if (done)
            {
                return;
            }

            if (wallLayer == -2)
            {
                wallLayer = LayerMask.NameToLayer("Wall");
            }

            Vector2 dir = transform.right;
            Vector2 p = transform.position;
            if (col.CompareTag("Monster"))
            {
                done = true;
                LabFx.Spark(p, new Color(1f, 0.9f, 0.75f, 0.9f), 0.35f);
                return;
            }

            if (wallLayer >= 0 && !col.isTrigger && col.gameObject.layer == wallLayer)
            {
                done = true;
                // 벽 표면 근처로 당겨서 (총알이 벽 안쪽까지 들어간 프레임 보정)
                Vector2 hit = col.ClosestPoint(p - dir * 0.3f);
                Vector2 n = (hit - (p - dir * 0.3f)).sqrMagnitude > 0.0001f ? -(hit - (p - dir * 0.3f)).normalized : -dir;
                Vector2 at = hit + n * 0.05f;
                LabFx.Spark(at, new Color(1f, 0.95f, 0.8f, 1f), 0.45f);
                LabFx.Burst(at, new Color(1f, 0.62f, 0.25f, 1f), 3, 4.5f, 0.08f, 0.18f);
                LabFx.Burst(at, new Color(0.55f, 0.55f, 0.6f, 0.7f), 3, 1.2f, 0.14f, 0.35f);
                LabFx.Splat(hit, new Color(0.05f, 0.05f, 0.06f, 0.55f), 0.22f, 6f);
                LabFx.LightPulse(at, new Color(1f, 0.8f, 0.5f), 1.1f, 0.7f, 0.08f);
                LabSfx.Play("ricochet", at, 0.2f, 0.45f);
            }
        }
    }
}
