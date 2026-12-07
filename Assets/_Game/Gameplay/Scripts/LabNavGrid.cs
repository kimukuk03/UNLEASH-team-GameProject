using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 적 길찾기용 가벼운 격자 A* (0.5 유닛 칸).
    ///
    /// - 씬에서 처음 쓰일 때 한 번만 만든다: Wall 레이어(트리거 아님) 충돌체를 적 반경만큼 부풀려 "막힌 칸"을 표시.
    /// - 문(LabDoor)은 정적 벽에서 빼고 "문 칸"으로 따로 기록 → 문 상태(StateChanged)만 보고 통과 여부를 정한다.
    ///   문이 열리고 닫혀도 격자를 다시 만들지 않는다. 대신 Version 이 올라가서 에이전트가 경로를 다시 계산한다.
    /// - 적 한 마리가 매 프레임 A* 를 돌리지 않는다: 에이전트(LabNavAgent)가 간격/목표 이동/막힘 때만 요청.
    /// - 탐색 노드 수에 상한이 있고, 상한에 걸리면 목표에 가장 가까웠던 칸까지의 경로를 준다.
    /// 다른 길찾기 패키지(NavMesh 2D 등)는 프로젝트에 없어서 직접 구현했다.
    /// </summary>
    public static class LabNavGrid
    {
        public const float Cell = 0.5f;
        /// <summary>벽에서 떨어져야 하는 거리 (적 몸 반경 ≈ 0.3).</summary>
        public const float Clearance = 0.28f;

        private static bool built;
        private static bool failed;
        private static int w, h;
        private static Vector2 origin;
        private static bool[] blocked;
        private static short[] doorOf;          // -1 = 문 아님
        private static readonly List<Component> doors = new List<Component>();
        private static readonly List<bool> doorOpen = new List<bool>();
        private static int version;

        // A* 작업 버퍼 (세대 번호로 매번 지우지 않음)
        private static float[] g;
        private static int[] parent;
        private static int[] seen;
        private static int[] closed;
        private static int stamp;
        private static int[] heap;
        private static float[] heapF;
        private static int heapCount;

        public static bool Ready { get { Ensure(); return built && !failed; } }
        public static int Version { get { return version; } }
        public static float BuildMs { get; private set; }
        public static int Width { get { return w; } }
        public static int Height { get { return h; } }
        public static int PathsThisSecond { get; private set; }
        private static int pathCounter;
        private static float counterReset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Invalidate();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene s, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                Invalidate();
            }
        }

        public static void Invalidate()
        {
            built = false;
            failed = false;
            doors.Clear();
            doorOpen.Clear();
            version++;
        }

        // ═══════════════ 만들기 ═══════════════

        private static void Ensure()
        {
            if (built || failed)
            {
                return;
            }

            float t0 = Time.realtimeSinceStartup;
            int wallMask = LabCombat.WallMask;
            if (wallMask == 0)
            {
                failed = true;
                return;
            }

            int wallLayer = LayerMask.NameToLayer("Wall");
            Collider2D[] all = Object.FindObjectsOfType<Collider2D>();
            Bounds b = new Bounds();
            bool any = false;
            foreach (Collider2D c in all)
            {
                if (c.gameObject.layer != wallLayer || c.isTrigger)
                {
                    continue;
                }

                if (!any)
                {
                    b = c.bounds;
                    any = true;
                }
                else
                {
                    b.Encapsulate(c.bounds);
                }
            }

            if (!any)
            {
                failed = true;
                return;
            }

            origin = new Vector2(Mathf.Floor(b.min.x) - 1f, Mathf.Floor(b.min.y) - 1f);
            w = Mathf.CeilToInt((b.max.x + 1f - origin.x) / Cell);
            h = Mathf.CeilToInt((b.max.y + 1f - origin.y) / Cell);
            int n = w * h;
            blocked = new bool[n];
            doorOf = new short[n];
            for (int i = 0; i < n; i++)
            {
                doorOf[i] = -1;
            }

            // 문 충돌체 모으기 (정적 벽 판정에서 제외)
            HashSet<Collider2D> doorCols = new HashSet<Collider2D>();
            List<List<BoxCollider2D>> doorBoxes = new List<List<BoxCollider2D>>();
            foreach (MonoBehaviour mb in Object.FindObjectsOfType<MonoBehaviour>())
            {
                if (!(mb is ILabNavDoor))
                {
                    continue;
                }

                List<BoxCollider2D> boxes = new List<BoxCollider2D>();
                foreach (BoxCollider2D bc in mb.GetComponentsInChildren<BoxCollider2D>(true))
                {
                    if (bc.gameObject.layer == wallLayer && !bc.isTrigger)
                    {
                        boxes.Add(bc);
                        doorCols.Add(bc);
                    }
                }

                if (boxes.Count == 0)
                {
                    continue;
                }

                ILabNavDoor nd = mb as ILabNavDoor;
                doors.Add(mb);
                doorOpen.Add(nd != null && nd.NavPassable);
                doorBoxes.Add(boxes);
                if (nd != null)
                {
                    int idx = doors.Count - 1;
                    nd.NavStateChanged += passable => SetDoor(idx, passable);
                }
            }

            // 정적 벽 (적 반경만큼 부풀림)
            ContactFilter2D filter = new ContactFilter2D();
            filter.useTriggers = false;
            filter.SetLayerMask(wallMask);
            Collider2D[] hits = new Collider2D[8];
            Vector2 size = new Vector2(Cell + Clearance * 2f, Cell + Clearance * 2f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int count = Physics2D.OverlapBox(Center(x, y), size, 0f, filter, hits);
                    for (int k = 0; k < count; k++)
                    {
                        if (!doorCols.Contains(hits[k]))
                        {
                            blocked[y * w + x] = true;
                            break;
                        }
                    }
                }
            }

            // 문 칸 (꺼진 충돌체도 크기는 Transform + BoxCollider2D 값으로 계산)
            for (int d = 0; d < doorBoxes.Count; d++)
            {
                foreach (BoxCollider2D bc in doorBoxes[d])
                {
                    Vector2 half = bc.size * 0.5f;
                    Vector2 p0 = bc.transform.TransformPoint(bc.offset - half);
                    Vector2 p1 = bc.transform.TransformPoint(bc.offset + half);
                    Vector2 mn = Vector2.Min(p0, p1) - Vector2.one * Clearance;
                    Vector2 mx = Vector2.Max(p0, p1) + Vector2.one * Clearance;
                    int x0 = Mathf.Max(0, Mathf.FloorToInt((mn.x - origin.x) / Cell));
                    int y0 = Mathf.Max(0, Mathf.FloorToInt((mn.y - origin.y) / Cell));
                    int x1 = Mathf.Min(w - 1, Mathf.FloorToInt((mx.x - origin.x) / Cell));
                    int y1 = Mathf.Min(h - 1, Mathf.FloorToInt((mx.y - origin.y) / Cell));
                    for (int y = y0; y <= y1; y++)
                    {
                        for (int x = x0; x <= x1; x++)
                        {
                            Vector2 c = Center(x, y);
                            if (c.x >= mn.x && c.x <= mx.x && c.y >= mn.y && c.y <= mx.y)
                            {
                                doorOf[y * w + x] = (short)d;
                            }
                        }
                    }
                }
            }

            g = new float[n];
            parent = new int[n];
            seen = new int[n];
            closed = new int[n];
            // 같은 칸이 더 좋은 비용으로 여러 번 들어갈 수 있으므로 여유 있게
            heap = new int[n * 4];
            heapF = new float[n * 4];
            stamp = 0;
            built = true;
            version++;
            BuildMs = (Time.realtimeSinceStartup - t0) * 1000f;
        }

        private static void SetDoor(int idx, bool passable)
        {
            if (idx >= 0 && idx < doorOpen.Count && doorOpen[idx] != passable)
            {
                doorOpen[idx] = passable;
                version++;
            }
        }

        // ═══════════════ 조회 ═══════════════

        public static Vector2 Center(int x, int y)
        {
            return new Vector2(origin.x + (x + 0.5f) * Cell, origin.y + (y + 0.5f) * Cell);
        }

        private static bool ToCell(Vector2 p, out int x, out int y)
        {
            x = Mathf.FloorToInt((p.x - origin.x) / Cell);
            y = Mathf.FloorToInt((p.y - origin.y) / Cell);
            return x >= 0 && y >= 0 && x < w && y < h;
        }

        private static bool WalkableIdx(int i)
        {
            if (blocked[i])
            {
                return false;
            }

            int d = doorOf[i];
            return d < 0 || doorOpen[d];
        }

        public static bool Walkable(Vector2 p)
        {
            Ensure();
            if (!built)
            {
                return true;
            }

            int x, y;
            return ToCell(p, out x, out y) && WalkableIdx(y * w + x);
        }

        /// <summary>두 점 사이를 격자 기준으로 막힘 없이 갈 수 있는가 (문 상태 반영, 0.25 간격 표본).</summary>
        public static bool LineClear(Vector2 a, Vector2 b)
        {
            Ensure();
            if (!built)
            {
                return LabCombat.HasLineOfSight(a, b);
            }

            float len = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (Cell * 0.5f)));
            for (int i = 0; i <= steps; i++)
            {
                if (!Walkable(Vector2.Lerp(a, b, i / (float)steps)))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>p 근처에서 가장 가까운 걸을 수 있는 칸 중심 (maxRing 칸 안).</summary>
        public static bool NearestWalkable(Vector2 p, int maxRing, out Vector2 result)
        {
            Ensure();
            result = p;
            if (!built)
            {
                return true;
            }

            int cx, cy;
            ToCell(p, out cx, out cy);
            float best = float.MaxValue;
            bool found = false;
            for (int r = 0; r <= maxRing && !found; r++)
            {
                for (int y = cy - r; y <= cy + r; y++)
                {
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(y - cy)) != r || x < 0 || y < 0 || x >= w || y >= h)
                        {
                            continue;
                        }

                        if (WalkableIdx(y * w + x))
                        {
                            float d = (Center(x, y) - p).sqrMagnitude;
                            if (d < best)
                            {
                                best = d;
                                result = Center(x, y);
                                found = true;
                            }
                        }
                    }
                }
            }

            return found;
        }

        /// <summary>p 주변(반경 radius)에 막힌 칸이 있으면 벽 반대쪽을 향하는 벡터 (벽에 붙지 않게).</summary>
        public static Vector2 WallRepulsion(Vector2 p, float radius)
        {
            Ensure();
            if (!built)
            {
                return Vector2.zero;
            }

            Vector2 push = Vector2.zero;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                if (!Walkable(p + d * radius))
                {
                    push -= d;
                }
            }

            return push;
        }

        // ═══════════════ A* ═══════════════

        private static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] Cost = { 1f, 1f, 1f, 1f, 1.4142f, 1.4142f, 1.4142f, 1.4142f };

        /// <summary>
        /// from → to 경로 (월드 좌표, 시작점 제외, 끝점 포함, 직선 구간은 합쳐짐). 실패하면 false.
        /// partialOk: 노드 상한에 걸리면 목표에 가장 가까웠던 칸까지라도 돌려준다.
        /// </summary>
        public static bool FindPath(Vector2 from, Vector2 to, List<Vector2> path, int maxNodes = 5000, bool partialOk = true)
        {
            path.Clear();
            Ensure();
            if (!built)
            {
                return false;
            }

            CountPath();
            Vector2 s, e;
            if (!NearestWalkable(from, 3, out s) || !NearestWalkable(to, 4, out e))
            {
                return false;
            }

            int sx, sy, ex, ey;
            ToCell(s, out sx, out sy);
            ToCell(e, out ex, out ey);
            int start = sy * w + sx, goal = ey * w + ex;

            stamp++;
            heapCount = 0;
            g[start] = 0f;
            parent[start] = -1;
            seen[start] = stamp;
            Push(start, H(sx, sy, ex, ey));
            int bestNode = start;
            float bestH = H(sx, sy, ex, ey);
            int expanded = 0;
            bool reached = false;

            while (heapCount > 0)
            {
                int cur = Pop();
                if (closed[cur] == stamp)
                {
                    continue;
                }

                closed[cur] = stamp;
                if (cur == goal)
                {
                    reached = true;
                    break;
                }

                if (++expanded > maxNodes)
                {
                    break;
                }

                int cx = cur % w, cy = cur / w;
                float hc = H(cx, cy, ex, ey);
                if (hc < bestH)
                {
                    bestH = hc;
                    bestNode = cur;
                }

                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + DX[k], ny = cy + DY[k];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h)
                    {
                        continue;
                    }

                    int ni = ny * w + nx;
                    if (!WalkableIdx(ni) || closed[ni] == stamp)
                    {
                        continue;
                    }

                    // 대각선은 양옆이 모두 열려 있어야 (모서리 깎기 금지)
                    if (k >= 4 && (!WalkableIdx(cy * w + nx) || !WalkableIdx(ny * w + cx)))
                    {
                        continue;
                    }

                    float ng = g[cur] + Cost[k];
                    if (seen[ni] != stamp || ng < g[ni])
                    {
                        seen[ni] = stamp;
                        g[ni] = ng;
                        parent[ni] = cur;
                        Push(ni, ng + H(nx, ny, ex, ey));
                    }
                }
            }

            int end = reached ? goal : (partialOk ? bestNode : -1);
            if (end < 0 || end == start)
            {
                return false;
            }

            // 역추적
            List<Vector2> raw = new List<Vector2>(64);
            for (int i = end; i != -1; i = parent[i])
            {
                raw.Add(Center(i % w, i / w));
            }

            raw.Reverse();
            if (reached)
            {
                raw[raw.Count - 1] = e;
            }

            // 줄 당기기: 보이는 가장 먼 점까지 건너뛰기
            Vector2 anchor = from;
            int idx = 0;
            while (idx < raw.Count)
            {
                int far = idx;
                for (int j = raw.Count - 1; j > idx; j--)
                {
                    if (LineClear(anchor, raw[j]))
                    {
                        far = j;
                        break;
                    }
                }

                path.Add(raw[far]);
                anchor = raw[far];
                idx = far + 1;
            }

            return reached || partialOk;
        }

        private static void CountPath()
        {
            if (Time.unscaledTime >= counterReset)
            {
                PathsThisSecond = pathCounter;
                pathCounter = 0;
                counterReset = Time.unscaledTime + 1f;
            }

            pathCounter++;
        }

        private static float H(int x, int y, int ex, int ey)
        {
            int dx = Mathf.Abs(x - ex), dy = Mathf.Abs(y - ey);
            return (dx + dy) + (1.4142f - 2f) * Mathf.Min(dx, dy);
        }

        private static void Push(int node, float f)
        {
            if (heapCount >= heap.Length)
            {
                return; // 극단적인 경우: 노드를 버린다 (경로가 조금 덜 최적일 뿐 예외는 없음)
            }

            int i = heapCount++;
            heap[i] = node;
            heapF[i] = f;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (heapF[p] <= heapF[i])
                {
                    break;
                }

                Swap(i, p);
                i = p;
            }
        }

        private static int Pop()
        {
            int top = heap[0];
            heapCount--;
            heap[0] = heap[heapCount];
            heapF[0] = heapF[heapCount];
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < heapCount && heapF[l] < heapF[m])
                {
                    m = l;
                }

                if (r < heapCount && heapF[r] < heapF[m])
                {
                    m = r;
                }

                if (m == i)
                {
                    break;
                }

                Swap(i, m);
                i = m;
            }

            return top;
        }

        private static void Swap(int a, int b)
        {
            int t = heap[a];
            heap[a] = heap[b];
            heap[b] = t;
            float f = heapF[a];
            heapF[a] = heapF[b];
            heapF[b] = f;
        }
    }

    /// <summary>길찾기에 상태를 알려주는 문 (LabDoor 가 구현). Gameplay 계층이 맵 스크립트를 직접 참조하지 않도록 인터페이스로 둔다.</summary>
    public interface ILabNavDoor
    {
        bool NavPassable { get; }
        event System.Action<bool> NavStateChanged;
    }
}
