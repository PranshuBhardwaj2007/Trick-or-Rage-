using UnityEngine;

namespace TrickOrRage
{
    public sealed class StageController : MonoBehaviour
    {
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private Transform goalPoint;
        [Tooltip("Axis-aligned BoxCollider2D used as a bounds authoring handle. Keep it disabled; no physics needed.")]
        [SerializeField] private BoxCollider2D cameraBounds;
        [SerializeField] private float deathY = -7f;
        public Transform SpawnPoint => spawnPoint;
        public Transform GoalPoint => goalPoint;
        public BoxCollider2D CameraBounds => cameraBounds;
        public float DeathY => deathY;
        public bool HasRequiredReferences => spawnPoint != null && goalPoint != null && cameraBounds != null;
        // Collider2D.bounds is empty when disabled; compute the authoring rectangle explicitly.
        public Bounds CameraWorldBounds => new Bounds(
            cameraBounds.transform.TransformPoint(cameraBounds.offset),
            new Vector3(Mathf.Abs(cameraBounds.size.x * cameraBounds.transform.lossyScale.x),
                Mathf.Abs(cameraBounds.size.y * cameraBounds.transform.lossyScale.y), 0f));
    }
}
