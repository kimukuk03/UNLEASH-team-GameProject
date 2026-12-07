using UnityEngine;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// 아주 작은 픽셀아트 래스터라이저 (y 위쪽이 +, 원점 왼쪽 아래 = Texture2D 와 같음).
    /// 레이어 단위로 그린 뒤 Shade(가장자리 명암) → Over(합성) → Outline(외곽선) 순서로 쓴다.
    /// </summary>
    public class LabPixelCanvas
    {
        public readonly int W;
        public readonly int H;
        public readonly Color32[] Px;

        public LabPixelCanvas(int w, int h)
        {
            W = w;
            H = h;
            Px = new Color32[w * h];
        }

        public static Color32 C(int r, int g, int b, int a = 255)
        {
            return new Color32((byte)r, (byte)g, (byte)b, (byte)a);
        }

        public bool In(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H; }

        public bool Has(int x, int y) { return In(x, y) && Px[y * W + x].a > 0; }

        public Color32 Get(int x, int y) { return In(x, y) ? Px[y * W + x] : new Color32(0, 0, 0, 0); }

        public void Set(int x, int y, Color32 c)
        {
            if (In(x, y))
            {
                Px[y * W + x] = c;
            }
        }

        public void Ellipse(float cx, float cy, float rx, float ry, Color32 c)
        {
            if (rx <= 0f || ry <= 0f)
            {
                return;
            }

            int x0 = Mathf.FloorToInt(cx - rx), x1 = Mathf.CeilToInt(cx + rx);
            int y0 = Mathf.FloorToInt(cy - ry), y1 = Mathf.CeilToInt(cy + ry);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry;
                    if (dx * dx + dy * dy <= 1f)
                    {
                        Set(x, y, c);
                    }
                }
            }
        }

        public void EraseEllipse(float cx, float cy, float rx, float ry)
        {
            Ellipse(cx, cy, rx, ry, new Color32(0, 0, 0, 0));
        }

        public void Ring(float cx, float cy, float r, Color32 c)
        {
            int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1);
            int y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    if (Mathf.Abs(d - r) <= 0.55f)
                    {
                        Set(x, y, c);
                    }
                }
            }
        }

        public void Rect(int x0, int y0, int x1, int y1, Color32 c)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Set(x, y, c);
                }
            }
        }

        public void Poly(Color32 c, params Vector2[] pts)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (Vector2 p in pts)
            {
                minX = Mathf.Min(minX, p.x);
                minY = Mathf.Min(minY, p.y);
                maxX = Mathf.Max(maxX, p.x);
                maxY = Mathf.Max(maxY, p.y);
            }

            for (int y = Mathf.FloorToInt(minY); y <= Mathf.CeilToInt(maxY); y++)
            {
                for (int x = Mathf.FloorToInt(minX); x <= Mathf.CeilToInt(maxX); x++)
                {
                    if (Inside(pts, x + 0.5f, y + 0.5f))
                    {
                        Set(x, y, c);
                    }
                }
            }
        }

        private static bool Inside(Vector2[] p, float x, float y)
        {
            bool inside = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            {
                if ((p[i].y > y) != (p[j].y > y) && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>a → b 로 굵기가 ra → rb 로 변하는 팔다리 (캡슐).</summary>
        public void Limb(float ax, float ay, float bx, float by, float ra, float rb, Color32 c)
        {
            float r = Mathf.Max(ra, rb);
            int x0 = Mathf.FloorToInt(Mathf.Min(ax, bx) - r - 1), x1 = Mathf.CeilToInt(Mathf.Max(ax, bx) + r + 1);
            int y0 = Mathf.FloorToInt(Mathf.Min(ay, by) - r - 1), y1 = Mathf.CeilToInt(Mathf.Max(ay, by) + r + 1);
            Vector2 a = new Vector2(ax, ay), b = new Vector2(bx, by);
            Vector2 ab = b - a;
            float len2 = Mathf.Max(0.0001f, ab.sqrMagnitude);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    float rr = Mathf.Lerp(ra, rb, t);
                    if ((p - (a + ab * t)).sqrMagnitude <= rr * rr)
                    {
                        Set(x, y, c);
                    }
                }
            }
        }

        public void Line(float ax, float ay, float bx, float by, Color32 c)
        {
            int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(bx - ax), Mathf.Abs(by - ay))) + 1;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Set(Mathf.FloorToInt(Mathf.Lerp(ax, bx, t)), Mathf.FloorToInt(Mathf.Lerp(ay, by, t)), c);
            }
        }

        /// <summary>다른 레이어를 위에 덮는다 (알파 블렌드).</summary>
        public void Over(LabPixelCanvas o, int ox = 0, int oy = 0)
        {
            for (int y = 0; y < o.H; y++)
            {
                for (int x = 0; x < o.W; x++)
                {
                    Color32 s = o.Px[y * o.W + x];
                    if (s.a == 0)
                    {
                        continue;
                    }

                    int tx = x + ox, ty = y + oy;
                    if (!In(tx, ty))
                    {
                        continue;
                    }

                    if (s.a == 255)
                    {
                        Px[ty * W + tx] = s;
                    }
                    else
                    {
                        Color d = Px[ty * W + tx];
                        Color sc = s;
                        float a = sc.a + d.a * (1f - sc.a);
                        Color r = a > 0f ? (sc * sc.a + d * d.a * (1f - sc.a)) / a : Color.clear;
                        r.a = a;
                        Px[ty * W + tx] = r;
                    }
                }
            }
        }

        /// <summary>윗/왼쪽 가장자리는 밝게, 아래/오른쪽 가장자리는 어둡게 (픽셀아트식 3톤 명암).</summary>
        public void Shade(Color32 hi, Color32 lo, int depth = 1)
        {
            Color32[] src = (Color32[])Px.Clone();
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (src[y * W + x].a == 0)
                    {
                        continue;
                    }

                    bool top = false, bottom = false;
                    for (int d = 1; d <= depth; d++)
                    {
                        if (!HasIn(src, x, y + d) || !HasIn(src, x - d, y + d))
                        {
                            top = true;
                        }

                        if (!HasIn(src, x, y - d) || !HasIn(src, x + d, y - d) || !HasIn(src, x + d, y))
                        {
                            bottom = true;
                        }
                    }

                    if (bottom)
                    {
                        Px[y * W + x] = lo;
                    }
                    else if (top)
                    {
                        Px[y * W + x] = hi;
                    }
                }
            }
        }

        /// <summary>y 가 낮을수록 어둡게 (몸통 아래쪽 그림자).</summary>
        public void VerticalShade(float yTop, float yBottom, float minFactor)
        {
            for (int y = 0; y < H; y++)
            {
                float k = Mathf.Clamp01((y - yBottom) / Mathf.Max(1f, yTop - yBottom));
                float f = Mathf.Lerp(minFactor, 1f, k);
                for (int x = 0; x < W; x++)
                {
                    Color32 c = Px[y * W + x];
                    if (c.a == 0)
                    {
                        continue;
                    }

                    Px[y * W + x] = new Color32((byte)(c.r * f), (byte)(c.g * f), (byte)(c.b * f), c.a);
                }
            }
        }

        private bool HasIn(Color32[] src, int x, int y)
        {
            return x >= 0 && y >= 0 && x < W && y < H && src[y * W + x].a > 0;
        }

        /// <summary>불투명 픽셀 위에 무작위 얼룩 (피, 때).</summary>
        public void Speckle(Color32 c, float probability, int seed, float yMin = 0f, float yMax = 9999f)
        {
            System.Random rnd = new System.Random(seed);
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (Px[y * W + x].a > 0 && y >= yMin && y <= yMax && rnd.NextDouble() < probability)
                    {
                        Px[y * W + x] = c;
                        if (rnd.NextDouble() < 0.5 && Has(x, y - 1))
                        {
                            Px[(y - 1) * W + x] = c; // 흘러내림
                        }
                    }
                }
            }
        }

        /// <summary>투명 픽셀 중 불투명 픽셀과 맞닿은 곳에 외곽선.</summary>
        public void Outline(Color32 c)
        {
            Color32[] src = (Color32[])Px.Clone();
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (src[y * W + x].a > 0)
                    {
                        continue;
                    }

                    if (HasIn(src, x + 1, y) || HasIn(src, x - 1, y) || HasIn(src, x, y + 1) || HasIn(src, x, y - 1))
                    {
                        Px[y * W + x] = c;
                    }
                }
            }
        }

        /// <summary>mask 가 있는 곳만 남긴다 (glow 레이어를 몸 안쪽으로 자를 때).</summary>
        public void ClipTo(LabPixelCanvas mask)
        {
            for (int i = 0; i < Px.Length; i++)
            {
                if (mask.Px[i].a == 0)
                {
                    Px[i] = new Color32(0, 0, 0, 0);
                }
            }
        }

        public void Blit(LabPixelCanvas sheet, int ox, int oy)
        {
            sheet.Over(this, ox, oy);
        }

        public Texture2D ToTexture()
        {
            Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            t.SetPixels32(Px);
            t.Apply();
            return t;
        }
    }
}
