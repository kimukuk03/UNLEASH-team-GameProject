using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 이펙트/텔레그래프용 스프라이트를 런타임에 절차적으로 만든다 (에셋 파일 없음, 캐시).
    /// 모두 흰색 기반 → SpriteRenderer.color 로 색을 입힌다.
    /// </summary>
    public static class LabFxArt
    {
        private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        private static Material unlit;
        private static Material lit;

        /// <summary>조명과 무관하게 항상 밝게 보이는 재질 (텔레그래프, 산성, 이펙트).</summary>
        public static Material Unlit
        {
            get
            {
                if (unlit == null)
                {
                    Shader s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                    if (s == null)
                    {
                        s = Shader.Find("Sprites/Default");
                    }

                    unlit = new Material(s);
                    unlit.name = "LabFx_Unlit (runtime)";
                }

                return unlit;
            }
        }

        public static Material Lit
        {
            get
            {
                if (lit == null)
                {
                    Shader s = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
                    if (s == null)
                    {
                        s = Shader.Find("Sprites/Default");
                    }

                    lit = new Material(s);
                    lit.name = "LabFx_Lit (runtime)";
                }

                return lit;
            }
        }

        private delegate float Shape(float x, float y); // x,y : -1..1, 반환 알파 0..1

        private static Sprite Make(string key, int size, Shape shape, Vector2 pivot, float ppuScale = 1f)
        {
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null)
            {
                return s;
            }

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float a = Mathf.Clamp01(shape(u, v));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            // 지름 1 유닛 기준 (ppu = size / ppuScale)
            s = Sprite.Create(tex, new Rect(0, 0, size, size), pivot, size / ppuScale);
            s.name = "LabFx_" + key;
            cache[key] = s;
            return s;
        }

        private static Vector2 Center { get { return new Vector2(0.5f, 0.5f); } }

        /// <summary>부드러운 원판 (지름 1).</summary>
        public static Sprite SoftDisc { get { return Make("softdisc", 64, (x, y) => 1f - Mathf.SmoothStep(0.55f, 1f, Mathf.Sqrt(x * x + y * y)), Center); } }

        /// <summary>단단한 원판 (지름 1, 가장자리만 살짝 부드럽게).</summary>
        public static Sprite Disc { get { return Make("disc", 96, (x, y) => (1f - Mathf.Sqrt(x * x + y * y)) * 40f, Center); } }

        /// <summary>원 테두리 (지름 1).</summary>
        public static Sprite Ring
        {
            get
            {
                return Make("ring", 128, (x, y) =>
                {
                    float d = Mathf.Sqrt(x * x + y * y);
                    return 1f - Mathf.Abs(d - 0.955f) / 0.04f;
                }, Center);
            }
        }

        /// <summary>두꺼운 충격파 고리.</summary>
        public static Sprite ThickRing
        {
            get
            {
                return Make("thickring", 128, (x, y) =>
                {
                    float d = Mathf.Sqrt(x * x + y * y);
                    float a = Mathf.Max(0f, 1f - Mathf.Abs(d - 0.85f) / 0.14f); // 음수를 제곱하면 1 이 되어 사각형이 보이던 버그 수정
                    return a * a;
                }, Center);
            }
        }

        /// <summary>부채꼴 (반지름 0.5, 중심 = 원 중심, +x 방향 기준, 전체 각도 deg). outline=true 면 테두리만.</summary>
        public static Sprite Sector(float deg, bool outline)
        {
            int key = Mathf.RoundToInt(deg);
            float half = deg * 0.5f;
            return Make("sector_" + key + (outline ? "_o" : "_f"), 128, (x, y) =>
            {
                float d = Mathf.Sqrt(x * x + y * y);
                float ang = Mathf.Abs(Mathf.Atan2(y, x) * Mathf.Rad2Deg);
                if (d > 1f || ang > half)
                {
                    return 0f;
                }

                if (!outline)
                {
                    return 1f;
                }

                float edgeR = (1f - d) / 0.035f;
                float edgeA = (half - ang) * Mathf.Deg2Rad * d / 0.035f;
                return 1f - Mathf.Min(edgeR, edgeA);
            }, Center);
        }

        /// <summary>사각형 (가로 1, 세로 1, 피벗 왼쪽 가운데). outline=true 면 테두리만.</summary>
        public static Sprite Bar(bool outline)
        {
            return Make(outline ? "bar_o" : "bar_f", 64, (x, y) =>
            {
                if (!outline)
                {
                    return 1f;
                }

                float ex = (1f - Mathf.Abs(x)) / 0.05f;
                float ey = (1f - Mathf.Abs(y)) / 0.08f;
                return 1f - Mathf.Min(ex, ey);
            }, new Vector2(0f, 0.5f));
        }

        /// <summary>산성 웅덩이 (불규칙한 가장자리 + 밝은 테두리 + 거품 자국).</summary>
        public static Sprite AcidPuddle(int variant)
        {
            variant = Mathf.Abs(variant) % 4;
            float seed = 13.7f * (variant + 1);
            return Make("acid_" + variant, 96, (x, y) =>
            {
                float ang = Mathf.Atan2(y, x);
                float wobble = 0.86f + 0.07f * Mathf.Sin(ang * 3f + seed) + 0.05f * Mathf.Sin(ang * 7f + seed * 2f);
                float d = Mathf.Sqrt(x * x + y * y) / wobble;
                if (d > 1f)
                {
                    return 0f;
                }

                float rim = Mathf.Clamp01(1f - Mathf.Abs(d - 0.9f) / 0.1f);
                float body = 0.55f + 0.15f * Mathf.PerlinNoise(x * 4f + seed, y * 4f);
                return Mathf.Max(body, rim);
            }, Center);
        }

        /// <summary>물방울/덩어리 (지름 1).</summary>
        public static Sprite Blob
        {
            get
            {
                return Make("blob", 32, (x, y) =>
                {
                    float d = Mathf.Sqrt(x * x + (y + 0.1f) * (y + 0.1f) * 1.2f);
                    return (1f - d) * 6f;
                }, Center);
            }
        }

        /// <summary>네 갈래 반짝임 (지름 1).</summary>
        public static Sprite Spark
        {
            get
            {
                return Make("spark", 48, (x, y) =>
                {
                    float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
                    float star = Mathf.Max(1f - ax * 8f - ay * 1.2f, 1f - ay * 8f - ax * 1.2f);
                    float core = 1f - Mathf.Sqrt(x * x + y * y) * 3f;
                    return Mathf.Max(star, core);
                }, Center);
            }
        }

        /// <summary>할퀴기 궤적 (+x 방향으로 휘는 초승달 3줄).</summary>
        public static Sprite Slash
        {
            get
            {
                return Make("slash", 96, (x, y) =>
                {
                    float best = 0f;
                    for (int i = -1; i <= 1; i++)
                    {
                        float cy = i * 0.32f;
                        float curve = cy + 0.45f * (x * x) - 0.2f;
                        float t = 1f - Mathf.Abs(y - curve) / (0.07f * (1f - Mathf.Abs(x)));
                        if (Mathf.Abs(x) < 0.95f)
                        {
                            best = Mathf.Max(best, t);
                        }
                    }

                    return best;
                }, Center);
            }
        }

        /// <summary>화면 가장자리 붉은 비네트 (가운데 투명).</summary>
        public static Sprite Vignette
        {
            get
            {
                return Make("vignette", 128, (x, y) =>
                {
                    // 가장자리만 붉게 (가운데 70% 는 투명)
                    float d = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) * 0.6f + Mathf.Sqrt(x * x + y * y) * 0.4f;
                    float k = Mathf.Clamp01((d - 0.78f) / 0.3f);
                    return k * k;
                }, Center);
            }
        }

        /// <summary>구급상자 아이콘 (흰 상자 + 십자 구멍은 색으로 표현하기 위해 두 장).</summary>
        public static Sprite PickupBox
        {
            get
            {
                return Make("pickup_box", 32, (x, y) =>
                {
                    float ax = Mathf.Abs(x), ay = Mathf.Abs(y + 0.05f);
                    return ax < 0.8f && ay < 0.62f ? 1f : 0f;
                }, Center);
            }
        }

        public static Sprite PickupCross
        {
            get
            {
                return Make("pickup_cross", 32, (x, y) =>
                {
                    float ax = Mathf.Abs(x), ay = Mathf.Abs(y + 0.05f);
                    return (ax < 0.14f && ay < 0.45f) || (ay < 0.14f && ax < 0.45f) ? 1f : 0f;
                }, Center);
            }
        }

        public static Sprite PickupCell
        {
            get
            {
                return Make("pickup_cell", 32, (x, y) =>
                {
                    float ax = Mathf.Abs(x);
                    bool body = ax < 0.42f && y > -0.8f && y < 0.6f;
                    bool cap = ax < 0.2f && y >= 0.6f && y < 0.8f;
                    return body || cap ? 1f : 0f;
                }, Center);
            }
        }

        public static Sprite PickupBolt
        {
            get
            {
                return Make("pickup_bolt", 32, (x, y) =>
                {
                    // 번개 모양: 두 개의 기울어진 평행사변형
                    bool upper = y > -0.05f && y < 0.5f && Mathf.Abs(x - (y * 0.5f) + 0.02f) < 0.13f;
                    bool lower = y < 0.05f && y > -0.6f && Mathf.Abs(x - (y * 0.5f) - 0.12f) < 0.13f;
                    return upper || lower ? 1f : 0f;
                }, Center);
            }
        }

        /// <summary>1x1 흰 픽셀 (UI 용).</summary>
        public static Sprite White
        {
            get { return Make("white", 4, (x, y) => 1f, Center); }
        }
    }
}
