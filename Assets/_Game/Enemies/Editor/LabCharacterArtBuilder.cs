using System;
using System.Collections.Generic;
using System.IO;
using Unleash.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Characters ▸ Build Character Skins
    /// 연구소 타일셋 팩에 들어 있는 cast 애니메이션 시트(16x16 타일 밀도, 4방향)를 잘라서
    /// 팔레트를 바꾸고(감염/변이) 발광 레이어를 따로 뽑아 LabCharacterSkin 에셋으로 만든다.
    ///   Player  ← agent        : 전술 조끼(청록) + 호박색 스트랩 + 고글
    ///   Husk    ← test_subject : 회보라 시체 피부, 피 얼룩 환자복, 초록 발광 눈 (근접 적)
    ///   Spitter ← chemist      : 병든 초록 피부, 산성 얼룩 가운, 목/가슴 발광 + 고글 발광 (원거리 적)
    /// 원본 팩 파일은 읽기만 한다 (임포트 설정도 건드리지 않음). 결과는 Assets/_Game/Characters 아래.
    /// 여러 번 실행해도 같은 결과.
    /// </summary>
    public static class LabCharacterArtBuilder
    {
        public const string CastDir = "Assets/_Game/Sprites/Research_Lab_-_Top_Down_RPG_Tileset_[16x16]/Research_Lab_-_Top_Down_RPG_Tileset_[16x16]/16/animations/cast/";
        public const string OutDir = "Assets/_Game/Characters";
        public const string PlayerSkin = OutDir + "/Player.asset";
        public const string HuskSkin = OutDir + "/Husk.asset";
        public const string HuskGlowSkin = OutDir + "/Husk_Glow.asset";
        public const string SpitterSkin = OutDir + "/Spitter.asset";
        public const string SpitterGlowSkin = OutDir + "/Spitter_Glow.asset";
        public const int PPU = 16;

        private static readonly string[] Dirs = { "down", "up", "left", "right" };

        private delegate void FrameOp(Color32[] px, Color32[] glow, int w, int h, string clip, string dir, int frame);

        private class ClipDef
        {
            public string name, src;
            public float fps;
            public bool loop;
            public ClipDef(string name, string src, float fps, bool loop) { this.name = name; this.src = src; this.fps = fps; this.loop = loop; }
        }

        private class SkinDef
        {
            public string id, cast, asset, glowAsset;
            public float pivotY;
            public ClipDef[] clips;
            public Dictionary<int, Color32> recolor = new Dictionary<int, Color32>();
            public HashSet<int> glowColors = new HashSet<int>(); // 바꾼 뒤 색 기준
            public FrameOp op;
        }

        [MenuItem("UNLEASH/Characters/Build Character Skins", priority = 0)]
        public static void BuildAll()
        {
            foreach (SkinDef d in Defs())
            {
                Build(d);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[LabCharacterArtBuilder] 완료: " + OutDir);
        }

        private static int Key(int r, int g, int b) { return (r << 16) | (g << 8) | b; }
        private static int Key(Color32 c) { return Key(c.r, c.g, c.b); }
        private static Color32 C(int r, int g, int b, int a = 255) { return new Color32((byte)r, (byte)g, (byte)b, (byte)a); }

        private static void Map(SkinDef d, int r, int g, int b, Color32 to, bool glow = false)
        {
            d.recolor[Key(r, g, b)] = to;
            if (glow)
            {
                d.glowColors.Add(Key(to));
            }
        }

        private static IEnumerable<SkinDef> Defs()
        {
            // ── 플레이어: 요원 → 전술 조끼 ──
            SkinDef p = new SkinDef
            {
                id = "Player", cast = "agent", asset = PlayerSkin, pivotY = 11f / 32f,
                clips = new[]
                {
                    new ClipDef("idle", "idle", 3f, true),
                    new ClipDef("walk", "walk", 8f, true),
                    new ClipDef("hurt", "hurt", 16f, false),
                    new ClipDef("death", "knockdown", 14f, false),
                    new ClipDef("down", "knocked_out", 6f, true),
                    new ClipDef("getup", "get_up", 16f, false),
                },
            };
            Map(p, 50, 56, 73, C(52, 80, 86));
            Map(p, 38, 42, 56, C(34, 54, 60));
            Map(p, 68, 75, 96, C(88, 126, 122));
            Map(p, 28, 28, 36, C(206, 150, 58));    // 넥타이 → 호박색 장비 스트랩
            Map(p, 36, 36, 46, C(30, 48, 56));      // 선글라스 → 고글
            Map(p, 232, 234, 240, C(150, 236, 226)); // 렌즈 반사
            p.op = PlayerOp;
            yield return p;

            // ── 근접 적: 피실험체 → 허스크 ──
            SkinDef h = new SkinDef
            {
                id = "Husk", cast = "test_subject", asset = HuskSkin, glowAsset = HuskGlowSkin, pivotY = 11f / 32f,
                clips = new[]
                {
                    new ClipDef("idle", "idle", 3f, true),
                    new ClipDef("walk", "walk", 9f, true),
                    new ClipDef("ready", "fight_idle", 10f, true),
                    new ClipDef("attack", "punch_combo", 20f, false),
                    new ClipDef("hurt", "hurt", 16f, false),
                    new ClipDef("death", "knockdown", 16f, false),
                },
            };
            Map(h, 219, 163, 124, C(150, 140, 152));
            Map(h, 180, 122, 89, C(100, 88, 108));
            Map(h, 232, 184, 146, C(180, 172, 182));
            Map(h, 227, 157, 134, C(140, 78, 92));
            Map(h, 47, 47, 66, C(190, 255, 120), true); // 눈 → 발광
            Map(h, 196, 220, 222, C(176, 182, 168));
            Map(h, 156, 192, 196, C(132, 142, 132));
            Map(h, 122, 162, 168, C(92, 104, 96));
            h.op = HuskOp;
            yield return h;

            // ── 원거리 적: 화학자 → 스피터 ──
            SkinDef s = new SkinDef
            {
                id = "Spitter", cast = "chemist", asset = SpitterSkin, glowAsset = SpitterGlowSkin, pivotY = 0.5f / 32f,
                clips = new[]
                {
                    new ClipDef("idle", "idle", 3f, true),
                    new ClipDef("walk", "walk", 7f, true),
                    new ClipDef("spit", "hurt", 12f, false),
                    new ClipDef("hurt", "hurt", 16f, false),
                    new ClipDef("death", "knockdown", 14f, false),
                },
            };
            Map(s, 180, 124, 88, C(122, 138, 96));
            Map(s, 212, 218, 228, C(188, 194, 180));
            Map(s, 180, 188, 203, C(142, 150, 138));
            Map(s, 238, 241, 246, C(214, 220, 204));
            Map(s, 58, 102, 168, C(160, 240, 96), true);  // 셔츠/넥타이 → 발광하는 목·가슴
            Map(s, 44, 79, 134, C(96, 182, 60), true);
            Map(s, 124, 196, 200, C(190, 255, 120), true); // 고글
            Map(s, 214, 242, 242, C(240, 255, 200), true);
            Map(s, 47, 111, 120, C(56, 108, 44));
            s.op = SpitterOp;
            yield return s;
        }

        // ═══════════════ 프레임 가공 ═══════════════

        private static bool IsFrameBody(Color32 c) { return c.a > 0; }

        private static void Bounds(Color32[] px, int w, int h, out int minX, out int minY)
        {
            minX = w;
            minY = h;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (px[y * w + x].a > 0)
                    {
                        minX = Mathf.Min(minX, x);
                        minY = Mathf.Min(minY, y);
                    }
                }
            }
        }

        private static uint Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint hh = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                hh = (hh ^ (hh >> 13)) * 1274126177u;
                return hh ^ (hh >> 16);
            }
        }

        /// <summary>주어진 색 위에만 결정적(프레임 간 안정적) 얼룩.</summary>
        private static void Stain(Color32[] px, int w, int h, HashSet<int> on, Color32 a, Color32 b, float prob, int seed)
        {
            int mx, my;
            Bounds(px, w, h, out mx, out my);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[y * w + x];
                    if (c.a == 0 || !on.Contains(Key(c)))
                    {
                        continue;
                    }

                    uint r = Hash(x - mx, y - my, seed);
                    if ((r % 1000) < prob * 1000f)
                    {
                        px[y * w + x] = (r & 1024) != 0 ? a : b;
                    }
                }
            }
        }

        private static void PlayerOp(Color32[] px, Color32[] glow, int w, int h, string clip, string dir, int frame)
        {
            // 렌즈 반사만 살짝 빛나게 (어둠 속에서 플레이어 시선 방향이 보이도록)
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a > 0 && Key(px[i]) == Key(150, 236, 226))
                {
                    glow[i] = C(170, 255, 240, 200);
                }
            }
        }

        private static void HuskOp(Color32[] px, Color32[] glow, int w, int h, string clip, string dir, int frame)
        {
            HashSet<int> gown = new HashSet<int> { Key(176, 182, 168), Key(132, 142, 132), Key(92, 104, 96) };
            Stain(px, w, h, gown, C(128, 30, 40), C(86, 20, 30), 0.16f, 11);
            HashSet<int> skin = new HashSet<int> { Key(150, 140, 152), Key(180, 172, 182) };
            Stain(px, w, h, skin, C(100, 70, 96), C(118, 40, 52), 0.07f, 12);

            // 정면: 두 눈 사이 아래에 찢어진 입 + 피 흘림
            int eye = Key(190, 255, 120);
            List<Vector2Int> eyes = new List<Vector2Int>();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (px[y * w + x].a > 0 && Key(px[y * w + x]) == eye)
                    {
                        eyes.Add(new Vector2Int(x, y));
                    }
                }
            }

            if (dir == "down" && eyes.Count >= 2)
            {
                int ex0 = int.MaxValue, ex1 = int.MinValue, ey = int.MaxValue;
                foreach (Vector2Int e in eyes)
                {
                    ex0 = Mathf.Min(ex0, e.x);
                    ex1 = Mathf.Max(ex1, e.x);
                    ey = Mathf.Min(ey, e.y);
                }

                int my = ey - 2;
                for (int x = ex0 + 1; x < ex1; x++)
                {
                    Set(px, w, h, x, my, C(60, 10, 20));
                }

                Set(px, w, h, ex0 + 1, my - 1, C(140, 30, 40));
                Set(px, w, h, ex1 - 1, my - 1, C(236, 228, 210)); // 이빨
                Set(px, w, h, ex0 + 2, my + 1, C(236, 228, 210));
            }

            foreach (Vector2Int e in eyes)
            {
                glow[e.y * w + e.x] = C(200, 255, 140);
            }
        }

        private static void SpitterOp(Color32[] px, Color32[] glow, int w, int h, string clip, string dir, int frame)
        {
            HashSet<int> coat = new HashSet<int> { Key(188, 194, 180), Key(142, 150, 138), Key(214, 220, 204) };
            Stain(px, w, h, coat, C(122, 170, 70), C(80, 120, 52), 0.09f, 21);
            Stain(px, w, h, coat, C(110, 40, 44), C(110, 40, 44), 0.025f, 22);

            HashSet<int> glowing = new HashSet<int> { Key(160, 240, 96), Key(96, 182, 60), Key(190, 255, 120), Key(240, 255, 200) };
            int lowestGlowY = int.MaxValue, glowX = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color32 c = px[y * w + x];
                    if (c.a > 0 && glowing.Contains(Key(c)))
                    {
                        glow[y * w + x] = c;
                        if (Key(c) == Key(160, 240, 96) && y < lowestGlowY)
                        {
                            lowestGlowY = y;
                            glowX = x;
                        }
                    }
                }
            }

            // 가슴 발광 아래로 산성 침이 한 방울 (정면/측면)
            if (dir != "up" && lowestGlowY != int.MaxValue && clip != "death")
            {
                int dy = lowestGlowY - 1 - (frame % 2);
                if (dy >= 0 && px[dy * w + glowX].a > 0)
                {
                    Set(px, w, h, glowX, dy, C(150, 230, 90));
                    glow[dy * w + glowX] = C(170, 255, 110, 200);
                }
            }
        }

        private static void Set(Color32[] px, int w, int h, int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < w && y < h && px[y * w + x].a > 0)
            {
                px[y * w + x] = c;
            }
        }

        // ═══════════════ 빌드 ═══════════════

        private static int FrameWidth(string src)
        {
            return src == "knockdown" || src == "knocked_out" || src == "get_up" ? 32 : 16;
        }

        private static void Build(SkinDef d)
        {
            string dir = OutDir + "/Art/" + d.id;
            Directory.CreateDirectory(dir);
            List<string> written = new List<string>();
            List<string> writtenGlow = new List<string>();

            // 1) PNG 생성
            foreach (ClipDef clip in d.clips)
            {
                foreach (string dname in Dirs)
                {
                    string src = CastDir + d.cast + "/" + clip.src + "_" + dname + ".png";
                    if (!File.Exists(src))
                    {
                        continue;
                    }

                    Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    t.LoadImage(File.ReadAllBytes(src));
                    int fw = FrameWidth(clip.src);
                    int fh = t.height;
                    int n = t.width / fw;
                    Color32[] all = t.GetPixels32();
                    Color32[] outPx = new Color32[all.Length];
                    Color32[] glowPx = new Color32[all.Length];
                    for (int f = 0; f < n; f++)
                    {
                        Color32[] fr = new Color32[fw * fh];
                        Color32[] gl = new Color32[fw * fh];
                        for (int y = 0; y < fh; y++)
                        {
                            for (int x = 0; x < fw; x++)
                            {
                                Color32 c = all[y * t.width + f * fw + x];
                                Color32 to;
                                if (c.a > 0 && d.recolor.TryGetValue(Key(c), out to))
                                {
                                    to.a = c.a;
                                    c = to;
                                }

                                fr[y * fw + x] = c;
                            }
                        }

                        if (d.op != null)
                        {
                            d.op(fr, gl, fw, fh, clip.name, dname, f);
                        }

                        for (int y = 0; y < fh; y++)
                        {
                            for (int x = 0; x < fw; x++)
                            {
                                outPx[y * t.width + f * fw + x] = fr[y * fw + x];
                                glowPx[y * t.width + f * fw + x] = gl[y * fw + x];
                            }
                        }
                    }

                    UnityEngine.Object.DestroyImmediate(t);
                    string name = clip.name + "_" + dname;
                    WritePng(dir + "/" + name + ".png", outPx, n * fw, fh);
                    written.Add(name);
                    if (d.glowAsset != null)
                    {
                        WritePng(dir + "/" + name + "_glow.png", glowPx, n * fw, fh);
                        writtenGlow.Add(name + "_glow");
                    }
                }
            }

            AssetDatabase.Refresh();

            // 2) 임포트 + 슬라이스
            foreach (ClipDef clip in d.clips)
            {
                foreach (string dname in Dirs)
                {
                    string name = clip.name + "_" + dname;
                    if (written.Contains(name))
                    {
                        Slice(dir + "/" + name + ".png", FrameWidth(clip.src), d.pivotY, name);
                    }

                    if (writtenGlow.Contains(name + "_glow"))
                    {
                        Slice(dir + "/" + name + "_glow.png", FrameWidth(clip.src), d.pivotY, name + "_glow");
                    }
                }
            }

            // 3) 스킨 에셋
            MakeSkin(d.asset, d, dir, "");
            if (d.glowAsset != null)
            {
                MakeSkin(d.glowAsset, d, dir, "_glow");
            }
        }

        private static void WritePng(string path, Color32[] px, int w, int h)
        {
            Texture2D o = new Texture2D(w, h, TextureFormat.RGBA32, false);
            o.SetPixels32(px);
            o.Apply();
            File.WriteAllBytes(path, o.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(o);
        }

        private static void Slice(string path, int fw, float pivotY, string prefix)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null)
            {
                return;
            }

            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = PPU;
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
            int n = Mathf.Max(1, w / fw);
            SpriteMetaData[] metas = new SpriteMetaData[n];
            for (int i = 0; i < n; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = prefix + "_" + i,
                    rect = new Rect(i * fw, 0, fw, h),
                    alignment = (int)SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, pivotY),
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
            foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                Sprite sp = o as Sprite;
                if (sp != null && sp.name.StartsWith(prefix + "_"))
                {
                    list.Add(sp);
                }
            }

            list.Sort((a, b) => Index(a.name).CompareTo(Index(b.name)));
            return list.Count > 0 ? list.ToArray() : null;
        }

        private static int Index(string spriteName)
        {
            int u = spriteName.LastIndexOf('_');
            int i;
            return u >= 0 && int.TryParse(spriteName.Substring(u + 1), out i) ? i : 0;
        }

        private static void MakeSkin(string assetPath, SkinDef d, string dir, string suffix)
        {
            LabCharacterSkin skin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(assetPath);
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<LabCharacterSkin>();
                AssetDatabase.CreateAsset(skin, assetPath);
            }

            skin.clips.Clear();
            foreach (ClipDef c in d.clips)
            {
                LabCharacterSkin.Clip clip = new LabCharacterSkin.Clip { name = c.name, fps = c.fps, loop = c.loop };
                clip.down = Load(dir + "/" + c.name + "_down" + suffix + ".png", c.name + "_down" + suffix);
                clip.up = Load(dir + "/" + c.name + "_up" + suffix + ".png", c.name + "_up" + suffix);
                clip.left = Load(dir + "/" + c.name + "_left" + suffix + ".png", c.name + "_left" + suffix);
                clip.right = Load(dir + "/" + c.name + "_right" + suffix + ".png", c.name + "_right" + suffix);
                skin.clips.Add(clip);
            }

            EditorUtility.SetDirty(skin);
        }
    }
}
