using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 일정 시간 뒤 스스로 사라진다.
    /// LabMob 의 Monster.m_bullet 에 들어가는 "공격 토큰"으로 사용: Monster 는 공격 상태가 되려면 m_bullet 이 필요하고,
    /// 이 토큰이 살아 있는 동안은 다음 토큰을 만들지 않는다. 실제 할퀴기 피해/연출은 LabMobCombat 이 담당.
    /// </summary>
    public class LabAutoDestroy : MonoBehaviour
    {
        [SerializeField] private float lifetime = 0.6f;

        private void Start()
        {
            Destroy(gameObject, lifetime);
        }
    }
}
