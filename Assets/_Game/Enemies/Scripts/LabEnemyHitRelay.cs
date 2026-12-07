using UnityEngine;

namespace Unleash.Enemies
{
    public interface ILabBulletReceiver
    {
        void OnBulletHit(Bullet bullet, Vector2 point, Collider2D hitCollider);
    }

    /// <summary>
    /// 적의 피격 콜라이더(태그 Monster, 트리거)에 붙어서 총알 충돌을 부모 적 스크립트로 전달한다.
    /// (Bullet.cs 는 태그 Monster 에 닿으면 스스로 사라진다 → 여기서는 피해/이펙트만 처리)
    /// </summary>
    public class LabEnemyHitRelay : MonoBehaviour
    {
        private ILabBulletReceiver receiver;
        private Collider2D self;

        private void Awake()
        {
            receiver = GetComponentInParent<ILabBulletReceiver>();
            self = GetComponent<Collider2D>();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (receiver == null || !other.CompareTag("Bullet"))
            {
                return;
            }

            Bullet b = other.GetComponent<Bullet>();
            if (b != null)
            {
                receiver.OnBulletHit(b, other.transform.position, self);
            }
        }
    }
}
