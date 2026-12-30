using System.Collections.Generic;
using Unleash.Enemies.EditorTools;
using Unleash.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Unleash.Laboratory.EditorTools
{
    /// <summary>
    /// UNLEASH ▸ Laboratory ▸ Place Weapon Pickups
    /// 열린 연구소 씬에 무기 / 탄약 픽업을 놓는다 (씬 루트 "WeaponPickups"; 다시 실행하면 지우고 새로 놓는다).
    /// 맵 빌더가 끝에서 자동으로 호출하므로 맵을 다시 빌드해도 유지된다.
    ///
    ///   M9 권총      시작부터 소지
    ///   펌프 샷건    R2 직원 휴게실      (Z6 복도 옆 휴식 공간 — 홀 대형 전투 전)
    ///   UV 방출기    C2 저장실           (C1 화학실 패널로 여는 연구 구역의 보상 — 실험 무기)
    ///   VX-9 SMG    C7 보안실           (디펜스 직전 무기고)
    ///   탄약 상자    R2 / C2 / C5 / C7 / Z9 디펜스실 / Z10 보스 전실 / Z11 보스방 모서리
    /// 좌표는 기존 체크포인트·보급품 위치를 기준으로 "가까운 빈 바닥"을 찾아 정한다 (벽 콜라이더, 다른 픽업/체크포인트와 겹치지 않게).
    /// </summary>
    public static class LabWeaponPlacer
    {
        private const string RootName = "WeaponPickups";

        private struct Spot
        {
            public string name;
            public string weaponId; // null = 탄약 상자
            public Vector2 around;
            public float ammo;
        }

        private static readonly Spot[] Spots =
        {
            new Spot { name = "Weapon_Shotgun_R2Lounge", weaponId = "shotgun", around = new Vector2(59.5f, 58.5f) },
            new Spot { name = "Weapon_UV_C2Storage", weaponId = "uv", around = new Vector2(42.5f, 78.5f) },
            new Spot { name = "Weapon_SMG_C7Security", weaponId = "smg", around = new Vector2(72f, 113.5f) },

            new Spot { name = "Ammo_R2Lounge", around = new Vector2(63.5f, 59.5f), ammo = 1f },
            new Spot { name = "Ammo_C2Storage", around = new Vector2(45.5f, 77f), ammo = 1f },
            new Spot { name = "Ammo_C5BreakRoom", around = new Vector2(49.5f, 118.5f), ammo = 1f },
            new Spot { name = "Ammo_C7Security_A", around = new Vector2(77f, 113.5f), ammo = 1f },
            new Spot { name = "Ammo_Z9Defense_W", around = new Vector2(70.5f, 121.5f), ammo = 1f },
            new Spot { name = "Ammo_Z9Defense_E", around = new Vector2(77.5f, 121.5f), ammo = 1f },
            new Spot { name = "Ammo_Z10Ante_A", around = new Vector2(70f, 148f), ammo = 1.5f },
            new Spot { name = "Ammo_Z10Ante_B", around = new Vector2(78f, 148f), ammo = 1.5f },
            new Spot { name = "Ammo_BossRoom_W", around = new Vector2(63.5f, 157f), ammo = 1f },
            new Spot { name = "Ammo_BossRoom_E", around = new Vector2(85.5f, 157f), ammo = 1f },
        };

        [MenuItem("UNLEASH/Laboratory/Place Weapon Pickups", priority = 12)]
        public static void PlaceInOpenScene()
        {
            Place();
        }

        public static bool Place()
        {
            LabWeaponData[] lib = LabWeaponBuilder.LoadLibrary();
            if (lib.Length == 0)
            {
                Debug.LogWarning("[LabWeaponPlacer] 무기 에셋이 없습니다. UNLEASH ▸ Characters ▸ Build Weapons 를 먼저 실행하세요.");
                return false;
            }

            GameObject old = GameObject.Find(RootName);
            if (old != null)
            {
                Object.DestroyImmediate(old);
            }

            Physics2D.SyncTransforms();
            floor = null;
            foreach (UnityEngine.Tilemaps.Tilemap tm in Object.FindObjectsOfType<UnityEngine.Tilemaps.Tilemap>())
            {
                if (tm.name == "Floor")
                {
                    floor = tm;
                }
            }

            int wall = LayerMask.NameToLayer("Wall");
            int wallMask = wall >= 0 ? 1 << wall : 0;

            GameObject root = new GameObject(RootName);
            Sprite crate = AssetDatabase.LoadAssetAtPath<Sprite>(LabWeaponBuilder.ArtDir + "/AmmoCrate.png");
            List<Vector2> used = new List<Vector2>();
            foreach (LabCheckpoint cp in Object.FindObjectsOfType<LabCheckpoint>())
            {
                used.Add(cp.transform.position);
            }

            foreach (LabPickup p in Object.FindObjectsOfType<LabPickup>())
            {
                used.Add(p.transform.position);
            }

            int placed = 0;
            foreach (Spot s in Spots)
            {
                Vector2 pos;
                if (!FindFree(s.around, wallMask, used, out pos))
                {
                    Debug.LogWarning("[LabWeaponPlacer] 빈 자리를 찾지 못했습니다: " + s.name + " " + s.around);
                    continue;
                }

                used.Add(pos);
                GameObject go = new GameObject(s.name);
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(pos.x, pos.y, 0f);
                LabWeaponPickup pickup = go.AddComponent<LabWeaponPickup>();
                SerializedObject so = new SerializedObject(pickup);
                if (s.weaponId != null)
                {
                    LabWeaponData d = System.Array.Find(lib, w => w.id == s.weaponId);
                    so.FindProperty("kind").enumValueIndex = (int)LabWeaponPickup.Kind.Weapon;
                    so.FindProperty("weapon").objectReferenceValue = d;
                }
                else
                {
                    so.FindProperty("kind").enumValueIndex = (int)LabWeaponPickup.Kind.Ammo;
                    so.FindProperty("icon").objectReferenceValue = crate;
                    so.FindProperty("accent").colorValue = new Color(1f, 0.85f, 0.4f);
                    so.FindProperty("ammoFraction").floatValue = s.ammo;
                    so.FindProperty("label").stringValue = "AMMO";
                }

                so.ApplyModifiedPropertiesWithoutUndo();
                placed++;
            }

            if (!Application.isPlaying)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            }

            Debug.Log("[LabWeaponPlacer] 픽업 " + placed + "/" + Spots.Length + " 배치 완료 (씬 루트 " + RootName + ")");
            return placed > 0;
        }

        private static UnityEngine.Tilemaps.Tilemap floor;

        private static bool FindFree(Vector2 around, int wallMask, List<Vector2> used, out Vector2 result)
        {
            for (float r = 0f; r <= 4.5f; r += 0.5f)
            {
                int steps = r < 0.1f ? 1 : Mathf.CeilToInt(r * 8f);
                for (int i = 0; i < steps; i++)
                {
                    float a = i / (float)steps * Mathf.PI * 2f;
                    Vector2 p = around + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    p = new Vector2(Mathf.Round(p.x * 2f) / 2f, Mathf.Round(p.y * 2f) / 2f);
                    if (IsFree(p, wallMask, used))
                    {
                        result = p;
                        return true;
                    }
                }
            }

            result = around;
            return false;
        }

        private static bool IsFree(Vector2 p, int wallMask, List<Vector2> used)
        {
            foreach (Vector2 u in used)
            {
                if ((u - p).sqrMagnitude < 1.6f * 1.6f)
                {
                    return false;
                }
            }

            if (wallMask != 0 && Physics2D.OverlapCircle(p, 0.7f, wallMask) != null)
            {
                return false;
            }

            // 바닥 타일 위인지 (중심 + 사방 1칸이 모두 바닥이어야 벽 모서리/빈 공간에 놓이지 않는다)
            if (floor != null)
            {
                Vector3Int c = floor.WorldToCell(new Vector3(p.x, p.y, 0f));
                if (!floor.HasTile(c) || !floor.HasTile(c + Vector3Int.right) || !floor.HasTile(c + Vector3Int.left) || !floor.HasTile(c + Vector3Int.up) || !floor.HasTile(c + Vector3Int.down))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
