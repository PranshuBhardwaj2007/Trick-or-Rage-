using UnityEngine;

namespace TrickOrRage
{
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class GoalTrigger : MonoBehaviour
    {
        private bool completed;
        private void OnTriggerEnter2D(Collider2D other)
        {
            var player = other.GetComponentInParent<PlayerController>();
            var game = GameManager.Instance;
            if (completed || player == null || game == null || game.State != GameState.Playing ||
                game.Stages.CurrentPlayer != player || player.GetComponent<PlayerHealth>().IsDead) return;
            completed = true;
            game.Stages.CompleteStage();
        }

        private void Reset() => GetComponent<BoxCollider2D>().isTrigger = true;
    }
}
