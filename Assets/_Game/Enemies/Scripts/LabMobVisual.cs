using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 근접 적(LabMob) 외형: 4방향 픽셀 캐릭터 "Husk" (LabCharacterAnimator).
    ///   방향 = Monster.m_direction (공개 필드, 읽기만), 클립 = Monster.m_state + LabMobCombat 공격 단계
    ///     IDLE → idle / CHASE → walk / 예비동작 → ready / 타격 → attack / 피격 → hurt
    /// Monster.cs / Script_TestMob_Sprite 는 그대로 (공격 타이밍은 숨겨진 기존 렌더러의 프레임 카운터가 계속 담당).
    /// 이전 외형(LabMobDirectionalSprite, M2 일러스트)을 대체한다.
    /// </summary>
    [RequireComponent(typeof(LabCharacterAnimator))]
    public class LabMobVisual : MonoBehaviour
    {
        private Monster monster;
        private LabMobCombat combat;
        private LabCharacterAnimator anim;
        private float hurtUntil;
        private int lastPhase;

        private void Awake()
        {
            monster = GetComponentInParent<Monster>();
            combat = GetComponentInParent<LabMobCombat>();
            anim = GetComponent<LabCharacterAnimator>();
        }

        public void OnHurt()
        {
            hurtUntil = Time.time + 0.18f;
        }

        private void Update()
        {
            if (monster == null || anim == null || (combat != null && combat.IsDead))
            {
                return;
            }

            Vector2 dir = monster.m_direction;
            int phase = combat != null ? combat.AttackPhase : 0;
            if (phase > 0 || monster.m_state == MONSTERSTATE.ATTACK)
            {
                // 공격 중에는 플레이어 쪽을 본다
                Vector2 to = LabCombat.PlayerPos - (Vector2)monster.transform.position;
                if (LabCombat.Player != null && to.sqrMagnitude > 0.01f)
                {
                    dir = to;
                }
            }

            anim.SetFacing(dir);

            if (phase == 2)
            {
                anim.Play("attack", lastPhase != 2);
            }
            else if (phase == 1)
            {
                anim.Play("ready");
            }
            else if (Time.time < hurtUntil)
            {
                anim.Play("hurt");
            }
            else if (monster.m_state == MONSTERSTATE.CHASE && monster.m_direction.sqrMagnitude > 0.04f)
            {
                anim.Play("walk");
            }
            else if (monster.m_state == MONSTERSTATE.ATTACK)
            {
                anim.Play("ready");
            }
            else
            {
                anim.Play("idle");
            }

            lastPhase = phase;
        }
    }
}
