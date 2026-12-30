using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Unleash.Enemies;
using Unleash.Gameplay;
using Object = UnityEngine.Object;

namespace Unleash.Laboratory.EditorTools
{
    /// <summary>
    /// 지하 연구소 맵(튜토리얼 + 중반 전투, 보스방 입구 직전까지) 자동 생성기.
    ///
    /// 메뉴: UNLEASH / Laboratory / Build Map + Scene
    ///  1) 연구소 타일셋 임포트 설정(16 PPU, Point, 시트 슬라이스)
    ///  2) Tile 에셋 / 문 AnimationClip + AnimatorController(+Override) 생성
    ///  3) LabMob 프리팹 Variant (TestMob + 벽 충돌용 콜라이더) 생성
    ///  4) 맵 배치 → LaboratoryMap.prefab 저장 → Laboratory_Prototype.unity 저장
    ///
    /// 다시 실행하면 맵 프리팹/씬을 새로 만든다 (기존 Combat_Test 등은 건드리지 않음).
    /// </summary>
    public static class LaboratoryMapBuilder
    {
        // ───────────────────────── 경로 ─────────────────────────
        public const string Root = "Assets/_Game/Maps/Laboratory";
        public const string GenRoot = Root + "/Generated";
        public const string TileDir = GenRoot + "/Tiles";
        public const string AnimDir = GenRoot + "/Animations";
        public const string PrefabDir = Root + "/Prefabs";
        public const string SceneDir = Root + "/Scenes";
        public const string ScenePath = SceneDir + "/Laboratory_Prototype.unity";
        public const string MapPrefabPath = PrefabDir + "/LaboratoryMap.prefab";
        public const string LabMobPath = PrefabDir + "/Enemies/LabMob.prefab";
        public const string Art = "Assets/_Game/Sprites/Research_Lab_-_Top_Down_RPG_Tileset_[16x16]/Research_Lab_-_Top_Down_RPG_Tileset_[16x16]/16";

        private const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player.prefab";
        private const string MobControllerPrefabPath = "Assets/_Game/Prefabs/TestMob/MobController.prefab";
        private const string TestMobPrefabPath = "Assets/_Game/Prefabs/TestMob/TestMob.prefab";
        private const string SpitterPrefabPath = "Assets/_Game/Enemies/Prefabs/LabSpitter.prefab";
        private const string BossPrefabPath = "Assets/_Game/Enemies/Prefabs/LabBoss.prefab";
        private const string SfxDir = "Assets/_Game/Enemies/Audio";
        private const string LitMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Lit-Default.mat";
        private const string FontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        public const string WallLayerName = "Wall";
        private const int PreferredWallLayer = 8;
        private const int PPU = 16;

        /// <summary>디펜스(Z9)·보스 전실(Z10)을 북쪽으로 미는 거리. 골목과 디펜스 사이에 보안실(C7, 휴식)을 넣기 위함.</summary>
        private const int D9 = 10;

        /// <summary>연구소 씬 카메라 크기 (5 → 6: 좁은 복도/대형 홀에서 주변을 더 넓게 보이게).</summary>
        // 캐릭터를 16 PPU 타일셋 밀도로 줄인 뒤(플레이어 약 1.4 유닛) 6 → 5.5: 한 화면 세로 11 타일
        private const float CameraOrthoSize = 5.5f;

        /// <summary>연구소 씬 플레이어 Body 스케일 (프리팹 기본 0.5 → 0.44, 화면 높이 2.0 → 1.76).</summary>
        private const float PlayerBodyScale = 0.44f;

        private static readonly string[] WallSets = { "lobby", "lab", "contain", "clean", "server", "reactor" };
        private static readonly string[] DoorKinds = { "slide_lobby", "door_lab", "door_contain", "door_reactor", "shutter_reactor", "shutter_contain" };

        private struct AnimSheet
        {
            public string path;
            public int frameW;
            public Vector2 pivot;

            public AnimSheet(string path, int frameW, Vector2 pivot)
            {
                this.path = path;
                this.frameW = frameW;
                this.pivot = pivot;
            }
        }

        private static readonly AnimSheet[] AnimSheets =
        {
            new AnimSheet("animations/objects/contain/warning_beacon.png", 16, new Vector2(0.5f, 0.5f)),
            new AnimSheet("animations/objects/contain/control_console.png", 32, new Vector2(0.5f, 0f)),
            new AnimSheet("animations/objects/contain/slime_tank.png", 32, new Vector2(0.5f, 0f)),
            new AnimSheet("animations/objects/fx/sparks.png", 16, new Vector2(0.5f, 0.5f)),
            new AnimSheet("animations/objects/fx/dust_puff.png", 16, new Vector2(0.5f, 0.5f)),
            new AnimSheet("animations/objects/reactor/generator.png", 32, new Vector2(0.5f, 0f)),
            new AnimSheet("animations/objects/reactor/tesla_coil.png", 32, new Vector2(0.5f, 0f)),
            new AnimSheet("animations/objects/reactor/capacitor_bank.png", 32, new Vector2(0.5f, 0f)),
            new AnimSheet("animations/objects/server/server_rack_a.png", 16, new Vector2(0.5f, 0f)),
            new AnimSheet("animations/objects/server/server_rack_b.png", 16, new Vector2(0.5f, 0f)),
        };

        private static readonly string[] PropFiles =
        {
            "lobby/reception_desk", "lobby/plant_tall", "lobby/waiting_chairs", "lobby/kiosk", "lobby/logo_wall",
            "reactor/geiger_counter", "server/cable_coil", "contain/containment_crate", "reactor/toxic_barrel_leak",
            "chem/gas_cylinders", "contain/hazard_barrier", "chem/lab_bench", "decon/uv_lamp", "office/desk_computer",
            "office/filing_cabinet", "break/vending_drinks", "break/water_cooler", "server/fire_suppression",
            "bio/specimen_tank", "contain/cryo_pod_open", "contain/quarantine_bed", "server/server_rack_wide",
            "server/supercomputer", "reactor/coolant_tank", "reactor/rad_barrel", "chem/periodic_table",
            "office/whiteboard", "office/corkboard", "contain/observation_window",
        };

        // ───────────────────────── 상태 ─────────────────────────
        private static Dictionary<string, Sprite> sprites;
        private static Dictionary<string, Tile> tileCache;
        private static Material litMaterial;
        private static TMP_FontAsset font;
        private static int wallLayer;

        [MenuItem("UNLEASH/Laboratory/Build Map + Scene", priority = 0)]
        public static void BuildAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[LaboratoryMapBuilder] 플레이 모드에서는 실행할 수 없습니다.");
                return;
            }

            Scene current = SceneManager.GetActiveScene();
            if (current.isDirty && current.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    return;
                }
            }

            AssetDatabase.DeleteAsset(TileDir);
            EnsureFolders();
            wallLayer = EnsureWallLayer();
            ImportArt();
            LoadSprites();
            BuildTileAtlas();
            litMaterial = AssetDatabase.LoadAssetAtPath<Material>(LitMaterialPath);
            font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            tileCache = new Dictionary<string, Tile>();

            Dictionary<string, RuntimeAnimatorController> doorControllers = BuildDoorAnimations();
            GameObject labMob = BuildLabMobVariant();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            LabLayout layout = new LabLayout();
            GameObject map = BuildMap(layout, doorControllers, labMob);

            GameObject mapPrefab = PrefabUtility.SaveAsPrefabAssetAndConnect(map, MapPrefabPath, InteractionMode.AutomatedAction);
            SetupScene(layout);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[LaboratoryMapBuilder] 완료: " + ScenePath + " / " + AssetDatabase.GetAssetPath(mapPrefab));
        }

        // ═════════════════════════ 1. 준비 ═════════════════════════

        private static void EnsureFolders()
        {
            string[] dirs = { Root, GenRoot, TileDir, AnimDir, AnimDir + "/Doors", PrefabDir, PrefabDir + "/Enemies", SceneDir };
            foreach (string d in dirs)
            {
                if (!AssetDatabase.IsValidFolder(d))
                {
                    string parent = Path.GetDirectoryName(d).Replace("\\", "/");
                    AssetDatabase.CreateFolder(parent, Path.GetFileName(d));
                }
            }
        }

        /// <summary>"Wall" 레이어가 없으면 비어 있는 8번(또는 그 이후 빈 칸)에 추가한다.</summary>
        public static int EnsureWallLayer()
        {
            int existing = LayerMask.NameToLayer(WallLayerName);
            if (existing >= 0)
            {
                return existing;
            }

            SerializedObject tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            for (int i = PreferredWallLayer; i < 32; i++)
            {
                SerializedProperty p = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(p.stringValue))
                {
                    p.stringValue = WallLayerName;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log("[LaboratoryMapBuilder] Layer " + i + " = Wall 추가");
                    return i;
                }
            }

            throw new Exception("빈 레이어 슬롯이 없습니다.");
        }

        // ═════════════════════════ 2. 아트 임포트 ═════════════════════════

        private static void ImportArt()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                ImportGrid(Art + "/tiles/tiles_floors.png", 16, 16, new Vector2(0.5f, 0.5f), (r, c) => "floor_r" + r + "_c" + c);
                ImportGrid(Art + "/tiles/tiles_wall_caps.png", 16, 16, new Vector2(0.5f, 0.5f), (r, c) => "cap_" + c);
                foreach (string set in WallSets)
                {
                    string s = set;
                    // 벽면 16x32: 피벗을 아래 칸 중앙(0.5, 0.25)에 둬서 타일 한 칸 위로 솟게 한다.
                    ImportGrid(Art + "/tiles/tiles_walls_" + set + ".png", 16, 32, new Vector2(0.5f, 0.25f), (r, c) => "wall_" + s + "_" + c);
                }

                foreach (string kind in DoorKinds)
                {
                    string k = kind;
                    ImportGrid(Art + "/animations/objects/doors/" + kind + "_open.png", 32, 32, new Vector2(0.5f, 0.5f), (r, c) => k + "_open_" + c);
                    ImportGrid(Art + "/animations/objects/doors/" + kind + "_close.png", 32, 32, new Vector2(0.5f, 0.5f), (r, c) => k + "_close_" + c);
                }

                foreach (AnimSheet a in AnimSheets)
                {
                    string baseName = "anim_" + Path.GetFileNameWithoutExtension(a.path);
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "/" + a.path);
                    ImportGrid(Art + "/" + a.path, a.frameW, tex.height, a.pivot, (r, c) => baseName + "_" + c);
                }

                foreach (string prop in PropFiles)
                {
                    ImportSingle(Art + "/props/" + prop + ".png");
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh();
        }

        private static void ApplyPixelSettings(TextureImporter ti)
        {
            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = PPU;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.npotScale = TextureImporterNPOTScale.None;
        }

        private static void ImportGrid(string path, int cellW, int cellH, Vector2 pivot, Func<int, int, string> namer)
        {
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null)
            {
                Debug.LogError("[LaboratoryMapBuilder] 텍스처 없음: " + path);
                return;
            }

            int w, h;
            ti.GetSourceTextureWidthAndHeight(out w, out h);
            int cols = w / cellW;
            int rows = h / cellH;
            List<SpriteMetaData> metas = new List<SpriteMetaData>();
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    SpriteMetaData m = new SpriteMetaData();
                    m.name = namer(r, c);
                    m.rect = new Rect(c * cellW, h - (r + 1) * cellH, cellW, cellH);
                    m.alignment = (int)SpriteAlignment.Custom;
                    m.pivot = pivot;
                    metas.Add(m);
                }
            }

#pragma warning disable 0618
            bool same = ti.spriteImportMode == SpriteImportMode.Multiple
                        && Mathf.Approximately(ti.spritePixelsPerUnit, PPU)
                        && ti.filterMode == FilterMode.Point
                        && ti.spritesheet != null
                        && ti.spritesheet.Length == metas.Count
                        && ti.spritesheet.Length > 0
                        && ti.spritesheet[0].name == metas[0].name
                        && ti.spritesheet[0].pivot == metas[0].pivot;
            if (same)
            {
                return;
            }

            ApplyPixelSettings(ti);
            ti.spriteImportMode = SpriteImportMode.Multiple;
            ti.spritesheet = metas.ToArray();
#pragma warning restore 0618
            ti.SaveAndReimport();
        }

        private static void ImportSingle(string path)
        {
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null)
            {
                Debug.LogError("[LaboratoryMapBuilder] 텍스처 없음: " + path);
                return;
            }

            TextureImporterSettings settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            if (ti.spriteImportMode == SpriteImportMode.Single && Mathf.Approximately(ti.spritePixelsPerUnit, PPU)
                && ti.filterMode == FilterMode.Point && settings.spriteAlignment == (int)SpriteAlignment.BottomCenter)
            {
                return;
            }

            ApplyPixelSettings(ti);
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            ti.SetTextureSettings(settings);
            ti.SaveAndReimport();
        }

        private static void LoadSprites()
        {
            sprites = new Dictionary<string, Sprite>();
            List<string> paths = new List<string>();
            paths.Add(Art + "/tiles/tiles_floors.png");
            paths.Add(Art + "/tiles/tiles_wall_caps.png");
            foreach (string set in WallSets)
            {
                paths.Add(Art + "/tiles/tiles_walls_" + set + ".png");
            }

            foreach (string kind in DoorKinds)
            {
                paths.Add(Art + "/animations/objects/doors/" + kind + "_open.png");
                paths.Add(Art + "/animations/objects/doors/" + kind + "_close.png");
            }

            foreach (AnimSheet a in AnimSheets)
            {
                paths.Add(Art + "/" + a.path);
            }

            foreach (string prop in PropFiles)
            {
                paths.Add(Art + "/props/" + prop + ".png");
            }

            foreach (string p in paths)
            {
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(p))
                {
                    Sprite s = o as Sprite;
                    if (s != null)
                    {
                        sprites[s.name] = s;
                    }
                }
            }
        }

        private static Sprite S(string name)
        {
            Sprite s;
            if (!sprites.TryGetValue(name, out s))
            {
                throw new Exception("[LaboratoryMapBuilder] 스프라이트를 찾을 수 없음: " + name);
            }

            return s;
        }

        /// <summary>패딩 아틀라스(LabTileAtlas)의 타일 스프라이트.</summary>
        private static Sprite T(string name)
        {
            return S("t_" + name);
        }

        private static Sprite[] Frames(string prefix)
        {
            List<Sprite> list = new List<Sprite>();
            for (int i = 0; ; i++)
            {
                Sprite s;
                if (!sprites.TryGetValue(prefix + "_" + i, out s))
                {
                    break;
                }

                list.Add(s);
            }

            if (list.Count == 0)
            {
                throw new Exception("[LaboratoryMapBuilder] 프레임 없음: " + prefix);
            }

            return list.ToArray();
        }

        private static Tile GetTile(Sprite sprite, Tile.ColliderType collider = Tile.ColliderType.None, string assetName = null)
        {
            string key = assetName ?? sprite.name;
            Tile tile;
            if (tileCache.TryGetValue(key, out tile))
            {
                return tile;
            }

            string path = TileDir + "/" + key + ".asset";
            tile = AssetDatabase.LoadAssetAtPath<Tile>(path);
            bool isNew = tile == null;
            if (isNew)
            {
                tile = ScriptableObject.CreateInstance<Tile>();
            }

            // 값을 먼저 채운 뒤 에셋으로 만든다 (생성 후 수정하면 저장 전에 리로드될 때 값이 사라질 수 있음)
            tile.sprite = sprite;
            tile.colliderType = collider;
            tile.color = Color.white;
            if (isNew)
            {
                AssetDatabase.CreateAsset(tile, path);
            }
            else
            {
                EditorUtility.SetDirty(tile);
            }
            tileCache[key] = tile;
            return tile;
        }

        // ═════════════════════════ 2-b. 패딩 타일 아틀라스 ═════════════════════════

        public const string AtlasPath = GenRoot + "/LabTileAtlas.png";

        private class AtlasEntry
        {
            public string name;
            public Texture2D src;
            public int sx, sy, w, h;      // 원본 텍스처 좌표 (좌하단 기준)
            public Vector2 pivot;
            public Texture2D maskSrc;     // 데칼: 이 바닥 타일과 같은 픽셀은 투명 처리
            public int mx, my;
            public int ax, ay;            // 아틀라스 내 위치 (패딩 제외)
        }

        /// <summary>
        /// 타일맵용 스프라이트를 1px 가장자리 확장(extrude)한 별도 아틀라스로 복사한다.
        /// → 카메라 이동 시 타일 경계에 옆 칸 색이 번지는 줄(심) 현상 방지.
        /// 데칼(피/점액/균열/화살표)은 원본 바닥 타일과 비교해 배경을 투명하게 만든다.
        /// 원본 에셋 PNG 는 수정하지 않고 Generated 폴더에 새 PNG 를 만든다.
        /// </summary>
        private static void BuildTileAtlas()
        {
            Func<string, Texture2D> load = rel =>
            {
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                t.LoadImage(File.ReadAllBytes(Art + "/" + rel));
                return t;
            };

            List<AtlasEntry> entries = new List<AtlasEntry>();
            Texture2D floors = load("tiles/tiles_floors.png");
            Func<int, int> fy = r => floors.height - (r + 1) * 16;
            for (int r = 0; r < 6; r++)
            {
                for (int c = 0; c < 16; c++)
                {
                    entries.Add(new AtlasEntry { name = "t_floor_r" + r + "_c" + c, src = floors, sx = c * 16, sy = fy(r), w = 16, h = 16, pivot = new Vector2(0.5f, 0.5f) });
                }
            }

            Texture2D caps = load("tiles/tiles_wall_caps.png");
            for (int c = 0; c < caps.width / 16; c++)
            {
                entries.Add(new AtlasEntry { name = "t_cap_" + c, src = caps, sx = c * 16, sy = 0, w = 16, h = 16, pivot = new Vector2(0.5f, 0.5f) });
            }

            // 데칼: 이름 / (데칼 행, 열, 배경 바닥 행, 열)
            string[] decalNames = { "decal_blood", "decal_splat", "decal_slime", "decal_crack", "decal_arrow" };
            int[,] decalCells = { { 5, 7, 0, 4 }, { 5, 3, 1, 12 }, { 5, 2, 3, 12 }, { 5, 9, 3, 12 }, { 5, 1, 0, 4 } };
            for (int i = 0; i < decalNames.Length; i++)
            {
                AtlasEntry e = new AtlasEntry();
                e.name = "t_" + decalNames[i];
                e.src = floors;
                e.sx = decalCells[i, 1] * 16;
                e.sy = fy(decalCells[i, 0]);
                e.w = 16;
                e.h = 16;
                e.pivot = new Vector2(0.5f, 0.5f);
                e.maskSrc = floors;
                e.mx = decalCells[i, 3] * 16;
                e.my = fy(decalCells[i, 2]);
                entries.Add(e);
            }

            foreach (string set in WallSets)
            {
                Texture2D wt = load("tiles/tiles_walls_" + set + ".png");
                for (int c = 0; c < wt.width / 16; c++)
                {
                    entries.Add(new AtlasEntry { name = "t_wall_" + set + "_" + c, src = wt, sx = c * 16, sy = 0, w = 16, h = 32, pivot = new Vector2(0.5f, 0.25f) });
                }
            }

            // 단순 선반(shelf) 패킹, 각 칸 사방 1px 여백
            const int atlasW = 1024;
            int cx = 0, cy = 0, rowH = 0;
            foreach (AtlasEntry e in entries)
            {
                int cw = e.w + 2, ch = e.h + 2;
                if (cx + cw > atlasW)
                {
                    cx = 0;
                    cy += rowH;
                    rowH = 0;
                }

                e.ax = cx + 1;
                e.ay = cy + 1;
                cx += cw;
                rowH = Mathf.Max(rowH, ch);
            }

            int atlasH = cy + rowH;
            Texture2D atlas = new Texture2D(atlasW, atlasH, TextureFormat.RGBA32, false);
            atlas.SetPixels32(new Color32[atlasW * atlasH]);
            foreach (AtlasEntry e in entries)
            {
                for (int y = -1; y <= e.h; y++)
                {
                    for (int x = -1; x <= e.w; x++)
                    {
                        int px = Mathf.Clamp(x, 0, e.w - 1);
                        int py = Mathf.Clamp(y, 0, e.h - 1);
                        Color c = e.src.GetPixel(e.sx + px, e.sy + py);
                        if (e.maskSrc != null && c == e.maskSrc.GetPixel(e.mx + px, e.my + py))
                        {
                            c = Color.clear;
                        }

                        atlas.SetPixel(e.ax + x, e.ay + y, c);
                    }
                }
            }

            atlas.Apply();
            File.WriteAllBytes(AtlasPath, atlas.EncodeToPNG());
            AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceUpdate);

            TextureImporter ti = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            ApplyPixelSettings(ti);
            ti.spriteImportMode = SpriteImportMode.Multiple;
            TextureImporterSettings settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteExtrude = 0;
            ti.SetTextureSettings(settings);
            List<SpriteMetaData> metas = new List<SpriteMetaData>();
            foreach (AtlasEntry e in entries)
            {
                SpriteMetaData m = new SpriteMetaData();
                m.name = e.name;
                m.rect = new Rect(e.ax, e.ay, e.w, e.h);
                m.alignment = (int)SpriteAlignment.Custom;
                m.pivot = e.pivot;
                metas.Add(m);
            }

#pragma warning disable 0618
            ti.spritesheet = metas.ToArray();
#pragma warning restore 0618
            ti.SaveAndReimport();

            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(AtlasPath))
            {
                Sprite sp = o as Sprite;
                if (sp != null)
                {
                    sprites[sp.name] = sp;
                }
            }
        }

        // ═════════════════════════ 3. 문 애니메이션 ═════════════════════════

        private static AnimationClip MakeSpriteClip(string path, Sprite[] frames, float fps, bool loop)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, path);
            }

            clip.ClearCurves();
            clip.frameRate = fps;
            EditorCurveBinding binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[frames.Length + 1];
            for (int i = 0; i < frames.Length; i++)
            {
                keys[i].time = i / fps;
                keys[i].value = frames[i];
            }

            // 마지막 프레임을 한 프레임 더 유지해서 클립 길이 = frames / fps
            keys[frames.Length].time = frames.Length / fps;
            keys[frames.Length].value = frames[frames.Length - 1];
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        private class DoorClips
        {
            public AnimationClip closed;
            public AnimationClip opening;
            public AnimationClip open;
            public AnimationClip closing;
        }

        private static DoorClips MakeDoorClips(string kind)
        {
            string dir = AnimDir + "/Doors";
            Sprite[] openFrames = Frames(kind + "_open");
            Sprite[] closeFrames = Frames(kind + "_close");
            DoorClips c = new DoorClips();
            c.closed = MakeSpriteClip(dir + "/" + kind + "_Closed.anim", new[] { openFrames[0] }, 12f, true);
            c.opening = MakeSpriteClip(dir + "/" + kind + "_Opening.anim", openFrames, 12f, false);
            c.open = MakeSpriteClip(dir + "/" + kind + "_Open.anim", new[] { openFrames[openFrames.Length - 1] }, 12f, true);
            c.closing = MakeSpriteClip(dir + "/" + kind + "_Closing.anim", closeFrames, 12f, false);
            return c;
        }

        /// <summary>
        /// 공통 문 AnimatorController(Closed/Opening/Open/Closing) 1개 + 문 종류별 AnimatorOverrideController.
        /// 새로운 문 종류를 추가하려면 DoorKinds 에 이름만 추가하면 된다.
        /// </summary>
        private static Dictionary<string, RuntimeAnimatorController> BuildDoorAnimations()
        {
            Dictionary<string, DoorClips> clips = new Dictionary<string, DoorClips>();
            foreach (string kind in DoorKinds)
            {
                clips[kind] = MakeDoorClips(kind);
            }

            string basePath = AnimDir + "/Doors/LabDoor_Base.controller";
            AssetDatabase.DeleteAsset(basePath);
            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(basePath);
            ctrl.AddParameter("IsOpen", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("AnimSpeed", AnimatorControllerParameterType.Float);
            AnimatorControllerParameter[] ps = ctrl.parameters;
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].name == "AnimSpeed")
                {
                    ps[i].defaultFloat = 1f;
                }
            }

            ctrl.parameters = ps;

            DoorClips baseClips = clips["door_lab"];
            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;
            AnimatorState closed = sm.AddState("Closed", new Vector3(250, 0, 0));
            AnimatorState opening = sm.AddState("Opening", new Vector3(500, -80, 0));
            AnimatorState open = sm.AddState("Open", new Vector3(750, 0, 0));
            AnimatorState closing = sm.AddState("Closing", new Vector3(500, 80, 0));
            closed.motion = baseClips.closed;
            opening.motion = baseClips.opening;
            open.motion = baseClips.open;
            closing.motion = baseClips.closing;
            opening.speedParameterActive = true;
            opening.speedParameter = "AnimSpeed";
            closing.speedParameterActive = true;
            closing.speedParameter = "AnimSpeed";
            sm.defaultState = closed;

            AddTransition(closed, opening, AnimatorConditionMode.If, false);
            AddTransition(opening, open, AnimatorConditionMode.If, true);
            AddTransition(opening, closing, AnimatorConditionMode.IfNot, false);
            AddTransition(open, closing, AnimatorConditionMode.IfNot, false);
            AddTransition(closing, closed, AnimatorConditionMode.IfNot, true);
            AddTransition(closing, opening, AnimatorConditionMode.If, false);
            EditorUtility.SetDirty(ctrl);

            Dictionary<string, RuntimeAnimatorController> result = new Dictionary<string, RuntimeAnimatorController>();
            foreach (string kind in DoorKinds)
            {
                string path = AnimDir + "/Doors/LabDoor_" + kind + ".overrideController";
                AssetDatabase.DeleteAsset(path);
                AnimatorOverrideController aoc = new AnimatorOverrideController(ctrl);
                aoc.name = "LabDoor_" + kind;
                DoorClips k = clips[kind];
                aoc[baseClips.closed] = k.closed;
                aoc[baseClips.opening] = k.opening;
                aoc[baseClips.open] = k.open;
                aoc[baseClips.closing] = k.closing;
                AssetDatabase.CreateAsset(aoc, path);
                result[kind] = aoc;
            }

            AssetDatabase.SaveAssets();
            return result;
        }

        private static void AddTransition(AnimatorState from, AnimatorState to, AnimatorConditionMode mode, bool exitTime)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = exitTime;
            t.exitTime = 1f;
            t.duration = 0f;
            t.hasFixedDuration = true;
            t.AddCondition(mode, 0f, "IsOpen");
        }

        // ═════════════════════════ 4. 적 프리팹 Variant ═════════════════════════

        /// <summary>
        /// TestMob 원본은 그대로 두고, Variant 에 "WallBlocker"(트리거 아님) 콜라이더만 추가.
        /// → 적이 벽/닫힌 문을 통과하지 않고, 서로 겹치지도 않는다. 피격/감지 로직은 원본 그대로.
        /// </summary>
        private static GameObject BuildLabMobVariant()
        {
            // 이미 있는 LabMob 은 절대 다시 만들지 않는다.
            // (M2 외형: Sprite/M2Visual + LabMobDirectionalSprite 가 프리팹에 직접 적용되어 있음 → 그대로 사용)
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(LabMobPath);
            if (existing != null)
            {
                if (existing.transform.Find("Sprite/M2Visual") == null)
                {
                    Debug.LogWarning("[LaboratoryMapBuilder] LabMob.prefab 에 Sprite/M2Visual 이 없습니다. 기존 외형 그대로 사용합니다.");
                }

                return existing;
            }

            GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TestMobPrefabPath);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            inst.name = "LabMob";
            GameObject blocker = new GameObject("WallBlocker");
            blocker.layer = basePrefab.layer;
            blocker.transform.SetParent(inst.transform, false);
            CircleCollider2D c = blocker.AddComponent<CircleCollider2D>();
            c.radius = 0.32f;
            c.isTrigger = false;
            GameObject variant = PrefabUtility.SaveAsPrefabAsset(inst, LabMobPath);
            Object.DestroyImmediate(inst);
            return variant;
        }

        // ═════════════════════════ 5. 레이아웃 데이터 ═════════════════════════

        private enum Cell : byte
        {
            Wall = 0,
            Floor = 1,
            Door = 2,
        }

        private class Zone
        {
            public string name;
            public int x0, y0, x1, y1;
            public string floor;
            public string wallSet;

            public Zone(string name, int x0, int y0, int x1, int y1, string floor, string wallSet)
            {
                this.name = name;
                this.x0 = x0;
                this.y0 = y0;
                this.x1 = x1;
                this.y1 = y1;
                this.floor = floor;
                this.wallSet = wallSet;
            }

            public Vector2 Center { get { return new Vector2((x0 + x1 + 1) * 0.5f, (y0 + y1 + 1) * 0.5f); } }
            public Vector2 Size { get { return new Vector2(x1 - x0 + 1, y1 - y0 + 1); } }
        }

        private class DoorDef
        {
            public string name;
            public string kind;
            public int x;
            public int faceY;
            public bool connector;
            public int connectorZone;
            public bool auto;
            public bool locked;
            public float openDuration = 0.6f;
            public LabDoor door;

            public Vector3 Center { get { return new Vector3(x + 1f, faceY + 1f, 0f); } }
        }

        /// <summary>
        /// 맵 구역 정의 (1 칸 = 1 유닛 = 16px).
        /// 진행: Z0 로비 → Z1 비상등 복도 → Z2 첫 습격 → Z3 도주 → Z4 조명실 → Z5 손전등 사무실
        ///      → Z6 연구동 복도(R1 매복 / R2 직원 휴게실 / R3 봉인 표본실) → Z7 대형 홀(조명 ON 집단전)
        ///      → [Sector C] C0 장거리 연구 복도 ┬ C1 화학실(전력 패널) → C2 저장실(보급)
        ///                                       ├ C8 생물실(탐색)
        ///                                       └ C3 관찰 복도(유리 너머 표본) → C4 격리실 봉쇄
        ///      → C5 휴게실 → C6 비상 계단 → Z8 좁은 골목(앞뒤 협공) → C7 보안실 → Z9 디펜스 → Z10 보스방 전실
        /// 남북 벽 두께 3칸(벽면 2 + 윗면 1), 문은 북쪽 벽면에만 배치(에셋이 정면 문).
        /// 동서 연결은 문 없이 바닥이 맞닿는 통로.
        /// </summary>
        private class LabLayout
        {
            public const int OX = -8, OY = -8, W = 124, H = 200;
            public readonly Cell[,] cells = new Cell[W, H];
            public readonly int[,] zoneOf = new int[W, H];
            public readonly List<Zone> zones = new List<Zone>();
            public readonly List<DoorDef> doors = new List<DoorDef>();
            public readonly Dictionary<string, Zone> zoneByName = new Dictionary<string, Zone>();

            public LabLayout()
            {
                for (int x = 0; x < W; x++)
                {
                    for (int y = 0; y < H; y++)
                    {
                        zoneOf[x, y] = -1;
                    }
                }

                // 이름, x0, y0, x1, y1(포함), 바닥 스타일, 벽 세트
                AddZone(new Zone("Z0_Lobby", 0, 0, 17, 11, "lobby", "lobby"));
                AddZone(new Zone("Z1_Corridor", 7, 15, 11, 34, "dark", "lab"));
                AddZone(new Zone("Z2_Assault", 1, 35, 22, 48, "metal", "contain"));
                AddZone(new Zone("Z3_Retreat", 23, 38, 40, 41, "dark", "contain"));
                AddZone(new Zone("Z4_LightRoom", 41, 33, 54, 48, "concrete", "lab"));
                AddZone(new Zone("Z5_FlashRoom", 41, 52, 54, 61, "whitegrid", "lab"));
                AddZone(new Zone("Z6_LabCorridor", 42, 65, 82, 69, "plates", "clean"));
                AddZone(new Zone("R1_Lab", 48, 73, 55, 80, "teal", "clean"));
                AddZone(new Zone("R2_Lounge", 57, 55, 64, 61, "lobby", "lobby"));
                AddZone(new Zone("R3_SpecimenVault", 62, 73, 67, 80, "darkplate", "contain"));
                AddZone(new Zone("Z7_Hall", 70, 73, 99, 94, "speckle", "server"));

                // ── Sector C (확장 연구동) ──
                // C0 장거리 연구 복도: 동쪽 끝(x69)이 대형 홀 서쪽 벽(x70)과 맞닿아 열린 통로가 된다.
                AddZone(new Zone("C0_ResearchCorridor", 20, 84, 69, 88, "plates", "clean"));
                AddZone(new Zone("C1_Chemistry", 22, 71, 35, 80, "whitegrid", "lab"));
                AddZone(new Zone("C2_Storage", 38, 75, 45, 80, "concrete", "lab"));
                AddZone(new Zone("C8_Biology", 6, 76, 19, 93, "teal", "clean"));
                AddZone(new Zone("C3_Observation", 22, 92, 47, 94, "darkplate", "contain"));
                // 격리 칸은 문 폭(2칸)과 같게 → 직선 추적 AI 가 칸 모서리에 걸리지 않고 문으로 바로 나온다.
                AddZone(new Zone("C3_Cell_A", 24, 98, 25, 100, "metal", "contain"));
                AddZone(new Zone("C3_Cell_B", 30, 98, 31, 100, "metal", "contain"));
                AddZone(new Zone("C3_Cell_C", 36, 98, 37, 100, "metal", "contain"));
                AddZone(new Zone("C3_Vestibule", 42, 98, 45, 100, "grate", "contain"));
                AddZone(new Zone("C4_Containment", 22, 104, 49, 113, "metal", "contain"));
                AddZone(new Zone("C5_BreakRoom", 40, 117, 55, 123, "lobby", "lobby"));
                AddZone(new Zone("C6_Stairwell", 56, 111, 59, 123, "dark", "reactor"));

                AddZone(new Zone("Z8_Alley", 56, 105, 92, 107, "darkplate", "reactor"));
                AddZone(new Zone("Z8_Center", 69, 101, 78, 104, "darkplate", "reactor"));
                AddZone(new Zone("C7_Security", 65, 111, 82, 117, "bluedot", "server"));
                AddZone(new Zone("Z9_Defense", 62, 111 + D9, 85, 130 + D9, "bluedot", "reactor"));
                AddZone(new Zone("Z10_BossAnte", 68, 134 + D9, 79, 141 + D9, "checker", "reactor"));
                // Z11 보스방: 보스방 문(y 152~153) 바로 위. 31x24 칸 원형 경기장 느낌의 격리 실험실.
                AddZone(new Zone("Z11_BossArena", 59, 155, 89, 178, "darkplate", "contain"));

                // 문: 종류, 왼쪽 x, 벽면 아래 y, 위쪽 연결칸 여부, 자동 열림, 잠김
                AddDoor("Door_LobbyExit", "slide_lobby", 8, 12, true, "Z1_Corridor", true, false);
                AddDoor("Door_LightToFlash", "door_lab", 47, 49, true, "Z5_FlashRoom", true, false);
                AddDoor("Door_FlashToLabs", "door_lab", 47, 62, true, "Z6_LabCorridor", true, false);
                AddDoor("Door_R1", "door_lab", 51, 70, true, "R1_Lab", false, true);
                AddDoor("Door_R2", "door_lab", 60, 62, true, "Z6_LabCorridor", true, false);
                AddDoor("Door_R3", "door_contain", 65, 70, true, "R3_SpecimenVault", false, true);
                AddDoor("Door_Hall", "door_contain", 79, 70, true, "Z7_Hall", true, false);

                AddDoor("Door_Chem", "door_lab", 28, 81, true, "C0_ResearchCorridor", true, false);
                AddDoor("Door_Storage", "door_lab", 41, 81, true, "C0_ResearchCorridor", true, true);
                AddDoor("Door_Obs", "door_contain", 33, 89, true, "C3_Observation", true, false);
                AddDoor("Door_ObsToVestibule", "door_contain", 43, 95, true, "C3_Vestibule", true, false);
                AddDoor("Door_Cell_A", "door_contain", 24, 101, true, "C4_Containment", false, true);
                AddDoor("Door_Cell_B", "door_contain", 30, 101, true, "C4_Containment", false, true);
                AddDoor("Door_Cell_C", "door_contain", 36, 101, true, "C4_Containment", false, true);
                AddDoor("Door_LockdownEntry", "door_contain", 43, 101, true, "C4_Containment", true, false);
                AddDoor("Door_LockdownExit", "door_reactor", 46, 114, true, "C5_BreakRoom", true, true);
                AddDoor("Door_AlleyWest", "door_reactor", 57, 108, true, "C6_Stairwell", true, false);

                DoorDef def = AddDoor("Door_AlleyToDefense", "door_reactor", 73, 108, true, "C7_Security", true, true);
                def.openDuration = 0.8f;
                AddDoor("Door_SecurityToDefense", "door_reactor", 73, 118, true, "Z9_Defense", true, false);
                DoorDef gl = AddDoor("Gate_Boss_L", "shutter_reactor", 72, 131 + D9, true, "Z10_BossAnte", false, true);
                DoorDef gr = AddDoor("Gate_Boss_R", "shutter_reactor", 74, 131 + D9, true, "Z10_BossAnte", false, true);
                gl.openDuration = 45f;
                gr.openDuration = 45f;
                // 보스방 문: 디펜스(셔터 개방) 완료 시 잠금 해제 → 다가가면 열림. 보스전 시작 시 다시 잠김.
                AddDoor("Door_BossRoom", "shutter_contain", 73, 142 + D9, true, "Z11_BossArena", true, true);
            }

            public Zone Z(string name)
            {
                return zoneByName[name];
            }

            private void AddZone(Zone z)
            {
                zones.Add(z);
                zoneByName[z.name] = z;
                int idx = zones.Count - 1;
                for (int x = z.x0; x <= z.x1; x++)
                {
                    for (int y = z.y0; y <= z.y1; y++)
                    {
                        Set(x, y, Cell.Floor);
                        zoneOf[x - OX, y - OY] = idx;
                    }
                }
            }

            private DoorDef AddDoor(string name, string kind, int x, int faceY, bool connector, string connectorZone, bool auto, bool locked)
            {
                DoorDef d = new DoorDef();
                d.name = name;
                d.kind = kind;
                d.x = x;
                d.faceY = faceY;
                d.connector = connector;
                d.auto = auto;
                d.locked = locked;
                d.connectorZone = connectorZone != null ? zones.IndexOf(zoneByName[connectorZone]) : -1;
                doors.Add(d);

                for (int dx = 0; dx < 2; dx++)
                {
                    for (int dy = 0; dy < 2; dy++)
                    {
                        Set(x + dx, faceY + dy, Cell.Door);
                    }

                    if (connector && Get(x + dx, faceY + 2) == Cell.Wall)
                    {
                        Set(x + dx, faceY + 2, Cell.Floor);
                        zoneOf[x + dx - OX, faceY + 2 - OY] = d.connectorZone;
                    }
                }

                return d;
            }

            public Cell Get(int x, int y)
            {
                int ix = x - OX, iy = y - OY;
                if (ix < 0 || iy < 0 || ix >= W || iy >= H)
                {
                    return Cell.Wall;
                }

                return cells[ix, iy];
            }

            public void Set(int x, int y, Cell c)
            {
                cells[x - OX, y - OY] = c;
            }

            public Zone ZoneAt(int x, int y)
            {
                int ix = x - OX, iy = y - OY;
                if (ix < 0 || iy < 0 || ix >= W || iy >= H)
                {
                    return null;
                }

                int z = zoneOf[ix, iy];
                return z >= 0 ? zones[z] : null;
            }

            public bool IsFloor(int x, int y) { return Get(x, y) == Cell.Floor; }
            public bool IsDoor(int x, int y) { return Get(x, y) == Cell.Door; }
            public bool IsWall(int x, int y) { return Get(x, y) == Cell.Wall; }
            public bool FaceBottom(int x, int y) { return IsWall(x, y) && IsFloor(x, y - 1); }
            public bool FaceTop(int x, int y) { return IsWall(x, y) && FaceBottom(x, y - 1); }
            public bool IsFace(int x, int y) { return FaceBottom(x, y) || FaceTop(x, y); }
            public bool IsInterior(int x, int y) { return IsFloor(x, y) || IsDoor(x, y) || IsFace(x, y); }
            public bool IsTopOfFace(int x, int y) { return FaceTop(x, y) || (IsDoor(x, y) && IsDoor(x, y - 1)); }

            public bool NearWalkable(int x, int y, int dist)
            {
                for (int dx = -dist; dx <= dist; dx++)
                {
                    for (int dy = -dist; dy <= dist; dy++)
                    {
                        Cell c = Get(x + dx, y + dy);
                        if (c == Cell.Floor || c == Cell.Door)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        private static int Hash(int x, int y, int salt)
        {
            unchecked
            {
                int h = x * 73856093 ^ y * 19349663 ^ salt * 83492791;
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return h & 0x7fffffff;
            }
        }

        private static string FloorSprite(string style, int x, int y)
        {
            int h = Hash(x, y, 7);
            switch (style)
            {
                case "lobby": return "floor_r0_c" + (4 + h % 4);
                case "dark": return h % 6 == 0 ? "floor_r2_c" + (4 + h % 4) : "floor_r2_c" + (h % 4);
                case "metal": return "floor_r3_c" + (h % 4);
                case "concrete": return "floor_r0_c" + (h % 4);
                case "whitegrid": return h % 9 == 0 ? "floor_r3_c5" : "floor_r3_c" + (4 + (h % 2) * 2);
                case "plates": return "floor_r1_c" + (h % 4);
                case "teal": return "floor_r0_c" + (8 + h % 4);
                case "speckle": return "floor_r1_c" + (12 + h % 4);
                case "darkplate": return "floor_r4_c" + (8 + h % 4);
                case "bluedot": return "floor_r2_c" + (8 + h % 4);
                case "grate": return "floor_r1_c" + (8 + h % 4);
                case "checker": return "floor_r2_c" + (12 + h % 4);
                default: return "floor_r0_c0";
            }
        }

        private class WallSetInfo
        {
            public int[] plain;
            public int vent;
            public int lamp;

            public WallSetInfo(int[] plain, int vent, int lamp)
            {
                this.plain = plain;
                this.vent = vent;
                this.lamp = lamp;
            }
        }

        private static readonly Dictionary<string, WallSetInfo> WallInfo = new Dictionary<string, WallSetInfo>
        {
            { "lobby", new WallSetInfo(new[] { 0, 1, 2, 3, 4, 5 }, 6, 7) },
            { "lab", new WallSetInfo(new[] { 0, 1, 2 }, 3, 4) },
            { "contain", new WallSetInfo(new[] { 0, 1, 2, 3 }, 4, 5) },
            { "clean", new WallSetInfo(new[] { 0, 1, 2, 3 }, 4, 5) },
            { "server", new WallSetInfo(new[] { 0, 1, 2, 3, 4, 5 }, 6, 7) },
            { "reactor", new WallSetInfo(new[] { 0, 1, 2 }, 3, 4) },
        };

        // ═════════════════════════ 6. 맵 생성 ═════════════════════════

        private class MapCtx
        {
            public LabLayout L;
            public Transform root, doors, props, lights, zones, encounters, enemies, markers, hints, systems;
            public Tilemap floor, decals, faces, capsA, capsB, capsC, collision;
            public Dictionary<string, RuntimeAnimatorController> doorCtrls;
            public GameObject labMob;
            public GameObject spitter;
            public GameObject boss;
            public GameObject mobControllerPrefab;
            public Dictionary<string, LabDoor> doorByName = new Dictionary<string, LabDoor>();
        }

        private static GameObject BuildMap(LabLayout L, Dictionary<string, RuntimeAnimatorController> doorCtrls, GameObject labMob)
        {
            MapCtx m = new MapCtx();
            m.L = L;
            m.doorCtrls = doorCtrls;
            m.labMob = labMob;
            m.mobControllerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MobControllerPrefabPath);
            m.spitter = AssetDatabase.LoadAssetAtPath<GameObject>(SpitterPrefabPath);
            m.boss = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
            if (m.spitter == null || m.boss == null)
            {
                throw new Exception("[LaboratoryMapBuilder] 적 프리팹이 없습니다. 먼저 UNLEASH ▸ Enemies ▸ Build Enemy Assets 를 실행하세요.");
            }

            GameObject root = new GameObject("LaboratoryMap");
            m.root = root.transform;

            GameObject gridGo = Child("Grid", m.root);
            Grid grid = gridGo.AddComponent<Grid>();
            grid.cellSize = Vector3.one;
            m.floor = MakeTilemap("Floor", gridGo.transform, -100);
            m.decals = MakeTilemap("FloorDecals", gridGo.transform, -96);
            m.faces = MakeTilemap("WallFaces", gridGo.transform, -92);
            m.capsA = MakeTilemap("WallCaps", gridGo.transform, -86);
            m.capsB = MakeTilemap("WallCaps_2", gridGo.transform, -85);
            m.capsC = MakeTilemap("WallCaps_3", gridGo.transform, -84);
            m.collision = MakeCollisionTilemap(gridGo.transform);

            m.doors = Child("Doors", m.root).transform;
            m.props = Child("Props", m.root).transform;
            m.lights = Child("Lights", m.root).transform;
            m.zones = Child("LightZones", m.root).transform;
            m.encounters = Child("Encounters", m.root).transform;
            m.enemies = Child("Enemies", m.root).transform;
            m.markers = Child("Markers", m.root).transform;
            m.hints = Child("Hints", m.root).transform;
            m.systems = Child("Systems", m.root).transform;

            PaintTiles(m);
            AssetDatabase.SaveAssets();
            BuildDoors(m);

            GameObject playerStart = Child("PlayerStart", m.markers);
            playerStart.transform.position = new Vector3(9f, 3.5f, 0f);

            BuildZ0Lobby(m);
            BuildZ1Corridor(m);
            BuildZ2Assault(m);
            BuildZ3Retreat(m);
            BuildZ4LightRoom(m);
            BuildZ5FlashRoom(m);
            BuildZ6LabCorridor(m);
            BuildZ7Hall(m);
            BuildC0ResearchCorridor(m);
            BuildC1Chemistry(m);
            BuildC8Biology(m);
            BuildC3Observation(m);
            BuildC4Lockdown(m);
            BuildC5BreakRoom(m);
            BuildC6Stairwell(m);
            BuildZ8Alley(m);
            BuildC7Security(m);
            BuildZ9Defense(m);
            BuildZ10BossAnte(m);
            BuildZ11BossArena(m);
            BuildGameplayExtras(m);

            return root;
        }

        private static GameObject Child(string name, Transform parent)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject Child(string name, Transform parent, Vector2 pos)
        {
            GameObject go = Child(name, parent);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            return go;
        }

        private static Tilemap MakeTilemap(string name, Transform parent, int order)
        {
            GameObject go = Child(name, parent);
            Tilemap tm = go.AddComponent<Tilemap>();
            TilemapRenderer r = go.AddComponent<TilemapRenderer>();
            r.sortingLayerName = "Default";
            r.sortingOrder = order;
            r.mode = TilemapRenderer.Mode.Chunk;
            if (litMaterial != null)
            {
                r.sharedMaterial = litMaterial;
            }

            return tm;
        }

        private static Tilemap MakeCollisionTilemap(Transform parent)
        {
            GameObject go = Child("WallCollision", parent);
            go.layer = wallLayer;
            Tilemap tm = go.AddComponent<Tilemap>();
            TilemapCollider2D tc = go.AddComponent<TilemapCollider2D>();
            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Static;
            CompositeCollider2D cc = go.AddComponent<CompositeCollider2D>();
            cc.geometryType = CompositeCollider2D.GeometryType.Polygons;
            cc.generationType = CompositeCollider2D.GenerationType.Synchronous;
            tc.usedByComposite = true;
            return tm;
        }

        private static void PaintTiles(MapCtx m)
        {
            LabLayout L = m.L;
            Tile collisionTile = GetTile(T("floor_r2_c0"), Tile.ColliderType.Grid, "LabWallCollision");

            for (int ix = 0; ix < LabLayout.W; ix++)
            {
                for (int iy = 0; iy < LabLayout.H; iy++)
                {
                    int x = ix + LabLayout.OX;
                    int y = iy + LabLayout.OY;
                    Vector3Int p = new Vector3Int(x, y, 0);
                    Cell c = L.Get(x, y);

                    if (c == Cell.Floor)
                    {
                        Zone z = L.ZoneAt(x, y);
                        m.floor.SetTile(p, GetTile(T(FloorSprite(z != null ? z.floor : "dark", x, y))));
                        continue;
                    }

                    if (c == Cell.Door)
                    {
                        continue;
                    }

                    // 벽 칸
                    if (L.NearWalkable(x, y, 2))
                    {
                        m.collision.SetTile(p, collisionTile);
                    }

                    if (L.FaceBottom(x, y))
                    {
                        Zone below = L.ZoneAt(x, y - 1);
                        string set = below != null ? below.wallSet : "lab";
                        m.faces.SetTile(p, GetTile(T(PickWallFace(L, set, x, y))));
                        continue;
                    }

                    if (L.FaceTop(x, y))
                    {
                        continue;
                    }

                    List<int> caps = new List<int>();
                    bool right = L.IsInterior(x + 1, y);
                    bool left = L.IsInterior(x - 1, y);
                    bool up = L.IsFloor(x, y + 1) || L.IsDoor(x, y + 1);
                    if (right)
                    {
                        caps.Add(L.IsTopOfFace(x + 1, y) ? 0 : 3);
                    }

                    if (left)
                    {
                        caps.Add(L.IsTopOfFace(x - 1, y) ? 2 : 4);
                    }

                    if (up)
                    {
                        caps.Add(1);
                    }

                    if (!right && !left && !up)
                    {
                        if (L.IsFloor(x + 1, y + 1) || L.IsDoor(x + 1, y + 1))
                        {
                            caps.Add(5);
                        }
                        else if (L.IsFloor(x - 1, y + 1) || L.IsDoor(x - 1, y + 1))
                        {
                            caps.Add(6);
                        }
                    }

                    Tilemap[] layers = { m.capsA, m.capsB, m.capsC };
                    for (int i = 0; i < caps.Count && i < layers.Length; i++)
                    {
                        layers[i].SetTile(p, GetTile(T("cap_" + caps[i])));
                    }
                }
            }
        }

        private static string PickWallFace(LabLayout L, string set, int x, int y)
        {
            WallSetInfo info = WallInfo[set];
            bool nearDoor = L.IsDoor(x - 1, y) || L.IsDoor(x + 1, y);
            bool edge = !L.FaceBottom(x - 1, y) || !L.FaceBottom(x + 1, y);
            int h = Hash(x, y, 31);
            int col;
            if (!nearDoor && !edge && x % 8 == 4)
            {
                col = info.lamp;
            }
            else if (!nearDoor && !edge && h % 13 == 0)
            {
                col = info.vent;
            }
            else
            {
                col = info.plain[((x % info.plain.Length) + info.plain.Length) % info.plain.Length];
            }

            return "wall_" + set + "_" + col;
        }

        /// <summary>바닥 위 투명 데칼 (피/점액/균열/화살표) 또는 바닥 교체 타일(경고선/배수구/표식).</summary>
        private static void Decal(MapCtx m, int x, int y, string sprite)
        {
            Vector3Int p = new Vector3Int(x, y, 0);
            if (sprite.StartsWith("decal_"))
            {
                m.decals.SetTile(p, GetTile(T(sprite)));
            }
            else
            {
                m.floor.SetTile(p, GetTile(T(sprite)));
            }
        }

        private const string Blood = "decal_blood";
        private const string Splat = "decal_splat";
        private const string Slime = "decal_slime";
        private const string Crack = "decal_crack";
        private const string Arrow = "decal_arrow";
        private const string Drain = "floor_r5_c10";
        private const string HazardH = "floor_r4_c12";
        private const string Biohazard = "floor_r4_c15";
        private const string Radiation = "floor_r5_c0";

        // ───────────── 문 ─────────────

        private static void BuildDoors(MapCtx m)
        {
            foreach (DoorDef d in m.L.doors)
            {
                GameObject go = Child(d.name, m.doors, d.Center);
                go.layer = wallLayer;
                SpriteRenderer sr = AddSprite(go, Frames(d.kind + "_open")[0], "Default", -88);
                Animator anim = go.AddComponent<Animator>();
                anim.runtimeAnimatorController = m.doorCtrls[d.kind];
                BoxCollider2D col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(2f, 2f);

                LabDoor door = go.AddComponent<LabDoor>();
                SetProp(door, "locked", d.locked);
                SetProp(door, "autoOpenOnPlayer", d.auto);
                SetProp(door, "openDuration", d.openDuration);
                SetProp(door, "closeDuration", 0.6f);
                SetProp(door, "clipLength", 1f);
                SetProp(door, "blockingCollider", col);

                GameObject sensor = Child("Sensor", go.transform);
                sensor.layer = 2; // Ignore Raycast
                BoxCollider2D sc = sensor.AddComponent<BoxCollider2D>();
                sc.isTrigger = true;
                sc.size = new Vector2(3.2f, 6f);
                sensor.AddComponent<LabDoorSensor>();

                d.door = door;
                m.doorByName[d.name] = door;
            }
        }

        // ───────────── 공통 생성 헬퍼 ─────────────

        private static SpriteRenderer AddSprite(GameObject go, Sprite s, string layer, int order)
        {
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            if (litMaterial != null)
            {
                sr.sharedMaterial = litMaterial;
            }

            return sr;
        }

        /// <summary>바닥 소품. (cx = 중심 x, by = 바닥 y). collide 면 Wall 레이어 발판 콜라이더 → 총알도 막힘.</summary>
        private static GameObject Prop(MapCtx m, string sprite, float cx, float by, bool collide, string name = null)
        {
            Sprite s = S(sprite);
            GameObject go = Child(name ?? sprite, m.props, new Vector2(cx, by));
            AddSprite(go, s, "Environment", -10);
            if (collide)
            {
                go.layer = wallLayer;
                BoxCollider2D c = go.AddComponent<BoxCollider2D>();
                float w = s.rect.width / PPU;
                c.size = new Vector2(w * 0.9f, 0.8f);
                c.offset = new Vector2(0f, 0.45f);
            }

            return go;
        }

        /// <summary>벽면에 붙는 장식 (콜라이더 없음, 벽면 위에 그림).</summary>
        private static GameObject WallDecor(MapCtx m, string sprite, float cx, float by)
        {
            GameObject go = Child(sprite, m.props, new Vector2(cx, by));
            AddSprite(go, S(sprite), "Default", -89);
            return go;
        }

        private static GameObject AnimProp(MapCtx m, Transform parent, string anim, Vector2 pos, float fps, bool collide, string layer = "Environment", int order = -10)
        {
            Sprite[] frames = Frames("anim_" + anim);
            GameObject go = Child(anim, parent, pos);
            AddSprite(go, frames[0], layer, order);
            LabSpriteLoop loop = go.AddComponent<LabSpriteLoop>();
            loop.Setup(frames, fps, false);
            if (collide)
            {
                go.layer = wallLayer;
                BoxCollider2D c = go.AddComponent<BoxCollider2D>();
                float w = frames[0].rect.width / PPU;
                c.size = new Vector2(w * 0.9f, 0.8f);
                c.offset = new Vector2(0f, 0.45f);
            }

            return go;
        }

        private static Light2D AddLight(MapCtx m, Transform parent, string name, Vector2 pos, Color color, float intensity, float outer, float inner = 0.4f, LabFlickerLight.Pattern? flicker = null, float flickerSpeed = 1f, float minFactor = 0.15f)
        {
            GameObject go = Child(name, parent, pos);
            Light2D l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.pointLightOuterRadius = outer;
            l.pointLightInnerRadius = inner;
            l.falloffIntensity = 0.55f;
            l.shadowsEnabled = false;
            ApplyAllSortingLayers(l);
            if (flicker.HasValue)
            {
                LabFlickerLight f = go.AddComponent<LabFlickerLight>();
                SetProp(f, "pattern", (int)flicker.Value);
                SetProp(f, "speed", flickerSpeed);
                SetProp(f, "minFactor", minFactor);
            }

            return l;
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

        private static readonly Color HintWhite = new Color(0.92f, 0.95f, 1f, 0.95f);
        private static readonly Color HintRed = new Color(1f, 0.35f, 0.3f, 1f);
        private static readonly Color HintYellow = new Color(1f, 0.9f, 0.45f, 1f);

        private static LabHint Hint(MapCtx m, string name, Vector2 pos, string text, LabHint.Mode mode, float radius, Color color, bool pulse = false, float manualDuration = 0f, float size = 3.2f)
        {
            GameObject go = Child("Hint_" + name, m.hints, pos);
            TextMeshPro tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            if (font != null)
            {
                tmp.font = font;
            }

            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.color = color;
            tmp.rectTransform.sizeDelta = new Vector2(16f, 3f);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sortingLayerName = "Player";
            mr.sortingOrder = 100;

            LabHint hint = go.AddComponent<LabHint>();
            SetProp(hint, "label", tmp);
            SetProp(hint, "mode", (int)mode);
            SetProp(hint, "showRadius", radius);
            SetProp(hint, "pulse", pulse);
            SetProp(hint, "manualDuration", manualDuration);
            return hint;
        }

        private static GameObject MobGroup(MapCtx m, string name)
        {
            GameObject g = (GameObject)PrefabUtility.InstantiatePrefab(m.mobControllerPrefab, m.enemies);
            g.name = name;
            g.transform.position = Vector3.zero;
            return g;
        }

        private static GameObject Mob(MapCtx m, GameObject group, float x, float y, bool active = true)
        {
            GameObject mob = (GameObject)PrefabUtility.InstantiatePrefab(m.labMob, group.transform);
            mob.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            mob.name = "LabMob_" + group.transform.childCount;
            mob.SetActive(active);
            return mob;
        }

        /// <summary>원거리 적(스피터). Monster 가 아니므로 MobController 에 등록되지 않지만, 그룹 자식으로 두면 LabEncounter 가 같이 켠다.</summary>
        private static GameObject Spitter(MapCtx m, GameObject group, float x, float y, bool active = true)
        {
            GameObject sp = (GameObject)PrefabUtility.InstantiatePrefab(m.spitter, group.transform);
            sp.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            sp.name = "LabSpitter_" + group.transform.childCount;
            sp.SetActive(active);
            return sp;
        }

        private static Transform Marker(MapCtx m, Transform parent, string name, float x, float y)
        {
            GameObject go = Child(name, parent, new Vector2(x + 0.5f, y + 0.5f));
            return go.transform;
        }

        private static BoxCollider2D TriggerBox(GameObject go, Vector2 size)
        {
            go.layer = 2;
            BoxCollider2D c = go.AddComponent<BoxCollider2D>();
            c.isTrigger = true;
            c.size = size;
            return c;
        }

        private static LabEncounter Encounter(MapCtx m, string name, Vector2 center, Vector2 size)
        {
            GameObject go = Child("Encounter_" + name, m.encounters, center);
            TriggerBox(go, size);
            return go.AddComponent<LabEncounter>();
        }

        /// <summary>조명 그룹(영역 + Light2D 목록). 적에게는 아무 영향도 주지 않는 환경 조명 데이터.</summary>
        private static LabLightZone LightZone(MapCtx m, string name, Vector2 center, Vector2 size, float radius, bool startLit, Light2D[] lights)
        {
            GameObject go = Child("LightZone_" + name, m.zones, center);
            LabLightZone z = go.AddComponent<LabLightZone>();
            SetProp(z, "size", size);
            SetProp(z, "radius", radius);
            SetProp(z, "startLit", startLit);
            SetArray(z, "lights", lights);
            return z;
        }

        // ───────────── SerializedObject 헬퍼 ─────────────

        private static void SetProp(Object target, string prop, object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null)
            {
                throw new Exception("[LaboratoryMapBuilder] 속성 없음: " + target.GetType().Name + "." + prop);
            }

            if (value is bool)
            {
                p.boolValue = (bool)value;
            }
            else if (value is int)
            {
                if (p.propertyType == SerializedPropertyType.Enum)
                {
                    p.enumValueIndex = (int)value;
                }
                else
                {
                    p.intValue = (int)value;
                }
            }
            else if (value is float)
            {
                p.floatValue = (float)value;
            }
            else if (value is string)
            {
                p.stringValue = (string)value;
            }
            else if (value is Vector2)
            {
                p.vector2Value = (Vector2)value;
            }
            else if (value is Color)
            {
                p.colorValue = (Color)value;
            }
            else if (value is Rect)
            {
                p.rectValue = (Rect)value;
            }
            else
            {
                p.objectReferenceValue = value as Object;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string prop, Object[] values)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null)
            {
                throw new Exception("[LaboratoryMapBuilder] 배열 속성 없음: " + target.GetType().Name + "." + prop);
            }

            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static LabDoor D(MapCtx m, string name)
        {
            return m.doorByName[name];
        }

        // ═════════════════════════ 7. 구역별 연출 ═════════════════════════

        // Z0 로비 ─ 튜토리얼 시작. 어둡고 조용함. 조작 힌트.
        private static void BuildZ0Lobby(MapCtx m)
        {
            Transform lights = Child("Z0_Lobby", m.lights).transform;
            AddLight(m, lights, "Lamp_Flicker_W", new Vector2(4.5f, 7f), new Color(1f, 0.85f, 0.65f), 0.55f, 5f, 0.5f, LabFlickerLight.Pattern.BrokenFlicker, 0.6f, 0.2f);
            AddLight(m, lights, "Lamp_Dim_E", new Vector2(13.5f, 6f), new Color(0.75f, 0.85f, 1f), 0.35f, 4.5f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.5f, 0.6f);
            AddLight(m, lights, "Door_Glow", new Vector2(9f, 11.5f), new Color(0.45f, 1f, 0.7f), 0.5f, 2.5f);

            Prop(m, "reception_desk", 4.5f, 7f, true);
            Prop(m, "plant_tall", 0.5f, 10f, true);
            Prop(m, "plant_tall", 17.5f, 10f, true);
            Prop(m, "kiosk", 13.5f, 10f, true);
            Prop(m, "waiting_chairs", 14.5f, 0f, true);
            WallDecor(m, "logo_wall", 3.5f, 12f);

            Hint(m, "Move", new Vector2(9f, 5f), "WASD  MOVE     SPACE  DASH", LabHint.Mode.Proximity, 6f, HintWhite);
            Hint(m, "Flashlight", new Vector2(9f, 9.6f), "F  FLASHLIGHT", LabHint.Mode.Proximity, 3.5f, HintYellow);
        }

        // Z1 복도 ─ 불 꺼진 긴 복도. 비상등만 깜빡. 흔적 연출로 긴장감.
        private static void BuildZ1Corridor(MapCtx m)
        {
            Transform lights = Child("Z1_Corridor", m.lights).transform;
            Color red = new Color(1f, 0.2f, 0.15f);
            AddLight(m, lights, "Emergency_1", new Vector2(9.5f, 19f), red, 0.6f, 3.5f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.4f, 0.25f);
            AddLight(m, lights, "Emergency_2", new Vector2(9.5f, 27f), red, 0.6f, 3.5f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.4f, 0.25f);
            AddLight(m, lights, "Broken_Tube", new Vector2(9.5f, 33f), new Color(0.8f, 0.9f, 1f), 0.7f, 3f, 0.3f, LabFlickerLight.Pattern.BrokenFlicker, 1.4f, 0f);

            Prop(m, "cable_coil", 11.5f, 22f, false);
            Prop(m, "geiger_counter", 7.5f, 28f, false, "Dropped_Geiger");
            Decal(m, 9, 24, Slime);
            Decal(m, 10, 27, Slime);
            Decal(m, 9, 30, Slime);
            Decal(m, 8, 32, Blood);
            Decal(m, 11, 33, Splat);
            Decal(m, 9, 17, Crack);

            Hint(m, "Shoot", new Vector2(9.5f, 19.5f), "MOUSE  AIM      LMB  SHOOT", LabHint.Mode.Proximity, 4f, HintWhite);
            Hint(m, "Squad", new Vector2(9.5f, 30.5f), "...BRAVO TEAM, RESPOND...\n[ SIGNAL LOST ]", LabHint.Mode.Proximity, 3.5f, HintRed);
        }

        // Z2 첫 습격 ─ 동료가 당한 현장. 진입하면 어둠 속에서 근접 적 3마리 습격. 총은 안 통함 → 동쪽으로 도주.
        private static void BuildZ2Assault(MapCtx m)
        {
            Transform lights = Child("Z2_Assault", m.lights).transform;
            AddLight(m, lights, "Dying_Light", new Vector2(11.5f, 41.5f), new Color(0.85f, 0.95f, 1f), 0.8f, 3.5f, 0.4f, LabFlickerLight.Pattern.BrokenFlicker, 1.2f, 0.05f);

            GameObject alarms = Child("Z2_Alarms", m.lights);
            Color red = new Color(1f, 0.15f, 0.1f);
            AddLight(m, alarms.transform, "Alarm_W", new Vector2(4.5f, 47f), red, 1f, 6f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1.2f, 0.05f);
            AddLight(m, alarms.transform, "Alarm_E", new Vector2(19.5f, 47f), red, 1f, 6f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1.2f, 0.05f);
            AnimProp(m, alarms.transform, "warning_beacon", new Vector2(4.5f, 50.5f), 14f, false, "Default", -88);
            AnimProp(m, alarms.transform, "warning_beacon", new Vector2(19.5f, 50.5f), 14f, false, "Default", -88);
            alarms.SetActive(false);

            AnimProp(m, m.props, "sparks", new Vector2(13.5f, 50.5f), 12f, false, "Default", -88);
            Prop(m, "containment_crate", 2f, 39f, true, "Crate_Overturned");
            Prop(m, "containment_crate", 21f, 42f, true);
            Prop(m, "toxic_barrel_leak", 2f, 44f, true);
            Prop(m, "gas_cylinders", 21f, 47f, true);
            Prop(m, "hazard_barrier", 15f, 36f, false, "Fallen_Barrier");
            Prop(m, "geiger_counter", 9.5f, 43f, false, "Dropped_Gear");
            WallDecor(m, "observation_window", 10.5f, 49f);

            int[,] blood = { { 8, 41 }, { 9, 42 }, { 12, 43 }, { 13, 40 }, { 15, 42 }, { 10, 45 }, { 6, 38 }, { 17, 44 } };
            for (int i = 0; i < blood.GetLength(0); i++)
            {
                Decal(m, blood[i, 0], blood[i, 1], i % 2 == 0 ? Blood : Splat);
            }

            int[,] slime = { { 5, 45 }, { 7, 46 }, { 14, 46 }, { 18, 45 }, { 20, 41 }, { 11, 38 } };
            for (int i = 0; i < slime.GetLength(0); i++)
            {
                Decal(m, slime[i, 0], slime[i, 1], Slime);
            }

            GameObject group = MobGroup(m, "Mobs_Z2_Assault");
            Mob(m, group, 4, 46, false);
            Mob(m, group, 11, 47, false);
            Mob(m, group, 18, 46, false);

            LabHint run = Hint(m, "Run", new Vector2(16.5f, 39.5f), "BULLETS DON'T STOP THEM\nRUN  >>>", LabHint.Mode.Manual, 0f, HintRed, true);

            LabEncounter e = Encounter(m, "Z2_Assault", new Vector2(12f, 38.5f), new Vector2(22f, 3f));
            SetArray(e, "enemyGroups", new Object[] { group });
            SetProp(e, "aggroRadius", 14f);
            SetProp(e, "delay", 0.4f);
            SetProp(e, "staggerInterval", 0.35f);
            SetArray(e, "activateObjects", new Object[] { alarms });
            SetArray(e, "hints", new Object[] { run });
        }

        // Z3 도주 복도 ─ 동쪽으로 달리는 구간. 화살표/점액 흔적이 길을 안내.
        private static void BuildZ3Retreat(MapCtx m)
        {
            Transform lights = Child("Z3_Retreat", m.lights).transform;
            AddLight(m, lights, "Emergency", new Vector2(31.5f, 40f), new Color(1f, 0.25f, 0.15f), 0.6f, 4f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.8f, 0.2f);
            Decal(m, 25, 39, Arrow);
            Decal(m, 33, 40, Arrow);
            Decal(m, 28, 41, Slime);
            Decal(m, 37, 38, Slime);
        }

        // Z4 조명실 ─ 북쪽에 살아 있는 조명 하나 (환경 조명 대비). 진입 시 적 2마리 추격 Encounter.
        private static void BuildZ4LightRoom(MapCtx m)
        {
            Transform lights = Child("Z4_LightRoom", m.lights).transform;
            AddLight(m, lights, "Surviving_Lamp", new Vector2(48f, 45.5f), new Color(1f, 0.96f, 0.82f), 1.35f, 5.5f, 2.5f, LabFlickerLight.Pattern.SoftBreath, 0.4f, 0.9f);
            AddLight(m, lights, "Dark_Corner_Red", new Vector2(44f, 35f), new Color(1f, 0.15f, 0.1f), 0.35f, 3f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.5f, 0.1f);

            Prop(m, "uv_lamp", 48f, 47.2f, false, "Ceiling_Lamp_Fixture");
            Prop(m, "lab_bench", 43.5f, 47f, true);
            Prop(m, "lab_bench", 52.5f, 47f, true);
            Decal(m, 44, 36, Blood);
            Decal(m, 52, 35, Slime);
            Decal(m, 42, 40, Arrow);

            GameObject group = MobGroup(m, "Mobs_Z4_LightDemo");
            Mob(m, group, 43, 34, false);
            Mob(m, group, 52, 35, false);

            LabEncounter e = Encounter(m, "Z4_LightDemo", new Vector2(42f, 40f), new Vector2(2f, 4f));
            SetArray(e, "enemyGroups", new Object[] { group });
            SetProp(e, "aggroRadius", 12f);
            SetProp(e, "delay", 1.2f);
            SetProp(e, "staggerInterval", 0.6f);
        }

        // Z5 손전등 전투 ─ 빛을 직접 써 보는 짧은 전투 (적 3).
        private static void BuildZ5FlashRoom(MapCtx m)
        {
            Transform lights = Child("Z5_FlashRoom", m.lights).transform;
            AddLight(m, lights, "Monitor_Glow_W", new Vector2(42.5f, 60f), new Color(0.4f, 0.7f, 1f), 0.45f, 2.5f);
            AddLight(m, lights, "Monitor_Glow_E", new Vector2(53.5f, 60f), new Color(0.4f, 0.7f, 1f), 0.45f, 2.5f);

            Prop(m, "desk_computer", 42f, 60f, true);
            Prop(m, "desk_computer", 54f, 60f, true);
            Prop(m, "filing_cabinet", 41.5f, 53f, true);
            WallDecor(m, "whiteboard", 44.5f, 62f);
            WallDecor(m, "corkboard", 51.5f, 62.5f);
            Decal(m, 45, 56, Slime);
            Decal(m, 50, 58, Blood);

            GameObject group = MobGroup(m, "Mobs_Z5_Flashlight");
            Mob(m, group, 44, 58, false);
            Mob(m, group, 51, 59, false);
            Mob(m, group, 48, 60, false);

            Hint(m, "UseFlashlight", new Vector2(48f, 53.6f), "F  FLASHLIGHT", LabHint.Mode.Proximity, 4f, HintYellow);

            LabEncounter e = Encounter(m, "Z5_Flashlight", new Vector2(48f, 53f), new Vector2(6f, 2f));
            SetArray(e, "enemyGroups", new Object[] { group });
            SetProp(e, "aggroRadius", 8f);
            SetProp(e, "delay", 0.8f);
            SetProp(e, "staggerInterval", 0.5f);
        }

        // Z6 연구동 복도 ─ R1 만 매복(문이 열리며 튀어나옴). R2 는 적 없는 직원 휴게실(홀 전 휴식),
        //                  R3 는 잠긴 봉인 표본실(벽 너머로 표본이 움직이는 게 보이지만 들어갈 수 없음).
        private static void BuildZ6LabCorridor(MapCtx m)
        {
            Transform lights = Child("Z6_LabCorridor", m.lights).transform;
            Color tube = new Color(0.8f, 0.9f, 1f);
            AddLight(m, lights, "Tube_1", new Vector2(45f, 67.5f), tube, 0.6f, 4f, 0.5f, LabFlickerLight.Pattern.BrokenFlicker, 0.5f, 0.3f);
            AddLight(m, lights, "Tube_2", new Vector2(57f, 67.5f), tube, 0.5f, 4f, 0.5f, LabFlickerLight.Pattern.BrokenFlicker, 0.8f, 0.1f);
            AddLight(m, lights, "Tube_3", new Vector2(70f, 67.5f), tube, 0.55f, 4f, 0.5f, LabFlickerLight.Pattern.BrokenFlicker, 0.6f, 0.3f);
            AddLight(m, lights, "Hall_Door_Glow", new Vector2(80f, 69f), new Color(0.5f, 1f, 0.7f), 0.5f, 2.5f);
            AddLight(m, lights, "R1_Red", new Vector2(52f, 77f), new Color(1f, 0.2f, 0.15f), 0.45f, 4f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.6f, 0.2f);
            AddLight(m, lights, "R2_Lounge_Warm", new Vector2(61f, 58.5f), new Color(1f, 0.82f, 0.55f), 0.85f, 5f, 1.5f, LabFlickerLight.Pattern.SoftBreath, 0.25f, 0.85f);
            AddLight(m, lights, "R3_Purple", new Vector2(65f, 77f), new Color(0.7f, 0.3f, 1f), 0.55f, 4f, 0.3f, LabFlickerLight.Pattern.SoftBreath, 0.8f, 0.3f);

            // 복도 소품: 전부 북쪽 벽에 붙임 (통로 확보)
            Prop(m, "vending_drinks", 43.5f, 69f, true);
            Prop(m, "water_cooler", 57.5f, 69f, true);
            Prop(m, "fire_suppression", 72.5f, 69f, true);
            Hint(m, "Sector", new Vector2(46f, 66.5f), "SECTOR B  -  LABS   >>>", LabHint.Mode.Proximity, 5f, HintWhite);
            Decal(m, 54, 66, Slime);
            Decal(m, 63, 68, Slime);
            Decal(m, 67, 66, Blood);

            // R1 (생체 시료 연구실) 소품
            Prop(m, "specimen_tank", 49f, 80f, true);
            Prop(m, "cryo_pod_open", 54.5f, 80f, true, "CryoPod_Escaped");
            Decal(m, 51, 75, Slime);

            // R2 직원 휴게실 ─ 적 없음. 따뜻한 조명, 자판기/정수기/의자 (벽 쪽).
            Prop(m, "vending_drinks", 57.5f, 59f, true);
            Prop(m, "water_cooler", 63.5f, 59f, true);
            Prop(m, "waiting_chairs", 60.5f, 55f, true);
            Prop(m, "plant_tall", 57.5f, 55f, true);
            Hint(m, "Lounge", new Vector2(61f, 58f), "STAFF LOUNGE\n- CATCH YOUR BREATH -", LabHint.Mode.Proximity, 3.5f, HintWhite, false, 0f, 2.6f);

            // R3 봉인 표본실 ─ 문은 영구 잠김. 복도를 지나가면 안의 표본 2마리가 깨어나 벽에 들러붙는다 (넘어오지 못함).
            Prop(m, "containment_crate", 66f, 80f, true);
            Prop(m, "specimen_tank", 63f, 80f, true);
            Decal(m, 64, 75, Biohazard);
            Decal(m, 66, 74, Slime);
            Hint(m, "VaultSealed", new Vector2(66f, 66.6f), "SPECIMEN VAULT  -  SEALED", LabHint.Mode.Proximity, 3.5f, HintRed, false, 0f, 2.4f);

            // 매복 적은 문 열(2칸) 안쪽에 세로로 배치 → 직선 추적 AI 가 문틀 모서리에 걸리지 않고 바로 튀어나온다.
            GameObject r1 = MobGroup(m, "Mobs_R1_Ambush");
            Mob(m, r1, 51, 75, false);
            Mob(m, r1, 52, 77, false);
            RoomAmbush(m, "R1", new Vector2(52f, 67f), D(m, "Door_R1"), r1);

            GameObject vault = MobGroup(m, "Mobs_R3_Vault");
            Mob(m, vault, 64, 76, false);
            Mob(m, vault, 66, 78, false);
            LabEncounter stir = Encounter(m, "R3_VaultStir", new Vector2(65f, 67f), new Vector2(5f, 5f));
            SetArray(stir, "enemyGroups", new Object[] { vault });
            SetProp(stir, "aggroRadius", 8f);
            SetProp(stir, "delay", 0.6f);
            SetProp(stir, "staggerInterval", 0.4f);

            GameObject roam = MobGroup(m, "Mobs_Z6_Corridor");
            Mob(m, roam, 74, 67);
            Mob(m, roam, 77, 66);
        }

        private static void RoomAmbush(MapCtx m, string name, Vector2 center, LabDoor door, GameObject group)
        {
            LabEncounter e = Encounter(m, name + "_Ambush", center, new Vector2(3f, 5f));
            SetArray(e, "enemyGroups", new Object[] { group });
            SetArray(e, "doorsToOpen", new Object[] { door });
            SetProp(e, "aggroRadius", 16f);
            SetProp(e, "delay", 0.25f);
            SetProp(e, "staggerInterval", 0.3f);
        }

        // Z7 대형 홀 ─ 적 무리(10). 입구 콘솔로 메인 조명 ON → 시야가 밝아진 상태로 전투 (조명은 적에게 영향 없음).
        private static void BuildZ7Hall(MapCtx m)
        {
            Zone hall = m.L.Z("Z7_Hall");
            Transform lights = Child("Z7_Hall", m.lights).transform;
            Transform mainLights = Child("Main_Lights", lights).transform;
            List<Light2D> mains = new List<Light2D>();
            float[] xs = { 76f, 85f, 94f };
            float[] ys = { 78.5f, 89f };
            foreach (float ly in ys)
            {
                foreach (float lx in xs)
                {
                    mains.Add(AddLight(m, mainLights, "Main_" + lx + "_" + ly, new Vector2(lx, ly), new Color(0.92f, 0.97f, 1f), 1.15f, 8.5f, 3f));
                }
            }

            GameObject emergency = Child("Emergency_Lights", lights);
            AddLight(m, emergency.transform, "Emergency_W", new Vector2(72f, 84f), new Color(1f, 0.2f, 0.12f), 0.4f, 4f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.4f, 0.2f);
            AddLight(m, emergency.transform, "Emergency_E", new Vector2(97f, 84f), new Color(1f, 0.2f, 0.12f), 0.4f, 4f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.4f, 0.2f);
            AddLight(m, lights, "Console_Glow", new Vector2(75f, 74.5f), new Color(0.4f, 1f, 0.6f), 0.7f, 2.5f);

            LabLightZone zone = LightZone(m, "Z7_Hall", hall.Center, hall.Size + new Vector2(0f, 1f), 0f, false, mains.ToArray());

            // 엄폐물 4개만 (넓은 통로 유지) + 벽 쪽 서버랙
            Prop(m, "server_rack_wide", 79f, 80f, true, "Cover_SW");
            Prop(m, "server_rack_wide", 91f, 80f, true, "Cover_SE");
            Prop(m, "server_rack_wide", 79f, 87f, true, "Cover_NW");
            Prop(m, "server_rack_wide", 91f, 87f, true, "Cover_NE");
            AnimProp(m, m.props, "server_rack_a", new Vector2(71.5f, 94f), 8f, true);
            AnimProp(m, m.props, "server_rack_b", new Vector2(72.5f, 94f), 8f, true);
            AnimProp(m, m.props, "server_rack_a", new Vector2(97.5f, 94f), 8f, true);
            AnimProp(m, m.props, "server_rack_b", new Vector2(98.5f, 94f), 8f, true);
            Prop(m, "supercomputer", 91.5f, 94f, true);

            GameObject group = MobGroup(m, "Mobs_Z7_Hall");
            int[,] pos = { { 74, 88 }, { 76, 90 }, { 73, 92 }, { 84, 83 }, { 86, 85 }, { 83, 86 }, { 87, 82 }, { 94, 77 }, { 96, 80 }, { 95, 89 } };
            for (int i = 0; i < pos.GetLength(0); i++)
            {
                Mob(m, group, pos[i, 0], pos[i, 1]);
            }

            GameObject sw = Child("LightSwitch_MainPower", m.encounters, new Vector2(75f, 74f));
            AnimProp(m, sw.transform, "control_console", new Vector2(75f, 73.6f), 8f, true);
            CircleCollider2D trig = sw.AddComponent<CircleCollider2D>();
            trig.isTrigger = true;
            trig.radius = 1.8f;
            sw.layer = 2;
            LabHint prompt = Hint(m, "MainPower", new Vector2(75f, 76.3f), "E  MAIN LIGHTS", LabHint.Mode.Manual, 0f, HintYellow, true);
            LabHint after = Hint(m, "LightsOn", new Vector2(85f, 84f), "MAIN LIGHTS ON", LabHint.Mode.Manual, 0f, HintYellow, false, 4f, 4f);
            LabLightSwitch s = sw.AddComponent<LabLightSwitch>();
            SetProp(s, "prompt", prompt);
            SetArray(s, "zones", new Object[] { zone });
            SetArray(s, "disableOnLightsOn", new Object[] { emergency });
            SetProp(s, "afterHint", after);

            Hint(m, "HallDark", new Vector2(81.5f, 77.5f), "TOO DARK...  FIND THE POWER", LabHint.Mode.Proximity, 3f, HintWhite);

            // 홀의 유일한 다음 출구 = 서쪽 벽의 열린 통로 → Sector C (기존 북쪽 골목 연결 통로는 제거)
            AddLight(m, lights, "WestExit_Glow", new Vector2(70.5f, 86.5f), new Color(0.5f, 1f, 0.7f), 0.45f, 3f);
            Hint(m, "ToSectorC", new Vector2(72.5f, 86.5f), "<<<  SECTOR C", LabHint.Mode.Proximity, 4f, HintWhite, false, 0f, 2.6f);
        }

        // ═════════════════════════ 7-b. Sector C (확장 연구동) ═════════════════════════

        // C0 장거리 연구 복도 ─ 50칸 직선 시야. 벽에서 튀어나온 엄폐물(원거리 적 대비), 남/북으로 갈림 방.
        private static void BuildC0ResearchCorridor(MapCtx m)
        {
            Transform lights = Child("C0_ResearchCorridor", m.lights).transform;
            Color tube = new Color(0.8f, 0.9f, 1f);
            float[] tubes = { 24f, 36f, 48f, 60f };
            for (int i = 0; i < tubes.Length; i++)
            {
                AddLight(m, lights, "Tube_" + i, new Vector2(tubes[i], 86.5f), tube, 0.5f, 4.5f, 0.5f, LabFlickerLight.Pattern.BrokenFlicker, 0.4f + 0.2f * i, 0.25f);
            }

            // 벽 돌출 엄폐물 (남/북 벽에 번갈아 붙임 → 가운데 3칸은 항상 비어 있음). 문 앞 칸은 비움.
            Prop(m, "server_rack_wide", 24f, 84f, true, "Pillar_S1");
            Prop(m, "containment_crate", 36f, 84f, true, "Pillar_S2");
            Prop(m, "server_rack_wide", 48f, 84f, true, "Pillar_S3");
            Prop(m, "containment_crate", 58f, 84f, true, "Pillar_S4");
            Prop(m, "containment_crate", 29f, 87f, true, "Pillar_N1");
            Prop(m, "server_rack_wide", 42f, 87f, true, "Pillar_N2");
            Prop(m, "containment_crate", 53f, 87f, true, "Pillar_N3");
            Prop(m, "server_rack_wide", 63f, 87f, true, "Pillar_N4");
            Prop(m, "fire_suppression", 66.5f, 84f, true);

            for (int x = 21; x <= 68; x += 8)
            {
                Decal(m, x, 86, HazardH);
            }

            Decal(m, 45, 85, Slime);
            Decal(m, 31, 87, Blood);

            Hint(m, "SectorC", new Vector2(64f, 86.5f), "SECTOR C  -  CONTAINMENT RESEARCH", LabHint.Mode.Proximity, 5f, HintWhite, false, 0f, 2.6f);
            Hint(m, "ChemSign", new Vector2(28.9f, 85.1f), "CHEMISTRY  v", LabHint.Mode.Proximity, 3f, HintWhite, false, 0f, 2.2f);
            Hint(m, "StorageSign", new Vector2(41.9f, 85.1f), "STORAGE  -  POWER OFFLINE", LabHint.Mode.Proximity, 3f, HintRed, false, 0f, 2.2f);
            Hint(m, "ObsSign", new Vector2(34f, 87.9f), "OBSERVATION  ^", LabHint.Mode.Proximity, 3f, HintWhite, false, 0f, 2.2f);
            Hint(m, "BioSign", new Vector2(21.5f, 86.5f), "<  BIOLOGY", LabHint.Mode.Proximity, 3f, HintWhite, false, 0f, 2.2f);

            // 복도 배회 2 (홀에서 넘어오면 활성화, 기본에 가까운 감지 반경)
            GameObject roam = MobGroup(m, "Mobs_C0_Roam");
            Mob(m, roam, 33, 86, false);
            Mob(m, roam, 51, 85, false);
            // 원거리 적 첫 등장: 긴 직선 복도 + 벽 돌출 엄폐물 → 착탄 예고(초록 원)를 읽고 피하는 법을 배운다.
            Spitter(m, roam, 39, 86, false);
            Hint(m, "SpitterIntro", new Vector2(56f, 85.2f), "ACID SPITTER AHEAD  -  MOVE OFF THE GREEN RINGS", LabHint.Mode.Proximity, 4.5f, HintRed, false, 0f, 2.2f);
            LabEncounter e = Encounter(m, "C0_Roam", new Vector2(68f, 86.5f), new Vector2(2f, 5f));
            SetArray(e, "enemyGroups", new Object[] { roam });
            SetProp(e, "aggroRadius", 6f);
            SetProp(e, "delay", 0f);
            SetProp(e, "staggerInterval", 0f);

            // 원거리 적 대비 스폰 마커 (지금은 비어 있음)
            Transform ranged = Child("RangedFuture", m.markers).transform;
            Marker(m, ranged, "Spawn_Ranged_Future_C0_West", 21, 86);
            Marker(m, ranged, "Spawn_Ranged_Future_C0_Mid", 46, 88);
            Marker(m, ranged, "Spawn_Ranged_Future_C4_NW", 23, 112);
            Marker(m, ranged, "Spawn_Ranged_Future_C4_NE", 48, 112);
            Marker(m, ranged, "Spawn_Ranged_Future_Hall_NE", 98, 93);
            Marker(m, ranged, "Spawn_Ranged_Future_Alley_E", 92, 106);
        }

        // C1 화학실 (선택) ─ 어두운 방 안에 적 4. 맨 안쪽(남쪽) 전력 패널 E → 조명 ON + 옆 저장실(C2) 잠금 해제.
        //   위험을 감수하고 방을 가로지르면 보급(저장실)을 얻는 짧은 우회로.
        private static void BuildC1Chemistry(MapCtx m)
        {
            Zone chem = m.L.Z("C1_Chemistry");
            Transform lights = Child("C1_Chemistry", m.lights).transform;
            Transform mainRoot = Child("Main_Lights", lights).transform;
            Color pale = new Color(0.85f, 1f, 0.9f);
            List<Light2D> mains = new List<Light2D>();
            mains.Add(AddLight(m, mainRoot, "Main_W", new Vector2(25.5f, 76f), pale, 1.05f, 6.5f, 2.5f));
            mains.Add(AddLight(m, mainRoot, "Main_E", new Vector2(32.5f, 76f), pale, 1.05f, 6.5f, 2.5f));
            mains.Add(AddLight(m, mainRoot, "Storage_Lamp", new Vector2(42f, 78f), new Color(1f, 0.9f, 0.7f), 0.9f, 4f, 1f));
            GameObject toxic = Child("Toxic_Glow", lights);
            AddLight(m, toxic.transform, "Spill", new Vector2(33.5f, 72.5f), new Color(0.5f, 1f, 0.3f), 0.55f, 3f, 0.3f, LabFlickerLight.Pattern.SoftBreath, 0.7f, 0.4f);
            AddLight(m, lights, "Panel_Glow", new Vector2(29f, 72f), new Color(0.4f, 1f, 0.6f), 0.6f, 2.2f);

            Zone storage = m.L.Z("C2_Storage");
            Vector2 zoneCenter = (chem.Center + storage.Center) * 0.5f;
            LabLightZone zone = LightZone(m, "C1_Chemistry", zoneCenter, new Vector2(24f, 11f), 0f, false, mains.ToArray());

            Prop(m, "lab_bench", 24.5f, 80f, true);
            Prop(m, "lab_bench", 33.5f, 80f, true);
            Prop(m, "gas_cylinders", 23f, 71f, true);
            Prop(m, "toxic_barrel_leak", 34f, 71f, true);
            Prop(m, "lab_bench", 25.5f, 75f, true, "Bench_Island");
            WallDecor(m, "periodic_table", 32.5f, 81f);
            Decal(m, 32, 73, Slime);
            Decal(m, 33, 74, Slime);
            Decal(m, 27, 72, Crack);
            Decal(m, 30, 77, Blood);

            GameObject group = MobGroup(m, "Mobs_C1_Chemistry");
            Mob(m, group, 23, 77, false);
            Mob(m, group, 31, 74, false);
            Mob(m, group, 34, 77, false);
            Spitter(m, group, 27, 73, false); // 화학자 출신 스피터가 전력 패널을 지킨다
            LabEncounter e = Encounter(m, "C1_Chemistry", new Vector2(29f, 79.5f), new Vector2(4f, 2f));
            SetArray(e, "enemyGroups", new Object[] { group });
            SetProp(e, "aggroRadius", 6f);
            SetProp(e, "delay", 0.2f);
            SetProp(e, "staggerInterval", 0.25f);
            Hint(m, "ChemDark", new Vector2(29f, 78.6f), "POWER PANEL  -  BACK OF THE LAB", LabHint.Mode.Proximity, 2.5f, HintWhite, false, 0f, 2.2f);

            // 전력 패널
            GameObject panel = Child("PowerPanel_Chemistry", m.encounters, new Vector2(29f, 71.5f));
            AnimProp(m, panel.transform, "control_console", new Vector2(29f, 71.1f), 8f, true);
            CircleCollider2D trig = panel.AddComponent<CircleCollider2D>();
            trig.isTrigger = true;
            trig.radius = 1.8f;
            panel.layer = 2;
            LabHint prompt = Hint(m, "ChemPower", new Vector2(29f, 73.8f), "E  RESTORE POWER", LabHint.Mode.Manual, 0f, HintYellow, true);
            LabHint after = Hint(m, "ChemPowered", new Vector2(29f, 76.5f), "POWER RESTORED  -  STORAGE UNLOCKED", LabHint.Mode.Manual, 0f, HintYellow, false, 4f, 2.6f);
            LabPowerConsole console = panel.AddComponent<LabPowerConsole>();
            SetProp(console, "prompt", prompt);
            SetArray(console, "zones", new Object[] { zone });
            SetArray(console, "doorsToUnlock", new Object[] { D(m, "Door_Storage") });
            SetArray(console, "disableOnPower", new Object[] { toxic });
            SetProp(console, "afterHint", after);

            // C2 저장실 ─ 보급 스폰 마커 (픽업 시스템이 생기면 여기에 배치)
            Prop(m, "containment_crate", 40f, 75f, true);
            Prop(m, "filing_cabinet", 44.5f, 75f, true);
            Prop(m, "geiger_counter", 43.5f, 78f, false, "Equipment_Geiger");
            Prop(m, "cable_coil", 39.5f, 78f, false, "Equipment_Cable");
            Transform supply = Child("C2_Storage_Supplies", m.markers).transform;
            Marker(m, supply, "Spawn_Ammo_1", 41, 76);
            Marker(m, supply, "Spawn_Ammo_2", 43, 76);
            Marker(m, supply, "Spawn_Battery_1", 40, 79);
            Marker(m, supply, "Spawn_ResearchNote_1", 44, 79);
            Hint(m, "Storage", new Vector2(42f, 77.6f), "SUPPLY STORAGE", LabHint.Mode.Proximity, 2.5f, HintYellow, false, 0f, 2.2f);
        }

        // C8 생물실 (선택, 탐색) ─ 표본 수조가 늘어선 조용한 방. 배회 2. 변이체의 정체(연구원 출신)를 암시.
        private static void BuildC8Biology(MapCtx m)
        {
            Transform lights = Child("C8_Biology", m.lights).transform;
            Color green = new Color(0.45f, 1f, 0.55f);
            AddLight(m, lights, "Tank_Glow_W", new Vector2(8f, 91.5f), green, 0.7f, 4f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.5f, 0.5f);
            AddLight(m, lights, "Tank_Glow_M", new Vector2(12f, 91.5f), green, 0.6f, 3.5f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.7f, 0.5f);
            AddLight(m, lights, "Tank_Glow_E", new Vector2(16f, 91.5f), green, 0.7f, 4f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.6f, 0.5f);
            AddLight(m, lights, "Dim_Teal", new Vector2(12f, 82f), new Color(0.5f, 0.85f, 1f), 0.4f, 5f, 0.5f, LabFlickerLight.Pattern.BrokenFlicker, 0.3f, 0.4f);

            Prop(m, "specimen_tank", 8f, 91f, true);
            Prop(m, "specimen_tank", 12f, 91f, true);
            Prop(m, "specimen_tank", 16f, 91f, true);
            AnimProp(m, m.props, "slime_tank", new Vector2(7f, 76f), 8f, true);
            AnimProp(m, m.props, "slime_tank", new Vector2(17f, 76f), 8f, true);
            Prop(m, "quarantine_bed", 12f, 76f, true);
            Prop(m, "cryo_pod_open", 6.5f, 84f, true);
            Decal(m, 10, 85, Slime);
            Decal(m, 13, 80, Slime);
            Decal(m, 9, 88, Biohazard);
            Decal(m, 15, 83, Blood);

            Hint(m, "BioLog", new Vector2(12f, 86.5f), "SUBJECT M-2 :  ORIGIN  -  LAB STAFF\n\"THEY WERE US.\"", LabHint.Mode.Proximity, 3.5f, HintRed, false, 0f, 2.4f);

            GameObject group = MobGroup(m, "Mobs_C8_Biology");
            Mob(m, group, 9, 81, false);
            Mob(m, group, 15, 89, false);
            LabEncounter e = Encounter(m, "C8_Biology", new Vector2(20f, 86.5f), new Vector2(2f, 5f));
            SetArray(e, "enemyGroups", new Object[] { group });
            SetProp(e, "aggroRadius", 6f);
            SetProp(e, "delay", 0f);
            SetProp(e, "staggerInterval", 0f);

            Marker(m, Child("C8_Biology_Supplies", m.markers).transform, "Spawn_ResearchNote_2", 12, 84);
        }

        // C3 관찰 복도 ─ 유리(관찰창) 너머 격리 칸 3곳의 표본 5마리가 깨어나 창에 들러붙는다. 공격할 수 없다.
        //   (실제 투명 유리 대신 벽면 + observation_window 로 표현. 적 스프라이트가 벽 위로 보인다.)
        private static void BuildC3Observation(MapCtx m)
        {
            Transform lights = Child("C3_Observation", m.lights).transform;
            AddLight(m, lights, "Gallery_Blue_W", new Vector2(28f, 93f), new Color(0.5f, 0.65f, 1f), 0.45f, 4.5f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.3f, 0.7f);
            AddLight(m, lights, "Gallery_Blue_E", new Vector2(40f, 93f), new Color(0.5f, 0.65f, 1f), 0.45f, 4.5f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.4f, 0.7f);
            Color cell = new Color(0.55f, 1f, 0.45f);
            AddLight(m, lights, "Cell_A_Glow", new Vector2(25f, 99.5f), cell, 0.8f, 3f, 0.4f, LabFlickerLight.Pattern.SoftBreath, 0.6f, 0.4f);
            AddLight(m, lights, "Cell_B_Glow", new Vector2(31f, 99.5f), cell, 0.8f, 3f, 0.4f, LabFlickerLight.Pattern.SoftBreath, 0.8f, 0.4f);
            AddLight(m, lights, "Cell_C_Glow", new Vector2(37f, 99.5f), cell, 0.8f, 3f, 0.4f, LabFlickerLight.Pattern.SoftBreath, 0.5f, 0.4f);
            AddLight(m, lights, "Vestibule", new Vector2(44f, 99.5f), new Color(1f, 0.85f, 0.5f), 0.5f, 2.5f);

            WallDecor(m, "observation_window", 25f, 95f);
            WallDecor(m, "observation_window", 31f, 95f);
            WallDecor(m, "observation_window", 37f, 95f);
            Decal(m, 27, 93, Crack);
            Decal(m, 38, 92, Crack);

            Hint(m, "Observation", new Vector2(34.5f, 92.7f), "SPECIMEN OBSERVATION", LabHint.Mode.Proximity, 3f, HintWhite, false, 0f, 2.4f);
            Hint(m, "Glass", new Vector2(25f, 92.6f), "DO NOT TAP THE GLASS", LabHint.Mode.Proximity, 2.5f, HintRed, false, 0f, 2f);
            Hint(m, "ContainmentLab", new Vector2(43.5f, 99.4f), "CONTAINMENT LAB  ^", LabHint.Mode.Proximity, 2.5f, HintWhite, false, 0f, 2f);

            // 격리 칸 표본 5마리 (갤러리 진입 시 깨어남, 넓은 감지 반경 → 창으로 몰려옴). 칸 문은 잠겨 있다.
            GameObject cells = MobGroup(m, "Mobs_C3_Specimens");
            Mob(m, cells, 24, 99, false);
            Mob(m, cells, 25, 98, false);
            Mob(m, cells, 30, 99, false);
            Mob(m, cells, 31, 98, false);
            Mob(m, cells, 36, 99, false);
            // 감지 반경 16: 관찰 복도에서는 창으로 몰려오고, 봉쇄 때는 격리실 어디에 있어도 칸에서 바로 튀어나온다.
            LabEncounter e = Encounter(m, "C3_SpecimensWake", new Vector2(34f, 92.5f), new Vector2(4f, 2f));
            SetArray(e, "enemyGroups", new Object[] { cells });
            SetProp(e, "aggroRadius", 16f);
            SetProp(e, "delay", 0.5f);
            SetProp(e, "staggerInterval", 0.35f);
        }

        // C4 격리실 봉쇄 ─ 방 가운데에 서면 입구가 잠기고 격리 칸 문이 열린다(아까 본 표본들). 20초 후 출구/입구 해제.
        private static void BuildC4Lockdown(MapCtx m)
        {
            Transform lights = Child("C4_Containment", m.lights).transform;
            AddLight(m, lights, "Room_Dim", new Vector2(35.5f, 109f), new Color(0.85f, 0.9f, 1f), 0.55f, 9f, 2f, LabFlickerLight.Pattern.BrokenFlicker, 0.3f, 0.5f);
            AddLight(m, lights, "Exit_Glow", new Vector2(47f, 113.5f), new Color(0.5f, 1f, 0.7f), 0.5f, 2.5f);

            GameObject alarms = Child("Lockdown_Alarms", lights);
            Color red = new Color(1f, 0.15f, 0.1f);
            AddLight(m, alarms.transform, "Alarm_W", new Vector2(25f, 110f), red, 1.1f, 7f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1.3f, 0.05f);
            AddLight(m, alarms.transform, "Alarm_E", new Vector2(46f, 110f), red, 1.1f, 7f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1.3f, 0.05f);
            AddLight(m, alarms.transform, "Alarm_S", new Vector2(35.5f, 105f), red, 0.9f, 6f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1.3f, 0.05f);
            AnimProp(m, alarms.transform, "warning_beacon", new Vector2(28.5f, 115.5f), 14f, false, "Default", -88);
            AnimProp(m, alarms.transform, "warning_beacon", new Vector2(41.5f, 115.5f), 14f, false, "Default", -88);
            alarms.SetActive(false);

            // 벽 쪽 장비 + 의도적인 엄폐물 2개 (넓은 방이라 숨을 곳)
            Prop(m, "quarantine_bed", 25f, 112f, true);
            Prop(m, "quarantine_bed", 31f, 112f, true);
            Prop(m, "specimen_tank", 38f, 111f, true);
            Prop(m, "cryo_pod_open", 42.5f, 112f, true);
            Prop(m, "containment_crate", 29f, 107f, true, "Cover_W");
            Prop(m, "containment_crate", 42f, 108f, true, "Cover_E");
            for (int x = 23; x <= 37; x += 6)
            {
                Decal(m, x, 104, HazardH);
            }

            Decal(m, 25, 105, Slime);
            Decal(m, 31, 106, Blood);
            Decal(m, 36, 105, Slime);
            Decal(m, 35, 109, Biohazard);

            LabHint lockdown = Hint(m, "Lockdown", new Vector2(35.5f, 110.8f), "CONTAINMENT BREACH  -  LOCKDOWN\nHOLD OUT 20s", LabHint.Mode.Manual, 0f, HintRed, true, 7f, 3f);
            Hint(m, "LockdownExit", new Vector2(46.5f, 111.8f), "EXIT  ^", LabHint.Mode.Proximity, 2.5f, HintWhite, false, 0f, 2.2f);

            // 입구(남동쪽)에서 2칸만 들어와도 걸리도록 방 대부분을 덮는다 (출구로 바로 가는 길도 포함).
            // 봉쇄 중 양쪽 구석 스피터 2 → 표본들이 몰려오는 동안 바닥을 막아 계속 움직이게 만든다.
            GameObject spitters = MobGroup(m, "Mobs_C4_Spitters");
            Spitter(m, spitters, 23, 112, false);
            Spitter(m, spitters, 48, 111, false);
            LabEncounter e = Encounter(m, "C4_Lockdown", new Vector2(35f, 109.5f), new Vector2(26f, 6f));
            SetProp(e, "delay", 0.3f);
            SetArray(e, "enemyGroups", new Object[] { spitters });
            SetProp(e, "staggerInterval", 1.2f);
            SetArray(e, "doorsToClose", new Object[] { D(m, "Door_LockdownEntry") });
            SetArray(e, "doorsToOpen", new Object[] { D(m, "Door_Cell_A"), D(m, "Door_Cell_B"), D(m, "Door_Cell_C") });
            SetArray(e, "doorsToUnlock", new Object[] { D(m, "Door_LockdownExit"), D(m, "Door_LockdownEntry") });
            SetProp(e, "unlockDelay", 20f);
            SetArray(e, "activateObjects", new Object[] { alarms });
            SetArray(e, "hints", new Object[] { lockdown });
        }

        // C5 휴게실 ─ 봉쇄 직후 숨 돌리는 곳. 적 없음, 따뜻한 조명.
        private static void BuildC5BreakRoom(MapCtx m)
        {
            Transform lights = Child("C5_BreakRoom", m.lights).transform;
            AddLight(m, lights, "Warm", new Vector2(47.5f, 120.5f), new Color(1f, 0.82f, 0.55f), 0.95f, 6.5f, 2f, LabFlickerLight.Pattern.SoftBreath, 0.25f, 0.85f);
            Prop(m, "vending_drinks", 41.5f, 123f, true);
            Prop(m, "water_cooler", 43.5f, 123f, true);
            Prop(m, "waiting_chairs", 50.5f, 123f, true);
            Prop(m, "plant_tall", 40.5f, 117f, true);
            Prop(m, "kiosk", 53.5f, 123f, true);
            WallDecor(m, "corkboard", 46.5f, 124.5f);
            Hint(m, "BreakRoom", new Vector2(47.5f, 120.5f), "BREAK ROOM\n- SAFE -", LabHint.Mode.Proximity, 3.5f, HintWhite, false, 0f, 2.6f);
            Marker(m, Child("C5_BreakRoom_Supplies", m.markers).transform, "Spawn_Battery_2", 52, 118);
        }

        // C6 비상 계단 ─ 붉은 비상등만 켜진 좁은 정비 통로 (분위기 전환, 적 없음) → 골목 서쪽 끝으로 내려간다.
        private static void BuildC6Stairwell(MapCtx m)
        {
            Transform lights = Child("C6_Stairwell", m.lights).transform;
            Color red = new Color(1f, 0.2f, 0.12f);
            AddLight(m, lights, "Emergency_Top", new Vector2(57.5f, 121.5f), red, 0.7f, 4f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.5f, 0.15f);
            AddLight(m, lights, "Emergency_Bottom", new Vector2(57.5f, 113.5f), red, 0.7f, 4f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 0.5f, 0.15f);
            AddLight(m, lights, "Broken_Tube", new Vector2(58f, 117.5f), new Color(0.8f, 0.9f, 1f), 0.6f, 2.5f, 0.3f, LabFlickerLight.Pattern.BrokenFlicker, 1.5f, 0f);
            Decal(m, 57, 120, Slime);
            Decal(m, 58, 115, Blood);
            Decal(m, 57, 112, HazardH);
            Decal(m, 58, 112, HazardH);
            Hint(m, "Maintenance", new Vector2(57.9f, 118.5f), "MAINTENANCE\nREACTOR ALLEY  v", LabHint.Mode.Proximity, 3f, HintWhite, false, 0f, 2f);
        }

        // C7 보안실 ─ 협공 골목 직후, 디펜스 직전 휴식. 적 없음, 모니터 조명.
        private static void BuildC7Security(MapCtx m)
        {
            Transform lights = Child("C7_Security", m.lights).transform;
            AddLight(m, lights, "Ceiling", new Vector2(73.5f, 114f), new Color(0.85f, 0.92f, 1f), 0.8f, 6.5f, 2f, LabFlickerLight.Pattern.SoftBreath, 0.2f, 0.9f);
            AddLight(m, lights, "Monitors_W", new Vector2(68f, 117.5f), new Color(0.4f, 0.7f, 1f), 0.6f, 3f);
            AddLight(m, lights, "Monitors_E", new Vector2(78.5f, 117.5f), new Color(0.4f, 0.7f, 1f), 0.6f, 3f);
            Prop(m, "desk_computer", 68f, 117f, true);
            Prop(m, "supercomputer", 78.5f, 117f, true);
            Prop(m, "filing_cabinet", 66.5f, 112f, true);
            AnimProp(m, m.props, "server_rack_a", new Vector2(79.5f, 111f), 8f, true);
            AnimProp(m, m.props, "server_rack_b", new Vector2(80.5f, 111f), 8f, true);
            WallDecor(m, "whiteboard", 69.5f, 118f);
            Hint(m, "Security", new Vector2(73.5f, 114.5f), "SECURITY OFFICE  -  SAFE\nREACTOR CONTROL AHEAD  ^", LabHint.Mode.Proximity, 3.5f, HintWhite, false, 0f, 2.4f);
            Marker(m, Child("C7_Security_Supplies", m.markers).transform, "Spawn_Ammo_3", 75, 112);
        }

        // Z8 좁은 골목 ─ 서쪽 끝 문(비상 계단)으로 들어와 동쪽으로 진행. 가운데 넓은 칸(Z8_Center)에 들어서면
        //   뒤(서쪽) 문이 닫혀 잠기고, 지나온 서쪽과 앞쪽 동쪽 끝에서 동시에 몰려온다. 10초 버티면 보안실 문 해제.
        private static void BuildZ8Alley(MapCtx m)
        {
            Transform lights = Child("Z8_Alley", m.lights).transform;
            Color red = new Color(1f, 0.15f, 0.1f);
            AddLight(m, lights, "Strobe_W", new Vector2(62f, 106.5f), red, 0.8f, 4.5f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 1.6f, 0.05f);
            AddLight(m, lights, "Strobe_Mid", new Vector2(74f, 106.5f), red, 0.8f, 4.5f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 1.6f, 0.05f);
            AddLight(m, lights, "Strobe_E", new Vector2(86f, 106.5f), red, 0.8f, 4.5f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 1.6f, 0.05f);
            AddLight(m, lights, "Center_Tube", new Vector2(74f, 103.2f), new Color(0.8f, 0.9f, 1f), 0.6f, 3.5f, 0.3f, LabFlickerLight.Pattern.BrokenFlicker, 0.7f, 0.2f);

            for (int x = 57; x <= 91; x += 6)
            {
                Decal(m, x, 106, HazardH);
            }

            Decal(m, 71, 102, Crack);
            Decal(m, 76, 103, Blood);

            Transform spawnRoot = Child("Z8_SpawnPoints", m.markers).transform;
            Marker(m, spawnRoot, "SpawnPoint_West_A", 60, 106);
            Marker(m, spawnRoot, "SpawnPoint_West_B", 61, 105);
            Marker(m, spawnRoot, "SpawnPoint_East_A", 91, 106);
            Marker(m, spawnRoot, "SpawnPoint_East_B", 90, 107);

            // 뒤쪽(서쪽): 플레이어가 지나온 자리에서 나타난다 (발동 전에는 꺼져 있음)
            GameObject west = MobGroup(m, "Mobs_Z8_West");
            Mob(m, west, 60, 106, false);
            Mob(m, west, 61, 105, false);
            Mob(m, west, 61, 107, false);
            Mob(m, west, 63, 106, false);
            // 앞쪽(동쪽)
            GameObject east = MobGroup(m, "Mobs_Z8_East");
            Mob(m, east, 91, 106, false);
            Mob(m, east, 90, 105, false);
            Mob(m, east, 90, 107, false);
            Mob(m, east, 88, 106, false);
            Spitter(m, east, 92, 106, false); // 좁은 골목 끝에서 침 → 폭 3칸 통로가 산성으로 막힌다

            LabHint warn = Hint(m, "BothSides", new Vector2(74f, 102.6f), "THEY'RE COMING FROM BOTH SIDES!", LabHint.Mode.Manual, 0f, HintRed, true, 5f);
            Hint(m, "ReactorAccess", new Vector2(73.9f, 105.2f), "REACTOR ACCESS", LabHint.Mode.Proximity, 4f, HintWhite, false, 0f, 2.6f);

            LabEncounter e = Encounter(m, "Z8_Alley", new Vector2(74f, 104.5f), new Vector2(8f, 6f));
            SetArray(e, "enemyGroups", new Object[] { west, east });
            SetProp(e, "aggroRadius", 40f);
            SetProp(e, "delay", 0.3f);
            SetProp(e, "staggerInterval", 0.3f);
            SetArray(e, "doorsToClose", new Object[] { D(m, "Door_AlleyWest") });
            SetArray(e, "doorsToUnlock", new Object[] { D(m, "Door_AlleyToDefense") });
            SetProp(e, "unlockDelay", 10f);
            SetArray(e, "hints", new Object[] { warn });
        }

        // Z9 디펜스 ─ 콘솔 E → 보스 셔터 45초에 걸쳐 열림, 사방 WavePoint 에서 웨이브. (보안실 삽입으로 D9 만큼 북쪽 이동)
        private static void BuildZ9Defense(MapCtx m)
        {
            const int d = D9;
            Transform lights = Child("Z9_Defense", m.lights).transform;
            AddLight(m, lights, "Ambient_Center", new Vector2(73.5f, 120f + d), new Color(0.5f, 0.6f, 1f), 0.35f, 8f, 1f, LabFlickerLight.Pattern.SoftBreath, 0.3f, 0.6f);
            AddLight(m, lights, "Gate_Glow", new Vector2(74f, 130f + d), new Color(1f, 0.55f, 0.2f), 0.6f, 4f);

            Transform alarmRoot = Child("Alarms", lights).transform;
            Color orange = new Color(1f, 0.35f, 0.1f);
            List<Light2D> alarms = new List<Light2D>();
            Vector2[] ap = { new Vector2(64f, 113f + d), new Vector2(84f, 113f + d), new Vector2(64f, 128f + d), new Vector2(84f, 128f + d) };
            foreach (Vector2 p in ap)
            {
                Light2D l = AddLight(m, alarmRoot, "Alarm", p, orange, 1.1f, 7f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1f, 0.1f);
                l.enabled = false;
                alarms.Add(l);
            }

            AnimProp(m, m.props, "warning_beacon", new Vector2(70.5f, 132.5f + d), 14f, false, "Default", -88);
            AnimProp(m, m.props, "warning_beacon", new Vector2(77.5f, 132.5f + d), 14f, false, "Default", -88);
            AnimProp(m, m.props, "generator", new Vector2(63f, 120f + d), 8f, true);
            AnimProp(m, m.props, "tesla_coil", new Vector2(85f, 119f + d), 10f, true);
            AnimProp(m, m.props, "capacitor_bank", new Vector2(68f, 130f + d), 8f, true);
            AnimProp(m, m.props, "capacitor_bank", new Vector2(80f, 130f + d), 8f, true);

            for (int x = 72; x <= 75; x++)
            {
                Decal(m, x, 129 + d, HazardH);
            }

            // 웨이브 포인트 (사방): 바닥 배수구로 표시 → "환풍구에서 기어 나온다"
            Transform wpRoot = Child("Z9_WavePoints", m.markers).transform;
            int[,] wp = { { 63, 115 }, { 63, 126 }, { 84, 115 }, { 84, 125 }, { 65, 129 }, { 82, 129 }, { 64, 112 }, { 83, 112 } };
            string[] wpNames = { "WavePoint_W1", "WavePoint_W2", "WavePoint_E1", "WavePoint_E2", "WavePoint_N1", "WavePoint_N2", "WavePoint_S1", "WavePoint_S2" };
            List<Object> points = new List<Object>();
            for (int i = 0; i < wp.GetLength(0); i++)
            {
                points.Add(Marker(m, wpRoot, wpNames[i], wp[i, 0], wp[i, 1] + d));
                Decal(m, wp[i, 0], wp[i, 1] + d, Drain);
            }

            for (int x = 70; x <= 77; x++)
            {
                for (int y = 116 + d; y <= 123 + d; y++)
                {
                    m.floor.SetTile(new Vector3Int(x, y, 0), GetTile(T(FloorSprite("grate", x, y))));
                }
            }

            GameObject waveGroup = MobGroup(m, "Mobs_Z9_Waves");

            GameObject fx = Child("FX_SpawnPuff_Template", m.systems);
            SpriteRenderer fxr = AddSprite(fx, Frames("anim_dust_puff")[0], "Environment", 5);
            fxr.transform.localScale = new Vector3(2f, 2f, 1f);
            fx.AddComponent<LabSpriteLoop>().Setup(Frames("anim_dust_puff"), 16f, true);
            fx.SetActive(false);

            GameObject console = Child("DefenseConsole", m.encounters, new Vector2(74f, 113f + d));
            AnimProp(m, console.transform, "control_console", new Vector2(74f, 112.6f + d), 8f, true);
            CircleCollider2D trig = console.AddComponent<CircleCollider2D>();
            trig.isTrigger = true;
            trig.radius = 1.8f;
            console.layer = 2;
            AddLight(m, console.transform, "Console_Glow", new Vector2(74f, 113.8f + d), new Color(0.4f, 1f, 0.6f), 0.7f, 2.5f);

            LabHint prompt = Hint(m, "Console", new Vector2(74f, 115.3f + d), "E  OPEN REACTOR GATE", LabHint.Mode.Manual, 0f, HintYellow, true);
            LabHint status = Hint(m, "DefenseStatus", new Vector2(74f, 122.5f + d), "GATE OPENING", LabHint.Mode.Manual, 0f, HintRed, true, 0f, 3.6f);
            LabHint done = Hint(m, "GateOpen", new Vector2(74f, 127f + d), "GATE OPEN  -  GO NORTH", LabHint.Mode.Manual, 0f, HintYellow, false, 6f, 3.6f);
            Hint(m, "DefenseIntro", new Vector2(74f, 117.5f + d), "REACTOR GATE CONTROL", LabHint.Mode.Proximity, 4f, HintWhite, false, 0f, 2.6f);

            LabDefenseEvent ev = console.AddComponent<LabDefenseEvent>();
            SetProp(ev, "prompt", prompt);
            SetArray(ev, "gates", new Object[] { D(m, "Gate_Boss_L"), D(m, "Gate_Boss_R") });
            SetProp(ev, "gateOpenDuration", 45f);
            SetArray(ev, "lockBehind", new Object[] { D(m, "Door_SecurityToDefense") });
            SetArray(ev, "unlockOnComplete", new Object[] { D(m, "Door_SecurityToDefense"), D(m, "Door_BossRoom") });
            SetProp(ev, "enemyPrefab", m.labMob);
            SetProp(ev, "rangedPrefab", m.spitter);
            SetProp(ev, "waveGroup", waveGroup.transform);
            SetArray(ev, "wavePoints", points.ToArray());
            SetProp(ev, "maxAlive", 10);
            SetProp(ev, "aggroRadius", 30f);
            SetProp(ev, "spawnEffectPrefab", fx);
            SetArray(ev, "alarmLights", alarms.ToArray());
            SetProp(ev, "statusHint", status);
            SetProp(ev, "completeHint", done);

            // 웨이브 구성 (시간, 마리 수, 포인트) : W=0,1  E=2,3  N=4,5  S=6,7
            float[] times = { 1f, 7f, 13f, 20f, 27f, 34f, 40f };
            int[] counts = { 3, 3, 4, 4, 4, 4, 3 };
            int[] ranged = { 0, 0, 0, 1, 0, 2, 0 };
            int[][] idx =
            {
                new[] { 0, 2, 4 },
                new[] { 6, 7, 5 },
                new[] { 1, 3, 4, 5 },
                new int[0],
                new[] { 0, 1, 2, 3 },
                new int[0],
                new[] { 4, 5, 6 },
            };
            SerializedObject so = new SerializedObject(ev);
            SerializedProperty waves = so.FindProperty("waves");
            waves.arraySize = times.Length;
            for (int i = 0; i < times.Length; i++)
            {
                SerializedProperty w = waves.GetArrayElementAtIndex(i);
                w.FindPropertyRelative("startTime").floatValue = times[i];
                w.FindPropertyRelative("count").intValue = counts[i];
                w.FindPropertyRelative("rangedCount").intValue = ranged[i];
                SerializedProperty pi = w.FindPropertyRelative("pointIndices");
                pi.arraySize = idx[i].Length;
                for (int k = 0; k < idx[i].Length; k++)
                {
                    pi.GetArrayElementAtIndex(k).intValue = idx[i][k];
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // Z10 보스방 전실 ─ 맵 끝. 보스방 문은 잠겨 있음(보스맵 미구현).
        private static void BuildZ10BossAnte(MapCtx m)
        {
            const int d = D9;
            Transform lights = Child("Z10_BossAnte", m.lights).transform;
            AddLight(m, lights, "Ominous", new Vector2(74f, 140f + d), new Color(0.75f, 0.2f, 0.9f), 0.8f, 6f, 1f, LabFlickerLight.Pattern.SoftBreath, 0.5f, 0.5f);
            AddLight(m, lights, "Beacon_L", new Vector2(71.5f, 141f + d), new Color(1f, 0.15f, 0.1f), 0.7f, 3f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 1f, 0.1f);
            AddLight(m, lights, "Beacon_R", new Vector2(76.5f, 141f + d), new Color(1f, 0.15f, 0.1f), 0.7f, 3f, 0.3f, LabFlickerLight.Pattern.AlarmPulse, 1f, 0.1f);
            AnimProp(m, m.props, "warning_beacon", new Vector2(71.5f, 143.5f + d), 14f, false, "Default", -88);
            AnimProp(m, m.props, "warning_beacon", new Vector2(76.5f, 143.5f + d), 14f, false, "Default", -88);
            Prop(m, "rad_barrel", 68.5f, 141f + d, true);
            Prop(m, "rad_barrel", 79.5f, 141f + d, true);
            Prop(m, "coolant_tank", 68.5f, 134f + d, true);
            Prop(m, "coolant_tank", 79.5f, 134f + d, true);
            for (int x = 72; x <= 75; x++)
            {
                Decal(m, x, 140 + d, HazardH);
            }

            Decal(m, 70, 137 + d, Radiation);
            Decal(m, 77, 137 + d, Radiation);

            // 보스 전실 = 마지막 체크포인트 (보스전에서 죽으면 여기서 다시 시작). 마커 이름은 점검 도구용으로 유지.
            Child("BossRoomEntrance_End", m.markers, new Vector2(74f, 139f + d));
            Hint(m, "BossDoor", new Vector2(74f, 140.2f + d), "QUARANTINE : RESEARCH TEAM M-0\nDO NOT OPEN", LabHint.Mode.Proximity, 4f, HintRed, true, 0f, 2.6f);
            Hint(m, "AnteSafe", new Vector2(74f, 135.6f + d), "LAST SAFE POINT", LabHint.Mode.Proximity, 3f, HintWhite, false, 0f, 2.2f);
        }

        // Z11 보스방 ─ "M-0 : THE FACULTY". 들어오면 문이 잠기고 보스가 깨어난다. 2 페이즈에 경보 + 환풍구 증원.
        private static void BuildZ11BossArena(MapCtx m)
        {
            Zone a = m.L.Z("Z11_BossArena");
            Transform lights = Child("Z11_BossArena", m.lights).transform;
            List<Light2D> ambient = new List<Light2D>();
            ambient.Add(AddLight(m, lights, "Ambient_Center", new Vector2(74.5f, 167f), new Color(0.75f, 0.45f, 0.95f), 0.5f, 15f, 4f, LabFlickerLight.Pattern.SoftBreath, 0.25f, 0.8f));
            ambient.Add(AddLight(m, lights, "Tube_SW", new Vector2(63f, 159f), new Color(0.8f, 0.9f, 1f), 0.55f, 6f, 1f, LabFlickerLight.Pattern.BrokenFlicker, 0.5f, 0.3f));
            ambient.Add(AddLight(m, lights, "Tube_SE", new Vector2(86f, 159f), new Color(0.8f, 0.9f, 1f), 0.55f, 6f, 1f, LabFlickerLight.Pattern.BrokenFlicker, 0.7f, 0.3f));
            ambient.Add(AddLight(m, lights, "Tank_Glow_NW", new Vector2(64f, 176f), new Color(0.45f, 1f, 0.5f), 0.6f, 5f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.6f, 0.5f));
            ambient.Add(AddLight(m, lights, "Tank_Glow_NE", new Vector2(85f, 176f), new Color(0.45f, 1f, 0.5f), 0.6f, 5f, 0.5f, LabFlickerLight.Pattern.SoftBreath, 0.5f, 0.5f));

            List<Light2D> alarms = new List<Light2D>();
            Color red = new Color(1f, 0.15f, 0.1f);
            Vector2[] ap = { new Vector2(61f, 157f), new Vector2(88f, 157f), new Vector2(61f, 177f), new Vector2(88f, 177f) };
            foreach (Vector2 p in ap)
            {
                alarms.Add(AddLight(m, lights, "Alarm", p, red, 1.2f, 9f, 0.5f, LabFlickerLight.Pattern.AlarmPulse, 1.2f, 0.1f));
            }

            GameObject victory = Child("Victory_Lights", lights);
            AddLight(m, victory.transform, "Clean_Light", new Vector2(74.5f, 167f), new Color(0.85f, 1f, 0.9f), 0.9f, 16f, 5f);
            victory.SetActive(false);

            // 북쪽 벽: 깨진 표본 수조들 (여기서 나왔다), 관찰창
            Prop(m, "specimen_tank", 63f, 178f, true);
            Prop(m, "specimen_tank", 67f, 178f, true);
            Prop(m, "specimen_tank", 82f, 178f, true);
            Prop(m, "specimen_tank", 86f, 178f, true);
            AnimProp(m, m.props, "slime_tank", new Vector2(74.5f, 178f), 8f, true);
            WallDecor(m, "observation_window", 70f, 179f);
            WallDecor(m, "observation_window", 79f, 179f);
            Prop(m, "cryo_pod_open", 60.5f, 170f, true);
            Prop(m, "quarantine_bed", 88f, 166f, true);
            Prop(m, "hazard_barrier", 60.5f, 162f, false);
            Prop(m, "hazard_barrier", 88.5f, 161f, false);

            for (int x = 60; x <= 88; x += 4)
            {
                Decal(m, x, 155, HazardH);
            }

            int[,] gore = { { 70, 168 }, { 77, 165 }, { 74, 171 }, { 66, 163 }, { 83, 170 }, { 72, 160 }, { 80, 174 }, { 64, 172 } };
            for (int i = 0; i < gore.GetLength(0); i++)
            {
                Decal(m, gore[i, 0], gore[i, 1], i % 3 == 0 ? Slime : i % 3 == 1 ? Blood : Splat);
            }

            Decal(m, 74, 166, Biohazard);
            Decal(m, 75, 166, Biohazard);
            Decal(m, 68, 166, Crack);
            Decal(m, 81, 162, Crack);
            Hint(m, "ArenaLog", new Vector2(74.5f, 156.6f), "\"WE WERE TOLD IT WOULD MAKE US ONE TEAM.\"", LabHint.Mode.Proximity, 3f, HintRed, false, 0f, 2.2f);

            // 보스
            GameObject boss = (GameObject)PrefabUtility.InstantiatePrefab(m.boss, m.enemies);
            boss.transform.position = new Vector3(74.5f, 168f, 0f);
            LabBoss lb = boss.GetComponent<LabBoss>();
            SetProp(lb, "arenaBounds", new Rect(62f, 156f, 25f, 16f));

            // 등명기 6대 (보스 핵심 기믹: 3대 이상 동시에 비추면 Groggy)
            UnityEngine.Random.InitState(1101);
            LabSearchlightBuilder.Place(m.props, new Vector2(74.5f, 169f));

            // 보스 소환 패턴용 환풍구
            GameObject adds = MobGroup(m, "Mobs_Z11_Adds");
            Transform addRoot = Child("Z11_AddPoints", m.markers).transform;
            Transform v1 = Marker(m, addRoot, "Vent_W", 60, 175);
            Transform v2 = Marker(m, addRoot, "Vent_E", 88, 175);
            Decal(m, 60, 175, Drain);
            Decal(m, 88, 175, Drain);

            GameObject trig = Child("BossArena_Trigger", m.encounters, new Vector2(74.5f, 158.5f));
            TriggerBox(trig, new Vector2(14f, 2f));
            LabBossArena arena = trig.AddComponent<LabBossArena>();
            SetPropAny(arena, "boss", lb);
            SetPropAny(arena, "entryDoor", D(m, "Door_BossRoom"));
            SetPropAny(arena, "addPrefab", m.labMob);
            SetPropAny(arena, "addGroup", adds.transform);
            SetArray(arena, "addPoints", new Object[] { v1, v2 });
            Transform puff = m.systems.Find("FX_SpawnPuff_Template");
            if (puff != null)
            {
                SetPropAny(arena, "spawnEffectPrefab", puff.gameObject);
            }

            SetArray(arena, "alarmLights", alarms.ToArray());
            SetArray(arena, "ambientLights", ambient.ToArray());
            SetArray(arena, "activateOnVictory", new Object[] { victory });
        }

        private static void SetPropAny(Object target, string prop, Object value)
        {
            SetProp(target, prop, (object)value);
        }

        // ── 전투 보조: 체크포인트(휴식 공간) + 보급품 ──
        private static void Checkpoint(MapCtx m, string zoneName, Vector2 respawn)
        {
            Zone z = m.L.Z(zoneName);
            GameObject go = Child("Checkpoint_" + zoneName, m.encounters, z.Center);
            TriggerBox(go, z.Size - new Vector2(1f, 1f));
            GameObject rp = Child("RespawnPoint", go.transform);
            rp.transform.position = new Vector3(respawn.x, respawn.y, 0f);
            LabCheckpoint cp = go.AddComponent<LabCheckpoint>();
            SetPropAny(cp, "respawnPoint", rp.transform);
            string label = zoneName.Substring(zoneName.IndexOf('_') + 1).ToUpperInvariant();
            SetProp(cp, "label", label);
        }

        private static void Pickup(MapCtx m, LabPickup.Kind kind, float x, float y)
        {
            GameObject go = Child("Pickup_" + kind, m.props, new Vector2(x, y));
            LabPickup p = go.AddComponent<LabPickup>();
            SetProp(p, "kind", (int)kind);
            SetProp(p, "amount", kind == LabPickup.Kind.Medkit ? 40f : 50f);
        }

        private static void BuildGameplayExtras(MapCtx m)
        {
            // 휴식 공간 = 체크포인트 (첫 방문 시 체력 회복)
            Checkpoint(m, "R2_Lounge", new Vector2(61f, 57.5f));
            Checkpoint(m, "C5_BreakRoom", new Vector2(47.5f, 119.5f));
            Checkpoint(m, "C7_Security", new Vector2(73.5f, 114f));
            Checkpoint(m, "Z10_BossAnte", new Vector2(74f, 146f));

            // 보급품: 위험한 선택 방(화학실 → 저장실)일수록 보상이 크다
            Pickup(m, LabPickup.Kind.Medkit, 41.5f, 76.5f);
            Pickup(m, LabPickup.Kind.Medkit, 43.5f, 76.5f);
            Pickup(m, LabPickup.Kind.Battery, 40.5f, 79.5f);
            Pickup(m, LabPickup.Kind.Battery, 12.5f, 84.5f);   // 생물실 (탐색 보상)
            Pickup(m, LabPickup.Kind.Medkit, 62.5f, 56.5f);    // 직원 휴게실
            Pickup(m, LabPickup.Kind.Battery, 52.5f, 118.5f);  // 휴게실 (봉쇄 직후)
            Pickup(m, LabPickup.Kind.Medkit, 75.5f, 112.5f);   // 보안실 (디펜스 직전)
            Pickup(m, LabPickup.Kind.Medkit, 71.5f, 147.5f);   // 보스 전실
            Pickup(m, LabPickup.Kind.Battery, 76.5f, 147.5f);
            Pickup(m, LabPickup.Kind.Medkit, 61.5f, 158.5f);   // 보스방 구석 (위험 감수)
            Pickup(m, LabPickup.Kind.Medkit, 87.5f, 158.5f);
        }

        // ═════════════════════════ 8. 씬 구성 ═════════════════════════

        private static void SetupScene(LabLayout L)
        {
            GameObject globalLight = new GameObject("GlobalLight");
            Light2D gl = globalLight.AddComponent<Light2D>();
            gl.lightType = Light2D.LightType.Global;
            gl.color = new Color(0.55f, 0.62f, 0.85f);
            gl.intensity = 0.2f;
            ApplyAllSortingLayers(gl);

            Vector3 start = new Vector3(9f, 3.5f, 0f);
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.position = start;

            // 이 씬에서만: 플레이어 몸통 그림만 12% 축소 (Player.prefab 원본·콜라이더·총구·손전등은 그대로).
            Transform body = player.transform.Find("Body");
            if (body != null)
            {
                body.localScale = new Vector3(PlayerBodyScale, PlayerBodyScale, PlayerBodyScale);
                PrefabUtility.RecordPrefabInstancePropertyModifications(body);
            }

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(start.x, start.y, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = CameraOrthoSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.027f, 0.047f, 1f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1000f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            CameraFollow follow = camGo.AddComponent<CameraFollow>();
            follow.target = player.transform;

            // 전투 보조 시스템 (플레이어 체력/사망/리스폰, 손전등 배터리, 카메라 흔들림, HUD) + 사운드 훅
            GameObject systems = new GameObject("GameSystems");
            LabGameBootstrap boot = systems.AddComponent<LabGameBootstrap>();
            GameObject startMarker = GameObject.Find("LaboratoryMap/Markers/PlayerStart");
            if (startMarker != null)
            {
                SetProp(boot, "playerStart", startMarker.transform);
            }

            LabSfx sfx = systems.AddComponent<LabSfx>();
            FillSfx(sfx);

            // 플레이어 픽셀 외형 + 예광탄/총구 화염 (씬 인스턴스 오버라이드만, Player.prefab 원본 무수정)
            if (!Unleash.Enemies.EditorTools.LabWeaponFxBuilder.ApplyToScene())
            {
                Debug.LogWarning("[LaboratoryMapBuilder] 무기/플레이어 외형 연결 실패 (UNLEASH/Characters/Build Weapon FX 먼저 실행).");
            }

            // 무기/탄약 픽업 배치 (맵 재빌드 시 사라지므로 다시 놓는다)
            LabWeaponPlacer.Place();
        }

        private static void FillSfx(LabSfx sfx)
        {
            // id, 볼륨, 클립 파일들 (SfxDir 기준 또는 Assets/ 로 시작하는 전체 경로)
            object[][] table =
            {
                new object[] { "spit", 0.7f, "sfx_spit" },
                new object[] { "acid_splat", 0.7f, "sfx_acid_splat" },
                new object[] { "acid_burn", 0.45f, "sfx_acid_burn" },
                new object[] { "spitter_charge", 0.55f, "sfx_spitter_charge" },
                new object[] { "spitter_alert", 0.5f, "sfx_spitter_alert" },
                new object[] { "spitter_die", 0.7f, "sfx_spitter_die" },
                new object[] { "mob_die", 0.7f, "sfx_mob_die" },
                new object[] { "mob_swipe", 0.55f, "sfx_mob_swipe", "Assets/_Game/Prefabs/TestMob/Audio/clawSwip.wav" },
                new object[] { "enemy_hit", 0.5f, "Assets/_Game/Prefabs/TestMob/Audio/Hit.wav" },
                new object[] { "shield_break", 0.6f, "sfx_shield_break" },
                new object[] { "deflect", 0.35f, "sfx_deflect" },
                new object[] { "ricochet", 0.35f, "sfx_ricochet" },
                new object[] { "player_hurt", 0.8f, "sfx_player_hurt" },
                new object[] { "player_die", 0.9f, "sfx_player_die" },
                new object[] { "pickup", 0.6f, "sfx_pickup" },
                new object[] { "checkpoint", 0.6f, "sfx_checkpoint" },
                new object[] { "flash_off", 0.5f, "sfx_flash_off" },
                new object[] { "boss_roar", 1f, "sfx_boss_roar" },
                new object[] { "boss_scream", 1f, "sfx_boss_scream" },
                new object[] { "boss_inhale", 0.7f, "sfx_boss_inhale" },
                new object[] { "boss_slam", 1f, "sfx_boss_slam" },
                new object[] { "boss_swipe", 0.8f, "sfx_boss_swipe" },
                new object[] { "boss_windup", 0.6f, "sfx_boss_windup" },
                new object[] { "boss_lunge", 0.8f, "sfx_boss_lunge" },
                new object[] { "boss_guard", 0.7f, "sfx_boss_guard" },
                new object[] { "boss_die", 1f, "sfx_boss_die" },
            };

            SerializedObject so = new SerializedObject(sfx);
            SerializedProperty entries = so.FindProperty("entries");
            entries.arraySize = table.Length;
            for (int i = 0; i < table.Length; i++)
            {
                SerializedProperty e = entries.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("id").stringValue = (string)table[i][0];
                e.FindPropertyRelative("volume").floatValue = (float)table[i][1];
                SerializedProperty clips = e.FindPropertyRelative("clips");
                clips.arraySize = table[i].Length - 2;
                for (int c = 2; c < table[i].Length; c++)
                {
                    string f = (string)table[i][c];
                    string path = f.StartsWith("Assets/") ? f : SfxDir + "/" + f + ".wav";
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (clip == null)
                    {
                        Debug.LogWarning("[LaboratoryMapBuilder] 효과음 없음: " + path);
                    }

                    clips.GetArrayElementAtIndex(c - 2).objectReferenceValue = clip;
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
