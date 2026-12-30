using System.IO;
using Unleash.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Characters ▸ Build Weapon FX (+ Apply To Open Scene)
    ///   - 픽셀 권총 / 예광탄 / 총구 화염 스프라이트 (16 PPU, 타일셋과 같은 밀도)
    ///   - LabBullet.prefab      = Bullet.prefab 의 Variant (원본 미수정): 예광탄 + 작은 빛 + LabBulletFx(벽 피격 연출), 속도 16
    ///   - LabMuzzleFlash.prefab = MuzzleFlash.prefab 의 Variant (원본 미수정): 픽셀 화염 + LabMuzzleFx(방향 보정, 탄피)
    ///   - ApplyToScene: 현재 씬의 플레이어 인스턴스 GunController 에 위 두 프리팹을 "씬 오버라이드"로 지정,
    ///                   LabGameBootstrap 에 플레이어 스킨/권총 스프라이트 지정. (Player.prefab 원본은 그대로)
    /// </summary>
    public static class LabWeaponFxBuilder
    {
        public const string ArtDir = LabCharacterArtBuilder.OutDir + "/Art/Weapon";
        public const string PrefabDir = LabCharacterArtBuilder.OutDir + "/Prefabs";
        public const string BulletPath = PrefabDir + "/LabBullet.prefab";
        public const string MuzzlePath = PrefabDir + "/LabMuzzleFlash.prefab";
        public const string PistolPath = ArtDir + "/Pistol.png";
        private const string SrcBullet = "Assets/_Game/Prefabs/Bullet.prefab";
        private const string SrcMuzzle = "Assets/_Game/Prefabs/MuzzleFlash.prefab";
        private const string UnlitMat = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";

        /// <summary>권총 손잡이(피벗) → 총구 끝 (유닛). LabGameBootstrap.muzzleTipX 로 들어간다.</summary>
        public const float MuzzleTipX = 8f / 16f;

        // 권총 (위가 첫 줄). 손잡이 중심이 피벗, 총열 줄이 피벗보다 약 0.2 유닛 위 → GunController 의 (0.05, 0.2) 생성 위치와 맞는다.
        private static readonly string[] Pistol =
        {
            ".oooooooo.",
            "ohhhhhhhho",
            "osssssssbb",
            "odddoooooo",
            "oggo.o....",
            "oggoo.....",
            ".oo.......",
        };

        [MenuItem("UNLEASH/Characters/Build Weapon FX + Apply To Open Scene", priority = 1)]
        public static void BuildAndApply()
        {
            Build();
            ApplyToScene();
        }

        public static void Build()
        {
            Directory.CreateDirectory(ArtDir);
            Directory.CreateDirectory(PrefabDir);
            WritePistol();
            WriteTracer();
            WriteMuzzle();
            AssetDatabase.Refresh();
            Import(PistolPath, 1, 10, new Vector2(2f / 10f, 1.3f / 7f));
            Import(ArtDir + "/Tracer.png", 1, 10, new Vector2(1f - 0.5f / 10f, 0.5f));
            Import(ArtDir + "/MuzzleFlash.png", 3, 9, new Vector2(0.5f / 9f, 0.5f));
            BuildBullet();
            BuildMuzzle();
            AssetDatabase.SaveAssets();
            LabWeaponBuilder.Build(); // 샷건/SMG/UV 무기 (LabBullet / LabMuzzleFlash 의 Variant)
        }

        // ═══════════════ 그림 ═══════════════

        private static Color32 Col(char ch)
        {
            switch (ch)
            {
                case 'o': return new Color32(22, 22, 30, 255);
                case 'h': return new Color32(132, 140, 152, 255);
                case 's': return new Color32(84, 90, 104, 255);
                case 'd': return new Color32(54, 58, 70, 255);
                case 'g': return new Color32(46, 42, 50, 255);
                case 'b': return new Color32(30, 30, 38, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        private static void WritePistol()
        {
            int h = Pistol.Length, w = Pistol[0].Length;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    t.SetPixel(x, h - 1 - y, Col(Pistol[y][x]));
                }
            }

            Save(t, PistolPath);
        }

        private static void WriteTracer()
        {
            // 10x2: 꼬리(투명 주황) → 머리(흰 노랑)
            Texture2D t = new Texture2D(10, 2, TextureFormat.RGBA32, false);
            for (int x = 0; x < 10; x++)
            {
                float k = x / 9f;
                Color c = Color.Lerp(new Color(1f, 0.45f, 0.15f, 0f), new Color(1f, 0.78f, 0.4f, 0.9f), Mathf.Clamp01(k * 1.3f));
                if (x >= 8)
                {
                    c = new Color(1f, 0.97f, 0.85f, 1f);
                }

                t.SetPixel(x, 0, c);
                t.SetPixel(x, 1, x >= 6 ? c : new Color(c.r, c.g, c.b, c.a * 0.5f));
            }

            Save(t, ArtDir + "/Tracer.png");
        }

        private static void WriteMuzzle()
        {
            // 9x7 × 3장: 흰 심 + 노랑 + 주황 끝, 프레임마다 모양이 조금 다르다
            string[][] frames =
            {
                new[] { "....o....", "..oyo..o.", "owwwyyoo.", "wwwwwyyyo", "owwwyyoo.", "..oyo..o.", "....o...." },
                new[] { ".....o...", "...oy....", "owwyyyo..", "wwwwwyyyo", "owwyyyoo.", "...oyo...", "......o.." },
                new[] { "...o.....", "..oyo.o..", "owwwyyo..", "wwwwyyyoo", "owwwyyo..", "..oy..o..", "...o....." },
            };
            int w = 9, h = 7;
            Texture2D t = new Texture2D(w * 3, h, TextureFormat.RGBA32, false);
            for (int f = 0; f < 3; f++)
            {
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        char ch = frames[f][y][x];
                        Color c = ch == 'w' ? new Color(1f, 1f, 0.92f, 1f) : ch == 'y' ? new Color(1f, 0.85f, 0.35f, 1f) : ch == 'o' ? new Color(1f, 0.5f, 0.15f, 0.85f) : new Color(0, 0, 0, 0);
                        t.SetPixel(f * w + x, h - 1 - y, c);
                    }
                }
            }

            Save(t, ArtDir + "/MuzzleFlash.png");
        }

        private static void Save(Texture2D t, string path)
        {
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        private static void Import(string path, int frames, int frameW, Vector2 pivot)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = 16;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            if (frames == 1)
            {
                ti.spriteImportMode = SpriteImportMode.Single;
                s.spriteAlignment = (int)SpriteAlignment.Custom;
                s.spritePivot = pivot;
                ti.SetTextureSettings(s);
            }
            else
            {
                ti.SetTextureSettings(s);
                ti.spriteImportMode = SpriteImportMode.Multiple;
                int w, h;
                ti.GetSourceTextureWidthAndHeight(out w, out h);
                SpriteMetaData[] metas = new SpriteMetaData[frames];
                for (int i = 0; i < frames; i++)
                {
                    metas[i] = new SpriteMetaData { name = Path.GetFileNameWithoutExtension(path) + "_" + i, rect = new Rect(i * frameW, 0, frameW, h), alignment = (int)SpriteAlignment.Custom, pivot = pivot };
                }
#pragma warning disable 0618
                ti.spritesheet = metas;
#pragma warning restore 0618
            }

            ti.SaveAndReimport();
        }

        private static Sprite[] Sprites(string path)
        {
            System.Collections.Generic.List<Sprite> l = new System.Collections.Generic.List<Sprite>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (o is Sprite)
                {
                    l.Add((Sprite)o);
                }
            }

            l.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return l.ToArray();
        }

        // ═══════════════ 프리팹 (원본의 Variant) ═══════════════

        private static void BuildBullet()
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcBullet);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                inst.name = "LabBullet";
                SpriteRenderer rootSr = inst.GetComponent<SpriteRenderer>();
                if (rootSr != null)
                {
                    rootSr.enabled = false; // 원본 동그라미 숨김 (스케일/콜라이더는 그대로)
                }

                Transform old = inst.transform.Find("Tracer");
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }

                GameObject tracer = new GameObject("Tracer");
                tracer.transform.SetParent(inst.transform, false);
                Vector3 ls = inst.transform.localScale;
                tracer.transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, ls.x), 1f / Mathf.Max(0.0001f, ls.y), 1f);
                SpriteRenderer sr = tracer.AddComponent<SpriteRenderer>();
                sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + "/Tracer.png");
                sr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(UnlitMat);
                sr.sortingLayerName = LabFx.FxLayer;
                sr.sortingOrder = 4;
                Light2D l = tracer.AddComponent<Light2D>();
                l.lightType = Light2D.LightType.Point;
                l.color = new Color(1f, 0.8f, 0.5f);
                l.intensity = 0.55f;
                l.pointLightOuterRadius = 0.9f;
                l.pointLightInnerRadius = 0.05f;
                l.falloffIntensity = 0.7f;

                if (inst.GetComponent<LabBulletFx>() == null)
                {
                    inst.AddComponent<LabBulletFx>();
                }

                Bullet b = inst.GetComponent<Bullet>();
                SerializedObject so = new SerializedObject(b);
                so.FindProperty("speed").floatValue = 16f;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(inst, BulletPath);
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        private static void BuildMuzzle()
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcMuzzle);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                inst.name = "LabMuzzleFlash";
                Transform old = inst.transform.Find("Flash");
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }

                Light2D light = inst.GetComponent<Light2D>();
                if (light != null)
                {
                    light.color = new Color(1f, 0.78f, 0.45f);
                }

                GameObject f = new GameObject("Flash");
                f.transform.SetParent(inst.transform, false);
                SpriteRenderer sr = f.AddComponent<SpriteRenderer>();
                Sprite[] frames = Sprites(ArtDir + "/MuzzleFlash.png");
                sr.sprite = frames.Length > 0 ? frames[0] : null;
                sr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(UnlitMat);
                sr.sortingLayerName = LabFx.FxLayer;
                sr.sortingOrder = 6;

                LabMuzzleFx fx = inst.GetComponent<LabMuzzleFx>();
                if (fx == null)
                {
                    fx = inst.AddComponent<LabMuzzleFx>();
                }

                SerializedObject so = new SerializedObject(fx);
                so.FindProperty("flash").objectReferenceValue = sr;
                SerializedProperty arr = so.FindProperty("frames");
                arr.arraySize = frames.Length;
                for (int i = 0; i < frames.Length; i++)
                {
                    arr.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(inst, MuzzlePath);
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        // ═══════════════ 씬 적용 ═══════════════

        /// <summary>열린 씬의 플레이어 인스턴스 + LabGameBootstrap 에 연결. 성공하면 true.</summary>
        public static bool ApplyToScene()
        {
            bool changed = false;
            GunController gun = Object.FindObjectOfType<GunController>();
            GameObject bullet = AssetDatabase.LoadAssetAtPath<GameObject>(BulletPath);
            GameObject muzzle = AssetDatabase.LoadAssetAtPath<GameObject>(MuzzlePath);
            if (gun != null && bullet != null && muzzle != null)
            {
                SerializedObject so = new SerializedObject(gun);
                so.FindProperty("bulletPrefab").objectReferenceValue = bullet;
                so.FindProperty("muzzleFlashPrefab").objectReferenceValue = muzzle;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.RecordPrefabInstancePropertyModifications(gun);
                changed = true;
            }

            LabGameBootstrap boot = Object.FindObjectOfType<LabGameBootstrap>();
            if (boot != null)
            {
                SerializedObject so = new SerializedObject(boot);
                so.FindProperty("playerSkin").objectReferenceValue = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabCharacterArtBuilder.PlayerSkin);
                so.FindProperty("gunSprite").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(PistolPath);
                so.FindProperty("muzzleTipX").floatValue = MuzzleTipX;
                so.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            if (LabWeaponBuilder.ApplyToScene())
            {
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
