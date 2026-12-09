using UnityEngine;
using UnityEngine.InputSystem;

namespace TrickOrRage
{
    [RequireComponent(typeof(PlayerMovement), typeof(PlayerHealth))]
    public sealed class PlayerController : MonoBehaviour
    {
        internal const float CrouchDeathEffectDuration = 0.55f;
        private const double CrouchLimitSeconds = 3;
        private PlayerMovement movement;
        private PlayerHealth health;
        private InputAction move;
        private InputAction jump;
        private InputAction dash;
        private InputAction crouch;
        private double crouchStartedAt;
        internal bool DiedFromCrouching { get; private set; }

        private void Awake()
        {
            movement = GetComponent<PlayerMovement>();
            health = GetComponent<PlayerHealth>();
            move = new InputAction("Move", InputActionType.Value);
            move.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            move.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            move.AddBinding("<Gamepad>/leftStick/x").WithProcessor("axisDeadzone");
            move.AddBinding("<Gamepad>/dpad/x");
            jump = new InputAction("Jump", InputActionType.Button);
            jump.AddBinding("<Keyboard>/space");
            jump.AddBinding("<Gamepad>/buttonSouth");
            dash = new InputAction("Dash", InputActionType.Button, "<Keyboard>/shift");
            crouch = new InputAction("Crouch", InputActionType.Button, "<Keyboard>/leftCtrl");
        }

        private void OnEnable() { move.Enable(); jump.Enable(); dash.Enable(); crouch.Enable(); }
        private void OnDisable()
        {
            move.Disable();
            jump.Disable();
            dash.Disable();
            crouch.Disable();
            movement.ClearInput();
            movement.SetCrouching(false);
        }

        private void Update()
        {
            bool canMove = !health.IsDead &&
                (GameManager.Instance == null || GameManager.Instance.State == GameState.Playing);
            if (!canMove)
            {
                movement.ClearInput();
                if (!DiedFromCrouching) movement.SetCrouching(false);
                return;
            }

            bool wasCrouching = movement.IsCrouching;
            movement.SetCrouching(crouch.IsPressed());
            if (movement.IsCrouching)
            {
                double now = Time.timeAsDouble;
                if (!wasCrouching || crouch.WasPressedThisFrame()) crouchStartedAt = now;
                if (now - crouchStartedAt >= CrouchLimitSeconds)
                {
                    DiedFromCrouching = true;
                    movement.ClearInput();
                    PlayBackBurst();
                    health.Kill();
                    return;
                }
            }
            movement.SetInput(move.ReadValue<float>(), jump.WasPressedThisFrame(), dash.WasPressedThisFrame());
        }

        private void PlayBackBurst()
        {
            float back = movement.FacingLeft ? 1f : -1f;
            var burst = new GameObject("Back Burst");
            burst.transform.position = transform.position + new Vector3(back * 0.25f, -0.12f, 0f);
            burst.transform.rotation = Quaternion.FromToRotation(Vector3.forward, new Vector3(back, 0.7f, 0f));
            var particles = burst.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.duration = CrouchDeathEffectDuration;
            main.useUnscaledTime = true;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.25f, 0.02f), Color.yellow);
            main.gravityModifier = 0.7f;
            var emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
            var shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.1f;
            var sprite = GetComponent<SpriteRenderer>();
            var renderer = burst.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = sprite.sharedMaterial;
            renderer.sortingLayerID = sprite.sortingLayerID;
            renderer.sortingOrder = sprite.sortingOrder + 1;
            particles.Play();
        }

        private void OnDestroy() { move.Dispose(); jump.Dispose(); dash.Dispose(); crouch.Dispose(); }
    }
}
