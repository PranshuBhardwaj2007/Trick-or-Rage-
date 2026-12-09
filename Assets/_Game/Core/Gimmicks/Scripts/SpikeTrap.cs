using UnityEngine;

namespace TrickOrRage
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer))]
    public sealed class SpikeTrap : MonoBehaviour
    {
        private enum TrapMode { PopUp, Slide }

        [SerializeField] private TrapMode mode;
        [SerializeField, Min(0.1f)] private float triggerRange = 2f;
        [SerializeField, Min(0.1f)] private float exposedSeconds = 0.6f;
        [SerializeField] private float slideOffset = -2.5f;
        [SerializeField, Min(0.1f)] private float slideSpeed = 9f;
        [SerializeField] private bool instantKill = true;
        [SerializeField, Min(1)] private int contactDamage = 1;
        [SerializeField] private GameObject popUpMessage;

        private Rigidbody2D body;
        private BoxCollider2D hitbox;
        private SpriteRenderer visual;
        private bool triggered;
        private float retractAt;
        private Vector2 slideTarget;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            hitbox = GetComponent<BoxCollider2D>();
            visual = GetComponent<SpriteRenderer>();
            body.bodyType = mode == TrapMode.PopUp ? RigidbodyType2D.Static : RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            body.constraints = RigidbodyConstraints2D.FreezeRotation;
            hitbox.isTrigger = true;
            slideTarget = body.position + Vector2.right * slideOffset;
            if (popUpMessage != null) popUpMessage.SetActive(false);
            SetExposed(mode == TrapMode.Slide);
        }

        private void FixedUpdate()
        {
            var game = GameManager.Instance;
            if (game == null || game.State != GameState.Playing) return;

            var player = game.Stages.CurrentPlayer;
            if (player == null) return;

            Vector2 separation = (Vector2)player.transform.position - body.position;
            bool inRange = separation.sqrMagnitude <= triggerRange * triggerRange;
            if (mode == TrapMode.PopUp)
            {
                UpdatePopUp(inRange);
                return;
            }

            if (!triggered && inRange &&
                !player.GetComponent<PlayerMovement>().IsGrounded &&
                player.GetComponent<Rigidbody2D>().linearVelocity.y > 0f)
                triggered = true;

            if (triggered)
                body.MovePosition(Vector2.MoveTowards(body.position, slideTarget, slideSpeed * Time.fixedDeltaTime));
        }

        private void UpdatePopUp(bool inRange)
        {
            if (!triggered && inRange)
            {
                triggered = true;
                retractAt = Time.fixedTime + exposedSeconds;
                SetExposed(true);
                if (popUpMessage != null) popUpMessage.SetActive(true);
            }
            else if (triggered && !inRange && Time.fixedTime >= retractAt)
            {
                SetExposed(false);
                triggered = false;
            }
        }

        private void SetExposed(bool exposed)
        {
            hitbox.enabled = exposed;
            visual.enabled = exposed;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            var game = GameManager.Instance;
            if (!isActiveAndEnabled || !hitbox.enabled || game == null || game.State != GameState.Playing) return;

            var player = other.GetComponentInParent<PlayerController>();
            if (player == null || player != game.Stages.CurrentPlayer) return;

            var health = player.GetComponent<PlayerHealth>();
            if (instantKill) {
				if (AudioManager.Instance != null)
				{
					AudioManager.Instance.PlaySfx("spike");
				}
				health.Kill();
			}
            else health.TakeDamage(contactDamage);
        }
    }
}
