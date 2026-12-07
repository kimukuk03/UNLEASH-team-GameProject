using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using P = Unleash.Enemies.EditorTools.LabPixelCanvas;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// 적 픽셀아트를 코드로 그려 PNG 로 저장한다 (이미지 생성 도구 없이 재현 가능한 임시/프로토타입 아트).
    /// 팔레트는 기존 근접 적(M2: 흰 연구 가운, 분홍빛 살, 초록 발광)에 맞췄다 → 적 무리가 한 세계관으로 보이게.
    ///   Spitter  : 40x48 프레임 12장 (idle2 / walk4 / charge2 / spit1 / dead3) + 발광 레이어
    ///   Boss     : 16 PPU 타일셋 밀도. 몸통(얼굴 4개, 64x52), 배 입 3프레임, 거대 팔, 작은 팔 2종, 다리 2종 + 발광 레이어
    /// 아트를 교체하려면 같은 파일명으로 PNG 를 덮어쓰면 된다 (슬라이스/피벗은 프리팹 빌더가 다시 설정).
    /// </summary>
    public static class LabEnemyArtGenerator
    {
        public const string ArtDir = "Assets/_Game/Enemies/Art";
        public const int SpitterW = 40, SpitterH = 48, SpitterFrames = 12;

        // ── 팔레트 ──
        private static readonly Color32 Outline = P.C(22, 12, 20);
        private static readonly Color32 Coat = P.C(208, 204, 218), CoatHi = P.C(236, 234, 244), CoatLo = P.C(150, 142, 166);
        private static readonly Color32 Flesh = P.C(190, 122, 130), FleshHi = P.C(220, 160, 160), FleshLo = P.C(140, 78, 92);
        private static readonly Color32 Pale = P.C(212, 182, 176), PaleHi = P.C(234, 210, 202), PaleLo = P.C(162, 124, 124);
        private static readonly Color32 Slacks = P.C(60, 62, 78), SlacksHi = P.C(84, 86, 104), SlacksLo = P.C(38, 38, 50);
        private static readonly Color32 Shoe = P.C(30, 26, 30);
        private static readonly Color32 Blood = P.C(146, 34, 46), BloodDark = P.C(96, 18, 30);
        private static readonly Color32 Acid = P.C(128, 204, 66), AcidHi = P.C(190, 252, 120), AcidLo = P.C(66, 130, 40);
        private static readonly Color32 Glow = P.C(200, 255, 140);
        private static readonly Color32 Maw = P.C(38, 8, 16);
        private static readonly Color32 Tooth = P.C(236, 230, 210);
        private static readonly Color32 Bone = P.C(230, 222, 200), BoneLo = P.C(170, 160, 140);
        private static readonly Color32 Rim = P.C(26, 26, 32);
        private static readonly Color32 Lens = P.C(150, 190, 180);
        private static readonly Color32 Hair = P.C(64, 44, 46);

        [MenuItem("UNLEASH/Enemies/Generate Art (PNG)", priority = 20)]
        public static void GenerateAll()
        {
            Directory.CreateDirectory(ArtDir);
            GenerateSpitter();
            GenerateBoss();
            AssetDatabase.Refresh();
            Debug.Log("[LabEnemyArtGenerator] 생성 완료: " + ArtDir);
        }

        private static void Save(P canvas, string name)
        {
            File.WriteAllBytes(Path.Combine(ArtDir, name + ".png"), canvas.ToTexture().EncodeToPNG());
        }

        // ═══════════════ 스피터 ═══════════════

        private struct Pose
        {
            public float bob, legL, legR, liftL, liftR, swing, sac, headBack;
            public bool mouthOpen;
            public int dead; // 0 살아있음, 1 무릎, 2 쓰러짐, 3 시체
        }

        private static void GenerateSpitter()
        {
            Pose[] poses = new Pose[SpitterFrames];
            // idle
            poses[0] = new Pose { sac = 1f };
            poses[1] = new Pose { sac = 1.1f, bob = -0.6f };
            // walk (비틀거리는 걸음)
            poses[2] = new Pose { sac = 1f, legL = -2f, legR = 2f, liftR = 1.2f, swing = 1.5f, bob = 0.5f };
            poses[3] = new Pose { sac = 1f, legL = 0f, legR = 0f, bob = -0.5f };
            poses[4] = new Pose { sac = 1f, legL = 2f, legR = -2f, liftL = 1.2f, swing = -1.5f, bob = 0.5f };
            poses[5] = new Pose { sac = 1f, legL = 0f, legR = 0f, bob = -0.5f };
            // charge: 목 주머니가 부풀고 고개가 젖혀진다
            poses[6] = new Pose { sac = 1.45f, headBack = 1f, bob = -0.5f };
            poses[7] = new Pose { sac = 1.85f, headBack = 2f, bob = -1f, mouthOpen = true };
            // spit
            poses[8] = new Pose { sac = 0.7f, headBack = -1f, bob = 0.5f, mouthOpen = true };
            // dead
            poses[9] = new Pose { dead = 1, sac = 1.2f };
            poses[10] = new Pose { dead = 2 };
            poses[11] = new Pose { dead = 3 };

            P sheet = new P(SpitterW * SpitterFrames, SpitterH);
            P glowSheet = new P(SpitterW * SpitterFrames, SpitterH);
            for (int i = 0; i < SpitterFrames; i++)
            {
                P body = new P(SpitterW, SpitterH);
                P glow = new P(SpitterW, SpitterH);
                DrawSpitter(body, glow, poses[i], i);
                sheet.Over(body, i * SpitterW, 0);
                glowSheet.Over(glow, i * SpitterW, 0);
            }

            Save(sheet, "Spitter_Sheet");
            Save(glowSheet, "Spitter_Glow_Sheet");
        }

        private static void DrawSpitter(P outCanvas, P glow, Pose p, int seed)
        {
            if (p.dead >= 2)
            {
                DrawSpitterCorpse(outCanvas, glow, p.dead, seed);
                return;
            }

            float b = p.bob + (p.dead == 1 ? -6f : 0f);
            float cx = 20f;
            float hipY = 17f + b;

            // 다리
            P legs = new P(SpitterW, SpitterH);
            if (p.dead == 1)
            {
                legs.Limb(17, hipY, 13, 4, 2.2f, 2f, Slacks);
                legs.Limb(23, hipY, 27, 4, 2.2f, 2f, Slacks);
                legs.Limb(13, 4, 18, 3, 2f, 1.8f, Slacks);
                legs.Limb(27, 4, 22, 3, 2f, 1.8f, Slacks);
            }
            else
            {
                legs.Limb(17, hipY, 16 + p.legL, 4 + p.liftL, 2.3f, 1.8f, Slacks);
                legs.Limb(23, hipY, 24 + p.legR, 4 + p.liftR, 2.3f, 1.8f, Slacks);
            }

            legs.Shade(SlacksHi, SlacksLo);
            if (p.dead == 0)
            {
                legs.Ellipse(15.5f + p.legL, 3f + p.liftL, 2.6f, 1.4f, Shoe);
                legs.Ellipse(24.5f + p.legR, 3f + p.liftR, 2.6f, 1.4f, Shoe);
            }

            // 뒤쪽 팔 (오른팔, 몸 뒤)
            P backArm = new P(SpitterW, SpitterH);
            DrawArm(backArm, 27f, 31f + b, 1f, -p.swing, p.dead == 1);

            // 가운 (구부정한 어깨, 찢어진 밑단)
            P coat = new P(SpitterW, SpitterH);
            coat.Poly(Coat, new Vector2(12, 32 + b), new Vector2(17, 34.5f + b), new Vector2(23, 34.5f + b), new Vector2(28, 32 + b), new Vector2(30.5f, 13 + b), new Vector2(9.5f, 13 + b));
            // 찢어진 밑단
            for (int x = 10; x <= 30; x += 3)
            {
                int h = (x * 7 + seed) % 3;
                coat.EraseEllipse(x + 0.5f, 12.5f + b, 1.2f, 1f + h);
            }

            coat.Shade(CoatHi, CoatLo);
            coat.Speckle(Blood, 0.045f, 11 + seed % 2, 12f + b, 22f + b);
            coat.Speckle(BloodDark, 0.03f, 23, 12f + b, 30f + b);
            // 열린 앞섶: 드러난 살 + 갈비뼈
            P chest = new P(SpitterW, SpitterH);
            chest.Poly(Flesh, new Vector2(18, 31 + b), new Vector2(22, 31 + b), new Vector2(23.5f, 15 + b), new Vector2(16.5f, 15 + b));
            chest.Shade(FleshHi, FleshLo);
            for (int r = 0; r < 3; r++)
            {
                chest.Line(18, 27 - r * 3 + b, 22, 27 - r * 3 + b, FleshLo);
            }

            coat.Over(chest);
            // 사원증 (M2 와 같은 디테일)
            coat.Rect(24, 24 + (int)b, 25, 27 + (int)b, P.C(236, 236, 240));
            coat.Set(24, 25 + (int)b, P.C(230, 130, 40));

            // 앞쪽 팔 (왼팔)
            P frontArm = new P(SpitterW, SpitterH);
            DrawArm(frontArm, 13f, 31f + b, -1f, p.swing, p.dead == 1);

            // 목 + 산성 주머니
            float headX = cx + (p.dead == 1 ? 1.5f : 0f);
            float headY = 39f + b + p.headBack * 0.8f - (p.dead == 1 ? 1.5f : 0f);
            P neck = new P(SpitterW, SpitterH);
            neck.Limb(cx, 32 + b, headX, headY - 3, 2.2f, 2f, Pale);
            neck.Shade(PaleHi, PaleLo);
            P sac = new P(SpitterW, SpitterH);
            if (p.sac > 0f)
            {
                float rx = 3.4f * p.sac, ry = 2.9f * p.sac;
                float sy = 32.5f + b - (p.sac - 1f) * 0.8f;
                sac.Ellipse(cx, sy, rx, ry, Acid);
                sac.Shade(AcidHi, AcidLo);
                sac.Line(cx - rx * 0.5f, sy + 0.5f, cx - 0.5f, sy - ry * 0.6f, AcidLo);
                sac.Line(cx + rx * 0.6f, sy, cx + 0.5f, sy - ry * 0.5f, AcidLo);
                glow.Ellipse(cx - 0.5f, sy + 0.5f, rx * 0.55f, ry * 0.55f, Glow);
            }

            // 머리 (창백한 대머리, 처진 턱, 깨진 안경)
            P head = new P(SpitterW, SpitterH);
            head.Ellipse(headX, headY, 5f, 5.5f, Pale);
            head.Ellipse(headX, headY - 4.2f, 3.6f, 2.2f, Pale);
            head.Shade(PaleHi, PaleLo);
            head.Set((int)headX - 2, (int)(headY + 5), Hair);
            head.Set((int)headX + 1, (int)(headY + 5), Hair);
            head.Set((int)headX + 3, (int)(headY + 4), Hair);
            head.Line(headX - 4, headY + 3, headX - 2, headY + 5, Hair);
            // 안경
            float ey = headY + 0.5f;
            head.Ellipse(headX - 2.3f, ey, 1.6f, 1.4f, Lens);
            head.Ellipse(headX + 2.3f, ey, 1.6f, 1.4f, Lens);
            head.Ring(headX - 2.3f, ey, 1.7f, Rim);
            head.Ring(headX + 2.3f, ey, 1.7f, Rim);
            head.Set((int)(headX + 3f), (int)(ey + 1f), P.C(240, 250, 250)); // 깨진 렌즈 반짝임
            head.Line(headX - 0.6f, ey + 0.4f, headX + 0.6f, ey + 0.4f, Rim);
            // 발광 눈동자
            head.Set((int)(headX - 2.3f), (int)ey, AcidHi);
            head.Set((int)(headX + 2.3f), (int)ey, AcidHi);
            glow.Set((int)(headX - 2.3f), (int)ey, Glow);
            glow.Set((int)(headX + 2.3f), (int)ey, Glow);
            // 입
            float my = headY - 3.8f;
            if (p.mouthOpen)
            {
                head.Ellipse(headX, my, 2.6f, 2.3f, Maw);
                head.Set((int)headX - 2, (int)(my + 1.5f), Tooth);
                head.Set((int)headX - 1, (int)(my + 2f), Tooth);
                head.Set((int)headX + 1, (int)(my + 2f), Tooth);
                head.Set((int)headX + 2, (int)(my + 1.5f), Tooth);
                head.Ellipse(headX, my - 0.5f, 1.3f, 1f, AcidHi);
                glow.Ellipse(headX, my - 0.5f, 1.5f, 1.2f, Glow);
            }
            else
            {
                head.Line(headX - 2, my, headX + 2, my, Maw);
                head.Set((int)headX - 1, (int)my - 1, Acid); // 침이 흘러내림
                head.Set((int)headX - 1, (int)my - 2, Acid);
            }

            // 합성 순서: 뒤팔 → 다리 → 가운 → 목 → 주머니 → 앞팔 → 머리
            outCanvas.Over(backArm);
            outCanvas.Over(legs);
            outCanvas.Over(coat);
            outCanvas.Over(neck);
            outCanvas.Over(sac);
            outCanvas.Over(frontArm);
            outCanvas.Over(head);
            outCanvas.Outline(Outline);
        }

        private static void DrawArm(P c, float sx, float sy, float side, float swing, bool limp)
        {
            float ex = sx + side * 1.5f + swing * 0.6f, ey = sy - 8f;
            float hx = sx + side * 2f + swing * 1.4f, hy = limp ? sy - 18f : sy - 16f;
            P sleeve = new P(c.W, c.H);
            sleeve.Limb(sx, sy, ex, ey, 2.2f, 2f, Coat);
            sleeve.Shade(CoatHi, CoatLo);
            P fore = new P(c.W, c.H);
            fore.Limb(ex, ey, hx, hy, 1.6f, 1.3f, Flesh);
            fore.Shade(FleshHi, FleshLo);
            // 길게 자란 손가락
            fore.Line(hx - 1, hy, hx - 1.5f, hy - 3, FleshLo);
            fore.Line(hx, hy, hx, hy - 3.5f, FleshLo);
            fore.Line(hx + 1, hy, hx + 1.5f, hy - 3, FleshLo);
            c.Over(fore);
            c.Over(sleeve);
        }

        private static void DrawSpitterCorpse(P outCanvas, P glow, int stage, int seed)
        {
            P c = new P(SpitterW, SpitterH);
            if (stage == 2)
            {
                // 앞으로 고꾸라짐: 무릎 꿇은 몸이 앞으로 숙여진 실루엣
                c.Limb(15, 4, 25, 4, 2.2f, 2.2f, Slacks);
                P coat = new P(SpitterW, SpitterH);
                coat.Poly(Coat, new Vector2(9, 5), new Vector2(31, 5), new Vector2(28, 15), new Vector2(12, 15));
                coat.Shade(CoatHi, CoatLo);
                coat.Speckle(Blood, 0.12f, 5);
                c.Over(coat);
                c.Limb(12, 13, 8, 4, 1.6f, 1.3f, Flesh);
                c.Limb(28, 13, 32, 4, 1.6f, 1.3f, Flesh);
                P head = new P(SpitterW, SpitterH);
                head.Ellipse(20, 15, 4.5f, 4f, Pale);
                head.Shade(PaleHi, PaleLo);
                head.Ring(18, 15, 1.5f, Rim);
                head.Ring(22, 15, 1.5f, Rim);
                c.Over(head);
                // 터진 주머니에서 쏟아진 산
                P acid = new P(SpitterW, SpitterH);
                acid.Ellipse(20, 9, 5f, 2.5f, AcidHi);
                acid.Ellipse(14, 8, 1.4f, 1.2f, Acid);
                acid.Ellipse(27, 9, 1.2f, 1f, Acid);
                c.Over(acid);
                glow.Ellipse(20, 9, 4f, 2f, Glow);
            }
            else
            {
                // 바닥에 늘어진 시체 + 산성 웅덩이
                P pool = new P(SpitterW, SpitterH);
                pool.Ellipse(20, 4, 15f, 3.2f, Acid);
                pool.Shade(AcidHi, AcidLo);
                glow.Ellipse(20, 4, 12f, 2.2f, P.C(160, 230, 110, 200));
                P coat = new P(SpitterW, SpitterH);
                coat.Ellipse(19, 6, 11f, 3.4f, Coat);
                coat.Ellipse(12, 6.5f, 3f, 2.5f, Coat);
                coat.Shade(CoatHi, CoatLo);
                coat.Speckle(Blood, 0.15f, 9 + seed);
                c.Over(pool);
                c.Over(coat);
                c.Limb(27, 6, 33, 4, 1.4f, 1.2f, Flesh);
                c.Limb(10, 5, 6, 3, 1.4f, 1.2f, Flesh);
                P head = new P(SpitterW, SpitterH);
                head.Ellipse(29.5f, 7.5f, 3.6f, 3f, Pale);
                head.Shade(PaleHi, PaleLo);
                head.Ring(28.5f, 8f, 1.3f, Rim);
                c.Over(head);
            }

            c.Outline(Outline);
            outCanvas.Over(c);
        }

        // ═══════════════ 보스 ═══════════════
        // 연구소 타일셋 밀도(16 PPU)로 다시 그린 부위별 픽셀아트. 몸통 64x52 = 4 x 3.25 유닛 (플레이어 키의 약 2.3배).
        // 비대칭: 왼쪽 거대한 어깨 혹 + 거대 팔 1개, 오른쪽 작은 혹, 몸통에 파묻힌 얼굴 4개, 아래쪽 배 입.

        public const int TorsoW = 64, TorsoH = 52;
        public const int BellyW = 28, BellyH = 14;
        public const int BigArmW = 24, BigArmH = 46;
        public const int SmallArmW = 8, SmallArmH = 18;
        public const int LegW = 10, LegH = 26;

        private static readonly Color32 BossOutline = P.C(38, 20, 32);

        private static void GenerateBoss()
        {
            P torso = new P(TorsoW, TorsoH);
            P torsoGlow = new P(TorsoW, TorsoH);
            DrawTorso(torso, torsoGlow);
            Save(torso, "Boss_Torso");
            Save(torsoGlow, "Boss_Torso_Glow");

            for (int f = 0; f < 3; f++)
            {
                P belly = new P(BellyW, BellyH);
                P bellyGlow = new P(BellyW, BellyH);
                DrawBelly(belly, bellyGlow, f);
                Save(belly, "Boss_Belly_" + f);
                Save(bellyGlow, "Boss_Belly_Glow_" + f);
            }

            P arm = new P(BigArmW, BigArmH);
            DrawBigArm(arm);
            Save(arm, "Boss_BigArm");

            for (int v = 0; v < 2; v++)
            {
                P small = new P(SmallArmW, SmallArmH);
                DrawSmallArm(small, v);
                Save(small, "Boss_SmallArm_" + v);
                P leg = new P(LegW, LegH);
                DrawLeg(leg, v);
                Save(leg, "Boss_Leg_" + v);
            }
        }

        private static void DrawTorso(P outCanvas, P glow)
        {
            P mass = new P(TorsoW, TorsoH);
            mass.Ellipse(32, 23, 23, 17, Flesh);   // 몸통
            mass.Ellipse(15, 35, 12, 12, Flesh);   // 왼쪽 거대 어깨 혹 (거대 팔이 붙는 곳)
            mass.Ellipse(49, 29, 10, 10, Flesh);   // 오른쪽 혹
            mass.Ellipse(31, 38, 15, 9, Flesh);    // 위쪽 덩어리
            mass.Ellipse(32, 9, 15, 8, Flesh);     // 아래 배
            mass.Ellipse(6, 26, 4, 6, Flesh);
            mass.Shade(FleshHi, FleshLo, 1);
            mass.VerticalShade(46f, 2f, 0.6f);

            // 혹/주름 (작은 덩어리 몇 개)
            System.Random rnd = new System.Random(7);
            for (int i = 0; i < 8; i++)
            {
                float x = 12 + (float)rnd.NextDouble() * 40, y = 10 + (float)rnd.NextDouble() * 34;
                if (mass.Has((int)x, (int)y))
                {
                    P lump = new P(TorsoW, TorsoH);
                    lump.Ellipse(x, y, 1.6f + (float)rnd.NextDouble() * 1.6f, 1.2f + (float)rnd.NextDouble(), Flesh);
                    lump.Shade(FleshHi, FleshLo);
                    lump.ClipTo(mass);
                    mass.Over(lump);
                }
            }

            mass.Speckle(Blood, 0.012f, 3, 4, 40);
            mass.Speckle(BloodDark, 0.01f, 4, 4, 30);

            // 꿰맨 자국 (몸통을 가로지름)
            mass.Line(20, 24, 42, 21, FleshLo);
            for (int x = 21; x < 42; x += 3)
            {
                float y = Mathf.Lerp(24, 21, (x - 20) / 22f);
                mass.Set(x, (int)y + 1, BloodDark);
                mass.Set(x, (int)y - 1, BloodDark);
            }

            // 연구 가운 넝마 (오른쪽 어깨 + 왼쪽 아래)
            P rag = new P(TorsoW, TorsoH);
            rag.Poly(Coat, new Vector2(40, 40), new Vector2(54, 39), new Vector2(60, 30), new Vector2(57, 22), new Vector2(50, 24), new Vector2(44, 32));
            rag.Poly(Coat, new Vector2(10, 18), new Vector2(18, 26), new Vector2(26, 22), new Vector2(24, 12), new Vector2(16, 8));
            rag.EraseEllipse(52, 22, 1f, 1.5f);
            rag.EraseEllipse(56, 25, 1f, 1.5f);
            rag.EraseEllipse(18, 8, 1.2f, 1.5f);
            rag.Shade(CoatHi, CoatLo);
            rag.Speckle(Blood, 0.05f, 12);
            rag.Rect(52, 32, 53, 34, P.C(236, 236, 240)); // 사원증
            rag.Set(52, 33, P.C(230, 130, 40));
            mass.Over(rag);

            // 배 입 자리 (움푹)
            P recess = new P(TorsoW, TorsoH);
            recess.Ellipse(32, 13, 14, 7.5f, P.C(90, 40, 50));
            recess.Shade(P.C(66, 26, 36), P.C(128, 70, 80));
            mass.Over(recess);

            // 빛나는 혈관
            DrawVein(mass, glow, new[] { new Vector2(10, 30), new Vector2(13, 36), new Vector2(11, 42) });
            DrawVein(mass, glow, new[] { new Vector2(46, 18), new Vector2(49, 24) });
            DrawVein(mass, glow, new[] { new Vector2(30, 28), new Vector2(28, 31) });

            // 파묻힌 얼굴들 (연구원) — 1픽셀 눈이 초록으로 빛난다
            DrawFace(mass, glow, 21, 31, 1f, 0);
            DrawFace(mass, glow, 33, 37, 1.15f, 1);   // 안경 쓴 팀장 (가장 큰 얼굴)
            DrawFace(mass, glow, 45, 30, 0.95f, 2);
            DrawFace(mass, glow, 38, 26, 0.8f, 3);    // 눈 감은 얼굴

            mass.Outline(BossOutline);
            outCanvas.Over(mass);
        }

        private static void DrawVein(P c, P glow, Vector2[] pts)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                c.Line(pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y, Acid);
                glow.Line(pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y, P.C(170, 240, 110, 190));
            }
        }

        private static void DrawFace(P c, P glow, float x, float y, float s, int variant)
        {
            P f = new P(c.W, c.H);
            f.Ellipse(x, y, 3.9f * s, 4.6f * s, P.C(104, 52, 62)); // 파묻힌 홈
            P face = new P(c.W, c.H);
            face.Ellipse(x, y, 3.1f * s, 3.8f * s, Pale);
            face.Shade(PaleHi, PaleLo);
            f.Over(face);

            int ey = Mathf.RoundToInt(y + 0.8f * s);
            int exl = Mathf.RoundToInt(x - 1.4f * s), exr = Mathf.RoundToInt(x + 1.4f * s);
            if (variant == 3)
            {
                f.Set(exl, ey, PaleLo);
                f.Set(exl - 1, ey, PaleLo);
                f.Set(exr, ey, PaleLo);
                f.Set(exr + 1, ey, PaleLo);
            }
            else
            {
                f.Set(exl, ey, AcidHi);
                f.Set(exr, ey, AcidHi);
                f.Set(exl, ey + 1, Maw);
                f.Set(exr, ey + 1, Maw);
                glow.Set(exl, ey, Glow);
                glow.Set(exr, ey, Glow);
            }

            if (variant == 1)
            {
                // 안경 (테만)
                f.Set(exl - 1, ey, Rim);
                f.Set(exr + 1, ey, Rim);
                f.Set(exl, ey + 1, Rim);
                f.Set(exr, ey + 1, Rim);
                f.Set(Mathf.RoundToInt(x), ey + 1, Rim);
            }

            if (variant == 2)
            {
                f.Line(x - 3f * s, y + 3f * s, x + 1f * s, y + 4f * s, Hair);
                f.Line(x - 3.2f * s, y + 2f * s, x - 3.4f * s, y - 1f * s, Hair);
            }

            // 비명 지르는 입
            int my = Mathf.RoundToInt(y - 1.8f * s);
            f.Set(Mathf.RoundToInt(x), my, Maw);
            f.Set(Mathf.RoundToInt(x), my - 1, Maw);
            if (s > 1f)
            {
                f.Set(Mathf.RoundToInt(x) + 1, my, Maw);
                f.Set(Mathf.RoundToInt(x) + 1, my - 1, Maw);
            }

            if (variant == 0)
            {
                f.Set(Mathf.RoundToInt(x), my - 2, Blood);
            }

            c.Over(f);
        }

        private static void DrawBelly(P outCanvas, P glow, int frame)
        {
            float cx = BellyW / 2f, cy = BellyH / 2f;
            P lips = new P(BellyW, BellyH);
            lips.Ellipse(cx, cy, 13f, 6.2f, P.C(158, 76, 88));
            lips.Shade(P.C(196, 112, 120), P.C(106, 44, 58));
            outCanvas.Over(lips);

            if (frame == 0)
            {
                for (int x = 3; x < BellyW - 3; x++)
                {
                    int y = Mathf.RoundToInt(cy + Mathf.Sin(x * 0.7f) * 0.6f);
                    outCanvas.Set(x, y, Maw);
                    if (x % 3 == 0)
                    {
                        outCanvas.Set(x, y - 1, Tooth);
                    }
                    else if (x % 3 == 1)
                    {
                        outCanvas.Set(x, y + 1, Tooth);
                    }
                }
            }
            else
            {
                float rx = frame == 1 ? 9.5f : 11f;
                float ry = frame == 1 ? 2.6f : 4.8f;
                P maw = new P(BellyW, BellyH);
                maw.Ellipse(cx, cy, rx, ry, Maw);
                outCanvas.Over(maw);
                P throat = new P(BellyW, BellyH);
                throat.Ellipse(cx, cy, rx * 0.4f, ry * 0.45f, P.C(150, 200, 80));
                throat.Ellipse(cx, cy, rx * 0.2f, ry * 0.25f, P.C(230, 255, 170));
                outCanvas.Over(throat);
                glow.Ellipse(cx, cy, rx * 0.6f, ry * 0.65f, P.C(200, 255, 150, 200));
                glow.Ellipse(cx, cy, rx * 0.3f, ry * 0.35f, P.C(255, 255, 230));
                // 위아래 이빨 (2px 간격)
                for (float x = cx - rx + 1.5f; x < cx + rx - 1f; x += 2f)
                {
                    float k = (x - cx) / rx;
                    float h = ry * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k));
                    outCanvas.Set((int)x, Mathf.FloorToInt(cy + h - 0.5f), Tooth);
                    outCanvas.Set((int)x + 1, Mathf.CeilToInt(cy - h + 0.5f), Tooth);
                    if (frame == 2 && h > 3f)
                    {
                        outCanvas.Set((int)x, Mathf.FloorToInt(cy + h - 1.5f), Tooth);
                        outCanvas.Set((int)x + 1, Mathf.CeilToInt(cy - h + 1.5f), Tooth);
                    }
                }
            }

            outCanvas.Outline(BossOutline);
        }

        private static void DrawBigArm(P outCanvas)
        {
            P arm = new P(BigArmW, BigArmH);
            arm.Ellipse(12, 40, 7.5f, 5f, Flesh);                 // 어깨
            arm.Limb(12, 40, 11, 26, 6f, 4.5f, Flesh);            // 위팔
            arm.Ellipse(11, 25, 5f, 4f, Flesh);                   // 팔꿈치
            arm.Limb(11, 25, 12, 11, 4.5f, 6.5f, Flesh);          // 아래팔 (점점 굵어짐)
            arm.Ellipse(12, 8, 8f, 4.6f, Flesh);                  // 손
            arm.Shade(FleshHi, FleshLo, 1);
            arm.VerticalShade(45f, 0f, 0.72f);
            arm.Line(8, 34, 9, 28, FleshLo);
            arm.Line(15, 20, 14, 14, FleshLo);
            arm.Speckle(Blood, 0.015f, 31, 0, 24);

            P sleeve = new P(BigArmW, BigArmH);
            sleeve.Poly(Coat, new Vector2(4, 45), new Vector2(20, 45), new Vector2(19, 36), new Vector2(16, 33), new Vector2(13, 36), new Vector2(9, 32), new Vector2(5, 36));
            sleeve.Shade(CoatHi, CoatLo);
            sleeve.Speckle(Blood, 0.06f, 32);
            arm.Over(sleeve);

            arm.Line(13, 24, 14, 18, Acid); // 혈관

            // 뼈 갈고리 3개 + 엄지
            P claws = new P(BigArmW, BigArmH);
            claws.Limb(6, 6, 2, 0, 1.6f, 0.5f, Bone);
            claws.Limb(12, 5, 12, 0, 1.7f, 0.5f, Bone);
            claws.Limb(18, 6, 22, 0, 1.6f, 0.5f, Bone);
            claws.Limb(19, 10, 23, 8, 1.3f, 0.5f, Bone);
            claws.Shade(P.C(250, 246, 232), BoneLo);
            claws.Set(2, 0, Blood);
            claws.Set(12, 0, Blood);
            claws.Set(22, 0, Blood);
            arm.Over(claws);

            arm.Outline(BossOutline);
            outCanvas.Over(arm);
        }

        private static void DrawSmallArm(P outCanvas, int variant)
        {
            Color32 b = variant == 0 ? Pale : Flesh, hi = variant == 0 ? PaleHi : FleshHi, lo = variant == 0 ? PaleLo : FleshLo;
            P a = new P(SmallArmW, SmallArmH);
            a.Limb(4, 16, 4, 4, 1.5f, 1.2f, b);
            a.Ellipse(4, 3, 2f, 1.6f, b);
            a.Shade(hi, lo);
            a.Set(2, 1, lo);
            a.Set(4, 0, lo);
            a.Set(6, 1, lo);
            P cuff = new P(SmallArmW, SmallArmH);
            cuff.Rect(2, 14, 5, 17, Coat);
            cuff.Shade(CoatHi, CoatLo);
            if (variant == 1)
            {
                cuff.Speckle(Blood, 0.35f, 40);
            }

            a.Over(cuff);
            a.Outline(BossOutline);
            outCanvas.Over(a);
        }

        private static void DrawLeg(P outCanvas, int variant)
        {
            bool trousers = variant == 0;
            Color32 baseC = trousers ? Slacks : Flesh, hi = trousers ? SlacksHi : FleshHi, lo = trousers ? SlacksLo : FleshLo;
            P l = new P(LegW, LegH);
            l.Limb(5, 25, 6, 13, 2.3f, 1.8f, baseC);
            l.Ellipse(6, 13, 1.9f, 1.7f, baseC);
            l.Limb(6, 13, 4, 3, 1.7f, 1.3f, baseC);
            l.Shade(hi, lo);
            if (trousers)
            {
                l.Ellipse(3.5f, 1.8f, 2.6f, 1.4f, Shoe);
                l.Speckle(Blood, 0.05f, 50);
            }
            else
            {
                P foot = new P(LegW, LegH);
                foot.Ellipse(3.5f, 2f, 2.4f, 1.5f, Flesh);
                foot.Shade(FleshHi, FleshLo);
                foot.Set(1, 0, FleshLo);
                foot.Set(4, 0, FleshLo);
                l.Over(foot);
                l.Speckle(Blood, 0.06f, 51);
            }

            l.Outline(BossOutline);
            outCanvas.Over(l);
        }
    }
}
