using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 보스 몸통 얼굴들이 뱉는 생체 투사체. 스피터의 포물선 산성과 다르게 "직선으로 날아오는 살덩이 구슬"
    /// (분홍-붉은 빛 + 꼬리)이라 한눈에 보스 탄으로 읽힌다. 벽에 닿거나 수명이 끝나면 터진다.
    /// goo = true 면 터진 자리에 짧은 점액 웅덩이 (2페이즈 길막기용).
    /// </summary>
    public class LabBossOrb : MonoBehaviour
    {
        public static readonly Color OrbColor = new Color(1f, 0.32f, 0.42f, 1f);

        private Vector2 velocity;
        private float damage;
        private float radius;
        private float life;
        private bool goo;
        private SpriteRenderer core;
        private SpriteRenderer glow;
        private float trailT;

        public static LabBossOrb Launch(Vector2 from, Vector2 dir, float speed, float damage, float radius = 0.32f, bool goo = false)
        {
            GameObject go = new GameObject("BossOrb");
            go.transform.position = from;
            LabBossOrb o = go.AddComponent<LabBossOrb>();
            o.velocity = dir.normalized * speed;
            o.damage = damage;
            o.radius = radius;
            o.life = 4.5f;
            o.goo = goo;

            o.glow = MakeSprite(go.transform, LabFxArt.SoftDisc, new Color(1f, 0.25f, 0.35f, 0.55f), radius * 5f, 58);
            o.core = MakeSprite(go.transform, LabFxArt.Disc, new Color(1f, 0.75f, 0.78f, 1f), radius * 2.4f, 59);
            LabCombat.RegisterTransient(go);
            return o;
        }

        private static SpriteRenderer MakeSprite(Transform parent, Sprite s, Color c, float size, int order)
        {
            GameObject g = new GameObject("s");
            g.transform.SetParent(parent, false);
            g.transform.localScale = new Vector3(size, size, 1f);
            SpriteRenderer r = g.AddComponent<SpriteRenderer>();
            r.sprite = s;
            r.sharedMaterial = LabFxArt.Unlit;
            r.sortingLayerName = LabFx.FxLayer;
            r.sortingOrder = order;
            r.color = c;
            return r;
        }

        private void Update()
        {
            if (LabDebugFlags.FreezeAI)
            {
                return;
            }

            float dt = Time.deltaTime;
            Vector2 p = transform.position;
            Vector2 next = p + velocity * dt;
            life -= dt;

            // 벽
            if (!LabCombat.HasLineOfSight(p, next) || life <= 0f)
            {
                Pop(p);
                return;
            }

            transform.position = next;
            float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 30f);
            core.transform.localScale = new Vector3(radius * 2.4f * pulse, radius * 2.4f * pulse, 1f);

            trailT -= dt;
            if (trailT <= 0f)
            {
                trailT = 0.04f;
                LabFx.Spawn(LabFxArt.SoftDisc, p, new Color(1f, 0.3f, 0.4f, 0.35f), radius * 2.6f, 0.22f).endScale = radius * 0.5f;
            }

            // 플레이어 (대시 무적이면 그냥 지나간다)
            if (LabCombat.PlayerTargetable && Vector2.Distance(LabCombat.PlayerPos + Vector2.up * 0.4f, next) <= radius + 0.4f)
            {
                if (LabCombat.DamagePlayer(damage, next - velocity.normalized, 4f, "Boss Orb"))
                {
                    LabCameraRig.Shake(0.07f, 0.1f);
                    Pop(next);
                }
            }
        }

        private void Pop(Vector2 p)
        {
            LabFx.Burst(p, OrbColor, 6, 4f, 0.2f, 0.35f);
            LabFx.Splat(p, new Color(0.45f, 0.05f, 0.1f, 0.6f), radius * 3f, 4f);
            if (goo)
            {
                LabAcidPool.Spawn(p, 1.2f, 3f, 7f, 0.75f);
            }

            Destroy(gameObject);
        }
    }
}
