using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace TrickOrRage
{
    public sealed class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [SerializeField, Min(1)] private int sfxPoolSize = 8;

        private readonly Dictionary<string, AudioClip> clipCache = new Dictionary<string, AudioClip>();
        private readonly HashSet<string> loadingKeys = new HashSet<string>();
        private readonly List<AudioSource> sfxPool = new List<AudioSource>();
        private int nextSourceIndex;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
			DontDestroyOnLoad(gameObject);

            for (int i = 0; i < sfxPoolSize; i++)
            {
                var child = new GameObject($"SFX_Source_{i}");
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                sfxPool.Add(src);
            }
			PreloadFromStreamingAssets("fall", "SFX_Fall.wav");
			PreloadFromStreamingAssets("fire", "SFX_Fire.wav");
			PreloadFromStreamingAssets("spike", "SFX_Spike.wav");
			// PreloadFromStreamingAssets("frank", "SFX_Frank.wav");
			PreloadFromStreamingAssets("candy", "SFX_Candy.wav");
        }

        public void PreloadFromStreamingAssets(string key, string fileName, AudioType audioType = AudioType.WAV)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(fileName)) return;
            if (clipCache.ContainsKey(key) || loadingKeys.Contains(key)) return;

            string fullPath = System.IO.Path.Combine(Application.streamingAssetsPath, fileName);
            StartCoroutine(LoadClipCoroutine(key, fullPath, audioType));
        }

        public void RegisterClip(string key, AudioClip clip)
        {
            if (!string.IsNullOrWhiteSpace(key) && clip != null)
            {
                clipCache[key] = clip;
            }
        }

        public void PlaySfx(string key, float volumeScale = 1f, float pitchMin = 1f, float pitchMax = 1f)
        {
            if (!clipCache.TryGetValue(key, out AudioClip clip) || clip == null || sfxPool.Count == 0)
                return;

            AudioSource source = sfxPool[nextSourceIndex];
            nextSourceIndex = (nextSourceIndex + 1) % sfxPool.Count;

            source.pitch = UnityEngine.Random.Range(pitchMin, pitchMax);
            source.PlayOneShot(clip, volumeScale);
        }

        private IEnumerator LoadClipCoroutine(string key, string fullPath, AudioType audioType)
        {
            loadingKeys.Add(key);

            string uri;
            if (fullPath.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                fullPath.StartsWith("jar:", StringComparison.OrdinalIgnoreCase))
            {
                uri = fullPath;
            }
            else
            {
                uri = new Uri(fullPath).AbsoluteUri;
            }

            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, audioType))
            {
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success)
                {
                    clipCache[key] = DownloadHandlerAudioClip.GetContent(request);
                }
                else
                {
                    Debug.LogError($"[AudioManager] Failed to load '{key}' from '{uri}': {request.error}");
                }
            }

            loadingKeys.Remove(key);
        }
    }
}