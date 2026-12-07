using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Unleash.Enemies.EditorTools
{
    /// <summary>
    /// 프로토타입용 효과음을 절차적으로 합성해 WAV 로 저장한다 (외부 음원 없이 재현 가능).
    /// 사운드 디자이너가 실제 음원을 만들면 같은 파일명으로 덮어쓰거나 씬의 LabSfx 목록에서 교체하면 된다.
    /// </summary>
    public static class LabSfxGenerator
    {
        public const string AudioDir = "Assets/_Game/Enemies/Audio";
        private const int Rate = 22050;

        [MenuItem("UNLEASH/Enemies/Generate SFX (WAV)", priority = 21)]
        public static void GenerateAll()
        {
            Directory.CreateDirectory(AudioDir);
            System.Random rnd = new System.Random(1234);

            Write("sfx_spit", 0.28f, (t, k) =>
            {
                float n = Noise(rnd) * Env(k, 0.01f, 0.6f) * 0.7f;
                float tone = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 140f, k) * t) * Env(k, 0.005f, 0.4f) * 0.5f;
                return n * Band(k) + tone;
            });

            float lp = 0f;
            Write("sfx_acid_splat", 0.45f, (t, k) =>
            {
                lp = Mathf.Lerp(lp, Noise(rnd), 0.25f);
                float crackle = rnd.NextDouble() < 0.02 * (1 - k) ? (float)(rnd.NextDouble() * 2 - 1) : 0f;
                return (lp * 1.4f + crackle) * Env(k, 0.005f, 0.9f);
            });

            float lp2 = 0f;
            Write("sfx_acid_burn", 0.25f, (t, k) =>
            {
                lp2 = Mathf.Lerp(lp2, Noise(rnd), 0.6f);
                return (Noise(rnd) - lp2) * 0.6f * Env(k, 0.02f, 0.7f);
            });

            Write("sfx_spitter_charge", 0.7f, (t, k) =>
            {
                float f = Mathf.Lerp(90f, 260f, k * k);
                float gurgle = Mathf.Sin(2f * Mathf.PI * f * t + Mathf.Sin(2f * Mathf.PI * 23f * t) * 3f);
                return gurgle * 0.35f * Env(k, 0.3f, 0.1f) + Noise(rnd) * 0.08f * k;
            });

            Write("sfx_spitter_alert", 0.5f, (t, k) => Saw(Mathf.Lerp(300f, 520f, Mathf.Sin(k * Mathf.PI)) * t) * 0.3f * Env(k, 0.05f, 0.5f) + Noise(rnd) * 0.1f * Env(k, 0.05f, 0.5f));

            float lp3 = 0f;
            Write("sfx_mob_die", 0.6f, (t, k) =>
            {
                lp3 = Mathf.Lerp(lp3, Noise(rnd), 0.12f);
                float wob = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 18f * t);
                return lp3 * 2.2f * wob * Env(k, 0.01f, 0.8f) + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 60f, k) * t) * 0.3f * Env(k, 0.01f, 0.5f);
            });

            Write("sfx_spitter_die", 0.55f, (t, k) => Noise(rnd) * 0.6f * Env(k, 0.002f, 0.4f) + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(500f, 120f, k) * t) * 0.35f * Env(k, 0.01f, 0.6f));

            Write("sfx_mob_swipe", 0.22f, (t, k) => Noise(rnd) * Mathf.Sin(k * Mathf.PI) * 0.55f);

            Write("sfx_shield_break", 0.45f, (t, k) =>
            {
                float s = 0f;
                float[] f = { 1320f, 1760f, 2350f, 2980f };
                for (int i = 0; i < f.Length; i++)
                {
                    s += Mathf.Sin(2f * Mathf.PI * f[i] * t) * Mathf.Exp(-k * (6f + i * 3f));
                }

                return s * 0.18f + Noise(rnd) * 0.35f * Mathf.Exp(-k * 14f);
            });

            Write("sfx_deflect", 0.14f, (t, k) => (Mathf.Sin(2f * Mathf.PI * 1900f * t) + Mathf.Sin(2f * Mathf.PI * 2730f * t) * 0.6f) * 0.25f * Mathf.Exp(-k * 7f));

            // 총알이 벽에 맞는 소리: 짧은 금속 틱 + 먼지
            Write("sfx_ricochet", 0.12f, (t, k) => (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(3200f, 2100f, k) * t) * 0.3f + Noise(rnd) * 0.5f) * Mathf.Exp(-k * 9f));

            Write("sfx_player_hurt", 0.25f, (t, k) => Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 70f, k) * t) * 0.6f * Env(k, 0.003f, 0.6f) + Noise(rnd) * 0.25f * Env(k, 0.002f, 0.3f));

            Write("sfx_player_die", 1.2f, (t, k) => Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(140f, 35f, k) * t) * 0.5f * Env(k, 0.01f, 0.9f) + Noise(rnd) * 0.15f * Env(k, 0.01f, 0.5f));

            Write("sfx_pickup", 0.3f, (t, k) => Mathf.Sin(2f * Mathf.PI * (k < 0.45f ? 880f : 1320f) * t) * 0.3f * Env(k, 0.01f, 0.4f));

            Write("sfx_checkpoint", 0.9f, (t, k) => (Mathf.Sin(2f * Mathf.PI * 523f * t) + Mathf.Sin(2f * Mathf.PI * 659f * t) * (k > 0.2f ? 1f : 0f) + Mathf.Sin(2f * Mathf.PI * 784f * t) * (k > 0.4f ? 1f : 0f)) * 0.14f * Env(k, 0.02f, 0.7f));

            Write("sfx_flash_off", 0.18f, (t, k) => (Square(120f * t) * 0.2f + Noise(rnd) * 0.15f) * Env(k, 0.002f, 0.5f));

            // ── 보스 ──
            float lpR = 0f;
            Write("sfx_boss_roar", 2.0f, (t, k) =>
            {
                float vib = Mathf.Sin(2f * Mathf.PI * 7f * t) * 6f;
                float f = Mathf.Lerp(95f, 70f, k) + vib;
                float voice = Saw(f * t) * 0.5f + Saw(f * 1.51f * t) * 0.3f + Saw(f * 0.5f * t) * 0.4f;
                lpR = Mathf.Lerp(lpR, Noise(rnd), 0.2f);
                float s = (voice + lpR * 1.5f) * Env(k, 0.12f, 0.45f);
                return (float)Math.Tanh(s * 1.8f) * 0.6f;
            });

            Write("sfx_boss_scream", 1.4f, (t, k) =>
            {
                float trem = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 22f * t);
                float s = Saw(Mathf.Lerp(380f, 520f, Mathf.Sin(k * 3f)) * t) * 0.4f + Saw(611f * t) * 0.25f + Saw(193f * t) * 0.35f + Noise(rnd) * 0.4f;
                return (float)Math.Tanh(s * trem * 2.2f) * 0.55f * Env(k, 0.03f, 0.35f);
            });

            Write("sfx_boss_inhale", 1.2f, (t, k) => Noise(rnd) * 0.35f * k * k + Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(60f, 140f, k) * t) * 0.2f * k);

            float lpS = 0f;
            Write("sfx_boss_slam", 0.8f, (t, k) =>
            {
                lpS = Mathf.Lerp(lpS, Noise(rnd), 0.08f);
                return (Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(80f, 32f, k) * t) * 0.9f + lpS * 2.5f) * Env(k, 0.002f, 0.75f) * 0.7f;
            });

            Write("sfx_boss_swipe", 0.4f, (t, k) => (Noise(rnd) * 0.6f + Saw(Mathf.Lerp(200f, 80f, k) * t) * 0.2f) * Mathf.Sin(Mathf.Clamp01(k * 1.3f) * Mathf.PI) * 0.7f);

            Write("sfx_boss_windup", 0.5f, (t, k) => (float)Math.Tanh((Saw(Mathf.Lerp(60f, 90f, k) * t) * 0.6f + Noise(rnd) * 0.2f) * 2f) * 0.35f * Env(k, 0.2f, 0.3f));

            Write("sfx_boss_lunge", 0.6f, (t, k) => (Noise(rnd) * 0.5f + Saw(Mathf.Lerp(120f, 60f, k) * t) * 0.4f) * Env(k, 0.02f, 0.6f) * 0.7f);

            Write("sfx_boss_guard", 0.35f, (t, k) => (Mathf.Sin(2f * Mathf.PI * 140f * t) * 0.5f + Noise(rnd) * 0.25f) * Env(k, 0.005f, 0.5f));

            float lpD = 0f;
            Write("sfx_boss_die", 3.2f, (t, k) =>
            {
                lpD = Mathf.Lerp(lpD, Noise(rnd), 0.1f);
                float f = Mathf.Lerp(110f, 30f, k);
                float s = Saw(f * t) * 0.5f + Saw(f * 1.33f * t) * 0.3f + lpD * 2f;
                return (float)Math.Tanh(s * 2f) * 0.6f * Env(k, 0.05f, 0.6f);
            });

            AssetDatabase.Refresh();
            Debug.Log("[LabSfxGenerator] 생성 완료: " + AudioDir);
        }

        private static float Noise(System.Random r) { return (float)(r.NextDouble() * 2.0 - 1.0); }

        private static float Saw(float phase) { return 2f * (phase - Mathf.Floor(phase + 0.5f)); }

        private static float Square(float phase) { return Mathf.Repeat(phase, 1f) < 0.5f ? 1f : -1f; }

        private static float Band(float k) { return 0.6f + 0.4f * Mathf.Sin(k * 40f); }

        /// <summary>attack 비율 동안 올라가고, 끝 release 비율 동안 내려가는 포락선.</summary>
        private static float Env(float k, float attack, float release)
        {
            float a = attack > 0f ? Mathf.Clamp01(k / attack) : 1f;
            float r = release > 0f ? Mathf.Clamp01((1f - k) / release) : 1f;
            return a * r;
        }

        private static void Write(string name, float seconds, Func<float, float, float> gen)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            short[] data = new short[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float v = Mathf.Clamp(gen(t, i / (float)n), -1f, 1f);
                data[i] = (short)(v * 32000f);
            }

            using (FileStream fs = new FileStream(Path.Combine(AudioDir, name + ".wav"), FileMode.Create))
            using (BinaryWriter w = new BinaryWriter(fs))
            {
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + n * 2);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(Rate);
                w.Write(Rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(n * 2);
                foreach (short s in data)
                {
                    w.Write(s);
                }
            }
        }
    }
}
