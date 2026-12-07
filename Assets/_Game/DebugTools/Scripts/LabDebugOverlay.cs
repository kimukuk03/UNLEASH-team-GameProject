using System.Collections.Generic;
using Unleash.Enemies;
using Unleash.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;

namespace Unleash.DebugTools
{
    /// <summary>
    /// Debug Mode 의 충돌체/AI 범위 시각화 (Game 뷰 + Scene 뷰). GL 선으로 그리므로 씬/프리팹에 아무것도 추가하지 않는다.
    ///   초록  : 플레이어 충돌체          노랑 : 감지 범위 (Detect)
    ///   빨강  : 공격 범위 / 보스 접촉     주황 : 근접 할퀴기 사거리 · 보스 휩쓸기
    ///   하늘  : 스피터 선호 거리(최소~최대) 분홍 : 스피터 도망 거리   연두 : 스피터 사거리 · 산성 웅덩이 피해 반경
    ///   보라  : 보스 비명 범위            흰색 : 보스 이동 가능 영역
    /// </summary>
    public class LabDebugOverlay : MonoBehaviour
    {
        private static readonly Color PlayerCol = new Color(0.3f, 1f, 0.4f, 0.95f);
        private static readonly Color BodyCol = new Color(0.85f, 0.85f, 0.85f, 0.8f);
        private static readonly Color DetectCol = new Color(1f, 0.9f, 0.2f, 0.55f);
        private static readonly Color AttackCol = new Color(1f, 0.25f, 0.2f, 0.85f);
        private static readonly Color ReachCol = new Color(1f, 0.6f, 0.15f, 0.8f);
        private static readonly Color PreferCol = new Color(0.35f, 0.85f, 1f, 0.7f);
        private static readonly Color FleeCol = new Color(1f, 0.4f, 0.85f, 0.7f);
        private static readonly Color AcidCol = new Color(0.6f, 1f, 0.2f, 0.9f);
        private static readonly Color ScreamCol = new Color(0.75f, 0.45f, 1f, 0.8f);

        private Material mat;
        private float nextScan;
        private readonly List<Collider2D> playerCols = new List<Collider2D>();
        private readonly List<Monster> monsters = new List<Monster>();
        private readonly List<LabSpitter> spitters = new List<LabSpitter>();
        private LabBoss boss;

        private void OnEnable()
        {
            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
        }

        private void Update()
        {
            if (!(LabDebugMode.OverlayOn || LabDebugMode.AIPathsOn) || Time.unscaledTime < nextScan)
            {
                return;
            }

            nextScan = Time.unscaledTime + 0.3f;
            playerCols.Clear();
            if (LabCombat.Player != null)
            {
                LabCombat.Player.GetComponentsInChildren(playerCols);
            }

            monsters.Clear();
            monsters.AddRange(FindObjectsOfType<Monster>());
            spitters.Clear();
            spitters.AddRange(FindObjectsOfType<LabSpitter>());
            boss = FindObjectOfType<LabBoss>();
        }

        private void OnEndCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (!(LabDebugMode.OverlayOn || LabDebugMode.AIPathsOn) || cam == null || (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView))
            {
                return;
            }

            if (mat == null)
            {
                Shader s = Shader.Find("Hidden/Internal-Colored");
                if (s == null)
                {
                    return;
                }

                mat = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_ZTest", (int)CompareFunction.Always);
                mat.SetInt("_ZWrite", 0);
                mat.SetInt("_Cull", (int)CullMode.Off);
            }

            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;
            mat.SetPass(0);
            GL.Begin(GL.LINES);
            DrawAll();
            GL.End();
            GL.PopMatrix();
        }

        private void DrawAll()
        {
            if (LabDebugMode.AIPathsOn)
            {
                DrawAgents();
            }

            if (!LabDebugMode.OverlayOn)
            {
                return;
            }

            foreach (Collider2D c in playerCols)
            {
                if (c != null && c.enabled)
                {
                    DrawCollider(c, c.isTrigger ? new Color(0.3f, 1f, 0.9f, 0.8f) : PlayerCol);
                }
            }

            foreach (Monster m in monsters)
            {
                if (m == null || !m.isActiveAndEnabled)
                {
                    continue;
                }

                foreach (Collider2D c in m.GetComponents<Collider2D>())
                {
                    DrawCollider(c, BodyCol);
                }

                foreach (DetectRange d in m.GetComponentsInChildren<DetectRange>())
                {
                    foreach (Collider2D c in d.GetComponents<Collider2D>())
                    {
                        DrawCollider(c, c.enabled ? DetectCol : DetectCol * 0.5f);
                    }
                }

                foreach (Script_Testmob_AttackRange a in m.GetComponentsInChildren<Script_Testmob_AttackRange>())
                {
                    foreach (Collider2D c in a.GetComponents<Collider2D>())
                    {
                        DrawCollider(c, AttackCol);
                    }
                }

                LabMobCombat mc = m.GetComponent<LabMobCombat>();
                if (mc != null)
                {
                    Circle(m.transform.position, mc.Reach, ReachCol, 28);
                }
            }

            foreach (LabSpitter s in spitters)
            {
                if (s == null || s.IsDead || !s.isActiveAndEnabled)
                {
                    continue;
                }

                Vector2 p = s.transform.position;
                foreach (Collider2D c in s.GetComponentsInChildren<Collider2D>())
                {
                    DrawCollider(c, c.isTrigger ? AttackCol : BodyCol);
                }

                Circle(p, s.DetectRadius, DetectCol, 48);
                Circle(p, s.PreferredMin, PreferCol, 40);
                Circle(p, s.PreferredMax, PreferCol, 48);
                Circle(p, s.FleeRadius, FleeCol, 32);
                Circle(p, s.SpitRange, AcidCol * new Color(1f, 1f, 1f, 0.5f), 56);
            }

            if (boss != null && boss.isActiveAndEnabled && !boss.IsDead)
            {
                Vector2 bp = boss.transform.position;
                Vector2 c = boss.DebugCenter;
                foreach (Collider2D col in boss.GetComponentsInChildren<Collider2D>())
                {
                    DrawCollider(col, col.isTrigger ? AttackCol : BodyCol);
                }

                Circle(bp + Vector2.up * 0.9f * boss.BodyScale, boss.ContactRadius, AttackCol, 32);
                Circle(c + Vector2.down * 0.8f * boss.BodyScale, boss.SwipeRadius, ReachCol, 48);
                Circle(bp, boss.SlamReach, DetectCol, 56);
                if (boss.Phase == 2)
                {
                    Circle(c, boss.ScreamRadius, ScreamCol, 56);
                }

                Rect r = boss.ArenaBounds;
                Line(new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), Color.white);
                Line(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax), Color.white);
                Line(new Vector2(r.xMax, r.yMax), new Vector2(r.xMin, r.yMax), Color.white);
                Line(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMin), Color.white);
            }

            // 등명기: 켜짐 = 원뿔 (노랑 = 보스를 비추는 중, 초록 = 켜짐), 꺼짐 = 작은 원 (주황 = 재부팅)
            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight s = LabSearchlight.All[i];
                Vector2 o = s.Origin;
                if (!s.IsOn)
                {
                    Circle(o, 0.5f, s.IsRebooting ? new Color(1f, 0.5f, 0.1f, 0.9f) : new Color(0.5f, 0.5f, 0.55f, 0.8f), 12);
                    continue;
                }

                Color sc = s.HittingBoss ? new Color(1f, 0.9f, 0.2f, 0.95f) : new Color(0.4f, 1f, 0.5f, 0.8f);
                float ha = s.HalfAngle * 0.85f;
                Vector2 d = s.Direction;
                Vector2 l = (Vector2)(Quaternion.Euler(0f, 0f, ha) * d) * s.Range;
                Vector2 rr = (Vector2)(Quaternion.Euler(0f, 0f, -ha) * d) * s.Range;
                Line(o, o + l, sc);
                Line(o, o + rr, sc);
                Line(o + l, o + d * s.Range, sc);
                Line(o + d * s.Range, o + rr, sc);
            }

            IList<LabAcidPool> pools = LabAcidPool.Active;
            for (int i = 0; i < pools.Count; i++)
            {
                if (pools[i] != null)
                {
                    // 실제 피해 판정: 거리² <= r² * 0.9
                    Circle(pools[i].transform.position, pools[i].Radius * Mathf.Sqrt(0.9f), AcidCol, 28);
                }
            }
        }

        // ── AI 경로 ──

        private static readonly Color PathCol = new Color(0.2f, 0.95f, 1f, 0.9f);
        private static readonly Color DirectCol = new Color(0.4f, 1f, 0.45f, 0.75f);

        private static void DrawAgents()
        {
            List<LabNavAgent> all = LabNavAgent.All;
            for (int i = 0; i < all.Count; i++)
            {
                LabNavAgent a = all[i];
                if (a == null || !a.HasDestination)
                {
                    continue;
                }

                Vector2 p = a.transform.position;
                IList<Vector2> path = a.Path;
                if (!a.IsDirect && path.Count > 0)
                {
                    Vector2 prev = p;
                    for (int k = Mathf.Clamp(a.PathIndex, 0, path.Count - 1); k < path.Count; k++)
                    {
                        Line(prev, path[k], PathCol);
                        Cross(path[k], 0.12f, PathCol);
                        prev = path[k];
                    }
                }
                else
                {
                    Line(p, a.Destination, DirectCol);
                }

                Cross(a.Destination, 0.25f, Color.white);
                if (Time.time - a.LastRepathTime < 0.25f)
                {
                    Circle(p, 0.55f, Color.white, 16);
                }

                if (a.IsStuck)
                {
                    Circle(p, 0.7f, AttackCol, 16);
                }
            }
        }

        private static void Cross(Vector2 c, float r, Color col)
        {
            Line(c + new Vector2(-r, -r), c + new Vector2(r, r), col);
            Line(c + new Vector2(-r, r), c + new Vector2(r, -r), col);
        }

        private GUIStyle labelStyle;

        private void OnGUI()
        {
            if (!LabDebugMode.AIPathsOn || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
            }

            List<LabNavAgent> all = LabNavAgent.All;
            for (int i = 0; i < all.Count; i++)
            {
                LabNavAgent a = all[i];
                if (a == null || string.IsNullOrEmpty(a.StateLabel))
                {
                    continue;
                }

                Vector3 sp = cam.WorldToScreenPoint(a.transform.position + Vector3.up * 1.9f);
                if (sp.z < 0f || sp.x < -50f || sp.x > Screen.width + 50f || sp.y < -20f || sp.y > Screen.height + 20f)
                {
                    continue;
                }

                Rect r = new Rect(sp.x - 70f, Screen.height - sp.y - 9f, 140f, 18f);
                labelStyle.normal.textColor = Color.black;
                GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), a.StateLabel, labelStyle);
                labelStyle.normal.textColor = a.IsStuck ? new Color(1f, 0.5f, 0.4f) : new Color(0.75f, 1f, 1f);
                GUI.Label(r, a.StateLabel, labelStyle);
            }
        }

        // ── 도형 ──

        private static void DrawCollider(Collider2D c, Color col)
        {
            if (c == null)
            {
                return;
            }

            Transform t = c.transform;
            CircleCollider2D cc = c as CircleCollider2D;
            if (cc != null)
            {
                Vector3 s = t.lossyScale;
                Circle(t.TransformPoint(cc.offset), cc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y)), col, 24);
                return;
            }

            BoxCollider2D bc = c as BoxCollider2D;
            if (bc != null)
            {
                Vector2 h = bc.size * 0.5f;
                Vector2 o = bc.offset;
                Vector2 a = t.TransformPoint(o + new Vector2(-h.x, -h.y));
                Vector2 b = t.TransformPoint(o + new Vector2(h.x, -h.y));
                Vector2 d = t.TransformPoint(o + new Vector2(h.x, h.y));
                Vector2 e = t.TransformPoint(o + new Vector2(-h.x, h.y));
                Line(a, b, col);
                Line(b, d, col);
                Line(d, e, col);
                Line(e, a, col);
                return;
            }

            CapsuleCollider2D cap = c as CapsuleCollider2D;
            if (cap != null)
            {
                Vector2 h = cap.size * 0.5f;
                Vector2 o = cap.offset;
                Vector3 s = t.lossyScale;
                if (cap.direction == CapsuleDirection2D.Vertical)
                {
                    float r = h.x * Mathf.Abs(s.x);
                    Vector2 top = t.TransformPoint(o + new Vector2(0f, Mathf.Max(0f, h.y - h.x)));
                    Vector2 bot = t.TransformPoint(o - new Vector2(0f, Mathf.Max(0f, h.y - h.x)));
                    Circle(top, r, col, 20);
                    Circle(bot, r, col, 20);
                    Line(top + Vector2.left * r, bot + Vector2.left * r, col);
                    Line(top + Vector2.right * r, bot + Vector2.right * r, col);
                }
                else
                {
                    float r = h.y * Mathf.Abs(s.y);
                    Vector2 l = t.TransformPoint(o - new Vector2(Mathf.Max(0f, h.x - h.y), 0f));
                    Vector2 rr = t.TransformPoint(o + new Vector2(Mathf.Max(0f, h.x - h.y), 0f));
                    Circle(l, r, col, 20);
                    Circle(rr, r, col, 20);
                    Line(l + Vector2.up * r, rr + Vector2.up * r, col);
                    Line(l + Vector2.down * r, rr + Vector2.down * r, col);
                }

                return;
            }

            PolygonCollider2D pc = c as PolygonCollider2D;
            if (pc != null && pc.pathCount > 0)
            {
                Vector2[] pts = pc.GetPath(0);
                for (int i = 0; i < pts.Length; i++)
                {
                    Line(t.TransformPoint(pts[i] + pc.offset), t.TransformPoint(pts[(i + 1) % pts.Length] + pc.offset), col);
                }
            }
        }

        private static void Circle(Vector2 center, float r, Color col, int seg)
        {
            if (r <= 0.001f)
            {
                return;
            }

            GL.Color(col);
            Vector2 prev = center + new Vector2(r, 0f);
            for (int i = 1; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector2 p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                GL.Vertex3(prev.x, prev.y, 0f);
                GL.Vertex3(p.x, p.y, 0f);
                prev = p;
            }
        }

        private static void Line(Vector2 a, Vector2 b, Color col)
        {
            GL.Color(col);
            GL.Vertex3(a.x, a.y, 0f);
            GL.Vertex3(b.x, b.y, 0f);
        }
    }
}
