using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 플레이어 외형 (런타임에만 적용 — Player.prefab / PlayerMover / PlayerAim / GunController 는 수정하지 않는다).
    ///   - Body 렌더러에 4방향 스킨(LabCharacterSkin)을 그린다: idle / walk / hurt / death / getup
    ///   - 바라보는 방향 = 조준 방향 (총과 손전등이 향하는 쪽이 몸 방향과 일치)
    ///   - 총: 픽셀 권총 스프라이트로 교체, 위를 볼 때는 몸 뒤로, 발사 시 반동
    ///   - PlayerMover 가 매 프레임 flipX 를 쓰므로 LateUpdate 에서 덮어쓴다 (LabCharacterAnimator)
    /// LabGameBootstrap 이 붙인다. 스킨이 없으면 아무것도 바꾸지 않는다(원래 외형 유지).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class LabPlayerVisual : MonoBehaviour
    {
        private LabCharacterSkin skin;
        private Sprite gunSprite;
        private float muzzleTipX;

        private SpriteRenderer body;
        private LabCharacterAnimator anim;
        private LabPlayerVitals vitals;
        private GunController gun;
        private Transform weaponSprite;
        private SpriteRenderer weaponRenderer;
        private Transform muzzle;
        private Vector3 weaponBase;
        private float lastHp = -1f;
        private float hurtUntil;
        private float getupUntil;
        private bool wasDead;
        private float recoil;
        private Camera cam;

        public static LabPlayerVisual Attach(GameObject player, LabCharacterSkin skin, Sprite gunSprite, float muzzleTipX)
        {
            if (skin == null)
            {
                return null;
            }

            LabPlayerVisual v = player.GetComponent<LabPlayerVisual>();
            if (v == null)
            {
                v = player.AddComponent<LabPlayerVisual>();
            }

            v.skin = skin;
            v.gunSprite = gunSprite;
            v.muzzleTipX = muzzleTipX;
            v.Init();
            return v;
        }

        private void Init()
        {
            vitals = GetComponent<LabPlayerVitals>();
            gun = GetComponent<GunController>();
            Transform b = transform.Find("Body");
            body = b != null ? b.GetComponent<SpriteRenderer>() : null;
            if (body == null)
            {
                enabled = false;
                return;
            }

            // 16 PPU 스킨 → 1:1 스케일 (원래 128px/32PPU × 0.44 = 1.76 유닛 → 약 1.4 유닛 키)
            body.transform.localScale = Vector3.one;
            anim = body.GetComponent<LabCharacterAnimator>();
            if (anim == null)
            {
                anim = body.gameObject.AddComponent<LabCharacterAnimator>();
            }

            anim.Setup(skin, body);

            PlayerAimRefs();
            if (weaponRenderer != null && gunSprite != null)
            {
                weaponRenderer.sprite = gunSprite;
                weaponRenderer.sharedMaterial = body.sharedMaterial; // 조명을 받게 (어둠 속에서 총만 떠 보이지 않도록)
                // 총이 얼굴을 덮지 않게: 몸 중심에서 조금 더 떨어뜨리고 15% 축소
                weaponSprite.localScale = new Vector3(GunScale, GunScale, 1f);
                weaponSprite.localPosition = new Vector3(0.42f, 0f, 0f);
                weaponBase = weaponSprite.localPosition;
                if (muzzle != null && muzzle.parent == weaponSprite.parent)
                {
                    // GunController 는 muzzle.TransformPoint(0.05, 0.2) 에서 총알을 만든다 → 총구 끝에 오도록
                    muzzle.localPosition = new Vector3(weaponBase.x + muzzleTipX * GunScale - 0.05f, 0f, 0f);
                }
            }

            cam = Camera.main;
            AddRimLight();
            LabWeaponSystem.Fired -= OnWeaponFired;
            LabWeaponSystem.Fired += OnWeaponFired;
        }

        private void OnWeaponFired(LabWeaponData data)
        {
            recoil = Mathf.Max(recoil, data != null ? data.recoil : 1f);
        }

        private void OnDestroy()
        {
            LabWeaponSystem.Fired -= OnWeaponFired;
        }

        private const float GunScale = 0.85f;

        /// <summary>
        /// 어두운 구역에서 플레이어 실루엣이 묻히지 않게 아주 약한 자기 조명 (반경 1.3, 세기 0.35).
        /// 손전등/주변 밝기 연출은 그대로 두고 캐릭터 주변만 살짝 드러낸다.
        /// </summary>
        private void AddRimLight()
        {
            if (transform.Find("LabPlayerRimLight") != null)
            {
                return;
            }

            // 기존 플레이어 조명을 복제해서 대상 Sorting Layer 설정을 그대로 쓴다 (런타임 AddComponent 는 대상 레이어가 비어 있음)
            Transform src = transform.Find("PlayerSpotLight");
            Light2D srcLight = src != null ? src.GetComponent<Light2D>() : null;
            if (srcLight == null || srcLight.lightType != Light2D.LightType.Point)
            {
                return;
            }

            GameObject go = Instantiate(src.gameObject, transform);
            go.name = "LabPlayerRimLight";
            foreach (Component c in go.GetComponents<Component>())
            {
                if (!(c is Transform) && !(c is Light2D))
                {
                    Destroy(c);
                }
            }

            for (int i = go.transform.childCount - 1; i >= 0; i--)
            {
                Destroy(go.transform.GetChild(i).gameObject);
            }

            go.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            go.transform.localRotation = Quaternion.identity;
            Light2D l = go.GetComponent<Light2D>();
            l.pointLightInnerAngle = 360f;
            l.pointLightOuterAngle = 360f;
            l.color = new Color(0.78f, 0.86f, 1f);
            l.intensity = 0.35f;
            l.pointLightInnerRadius = 0.2f;
            l.pointLightOuterRadius = 1.3f;
            l.falloffIntensity = 0.75f;
            l.shadowsEnabled = false;
        }

        private void PlayerAimRefs()
        {
            Transform pivot = transform.Find("WeaponPivot");
            if (pivot == null)
            {
                return;
            }

            weaponSprite = pivot.Find("WeaponSprite");
            muzzle = pivot.Find("MuzzlePoint");
            weaponRenderer = weaponSprite != null ? weaponSprite.GetComponent<SpriteRenderer>() : null;
        }

        private void LateUpdate()
        {
            if (anim == null)
            {
                return;
            }

            bool dead = vitals != null && !vitals.IsAlive;
            float hp = vitals != null ? vitals.Hp : 0f;
            if (lastHp >= 0f && hp < lastHp - 0.01f && !dead)
            {
                hurtUntil = Time.time + 0.22f;
            }

            lastHp = hp;

            if (wasDead && !dead)
            {
                getupUntil = Time.time + 0.45f;
            }

            wasDead = dead;

            // 방향: 살아 있으면 조준(커서) 방향
            Vector2 aim = Vector2.zero;
            if (!dead && cam != null)
            {
                Vector3 m = cam.ScreenToWorldPoint(Input.mousePosition);
                aim = (Vector2)(m - transform.position);
                anim.SetFacing(aim);
            }

            if (dead)
            {
                anim.Play("death");
            }
            else if (Time.time < getupUntil)
            {
                anim.Play("getup");
            }
            else if (Time.time < hurtUntil)
            {
                anim.Play("hurt");
            }
            else if (vitals != null && vitals.Velocity.sqrMagnitude > 0.2f)
            {
                anim.Play("walk");
            }
            else
            {
                anim.Play("idle");
            }

            UpdateWeapon(dead, aim);
        }

        private void UpdateWeapon(bool dead, Vector2 aim)
        {
            if (weaponRenderer == null)
            {
                return;
            }

            weaponRenderer.enabled = !dead;

            // 위쪽(대각선 위 포함)을 조준하면 총이 몸 뒤로 → 머리/얼굴을 덮지 않는다
            bool behind = anim.Facing == LabFacing.Up || (aim.sqrMagnitude > 0.0001f && aim.normalized.y > 0.55f);
            weaponRenderer.sortingOrder = behind ? -1 : 1;

            if (!dead && gun != null && gun.enabled && !LabWeaponSystem.Exists && Input.GetMouseButtonDown(0))
            {
                // 무기 시스템이 없을 때만 (원본 GunController 사용 시) 여기서 반동/흔들림
                recoil = 1f;
                LabCameraRig.Shake(0.05f, 0.06f);
            }

            recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime * 10f);
            if (weaponSprite != null)
            {
                weaponSprite.localPosition = weaponBase + Vector3.left * (0.09f * recoil);
            }
        }
    }
}
