using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 바닥 보급품: 구급상자(체력 +40) / 배터리(손전등 +50%).
    /// 그림은 런타임 생성 (LabFxArt) → 아트가 생기면 sprite 필드만 바꾸면 된다.
    /// </summary>
    public class LabPickup : MonoBehaviour
    {
        public enum Kind { Medkit, Battery }

        [SerializeField] private Kind kind = Kind.Medkit;
        [SerializeField] private float amount = 40f;
        [SerializeField] private float radius = 0.9f;

        private Transform visual;
        private bool taken;
        private float seed;

        public Kind PickupKind { get { return kind; } }

        private void Start()
        {
            seed = Random.value * 10f;
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);

            Color main = kind == Kind.Medkit ? new Color(0.92f, 0.92f, 0.95f) : new Color(1f, 0.82f, 0.2f);
            Color mark = kind == Kind.Medkit ? new Color(0.85f, 0.1f, 0.12f) : new Color(0.2f, 0.15f, 0.05f);
            Sprite baseSprite = kind == Kind.Medkit ? LabFxArt.PickupBox : LabFxArt.PickupCell;
            Sprite markSprite = kind == Kind.Medkit ? LabFxArt.PickupCross : LabFxArt.PickupBolt;

            AddPart("Glow", LabFxArt.SoftDisc, kind == Kind.Medkit ? new Color(1f, 0.35f, 0.35f, 0.35f) : new Color(1f, 0.85f, 0.3f, 0.35f), 1.6f, 1);
            AddPart("Base", baseSprite, main, 0.7f, 2);
            AddPart("Mark", markSprite, mark, 0.7f, 3);

            Light2D l = gameObject.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = kind == Kind.Medkit ? new Color(1f, 0.5f, 0.5f) : new Color(1f, 0.85f, 0.35f);
            l.intensity = 0.6f;
            l.pointLightOuterRadius = 1.8f;
            l.pointLightInnerRadius = 0.2f;
        }

        private void AddPart(string name, Sprite s, Color c, float size, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(visual, false);
            go.transform.localScale = new Vector3(size, size, 1f);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            sr.color = c;
            sr.sharedMaterial = LabFxArt.Unlit;
            sr.sortingLayerName = "Environment";
            sr.sortingOrder = order;
        }

        private void Update()
        {
            if (taken || visual == null)
            {
                return;
            }

            visual.localPosition = new Vector3(0f, 0.12f * Mathf.Sin(Time.time * 2.5f + seed), 0f);

            Transform p = LabCombat.Player;
            if (p == null || !LabCombat.PlayerAlive)
            {
                return;
            }

            if (((Vector2)p.position - (Vector2)transform.position).sqrMagnitude <= radius * radius)
            {
                Take();
            }
        }

        private void Take()
        {
            LabPlayerVitals v = LabCombat.Vitals;
            if (kind == Kind.Medkit)
            {
                if (v.HpRatio >= 0.999f)
                {
                    return; // 체력이 가득이면 남겨둔다
                }

                v.Heal(amount);
                LabHud.Toast("+" + Mathf.RoundToInt(amount) + " HP", new Color(1f, 0.5f, 0.5f), 1.5f);
            }
            else
            {
                LabFlashlightPower.AddCharge(amount / 100f);
                LabHud.Toast("+ BATTERY", new Color(1f, 0.85f, 0.35f), 1.5f);
            }

            taken = true;
            LabSfx.Play("pickup", transform.position, 0.02f);
            LabFx.Flash(transform.position, kind == Kind.Medkit ? new Color(1f, 0.6f, 0.6f, 0.8f) : new Color(1f, 0.9f, 0.4f, 0.8f), 1.8f, 0.3f);
            Destroy(gameObject);
        }
    }
}
