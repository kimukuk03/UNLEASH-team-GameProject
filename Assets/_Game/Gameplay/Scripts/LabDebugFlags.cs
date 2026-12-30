using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 개발자 Debug Mode 가 켜는 전역 스위치.
    /// 게임 코드는 이 값을 "읽기만" 한다. 전부 기본값(false / 1)이면 원래 게임과 똑같이 동작한다.
    /// Debug Mode 를 끄면(F1) LabDebugMode 가 Reset() 으로 모두 기본값으로 되돌린다.
    /// </summary>
    public static class LabDebugFlags
    {
        /// <summary>플레이어가 받는 모든 피해 무시.</summary>
        public static bool GodMode;

        /// <summary>손전등 배터리가 줄지 않는다.</summary>
        public static bool InfiniteBattery;

        /// <summary>탄약이 줄지 않는다 (재장전도 필요 없음).</summary>
        public static bool InfiniteAmmo;

        /// <summary>플레이어 이동 속도 배율 (PlayerMover.speed 원본은 그대로, 매 프레임 계산에만 곱한다).</summary>
        public static float SpeedMultiplier = 1f;

        /// <summary>적 AI 정지: 이동/공격 판단을 멈춘다 (진행 중이던 공격 한 번은 끝까지 간다).</summary>
        public static bool FreezeAI;

        /// <summary>적이 플레이어를 인식하지 않는다 (새 적: LabCombat.PlayerTargetable, 기존 Monster: 감지 트리거 비활성).</summary>
        public static bool NoAggro;

        public static bool AnyActive
        {
            get { return GodMode || InfiniteBattery || InfiniteAmmo || FreezeAI || NoAggro || !Mathf.Approximately(SpeedMultiplier, 1f); }
        }

        public static void Reset()
        {
            GodMode = false;
            InfiniteBattery = false;
            InfiniteAmmo = false;
            SpeedMultiplier = 1f;
            FreezeAI = false;
            NoAggro = false;
        }
    }

    /// <summary>
    /// 최근 피해 기록 (밸런스 확인용, 최근 10개). 기록만 하고 게임에는 영향이 없다.
    /// 예: "Player <- Melee Swipe : 12", "Boss <- Bullet : 7".
    /// </summary>
    public static class LabDamageLog
    {
        public struct Entry
        {
            public float time;
            public string text;
            public Color color;
        }

        private const int Capacity = 10;
        private static readonly List<Entry> entries = new List<Entry>(Capacity + 1);

        public static IList<Entry> Entries { get { return entries; } }

        public static void Record(string target, string source, float amount, string note = null)
        {
            string text = target + " <- " + (string.IsNullOrEmpty(source) ? "?" : source) + " : " + amount.ToString("0.#");
            if (!string.IsNullOrEmpty(note))
            {
                text += "  (" + note + ")";
            }

            Color c = target == "Player" ? new Color(1f, 0.55f, 0.5f) : new Color(0.65f, 0.9f, 1f);
            if (!string.IsNullOrEmpty(note))
            {
                c = new Color(0.7f, 0.7f, 0.75f);
            }

            // 같은 내용이 짧은 간격으로 반복되면(무적 중 접촉 피해 등) 한 줄로 합친다
            if (entries.Count > 0 && entries[entries.Count - 1].text == text && Time.time - entries[entries.Count - 1].time < 0.5f)
            {
                return;
            }

            entries.Add(new Entry { time = Time.time, text = text, color = c });
            if (entries.Count > Capacity)
            {
                entries.RemoveAt(0);
            }
        }

        public static void Clear()
        {
            entries.Clear();
        }
    }
}
