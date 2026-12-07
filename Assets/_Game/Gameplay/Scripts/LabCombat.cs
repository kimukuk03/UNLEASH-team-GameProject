using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 연구소 프로토타입 전투 공용 API.
    /// - 플레이어 위치/생존 조회, 플레이어 피해, 벽 시야(Line of Sight) 검사.
    /// - 기존 팀 스크립트(PlayerMover/PlayerHealth/Monster 등)는 건드리지 않고, 여기서 감싸서 사용한다.
    /// </summary>
    public static class LabCombat
    {
        private static LabPlayerVitals vitals;
        private static int wallMask = -1;
        private static readonly RaycastHit2D[] hits = new RaycastHit2D[4];
        private static ContactFilter2D wallFilter;

        public static LabPlayerVitals Vitals
        {
            get
            {
                if (vitals == null)
                {
                    vitals = Object.FindObjectOfType<LabPlayerVitals>();
                }

                return vitals;
            }
        }

        public static Transform Player { get { return Vitals != null ? Vitals.transform : null; } }

        public static Vector2 PlayerPos { get { return Player != null ? (Vector2)Player.position : Vector2.zero; } }

        public static Vector2 PlayerVelocity { get { return Vitals != null ? Vitals.Velocity : Vector2.zero; } }

        public static bool PlayerAlive { get { return Vitals != null && Vitals.IsAlive; } }

        /// <summary>적 AI 가 플레이어를 노려도 되는가 (살아 있음 + Debug 의 "Aggro OFF" 가 아님).</summary>
        public static bool PlayerTargetable { get { return PlayerAlive && !LabDebugFlags.NoAggro; } }

        public static int WallMask
        {
            get
            {
                if (wallMask == -1)
                {
                    int l = LayerMask.NameToLayer("Wall");
                    wallMask = l >= 0 ? 1 << l : 0;
                    wallFilter = new ContactFilter2D();
                    wallFilter.useTriggers = false;
                    wallFilter.SetLayerMask(wallMask);
                }

                return wallMask;
            }
        }

        /// <summary>순간 피해 (무적 시간/대시 무적 적용). 실제로 맞았으면 true. label 은 피해 로그용 이름.</summary>
        public static bool DamagePlayer(float damage, Vector2 source, float knockback = 0f, string label = null)
        {
            return Vitals != null && Vitals.TryDamage(damage, source, knockback, label);
        }

        /// <summary>지속 피해 (산성 웅덩이 등). 무적 시간을 만들지 않는다.</summary>
        public static void DotPlayer(float damage, string label = "Acid Tick")
        {
            if (Vitals != null)
            {
                Vitals.ApplyDot(damage, label);
            }
        }

        /// <summary>a → b 사이에 Wall 레이어(트리거 아님) 콜라이더가 없으면 true.</summary>
        public static bool HasLineOfSight(Vector2 a, Vector2 b)
        {
            if (WallMask == 0)
            {
                return true;
            }

            return Physics2D.Linecast(a, b, wallFilter, hits) == 0;
        }

        /// <summary>from 에서 to 로 가다가 벽에 막히면 벽 바로 앞 지점을 돌려준다.</summary>
        public static Vector2 ClampToOpen(Vector2 from, Vector2 to, float padding = 0.35f)
        {
            if (WallMask == 0)
            {
                return to;
            }

            int n = Physics2D.Linecast(from, to, wallFilter, hits);
            if (n == 0)
            {
                return to;
            }

            Vector2 dir = (to - from).normalized;
            return hits[0].point - dir * padding;
        }

        // ── 적 등록 (보스 리셋/플레이어 사망 처리 등에서 사용) ──
        public static readonly List<GameObject> TransientObjects = new List<GameObject>();

        /// <summary>플레이어 사망/리스폰 때 같이 정리할 임시 오브젝트 (텔레그래프, 투사체 등).</summary>
        public static void RegisterTransient(GameObject go)
        {
            TransientObjects.Add(go);
        }

        public static void ClearTransients()
        {
            for (int i = 0; i < TransientObjects.Count; i++)
            {
                if (TransientObjects[i] != null)
                {
                    Object.Destroy(TransientObjects[i]);
                }
            }

            TransientObjects.Clear();
        }
    }

    /// <summary>LabEncounter / 웨이브가 적의 감지 반경을 키울 때 호출되는 인터페이스 (Monster 외의 새 적용).</summary>
    public interface ILabAggro
    {
        void SetAggroRadius(float radius);
    }
}
