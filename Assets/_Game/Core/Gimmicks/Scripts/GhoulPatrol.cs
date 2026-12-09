using UnityEngine;

namespace TrickOrRage
{
    [RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class GhoulPatrol : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float patrolDistance = 2f;
        [SerializeField, Min(0f)] private float speed = 1.5f;
        // [SerializeField, Min(1)] private int contactDamage = 3;
        [SerializeField, Min(0.1f)] private float damageInterval = 1f;
        [SerializeField] private SpriteRenderer sprite;
        [SerializeField] private bool requiresCrouch;
        [SerializeField] private bool animateShamble;

        private Rigidbody2D body;
        private Vector3 spriteRestPosition;
        private float originX;
        private float nextDamageTime;
        private int direction = -1;

        private void Reset()
        {
            GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Kinematic;
            GetComponent<BoxCollider2D>().isTrigger = true;
            sprite = GetComponentInChildren<SpriteRenderer>();
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            originX = body.position.x;
            if (sprite != null) spriteRestPosition = sprite.transform.localPosition;
            UpdateFacing();
        }

        private void LateUpdate()
        {
            if (!animateShamble || sprite == null || sprite.transform == transform ||
                !CanAct() || speed <= 0f || patrolDistance <= 0f) return;

            float stride = Time.time * (2f * Mathf.PI / 1.1f);
            sprite.transform.localPosition = spriteRestPosition + Vector3.up * (0.12f * Mathf.Abs(Mathf.Sin(stride)));
            sprite.transform.localRotation = Quaternion.Euler(0f, 0f, 2.2f * Mathf.Sin(stride));
        }

        private void FixedUpdate()
        {
            if (!CanAct() || patrolDistance <= 0f || speed <= 0f) return;

            Vector2 position = body.position;
            float endpoint = originX + direction * patrolDistance;
            if (position.x == endpoint)
            {
                direction = -direction;
                UpdateFacing();
                endpoint = originX + direction * patrolDistance;
            }

            position.x = Mathf.MoveTowards(position.x, endpoint, speed * Time.fixedDeltaTime);
            body.MovePosition(position);
        }

        private void OnTriggerEnter2D(Collider2D other) => DamagePlayer(other);
        private void OnTriggerStay2D(Collider2D other) => DamagePlayer(other);

        private void DamagePlayer(Collider2D other)
        {
            if (!isActiveAndEnabled || !CanAct()) return;

            var player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.TryGetComponent(out PlayerHealth health) || health.IsDead) return;

            if (requiresCrouch)
            {
                if (!player.GetComponent<PlayerMovement>().IsCrouching) health.Kill();
                return;
            }

            if (Time.time < nextDamageTime) return;
            nextDamageTime = Time.time + damageInterval;
            health.Kill();
        }

        private void UpdateFacing()
        {
            if (sprite != null) sprite.flipX = direction < 0;
        }

        private static bool CanAct()
        {
            var game = GameManager.Instance;
            return game == null || game.State == GameState.Playing;
        }
    }
}
