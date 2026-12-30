using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 맵에 놓인 무기 / 탄약 상자.
    ///   Weapon : 닿으면 획득 + 바로 장착. 이미 가진 무기면 예비 탄약만 준다. HUD 에 획득 문구와 조작 힌트.
    ///   Ammo   : 가진 모든 한정 무기의 예비 탄약을 채운다 (이미 가득이면 남겨 둔다).
    /// 멀리서도 보이도록 색 후광 + 둥둥 떠 있는 이름표 (가까이 오면 이름/역할 표시). 위치는 UNLEASH ▸ Laboratory ▸ Place Weapon Pickups 가 놓는다.
    /// </summary>
    public class LabWeaponPickup : MonoBehaviour
    {
        public enum Kind { Weapon, Ammo }

        [SerializeField] private Kind kind = Kind.Weapon;
        [SerializeField] private LabWeaponData weapon;
        [SerializeField] private Sprite icon;
        [SerializeField] private Color accent = new Color(1f, 0.85f, 0.4f);
        [SerializeField] private float radius = 1f;
        [SerializeField] private float ammoFraction = 1f;
        [SerializeField] private string label = "";

        private Transform visual;
        private SpriteRenderer iconRenderer;
        private SpriteRenderer glow;
        private TextMeshPro text;
        private bool taken;
        private float seed;

        public Kind PickupKind { get { return kind; } }
        public LabWeaponData Weapon { get { return weapon; } }

        private void Start()
        {
            seed = Random.value * 10f;
            Sprite s = kind == Kind.Weapon && weapon != null && weapon.sprite != null ? weapon.sprite : icon;
            Color c = kind == Kind.Weapon && weapon != null ? weapon.accent : accent;

            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);

            glow = AddPart("Glow", LabFxArt.SoftDisc, new Color(c.r, c.g, c.b, 0.42f), 2.2f, 1);
            AddPart("Ring", LabFxArt.Ring, new Color(c.r, c.g, c.b, 0.55f), 1.15f, 1);
            // 아이콘 아래 그림자 (둥둥 떠도 바닥에 닿아 보이게)
            GameObject shadow = new GameObject("Shadow");
            shadow.transform.SetParent(transform, false);
            shadow.transform.localPosition = new Vector3(0f, -0.35f, 0f);
            shadow.transform.localScale = new Vector3(0.9f, 0.3f, 1f);
            SpriteRenderer ssr = shadow.AddComponent<SpriteRenderer>();
            ssr.sprite = LabFxArt.SoftDisc;
            ssr.color = new Color(0f, 0f, 0f, 0.5f);
            ssr.sharedMaterial = LabFxArt.Unlit;
            ssr.sortingLayerName = "Environment";
            ssr.sortingOrder = 1;

            float size = kind == Kind.Weapon ? 1.6f : 1.2f;
            iconRenderer = AddPart("Icon", s, Color.white, size, 3);

            Light2D l = gameObject.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = c;
            l.intensity = 0.7f;
            l.pointLightOuterRadius = 2.4f;
            l.pointLightInnerRadius = 0.2f;

            GameObject tgo = new GameObject("Label");
            tgo.transform.SetParent(transform, false);
            tgo.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            text = tgo.AddComponent<TextMeshPro>();
            text.text = string.IsNullOrEmpty(label) ? (weapon != null ? weapon.displayName : "AMMO") : label;
            text.fontSize = 2.2f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(c.r, c.g, c.b, 0f);
            text.rectTransform.sizeDelta = new Vector2(6f, 1f);
            MeshRenderer mr = tgo.GetComponent<MeshRenderer>();
            mr.sortingLayerName = LabFx.FxLayer;
            mr.sortingOrder = 100;
        }

        private SpriteRenderer AddPart(string name, Sprite s, Color c, float size, int order)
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
            return sr;
        }

        private void Update()
        {
            if (taken || visual == null)
            {
                return;
            }

            float t = Time.time * 2.4f + seed;
            visual.localPosition = new Vector3(0f, 0.1f + 0.1f * Mathf.Sin(t), 0f);
            if (glow != null)
            {
                Color gc = glow.color;
                gc.a = 0.34f + 0.1f * Mathf.Sin(t * 1.3f);
                glow.color = gc;
            }

            Transform p = LabCombat.Player;
            if (p == null || !LabCombat.PlayerAlive)
            {
                return;
            }

            float d2 = ((Vector2)p.position - (Vector2)transform.position).sqrMagnitude;
            if (text != null)
            {
                Color tc = text.color;
                float target = d2 < 5.5f * 5.5f ? 1f : 0f;
                tc.a = Mathf.MoveTowards(tc.a, target, Time.deltaTime * 4f);
                text.color = tc;
            }

            if (d2 <= radius * radius)
            {
                Take();
            }
        }

        private void Take()
        {
            LabWeaponSystem ws = LabWeaponSystem.Instance;
            if (ws == null)
            {
                return;
            }

            Color c = kind == Kind.Weapon && weapon != null ? weapon.accent : accent;
            if (kind == Kind.Weapon)
            {
                if (weapon == null)
                {
                    return;
                }

                bool had = ws.Has(weapon.id);
                if (had)
                {
                    LabWeaponSystem.Slot slot = ws.GetSlot(ws.IndexOf(weapon.id));
                    if (weapon.Infinite || slot.reserve >= weapon.reserveMax)
                    {
                        return; // 이미 가지고 있고 탄약도 가득 → 남겨 둔다
                    }

                    ws.Give(weapon, false);
                    LabHud.Toast(weapon.displayName + "  +" + weapon.pickupReserve + " AMMO", c, 1.6f);
                }
                else
                {
                    ws.Give(weapon, true);
                    LabHud.Toast(weapon.displayName + " ACQUIRED", c, 3f);
                    LabHud.Hint("[ R ] RELOAD    [ Q / WHEEL / 1-" + Mathf.Max(2, ws.Count) + " ] SWITCH    -    " + weapon.role, 5f);
                }

                LabSfx.Play("weapon_pickup", transform.position, 0.02f);
                LabFx.Flash(transform.position, new Color(c.r, c.g, c.b, 0.85f), 2.4f, 0.35f);
                LabFx.Burst(transform.position, c, 8, 4f, 0.14f, 0.4f);
            }
            else
            {
                bool need = false;
                for (int i = 0; i < ws.Count; i++)
                {
                    LabWeaponSystem.Slot s = ws.GetSlot(i);
                    if (!s.data.Infinite && s.reserve < s.data.reserveMax)
                    {
                        need = true;
                    }
                }

                if (!need)
                {
                    return;
                }

                ws.AddAmmo(ammoFraction);
                LabHud.Toast("+ AMMO", new Color(1f, 0.85f, 0.4f), 1.5f);
                LabSfx.Play("pickup", transform.position, 0.02f);
                LabFx.Flash(transform.position, new Color(1f, 0.85f, 0.4f, 0.8f), 1.8f, 0.3f);
            }

            taken = true;
            Destroy(gameObject);
        }
    }
}
