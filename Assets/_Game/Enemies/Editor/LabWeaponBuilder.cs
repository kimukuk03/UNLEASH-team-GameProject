using System;
using System.Collections.Generic;
using System.IO;
using Unleash.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Characters ▸ Build Weapons (+ Apply To Open Scene)
    /// 플레이 가능한 무기 4종과 그 연출을 만든다 (원본 GunController / Bullet / Player.prefab 은 건드리지 않는다).
    ///   M9 권총     : 기본 (예비탄 무한, 반자동)          — 기존 LabBullet 그대로
    ///   펌프 샷건   : 근거리 강타 (펠릿 7발 부채꼴, 짧은 사거리)
    ///   VX-9 SMG    : 안정적 연사 (전자동, 약한 탄퍼짐 누적)
    ///   UV 방출기   : 실험 무기 (피해는 낮지만 그림자 보호막을 직접 깎는다 → 손전등 없이 보호막 제거)
    /// 결과물:
    ///   Characters/Art/Weapon/*.png            총 / 예광탄 / 탄약 상자 픽셀 스프라이트 (16 PPU)
    ///   Characters/Prefabs/LabBullet_*.prefab   LabBullet 의 Variant (무기별 Bullet 피해/속도/수명)
    ///   Characters/Prefabs/LabMuzzle_*.prefab   LabMuzzleFlash 의 Variant (색/크기)
    ///   Characters/Weapons/*.asset              LabWeaponData
    ///   Enemies/Audio/sfx_gun_*.wav             무기별 합성 효과음
    /// </summary>
    public static class LabWeaponBuilder
    {
        public const string WeaponDir = LabCharacterArtBuilder.OutDir + "/Weapons";
        public const string ArtDir = LabWeaponFxBuilder.ArtDir;
        public const string PrefabDir = LabWeaponFxBuilder.PrefabDir;
        public const string AudioDir = "Assets/_Game/Enemies/Audio";
        private const string UnlitMat = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        private const int Rate = 22050;

        public static readonly string[] Ids = { "pistol", "shotgun", "smg", "uv" };

        public static string DataPath(string id) { return WeaponDir + "/" + id + ".asset"; }

        // ═══════════════ 스프라이트 ═══════════════

        // 모든 총: 총열 줄이 위에서 3번째 줄(r2), 높이 7 → 피벗 y = 1.3px (GunController 의 (0.05, 0.2) 생성 위치와 맞음)
        private static readonly string[] Shotgun =
        {
            "....oooooooooooooooo",
            "oooohhhhhhhhhhhhhhho",
            "owwwsssssssssssssbbb",
            "owwwdddddoooooooooo.",
            "oggo..oowwwwwwo.....",
            "oggo..oowwwwwwo.....",
            ".oo....oooooooo.....",
        };

        private static readonly string[] Smg =
        {
            "..oooooooooo..",
            ".ohhhhhhhhhho.",
            "ossssssssssbbb",
            "odddddddddoo..",
            "oggo.okko.....",
            "oggo.okko.....",
            ".oo..okko.....",
            ".....okko.....",
            ".....oooo.....",
        };

        private static readonly string[] Uv =
        {
            "..oooooooooooo..",
            ".ohhhhhhhhhhhho.",
            "osskcccckssvvvvb",
            "odddkcccckdddddo",
            "oggo.ooooooo....",
            "oggo.oyyyyo.....",
            ".oo..oooooo.....",
        };

        private static readonly string[] AmmoCrate =
        {
            "..oooooooooooo..",
            ".ottttttttttttto",
            "otkkkkkkkkkkkkto",
            "otkyyokyyokyyoto",
            "otkyyokyyokyyoto",
            "otkyyokyyokyyoto",
            "otkkkkkkkkkkkkto",
            "otssssssssssssto",
            ".oooooooooooooo.",
        };

        private static Color32 Col(char ch)
        {
            switch (ch)
            {
                case 'o': return new Color32(22, 22, 30, 255);
                case 'h': return new Color32(150, 158, 170, 255);
                case 's': return new Color32(92, 98, 112, 255);
                case 'd': return new Color32(56, 60, 72, 255);
                case 'g': return new Color32(46, 42, 50, 255);
                case 'b': return new Color32(30, 30, 38, 255);
                case 'w': return new Color32(126, 82, 52, 255);
                case 'W': return new Color32(86, 54, 36, 255);
                case 'k': return new Color32(40, 44, 54, 255);
                case 'c': return new Color32(120, 236, 255, 255);
                case 'v': return new Color32(160, 120, 255, 255);
                case 'y': return new Color32(236, 190, 70, 255);
                case 't': return new Color32(112, 120, 84, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        private static void WriteGrid(string[] rows, string path)
        {
            int h = rows.Length;
            int w = 0;
            foreach (string r in rows)
            {
                w = Mathf.Max(w, r.Length);
            }

            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    char ch = x < rows[y].Length ? rows[y][x] : '.';
                    t.SetPixel(x, h - 1 - y, Col(ch));
                }
            }

            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        private static void WriteTracer(string path, int w, int h, Color tail, Color head, int headPx)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int x = 0; x < w; x++)
            {
                float k = x / (float)(w - 1);
                Color c = Color.Lerp(new Color(tail.r, tail.g, tail.b, 0f), tail, Mathf.Clamp01(k * 1.3f));
                if (x >= w - headPx)
                {
                    c = head;
                }

                for (int y = 0; y < h; y++)
                {
                    bool edge = h > 1 && (y == 0 || y == h - 1) && h >= 3;
                    t.SetPixel(x, y, edge && x < w - headPx ? new Color(c.r, c.g, c.b, c.a * 0.45f) : c);
                }
            }

            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        private static void ImportSprite(string path, Vector2 pivotPx, bool custom = true)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti == null)
            {
                return;
            }

            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 16;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            int w, h;
            ti.GetSourceTextureWidthAndHeight(out w, out h);
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteAlignment = (int)(custom ? SpriteAlignment.Custom : SpriteAlignment.Center);
            s.spritePivot = new Vector2(pivotPx.x / w, pivotPx.y / h);
            ti.SetTextureSettings(s);
            ti.SaveAndReimport();
        }

        // ═══════════════ 효과음 ═══════════════

        private static float Noise(System.Random r) { return (float)(r.NextDouble() * 2.0 - 1.0); }

        private static float Env(float k, float attack, float release)
        {
            float a = attack > 0f ? Mathf.Clamp01(k / attack) : 1f;
            float r = release > 0f ? Mathf.Clamp01((1f - k) / release) : 1f;
            return a * r;
        }

        private static void WriteWav(string name, float seconds, Func<float, float, float> gen)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            short[] data = new short[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float v = Mathf.Clamp(gen(t, i / (float)n), -1f, 1f);
                data[i] = (short)(v * 32000f);
            }

            using (FileStream fs = new FileStream(Path.Combine(AudioDir, name + ".wav"), FileMode.Create))
            using (BinaryWriter w = new BinaryWriter(fs))
            {
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + n * 2);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(Rate);
                w.Write(Rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(n * 2);
                foreach (short s in data)
                {
                    w.Write(s);
                }
            }
        }

        private static void GenerateSfx()
        {
            Directory.CreateDirectory(AudioDir);
            System.Random rnd = new System.Random(4321);

            // 권총: 짧고 건조한 "탁" + 낮은 울림
            float lp = 0f;
            WriteWav("sfx_gun_pistol", 0.2f, (t, k) =>
            {
                lp = Mathf.Lerp(lp, Noise(rnd), 0.55f);
                return (lp * 0.9f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(190f, 70f, k) * t) * 0.7f) * Env(k, 0.002f, 0.9f) * Mathf.Exp(-k * 4f);
            });

            // 샷건: 굵은 폭발음 + 긴 꼬리, 끝에 펌프 "철컥"
            float lpS = 0f;
            WriteWav("sfx_gun_shotgun", 0.62f, (t, k) =>
            {
                lpS = Mathf.Lerp(lpS, Noise(rnd), 0.22f);
                float boom = (lpS * 1.8f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(120f, 38f, Mathf.Min(1f, k * 3f)) * t) * 0.9f) * Env(k, 0.001f, 0.9f) * Mathf.Exp(-k * 5.5f);
                float pump = k > 0.55f ? Noise(rnd) * Mathf.Exp(-(k - 0.55f) * 90f) * 0.5f : 0f;
                return boom + pump;
            });

            // SMG: 가볍고 빠른 "탁" (연사에도 귀가 아프지 않게 짧게)
            float lpM = 0f;
            WriteWav("sfx_gun_smg", 0.11f, (t, k) =>
            {
                lpM = Mathf.Lerp(lpM, Noise(rnd), 0.7f);
                return (lpM * 0.75f + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(330f, 150f, k) * t) * 0.55f) * Env(k, 0.001f, 0.85f) * 0.8f;
            });

            // UV 방출기: 에너지 "지잉" (주파수 하강 + FM)
            WriteWav("sfx_gun_uv", 0.3f, (t, k) =>
            {
                float f = Mathf.Lerp(2100f, 360f, Mathf.Sqrt(k));
                float fm = Mathf.Sin(2f * Mathf.PI * 70f * t) * 160f;
                return (Mathf.Sin(2f * Mathf.PI * (f + fm) * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * f * 1.5f * t) * 0.15f + Noise(rnd) * 0.08f) * Env(k, 0.01f, 0.7f);
            });

            WriteWav("sfx_uv_hit", 0.22f, (t, k) => (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(1500f, 700f, k) * t) * 0.3f + Noise(rnd) * 0.35f * Mathf.Exp(-k * 12f)) * Env(k, 0.003f, 0.8f));

            // 재장전: 탄창 빼는 소리 → 꽂는 소리 → 장전 "철컥"
            WriteWav("sfx_gun_reload", 0.7f, (t, k) =>
            {
                float s = 0f;
                float[] at = { 0.0f, 0.38f, 0.62f };
                float[] fr = { 900f, 1500f, 700f };
                for (int i = 0; i < at.Length; i++)
                {
                    float d = k - at[i];
                    if (d >= 0f)
                    {
                        s += (Noise(rnd) * 0.5f + Mathf.Sin(2f * Mathf.PI * fr[i] * t) * 0.35f) * Mathf.Exp(-d * 70f);
                    }
                }

                return s * 0.7f;
            });

            WriteWav("sfx_gun_swap", 0.16f, (t, k) => (Noise(rnd) * 0.5f + Mathf.Sin(2f * Mathf.PI * 1100f * t) * 0.3f) * Mathf.Exp(-k * 12f) * Env(k, 0.003f, 0.2f));
            WriteWav("sfx_gun_dry", 0.09f, (t, k) => (Noise(rnd) * 0.35f + Mathf.Sin(2f * Mathf.PI * 2400f * t) * 0.3f) * Mathf.Exp(-k * 14f));
            WriteWav("sfx_weapon_pickup", 0.55f, (t, k) =>
                (Mathf.Sin(2f * Mathf.PI * 440f * t) * (k < 0.5f ? 1f : 0f) + Mathf.Sin(2f * Mathf.PI * 660f * t) * (k > 0.18f ? 1f : 0f) + Mathf.Sin(2f * Mathf.PI * 880f * t) * (k > 0.36f ? 1f : 0f)) * 0.14f * Env(k, 0.02f, 0.6f)
                + Noise(rnd) * 0.12f * Mathf.Exp(-k * 30f));
        }

        // ═══════════════ 빌드 ═══════════════

        [MenuItem("UNLEASH/Characters/Build Weapons (+ Apply To Open Scene)", priority = 2)]
        public static void BuildAndApply()
        {
            Build();
            ApplyToScene();
        }

        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LabWeaponFxBuilder.BulletPath) == null)
            {
                LabWeaponFxBuilder.Build(); // LabBullet / LabMuzzleFlash 가 먼저 있어야 한다 (이 안에서 다시 이 함수가 불리지 않게 아래 가드)
            }

            Directory.CreateDirectory(ArtDir);
            Directory.CreateDirectory(WeaponDir);
            Directory.CreateDirectory(PrefabDir);

            WriteGrid(Shotgun, ArtDir + "/Shotgun.png");
            WriteGrid(Smg, ArtDir + "/Smg.png");
            WriteGrid(Uv, ArtDir + "/UvEmitter.png");
            WriteGrid(AmmoCrate, ArtDir + "/AmmoCrate.png");
            WriteTracer(ArtDir + "/Tracer_Pellet.png", 5, 2, new Color(1f, 0.55f, 0.2f, 0.9f), new Color(1f, 0.95f, 0.75f, 1f), 2);
            WriteTracer(ArtDir + "/Tracer_Smg.png", 8, 2, new Color(1f, 0.82f, 0.3f, 0.9f), new Color(1f, 1f, 0.9f, 1f), 3);
            WriteTracer(ArtDir + "/Tracer_Uv.png", 12, 3, new Color(0.55f, 0.45f, 1f, 0.9f), new Color(0.85f, 1f, 1f, 1f), 3);
            GenerateSfx();
            AssetDatabase.Refresh();

            // 피벗: 손잡이 중심. 총열 줄(r2)이 피벗보다 3.2px(0.2 유닛) 위
            ImportSprite(ArtDir + "/Shotgun.png", new Vector2(2f, 1.3f));
            ImportSprite(ArtDir + "/Smg.png", new Vector2(2f, 3.3f));
            ImportSprite(ArtDir + "/UvEmitter.png", new Vector2(2f, 1.3f));
            ImportSprite(ArtDir + "/AmmoCrate.png", new Vector2(8f, 4.5f));
            ImportSprite(ArtDir + "/Tracer_Pellet.png", new Vector2(4.5f, 1f));
            ImportSprite(ArtDir + "/Tracer_Smg.png", new Vector2(7.5f, 1f));
            ImportSprite(ArtDir + "/Tracer_Uv.png", new Vector2(11.5f, 1.5f));

            // 총알 Variant
            MakeBullet("Shotgun", 4.6f, 15f, 0.36f, ArtDir + "/Tracer_Pellet.png", new Color(1f, 0.6f, 0.3f), 0.35f, 0f, Color.white);
            MakeBullet("Smg", 3.6f, 18f, 1.2f, ArtDir + "/Tracer_Smg.png", new Color(1f, 0.85f, 0.4f), 0.4f, 0f, Color.white);
            MakeBullet("Uv", 2.5f, 13f, 1.1f, ArtDir + "/Tracer_Uv.png", new Color(0.6f, 0.5f, 1f), 0.9f, 42f, new Color(0.7f, 0.95f, 1f));

            // 총구 화염 Variant (샷건 = 크고 주황, SMG = 작고 노랑, UV = 청보라)
            MakeMuzzle("Shotgun", 1.7f, new Color(1f, 0.62f, 0.3f), new Color(1f, 0.6f, 0.25f));
            MakeMuzzle("Smg", 0.7f, new Color(1f, 0.92f, 0.55f), new Color(1f, 0.85f, 0.4f));
            MakeMuzzle("Uv", 1.1f, new Color(0.6f, 0.85f, 1f), new Color(0.55f, 0.55f, 1f));

            // 무기 데이터
            MakeData(new Spec
            {
                id = "pistol", name = "M9 PISTOL", role = "SIDEARM - RELIABLE, UNLIMITED RESERVE", accent = new Color(1f, 0.82f, 0.4f),
                sprite = LabWeaponFxBuilder.PistolPath, scale = 0.85f, tip = 8f / 16f,
                bullet = LabWeaponFxBuilder.BulletPath, muzzle = LabWeaponFxBuilder.MuzzlePath,
                automatic = false, interval = 0.2f, pellets = 1, spread = 1.5f, bloom = 0f, mag = 12, reserveMax = 0, start = 0, pickup = 0, reload = 1f,
                recoil = 1f, shake = 0.05f, shakeTime = 0.06f, sfx = "gun_pistol", ejectShell = true,
            });
            MakeData(new Spec
            {
                id = "shotgun", name = "PUMP SHOTGUN", role = "CLOSE RANGE - HEAVY SPREAD", accent = new Color(1f, 0.55f, 0.25f),
                sprite = ArtDir + "/Shotgun.png", scale = 0.85f, tip = 18f / 16f,
                bullet = PrefabDir + "/LabBullet_Shotgun.prefab", muzzle = PrefabDir + "/LabMuzzle_Shotgun.prefab",
                automatic = false, interval = 0.85f, pellets = 7, spread = 30f, bloom = 0f, mag = 6, reserveMax = 36, start = 12, pickup = 12, reload = 1.5f,
                recoil = 2.4f, shake = 0.17f, shakeTime = 0.12f, sfx = "gun_shotgun", ejectShell = true,
            });
            MakeData(new Spec
            {
                id = "smg", name = "VX-9 SMG", role = "RAPID FIRE - STEADY STREAM", accent = new Color(1f, 0.9f, 0.4f),
                sprite = ArtDir + "/Smg.png", scale = 0.85f, tip = 12f / 16f,
                bullet = PrefabDir + "/LabBullet_Smg.prefab", muzzle = PrefabDir + "/LabMuzzle_Smg.prefab",
                automatic = true, interval = 0.085f, pellets = 1, spread = 3f, bloom = 2.5f, mag = 30, reserveMax = 180, start = 60, pickup = 60, reload = 1.3f,
                recoil = 0.55f, shake = 0.03f, shakeTime = 0.04f, sfx = "gun_smg", ejectShell = true,
            });
            MakeData(new Spec
            {
                id = "uv", name = "UV EMITTER", role = "BREAKS SHADOW SHIELDS - LOW DAMAGE", accent = new Color(0.62f, 0.55f, 1f),
                sprite = ArtDir + "/UvEmitter.png", scale = 0.85f, tip = 14f / 16f,
                bullet = PrefabDir + "/LabBullet_Uv.prefab", muzzle = PrefabDir + "/LabMuzzle_Uv.prefab",
                automatic = false, interval = 0.3f, pellets = 1, spread = 0.6f, bloom = 0f, mag = 20, reserveMax = 100, start = 40, pickup = 40, reload = 1.4f,
                recoil = 0.45f, shake = 0.04f, shakeTime = 0.05f, sfx = "gun_uv", ejectShell = false,
            });

            AssetDatabase.SaveAssets();
            Debug.Log("[LabWeaponBuilder] 무기 4종 생성 완료: " + WeaponDir);
        }

        private static void MakeBullet(string suffix, float damage, float speed, float life, string tracerPath, Color lightColor, float lightIntensity, float shieldDamage, Color hitColor)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(LabWeaponFxBuilder.BulletPath);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                inst.name = "LabBullet_" + suffix;
                Transform tr = inst.transform.Find("Tracer");
                if (tr != null)
                {
                    SpriteRenderer sr = tr.GetComponent<SpriteRenderer>();
                    sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(tracerPath);
                    Light2D l = tr.GetComponent<Light2D>();
                    if (l != null)
                    {
                        l.color = lightColor;
                        l.intensity = lightIntensity;
                    }
                }

                Bullet b = inst.GetComponent<Bullet>();
                SerializedObject so = new SerializedObject(b);
                so.FindProperty("damage").floatValue = damage;
                so.FindProperty("speed").floatValue = speed;
                so.FindProperty("lifeTime").floatValue = life;
                so.ApplyModifiedPropertiesWithoutUndo();

                LabWeaponBullet wb = inst.GetComponent<LabWeaponBullet>();
                if (shieldDamage > 0f)
                {
                    if (wb == null)
                    {
                        wb = inst.AddComponent<LabWeaponBullet>();
                    }

                    wb.shieldDamage = shieldDamage;
                    wb.hitColor = hitColor;
                }
                else if (wb != null)
                {
                    Object.DestroyImmediate(wb);
                }

                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/LabBullet_" + suffix + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        private static void MakeMuzzle(string suffix, float scale, Color tint, Color lightColor)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(LabWeaponFxBuilder.MuzzlePath);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                inst.name = "LabMuzzle_" + suffix;
                Transform f = inst.transform.Find("Flash");
                if (f != null)
                {
                    f.localScale = new Vector3(scale, scale, 1f);
                    SpriteRenderer sr = f.GetComponent<SpriteRenderer>();
                    sr.color = tint;
                }

                Light2D l = inst.GetComponent<Light2D>();
                if (l != null)
                {
                    l.color = lightColor;
                    l.intensity = Mathf.Max(0.6f, l.intensity * Mathf.Lerp(0.8f, 1.6f, Mathf.InverseLerp(0.7f, 1.7f, scale)));
                }

                PrefabUtility.SaveAsPrefabAsset(inst, PrefabDir + "/LabMuzzle_" + suffix + ".prefab");
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        private class Spec
        {
            public string id, name, role, sprite, bullet, muzzle, sfx;
            public Color accent;
            public float scale, tip, interval, spread, bloom, reload, recoil, shake, shakeTime;
            public bool automatic, ejectShell;
            public int pellets, mag, reserveMax, start, pickup;
        }

        private static void MakeData(Spec s)
        {
            string path = DataPath(s.id);
            LabWeaponData d = AssetDatabase.LoadAssetAtPath<LabWeaponData>(path);
            if (d == null)
            {
                d = ScriptableObject.CreateInstance<LabWeaponData>();
                AssetDatabase.CreateAsset(d, path);
            }

            d.id = s.id;
            d.displayName = s.name;
            d.role = s.role;
            d.accent = s.accent;
            d.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(s.sprite);
            d.spriteScale = s.scale;
            d.muzzleTipX = s.tip;
            d.bulletPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(s.bullet);
            d.muzzlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(s.muzzle);
            d.automatic = s.automatic;
            d.fireInterval = s.interval;
            d.pellets = s.pellets;
            d.spread = s.spread;
            d.bloomPerShot = s.bloom;
            d.magSize = s.mag;
            d.reserveMax = s.reserveMax;
            d.startReserve = s.start;
            d.pickupReserve = s.pickup;
            d.reloadTime = s.reload;
            d.recoil = s.recoil;
            d.shake = s.shake;
            d.shakeTime = s.shakeTime;
            d.fireSfx = s.sfx;
            d.reloadSfx = "gun_reload";
            d.ejectShell = s.ejectShell;
            EditorUtility.SetDirty(d);
        }

        public static LabWeaponData[] LoadLibrary()
        {
            List<LabWeaponData> list = new List<LabWeaponData>();
            foreach (string id in Ids)
            {
                LabWeaponData d = AssetDatabase.LoadAssetAtPath<LabWeaponData>(DataPath(id));
                if (d != null)
                {
                    list.Add(d);
                }
            }

            return list.ToArray();
        }

        // ═══════════════ 씬 적용 ═══════════════

        private static readonly string[][] SfxTable =
        {
            new[] { "gun_pistol", "0.85", "sfx_gun_pistol" },
            new[] { "gun_shotgun", "1", "sfx_gun_shotgun" },
            new[] { "gun_smg", "0.6", "sfx_gun_smg" },
            new[] { "gun_uv", "0.7", "sfx_gun_uv" },
            new[] { "uv_hit", "0.6", "sfx_uv_hit" },
            new[] { "gun_reload", "0.7", "sfx_gun_reload" },
            new[] { "gun_swap", "0.6", "sfx_gun_swap" },
            new[] { "gun_dry", "0.6", "sfx_gun_dry" },
            new[] { "weapon_pickup", "0.8", "sfx_weapon_pickup" },
        };

        /// <summary>열린 씬의 LabGameBootstrap 에 무기 목록을, LabSfx 에 무기 효과음을 연결한다. 성공하면 true.</summary>
        public static bool ApplyToScene()
        {
            LabWeaponData[] lib = LoadLibrary();
            if (lib.Length == 0)
            {
                Debug.LogWarning("[LabWeaponBuilder] 무기 에셋이 없습니다. UNLEASH ▸ Characters ▸ Build Weapons 를 먼저 실행하세요.");
                return false;
            }

            bool changed = false;
            LabGameBootstrap boot = Object.FindObjectOfType<LabGameBootstrap>();
            if (boot != null)
            {
                SerializedObject so = new SerializedObject(boot);
                SerializedProperty arr = so.FindProperty("weapons");
                arr.arraySize = lib.Length;
                for (int i = 0; i < lib.Length; i++)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = lib[i];
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            LabSfx sfx = Object.FindObjectOfType<LabSfx>();
            if (sfx != null)
            {
                SerializedObject so = new SerializedObject(sfx);
                SerializedProperty entries = so.FindProperty("entries");
                foreach (string[] row in SfxTable)
                {
                    int at = -1;
                    for (int i = 0; i < entries.arraySize; i++)
                    {
                        if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue == row[0])
                        {
                            at = i;
                        }
                    }

                    if (at < 0)
                    {
                        entries.arraySize++;
                        at = entries.arraySize - 1;
                    }

                    SerializedProperty e = entries.GetArrayElementAtIndex(at);
                    e.FindPropertyRelative("id").stringValue = row[0];
                    e.FindPropertyRelative("volume").floatValue = float.Parse(row[1], System.Globalization.CultureInfo.InvariantCulture);
                    SerializedProperty clips = e.FindPropertyRelative("clips");
                    clips.arraySize = 1;
                    clips.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + "/" + row[2] + ".wav");
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            if (changed && !Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            return changed;
        }
    }
}
