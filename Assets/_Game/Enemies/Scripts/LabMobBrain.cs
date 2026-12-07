using System.Collections;
using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 근접 적(Husk = LabMob) 이동 두뇌. Monster.cs 는 수정하지 않는다.
    ///
    /// 기존 구조: MobController 가 0.1초마다 Monster.m_direction 을 "플레이어 쪽 직선"으로 덮어쓰고,
    ///           Monster 는 CHASE 상태일 때 m_direction 으로 이동 → 문틀/코너/다른 적에 박힘.
    /// 바꾼 점:  Start 다음 프레임에 MobController.RemoveMonster(공개 API)로 직선 조향만 빼고,
    ///           이 스크립트가 m_direction(공개 필드)을 길찾기 방향으로 채운다.
    ///           상태 판정(감지/공격 범위 트리거), 공격 타이밍, 피격/사망은 원래 Monster 그대로.
    /// 행동:
    ///   - 플레이어까지 길이 열려 있으면 직접, 막혀 있으면 A* 우회 (LabNavAgent)
    ///   - 플레이어 근처(4.5 이내)에서는 개체마다 다른 각도의 "자리"로 접근 → 한 점에 몰리지 않고 살짝 퍼짐
    ///   - 플레이어 위치를 0.2초 간격으로만 갱신 (완벽한 추적 X, 대시로 따돌릴 여지)
    ///   - Debug: FreezeAI 면 정지. NoAggro/감지 밖이면 Monster 가 IDLE 이라 움직이지 않는다.
    /// LabNavGrid 를 만들 수 없는 씬에서는 아무것도 바꾸지 않는다 (MobController 직선 추적 유지).
    /// </summary>
    [RequireComponent(typeof(Monster))]
    [RequireComponent(typeof(LabNavAgent))]
    public class LabMobBrain : MonoBehaviour
    {
        [SerializeField] private float trackInterval = 0.2f;
        [SerializeField] private float slotRadius = 1.9f;
        [SerializeField] private float slotStartDistance = 5f;

        private Monster monster;
        private LabNavAgent agent;
        private LabMobCombat combat;
        private bool active;
        private Vector2 trackedPlayer;
        private float nextTrack;
        private float slotAngle;

        public bool Active { get { return active; } }

        private void Awake()
        {
            monster = GetComponent<Monster>();
            agent = GetComponent<LabNavAgent>();
            combat = GetComponent<LabMobCombat>();
            // 개체마다 고정된 자리 각도 (0, ±50, ±100) → 같은 방향에서 와도 플레이어 옆/대각선으로 갈라진다
            int k = (GetInstanceID() & 0x7fffffff) % 5;
            slotAngle = k == 0 ? 0f : (k % 2 == 1 ? 1f : -1f) * 50f * ((k + 1) / 2);
            agent.SeparationRadius = 1.05f;
        }

        private IEnumerator Start()
        {
            // Monster.Start(MobController.AddMonster) 이후에 빼야 한다
            yield return null;
            if (!LabNavGrid.Ready || monster == null)
            {
                yield break;
            }

            MobController mc = GetComponentInParent<MobController>();
            if (mc != null)
            {
                mc.RemoveMonster(monster);
            }

            active = true;
        }

        private void Update()
        {
            if (!active || monster == null || (combat != null && combat.IsDead))
            {
                return;
            }

            if (LabDebugFlags.FreezeAI)
            {
                monster.m_direction = Vector3.zero;
                agent.StateLabel = "FROZEN";
                return;
            }

            Vector2 pos = transform.position;
            if (Time.time >= nextTrack || LabCombat.Player == null)
            {
                nextTrack = Time.time + trackInterval;
                trackedPlayer = LabCombat.PlayerPos;
            }

            switch (monster.m_state)
            {
                case MONSTERSTATE.CHASE:
                    Vector2 goal = ChooseGoal(pos);
                    Vector2 dir = agent.Steer(goal, 0.2f);
                    monster.m_direction = dir;
                    agent.StateLabel = agent.IsStuck ? "CHASE (unstuck)" : agent.IsBlocked ? "WAIT (blocked)" : (agent.IsDirect ? "CHASE" : "CHASE (path)");
                    break;

                case MONSTERSTATE.ATTACK:
                    // Monster 가 정지시킨다. 바라보는 방향만 플레이어로
                    monster.m_direction = (LabCombat.PlayerPos - pos).normalized;
                    agent.Stop();
                    agent.StateLabel = "ATTACK";
                    break;

                default:
                    monster.m_direction = Vector3.zero;
                    agent.Stop();
                    agent.StateLabel = "IDLE";
                    break;
            }
        }

        /// <summary>
        /// 멀리 있으면 플레이어, 가까우면 플레이어 둘레의 자기 자리.
        /// 자리 방향은 접근 구역에 들어올 때 한 번 정해서 고정 (매 프레임 다시 계산하면 계속 빙글빙글 돈다).
        /// 자리가 벽 안이거나 플레이어에서 안 보이면 플레이어로.
        /// </summary>
        private Vector2 ChooseGoal(Vector2 pos)
        {
            Vector2 player = trackedPlayer;
            Vector2 fromPlayer = pos - player;
            float dist = fromPlayer.magnitude;
            if (dist > slotStartDistance + 1f)
            {
                slotLocked = false;
            }

            if (dist > slotStartDistance || dist < 0.01f || Mathf.Approximately(slotAngle, 0f))
            {
                return player;
            }

            if (!slotLocked)
            {
                slotDir = Quaternion.Euler(0f, 0f, slotAngle) * (fromPlayer / dist);
                slotLocked = true;
            }

            Vector2 slot = player + slotDir * slotRadius;
            return LabNavGrid.Walkable(slot) && LabNavGrid.LineClear(player, slot) ? slot : player;
        }

        private bool slotLocked;
        private Vector2 slotDir;
    }
}
