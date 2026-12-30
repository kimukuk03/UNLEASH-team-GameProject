using System.Collections.Generic;
using Unleash.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Enemies ▸ Build Enemy Assets
    ///   1) 픽셀아트/효과음 생성 (LabEnemyArtGenerator, LabSfxGenerator)
    ///   2) 임포트 설정 (슬라이스, PPU, 피벗, 포인트 필터)
    ///   3) 프리팹: LabSpitter, LabBoss, LabMeleeToken
    ///   4) 기존 LabMob(Variant) 보강: LabMobCombat + 그림자 보호막 + 피격 전달 + 공격 토큰 + HP 42
    /// 여러 번 실행해도 같은 결과 (프리팹은 덮어씀).
    /// </summary>
    public static class LabEnemyPrefabBuilder
    {
        public const string PrefabDir = "Assets/_Game/Enemies/Prefabs";
        public const string SpitterPath = PrefabDir + "/LabSpitter.prefab";
        public const string BossPath = PrefabDir + "/LabBoss.prefab";
        public const string TokenPath = PrefabDir + "/LabMeleeToken.prefab";
        public const string LabMobPath = "Assets/_Game/Maps/Laboratory/Prefabs/Enemies/LabMob.prefab";
        private const string LitMat = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string UnlitMat = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";
        private const string Art = LabEnemyArtGenerator.ArtDir;
        private const int EnemyLayer = 3; // LabMob 과 동일

        private static Material lit, unlit;

        // 픽셀 캐릭터 크기 (16 PPU 스킨 기준 배율). 캐릭터 키 22px → 1.0 = 1.375 유닛, 플레이어는 1.0
        public const float HuskScale = 1.15f;
        public const float SpitterScale = 1.15f;

        /// <summary>4족 허스크: 32px 프레임 안의 몸길이 약 28px → 1.0 배율에서 약 1.7 유닛 (플레이어 키 1.4 유닛, 복도 폭 5칸 대비 위협적이되 문(2칸)을 가리지 않음).</summary>
        public const float QuadScale = 1f;
        public const float QuadFootDrop = 0.45f;

        /// <summary>보스 몸에 붙은 수치(중심 높이, 접촉 반경, 그림자)의 배율. 이전 7 유닛 몸통 → 4 유닛.</summary>
        public const float BossBodyScale = 0.6f;

        private static Sprite FirstFrame(LabCharacterSkin skin)
        {
            if (skin == null || skin.clips.Count == 0)
            {
                return null;
            }

            bool flip;
            Sprite[] f = skin.clips[0].Get(LabFacing.Down, out flip);
            return f != null && f.Length > 0 ? f[0] : null;
        }

        [MenuItem("UNLEASH/Enemies/Build Enemy Assets", priority = 0)]
        public static void BuildAll()
        {
            System.IO.Directory.CreateDirectory(PrefabDir);
            LabEnemyArtGenerator.GenerateAll();
            LabSfxGenerator.GenerateAll();
            LabCharacterArtBuilder.BuildAll();
            LabQuadrupedArtBuilder.BuildAll(); // 근접 적: 4족보행 허스크
            AssetDatabase.Refresh();
            ImportArt();
            lit = AssetDatabase.LoadAssetAtPath<Material>(LitMat);
            unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMat);

            GameObject token = BuildToken();
            BuildSpitter();
            BuildBoss();
            UpgradeLabMob(token);
            AssetDatabase.SaveAssets();
            Debug.Log("[LabEnemyPrefabBuilder] 완료");
        }

        // ═══════════════ 임포트 ═══════════════

        private static void ImportArt()
        {
            SliceSheet(Art + "/Spitter_Sheet.png", LabEnemyArtGenerator.SpitterW, LabEnemyArtGenerator.SpitterH, LabEnemyArtGenerator.SpitterFrames, 18, new Vector2(0.5f, 2f / 48f), "Spitter");
            SliceSheet(Art + "/Spitter_Glow_Sheet.png", LabEnemyArtGenerator.SpitterW, LabEnemyArtGenerator.SpitterH, LabEnemyArtGenerator.SpitterFrames, 18, new Vector2(0.5f, 2f / 48f), "SpitterGlow");

            Single(Art + "/Boss_Torso.png", new Vector2(0.5f, 0f));
            Single(Art + "/Boss_Torso_Glow.png", new Vector2(0.5f, 0f));
            for (int i = 0; i < 3; i++)
            {
                Single(Art + "/Boss_Belly_" + i + ".png", new Vector2(0.5f, 0.5f));
                Single(Art + "/Boss_Belly_Glow_" + i + ".png", new Vector2(0.5f, 0.5f));
            }

            Single(Art + "/Boss_BigArm.png", new Vector2(0.5f, 1f));
            for (int v = 0; v < 2; v++)
            {
                Single(Art + "/Boss_SmallArm_" + v + ".png", new Vector2(0.5f, 1f));
            }

            for (int v = 0; v < LabEnemyArtGenerator.LegVariants; v++)
            {
                Single(Art + "/Boss_Leg_" + v + ".png", new Vector2(0.5f, 1f));
            }
        }

        private static void Base(TextureImporter ti, int ppu)
        {
            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = ppu;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
        }

        private static void Single(string path, Vector2 pivot)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            Base(ti, 16);
            ti.spriteImportMode = SpriteImportMode.Single;
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            s.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
            ti.SaveAndReimport();
        }

        private static void SliceSheet(string path, int w, int h, int count, int ppu, Vector2 pivot, string prefix)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            Base(ti, ppu);
            ti.spriteImportMode = SpriteImportMode.Multiple;
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(s);
            SpriteMetaData[] metas = new SpriteMetaData[count];
            for (int i = 0; i < count; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = prefix + "_" + i,
                    rect = new Rect(i * w, 0, w, h),
                    alignment = (int)SpriteAlignment.Custom,
                    pivot = pivot,
                };
            }
#pragma warning disable 0618
            ti.spritesheet = metas;
#pragma warning restore 0618
            ti.SaveAndReimport();
        }

        private static Sprite S(string file)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>(Art + "/" + file + ".png");
        }

        private static Sprite[] Sheet(string file, string prefix, int count)
        {
            Dictionary<string, Sprite> map = new Dictionary<string, Sprite>();
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(Art + "/" + file + ".png"))
            {
                Sprite sp = o as Sprite;
                if (sp != null)
                {
                    map[sp.name] = sp;
                }
            }

            Sprite[] r = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                map.TryGetValue(prefix + "_" + i, out r[i]);
            }

            return r;
        }

        // ═══════════════ 공용 ═══════════════

        private static GameObject Child(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.layer = parent.gameObject.layer;
            return go;
        }

        private static SpriteRenderer Sprite(GameObject go, Sprite s, bool isLit, int order, string layer = "Environment")
        {
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sharedMaterial = isLit ? lit : unlit;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            return sr;
        }

        private static Sprite SoftDiscAsset()
        {
            // 런타임 생성 스프라이트는 프리팹에 저장할 수 없으므로 PNG 로 하나 만든다.
            string path = Art + "/Fx_SoftDisc.png";
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) == null)
            {
                const int n = 64;
                Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                        float a = 1f - Mathf.SmoothStep(0.45f, 1f, Mathf.Sqrt(u * u + v * v));
                        t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }

                System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.textureType = TextureImporterType.Sprite;
                ti.spritePixelsPerUnit = n;
                ti.filterMode = FilterMode.Bilinear;
                ti.mipmapEnabled = false;
                ti.alphaIsTransparency = true;
                ti.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void Set(Object target, string prop, object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null)
            {
                throw new System.Exception("속성 없음: " + target.GetType().Name + "." + prop);
            }

            if (value is float) p.floatValue = (float)value;
            else if (value is int) p.intValue = (int)value;
            else if (value is bool) p.boolValue = (bool)value;
            else if (value is Vector2) p.vector2Value = (Vector2)value;
            else if (value is Rect) p.rectValue = (Rect)value;
            else if (value is string) p.stringValue = (string)value;
            else p.objectReferenceValue = value as Object;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string prop, Object[] values)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(prop);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static LabShadowShield AddShield(GameObject root, float max, float drain, float delay, float regen, Vector2 center, Vector3 auraPos, float auraSize, int auraOrder)
        {
            GameObject auraGo = Child("ShieldAura", root.transform, auraPos);
            SpriteRenderer aura = Sprite(auraGo, SoftDiscAsset(), false, auraOrder);
            aura.color = new Color(0.45f, 0.2f, 0.9f, 0.5f);
            LabShadowShield sh = root.AddComponent<LabShadowShield>();
            Set(sh, "max", max);
            Set(sh, "drainPerSecond", drain);
            Set(sh, "regenDelay", delay);
            Set(sh, "regenPerSecond", regen);
            Set(sh, "centerOffset", center);
            Set(sh, "aura", aura);
            Set(sh, "auraSize", auraSize);
            return sh;
        }

        // ═══════════════ 공격 토큰 ═══════════════

        private static GameObject BuildToken()
        {
            GameObject go = new GameObject("LabMeleeToken");
            go.AddComponent<LabAutoDestroy>();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, TokenPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ═══════════════ 스피터 ═══════════════

        private static void BuildSpitter()
        {
            GameObject root = new GameObject("LabSpitter");
            root.layer = EnemyLayer;
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            CircleCollider2D blocker = root.AddComponent<CircleCollider2D>();
            blocker.radius = 0.3f;
            blocker.offset = new Vector2(0f, 0.2f);

            GameObject shadow = Child("Shadow", root.transform, new Vector3(0f, 0.06f, 0f));
            SpriteRenderer shSr = Sprite(shadow, SoftDiscAsset(), false, -3);
            shSr.color = new Color(0f, 0f, 0f, 0.45f);
            shadow.transform.localScale = new Vector3(1.1f, 0.4f, 1f);

            // 4방향 픽셀 스킨 (연구소 타일셋 cast/chemist 변이). 피벗 = 발.
            LabCharacterSkin skin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabCharacterArtBuilder.SpitterSkin);
            LabCharacterSkin glowSkin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabCharacterArtBuilder.SpitterGlowSkin);
            GameObject body = Child("Body", root.transform, Vector3.zero);
            body.transform.localScale = new Vector3(SpitterScale, SpitterScale, 1f);
            SpriteRenderer bodySr = Sprite(body, FirstFrame(skin), true, 1);
            GameObject glow = Child("Glow", body.transform, Vector3.zero);
            SpriteRenderer glowSr = Sprite(glow, FirstFrame(glowSkin), false, 2);
            LabCharacterAnimator anim = body.AddComponent<LabCharacterAnimator>();
            Set(anim, "skin", skin);
            Set(anim, "body", bodySr);
            Set(anim, "overlaySkin", glowSkin);
            Set(anim, "overlay", glowSr);

            GameObject lightGo = Child("ThroatLight", root.transform, new Vector3(0f, 0.85f, 0f));
            Light2D l = lightGo.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = new Color(0.55f, 1f, 0.35f);
            l.intensity = 0.5f;
            l.pointLightOuterRadius = 1.6f;
            l.pointLightInnerRadius = 0.1f;
            l.falloffIntensity = 0.6f;

            GameObject mouth = Child("Mouth", root.transform, new Vector3(0f, 1.0f, 0f));

            GameObject hurt = Child("Hurtbox", root.transform, Vector3.zero);
            hurt.tag = "Monster";
            CapsuleCollider2D cap = hurt.AddComponent<CapsuleCollider2D>();
            cap.isTrigger = true;
            cap.size = new Vector2(0.85f, 1.6f);
            cap.offset = new Vector2(0f, 0.8f);
            hurt.AddComponent<LabEnemyHitRelay>();

            LabShadowShield shield = AddShield(root, 60f, 130f, 3f, 35f, new Vector2(0f, 0.8f), new Vector3(0f, 0.8f, 0f), 2.1f, -1);

            LabSpitter sp = root.AddComponent<LabSpitter>();
            Set(sp, "body", bodySr);
            Set(sp, "glow", glowSr);
            Set(sp, "throatLight", l);
            Set(sp, "mouth", mouth.transform);
            Set(sp, "shield", shield);

            PrefabUtility.SaveAsPrefabAsset(root, SpitterPath);
            Object.DestroyImmediate(root);
        }

        // ═══════════════ 보스 ═══════════════

        private static void BuildBoss()
        {
            GameObject root = new GameObject("LabBoss");
            root.layer = EnemyLayer;
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.mass = 300f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            CircleCollider2D feet = root.AddComponent<CircleCollider2D>();
            feet.radius = 0.95f;
            feet.offset = new Vector2(0f, 0.45f);

            GameObject shadow = Child("Shadow", root.transform, new Vector3(0f, 0.2f, 0f));
            SpriteRenderer shadowSr = Sprite(shadow, SoftDiscAsset(), false, -6);
            shadowSr.color = new Color(0f, 0f, 0f, 0.55f);
            shadow.transform.localScale = new Vector3(7.5f, 2.4f, 1f) * BossBodyScale;

            GameObject rig = Child("Rig", root.transform, Vector3.zero);
            const float torsoY = 0.55f;
            const float px = 1f / 16f;

            // 다리 7 (몸통 뒤, 왼쪽 4 · 오른쪽 3 의 비대칭) — 사람 다리(바지/맨발/가운)가 뒤섞여 있다
            float[] legX = { -1.95f, -1.45f, -0.95f, -0.45f, 0.65f, 1.2f, 1.75f };
            float[] legAng = { -78f, -66f, -54f, -42f, 46f, 60f, 74f };
            float[] legLen = { 1.1f, 0.95f, 1.15f, 0.85f, 1f, 1.2f, 0.9f };
            List<Transform> legs = new List<Transform>();
            for (int i = 0; i < legX.Length; i++)
            {
                GameObject pivot = Child("Leg_" + i, rig.transform, new Vector3(legX[i], torsoY + 0.5f, 0f));
                pivot.transform.localRotation = Quaternion.Euler(0f, 0f, legAng[i]);
                GameObject spr = Child("Sprite", pivot.transform, Vector3.zero);
                SpriteRenderer lsr = Sprite(spr, S("Boss_Leg_" + (i % LabEnemyArtGenerator.LegVariants)), true, 0);
                lsr.flipX = legX[i] < 0f;
                spr.transform.localScale = new Vector3(1f, legLen[i], 1f);
                legs.Add(pivot.transform);
            }

            // 몸통 + 얼굴 발광
            GameObject torso = Child("Torso", rig.transform, new Vector3(0f, torsoY, 0f));
            Sprite(torso, S("Boss_Torso"), true, 3);
            GameObject faceGlow = Child("FaceGlow", torso.transform, Vector3.zero);
            SpriteRenderer faceGlowSr = Sprite(faceGlow, S("Boss_Torso_Glow"), false, 4);

            // 배 입
            float bellyY = torsoY + 13f * px;
            GameObject belly = Child("Belly", rig.transform, new Vector3(0f, bellyY, 0f));
            SpriteRenderer bellySr = Sprite(belly, S("Boss_Belly_0"), true, 5);
            GameObject bellyGlow = Child("BellyGlow", belly.transform, Vector3.zero);
            SpriteRenderer bellyGlowSr = Sprite(bellyGlow, S("Boss_Belly_Glow_0"), false, 6);

            // 작은 팔 4 (몸통 앞)
            Vector3[] smallPos = { new Vector3(-0.95f, torsoY + 0.75f, 0f), new Vector3(0.95f, torsoY + 0.75f, 0f), new Vector3(-1.55f, torsoY + 1.35f, 0f), new Vector3(1.7f, torsoY + 1.25f, 0f) };
            List<Transform> smalls = new List<Transform>();
            for (int i = 0; i < smallPos.Length; i++)
            {
                GameObject pivot = Child("SmallArm_" + i, rig.transform, smallPos[i]);
                GameObject spr = Child("Sprite", pivot.transform, Vector3.zero);
                SpriteRenderer ssr = Sprite(spr, S("Boss_SmallArm_" + (i % 2)), true, 7);
                ssr.flipX = smallPos[i].x < 0f;
                smalls.Add(pivot.transform);
            }

            // 거대 팔 (어깨 = 왼쪽 혹)
            GameObject arm = Child("BigArm", rig.transform, new Vector3((15f - 32f) * px, torsoY + 38f * px, 0f));
            GameObject armSpr = Child("Sprite", arm.transform, Vector3.zero);
            Sprite(armSpr, S("Boss_BigArm"), true, 9);

            GameObject faceMuzzle = Child("FaceMuzzle", rig.transform, new Vector3(1f * px, torsoY + 36f * px, 0f));
            GameObject bellyMuzzle = Child("BellyMuzzle", rig.transform, new Vector3(0f, bellyY, 0f));

            GameObject eye = Child("EyeLight", rig.transform, new Vector3(1f * px, torsoY + 34f * px, 0f));
            Light2D el = eye.AddComponent<Light2D>();
            el.lightType = Light2D.LightType.Point;
            el.color = new Color(0.5f, 1f, 0.4f);
            el.intensity = 0.6f;
            el.pointLightOuterRadius = 3.6f;
            el.pointLightInnerRadius = 0.5f;
            el.falloffIntensity = 0.6f;

            // 피격 판정 (몸통)
            GameObject hurt = Child("Hurtbox", root.transform, new Vector3(0f, torsoY + 25f * px, 0f));
            hurt.tag = "Monster";
            CircleCollider2D hc = hurt.AddComponent<CircleCollider2D>();
            hc.isTrigger = true;
            hc.radius = 1.75f;
            hurt.AddComponent<LabEnemyHitRelay>();

            LabShadowShield shield = AddShield(root, 120f, 90f, 3.5f, 45f, new Vector2(0f, 2f), new Vector3(0f, 2f, 0f), 5.6f, -5);

            LabBoss boss = root.AddComponent<LabBoss>();
            Set(boss, "rig", rig.transform);
            Set(boss, "bigArm", arm.transform);
            SetArray(boss, "smallArms", smalls.ToArray());
            SetArray(boss, "legs", legs.ToArray());
            Set(boss, "belly", bellySr);
            Set(boss, "bellyGlow", bellyGlowSr);
            SetArray(boss, "bellyFrames", new Object[] { S("Boss_Belly_0"), S("Boss_Belly_1"), S("Boss_Belly_2") });
            SetArray(boss, "bellyGlowFrames", new Object[] { S("Boss_Belly_Glow_0"), S("Boss_Belly_Glow_1"), S("Boss_Belly_Glow_2") });
            Set(boss, "faceGlow", faceGlowSr);
            Set(boss, "shadow", shadowSr);
            Set(boss, "faceMuzzle", faceMuzzle.transform);
            Set(boss, "bellyMuzzle", bellyMuzzle.transform);
            Set(boss, "hurtbox", hc);
            Set(boss, "eyeLight", el);
            Set(boss, "shield", shield);
            Set(boss, "armLength", (LabEnemyArtGenerator.BigArmH - 2f) * px);
            Set(boss, "bodyScale", BossBodyScale);
            Set(boss, "swipeRadius", 3.7f);
            Set(boss, "slamRadius", 1.9f);

            PrefabUtility.SaveAsPrefabAsset(root, BossPath);
            Object.DestroyImmediate(root);
        }

        // ═══════════════ 기존 근접 적 보강 ═══════════════

        /// <summary>
        /// M2 일러스트(고해상도, 2.9 유닛) → 4방향 픽셀 "Husk" (약 1.6 유닛). 오브젝트 이름(M2Visual)은
        /// 맵 빌더/검증기가 찾는 경로라서 그대로 둔다. 이전 LabMobDirectionalSprite 는 제거.
        /// </summary>
        private static void ApplyHuskVisual(Transform visual)
        {
            // 4족보행 스킨이 있으면 그것을, 없으면 기존 2족 허스크
            LabCharacterSkin skin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabQuadrupedArtBuilder.SkinPath);
            LabCharacterSkin glowSkin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabQuadrupedArtBuilder.GlowSkinPath);
            bool quad = skin != null && glowSkin != null;
            if (!quad)
            {
                skin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabCharacterArtBuilder.HuskSkin);
                glowSkin = AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabCharacterArtBuilder.HuskGlowSkin);
            }

            if (skin == null)
            {
                Debug.LogWarning("[LabEnemyPrefabBuilder] Husk 스킨이 없습니다 (UNLEASH/Characters/Build Character Skins).");
                return;
            }

            foreach (Unleash.Laboratory.LabMobDirectionalSprite old in visual.GetComponents<Unleash.Laboratory.LabMobDirectionalSprite>())
            {
                Object.DestroyImmediate(old, true);
            }

            if (quad)
            {
                // 32x32 프레임, 발 위치 = 피벗 → 오브젝트 원점(허리 높이) 아래 0.45 에 발바닥
                visual.localPosition = new Vector3(0f, -QuadFootDrop, 0f);
                visual.localScale = new Vector3(QuadScale, QuadScale, 1f);
            }
            else
            {
                visual.localPosition = new Vector3(0f, 0.12f, 0f);
                visual.localScale = new Vector3(HuskScale, HuskScale, 1f);
            }
            SpriteRenderer sr = visual.GetComponent<SpriteRenderer>();
            sr.sprite = FirstFrame(skin);
            sr.flipX = false;

            Transform g = visual.Find("Glow");
            if (g == null)
            {
                g = new GameObject("Glow").transform;
                g.SetParent(visual, false);
                g.gameObject.layer = visual.gameObject.layer;
            }

            SpriteRenderer gsr = g.GetComponent<SpriteRenderer>();
            if (gsr == null)
            {
                gsr = g.gameObject.AddComponent<SpriteRenderer>();
            }

            gsr.sharedMaterial = unlit;
            gsr.sortingLayerName = sr.sortingLayerName;
            gsr.sortingOrder = sr.sortingOrder + 1;
            gsr.sprite = FirstFrame(glowSkin);

            LabCharacterAnimator anim = visual.GetComponent<LabCharacterAnimator>();
            if (anim == null)
            {
                anim = visual.gameObject.AddComponent<LabCharacterAnimator>();
            }

            Set(anim, "skin", skin);
            Set(anim, "body", sr);
            Set(anim, "overlaySkin", glowSkin);
            Set(anim, "overlay", gsr);
            if (visual.GetComponent<LabMobVisual>() == null)
            {
                visual.gameObject.AddComponent<LabMobVisual>();
            }
        }

        private static void UpgradeLabMob(GameObject token)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(LabMobPath);
            try
            {
                Transform visual = root.transform.Find("Sprite/M2Visual");
                if (visual == null)
                {
                    Debug.LogWarning("[LabEnemyPrefabBuilder] LabMob 에 Sprite/M2Visual 이 없습니다. 연출 대상 없이 진행합니다.");
                }
                else
                {
                    ApplyHuskVisual(visual);
                }

                // 이전 실행 결과 정리 (재실행 대비)
                Transform oldAura = root.transform.Find("ShieldAura");
                if (oldAura != null)
                {
                    Object.DestroyImmediate(oldAura.gameObject);
                }

                foreach (LabShadowShield s in root.GetComponents<LabShadowShield>())
                {
                    Object.DestroyImmediate(s);
                }

                bool quadVisual = visual != null && visual.GetComponent<LabCharacterAnimator>() != null
                    && visual.GetComponent<LabCharacterAnimator>().Skin == AssetDatabase.LoadAssetAtPath<LabCharacterSkin>(LabQuadrupedArtBuilder.SkinPath);
                LabShadowShield shield = AddShield(root, 100f, 110f, 3f, 40f, new Vector2(0f, quadVisual ? 0.05f : 0.3f), new Vector3(0f, quadVisual ? 0.02f : 0.2f, 0f), 2.8f, -1);

                LabMobCombat combat = root.GetComponent<LabMobCombat>();
                if (combat == null)
                {
                    combat = root.AddComponent<LabMobCombat>();
                }

                Set(combat, "visual", visual);
                Set(combat, "shield", shield);
                Set(combat, "reach", 2.4f);

                Transform hitbox = root.transform.Find("Hitbox");
                if (hitbox != null && hitbox.GetComponent<LabEnemyHitRelay>() == null)
                {
                    hitbox.gameObject.AddComponent<LabEnemyHitRelay>();
                }

                if (quadVisual)
                {
                    // 4족 체형: 낮고 길다 → 총알 판정(피격 트리거)을 조금 키우고 몸 중심 쪽으로, 벽 충돌체도 길이에 맞게
                    CircleCollider2D hc = hitbox != null ? hitbox.GetComponent<CircleCollider2D>() : null;
                    if (hc != null)
                    {
                        hc.radius = 0.62f;
                        hc.offset = new Vector2(0f, 0f);
                    }

                    Transform wb = root.transform.Find("WallBlocker");
                    CircleCollider2D wc = wb != null ? wb.GetComponent<CircleCollider2D>() : null;
                    if (wc != null)
                    {
                        wc.radius = 0.36f;
                        wc.offset = new Vector2(0f, -0.1f);
                    }
                }

                Monster monster = root.GetComponent<Monster>();
                Set(monster, "m_bullet", token);
                Set(monster, "maxHp", 42f);

                PrefabUtility.SaveAsPrefabAsset(root, LabMobPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
