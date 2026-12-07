using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 사운드 훅. 코드에서는 LabSfx.Play("boss_roar", pos) 처럼 이름으로만 부른다.
    /// 클립은 씬의 LabSfx(Systems/GameSystems) 컴포넌트 목록에서 교체하면 된다 (없으면 조용히 무시).
    /// 탑다운이므로 2D 사운드 + 플레이어와의 거리로 볼륨만 줄인다.
    /// </summary>
    public class LabSfx : MonoBehaviour
    {
        [Serializable]
        public class Entry
        {
            public string id;
            public AudioClip[] clips;
            [Range(0f, 1f)] public float volume = 0.8f;
        }

        [SerializeField] private Entry[] entries = new Entry[0];
        [SerializeField] private int voices = 14;
        [SerializeField] private float hearingRange = 20f;

        private static LabSfx instance;
        private readonly Dictionary<string, Entry> map = new Dictionary<string, Entry>();
        private AudioSource[] pool;
        private int next;
        private readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();

        private void Awake()
        {
            instance = this;
            foreach (Entry e in entries)
            {
                if (e != null && !string.IsNullOrEmpty(e.id))
                {
                    map[e.id] = e;
                }
            }

            pool = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                AudioSource a = gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 0f;
                pool[i] = a;
            }
        }

        public static void Play(string id, Vector2 position, float pitchVariance = 0.06f, float volumeScale = 1f)
        {
            if (instance == null)
            {
                return;
            }

            instance.PlayInternal(id, position, pitchVariance, volumeScale);
        }

        private void PlayInternal(string id, Vector2 position, float pitchVariance, float volumeScale)
        {
            Entry e;
            if (!map.TryGetValue(id, out e) || e.clips == null || e.clips.Length == 0)
            {
                return;
            }

            // 같은 소리가 한 프레임에 여러 번 겹치지 않게
            float last;
            if (lastPlayed.TryGetValue(id, out last) && Time.time - last < 0.04f)
            {
                return;
            }

            lastPlayed[id] = Time.time;

            float vol = e.volume * volumeScale;
            Transform p = LabCombat.Player;
            if (p != null)
            {
                float d = Vector2.Distance(p.position, position);
                vol *= Mathf.Clamp01(1f - d / hearingRange);
            }

            if (vol <= 0.01f)
            {
                return;
            }

            AudioClip clip = e.clips[UnityEngine.Random.Range(0, e.clips.Length)];
            if (clip == null)
            {
                return;
            }

            AudioSource a = pool[next];
            next = (next + 1) % pool.Length;
            a.pitch = 1f + UnityEngine.Random.Range(-pitchVariance, pitchVariance);
            a.PlayOneShot(clip, vol);
        }
    }
}
