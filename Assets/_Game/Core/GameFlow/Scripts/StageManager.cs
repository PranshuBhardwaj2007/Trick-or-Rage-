using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TrickOrRage
{
    public sealed class StageManager : MonoBehaviour
    {
        [SerializeField] private PlayerController playerPrefab;
        [SerializeField] private CameraFollow2D cameraPrefab;
        private GameManager game;
        private StageController stage;
        private PlayerHealth health;
        private bool transitioning;
        public PlayerController CurrentPlayer { get; private set; }
        public CameraFollow2D CurrentCamera { get; private set; }
        public int CurrentStageNumber { get; private set; } = 1;
        public double ElapsedStageSeconds { get; private set; }
        public int Score { get; private set; }
        public event Action StageCleared;
        public event Action GameOver;

        internal void Initialize(GameManager owner)
        {
            game = owner;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (health != null) health.Died -= FailStage;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (health != null) health.Died -= FailStage;
            health = null;
            CurrentPlayer = null;
            CurrentCamera = null;
            stage = null;
            transitioning = false;
            ElapsedStageSeconds = 0;
            Score = 0;
            // Search only the loaded scene, never a persistent or unrelated scene.
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var candidate = root.GetComponentInChildren<StageController>();
                if (candidate != null) { stage = candidate; break; }
            }
            if (stage == null)
            {
                game.SetState(scene.path == GameScenes.GameOver ? GameState.GameOver :
                    scene.path == GameScenes.GameClear ? GameState.StageCleared : GameState.MainMenu);
                return;
            }
            if (!stage.HasRequiredReferences || playerPrefab == null || cameraPrefab == null)
            {
                game.SetState(GameState.MainMenu);
                Debug.LogError("Stage setup is incomplete: check StageController and GameManager prefab references.", stage);
                return;
            }
            for (int i = 1; i <= 3; i++)
                if (scene.path == GameScenes.StagePath(i)) CurrentStageNumber = i;
            game.SetState(GameState.Playing);
            CurrentPlayer = Instantiate(playerPrefab, stage.SpawnPoint.position, Quaternion.identity);
            CurrentCamera = Instantiate(cameraPrefab);
            CurrentCamera.Configure(CurrentPlayer.transform, stage.CameraWorldBounds);
            health = CurrentPlayer.GetComponent<PlayerHealth>();
            health.Died += FailStage;
        }

        private void Update()
        {
            if (transitioning || game == null || game.State != GameState.Playing ||
                CurrentPlayer == null || stage == null) return;

            ElapsedStageSeconds += Time.deltaTime;
            if (CurrentPlayer.transform.position.y < stage.DeathY)
			{
				if (AudioManager.Instance != null)
				{
					AudioManager.Instance.PlaySfx("fall");
				}
				health.Kill();
			}
        }

        public bool TryAddScore(PlayerController player, int points)
        {
            if (transitioning || game.State != GameState.Playing || player == null ||
                player != CurrentPlayer || health == null || health.IsDead) return false;

            Score += points;
            return true;
        }

        public void LoadStage(int stageNumber)
        {
            if (stageNumber < 1 || stageNumber > 3)
                throw new ArgumentOutOfRangeException(nameof(stageNumber));
            LoadScene(GameScenes.StagePath(stageNumber));
        }

        public void LoadScene(string scenePath)
        {
            if (transitioning) return;
            if (!Application.CanStreamedLevelBeLoaded(scenePath))
            {
                Debug.LogError($"Scene is missing from the build scene list: {scenePath}");
                return;
            }
            transitioning = true;
            SceneManager.LoadScene(scenePath);
        }

        public void CompleteStage()
        {
            if (transitioning || game.State != GameState.Playing) return;
            game.SetState(GameState.StageCleared);
            StageCleared?.Invoke();
            LoadScene(GameScenes.GameClear);
        }

        public void FailStage()
        {
            if (transitioning || game.State != GameState.Playing) return;
            game.SetState(GameState.GameOver);
            GameOver?.Invoke();
            if (CurrentPlayer != null && CurrentPlayer.DiedFromCrouching)
            {
                StartCoroutine(ShowCrouchDeath());
                return;
            }
            LoadScene(GameScenes.GameOver);
        }

        private IEnumerator ShowCrouchDeath()
        {
            yield return new WaitForSecondsRealtime(PlayerController.CrouchDeathEffectDuration);
            if (game.State == GameState.GameOver && CurrentPlayer != null && CurrentPlayer.DiedFromCrouching)
                LoadScene(GameScenes.GameOver);
        }
    }
}
