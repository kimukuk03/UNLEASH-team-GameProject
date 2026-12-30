using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 무기별 총알 프리팹 Variant 에 붙는 추가 성질 (Bullet.cs 는 그대로).
    ///   shieldDamage : 그림자 보호막이 있는 일반 적에게 맞으면 보호막을 이만큼 깎는다 (UV 방출기). 0 이면 평범한 총알.
    ///   (보스 보호막은 등명기 노출 게이지로만 벗겨지므로 영향 없음)
    /// 적 스크립트(LabMobCombat / LabSpitter)가 OnBulletHit 에서 ShieldDamageOf 로 읽는다.
    /// </summary>
    public class LabWeaponBullet : MonoBehaviour
    {
        public float shieldDamage = 0f;
        public Color hitColor = new Color(0.55f, 0.85f, 1f, 1f);

        public static float ShieldDamageOf(Bullet bullet)
        {
            if (bullet == null)
            {
                return 0f;
            }

            LabWeaponBullet wb = bullet.GetComponent<LabWeaponBullet>();
            return wb != null ? wb.shieldDamage : 0f;
        }

        public static Color HitColorOf(Bullet bullet, Color fallback)
        {
            LabWeaponBullet wb = bullet != null ? bullet.GetComponent<LabWeaponBullet>() : null;
            return wb != null ? wb.hitColor : fallback;
        }
    }
}
