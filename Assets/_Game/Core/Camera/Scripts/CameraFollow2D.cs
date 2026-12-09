using UnityEngine;

namespace TrickOrRage
{
    [RequireComponent(typeof(UnityEngine.Camera))]
    public sealed class CameraFollow2D : MonoBehaviour
    {
        [SerializeField] private Vector3 offset = new Vector3(-2f, 1.5f, -10f);
        [SerializeField, Min(0.01f)] private float smoothTime = 0.18f;
        [SerializeField] private Bounds stageBounds = new Bounds(Vector3.zero, new Vector3(50f, 16f, 0f));
        private Transform target;
        private UnityEngine.Camera view;
        private Vector3 velocity;
        public Bounds StageBounds => stageBounds;

        private void Awake() => view = GetComponent<UnityEngine.Camera>();

        public void Configure(Transform player, Bounds bounds)
        {
            target = player;
            stageBounds = bounds;
            velocity = Vector3.zero;
            transform.position = ClampToBounds(target.position + offset);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            Vector3 destination = ClampToBounds(target.position + offset);
            transform.position = ClampToBounds(Vector3.SmoothDamp(transform.position, destination,
                ref velocity, smoothTime));
        }

        private Vector3 ClampToBounds(Vector3 position)
        {
            float halfHeight = view.orthographicSize;
            float halfWidth = halfHeight * view.aspect;
            position.x = ClampAxis(position.x, stageBounds.min.x, stageBounds.max.x, halfWidth);
            position.y = ClampAxis(position.y, stageBounds.min.y, stageBounds.max.y, halfHeight);
            position.z = offset.z;
            return position;
        }

        private static float ClampAxis(float value, float min, float max, float halfSize) =>
            max - min <= 2f * halfSize ? (min + max) * 0.5f : Mathf.Clamp(value, min + halfSize, max - halfSize);
    }
}
