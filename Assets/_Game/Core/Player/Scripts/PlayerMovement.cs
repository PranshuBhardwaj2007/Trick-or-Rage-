using UnityEngine;
using UnityEngine.Networking;
using System.Collections;

namespace TrickOrRage
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(SpriteRenderer))]
	[RequireComponent(typeof(AudioSource))]
    public sealed class PlayerMovement : MonoBehaviour
    {
        private const float CrouchHeightScale = 0.65f;

        // [SerializeField] private AudioClip jumpClip;
		[SerializeField, Min(0f)] private float moveSpeed = 6f;
        [SerializeField, Min(0f)] private float jumpStrength = 11f;
        [SerializeField, Min(0f)] private float dashSpeed = 16f;
        [SerializeField, Min(0.01f)] private float dashDuration = 0.14f;
        [SerializeField, Min(0f)] private float dashCooldown = 0.35f;
        [SerializeField] private LayerMask groundLayers;
        [SerializeField, Min(0.01f)] private float groundCheckDistance = 0.08f;
        [Tooltip("Enable for source artwork that faces right. The generated placeholder faces right.")]
        [SerializeField] private bool sourceSpriteFacesRight = true;

        private Rigidbody2D body;
        private Collider2D bodyCollider;
        private CapsuleCollider2D capsuleCollider;
        private Vector2 standingColliderSize;
        private Vector2 standingColliderOffset;
        private SpriteRenderer visual;
        private SpriteRenderer crouchVisual;
        private readonly RaycastHit2D[] groundHits = new RaycastHit2D[8];
        private float horizontalInput;
        private bool jumpRequested;
        private bool dashRequested;
        private double dashEndsAt;
        private double nextDashAt;
        public bool IsGrounded { get; private set; }
        public bool FacingLeft { get; private set; } = true;
        public bool IsCrouching { get; private set; }

        private void Awake()
        {
			if (AudioManager.Instance != null)
			{
				AudioManager.Instance.PreloadFromStreamingAssets("jump", "SFX_Jump_42.wav");
				AudioManager.Instance.PreloadFromStreamingAssets("dash", "SFX_Dash.wav");
				AudioManager.Instance.PreloadFromStreamingAssets("crouch", "SFX_Crouch.wav");
			}
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<Collider2D>();
            capsuleCollider = bodyCollider as CapsuleCollider2D;
            if (capsuleCollider != null)
            {
                standingColliderSize = capsuleCollider.size;
                standingColliderOffset = capsuleCollider.offset;
            }
            visual = GetComponent<SpriteRenderer>();
            UpdateFacing();
        }

        public void SetInput(float horizontal, bool jump, bool dash = false)
        {
            horizontalInput = Mathf.Clamp(horizontal, -1f, 1f);
            jumpRequested |= jump;
            dashRequested |= dash;
        }

        public void ClearInput()
        {
            horizontalInput = 0f;
            jumpRequested = false;
            dashRequested = false;
            dashEndsAt = 0;
        }

        public void SetCrouching(bool crouching)
        {
            if (IsCrouching == crouching) return;
            IsCrouching = crouching;
            if (capsuleCollider != null)
            {
                Vector2 size = standingColliderSize;
                if (crouching) size.y *= CrouchHeightScale;
                capsuleCollider.size = size;
                capsuleCollider.offset = standingColliderOffset +
                    Vector2.down * ((standingColliderSize.y - size.y) * 0.5f);
            }
            if (crouching) {
				dashEndsAt = 0;
				if (AudioManager.Instance != null)
				{
					AudioManager.Instance.PlaySfx("crouch");
				}
			}
            visual.enabled = !crouching;
            if (crouchVisual != null) crouchVisual.enabled = crouching;
        }

        private void LateUpdate()
        {
            if (!IsCrouching) return;
            if (crouchVisual == null)
            {
                var pose = new GameObject("Crouch Pose");
                pose.layer = gameObject.layer;
                pose.transform.SetParent(transform, false);
                pose.transform.localScale = new Vector3(1f, CrouchHeightScale, 1f);
                crouchVisual = pose.AddComponent<SpriteRenderer>();
                crouchVisual.sharedMaterial = visual.sharedMaterial;
                crouchVisual.sortingLayerID = visual.sortingLayerID;
                crouchVisual.sortingOrder = visual.sortingOrder;
            }

            crouchVisual.sprite = visual.sprite;
            crouchVisual.flipX = visual.flipX;
            crouchVisual.color = visual.color;
            if (visual.sprite != null)
                crouchVisual.transform.localPosition = Vector3.up * (visual.sprite.bounds.min.y * (1f - CrouchHeightScale));
        }

        private void FixedUpdate()
        {
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = groundLayers, useTriggers = false };
            int count = bodyCollider.Cast(Vector2.down, filter, groundHits, groundCheckDistance);
            IsGrounded = false;
            for (int i = 0; i < count; i++)
                if (groundHits[i].normal.y > 0.5f && body.linearVelocity.y <= 0.1f)
                    IsGrounded = true;

            double now = Time.fixedTimeAsDouble;
            if (now >= dashEndsAt && Mathf.Abs(horizontalInput) > 0.01f)
            {
                FacingLeft = horizontalInput < 0f;
                UpdateFacing();
            }
			bool dashStarted = false;
            if (!IsCrouching && dashRequested && now >= nextDashAt)
            {
                dashEndsAt = now + dashDuration;
                nextDashAt = dashEndsAt + dashCooldown;
				dashStarted = true;
            }

            float speed = IsCrouching ? moveSpeed * 0.45f : moveSpeed;
            float horizontalSpeed = now < dashEndsAt ? (FacingLeft ? -dashSpeed : dashSpeed) : horizontalInput * speed;
            bool jumping = !IsCrouching && jumpRequested && IsGrounded;
            body.linearVelocity = new Vector2(horizontalSpeed, jumping ? jumpStrength : body.linearVelocity.y);
			if (dashStarted && AudioManager.Instance != null)
			{
				AudioManager.Instance.PlaySfx("dash");
			}
            if (jumping) IsGrounded = false;
			if (jumping && AudioManager.Instance != null)
			{
				AudioManager.Instance.PlaySfx("jump");
			}
            jumpRequested = false;
            dashRequested = false;
        }

        private void UpdateFacing() => visual.flipX = sourceSpriteFacesRight == FacingLeft;
    }
}
