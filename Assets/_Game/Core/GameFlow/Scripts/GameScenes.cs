namespace TrickOrRage
{
    public static class GameScenes
    {
        public const string Boot = "Assets/_Game/Scenes/Boot.unity";
        public const string Title = "Assets/_Game/Scenes/Title.unity";
        public const string StageSelect = "Assets/_Game/Scenes/StageSelect.unity";
        public const string GameOver = "Assets/_Game/Scenes/GameOver.unity";
        public const string GameClear = "Assets/_Game/Scenes/GameClear.unity";

        public static string StagePath(int stageNumber) =>
            $"Assets/_Game/Stages/Stage{stageNumber:00}/Stage{stageNumber:00}.unity";
    }
}
