using UnityEngine;

namespace TrickOrRage
{
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class CandyPickup : MonoBehaviour
    {
        private bool collected;

        private void OnTriggerEnter2D(Collider2D other)
        {
            var game = GameManager.Instance;
            if (collected || game == null) return;

            var player = other.GetComponentInParent<PlayerController>();
            if (!game.Stages.TryAddScore(player, 1)) return;

			if (AudioManager.Instance != null)
			{
				AudioManager.Instance.PlaySfx("candy");
			}
            collected = true;
            gameObject.SetActive(false);
        }

        private void Reset() => GetComponent<BoxCollider2D>().isTrigger = true;
    }
}
