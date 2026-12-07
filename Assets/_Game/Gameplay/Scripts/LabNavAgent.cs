using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 경로 따라가기 + 근거리 조향 (적 공용). 이동 자체는 하지 않고 "어느 쪽으로 가라"만 돌려준다.
    ///   - 목표까지 격자상 직선이 열려 있으면 바로 그쪽 (A* 안 함)
    ///   - 막혀 있으면 LabNavGrid A* 경로의 다음 지점
    ///   - 다시 계산: 일정 간격(0.5~0.8초, 개체마다 엇갈림) / 목표가 크게 이동 / 문 상태 변경 / 막힘
    ///   - 막힘 복구: 0.45초 동안 거의 못 움직이면 경로 재계산 + 짧게 옆걸음
    ///   - 분리: 근처 다른 에이전트에게서 살짝 멀어지는 힘 (강하게 밀어내지 않음)
    /// 사용하는 쪽: Husk(LabMobBrain → Monster.m_direction), Spitter(LabSpitter → Rigidbody velocity).
    /// </summary>
    public class LabNavAgent : MonoBehaviour
    {
        public static readonly List<LabNavAgent> All = new List<LabNavAgent>();

        [SerializeField] private float separationRadius = 0.95f;
        [SerializeField] private float separationWeight = 0.55f;

        private readonly List<Vector2> path = new List<Vector2>();
        private int pathIndex;
        private Vector2 pathGoal = new Vector2(99999f, 99999f);
        private int pathVersion = -1;
        private float nextRepath;
        private float lastProgressCheck;
        private Vector2 lastProgressPos;
        private float sidestepUntil;
        private Vector2 sidestep;
        private bool direct;
        private bool noPath;
        private float lastSteerTime = -1f;

        /// <summary>분리 반경 (스피터는 서로 더 멀리 떨어지도록 크게 준다).</summary>
        public float SeparationRadius { get { return separationRadius; } set { separationRadius = Mathf.Max(0.3f, value); } }

        // ── Debug 조회 ──
        public IList<Vector2> Path { get { return path; } }
        public int PathIndex { get { return pathIndex; } }
        public Vector2 Destination { get; private set; }
        public bool HasDestination { get; private set; }
        public bool IsDirect { get { return direct; } }
        public bool IsStuck { get { return Time.time < sidestepUntil; } }
        /// <summary>목표까지 갈 길이 없음 (닫힌 문 앞 등) → 가장 가까운 곳에서 대기.</summary>
        public bool IsBlocked { get { return noPath && !direct; } }
        public float LastRepathTime { get; private set; }
        public int RepathCount { get; private set; }
        public int StuckCount { get; private set; }
        /// <summary>사용하는 쪽이 채우는 상태 문자열 (CHASE / ATTACK / RETREAT …). Debug 표시용.</summary>
        public string StateLabel { get; set; }

        private void OnEnable()
        {
            All.Add(this);
            nextRepath = Time.time + Random.Range(0f, 0.4f);
        }

        private void OnDisable()
        {
            All.Remove(this);
            HasDestination = false;
        }

        public void Stop()
        {
            HasDestination = false;
            path.Clear();
        }

        /// <summary>
        /// goal 로 가기 위한 단위 방향 (도착했으면 zero). 분리 힘 포함.
        /// arrive: 이 거리 안이면 도착으로 본다.
        /// detectStuck: false 면 막힘 복구를 하지 않는다 (제자리 옆걸음처럼 멈춰도 괜찮은 이동).
        /// </summary>
        public Vector2 Steer(Vector2 goal, float arrive = 0.15f, bool detectStuck = true)
        {
            Vector2 pos = transform.position;
            Destination = goal;
            HasDestination = true;

            // 한동안 조향하지 않았으면(공격 예비동작/정지/Freeze) 막힘 판정 기준을 새로 잡는다 → 거짓 '막힘' 방지
            if (Time.time - lastSteerTime > 0.25f)
            {
                lastProgressCheck = Time.time;
                lastProgressPos = pos;
            }

            lastSteerTime = Time.time;

            Vector2 dir;
            if ((goal - pos).sqrMagnitude <= arrive * arrive)
            {
                dir = Vector2.zero;
                path.Clear();
            }
            else if (!LabNavGrid.Ready)
            {
                dir = (goal - pos).normalized;
                direct = true;
            }
            else
            {
                dir = PathDirection(pos, goal);
            }

            // 막힘 복구 (원하는 이동이 있는데 진척이 없을 때)
            if (dir.sqrMagnitude > 0.01f && detectStuck)
            {
                CheckProgress(pos, dir);
            }
            else
            {
                lastProgressCheck = Time.time;
                lastProgressPos = pos;
            }

            if (Time.time < sidestepUntil)
            {
                dir = (dir + sidestep * 1.2f).normalized;
            }

            Vector2 sep = Separation(pos);
            if (dir.sqrMagnitude > 0.01f)
            {
                dir = (dir + sep * separationWeight).normalized;
            }
            else if (sep.sqrMagnitude > 0.04f)
            {
                dir = sep.normalized * 0.4f; // 멈춰 있어도 완전히 겹쳐 있으면 살짝 비켜선다
            }

            return dir;
        }

        private Vector2 PathDirection(Vector2 pos, Vector2 goal)
        {
            // 바로 갈 수 있으면 A* 생략
            if (LabNavGrid.LineClear(pos, goal))
            {
                direct = true;
                noPath = false;
                path.Clear();
                return (goal - pos).normalized;
            }

            direct = false;
            // 길이 없을 때도 매 프레임 A* 를 돌리지 않는다 (간격/문 변경/목표 이동 때만)
            bool needRepath = (path.Count == 0 && !noPath)
                || Time.time >= nextRepath
                || pathVersion != LabNavGrid.Version
                || (goal - pathGoal).sqrMagnitude > 1.5f * 1.5f;
            if (needRepath)
            {
                Repath(pos, goal);
            }

            if (path.Count == 0)
            {
                // 경로 없음(닫힌 문 너머 등): 이미 갈 수 있는 가장 가까운 곳 → 벽/문에 밀지 않고 대기
                return Vector2.zero;
            }

            // 웨이포인트 도착 처리 + 다음 점이 보이면 건너뛰기 (한 프레임에 하나만 검사)
            while (pathIndex < path.Count - 1 && (path[pathIndex] - pos).sqrMagnitude < 0.3f * 0.3f)
            {
                pathIndex++;
            }

            if (pathIndex < path.Count - 1 && LabNavGrid.LineClear(pos, path[pathIndex + 1]))
            {
                pathIndex++;
            }

            Vector2 to = path[pathIndex] - pos;
            return to.sqrMagnitude > 0.0001f ? to.normalized : Vector2.zero;
        }

        private void Repath(Vector2 pos, Vector2 goal)
        {
            LabNavGrid.FindPath(pos, goal, path);
            noPath = path.Count == 0;
            pathIndex = 0;
            pathGoal = goal;
            pathVersion = LabNavGrid.Version;
            nextRepath = Time.time + Random.Range(0.5f, 0.8f);
            LastRepathTime = Time.time;
            RepathCount++;
        }

        private void CheckProgress(Vector2 pos, Vector2 dir)
        {
            if (Time.time - lastProgressCheck < 0.45f)
            {
                return;
            }

            float moved = (pos - lastProgressPos).magnitude;
            lastProgressCheck = Time.time;
            lastProgressPos = pos;
            if (moved < 0.12f && !LabDebugFlags.FreezeAI)
            {
                // 문틀/모서리/다른 적에 걸림 → 옆으로 비키고 경로를 다시
                StuckCount++;
                Vector2 side = new Vector2(-dir.y, dir.x);
                if (!LabNavGrid.Walkable(pos + side * 0.6f) || Random.value < 0.5f)
                {
                    side = -side;
                }

                sidestep = side;
                sidestepUntil = Time.time + 0.35f;
                nextRepath = 0f;
            }
        }

        private Vector2 Separation(Vector2 pos)
        {
            Vector2 push = Vector2.zero;
            float r2 = separationRadius * separationRadius;
            for (int i = 0; i < All.Count; i++)
            {
                LabNavAgent o = All[i];
                if (o == this)
                {
                    continue;
                }

                Vector2 d = pos - (Vector2)o.transform.position;
                float m2 = d.sqrMagnitude;
                if (m2 >= r2)
                {
                    continue;
                }

                if (m2 < 0.0001f)
                {
                    // 완전히 같은 점: 개체마다 다른 방향으로
                    float a = (GetInstanceID() & 1023) * 0.37f;
                    push += new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    continue;
                }

                float m = Mathf.Sqrt(m2);
                push += d / m * (1f - m / separationRadius);
            }

            return Vector2.ClampMagnitude(push, 1f);
        }
    }
}
