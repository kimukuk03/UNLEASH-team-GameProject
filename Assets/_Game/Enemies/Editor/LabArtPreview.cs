using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// 개발용: 생성된 PNG 들을 확대(최근접)해서 한 장의 미리보기 이미지로 묶는다.
    ///   LabArtPreview.Montage(new[] { "Assets/.../a.png", ... }, 6, "C:/out/preview.png", 1)
    /// rows: 한 줄에 몇 개의 이미지를 놓을지 (0 = 전부 한 줄). 게임에는 영향 없음.
    /// </summary>
    public static class LabArtPreview
    {
        public static string Montage(string[] paths, int scale, string outPath, int perRow = 0, bool lightBackground = false)
        {
            List<Texture2D> texs = new List<Texture2D>();
            foreach (string p in paths)
            {
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                t.LoadImage(File.ReadAllBytes(p));
                texs.Add(t);
            }

            if (perRow <= 0)
            {
                perRow = texs.Count;
            }

            int pad = 6;
            int rows = Mathf.CeilToInt(texs.Count / (float)perRow);
            int[] rowW = new int[rows];
            int[] rowH = new int[rows];
            for (int i = 0; i < texs.Count; i++)
            {
                int r = i / perRow;
                rowW[r] += texs[i].width * scale + pad;
                rowH[r] = Mathf.Max(rowH[r], texs[i].height * scale);
            }

            int W = pad, H = pad;
            for (int r = 0; r < rows; r++)
            {
                W = Mathf.Max(W, rowW[r] + pad);
                H += rowH[r] + pad;
            }

            Texture2D o = new Texture2D(W, H, TextureFormat.RGBA32, false);
            Color32 bg = lightBackground ? new Color32(150, 156, 166, 255) : new Color32(66, 72, 82, 255);
            Color32[] fill = new Color32[W * H];
            for (int i = 0; i < fill.Length; i++)
            {
                fill[i] = bg;
            }

            o.SetPixels32(fill);
            int yTop = pad;
            for (int r = 0; r < rows; r++)
            {
                int x0 = pad;
                for (int k = 0; k < perRow; k++)
                {
                    int i = r * perRow + k;
                    if (i >= texs.Count)
                    {
                        break;
                    }

                    Texture2D t = texs[i];
                    int baseY = H - yTop - rowH[r];
                    for (int y = 0; y < t.height * scale; y++)
                    {
                        for (int x = 0; x < t.width * scale; x++)
                        {
                            Color c = t.GetPixel(x / scale, y / scale);
                            if (c.a > 0.04f)
                            {
                                Color old = o.GetPixel(x0 + x, baseY + y);
                                o.SetPixel(x0 + x, baseY + y, Color.Lerp(old, c, c.a));
                            }
                        }
                    }

                    x0 += t.width * scale + pad;
                }

                yTop += rowH[r] + pad;
            }

            o.Apply();
            File.WriteAllBytes(outPath, o.EncodeToPNG());
            foreach (Texture2D t in texs)
            {
                Object.DestroyImmediate(t);
            }

            Object.DestroyImmediate(o);
            return W + "x" + H;
        }
    }
}
