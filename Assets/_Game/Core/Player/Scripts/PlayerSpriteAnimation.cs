using UnityEngine;

namespace TrickOrRage
{
    [RequireComponent(typeof(PlayerMovement), typeof(Rigidbody2D), typeof(SpriteRenderer))]
    public sealed class PlayerSpriteAnimation : MonoBehaviour
    {
        [SerializeField] private Sprite[] idle;
        [SerializeField] private Sprite[] run;
        [SerializeField] private Sprite jump;
        [SerializeField] private Sprite fall;

        private PlayerMovement movement;
        private Rigidbody2D body;
        private SpriteRenderer visual;
        private Sprite restSprite;
        private bool wasGrounded;
        private bool wasRunning;
        private float cycleTime;

        private void Awake()
        {
            movement = GetComponent<PlayerMovement>();
            body = GetComponent<Rigidbody2D>();
            visual = GetComponent<SpriteRenderer>();
            restSprite = visual.sprite;
        }

        private void OnEnable()
        {
            cycleTime = 0f;
            wasGrounded = false;
        }

        private void LateUpdate()
        {
            Vector2 velocity = body.linearVelocity;
            bool grounded = movement.IsGrounded;
            bool running = grounded && Mathf.Abs(velocity.x) > 0.1f;

            if (grounded != wasGrounded || running != wasRunning)
                cycleTime = 0f;

            wasGrounded = grounded;
            wasRunning = running;

            if (!grounded)
            {
                visual.sprite = (velocity.y > 0f ? jump : fall) ?? restSprite;
                return;
            }

            Sprite[] frames = running ? run : idle;
            if (frames == null || frames.Length == 0)
            {
                visual.sprite = restSprite;
                return;
            }

            float frameDuration = running ? 0.09f : 0.22f;
            float loopDuration = running ? frames.Length * frameDuration : 2.4f + frames.Length * frameDuration;
            cycleTime = Mathf.Repeat(cycleTime + Time.deltaTime, loopDuration);
            int frame = running ? Mathf.FloorToInt(cycleTime / frameDuration)
                : Mathf.FloorToInt(Mathf.Max(0f, cycleTime - 2.4f) / frameDuration);
            visual.sprite = frames[Mathf.Min(frame, frames.Length - 1)] ?? restSprite;
        }
    }
}
