using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 총구 화염 (LabMuzzleFlash.prefab = MuzzleFlash.prefab 의 Variant). MuzzleFlash.cs 가 0.07초 뒤 스스로 지운다.
    /// GunController 가 이상한 회전으로 만들기 때문에 부모(총구) 방향으로 다시 맞추고, 탄피를 하나 튕긴다.
    /// </summary>
    public class LabMuzzleFx : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer flash;
        [SerializeField] private Sprite[] frames;

        private float t;

        private void Start()
        {
            Transform aim = transform.parent != null && transform.parent.parent != null ? transform.parent.parent : transform.parent;
            Vector2 right = aim != null ? (Vector2)aim.right : Vector2.right;
            // 총구의 scale.y = -1 (왼쪽 조준) 영향을 받지 않도록 떼어 낸 뒤 방향을 맞춘다 (0.07초만 산다)
            transform.SetParent(null, true);
            transform.rotation = Quaternion.FromToRotation(Vector3.right, right);
            transform.localScale = Vector3.one;
            LabFx.Burst((Vector2)transform.position - right * 0.35f, new Color(0.95f, 0.75f, 0.3f, 1f), 1, 2.2f, 0.06f, 0.3f);
            if (flash != null && frames != null && frames.Length > 0)
            {
                flash.sprite = frames[Random.Range(0, frames.Length)];
            }
        }

        private void Update()
        {
            t += Time.deltaTime;
            if (flash != null)
            {
                Color c = flash.color;
                c.a = 1f - Mathf.Clamp01(t / 0.07f) * 0.6f;
                flash.color = c;
            }
        }
    }
}
