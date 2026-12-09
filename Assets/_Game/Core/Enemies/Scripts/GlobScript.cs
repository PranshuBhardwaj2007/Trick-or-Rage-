using UnityEngine;
namespace TrickOrRage {
	[RequireComponent(typeof(Rigidbody2D))]
	public class EnemyController : MonoBehaviour
	{
		[Header("Movement")]
		[SerializeField] private float moveSpeed = 2f;
		private float init_moveSpeed;
		private int moveDirection = 1; // 1 = right, -1 = left
		private Rigidbody2D rb;
		private Transform playerPos;
		private PlayerMovement playerMove;

		// [Header("Stats")]
		// [SerializeField] private int maxHealth = 3;
		// private int currentHealth;

		private void Awake()
		{
			rb = GetComponent<Rigidbody2D>();
			init_moveSpeed = moveSpeed;
		}

		private void Start() {
			PlayerController player = FindAnyObjectByType<PlayerController>();
			if (player != null) {
				playerPos = player.transform;
				playerMove = player.GetComponent<PlayerMovement>();
			}
		}

		private void FixedUpdate()
		{
			if (playerMove.FacingLeft && moveDirection > 0) {
				transform.localScale = new Vector3(2f, 2f, 2f);
				moveSpeed = init_moveSpeed * 2;
			} else {
				transform.localScale = new Vector3(1f, 1f, 1f);
				if (moveDirection < 0) {
					moveSpeed = init_moveSpeed * 3;
				} else {
					moveSpeed = init_moveSpeed;
				}
			}
			if (playerPos.position.y > transform.position.y && Mathf.Abs(playerPos.position.x - transform.position.x) < 1) {
				transform.localScale = new Vector3(1f, 3f, 1f);
			}
			// Move horizontally while preserving Unity's gravity on the Y axis
			rb.linearVelocity = new Vector2(moveDirection * moveSpeed, rb.linearVelocity.y);
		}

		// Call this from your player's attack script
		// public void TakeDamage(int damage)
		// {
		//     currentHealth -= damage;
		//     if (currentHealth <= 0)
		//     {
		//         Destroy(gameObject);
		//     }
		// }

		// Reverse direction when bumping into a wall or another object
		private void OnCollisionEnter2D(Collision2D collision)
		{
			// Debug.Log("Hit: " + collision.gameObject.name + " | Normal: " + collision.GetContact(0).normal);
			if (collision.gameObject.TryGetComponent(out PlayerController player)) {
				if(collision.GetContact(0).normal.x * moveDirection > 0.8) {
					Destroy(gameObject);
				} else {
					if (player.TryGetComponent(out PlayerHealth health)){
						health.Kill();
					}
				}
			
				
			}
			// Check if the collision normal is horizontal (hit a wall, not the floor)
			if (Mathf.Abs(collision.GetContact(0).normal.x) > 0.5f)
			{
				moveDirection *= -1;
				// Flip sprite visually
				Vector3 scale = transform.localScale;
				scale.x = Mathf.Abs(scale.x) * moveDirection;
				transform.localScale = scale;
			}
		}
	}
}
