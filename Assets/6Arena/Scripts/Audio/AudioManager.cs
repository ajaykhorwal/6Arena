using System.Collections.Generic;
using UnityEngine;

namespace SixArena.Audio
{
    /// <summary>
    /// Pooled 3D/2D audio manager for gunfire, footsteps, explosions, UI clicks, and zone warnings.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioManager : MonoBehaviour
    {
        [SerializeField, Min(4)] private int initialPoolSize = 16;
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioSource ambientSource;

        private readonly Queue<AudioSource> pool = new Queue<AudioSource>();

        public static AudioManager Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            for (int i = 0; i < initialPoolSize; i++)
                pool.Enqueue(CreatePooledSource());
        }

        public void PlayClipAtPosition(AudioClip clip, Vector3 worldPosition, float volume = 1f, float spatialBlend = 1f)
        {
            if (clip == null)
                return;

            AudioSource src = pool.Count > 0 ? pool.Dequeue() : CreatePooledSource();
            src.transform.position = worldPosition;
            src.spatialBlend = spatialBlend;
            src.volume = Mathf.Clamp01(volume);
            src.clip = clip;
            src.gameObject.SetActive(true);
            src.Play();
            StartCoroutine(ReturnWhenDone(src, clip.length + 0.1f));
        }

        public void PlayUiClip(AudioClip clip, float volume = 0.8f)
        {
            PlayClipAtPosition(clip, Vector3.zero, volume, 0f);
        }

        private AudioSource CreatePooledSource()
        {
            var go = new GameObject("PooledAudioSource");
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.minDistance = 2f;
            src.maxDistance = 85f;
            src.rolloffMode = AudioRolloffMode.Linear;
            go.SetActive(false);
            return src;
        }

        private System.Collections.IEnumerator ReturnWhenDone(AudioSource src, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (src != null)
            {
                src.Stop();
                src.gameObject.SetActive(false);
                pool.Enqueue(src);
            }
        }
    }
}
