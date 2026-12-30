using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 무기 한 종류의 데이터 (피해/속도/수명은 총알 프리팹 Variant 의 Bullet 값이 정한다 — Bullet.cs 는 수정하지 않는다).
    /// 생성: UNLEASH ▸ Characters ▸ Build Weapons (+ Apply To Open Scene).
    /// </summary>
    [CreateAssetMenu(menuName = "UNLEASH/Weapon Data")]
    public class LabWeaponData : ScriptableObject
    {
        public string id = "pistol";
        public string displayName = "M9 PISTOL";
        [Tooltip("HUD 에 한 줄로 보이는 역할 설명")]
        public string role = "SIDEARM";
        [Tooltip("HUD 아이콘 색 / 총구 불빛 색")]
        public Color accent = new Color(1f, 0.8f, 0.4f);

        [Header("외형")]
        public Sprite sprite;
        public float spriteScale = 0.85f;
        [Tooltip("총 스프라이트 피벗(손잡이)에서 총구 끝까지 거리 (유닛)")]
        public float muzzleTipX = 0.5f;

        [Header("발사")]
        public GameObject bulletPrefab;
        public GameObject muzzlePrefab;
        public bool automatic = false;
        public float fireInterval = 0.25f;
        public int pellets = 1;
        [Tooltip("탄퍼짐 (도, 총 각도). 샷건은 넓게, SMG 는 좁게")]
        public float spread = 0f;
        [Tooltip("연속 사격 시 누적되는 추가 퍼짐 (도)")]
        public float bloomPerShot = 0f;

        [Header("탄약")]
        public int magSize = 12;
        [Tooltip("예비 탄약 최대치. 0 이하 = 무한 (권총)")]
        public int reserveMax = 0;
        public int startReserve = 0;
        [Tooltip("획득 시 받는 예비 탄약")]
        public int pickupReserve = 24;
        public float reloadTime = 1.1f;

        [Header("타격감")]
        public float recoil = 1f;
        public float shake = 0.05f;
        public float shakeTime = 0.06f;
        public string fireSfx = "gun_pistol";
        public string reloadSfx = "gun_reload";
        [Tooltip("탄피를 튕기는가 (UV 같은 에너지 무기는 끈다)")]
        public bool ejectShell = true;

        public bool Infinite { get { return reserveMax <= 0; } }
    }
}
