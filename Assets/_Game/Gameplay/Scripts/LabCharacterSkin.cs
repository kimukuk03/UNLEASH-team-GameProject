using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    public enum LabFacing { Down, Up, Left, Right }

    /// <summary>
    /// 캐릭터 외형 묶음 (클립 이름 × 4방향 프레임). 플레이어/근접 적/스피터/앞으로 추가될 적이 같이 쓴다.
    /// 생성: UNLEASH ▸ Enemies ▸ Build Enemy Assets (연구소 타일셋의 cast 시트를 잘라 만든다).
    /// </summary>
    [CreateAssetMenu(menuName = "UNLEASH/Character Skin")]
    public class LabCharacterSkin : ScriptableObject
    {
        [Serializable]
        public class Clip
        {
            public string name = "idle";
            public float fps = 6f;
            public bool loop = true;
            public Sprite[] down;
            public Sprite[] up;
            public Sprite[] left;
            public Sprite[] right;

            /// <summary>방향 프레임. 없으면 가까운 방향으로 대체 (left↔right 는 flipX 표시).</summary>
            public Sprite[] Get(LabFacing f, out bool flip)
            {
                flip = false;
                Sprite[] s = Pick(f);
                if (Has(s))
                {
                    return s;
                }

                if (f == LabFacing.Left && Has(right))
                {
                    flip = true;
                    return right;
                }

                if (f == LabFacing.Right && Has(left))
                {
                    flip = true;
                    return left;
                }

                if (Has(down))
                {
                    return down;
                }

                if (Has(right))
                {
                    return right;
                }

                return Has(up) ? up : left;
            }

            private Sprite[] Pick(LabFacing f)
            {
                switch (f)
                {
                    case LabFacing.Up: return up;
                    case LabFacing.Left: return left;
                    case LabFacing.Right: return right;
                    default: return down;
                }
            }

            private static bool Has(Sprite[] s)
            {
                return s != null && s.Length > 0 && s[0] != null;
            }
        }

        public List<Clip> clips = new List<Clip>();

        public Clip Find(string clipName)
        {
            for (int i = 0; i < clips.Count; i++)
            {
                if (clips[i].name == clipName)
                {
                    return clips[i];
                }
            }

            return null;
        }
    }
}
