using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrickOrRage
{
    [RequireComponent(typeof(GameManager))]
    public sealed class MenuMusic : MonoBehaviour
    {
        [SerializeField] private AudioClip menuTrack;
        [SerializeField, Range(0f, 1f)] private float volume = 0.5f;
        [SerializeField] private AudioClip stage1Track;
        [SerializeField, Range(0f, 1f)] private float stage1Volume = 0.07f;
        [SerializeField] private AudioClip stage2Track;
        [SerializeField, Range(0f, 1f)] private float stage2Volume = 0.07f;
        [SerializeField] private AudioClip stage3Track;
        [SerializeField, Range(0f, 1f)] private float stage3Volume = 0.075f;

        private AudioSource source;

        private void Awake()
        {
            if (GameManager.Instance != GetComponent<GameManager>())
            {
                enabled = false;
                return;
            }

            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = volume;
        }

        private void OnEnable() => SceneManager.activeSceneChanged += OnActiveSceneChanged;

        private void Start() => UpdatePlayback(SceneManager.GetActiveScene());

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (source != null) source.Stop();
        }

        private void OnActiveSceneChanged(Scene previous, Scene current) => UpdatePlayback(current);

        private void UpdatePlayback(Scene scene)
        {
            if (source == null) return;

            AudioClip track = null;
            float trackVolume = volume;
            bool isResultScreen = scene.path == GameScenes.GameOver || scene.path == GameScenes.GameClear;
            if (scene.path == GameScenes.Title || scene.path == GameScenes.StageSelect)
            {
                track = menuTrack;
            }
            else if (scene.path == GameScenes.StagePath(1) ||
                (isResultScreen && source.isPlaying && source.clip == stage1Track))
            {
                track = stage1Track;
                trackVolume = stage1Volume;
            }
            else if (scene.path == GameScenes.StagePath(2) ||
                (isResultScreen && source.isPlaying && source.clip == stage2Track))
            {
                track = stage2Track;
                trackVolume = stage2Volume;
            }
            else if (scene.path == GameScenes.StagePath(3) ||
                (isResultScreen && source.isPlaying && source.clip == stage3Track))
            {
                track = stage3Track;
                trackVolume = stage3Volume;
            }

            if (source.clip != track)
            {
                source.Stop();
                source.clip = track;
            }

            source.volume = trackVolume;
            if (track != null && !source.isPlaying) source.Play();
        }
    }
}
