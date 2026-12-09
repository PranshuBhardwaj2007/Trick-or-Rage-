using UnityEngine;

namespace TrickOrRage
{
    public enum GameState { MainMenu, Playing, GameOver, StageCleared }

    [DefaultExecutionOrder(-1000)]
    [RequireComponent(typeof(StageManager))]
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        public GameState State { get; private set; } = GameState.MainMenu;
        public StageManager Stages { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Stages = GetComponent<StageManager>();
            Stages.Initialize(this);
        }

        internal void SetState(GameState state) => State = state;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
