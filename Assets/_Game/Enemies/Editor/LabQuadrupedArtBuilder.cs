using System.Collections.Generic;
using System.IO;
using Unleash.Gameplay;
using UnityEditor;
using UnityEngine;
using P = Unleash.Enemies.EditorTools.LabPixelCanvas;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Characters ▸ Build Quadruped Husk Skin
    /// 근접 적 "허스크"를 4족보행 감염체로 새로 그린다 (타일셋 cast 시트 재채색 대신 코드로 그린 16 PPU 픽셀아트).
    ///   - 길고 낮은 실루엣: 앞으로 쏠린 어깨 혹, 비정상적으로 긴 앞팔 + 뼈 갈고리, 꺾인 뒷다리, 노출된 척추 돌기
    ///   - 찢어진 환자복/연구복 넝마 + 피 얼룩, 어둠 속에서 보이는 초록 발광 눈 · 벌어진 입 · 척추
    ///   - 클립: idle / walk / ready(웅크림, 도약 준비) / attack(도약 할퀴기) / hurt / death (4방향, left 는 right 를 뒤집어 쓴다)
    ///   - 프레임 32x32 (2x2 유닛 칸 안에 몸길이 약 1.7 유닛). 발 위치가 오브젝트 원점
    /// 결과: Characters/HuskQuad.asset + HuskQuad_Glow.asset (LabCharacterSkin) → UNLEASH ▸ Enemies ▸ Build Enemy Assets 가 LabMob 에 적용한다.
    /// </summary>
    public static class LabQuadrupedArtBuilder
    {
        public const string OutDir = LabCharacterArtBuilder.OutDir + "/Art/HuskQuad";
        public const string SkinPath = LabCharacterArtBuilder.OutDir + "/HuskQuad.asset";
        public const string GlowSkinPath = LabCharacterArtBuilder.OutDir + "/HuskQuad_Glow.asset";
        public const int FrameSize = 32;
        public const int Ground = 8;                  // 발바닥 행 (피벗 y = 8/32)
        public const float PivotY = 8f / 32f;

        // ── 팔레트 (기존 허스크의 회보라 피부 / 환자복 / 초록 발광 계열을 그대로 이어받음) ──
        private static readonly Color32 Line = P.C(24, 14, 26);
        private static readonly Color32 Skin = P.C(150, 140, 152), SkinHi = P.C(186, 178, 190), SkinLo = P.C(98, 86, 108);
        private static readonly Color32 SkinFar = P.C(112, 102, 122), SkinFarHi = P.C(140, 130, 150), SkinFarLo = P.C(74, 64, 86);
        private static readonly Color32 Flesh = P.C(140, 78, 92), FleshDark = P.C(96, 40, 56);
        private static readonly Color32 Gown = P.C(176, 188, 180), GownHi = P.C(214, 222, 212), GownLo = P.C(128, 142, 138);
        private static readonly Color32 Blood = P.C(128, 30, 40), BloodDark = P.C(84, 18, 30);
        private static readonly Color32 Bone = P.C(232, 224, 200), BoneLo = P.C(168, 158, 138);
        private static readonly Color32 Maw = P.C(52, 10, 22);
        private static readonly Color32 Tooth = P.C(240, 232, 214);
        private static readonly Color32 Eye = P.C(196, 255, 126), EyeGlow = P.C(210, 255, 150);
        private static readonly Color32 MouthGlow = P.C(150, 230, 90);

        private struct Pose
        {
            public float phase;      // 걷기 위상 (라디안)
            public float stride;     // 보폭
            public float lift;       // 발 들어올림
            public float bob;        // 몸 위아래
            public float crouch;     // 웅크림 (몸을 낮춤)
            public float lunge;      // 몸 앞쪽 이동
            public float head;       // 머리 위아래
            public float jaw;        // 입 벌림 (px)
            public float reach;      // 앞팔 뻗음 (공격)
            public float swipe;      // 앞팔 할퀴기 들어올림
            public float rag;        // 넝마 펄럭임
            public bool hurt;
            public int dead;         // 0 = 아님, 1..3 쓰러지는 단계
        }

        private class Clip
        {
            public string name;
            public float fps;
            public bool loop;
            public Pose[] frames;
        }

        private static Clip[] Clips()
        {
            return new[]
            {
                new Clip { name = "idle", fps = 3f, loop = true, frames = new[]
                {
                    new Pose { phase = 0.4f, bob = 0f, head = 0f, jaw = 0.5f, rag = 0f },
                    new Pose { phase = 0.4f, bob = -0.8f, head = -0.6f, jaw = 1f, rag = 1f },
                } },
                new Clip { name = "walk", fps = 10f, loop = true, frames = new[]
                {
                    new Pose { phase = 0f, stride = 4f, lift = 2.6f, bob = 0.6f, head = 0.4f, jaw = 1f, rag = 0f },
                    new Pose { phase = Mathf.PI * 0.5f, stride = 4f, lift = 2.6f, bob = -0.4f, head = 0f, jaw = 1.5f, rag = 1f },
                    new Pose { phase = Mathf.PI, stride = 4f, lift = 2.6f, bob = 0.6f, head = 0.4f, jaw = 1f, rag = 2f },
                    new Pose { phase = Mathf.PI * 1.5f, stride = 4f, lift = 2.6f, bob = -0.4f, head = 0f, jaw = 1.5f, rag = 1f },
                } },
                // 예비동작: 낮게 웅크리고 앞팔을 짚고, 머리를 들어 크게 벌린 입 (공격 예고 부채꼴과 같이 읽힌다)
                new Clip { name = "ready", fps = 9f, loop = true, frames = new[]
                {
                    new Pose { phase = 0.2f, crouch = 3f, lunge = -1.5f, head = 1.5f, jaw = 4f, reach = 1.5f, rag = 1f },
                    new Pose { phase = 0.2f, crouch = 3.6f, lunge = -2f, head = 2f, jaw = 4.6f, reach = 1.5f, rag = 2f },
                } },
                // 공격: 도약 → 앞팔 할퀴기 → 착지
                new Clip { name = "attack", fps = 14f, loop = false, frames = new[]
                {
                    new Pose { phase = 0.2f, crouch = 0.5f, lunge = 1f, head = 1f, jaw = 4.5f, reach = 4f, swipe = 3f, bob = 1f },
                    new Pose { phase = 0.2f, crouch = 0f, lunge = 2.5f, head = 0.5f, jaw = 5f, reach = 5.5f, swipe = -1f, bob = 1.6f, rag = 2f },
                    new Pose { phase = 0.2f, crouch = 1.5f, lunge = 1f, head = 0.8f, jaw = 3f, reach = 3f, swipe = -2f, rag = 1f },
                } },
                new Clip { name = "hurt", fps = 14f, loop = false, frames = new[]
                {
                    new Pose { phase = 0.3f, hurt = true, lunge = -2f, head = 2f, jaw = 4.5f, crouch = 0.5f, rag = 2f },
                    new Pose { phase = 0.3f, hurt = true, lunge = -1f, head = 1f, jaw = 3f, rag = 1f },
                } },
                new Clip { name = "death", fps = 9f, loop = false, frames = new[]
                {
                    new Pose { dead = 1, lunge = -1.5f, jaw = 5f, head = 2f, crouch = 2f },
                    new Pose { dead = 2, jaw = 4f },
                    new Pose { dead = 3, jaw = 2f },
                } },
            };
        }

        private static readonly string[] Dirs = { "down", "up", "right" }; // left 는 right 를 뒤집어 쓴다 (스킨 Get 의 flip)

        [MenuItem("UNLEASH/Characters/Build Quadruped Husk Skin", priority = 3)]
        public static void BuildAll()
        {
            Directory.CreateDirectory(OutDir);
            Clip[] clips = Clips();
            foreach (Clip clip in clips)
            {
                foreach (string dir in Dirs)
                {
                    int n = clip.frames.Length;
                    P sheet = new P(FrameSize * n, FrameSize);
                    P glowSheet = new P(FrameSize * n, FrameSize);
                    for (int f = 0; f < n; f++)
                    {
                        P body = new P(FrameSize, FrameSize);
                        P glow = new P(FrameSize, FrameSize);
                        DrawFrame(body, glow, clip.frames[f], dir, f);
                        sheet.Over(body, f * FrameSize, 0);
                        glowSheet.Over(glow, f * FrameSize, 0);
                    }

                    string name = clip.name + "_" + dir;
                    File.WriteAllBytes(OutDir + "/" + name + ".png", sheet.ToTexture().EncodeToPNG());
                    File.WriteAllBytes(OutDir + "/" + name + "_glow.png", glowSheet.ToTexture().EncodeToPNG());
                }
            }

            AssetDatabase.Refresh();
            foreach (Clip clip in clips)
            {
                foreach (string dir in Dirs)
                {
                    Slice(OutDir + "/" + clip.name + "_" + dir + ".png", clip.name + "_" + dir);
                    Slice(OutDir + "/" + clip.name + "_" + dir + "_glow.png", clip.name + "_" + dir + "_glow");
                }
            }

            MakeSkin(SkinPath, clips, "");
            MakeSkin(GlowSkinPath, clips, "_glow");
            AssetDatabase.SaveAssets();
            Debug.Log("[LabQuadrupedArtBuilder] 4족 허스크 스킨 생성: " + SkinPath);
        }

        // ═══════════════ 프레임 ═══════════════

        private static void DrawFrame(P body, P glow, Pose p, string dir, int frame)
        {
            if (p.dead > 0)
            {
                DrawCorpse(body, glow, p, frame);
            }
            else if (dir == "right")
            {
                DrawSide(body, glow, p, frame);
            }
            else if (dir == "down")
            {
                DrawFront(body, glow, p, frame);
            }
            else
            {
                DrawBack(body, glow, p, frame);
            }

            body.Outline(Line);
        }

        private static Vector2 Joint(Vector2 a, Vector2 t, float l1, float l2, float bend, out Vector2 end)
        {
            Vector2 d = t - a;
            float dist = Mathf.Clamp(d.magnitude, 0.5f, l1 + l2 - 0.05f);
            Vector2 dn = d.sqrMagnitude > 0.0001f ? d.normalized : Vector2.down;
            end = a + dn * dist;
            float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float ang = Mathf.Atan2(dn.y, dn.x) + bend * Mathf.Acos(cosA);
            return a + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * l1;
        }

        private static void Limb2(P c, Vector2 a, Vector2 t, float l1, float l2, float bend, float r1, float r2, float r3, Color32 col, Color32 hi, Color32 lo, out Vector2 end)
        {
            P limb = new P(c.W, c.H);
            Vector2 j = Joint(a, t, l1, l2, bend, out end);
            limb.Limb(a.x, a.y, j.x, j.y, r1, r2, col);
            limb.Limb(j.x, j.y, end.x, end.y, r2, r3, col);
            limb.Shade(hi, lo);
            c.Over(limb);
        }

        private static void Claws(P c, Vector2 wrist, Vector2 dir, int n, float len)
        {
            Vector2 d = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            Vector2 perp = new Vector2(-d.y, d.x);
            for (int i = 0; i < n; i++)
            {
                float o = (i - (n - 1) * 0.5f) * 1.5f;
                Vector2 s = wrist + perp * o;
                Vector2 e = s + d * len + perp * o * 0.4f;
                c.Line(s.x, s.y, e.x, e.y, Bone);
                c.Set(Mathf.FloorToInt(e.x), Mathf.FloorToInt(e.y), BoneLo);
            }
        }

        // ── 측면 (오른쪽을 본다) ──
        private static void DrawSide(P body, P glow, Pose p, int frame)
        {
            float g = Ground;
            float ox = -2f + p.lunge;
            float crouch = p.crouch;
            float by = g + 3.4f + p.bob - crouch * 0.95f; // 몸통 기준 높이 (배 아래로 다리가 보이도록 들어 올림)

            float sh = p.hurt ? 0f : 1f;
            // 4다리 위상 (갤럽 형태: 앞다리 한 쌍/뒷다리 한 쌍이 반 박자 어긋남)
            float[] ph = { p.phase, p.phase + 0.5f, p.phase + Mathf.PI + 0.4f, p.phase + Mathf.PI };
            Vector2 shoulder = new Vector2(21f + ox, by + 6.5f);
            Vector2 hip = new Vector2(10f + ox, by + 5.8f);

            // 발 목표 (지면 접촉 시 y=g)
            Vector2 FootFront(float phs)
            {
                float x = shoulder.x + 3.5f + p.stride * Mathf.Cos(phs) + p.reach;
                float y = g + p.lift * Mathf.Max(0f, Mathf.Sin(phs)) + p.swipe * 0.8f + (p.reach > 3f ? 2.5f : 0f);
                return new Vector2(x, y);
            }

            Vector2 FootHind(float phs)
            {
                float x = hip.x - 2f + p.stride * 0.8f * Mathf.Cos(phs) - p.reach * 0.25f;
                float y = g + p.lift * Mathf.Max(0f, Mathf.Sin(phs)) * 0.9f;
                return new Vector2(x, y);
            }

            // 먼 쪽 다리 (어둡게)
            P far = new P(32, 32);
            Vector2 e;
            Limb2(far, hip, FootHind(ph[2]), 6f, 6f, -1f, 2.3f, 1.7f, 1.2f, SkinFar, SkinFarHi, SkinFarLo, out e);
            far.Ellipse(e.x + 0.6f, e.y + 0.4f, 1.8f, 1f, SkinFar);
            Limb2(far, shoulder, FootFront(ph[0]), 6.5f, 7f, 1f, 2f, 1.5f, 1.1f, SkinFar, SkinFarHi, SkinFarLo, out e);
            Claws(far, e, Vector2.right + Vector2.down * 0.4f, 3, 2f);
            body.Over(far);

            // 몸통
            P torso = new P(32, 32);
            torso.Ellipse(19f + ox, by + 5.6f, 5.4f, 3.9f, Skin);   // 가슴
            torso.Ellipse(11.5f + ox, by + 5.0f, 5.2f, 3.1f, Skin); // 복부/엉덩이 (잘록하게)
            torso.Ellipse(20.5f + ox, by + 8.6f, 3.3f, 2.4f, Skin); // 어깨 혹
            torso.Limb(23f + ox, by + 7.5f, 26f + ox, by + 5.2f + p.head, 2.4f, 2.1f, Skin); // 목
            torso.Shade(SkinHi, SkinLo);
            torso.VerticalShade(by + 12f, by + 1f, 0.78f);
            // 갈비 + 찢어진 옆구리 상처
            for (int r = 0; r < 3; r++)
            {
                torso.Line(15f + ox + r * 1.5f, by + 3.5f, 16f + ox + r * 1.5f, by + 6f, SkinLo);
            }

            torso.Ellipse(14f + ox, by + 4.6f, 1.6f, 1.1f, Flesh);
            torso.Set(Mathf.RoundToInt(13f + ox), Mathf.RoundToInt(by + 4.5f), BloodDark);
            body.Over(torso);

            // 척추 돌기 (등선을 따라 뼈가 튀어나옴)
            for (int i = 0; i < 6; i++)
            {
                float x = 8.5f + ox + i * 2.3f;
                float topY = by + 8.6f - Mathf.Abs(i - 3.6f) * 0.25f + (i > 3 ? 1.6f : 0f);
                body.Set(Mathf.RoundToInt(x), Mathf.RoundToInt(topY), Bone);
                body.Set(Mathf.RoundToInt(x), Mathf.RoundToInt(topY) + 1, BoneLo);
                glow.Set(Mathf.RoundToInt(x), Mathf.RoundToInt(topY), P.C(170, 240, 110, 150));
            }

            // 환자복 넝마: 등 위에 걸린 천 + 아래로 늘어진 찢긴 끝
            DrawGownSide(body, ox, by, p.rag, frame);
            // 노출된 갈비뼈 몇 줄 (넝마가 없는 옆구리)
            for (int r = 0; r < 3; r++)
            {
                body.Set(Mathf.RoundToInt(15f + ox + r * 1.6f), Mathf.RoundToInt(by + 5.2f), Bone);
                body.Set(Mathf.RoundToInt(15f + ox + r * 1.6f), Mathf.RoundToInt(by + 4.2f), BoneLo);
            }

            // 머리
            float hx = 27f + ox, hy = by + 5.4f + p.head;
            P head = new P(32, 32);
            head.Ellipse(hx, hy, 3.5f, 2.9f, Skin);              // 두개골
            head.Ellipse(hx + 2.6f, hy - 0.8f, 2.4f, 1.5f, Skin); // 주둥이
            head.Shade(SkinHi, SkinLo);
            body.Over(head);
            // 아래턱 + 입 안
            float jaw = p.jaw;
            P mouth = new P(32, 32);
            mouth.Ellipse(hx + 3f, hy - 1.7f - jaw * 0.25f, 2.6f, 0.7f + jaw * 0.38f, Maw);
            body.Over(mouth);
            P lower = new P(32, 32);
            lower.Ellipse(hx + 2.4f, hy - 2.8f - jaw * 0.7f, 2.4f, 1.0f, Skin);
            lower.Shade(SkinHi, SkinLo);
            body.Over(lower);
            // 이빨
            for (int i = 0; i < 3; i++)
            {
                int tx = Mathf.RoundToInt(hx + 1.4f + i * 1.3f);
                body.Set(tx, Mathf.RoundToInt(hy - 1.5f), Tooth);
                body.Set(tx, Mathf.RoundToInt(hy - 2.4f - jaw * 0.55f + 1f), Tooth);
            }

            glow.Ellipse(hx + 3f, hy - 1.7f - jaw * 0.25f, 1.6f, 0.3f + jaw * 0.28f, P.C(MouthGlow.r, MouthGlow.g, MouthGlow.b, 190));
            // 눈 (발광) + 찌푸린 눈썹
            int ex = Mathf.RoundToInt(hx + 1.6f), ey = Mathf.RoundToInt(hy + 0.8f);
            body.Set(ex, ey, Eye);
            body.Set(ex + 1, ey, Eye);
            body.Set(ex - 1, ey + 1, Line);
            body.Set(ex, ey + 1, Line);
            glow.Set(ex, ey, EyeGlow);
            glow.Set(ex + 1, ey, EyeGlow);
            glow.Set(ex + 2, ey, P.C(190, 255, 130, 110));
            // 귀 대신 찢어진 살점
            body.Set(Mathf.RoundToInt(hx - 2.5f), Mathf.RoundToInt(hy + 2f), Flesh);

            // 가까운 쪽 다리
            P near = new P(32, 32);
            Limb2(near, hip + new Vector2(0.5f, 0f), FootHind(ph[3]), 6f, 6f, -1f, 2.6f, 1.9f, 1.3f, Skin, SkinHi, SkinLo, out e);
            near.Ellipse(e.x + 0.7f, e.y + 0.4f, 2f, 1.1f, Skin);
            near.Shade(SkinHi, SkinLo);
            body.Over(near);
            Vector2 fe;
            Limb2(near = new P(32, 32), shoulder + new Vector2(0.5f, -0.5f), FootFront(ph[1]), 6.5f, 7f, 1f, 2.2f, 1.7f, 1.2f, Skin, SkinHi, SkinLo, out fe);
            body.Over(near);
            Claws(body, fe, Vector2.right + Vector2.down * 0.35f, 3, 2.2f);
            body.Set(Mathf.RoundToInt(fe.x), Mathf.RoundToInt(fe.y), Flesh);

            // 피 얼룩
            body.Speckle(Blood, 0.025f, 7 + frame, by, by + 12f);
        }

        private static void DrawGownSide(P body, float ox, float by, float rag, int frame)
        {
            P gown = new P(32, 32);
            // 등에 걸친 환자복 띠 (어깨 혹 → 엉덩이)
            gown.Poly(Gown, new Vector2(8f + ox, by + 6.4f), new Vector2(13f + ox, by + 7.9f), new Vector2(20f + ox, by + 10.6f), new Vector2(23.2f + ox, by + 8.6f), new Vector2(19f + ox, by + 7.0f), new Vector2(13f + ox, by + 5.8f));
            // 아래로 늘어진 찢긴 끝 (옆구리 쪽으로 펄럭임)
            for (int i = 0; i < 4; i++)
            {
                float x = 10f + ox + i * 3.1f;
                float topY = by + 6.5f + i * 0.9f;
                float len = 2f + ((i * 5 + frame) % 3) + rag * 0.5f;
                gown.Poly(Gown, new Vector2(x - 1f, topY), new Vector2(x + 1f, topY), new Vector2(x - 0.3f - rag * 0.3f, topY - len));
            }

            gown.Shade(GownHi, GownLo);
            gown.Speckle(Blood, 0.1f, 31, by, by + 12f);
            gown.Speckle(BloodDark, 0.05f, 32, by, by + 12f);
            body.Over(gown);
        }

        // ── 정면 (플레이어 쪽으로 달려든다: 머리가 아래, 몸통이 뒤로 위쪽) ──
        private static void DrawFront(P body, P glow, Pose p, int frame)
        {
            float g = Ground;
            float cx = 16f;
            float crouch = p.crouch;
            float by = g + 3f - crouch * 0.5f + p.bob;
            float a = p.phase;
            float armL = Mathf.Sin(a) * p.stride * 0.55f;        // 왼쪽/오른쪽 앞팔이 번갈아 앞(아래)으로
            float armR = Mathf.Sin(a + Mathf.PI) * p.stride * 0.55f;
            float hurtX = p.hurt ? 1.5f : 0f;

            // 뒤쪽 몸통/엉덩이/뒷다리 (몸 위쪽, 어둡게)
            P back = new P(32, 32);
            back.Ellipse(cx, by + 12f, 6.2f, 6f, SkinFar);
            back.Ellipse(cx - 6f, by + 14f, 2.2f, 3.2f, SkinFar);
            back.Ellipse(cx + 6f, by + 14f, 2.2f, 3.2f, SkinFar);
            back.Shade(SkinFarHi, SkinFarLo);
            body.Over(back);

            // 가슴/어깨 (앞쪽, 밝게)
            P chest = new P(32, 32);
            chest.Ellipse(cx + hurtX * 0.5f, by + 8f, 7.2f, 5.6f, Skin);
            chest.Ellipse(cx - 4.5f, by + 10.2f, 3.6f, 2.8f, Skin);
            chest.Ellipse(cx + 4.5f, by + 10.2f, 3.6f, 2.8f, Skin);
            chest.Shade(SkinHi, SkinLo);
            chest.VerticalShade(by + 14f, by + 3f, 0.8f);
            for (int r = 0; r < 3; r++)
            {
                chest.Line(cx - 3f, by + 6.5f - r * 1.3f, cx + 3f, by + 6.5f - r * 1.3f, SkinLo);
            }

            body.Over(chest);

            // 환자복 넝마 (가슴 가운데 찢겨 늘어짐)
            P gown = new P(32, 32);
            gown.Poly(Gown, new Vector2(cx - 4f, by + 12.5f), new Vector2(cx + 4f, by + 12.5f), new Vector2(cx + 3f, by + 8.5f), new Vector2(cx - 3f, by + 8.5f));
            for (int i = 0; i < 3; i++)
            {
                float x = cx - 2.5f + i * 2.5f;
                gown.Poly(Gown, new Vector2(x - 1f, by + 9f), new Vector2(x + 1f, by + 9f), new Vector2(x, by + 6f - ((i + frame) % 2) - p.rag * 0.3f));
            }

            gown.Shade(GownHi, GownLo);
            gown.Speckle(Blood, 0.12f, 41, 0, 40);
            body.Over(gown);

            // 척추 돌기 (등 위쪽에 보이는 뼈)
            for (int i = 0; i < 3; i++)
            {
                body.Set(Mathf.RoundToInt(cx), Mathf.RoundToInt(by + 16.5f + i * 0.7f - i), Bone);
            }

            // 앞팔 두 개 (밖으로 벌려 짚음, 갈고리)
            DrawFrontArm(body, new Vector2(cx - 6.5f, by + 8f), new Vector2(cx - 9.5f - p.reach * 0.2f, g + 0.5f + Mathf.Max(0f, armL)), -1f, p, false);
            DrawFrontArm(body, new Vector2(cx + 6.5f, by + 8f), new Vector2(cx + 9.5f + p.reach * 0.2f, g + 0.5f + Mathf.Max(0f, armR)), 1f, p, true);

            // 머리 (가장 앞, 아래쪽, 크게)
            float hy = by + 3.6f + p.head * 0.4f - 1.2f;
            float hx = cx + hurtX;
            P head = new P(32, 32);
            head.Ellipse(hx, hy + 1.6f, 4.9f, 4.4f, Skin);
            head.Ellipse(hx, hy - 0.6f, 3.9f, 2.9f, Skin);
            head.Shade(SkinHi, SkinLo);
            body.Over(head);
            // 입 (벌어진 아래턱)
            float jaw = p.jaw * 0.55f;
            P mouth = new P(32, 32);
            mouth.Ellipse(hx, hy - 1.4f - jaw * 0.2f, 3f, 0.9f + jaw * 0.55f, Maw);
            body.Over(mouth);
            for (int i = -2; i <= 2; i++)
            {
                body.Set(Mathf.RoundToInt(hx + i * 1.1f), Mathf.RoundToInt(hy - 0.6f), Tooth);
                body.Set(Mathf.RoundToInt(hx + i * 1.1f + 0.5f), Mathf.RoundToInt(hy - 2.2f - jaw * 0.5f), Tooth);
            }

            glow.Ellipse(hx, hy - 1.4f - jaw * 0.2f, 2f, 0.3f + jaw * 0.35f, P.C(MouthGlow.r, MouthGlow.g, MouthGlow.b, 190));
            // 눈 (발광 2개, 찌푸린 눈썹)
            int ey = Mathf.RoundToInt(hy + 2.4f);
            int exl = Mathf.RoundToInt(hx - 2f), exr = Mathf.RoundToInt(hx + 2f);
            body.Set(exl, ey, Eye);
            body.Set(exr, ey, Eye);
            body.Set(exl + 1, ey, Eye);
            body.Set(exr - 1, ey, Eye);
            body.Set(exl - 1, ey + 1, Line);
            body.Set(exl, ey + 1, Line);
            body.Set(exr, ey + 1, Line);
            body.Set(exr + 1, ey + 1, Line);
            glow.Set(exl, ey, EyeGlow);
            glow.Set(exr, ey, EyeGlow);
            glow.Set(exl + 1, ey, EyeGlow);
            glow.Set(exr - 1, ey, EyeGlow);
            glow.Set(exl - 1, ey, P.C(190, 255, 130, 110));
            glow.Set(exr + 1, ey, P.C(190, 255, 130, 110));
            body.Speckle(Blood, 0.02f, 9 + frame, g, g + 30f);
        }

        private static void DrawFrontArm(P body, Vector2 shoulder, Vector2 hand, float side, Pose p, bool near)
        {
            P arm = new P(32, 32);
            Vector2 e;
            Vector2 j = Joint(shoulder, hand, 5f, 6f, side, out e);
            arm.Limb(shoulder.x, shoulder.y, j.x, j.y, 2.1f, 1.7f, Skin);
            arm.Limb(j.x, j.y, e.x, e.y, 1.7f, 1.2f, Skin);
            arm.Shade(SkinHi, SkinLo);
            body.Over(arm);
            P hnd = new P(32, 32);
            hnd.Ellipse(e.x, e.y, 1.7f, 1.2f, Skin);
            hnd.Shade(SkinHi, SkinLo);
            body.Over(hnd);
            Claws(body, e, new Vector2(side * 0.3f, -1f), 3, 2.3f);
        }

        // ── 후면 (등을 보이며 달려간다: 엉덩이/뒷다리가 아래, 머리는 위쪽에 살짝) ──
        private static void DrawBack(P body, P glow, Pose p, int frame)
        {
            float g = Ground;
            float cx = 16f;
            float crouch = p.crouch;
            float by = g + 3f - crouch * 0.4f + p.bob;
            float a = p.phase;
            float legL = Mathf.Sin(a) * p.stride * 0.5f;
            float legR = Mathf.Sin(a + Mathf.PI) * p.stride * 0.5f;

            // 앞팔 (몸 위쪽 양옆으로 짚은 손)
            P arms = new P(32, 32);
            arms.Limb(cx - 6f, by + 14f, cx - 9f, by + 18f + Mathf.Max(0f, legR) * 0.3f, 1.7f, 1.3f, SkinFar);
            arms.Limb(cx + 6f, by + 14f, cx + 9f, by + 18f + Mathf.Max(0f, legL) * 0.3f, 1.7f, 1.3f, SkinFar);
            arms.Ellipse(cx - 9f, by + 18.5f, 1.6f, 1.2f, SkinFar);
            arms.Ellipse(cx + 9f, by + 18.5f, 1.6f, 1.2f, SkinFar);
            arms.Shade(SkinFarHi, SkinFarLo);
            body.Over(arms);
            Claws(body, new Vector2(cx - 9f, by + 19.5f), Vector2.up, 3, 1.8f);
            Claws(body, new Vector2(cx + 9f, by + 19.5f), Vector2.up, 3, 1.8f);

            // 머리 (몸 위로 살짝)
            P head = new P(32, 32);
            head.Ellipse(cx, by + 20.5f + p.head * 0.3f, 3.6f, 3f, SkinFar);
            head.Shade(SkinFarHi, SkinFarLo);
            body.Over(head);

            // 등 (넓고 둥글게, 척추 돌기가 한 줄로)
            P torso = new P(32, 32);
            torso.Ellipse(cx, by + 13f, 7.2f, 6.6f, Skin);
            torso.Ellipse(cx, by + 6.5f, 6.6f, 5f, Skin);
            torso.Shade(SkinHi, SkinLo);
            torso.VerticalShade(by + 19f, by + 1f, 0.8f);
            body.Over(torso);
            for (int i = 0; i < 7; i++)
            {
                int y = Mathf.RoundToInt(by + 4f + i * 2.2f);
                body.Set(Mathf.RoundToInt(cx), y, Bone);
                body.Set(Mathf.RoundToInt(cx), y + 1, BoneLo);
                glow.Set(Mathf.RoundToInt(cx), y, P.C(170, 240, 110, 170));
            }

            // 환자복 넝마 (등 뒤로 펄럭)
            P gown = new P(32, 32);
            gown.Poly(Gown, new Vector2(cx - 5f, by + 17f), new Vector2(cx + 5f, by + 17f), new Vector2(cx + 5.5f, by + 11f), new Vector2(cx - 5.5f, by + 11f));
            for (int i = 0; i < 4; i++)
            {
                float x = cx - 4f + i * 2.6f;
                gown.Poly(Gown, new Vector2(x - 1.1f, by + 11.5f), new Vector2(x + 1.1f, by + 11.5f), new Vector2(x + (frame % 2 == 0 ? 0.3f : -0.3f), by + 8f - ((i + frame) % 3) - p.rag * 0.3f));
            }

            // 등 한가운데는 가운이 찢어져 척추가 드러남
            gown.Rect(Mathf.RoundToInt(cx) - 1, Mathf.RoundToInt(by + 8f), Mathf.RoundToInt(cx), Mathf.RoundToInt(by + 17f), new Color32(0, 0, 0, 0));
            gown.Shade(GownHi, GownLo);
            gown.Speckle(Blood, 0.13f, 51, 0, 40);
            body.Over(gown);
            for (int y = Mathf.RoundToInt(by + 6f); y <= Mathf.RoundToInt(by + 16f); y += 2)
            {
                body.Set(Mathf.RoundToInt(cx), y, Bone);
            }

            // 뒷다리 두 개 (가장 가깝다: 크고 꺾임)
            DrawBackLeg(body, new Vector2(cx - 5.5f, by + 3f), new Vector2(cx - 9f - Mathf.Max(0f, legL) * 0.4f, g + Mathf.Max(0f, legL) * 0.9f), -1f);
            DrawBackLeg(body, new Vector2(cx + 5.5f, by + 3f), new Vector2(cx + 9f + Mathf.Max(0f, legR) * 0.4f, g + Mathf.Max(0f, legR) * 0.9f), 1f);
            body.Speckle(Blood, 0.02f, 13 + frame, g, g + 30f);
        }

        private static void DrawBackLeg(P body, Vector2 hip, Vector2 foot, float side)
        {
            P leg = new P(32, 32);
            Vector2 e;
            Vector2 j = Joint(hip, foot, 4.6f, 4.6f, -side, out e);
            leg.Limb(hip.x, hip.y, j.x, j.y, 2.8f, 2f, Skin);
            leg.Limb(j.x, j.y, e.x, e.y, 2f, 1.4f, Skin);
            leg.Ellipse(e.x, e.y, 2.2f, 1.2f, Skin);
            leg.Shade(SkinHi, SkinLo);
            body.Over(leg);
            body.Set(Mathf.RoundToInt(e.x) + (side > 0 ? 2 : -2), Mathf.RoundToInt(e.y), Bone);
        }

        // ── 시체 (모든 방향 공통: 옆으로 쓰러진 긴 몸) ──
        private static void DrawCorpse(P body, P glow, Pose p, int frame)
        {
            float g = Ground;
            float cx = 15f;
            float flat = p.dead == 1 ? 0.8f : (p.dead == 2 ? 0.5f : 0.35f);
            float by = g + 2f + (p.dead == 1 ? 3f : (p.dead == 2 ? 1.2f : 0.4f));
            float tilt = p.dead == 1 ? 0.5f : 0f;

            P torso = new P(32, 32);
            torso.Ellipse(cx + 1f, by + 1f, 12f, 3.3f * (0.5f + flat * 0.7f), Skin);
            torso.Ellipse(cx - 6f, by + 0.5f, 5f, 2.6f, Skin);
            torso.Ellipse(cx + 8f, by + 1f, 4.4f, 2.8f, Skin);
            torso.Shade(SkinHi, SkinLo);
            body.Over(torso);

            // 사방으로 널브러진 팔다리
            P limbs = new P(32, 32);
            limbs.Limb(cx + 8f, by + 1f, cx + 14f, by + (p.dead == 1 ? 1f : -0.5f) + 0.5f, 1.6f, 1.2f, Skin);
            limbs.Limb(cx + 6f, by - 0.5f, cx + 12f, by - 2.2f + (frame == 0 ? 2f : 0f), 1.5f, 1.1f, SkinFar);
            limbs.Limb(cx - 7f, by - 0.5f, cx - 12f, by - 1.8f + (frame == 0 ? 2f : 0f), 2f, 1.3f, Skin);
            limbs.Limb(cx - 5f, by + 1f, cx - 10f, by + 2.4f - (frame == 2 ? 1.5f : 0f), 1.8f, 1.2f, SkinFar);
            limbs.Shade(SkinHi, SkinLo);
            body.Over(limbs);
            Claws(body, new Vector2(cx + 14f, by + 0.5f), Vector2.right, 3, 2f);

            // 머리 (옆으로 처진 채 입이 벌어짐)
            float hx = cx + 12f, hy = by + 1.2f - (p.dead - 1) * 0.5f;
            P head = new P(32, 32);
            head.Ellipse(hx, hy, 3.2f, 2.6f, Skin);
            head.Shade(SkinHi, SkinLo);
            body.Over(head);
            P mouth = new P(32, 32);
            mouth.Ellipse(hx + 2.2f, hy - 0.5f, 1.6f, 0.5f + p.jaw * 0.2f, Maw);
            body.Over(mouth);
            body.Set(Mathf.RoundToInt(hx + 1f), Mathf.RoundToInt(hy + 0.8f), p.dead >= 3 ? Line : Eye);
            if (p.dead < 3)
            {
                glow.Set(Mathf.RoundToInt(hx + 1f), Mathf.RoundToInt(hy + 0.8f), EyeGlow);
            }

            // 넝마 + 피웅덩이
            P gown = new P(32, 32);
            gown.Poly(Gown, new Vector2(cx - 5f, by + 3.4f * flat + 1f), new Vector2(cx + 5f, by + 3.6f * flat + 1f), new Vector2(cx + 6f, by - 1f), new Vector2(cx - 6f, by - 1.5f));
            gown.Shade(GownHi, GownLo);
            gown.Speckle(Blood, 0.2f, 61, 0, 40);
            body.Over(gown);
            for (int i = 0; i < 5; i++)
            {
                body.Set(Mathf.RoundToInt(cx - 5f + i * 2.3f), Mathf.RoundToInt(by + 3.2f * flat + 1.6f), Bone);
            }

            if (p.dead >= 2)
            {
                P pool = new P(32, 32);
                pool.Ellipse(cx + 1f, g - 0.2f, 9f + p.dead * 1.5f, 1.4f, BloodDark);
                P merged = new P(32, 32);
                merged.Over(pool);
                merged.Over(body);
                Color32[] src = merged.Px;
                System.Array.Copy(src, body.Px, src.Length);
            }
        }

        // ═══════════════ 임포트 / 스킨 ═══════════════

        private static void Slice(string path, string prefix)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null)
            {
                return;
            }

            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = LabCharacterArtBuilder.PPU;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.spriteImportMode = SpriteImportMode.Multiple;
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
            int w, h;
            ti.GetSourceTextureWidthAndHeight(out w, out h);
            int n = Mathf.Max(1, w / FrameSize);
            SpriteMetaData[] metas = new SpriteMetaData[n];
            for (int i = 0; i < n; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = prefix + "_" + i,
                    rect = new Rect(i * FrameSize, 0, FrameSize, h),
                    alignment = (int)SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, PivotY),
                };
            }
#pragma warning disable 0618
            ti.spritesheet = metas;
#pragma warning restore 0618
            ti.SaveAndReimport();
        }

        private static Sprite[] Load(string path, string prefix)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            List<Sprite> list = new List<Sprite>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                Sprite sp = o as Sprite;
                if (sp != null && sp.name.StartsWith(prefix + "_"))
                {
                    list.Add(sp);
                }
            }

            list.Sort((x, y) => Index(x.name).CompareTo(Index(y.name)));
            return list.Count > 0 ? list.ToArray() : null;
        }

        private static int Index(string spriteName)
        {
            int u = spriteName.LastIndexOf('_');
            int i;
            return u >= 0 && int.TryParse(spriteName.Substring(u + 1), out i) ? i : 0;
        }

        private static void MakeSkin(string assetPath, Clip[] clips, string suffix)
        {
            LabCharacterSkin skin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(assetPath);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<LabCharacterSkin>();
                AssetDatabase.CreateAsset(skin, assetPath);
            }

            skin.clips.Clear();
            foreach (Clip c in clips)
            {
                LabCharacterSkin.Clip clip = new LabCharacterSkin.Clip { name = c.name, fps = c.fps, loop = c.loop };
                clip.down = Load(OutDir + "/" + c.name + "_down" + suffix + ".png", c.name + "_down" + suffix);
                clip.up = Load(OutDir + "/" + c.name + "_up" + suffix + ".png", c.name + "_up" + suffix);
                clip.right = Load(OutDir + "/" + c.name + "_right" + suffix + ".png", c.name + "_right" + suffix);
                // left 는 비워 둔다 → LabCharacterSkin.Clip.Get 이 right 를 flipX 로 쓴다
                skin.clips.Add(clip);
            }

            EditorUtility.SetDirty(skin);
        }
    }
}
