using UnityEngine;
using UnityEngine.UI;

namespace TrickOrRage
{
    public sealed class GameplayHud : MonoBehaviour
    {
        [SerializeField] private Text status;
        private void Update()
        {
            var stages = GameManager.Instance != null ? GameManager.Instance.Stages : null;
            var player = stages != null ? stages.CurrentPlayer : null;
            if (status == null || player == null) return;
            var health = player.GetComponent<PlayerHealth>();
            var elapsedSeconds = (long)stages.ElapsedStageSeconds;
            status.text = $"STAGE {stages.CurrentStageNumber:00}" +
                $"   SCORE {stages.Score}   TIME {elapsedSeconds / 60:00}:{elapsedSeconds % 60:00}" +
                "\n<-- GOAL   |   A/D or Arrows: Move   Space: Jump   Shift: Dash   Left Ctrl: Crouch   F: Shoot (Score > 0)";
        }
    }
}
