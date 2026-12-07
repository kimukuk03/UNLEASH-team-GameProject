using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Unleash.Gameplay;
using Object = UnityEngine.Object;

namespace Unleash.Laboratory.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Laboratory ▸ Build Searchlights + Apply To Open Scene
    ///   - 등명기 픽셀 스프라이트 (받침대 / 회전 헤드 / 렌즈 / 상태등, 16 PPU)
    ///   - LabSearchlight.prefab : 받침대(Wall 레이어 작은 콜라이더 → 길찾기·총알 차단) + 회전 피벗(헤드 + Spot Light2D) + [E] 안내 문구
    ///   - ApplyToScene : 열린 씬의 보스방(Z11)에 6대 배치 (기존 배치는 지우고 다시). 맵 빌더의 BuildZ11BossArena 에서도 호출된다.
    /// 배치는 보스방 안쪽만 바꾼다 (맵 전체 진행 구조는 그대로).
    /// </summary>
    public static class LabSearchlightBuilder
    {
        public const string ArtDir = LaboratoryMapBuilder.GenRoot + "/Searchlight";
        public const string PrefabPath = LaboratoryMapBuilder.PrefabDir + "/LabSearchlight.prefab";
        private const string LitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string GroupName = "Z11_Searchlights";

        /// <summary>보스방 등명기 위치 (받침대 바닥 중심). 남쪽 입구 양옆 / 서·동 벽 / 북쪽 수조 앞. 보스(74.5,168)를 사방에서 비출 수 있다.</summary>
        public static readonly Vector2[] Positions =
        {
            new Vector2(64f, 158.2f),   // SL1 남서
            new Vector2(85f, 158.2f),   // SL2 남동
            new Vector2(61.2f, 166f),   // SL3 서
            new Vector2(87.6f, 163.6f), // SL4 동
            new Vector2(65.5f, 175.2f), // SL5 북서
            new Vector2(84f, 175.2f),   // SL6 북동
        };

        // 받침대 (위가 첫 줄) 12x8
        private static readonly string[] BaseArt =
        {
            "....oooo....",
            "...oddddo...",
            "...odhhdo...",
            "..ooddddoo..",
            ".oyyyyyyyyo.",
            "obbyybbyybbo",
            "oddddddddddo",
            ".oooooooooo.",
        };

        // 회전 헤드 (위 = 빛이 나가는 쪽) 10x11, 피벗 = 아래쪽 축
        private static readonly string[] HeadArt =
        {
            ".oooooooo.",
            "ollllllllo",
            "ohhhhhhhho",
            "ohsssssdho",
            ".ohssssdo.",
            ".ohssssdo.",
            ".ohssssdo.",
            "..ohssdo..",
            "..oddddo..",
            "...oddo...",
            "....oo....",
        };

        [MenuItem("UNLEASH/Laboratory/Build Searchlights + Apply To Open Scene", priority = 3)]
        public static void BuildAndApply()
        {
            Build();
            ApplyToScene();
        }

        public static void Build()
        {
            Directory.CreateDirectory(ArtDir);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            WriteArt(BaseArt, ArtDir + "/Searchlight_Base.png");
            WriteArt(HeadArt, ArtDir + "/Searchlight_Head.png");
            WriteSolid(ArtDir + "/Searchlight_Lens.png", 8, 2);
            WriteSolid(ArtDir + "/Searchlight_Status.png", 2, 2);
            AssetDatabase.Refresh();
            Import(ArtDir + "/Searchlight_Base.png", new Vector2(0.5f, 0f));
            Import(ArtDir + "/Searchlight_Head.png", new Vector2(0.5f, 1f / 11f));
            Import(ArtDir + "/Searchlight_Lens.png", new Vector2(0.5f, 0.5f));
            Import(ArtDir + "/Searchlight_Status.png", new Vector2(0.5f, 0.5f));
            BuildPrefab();
            AssetDatabase.SaveAssets();
        }

        // ═══════════════ 그림 ═══════════════

        private static Color32 Col(char ch)
        {
            switch (ch)
            {
                case 'o': return new Color32(20, 20, 26, 255);
                case 'd': return new Color32(52, 56, 66, 255);
                case 's': return new Color32(86, 92, 106, 255);
                case 'h': return new Color32(132, 138, 150, 255);
                case 'l': return new Color32(200, 200, 190, 255);
                case 'y': return new Color32(214, 168, 40, 255);
                case 'b': return new Color32(30, 30, 34, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        private static void WriteArt(string[] rows, string path)
        {
            int h = rows.Length, w = rows[0].Length;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    t.SetPixel(x, h - 1 - y, Col(rows[y][x]));
                }
            }

            Save(t, path);
        }

        private static void WriteSolid(string path, int w, int h)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    t.SetPixel(x, y, Color.white);
                }
            }

            Save(t, path);
        }

        private static void Save(Texture2D t, string path)
        {
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        private static void Import(string path, Vector2 pivot)
        {
            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = 16;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            TextureImporterSettings s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            ti.SetTextureSettings(s);
            ti.SaveAndReimport();
        }

        // ═══════════════ 프리팹 ═══════════════

        private static void BuildPrefab()
        {
            Material lit = AssetDatabase.LoadAssetAtPath<Material>(LitMaterialPath);
            int wall = LaboratoryMapBuilder.EnsureWallLayer();

            GameObject root = new GameObject("LabSearchlight");
            root.layer = wall;
            BoxCollider2D col = root.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.75f, 0.45f);
            col.offset = new Vector2(0f, 0.25f);
            SpriteRenderer baseSr = Sprite(root, "Searchlight_Base", "Environment", -10, lit);
            baseSr.name = "Base";

            GameObject pivot = new GameObject("Pivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 0.32f, 0f);
            GameObject head = new GameObject("Head");
            head.transform.SetParent(pivot.transform, false);
            Sprite(head, "Searchlight_Head", "Environment", -9, lit);

            GameObject lensGo = new GameObject("Lens");
            lensGo.transform.SetParent(pivot.transform, false);
            lensGo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            SpriteRenderer lens = Sprite(lensGo, "Searchlight_Lens", "Environment", -8, null);
            lens.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");

            GameObject beamGo = new GameObject("Beam");
            beamGo.transform.SetParent(pivot.transform, false);
            beamGo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            Light2D beam = beamGo.AddComponent<Light2D>();
            beam.lightType = Light2D.LightType.Point;
            beam.color = new Color(1f, 0.95f, 0.8f);
            beam.intensity = 1.5f;
            beam.pointLightOuterRadius = 17f;
            beam.pointLightInnerRadius = 1f;
            beam.pointLightOuterAngle = 30f;
            beam.pointLightInnerAngle = 16f;
            beam.falloffIntensity = 0.45f;
            beam.shadowsEnabled = false;
            ApplyAllSortingLayers(beam);
            beam.enabled = false;

            GameObject statusGo = new GameObject("Status");
            statusGo.transform.SetParent(root.transform, false);
            statusGo.transform.localPosition = new Vector3(0.22f, 0.12f, 0f);
            SpriteRenderer status = Sprite(statusGo, "Searchlight_Status", "Environment", -8, null);
            status.sharedMaterial = lens.sharedMaterial;

            GameObject promptGo = new GameObject("Prompt");
            promptGo.transform.SetParent(root.transform, false);
            promptGo.transform.localPosition = new Vector3(0f, 1.7f, 0f);
            TextMeshPro tmp = promptGo.AddComponent<TextMeshPro>();
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font != null)
            {
                tmp.font = font;
            }

            tmp.text = "[E] SEARCHLIGHT ON";
            tmp.fontSize = 2.4f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = new Color(1f, 0.92f, 0.55f, 1f);
            tmp.rectTransform.sizeDelta = new Vector2(8f, 1.5f);
            MeshRenderer mr = promptGo.GetComponent<MeshRenderer>();
            mr.sortingLayerName = "Player";
            mr.sortingOrder = 100;
            promptGo.SetActive(false);

            LabSearchlight sl = root.AddComponent<LabSearchlight>();
            SerializedObject so = new SerializedObject(sl);
            so.FindProperty("pivot").objectReferenceValue = pivot.transform;
            so.FindProperty("beam").objectReferenceValue = beam;
            so.FindProperty("lens").objectReferenceValue = lens;
            so.FindProperty("status").objectReferenceValue = status;
            so.FindProperty("prompt").objectReferenceValue = tmp;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
        }

        private static SpriteRenderer Sprite(GameObject go, string name, string layer, int order, Material mat)
        {
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ArtDir + "/" + name + ".png");
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            if (mat != null)
            {
                sr.sharedMaterial = mat;
            }

            return sr;
        }

        private static void ApplyAllSortingLayers(Light2D l)
        {
            SerializedObject so = new SerializedObject(l);
            SerializedProperty p = so.FindProperty("m_ApplyToSortingLayers");
            SortingLayer[] layers = SortingLayer.layers;
            p.arraySize = layers.Length;
            for (int i = 0; i < layers.Length; i++)
            {
                p.GetArrayElementAtIndex(i).intValue = layers[i].id;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ═══════════════ 배치 ═══════════════

        /// <summary>parent 아래에 6대를 배치한다 (맵 빌더가 새 씬을 만들 때 호출).</summary>
        public static void Place(Transform parent, Vector2 aimAt)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Build();
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            }

            Transform group = new GameObject(GroupName).transform;
            group.SetParent(parent, false);
            for (int i = 0; i < Positions.Length; i++)
            {
                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                go.name = "Searchlight_" + (i + 1);
                go.transform.position = new Vector3(Positions[i].x, Positions[i].y, 0f);
                // 처음 방향: 방 중앙 근처를 향하되 보스에서 살짝 비껴서 (플레이어가 직접 맞춰야 한다)
                Transform pivot = go.transform.Find("Pivot");
                Vector2 off = Random.insideUnitCircle.normalized * 4f;
                Vector2 d = aimAt + off - (Vector2)pivot.position;
                pivot.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
        }

        /// <summary>열린 씬의 보스방 등명기를 다시 배치한다 (기존 그룹 삭제 후).</summary>
        public static void ApplyToScene()
        {
            LabBossArena arena = Object.FindObjectOfType<LabBossArena>(true);
            GameObject propsRoot = GameObject.Find("Props");
            Transform parent = propsRoot != null ? propsRoot.transform : (arena != null ? arena.transform.parent : null);
            foreach (Transform t in Object.FindObjectsOfType<Transform>(true))
            {
                if (t != null && t.name == GroupName)
                {
                    Object.DestroyImmediate(t.gameObject);
                }
            }

            Random.InitState(1101);
            Place(parent, new Vector2(74.5f, 169f));
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Searchlight] 보스방 등명기 6대 배치 완료");
        }
    }
}
