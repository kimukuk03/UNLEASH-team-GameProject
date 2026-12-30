using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 연구소 씬 시작 시 전투 보조 시스템을 붙인다 (Player.prefab / 카메라 원본 수정 없음).
    ///   Player 루트     → LabPlayerVitals (PlayerHealth 사용 + HP 바 연결)
    ///   Player/Flashlight → LabFlashlightPower (배터리 + 빛 노출 판정)
    ///   Main Camera     → LabCameraRig (흔들림/줌)
    ///   화면 UI         → LabHud
    ///   Player 외형      → LabPlayerVisual (playerSkin 이 지정된 경우: 4방향 픽셀 캐릭터 + 픽셀 권총)
    /// 이 오브젝트를 끄면 기존 프로토타입 동작(피해 없음)으로 돌아간다.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class LabGameBootstrap : MonoBehaviour
    {
        [SerializeField] private Transform playerStart;

        [Header("플레이어 외형 (비우면 원래 외형 유지)")]
        [SerializeField] private LabCharacterSkin playerSkin;
        [SerializeField] private Sprite gunSprite;
        [Tooltip("총 스프라이트 피벗(손잡이)에서 총구 끝까지 거리 (유닛)")]
        [SerializeField] private float muzzleTipX = 0.5f;

        [Header("무기 (비우면 원래 GunController 그대로)")]
        [SerializeField] private LabWeaponData[] weapons;

        private void Awake()
        {
            PlayerMover mover = FindObjectOfType<PlayerMover>();
            if (mover != null)
            {
                if (mover.GetComponent<LabPlayerVitals>() == null)
                {
                    mover.gameObject.AddComponent<LabPlayerVitals>();
                }

                Flashlight flash = mover.GetComponentInChildren<Flashlight>(true);
                if (flash != null && flash.GetComponent<LabFlashlightPower>() == null)
                {
                    flash.gameObject.AddComponent<LabFlashlightPower>();
                }

                LabPlayerVisual.Attach(mover.gameObject, playerSkin, gunSprite, muzzleTipX);
                LabWeaponSystem.Attach(mover.gameObject, weapons);
            }
            else
            {
                Debug.LogWarning("[LabGameBootstrap] PlayerMover 를 찾지 못했습니다.");
            }

            // 기존 플레이어 머리 위 월드 HP/배터리 바는 화면 HUD(LabHud)가 대신하므로 렌더만 끈다 (오브젝트/Image 는 그대로 → 값 갱신 코드는 계속 동작)
            if (mover != null)
            {
                foreach (Canvas c in mover.GetComponentsInChildren<Canvas>(true))
                {
                    if (c.renderMode == RenderMode.WorldSpace)
                    {
                        c.enabled = false;
                    }
                }
            }

            Camera cam = Camera.main;
            if (cam != null && cam.GetComponent<LabCameraRig>() == null)
            {
                cam.gameObject.AddComponent<LabCameraRig>();
            }

            LabHud.Ensure();
        }

        private void Start()
        {
            // 적 길찾기 격자를 전투 전에 미리 만든다 (처음 추적할 때 끊김 방지)
            bool navReady = LabNavGrid.Ready;
            if (Debug.isDebugBuild && navReady)
            {
                Debug.Log("[LabNavGrid] " + LabNavGrid.Width + "x" + LabNavGrid.Height + " cells, " + LabNavGrid.BuildMs.ToString("0") + " ms");
            }

            if (playerStart != null && LabCombat.Vitals != null)
            {
                LabCombat.Vitals.SetRespawnPoint(playerStart.position);
            }
        }
    }
}
